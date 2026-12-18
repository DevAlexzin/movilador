using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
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

    static void ViewerEvent(Viewer viewer, string method, EventArgs args)
    {
        typeof(Viewer).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                      .Invoke(viewer, new object[] { args });
        Application.DoEvents();
    }

    static bool FilterViewerKey(Viewer viewer, Control source, Keys key, bool down = true, bool repeat = false)
    {
        var message = Message.Create(source.Handle, down ? 0x0100 : 0x0101, (IntPtr)(int)key,
                                     repeat ? new IntPtr(0x40000000) : IntPtr.Zero);
        return viewer.PreFilterMessage(ref message);
    }

    static void TestLiveEditor()
    {
        using (var viewer = new Viewer(false, new Bitmap(360, 720)))
        {
            viewer.Show();
            Application.DoEvents();
            var commands = viewer.Controls.OfType<FlowLayoutPanel>().Single(c => c.Dock == DockStyle.Top);
            var editorHost = viewer.Controls.OfType<Panel>().Single(c => c.Dock == DockStyle.Right);
            var editor = editorHost.Controls.OfType<FlowLayoutPanel>().Single(c => c.Dock == DockStyle.Fill);
            var properties = (FlowLayoutPanel)viewer.Controls["ControlProperties"];
            var rotate = commands.Controls.OfType<Button>().Single(b => b.Text.StartsWith("Girar"));
            Check(rotate.Visible && viewer.VideoRect().Height > viewer.VideoRect().Width, "giro visible en el visor");

            commands.Controls.OfType<Button>().Single(b => b.Text == "Sensibilidad").PerformClick();
            Application.DoEvents();
            Rectangle portrait = viewer.VideoRect();
            Check(editor.Visible && portrait.Right <= editorHost.Left && portrait.Top >= commands.Bottom,
                  "panel lateral fuera del vídeo");
            var surface = viewer.Controls.Cast<Control>().Single(c => c.Dock == DockStyle.Fill);
            Check(!surface.Bounds.IntersectsWith(editorHost.Bounds) && !surface.Bounds.IntersectsWith(commands.Bounds),
                  "superficie de vídeo separada de los botones");
            Point touch = new Point(portrait.Left + portrait.Width / 3, portrait.Top + portrait.Height / 4);
            ViewerEvent(viewer, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, touch.X, touch.Y, 0));
            var processKey = typeof(Viewer).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
            Check((bool)processKey.Invoke(viewer, new object[] { new Message(), Keys.F6 }), "F6 durante la asignación");
            Application.DoEvents();
            Rectangle landscape = viewer.VideoRect();
            Check(editor.Visible && landscape.Width > landscape.Height, "giro sin cerrar el editor");
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.Q));
            Point marker = Viewer.Marker(Viewer.Hid(touch, portrait, 0), landscape, 1);
            ViewerEvent(viewer, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, marker.X, marker.Y, 0));
            Point moved = new Point(marker.X - 38, marker.Y + 22);
            ViewerEvent(viewer, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, moved.X, moved.Y, 0));
            ViewerEvent(viewer, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, moved.X, moved.Y, 0));
            var rebind = properties.Controls.OfType<Button>().Single(b => b.Text == "Cambiar tecla");
            rebind.PerformClick();
            rebind.Focus();
            Check(FilterViewerKey(viewer, rebind, Keys.E), "el editor recibe la tecla con el botón enfocado");
            FilterViewerKey(viewer, surface, Keys.E, false);
            Point other = new Point(landscape.Left + landscape.Width / 2, landscape.Bottom - 28);
            ViewerEvent(viewer, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, other.X, other.Y, 0));
            Check(FilterViewerKey(viewer, surface, Keys.Space, true, true),
                  "Espacio se asigna aunque WinForms marque la primera pulsación como repetida");
            FilterViewerKey(viewer, surface, Keys.Space, false);
            Point relocated = new Point(other.X + 50, other.Y);
            ViewerEvent(viewer, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, relocated.X, relocated.Y, 0));
            FilterViewerKey(viewer, surface, Keys.Space);
            FilterViewerKey(viewer, surface, Keys.Space, true, true);
            FilterViewerKey(viewer, surface, Keys.Space, false);
            FilterViewerKey(viewer, surface, Keys.Space);
            FilterViewerKey(viewer, surface, Keys.Space, false);
            Point aim = viewer.PointToScreen(new Point(landscape.Left + landscape.Width / 4,
                                                       landscape.Top + landscape.Height / 4));
            var dragData = new DataObject("AlexMobile.USB.Control", ((int)Keys.F2).ToString());
            ViewerEvent(viewer, "OnDragDrop", new DragEventArgs(dragData, 0, aim.X, aim.Y, DragDropEffects.Copy,
                                                                DragDropEffects.Copy));
            Check(editor.Controls.OfType<FlowLayoutPanel>().SelectMany(c => c.Controls.OfType<NumericUpDown>())
                        .Count(input => input.Visible && input.AccessibleName.StartsWith("Sensibilidad")) == 2,
                  "sensibilidad visible en el editor lateral");
            var gains = editor.Controls.OfType<FlowLayoutPanel>().SelectMany(c => c.Controls.OfType<TrackBar>()).ToArray();
            Check(gains.Length == 2 && gains.All(t => t.Visible && t.Bottom <= t.Parent.Height),
                  "ambos deslizadores caben en el panel");
            var options = editor.Controls.OfType<FlowLayoutPanel>().SelectMany(c => c.Controls.OfType<CheckBox>()).ToArray();
            Check(options.Length == 3 && options.All(o => o.Visible && o.Bottom <= o.Parent.Height),
                  "opciones de inversión y disparo visibles");
            Check(!options[0].Checked && !options[1].Checked && options[2].Checked, "ejes normales por defecto");
            options[1].Checked = true;
            options[2].Checked = false;
            gains[0].Value = 120;
            gains[1].Value = 90;
            editor.Controls.OfType<FlowLayoutPanel>().SelectMany(c => c.Controls.OfType<Button>())
                .Single(b => b.Text.StartsWith("Perfil 0,43")).PerformClick();
            Check(gains[0].Value == 43 && gains[1].Value == 15, "perfil de sensibilidad 0,43 / 0,15");
            gains[0].Value = 85;
            gains[1].Value = 54;
            var slider = properties.Controls.OfType<FlowLayoutPanel>().SelectMany(c => c.Controls.OfType<TrackBar>()).Single();
            slider.Value = 150;
            var releaseButton = properties.Controls.OfType<Button>().Single(b => b.Text.StartsWith("Mostrar / ocultar"));
            releaseButton.PerformClick();
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.E));
            Check(releaseButton.Text.StartsWith("Pulsa"), "liberar cursor rechaza una tecla ya asignada");
            Check(FilterViewerKey(viewer, surface, Keys.Tab), "la tecla Tab se guarda en lugar de cambiar de foco");
            FilterViewerKey(viewer, surface, Keys.Tab, false);
            Check(releaseButton.Text.EndsWith("Tab"), "elegir tecla para liberar el ratón");
            properties.Controls.OfType<Button>().Single(b => b.Text.StartsWith("Mostrar / ocultar")).PerformClick();
            FilterViewerKey(viewer, surface, Keys.G);
            FilterViewerKey(viewer, surface, Keys.G, false);
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.F5));
            string path = Path.Combine(Engine.Root, "teclas-usb-vertical.txt");
            Check(File.ReadAllLines(path).Contains("sens,85,54"), "persistir ajustes independientes X e Y");
            Check(File.ReadAllLines(path).Contains("axes,2,0"), "guardar inversión por eje y modo de disparo");
            Point stored = Viewer.Hid(moved, landscape, 1);
            Check(!editor.Visible && File.ReadAllLines(path).Contains((int)Keys.E + "," + stored.X + "," + stored.Y),
                  "arrastrar, reasignar y guardar tras girar");
            Point movedSpace = Viewer.Hid(relocated, landscape, 1);
            Check(File.ReadAllLines(path).Contains((int)Keys.Space + "," + movedSpace.X + "," + movedSpace.Y),
                  "una segunda pulsación mueve la tecla existente");
            string sizeEntry = "size," + (int)Keys.F2 + ",150";
            Check(File.ReadAllLines(path).Contains(sizeEntry) &&
                  File.ReadAllLines(path).Contains("cursorKey," + (int)Keys.G + ",0"),
                  "persistir tamaño y tecla única de cursor");
            var cursorLocked = typeof(Viewer).GetField("cursorLocked", BindingFlags.Instance | BindingFlags.NonPublic);
            Check(FilterViewerKey(viewer, surface, Keys.G) &&
                  (bool)cursorLocked.GetValue(viewer), "capturar y ocultar el ratón con la tecla guardada");
            FilterViewerKey(viewer, surface, Keys.G, false);
            Check(FilterViewerKey(viewer, surface, Keys.G) &&
                  !(bool)cursorLocked.GetValue(viewer), "liberar el ratón con la tecla configurada");
            FilterViewerKey(viewer, surface, Keys.G, false);
            var overlay = commands.Controls.OfType<Button>().Single(b => b.Text == "Ocultar teclas · F1");
            overlay.PerformClick();
            Check(overlay.Text == "Mostrar teclas · F1", "mostrar y ocultar teclas desde la barra");
            overlay.PerformClick();

            rotate.PerformClick();
            Application.DoEvents();
            Check(viewer.VideoRect().Height > viewer.VideoRect().Width, "botón de giro con el mapa guardado");
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.F5));
            Point saved = Viewer.Marker(stored, viewer.VideoRect(), 2);
            ViewerEvent(viewer, "OnMouseDown", new MouseEventArgs(MouseButtons.Right, 1, saved.X, saved.Y, 0));
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.Escape));
            Check(!editor.Visible && File.ReadAllLines(path).Contains((int)Keys.E + "," + stored.X + "," + stored.Y),
                  "cancelar conserva el mapa guardado");
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.F5));
            saved = Viewer.Marker(stored, viewer.VideoRect(), 2);
            ViewerEvent(viewer, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, saved.X, saved.Y, 0));
            ViewerEvent(viewer, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, saved.X, saved.Y, 0));
            Check((bool)processKey.Invoke(viewer, new object[] { new Message(), Keys.Delete }),
                  "Supr borra el control seleccionado");
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.F5));
            Check(!File.ReadAllLines(path).Any(line => line.StartsWith((int)Keys.E + ",")),
                  "guardar elimina la asignación del mapa");
            var camera = File.ReadAllLines(path).Single(line => line.StartsWith((int)Keys.F2 + ",")).Split(',');
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.F5));
            Point center = Viewer.Marker(new Point(int.Parse(camera[1]), int.Parse(camera[2])), viewer.VideoRect(), 2);
            ViewerEvent(viewer, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, center.X, center.Y, 0));
            ViewerEvent(viewer, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, center.X, center.Y, 0));
            Check(properties.Visible && slider.Value == 150, "reabrir conserva el tamaño del control");
            properties.Controls.OfType<Button>().Single(b => b.Text == "Eliminar · Supr").PerformClick();
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.F5));
            Check(!File.ReadAllLines(path).Contains(sizeEntry) &&
                  !File.ReadAllLines(path).Any(line => line.StartsWith((int)Keys.F2 + ",")),
                  "Eliminar limpia el control y su tamaño");
            viewer.Close();
        }
        string previousMap = Path.Combine(Engine.Root, "teclas-usb-horizontal-1.txt");
        string legacyEntry = (int)Keys.G + ",4000,7100";
        File.WriteAllLines(previousMap, new[] { "sens,43,15", legacyEntry });
        using (var viewer = new Viewer(false, new Bitmap(720, 360)))
        {
            viewer.Show();
            Application.DoEvents();
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.F5));
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.F5));
            Check(File.ReadAllLines(Path.Combine(Engine.Root, "teclas-usb-horizontal.txt")).Contains(legacyEntry) &&
                  File.ReadAllLines(previousMap).Contains(legacyEntry), "conservar mapas guardados por giro");
            viewer.Close();
        }
        using (var viewer = new Viewer(false, new Bitmap(360, 720)))
        {
            viewer.Show();
            Application.DoEvents();
            var commands = viewer.Controls.OfType<FlowLayoutPanel>().Single(c => c.Dock == DockStyle.Top);
            commands.Controls.OfType<Button>().Single(b => b.Text.StartsWith("Girar")).PerformClick();
            string path = Path.Combine(Engine.Root, "visor-usb-giro-vertical.txt");
            Check(viewer.VideoRect().Width > viewer.VideoRect().Height && File.ReadAllText(path) == "3",
                  "el visor recupera la rotación guardada");
            viewer.Close();
        }
    }

    static void TestSpecialBindings()
    {
        string path = Path.Combine(Engine.Root, "teclas-usb-horizontal.txt");
        File.WriteAllLines(path, new[] { "release,27,0", "112,10000,50000", "size,112,125" });
        using (var viewer = new Viewer(false, new Bitmap(720, 360)))
        {
            viewer.Show();
            Application.DoEvents();
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.F5));
            var place = typeof(Viewer).GetMethod("PlaceControl", BindingFlags.Instance | BindingFlags.NonPublic);
            var area = viewer.VideoRect();
            place.Invoke(viewer, new object[] { Keys.F24, new Point(area.Left + 90, area.Top + 70) });
            place.Invoke(viewer, new object[] { Keys.F2, new Point(area.Left + 180, area.Top + 70) });
            var firePoint = new Point(area.Left + 280, area.Top + 70);
            place.Invoke(viewer, new object[] { Keys.LButton, firePoint });
            var special = new[] { Keys.ControlKey, Keys.Tab, Keys.F1, Keys.Space };
            for (int i = 0; i < special.Length; i++)
            {
                place.Invoke(viewer, new object[] { Keys.None, new Point(area.Left + 110 + i * 70, area.Top + 140) });
                Check(FilterViewerKey(viewer, viewer, special[i]), "asignar tecla especial " + special[i]);
                FilterViewerKey(viewer, viewer, special[i], false);
            }
            var buttons = new[] { MouseButtons.Right, MouseButtons.Middle };
            for (int i = 0; i < buttons.Length; i++)
            {
                var point = new Point(area.Left + 110 + i * 70, area.Top + 210);
                place.Invoke(viewer, new object[] { Keys.None, point });
                ViewerEvent(viewer, "OnMouseDown", new MouseEventArgs(buttons[i], 1, point.X, point.Y, 0));
            }
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.F5));
            string[] saved = File.ReadAllLines(path);
            Check(saved.Contains("cursorKey,88,0") && saved.Contains("walkKey,16,0") &&
                  saved.Contains("size,134,125") && saved.Any(line => line.StartsWith("135,")),
                  "X libera el cursor, Mayús camina y el pad anterior conserva el tamaño");
            Check(saved.Any(line => line.StartsWith("2,")) && saved.Any(line => line.StartsWith("4,")),
                  "guardar clic derecho y central");
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.W));
            FilterViewerKey(viewer, viewer, Keys.ShiftKey);
            Check(viewer.Down(Keys.F24), "Mayús pulsa Caminar");
            FilterViewerKey(viewer, viewer, Keys.ShiftKey, false);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (viewer.Down(Keys.F24) && timer.ElapsedMilliseconds < 500)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            Check(viewer.Down(Keys.F23), "Caminar toca el botón y devuelve el control a WASD");
            ViewerEvent(viewer, "OnKeyUp", new KeyEventArgs(Keys.W));
            var locked = typeof(Viewer).GetField("cursorLocked", BindingFlags.Instance | BindingFlags.NonPublic);
            FilterViewerKey(viewer, viewer, Keys.X);
            FilterViewerKey(viewer, viewer, Keys.X);
            FilterViewerKey(viewer, viewer, Keys.X, false);
            Check((bool)locked.GetValue(viewer), "X captura una sola vez aunque se mantenga pulsada");
            var click = new Point(viewer.VideoRect().Left + 20, viewer.VideoRect().Top + 20);
            var center = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
            viewer.AimDelta(+3, 0);
            Check(viewer.Down(Keys.F2) &&
                  Viewer.Marker(viewer.PositionOf(Keys.F2), area, 0).X > center.X,
                  "el gesto de cámara empieza lejos del joystick izquierdo");
            viewer.AimDelta(-50000, 0);
            Check(Viewer.Marker(viewer.PositionOf(Keys.F2), area, 0).X > center.X &&
                  viewer.Down(Keys.F2), "un giro rápido sigue activo sin cruzar a WASD");
            var edge = viewer.PositionOf(Keys.F2);
            viewer.AimDelta(-24, 0);
            Check(viewer.PositionOf(Keys.F2) != edge, "giro continuo después de alcanzar el borde");
            viewer.AimDelta(1, 0);
            var micro = viewer.PositionOf(Keys.F2);
            viewer.AimDelta(1, 0);
            Check(viewer.PositionOf(Keys.F2) != micro, "movimiento subpíxel sin esperar otro fotograma");
            var worker = typeof(Viewer).GetField("worker", BindingFlags.Instance | BindingFlags.NonPublic);
            var queue = (System.Collections.Generic.LinkedList<string>)typeof(Viewer)
                .GetField("commands", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(viewer);
            using (var stub = new System.Diagnostics.Process())
            {
                worker.SetValue(viewer, stub);
                Check(FilterViewerKey(viewer, viewer, Keys.W), "el filtro captura W");
                Point stickContact = viewer.PositionOf(Keys.F23);
                Check(stickContact.Y < 50000, "W avanza desde la primera pulsación");
                viewer.AimDelta(400, 0);
                Check(viewer.Down(Keys.F23) && viewer.PositionOf(Keys.F23) == stickContact,
                      "el ratón no cancela WASD");
                Check(queue.First.Value.StartsWith("stick 0 " + stickContact.X + " " + stickContact.Y + " 192 10000 50000 194 "),
                      "W conserva el contacto de cámara en el informe USB");
                Check(FilterViewerKey(viewer, viewer, Keys.D) && (viewer.PositionOf(Keys.F23)).X > stickContact.X &&
                      (viewer.PositionOf(Keys.F23)).Y < 50000, "W+D en diagonal");
                FilterViewerKey(viewer, viewer, Keys.D, false);
                FilterViewerKey(viewer, viewer, Keys.W, false);
                Check(FilterViewerKey(viewer, viewer, Keys.A) && (viewer.PositionOf(Keys.F23)).X < stickContact.X, "A izquierda");
                FilterViewerKey(viewer, viewer, Keys.A, false);
                Check(FilterViewerKey(viewer, viewer, Keys.S) && (viewer.PositionOf(Keys.F23)).Y > 50000, "S retrocede");
                FilterViewerKey(viewer, viewer, Keys.S, false);
                Check(!viewer.Down(Keys.F23), "se suelta el joystick al terminar WASD");
                Check(queue.Last.Value.StartsWith("frame 0 ") && queue.Count(c => c.StartsWith("stick ")) == 3,
                      "cambiar a diagonal conserva el contacto y soltar termina el gesto");
                FilterViewerKey(viewer, viewer, Keys.W);
                FilterViewerKey(viewer, viewer, Keys.Space);
                var left = new MouseEventArgs(MouseButtons.Left, 1, click.X, click.Y, 0);
                var mouseDown = typeof(Viewer).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic);
                var mouseUp = typeof(Viewer).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic);
                mouseDown.Invoke(viewer, new object[] { left });
                Point fire = Viewer.Hid(firePoint, area, 0);
                Check(viewer.Down(Keys.Space) && viewer.Down(Keys.F23) && viewer.PositionOf(Keys.LButton) == fire,
                      "disparar durante el salto sin perder WASD");
                Check(!viewer.Down(Keys.F2), "el disparo toma el giro sin dejar la cámara pulsada");
                Check(queue.Last.Value.Contains(" 195 " + fire.X + " " + fire.Y),
                      "el disparo usa una identidad distinta de la cámara");
                viewer.AimDelta(55, 22);
                Point dragged = viewer.PositionOf(Keys.LButton);
                Check(dragged.X > fire.X && dragged.Y > fire.Y && viewer.Down(Keys.F23) && viewer.Down(Keys.Space),
                      "mover a la derecha y abajo al disparar sin soltar salto ni WASD");
                viewer.AimDelta(-110, -44);
                Check(viewer.PositionOf(Keys.LButton).X < fire.X && viewer.PositionOf(Keys.LButton).Y < fire.Y,
                      "mover a la izquierda y arriba al disparar");
                queue.Clear();
                viewer.AimDelta(3000, 0);
                Check(viewer.Down(Keys.F2) && viewer.Down(Keys.LButton), "continuar el giro al llegar al borde del disparo");
                Point heldFire = viewer.PositionOf(Keys.LButton);
                bool continuous = true;
                for (int i = 0; i < 225000; i++)
                {
                    Point before = viewer.PositionOf(Keys.F2);
                    viewer.AimDelta(i < 112500 ? 12 : -12, 0);
                    if (viewer.PositionOf(Keys.F2) == before || viewer.PositionOf(Keys.LButton) != heldFire ||
                        !viewer.Down(Keys.F23) || !viewer.Down(Keys.Space))
                        continuous = false;
                    if (i % 1000 == 0) queue.Clear();
                }
                Check(continuous, "225000 movimientos sin atasco ni interrupción de disparo, salto o WASD");
                mouseUp.Invoke(viewer, new object[] { left });
                var settings = viewer.Controls.OfType<Panel>().Single(c => c.Dock == DockStyle.Right)
                    .Controls.OfType<FlowLayoutPanel>().SelectMany(c => c.Controls.OfType<FlowLayoutPanel>())
                    .SelectMany(c => c.Controls.OfType<CheckBox>()).ToArray();
                foreach (var setting in settings) setting.Checked = false;
                viewer.AimDelta(4, 0);
                Point cameraStart = viewer.PositionOf(Keys.F2);
                mouseDown.Invoke(viewer, new object[] { left });
                viewer.AimDelta(55, 12);
                Check(viewer.PositionOf(Keys.F2).X > cameraStart.X && viewer.PositionOf(Keys.F2).Y > cameraStart.Y &&
                      viewer.PositionOf(Keys.LButton) == fire, "modo independiente mantiene la mira y el disparo");
                mouseDown.Invoke(viewer, new object[] { new MouseEventArgs(MouseButtons.Right, 1, click.X, click.Y, 0) });
                Check(queue.Last.Value.Split(' ').Length == 16 && viewer.Down(Keys.RButton),
                      "cinco contactos USB en el mismo informe");
                FilterViewerKey(viewer, viewer, Keys.Space, false);
                Check(!viewer.Down(Keys.Space) && viewer.Down(Keys.LButton) && viewer.Down(Keys.F23),
                      "soltar salto mantiene disparo y movimiento");
                FilterViewerKey(viewer, viewer, Keys.Space);
                Check(viewer.Down(Keys.Space) && viewer.Down(Keys.LButton), "saltar mientras se dispara");
                mouseUp.Invoke(viewer, new object[] { left });
                Check(!viewer.Down(Keys.LButton) && viewer.Down(Keys.Space) && viewer.Down(Keys.RButton),
                      "soltar disparo no suelta salto ni mira");
                FilterViewerKey(viewer, viewer, Keys.Space, false);
                FilterViewerKey(viewer, viewer, Keys.W, false);
                mouseUp.Invoke(viewer, new object[] { new MouseEventArgs(MouseButtons.Right, 1, click.X, click.Y, 0) });
                FilterViewerKey(viewer, viewer, Keys.W);
                FilterViewerKey(viewer, viewer, Keys.Space);
                mouseDown.Invoke(viewer, new object[] { left });
                ViewerEvent(viewer, "OnDeactivate", EventArgs.Empty);
                Check(!viewer.Down(Keys.LButton) && !viewer.Down(Keys.F23) && !viewer.Down(Keys.Space)
                    && !viewer.Down(Keys.F2), "perder foco suelta todos los contactos");
                FilterViewerKey(viewer, viewer, Keys.X);
                FilterViewerKey(viewer, viewer, Keys.X, false);
                worker.SetValue(viewer, null);
            }
            foreach (var pair in new[] { Tuple.Create(MouseButtons.Right, Keys.RButton),
                                         Tuple.Create(MouseButtons.Middle, Keys.MButton) })
            {
                ViewerEvent(viewer, "OnMouseDown", new MouseEventArgs(pair.Item1, 1, area.Left + 10, area.Top + 10, 0));
                Check(viewer.Down(pair.Item2), "usar control con " + pair.Item1);
                ViewerEvent(viewer, "OnMouseUp", new MouseEventArgs(pair.Item1, 1, area.Left + 10, area.Top + 10, 0));
            }
            FilterViewerKey(viewer, viewer, Keys.X);
            Check(!(bool)locked.GetValue(viewer), "X suelta el cursor");
            FilterViewerKey(viewer, viewer, Keys.X, false);
            Rectangle game = viewer.VideoRect();
            click = new Point(game.Left + 20, game.Top + 20);
            ViewerEvent(viewer, "OnKeyDown", new KeyEventArgs(Keys.W));
            ViewerEvent(viewer, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, click.X, click.Y, 0));
            Check(viewer.Down(Keys.F23) && viewer.Down(Keys.None) && viewer.PositionOf(Keys.None) == Viewer.Hid(click, game, 0),
                  "cursor libre toca donde se hace clic incluso con WASD pulsado");
            ViewerEvent(viewer, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, click.X, click.Y, 0));
            Check(viewer.Down(Keys.F23), "soltar el clic devuelve el control a WASD");
            ViewerEvent(viewer, "OnKeyUp", new KeyEventArgs(Keys.W));
            FilterViewerKey(viewer, viewer, Keys.Tab);
            Check(viewer.Down(Keys.Tab), "las teclas asignadas funcionan con el cursor libre");
            FilterViewerKey(viewer, viewer, Keys.Tab, false);
            viewer.Close();
        }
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
            bool allowed;
            Check(Direct.Describe("iPhone15,4", "27.0", out allowed).Contains("iPhone 15") && allowed, "iPhone 15 USB");
            Direct.Describe("iPhone15,4", "26.5", out allowed);
            Check(!allowed, "iOS anterior a 27");
            var stroke = Dashboard.Stroke(new Binding { Action = "Izquierda", X = 5 },
                                          new System.Drawing.Size(601, 301), 100, System.Drawing.PointF.Empty);
            Check(stroke[0].X == 30 && stroke[1].X == 0 && stroke[1].Y == 150, "gesto USB en el borde");
            string root=Path.Combine(tmp,"usb");
            Direct.Prepare(root);
            Check(Direct.Verified(root),"motor sin conexión");
            File.AppendAllText(Path.Combine(root,"AlexMedia.dll"),"test");
            Check(!Direct.Verified(root),"rechazo de DLL alterada");
            Direct.Prepare(root);
            Check(Direct.Verified(root),"reparación local");
            var rect=new System.Drawing.Rectangle(12,22,500,750);
            var corner=new System.Drawing.Point(12,22);
            Check(Viewer.Hid(corner,rect,0)==System.Drawing.Point.Empty &&
                  Viewer.Hid(corner,rect,1)==new System.Drawing.Point(0,65535),"coordenadas HID y giro");
            Check(Viewer.Explain("DEV","SESSION").Contains("desactivado"),"diagnóstico de modo desarrollador");
            Check(Viewer.Explain("BUSY","DISPLAY").Contains("9022"),"diagnóstico de pantalla ocupada");
            Check(!Viewer.Explain("datos privados","USB").Contains("privados"),"sin datos brutos del dispositivo");
            using (var failed = new System.Threading.ManualResetEventSlim())
            using (var recovered = new System.Threading.ManualResetEventSlim())
            using (var released = new System.Threading.ManualResetEventSlim())
            {
                using (var queue = new Viewer.AudioQueue(chunk =>
                {
                    if (chunk[0] == 0) throw new InvalidOperationException();
                    recovered.Set();
                }, ex => failed.Set(), () => released.Set()))
                {
                    queue.Push(new byte[] { 0 });
                    Check(failed.Wait(3000), "fallo de salida de audio aislado");
                    bool isSound;
                    var sample = Viewer.Packet(new MemoryStream(new byte[]{1,1,0,0,0,42}),out isSound);
                    Check(!isSound && sample[0] == 42, "vídeo después de un fallo de audio");
                    queue.Push(new byte[] { 1 });
                    Check(recovered.Wait(3000), "el audio puede volver tras un error");
                }
                Check(released.Wait(3000), "cierre de la cola de audio");
            }
            for(int turn=0;turn<4;turn++)
            {
                var point=new System.Drawing.Point(200,300);
                Check(Viewer.Marker(Viewer.Hid(point,rect,turn),rect,turn)==point,"posición de tecla tras giro "+turn);
            }
            var filter = new Viewer.ClickFilter();
            filter.Begin(100);
            int mx = 1, my = -1;
            Check(!filter.Accept(ref mx, ref my, 100), "un clic con vibración no mueve la cámara");
            mx = -1; my = 1;
            Check(!filter.Accept(ref mx, ref my, 102), "la vibración opuesta se cancela");
            mx = 8; my = -3;
            Check(filter.Accept(ref mx, ref my, 103) && mx == 8 && my == -3, "giro deliberado inmediato al disparar");
            filter.Begin(200);
            mx = 1; my = 0;
            Check(!filter.Accept(ref mx, ref my, 200) && !filter.Accept(ref mx, ref my, 203) &&
                  filter.Accept(ref mx, ref my, 206) && mx == 3, "el arrastre fino conserva el recorrido");
            filter.Begin(300);
            mx = 1;
            Check(!filter.Accept(ref mx, ref my, 301) && filter.Accept(ref mx, ref my, 330) && mx == 1,
                  "soltar sin arrastrar no deja movimiento pendiente");
            for (int turn = 0; turn < 4; turn++)
            {
                var origin = new Point(58471, 53897);
                var canvas = new Rectangle(20, 57, 1471, 679);
                Check(Viewer.Hid(Viewer.ExactMarker(origin, canvas, turn), canvas, turn) == origin,
                      "origen exacto del disparo con giro " + turn);
            }
            Check(Viewer.OutputSize(1920, 1080, 540) == new Size(960, 540) &&
                  Viewer.OutputSize(1170, 2532, 540) == new Size(444, 960) &&
                  Viewer.OutputSize(1920, 1080, 720) == new Size(1280, 720) &&
                  Viewer.OutputSize(1170, 2532, 720) == new Size(591, 1280) &&
                  Viewer.OutputSize(640, 360, 540) == new Size(640, 360) &&
                  Viewer.OutputSize(1920, 1080, 0) == new Size(1920, 1080),
                  "540p, 720p y nativo sin ampliar vídeo");
            var area = new System.Drawing.Rectangle(20, 40, 1000, 500);
            var center = new System.Drawing.Point(300, 300);
            Check(Viewer.StickPoint(center, 0, -1, area) == new System.Drawing.Point(300, 250) &&
                  Viewer.StickPoint(center, 1, -1, area) == new System.Drawing.Point(335, 265) &&
                  Viewer.StickPoint(area.Location, -1, -1, area) == area.Location,
                  "WASD diagonal y límites del vídeo");
            bool audio;
            Check(Viewer.Packet(new MemoryStream(new byte[]{2,1,0,0,0,123}),out audio)[0]==123 && audio,"separación de audio");
            try { Viewer.Packet(new MemoryStream(new byte[]{1,0,0,0,2}),out audio); throw new Exception(); }
            catch(InvalidDataException){Check(true,"límite de paquete HEVC");}
            if (args.Length >= 2)
                foreach (bool x86 in new[] { true, false })
                {
                    Engine.Extract(args[x86 ? 0 : 1], tmp, x86);
                    Check(Engine.Ready(Path.Combine(tmp, Engine.Folder(x86))), Engine.Folder(x86));
                }
            var fast = Profile.Fast().Arguments("abc");
            Check(fast.Contains("--max-fps=120") && fast.Contains("--video-buffer=0") && fast.Contains("--print-fps") &&
                      fast.Contains("--audio-buffer=20"),
                  "perfil 120");
            Check(Dashboard.ReadFps("INFO: 87 fps (+3 frames skipped)") == "87" &&
                      Dashboard.ReadFps("max-fps=120") == null,
                  "FPS medidos");
            if (args.Length >= 3)
            {
                Engine.ExtractApple(args[2], tmp);
                Check(Engine.AppleReady(Path.Combine(tmp, Engine.AppleFolder)), "iMirror x64");
            }
            if (args.Length >= 4)
            {
                Engine.ExtractAir(args[3], tmp);
                Check(Engine.AirReady(Path.Combine(tmp, Engine.AirFolder)), "AirPlay x64");
            }
            var air = Dashboard.AirArguments(prefs.Iphone, true);
            if (args.Length >= 5)
            {
                Engine.ExtractCable(args[4], tmp);
                Check(Engine.Hash(Cable.Player(tmp)) == Cable.PlayerHash, "FFplay x64");
            }
            var doc = new System.Xml.XmlDocument();
            doc.LoadXml(
                "<plist><dict><key>DeviceList</key><array><dict><key>DeviceID</key><integer>4</" +
                "integer><key>Properties</key><dict><key>ConnectionType</key><string>USB</string></dict></" +
                "dict><dict><key>DeviceID</key><integer>5</integer><key>Properties</key><dict><key>ConnectionType</" +
                "key><string>Network</string></dict></dict></array></dict></plist>");
            Check(Cable.Devices(doc).Single() == 4, "Apple USB sin dispositivos de red");
            using (var stream = new MemoryStream())
            {
                Action<byte, string> frame = (type, str) =>
                {
                    var bytes = System.Text.Encoding.ASCII.GetBytes(str);
                    var header = new byte[20] { 79, 66, 83, 67, 1, type, 0, 1, 0, 0,
                                                0,  0,  0,  0,  0, 0,    0, 0, 0, (byte)bytes.Length };
                    stream.Write(header, 0, 20);
                    stream.Write(bytes, 0, bytes.Length);
                };
                frame(1, "{\"kind\":\"screen\"}");
                frame(2, "{\"codec\":\"hevc\"}");
                frame(3, "video");
                frame(9, "skip");
                frame(10, "12345678");
                stream.Position = 0;
                string codec = null;
                int videos = 0, audios = 0;
                try
                {
                    Cable.Receive(stream, c => codec = c, b => videos += b.Length, b => audios += b.Length);
                }
                catch (EndOfStreamException)
                {
                }
                Check(codec == "hevc" && videos == 5 && audios == 8, "LensLink · vídeo y PCM sin micrófono");
                stream.Position = 0;
                stream.WriteByte(0);
                stream.Position = 0;
                try
                {
                    Cable.Receive(stream, null, null, null);
                    throw new Exception("Cabecera");
                }
                catch (InvalidDataException)
                {
                    Check(true, "rechazo de cabecera");
                }
            }
            var packet = Touch.Packet(0, 5, new System.Drawing.Point(300, 100), new System.Drawing.Size(1920, 1080));
            Check(packet.Length == 32 && packet[0] == 2 && packet[9] == 5 && packet[12] == 1 && packet[13] == 44 &&
                      packet[18] == 7 && packet[19] == 128 && packet[23] == 255,
                  "scrcpy · paquete táctil Android");
            var cam = p.Clone("Mouse");
            cam.Camera.Enabled = true;
            cam.Keys.Clear();
            Dashboard.ValidateCamera(cam);
            Check(cam.Arguments("abc").Contains("--mouse=disabled") && Dashboard.Code("Lateral 1") == 5 &&
                      Dashboard.Code("Espacio") == 32,
                  "captura y botones");
            var move = cam.Camera.Delta(100, 100, false);
            Check(Math.Abs(move.X - 26) < .01 && Math.Abs(move.Y - 101) < .01, "sensibilidad 0.26 / 1.01");
            cam.Camera.Jg();
            Check(cam.Camera.Rate == 250 && cam.Camera.Brake == 6 && !p.Camera.Enabled, "perfil JG independiente");
            cam.Keys.Add(new Binding { Key = "Q" });
            try
            {
                Dashboard.ValidateCamera(cam);
                throw new Exception("Conflicto");
            }
            catch (Exception ex)
            {
                Check(ex.Message.Contains("libres"), "conflicto de teclas");
            }
            Check(air.Contains("-fps 120") && air.Contains("buffer-time=50000") && air.Contains("-vsync no"),
                  "AirPlay y audio");
            Check(Wda.Gesture(new Binding(), new System.Drawing.Size(401, 201), 100).Contains("\"x\":200"),
                  "WDA toque");
            Application.EnableVisualStyles();
            TestLiveEditor();
            TestSpecialBindings();
            using (var viewer = new Viewer(false))
            {
                viewer.Show();
                Application.DoEvents();
                var bounds = viewer.Bounds;
                viewer.ToggleFullscreen();
                Application.DoEvents();
                Check(viewer.FormBorderStyle == FormBorderStyle.None &&
                      viewer.Bounds == Screen.FromControl(viewer).Bounds, "visor USB sin bordes en pantalla completa");
                viewer.ToggleFullscreen();
                Application.DoEvents();
                Check(viewer.FormBorderStyle == FormBorderStyle.Sizable && viewer.Bounds == bounds,
                      "restaurar ventana del visor");
                viewer.Close();
            }
            using (var form = new Dashboard(true))
            {
                form.Show();
                Application.DoEvents();
                foreach (var title in new[] { "iPhone", "Conexión", "Vídeo y audio", "Controles", "Mapeador",
                                              "Perfiles", "Ajustes", "Registros", "Inicio" })
                {
                    var nav = form.Controls[0].Controls.OfType<Button>().Single(b => b.Text.Trim() == title);
                    nav.PerformClick();
                    Application.DoEvents();
                    Check(nav.IsDisposed, title);
                }
                for (int i = 0; i < 2; i++)
                {
                    var page = form.Controls[1];
                    page.Controls.OfType<Panel>()
                        .SelectMany(c => c.Controls.OfType<Button>())
                        .Single(b => b.Text == "Activar 120 FPS")
                        .PerformClick();
                    Application.DoEvents();
                }
                var profile = form.Controls[1]
                                  .Controls.OfType<Panel>()
                                  .SelectMany(c => c.Controls.OfType<ComboBox>())
                                  .Single(c => c.SelectedItem is Profile);
                Check(((Profile)profile.SelectedItem).Fps == 120 && profile.Items.Count == 4, "activación repetida");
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
