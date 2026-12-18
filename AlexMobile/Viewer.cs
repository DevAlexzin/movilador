using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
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
    static extern int sound_play(ref IntPtr player, IntPtr decoder);
    [DllImport("AlexMedia.dll")]
    static extern void sound_close(IntPtr player);

    readonly object sync = new object();
    readonly List<int> pressed = new List<int>();
    Process worker;
    Bitmap frame;
    volatile bool closing, muted;
    bool touching, typing, pending;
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

    public Viewer()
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
            int count = System.Threading.Interlocked.Exchange(ref images, 0);
            Text = "Alex Mobile   ·   USB   ·   " + count + " FPS   ·   " + (muted ? "Silencio" : sound) +
                   "   |   F5 Mapear   ·   F4 " + (mapActive ? "Pausar" : "Activar") +
                   "   ·   F6 Girar   ·   F7 Audio   ·   F8 " + (typing ? "Juego" : "Escribir") + "   ·   F9 Inicio";
        };
        Shown += (s, e) => Start();
        Deactivate += (s, e) => Release();
        MouseCaptureChanged += (s, e) =>
        {
            if (!Capture)
                Release();
        };
        FormClosing += (s, e) =>
        {
            Release();
            closing = true;
            titleTimer.Stop();
            Send("stop");
            lock (sync)
            {
                frame?.Dispose();
                frame = null;
            }
        };
    }

    void Start()
    {
        try
        {
            if (!Direct.Verified(Direct.DirectoryPath) ||
                LoadLibraryEx(Path.Combine(Direct.DirectoryPath, "AlexMedia.dll"), IntPtr.Zero, 0x900) == IntPtr.Zero)
                throw new IOException("Vuelve a preparar el motor USB desde Alex Mobile.");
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
            titleTimer.Start();
            Task.Run((Action)ReadStream);
        }
        catch (Exception)
        {
            Report("No se pudo abrir el motor USB. Pulsa Preparar esta PC y vuelve a intentarlo.");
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
                int w, h;
                int result = media_decode(video, data, data.Length, out w, out h);
                if (result < 0)
                {
                    if (++failures % 30 == 1)
                        Send("refresh");
                    if (failures == 30)
                        Report("No se pudo decodificar el vídeo HEVC. Vuelve a conectar el iPhone.");
                    continue;
                }
                if (result == 0)
                    continue;
                failures = 0;
                operation = "BITMAP";
                if (w <= 0 || h <= 0 || w > 8192 || h > 8192)
                    throw new InvalidDataException();
                lock (sync)
                {
                    if (closing)
                        break;
                    if (frame == null || w != frame.Width || h != frame.Height)
                    {
                        frame?.Dispose();
                        frame = new Bitmap(w, h, PixelFormat.Format32bppRgb);
                    }
                    var bits =
                        frame.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                    try
                    {
                        if (media_pixels(video, bits.Scan0, bits.Stride, w, h) == 0)
                            throw new InvalidDataException();
                    }
                    finally
                    {
                        frame.UnlockBits(bits);
                    }
                    if (!pending)
                    {
                        pending = true;
                        BeginInvoke((Action)(() =>
                                             {
                                                 message = null;
                                                 Invalidate();
                                             }));
                    }
                }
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
        return Dashboard.Fit(ClientSize, rotation % 2 == 0 ? frame.Size : new Size(frame.Height, frame.Width));
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        lock (sync)
        {
            if (message != null || frame == null)
            {
                pending = false;
                TextRenderer.DrawText(e.Graphics, message ?? "", Font, ClientRectangle, Color.White,
                                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                          TextFormatFlags.WordBreak);
                return;
            }
            var r = VideoRect();
            var corners = new[] { new Point(r.Left, r.Top), new Point(r.Right, r.Top), new Point(r.Right, r.Bottom),
                                  new Point(r.Left, r.Bottom) };
            e.Graphics.DrawImage(frame,
                                 new[] { corners[rotation], corners[(rotation + 1) % 4], corners[(rotation + 3) % 4] });
            if (editing)
                DrawQuick(e.Graphics, r);
            if (pending)
                System.Threading.Interlocked.Increment(ref images);
            pending = false;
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
    void Send(string command)
    {
        try
        {
            if (worker != null)
                lock (worker) worker.StandardInput.WriteLine(command);
        }
        catch (IOException)
        {
        }
        catch (InvalidOperationException)
        {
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
        touching = true;
        Capture = true;
        Send("down " + last.X + " " + last.Y);
    }
    void Lift()
    {
        if (!touching)
            return;
        held = Keys.None;
        touching = false;
        Send("up " + last.X + " " + last.Y);
        Capture = false;
    }
    void Release()
    {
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
        if ((editing || held != Keys.None) && m.Msg >= Press && m.Msg <= LiftTouch)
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
        if (held == Keys.None && e.Button == MouseButtons.Left)
            Contact(e.Location);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (held == Keys.None && touching && e.Button == MouseButtons.Left)
            Contact(e.Location);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (held == Keys.None)
            Lift();
    }
    readonly Dictionary<Keys, Point> quick = new Dictionary<Keys, Point>();
    bool editing, mapActive;
    Point? target;
    Keys held;
    string MapFile
    {
        get {
            return Path.Combine(Engine.Root, "teclas-usb-" + rotation + ".txt");
        }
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
        return Usage(k) != 0 && k != Keys.ShiftKey && k != Keys.Back;
    }
    void LoadQuick()
    {
        quick.Clear();
        if (!File.Exists(MapFile))
            return;
        foreach (string line in File.ReadLines(MapFile))
        {
            string[] p = line.Split(',');
            int k;
            ushort x, y;
            if (p.Length == 3 && int.TryParse(p[0], out k) && CanMap((Keys)k) && ushort.TryParse(p[1], out x) &&
                ushort.TryParse(p[2], out y))
                quick[(Keys)k] = new Point(x, y);
        }
    }
    void QuickMode(bool cancel)
    {
        Release();
        typing = false;
        try
        {
            if (editing && !cancel)
            {
                var lines = new List<string>();
                foreach (var kv in quick)
                    lines.Add((int)kv.Key + "," + kv.Value.X + "," + kv.Value.Y);
                Directory.CreateDirectory(Engine.Root);
                string temp = MapFile + ".tmp";
                File.WriteAllLines(temp, lines);
                if (File.Exists(MapFile))
                    File.Replace(temp, MapFile, null);
                else
                    File.Move(temp, MapFile);
                mapActive = quick.Count > 0;
            }
            else
                LoadQuick();
            editing = !editing;
            target = null;
            Invalidate();
        }
        catch (Exception)
        {
            MessageBox.Show(this, "No se pudo leer o guardar el mapa de teclas.", "Alex Mobile");
        }
    }
    void Pick(MouseEventArgs e)
    {
        lock (sync)
        {
            if (frame == null || message != null)
                return;
            Rectangle r = VideoRect();
            if (!r.Contains(e.Location))
                return;
            if (e.Button == MouseButtons.Right)
            {
                Keys remove = Keys.None;
                foreach (var kv in quick)
                {
                    Point p = Marker(kv.Value, r, rotation);
                    if (Math.Abs(p.X - e.X) <= 19 && Math.Abs(p.Y - e.Y) <= 19)
                    {
                        remove = kv.Key;
                        break;
                    }
                }
                quick.Remove(remove);
                target = null;
            }
            else if (e.Button == MouseButtons.Left)
                target = Hid(e.Location, r, rotation);
            Invalidate();
        }
    }
    void DrawQuick(Graphics g, Rectangle r)
    {
        foreach (var kv in quick)
        {
            Point p = Marker(kv.Value, r, rotation);
            var badge = new Rectangle(p.X - 19, p.Y - 19, 38, 38);
            g.FillEllipse(Brushes.Crimson, badge);
            g.DrawEllipse(Pens.White, badge);
            var label = kv.Key == Keys.Space ? "Esp"
                        : kv.Key == Keys.Enter
                            ? "Intro"
                            : ((int)kv.Key >= 48 && (int)kv.Key <= 57 ? ((char)kv.Key).ToString() : kv.Key.ToString());
            TextRenderer.DrawText(g, label, Font, badge, Color.White,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (target.HasValue)
        {
            Point p = Marker(target.Value, r, rotation);
            using (var pen = new Pen(Color.Gold, 3)) g.DrawEllipse(pen, p.X - 16, p.Y - 16, 32, 32);
        }
        var bar = new Rectangle(0, 0, ClientSize.Width, 30);
        using (var bg = new SolidBrush(Color.FromArgb(200, 15, 16, 22))) g.FillRectangle(bg, bar);
        TextRenderer.DrawText(g,
                              (target.HasValue ? "Pulsa una tecla" : "Clic en el botón del juego") +
                                  "   ·   Clic derecho borra   ·   F5 Guardar   ·   Esc Cancelar",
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
        if (e.KeyCode == Keys.F5)
        {
            QuickMode(false);
            return;
        }
        if (editing)
        {
            if (e.KeyCode == Keys.Escape)
                QuickMode(true);
            else if (target.HasValue && CanMap(e.KeyCode))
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
            if (mapActive)
                mapActive = false;
            else
            {
                QuickMode(false);
                if (editing && quick.Count > 0)
                {
                    editing = false;
                    mapActive = true;
                    Invalidate();
                }
            }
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
        else if (mapActive && !touching && message == null && !e.Control && !e.Alt && quick.ContainsKey(e.KeyCode))
        {
            held = e.KeyCode;
            touching = true;
            last = quick[held];
            Send("down " + last.X + " " + last.Y);
        }
        base.OnKeyDown(e);
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (held == e.KeyCode)
            Lift();
        if (pressed.Remove(Usage(e.KeyCode)))
            Send("keys " + String.Join(" ", pressed));
        base.OnKeyUp(e);
    }
}
}
