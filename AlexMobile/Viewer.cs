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
sealed class Viewer : Form, IMessageFilter
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("user32.dll", EntryPoint = "SetCursor")]
    static extern IntPtr SetWindowsCursor(IntPtr cursor);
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
    readonly VideoSurface videoSurface = new VideoSurface();
    static readonly bool IsWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;
    sealed class VideoSurface : Control
    {
        public bool HidePointer { get; set; }

        public VideoSurface()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable |
                     ControlStyles.StandardDoubleClick, true);
            TabStop = false;
        }

        protected override void WndProc(ref Message message)
        {
            const int cursorMessage = 0x0020, clientArea = 1;
            if (IsWindows && HidePointer && message.Msg == cursorMessage &&
                (message.LParam.ToInt64() & 0xffff) == clientArea)
            {
                SetWindowsCursor(IntPtr.Zero);
                message.Result = new IntPtr(1);
                return;
            }
            base.WndProc(ref message);
        }
    }
    readonly object inputLock = new object();
    readonly LinkedList<string> commands = new LinkedList<string>();
    string latestMove;
    bool inputClosed;
    readonly List<int> pressed = new List<int>();
    Process worker;
    Bitmap frame, readyFrame, spareFrame;
    volatile bool closing, muted;
    volatile int quality;
    volatile bool useGpu;
    volatile string videoBackend = "HEVC";
    bool typing, repaintQueued, fullscreen;
    Rectangle windowBounds;
    FormWindowState windowState;
    long lastFrame, lastRefresh, readyAt;
    static readonly string[] QualityLabels = { "540p", "720p", "nativo" };
    static readonly Stopwatch streamClock = Stopwatch.StartNew();
    int rotation;
    // A contact keeps its identity until explicitly lifted. Keys.None is the free pointer.
    readonly Keys?[] owners = new Keys?[5];
    readonly Point[] positions = new Point[5];
    internal bool Down(Keys key) => Array.IndexOf(owners, (Keys?)key) >= 0;
    internal Point PositionOf(Keys key) => positions[Array.IndexOf(owners, (Keys?)key)];
    string message = "Conectando por USB…\nDesbloquea el iPhone y confirma el modo desarrollador.\nLa primera " +
                     "conexión puede tardar y requiere Internet.";
    volatile string sound = "Esperando audio";
    readonly Timer titleTimer = new Timer { Interval = 1000 };
    int images, decoded;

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

    internal Viewer(bool connect, Bitmap previewFrame = null)
    {
        Text = "Alex Mobile  ·  iPhone por USB";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize = new Size(900, 600);
        MinimumSize = new Size(610, 390);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(13, 14, 18);
        Font = new Font("Segoe UI", 11);
        KeyPreview = true;
        long previousSample = streamClock.ElapsedMilliseconds;
        Shown += (s, e) => previousSample = streamClock.ElapsedMilliseconds;
        titleTimer.Tick += (s, e) =>
        {
            int count = images;
            images = 0;
            long now = streamClock.ElapsedMilliseconds;
            double perSecond = 1000.0 / Math.Max(1, now - previousSample);
            int sourceRate = (int)Math.Round(System.Threading.Interlocked.Exchange(ref decoded, 0) * perSecond);
            count = (int)Math.Round(count * perSecond);
            previousSample = now;
            long last = System.Threading.Interlocked.Read(ref lastFrame);
            bool waiting = VideoDelayed(now, last);
            if (waiting && message == null)
                RequestFrame();
            Text = "Alex Mobile   ·   USB   ·   " + count + " FPS   ·   Decodificados " + sourceRate + "   ·   " + (muted ? "Silencio" : sound) +
                   "   ·   " + videoBackend + " " + QualityLabels[quality] +
                   "   ·   F4 " + (mapActive ? "Pausar mapa" : "Activar mapa") +
                   (aiming ? "   ·   Liberar cursor: " + ShortcutLabel(aimKey) :
                    mapActive && quick.ContainsKey(Aim) ? "   ·   Cámara: " + ShortcutLabel(aimKey) : "") +
                   "   ·   F10 Calidad";
            if (fullscreen || waiting)
                videoSurface.Invalidate();
        };
        frame = previewFrame;
        if (frame != null)
            message = null;
        CreateEditor();
        videoSurface.Dock = DockStyle.Fill;
        videoSurface.BackColor = BackColor;
        videoSurface.Paint += PaintVideo;
        videoSurface.MouseDown += (s, e) => { videoSurface.Focus(); OnMouseDown(InViewer(e)); };
        videoSurface.MouseMove += (s, e) => OnMouseMove(InViewer(e));
        videoSurface.MouseUp += (s, e) => OnMouseUp(InViewer(e));
        videoSurface.Resize += (s, e) => PositionProperties();
        Controls.Add(videoSurface);
        videoSurface.BringToFront();
        properties.BringToFront();
        if (connect)
            Shown += (s, e) => Start();
        Shown += (s, e) => Application.AddMessageFilter(this);
        Disposed += (s, e) =>
        {
            Application.RemoveMessageFilter(this);
            if (cursorLocked)
            {
                UseRelativeMouse(false);
                cursorLocked = false;
                Cursor.Show();
            }
        };
        Deactivate += (s, e) =>
        {
            aimReleaseDown = Keys.None;
            assignmentKeyDown = Keys.None;
            Release();
        };
        MouseCaptureChanged += (s, e) =>
        {
            if (!Capture && Down(Keys.None))
                Lift(Keys.None);
        };
        FormClosing += (s, e) =>
        {
            Release();
            closing = true;
            titleTimer.Stop();
            aimIdle.Dispose();
            walkTimer.Dispose();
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

    MouseEventArgs InViewer(MouseEventArgs e)
    {
        return new MouseEventArgs(e.Button, e.Clicks, e.X + videoSurface.Left, e.Y + videoSurface.Top, e.Delta);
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
        Refresh();
        RequestFrame();
        videoSurface.Invalidate();
    }

    void LoadRotation()
    {
        rotationReady = true;
        rotation = 0;
        try
        {
            int saved;
            if (File.Exists(RotationFile) && int.TryParse(File.ReadAllText(RotationFile), out saved) &&
                saved >= 0 && saved < 4)
                rotation = saved;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
        }
    }

    void RotateVideo()
    {
        if (frame == null)
            return;
        Release();
        dragging = Keys.None;
        Capture = false;
        rotation = (rotation + 1) % 4;
        try
        {
            Directory.CreateDirectory(Engine.Root);
            File.WriteAllText(RotationFile, rotation.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            if (editing)
            {
                UpdateEditor("La imagen giró. No se pudo guardar el giro para la próxima sesión.");
                videoSurface.Invalidate();
                return;
            }
        }
        UpdateEditor();
        videoSurface.Invalidate();
    }

    void RequestFrame()
    {
        long now = streamClock.ElapsedMilliseconds;
        long previous = System.Threading.Interlocked.Read(ref lastRefresh);
        if ((previous == 0 || now - previous >= 1000) &&
            System.Threading.Interlocked.CompareExchange(ref lastRefresh, Math.Max(now, 1), previous) == previous)
            Send("refresh");
    }

    internal static Size OutputSize(int width, int height, int shortEdge)
    {
        if (shortEdge == 0)
            return new Size(width, height);
        double scale = Math.Min(1, Math.Min((shortEdge * 16.0 / 9) / Math.Max(width, height),
                                           (double)shortEdge / Math.Min(width, height)));
        return new Size(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    bool PublishFrame(IntPtr video, Size size)
    {
        long decodedAt = streamClock.ElapsedMilliseconds;
        System.Threading.Interlocked.Exchange(ref lastFrame, decodedAt);
        Bitmap next;
        lock (sync)
        {
            // Leave time for the editor's child windows to repaint during a live stream.
            if (editing && decodedAt - readyAt < 33)
                return true;
            // Let the UI use the frame that is already ready. If it's getting old,
            // replace it with the latest decoded frame rather than queuing more work.
            if (readyFrame != null && readyFrame.Size == size && decodedAt - readyAt < 20)
                return true;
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
                readyAt = decodedAt;
                next = previous;
                notify = !repaintQueued;
                repaintQueued = true;
            }
            if (notify)
                BeginInvoke((Action)(() => { message = null; videoSurface.Invalidate(); }));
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
                                     videoSurface.Invalidate();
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
                System.Threading.Interlocked.Increment(ref decoded);
                bool gpu = media_video_gpu(video) != 0;
                videoBackend = gpu ? "GPU D3D11" : "CPU";
                int qualityMode = quality;
                if (!PublishFrame(video, OutputSize(w, h, qualityMode == 0 ? 540 : qualityMode == 1 ? 720 : 0)))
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

    internal Rectangle VideoRect()
    {
        var area = Dashboard.Fit(new Size(Math.Max(1, videoSurface.Width), Math.Max(1, videoSurface.Height)),
                                 rotation % 2 == 0 ? frame.Size : new Size(frame.Height, frame.Width));
        area.Offset(videoSurface.Location);
        return area;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapHeader
    {
        public int Size, Width, Height;
        public ushort Planes, Bits;
        public int Compression, Bytes, XResolution, YResolution, Colors, Important;
    }

    [DllImport("gdi32.dll")]
    static extern int StretchDIBits(IntPtr dc, int x, int y, int width, int height,
        int sx, int sy, int sw, int sh, IntPtr pixels, ref BitmapHeader header, uint usage, uint operation);

    // Scale the decoder's top-down BGRX pixels directly into the buffered Windows DC.
    bool Blit(Graphics graphics, Rectangle r)
    {
        if (!IsWindows || rotation != 0 || frame.PixelFormat != PixelFormat.Format32bppRgb)
            return false;
        int w = frame.Width, h = frame.Height;
        var header = new BitmapHeader { Size = Marshal.SizeOf(typeof(BitmapHeader)), Width = w,
                                        Height = -h, Planes = 1, Bits = 32 };
        var data = frame.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, frame.PixelFormat);
        try
        {
            if (data.Stride != w * 4)
                return false;
            IntPtr dc = graphics.GetHdc();
            try
            {
                return StretchDIBits(dc, r.X, r.Y, r.Width, r.Height, 0, 0, w, h,
                                     data.Scan0, ref header, 0, 0x00CC0020) > 0;
            }
            finally { graphics.ReleaseHdc(dc); }
        }
        finally { frame.UnlockBits(data); }
    }

    void PaintVideo(object sender, PaintEventArgs e)
    {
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
            SetEditing(false);
            quick.Clear();
        }
        if ((changedOrientation || !rotationReady) && frame != null)
            LoadRotation();
        if (message != null || frame == null)
        {
            e.Graphics.Clear(videoSurface.BackColor);
            TextRenderer.DrawText(e.Graphics, message ?? "", Font, videoSurface.ClientRectangle, Color.White,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                      TextFormatFlags.WordBreak);
            return;
        }
        var r = VideoRect();
        r.Offset(-videoSurface.Left, -videoSurface.Top);
        // Video covers the entire destination. Clear only the letterbox bars.
        using (var background = new SolidBrush(videoSurface.BackColor))
        {
            var bounds = videoSurface.ClientRectangle;
            if (r.Top > 0) e.Graphics.FillRectangle(background, 0, 0, bounds.Width, r.Top);
            if (r.Bottom < bounds.Height) e.Graphics.FillRectangle(background, 0, r.Bottom, bounds.Width, bounds.Height - r.Bottom);
            if (r.Left > 0) e.Graphics.FillRectangle(background, 0, r.Top, r.Left, r.Height);
            if (r.Right < bounds.Width) e.Graphics.FillRectangle(background, r.Right, r.Top, bounds.Width - r.Right, r.Height);
        }
        if (newFrame)
            images++;
        if (!Blit(e.Graphics, r))
        {
            e.Graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            e.Graphics.InterpolationMode = quality == 0
                ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor : System.Drawing.Drawing2D.InterpolationMode.Bilinear;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            if (rotation == 0)
                e.Graphics.DrawImage(frame, r);
            else
            {
                var corners = new[] { new Point(r.Left, r.Top), new Point(r.Right, r.Top), new Point(r.Right, r.Bottom),
                                      new Point(r.Left, r.Bottom) };
                e.Graphics.DrawImage(frame,
                                     new[] { corners[rotation], corners[(rotation + 1) % 4], corners[(rotation + 3) % 4] });
            }
            e.Graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;
        }
        if (editing || (showMarkers && quick.Count > 0))
            DrawQuick(e.Graphics, r);
        bool waiting = VideoDelayed(streamClock.ElapsedMilliseconds, System.Threading.Interlocked.Read(ref lastFrame));
        if (fullscreen || waiting || aiming)
        {
            var bar = new Rectangle(0, videoSurface.Height - 26, videoSurface.Width, 26);
            TextRenderer.DrawText(e.Graphics, (waiting ? "Esperando vídeo USB   ·   " : "") +
                                  videoBackend + " " + QualityLabels[quality] +
                                  (aiming ? "   ·   Liberar cursor: " + ShortcutLabel(aimKey) :
                                            "   ·   F10 Calidad   ·   F11 / Esc Salir"),
                                  Font, bar, Color.White, BackColor, TextFormatFlags.HorizontalCenter);
        }
    }
    internal static Point Hid(PointF p, Rectangle r, int turn)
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
            {
                bool pending = latestMove != null;
                latestMove = command;
                if (pending)
                    return;
            }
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

    [DllImport("winmm.dll")]
    static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")]
    static extern uint timeEndPeriod(uint period);

    void WriteCommands()
    {
        bool precise = IsWindows && timeBeginPeriod(1) == 0;
        long nextMove = 0;
        try
        {
            while (true)
            {
                string command;
                lock (inputLock)
                {
                    while (commands.Count == 0 && latestMove == null)
                        System.Threading.Monitor.Wait(inputLock);
                    // A high polling rate mouse can otherwise issue thousands of HID
                    // reports per second. Button transitions bypass this wait.
                    if (commands.Count == 0)
                    {
                        int remaining = (int)Math.Max(0L, nextMove - streamClock.ElapsedMilliseconds);
                        if (remaining > 0)
                        {
                            System.Threading.Monitor.Wait(inputLock, remaining);
                            continue;
                        }
                    }
                    if (commands.Count > 0)
                    {
                        command = commands.First.Value;
                        commands.RemoveFirst();
                    }
                    else
                    {
                        nextMove = streamClock.ElapsedMilliseconds + 8;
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
                if (precise) timeEndPeriod(1);
                inputClosed = true;
                commands.Clear();
                latestMove = null;
            }
        }
    }
    void Contact(Point p)
    {
        if (frame == null || message != null)
            return;
        Rectangle rect = VideoRect();
        if (rect.Contains(p) && SetContact(Keys.None, Hid(p, rect, rotation)))
            Capture = true;
    }

    // Complete snapshots allow both queues to discard obsolete moves without
    // losing another finger's position. Never coalesce a down or release.
    void Snapshot(string command, int release = -1)
    {
        var line = new System.Text.StringBuilder(command);
        for (int i = 0; i < owners.Length; i++)
            if (owners[i].HasValue)
                line.Append(' ').Append(i == release || release == -2 ? i : 192 + i)
                    .Append(' ').Append(positions[i].X).Append(' ').Append(positions[i].Y);
        Send(line.ToString(), command == "move");
    }

    bool SetContact(Keys owner, Point point, Point? stickTarget = null)
    {
        int slot = Array.IndexOf(owners, (Keys?)owner);
        bool move = slot >= 0;
        if (!move)
        {
            // Don't teleport the camera finger to the trigger on a click.
            int preferred = owner == Keys.LButton ? 3 : 2;
            slot = !owners[preferred].HasValue ? preferred : Array.IndexOf(owners, (Keys?)null);
            if (slot < 0)
                return false;
            owners[slot] = owner;
        }
        if (move && positions[slot] == point)
            return true;
        positions[slot] = point;
        if (stickTarget.HasValue)
        {
            Point end = stickTarget.Value;
            Snapshot("stick " + slot + " " + end.X + " " + end.Y);
            positions[slot] = end;
        }
        else
            Snapshot(move ? "move" : "frame");
        return true;
    }

    void Lift(Keys key)
    {
        int slot = Array.IndexOf(owners, (Keys?)key);
        if (slot < 0)
            return;
        Snapshot("frame", slot);
        owners[slot] = null;
        if (key == Keys.LButton && cursorLocked)
            clickFilter.Begin(streamClock.ElapsedMilliseconds);
        if (key == Aim) aimIdle.Stop();
        if (key == Walk) walkTimer.Stop();
        if (!Down(Keys.None) && !Down(Keys.LButton) && !Down(Keys.RButton) && !Down(Keys.MButton))
            Capture = false;
    }

    void Release()
    {
        aimToggleDown = false;
        walkKeyDown = false;
        movement.Clear();
        if (Array.Exists(owners, k => k.HasValue))
        {
            Snapshot("frame", -2);
            Array.Clear(owners, 0, owners.Length);
        }
        aimIdle.Stop();
        walkTimer.Stop();
        Capture = false;
        SetAim(false);
        if (pressed.Count != 0)
        {
            pressed.Clear();
            Send("keys");
        }
    }
    // Private window messages keep mapped gestures separate from physical mouse input.
    internal const int Press = 0x8051, MoveTouch = 0x8052, LiftTouch = 0x8053;
    [StructLayout(LayoutKind.Sequential)]
    struct MouseDevice
    {
        public ushort Page, Usage;
        public uint Flags;
        public IntPtr Window;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MousePacket
    {
        public uint Type, Size;
        public IntPtr Device, Param;
        public ushort Flags, Padding;
        public uint Buttons, RawButtons;
        public int X, Y;
        public uint Extra;
    }
    [DllImport("user32.dll")]
    static extern bool RegisterRawInputDevices(ref MouseDevice device, uint count, uint size);
    [DllImport("user32.dll")]
    static extern uint GetRawInputData(IntPtr handle, uint command, out MousePacket data, ref uint size, uint header);

    bool rawMouse;
    void UseRelativeMouse(bool enable)
    {
        if (!IsWindows || (!enable && !rawMouse))
            return;
        var device = new MouseDevice { Page = 1, Usage = 2, Window = enable ? Handle : IntPtr.Zero,
                                       Flags = enable ? 0u : 1u };
        rawMouse = RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf(typeof(MouseDevice))) && enable;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x00FF && rawMouse && cursorLocked) // WM_INPUT
        {
            MousePacket packet;
            uint size = (uint)Marshal.SizeOf(typeof(MousePacket));
            if (GetRawInputData(m.LParam, 0x10000003, out packet, ref size, (uint)(8 + 2 * IntPtr.Size)) != size ||
                packet.Type != 0 || (packet.Flags & 1) != 0)
                UseRelativeMouse(false);
            else if (packet.X != 0 || packet.Y != 0)
            {
                // RI_MOUSE_LEFT_BUTTON_DOWN / UP can include motion before WinForms
                // dispatches the corresponding button event.
                if ((packet.Buttons & 3) != 0 && quick.ContainsKey(Keys.LButton))
                    clickFilter.Begin(streamClock.ElapsedMilliseconds);
                AimDelta(packet.X, packet.Y);
            }
        }
        if ((editing || aiming || Array.Exists(owners, k => k.HasValue && k != Keys.None)) && m.Msg >= Press && m.Msg <= LiftTouch)
            return;
        if (m.Msg == LiftTouch)
        {
            Lift(Keys.None);
            return;
        }
        if (m.Msg == Press || m.Msg == MoveTouch)
        {
            int packed = m.LParam.ToInt32();
            if (Form.ActiveForm == this && !typing && (m.Msg == Press || Down(Keys.None)))
                Contact(new Point(packed & 65535, (packed >> 16) & 65535));
            return;
        }
        base.WndProc(ref m);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        Keys button = MouseKey(e.Button);
        if (editing)
        {
            if (target.HasValue && (button == Keys.RButton || button == Keys.MButton))
            {
                AssignTap(button);
                return;
            }
            Pick(e);
            return;
        }
        bool directPointer = !cursorLocked && quick.ContainsKey(Aim);
        if (mapActive && !typing && !directPointer &&
            button != Keys.None && quick.ContainsKey(button))
        {
            StartMapped(button);
            if (Down(button))
                Capture = true;
            return;
        }
        if (cursorLocked)
            return;
        if (e.Button == MouseButtons.Left &&
            frame != null && message == null && VideoRect().Contains(e.Location))
        {
            Contact(e.Location);
        }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (editing)
        {
            if (dragging != Keys.None && frame != null && e.Button == MouseButtons.Left)
            {
                quick[dragging] = Hid(Inside(e.Location, VideoRect()), VideoRect(), rotation);
                UpdateEditor();
                videoSurface.Invalidate();
            }
            return;
        }
        if (cursorLocked)
        {
            MoveAim(e.Location);
            return;
        }
        if (Down(Keys.None) && e.Button == MouseButtons.Left)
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
        Keys key = MouseKey(e.Button);
        if (key != Keys.None)
            Lift(key);
        if (e.Button == MouseButtons.Left)
            Lift(Keys.None);
    }

    static Keys MouseKey(MouseButtons button)
    {
        if (button == MouseButtons.Left) return Keys.LButton;
        if (button == MouseButtons.Right) return Keys.RButton;
        if (button == MouseButtons.Middle) return Keys.MButton;
        return Keys.None;
    }
    readonly Dictionary<Keys, Point> quick = new Dictionary<Keys, Point>();
    readonly Dictionary<Keys, int> markerSizes = new Dictionary<Keys, int>();
    readonly HashSet<Keys> movement = new HashSet<Keys>();
    long lastAimAt;
    readonly Timer aimIdle = new Timer { Interval = 32 };
    readonly Timer walkTimer = new Timer { Interval = 55 };
    readonly FlowLayoutPanel commandsBar = new FlowLayoutPanel();
    readonly Panel editorHost = new Panel();
    readonly FlowLayoutPanel editor = new FlowLayoutPanel();
    readonly FlowLayoutPanel properties = new FlowLayoutPanel();
    readonly NumericUpDown horizontal = new NumericUpDown(), vertical = new NumericUpDown();
    readonly Label editorHint = new Label(), selection = new Label();
    readonly Button mapButton = new Button(), cancelButton = new Button(), rebindButton = new Button(), removeButton = new Button();
    readonly FlowLayoutPanel cameraSettings = new FlowLayoutPanel();
    readonly CheckBox invertX = CameraOption("Invertir horizontal");
    readonly CheckBox invertY = CameraOption("Invertir vertical");
    readonly CheckBox dragFire = CameraOption("Girar desde disparo", true);

    static CheckBox CameraOption(string label, bool enabledByDefault = false)
    {
        return new CheckBox { Text = label, Checked = enabledByDefault, Width = 188, Height = 23,
                              ForeColor = EditorInk, Margin = new Padding(3, 1, 0, 1) };
    }
    readonly FlowLayoutPanel sizeSettings = new FlowLayoutPanel();
    readonly NumericUpDown markerSize = new NumericUpDown();
    readonly TrackBar markerSizeSlider = new TrackBar();
    readonly Button aimKeyButton = new Button();
    const Keys Joystick = Keys.F23, Aim = Keys.F2, Walk = Keys.F24;
    static readonly Color PanelColor = Color.FromArgb(24, 32, 47), ControlColor = Color.FromArgb(36, 49, 70),
                          AccentColor = Color.FromArgb(113, 221, 246),
                          EditorPaper = Color.FromArgb(246, 249, 248), EditorInk = Color.FromArgb(32, 37, 41),
                          EditorWine = Color.FromArgb(104, 20, 54);
    volatile bool editing;
    bool mapActive, showMarkers = true, aiming, cursorLocked, aimToggleDown;
    bool rotationReady, walkKeyDown;
    bool syncingMarkerSize, propertiesOpen;
    bool choosingShortcut;
    Point? target;
    Keys tool, dragging, selected, rebinding, pendingReplacement, assignmentKeyDown;
    Keys aimKey = Keys.X, walkKey = Keys.ShiftKey, aimReleaseDown;
    PointF aimPosition;
    bool continuedFireTurn;
    readonly ClickFilter clickFilter = new ClickFilter();

    internal sealed class ClickFilter
    {
        long until;
        Point pending;

        public void Reset()
        {
            until = 0;
            pending = Point.Empty;
        }

        public void Begin(long now)
        {
            until = now + 22;
            pending = Point.Empty;
        }

        public bool Accept(ref int x, ref int y, long now)
        {
            if (now < until)
            {
                pending.Offset(x, y);
                // Ignore switch vibration while preserving a deliberate slow drag.
                if (Math.Abs((long)pending.X) + Math.Abs((long)pending.Y) <= 2)
                    return false;
                x = pending.X;
                y = pending.Y;
            }
            Reset();
            return x != 0 || y != 0;
        }
    }
    string SourceOrientation => frame != null && frame.Width > frame.Height ? "horizontal" : "vertical";
    string MapFile => Path.Combine(Engine.Root, "teclas-usb-" + SourceOrientation + ".txt");
    string RotationFile => Path.Combine(Engine.Root, "visor-usb-giro-" + SourceOrientation + ".txt");

    void CreateEditor()
    {
        editorHost.Dock = DockStyle.Right;
        editorHost.Width = 238;
        editorHost.BackColor = EditorPaper;
        editor.Dock = DockStyle.Fill;
        editor.Padding = new Padding(12);
        editor.FlowDirection = FlowDirection.TopDown;
        editor.WrapContents = false;
        editor.AutoScroll = true;
        editor.BackColor = EditorPaper;
        editorHost.Controls.Add(editor);
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 43, Padding = new Padding(12, 3, 0, 0) };
        editorHost.Controls.Add(footer);
        var saveEditor = new Button();
        AddViewerButton(footer, new Button(), "Restablecer", RestoreEditor, 96);
        AddViewerButton(footer, saveEditor, "Guardar", () => QuickMode(false), 95);
        saveEditor.BackColor = EditorWine;
        saveEditor.ForeColor = Color.White;
        Controls.Add(editorHost);

        commandsBar.Dock = DockStyle.Top;
        commandsBar.Height = 42;
        commandsBar.WrapContents = true;
        commandsBar.AutoSize = true;
        commandsBar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        commandsBar.Padding = new Padding(6, 3, 0, 0);
        commandsBar.BackColor = PanelColor;
        Controls.Add(commandsBar);
        AddViewerButton(commandsBar, new Button(), "Girar · F6", RotateVideo, 105);
        AddViewerButton(commandsBar, mapButton, "Mapear · F5", () => QuickMode(false), 128);
        AddViewerButton(commandsBar, new Button(), "Sensibilidad", () =>
        {
            if (!editing)
                QuickMode(false);
            if (editing)
            {
                editor.ScrollControlIntoView(cameraSettings);
                UpdateEditor("Ajusta X e Y y pulsa Guardar o F5.");
            }
        }, 125);
        AddViewerButton(commandsBar, cancelButton, "Cancelar", () => QuickMode(true), 89);
        AddViewerButton(commandsBar, new Button(), "Pantalla completa · F11", ToggleFullscreen, 184);
        AddViewerButton(commandsBar, keysButton, "Ocultar teclas · F1", ToggleMarkers, 143);

        cameraSettings.Size = new Size(196, 282);
        cameraSettings.Margin = Padding.Empty;
        cameraSettings.Controls.Add(new Label { Text = "Sensibilidad del ratón", ForeColor = EditorWine,
                                                Width = 188, Height = 23 });
        AddSensitivity("Horizontal", horizontal, 0.43m);
        AddSensitivity("Vertical", vertical, 0.15m);
        cameraSettings.Controls.AddRange(new Control[] { invertX, invertY, dragFire });
        AddViewerButton(cameraSettings, new Button(), "Perfil 0,43 / 0,15", () =>
        {
            horizontal.Value = 0.43m;
            vertical.Value = 0.15m;
            UpdateEditor("Perfil aplicado. Guarda con F5.");
        }, 184);
        editor.Controls.Add(cameraSettings);
        AddEditorLabel(new Label(), "Agregar controles", 25, EditorInk, true);
        var tools = new FlowLayoutPanel { Width = 196, Height = 106, Margin = Padding.Empty };
        editor.Controls.Add(tools);
        AddToolButton(tools, "⊙", "Tecla", Keys.None);
        AddToolButton(tools, "✥", "WASD", Joystick);
        AddToolButton(tools, "◈", "Cámara", Aim);
        AddToolButton(tools, "⊕", "Disparo", Keys.LButton);
        AddToolButton(tools, "↟", "Caminar", Walk);
        AddEditorLabel(editorHint, "", 60, Color.FromArgb(80, 87, 91), false);
        properties.Name = "ControlProperties";
        properties.Width = 218;
        properties.Padding = new Padding(7);
        properties.FlowDirection = FlowDirection.TopDown;
        properties.WrapContents = false;
        properties.BackColor = EditorPaper;
        properties.BorderStyle = BorderStyle.FixedSingle;
        properties.AutoScroll = true;
        Controls.Add(properties);
        var propertiesHeader = new FlowLayoutPanel { Width = 194, Height = 30, Margin = Padding.Empty };
        propertiesHeader.Controls.Add(new Label { Text = "Propiedades", Width = 141, Height = 27, ForeColor = EditorWine,
                                                TextAlign = ContentAlignment.MiddleLeft });
        AddViewerButton(propertiesHeader, new Button(), "×", () =>
        {
            propertiesOpen = false;
            SelectTool(Keys.None);
        }, 35);
        properties.Controls.Add(propertiesHeader);
        selection.Width = 192;
        selection.Height = 46;
        selection.ForeColor = EditorInk;
        properties.Controls.Add(selection);
        AddViewerButton(properties, rebindButton, "Cambiar tecla", RebindSelected, 190);
        sizeSettings.Width = 192;
        sizeSettings.Height = 63;
        sizeSettings.Controls.Add(new Label { Text = "Tamaño (%)", ForeColor = EditorInk, AutoSize = true,
                                             Margin = new Padding(2, 7, 0, 0) });
        ConfigureNumber(markerSize, "Tamaño del control", 60, 200, 100, 0, 5);
        sizeSettings.Controls.Add(markerSize);
        markerSizeSlider.AccessibleName = "Deslizador de tamaño";
        markerSizeSlider.Minimum = 60;
        markerSizeSlider.Maximum = 200;
        markerSizeSlider.SmallChange = 5;
        markerSizeSlider.LargeChange = 20;
        markerSizeSlider.TickStyle = TickStyle.None;
        markerSizeSlider.AutoSize = false;
        markerSizeSlider.Size = new Size(176, 23);
        sizeSettings.Controls.Add(markerSizeSlider);
        markerSizeSlider.ValueChanged += (s, e) =>
        {
            if (!syncingMarkerSize)
                markerSize.Value = markerSizeSlider.Value;
        };
        markerSize.ValueChanged += (s, e) =>
        {
            if (syncingMarkerSize || !editing || !quick.ContainsKey(selected))
                return;
            markerSizes[selected] = (int)markerSize.Value;
            markerSizeSlider.Value = (int)markerSize.Value;
            videoSurface.Invalidate();
        };
        AddViewerButton(properties, aimKeyButton, "", ChooseShortcut, 190);
        properties.Controls.Add(sizeSettings);
        AddViewerButton(properties, removeButton, "Eliminar · Supr", () => RemoveControl(selected), 190);
        SetEditing(false);
        // Dock the command bar above the editor and the video.
        commandsBar.SendToBack();
        AllowDrop = true;
        videoSurface.AllowDrop = true;
        DragEventHandler dragOver = (s, e) =>
            e.Effect = editing && frame != null && message == null && e.Data.GetDataPresent(MappingDragFormat) &&
                       VideoRect().Contains(PointToClient(new Point(e.X, e.Y))) ? DragDropEffects.Copy : DragDropEffects.None;
        DragEventHandler dragDrop = (s, e) =>
        {
            int key;
            if (editing && frame != null && message == null &&
                int.TryParse(e.Data.GetData(MappingDragFormat) as string, out key) &&
                (key == (int)Keys.None || key == (int)Joystick || key == (int)Aim || key == (int)Keys.LButton ||
                 key == (int)Walk))
                PlaceControl((Keys)key, PointToClient(new Point(e.X, e.Y)));
        };
        DragOver += dragOver;
        videoSurface.DragOver += dragOver;
        DragDrop += dragDrop;
        videoSurface.DragDrop += dragDrop;
        aimIdle.Tick += (s, e) =>
        {
            if (streamClock.ElapsedMilliseconds - lastAimAt < 80)
                return;
            aimIdle.Stop();
            Lift(Aim);
        };
        walkTimer.Tick += (s, e) =>
        {
            walkTimer.Stop();
            Lift(Walk);
        };
    }

    readonly Button keysButton = new Button();

    void ToggleMarkers()
    {
        showMarkers = !showMarkers;
        keysButton.Text = showMarkers ? "Ocultar teclas · F1" : "Mostrar teclas · F1";
        videoSurface.Invalidate();
    }

    const string MappingDragFormat = "AlexMobile.USB.Control";
    void AddToolButton(FlowLayoutPanel tools, string glyph, string text, Keys key)
    {
        var button = new Button();
        bool dragged = false;
        Point start = Point.Empty;
        AddViewerButton(tools, button, glyph + "\n" + text, () => { if (!dragged) SelectTool(key); }, 59);
        button.AccessibleName = text;
        button.Height = 46;
        button.Font = new Font(Font.FontFamily, 9);
        button.MouseDown += (s, e) => { dragged = false; start = e.Location; };
        button.MouseMove += (s, e) =>
        {
            if (dragged || e.Button != MouseButtons.Left ||
                (Math.Abs(e.X - start.X) <= SystemInformation.DragSize.Width &&
                 Math.Abs(e.Y - start.Y) <= SystemInformation.DragSize.Height))
                return;
            dragged = true;
            button.DoDragDrop(new DataObject(MappingDragFormat, ((int)key).ToString(CultureInfo.InvariantCulture)),
                              DragDropEffects.Copy);
        };
    }

    void AddEditorLabel(Label label, string text, int height, Color color, bool heading)
    {
        label.Text = text;
        label.Width = 192;
        label.Height = height;
        label.ForeColor = color;
        if (heading)
            label.Font = new Font(Font, FontStyle.Bold);
        editor.Controls.Add(label);
    }

    void AddViewerButton(FlowLayoutPanel parent, Button button, string label, Action action, int width)
    {
        button.Text = label;
        button.Size = new Size(width, 33);
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        bool command = parent == commandsBar;
        button.BackColor = command ? ControlColor : Color.FromArgb(228, 236, 234);
        button.ForeColor = command ? Color.White : EditorWine;
        button.Click += (s, e) => { action(); videoSurface.Focus(); };
        parent.Controls.Add(button);
    }

    void AddSensitivity(string label, NumericUpDown input, decimal initial)
    {
        cameraSettings.Controls.Add(new Label { Text = label, ForeColor = EditorInk, AutoSize = true,
                                               Margin = new Padding(4, 6, 0, 0) });
        ConfigureNumber(input, "Sensibilidad " + label, 0.01m, 5m, initial, 2, 0.01m);
        input.Width = 78;
        cameraSettings.Controls.Add(input);
        var slider = new TrackBar {
            Minimum = 1, Maximum = 500, Value = (int)(initial * 100), TickStyle = TickStyle.None,
            AutoSize = false, Width = 182, Height = 24, SmallChange = 1, LargeChange = 10,
            AccessibleName = "Ajustar sensibilidad " + label
        };
        slider.ValueChanged += (s, e) => input.Value = slider.Value / 100m;
        input.ValueChanged += (s, e) => slider.Value = (int)Math.Round(input.Value * 100);
        cameraSettings.Controls.Add(slider);
        cameraSettings.SetFlowBreak(input, true);
        cameraSettings.SetFlowBreak(slider, true);
    }

    void ConfigureNumber(NumericUpDown input, string label, decimal minimum, decimal maximum, decimal initial,
                         int decimals, decimal increment)
    {
        input.AccessibleName = label;
        input.BackColor = Color.White;
        input.ForeColor = EditorInk;
        input.Minimum = minimum;
        input.Maximum = maximum;
        input.DecimalPlaces = decimals;
        input.Increment = increment;
        input.Width = 58;
        input.Value = initial;
    }

    void SelectTool(Keys selected)
    {
        tool = selected;
        target = null;
        rebinding = Keys.None;
        pendingReplacement = Keys.None;
        choosingShortcut = false;
        UpdateEditor();
        videoSurface.Invalidate();
    }

    void SetEditing(bool active)
    {
        SuspendLayout();
        commandsBar.SuspendLayout();
        editing = editorHost.Visible = cancelButton.Visible = active;
        keysButton.Visible = !active;
        dragging = selected = rebinding = Keys.None;
        propertiesOpen = false;
        Capture = false;
        mapButton.Text = editing ? "Guardar · F5" : "Mapear · F5";
        mapButton.BackColor = editing ? EditorWine : ControlColor;
        mapButton.ForeColor = Color.White;
        SelectTool(Keys.None);
        commandsBar.ResumeLayout(true);
        ResumeLayout(true);
        if (IsHandleCreated)
        {
            commandsBar.Refresh();
            if (active)
                editorHost.Refresh();
            videoSurface.Invalidate();
        }
    }

    void UpdateEditor(string hint = null)
    {
        Point point;
        bool hasSelection = quick.TryGetValue(selected, out point);
        selection.Text = hasSelection ? (selected == Walk ? "Caminar · " + ControlLabel(walkKey) :
                                         ControlLabel(selected)) : "Selecciona un control en el vídeo";
        if (hasSelection && frame != null)
        {
            var coords = Marker(point, new Rectangle(0, 0, 101, 101), rotation);
            selection.Text += "\nX " + coords.X + "%   Y " + coords.Y + "%";
        }
        rebindButton.Visible = CanTap(selected) || selected == Walk;
        removeButton.Visible = hasSelection;
        sizeSettings.Visible = hasSelection;
        syncingMarkerSize = true;
        markerSize.Value = MarkerScale(selected);
        markerSizeSlider.Value = (int)markerSize.Value;
        syncingMarkerSize = false;
        aimKeyButton.Visible = selected == Aim;
        aimKeyButton.Text = choosingShortcut ? "Pulsa una tecla…" : "Mostrar / ocultar · " + ShortcutLabel(aimKey);
        editorHint.Text = hint ?? (target.HasValue ? "Pulsa la tecla para asignar el toque."
                                   : tool != Keys.None ? "Haz clic en el centro de " + ControlLabel(tool) + "."
                                   : quick.ContainsKey(Joystick) ? "Alinea el punto celeste de WASD con el centro del joystick."
                                   : "Arrastra un control al juego. Selecciona su marca para editarla.");
        PositionProperties();
    }

    void PositionProperties()
    {
        bool visible = editing && propertiesOpen && frame != null && quick.ContainsKey(selected);
        properties.Visible = visible;
        if (!visible)
            return;
        var canvas = videoSurface.Bounds;
        var marker = Marker(quick[selected], VideoRect(), rotation);
        int margin = MarkerRadius(selected) + 22;
        int height = Math.Max(1, Math.Min(canvas.Height - 12, 252));
        int right = marker.X + margin;
        int left = marker.X - margin - properties.Width;
        int x = right + properties.Width <= canvas.Right - 6 ? right : left;
        int y = marker.Y - 45;
        if (x < canvas.Left + 6 && marker.Y + margin + height <= canvas.Bottom - 6)
        {
            x = marker.X - properties.Width / 2;
            y = marker.Y + margin;
        }
        else if (x < canvas.Left + 6 && marker.Y - margin - height >= canvas.Top + 6)
        {
            x = marker.X - properties.Width / 2;
            y = marker.Y - margin - height;
        }
        x = Math.Max(canvas.Left + 6, Math.Min(canvas.Right - properties.Width - 6, x));
        y = Math.Max(canvas.Top + 6, Math.Min(canvas.Bottom - height - 6, y));
        properties.SetBounds(x, y, properties.Width, height);
    }

    void RebindSelected()
    {
        if (CanTap(selected) || selected == Walk)
        {
            tool = Keys.None;
            rebinding = selected;
            pendingReplacement = Keys.None;
            target = quick[selected];
            UpdateEditor("Pulsa la nueva tecla.");
            videoSurface.Invalidate();
        }
    }

    void RemoveControl(Keys key)
    {
        if (!quick.Remove(key))
            return;
        if (selected == key)
            selected = Keys.None;
        markerSizes.Remove(key);
        if (dragging == key)
        {
            dragging = Keys.None;
            Capture = false;
        }
        SelectTool(Keys.None);
        UpdateEditor("Control eliminado. Pulsa Guardar para aplicar el cambio.");
    }

    void RestoreEditor()
    {
        try
        {
            LoadQuick();
            selected = Keys.None;
            propertiesOpen = false;
            SelectTool(Keys.None);
            UpdateEditor("Se restauró el mapa guardado.");
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            UpdateEditor("No se pudo leer el mapa guardado.");
        }
    }

    void ChooseShortcut()
    {
        bool start = !choosingShortcut;
        SelectTool(Keys.None);
        choosingShortcut = start;
        if (start)
            UpdateEditor("Pulsa la tecla para mostrar y ocultar el cursor.");
    }

    static string ShortcutLabel(Keys key)
    {
        if (key == Keys.Escape) return "Esc";
        if (key == Keys.Menu) return "Alt";
        return ControlLabel(key);
    }

    static bool CanToggleAimWith(Keys key) =>
        (CanTap(key) && key != Keys.RButton && key != Keys.MButton) || key == Keys.F2;

    static bool DirectionKey(Keys key)
    {
        return key == Keys.W || key == Keys.A || key == Keys.S || key == Keys.D;
    }

    static Keys OwnModifier(Keys key)
    {
        if (key == Keys.ControlKey) return Keys.Control;
        if (key == Keys.Menu) return Keys.Alt;
        if (key == Keys.ShiftKey) return Keys.Shift;
        return Keys.None;
    }

    Keys MappedTouch(Keys key)
    {
        if (quick.ContainsKey(Walk) && key == walkKey)
            return Walk;
        return CanTap(key) && quick.ContainsKey(key) ? key : Keys.None;
    }

    void AssignShortcut(Keys key)
    {
        if (!CanToggleAimWith(key) ||
            (key != Aim && quick.ContainsKey(key)) || (quick.ContainsKey(Walk) && key == walkKey) ||
            (quick.ContainsKey(Joystick) && DirectionKey(key)))
        {
            UpdateEditor("Tecla reservada o ya asignada. Pulsa otra tecla.");
            return;
        }
        aimKey = key;
        SelectTool(Keys.None);
        UpdateEditor(ShortcutLabel(key) + " asignada. Guarda para usarla en el juego.");
    }

    static Point Inside(Point p, Rectangle area)
    {
        return new Point(Math.Max(area.Left, Math.Min(area.Right - 1, p.X)),
                         Math.Max(area.Top, Math.Min(area.Bottom - 1, p.Y)));
    }

    internal static Point StickPoint(Point center, int x, int y, Rectangle area, int scale = 100)
    {
        double radius = Math.Min(area.Width, area.Height) * 0.10 * scale / 100;
        double length = Math.Max(1, Math.Sqrt(x * x + y * y));
        return Inside(new Point(center.X + (int)Math.Round(radius * x / length),
                                center.Y + (int)Math.Round(radius * y / length)), area);
    }

    void StartMapped(Keys key)
    {
        if (message != null || frame == null || Down(key))
            return;
        if (key == Keys.LButton && cursorLocked)
        {
            clickFilter.Begin(streamClock.ElapsedMilliseconds);
            continuedFireTurn = false;
            if (dragFire.Checked)
            {
                Lift(Aim);
                aimPosition = ExactMarker(quick[key], VideoRect(), rotation);
            }
        }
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
            Lift(Joystick);
            return;
        }
        Rectangle area = VideoRect();
        Point origin = quick[Joystick];
        Point targetPoint = Hid(StickPoint(Marker(origin, area, rotation), x, y, area, MarkerScale(Joystick)),
                                area, rotation);
        if (Down(Joystick))
            SetContact(Joystick, targetPoint);
        else
            SetContact(Joystick, origin, targetPoint);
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
        if (capture)
            Lift(Keys.None);
        clickFilter.Reset();
        UseRelativeMouse(capture);
        cursorLocked = capture;
        videoSurface.HidePointer = capture;
        if (capture)
        {
            Cursor.Hide();
            Cursor.Position = PointToScreen(CursorCenter());
            if (IsWindows)
                SetWindowsCursor(IntPtr.Zero);
        }
        else
        {
            Lift(Aim);
            Lift(Keys.LButton);
            Lift(Keys.RButton);
            Lift(Keys.MButton);
            Cursor.Show();
            if (IsWindows && ContainsFocus && videoSurface.Bounds.Contains(PointToClient(Cursor.Position)))
                SetWindowsCursor(videoSurface.Cursor.Handle);
        }
    }

    void SetAim(bool active)
    {
        aiming = active;
        LockAimCursor(active);
        videoSurface.Invalidate();
    }

    // Work in displayed coordinates so rotating the phone also rotates the two zones.
    internal static Rectangle CameraZone(Rectangle area, Point stick)
    {
        if (area.Width <= area.Height || area.Width < 10)
            return area;
        int width = area.Width * 47 / 100;
        int left = stick.X < area.Left + area.Width / 2 ? area.Right - width : area.Left;
        return new Rectangle(left, area.Top, width, area.Height);
    }

    Rectangle AimArea(Rectangle area)
    {
        Point stick;
        return quick.TryGetValue(Joystick, out stick) ? CameraZone(area, Marker(stick, area, rotation)) : area;
    }

    Point AimOrigin(Rectangle area, Rectangle zone)
    {
        Point saved = Marker(quick[Aim], area, rotation);
        var inner = Rectangle.Inflate(zone, -zone.Width / 8, -zone.Height / 8);
        if (inner.Contains(saved))
            return saved;
        // An older profile may have its camera marker over the movement pad.
        // Use the opposite side for this session without changing the saved profile.
        return new Point(zone.Left + zone.Width / 2, zone.Top + zone.Height / 2);
    }

    void MoveAim(Point mouse)
    {
        if (!cursorLocked || !aiming || frame == null || message != null)
            return;
        Point center = CursorCenter();
        if (mouse == center)
            return;
        // Raw input is already relative. Avoid generating synthetic cursor events
        // on every packet, especially with high polling rate mice.
        if (rawMouse && Math.Abs(mouse.X - center.X) < 64 && Math.Abs(mouse.Y - center.Y) < 64)
            return;
        Point screenCenter = PointToScreen(center);
        if (Cursor.Position == screenCenter)
            return; // Ignore queued synthetic moves after mouse capture changes.
        Cursor.Position = screenCenter;
        if (!rawMouse)
            AimDelta(mouse.X - center.X, mouse.Y - center.Y);
    }

    internal void AimDelta(int dx, int dy)
    {
        if (!cursorLocked || !aiming || frame == null || message != null)
            return;
        if (!clickFilter.Accept(ref dx, ref dy, streamClock.ElapsedMilliseconds))
            return;
        Rectangle area = VideoRect();
        bool firing = dragFire.Checked && Down(Keys.LButton) && !continuedFireTurn;
        Rectangle zone = AimArea(area);
        if (firing && !zone.Contains(Marker(quick[Keys.LButton], area, rotation)))
            zone = area;
        if (!firing && !Down(Aim))
        {
            Point origin = AimOrigin(area, zone);
            aimPosition = origin;
            if (!SetContact(Aim, Hid(origin, area, rotation)))
                return;
        }
        // Linear distance independent of frame size, event batching and polling rate.
        float scale = Math.Max(area.Width, area.Height) / 1200f;
        if (invertX.Checked) dx = -dx;
        if (invertY.Checked) dy = -dy;
        var next = new PointF(aimPosition.X + dx * scale * (float)horizontal.Value,
                              aimPosition.Y + dy * scale * (float)vertical.Value);
        PointF clipped = ClampAim(next, zone);
        if (firing)
        {
            aimPosition = clipped;
            SetContact(Keys.LButton, Hid(clipped, area, rotation));
            if (clipped == next)
                return;
            // Keep fire held. Transfer only the remaining motion to the camera.
            zone = AimArea(area);
        }
        else
            MoveContact(clipped, area);

        // Preserve travel across edges, including diagonal turns. Bound the work
        // for malformed or extreme raw mouse packets.
        for (int pass = 0; clipped != next && pass < 4; pass++)
        {
            float spillX = next.X - clipped.X, spillY = next.Y - clipped.Y;
            Lift(Aim);
            var origin = AimOrigin(area, zone);
            if (!SetContact(Aim, Hid(origin, area, rotation)))
                return;
            if (firing)
                continuedFireTurn = true;
            next = new PointF(origin.X + spillX, origin.Y + spillY);
            clipped = ClampAim(next, zone);
            MoveContact(clipped, area);
        }
        lastAimAt = streamClock.ElapsedMilliseconds;
        if (!aimIdle.Enabled)
            aimIdle.Start();
    }

    static PointF ClampAim(PointF p, Rectangle zone)
    {
        return new PointF(Math.Max(zone.Left, Math.Min(zone.Right - 1, p.X)),
                          Math.Max(zone.Top, Math.Min(zone.Bottom - 1, p.Y)));
    }

    void MoveContact(PointF point, Rectangle area)
    {
        aimPosition = point;
        Point contact = Hid(point, area, rotation);
        SetContact(Aim, contact);
    }

    internal static Point Marker(Point hid, Rectangle area, int turn)
    {
        return Point.Round(ExactMarker(hid, area, turn));
    }

    // Keep subpixel coordinates through the whole drag, including its first sample.
    internal static PointF ExactMarker(Point hid, Rectangle area, int turn)
    {
        int x = hid.X, y = hid.Y;
        for (int i = 0; i < turn; i++)
        {
            int t = x;
            x = 65535 - y;
            y = t;
        }
        return new PointF(area.Left + x * (area.Width - 1) / 65535f,
                          area.Top + y * (area.Height - 1) / 65535f);
    }
    static bool CanTap(Keys k)
    {
        return Usage(k) != 0 || k == Keys.ControlKey || k == Keys.Menu || k == Keys.Tab ||
               k == Keys.CapsLock || k == Keys.Insert || k == Keys.Home || k == Keys.End ||
               k == Keys.PageUp || k == Keys.PageDown || k == Keys.F1 || k == Keys.F3 ||
               k == Keys.RButton || k == Keys.MButton || (k >= Keys.OemSemicolon && k <= Keys.Oemtilde) ||
               (k >= Keys.OemOpenBrackets && k <= Keys.OemQuotes) || k == Keys.OemBackslash ||
               (k >= Keys.NumPad0 && k <= Keys.NumPad9) ||
               k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down;
    }
    void LoadQuick()
    {
        quick.Clear();
        markerSizes.Clear();
        aimKey = Keys.X;
        walkKey = Keys.ShiftKey;
        horizontal.Value = 0.43m;
        vertical.Value = 0.15m;
        invertX.Checked = invertY.Checked = false;
        dragFire.Checked = true;
        string path = FindPreviousMap();
        if (!File.Exists(path))
            return;
        string[] lines = File.ReadAllLines(path);
        bool modern = Array.Exists(lines, line => line.StartsWith("releaseKey,", StringComparison.Ordinal) ||
                                                 line.StartsWith("cursorKey,", StringComparison.Ordinal));
        foreach (string line in lines)
        {
            string[] p = line.Split(',');
            int k;
            ushort x, y;
            if (p.Length != 3 || !ushort.TryParse(p[1], out x) || !ushort.TryParse(p[2], out y))
                continue;
            if (p[0] == "axes" && x <= 3 && y <= 1)
            {
                invertX.Checked = (x & 1) != 0;
                invertY.Checked = (x & 2) != 0;
                dragFire.Checked = y == 1;
            }
            else if (p[0] == "sens" && x >= 1 && x <= 500 && y >= 1 && y <= 500)
            {
                horizontal.Value = x / 100m;
                vertical.Value = y / 100m;
            }
            else if (p[0] == "size" && y >= 60 && y <= 200)
                markerSizes[!modern && x == (int)Keys.F1 ? Joystick : (Keys)x] = y;
            else if (p[0] == "walkKey" && CanToggleAimWith((Keys)x) && x != (int)Aim)
                walkKey = (Keys)x;
            else if (p[0] == "cursorKey" && CanToggleAimWith((Keys)x))
                aimKey = (Keys)x;
            else if (int.TryParse(p[0], out k) && (CanTap((Keys)k) || k == (int)Joystick ||
                                                 k == (int)Aim || k == (int)Keys.LButton || k == (int)Walk))
                quick[!modern && k == (int)Keys.F1 ? Joystick : (Keys)k] = new Point(x, y);
        }
        // Preserve existing actions if an old profile already uses X.
        if ((aimKey != Aim && quick.ContainsKey(aimKey)) ||
            (quick.ContainsKey(Walk) && aimKey == walkKey) ||
            (quick.ContainsKey(Joystick) && DirectionKey(aimKey)))
            aimKey = Aim;
    }

    string FindPreviousMap()
    {
        if (File.Exists(MapFile))
            return MapFile;
        string prefix = Path.Combine(Engine.Root, "teclas-usb-" + SourceOrientation + "-");
        string previous = prefix + rotation + ".txt";
        if (File.Exists(previous))
            return previous;
        // Older versions divided the same source orientation into four files by the display rotation.
        DateTime latest = DateTime.MinValue;
        for (int turn = 0; turn < 4; turn++)
        {
            string candidate = prefix + turn + ".txt";
            if (!File.Exists(candidate))
                continue;
            DateTime written = File.GetLastWriteTimeUtc(candidate);
            if (written > latest)
            {
                latest = written;
                previous = candidate;
            }
        }
        return latest != DateTime.MinValue ? previous : Path.Combine(Engine.Root, "teclas-usb-" + rotation + ".txt");
    }
    void QuickMode(bool cancel)
    {
        if (!editing && (frame == null || message != null))
            return;
        if (editing && !cancel && (target.HasValue || choosingShortcut))
        {
            UpdateEditor(!choosingShortcut
                ? "Pulsa una tecla para terminar, o Esc para cancelar la asignación."
                : "Pulsa una tecla o vuelve a pulsar la opción para cancelar.");
            return;
        }
        Release();
        typing = false;
        try
        {
            if (editing && !cancel)
            {
                var lines = new List<string> { String.Format(CultureInfo.InvariantCulture, "sens,{0:0},{1:0}",
                                                             horizontal.Value * 100, vertical.Value * 100),
                                               "axes," + ((invertX.Checked ? 1 : 0) | (invertY.Checked ? 2 : 0)) +
                                                   "," + (dragFire.Checked ? 1 : 0),
                                               "cursorKey," + (int)aimKey + ",0",
                                               "walkKey," + (int)walkKey + ",0" };
                foreach (var kv in quick)
                {
                    lines.Add((int)kv.Key + "," + kv.Value.X + "," + kv.Value.Y);
                    int size = MarkerScale(kv.Key);
                    if (size != 100)
                        lines.Add("size," + (int)kv.Key + "," + size);
                }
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
            SetEditing(!editing);
            videoSurface.Focus();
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
        Point selectedPoint;
        if (e.Button == MouseButtons.Left && quick.TryGetValue(selected, out selectedPoint) &&
            DeleteBadge(Marker(selectedPoint, r, rotation), MarkerRadius(selected), r).Contains(e.Location))
        {
            RemoveControl(selected);
            return;
        }
        Keys near = Keys.None;
        double distance = Double.PositiveInfinity;
        foreach (var kv in quick)
        {
            Point p = Marker(kv.Value, r, rotation);
            int dx = p.X - e.X, dy = p.Y - e.Y;
            double candidate = (double)dx * dx + (double)dy * dy;
            int radius = MarkerRadius(kv.Key);
            if (candidate <= radius * radius && candidate < distance)
            {
                near = kv.Key;
                distance = candidate;
            }
        }
        if (e.Button == MouseButtons.Right)
        {
            RemoveControl(near);
            return;
        }
        else if (e.Button == MouseButtons.Left)
        {
            if (tool != Keys.None)
            {
                PlaceControl(tool, e.Location);
                return;
            }
            else if (near != Keys.None)
            {
                selected = dragging = near;
                propertiesOpen = true;
                Capture = true;
                SelectTool(Keys.None);
                if (e.Clicks >= 2 && (CanTap(near) || near == Walk))
                {
                    dragging = Keys.None;
                    Capture = false;
                    RebindSelected();
                }
            }
            else
            {
                PlaceControl(Keys.None, e.Location);
                return;
            }
        }
        UpdateEditor();
        videoSurface.Invalidate();
    }

    void PlaceControl(Keys key, Point location)
    {
        var area = VideoRect();
        if (!area.Contains(location))
            return;
        if (key == Walk && !quick.ContainsKey(Walk) &&
            (quick.ContainsKey(walkKey) || (quick.ContainsKey(Aim) && walkKey == aimKey) ||
             (quick.ContainsKey(Joystick) && DirectionKey(walkKey))))
        {
            if (quick.ContainsKey(Keys.CapsLock) || (quick.ContainsKey(Aim) &&
                aimKey == Keys.CapsLock))
            {
                UpdateEditor("Libera Mayús o Bloq Mayús para añadir Caminar.");
                return;
            }
            walkKey = Keys.CapsLock;
        }
        if ((key == Joystick && (quick.ContainsKey(Keys.W) || quick.ContainsKey(Keys.A) ||
                                 quick.ContainsKey(Keys.S) || quick.ContainsKey(Keys.D) ||
                                 (quick.ContainsKey(Walk) && DirectionKey(walkKey)) ||
                                 (quick.ContainsKey(Aim) && DirectionKey(aimKey)))) ||
            (key == Aim && ((aimKey != Aim && quick.ContainsKey(aimKey)) ||
                            (quick.ContainsKey(Joystick) && DirectionKey(aimKey)))))
        {
            UpdateEditor("Quita las teclas asignadas a " + ControlLabel(key) + " antes de añadir este control.");
            return;
        }
        selected = key;
        propertiesOpen = key != Keys.None;
        SelectTool(Keys.None);
        var point = Hid(location, area, rotation);
        if (key == Keys.None)
            target = point;
        else
            quick[key] = point;
        UpdateEditor();
        videoSurface.Invalidate();
    }

    void AssignTap(Keys key)
    {
        if (!target.HasValue)
            return;
        if (!CanTap(key))
        {
            pendingReplacement = Keys.None;
            UpdateEditor("Prueba Mayús, Ctrl, Tab, una flecha o el clic derecho o central.");
            return;
        }
        if (rebinding == Walk)
        {
            if (!CanToggleAimWith(key) || quick.ContainsKey(key) ||
                (quick.ContainsKey(Aim) && key == aimKey) ||
                (quick.ContainsKey(Joystick) && DirectionKey(key)))
            {
                UpdateEditor("Esa tecla no está disponible para Caminar.");
                return;
            }
            walkKey = key;
            SelectTool(Keys.None);
            return;
        }
        if (quick.ContainsKey(Walk) && key == walkKey)
        {
            UpdateEditor("Esa tecla está asignada a Caminar.");
            return;
        }
        if ((quick.ContainsKey(Aim) && key == aimKey) ||
            (quick.ContainsKey(Joystick) && DirectionKey(key)))
        {
            pendingReplacement = Keys.None;
            UpdateEditor("Esa tecla controla la cámara o WASD. Pulsa otra.");
            return;
        }
        bool alreadyAssigned = key != rebinding && quick.ContainsKey(key);
        if (alreadyAssigned && pendingReplacement != key)
        {
            pendingReplacement = key;
            UpdateEditor(ShortcutLabel(key) + " ya está asignada. Púlsala otra vez para " +
                         (rebinding == Keys.None ? "moverla aquí." : "intercambiar las dos teclas."));
            return;
        }
        if (rebinding != Keys.None)
        {
            int scale = MarkerScale(rebinding);
            if (alreadyAssigned)
            {
                quick[rebinding] = quick[key];
                markerSizes[rebinding] = MarkerScale(key);
            }
            else
            {
                markerSizes.Remove(rebinding);
                quick.Remove(rebinding);
            }
            markerSizes[key] = scale;
        }
        selected = key;
        propertiesOpen = true;
        quick[key] = target.Value;
        SelectTool(Keys.None);
        UpdateEditor(ShortcutLabel(key) + " asignada. Pulsa Guardar para usarla en el juego.");
    }
    static string ControlLabel(Keys key)
    {
        if (key == Joystick) return "WASD";
        if (key == Aim) return "Cámara";
        if (key == Walk) return "Caminar";
        if (key == Keys.LButton) return "Disparo";
        if (key == Keys.RButton) return "Clic der.";
        if (key == Keys.MButton) return "Clic medio";
        if (key == Keys.ShiftKey) return "Mayús";
        if (key == Keys.ControlKey) return "Ctrl";
        if (key == Keys.Menu) return "Alt";
        if (key == Keys.CapsLock) return "Bloq Mayús";
        if (key == Keys.Space) return "Esp";
        if (key == Keys.Enter) return "Intro";
        if (key == Keys.Left) return "←";
        if (key == Keys.Right) return "→";
        if (key == Keys.Up) return "↑";
        if (key == Keys.Down) return "↓";
        return key >= Keys.D0 && key <= Keys.D9 ? ((char)key).ToString() : key.ToString();
    }

    int MarkerScale(Keys key)
    {
        int scale;
        return markerSizes.TryGetValue(key, out scale) ? scale : 100;
    }

    int MarkerRadius(Keys key)
    {
        int size = key == Joystick || key == Keys.RButton || key == Keys.MButton ? 36 :
                   key == Walk || key == Keys.ShiftKey || key == Keys.ControlKey || key == Keys.CapsLock ? 29 :
                   key == Aim || key == Keys.LButton ? 23 : 17;
        return (size * MarkerScale(key) + 50) / 100;
    }

    static Rectangle DeleteBadge(Point point, int radius, Rectangle area)
    {
        const int side = 20;
        int x = point.X + radius - side / 2;
        if (x + side > area.Right)
            x = point.X - radius - side / 2;
        int y = point.Y - radius - side / 2;
        if (y < area.Top)
            y = point.Y + radius - side / 2;
        return new Rectangle(Math.Max(area.Left, Math.Min(area.Right - side, x)),
                             Math.Max(area.Top, Math.Min(area.Bottom - side, y)), side, side);
    }

    static void DrawMarkerKey(Graphics g, Font font, string key, Point center, int radius, Brush fill, Pen outline)
    {
        var circle = new Rectangle(center.X - radius, center.Y - radius, radius * 2, radius * 2);
        g.FillEllipse(fill, circle);
        g.DrawEllipse(outline, circle);
        TextRenderer.DrawText(g, key, font, circle, EditorInk, TextFormatFlags.HorizontalCenter |
                                                               TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    void DrawQuick(Graphics g, Rectangle r)
    {
        var state = g.Save();
        g.SetClip(r, System.Drawing.Drawing2D.CombineMode.Intersect);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var fill = new SolidBrush(Color.FromArgb(editing ? 245 : 205, 252, 253, 253)))
        using (var outline = new Pen(Color.FromArgb(205, 80, 86, 92)))
        using (var accent = new Pen(EditorWine, 2))
        foreach (var kv in quick)
        {
            Point p = !editing && kv.Key == Aim ? AimOrigin(r, AimArea(r)) : Marker(kv.Value, r, rotation);
            int radius = MarkerRadius(kv.Key);
            Pen edge = editing && kv.Key == selected ? accent : outline;
            Brush face = !editing && Down(kv.Key) ? Brushes.Turquoise : fill;
            if (kv.Key == Joystick)
            {
                g.DrawEllipse(edge, p.X - radius, p.Y - radius, radius * 2, radius * 2);
                if (editing)
                {
                    g.FillEllipse(Brushes.Black, p.X - 5, p.Y - 5, 10, 10);
                    g.FillEllipse(Brushes.Cyan, p.X - 3, p.Y - 3, 6, 6);
                }
                int offset = radius * 2 / 3, keyRadius = Math.Max(8, radius / 3);
                DrawMarkerKey(g, Font, "W", new Point(p.X, p.Y - offset), keyRadius, movement.Contains(Keys.W) ? Brushes.Turquoise : fill, outline);
                DrawMarkerKey(g, Font, "A", new Point(p.X - offset, p.Y), keyRadius, movement.Contains(Keys.A) ? Brushes.Turquoise : fill, outline);
                DrawMarkerKey(g, Font, "S", new Point(p.X, p.Y + offset), keyRadius, movement.Contains(Keys.S) ? Brushes.Turquoise : fill, outline);
                DrawMarkerKey(g, Font, "D", new Point(p.X + offset, p.Y), keyRadius, movement.Contains(Keys.D) ? Brushes.Turquoise : fill, outline);
            }
            else if (kv.Key == Aim || kv.Key == Keys.LButton)
            {
                DrawMarkerKey(g, Font, kv.Key == Aim ? ShortcutLabel(aimKey) : "Clic", p, radius, face, edge);
                g.DrawLine(edge, p.X - radius - 4, p.Y, p.X - radius + 4, p.Y);
                g.DrawLine(edge, p.X + radius - 4, p.Y, p.X + radius + 4, p.Y);
            }
            else
                DrawMarkerKey(g, Font, ControlLabel(kv.Key == Walk ? walkKey : kv.Key), p, radius, face, edge);
        }
        Point selectedPoint;
        if (editing && quick.TryGetValue(selected, out selectedPoint))
        {
            Rectangle badge = DeleteBadge(Marker(selectedPoint, r, rotation), MarkerRadius(selected), r);
            using (var background = new SolidBrush(EditorWine))
                g.FillEllipse(background, badge);
            TextRenderer.DrawText(g, "×", Font, badge, Color.White,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                      TextFormatFlags.NoPadding);
        }
        if (editing && target.HasValue)
        {
            Point p = Marker(target.Value, r, rotation);
            using (var pen = new Pen(AccentColor, 2)) g.DrawEllipse(pen, p.X - 19, p.Y - 19, 38, 38);
        }
        g.Restore(state);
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

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // These commands must also work when a mapping button or the sensitivity field has focus.
        Keys key = keyData & Keys.KeyCode;
        if (keyData == Keys.F6 || keyData == Keys.F5 || keyData == Keys.F10 || keyData == Keys.F11 ||
            (editing && (keyData == Keys.Delete || keyData == Keys.Escape ||
                         (target.HasValue && keyData == key) ||
                         (choosingShortcut && (key == Keys.Menu || keyData == key)))) ||
            (!editing && (key == aimReleaseDown || (aiming && key == Keys.Escape) ||
                          (mapActive && !typing && keyData == aimKey && quick.ContainsKey(Aim)))))
        {
            OnKeyDown(new KeyEventArgs(keyData));
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public bool PreFilterMessage(ref Message message)
    {
        const int keyDown = 0x0100, keyUp = 0x0101, systemKeyDown = 0x0104, systemKeyUp = 0x0105;
        bool down = message.Msg == keyDown || message.Msg == systemKeyDown;
        if ((!down && message.Msg != keyUp && message.Msg != systemKeyUp) || !ContainsFocus)
            return false;
        Control source = Control.FromChildHandle(message.HWnd);
        if (source != this && (source == null || !Contains(source)))
            return false;

        Keys key = (Keys)message.WParam.ToInt32() & Keys.KeyCode;
        Keys modifiers = ModifierKeys;
        if (key == assignmentKeyDown && key != Keys.None)
        {
            if (!down)
                assignmentKeyDown = Keys.None;
            return true;
        }
        if (editing && (target.HasValue || choosingShortcut))
        {
            if (!down || ((modifiers & ~OwnModifier(key) & (Keys.Control | Keys.Alt)) != 0) ||
                key == Keys.F5 || key == Keys.F6 || key == Keys.F10 || key == Keys.F11 || key == Keys.F12)
                return false;
            assignmentKeyDown = key;
            OnKeyDown(new KeyEventArgs(key | modifiers));
            return true;
        }

        Keys otherModifiers = modifiers & ~OwnModifier(key);
        bool cameraKey = !editing && !typing && mapActive && quick.ContainsKey(Aim) &&
                         ((key == aimKey && (!down || (otherModifiers & (Keys.Control | Keys.Alt)) == 0)) || key == aimReleaseDown ||
                          (aiming && (key == Keys.Escape || key == Keys.Menu)));
        bool direction = quick.ContainsKey(Joystick) && DirectionKey(key);
        bool mapped = !editing && !typing && mapActive && (direction || MappedTouch(key) != Keys.None) &&
                      (!down || (otherModifiers & (Keys.Control | Keys.Alt)) == 0);
        if (!cameraKey && !mapped)
            return false;
        var args = new KeyEventArgs(key | modifiers);
        if (down)
            OnKeyDown(args);
        else
            OnKeyUp(args);
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!editing && e.KeyCode != Keys.None &&
            (e.KeyCode == aimReleaseDown || (aiming && e.KeyCode == Keys.Escape)))
        {
            aimReleaseDown = e.KeyCode;
            Release();
            e.SuppressKeyPress = true;
            return;
        }
        if (e.KeyCode == Keys.F11 || (fullscreen && !editing && e.KeyCode == Keys.Escape))
        {
            ToggleFullscreen();
            return;
        }
        if (e.KeyCode == Keys.F10)
        {
            quality = (quality + 1) % QualityLabels.Length;
            videoSurface.Invalidate();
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
        if (e.KeyCode == Keys.F6)
        {
            RotateVideo();
            return;
        }
        if (editing)
        {
            if (choosingShortcut)
            {
                AssignShortcut(e.KeyCode);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete)
            {
                RemoveControl(selected);
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                if (target.HasValue || tool != Keys.None)
                    SelectTool(Keys.None);
                else
                    QuickMode(true);
            }
            else if (((e.Modifiers & ~OwnModifier(e.KeyCode)) & (Keys.Control | Keys.Alt)) == 0)
                AssignTap(e.KeyCode);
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
            videoSurface.Invalidate();
            return;
        }
        if (e.KeyCode == Keys.F1 && (!mapActive || (!quick.ContainsKey(Keys.F1) &&
            (!quick.ContainsKey(Aim) || aimKey != Keys.F1) && (!quick.ContainsKey(Walk) || walkKey != Keys.F1))))
        {
            ToggleMarkers();
            return;
        }
        if (e.KeyCode == Keys.F7)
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
            var mapped = MappedTouch(e.KeyCode);
            if (aiming && e.KeyCode == Keys.Menu && mapped == Keys.None)
                LockAimCursor(false);
            else if (quick.ContainsKey(Aim) && e.KeyCode == aimKey && (e.Modifiers & ~OwnModifier(e.KeyCode) & (Keys.Control | Keys.Alt)) == Keys.None)
            {
                if (!aimToggleDown)
                {
                    SetAim(!aiming);
                    UpdateJoystick();
                }
                aimToggleDown = true;
            }
            else if (!e.Alt && !e.Control && quick.ContainsKey(Joystick) &&
                     DirectionKey(e.KeyCode))
            {
                if (movement.Add(e.KeyCode))
                    UpdateJoystick();
            }
            else if (mapped != Keys.None && ((e.Modifiers & ~OwnModifier(e.KeyCode)) & (Keys.Control | Keys.Alt)) == 0)
            {
                if (mapped == Walk)
                {
                    if (!walkKeyDown)
                    {
                        walkKeyDown = true;
                        StartMapped(Walk);
                        if (Down(Walk))
                            walkTimer.Start();
                    }
                }
                else
                    StartMapped(mapped);
            }
        }
        base.OnKeyDown(e);
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == aimKey)
            aimToggleDown = false;
        if (e.KeyCode == aimReleaseDown)
            aimReleaseDown = Keys.None;
        if (e.KeyCode == Keys.Menu && aiming && frame != null)
            LockAimCursor(true);
        if (movement.Remove(e.KeyCode))
            UpdateJoystick();
        if (e.KeyCode == walkKey)
            walkKeyDown = false;
        if (CanTap(e.KeyCode))
            Lift(e.KeyCode);
        if (pressed.Remove(Usage(e.KeyCode)))
            Send("keys " + String.Join(" ", pressed));
        base.OnKeyUp(e);
    }
}
}
