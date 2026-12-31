using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows;

namespace RumbleStudio
{
    /// <summary>Charakter-Icons: je Figur das Bild der Figurenauswahl. Das kleine Gesicht benutzt das Spiel auch auf den T.U.N.I.N.G.-Karten und im Profil, deshalb bleibt es original, bis man es ausdrücklich ersetzt.</summary>
    static class Icons
    {
        /// <summary>Das dritte Bild (für die Ziehung) bleibt original. Es hat eine ganz andere Form und ist in der Runde nie zu sehen.</summary>
        public static bool Used(TextureTemplate t) { return !t.Name.Contains("Gasha"); }
        public static IEnumerable<Slot> Make(IEnumerable<TextureTemplate> textures)
        {
            var all = textures.Select(t => new { T = t, Nr = Regex.Match(t.Name, @"^Ch(\d+)/").Groups[1].Value }).GroupBy(x => x.Nr).Select(g => new { g.Key, Who = Plates.Figure(g.Key), Pick = g.FirstOrDefault(x => x.T.Name.Contains("CharaSelect")), Face = g.FirstOrDefault(x => !x.T.Name.Contains("CharaSelect")) }).OrderBy(g => g.Who[1], StringComparer.OrdinalIgnoreCase);
            foreach (var g in all)
            {
                Func<TextureTemplate, string, Slot, Slot> slot = (t, kind, main) => { string name = main == null ? g.Who[1] : L.T("Kleines Gesicht"); return new Slot { Category = Category.Icon, Id = "icon" + g.Key + kind, Title = main == null ? name : g.Who[1] + ", " + name, Short = name, Parent = main, Note = L.T("Jedes Bild geht. Mit einem PNG ohne Hintergrund sieht es aus wie bei den Originalen."), W = t.Width, H = t.Height, Clear = true, Textures = new[] { t }, Group = g.Who[1], Words = (g.Who[1] + " " + g.Who[2] + " " + g.Key).ToLowerInvariant() }; };
                Slot first = null; if (g.Pick != null) yield return first = slot(g.Pick.T, "pick", null); if (g.Face != null) yield return slot(g.Face.T, "face", first);
            }
        }

        /// <summary>Das Gesicht, das zu diesem Platz gehört, oder null.</summary>
        public static string FaceOf(string id) { var f = Catalog.Slots.FirstOrDefault(s => s.Parent != null && s.Parent.Id == id); return f == null ? null : f.Id; }
        /// <summary>Plätze samt ihren Gesichtern. Bekommt eine Figur ein neues Bild, gilt ihr altes Gesicht nicht mehr.</summary>
        public static string[] Both(IEnumerable<string> ids) { return ids.SelectMany(i => new[] { i, FaceOf(i) }).Where(i => i != null).ToArray(); }
        public static void Fresh(Document doc, string id) { var f = FaceOf(id); if (f != null) doc.Put(f, null); }
        /// <summary>Wirft Gesichter weg, deren Figur kein Bild mehr hat.</summary>
        public static Document Complete(Document doc) { foreach (var s in Catalog.In(Category.Icon).Where(s => s.Parent != null && doc.Has(s.Id) && !doc.Has(s.Parent.Id)).ToArray()) doc.Put(s.Id, null); return doc; }
        /// <summary>Liegt aus einer Mod nur das Gesicht vor, wird es auch das Bild der Figur.</summary>
        public static Document Tidy(Document doc) { foreach (var s in Catalog.In(Category.Icon).Where(s => s.Parent != null && doc.Has(s.Id) && !doc.Has(s.Parent.Id)).ToArray()) { var m = doc.Get(s.Id).Copy(); foreach (var l in m.Layers) { l.Fit = Fit.Contain; l.Scale = 1; l.X = l.Y = 0; } doc.Put(s.Parent.Id, m); } return doc; }
        static bool Open(byte[] px) { int n = 0; for (int i = 3; i < px.Length; i += 4) if (px[i] < 128) n++; return n > px.Length / 4 * 0.03; }
        /// <summary>Erste Zeile, in der wirklich etwas zu sehen ist.</summary>
        static int Top(byte[] px, int w, int h) { for (int y = 0; y < h; y++) { int n = 0; for (int x = 0; x < w; x++) if (px[(y * w + x) * 4 + 3] > 128) n++; if (n > w * 0.04) return y; } return 0; }
        /// <summary>Schneidet aus dem Bild der Figur ein Quadrat um das Gesicht. Ausschnitt, Texte und Farben bleiben, wie sie eingestellt sind.</summary>
        public static Motif Face(Motif main, Slot from, Slot to)
        {
            var m = main.Copy().Frozen(); int w = from.W * 2, h = from.H * 2; var look = new Layer { Kind = LayerKind.Image, Fit = Fit.Fill, Image = new ImageAsset { Id = "bild:gesicht", Name = "", W = w, H = h, Raw = Painter.Render(from, main, w, h) } }; AutoCrop.Place(look, to.W, to.H); double room = ((double)from.H * to.W / from.W / to.H - 1) / 2;
            // Bei ausgeschnittenen Figuren ist der Kopf ganz oben. Dort beginnt das Quadrat, mit etwas Luft. Sonst entscheidet die Suche, aber nie tiefer als die Mitte.
            int top = Top(look.Image.Raw, w, h); look.Y = top > 0 || Open(look.Image.Raw) ? Math.Max(-room, room - (top - h * 0.03) / h * from.H * to.W / from.W / to.H) : Math.Max(0, look.Y); look.Y = Math.Min(room, look.Y);
            // Lage des Quadrats im Bild der Figur, in dessen Einheiten
            double k = (double)to.W / from.W, over = (double)from.H * k / to.H, shift = look.Y;
            foreach (var l in m.Layers)
            {
                var size = l.Measure(from.W, from.H); double scale = l.Scale; l.Scale = 1; var one = l.Measure(to.W, to.H);
                if (l.Kind == LayerKind.Image && l.Fit == Fit.Stretch && l.Quarter == 0 && Math.Abs(scale - 1) < 1e-9 && l.X == 0 && l.Y == 0) { l.Fit = Fit.Fill; AutoCrop.Place(l, to.W, to.H); continue; }
                l.Scale = l.Kind == LayerKind.Text ? scale * k * Math.Min(from.W, from.H) / Math.Min(to.W, to.H) : size.Width * k / one.Width; l.Y = l.Y * over + shift;
            }
            return m;
        }
        /// <summary>
        /// Farbe und Deckkraft teilen sich beim Speichern einen Verlauf. Ohne Vorbereitung würden durchsichtige Pixel den Rand dunkel färben,
        /// deshalb bekommen sie vorher die mittlere Farbe ihres Blocks.
        /// </summary>
        public static byte[] Bleed(byte[] px, int w, int h)
        {
            for (int by = 0; by < h; by += 4) for (int bx = 0; bx < w; bx += 4)
            {
                long n = 0; int low = 255; var sum = new long[3];
                for (int y = by; y < Math.Min(h, by + 4); y++) for (int x = bx; x < Math.Min(w, bx + 4); x++) { int i = (y * w + x) * 4, a = px[i + 3]; low = Math.Min(low, a); n += a; for (int c = 0; c < 3; c++) sum[c] += px[i + c] * a; }
                if (n == 0 || low > 16) continue;
                for (int y = by; y < Math.Min(h, by + 4); y++) for (int x = bx; x < Math.Min(w, bx + 4); x++) { int i = (y * w + x) * 4; if (px[i + 3] <= 16) for (int c = 0; c < 3; c++) px[i + c] = (byte)(sum[c] / n); }
            }
            return px;
        }

        /// <summary>
        /// Packt ein Icon. Wo Farbe und Rand nicht auf einen gemeinsamen Verlauf passen, bekommt der Block getrennte Verläufe (BC7 Modus 5),
        /// sonst würden harte Ränder ausfransen.
        /// </summary>
        public static byte[] Pack(byte[] px, int w, int h, string format)
        {
            var data = BlockCodec.Encode(px, w, h, format); if (format != "BC7") return data; var now = Bc7Any.Decode(data, 0, w, h); int bw = (w + 3) / 4, bh = (h + 3) / 4;
            System.Threading.Tasks.Parallel.For(0, bh, by =>
            {
                var s = new int[64]; var old = new int[64]; var cur = new int[64]; var ci = new int[16]; var ai = new int[16];
                for (int bx = 0; bx < bw; bx++)
                {
                    int low = 255, high = 0; for (int i = 0; i < 16; i++) { int q = (Math.Min(h - 1, by * 4 + i / 4) * w + Math.Min(w - 1, bx * 4 + i % 4)) * 4; for (int c = 0; c < 4; c++) { s[i * 4 + c] = px[q + c]; old[i * 4 + c] = now[q + c]; } low = Math.Min(low, s[i * 4 + 3]); high = Math.Max(high, s[i * 4 + 3]); }
                    if (high - low < 24) continue; long before = Error(s, old); if (before < 400) continue;
                    // Enden der Farbe: die zwei sichtbaren Pixel, die am weitesten auseinanderliegen
                    int e0 = -1, e1 = -1, far = -1; for (int i = 0; i < 16; i++) if (s[i * 4 + 3] > 16) for (int j = i; j < 16; j++) if (s[j * 4 + 3] > 16) { int d = 0; for (int c = 0; c < 3; c++) d += (s[i * 4 + c] - s[j * 4 + c]) * (s[i * 4 + c] - s[j * 4 + c]); if (d > far) { far = d; e0 = i; e1 = j; } } if (e0 < 0) continue;
                    var lo = new double[3]; var hi = new double[3]; for (int c = 0; c < 3; c++) { lo[c] = s[e0 * 4 + c]; hi[c] = s[e1 * 4 + c]; } int a0 = low, a1 = high; long best = before; byte[] block = null;
                    for (int round = 0; round < 3; round++)
                    {
                        var p = new int[3]; var r = new int[3]; for (int c = 0; c < 3; c++) { p[c] = Seven(lo[c]); r[c] = Seven(hi[c]); }
                        for (int i = 0; i < 16; i++)
                        {
                            int bc = int.MaxValue, ba = int.MaxValue; for (int k = 0; k < 4; k++) { int d = 0; for (int c = 0; c < 3; c++) { int v = Mix(Wide(p[c]), Wide(r[c]), k) - s[i * 4 + c]; d += v * v; } if (d < bc) { bc = d; ci[i] = k; } int z = Math.Abs(Mix(a0, a1, k) - s[i * 4 + 3]); if (z < ba) { ba = z; ai[i] = k; } }
                            for (int c = 0; c < 3; c++) cur[i * 4 + c] = Mix(Wide(p[c]), Wide(r[c]), ci[i]); cur[i * 4 + 3] = Mix(a0, a1, ai[i]);
                        }
                        long err = Error(s, cur); if (err < best) { best = err; block = Write(p, r, a0, a1, ci, ai); } else if (round > 0) break;
                        // Enden nachziehen, sichtbare Pixel zählen mehr
                        double aa = 0, bb = 0, ab = 0; for (int i = 0; i < 16; i++) { double g = weights[ci[i]] / 64.0, f = 1 - g, m = s[i * 4 + 3] / 255.0; aa += m * f * f; bb += m * g * g; ab += m * f * g; } double det = aa * bb - ab * ab; if (Math.Abs(det) < 1e-6) break;
                        for (int c = 0; c < 3; c++) { double x = 0, y = 0; for (int i = 0; i < 16; i++) { double g = weights[ci[i]] / 64.0, m = s[i * 4 + 3] / 255.0; x += m * (1 - g) * s[i * 4 + c]; y += m * g * s[i * 4 + c]; } lo[c] = Math.Max(0, Math.Min(255, (x * bb - y * ab) / det)); hi[c] = Math.Max(0, Math.Min(255, (y * aa - x * ab) / det)); }
                    }
                    if (block != null) Buffer.BlockCopy(block, 0, data, (by * bw + bx) * 16, 16);
                }
            });
            return data;
        }
        static readonly int[] weights = { 0, 21, 43, 64 };
        static int Seven(double v) { return Math.Max(0, Math.Min(127, (int)Math.Round(v * 127 / 255))); }
        static int Wide(int v) { return v << 1 | v >> 6; }
        static int Mix(int a, int b, int k) { return ((64 - weights[k]) * a + weights[k] * b + 32) >> 6; }
        /// <summary>Abstand, wie man ihn sieht: Farbe zählt so viel, wie der Pixel deckt.</summary>
        static long Error(int[] a, int[] b) { long n = 0; for (int i = 0; i < 64; i += 4) { long d = a[i + 3] - b[i + 3]; n += 3 * d * d; for (int c = 0; c < 3; c++) { d = (a[i + c] * a[i + 3] - b[i + c] * b[i + 3]) / 255; n += d * d; } } return n; }
        static byte[] Write(int[] p, int[] r, int a0, int a1, int[] ci, int[] ai)
        {
            var bits = new bool[128]; int at = 0; Action<int, int> put = (v, n) => { for (int i = 0; i < n; i++) bits[at++] = (v >> i & 1) != 0; }; bool fc = ci[0] > 1, fa = ai[0] > 1; put(32, 6); put(0, 2);
            for (int c = 2; c >= 0; c--) { put(fc ? r[c] : p[c], 7); put(fc ? p[c] : r[c], 7); } put(fa ? a1 : a0, 8); put(fa ? a0 : a1, 8);
            for (int i = 0; i < 16; i++) put(fc ? 3 - ci[i] : ci[i], i == 0 ? 1 : 2); for (int i = 0; i < 16; i++) put(fa ? 3 - ai[i] : ai[i], i == 0 ? 1 : 2);
            var b = new byte[16]; for (int i = 0; i < 128; i++) if (bits[i]) b[i / 8] |= (byte)(1 << (i % 8)); return b;
        }
    }

    /// <summary>Die Seite mit den Charakter-Icons.</summary>
    sealed partial class MainWindow
    {
        bool OnIcons { get { return Page.Category == Category.Icon; } }
        /// <summary>Seiten mit Suche, auf denen die Plätze nach Figur sortiert sind.</summary>
        bool Grouped { get { return OnPlates || OnIcons; } }

        void IconSide(Panel p)
        {
            p.Children.Add(Label(Page.Info, "Dim", new Thickness(0, 0, 0, 14))); p.Children.Add(Label(L.T("Such oben deine Figur und klick sie an. Jedes Bild geht. Im Editor kannst du den Hintergrund entfernen, dann sieht es aus wie bei den Originalen."), "Dim", new Thickness(0, 0, 0, 14)));
            var mine = Page.Slots.Where(s => Doc.Has(s.Id) && Icons.FaceOf(s.Id) != null).ToArray(); int with = mine.Count(s => Doc.Has(Icons.FaceOf(s.Id)));
            if (mine.Length > 0)
            {
                Rule(p); p.Children.Add(Label(L.T("Kleine Gesichter"), "Head", new Thickness(0, 0, 0, 6))); p.Children.Add(Label(L.T("Die stehen auf den T.U.N.I.N.G.-Karten, im Profil und in der Runde. Sie bleiben original, außer du ersetzt sie auch.") + (with > 0 ? " " + L.F("Ersetzt: {0} von {1}.", with, mine.Length) : ""), "Dim", new Thickness(0, 0, 0, 10)));
                var row = Row(Btn(L.T("Alle ersetzen"), () => SwapFaces(mine, true)), Btn(L.T("Alle original"), () => SwapFaces(mine, false))); ((FrameworkElement)row).Margin = new Thickness(0, 0, 4, 0); p.Children.Add(row);
            }
            Rule(p); var open = Btn(L.T("Fertige Mod öffnen"), () => { var ignore = OpenMods(null); }); open.Margin = new Thickness(0, 0, 4, 0); p.Children.Add(open);
            p.Children.Add(Label(L.T("Holt die Icons aus einer Mod-Datei. Danach tauschst du nur, was dir nicht gefällt. Du kannst die Datei auch ins Fenster ziehen."), "Dim", new Thickness(0, 10, 0, 0)));
        }
        /// <summary>Im Editor: das kleine Gesicht der Figur.</summary>
        void IconParts(Panel p)
        {
            var slot = Slot; if (slot.Parent == null && !Catalog.In(Category.Icon).Any(s => s.Parent == slot)) return; Rule(p);

            if (slot.Parent != null) { p.Children.Add(Wide(Btn(L.T("Gesicht original lassen"), () => { SwapFaces(new[] { slot.Parent }, false); Open(slot.Parent); }))); return; }
            var face = Catalog.In(Category.Icon).First(s => s.Parent == slot); bool own = Doc.Has(face.Id); p.Children.Add(Label(L.T("Kleines Gesicht"), "Head", new Thickness(0, 0, 0, 8)));
            var line = new DockPanel { Margin = new Thickness(0, 0, 4, 0) }; var view = new Image(); var box = new Border { Width = 72, Height = 72, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 12, 0), Child = view }; box.SetResourceReference(Border.BackgroundProperty, "Lifted"); DockPanel.SetDock(box, Dock.Left); line.Children.Add(box);
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; right.Children.Add(Label(own ? L.T("Wird auch ersetzt.") : L.T("Bleibt original."), "Dim", new Thickness(0, 0, 0, 6))); line.Children.Add(right); p.Children.Add(line);
            if (own) { var row = Row(Btn(L.T("Ändern"), () => Open(face)), Btn(L.T("Original"), () => SwapFaces(new[] { slot }, false))); right.Children.Add((UIElement)row); } else right.Children.Add(Btn(L.T("Auch ersetzen"), () => SwapFaces(new[] { slot }, true)));
            p.Children.Add(Label(L.T("Es steht auf den T.U.N.I.N.G.-Karten, im Profil und in der Runde. Das Spiel benutzt dafür überall dasselbe Bild."), "Dim", new Thickness(0, 8, 0, 0)));
            if (!own) { view.Source = Originals.Get(face); return; } var made = Doc.Get(face.Id).Clone(); RenderThread.Tile(() => Painter.Thumb(face, made, 144, 144)).ContinueWith(t => Window.Dispatcher.BeginInvoke(new Action(() => { if (!t.IsFaulted) view.Source = t.Result; })));
        }
        /// <summary>Ersetzt die kleinen Gesichter dieser Figuren durch einen Ausschnitt aus ihrem Bild oder lässt sie wieder original.</summary>
        public async void SwapFaces(Slot[] mains, bool on)
        {
            var faces = mains.Select(s => new { Main = s, Face = Catalog.Find(Icons.FaceOf(s.Id) ?? "") }).Where(x => x.Face != null && Doc.Has(x.Face.Id) != on).ToArray(); if (faces.Length == 0 || busy) return; var before = Slot; var jobs = faces.Select(x => new { x.Main, x.Face, M = on ? Doc.Get(x.Main.Id).Clone() : null }).ToArray(); busy = true;
            try { var done = on ? await RenderThread.Heavy(() => jobs.Select(j => Icons.Face(j.M, j.Main, j.Face)).ToArray()) : null; Doc.Change(on ? L.T("Gesicht ersetzen") : L.T("Gesicht original lassen"), Icons.Both(jobs.Select(j => j.Main.Id)), () => { for (int i = 0; i < jobs.Length; i++) Doc.Put(jobs[i].Face.Id, on ? done[i] : null); }); }
            finally { busy = false; } if (Slot == before) BuildSide();
        }
    }
}
