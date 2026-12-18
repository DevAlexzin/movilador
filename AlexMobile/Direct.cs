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
    public const string Folder = "iphone-link-5.1.0";
    public const string Url = "https://github.com/kelvindaniyar/iphone-link/releases/download/v5.1.0/iPhone-Link-Win64-Native-Rust-v5.1.0.zip";
    public static string ProgramPath(string dir) { return Path.Combine(dir, "iPhone Link.exe"); }
    public static bool Verified(string dir)
    {
        return File.Exists(ProgramPath(dir)) && File.Exists(Path.Combine(dir, "playfair.dll")) &&
            File.Exists(Path.Combine(dir, "zlaac.dll")) &&
            Engine.Hash(ProgramPath(dir)) == "ff71cc7362da9438dbb6ca13031e107f44ee841f48ec9d6063b9f7e0ae7cf388" &&
            Engine.Hash(Path.Combine(dir, "playfair.dll")) == "68979ebf8d8d5feefc3d4f11e6696142ccda2187f492d337aae12b16cf36457d" &&
            Engine.Hash(Path.Combine(dir, "zlaac.dll")) == "379ee551eb25ff32ace25ba2eecc8e0b23c1e9ef69f18805002d213f881e17fd";
    }
    public static void Extract(string zip, string root)
    {
        Engine.ExtractPackage(zip, root, "44cd9f7ac8ab0e6c1b1d6960a8ce87e20eb51f38fa60a499775f7ec03b42a958",
                              "", Folder, Verified);
    }
    internal static string Value(Stream stream, string key)
    {
        var data = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><plist version=\"1.0\"><dict>" +
            "<key>Label</key><string>AlexMobile</string><key>Request</key><string>GetValue</string>" +
            "<key>Key</key><string>" + key + "</string></dict></plist>");
        var prefix = BitConverter.GetBytes(IPAddress.HostToNetworkOrder(data.Length));
        stream.Write(prefix, 0, 4);
        stream.Write(data, 0, data.Length);
        int n = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(Cable.Exact(stream, 4), 0));
        if (n < 1 || n > 65536) throw new InvalidDataException();
        var doc = new XmlDocument { XmlResolver = null };
        using (var xml = XmlReader.Create(new MemoryStream(Cable.Exact(stream, n)),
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
        var name = model == "iPhone15,4" ? "iPhone 15" : model == "iPhone15,5" ? "iPhone 15 Plus" :
                   model == "iPhone16,1" ? "iPhone 15 Pro" : model == "iPhone16,2" ? "iPhone 15 Pro Max" : model;
        return name + "  ·  iOS " + os + (allowed ? "  ·  USB" : "  ·  Requiere iPhone con iOS 27+");
    }
    public static string Probe(out bool allowed)
    {
        allowed = false;
        int[] ids;
        try { ids = Cable.Find(); }
        catch (IOException) { return "Revisa Dispositivos Apple y su servicio USB"; }
        if (ids.Length != 1) return ids.Length == 0 ? "Esperando un iPhone por USB…" : "Conecta un solo iPhone por USB";
        using (var client = Cable.Local())
        {
            client.ReceiveTimeout = 2500;
            var s = client.GetStream();
            if (Cable.Plist(s, ids[0], 62078).SelectSingleNode("//key[.='Number']/following-sibling::*[1]")?.InnerText != "0")
                return "Desbloquea el iPhone y vuelve a conectarlo";
            return Describe(Value(s, "ProductType"), Value(s, "ProductVersion"), out allowed);
        }
    }
}
public partial class Dashboard
{
    readonly string linkDir = Path.Combine(Engine.Root, Direct.Folder);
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
            launchLink.Enabled = prepareLink.Enabled && ready && usbAllowed;
            launchLink.Text = link == null ? "Abrir iPhone Link" : "Motor abierto";
        }
        if (!Environment.Is64BitOperatingSystem) return "Requiere Windows x64";
        return link != null ? "iPhone Link abierto" : busy ? "Preparando…" :
               ready ? "Motor descargado   ·   Windows x64" : "Windows x64   /   iOS 27+";
    }
    async Task ProbePhone()
    {
        if (preview || closed || busy || probing) return;
        probing = true;
        bool ok = false;
        try
        {
            if (link == null) usbState = await Task.Run(() => Direct.Probe(out ok));
            else
            {
                int count = await Task.Run(() => Cable.Find().Length);
                usbState = count == 1 ? "Dispositivo Apple conectado por USB" : "Conecta un solo iPhone por USB";
            }
        }
        catch (Exception) { usbState = "Comprueba el cable y desbloquea el iPhone"; }
        finally
        {
            usbAllowed = ok;
            probing = false;
            if (!closed && tab == "iPhone") RefreshState();
        }
    }
    void DirectPage()
    {
        var a = Box(page, 0, 82, 772, 247);
        Txt(a, "01    Preparar la conexión USB", 20, 12, 724, 36, 20, true);
        Txt(a, "Instala Dispositivos Apple en Windows. Conecta el iPhone con un cable de datos,\n" +
            "desbloquéalo y toca Confiar. En Ajustes → Privacidad y seguridad, activa el modo\n" +
            "desarrollador. Si se reinicia, confirma la activación y vuelve a desbloquearlo.", 20, 53, 732, 77, 15, false, true);
        deviceLabel = Txt(a, usbState, 20, 134, 732, 32, 16, true);
        prepareLink = Btn(a, "Preparar esta PC", 20, 180, 216, () => Run(PrepareLink), true);
        Btn(a, "Dispositivos Apple", 250, 180, 207, () => Open("https://apps.microsoft.com/detail/9np83lwlpz9k"));
        progress = Add(a, new ProgressBar(), 20, 231, 732, 6);
        var b = Box(page, 0, 344, 772, 213);
        Txt(b, "02    Imagen, sonido y controles", 20, 12, 724, 36, 20, true);
        Txt(b, "En iPhone Link selecciona USB y la salida de audio del PC. Usa el ratón para tocar\n" +
            "y deslizar. Para asignar teclas, abre el juego y captura la ventana en el mapeador.\n" +
            "Hasta 60 FPS según el equipo. No requiere instalar apps en el teléfono.", 20, 50, 734, 78, 15, false, true);
        launchLink = Btn(b, "Abrir iPhone Link", 20, 150, 216, () => Run(StartLink), true);
        Btn(b, "Mapear teclas", 250, 150, 207, () => {
            if (link == null) { MessageBox.Show("Abre iPhone Link desde esta pantalla primero."); return; }
            SwitchMap(true);
        });
        Btn(page, "Otras conexiones", 0, 579, 216, () => { if (!busy) { tab = "Otras conexiones"; Build(); } });
        Txt(page, "AirPlay, iMirror y LensLink", 232, 579, 480, 38, 14, false, true);
        _ = ProbePhone();
    }
    async Task PrepareLink()
    {
        if (!await Task.Run(() => Direct.Verified(linkDir)))
        {
            if (MessageBox.Show(this, "¿Descargar iPhone Link 5.1.0 (11 MiB) desde GitHub? Es un motor externo de Kelvin Daniyar. " +
                "Incluye sincronización del portapapeles y transferencia de archivos en red local. " +
                "Revisa esas opciones antes de compartir datos. Alex Mobile verificará el SHA-256.",
                "Preparar esta PC", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            await Engine.Install(false, n => progress.Value = Math.Max(0, Math.Min(n, 100)), direct:true);
        }
        progress.Value = 100;
        Log("iPhone Link 5.1.0 verificado.");
    }
    async Task StartLink()
    {
        if (appleProcess != null || airProcess != null || player != null || armed || mirror != null)
            throw new IOException("Cierra los otros receptores y desactiva el mapeador primero.");
        bool ok = false;
        usbState = await Task.Run(() => Direct.Probe(out ok));
        usbAllowed = ok;
        if (!ok) throw new IOException(usbState);
        if (!await Task.Run(() => Direct.Verified(linkDir)))
            throw new IOException("El motor cambió. Pulsa Preparar esta PC para restaurar la versión verificada.");
        link = Process.Start(new ProcessStartInfo(Direct.ProgramPath(linkDir)) { WorkingDirectory = linkDir, UseShellExecute = false });
        if (iosMap)
        {
            shot?.Dispose();
            shot = null;
        }
        WatchLink(link);
    }
    async void WatchLink(Process session)
    {
        await Task.Run(() => session.WaitForExit());
        if (closed) return;
        Disarm();
        while (busy && !closed) await Task.Delay(100);
        if (closed) return;
        link = null;
        session.Dispose();
        captureWindow = IntPtr.Zero;
        if (iosMap)
        {
            shot?.Dispose();
            shot = null;
            iosMap = false;
        }
        if (tab == "Mapeador" || tab == "Cámara") Build();
        RefreshState();
        await ProbePhone();
    }

    Profile AppleMap { get { return link == null ? prefs.Iphone : prefs.DirectMap; } }
    IntPtr captureWindow;
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Rectangle rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr keys, IntPtr pos);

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
        if (!LinkWindow(window)) throw new IOException("Abre la ventana de iPhone Link.");
        SetForegroundWindow(window);
        await Task.Delay(650);
        Rectangle area;
        Point origin = Point.Empty;
        if (!LinkWindow(window) || window != GetForegroundWindow() || !GetClientRect(window, out area) ||
            !ClientToScreen(window, ref origin) || area.Width < 100 || area.Height < 100 ||
            !SystemInformation.VirtualScreen.Contains(new Rectangle(origin, area.Size)))
            throw new IOException("Mantén iPhone Link visible y sin minimizar al capturar.");
        var image = new Bitmap(area.Width, area.Height);
        try
        {
            using (var g = Graphics.FromImage(image)) g.CopyFromScreen(origin, Point.Empty, area.Size);
            captureWindow = window;
            Activate();
            return image;
        }
        catch { image.Dispose(); throw; }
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
        if (!PostMessage(win, msg, msg == 0x202 ? IntPtr.Zero : new IntPtr(1), pos))
            throw new IOException("Windows rechazó el gesto.");
    }
    async Task LinkGesture(Binding b, PointF delta)
    {
        var win = captureWindow;
        if (win != GetForegroundWindow()) return;
        if (!SameWindowSize()) throw new IOException("Vuelve a capturar el juego tras cambiar la ventana.");
        var path = Stroke(b, iosSize, prefs.DirectMap.Gain, delta);
        Point current = path[0];
        MouseEvent(win, 0x201, current);
        try
        {
            int steps = b.Action == "Toque" || b.Action == "Vista" ? 1 : 4;
            for (int i = 1; i <= steps; i++)
            {
                await Task.Delay(8);
                if (!armed || !LinkWindow(win) || win != GetForegroundWindow()) break;
                if (b.Action == "Toque") break;
                current = new Point(path[0].X + (path[1].X - path[0].X) * i / steps,
                                    path[0].Y + (path[1].Y - path[0].Y) * i / steps);
                MouseEvent(win, 0x200, current);
            }
        }
        finally { if (LinkWindow(win)) MouseEvent(win, 0x202, current); }
    }
}
}
