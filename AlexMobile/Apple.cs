using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Threading.Tasks;

namespace AlexMobile
{
public partial class Dashboard
{
    string liveFps;
    internal static string ReadFps(string line)
    {
        var m = Regex.Match(line, @"(?:^|\s)([0-9]+) fps(?:\s|$)");
        return m.Success ? m.Groups[1].Value : null;
    }
    string UniqueName(string name)
    {
        string candidate = name;
        int n = 2;
        while (prefs.Profiles.Any(p => p.Name == candidate))
            candidate = name + " (" + (n++) + ")";
        return candidate;
    }
    readonly string appleDir = Path.Combine(Engine.Root, Engine.AppleFolder);
    Button appleButton;
    Process appleProcess;
    string AppleStatus()
    {
        if (!Environment.Is64BitOperatingSystem)
            return "Se requiere Windows x64";
        if (appleProcess != null)
            return "iMirror abierto · Comprueba la imagen";
        return Engine.AppleReady(appleDir) ? "Motor instalado · Windows x64" : "Motor opcional · Windows x64";
    }
    void ApplePage()
    {
        var hero = Box(page, 0, 82, 772, 199);
        hero.Paint += HeroPaint;
        Txt(hero, "I M I R R O R    /    V E R S I Ó N   D E   P R U E B A", 25, 18, 480, 24, 12, true).ForeColor =
            Hex("FFC4CD");
        Txt(hero, "Duplicar iPhone", 23, 47, 460, 48, 32, true).ForeColor = System.Drawing.Color.White;
        Txt(hero, "Conexión USB automática o AirPlay desde iMirror.", 25, 95, 485, 30, 15).ForeColor = Hex("F8DFE4");
        appleButton = Btn(hero, "Instalar iMirror", 25, 140, 191, () => Run(AppleAction), true, 42);
        Btn(hero, "Apple Devices", 232, 140, 160, () => Open("https://support.apple.com/es-es/118290"), false, 42);
        var a = Box(page, 0, 297, 772, 191);
        Txt(a, "Conexión por cable", 20, 12, 450, 32, 19, true);
        Txt(a,
            "1    Instala Apple Devices en Windows y conecta el iPhone con un cable de datos.\n2    Desbloquéalo y " +
                "pulsa Confiar si reconoces este PC.\n3    Abre iMirror. Si no aparece la imagen, elige Settings → " +
                "Connection → USB,\n      selecciona tu teléfono y pulsa Connect.",
            20, 45, 725, 94, 15, false, true);
        progress = Add(a, new ProgressBar { Minimum = 0, Maximum = 100, Value = Engine.AppleReady(appleDir) ? 100 : 0 },
                       20, 153, 505, 12);
        Btn(a, "Guía de iMirror", 550, 140, 202,
            () => Open("https://github.com/phh235/iphone-mirror-windows/blob/main/docs/USER_GUIDE.md"));
        var b = Box(page, 0, 504, 772, 133);
        Txt(b, "Control Bluetooth opcional", 20, 9, 680, 30, 18, true);
        Txt(b,
            "Activa Control en iMirror y enlaza el PC en Ajustes → Accesibilidad → Tocar → AssistiveTouch.\nRequiere " +
                "Bluetooth compatible. Sin audio en esta versión. La ventana de iMirror gestiona\nla conexión y el " +
                "cierre. Los perfiles y el mapeador de Android no se aplican al iPhone.",
            20, 39, 730, 88, 14, false, true);
    }
    async Task AppleAction()
    {
        if (appleProcess != null || !Environment.Is64BitOperatingSystem)
            return;
        if (!Engine.AppleReady(appleDir))
        {
            if (MessageBox.Show(
                    this,
                    "¿Descargar iMirror de phh235 desde GitHub? Es una versión de prueba externa sin firma digital " +
                        "(29 MB). Se verificará el SHA-256 del ZIP. Pulsa Iniciar iMirror después de instalar.",
                    "iMirror 0.1.0 preview.1", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                return;
            await Engine.Install(false,
                                 n =>
                                 {
                                     if (progress != null && !progress.IsDisposed)
                                         progress.Value = Math.Max(0, Math.Min(n, 100));
                                 },
                                 true);
            progress.Value = 100;
            Log("iMirror instalado. Pulsa Iniciar iMirror.");
            return;
        }
        if (Engine.Hash(Path.Combine(appleDir, "iMirror.exe")) !=
            "4aaffa975e13580c584fa9d1974952367e7a91713ab151fa56cee1b1cd2fc6c3")
            throw new InvalidDataException(
                "El archivo iMirror.exe ha cambiado. Revisa la instalación antes de continuar.");
        var process =
            new Process { StartInfo = new ProcessStartInfo(Path.Combine(
                              appleDir, "iMirror.exe")) { WorkingDirectory = appleDir, UseShellExecute = false },
                          EnableRaisingEvents = true };
        process.Exited += (s, e) => Post(() =>
                                         {
                                             if (process == appleProcess)
                                                 appleProcess = null;
                                             if (process.ExitCode != 0)
                                                 Log("iMirror terminó con código " + process.ExitCode);
                                             process.Dispose();
                                             RefreshState();
                                         });
        try
        {
            process.Start();
            appleProcess = process;
        }
        catch
        {
            process.Dispose();
            throw;
        }
    }
}
}
