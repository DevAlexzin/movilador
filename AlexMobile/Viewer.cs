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
    static extern int media_pcm(IntPtr decoder, [Out] byte[] pcm, int capacity);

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
                   "   |   F6 Girar   ·   F7 Audio   ·   F8 " + (typing ? "Juego" : "Escribir") + "   ·   F9 Inicio";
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
            worker.ErrorDataReceived += (s, e) =>
            {
                if (e.Data == "HID")
                    sound = "Control USB no disponible";
            };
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
    void ReadStream()
    {
        IntPtr video = IntPtr.Zero, audio = IntPtr.Zero;
        PcmOutput output = null;
        bool failedAudio = false;
        try
        {
            video = media_open(0);
            audio = media_open(1);
            if (video == IntPtr.Zero)
            {
                Report("No se pudo iniciar el decodificador HEVC incluido.");
                return;
            }
            var pipe = worker.StandardOutput.BaseStream;
            int failures = 0;
            while (!closing)
            {
                bool isAudio;
                byte[] data = Packet(pipe, out isAudio);
                int w, h;
                if (isAudio)
                {
                    if (muted || failedAudio)
                        continue;
                    if (audio == IntPtr.Zero || media_decode(audio, data, data.Length, out w, out h) <= 0)
                    {
                        sound = "Error de audio";
                        continue;
                    }
                    byte[] pcm = new byte[8192];
                    int bytes = media_pcm(audio, pcm, pcm.Length);
                    if (bytes <= 0)
                    {
                        sound = "Formato de audio no admitido";
                        continue;
                    }
                    Array.Resize(ref pcm, bytes);
                    try
                    {
                        if (output == null)
                            output = new PcmOutput(60);
                        output.Write(pcm);
                        sound = "Audio del PC";
                    }
                    catch (IOException)
                    {
                        failedAudio = true;
                        sound = "Revisa la salida de audio";
                    }
                    continue;
                }
                int result = media_decode(video, data, data.Length, out w, out h);
                if (result < 0)
                {
                    if (++failures == 1)
                        Send("refresh");
                    if (failures == 30)
                        Report("No se pudo decodificar el vídeo HEVC. Vuelve a conectar el iPhone.");
                    continue;
                }
                if (result == 0)
                    continue;
                failures = 0;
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
        catch (Exception)
        {
            Report("Se interrumpió la conexión USB.\nRevisa el cable, la confianza y el modo desarrollador.\nCierra " +
                   "este visor y vuelve a iniciar la transmisión.");
        }
        finally
        {
            output?.Dispose();
            media_close(video);
            media_close(audio);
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
        if (e.Button == MouseButtons.Left)
            Contact(e.Location);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (touching && e.Button == MouseButtons.Left)
            Contact(e.Location);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        Lift();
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
        if (e.KeyCode == Keys.F6)
        {
            Release();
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
        base.OnKeyDown(e);
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (pressed.Remove(Usage(e.KeyCode)))
            Send("keys " + String.Join(" ", pressed));
        base.OnKeyUp(e);
    }
}
}
