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
        if (airProcess != null)
            return "Alex-Mobile   ·   PIN de AirPlay   " + airPin;
        if (appleProcess != null)
            return "iMirror abierto · Comprueba la imagen";
        return Engine.AppleReady(appleDir) ? "Motor instalado · Windows x64" : "Motor opcional · Windows x64";
    }
    void ApplePage()
    {
        var a = Box(page, 0, 82, 772, 175);
        Txt(a, "Modo USB   ·   iMirror", 20, 10, 390, 33, 19, true);
        Btn(a, "USB con audio  →", 502, 8, 240,
            () =>
            {
                if (!busy)
                {
                    tab = "USB con audio";
                    Build();
                }
            },
            true, 36);
        Txt(a,
            "Desbloquea el iPhone y acepta Confiar en este PC. Usa el audio del teléfono.\nEn iMirror elige Settings " +
                "→ Connection → USB y pulsa Connect.",
            20, 45, 730, 55, 14, false, true);
        appleButton = Btn(a, "Instalar iMirror", 20, 106, 202, () => Run(AppleAction), true);
        Btn(a, "Apple Devices", 236, 106, 160, () => Open("https://support.apple.com/es-es/118290"));
        Btn(a, "Mapeador de iPhone", 410, 106, 228, () => SwitchMap(true));
        progress = Add(a, new ProgressBar(), 20, 155, 725, 8);
        var b = Box(page, 0, 272, 772, 365);
        Txt(b, "Modo AirPlay   ·   Vídeo y audio en Windows", 20, 10, 720, 36, 19, true);
        Txt(b,
            "Misma red privada → Centro de control → Duplicar pantalla → Alex-Mobile.\nConsulta el PIN arriba a la " +
                "derecha. Cierra UxPlay desde la bandeja para cambiar ajustes.",
            20, 46, 733, 55, 14, false, true);
        var p = prefs.Iphone;
        Option(b, 20, 104, "Límite solicitado (FPS)", new[] { 30, 60, 90, 120 }, p.Fps, v => p.Fps = v);
        Option(b, 394, 104, "Búfer de audio (ms)", new[] { 10, 20, 30, 50, 80, 100 }, p.BufferMs, v => p.BufferMs = v);
        Toggle(b, "Habilitar audio en el PC", 20, 186, 350, p.Sound, v => p.Sound = v);
        Toggle(b, "Aceleración automática (GPU / CPU)", 394, 186, 365, prefs.AutoGpu, v => prefs.AutoGpu = v);
        Txt(b, "El iPhone decide los FPS reales. Si el audio se corta, sube el búfer a 50 ms o más.", 20, 223, 730, 36,
            14, false, true);
        airButton = Btn(b, "Instalar AirPlay", 20, 272, 236, () => Run(AirAction), true);
        Btn(b, "Perfil de 120 FPS", 270, 272, 202,
            () =>
            {
                if (!busy && airProcess == null)
                {
                    p.Fps = 120;
                    p.BufferMs = 20;
                    p.Sound = true;
                    prefs.AutoGpu = true;
                    Save();
                    Build();
                }
                else
                    MessageBox.Show("Cierra UxPlay y espera a que termine la operación.");
            });
        Btn(b, "Guía de conexión", 487, 272, 220, () => Open(Repo + "/tree/main/AlexMobile"));
        Txt(b, "Prueba para Windows x64 · Los cambios se aplican al próximo inicio del motor.", 20, 318, 735, 32, 13,
            false, true);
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
                                             {
                                                 appleProcess = null;
                                                 Disarm();
                                             }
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
