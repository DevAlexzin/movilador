using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;

namespace AlexMobile
{
internal static class Direct
{
    public static readonly string DirectoryPath = Path.Combine(Engine.Root, "usb-1.5.6");
    static readonly string[] components = { "AlexUSB.exe", "AlexMedia.dll" };
    public static string ProgramPath(string dir)
    {
        return Path.Combine(dir, components[0]);
    }
    static Stream Resource(string name)
    {
        return typeof(Direct).Assembly.GetManifestResourceStream(name) ??
               throw new IOException("Falta un componente del motor USB. Reinstala Alex Mobile.");
    }
    public static bool Verified(string dir)
    {
        foreach (string name in components)
        {
            string file = Path.Combine(dir, name);
            if (!File.Exists(file))
                return false;
            using (var sha = System.Security.Cryptography.SHA256.Create()) using (
                var stream = Resource(name)) if (Engine.Hash(file) != BitConverter.ToString(sha.ComputeHash(stream))
                                                                          .Replace("-", "")
                                                                          .ToLowerInvariant()) return false;
        }
        return true;
    }
    public static void Prepare(string dir)
    {
        if (Verified(dir))
            return;
        Directory.CreateDirectory(dir);
        foreach (string name in components)
        {
            string target = Path.Combine(dir, name), temp = Path.Combine(dir, Guid.NewGuid().ToString("N"));
            try
            {
                using (var source = Resource(name)) using (
                    var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) source.CopyTo(file);
                if (File.Exists(target))
                    File.Replace(temp, target, null);
                else
                    File.Move(temp, target);
            }
            finally
            {
                File.Delete(temp);
            }
        }
        if (!Verified(dir))
            throw new IOException("Error al verificar el motor USB incluido.");
    }
    internal static string Value(Stream stream, string key)
    {
        var data = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict>" +
            "<key>Label</key><string>AlexMobile</string><key>Request</key><string>GetValue</string>" +
            "<key>Key</key><string>" + key + "</string></dict></plist>");
        var prefix = BitConverter.GetBytes(IPAddress.HostToNetworkOrder(data.Length));
        stream.Write(prefix, 0, 4);
        stream.Write(data, 0, data.Length);
        int n = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(Cable.Exact(stream, 4), 0));
        if (n < 1 || n > 65536)
            throw new InvalidDataException();
        var doc = new XmlDocument { XmlResolver = null };
        using (var xml = XmlReader.Create(
                   new MemoryStream(Cable.Exact(stream, n)),
                   new XmlReaderSettings { XmlResolver = null, DtdProcessing = DtdProcessing.Ignore })) doc.Load(xml);
        return doc.SelectSingleNode("/plist/dict/key[.='Value']/following-sibling::string[1]")?.InnerText;
    }
    public static string Describe(string model, string version, out bool allowed)
    {
        Version os;
        allowed = true;
        if (String.IsNullOrEmpty(model) || !Version.TryParse(version, out os))
            return "Apple USB detectado · Desbloquea y acepta Confiar";
        allowed = os.Major >= 27 && model.StartsWith("iPhone", StringComparison.Ordinal);
        var name = model == "iPhone15,4"   ? "iPhone 15"
                   : model == "iPhone15,5" ? "iPhone 15 Plus"
                   : model == "iPhone16,1" ? "iPhone 15 Pro"
                   : model == "iPhone16,2" ? "iPhone 15 Pro Max"
                                           : model;
        return name + "  ·  iOS " + os + (allowed ? "  ·  USB" : "  ·  Requiere iPhone con iOS 27+");
    }
    public static string Probe(out bool allowed)
    {
        allowed = false;
        int[] ids;
        try
        {
            ids = Cable.Find();
        }
        catch (IOException)
        {
            return "Revisa Dispositivos Apple y su servicio USB";
        }
        if (ids.Length != 1)
            return ids.Length == 0 ? "Esperando un iPhone por USB…" : "Conecta un solo iPhone por USB";
        using (var client = Cable.Local())
        {
            client.ReceiveTimeout = 2500;
            var s = client.GetStream();
            if (Cable.Plist(s, ids[0], 62078)
                    .SelectSingleNode("//key[.='Number']/following-sibling::*[1]")
                    ?.InnerText != "0")
                return "Desbloquea el iPhone y vuelve a conectarlo";
            return Describe(Value(s, "ProductType"), Value(s, "ProductVersion"), out allowed);
        }
    }
}
public partial class Dashboard
{
    readonly string linkDir = Direct.DirectoryPath;
    string usbState = "Buscando iPhone por USB…";
    bool usbAllowed, probing;
    Button prepareLink, launchLink;
    Label deviceLabel;
    Process link;
    string DirectStatus()
    {
        bool ready = File.Exists(Direct.ProgramPath(linkDir));
        if (prepareLink != null && !prepareLink.IsDisposed)
        {
            deviceLabel.Text = usbState;
            prepareLink.Enabled = Environment.Is64BitOperatingSystem && !busy && link == null;
            launchLink.Enabled = prepareLink.Enabled && usbAllowed;
            launchLink.Text = link == null ? "Iniciar transmisión" : "Motor abierto";
        }
        if (!Environment.Is64BitOperatingSystem)
            return "Requiere Windows x64";
        return link != null ? "Visor USB abierto"
               : busy       ? "Preparando…"
               : ready      ? "Motor preparado   ·   Windows x64"
                            : "Windows x64   /   iOS 27+";
    }
    async Task ProbePhone()
    {
        if (preview || closed || busy || probing)
            return;
        probing = true;
        bool ok = false;
        try
        {
            if (link == null)
                usbState = await Task.Run(() => Direct.Probe(out ok));
            else
            {
                int count = await Task.Run(() => Cable.Find().Length);
                usbState = count == 1 ? "Dispositivo Apple conectado por USB" : "Conecta un solo iPhone por USB";
            }
        }
        catch (Exception)
        {
            usbState = "Comprueba el cable y desbloquea el iPhone";
        }
        finally
        {
            usbAllowed = ok;
            probing = false;
            if (!closed && tab == "iPhone")
                RefreshState();
        }
    }
    void DirectPage()
    {
        var a = Box(page, 0, 82, 772, 247);
        Txt(a, "01    Preparar la conexión USB", 20, 12, 724, 36, 20, true);
        Txt(a,
            "Instala Dispositivos Apple en Windows. Conecta el iPhone con un cable de datos,\n" +
                "desbloquéalo y toca Confiar. En Ajustes → Privacidad y seguridad, activa el modo\n" +
                "desarrollador. Si se reinicia, confirma la activación y vuelve a desbloquearlo.",
            20, 53, 732, 77, 15, false, true);
        deviceLabel = Txt(a, usbState, 20, 134, 732, 32, 16, true);
        prepareLink = Btn(a, "Preparar esta PC", 20, 180, 216, () => Run(PrepareLink), true);
        Btn(a, "Dispositivos Apple", 250, 180, 207, () => Open("https://apps.microsoft.com/detail/9np83lwlpz9k"));
        progress = Add(a, new ProgressBar(), 20, 231, 732, 6);
        var b = Box(page, 0, 344, 772, 213);
        Txt(b, "02    Imagen, sonido y controles", 20, 12, 724, 36, 20, true);
        Txt(b,
            "El visor incluye HEVC y audio. Usa el ratón para tocar y deslizar sobre la pantalla.\n" +
                "F6 gira la imagen, F7 silencia, F8 activa la escritura y F9 vuelve al inicio del iPhone.\n" +
                "F5 abre el mapeador, F11 alterna pantalla completa y F12 prueba la GPU durante la transmisión.",
            20, 50, 734, 78, 15, false, true);
        launchLink = Btn(b, "Iniciar transmisión", 20, 150, 216, () => Run(StartLink), true);
        Btn(b, "Mapear teclas", 250, 150, 207,
            () =>
            {
                if (link == null)
                {
                    MessageBox.Show("Inicia la transmisión desde esta pantalla primero.");
                    return;
                }
                SwitchMap(true);
            });
        Btn(page, "Otras conexiones", 0, 579, 216,
            () =>
            {
                if (!busy)
                {
                    tab = "Otras conexiones";
                    Build();
                }
            });
        Txt(page, "AirPlay, iMirror y LensLink", 232, 579, 480, 38, 14, false, true);
        _ = ProbePhone();
    }
    async Task PrepareLink()
    {
        await Task.Run(() => Direct.Prepare(linkDir));
        progress.Value = 100;
        Log("Motor USB y decodificador FFmpeg verificados.");
    }
    async Task StartLink()
    {
        if (appleProcess != null || airProcess != null || player != null || armed || mirror != null)
            throw new IOException("Cierra los otros receptores y desactiva el mapeador primero.");
        if (!usbAllowed)
            throw new IOException(usbState);
        await PrepareLink();
        link = Process.Start(new ProcessStartInfo(
            Application.ExecutablePath, "--visor-usb") { WorkingDirectory = linkDir, UseShellExecute = false,
                                                        RedirectStandardError = true });
        if (link == null)
            throw new IOException("Windows no pudo abrir la ventana del visor USB.");
        if (iosMap)
        {
            shot?.Dispose();
            shot = null;
        }
        WatchLink(link);
    }
    async void WatchLink(Process session)
    {
        var diagnostic = session.StandardError.ReadToEndAsync();
        await Task.Run(() => session.WaitForExit());
        int exitCode = session.ExitCode;
        string detail = (await diagnostic).Trim();
        if (closed)
            return;
        Disarm();
        while (busy && !closed)
            await Task.Delay(100);
        if (closed)
            return;
        link = null;
        session.Dispose();
        captureWindow = IntPtr.Zero;
        if (iosMap)
        {
            shot?.Dispose();
            shot = null;
            iosMap = false;
        }
        if (tab == "Mapeador" || tab == "Cámara")
            Build();
        RefreshState();
        if (exitCode != 0)
        {
            string error = "El visor USB se cerró (Windows 0x" + exitCode.ToString("X8") + ").";
            if (detail.Length > 0)
                error += "\n" + detail;
            Error(new IOException(error));
        }
        await ProbePhone();
    }

    Profile AppleMap
    {
        get {
            return link == null ? prefs.Iphone : prefs.DirectMap;
        }
    }
    IntPtr captureWindow;
    [DllImport("user32.dll")]
    static extern bool GetClientRect(IntPtr hwnd, out Rectangle rect);
    [DllImport("user32.dll")]
    static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr keys, IntPtr pos);

    bool LinkWindow(IntPtr window)
    {
        uint pid;
        GetWindowThreadProcessId(window, out pid);
        return window != IntPtr.Zero && Owns(link, pid);
    }
    async Task<Bitmap> CaptureLink()
    {
        link.Refresh();
        var window = link.MainWindowHandle;
        if (!LinkWindow(window))
            throw new IOException("Abre el visor USB.");
        SetForegroundWindow(window);
        await Task.Delay(650);
        Rectangle area;
        Point origin = Point.Empty;
        if (!LinkWindow(window) || window != GetForegroundWindow() || !GetClientRect(window, out area) ||
            !ClientToScreen(window, ref origin) || area.Width < 100 || area.Height < 100 ||
            !SystemInformation.VirtualScreen.Contains(new Rectangle(origin, area.Size)))
            throw new IOException("Mantén el visor USB visible y sin minimizar al capturar.");
        var image = new Bitmap(area.Width, area.Height);
        try
        {
            using (var g = Graphics.FromImage(image)) g.CopyFromScreen(origin, Point.Empty, area.Size);
            captureWindow = window;
            Activate();
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }
    bool SameWindowSize()
    {
        Rectangle rect;
        return LinkWindow(captureWindow) && GetClientRect(captureWindow, out rect) &&
               rect.Size == new Size(prefs.DirectMap.Width, prefs.DirectMap.Height);
    }
    internal static Point[] Stroke(Binding b, Size size, int gain, PointF delta)
    {
        int x = (size.Width - 1) * b.X / 100, y = (size.Height - 1) * b.Y / 100;
        int d = Math.Min(size.Width, size.Height) * gain / 500;
        int dx = b.Action == "Vista" ? (int)delta.X : b.Action == "Derecha" ? d : b.Action == "Izquierda" ? -d : 0;
        int dy = b.Action == "Vista" ? (int)delta.Y : b.Action == "Abajo" ? d : b.Action == "Arriba" ? -d : 0;
        return new[] { new Point(x, y), new Point(Math.Max(0, Math.Min(size.Width - 1, x + dx)),
                                                  Math.Max(0, Math.Min(size.Height - 1, y + dy))) };
    }
    static void MouseEvent(IntPtr win, uint msg, Point p)
    {
        var pos = new IntPtr((p.Y << 16) | (p.X & 65535));
        if (!PostMessage(win, msg, msg == Viewer.LiftTouch ? IntPtr.Zero : new IntPtr(1), pos))
            throw new IOException("Windows rechazó el gesto.");
    }
    async Task LinkGesture(Binding b, PointF delta)
    {
        var win = captureWindow;
        if (win != GetForegroundWindow())
            return;
        if (!SameWindowSize())
            throw new IOException("Vuelve a capturar el juego tras cambiar la ventana.");
        var path = Stroke(b, iosSize, prefs.DirectMap.Gain, delta);
        Point current = path[0];
        MouseEvent(win, Viewer.Press, current);
        try
        {
            int steps = b.Action == "Toque" || b.Action == "Vista" ? 1 : 4;
            for (int i = 1; i <= steps; i++)
            {
                await Task.Delay(8);
                if (!armed || !LinkWindow(win) || win != GetForegroundWindow())
                    break;
                if (b.Action == "Toque")
                    break;
                current = new Point(path[0].X + (path[1].X - path[0].X) * i / steps,
                                    path[0].Y + (path[1].Y - path[0].Y) * i / steps);
                MouseEvent(win, Viewer.MoveTouch, current);
            }
        }
        finally
        {
            if (LinkWindow(win))
                MouseEvent(win, Viewer.LiftTouch, current);
        }
    }
}
}
