using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Serialization;

namespace AlexMobile
{
public class Binding
{
    public int Radius = 18;
    public string Key = "Q", Action = "Toque";
    public int X = 50, Y = 50;
    public override string ToString()
    {
        return Key + "    ·    " + Action + "    (" + X + "%, " + Y + "%)";
    }
    public string Input(int width, int height, int gain)
    {
        if (width < 1 || height < 1)
            throw new ArgumentException("Captura la pantalla del móvil primero.");
        int x = (width - 1) * X / 100, y = (height - 1) * Y / 100;
        int dist = Math.Min(width, height) * gain / 500;
        int dx = Action == "Derecha" ? dist : Action == "Izquierda" ? -dist : 0;
        int dy = Action == "Abajo" ? dist : Action == "Arriba" ? -dist : 0;
        var xy = x + " " + y;
        return Action == "Toque" ? "shell input tap " + xy
                                 : "shell input swipe " + xy + " " + Math.Min(width - 1, Math.Max(0, x + dx)) + " " +
                                       Math.Min(height - 1, Math.Max(0, y + dy)) + " 160";
    }
}
public class Profile
{
    public string Name = "Predeterminado", Codec = "h264";
    public CameraOptions Camera = new CameraOptions();
    public int BufferMs = 50;
    public int Fps = 60, Size = 1080, Rate = 8, Gain = 100, Width, Height;
    public bool Sound = true, Full, Awake = true, ScreenOff, Keyboard, Mouse, Map;
    public List<Binding> Keys = new List<Binding>();
    public override string ToString()
    {
        return Name;
    }
    public Profile Clone(string name)
    {
        var copy = (Profile)MemberwiseClone();
        copy.Name = name;
        copy.Camera = Camera.Copy();
        copy.Keys =
            Keys.Select(k => new Binding { Key = k.Key, X = k.X, Y = k.Y, Action = k.Action, Radius = k.Radius })
                .ToList();
        return copy;
    }
    public static Profile Fast()
    {
        return new Profile { Name = "USB · 120 FPS", Fps = 120,    Size = 1280, Rate = 12,
                             BufferMs = 20,          Sound = true, Full = true };
    }
    public string Arguments(string id)
    {
        if (!Engine.Serial(id) || !new[] { "h264", "h265", "av1" }.Contains(Codec))
            throw new ArgumentException("Dispositivo o códec no válido.");
        return "--serial=" + id + " --window-title=Alex-Mobile --print-fps --video-buffer=0 --max-fps=" + Fps +
               " --max-size=" + Size + " --video-bit-rate=" + Rate + "M --video-codec=" + Codec +
               (Sound ? " --audio-buffer=" + Math.Max(10, Math.Min(200, BufferMs)) : " --no-audio") +
               (Full ? " --fullscreen" : "") + (Awake ? " --stay-awake" : "") +
               (ScreenOff ? " --turn-screen-off" : "") +
               (Map        ? " --keyboard=disabled"
                : Keyboard ? " --keyboard=uhid"
                           : "") +
               (Map && Camera.Enabled ? " --mouse=disabled"
                : Mouse               ? " --mouse=uhid"
                                      : "");
    }
}
public class Preferences
{
    public List<Profile> Profiles = new List<Profile>();
    public int Index;
    public bool Light, X86;
    public int UsbBuffer = 50;
    public Profile DirectMap = new Profile { Name = "USB · iOS 27" };
    public Profile Iphone =
        new Profile { Name = "iPhone", Camera = new CameraOptions { Hold = "Ctrl der" }, Fps = 120, Size = 1280 };
    public bool AutoGpu = true, ShowFps = true;
    public static Preferences Load(string path)
    {
        if (!File.Exists(path))
            return Defaults();
        using (var stream = File.OpenRead(path))
        {
            var p = (Preferences) new XmlSerializer(typeof(Preferences)).Deserialize(stream);
            if (p.Profiles.Count == 0)
                return Defaults();
            if (p.Index < 0 || p.Index >= p.Profiles.Count)
                p.Index = 0;
            return p;
        }
    }
    public static Preferences Defaults()
    {
        return new Preferences { Profiles = new List<Profile> {
            new Profile(), new Profile { Name = "Competitivo", Size = 720, Fps = 90, Sound = false },
            new Profile { Name = "Alta calidad", Size = 1920, Rate = 16 }
        } };
    }
    public void Save(string path)
    {
        var tmp = path + ".tmp";
        using (var f = File.Create(tmp)) new XmlSerializer(typeof(Preferences)).Serialize(f, this);
        if (File.Exists(path))
            File.Replace(tmp, path, null);
        else
            File.Move(tmp, path);
    }
}
public class Device
{
    public string Id, State, Model;
    public override string ToString()
    {
        return Model + "  ·  " + Id +
               (State == "device"         ? ""
                : State == "unauthorized" ? "  ·  Autoriza el USB"
                                          : "  ·  " + State);
    }
}
public static class Engine
{
    public static readonly string Root = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DevAlexzin", "AlexMobile");
    public static string Folder(bool x86)
    {
        return "scrcpy-win" + (x86 ? "32" : "64") + "-v5.1";
    }
    public static string Tools(bool x86)
    {
        return Path.Combine(Root, Folder(x86));
    }
    public static bool Ready(string dir)
    {
        return new[] { "adb.exe", "scrcpy.exe", "scrcpy-server", "SDL3.dll" }.All(
            n => File.Exists(Path.Combine(dir, n)));
    }
    public static bool Serial(string id)
    {
        return id != null && Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9_.:\-]{0,180}\z");
    }
    public static bool Endpoint(string address)
    {
        IPAddress ip;
        int port;
        var pair = address.Split(':');
        return pair.Length == 2 && pair[0].Split('.').Length == 4 && IPAddress.TryParse(pair[0], out ip) &&
               ip.ToString() == pair[0] && Regex.IsMatch(pair[1], @"\A[0-9]{1,5}\z") &&
               int.TryParse(pair[1], out port) && port >= 1 && port <= 65535;
    }
    public static List<Device> Parse(string text)
    {
        var result = new List<Device>();
        foreach (string line in text.Split('\n'))
        {
            var parts = Regex.Split(line.Trim(), @"\s+");
            if (parts.Length < 2 || !Serial(parts[0]) ||
                !new[] { "device", "unauthorized", "offline" }.Contains(parts[1]))
                continue;
            var model = parts.FirstOrDefault(x => x.StartsWith("model:"));
            result.Add(new Device { Id = parts[0], State = parts[1],
                                    Model = model == null ? "Android" : model.Substring(6).Replace('_', ' ') });
        }
        return result;
    }
    public static string Hash(string file)
    {
        using (var sha = SHA256.Create()) using (var f = File.OpenRead(file)) return BitConverter
            .ToString(sha.ComputeHash(f))
            .Replace("-", "")
            .ToLowerInvariant();
    }
    public static void Extract(string zip, string root, bool x86)
    {
        string expected = x86 ? "cc2a110e7caa93f32aa2c9a0cc2d5e8158fabfb07e30e38a276f04839986b641"
                              : "c605b06a5875f54dcceecc499dcee0eca0e3102ecfacf738660c12dbcbdc78d4";
        ExtractPackage(zip, root, expected, Folder(x86), Folder(x86), Ready);
    }
    public const string AppleUrl = "https://github.com/phh235/iphone-mirror-windows/releases/download/" +
                                   "v0.1.0-preview.1/iMirror-v0.1.0-windows-x64.zip";
    public const string AppleFolder = "iMirror-0.1.0-preview.1";
    public static bool AppleReady(string path)
    {
        return new[] { "iMirror.exe", "iPhoneMirror.UsbConfigurationSwitch.exe", "AirPlay/UxPlay.exe" }.All(
            f => File.Exists(Path.Combine(path, f)));
    }
    public static void ExtractApple(string zip, string root)
    {
        ExtractPackage(zip, root, "258e66df2c3202652b3e633bc46ded7fbb6a5556ea8b51bbe190e8f029a91533", "iMirror",
                       AppleFolder, AppleReady);
    }
    public const string AirFolder = "UxPlay-2.0.0.1736";
    public const string AirUrl =
        "https://github.com/leapbtw/uxplay-windows/releases/download/2.0.0.1736/uxplay-windows.zip";
    public static bool AirReady(string path)
    {
        return new[] { "uxplay-windows.exe", "mDNSResponder.exe", "lib/gstreamer-1.0/libgstwasapi2.dll" }.All(
            f => File.Exists(Path.Combine(path, f)));
    }
    public static void ExtractAir(string zip, string root)
    {
        ExtractPackage(zip, root, "9d3a51c15fc9db857351195e7eb7bbb21700d9ae25d936a54bcf8536b62cca18", "", AirFolder,
                       AirReady);
    }
    public static void ExtractCable(string zip, string root)
    {
        ExtractPackage(zip, root, "b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd", Cable.Folder,
                       Cable.Folder, d => Hash(Path.Combine(d, "bin", "ffplay.exe")) == Cable.PlayerHash);
    }
    public static void ExtractPackage(string zip, string root, string expected, string source, string target,
                                      Func<string, bool> ready)
    {
        if (Hash(zip) != expected)
            throw new InvalidDataException("La verificación SHA-256 del motor falló.");
        var tmp = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            ZipFile.ExtractToDirectory(zip, tmp);
            string src = source == "" ? tmp : Path.Combine(tmp, source), dst = Path.Combine(root, target);
            if (!ready(src))
                throw new InvalidDataException("El paquete está incompleto.");
            if (Directory.Exists(dst))
                Directory.Move(dst, dst + ".old-" + Guid.NewGuid().ToString("N"));
            Directory.Move(src, dst);
        }
        finally
        {
            if (Directory.Exists(tmp))
                Directory.Delete(tmp, true);
        }
    }
    public static async Task Install(bool x86, Action<int> report, bool apple = false, bool air = false,
                                     bool cable = false, bool direct = false)
    {
        string zip = Path.Combine(Root, Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using (var client = new WebClient())
            {
                client.DownloadProgressChanged += (s, e) => report(e.ProgressPercentage);
                await client.DownloadFileTaskAsync(
                    new Uri(direct ? Direct.Url
                            : cable   ? Cable.Url
                            : air   ? AirUrl
                            : apple ? AppleUrl
                                    : "https://github.com/Genymobile/scrcpy/releases/download/v5.1/" + Folder(x86) +
                                          ".zip"),
                    zip);
            }
            await Task.Run(() =>
                           {
                               if (direct)
                                   Direct.Extract(zip, Root);
                               else if (cable)
                                   ExtractCable(zip, Root);
                               else if (air)
                                   ExtractAir(zip, Root);
                               else if (apple)
                                   ExtractApple(zip, Root);
                               else
                                   Extract(zip, Root, x86);
                           });
        }
        finally
        {
            File.Delete(zip);
        }
    }
    public static ProcessStartInfo StartInfo(string dir, string file, string args)
    {
        var p = new ProcessStartInfo(Path.Combine(dir, file),
                                     args) { WorkingDirectory = dir, CreateNoWindow = true, UseShellExecute = false,
                                             RedirectStandardError = true, RedirectStandardOutput = true };
        p.EnvironmentVariables["ADB"] = Path.Combine(dir, "adb.exe");
        return p;
    }
    public static Task<byte[]> Adb(string dir, string args, string pin = null)
    {
        return Task.Run(async () =>
                        {
                            var info = StartInfo(dir, "adb.exe", args);
                            info.RedirectStandardInput = pin != null;
                            using (var proc = Process.Start(info)) using (var buf = new MemoryStream())
                            {
                                if (pin != null)
                                {
                                    proc.StandardInput.WriteLine(pin);
                                    proc.StandardInput.Close();
                                }
                                var err = proc.StandardError.ReadToEndAsync();
                                var output = proc.StandardOutput.BaseStream.CopyToAsync(buf);
                                if (!proc.WaitForExit(14000))
                                {
                                    proc.Kill();
                                    throw new TimeoutException("ADB tardó demasiado en responder.");
                                }
                                await output;
                                var error = await err;
                                if (proc.ExitCode != 0)
                                    throw new IOException(
                                        error.Trim().Length > 0 ? error.Trim() : "ADB no pudo completar la operación.");
                                return buf.ToArray();
                            }
                        });
    }
    public static async Task<string> Text(string dir, string args, string pin = null)
    {
        return Encoding.UTF8.GetString(await Adb(dir, args, pin)).Trim();
    }
}
}
