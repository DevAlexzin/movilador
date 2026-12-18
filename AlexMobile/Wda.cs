using System.Linq;
using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Net;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace AlexMobile
{
static class Wda
{
    static Task<Dictionary<string, object>> Request(string path, string body = null)
    {
        return Task.Run(() =>
                        {
                            var r = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:8100/" + path);
                            r.Proxy = null;
                            r.ServicePoint.Expect100Continue = false;
                            r.ServicePoint.UseNagleAlgorithm = false;
                            r.AllowAutoRedirect = false;
                            r.Timeout = r.ReadWriteTimeout = path.StartsWith("session/") ? 750 : 6000;
                            if (body != null)
                            {
                                r.Method = "POST";
                                r.ContentType = "application/json";
                                var bytes = System.Text.Encoding.UTF8.GetBytes(body);
                                r.ContentLength = bytes.Length;
                                using (var output = r.GetRequestStream()) output.Write(bytes, 0, bytes.Length);
                            }
                            using (var response = r.GetResponse()) using (
                                var reader = new StreamReader(response.GetResponseStream()))
                            {
                                var data = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 }
                                               .Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                                var val = data["value"] as Dictionary<string, object>;
                                if (val != null && val.ContainsKey("error"))
                                    throw new IOException("WebDriverAgent rechazó la operación.");
                                return data;
                            }
                        });
    }
    public static async Task<Bitmap> Capture()
    {
        var bytes = Convert.FromBase64String((string)(await Request("screenshot"))["value"]);
        using (var stream = new MemoryStream(bytes)) using (var image =
                                                                Image.FromStream(stream)) return new Bitmap(image);
    }
    public static async Task<string> Session()
    {
        var status = await Request("status");
        object id;
        if (!status.TryGetValue("sessionId", out id) || id == null)
        {
            var info =
                await Request("session", "{\"capabilities\":{\"alwaysMatch\":{\"shouldWaitForQuiescence\":false}}}");
            var val = info["value"] as Dictionary<string, object>;
            if (!info.TryGetValue("sessionId", out id) || id == null)
                id = val["sessionId"];
        }
        if (!Regex.IsMatch(id as string ?? "", @"\A[a-zA-Z0-9-]{1,100}\z"))
            throw new IOException("Sesión de WebDriverAgent no válida.");
        return (string)id;
    }
    public static async Task<Size> Screen()
    {
        var size = (Dictionary<string, object>)(await Request("window/size"))["value"];
        return new Size(Convert.ToInt32(size["width"]), Convert.ToInt32(size["height"]));
    }
    public static string Gesture(Binding b, Size screen, int gain)
    {
        int x = (screen.Width - 1) * b.X / 100, y = (screen.Height - 1) * b.Y / 100;
        int d = Math.Min(screen.Width, screen.Height) * gain / 500;
        int dx = b.Action == "Derecha" ? d : b.Action == "Izquierda" ? -d : 0;
        int dy = b.Action == "Abajo" ? d : b.Action == "Arriba" ? -d : 0;
        var serializer = new JavaScriptSerializer();
        if (b.Action == "Toque")
            return serializer.Serialize(new { x, y });
        return serializer.Serialize(new { fromX = x, fromY = y, toX = Math.Min(screen.Width - 1, Math.Max(0, x + dx)),
                                          toY = Math.Min(screen.Height - 1, Math.Max(0, y + dy)), duration = 0.05 });
    }
    public static Task Pan(string id, Binding b, Size size, PointF delta)
    {
        int fromX = size.Width * b.X / 100, fromY = size.Height * b.Y / 100;
        int toX = Math.Max(0, Math.Min(size.Width - 1, fromX + (int)delta.X)),
            toY = Math.Max(0, Math.Min(size.Height - 1, fromY + (int)delta.Y));
        return Request("session/" + id + "/wda/dragfromtoforduration",
                       new JavaScriptSerializer().Serialize(new { fromX, fromY, toX, toY, duration = 0.01 }));
    }
    public static Task Send(string id, Binding b, Size screen, int gain)
    {
        return Request("session/" + id + "/wda/" + (b.Action == "Toque" ? "tap" : "dragfromtoforduration"),
                       Gesture(b, screen, gain));
    }
}
public partial class Dashboard
{
    bool iosMap, armed, sending;
    Process wdaWindow;
    Size iosSize;
    string wdaId;
    readonly HashSet<char> applePressed = new HashSet<char>();
    static bool Owns(Process process, uint pid)
    {
        return process != null && !process.HasExited && process.Id == pid;
    }
    void SwitchMap(bool ios)
    {
        if (busy)
            return;
        if (iosMap != ios)
        {
            iosMap = ios;
            if (shot != null)
            {
                shot.Dispose();
                shot = null;
            }
        }
        tab = "Mapeador";
        Build();
    }
    void Disarm()
    {
        if (!armed)
            return;
        armed = false;
        wdaWindow = null;
        EndPolling();
        applePressed.Clear();
        if (mirror == null)
            keys.Stop();
        if (!closed && iosMap && tab == "Mapeador")
            Build();
    }
    async Task Arm()
    {
        if (armed)
        {
            Disarm();
            return;
        }
        if (link == null && appleProcess == null && airProcess == null && player == null)
            throw new Exception("Inicia primero el vídeo de iPhone desde Alex Mobile.");
        if (new[] { appleProcess, airProcess, player, link }.Count(x => x != null) > 1)
            throw new Exception("Mantén abierto un solo receptor de iPhone para asignar el control.");
        var p = AppleMap;
        if (player != null && p.Camera.Enabled && p.Camera.Hold == "Q")
            throw new Exception("FFplay utiliza Q para cerrar el vídeo. Asigna Ctrl der para liberar el cursor.");
        if (mirror != null)
            throw new Exception("Detén Android antes de activar el mapeador de iPhone.");
        ValidateCamera(p);
        if (p.Width == 0 || p.Keys.Count == 0 && !p.Camera.Enabled)
            throw new Exception("Captura la pantalla y guarda una tecla.");
        if (link != null)
        {
            if (!SameWindowSize()) throw new IOException("Captura el juego en el visor USB con su tamaño actual.");
            iosSize = new Size(p.Width, p.Height);
            wdaWindow = link;
            armed = true;
            BeginPolling(p);
            Build();
            return;
        }
        iosSize = await Wda.Screen();
        if (iosSize.Width <= 0 || iosSize.Height <= 0 || (iosSize.Width > iosSize.Height) != (p.Width > p.Height))
            throw new Exception("Vuelve a capturar la pantalla con la orientación actual.");
        wdaId = await Wda.Session();
        if (link == null && appleProcess == null && airProcess == null && player == null)
            return;
        wdaWindow = player ?? airProcess ?? appleProcess;
        armed = true;
        BeginPolling(p);
        Build();
    }
    async void SendApple(Binding b, PointF movement = default(PointF))
    {
        sending = true;
        var watch = Stopwatch.StartNew();
        try
        {
            if (link != null)
            {
                await LinkGesture(b, movement);
                return;
            }
            if (b.Action == "Vista")
                await Wda.Pan(wdaId, b, iosSize, movement);
            else
                await Wda.Send(wdaId, b, iosSize, prefs.Iphone.Gain);
            if (watch.ElapsedMilliseconds >= 150)
                Log("WDA · Respuesta del comando en " + watch.ElapsedMilliseconds + " ms. No mide el vídeo.");
        }
        catch (Exception e)
        {
            Disarm();
            Log("Mapeador de iPhone desactivado. " + e.Message);
        }
        finally
        {
            sending = false;
        }
    }
}
}
