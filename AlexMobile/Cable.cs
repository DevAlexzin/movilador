using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

namespace AlexMobile
{
internal static class Cable
{
    public const string Folder = "ffmpeg-9.1-essentials_build";
    public const string Url = "https://github.com/GyanD/codexffmpeg/releases/download/9.1/" + Folder + ".zip";
    public const string PlayerHash = "b548206c6ecfef75675816c04eda3ca7414dea31ce02ddfc016fd804e0c6a897";
    public static string Player(string root)
    {
        return Path.Combine(root, Folder, "bin", "ffplay.exe");
    }
    public static byte[] Exact(Stream s, int size)
    {
        var data = new byte[size];
        for (int pos = 0; pos < size;)
        {
            int n = s.Read(data, pos, size - pos);
            if (n == 0)
                throw new EndOfStreamException("Transmisión USB finalizada.");
            pos += n;
        }
        return data;
    }
    internal static TcpClient Local()
    {
        var c = new TcpClient { NoDelay = true, ReceiveTimeout = 12000, SendTimeout = 3000 };
        try
        {
            c.Connect(IPAddress.Loopback, 27015);
            return c;
        }
        catch
        {
            c.Dispose();
            throw new IOException(
                "Inicia Apple Mobile Device Service. Comprueba la instalación de Apple Devices o iTunes.");
        }
    }
    internal static XmlDocument Plist(Stream stream, int id, ushort port = 9979)
    {
        var body = id < 0 ? "<string>ListDevices</string>"
                          : "<string>Connect</string><key>DeviceID</key><integer>" + id +
                                "</integer><key>PortNumber</key><integer>" +
                                (ushort)IPAddress.HostToNetworkOrder(unchecked((short)port)) + "</integer>";
        var data = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?><plist " +
            "version=\"1.0\"><dict><key>ClientVersionString</key><string>AlexMobile</" +
            "string><key>ProgName</key><string>AlexMobile</string><key>MessageType</key>" + body + "</dict></plist>");
        var w = new BinaryWriter(stream, Encoding.UTF8, true);
        w.Write(16 + data.Length);
        w.Write(1);
        w.Write(8);
        w.Write(id < 0 ? 1 : 2);
        w.Write(data);
        w.Flush();
        var h = Exact(stream, 16);
        int len = BitConverter.ToInt32(h, 0);
        if (len < 17 || len > 1048576 || BitConverter.ToInt32(h, 8) != 8)
            throw new InvalidDataException("Respuesta USB incorrecta.");
        var doc = new XmlDocument { XmlResolver = null };
        using (var reader =
                   XmlReader.Create(new MemoryStream(Exact(stream, len - 16)),
                                    new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null }))
            doc.Load(reader);
        return doc;
    }
    internal static int[] Devices(XmlDocument doc)
    {
        var ids = new List<int>();
        foreach (XmlNode d in doc.SelectNodes("/plist/dict/key[.='DeviceList']/following-sibling::*[1]/dict"))
        {
            var type = d.SelectSingleNode(".//key[.='ConnectionType']/following-sibling::*[1]");
            var id = d.SelectSingleNode("key[.='DeviceID']/following-sibling::*[1]");
            int n;
            if ((type == null || type.InnerText == "USB") && int.TryParse(id?.InnerText, out n) && n >= 0)
                ids.Add(n);
        }
        return ids.ToArray();
    }
    public static int[] Find()
    {
        using (var c = Local()) return Devices(Plist(c.GetStream(), -1));
    }
    public static TcpClient Connect()
    {
        var ids = Find();
        if (ids.Length != 1)
            throw new IOException("Conecta un solo iPhone por USB, desbloquéalo y acepta Confiar.");
        var c = Local();
        try
        {
            if (Plist(c.GetStream(), ids[0]).SelectSingleNode("//key[.='Number']/following-sibling::*[1]")?.InnerText !=
                "0")
                throw new IOException("Inicia Mirror Screen → LensLink Screen en el iPhone y vuelve a intentarlo.");
            return c;
        }
        catch
        {
            c.Dispose();
            throw;
        }
    }
    public static void Receive(Stream stream, Action<string> config, Action<byte[]> video, Action<byte[]> audio)
    {
        bool hello = false, ready = false, key = false;
        string codec = null;
        while (true)
        {
            var h = Exact(stream, 20);
            int n = IPAddress.NetworkToHostOrder(BitConverter.ToInt32(h, 16));
            if (Encoding.ASCII.GetString(h, 0, 4) != "OBSC" || h[4] != 1 || n < 0 || n > 16777216)
                throw new InvalidDataException("Trama de LensLink inválida.");
            var data = Exact(stream, n);
            if (h[5] == 1 || h[5] == 2)
            {
                var info =
                    new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(data));
                if (h[5] == 1)
                {
                    if (!info.ContainsKey("kind") || !Equals(info["kind"], "screen"))
                        throw new IOException("Selecciona la transmisión de pantalla en LensLink.");
                    hello = true;
                }
                else
                {
                    string next = (string)info["codec"];
                    if (!hello || (next != "h264" && next != "hevc") || (ready && codec != next))
                        throw new InvalidDataException("Reinicia la transmisión con H.264 o HEVC.");
                    if (!ready)
                        config(next);
                    codec = next;
                    ready = true;
                    key = false;
                }
            }
            else if (h[5] == 3 && ready)
            {
                key |= (h[7] & 1) != 0;
                if (key)
                    video(data);
            }
            else if (h[5] == 10 && hello && n > 0 && n % 4 == 0)
                audio(data);
        }
    }
    public static string Options(string codec)
    {
        return "-hide_banner -loglevel error -window_title Alex-Mobile-USB -autoexit -an -framedrop -sync ext -flags " +
               "low_delay -threads 1 -probesize 32 -analyzeduration 1 -framerate 60 -f " + codec + " -i pipe:0";
    }
}

// Retain unmanaged PCM until the Windows audio driver returns each header.
sealed class PcmOutput : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct Format
    {
        public ushort tag, channels;
        public uint rate, bytes;
        public ushort align, bits, extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header
    {
        public IntPtr data;
        public uint length, recorded;
        public IntPtr user;
        public uint flags, loops;
        public IntPtr next, reserved;
    }
    [DllImport("winmm.dll")]
    static extern int waveOutOpen(out IntPtr dev, uint id, ref Format f, IntPtr cb, IntPtr ctx, int flags);
    [DllImport("winmm.dll")]
    static extern int waveOutPrepareHeader(IntPtr dev, IntPtr p, int size);
    [DllImport("winmm.dll")]
    static extern int waveOutWrite(IntPtr dev, IntPtr p, int size);
    [DllImport("winmm.dll")]
    static extern int waveOutUnprepareHeader(IntPtr dev, IntPtr p, int size);
    [DllImport("winmm.dll")]
    static extern int waveOutReset(IntPtr dev);
    [DllImport("winmm.dll")]
    static extern int waveOutClose(IntPtr dev);
    IntPtr dev;
    readonly int size = Marshal.SizeOf(typeof(Header)), limit;
    int queued;
    readonly Queue<IntPtr> buffers = new Queue<IntPtr>();
    public PcmOutput(int ms)
    {
        limit = Math.Max(50, Math.Min(ms, 200)) * 192;
        var fmt = new Format { tag = 1, channels = 2, rate = 48000, bytes = 192000, align = 4, bits = 16 };
        if (waveOutOpen(out dev, uint.MaxValue, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0)
            throw new IOException("No se pudo abrir la salida de audio de Windows.");
    }
    void Collect()
    {
        while (buffers.Count > 0)
        {
            var p = buffers.Peek();
            var h = (Header)Marshal.PtrToStructure(p, typeof(Header));
            if ((h.flags & 1) == 0 || waveOutUnprepareHeader(dev, p, size) != 0)
                break;
            buffers.Dequeue();
            queued -= (int)h.length;
            Marshal.FreeHGlobal(p);
        }
    }
    public void Write(byte[] data) { Write(data,data.Length); }
    public void Write(byte[] data, int count)
    {
        if(count<=0 || count>data.Length || count%4!=0) throw new InvalidDataException("PCM estéreo no válido.");
        Collect();
        if (queued >= limit)
            return;
        var p = Marshal.AllocHGlobal(size + count);
        var h = new Header { data = IntPtr.Add(p, size), length = (uint)count };
        Marshal.StructureToPtr(h, p, false);
        Marshal.Copy(data, 0, h.data, count);
        if (waveOutPrepareHeader(dev, p, size) != 0 || waveOutWrite(dev, p, size) != 0)
        {
            waveOutUnprepareHeader(dev, p, size);
            Marshal.FreeHGlobal(p);
            throw new IOException("Error reproduciendo PCM.");
        }
        buffers.Enqueue(p);
        queued += count;
    }
    public void Dispose()
    {
        waveOutReset(dev);
        Collect();
        waveOutClose(dev);
    }
}
}

namespace AlexMobile
{
public partial class Dashboard
{
    TcpClient wire;
    Process player;
    string cableStatus = "Conecta un iPhone desbloqueado.";
    int received;
    void CablePage()
    {
        var a = Box(page, 0, 80, 772, 552);
        Txt(a, "Pantalla y sonido por USB", 20, 15, 720, 40, 22, true);
        Txt(a,
            "1   Instala Apple Devices o iTunes en el PC. Conecta un solo iPhone y acepta Confiar.\n2   En el iPhone " +
                "abre LensLink Camera y elige Mirror Screen → LensLink Screen.\n3   Pulsa Iniciar transmisión en el " +
                "móvil. En esta ventana inicia el receptor USB.",
            20, 65, 735, 103, 15, false, true);
        Btn(a, "App para iPhone", 20, 174, 200, () => Open("https://apps.apple.com/app/id6790673163"));
        Btn(a, "Preparar este PC", 233, 174, 207,
            () => Run(async () =>
                      {
                          var ids = await Task.Run(() => Cable.Find());
                          MessageBox.Show("Dispositivos USB de Apple detectados: " + ids.Length +
                                          ". Selecciona Instalar reproductor si falta FFplay.");
                      }));
        Btn(a, "Apple Devices", 455, 174, 200, () => Open("https://support.apple.com/es-es/118290"));
        Toggle(a, "Audio del iPhone", 20, 238, 270, prefs.Iphone.Sound, v => prefs.Iphone.Sound = v);
        Txt(a, "Búfer máximo (ms)", 333, 236, 190, 35, 15, true);
        Choice(a, 532, 238, 160, new object[] { 50, 80, 100, 150, 200 }, prefs.UsbBuffer,
               v =>
               {
                   prefs.UsbBuffer = (int)v;
                   Save();
               });
        Txt(a,
            "Transmisión experimental · Los ajustes se aplican al iniciar.\nUsa el icono de transmisión de iOS para " +
                "finalizar la emisión en el teléfono.",
            20, 280, 725, 65, 15, false, true);
        Txt(a, cableStatus, 20, 350, 720, 57, 15, true);
        progress = Add(a, new ProgressBar(), 20, 414, 720, 10);
        Btn(a,
            wire != null                             ? "Detener USB"
            : File.Exists(Cable.Player(Engine.Root)) ? "Iniciar USB"
                                                     : "Instalar reproductor",
            20, 446, 240, () => Run(StartCable), true);
        Btn(a, "Mapeador de iPhone", 274, 446, 232, () => SwitchMap(true));
        Btn(a, "Volver a iPhone", 521, 446, 200,
            () =>
            {
                if (!busy)
                {
                    tab = "iPhone";
                    Build();
                }
            });
        Txt(a, "Requiere Windows x64 y LensLink en el teléfono. LensLink solicita hasta 60 FPS.", 20, 499, 735, 37, 14,
            false, true);
    }
    void CloseCable()
    {
        wire?.Close();
        try
        {
            if (player != null && !player.HasExited)
                player.Kill();
        }
        catch (InvalidOperationException)
        {
        }
    }
    async Task StartCable()
    {
        if (wire != null)
        {
            CloseCable();
            return;
        }
        if (!Environment.Is64BitOperatingSystem)
            throw new Exception("El reproductor requiere Windows x64.");
        var exe = Cable.Player(Engine.Root);
        if (!File.Exists(exe))
        {
            if (MessageBox.Show("¿Descargar FFmpeg Essentials 9.1 de GyanD (114 MiB) para reproducir vídeo con " +
                                    "FFplay? Se verificará el SHA-256.",
                                "USB", MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;
            await Engine.Install(false,
                                 n =>
                                 {
                                     if (!progress.IsDisposed)
                                         progress.Value = Math.Max(0, Math.Min(n, 100));
                                 },
                                 cable: true);
            cableStatus = "Reproductor verificado. Inicia la emisión en el teléfono.";
            if (tab == "USB con audio")
                Build();
            return;
        }
        if (await Task.Run(() => Engine.Hash(exe)) != Cable.PlayerHash)
            throw new IOException("FFplay no pasó la verificación.");
        wire = await Task.Run(() => Cable.Connect());
        cableStatus = "Esperando la señal de LensLink…";
        received = 0;
        usbRate = null;
        countTime = clock.ElapsedMilliseconds;
        if (tab == "USB con audio")
            Build();
        ReceiveCable(wire, exe, prefs.Iphone.Sound, prefs.UsbBuffer);
    }
    async void ReceiveCable(TcpClient connection, string exe, bool sound, int ms)
    {
        Process proc = null;
        try
        {
            await Task.Run(() =>
                           {
                               PcmOutput audio = null;
                               try
                               {
                                   Cable.Receive(connection.GetStream(),
                                                 codec =>
                                                 {
                                                     proc =
                                                         Process.Start(new ProcessStartInfo(exe, Cable.Options(codec)) {
                                                             UseShellExecute = false, CreateNoWindow = true,
                                                             RedirectStandardInput = true,
                                                             WorkingDirectory = Path.GetDirectoryName(exe)
                                                         });
                                                     proc.Exited += (s, e) => connection.Close();
                                                     proc.EnableRaisingEvents = true;
                                                     Post(() =>
                                                          {
                                                              if (wire != connection)
                                                                  return;
                                                              player = proc;
                                                              cableStatus = "Recibiendo vídeo USB · " + codec.ToUpper();
                                                              if (tab == "USB con audio")
                                                                  Build();
                                                          });
                                                 },
                                                 data =>
                                                 {
                                                     proc.StandardInput.BaseStream.Write(data, 0, data.Length);
                                                     System.Threading.Interlocked.Increment(ref received);
                                                 },
                                                 data =>
                                                 {
                                                     if (!sound)
                                                         return;
                                                     try
                                                     {
                                                         if (audio == null)
                                                             audio = new PcmOutput(ms);
                                                         audio.Write(data);
                                                     }
                                                     catch (Exception e)
                                                     {
                                                         sound = false;
                                                         Post(() => Log(e.Message));
                                                     }
                                                 });
                               }
                               finally
                               {
                                   audio?.Dispose();
                               }
                           });
        }
        catch (Exception e)
        {
            if (!closed)
                Log("USB · " + e.Message);
        }
        finally
        {
            connection.Close();
            wire = null;
            if (proc != null)
            {
                try
                {
                    if (!proc.HasExited)
                        proc.Kill();
                }
                catch (InvalidOperationException)
                {
                }
                proc.Dispose();
            }
            player = null;
            Disarm();
            cableStatus = "Sesión finalizada. Consulta Registros para ver los detalles.";
            if (!closed && tab == "USB con audio")
                Build();
        }
    }
}
}
