using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AlexMobile
{
sealed class Viewer : Form
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("AlexMedia.dll")]
    static extern IntPtr media_open(int audio);
    [DllImport("AlexMedia.dll")]
    static extern void media_close(IntPtr decoder);
    [DllImport("AlexMedia.dll")]
    static extern int media_decode(IntPtr decoder, byte[] packet, int length, out int width, out int height);
    [DllImport("AlexMedia.dll")]
    static extern int media_pixels(IntPtr decoder, IntPtr dst, int stride, int width, int height);
    [DllImport("AlexMedia.dll")]
    static extern int media_video_gpu(IntPtr decoder);
    [DllImport("AlexMedia.dll")]
    static extern int sound_play(ref IntPtr player, IntPtr decoder);
    [DllImport("AlexMedia.dll")]
    static extern void sound_close(IntPtr player);

    readonly object sync = new object();
    readonly object inputLock = new object();
    readonly LinkedList<string> commands = new LinkedList<string>();
    string latestMove;
    bool inputClosed;
    readonly List<int> pressed = new List<int>();
    Process worker;
    Bitmap frame, readyFrame, spareFrame;
    volatile bool closing, muted;
    volatile bool nativeSize;
    volatile bool useGpu;
    volatile string videoBackend = "HEVC";
    bool touching, typing, repaintQueued, fullscreen;
    Rectangle windowBounds;
    FormWindowState windowState;
    long lastFrame, lastRefresh;
    static readonly Stopwatch streamClock = Stopwatch.StartNew();
    int rotation;
    Point last;
    string message = "Conectando por USB…\nDesbloquea el iPhone y confirma el modo desarrollador.\nLa primera " +
                     "conexión puede tardar y requiere Internet.";
    volatile string sound = "Esperando audio";
    readonly Timer titleTimer = new Timer { Interval = 1000 };
    int images;

    volatile string stage = "START", failure;
    int attempts;
    static string StageText(string code)
    {
        switch (code)
        {
        case "USB":
            return "Buscando el iPhone en Dispositivos Apple…";
        case "SESSION":
            return "Comprobando la confianza y el modo desarrollador…";
        case "SERVICE":
            return "Iniciando el servicio de Apple en el iPhone…";
        case "TUNNEL":
            return "Conectando con los servicios del iPhone…";
        case "DDI":
            return "Preparando la imagen de desarrollo de Apple…\nMantén Internet conectado y el iPhone desbloqueado.";
        case "DISPLAY":
            return "Solicitando la pantalla y el audio al iPhone…";
        default:
            return null;
        }
    }
    internal static string Explain(string code, string step)
    {
        string detail;
        switch (code)
        {
        case "USB":
            detail = "El motor no encontró el iPhone por USB. Comprueba si sigue en Dispositivos Apple.";
            break;
        case "MULTI":
            detail = "Conecta un solo iPhone por USB.";
            break;
        case "LOST":
            detail = "El iPhone dejó de aparecer en el servicio USB de Apple. Vuelve a conectarlo.";
            break;
        case "DEV":
            detail = "El iPhone informa que el modo desarrollador está desactivado.\nActívalo en Ajustes → " +
                     "Privacidad y seguridad. Reinicia y confirma la activación.";
            break;
        case "LOCK":
            detail = "Apple rechazó la sesión. Desbloquea el iPhone y revisa el aviso de confianza.";
            break;
        case "PAIR":
            detail = "Windows no pudo validar la confianza con este iPhone.\nAbre Dispositivos Apple, reconecta el " +
                     "teléfono y acepta Confiar en tu PC.";
            break;
        case "TLS":
            detail = "Falló la sesión segura con el iPhone. Vuelve a conectarlo y revisa Dispositivos Apple.";
            break;
        case "BUSY":
            detail = "El iPhone está ocupado (9022). Cierra Cámara, Notas de Voz o la llamada activa.";
            break;
        case "IMAGE":
            detail = "Falló la preparación de la imagen de desarrollo. Comprueba Internet y el modo desarrollador.";
            break;
        case "SERVICE":
            detail = "Apple no inició el servicio de transmisión. Cierra otros visores y reconecta el iPhone.";
            break;
        case "TIME":
            detail = "Se agotó el tiempo de espera del servicio de Apple.";
            break;
        case "PIPE":
            detail = "Falló la lectura del canal local del motor USB.";
            break;
        case "PACKET":
            detail = "El motor envió un paquete multimedia no válido.";
            break;
        case "VIDEO":
            detail = "Falló el procesamiento de imagen. Vuelve a preparar el motor en Alex Mobile.";
            break;
        case "DLL":
            detail = "No se pudo cargar el decodificador incluido. Pulsa Preparar esta PC.";
            break;
        case "ENGINE":
            detail = "El proceso de transmisión terminó de forma inesperada.";
            break;
        default:
            code = "STREAM";
            detail = step == "DDI"       ? "No terminó la preparación de la imagen de desarrollo. Revisa Internet."
                     : step == "DISPLAY" ? "El iPhone no completó la transmisión. Cierra otras apps de duplicación."
                     : step == "SESSION" ? "No se completó la sesión segura con el iPhone."
                     : step == "TUNNEL"  ? "No se completó el enlace con los servicios de desarrollo del iPhone."
                     : step == "SERVICE" ? "No se completó el inicio del servicio de Apple."
                                         : "El motor dejó de enviar datos antes de completar la sesión.";
            break;
        }
        return "Alex Mobile   ·   " + code + " / " + step + "\n\n" + detail +
               "\n\nCierra el visor y pulsa Iniciar transmisión para reintentar.";
    }
    void Diagnostic(string line)
    {
        if (line == null || closing)
            return;
        if (line == "HID")
        {
            sound = "Control USB no disponible";
            return;
        }
        if (line.StartsWith("FAIL ", StringComparison.Ordinal))
        {
            failure = line.Substring(5);
            return;
        }
        if (!line.StartsWith("STAGE ", StringComparison.Ordinal))
            return;
        var code = line.Substring(6);
        var label = StageText(code);
        if (label == null)
            return;
        stage = code;
        if (code == "USB")
            attempts++;
        Report(label + (attempts > 1 ? "\nIntento " + attempts + " de 3" : ""));
    }

    public Viewer() : this(true) { }

    internal Viewer(bool connect)
    {
        Text = "Alex Mobile  ·  iPhone por USB";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize = new Size(900, 600);
        MinimumSize = new Size(480, 320);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(13, 14, 18);
        Font = new Font("Segoe UI", 11);
        DoubleBuffered = true;
        ResizeRedraw = true;
        KeyPreview = true;
        titleTimer.Tick += (s, e) =>
        {
            int count = images;
            images = 0;
            long now = streamClock.ElapsedMilliseconds;
            long last = System.Threading.Interlocked.Read(ref lastFrame);
            bool waiting = VideoDelayed(now, last);
            if (waiting && message == null)
                RequestFrame();
            Text = "Alex Mobile   ·   USB   ·   " + count + " FPS   ·   " + (muted ? "Silencio" : sound) +
                   "   ·   " + videoBackend + (nativeSize ? " nativo" : " 720p") +
                   "   |   F5 Mapear   ·   F4 " + (mapActive ? "Pausar" : "Activar") +
                   "   ·   F10 Calidad   ·   F11 Pantalla completa";
            if (fullscreen || waiting)
                Invalidate();
        };
        CreateEditor();
        if (connect)
            Shown += (s, e) => Start();
        Deactivate += (s, e) => Release();
        MouseCaptureChanged += (s, e) =>
        {
            if (!Capture && touching && held == Keys.None)
                Release();
        };
        FormClosing += (s, e) =>
        {
            Release();
            closing = true;
            titleTimer.Stop();
            joystickTimer.Dispose();
            titleTimer.Dispose();
            Send("stop");
            lock (sync)
            {
                frame?.Dispose();
                frame = null;
                readyFrame?.Dispose();
                readyFrame = null;
                spareFrame?.Dispose();
                spareFrame = null;
            }
        };
    }

    static bool VideoDelayed(long now, long last)
    {
        return last > 0 && now - last >= 2000;
    }

    internal void ToggleFullscreen()
    {
        Release();
        if (fullscreen)
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            Bounds = windowBounds;
            WindowState = windowState;
        }
        else
        {
            var screen = Screen.FromControl(this);
            windowState = WindowState;
            windowBounds = windowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = screen.Bounds;
        }
        fullscreen = !fullscreen;
        RequestFrame();
        Invalidate();
    }

    void RequestFrame()
    {
        long now = streamClock.ElapsedMilliseconds;
        long previous = System.Threading.Interlocked.Read(ref lastRefresh);
        if ((previous == 0 || now - previous >= 1000) &&
            System.Threading.Interlocked.CompareExchange(ref lastRefresh, Math.Max(now, 1), previous) == previous)
            Send("refresh");
    }

    internal static Size OutputSize(int width, int height, bool native)
    {
        if (native)
            return new Size(width, height);
        double scale = Math.Min(1, Math.Min(1280.0 / Math.Max(width, height), 720.0 / Math.Min(width, height)));
        return new Size(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    bool PublishFrame(IntPtr video, Size size)
    {
        Bitmap next;
        lock (sync)
        {
            next = spareFrame;
            spareFrame = null;
        }
        try
        {
            if (next == null || next.Size != size)
            {
                next?.Dispose();
                next = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
            }
            var bits = next.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                if (media_pixels(video, bits.Scan0, bits.Stride, size.Width, size.Height) == 0)
                    return false;
            }
            finally
            {
                next.UnlockBits(bits);
            }
            bool notify;
            lock (sync)
            {
                if (closing)
                    return true;
                Bitmap previous = readyFrame;
                readyFrame = next;
                next = previous;
                notify = !repaintQueued;
                repaintQueued = true;
            }
            System.Threading.Interlocked.Exchange(ref lastFrame, streamClock.ElapsedMilliseconds);
            if (notify)
                BeginInvoke((Action)(() => { message = null; Invalidate(); }));
            return true;
        }
        finally
        {
            if (next != null)
            {
                lock (sync)
                {
                    if (!closing && spareFrame == null)
                    {
                        spareFrame = next;
                        next = null;
                    }
                }
                next?.Dispose();
            }
        }
    }

    void Start()
    {
        try
        {
            if (!Direct.Verified(Direct.DirectoryPath))
            {
                Report("Alex Mobile · DLL / START\n\nVuelve a preparar el motor USB desde Alex Mobile.");
                return;
            }
            if (LoadLibraryEx(Path.Combine(Direct.DirectoryPath, "AlexMedia.dll"), IntPtr.Zero, 0x900) == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                Report(Explain("DLL", "START") + "\nWindows · " + error);
                return;
            }
            var info = new ProcessStartInfo(Direct.ProgramPath(Direct.DirectoryPath)) { WorkingDirectory =
                                                                                            Direct.DirectoryPath,
                                                                                        CreateNoWindow = true,
                                                                                        UseShellExecute = false,
                                                                                        RedirectStandardInput = true,
                                                                                        RedirectStandardOutput = true,
                                                                                        RedirectStandardError = true };
            info.EnvironmentVariables.Remove("USBMUXD_SOCKET_ADDRESS");
            worker = Process.Start(info);
            worker.StandardInput.AutoFlush = true;
            worker.ErrorDataReceived += (s, e) => Diagnostic(e.Data);
            worker.BeginErrorReadLine();
            Task.Factory.StartNew(WriteCommands, System.Threading.CancellationToken.None,
                                  TaskCreationOptions.LongRunning, TaskScheduler.Default);
            titleTimer.Start();
            Task.Run((Action)ReadStream);
        }
        catch (Exception ex)
        {
            Report(Explain("ENGINE", "START") + "\n" + ex.GetType().Name + " · " + ex.HResult.ToString("X8"));
        }
    }
    void Report(string text)
    {
        if (closing)
            return;
        try
        {
            BeginInvoke((Action)(() =>
                                 {
                                     message = text;
                                     Invalidate();
                                 }));
        }
        catch (InvalidOperationException)
        {
        }
    }
    internal static byte[] Packet(Stream pipe, out bool audio)
    {
        var header = Cable.Exact(pipe, 5);
        int length = BitConverter.ToInt32(header, 1);
        audio = header[0] == 2;
        if ((!audio && header[0] != 1) || length <= 0 || length > (audio ? 65536 : 16777216))
            throw new InvalidDataException("Paquete USB no válido.");
        return Cable.Exact(pipe, length);
    }
    // Audio packets may arrive before the first HEVC image. A slow or unavailable
    // Windows audio endpoint must never block the reader or end the USB session.
    internal sealed class AudioQueue : IDisposable
    {
        readonly System.Collections.Concurrent.BlockingCollection<byte[]> packets =
            new System.Collections.Concurrent.BlockingCollection<byte[]>(6);
        readonly Task player;
        public AudioQueue(Action<byte[]> play, Action<Exception> failed, Action cleanup)
        {
            player = Task.Factory.StartNew(
                () =>
                {
                    try
                    {
                        foreach (var packet in packets.GetConsumingEnumerable())
                        {
                            if (packets.IsAddingCompleted)
                                break;
                            try
                            {
                                play(packet);
                            }
                            catch (Exception ex)
                            {
                                failed(ex);
                            }
                        }
                    }
                    finally
                    {
                        try
                        {
                            cleanup();
                        }
                        catch (Exception ex)
                        {
                            failed(ex);
                        }
                    }
                },
                System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }
        public void Push(byte[] data)
        {
            if (packets.TryAdd(data))
                return;
            byte[] old;
            packets.TryTake(out old);
            packets.TryAdd(data);
        }
        public void Dispose()
        {
            packets.CompleteAdding();
            player.ContinueWith(t => packets.Dispose(), TaskScheduler.Default);
        }
    }

    AudioQueue StartAudio()
    {
        IntPtr audio = IntPtr.Zero;
        IntPtr output = IntPtr.Zero;
        var timer = Stopwatch.StartNew();
        long nextTry = 0;
        return new AudioQueue(
            data =>
            {
                if (muted || closing || timer.ElapsedMilliseconds < nextTry)
                    return;
                if (audio == IntPtr.Zero)
                    audio = media_open(1);
                if (audio == IntPtr.Zero)
                    throw new InvalidOperationException();
                int w, h;
                int result = media_decode(audio, data, data.Length, out w, out h);
                if (result < 0)
                {
                    sound = "Audio AAC no válido";
                    return;
                }
                if (result == 0)
                    return;
                int status = sound_play(ref output, audio);
                if (status < 0)
                {
                    sound = "Formato de audio no admitido";
                    return;
                }
                if (status > 0)
                {
                    sound = "Salida de audio · WinMM " + status;
                    nextTry = timer.ElapsedMilliseconds + 3000;
                    sound_close(output);
                    output = IntPtr.Zero;
                    return;
                }
                sound = "Audio del PC";
            },
            ex =>
            {
                nextTry = timer.ElapsedMilliseconds + 3000;
                sound = "Audio en espera · " + ex.GetType().Name;
            },
            () =>
            {
                try
                {
                    if (output != IntPtr.Zero)
                        sound_close(output);
                }
                finally
                {
                    if (audio != IntPtr.Zero)
                        media_close(audio);
                }
            });
    }

    void ReadStream()
    {
        IntPtr video = IntPtr.Zero;
        AudioQueue playback = null;
        string operation = "HEVC";
        try
        {
            // Open the USB stream with the software decoder before trying a graphics driver.
            video = media_open(0);
            if (video == IntPtr.Zero)
            {
                Report("No se pudo iniciar el decodificador HEVC incluido.");
                return;
            }
            operation = "PIPE";
            var pipe = worker.StandardOutput.BaseStream;
            try
            {
                playback = StartAudio();
            }
            catch (Exception ex)
            {
                sound = "Audio no disponible · " + ex.GetType().Name;
            }
            int failures = 0;
            bool started = false, usingGpu = false;
            while (!closing)
            {
                operation = "PIPE";
                bool isAudio;
                byte[] data = Packet(pipe, out isAudio);
                if (isAudio)
                {
                    if (!muted)
                        playback?.Push(data);
                    continue;
                }
                operation = "HEVC";
                if (started && useGpu != usingGpu)
                {
                    int mode = useGpu ? 2 : 0;
                    var decoder = media_open(mode);
                    if (decoder != IntPtr.Zero)
                    {
                        media_close(video);
                        video = decoder;
                        usingGpu = mode == 2;
                        RequestFrame();
                    }
                    else
                        useGpu = usingGpu;
                }
                int w, h;
                int result = media_decode(video, data, data.Length, out w, out h);
                if (result < 0)
                {
                    RequestFrame();
                    if (++failures >= 8)
                    {
                        media_close(video);
                        video = media_open(0);
                        if (video == IntPtr.Zero)
                            throw new InvalidOperationException("HEVC");
                        useGpu = usingGpu = false;
                        videoBackend = "CPU";
                        failures = 0;
                    }
                    continue;
                }
                if (result == 0)
                    continue;
                failures = 0;
                operation = "BITMAP";
                if (w <= 0 || h <= 0 || w > 8192 || h > 8192)
                    throw new InvalidDataException();
                bool gpu = media_video_gpu(video) != 0;
                videoBackend = gpu ? "GPU D3D11" : "CPU";
                if (!PublishFrame(video, OutputSize(w, h, nativeSize)))
                {
                    if (!gpu)
                        throw new InvalidDataException();
                    media_close(video);
                    video = media_open(0);
                    if (video == IntPtr.Zero)
                        throw new InvalidOperationException("HEVC");
                    useGpu = usingGpu = false;
                    videoBackend = "CPU";
                    RequestFrame();
                }
                else
                    started = true;
            }
        }
        catch (Exception ex)
        {
            if (closing)
                return;
            string code;
            if (ex is EndOfStreamException || ex is IOException && !(ex is InvalidDataException))
            {
                // Drain the asynchronous diagnostic channel before interpreting end of output.
                if (worker.WaitForExit(1800))
                    worker.WaitForExit();
                code = failure ?? (worker.HasExited && worker.ExitCode != 0 ? "ENGINE" : "STREAM");
            }
            else if (ex is DllNotFoundException || ex is EntryPointNotFoundException)
                code = "DLL";
            else
                code = operation == "PIPE" ? (ex is InvalidDataException ? "PACKET" : "PIPE") : "VIDEO";
            sound = "Sesión detenida";
            string detail = (code == "VIDEO" || code == "PIPE" || code == "DLL" || code == "PACKET")
                                ? "\n" + operation + " · " + ex.GetType().Name + " · " + ex.HResult.ToString("X8")
                                : "";
            Report(Explain(code, stage) + detail);
        }
        finally
        {
            playback?.Dispose();
            if (video != IntPtr.Zero)
                media_close(video);
            Send("stop");
        }
    }

    Rectangle VideoRect()
    {
        int top = editing ? editor.Height + 28 : 0;
        var area = Dashboard.Fit(new Size(ClientSize.Width, Math.Max(1, ClientSize.Height - top)),
                                 rotation % 2 == 0 ? frame.Size : new Size(frame.Height, frame.Width));
        area.Offset(0, top);
        return area;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        bool changedOrientation = false, newFrame = false;
        lock (sync)
        {
            repaintQueued = false;
            if (readyFrame != null)
            {
                changedOrientation = frame != null && (frame.Width > frame.Height) !=
                                                       (readyFrame.Width > readyFrame.Height);
                if (spareFrame == null)
                    spareFrame = frame;
                else
                    frame?.Dispose();
                frame = readyFrame;
                readyFrame = null;
                newFrame = true;
            }
        }
        if (changedOrientation)
        {
            Release();
            mapActive = false;
            editing = editor.Visible = false;
            dragging = Keys.None;
            target = null;
            quick.Clear();
        }
        if (message != null || frame == null)
        {
            TextRenderer.DrawText(e.Graphics, message ?? "", Font, ClientRectangle, Color.White,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                      TextFormatFlags.WordBreak);
            return;
        }
        var r = VideoRect();
        if (newFrame)
            images++;
        e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
        if (rotation == 0)
            e.Graphics.DrawImage(frame, r);
        else
        {
            var corners = new[] { new Point(r.Left, r.Top), new Point(r.Right, r.Top), new Point(r.Right, r.Bottom),
                                  new Point(r.Left, r.Bottom) };
            e.Graphics.DrawImage(frame,
                                 new[] { corners[rotation], corners[(rotation + 1) % 4], corners[(rotation + 3) % 4] });
        }
        if (editing || (mapActive && showMarkers))
            DrawQuick(e.Graphics, r);
        bool waiting = VideoDelayed(streamClock.ElapsedMilliseconds, System.Threading.Interlocked.Read(ref lastFrame));
        if (fullscreen || waiting)
        {
            var bar = new Rectangle(0, ClientSize.Height - 30, ClientSize.Width, 30);
            TextRenderer.DrawText(e.Graphics, (waiting ? "Esperando vídeo USB   ·   " : "") +
                                  videoBackend + (nativeSize ? " nativo" : " 720p") +
                                  "   ·   F5 Mapear   ·   F10 Calidad   ·   F11 / Esc Salir",
                                  Font, bar, Color.White, BackColor, TextFormatFlags.HorizontalCenter);
        }
    }
    internal static Point Hid(Point p, Rectangle r, int turn)
    {
        int x = (int)Math.Round(65535.0 * (p.X - r.X) / Math.Max(1, r.Width - 1));
        int y = (int)Math.Round(65535.0 * (p.Y - r.Y) / Math.Max(1, r.Height - 1));
        for (int i = 0; i < turn; i++)
        {
            int t = x;
            x = y;
            y = 65535 - t;
        }
        return new Point(x, y);
    }
    void Send(string command, bool move = false)
    {
        lock (inputLock)
        {
            if (worker == null || inputClosed)
                return;
            if (move)
                latestMove = command;
            else
            {
                if (latestMove != null)
                    commands.AddLast(latestMove);
                latestMove = null;
                commands.AddLast(command);
                inputClosed = command == "stop";
            }
            System.Threading.Monitor.Pulse(inputLock);
        }
    }

    // USB input and keyframe requests share a pipe. A slow reader must not hold up WinForms.
    void WriteCommands()
    {
        try
        {
            while (true)
            {
                string command;
                lock (inputLock)
                {
                    while (commands.Count == 0 && latestMove == null)
                        System.Threading.Monitor.Wait(inputLock);
                    if (commands.Count > 0)
                    {
                        command = commands.First.Value;
                        commands.RemoveFirst();
                    }
                    else
                    {
                        command = latestMove;
                        latestMove = null;
                    }
                }
                worker.StandardInput.WriteLine(command);
                if (command == "stop")
                    return;
            }
        }
        catch (IOException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        finally
        {
            lock (inputLock)
            {
                inputClosed = true;
                commands.Clear();
                latestMove = null;
            }
        }
    }
    void Contact(Point p)
    {
        lock (sync)
        {
            if (frame == null || message != null)
                return;
            Rectangle rect = VideoRect();
            if (!rect.Contains(p))
                return;
            last = Hid(p, rect, rotation);
        }
        bool move = touching;
        touching = true;
        Capture = true;
        Send("down " + last.X + " " + last.Y, move);
    }
    void Lift()
    {
        if (!touching)
            return;
        joystickTimer.Stop();
        held = Keys.None;
        touching = false;
        Send("up " + last.X + " " + last.Y);
        Capture = false;
    }
    void Release()
    {
        aimToggleDown = false;
        movement.Clear();
        SetAim(false);
        Lift();
        if (pressed.Count != 0)
        {
            pressed.Clear();
            Send("keys");
        }
    }
    // Private window messages keep mapped gestures separate from physical mouse input.
    internal const int Press = 0x8051, MoveTouch = 0x8052, LiftTouch = 0x8053;
    protected override void WndProc(ref Message m)
    {
        if ((editing || aiming || held != Keys.None) && m.Msg >= Press && m.Msg <= LiftTouch)
            return;
        if (m.Msg == LiftTouch)
        {
            Lift();
            return;
        }
        if (m.Msg == Press || m.Msg == MoveTouch)
        {
            int packed = m.LParam.ToInt32();
            if (Form.ActiveForm == this && !typing && (m.Msg == Press || touching))
                Contact(new Point(packed & 65535, (packed >> 16) & 65535));
            return;
        }
        base.WndProc(ref m);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (editing)
        {
            Pick(e);
            return;
        }
        if (mapActive && !typing && (!aiming || cursorLocked) &&
            e.Button == MouseButtons.Left && quick.ContainsKey(Keys.LButton))
        {
            StartMapped(Keys.LButton);
            if (held == Keys.LButton)
                Capture = true;
            return;
        }
        if (cursorLocked)
            return;
        if (held == Keys.None && e.Button == MouseButtons.Left)
            Contact(e.Location);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (editing)
        {
            if (dragging != Keys.None && frame != null)
            {
                quick[dragging] = Hid(Inside(e.Location, VideoRect()), VideoRect(), rotation);
                Invalidate();
            }
            return;
        }
        if (cursorLocked)
        {
            MoveAim(e.Location);
            return;
        }
        if (held == Keys.None && touching && e.Button == MouseButtons.Left)
            Contact(e.Location);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (editing)
        {
            dragging = Keys.None;
            Capture = false;
            return;
        }
        if (held == Keys.LButton && e.Button == MouseButtons.Left)
        {
            Lift();
            UpdateJoystick();
            return;
        }
        if (held == Keys.None)
            Lift();
    }
    readonly Dictionary<Keys, Point> quick = new Dictionary<Keys, Point>();
    readonly HashSet<Keys> movement = new HashSet<Keys>();
    readonly Timer joystickTimer = new Timer { Interval = 35 };
    readonly FlowLayoutPanel editor = new FlowLayoutPanel();
    readonly NumericUpDown horizontal = new NumericUpDown(), vertical = new NumericUpDown();
    const Keys Joystick = Keys.F1, Aim = Keys.F2;
    bool editing, mapActive, showMarkers, aiming, cursorLocked, joystickStarting, aimToggleDown;
    Point? target;
    Keys held, tool, dragging;
    PointF aimPosition;
    string LegacyMapFile => Path.Combine(Engine.Root, "teclas-usb-" + rotation + ".txt");
    string MapFile
    {
        get {
            string orientation = frame != null && frame.Width > frame.Height ? "horizontal" : "vertical";
            return Path.Combine(Engine.Root, "teclas-usb-" + orientation + "-" + rotation + ".txt");
        }
    }
    void CreateEditor()
    {
        editor.Dock = DockStyle.Top;
        editor.AutoSize = true;
        editor.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        editor.Padding = new Padding(6);
        editor.BackColor = Color.FromArgb(32, 33, 42);
        editor.ForeColor = Color.White;
        editor.Visible = false;
        Controls.Add(editor);
        EditorButton("Tecla", () => SelectTool(Keys.None));
        EditorButton("WASD", () => SelectTool(Joystick));
        EditorButton("Cámara (C)", () => SelectTool(Aim));
        EditorButton("Disparo (clic izq.)", () => SelectTool(Keys.LButton));
        AddSensitivity("X", horizontal, 0.43m);
        AddSensitivity("Y", vertical, 0.15m);
        EditorButton("Guardar", () => QuickMode(false));
        EditorButton("Cancelar", () => QuickMode(true));
        joystickTimer.Tick += (s, e) =>
        {
            joystickTimer.Stop();
            joystickStarting = false;
            UpdateJoystick();
        };
    }

    void EditorButton(string label, Action action)
    {
        var button = new Button { Text = label, AutoSize = true, TabStop = false };
        button.Click += (s, e) => { action(); ActiveControl = null; Focus(); };
        editor.Controls.Add(button);
    }

    void AddSensitivity(string label, NumericUpDown input, decimal initial)
    {
        editor.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(6, 9, 0, 0) });
        input.AccessibleName = "Sensibilidad " + label;
        input.Minimum = 0.01m;
        input.Maximum = 5m;
        input.DecimalPlaces = 2;
        input.Increment = 0.01m;
        input.Width = 58;
        input.Value = initial;
        editor.Controls.Add(input);
    }

    void SelectTool(Keys selected)
    {
        tool = selected;
        target = null;
        Invalidate();
    }

    static Point Inside(Point p, Rectangle area)
    {
        return new Point(Math.Max(area.Left, Math.Min(area.Right - 1, p.X)),
                         Math.Max(area.Top, Math.Min(area.Bottom - 1, p.Y)));
    }

    internal static Point StickPoint(Point center, int x, int y, Rectangle area)
    {
        double radius = Math.Min(area.Width, area.Height) * 0.07;
        double length = Math.Max(1, Math.Sqrt(x * x + y * y));
        return Inside(new Point(center.X + (int)Math.Round(radius * x / length),
                                center.Y + (int)Math.Round(radius * y / length)), area);
    }

    void SetContact(Keys owner, Point point)
    {
        bool move = touching && held == owner;
        held = owner;
        touching = true;
        last = point;
        Send("down " + last.X + " " + last.Y, move);
    }

    void StartMapped(Keys key)
    {
        if (message != null || frame == null || (touching && held != Aim && held != Joystick))
            return;
        Lift();
        SetContact(key, quick[key]);
    }

    void UpdateJoystick()
    {
        if (!mapActive || frame == null || !quick.ContainsKey(Joystick))
            return;
        int x = (movement.Contains(Keys.D) ? 1 : 0) - (movement.Contains(Keys.A) ? 1 : 0);
        int y = (movement.Contains(Keys.S) ? 1 : 0) - (movement.Contains(Keys.W) ? 1 : 0);
        if (x == 0 && y == 0)
        {
            if (held == Joystick)
                Lift();
            return;
        }
        if (!touching || held == Aim)
        {
            Lift();
            SetContact(Joystick, quick[Joystick]);
            joystickStarting = true;
            joystickTimer.Start();
            return;
        }
        if (held != Joystick || joystickStarting)
            return;
        Rectangle area = VideoRect();
        Point point = StickPoint(Marker(quick[Joystick], area, rotation), x, y, area);
        SetContact(Joystick, Hid(point, area, rotation));
    }

    Point CursorCenter()
    {
        var area = VideoRect();
        return new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
    }

    void LockAimCursor(bool capture)
    {
        if (capture == cursorLocked)
            return;
        cursorLocked = capture;
        if (capture)
        {
            Cursor.Hide();
            Cursor.Position = PointToScreen(CursorCenter());
        }
        else
        {
            if (held == Aim)
                Lift();
            Cursor.Show();
        }
    }

    void SetAim(bool active)
    {
        aiming = active;
        LockAimCursor(active);
    }

    void MoveAim(Point mouse)
    {
        Point center = CursorCenter();
        if (mouse == center)
            return;
        Cursor.Position = PointToScreen(center);
        if (touching && held != Aim)
            return;
        Rectangle area = VideoRect();
        if (!touching)
        {
            aimPosition = Marker(quick[Aim], area, rotation);
            SetContact(Aim, quick[Aim]);
            return;
        }
        var next = aimPosition;
        next.X += (mouse.X - center.X) * (float)horizontal.Value;
        next.Y += (mouse.Y - center.Y) * (float)vertical.Value;
        var point = Point.Round(next);
        if (!area.Contains(point))
        {
            Lift();
            return;
        }
        aimPosition = next;
        Point contact = Hid(point, area, rotation);
        if (contact != last)
            SetContact(Aim, contact);
    }
    internal static Point Marker(Point hid, Rectangle area, int turn)
    {
        int x = hid.X, y = hid.Y;
        for (int i = 0; i < turn; i++)
        {
            int t = x;
            x = 65535 - y;
            y = t;
        }
        return new Point(area.Left + (int)Math.Round(x * (area.Width - 1) / 65535.0),
                         area.Top + (int)Math.Round(y * (area.Height - 1) / 65535.0));
    }
    static bool CanMap(Keys k)
    {
        return (Usage(k) != 0 && k != Keys.ShiftKey && k != Keys.Back) ||
               k == Joystick || k == Aim || k == Keys.LButton;
    }
    void LoadQuick()
    {
        quick.Clear();
        horizontal.Value = 0.43m;
        vertical.Value = 0.15m;
        string path = File.Exists(MapFile) ? MapFile : LegacyMapFile;
        if (!File.Exists(path))
            return;
        foreach (string line in File.ReadLines(path))
        {
            string[] p = line.Split(',');
            int k;
            ushort x, y;
            if (p.Length != 3 || !ushort.TryParse(p[1], out x) || !ushort.TryParse(p[2], out y))
                continue;
            if (p[0] == "sens" && x >= 1 && x <= 500 && y >= 1 && y <= 500)
            {
                horizontal.Value = x / 100m;
                vertical.Value = y / 100m;
            }
            else if (int.TryParse(p[0], out k) && CanMap((Keys)k))
                quick[(Keys)k] = new Point(x, y);
        }
    }
    void QuickMode(bool cancel)
    {
        if (!editing && (frame == null || message != null))
            return;
        Release();
        typing = false;
        try
        {
            if (editing && !cancel)
            {
                var lines = new List<string> { String.Format(CultureInfo.InvariantCulture, "sens,{0:0},{1:0}",
                                                             horizontal.Value * 100, vertical.Value * 100) };
                foreach (var kv in quick)
                    lines.Add((int)kv.Key + "," + kv.Value.X + "," + kv.Value.Y);
                Directory.CreateDirectory(Engine.Root);
                string path = MapFile;
                string temp = path + "." + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllLines(temp, lines);
                    if (File.Exists(path))
                        File.Replace(temp, path, null);
                    else
                        File.Move(temp, path);
                }
                finally
                {
                    File.Delete(temp);
                }
                mapActive = quick.Count > 0;
            }
            else
                LoadQuick();
            editing = !editing;
            dragging = Keys.None;
            editor.Visible = editing;
            SelectTool(Keys.None);
            Invalidate();
        }
        catch (Exception)
        {
            MessageBox.Show(this, "No se pudo leer o guardar el mapa de teclas.", "Alex Mobile");
        }
    }
    void Pick(MouseEventArgs e)
    {
        if (frame == null || message != null)
            return;
        Rectangle r = VideoRect();
        if (!r.Contains(e.Location))
            return;
        Keys near = Keys.None;
        double distance = 21 * 21;
        foreach (var kv in quick)
        {
            Point p = Marker(kv.Value, r, rotation);
            int dx = p.X - e.X, dy = p.Y - e.Y;
            double candidate = (double)dx * dx + (double)dy * dy;
            if (candidate < distance)
            {
                near = kv.Key;
                distance = candidate;
            }
        }
        if (e.Button == MouseButtons.Right)
        {
            quick.Remove(near);
            target = null;
        }
        else if (e.Button == MouseButtons.Left)
        {
            if (tool != Keys.None)
            {
                quick[tool] = Hid(e.Location, r, rotation);
                SelectTool(Keys.None);
            }
            else if (near != Keys.None)
            {
                dragging = near;
                Capture = true;
                target = null;
            }
            else
                target = Hid(e.Location, r, rotation);
        }
        Invalidate();
    }
    void DrawQuick(Graphics g, Rectangle r)
    {
        foreach (var kv in quick)
        {
            Point p = Marker(kv.Value, r, rotation);
            var badge = new Rectangle(p.X - 22, p.Y - 14, 44, 28);
            g.FillEllipse(Brushes.AliceBlue, badge);
            g.DrawEllipse(Pens.SteelBlue, badge);
            var label = kv.Key == Joystick ? "WASD"
                        : kv.Key == Aim ? "Cámara"
                        : kv.Key == Keys.LButton ? "Clic"
                        : kv.Key == Keys.Space ? "Esp"
                        : kv.Key == Keys.Enter
                            ? "Intro"
                            : ((int)kv.Key >= 48 && (int)kv.Key <= 57 ? ((char)kv.Key).ToString() : kv.Key.ToString());
            TextRenderer.DrawText(g, label, Font, badge, Color.FromArgb(20, 30, 48),
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (!editing)
            return;
        if (target.HasValue)
        {
            Point p = Marker(target.Value, r, rotation);
            using (var pen = new Pen(Color.Gold, 3)) g.DrawEllipse(pen, p.X - 16, p.Y - 16, 32, 32);
        }
        var bar = new Rectangle(0, editor.Height, ClientSize.Width, 28);
        using (var bg = new SolidBrush(Color.FromArgb(200, 15, 16, 22))) g.FillRectangle(bg, bar);
        TextRenderer.DrawText(g,
                              (target.HasValue ? "Pulsa una tecla" : tool != Keys.None ? "Elige el centro del control"
                                : "Clic para añadir · Arrastra para mover · Clic derecho para borrar"),
                              Font, bar, Color.White,
                              TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
    static int Usage(Keys key)
    {
        int k = (int)key;
        if (k >= 65 && k <= 90)
            return k - 65 + 4;
        if (k >= 48 && k <= 57)
            return k == 48 ? 39 : k - 49 + 30;
        switch (key)
        {
        case Keys.Enter:
            return 40;
        case Keys.Back:
            return 42;
        case Keys.Space:
            return 44;
        case Keys.ShiftKey:
            return 225;
        default:
            return 0;
        }
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F11 || (fullscreen && !editing && e.KeyCode == Keys.Escape))
        {
            ToggleFullscreen();
            return;
        }
        if (e.KeyCode == Keys.F10)
        {
            nativeSize = !nativeSize;
            RequestFrame();
            return;
        }
        if (e.KeyCode == Keys.F12)
        {
            useGpu = !useGpu;
            return;
        }
        if (e.KeyCode == Keys.F5)
        {
            QuickMode(false);
            return;
        }
        if (editing)
        {
            if (e.KeyCode == Keys.Escape)
                QuickMode(true);
            else if (target.HasValue && CanMap(e.KeyCode) && e.KeyCode != Aim && e.KeyCode != Joystick)
            {
                quick[e.KeyCode] = target.Value;
                target = null;
                Invalidate();
            }
            return;
        }
        if (e.KeyCode == Keys.F4)
        {
            Release();
            typing = false;
            if (frame == null || message != null)
                return;
            if (mapActive)
                mapActive = false;
            else
            {
                try
                {
                    LoadQuick();
                    mapActive = quick.Count > 0;
                    if (!mapActive)
                        QuickMode(false);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    MessageBox.Show(this, "No se pudo leer el mapa de teclas.", "Alex Mobile");
                }
            }
            Invalidate();
            return;
        }
        if (e.KeyCode == Keys.F1)
        {
            showMarkers = !showMarkers;
            Invalidate();
            return;
        }
        if (e.KeyCode == Keys.F6)
        {
            Release();
            mapActive = false;
            quick.Clear();
            rotation = (rotation + 1) % 4;
            Invalidate();
        }
        else if (e.KeyCode == Keys.F7)
            muted = !muted;
        else if (e.KeyCode == Keys.F8)
        {
            Release();
            typing = !typing;
        }
        else if (e.KeyCode == Keys.F9)
            Send("home");
        else if (typing)
        {
            int u = Usage(e.KeyCode);
            if (u != 0 && !pressed.Contains(u) && pressed.Count < 6)
            {
                pressed.Add(u);
                Send("keys " + String.Join(" ", pressed));
            }
        }
        else if (mapActive && message == null && frame != null)
        {
            if (aiming && e.KeyCode == Keys.Menu)
                LockAimCursor(false);
            else if (quick.ContainsKey(Aim) && e.KeyCode == Keys.C)
            {
                if (!aimToggleDown)
                    SetAim(!aiming);
                aimToggleDown = true;
            }
            else if (!e.Alt && !e.Control && quick.ContainsKey(Joystick) &&
                     (e.KeyCode == Keys.W || e.KeyCode == Keys.A || e.KeyCode == Keys.S || e.KeyCode == Keys.D))
            {
                if (movement.Add(e.KeyCode))
                    UpdateJoystick();
            }
            else if (!e.Alt && !e.Control && quick.ContainsKey(e.KeyCode))
                StartMapped(e.KeyCode);
        }
        base.OnKeyDown(e);
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.C)
            aimToggleDown = false;
        if (e.KeyCode == Keys.Menu && aiming && frame != null)
            LockAimCursor(true);
        if (movement.Remove(e.KeyCode))
            UpdateJoystick();
        if (held == e.KeyCode)
        {
            Lift();
            UpdateJoystick();
        }
        if (pressed.Remove(Usage(e.KeyCode)))
            Send("keys " + String.Join(" ", pressed));
        base.OnKeyUp(e);
    }
}
}
