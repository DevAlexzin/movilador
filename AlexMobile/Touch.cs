using System;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Drawing;

namespace AlexMobile
{
// scrcpy 5.1 control-only stream. Positions are native display pixels, not scaled video coordinates.
sealed class Touch : IDisposable
{
    string dir, serial, jar;
    int port;
    TcpClient client;
    Process server;
    readonly Dictionary<int, Point> active = new Dictionary<int, Point>();
    readonly Size size;
    internal Touch(Size display)
    {
        size = display;
    }
    public static async Task<Touch> Open(string dir, string id, Size display)
    {
        if (!Engine.Serial(id) || display.Width <= 0 || display.Height <= 0)
            throw new ArgumentException("Repite la captura de Android.");
        var sid = (Guid.NewGuid().GetHashCode() & 0x7fffffff).ToString("x8");
        var t =
            new Touch(display) { dir = dir, serial = "-s " + id + " ", jar = "/data/local/tmp/alex-" + sid + ".jar" };
        try
        {
            await Engine.Text(dir, t.serial + "push scrcpy-server " + t.jar);
            t.port = int.Parse(await Engine.Text(dir, t.serial + "forward tcp:0 localabstract:scrcpy_" + sid));
            var args = t.serial + "shell CLASSPATH=" + t.jar +
                       " app_process / com.genymobile.scrcpy.Server 5.1 scid=" + sid +
                       (" video=false audio=false control=true tunnel_forward=true send_device_meta=false " +
                        "send_dummy_byte=true clipboard_autosync=false power_on=false cleanup=false");
            t.server = Process.Start(Engine.StartInfo(dir, "adb.exe", args));
            t.server.BeginOutputReadLine();
            t.server.BeginErrorReadLine();
            await Task.Run(() =>
                           {
                               for (int i = 0; i < 45 && !t.server.HasExited; i++)
                               {
                                   var c = new TcpClient { NoDelay = true, ReceiveTimeout = 400, SendTimeout = 150 };
                                   try
                                   {
                                       c.Connect(IPAddress.Loopback, t.port);
                                       if (c.GetStream().ReadByte() == 0)
                                       {
                                           t.client = c;
                                           return;
                                       }
                                   }
                                   catch (IOException)
                                   {
                                   }
                                   catch (SocketException)
                                   {
                                   }
                                   c.Close();
                                   System.Threading.Thread.Sleep(80);
                               }
                               throw new IOException(
                                   "scrcpy no abrió el control táctil. Desactiva Cámara para usar el mapeo básico.");
                           });
            return t;
        }
        catch
        {
            t.Dispose();
            throw;
        }
    }
    internal static byte[] Packet(int action, int token, Point p, Size size)
    {
        var b = new byte[32];
        b[0] = 2;
        b[1] = (byte)action;
        Array.Copy(BitConverter.GetBytes(IPAddress.HostToNetworkOrder((long)token)), 0, b, 2, 8);
        Array.Copy(BitConverter.GetBytes(IPAddress.HostToNetworkOrder(p.X)), 0, b, 10, 4);
        Array.Copy(BitConverter.GetBytes(IPAddress.HostToNetworkOrder(p.Y)), 0, b, 14, 4);
        b[18] = (byte)(size.Width >> 8);
        b[19] = (byte)size.Width;
        b[20] = (byte)(size.Height >> 8);
        b[21] = (byte)size.Height;
        if (action != 1)
            b[22] = b[23] = 255;
        return b;
    }
    public bool Has(int token)
    {
        return active.ContainsKey(token);
    }
    public void Set(int token, Point p)
    {
        if (active.Count >= 10 && !active.ContainsKey(token))
            return;
        p.X = Math.Max(0, Math.Min(size.Width - 1, p.X));
        p.Y = Math.Max(0, Math.Min(size.Height - 1, p.Y));
        var data = Packet(active.ContainsKey(token) ? 2 : 0, token, p, size);
        client.GetStream().Write(data, 0, data.Length);
        active[token] = p;
    }
    public void Release(int token)
    {
        Point p;
        if (!active.TryGetValue(token, out p))
            return;
        active.Remove(token);
        client.GetStream().Write(Packet(1, token, p, size), 0, 32);
    }
    public void Reset()
    {
        foreach (var k in new List<int>(active.Keys))
            Release(k);
    }
    public void Dispose()
    {
        if (client != null)
        {
            try
            {
                Reset();
            }
            catch (IOException)
            {
            }
            client.Close();
            client = null;
        }
        if (server != null)
        {
            try
            {
                if (!server.HasExited && !server.WaitForExit(200))
                    server.Kill();
            }
            catch (InvalidOperationException)
            {
            }
            server.Dispose();
        }
        if (dir != null)
        {
            Cleanup(dir, serial, port, jar);
            dir = null;
        }
    }
    static async void Cleanup(string dir, string serial, int port, string jar)
    {
        if (port > 0)
            try
            {
                await Engine.Text(dir, serial + "forward --remove tcp:" + port);
            }
            catch (Exception)
            {
            }
        try
        {
            await Engine.Text(dir, serial + "shell rm -f " + jar);
        }
        catch (Exception)
        {
        }
    }
}

public sealed class CameraOptions
{
    public bool Enabled, Even, Observe, Diagnostics;
    public string Toggle = "Lateral 1", Hold = "Q", Alternate = "Alt izq", Style = "Directo";
    public double LastCm;
    public int Dpi = 800, Brake = 0, Rate = 125, Poll = 0, Percent = 60, X = 70, Y = 50;
    public decimal Horizontal = 0.26m, Vertical = 1.01m;
    public CameraOptions Copy()
    {
        return (CameraOptions)MemberwiseClone();
    }
    public void Jg()
    {
        Horizontal = .079m;
        Vertical = .128m;
        Toggle = "Ctrl izq";
        Dpi = 800;
        Brake = 6;
        Rate = 250;
        Poll = 0;
        Even = true;
        Style = "Directo";
        Percent = 60;
    }
    public PointF Delta(int x, int y, bool alt)
    {
        double distance = Math.Sqrt((double)x * x + (double)y * y);
        double factor = (alt ? Percent / 100.0 : 1) * 800 / Math.Max(1, Dpi) / (1 + Brake * distance / 400.0);
        return new PointF((float)(x * (double)Horizontal * factor), (float)(y * (double)Vertical * factor));
    }
}
}
