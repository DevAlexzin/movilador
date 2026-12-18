using System;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace AlexMobile
{
public partial class Dashboard
{
    readonly string airDir = Path.Combine(Engine.Root, Engine.AirFolder);
    Button airButton;
    Process airProcess;
    string airPin;
    static string NewPin()
    {
        using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
        {
            var bytes = new byte[2];
            int n;
            do
            {
                rng.GetBytes(bytes);
                n = BitConverter.ToUInt16(bytes, 0);
            } while (n >= 63000);
            return (1000 + n % 9000).ToString();
        }
    }
    internal static string AirArguments(Profile p, bool automatic)
    {
        int fps = p.Fps == 120 || p.Fps == 90 || p.Fps == 60 ? p.Fps : 30;
        // Qt splits arguments on literal spaces. GStreamer accepts tabs inside its sink description.
        string sink = p.Sound ? "wasapi2sink\tbuffer-time=" + (1000 * Math.Max(10, Math.Min(p.BufferMs, 100))) : "0";
        return "-n Alex-Mobile -nh -pin -s 1280x720@" + fps + " -fps " + fps + " -vsync no -as " + sink +
               (automatic ? "" : " -avdec");
    }
    async Task AirAction()
    {
        if (airProcess != null || !Environment.Is64BitOperatingSystem)
            return;
        if (!Engine.AirReady(airDir))
        {
            if (MessageBox.Show(this,
                                "¿Descargar UxPlay Windows de leapbtw desde GitHub (108 MiB)? Motor externo sin " +
                                    "firma. Se comprobará el SHA-256. Al iniciar puede pedir instalar Bonjour.",
                                "AirPlay", MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;
            await Engine.Install(false, n => progress.Value = Math.Max(0, Math.Min(n, 100)), false, true);
            progress.Value = 100;
            return;
        }
        string exe = Path.Combine(airDir, "uxplay-windows.exe");
        if (Engine.Hash(exe) != "6c9568b09d1e7c621777e8b2ee0d4a7645d2b02396f17879a878079d66f6b41f")
            throw new InvalidDataException("La instalación de UxPlay cambió.");
        if (Process.GetProcessesByName("uxplay-windows").Length > 0)
            throw new Exception("Cierra UxPlay desde la bandeja de Windows antes de continuar.");
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "leapbtw",
                                  "uxplay-windows");
        var file = Path.Combine(folder, "arguments.txt");
        string pin = NewPin();
        var config = AirArguments(prefs.Iphone, prefs.AutoGpu).Replace("-pin ", "-pin " + pin + " ");
        bool backup = File.Exists(file) && File.ReadAllText(file) != config;
        if (MessageBox.Show(
                this,
                "¿Iniciar el receptor AirPlay con PIN en una red privada? Cierra UxPlay desde la bandeja al terminar." +
                    (backup ? " Se guardará una copia del archivo arguments.txt antes de cambiar la configuración de " +
                                  "UxPlay."
                            : ""),
                "Alex Mobile", MessageBoxButtons.YesNo) != DialogResult.Yes)
            return;
        Directory.CreateDirectory(folder);
        string saved = file + "." + Guid.NewGuid().ToString("N") + ".bak";
        if (backup)
            File.Copy(file, saved);
        Action restore = () =>
        {
            try
            {
                if (File.Exists(file) && File.ReadAllText(file) == config)
                {
                    if (backup)
                        File.Replace(saved, file, null);
                    else
                        File.Delete(file);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        };
        File.WriteAllText(file, config, new UTF8Encoding(false));
        var proc =
            new Process { StartInfo = new ProcessStartInfo(exe) { WorkingDirectory = airDir, UseShellExecute = false },
                          EnableRaisingEvents = true };
        proc.Exited += (s, e) =>
        {
            restore();
            Post(() =>
                 {
                     if (airProcess == proc)
                     {
                         airProcess = null;
                         Disarm();
                     }
                     proc.Dispose();
                     RefreshState();
                 });
        };
        try
        {
            proc.Start();
            airPin = pin;
            airProcess = proc;
        }
        catch
        {
            restore();
            proc.Dispose();
            throw;
        }
    }
}
}
