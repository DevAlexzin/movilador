using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Net;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace AlexMobile
{
public partial class Dashboard : Form
{
    const string Repo = "https://github.com/DevAlexzin/movilador";
    const string ArtUrl = "https://cdn.imagetourls.com/uploads/tyImg/QaMsXKgT.jpg";
    const string VersionNumber = "1.5.14";
    static readonly Color Red = Color.FromArgb(211, 29, 57);
    Color bg, card, ink, dim, field;
    readonly string settings = Path.Combine(Engine.Root, "perfiles.xml"),
                    art = Path.Combine(Engine.Root, "portada.jpg");
    Preferences prefs;
    Profile P
    {
        get {
            return prefs.Profiles[prefs.Index];
        }
    }
    bool X86
    {
        get {
            return !Environment.Is64BitOperatingSystem || prefs.X86;
        }
    }
    string Dir
    {
        get {
            return Engine.Tools(X86);
        }
    }
    Panel page;
    ComboBox devices;
    Label state;
    Button start, install;
    TextBox output;
    ProgressBar progress;
    string tab = "Inicio", status = "Preparando…", logs = "", selected;
    List<Device> phones = new List<Device>();
    bool busy, scanning, closed;
    Process mirror;
    Image portrait, shot;
    readonly Timer detect = new Timer { Interval = 4000 }, keys = new Timer { Interval = 8 };
    readonly bool preview;
    static Font Face(float size, bool bold = false)
    {
        return new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    }
    static Color Hex(string hex)
    {
        return ColorTranslator.FromHtml("#" + hex);
    }
    public Dashboard(bool previewMode = false)
    {
        preview = previewMode;
        Text = "Alex Mobile  •  DevAlexzin";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1024, 660);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        Font = Face(14);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Directory.CreateDirectory(Engine.Root);
        prefs = Preferences.Load(settings);
        if (File.Exists(art))
            try
            {
                portrait = ReadImage(File.ReadAllBytes(art));
            }
            catch
            {
                Log("Selecciona otra portada en Ajustes.");
            }
        status = Engine.Ready(Dir) ? "Buscando dispositivos…" : "Falta instalar scrcpy y ADB";
        Build();
        detect.Tick += async (s, e) => await Scan();
        keys.Tick += MapTick;
        if (!preview)
        {
            stats.Tick += CounterTick;
            stats.Start();
        }
        Shown += async (s, e) =>
        {
            if (preview)
                return;
            detect.Start();
            await Scan();
            if (portrait == null)
                await GetCover();
        };
        FormClosing += (s, e) =>
        {
            if (busy || airProcess != null)
            {
                MessageBox.Show(airProcess != null ? "Cierra UxPlay desde la bandeja de Windows antes de salir."
                                                   : "Espera a que finalice la operación.");
                e.Cancel = true;
                return;
            }
            closed = true;
            stats.Stop();
            hud?.Dispose();
            CloseCable();
            detect.Stop();
            Stop();
            Save();
        };
    }
    static Image ReadImage(byte[] bytes)
    {
        using (var input = new MemoryStream(bytes)) using (var img = Image.FromStream(input)) return new Bitmap(img);
    }
    async Task GetCover()
    {
        try
        {
            using (var wc = new WebClient())
            {
                var bytes = await wc.DownloadDataTaskAsync(new Uri(ArtUrl));
                if (closed || portrait != null)
                    return;
                portrait = ReadImage(bytes);
                File.WriteAllBytes(art, bytes);
                page.Invalidate(true);
            }
        }
        catch
        {
            Log("La portada en línea no está disponible. Puedes elegir una imagen en Ajustes.");
        }
    }
    void Save()
    {
        if (preview)
            return;
        try
        {
            prefs.Save(settings);
        }
        catch (Exception e)
        {
            Log(e.Message);
            MessageBox.Show("No se pudo guardar el perfil. " + e.Message);
        }
    }
    void Log(string msg)
    {
        if (closed || string.IsNullOrWhiteSpace(msg))
            return;
        logs = DateTime.Now.ToString("HH:mm:ss") + "    " + msg + Environment.NewLine + logs;
        if (logs.Length > 16000)
            logs = logs.Substring(0, 16000);
        if (output != null && !output.IsDisposed)
            output.Text = logs;
    }
    T Add<T>(Control parent, T c, int x, int y, int w, int h)
        where T : Control
    {
        c.SetBounds(x, y, w, h);
        c.ForeColor = ink;
        parent.Controls.Add(c);
        return c;
    }
    Panel Box(Control parent, int x, int y, int w, int h)
    {
        return Add(parent, new Panel { BackColor = card }, x, y, w, h);
    }
    Label Txt(Control parent, string text, int x, int y, int w, int h = 26, int size = 14, bool bold = false,
              bool muted = false)
    {
        var c = Add(parent,
                    new Label { Text = text, AutoEllipsis = true, UseMnemonic = false, Font = Face(size, bold),
                                TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent },
                    x, y, w, h);
        if (muted)
            c.ForeColor = dim;
        return c;
    }
    Button Btn(Control parent, string text, int x, int y, int w, Action action, bool primary = false, int h = 38)
    {
        var b = Add(parent,
                    new Button { Text = text, Font = Face(14, true), Cursor = Cursors.Hand, FlatStyle = FlatStyle.Flat,
                                 BackColor = primary ? Red : field, UseVisualStyleBackColor = false },
                    x, y, w, h);
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = primary ? Hex("F02B47") : prefs.Light ? Hex("E3DFE4") : Hex("383844");
        if (primary)
            b.ForeColor = Color.White;
        b.Click += (s, e) =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Error(ex);
            }
        };
        return b;
    }
    ComboBox Choice(Control parent, int x, int y, int w, object[] values, object initial, Action<object> change)
    {
        var c = Add(parent,
                    new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
                                   BackColor = field, Font = Face(16) },
                    x, y, w, 32);
        c.Items.AddRange(values);
        c.SelectedItem = initial;
        c.SelectedIndexChanged += (s, e) =>
        {
            if (c.SelectedItem != null)
                change(c.SelectedItem);
        };
        return c;
    }
    CheckBox Toggle(Control p, string title, int x, int y, int w, bool value, Action<bool> action)
    {
        var c = Add(p, new CheckBox { Text = title, Checked = value, Font = Face(14, true) }, x, y, w, 32);
        c.CheckedChanged += (s, e) =>
        {
            action(c.Checked);
            Save();
        };
        return c;
    }
    TextBox Edit(Control p, string hint, int x, int y, int w)
    {
        return Add(
            p, new TextBox { Text = hint, BorderStyle = BorderStyle.FixedSingle, BackColor = field, Font = Face(17) },
            x, y, w, 32);
    }
    void Build()
    {
        SuspendLayout();
        while (Controls.Count > 0)
            Controls[0].Dispose();
        bg = Hex(prefs.Light ? "F2F2F5" : "0D0E12");
        card = Hex(prefs.Light ? "FFFFFF" : "191A21");
        field = Hex(prefs.Light ? "EDEDF2" : "282932");
        ink = Hex(prefs.Light ? "191920" : "F9F9FB");
        dim = Hex(prefs.Light ? "555565" : "AEB0C2");
        BackColor = bg;
        var bar = Box(this, 0, 0, 204, 660);
        var logo = Txt(bar, "A", 20, 26, 42, 42, 26, true);
        logo.TextAlign = ContentAlignment.MiddleCenter;
        logo.BackColor = Red;
        logo.ForeColor = Color.White;
        Txt(bar, "ALEX", 74, 20, 120, 32, 22, true);
        Txt(bar, "M O B I L E", 75, 47, 120, 24, 12, true, true);
        Txt(bar, "MI ESPACIO", 22, 100, 170, 20, 11, true, true);
        int i = 0;
        foreach (string title in new[] { "Inicio", "iPhone", "Conexión", "Vídeo y audio", "Controles", "Mapeador",
                                         "Perfiles", "Ajustes", "Registros" })
        {
            var t = title;
            var b = Btn(bar, "    " + t, 12, 132 + i++ * 47, 180,
                        () =>
                        {
                            if (!busy)
                            {
                                tab = t;
                                Build();
                            }
                        },
                        t == tab, 42);
            b.TextAlign = ContentAlignment.MiddleLeft;
            if (t != tab)
                b.BackColor = card;
        }
        Txt(bar, "DevAlexzin", 22, 574, 160, 28, 16, true);
        Txt(bar, "Windows   /   v" + VersionNumber, 22, 603, 175, 22, 12, false, true);
        page = Add(this, new Panel { BackColor = bg }, 228, 0, 772, 658);
        Txt(page, tab, 0, 18, 395, 46, 28, true);
        state = Txt(page, status, 394, 27, 377, 30, 13, true, true);
        state.TextAlign = ContentAlignment.MiddleRight;
        switch (tab)
        {
        case "Cámara":
            CameraPage();
            break;
        case "USB con audio":
            CablePage();
            break;
        case "iPhone":
            DirectPage();
            break;
        case "Otras conexiones":
            ApplePage();
            break;
        case "Inicio":
            Home();
            break;
        case "Conexión":
            Connection();
            break;
        case "Vídeo y audio":
            Video();
            break;
        case "Controles":
            ControlsPage();
            break;
        case "Mapeador":
            Mapper();
            break;
        case "Perfiles":
            Profiles();
            break;
        case "Ajustes":
            Settings();
            break;
        default:
            Logs();
            break;
        }
        RefreshState();
        ResumeLayout(true);
    }
    void HeroPaint(object sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var area = new Rectangle(0, 0, 772, 199);
        using (var brush = new LinearGradientBrush(area, Hex("230F1A"), Hex("BA1633"), 15f))
            g.FillRectangle(brush, area);
        using (var pen = new Pen(Color.FromArgb(40, 255, 160, 175), 2)) for (int i = 280; i < 900; i += 24)
            g.DrawLine(pen, i, 199, i + 140, 0);
        if (portrait != null)
        {
            float scale = Math.Max(340f / portrait.Width, 199f / portrait.Height);
            g.SetClip(new Rectangle(432, 0, 340, 199));
            g.DrawImage(portrait, 602 - portrait.Width * scale / 2, (199 - portrait.Height * scale) * .3f,
                        portrait.Width * scale, portrait.Height * scale);
            g.ResetClip();
            using (var brush = new LinearGradientBrush(new Rectangle(431, 0, 160, 199), Hex("71132A"),
                                                       Color.Transparent, 0f)) g.FillRectangle(brush, 432, 0, 158, 199);
        }
        else
        {
            using (var pen = new Pen(Color.FromArgb(185, 255, 255, 255), 16))
            {
                g.DrawLines(pen, new[] { new Point(527, 162), new Point(626, 40), new Point(686, 162) });
                g.DrawLine(pen, 601, 135, 661, 135);
            }
        }
    }
    void Home()
    {
        var hero = Box(page, 0, 82, 772, 199);
        hero.Paint += HeroPaint;
        Txt(hero, "A N D R O I D    /    S C R C P Y   5.1", 25, 19, 400, 24, 12, true).ForeColor = Hex("FFC4CD");
        Txt(hero, "Tu móvil en la PC", 23, 48, 440, 48, 34, true).ForeColor = Color.White;
        Txt(hero, "Conecta por USB o Wi-Fi y controla la pantalla.", 25, 97, 480, 26, 15).ForeColor = Hex("F8DFE4");
        start = Btn(hero, "Iniciar pantalla", 25, 140, 204,
                    () =>
                    {
                        if (mirror != null)
                            Stop();
                        else if (!Engine.Ready(Dir))
                            Run(Install);
                        else if (Current() == null)
                        {
                            tab = "Conexión";
                            Build();
                        }
                        else
                            Start();
                    },
                    true, 42);
        Btn(hero, "iPhone", 245, 140, 132,
            () =>
            {
                if (!busy)
                {
                    tab = "iPhone";
                    Build();
                }
            },
            false, 42);
        var a = Box(page, 0, 297, 378, 178);
        Txt(a, "Dispositivo", 18, 12, 225, 31, 18, true);
        Btn(a, "Buscar", 268, 12, 92, async () => await Scan(), false, 30);
        devices = Choice(a, 18, 58, 342, new object[0], null,
                         d =>
                         {
                             selected = ((Device)d).Id;
                             RefreshState();
                         });
        FillDevices();
        Btn(a, "Configurar conexión", 18, 111, 342,
            () =>
            {
                tab = "Conexión";
                Build();
            });
        var b = Box(page, 394, 297, 378, 178);
        Txt(b, "Perfil activo", 18, 12, 335, 32, 18, true);
        ProfileChoice(b, 18, 58, 342);
        Txt(b, P.Fps + " FPS     /     " + P.Size + " px     /     " + P.Rate + " Mbps     /     " + P.Codec.ToUpper(),
            18, 109, 352, 39, 14, true, true);
        var c = Box(page, 0, 491, 772, 146);
        Txt(c, "Primeros pasos", 20, 12, 510, 32, 18, true);
        Txt(c,
            "1    Activa la depuración USB en las opciones de desarrollador.\n2    Conecta el móvil con un cable de " +
                "datos y acepta la autorización.\n3    Selecciona tu dispositivo y pulsa Iniciar pantalla.",
            20, 49, 585, 81, 14, false, true);
        Btn(c, "Activar 120 FPS", 598, 23, 154,
            () =>
            {
                if (mirror != null || busy)
                {
                    MessageBox.Show("Detén la sesión actual antes de cambiar el perfil.");
                    return;
                }
                var fast = Profile.Fast();
                var match =
                    prefs.Profiles.FindIndex(p => (p.Name == fast.Name || p.Name.StartsWith(fast.Name + " (")) &&
                                                  p.Arguments("test") == fast.Arguments("test"));
                if (match < 0)
                {
                    fast.Name = UniqueName(fast.Name);
                    prefs.Profiles.Add(fast);
                    match = prefs.Profiles.Count - 1;
                }
                prefs.Index = match;
                Save();
                Build();
            });
        Btn(c, "Ver registros", 598, 78, 154,
            () =>
            {
                tab = "Registros";
                Build();
            });
    }
    void Connection()
    {
        var a = Box(page, 0, 82, 772, 200);
        Txt(a, "Motor de conexión", 20, 15, 690, 35, 20, true);
        Txt(a,
            "scrcpy 5.1 y ADB oficiales para Windows " + (X86 ? "32" : "64") +
                " bits. La descarga se verifica con SHA-256.",
            20, 51, 732, 32, 14, false, true);
        install = Btn(a, "Instalar motor", 20, 92, 200, () => Run(Install), true);
        Btn(a, "Actualizar dispositivos", 236, 92, 220, async () => await Scan());
        progress = Add(a, new ProgressBar(), 20, 153, 730, 12);
        var b = Box(page, 0, 298, 772, 339);
        Txt(b, "Depuración inalámbrica  ·  Android 11+", 20, 12, 730, 38, 19, true);
        Txt(b,
            "Usa una red de confianza. Activa la depuración inalámbrica y pulsa Vincular con código.\nIntroduce la " +
                "IP y el puerto de vinculación que indica el móvil. El código solo se envía a ADB.",
            20, 49, 736, 55, 14, false, true);
        var pair = Edit(b, "", 20, 118, 246);
        var pin = Edit(b, "", 280, 118, 142);
        pin.UseSystemPasswordChar = true;
        pin.MaxLength = 6;
        Txt(b, "IP:puerto de vinculación", 20, 147, 245, 28, 12, false, true);
        Txt(b, "Código de 6 dígitos", 280, 147, 165, 28, 12, false, true);
        Btn(b, "Vincular", 453, 113, 153,
            () => Run(async () =>
                      {
                          string code = pin.Text;
                          pin.Clear();
                          if (!Regex.IsMatch(code, "^[0-9]{6}$"))
                              throw new ArgumentException("Revisa el código de 6 dígitos.");
                          await Wireless("pair", pair.Text.Trim(), code);
                      }));
        Txt(b, "Después usa la IP y el puerto de conexión de la pantalla principal de depuración inalámbrica.", 20, 190,
            730, 38, 14, false, true);
        var address = Edit(b, "", 20, 245, 246);
        Txt(b, "IP:puerto de conexión", 20, 273, 280, 28, 12, false, true);
        Btn(b, "Conectar", 280, 239, 160, () => Run(() => Wireless("connect", address.Text.Trim())), true);
        Btn(b, "Desconectar", 453, 239, 153, () => Run(() => Wireless("disconnect", address.Text.Trim())));
    }
    void ProfileChoice(Panel box, int x, int y, int w)
    {
        Choice(box, x, y, w, prefs.Profiles.ToArray(), P,
               value =>
               {
                   if (mirror != null || busy)
                   {
                       MessageBox.Show("Detén la pantalla antes de cambiar de perfil.");
                       Build();
                       return;
                   }
                   prefs.Index = prefs.Profiles.IndexOf((Profile)value);
                   Save();
                   Build();
               });
    }
    void Video()
    {
        var a = Box(page, 0, 82, 772, 555);
        Txt(a, "Calidad de transmisión", 20, 18, 700, 36, 20, true);
        Txt(a, "Perfil: " + P.Name + "   ·   Los cambios se aplican al iniciar la siguiente sesión.", 20, 60, 720, 32,
            14, false, true);
        Option(a, 20, 120, "Fotogramas por segundo", new int[] { 30, 45, 60, 90, 120 }, P.Fps, v => P.Fps = v);
        Option(a, 395, 120, "Lado máximo en píxeles", new int[] { 720, 960, 1080, 1280, 1600, 1920, 2560, 3840 },
               P.Size, v => P.Size = v);
        Option(a, 20, 225, "Tasa de vídeo en Mbps", new int[] { 2, 4, 6, 8, 12, 16, 24, 32 }, P.Rate, v => P.Rate = v);
        Txt(a, "Códec de vídeo", 395, 225, 305, 28, 15, true);
        Choice(a, 395, 265, 340, new object[] { "h264", "h265", "av1" }, P.Codec,
               v =>
               {
                   P.Codec = (string)v;
                   Save();
               });
        Toggle(a, "Transmitir audio del móvil (Android 11+)", 20, 333, 380, P.Sound, v => P.Sound = v);
        Txt(a, "Búfer (ms)", 415, 333, 105, 32, 14, true);
        Choice(a, 530, 334, 175, new object[] { 10, 20, 30, 50, 80, 100 }, P.BufferMs,
               v =>
               {
                   P.BufferMs = (int)v;
                   Save();
               });
        Toggle(a, "Abrir en pantalla completa", 20, 375, 610, P.Full, v => P.Full = v);
        Toggle(a, "Mantener el móvil activo mientras carga", 20, 417, 610, P.Awake, v => P.Awake = v);
        Toggle(a, "Apagar la pantalla física durante la sesión", 20, 459, 650, P.ScreenOff, v => P.ScreenOff = v);
        Toggle(a, "Mostrar FPS abajo a la izquierda (scrcpy y LensLink USB)", 20, 502, 728, prefs.ShowFps,
               v => prefs.ShowFps = v);
    }
    void Option(Panel box, int x, int y, string label, int[] options, int current, Action<int> change)
    {
        Txt(box, label, x, y, 330, 28, 15, true);
        Choice(box, x, y + 40, 340, options.Cast<object>().ToArray(), current,
               v =>
               {
                   change((int)v);
                   Save();
               });
    }
    void ControlsPage()
    {
        var a = Box(page, 0, 82, 772, 555);
        Txt(a, "Teclado y ratón", 22, 18, 700, 34, 20, true);
        Txt(a, "En el modo normal, haz clic para tocar y arrastra para deslizar.", 22, 60, 710, 35, 15, false, true);
        Toggle(a, "Teclado físico virtual (UHID)", 22, 110, 700, P.Keyboard, v => P.Keyboard = v);
        Toggle(a, "Ratón físico virtual (UHID)", 22, 158, 700, P.Mouse, v => P.Mouse = v);
        Txt(a,
            "UHID requiere compatibilidad del móvil. Para liberar el ratón pulsa Alt izquierdo.\nSi activas el " +
                "mapeador, sus teclas sustituyen al teclado virtual.",
            22, 205, 718, 65, 14, false, true);
        Txt(a, "Sensibilidad de los deslizamientos", 22, 302, 700, 35, 18, true);
        var label = Txt(a, P.Gain + " %", 630, 354, 103, 40, 17, true);
        var slide =
            Add(a, new TrackBar { Minimum = 25, Maximum = 200, Value = P.Gain, TickFrequency = 25 }, 18, 354, 585, 52);
        slide.ValueChanged += (s, e) =>
        {
            P.Gain = slide.Value;
            label.Text = P.Gain + " %";
            Save();
        };
        Txt(a, "100 % equivale a un deslizamiento del 20 % del lado corto de la pantalla.", 22, 405, 710, 50, 14, false,
            true);
        Btn(a, "Configurar mapeador", 22, 480, 232,
            () =>
            {
                tab = "Mapeador";
                Build();
            },
            true);
    }
    void Profiles()
    {
        var a = Box(page, 0, 82, 772, 555);
        Txt(a, "Perfiles de juego", 20, 20, 700, 35, 20, true);
        Txt(a, "Cada perfil guarda vídeo, audio, controles y asignaciones de teclas.", 20, 61, 710, 33, 14, false,
            true);
        ProfileChoice(a, 20, 118, 445);
        Btn(a, "Eliminar perfil", 495, 112, 192,
            () =>
            {
                if (mirror != null || prefs.Profiles.Count == 1)
                    throw new Exception("Detén la sesión y conserva al menos un perfil.");
                if (MessageBox.Show("¿Eliminar " + P.Name + "?", "Alex Mobile", MessageBoxButtons.YesNo) !=
                    DialogResult.Yes)
                    return;
                prefs.Profiles.RemoveAt(prefs.Index);
                prefs.Index = 0;
                Save();
                Build();
            });
        Txt(a, "Duplicar el perfil actual", 20, 207, 710, 33, 18, true);
        var name = Edit(a, "", 20, 267, 445);
        name.MaxLength = 36;
        Btn(a, "Crear perfil", 495, 262, 192,
            () =>
            {
                string n = name.Text.Trim();
                if (mirror != null || n == "" ||
                    prefs.Profiles.Any(p => string.Equals(n, p.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new Exception("Detén la sesión y elige un nombre nuevo.");
                var copy = P.Clone(n);
                prefs.Profiles.Add(copy);
                prefs.Index = prefs.Profiles.Count - 1;
                Save();
                Build();
            },
            true);
        Txt(a, "Resumen del perfil", 20, 354, 700, 36, 18, true);
        Txt(a,
            P.Fps + " FPS    ·    " + P.Rate + " Mbps    ·    " + P.Size + " px    ·    " + P.Codec.ToUpper() + "\n" +
                P.Keys.Count + " teclas configuradas    ·    Sensibilidad " + P.Gain + " %",
            20, 400, 700, 86, 16, false, true);
    }
    void Settings()
    {
        var a = Box(page, 0, 82, 772, 555);
        Txt(a, "Personalización", 20, 20, 700, 32, 20, true);
        Toggle(a, "Tema claro", 20, 73, 700, prefs.Light,
               v =>
               {
                   prefs.Light = v;
                   BeginInvoke(new Action(Build));
               });
        var arch = Toggle(a, "Usar scrcpy de 32 bits", 20, 120, 700, X86,
                          v =>
                          {
                              prefs.X86 = v;
                              phones.Clear();
                              selected = null;
                              status = Engine.Ready(Dir) ? "Buscando dispositivos…" : "Falta instalar el motor";
                              BeginInvoke(new Action(Build));
                          });
        arch.Enabled = Environment.Is64BitOperatingSystem && mirror == null && !scanning;
        Btn(a, "Cambiar portada", 20, 185, 200,
            () =>
            {
                using (var d = new OpenFileDialog { Filter = "Imagen|*.jpg;*.jpeg;*.png" })
                {
                    if (d.ShowDialog() != DialogResult.OK)
                        return;
                    var img = ReadImage(File.ReadAllBytes(d.FileName));
                    img.Save(art, System.Drawing.Imaging.ImageFormat.Jpeg);
                    if (portrait != null)
                        portrait.Dispose();
                    portrait = img;
                    tab = "Inicio";
                    Build();
                }
            });
        Txt(a, "Alex Mobile   /   " + VersionNumber, 20, 285, 710, 36, 19, true);
        Txt(a,
            "Desarrollado por DevAlexzin para Windows y Android.\nUtiliza scrcpy y ADB de la distribución oficial de " +
                "Genymobile.",
            20, 329, 712, 64, 15, false, true);
        Btn(a, "Buscar actualizaciones", 20, 426, 240, () => Run(CheckUpdates), true);
        Btn(a, "Código fuente", 278, 426, 176, () => Open(Repo));
        Btn(a, "Proyecto scrcpy", 472, 426, 184, () => Open("https://github.com/Genymobile/scrcpy"));
        Txt(a, "Actualizaciones manuales desde el repositorio de DevAlexzin.", 20, 491, 700, 35, 14, false, true);
    }
    static void Open(string url)
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
    async Task CheckUpdates()
    {
        using (var w = new WebClient())
        {
            w.Headers["User-Agent"] = "AlexMobile/" + VersionNumber;
            var latest =
                new Version((await w.DownloadStringTaskAsync(
                                 "https://raw.githubusercontent.com/DevAlexzin/movilador/main/AlexMobile/VERSION"))
                                .Trim());
            if (latest.CompareTo(new Version(VersionNumber)) <= 0)
                MessageBox.Show("Tu versión está actualizada.");
            else if (MessageBox.Show("Versión " + latest + " disponible. ¿Abrir GitHub?", "Alex Mobile",
                                     MessageBoxButtons.YesNo) == DialogResult.Yes)
                Open(Repo + "/tree/main/AlexMobile");
        }
    }
    void Logs()
    {
        output = Add(page,
                     new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Text = logs,
                                   BackColor = card, BorderStyle = BorderStyle.FixedSingle, Font = Face(14) },
                     0, 82, 772, 474);
        Btn(page, "Limpiar", 0, 580, 170,
            () =>
            {
                logs = "";
                output.Clear();
            });
        Btn(page, "Copiar", 188, 580, 170,
            () =>
            {
                if (logs != "")
                    Clipboard.SetText(logs);
            });
    }
    Device Current()
    {
        return phones.FirstOrDefault(p => p.Id == selected && p.State == "device");
    }
    void FillDevices()
    {
        if (devices == null || devices.IsDisposed)
            return;
        devices.Items.Clear();
        devices.Items.AddRange(phones.ToArray());
        devices.SelectedItem = phones.FirstOrDefault(p => p.Id == selected);
    }
    void RefreshState()
    {
        state.Text = tab == "USB con audio" ? (wire == null ? "LensLink   ·   Windows x64" : "LensLink   ·   USB")
                     : iosMap && (tab == "Cámara" || tab == "Mapeador")
                         ? (armed ? "iPhone · Teclas activas" : link != null ? "iPhone · USB · Experimental" : "iPhone · WebDriverAgent")
                     : tab == "iPhone" ? DirectStatus()
                     : tab == "Otras conexiones" ? AppleStatus()
                     : mirror != null && liveFps != null ? "Android   ·   " + liveFps + " FPS renderizados"
                                                         : status;
        if (appleButton != null && !appleButton.IsDisposed)
        {
            appleButton.Enabled = Environment.Is64BitOperatingSystem && !busy && appleProcess == null;
            appleButton.Text = appleProcess != null          ? "iMirror abierto"
                               : Engine.AppleReady(appleDir) ? "Iniciar iMirror"
                                                             : "Instalar iMirror";
        }
        if (start != null && !start.IsDisposed)
        {
            start.Enabled = !busy;
            start.Text = mirror != null       ? "Detener pantalla"
                         : !Engine.Ready(Dir) ? "Instalar scrcpy + ADB"
                         : Current() == null  ? "Conectar dispositivo"
                                              : "Iniciar pantalla";
        }
        if (airButton != null && !airButton.IsDisposed)
        {
            airButton.Enabled = !busy && Environment.Is64BitOperatingSystem && airProcess == null;
            airButton.Text = airProcess != null        ? "Cerrar desde la bandeja"
                             : Engine.AirReady(airDir) ? "Iniciar AirPlay"
                                                       : "Instalar AirPlay";
        }
        if (install != null && !install.IsDisposed)
        {
            install.Enabled = !busy && mirror == null;
            install.Text = Engine.Ready(Dir) ? "Comprobar ADB" : "Instalar motor";
        }
    }
    void Error(Exception ex)
    {
        Log(ex.Message);
        MessageBox.Show(this, ex.Message, "Alex Mobile", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
    async void Run(Func<Task> action)
    {
        if (busy)
            return;
        busy = true;
        RefreshState();
        try
        {
            await action();
        }
        catch (Exception e)
        {
            Error(e);
        }
        finally
        {
            busy = false;
            RefreshState();
            await Scan();
        }
    }
    async Task Install()
    {
        if (mirror != null)
            return;
        if (Engine.Ready(Dir))
        {
            MessageBox.Show(await Engine.Text(Dir, "version"), "ADB");
            return;
        }
        if (MessageBox.Show("¿Descargar scrcpy 5.1 y ADB desde Genymobile en GitHub? Se comprobará su integridad " +
                                "antes de instalar.",
                            "Alex Mobile", MessageBoxButtons.YesNo) != DialogResult.Yes)
            return;
        status = "Descargando el motor…";
        RefreshState();
        detect.Stop();
        try
        {
            while (scanning)
                await Task.Delay(100);
            await Engine.Install(X86, n =>
                                      {
                                          if (progress != null && !progress.IsDisposed)
                                              progress.Value = Math.Max(0, Math.Min(n, 100));
                                      });
            Log("Motor verificado e instalado.");
            status = "Motor instalado";
        }
        finally
        {
            detect.Start();
            if (!Engine.Ready(Dir))
                status = "Falta instalar el motor";
        }
    }
    async Task Wireless(string mode, string endpoint, string pin = null)
    {
        if (!Engine.Ready(Dir))
            throw new Exception("Instala primero el motor.");
        if (!Engine.Endpoint(endpoint))
            throw new Exception("Indica una dirección IPv4 y el puerto, por ejemplo 192.168.1.10:37521.");
        var message = await Engine.Text(Dir, mode + " " + endpoint, pin);
        if (pin != null)
            message = message.IndexOf("successfully paired", StringComparison.OrdinalIgnoreCase) >= 0
                          ? "Vinculación completada. Usa ahora el puerto de conexión."
                          : "No se pudo vincular. Revisa el código, la IP y el puerto.";
        Log(message);
        MessageBox.Show(message, "ADB");
    }
    async Task Scan()
    {
        if (tab == "iPhone") { await ProbePhone(); return; }
        if (scanning || busy || closed || !Engine.Ready(Dir))
            return;
        scanning = true;
        try
        {
            var found = Engine.Parse(await Engine.Text(Dir, "devices -l"));
            if (closed)
                return;
            if (!phones.Select(d => d.ToString()).SequenceEqual(found.Select(d => d.ToString())))
            {
                phones = found;
                if (!phones.Any(d => d.Id == selected))
                    selected = (phones.FirstOrDefault(d => d.State == "device") ?? phones.FirstOrDefault())?.Id;
                FillDevices();
                Log("Dispositivos detectados: " + phones.Count);
            }
            status = mirror != null      ? "Pantalla activa  ·  " + sessionId
                     : Current() != null ? "Conectado  ·  " + Current().Model
                     : phones.Count == 0 ? "Sin dispositivo conectado"
                                         : "Comprueba la autorización en Android";
        }
        catch (Exception ex)
        {
            phones.Clear();
            selected = null;
            if (!closed)
                FillDevices();
            if (status != "Error de ADB")
                Log(ex.Message);
            status = "Error de ADB";
        }
        finally
        {
            scanning = false;
            if (!closed)
                RefreshState();
        }
    }
    string sessionId;
    async void Start()
    {
        if (Current() == null || mirror != null)
            return;
        if (P.Map && (P.Keys.Count == 0 && !P.Camera.Enabled || P.Width == 0 || P.Height == 0))
        {
            MessageBox.Show("Captura la pantalla y asigna una tecla en Mapeador.");
            return;
        }
        if (busy)
            return;
        if (armed)
        {
            MessageBox.Show("Desactiva las teclas de iPhone antes de iniciar Android.");
            return;
        }
        busy = true;
        RefreshState();
        try
        {
            liveFps = null;
            sessionId = selected;
            if (P.Map)
                ValidateCamera(P);
            if (P.Map && P.Camera.Enabled)
            {
                touch = await Touch.Open(Dir, sessionId, new Size(P.Width, P.Height));
            }

            var p = new Process { StartInfo = Engine.StartInfo(Dir, "scrcpy.exe", P.Arguments(sessionId)),
                                  EnableRaisingEvents = true };
            DataReceivedEventHandler read = (s, e) =>
            {
                if (!closed && e.Data != null)
                    Post(() =>
                         {
                             var fps = ReadFps(e.Data);
                             if (fps == null)
                                 Log(e.Data);
                             else if (mirror == p)
                             {
                                 liveFps = fps;
                                 RefreshState();
                             }
                         });
            };
            p.OutputDataReceived += read;
            p.ErrorDataReceived += read;
            p.Exited += (s, e) => Post(() =>
                                       {
                                           if (mirror == p)
                                           {
                                               EndPolling();
                                               mirror = null;
                                               status = "Sesión finalizada";
                                               RefreshState();
                                               if (p.ExitCode != 0)
                                                   Log("scrcpy terminó con error. Revisa el códec o la conexión.");
                                           }
                                           p.Dispose();
                                       });
            p.Start();
            mirror = p;
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            status = "Iniciando pantalla…";
            RefreshState();
            if (P.Map)
            {
                pressed.Clear();
                BeginPolling(P);
            }
        }
        catch (Exception ex)
        {
            EndPolling();
            Error(ex);
        }
        finally
        {
            busy = false;
            RefreshState();
        }
    }
    void Post(Action action)
    {
        try
        {
            if (!closed && IsHandleCreated)
                BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
        }
    }
    void Stop()
    {
        EndPolling();
        var p = mirror;
        if (p == null)
            return;
        try
        {
            if (!p.HasExited && !p.CloseMainWindow())
                p.Kill();
        }
        catch (InvalidOperationException)
        {
        }
    }
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);
    readonly HashSet<char> pressed = new HashSet<char>();
    int pending;
    async void SendInput(Binding b)
    {
        pending++;
        try
        {
            await Engine.Text(Dir, "-s " + sessionId + " " + b.Input(P.Width, P.Height, P.Gain));
        }
        catch (Exception ex)
        {
            Log(ex.Message);
        }
        finally
        {
            pending--;
        }
    }
    int xPos = 50, yPos = 50;
    void Mapper()
    {
        var model = iosMap ? AppleMap : P;
        var a = Box(page, 0, 82, 772, 555);
        Btn(a, "Android", 16, 10, 122, () => SwitchMap(false), !iosMap);
        Btn(a, link != null ? "iPhone · USB" : "iPhone · WDA", 148, 10, 155, () => SwitchMap(true), iosMap);
        Btn(a, "Editor visual", 320, 10, 193, () => Editor(model));
        Btn(a, "Cámara y ratón", 527, 10, 224,
            () =>
            {
                if (busy)
                    return;
                if (Locked())
                    throw new Exception("Detén primero la sesión o desactiva las teclas.");
                tab = "Cámara";
                Build();
            });
        var view =
            Add(a, new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, Image = shot, BackColor = Hex("0A0B0F") }, 16,
                61, 464, 332);
        var point = Txt(a, "", 16, 402, 450, 32, 14, true);
        Action update = () =>
        {
            point.Text = "X " + xPos + " %     Y " + yPos + " %     ·     " + model.Width + " × " + model.Height;
            view.Invalidate();
        };
        Func<Rectangle> rect = () =>
        {
            double scale = Math.Min((double)view.Width / shot.Width, (double)view.Height / shot.Height);
            int w = (int)(shot.Width * scale), h = (int)(shot.Height * scale);
            return new Rectangle((view.Width - w) / 2, (view.Height - h) / 2, w, h);
        };
        view.MouseClick += (s, e) =>
        {
            if (shot == null)
                return;
            var r = rect();
            if (!r.Contains(e.Location))
                return;
            xPos = (int)Math.Round((e.X - r.X) * 100.0 / r.Width);
            yPos = (int)Math.Round((e.Y - r.Y) * 100.0 / r.Height);
            update();
        };
        view.Paint += (s, e) =>
        {
            if (shot == null)
                return;
            var r = rect();
            foreach (var b in model.Keys)
            {
                int x = r.Left + b.X * r.Width / 100, y = r.Top + b.Y * r.Height / 100;
                e.Graphics.FillEllipse(Brushes.Black, x - 11, y - 11, 22, 22);
                e.Graphics.DrawString(b.Key, Font, Brushes.White, x - 6, y - 9);
            }
            using (var pen = new Pen(Color.Red, 3)) e.Graphics.DrawEllipse(pen, r.Left + xPos * r.Width / 100 - 9,
                                                                           r.Top + yPos * r.Height / 100 - 9, 18, 18);
        };
        update();
        Btn(a, "Capturar pantalla", 16, 451, 207,
            () => Run(async () =>
                      {
                          if (Locked())
                              throw new Exception("Detén el mapeador antes de capturar.");
                          if (iosMap)
                          {
                              var image = link == null ? await Wda.Capture() : await CaptureLink();
                              var previousImage = shot;
                              view.Image = shot = image;
                              if (previousImage != null)
                                  previousImage.Dispose();
                              model.Width = image.Width;
                              model.Height = image.Height;
                              update();
                              Save();
                              return;
                          }
                          var d = Current();
                          if (d == null)
                              throw new Exception("Conecta y selecciona un dispositivo Android.");
                          var img = ReadImage(await Engine.Adb(Dir, "-s " + d.Id + " exec-out screencap -p"));
                          var previous = shot;
                          view.Image = shot = img;
                          if (previous != null)
                              previous.Dispose();
                          model.Width = img.Width;
                          model.Height = img.Height;
                          update();
                          Save();
                      }),
            true);
        Txt(a, "Repite la captura si cambias de orientación.", 16, 503, 470, 30, 13, false, true);
        if (iosMap)
        {
            Btn(a, armed ? "Desactivar teclas" : "Activar teclas", 501, 53, 250, () => Run(Arm), armed, 36);
        }
        else
        {
            var enabled = Toggle(a, "Activar al iniciar", 501, 52, 255, model.Map, v => model.Map = v);
            enabled.Enabled = mirror == null;
        }
        var key = Choice(a, 501, 102, 121, buttons, "F",
                         v =>
                         {});
        var action = Choice(a, 630, 102, 121,
                            iosMap ? new object[] { "Toque", "Arriba", "Abajo", "Izquierda", "Derecha" }
                                   : new object[] { "Toque", "Mantener", "Arriba", "Abajo", "Izquierda", "Derecha" },
                            "Toque",
                            v =>
                            {});
        var list = Add(
            a,
            new ListBox { BackColor = field, BorderStyle = BorderStyle.None, Font = Face(13), IntegralHeight = false },
            501, 213, 250, 175);
        list.Items.AddRange(model.Keys.ToArray());
        list.SelectedIndexChanged += (s, e) =>
        {
            var b = list.SelectedItem as Binding;
            if (b != null)
            {
                key.SelectedItem = b.Key;
                action.SelectedItem = b.Action;
                xPos = b.X;
                yPos = b.Y;
                update();
            }
        };
        Btn(a, "Guardar tecla", 501, 151, 250,
            () =>
            {
                if (Locked())
                    throw new Exception("Detén primero el mapeador.");
                if (shot == null)
                    throw new Exception("Captura primero la pantalla.");
                string k = key.SelectedItem.ToString();
                if (!iosMap && (Code(k) <= 6 || action.SelectedItem.ToString() == "Mantener"))
                {
                    model.Camera.Enabled = true;
                    model.Map = true;
                }
                model.Keys.RemoveAll(b => b.Key == k);
                model.Keys.Add(new Binding {
                    Key = k,
                    Action = action.SelectedItem.ToString(),
                    X = xPos,
                    Y = yPos,
                });
                model.Width = shot.Width;
                model.Height = shot.Height;
                if (!iosMap && model.Camera.Enabled)
                {
                    Save();
                    Build();
                    return;
                }
                list.Items.Clear();
                list.Items.AddRange(model.Keys.ToArray());
                Save();
                update();
            });
        Btn(a, "Eliminar tecla", 501, 404, 250,
            () =>
            {
                if (Locked())
                    return;
                if (list.SelectedIndex >= 0)
                {
                    model.Keys.RemoveAt(list.SelectedIndex);
                    list.Items.RemoveAt(list.SelectedIndex);
                    Save();
                    update();
                }
            });
        Txt(a,
            iosMap && link != null ? "Captura el juego visible. Asigna puntos solo dentro del vídeo. Mantén el tamaño y el foco del visor USB."
            : iosMap ? "Requiere WebDriverAgent local (puerto 8100) y el vídeo en primer plano."
                   : "Con el mapeador activo solo se envían las teclas asignadas. Usa la ventana de scrcpy.",
            501, 452, 250, 95, 13, false, true);
    }
    [STAThread]
    public static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        if (args.Length==1 && args[0]=="--visor-usb")
        {
            try
            {
                Application.Run(new Viewer());
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("VISOR / START · " + ex.GetType().Name + " · " + ex.HResult.ToString("X8"));
                Environment.ExitCode = 1;
            }
            return;
        }
        using (var mutex = new System.Threading.Mutex(false, "Local\\DevAlexzin.AlexMobile"))
        {
            try
            {
                if (!mutex.WaitOne(0))
                {
                    MessageBox.Show("Alex Mobile ya está abierto.");
                    return;
                }
            }
            catch (System.Threading.AbandonedMutexException)
            {
            }
            try
            {
                Application.Run(new Dashboard());
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "Alex Mobile");
            }
        }
    }
}
}
