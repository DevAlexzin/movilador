using System;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.IO;

namespace AlexMobile
{
public partial class Dashboard
{
    static readonly Dictionary<string, int> special =
        new Dictionary<string, int> { { "Enter", 13 },     { "Espacio", 32 },   { "Shift izq", 160 },
                                      { "Ctrl izq", 162 }, { "Ctrl der", 163 }, { "Alt izq", 164 },
                                      { "Lateral 1", 5 },  { "Lateral 2", 6 },  { "Clic izq", 1 },
                                      { "Clic der", 2 },   { "Central", 4 } };
    static readonly object[] buttons =
        "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".Select(c => (object)c.ToString()).Concat(special.Keys).ToArray();
    internal static int Code(string name)
    {
        int c;
        if (name == null)
            return 0;
        if (special.TryGetValue(name, out c))
            return c;
        return name.Length == 1 && buttons.Contains(name) ? name[0] : 0;
    }
    static bool Down(string key)
    {
        var k = Code(key);
        return k != 0 && (GetAsyncKeyState(k) & 0x8000) != 0;
    }
    bool Locked()
    {
        return iosMap ? armed : mirror != null;
    }
    void CameraPage()
    {
        var model = iosMap ? AppleMap : P;
        var c = model.Camera;
        var a = Box(page, 0, 80, 772, 558);
        Btn(a, c.LastCm > 0 ? "Giro ≈ " + c.LastCm + " cm" : "Medir giro 360°", 322, 12, 217,
            () => MessageBox.Show(
                "Con la cámara capturada, pulsa F8, gira una vuelta completa y pulsa F8 otra vez. El resultado en " +
                "Registros estima la distancia a partir del movimiento de Windows y los DPI indicados."));
        Txt(a, "Vista   /   " + (iosMap ? "iPhone" : "Android"), 20, 12, 305, 40, 21, true);
        Btn(a, "Volver al mapa", 553, 12, 198, () => SwitchMap(iosMap));
        Toggle(a, "Activar cámara con ratón", 20, 60, 335, c.Enabled,
               v =>
               {
                   c.Enabled = v;
                   if (!iosMap && v)
                       model.Map = true;
               });
        Action<CameraOptions> preset = opt =>
        {
            opt.Enabled = true;
            opt.X = c.X;
            opt.Y = c.Y;
            if (iosMap)
                opt.Hold = "Ctrl der";
            model.Camera = opt;
            if (!iosMap)
                model.Map = true;
            Save();
            Build();
        };
        Btn(a, "Ratón · 125 Hz", 375, 61, 176, () => preset(new CameraOptions()));
        Btn(a, "JG · 4 ms", 561, 61, 190,
            () =>
            {
                var x = new CameraOptions();
                x.Jg();
                preset(x);
            });
        Func<string, int, int, decimal, decimal, decimal, Action<decimal>, NumericUpDown> number =
            (text, x, y, val, min, max, set) =>
        {
            Txt(a, text, x, y, 165, 23, 13, true, true);
            bool axis = min < 1;
            var n = Add(a,
                        new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Min(max, Math.Max(min, val)),
                                            DecimalPlaces = axis ? 3 : 0, Increment = axis ? .001m : 1, Font = Face(16),
                                            BackColor = field },
                        x, y + 27, 163, 36);
            n.ValueChanged += (s, e) =>
            {
                set(n.Value);
                Save();
            };
            return n;
        };
        number("Sensibilidad X", 20, 113, c.Horizontal, .001m, 10, v => c.Horizontal = v);
        number("Sensibilidad Y", 209, 113, c.Vertical, .001m, 10, v => c.Vertical = v);
        number("DPI del ratón", 398, 113, c.Dpi, 100, 32000, v => c.Dpi = (int)v);
        number("Alterna (%)", 587, 113, c.Percent, 1, 100, v => c.Percent = (int)v);
        Action<string, int, int, object[], object, Action<object>> option = (label, x, y, items, value, set) =>
        {
            Txt(a, label, x, y, 177, 23, 13, true, true);
            Choice(a, x, y + 26, 166, items, value,
                   v =>
                   {
                       set(v);
                       Save();
                   });
        };
        option("Captura / pausa", 20, 188, buttons, c.Toggle, v => c.Toggle = (string)v);
        option("Liberar al mantener", 209, 188, buttons, c.Hold, v => c.Hold = (string)v);
        option("Sensibilidad alterna", 398, 188, buttons, c.Alternate, v => c.Alternate = (string)v);
        option("Estilo", 587, 188, new object[] { "Directo", "Equilibrado", "Suave" }, c.Style,
               v => c.Style = (string)v);
        option("Freno por distancia", 20, 264, new object[] { 0, 4, 6, 8, 10, 12 }, c.Brake, v => c.Brake = (int)v);
        option("Envío máximo (Hz)", 209, 264, new object[] { 125, 167, 250, 500, 1000 }, c.Rate, v => c.Rate = (int)v);
        option("Sondeo máximo (Hz)", 398, 264, new object[] { "Nativo", 60, 125, 250, 500 },
               c.Poll == 0 ? (object) "Nativo" : c.Poll, v => c.Poll = v is int ? (int)v : 0);
        Toggle(a, "Giro parejo", 587, 287, 164, c.Even, v => c.Even = v);
        number("Centro X (%)", 20, 341, c.X, 1, 99, v => c.X = (int)v);
        number("Centro Y (%)", 209, 341, c.Y, 1, 99, v => c.Y = (int)v);
        Toggle(a, "Diagnóstico", 398, 363, 175, c.Diagnostics, v => c.Diagnostics = v);
        Toggle(a, "Observador", 587, 363, 170, c.Observe, v => c.Observe = v);
        Txt(a,
            "Pulsa la tecla de captura con el vídeo en primer plano. Esc libera el cursor.\nObservador mide el " +
                "movimiento sin enviar gestos. El sondeo nativo usa el ritmo de envío.\n125 Hz ≈ 8 ms · 250 Hz = 4 " +
                "ms. " + "Son objetivos. Windows y el móvil pueden limitar el ritmo.\n" +
                (iosMap ? "El mapeador de iPhone envía gestos separados. No admite giros continuos."
                        : "Usa la captura con la misma orientación que el juego. Los clics requieren asignación."),
            20, 423, 735, 119, 14, false, true);
    }
    internal static Rectangle Fit(Size area, Size image)
    {
        double scale = Math.Min((double)area.Width / image.Width, (double)area.Height / image.Height);
        int w = (int)(image.Width * scale), h = (int)(image.Height * scale);
        return new Rectangle((area.Width - w) / 2, (area.Height - h) / 2, w, h);
    }
    void Editor(Profile model)
    {
        if (shot == null)
            throw new Exception("Captura la pantalla antes de abrir el editor.");
        if (Locked())
            throw new Exception("Detén la sesión Android o desactiva las teclas de iPhone antes de editar.");
        var copy = model.Clone(model.Name);
        using (var f =
                   new Form { Text = "Alex Mobile   /   Editor de controles", BackColor = bg,
                              ClientSize = new Size(1010, 610), StartPosition = FormStartPosition.CenterParent,
                              FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, KeyPreview = true })
        {
            Txt(f, "Editor de controles", 18, 9, 350, 42, 21, true);
            Txt(f, "Arrastra para mover   ·   Rueda para ajustar tamaño   ·   Esc para cancelar", 400, 10, 595, 40, 14,
                false, true);
            var canvas =
                Add(f, new PictureBox { Image = shot, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black }, 18,
                    65, 730, 518);
            var r = Fit(canvas.ClientSize, shot.Size);
            var side = Box(f, 764, 65, 225, 518);
            Binding chosen = null;
            bool drag = false, learn = false;
            Func<Binding, Point> location = k => new Point(r.X + r.Width * k.X / 100, r.Y + r.Height * k.Y / 100);
            var note = Txt(side, "Pulsa la imagen para añadir un control.", 14, 10, 196, 68, 15, true);
            var key = Choice(side, 14, 86, 196, buttons, "F",
                             v =>
                             {
                                 if (chosen != null)
                                 {
                                     chosen.Key = (string)v;
                                     canvas.Invalidate();
                                 }
                             });
            var action =
                Choice(side, 14, 134, 196,
                       iosMap ? new object[] { "Toque", "Arriba", "Abajo", "Izquierda", "Derecha" }
                              : new object[] { "Toque", "Mantener", "Arriba", "Abajo", "Izquierda", "Derecha" },
                       "Toque",
                       v =>
                       {
                           if (chosen != null)
                               chosen.Action = (string)v;
                       });
            var radius =
                Add(side, new TrackBar { Minimum = 12, Maximum = 48, TickFrequency = 6, Value = 18 }, 9, 183, 205, 44);
            radius.ValueChanged += (s, e) =>
            {
                if (chosen != null)
                {
                    chosen.Radius = radius.Value;
                    canvas.Invalidate();
                }
            };
            Btn(side, "Asignar tecla", 14, 238, 196,
                () =>
                {
                    if (chosen != null)
                    {
                        learn = true;
                        note.Text = "Pulsa una tecla o botón sobre la imagen.";
                        canvas.Focus();
                    }
                });
            Btn(side, "Eliminar", 14, 287, 196,
                () =>
                {
                    if (chosen != null)
                        copy.Keys.Remove(chosen);
                    chosen = null;
                    learn = false;
                    canvas.Invalidate();
                });
            Btn(side, "Centro de cámara", 14, 336, 196,
                () =>
                {
                    if (chosen != null)
                    {
                        copy.Camera.X = chosen.X;
                        copy.Camera.Y = chosen.Y;
                        copy.Keys.Remove(chosen);
                        chosen = null;
                        canvas.Invalidate();
                    }
                });
            Btn(side, "Guardar mapa", 14, 452, 196,
                () =>
                {
                    if (copy.Camera.Enabled)
                        ValidateCamera(copy);
                    if (copy.Keys.GroupBy(b => b.Key).Any(g => g.Count() > 1))
                        throw new Exception("Reasigna las teclas repetidas.");
                    if (!iosMap && copy.Keys.Any(k => k.Action == "Mantener" || Code(k.Key) <= 6))
                    {
                        copy.Camera.Enabled = true;
                        ValidateCamera(copy);
                        model.Map = true;
                    }
                    model.Keys = copy.Keys;
                    model.Camera = copy.Camera;
                    model.Width = shot.Width;
                    model.Height = shot.Height;
                    Save();
                    f.DialogResult = DialogResult.OK;
                },
                true);
            Action<int> assign = code =>
            {
                var name = buttons.Cast<string>().FirstOrDefault(k => Code(k) == code);
                if (name != null && chosen != null)
                {
                    key.SelectedItem = name;
                    note.Text = "Asignado · " + name;
                    learn = false;
                }
            };
            f.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    f.Close();
                    return;
                }
                if (learn)
                {
                    e.SuppressKeyPress = true;
                    assign(e.KeyCode == Keys.ShiftKey     ? 160
                           : e.KeyCode == Keys.ControlKey ? 162
                           : e.KeyCode == Keys.Menu       ? 164
                                                          : e.KeyValue);
                }
            };
            canvas.MouseDown += (s, e) =>
            {
                canvas.Focus();
                if (learn)
                {
                    assign(e.Button == MouseButtons.Left       ? 1
                           : e.Button == MouseButtons.Right    ? 2
                           : e.Button == MouseButtons.Middle   ? 4
                           : e.Button == MouseButtons.XButton1 ? 5
                                                               : 6);
                    return;
                }
                if (!r.Contains(e.Location))
                    return;
                chosen = copy.Keys.LastOrDefault(
                    k => Math.Pow(location(k).X - e.X, 2) + Math.Pow(location(k).Y - e.Y, 2) <= k.Radius * k.Radius);
                if (chosen == null)
                {
                    var next = buttons.Cast<string>().FirstOrDefault(n => !copy.Keys.Any(k => k.Key == n));
                    if (next == null)
                        return;
                    chosen =
                        new Binding { Key = next, X = (e.X - r.X) * 100 / r.Width, Y = (e.Y - r.Y) * 100 / r.Height };
                    copy.Keys.Add(chosen);
                }
                key.SelectedItem = chosen.Key;
                action.SelectedItem = chosen.Action;
                radius.Value = Math.Max(12, Math.Min(48, chosen.Radius));
                drag = e.Button == MouseButtons.Left;
                if (!drag)
                    key.DroppedDown = true;
                note.Text = "Control seleccionado";
                canvas.Invalidate();
            };
            canvas.MouseMove += (s, e) =>
            {
                if (drag && chosen != null && r.Contains(e.Location))
                {
                    chosen.X = (e.X - r.X) * 100 / r.Width;
                    chosen.Y = (e.Y - r.Y) * 100 / r.Height;
                    canvas.Invalidate();
                }
            };
            canvas.MouseUp += (s, e) => drag = false;
            canvas.MouseWheel += (s, e) => radius.Value =
                Math.Max(12, Math.Min(48, radius.Value + Math.Sign(e.Delta) * 2));
            canvas.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawEllipse(Pens.Gold, r.X + copy.Camera.X * r.Width / 100 - 10,
                              r.Y + copy.Camera.Y * r.Height / 100 - 10, 20, 20);
                foreach (var b in copy.Keys)
                {
                    var p = location(b);
                    int d = b.Radius;
                    var box = new Rectangle(p.X - d, p.Y - d, 2 * d, 2 * d);
                    using (var brush =
                               new SolidBrush(Color.FromArgb(205, b == chosen ? Red : Color.FromArgb(41, 29, 49))))
                        g.FillEllipse(brush, box);
                    g.DrawEllipse(Pens.White, box);
                    TextRenderer.DrawText(g, b.Key, canvas.Font, box, Color.White,
                                          TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            };
            if (f.ShowDialog(this) == DialogResult.OK)
                Build();
        }
    }
}
}
namespace AlexMobile
{
public partial class Dashboard
{
    Touch touch;
    bool aiming, toggled, tracking;
    bool measuring, measurePressed;
    long distanceX;

    Point initial, center;
    PointF pos, filtered;
    long lastMove, lastReport;
    int samples;
    readonly Stopwatch clock = Stopwatch.StartNew();
    System.Threading.Timer pulse;
    int posted;
    [DllImport("winmm.dll")]
    static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")]
    static extern uint timeEndPeriod(uint period);
    void BeginPolling(Profile model)
    {
        if (!model.Camera.Enabled)
        {
            keys.Start();
            return;
        }
        var c = model.Camera;
        int rate = Math.Max(1, Math.Min(1000, c.Poll > 0 ? Math.Min(c.Poll, c.Rate) : c.Rate));
        timeBeginPeriod(1);
        pulse = new System.Threading.Timer(
            o =>
            {
                if (System.Threading.Interlocked.Exchange(ref posted, 1) != 0)
                    return;
                Post(() =>
                     {
                         System.Threading.Interlocked.Exchange(ref posted, 0);
                         if (pulse != null)
                             MapTick(null, EventArgs.Empty);
                     });
            },
            null, 0, Math.Max(1, (int)Math.Round(1000.0 / rate)));
    }
    void EndPolling()
    {
        keys.Stop();
        if (pulse != null)
        {
            pulse.Dispose();
            pulse = null;
            timeEndPeriod(1);
        }
        try
        {
            SuspendAim(true);
        }
        catch (IOException)
        {
        }
        touch?.Dispose();
        touch = null;
    }
    void SuspendAim(bool full)
    {
        measuring = measurePressed = false;
        if (tracking)
        {
            tracking = false;
            Cursor.Position = initial;
        }
        if (full)
        {
            aiming = false;
            toggled = false;
        }
        pos = PointF.Empty;
        filtered = PointF.Empty;
        pressed.Clear();
        applePressed.Clear();
        touch?.Reset();
    }
    static bool Reserved(CameraOptions c, string key)
    {
        return c.Enabled && (c.Toggle == key || c.Hold == key || c.Alternate == key);
    }
    internal static void ValidateCamera(Profile model)
    {
        var c = model.Camera;
        if (!c.Enabled)
        {
            if (model.Keys.Any(k => k.Action == "Mantener"))
                throw new Exception("Activa la cámara en Android para mantener pulsaciones.");
            return;
        }
        if (new[] { c.Toggle, c.Hold, c.Alternate }.Distinct().Count() != 3 || model.Keys.Any(b => Reserved(c, b.Key)))
            throw new Exception(
                "Captura, liberación y sensibilidad alterna necesitan teclas distintas y libres en el mapa.");
    }
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int left, top, right, bottom;
    }
    bool Aim(Profile profile, bool ios, IntPtr window)
    {
        var c = profile.Camera;
        if (!c.Enabled)
            return true;
        bool trigger = Down(c.Toggle);
        if (trigger && !toggled)
            aiming = !aiming;
        toggled = trigger;
        if ((GetAsyncKeyState(27) & 0x8000) != 0)
            aiming = false;
        if (!aiming || Down(c.Hold))
        {
            if (tracking)
                SuspendAim(false);
            return false;
        }
        if (!tracking)
        {
            NativeRect bounds;
            if (!GetWindowRect(window, out bounds))
                return false;
            center = new Point((bounds.left + bounds.right) / 2, (bounds.top + bounds.bottom) / 2);
            initial = Cursor.Position;
            Cursor.Position = center;
            tracking = true;
            lastReport = clock.ElapsedMilliseconds;
            samples = 0;
            return false;
        }
        bool f8 = (GetAsyncKeyState(119) & 0x8000) != 0;
        if (f8 && !measurePressed)
        {
            measuring = !measuring;
            if (measuring)
            {
                distanceX = 0;
                Log("Medición de giro iniciada. Pulsa F8 al completar 360°.");
            }
            else
            {
                c.LastCm = Math.Round(Math.Abs(distanceX) * 2.54 / Math.Max(1, c.Dpi), 2);
                Log("Giro manual estimado · " + c.LastCm + " cm");
                Save();
            }
        }
        measurePressed = f8;
        var cursor = Cursor.Position;
        int dx = cursor.X - center.X, dy = cursor.Y - center.Y;
        long now = clock.ElapsedMilliseconds;
        if (dx != 0 || dy != 0)
        {
            Cursor.Position = center;
            samples++;
            if (measuring)
                distanceX += dx;
            var delta = c.Delta(dx, dy, Down(c.Alternate));
            float k = c.Style == "Suave" ? .35f : c.Style == "Equilibrado" ? .65f : 1;
            if (c.Even)
                k *= .75f;
            filtered = new PointF(filtered.X * (1 - k) + delta.X * k, filtered.Y * (1 - k) + delta.Y * k);
            pos.X += filtered.X;
            pos.Y += filtered.Y;
            lastMove = now;
            if (!c.Observe)
            {
                if (ios)
                {
                    if (!sending && (Math.Abs(pos.X) >= 2 || Math.Abs(pos.Y) >= 2))
                    {
                        SendApple(new Binding { X = c.X, Y = c.Y, Action = "Vista" }, pos);
                        pos = PointF.Empty;
                    }
                }
                else if (touch != null)
                {
                    int x = profile.Width * c.X / 100, y = profile.Height * c.Y / 100;
                    if (!touch.Has(0))
                        touch.Set(0, new Point(x, y));
                    touch.Set(0, new Point(x + (int)pos.X, y + (int)pos.Y));
                    if (x + pos.X < 3 || y + pos.Y < 3 || x + pos.X >= profile.Width - 3 ||
                        y + pos.Y >= profile.Height - 3)
                    {
                        touch.Release(0);
                        pos = PointF.Empty;
                    }
                }
            }
        }
        else if (now - lastMove > 65)
        {
            touch?.Release(0);
            pos = PointF.Empty;
            filtered = PointF.Empty;
        }
        if ((c.Diagnostics || c.Observe) && now - lastReport >= 1000)
        {
            Log("Vista · " + samples + " muestras con movimiento en " + (now - lastReport) + " ms");
            lastReport = now;
            samples = 0;
        }
        return !c.Observe;
    }
    void LiveBinding(Binding b, int code, bool down)
    {
        if (!down)
        {
            pressed.Remove((char)code);
            touch.Release(code);
            return;
        }
        if (!pressed.Add((char)code))
            return;
        int x = (P.Width - 1) * b.X / 100, y = (P.Height - 1) * b.Y / 100,
            d = Math.Min(P.Width, P.Height) * P.Gain / 500;
        touch.Set(code, new Point(x, y));
        if (b.Action == "Mantener")
            return;
        if (b.Action != "Toque")
            touch.Set(code, new Point(x + (b.Action == "Derecha"     ? d
                                           : b.Action == "Izquierda" ? -d
                                                                     : 0),
                                      y + (b.Action == "Abajo"    ? d
                                           : b.Action == "Arriba" ? -d
                                                                  : 0)));
        touch.Release(code);
    }
    void MapTick(object sender, EventArgs e)
    {
        try
        {
            uint pid;
            IntPtr win = GetForegroundWindow();
            GetWindowThreadProcessId(win, out pid);
            bool ios = armed && Owns(wdaWindow, pid) && (link == null || win == captureWindow);
            if (!ios && (!P.Map || !Owns(mirror, pid)))
            {
                if (tracking || aiming || pressed.Count > 0 || applePressed.Count > 0)
                    SuspendAim(true);
                return;
            }
            var model = ios ? AppleMap : P;
            if (!Aim(model, ios, win))
                return;
            foreach (var b in model.Keys)
            {
                int key = Code(b.Key);
                if (key == 0)
                    continue;
                bool down = Down(b.Key);
                if (!ios && touch != null)
                {
                    LiveBinding(b, key, down);
                    continue;
                }
                var set = ios ? applePressed : pressed;
                if (!down)
                {
                    set.Remove((char)key);
                    continue;
                }
                if (!set.Add((char)key))
                    continue;
                if (ios)
                {
                    if (!sending)
                        SendApple(b);
                }
                else if (pending < 4)
                    SendInput(b);
            }
        }
        catch (Exception ex)
        {
            EndPolling();
            armed = false;
            Log("Controles desactivados · " + ex.Message);
        }
    }
}
}
namespace AlexMobile
{
sealed class Counter : Form
{
    readonly Label value;
    public Counter()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(142, 30);
        BackColor = Color.FromArgb(26, 26, 34);
        Opacity = .88;
        value = new Label { Dock = DockStyle.Fill, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter };
        Controls.Add(value);
    }
    protected override bool ShowWithoutActivation
    {
        get {
            return true;
        }
    }
    protected override CreateParams CreateParams
    {
        get {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x20 | 0x80;
            return p;
        }
    }
    public void Display(int x, int y, string text)
    {
        Location = new Point(x, y);
        value.Text = text;
        if (!Visible)
            Show();
    }
}
public partial class Dashboard
{
    readonly Timer stats = new Timer { Interval = 200 };
    Counter hud;
    long countTime;
    string usbRate;
    void CounterTick(object sender, EventArgs e)
    {
        var now = clock.ElapsedMilliseconds;
        if (now - countTime >= 1000)
        {
            int frames = System.Threading.Interlocked.Exchange(ref received, 0);
            usbRate = Math.Round(1000.0 * frames / (now - countTime)) + " FPS · entrada";
            countTime = now;
        }
        if (!prefs.ShowFps || mirror == null && player == null)
        {
            hud?.Hide();
            return;
        }
        var window = GetForegroundWindow();
        uint pid;
        GetWindowThreadProcessId(window, out pid);
        string text = Owns(mirror, pid) && liveFps != null ? liveFps + " FPS · vídeo"
                      : Owns(player, pid)                  ? usbRate
                                                           : null;
        NativeRect rect;
        if (text == null || !GetWindowRect(window, out rect))
        {
            hud?.Hide();
            return;
        }
        if (hud == null)
            hud = new Counter();
        hud.Display(rect.left + 18, rect.bottom - 58, text);
    }
}
}
