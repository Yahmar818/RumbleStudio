using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;

namespace RumbleStudio
{
    /// <summary>Setzt Motive in Spieltexturen um.</summary>
    static class Composer
    {
        /// <summary>Welches Motiv ein Posterplatz zeigt: das eigene, sonst reihum die vorhandenen der Fläche.</summary>
        public static Slot PosterSource(Surface s, int position, Document doc)
        {
            if (doc.Has(s.Slots[position].Id)) return s.Slots[position];
            var used = s.Slots.Where(x => doc.Has(x.Id)).ToArray(); return used.Length == 0 ? null : used[position % used.Length];
        }
        /// <summary>Inventar und Rückseite erben das Motiv der Vorderseite.</summary>
        public static Slot CardSource(string part, Document doc)
        {
            foreach (var id in part == "hud" ? new[] { "hud", "box" } : new[] { "box" }) if (doc.Has(id)) return Catalog.Find(id);
            return null;
        }
        public static List<TextureTemplate> TexturesFor(Category c, Document doc)
        {
            var used = Catalog.In(c).Where(s => doc.Has(s.Id)).ToList(); var set = new HashSet<TextureTemplate>(); if (used.Count == 0) return new List<TextureTemplate>();
            foreach (var s in used) foreach (var t in s.Textures) set.Add(t);
            if (c == Category.Title) foreach (var t in Catalog.Textures.Where(t => t.Group == 1)) set.Add(t);
            if (c == Category.Card)
            {
                set.Add(Catalog.Texture("T_ui_HUD_Su011"));
                if (doc.Has("box")) foreach (var n in new[] { "T_Su011_Item_D", "T_Su011_Item_ColorMask", "T_ef_Rainbow_Supply" }) set.Add(Catalog.Texture(n));
            }
            return Catalog.Textures.Where(set.Contains).ToList();
        }

        static void Put(byte[] dst, int dw, byte[] src, Int32Rect r) { for (int y = 0; y < r.Height; y++) Buffer.BlockCopy(src, y * r.Width * 4, dst, ((r.Y + y) * dw + r.X) * 4, r.Width * 4); }

        /// <summary>Fertige Pixel einer Textur oder null, wenn sie unverändert aus der Vorlage kommt.</summary>
        public static byte[] Compose(TextureTemplate t, Document doc)
        {
            int W = t.Width, H = t.Height;
            if (t.Group == 0) { var slot = Catalog.In(Category.Loading).First(s => s.Textures.Contains(t)); return Painter.Render(slot, doc.Get(slot.Id), W, H); }
            if (t.Group == 1) return t.ShortName == "T_ui_S1S2_Title_BG" ? Title(doc, W, H) : null;
            if (t.Group == 2)
            {
                if (t.ShortName == "T_ui_HUD_Su011")
                {
                    var d = new byte[W * H * 4]; var s = CardSource("hud", doc); Put(d, W, Painter.Render(s, doc.Get(s.Id), CardParts.Icon.Width, CardParts.Icon.Height), CardParts.Icon); Pixels.Over(d, CardParts.IconFrame); return d;
                }
                if (t.ShortName != "T_Su011_Item_D") return null;
                var sheet = new byte[W * H * 4]; var f = CardSource("box", doc); var b = CardSource("back", doc); var rr = CardParts.Rear;
                Put(sheet, W, Painter.Render(f, doc.Get(f.Id), CardParts.Front.Width, CardParts.Front.Height), CardParts.Front);
                Put(sheet, W, Pixels.Orient(Painter.Render(b, doc.Get(b.Id), rr.Width, rr.Height), rr.Width, rr.Height, 0, true), rr);
                Pixels.Over(sheet, CardParts.SheetFrame); return sheet;
            }
            if (t.Group == 4) { var s = Catalog.In(Category.Plate).First(x => x.Textures[0] == t); return Plates.Corners(Painter.Render(s, doc.Get(s.Id), W, H), W, H); }
            if (t.Group == 5) { var s = Catalog.In(Category.Icon).First(x => x.Textures[0] == t); return Icons.Bleed(Painter.Render(s, doc.Get(s.Id), W, H), W, H); }
            if (Catalog.Fixed.ContainsKey(t)) return null;
            return Poster(t, doc);
        }
        /// <summary>
        /// Dieser Teil der Titeltextur (1920 × 1081) füllt im Spiel einen 16:9-Bildschirm. An einem Screenshot ausgemessen:
        /// Das Spiel zeichnet das Bild größer als den Schirm und dabei etwas zu hoch, der Rand ist nie zu sehen.
        /// </summary>
        public static readonly Int32Rect TitleArea = new Int32Rect(240, 155, 1440, 772);
        /// <summary>Legt das Motiv genau in den sichtbaren Teil. Außen läuft es gespiegelt weiter, falls ein breiterer Bildschirm mehr zeigt.</summary>
        static byte[] Title(Document doc, int W, int H)
        {
            var a = TitleArea; var s = Painter.Render(Catalog.Find("title"), doc.Get("title"), a.Width, a.Height); var d = new byte[W * H * 4]; Func<int, int, int> mirror = (v, n) => v < 0 ? -1 - v : v >= n ? 2 * n - 1 - v : v;
            for (int y = 0; y < H; y++) { int sy = mirror(y - a.Y, a.Height) * a.Width; for (int x = 0; x < W; x++) Buffer.BlockCopy(s, (sy + mirror(x - a.X, a.Width)) * 4, d, (y * W + x) * 4, 4); }
            return d;
        }
        static byte[] Poster(TextureTemplate t, Document doc)
        {
            int W = t.Width, H = t.Height; var d = new byte[W * H * 4]; var surf = Catalog.Surfaces.FirstOrDefault(s => s.Main == t);
            for (int i = 0; i < d.Length; i++) d[i] = 255;
            if (surf == null)
            {
                // Masken: alles sichtbar, beim Aufkleberblatt nur die drei Aufkleber.
                if (t.ShortName != "T_st01_stickerA_02_Mask") return d; var stick = Catalog.Surfaces.Single(s => s.Key == "stick"); int f = stick.Main.Width / W;
                for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                    if (!stick.Cells.Any(c => x * f >= c.Bounds.X && x * f < c.Bounds.X + c.Bounds.Width && y * f >= c.Bounds.Y && y * f < c.Bounds.Y + c.Bounds.Height)) { int i = (y * W + x) * 4; d[i] = d[i + 1] = d[i + 2] = 0; }
                // Kleine weiße Ecke oben rechts wie im Original erhalten.
                for (int y = 0; y < 16; y++) for (int x = y < 4 ? W - 8 : W - 4; x < W; x++) { int i = (y * W + x) * 4; d[i] = d[i + 1] = d[i + 2] = 255; }
                return d;
            }
            if (surf.Key != "stick") for (int i = 0; i < d.Length; i++) if (i % 4 != 3) d[i] = 24;
            var cache = new Dictionary<string, byte[]>();
            for (int i = 0; i < surf.Cells.Length; i++)
            {
                var from = PosterSource(surf, i, doc); if (from == null) continue; var c = surf.Cells[i]; var a = c.Art; int pw = c.Turn ? a.Height : a.Width, ph = c.Turn ? a.Width : a.Height;
                string key = from.Id + "/" + c.W + "x" + c.H + "/" + pw + "x" + ph; byte[] px;
                if (!cache.TryGetValue(key, out px)) cache[key] = px = Painter.Render(surf.Slots[i], doc.Get(from.Id), pw, ph);
                if (c.Turn) px = Pixels.Orient(px, pw, ph, 3, false);
                for (int y = c.Bounds.Y; y < c.Bounds.Y + c.Bounds.Height; y++) for (int x = c.Bounds.X; x < c.Bounds.X + c.Bounds.Width; x++)
                {
                    int sx = Math.Max(0, Math.Min(a.Width - 1, x - a.X)), sy = Math.Max(0, Math.Min(a.Height - 1, y - a.Y)), p = (sy * a.Width + sx) * 4, q = (y * W + x) * 4;
                    d[q] = px[p]; d[q + 1] = px[p + 1]; d[q + 2] = px[p + 2];
                }
            }
            return d;
        }

        /// <summary>Pixel eines Platzes aus seiner fertigen Textur, aufrecht gedreht.</summary>
        public static BitmapSource View(Slot slot, byte[] tex, TextureTemplate t)
        {
            if (slot.IsCard)
            {
                if (slot.Id == "hud") return Pixels.ToBitmap(tex, 256, 256);
                return Pixels.ToBitmap(Pixels.Crop(tex, t.Width, new Int32Rect(0, 151, 256, 360)), 256, 360);
            }
            if (slot.Category == Category.Title) return Pixels.ToBitmap(Pixels.Crop(tex, t.Width, TitleArea), TitleArea.Width, TitleArea.Height);
            if (slot.Surface == null) return Pixels.ToBitmap(tex, t.Width, t.Height);
            var cell = slot.Surface.Cells[slot.Position]; var a = cell.Art; var px = Pixels.Crop(tex, t.Width, a); if (!cell.Turn) return Pixels.ToBitmap(px, a.Width, a.Height);
            return Pixels.ToBitmap(Pixels.Orient(px, a.Width, a.Height, 1, false), a.Height, a.Width);
        }

        public class GameView { public BitmapSource Image; public string Format; public int W, H; public double Psnr; }
        /// <summary>Zeigt einen Platz so, wie er nach der Texturkompression im Spiel ankommt.</summary>
        public static GameView Game(Slot slot, Document doc)
        {
            var t = slot.Id == "hud" ? Catalog.Texture("T_ui_HUD_Su011") : slot.Surface != null ? slot.Surface.Main : slot.Textures[0]; var px = Compose(t, doc);
            var enc = t.Group == 5 ? Icons.Pack(px, t.Width, t.Height, t.Format) : BlockCodec.Encode(px, t.Width, t.Height, t.Format); if (t.Group == 2) CardParts.RestoreFrame(slot.Id == "hud", 0, enc);
            var dec = BlockCodec.Decode(enc, 0, t.Width, t.Height, t.Format); return new GameView { Image = View(slot, dec, t), Format = t.Format, W = t.Width, H = t.Height, Psnr = Pixels.Psnr(px, dec) };
        }
    }

    /// <summary>Other: mit einem anderen Programm gemacht, aber lesbar.</summary>
    class TextureResult { public TextureTemplate Texture; public double Psnr = double.NaN; public BitmapSource Thumb; public string Problem; public bool Other; }
    class PakResult { public string Path; public Category? Category; public long Bytes; public bool Film; public List<TextureResult> Textures = new List<TextureResult>(); public List<string> Unknown = new List<string>(); }

    static class Exporter
    {
        public static readonly string[] Names = { L.T("Ladebilder"), L.T("Titelbild"), L.T("Karte"), L.T("Poster"), L.T("Namensschilder"), L.T("Charakter-Icons") };

        static void Fill(TextureTemplate t, byte[] px, byte[] exp, byte[] bulk)
        {
            int w = t.Width, h = t.Height;
            for (int k = 0; k < t.Mips.Length; k++)
            {
                var m = t.Mips[k]; var data = t.Group == 5 ? Icons.Pack(px, w, h, t.Format) : BlockCodec.Encode(px, w, h, t.Format); if (data.Length != m.Length) throw new InvalidDataException(t.ShortName + L.T(": Die Texturgröße passt nicht zur Vorlage."));
                if (t.Group == 2) CardParts.RestoreFrame(t.ShortName == "T_ui_HUD_Su011", k, data);
                Buffer.BlockCopy(data, 0, m.Inline ? exp : bulk, m.Offset, data.Length); if (k + 1 < t.Mips.Length) { px = BlockCodec.Half(px, w, h); w = Math.Max(1, w / 2); h = Math.Max(1, h / 2); }
            }
        }
        static byte[] Top(TextureTemplate t, byte[] exp, byte[] bulk) { var m = t.Mips[0]; return BlockCodec.Decode(m.Inline ? exp : bulk, m.Offset, t.Width, t.Height, t.Format); }

        /// <summary>Baut ein Paket. Muss auf einem STA-Thread laufen.</summary>
        public static Dictionary<TextureTemplate, double> Build(Stream output, Category c, Document doc, Action<int, int, string> progress)
        {
            if (c == Category.Title && FilmExport.Of(doc) != null) { FilmExport.Build(output, doc, progress == null ? (Action<double, string>)null : (p, t) => progress((int)(p * 1000), 1000, t)); return new Dictionary<TextureTemplate, double>(); }
            if (c == Category.Icon) doc = Icons.Complete(doc.Snapshot());
            Filter.Demand(doc, Catalog.In(c)); var list = Composer.TexturesFor(c, doc); if (list.Count == 0) throw new InvalidDataException(L.T("In diesem Bereich liegt noch kein Bild.")); var quality = new Dictionary<TextureTemplate, double>(); var w = new PakWriter(output); int n = 0;
            byte[] lastPx = null; Slot lastSlot = null; var same = new Dictionary<string, Tuple<byte[], double>>(); var plates = c == Category.Plate ? Catalog.In(c).ToDictionary(s => s.Textures[0]) : null;
            foreach (var t in list.OrderBy(x => c == Category.Loading ? System.Text.RegularExpressions.Regex.Match(x.Name, @"\d+").Value : ""))
            {
                if (progress != null) progress(n++, list.Count, t.ShortName); byte[] exp, bulk, px;
                if (Catalog.Fixed.ContainsKey(t)) { exp = Catalog.Fixed[t][0]; bulk = Catalog.Fixed[t][1]; }
                else if (t.ShortName == "T_Su011_Item_ColorMask") { exp = CardParts.MaskExp; bulk = CardParts.MaskBulk; }
                else if (t.ShortName == "T_ef_Rainbow_Supply") { exp = CardParts.GlowExp; bulk = CardParts.GlowBulk; }
                else if (plates != null)
                {
                    // Viele Schilder tragen oft dasselbe Motiv. Das wird nur einmal berechnet.
                    exp = t.Skeleton(); bulk = new byte[0]; var m = t.Mips[0]; string look = doc.Get(plates[t].Id).Look; Tuple<byte[], double> done;
                    if (same.TryGetValue(look, out done)) Buffer.BlockCopy(done.Item1, 0, exp, m.Offset, m.Length);
                    else { px = Composer.Compose(t, doc); Fill(t, px, exp, bulk); done = Tuple.Create(new byte[m.Length], Pixels.Psnr(px, Top(t, exp, bulk))); Buffer.BlockCopy(exp, m.Offset, done.Item1, 0, m.Length); same[look] = done; }
                    quality[t] = done.Item2;
                }
                else
                {
                    exp = t.Skeleton(); bulk = new byte[t.BulkLength];
                    var slot = c == Category.Loading ? Catalog.In(c).First(s => s.Textures.Contains(t)) : null; px = slot != null && slot == lastSlot ? lastPx : Composer.Compose(t, doc); lastSlot = slot; lastPx = px;
                    if (px == null) { var m = t.Mips[0]; for (int o = m.Offset; o < m.Offset + m.Length; o += 16) exp[o + 1] = 1; } // durchsichtig
                    else { Fill(t, px, exp, bulk); quality[t] = Pixels.Psnr(px, Top(t, exp, bulk)); }
                }
                bool raw = c == Category.Card; w.Add(t.Name + ".uasset", t.Header, !raw); if (t.BulkLength > 0) w.Add(t.Name + ".ubulk", bulk, !raw && t.Format != "BC5"); w.Add(t.Name + ".uexp", exp, !raw);
            }
            w.Finish(list[0].Mount); return quality;
        }

        static bool Same(TextureTemplate t, byte[] head, byte[] exp, byte[] bulk) { return exp != null && exp.Length == t.ExpLength && bulk.Length == t.BulkLength && head.SequenceEqual(t.Header); }
        /// <summary>Pixel einer Textur aus einem Paket, egal mit welchem Programm es gemacht wurde. null, wenn sie fehlt oder nicht lesbar ist.</summary>
        static byte[] From(PakReader pak, TextureTemplate t)
        {
            var u = pak.Find(t.FullPath + ".uasset"); var e = pak.Find(t.FullPath + ".uexp"); var b = pak.Find(t.FullPath + ".ubulk"); if (u == null || e == null) return null;
            var exp = pak.Read(e); var bulk = b == null ? new byte[0] : pak.Read(b); return Same(t, pak.Read(u), exp, bulk) ? Top(t, exp, bulk) : Foreign.Read(t, exp, bulk);
        }
        /// <summary>Welche Textur das Bild eines Platzes trägt. Bei Ladebildern reicht zur Not die kleinere.</summary>
        static IEnumerable<TextureTemplate> Carriers(Slot s) { return s.Id == "hud" ? new[] { Catalog.Texture("T_ui_HUD_Su011") } : s.Surface != null ? new[] { s.Surface.Main } : s.Category == Category.Loading ? s.Textures : new[] { s.Textures[0] }; }
        /// <summary>Plätze, deren Bild sich aus dem Paket holen lässt. Das Inventarbild der Karte zählt nur, wenn die Karte selbst fehlt.</summary>
        public static Slot[] SlotsIn(PakResult r)
        {
            var good = new HashSet<TextureTemplate>(r.Textures.Where(t => t.Problem == null).Select(t => t.Texture)); bool card = good.Contains(Catalog.Texture("T_Su011_Item_D"));
            return Catalog.Slots.Where(s => !(s.Id == "hud" && card) && !(r.Film && s.Id == "title") && Carriers(s).Any(good.Contains)).ToArray();
        }

        /// <summary>Öffnet ein Paket neu von der Platte, prüft alles und entpackt die Texturen zur Ansicht.</summary>
        public static PakResult Inspect(string path, int thumb)
        {
            var res = new PakResult { Path = path, Bytes = new FileInfo(path).Length };
            using (var pak = new PakReader(path))
            {
                var seen = new HashSet<PakEntry>();
                foreach (var t in Catalog.Textures)
                {
                    var u = pak.Find(t.FullPath + ".uasset"); if (u == null) continue; var e = pak.Find(t.FullPath + ".uexp"); var b = pak.Find(t.FullPath + ".ubulk"); seen.Add(u); if (e != null) seen.Add(e); if (b != null) seen.Add(b);
                    var r = new TextureResult { Texture = t }; res.Textures.Add(r); if (res.Category == null) res.Category = (Category)t.Group;
                    var head = pak.Read(u); var exp = e == null ? null : pak.Read(e); var bulk = b == null ? new byte[0] : pak.Read(b);
                    byte[] px = null; if (Same(t, head, exp, bulk)) { if (thumb > 0) px = Top(t, exp, bulk); } else { px = Foreign.Read(t, exp, bulk); if (px == null) r.Problem = L.T("Nicht lesbar"); else r.Other = true; }
                    if (px != null && thumb > 0)
                    {
                        if (t.ShortName == "T_ui_S1S2_Title_BG") { var v = Composer.TitleArea; int tw = Math.Min(thumb, 1920); r.Thumb = Pixels.ToBitmap(Pixels.Resize(Pixels.Crop(px, t.Width, v), v.Width, v.Height, tw, tw * 9 / 16), tw, tw * 9 / 16); continue; }
                        double s = Math.Min(1, (double)thumb / Math.Max(t.Width, t.Height)); int w = Math.Max(1, (int)(t.Width * s)), h = Math.Max(1, (int)(t.Height * s)); r.Thumb = Pixels.ToBitmap(Pixels.Resize(px, t.Width, t.Height, w, h), w, h);
                    }
                }
                foreach (var e in pak.Entries.Where(x => !seen.Contains(x))) { pak.Read(e); if (TitleFilm.Owns(e.Name) && pak.Entries.Any(x => x.Name.EndsWith(TitleFilm.New + ".usm"))) res.Film = true; else res.Unknown.Add(e.Name); }
            }
            return res;
        }
        /// <summary>Holt die Bilder aus einem Paket zurück auf ihre Plätze.</summary>
        public static Document Recover(string path)
        {
            var doc = new Document(); TextureTemplate last = null; byte[] tex = null;
            using (var pak = new PakReader(path))
                foreach (var slot in Catalog.Slots)
                {
                    if (slot.Id == "hud" && doc.Has("box")) continue; byte[] px = null; TextureTemplate t = null;
                    foreach (var c in Carriers(slot)) { if (c != last) { tex = From(pak, c); last = c; } if (tex == null) continue; t = c; px = (byte[])tex.Clone(); break; }
                    if (px == null) continue; if (!slot.Clear) for (int i = 3; i < px.Length; i += 4) px[i] = 255; bool title = slot.Category == Category.Title; var vis = Composer.TitleArea; BitmapSource img;
                    if (title) { int full = (int)Math.Round(1080.0 / vis.Height * vis.Width / 1920 * t.Height * 1920 / t.Width); img = Pixels.ToBitmap(Pixels.Resize(px, t.Width, t.Height, 1920, full), 1920, full); }
                    else if (slot.IsCard) { var a = slot.Id == "box" ? CardParts.Front : CardParts.Icon; var part = Pixels.Crop(px, t.Width, a); img = Pixels.ToBitmap(part, a.Width, a.Height); }
                    else img = Composer.View(slot, px, t);
                    var ms = new MemoryStream(); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(img)); enc.Save(ms);
                    var m = new Motif(); m.Layers.Add(new Layer { Kind = LayerKind.Image, Name = slot.Title + ".png", Image = ImageAsset.FromBytes(slot.Title + ".png", ms.ToArray()), Fit = title || slot.Clear ? Fit.Fill : Fit.Stretch, Scale = title ? 1920.0 / vis.Width : 1 }); doc.Put(slot.Id, m);
                }
            return Icons.Tidy(doc);
        }
        static readonly string[] gameWords = { "my hero ultra rumble", "herovsgame", "easyanticheat", "steamapps", "\\paks", "~mods" };
        public static void CheckTarget(string path)
        {
            string p = System.IO.Path.GetFullPath(path).ToLowerInvariant(); string dir = System.IO.Path.GetDirectoryName(p) ?? p;
            if (gameWords.Any(dir.Contains)) throw new InvalidDataException(L.T("Bitte einen Ordner außerhalb des Spiels wählen, zum Beispiel den Desktop. RumbleStudio ändert nichts am Spiel."));
        }
    }
}
