using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
namespace AlexMobile
{
class Tests
{
    static void Check(bool value, string label)
    {
        if (!value)
            throw new Exception(label);
        Console.WriteLine("OK " + label);
    }
    [STAThread]
    static void Main(string[] args)
    {
        string tmp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())).FullName;
        try
        {
            Check(Engine.Endpoint("192.168.1.4:35211") && !Engine.Endpoint("192.168.1.4:65536") &&
                      !Engine.Serial("abc --help"),
                  "validación");
            var devices = Engine.Parse(
                "List of devices attached\r\nabc device model:Phone_X\r\nxyz unauthorized\n192.168.0.1:45678 offline");
            Check(devices.Count == 3 && devices[0].Model == "Phone X" && devices[1].State == "unauthorized", "ADB");
            var prefs = Preferences.Defaults();
            var p = prefs.Profiles[0].Clone("Test");
            p.Map = true;
            p.Keys.Add(new Binding { Action = "Derecha", X = 100 });
            prefs.Profiles.Add(p);
            string xml = Path.Combine(tmp, "profiles.xml");
            prefs.Save(xml);
            prefs.Index = 3;
            prefs.Save(xml);
            var saved = Preferences.Load(xml);
            Check(saved.Index == 3 && saved.Profiles[0].Keys.Count == 0 &&
                      saved.Profiles[3].Keys.Single().Input(100, 101, 100) == "shell input swipe 99 50 99 50 160",
                  "perfiles y límites");
            Check(p.Arguments("abc").Contains("--keyboard=disabled") &&
                      new Binding().Input(101, 201, 100) == "shell input tap 50 100",
                  "mapeador");
            try
            {
                Engine.Extract(xml, tmp, false);
                throw new Exception("Hash");
            }
            catch (InvalidDataException)
            {
                Console.WriteLine("OK rechazo de paquete alterado");
            }
            if (args.Length == 2)
                foreach (bool x86 in new[] { true, false })
                {
                    Engine.Extract(args[x86 ? 0 : 1], tmp, x86);
                    Check(Engine.Ready(Path.Combine(tmp, Engine.Folder(x86))), Engine.Folder(x86));
                }
            Application.EnableVisualStyles();
            using (var form = new Dashboard(true))
            {
                form.Show();
                Application.DoEvents();
                foreach (var title in new[] { "Conexión", "Vídeo y audio", "Controles", "Mapeador", "Perfiles",
                                              "Ajustes", "Registros", "Inicio" })
                {
                    var nav = form.Controls[0].Controls.OfType<Button>().Single(b => b.Text.Trim() == title);
                    nav.PerformClick();
                    Application.DoEvents();
                    Check(nav.IsDisposed, title);
                }
                form.Close();
            }
        }
        finally
        {
            Directory.Delete(tmp, true);
        }
    }
}
}
