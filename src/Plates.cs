using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RumbleStudio
{
    /// <summary>Namensschilder: welche es gibt, wie sie heißen und wie man ihr Original erkennt.</summary>
    static class Plates
    {
        public const int W = 664, H = 112, Round = 9;
        // Nummer im Spiel | Anzeigename | weitere Suchwörter
        const string Figures = "093|La Brava|Manami;001|Deku|Izuku Midoriya;002|Bakugo|Katsuki;003|Uraraka|Ochaco;004|Todoroki|Shoto;005|Iida|Tenya;006|Tsuyu|Asui Froppy;007|Kaminari|Denki;008|Kirishima|Eijiro;009|Jiro|Kyoka;010|Momo|Yaoyorozu;011|Tokoyami|Fumikage;012|All Might|Toshinori;013|Aizawa|Eraser Head Shota;015|Shigaraki|Tomura;016|All For One|AFO;017|Dabi|Toya;018|Toga|Himiko;023|Endeavor|Enji Todoroki;024|Mirio|Togata Lemillion;025|Nejire|Hado;026|Tamaki|Amajiki Suneater;034|Overhaul|Chisaki;037|Twice|Jin;038|Mr. Compress|Atsuhiro;043|Hawks|Keigo;046|Kendo|Itsuka;100|Mt. Lady|Yu;101|Cementoss|;102|Ibara|Shiozaki;103|Kurogiri|;104|Monoma|Neito;105|Shinso|Hitoshi;108|Gentle Criminal|;109|Present Mic|Hizashi;111|Mirko|Rumi;114|Star and Stripe|Cathleen;115|Lady Nagant|Kaina;200|All Might (2)|Armored Toshinori;201|All For One (2)|AFO jung young;202|Deku (2)|Izuku Midoriya OFA;203|Dabi (2)|Toya;204|Todoroki (2)|Shoto";
        // Schilder ohne feste Regel, erkennbar an ihrer Farbe
        const string Special = "1001101|Grau;1001102|Mint;1001103|Blau;1001104|Rot;1001105|Sterne;1002401|Gold|10000;1002402|Gold|12 K.O.;1002403|Lila|15000;1002404|Lila|16 K.O.;4011202|Blau;4011203|Türkis;4013202|Türkis;4013203|Grün;4013204|Türkis|2;4014202|Blau;4014203|Vigilante|1;4014204|Vigilante|2;4014205|Vigilante|3;4015202|Grün;4015203|Türkis;4015204|Vigilante|1;4015205|Vigilante|2;4015206|Vigilante|3;4015207|Vigilante|4;4015208|Vigilante|5;4016202|Blau;4016203|Türkis;4017202|Grün;4017203|Türkis;4018201|Blau;4018202|Grün;4019201|Grün|1;4019202|Grün|2;4020202|Grün";
        // Verlauf für leere Plätze, damit man sein Schild an der Farbe wiederfindet
        const string Tones = "Weiß|#D9DDE0|#8E989C;Gold|#F3D163|#B98A1E;Lila|#4A2BB8|#8D2FC4;Rot|#A3201C|#5E0E0E;Grau|#A4A7AA|#6F7377;Mint|#7FE3C4|#58BE9F;Blau|#2E9BD2|#175D86;Türkis|#2C9AA8|#0F4F5C;Grün|#38A83A|#12521B;Orange|#C4561B|#4C2208;Sterne|#F7B6D2|#9AD7F0;Vigilante|#33266F|#191233";

        static readonly Dictionary<string, Brush> brushes = Tones.Split(';').Select(x => x.Split('|')).ToDictionary(x => x[0], x => { var b = new LinearGradientBrush(Painter.C(x[1]), Painter.C(x[2]), 0); b.Freeze(); return (Brush)b; });
        public static Brush Tone(string name) { Brush b; return name != null && brushes.TryGetValue(name, out b) ? b : null; }

        /// <summary>Nummer, Anzeigename und Suchwörter einer Figur.</summary>
        public static string[] Figure(string nr) { return Figures.Split(';').Select(x => x.Split('|')).FirstOrDefault(x => x[0] == nr) ?? new[] { nr, L.T("Figur ") + nr, "" }; }

        /// <summary>Legt für jede Vorlage einen Platz an: erst die allgemeinen, dann die Figuren von A bis Z, zuletzt die Seasons.</summary>
        public static IEnumerable<Slot> Make(IEnumerable<TextureTemplate> textures)
        {
            var who = Figures.Split(';').Select(x => x.Split('|')).ToDictionary(x => x[0]); var odd = Special.Split(';').Select(x => x.Split('|')).ToDictionary(x => x[0]); var list = new List<Tuple<string, Slot>>();
            var all = textures.Select(t => new { T = t, Id = Regex.Match(t.Name, @"15_(\d+)").Groups[1].Value }).OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
            foreach (var x in all)
            {
                string id = x.Id, kind = id.Substring(0, 1), mid = id.Substring(1, 3), look = id.Substring(4), group, sort, words = "", tone, extra = "", nr = "";
                if (kind == "2")
                {
                    string[] f; if (!who.TryGetValue(mid, out f)) f = new[] { mid, L.T("Figur ") + mid, "" };
                    group = f[1]; words = f[2]; sort = "2" + group; tone = look[0] == '2' ? "Weiß" : look[0] == '4' && look[1] == '0' ? "Lila" : "Gold"; if (look.StartsWith("41")) extra = "10000"; if (look.StartsWith("42")) extra = "12 K.O.";
                    if (all.Count(y => y.Id.StartsWith(id.Substring(0, 6))) > 1) nr = " " + look[2];
                }
                else
                {
                    int season = int.Parse(mid); group = kind == "1" ? L.T("Standard und Rang") : season == 20 ? "Season Plus 1" : "Season " + (season == 11 ? 12 : season); sort = kind == "1" ? "1" : "4" + mid; string[] s;
                    if (odd.TryGetValue(id, out s)) { tone = s[1]; if (s.Length > 2) { if (s[2].Length == 1) nr = " " + s[2]; else extra = s[2]; } }
                    else if (kind == "1") { tone = look[0] == '3' ? "Lila" : "Rot"; extra = look[2] + L.T(" Abzeichen"); }
                    else tone = look == "301" ? "Lila" : look == "302" ? "Rot" : look == "601" ? "Grau" : look == "602" ? "Blau" : "Orange"; if (look[0] == '6') extra = "Level 55";
                }
                string name = L.T(tone) + nr + (extra == "" ? "" : ", " + extra);
                list.Add(Tuple.Create(sort, new Slot { Category = Category.Plate, Id = "plate" + id, Title = group + ", " + name, Short = name, Note = L.T("Der Balken hinter deinem Namen. Das Spiel schreibt deinen Namen darüber.") + " (" + id + ")", W = W, H = H, Round = Round, Textures = new[] { x.T }, Group = group, Tone = tone, Words = (group + " " + words + " " + name + " " + id).ToLowerInvariant() }));
            }
            return list.OrderBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).Select(x => x.Item2);
        }

        /// <summary>Rundet die Ecken durchsichtig ab, so wie bei den Originalen.</summary>
        public static byte[] Corners(byte[] px, int w, int h)
        {
            for (int y = 0; y < Round; y++) for (int x = 0; x < Round; x++)
            {
                int hit = 0; for (int k = 0; k < 64; k++) { double dx = Round - x - (k % 8 + 0.5) / 8, dy = Round - y - (k / 8 + 0.5) / 8; if (dx * dx + dy * dy <= Round * Round) hit++; }
                byte a = (byte)(hit * 255 / 64); px[(y * w + x) * 4 + 3] = px[(y * w + w - 1 - x) * 4 + 3] = px[((h - 1 - y) * w + x) * 4 + 3] = px[((h - 1 - y) * w + w - 1 - x) * 4 + 3] = a;
            }
            // Farbe und Deckkraft teilen sich im Block einen Verlauf. In den Eckblöcken bekommt die Rundung den Vorrang, dort reicht eine Farbe.
            for (int c = 0; c < 4; c++) for (int k = 0; k < 9; k++)
            {
                int x0 = c % 2 == 0 ? k % 3 * 4 : w - 4 - k % 3 * 4, y0 = c < 2 ? k / 3 * 4 : h - 4 - k / 3 * 4, n = 0, low = 255; var sum = new int[3];
                for (int i = 0; i < 16; i++) { int q = ((y0 + i / 4) * w + x0 + i % 4) * 4; low = Math.Min(low, px[q + 3]); for (int j = 0; j < 3; j++) sum[j] += px[q + j] * px[q + 3]; n += px[q + 3]; } if (low == 255 || n == 0) continue;
                for (int i = 0; i < 16; i++) for (int j = 0; j < 3; j++) px[((y0 + i / 4) * w + x0 + i % 4) * 4 + j] = (byte)(sum[j] / n);
            }
            return px;
        }
    }

    /// <summary>
    /// BC7 im Modus 6: ein Farbverlauf je Block mit 16 Stufen, Deckkraft inklusive. Das reicht für alles, was die App selbst schreibt.
    /// Blöcke fremder Programme in anderen Modi entpackt Bc7Any.
    /// </summary>
    static class Bc7
    {
        static readonly int[] weights = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 }; static readonly byte[] near = Enumerable.Range(0, 65).Select(v => (byte)Enumerable.Range(0, 16).OrderBy(i => Math.Abs(weights[i] - v)).First()).ToArray();

        public static byte[] Encode(byte[] px, int w, int h)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4; var dst = new byte[bw * bh * 16];
            Parallel.For(0, bh, () => new Block(), (by, state, b) => { for (int bx = 0; bx < bw; bx++) { b.Load(px, w, h, bx * 4, by * 4); b.Write(dst, (by * bw + bx) * 16); } return b; }, b => { }); return dst;
        }
        /// <summary>Liefert null, wenn ein Block in einem anderen Modus gespeichert ist.</summary>
        public static byte[] Decode(byte[] s, int offset, int w, int h)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4; for (int i = 0; i < bw * bh; i++) if ((s[offset + i * 16] & 127) != 64) return null; var d = new byte[w * h * 4];
            Parallel.For(0, bh, by =>
            {
                var e = new int[8];
                for (int bx = 0; bx < bw; bx++)
                {
                    int o = offset + (by * bw + bx) * 16; ulong lo = BitConverter.ToUInt64(s, o), hi = BitConverter.ToUInt64(s, o + 8); int p0 = (int)(lo >> 63), p1 = (int)(hi & 1);
                    for (int c = 0; c < 8; c++) e[c] = (int)(lo >> (7 + c * 7) & 127) << 1 | (c % 2 == 0 ? p0 : p1); int at = 1;
                    for (int i = 0; i < 16; i++)
                    {
                        int n = i == 0 ? 3 : 4, q = weights[(int)(hi >> at) & ((1 << n) - 1)], x = bx * 4 + i % 4, y = by * 4 + i / 4; at += n; if (x >= w || y >= h) continue; int k = (y * w + x) * 4;
                        d[k + 2] = Mix(e[0], e[1], q); d[k + 1] = Mix(e[2], e[3], q); d[k] = Mix(e[4], e[5], q); d[k + 3] = Mix(e[6], e[7], q);
                    }
                }
            });
            return d;
        }
        static byte Mix(int a, int b, int q) { return (byte)(((64 - q) * a + q * b + 32) >> 6); }

        sealed class Block
        {
            readonly float[] v = new float[64]; readonly float[] lo = new float[4], hi = new float[4]; readonly int[] a = new int[4], b = new int[4], ba = new int[4], bb = new int[4]; readonly byte[] idx = new byte[16], best = new byte[16]; float err; int bp0, bp1;
            public void Load(byte[] s, int w, int h, int x0, int y0) { for (int i = 0; i < 16; i++) { int k = (Math.Min(h - 1, y0 + i / 4) * w + Math.Min(w - 1, x0 + i % 4)) * 4; v[i * 4] = s[k + 2]; v[i * 4 + 1] = s[k + 1]; v[i * 4 + 2] = s[k]; v[i * 4 + 3] = s[k + 3]; } }
            static int Q(float x, int p) { int q = (int)Math.Round((x - p) / 2); return (q < 0 ? 0 : q > 127 ? 127 : q) << 1 | p; }
            bool Try()
            {
                bool better = false;
                for (int p = 0; p < 4; p++)
                {
                    int p0 = p & 1, p1 = p >> 1; float len = 0; for (int c = 0; c < 4; c++) { a[c] = Q(lo[c], p0); b[c] = Q(hi[c], p1); len += (b[c] - a[c]) * (b[c] - a[c]); } float sum = 0;
                    for (int i = 0; i < 16; i++)
                    {
                        float t = 0; if (len > 0) { for (int c = 0; c < 4; c++) t += (v[i * 4 + c] - a[c]) * (b[c] - a[c]); t = t / len * 64; } int n = near[t < 0 ? 0 : t > 64 ? 64 : (int)(t + 0.5f)], q = weights[n]; idx[i] = (byte)n;
                        for (int c = 0; c < 4; c++) { float d = v[i * 4 + c] - (((64 - q) * a[c] + q * b[c] + 32) >> 6); sum += d * d; }
                    }
                    if (sum < err) { err = sum; better = true; bp0 = p0; bp1 = p1; Array.Copy(a, ba, 4); Array.Copy(b, bb, 4); Buffer.BlockCopy(idx, 0, best, 0, 16); }
                }
                return better;
            }
            // Bestmögliche Enden zur gefundenen Verteilung (kleinste Quadrate).
            bool Solve()
            {
                float aa = 0, bq = 0, ab = 0; for (int i = 0; i < 16; i++) { float q = weights[best[i]] / 64f, r = 1 - q; aa += r * r; bq += q * q; ab += r * q; } float det = aa * bq - ab * ab; if (Math.Abs(det) < 1e-5f) return false;
                for (int c = 0; c < 4; c++) { float x = 0, y = 0; for (int i = 0; i < 16; i++) { float q = weights[best[i]] / 64f; x += (1 - q) * v[i * 4 + c]; y += q * v[i * 4 + c]; } lo[c] = Math.Max(0, Math.Min(255, (x * bq - y * ab) / det)); hi[c] = Math.Max(0, Math.Min(255, (y * aa - x * ab) / det)); }
                return true;
            }
            public void Write(byte[] dst, int o)
            {
                err = float.MaxValue; var m = new float[4]; for (int i = 0; i < 64; i++) m[i % 4] += v[i] / 16; var cov = new float[16]; for (int i = 0; i < 16; i++) for (int c = 0; c < 4; c++) for (int d = 0; d < 4; d++) cov[c * 4 + d] += (v[i * 4 + c] - m[c]) * (v[i * 4 + d] - m[d]);
                int top = 0; for (int c = 1; c < 4; c++) if (cov[c * 5] > cov[top * 5]) top = c; var ax = new[] { cov[top * 4], cov[top * 4 + 1], cov[top * 4 + 2], cov[top * 4 + 3] };
                for (int k = 0; k < 8; k++) { var n = new float[4]; float big = 0; for (int c = 0; c < 4; c++) { for (int d = 0; d < 4; d++) n[c] += cov[c * 4 + d] * ax[d]; big = Math.Max(big, Math.Abs(n[c])); } if (big < 1e-6f) break; for (int c = 0; c < 4; c++) ax[c] = n[c] / big; }
                float len = 0, min = 0, max = 0; foreach (float x in ax) len += x * x; if (len > 0) { len = (float)Math.Sqrt(len); for (int c = 0; c < 4; c++) ax[c] /= len; for (int i = 0; i < 16; i++) { float t = 0; for (int c = 0; c < 4; c++) t += (v[i * 4 + c] - m[c]) * ax[c]; min = Math.Min(min, t); max = Math.Max(max, t); } }
                for (int c = 0; c < 4; c++) { lo[c] = Math.Max(0, Math.Min(255, m[c] + ax[c] * min)); hi[c] = Math.Max(0, Math.Min(255, m[c] + ax[c] * max)); } Try(); for (int k = 0; k < 5 && err > 0 && Solve(); k++) if (!Try()) break;
                var e0 = ba; var e1 = bb; int q0 = bp0, q1 = bp1; bool flip = best[0] > 7; if (flip) { e0 = bb; e1 = ba; q0 = bp1; q1 = bp0; }
                ulong x0 = 64, x1 = (ulong)q1; for (int c = 0; c < 4; c++) { x0 |= (ulong)(e0[c] >> 1) << (7 + c * 14); x0 |= (ulong)(e1[c] >> 1) << (14 + c * 14); } x0 |= (ulong)q0 << 63; int at = 1; for (int i = 0; i < 16; i++) { x1 |= (ulong)(flip ? 15 - best[i] : best[i]) << at; at += i == 0 ? 3 : 4; }
                Buffer.BlockCopy(BitConverter.GetBytes(x0), 0, dst, o, 8); Buffer.BlockCopy(BitConverter.GetBytes(x1), 0, dst, o + 8, 8);
            }
        }
    }

    /// <summary>Die Seite mit den Namensschildern: Suche und ein Bild für viele Schilder auf einmal.</summary>
    sealed partial class MainWindow
    {
        readonly TextBox search = new TextBox { Width = 190, Height = 32, Padding = new Thickness(14, 3, 3, 2) }; Grid searchBox;
        bool OnPlates { get { return Page.Category == Category.Plate; } }
        /// <summary>Plätze, die gerade auf der Wand zu sehen sind.</summary>
        public Slot[] Shown { get { if (!Grouped || search.Text.Trim() == "") return Page.Slots; var w = search.Text.Trim().ToLowerInvariant().Split(' ').Where(x => x != "").ToArray(); return Page.Slots.Where(s => w.All(s.Words.Contains)).ToArray(); } }

        UIElement SearchBox()
        {
            if (searchBox != null) return searchBox; searchBox = new Grid(); searchBox.Children.Add(search); System.Windows.Automation.AutomationProperties.SetName(search, L.T("Figur suchen"));
            var icon = new TextBlock { Text = "\uE721", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false }; var hint = new TextBlock { Text = L.T("Figur suchen"), Margin = new Thickness(31, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            foreach (var t in new[] { icon, hint }) { t.SetResourceReference(TextBlock.ForegroundProperty, "DimInk"); searchBox.Children.Add(t); }
            search.ToolTip = L.T("Strg+F"); search.TextChanged += (s, e) => { hint.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Hidden; if (Slot != null || !Grouped) return; Selection.Clear(); BuildWall(); BuildSide(); }; return searchBox;
        }
        /// <summary>Überschrift einer Figur mit dem Knopf, der ein Bild auf alle ihre Schilder legt.</summary>
        UIElement PlateHead(string name, Slot[] slots)
        {
            var d = new DockPanel { Margin = new Thickness(14, wallStack.Children.Count == 0 ? 0 : 14, 14, 0) }; if (slots.Length > 1) { var all = Btn(L.T("Ein Bild für alle ") + slots.Length, () => PickImages(null, slots), "Quiet", L.T("Legt dasselbe Bild auf jedes Schild in dieser Gruppe")); all.MinHeight = 28; DockPanel.SetDock(all, Dock.Right); d.Children.Add(all); }
            var t = Label(name, "Head", new Thickness(0)); t.VerticalAlignment = VerticalAlignment.Center; d.Children.Add(t); return d;
        }
        void PlateSide(Panel p)
        {
            var now = Shown; bool part = now.Length < Page.Slots.Length; p.Children.Add(Label(Page.Info, "Dim", new Thickness(0, 0, 0, 14)));
            var add = Btn(part ? L.F("Ein Bild für diese {0}", now.Length) : L.T("Ein Bild für alle Schilder"), () => PickImages(null, now), "Primary"); add.MinHeight = 36; add.Margin = new Thickness(0, 0, 4, 0); add.IsEnabled = now.Length > 0; p.Children.Add(add);
            p.Children.Add(Label(L.T("Du weißt nicht, welches Schild du ausgerüstet hast? Dann nimm einfach alle, dann ist deins sicher dabei. Bei mehreren Bildern werden sie der Reihe nach verteilt."), "Dim", new Thickness(0, 10, 0, 0)));
            Rule(p); p.Children.Add(Label(L.T("Nur ein Schild"), "Head", new Thickness(0, 0, 0, 6))); p.Children.Add(Label(Originals.Any ? L.T("Such oben deine Figur und klick auf das Schild, das du im Spiel trägst. Die blassen Bilder sind die Originale, sie bleiben im Spiel, bis du sie ersetzt.") : L.T("Such oben deine Figur und klick auf das Schild mit der passenden Farbe. Leere Schilder bleiben im Spiel original."), "Dim", new Thickness(0)));
        }
        /// <summary>Im Editor: das fertige Motiv mit Ausschnitt und Texten auf weitere Schilder legen.</summary>
        void PlateCopy(Panel p)
        {
            var group = Page.Slots.Where(s => s.Group == Slot.Group).ToArray(); Rule(p); p.Children.Add(Label(L.T("Auch für andere Schilder"), "Head", new Thickness(0, 0, 0, 8)));
            if (group.Length > 1) p.Children.Add(Wide(Btn(L.T("Alle von ") + Slot.Group + " (" + group.Length + ")", () => CopyTo(group)))); p.Children.Add(Wide(Btn(L.F("Alle {0} Schilder", Page.Slots.Length), () => CopyTo(Page.Slots))));
            p.Children.Add(Label(L.T("Kopiert dieses Motiv mit Ausschnitt und Texten. Vorhandene Bilder dort werden ersetzt."), "Dim", new Thickness(0, 4, 0, 0)));
        }
        static Button Wide(Button b) { b.Margin = new Thickness(0, 0, 4, 6); return b; }
        public void CopyTo(Slot[] slots)
        {
            var goal = slots.Where(s => s != Slot).ToArray(); if (goal.Length == 0 || !Doc.Has(Slot.Id)) return; var from = Doc.Get(Slot.Id);
            Doc.Change(L.T("Auf Schilder kopieren"), goal.Select(s => s.Id), () => { foreach (var g in goal) Doc.Put(g.Id, from.Copy()); }); ShowToast(L.F("Auf {0} Schilder kopiert.", goal.Length), true, true);
        }
        /// <summary>Verteilt Bilder reihum auf viele Plätze. Der Ausschnitt wird je Bild nur einmal gesucht.</summary>
        void Spread(ImageAsset[] images, Slot[] goal)
        {
            if (goal.Length == 0 || images.Length == 0) return; var ready = new Dictionary<string, Layer>(); Func<int, Slot, Layer> layer = (i, s) => { Layer l; string key = i + "|" + s.W + "x" + s.H; if (!ready.TryGetValue(key, out l)) ready[key] = l = ImageLayer(images[i], s); return l.Copy(); };
            Doc.Change(L.F("{0} Schilder belegen", goal.Length), goal.Select(s => s.Id), () => { for (int i = 0; i < goal.Length; i++) { var m = new Motif(); m.Layers.Add(layer(i % images.Length, goal[i])); Doc.Put(goal[i].Id, m); } }); ShowToast(L.F("{0} Schilder belegt.", goal.Length), true, true);
        }
        void FindPlate() { if (!Grouped) Show(Pages.First(p => p.Category == Category.Plate)); else if (Slot != null) Back(); search.Focus(); search.SelectAll(); }
    }
}
