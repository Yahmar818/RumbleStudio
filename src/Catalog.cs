using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RumbleStudio
{
    /// <summary>Eine Verkleinerungsstufe innerhalb einer Unreal-Textur.</summary>
    class Mip { public bool Inline; public int Offset, Length; public byte[] Prefix; }

    /// <summary>Dateigerüst einer Spieltextur: Köpfe und Offsets, ohne Bildinhalt.</summary>
    class TextureTemplate
    {
        public string Name, Mount, Format;
        public int Width, Height, Group, ExpLength, BulkLength;
        public Mip[] Mips;
        public byte[] Header, Tail;

        public string ShortName { get { return Path.GetFileName(Name); } }
        /// <summary>Trägt ein Motiv. Alles andere sind Masken, Effekte und die zweite Größe der Ladebilder.</summary>
        public bool IsArt { get { return Group == 0 ? Name.StartsWith("L/") : Group == 1 ? ShortName.EndsWith("BG") : Group == 2 ? ShortName == "T_Su011_Item_D" || ShortName == "T_ui_HUD_Su011" : Group == 4 || Group == 5 || Catalog.Surfaces.Any(s => s.Main == this); } }
        public string FullPath { get { return Mount + Name; } }

        /// <summary>Leere .uexp mit allen Zwischenköpfen, in die nur noch Pixel eingesetzt werden.</summary>
        public byte[] Skeleton()
        {
            var exp = new byte[ExpLength];
            int at = 0;
            foreach (var m in Mips.Where(x => x.Inline))
            {
                Buffer.BlockCopy(m.Prefix, 0, exp, at, m.Prefix.Length);
                at += m.Prefix.Length;
                if (at != m.Offset) throw new InvalidDataException(L.T("Vorlage ") + ShortName + L.T(": Kopf passt nicht."));
                at += m.Length;
            }
            if (at + Tail.Length != exp.Length) throw new InvalidDataException(L.T("Vorlage ") + ShortName + L.T(": Länge passt nicht."));
            Buffer.BlockCopy(Tail, 0, exp, at, Tail.Length);
            return exp;
        }
    }

    enum Category { Loading = 0, Title = 1, Card = 2, Poster = 3, Plate = 4, Icon = 5 }

    /// <summary>Lage eines Posters in seiner Textur. Bounds ist die ganze Zelle, Art der sichtbare Teil.</summary>
    class Cell
    {
        public Int32Rect Bounds, Art;
        public int W, H;
        public bool Turn;
        public Cell(int x, int y, int w, int h, int lw, int lh, bool turn)
        { Bounds = Art = new Int32Rect(x, y, w, h); W = lw; H = lh; Turn = turn; }
        public Cell In(int x, int y, int w, int h) { Art = new Int32Rect(x, y, w, h); return this; }
    }

    class Surface
    {
        public string Key, Name;
        public int Columns;
        public Cell[] Cells;
        public TextureTemplate Main;
        public TextureTemplate[] Extras;
        public List<Slot> Slots = new List<Slot>();
    }

    /// <summary>Ein Platz, den man mit einem Motiv belegen kann.</summary>
    class Slot
    {
        public string Id, Title, Short, Note;
        /// <summary>Nur bei Namensschildern und Icons: Überschrift, Farbe des Originals und Suchwörter.</summary>
        public string Group, Tone, Words;
        /// <summary>Nur beim kleinen Gesicht: die Figur, von der es sein Bild übernimmt.</summary>
        public Slot Parent;
        /// <summary>Der Hintergrund darf durchsichtig bleiben.</summary>
        public bool Clear;
        /// <summary>Radius der durchsichtigen Ecken in Pixeln.</summary>
        public int Round;
        public Category Category;
        public int W, H, Position;
        public TextureTemplate[] Textures;
        public Surface Surface;
        public bool IsCard { get { return Category == Category.Card; } }
    }

    static class Catalog
    {
        public static readonly List<TextureTemplate> Textures = new List<TextureTemplate>();
        public static readonly List<Slot> Slots = new List<Slot>();
        public static readonly List<Surface> Surfaces = new List<Surface>();
        public static readonly Dictionary<TextureTemplate, byte[][]> Fixed = new Dictionary<TextureTemplate, byte[][]>();
        static readonly Dictionary<string, Slot> byId = new Dictionary<string, Slot>();

        public static Slot Find(string id) { Slot s; return byId.TryGetValue(id, out s) ? s : null; }
        public static IEnumerable<Slot> In(Category c) { return Slots.Where(s => s.Category == c); }
        public static TextureTemplate Texture(string shortName) { return Textures.Single(t => t.ShortName == shortName); }

        public static BinaryReader OpenResource(string name)
        {
            var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (s == null) throw new InvalidDataException(L.T("Ressource fehlt: ") + name);
            return new BinaryReader(new GZipStream(s, CompressionMode.Decompress));
        }
        public static byte[] Blob(BinaryReader r)
        {
            int n = r.ReadInt32(); var b = r.ReadBytes(n);
            if (b.Length != n) throw new EndOfStreamException();
            return b;
        }
        static string Str(BinaryReader r) { return Encoding.UTF8.GetString(Blob(r)); }

        static TextureTemplate[] ReadGroup(BinaryReader r, int group)
        {
            int n = r.ReadInt32(); string mount = Str(r);
            var list = new TextureTemplate[n];
            for (int i = 0; i < n; i++)
            {
                var t = new TextureTemplate { Group = group, Mount = mount };
                t.Name = Str(r); t.Format = Str(r);
                t.Width = r.ReadInt32(); t.Height = r.ReadInt32();
                t.Header = Blob(r); t.ExpLength = r.ReadInt32(); t.BulkLength = r.ReadInt32();
                t.Mips = new Mip[r.ReadInt32()];
                for (int k = 0; k < t.Mips.Length; k++)
                {
                    var m = new Mip(); m.Prefix = Blob(r); m.Inline = r.ReadInt32() == 1;
                    m.Offset = r.ReadInt32(); m.Length = r.ReadInt32(); t.Mips[k] = m;
                }
                t.Tail = Blob(r); list[i] = t; Textures.Add(t);
            }
            return list;
        }

        static Slot Add(Category c, string id, string title, string shortTitle, string note, int w, int h, params TextureTemplate[] t)
        {
            var s = new Slot { Category = c, Id = id, Title = title, Short = shortTitle, Note = note, W = w, H = h, Textures = t };
            Slots.Add(s); byId.Add(id, s); return s;
        }

        static Catalog()
        {
            using (var r = OpenResource("profiles")) for (int g = 0; g < 3; g++) ReadGroup(r, g);

            foreach (var g in Textures.Where(t => t.Group == 0).GroupBy(t => Regex.Match(t.Name, @"Illust_(\d+)").Groups[1].Value).ToList())
            {
                var t = g.OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();
                Add(Category.Loading, g.Key, L.T("Ladebild ") + g.Key, g.Key, L.T("Erscheint beim Laden und in der Galerie."), t[0].Width, t[0].Height, t);
            }
            var bg = Texture("T_ui_S1S2_Title_BG");
            Add(Category.Title, "title", L.T("Titelbild"), L.T("Titelbild"), L.T("Hintergrund des Startbildschirms. Figur und Rauch des Originals werden ausgeblendet."), 1920, 1080, bg);

            var item = Texture("T_Su011_Item_D");
            Add(Category.Card, "box", L.T("Vorderseite"), L.T("Vorderseite"), L.T("Gilt auch fürs Inventar, solange dort nichts Eigenes liegt."), 236, 337, item);
            Add(Category.Card, "hud", L.T("Inventar"), L.T("Inventar"), L.T("Optional. Leer zeigt das Symbol die Vorderseite."), 236, 337, Texture("T_ui_HUD_Su011"));

            using (var r = OpenResource("posters"))
            {
                ReadGroup(r, 3);
                foreach (var n in new[] { "T_st01_stickerA_01_Mask_M", "T_st01_stickerA_01_Mask_N" })
                {
                    var t = Texture(n); var exp = Blob(r); var bulk = Blob(r);
                    if (exp.Length != t.ExpLength || bulk.Length != t.BulkLength) throw new InvalidDataException(n);
                    Fixed[t] = new[] { exp, bulk };
                }
            }
            Posters();
            using (var r = OpenResource("plates")) foreach (var s in Plates.Make(ReadGroup(r, 4))) { Slots.Add(s); byId.Add(s.Id, s); }
            using (var r = OpenResource("icons")) foreach (var s in Icons.Make(ReadGroup(r, 5).Where(Icons.Used))) { Slots.Add(s); byId.Add(s.Id, s); } Textures.RemoveAll(t => t.Group == 5 && !Icons.Used(t));
        }

        static Cell C(int x, int y, int w, int h, int lw, int lh, bool turn = false) { return new Cell(x, y, w, h, lw, lh, turn); }
        static Cell[] Grid(int edge, int cols, int rows, int count, int w, int h)
        {
            return Enumerable.Range(0, count).Select(i =>
            {
                int c = i % cols, r = i / cols, x = c * edge / cols, y = r * edge / rows;
                return C(x, y, (c + 1) * edge / cols - x, (r + 1) * edge / rows - y, w, h);
            }).ToArray();
        }
        static void Surf(string key, string name, string texture, int columns, Cell[] cells, params string[] extras)
        {
            var s = new Surface { Key = key, Name = name, Columns = columns, Cells = cells, Main = Texture(texture), Extras = extras.Select(Texture).ToArray() };
            Surfaces.Add(s);
            var all = new[] { s.Main }.Concat(s.Extras).ToArray();
            for (int i = 0; i < cells.Length; i++)
            {
                var slot = Add(Category.Poster, key + (i + 1), name + " " + (i + 1), L.T("Platz ") + (i + 1),
                    L.T("Freie Plätze wiederholen die Motive dieser Fläche."), cells[i].W, cells[i].H, all);
                slot.Surface = s; slot.Position = i; s.Slots.Add(slot);
            }
        }
        // Drehung und Seitenverhältnis folgen einer Poster-Mod, die im Spiel funktioniert: Dort liegen Imbiss 5 und 6 sowie
        // der Plattenladen (außer Platz 2) auf der Seite, Lang- und Breitposter sind quadratisch belegt.
        static void Posters()
        {
            Surf("shop", L.T("Buchladen"), "T_st02_bookstore_01", 5, new[] {
                C(0, 0, 544, 362, 350, 492, true).In(38, 7, 482, 345), C(0, 362, 544, 354, 350, 492, true).In(38, 370, 482, 332),
                C(0, 716, 544, 373, 350, 492, true).In(38, 732, 482, 337), C(544, 0, 545, 361, 350, 492, true).In(564, 7, 482, 343),
                C(544, 716, 545, 373, 350, 492, true).In(564, 731, 482, 342) });
            Surf("stand", L.T("Imbiss"), "T_st01_stickerA_01_Mask", 2, new[] {
                C(0, 341, 509, 292, 510, 287).In(5, 346, 499, 281), C(509, 335, 515, 299, 510, 287).In(515, 341, 500, 284),
                C(0, 0, 509, 341, 509, 341), C(509, 0, 515, 335, 515, 335), C(0, 633, 509, 391, 391, 509, true), C(509, 634, 515, 390, 390, 515, true) },
                "T_st01_stickerA_01_Mask_M", "T_st01_stickerA_01_Mask_N", "T_st01_stickerA_02_Mask");
            Surf("wall", L.T("Wand links"), "T_St_Poster01A", 2, new[] {
                C(0, 0, 512, 512, 460, 500).In(18, 103, 478, 294), C(512, 0, 512, 512, 496, 302).In(526, 95, 484, 310),
                C(0, 512, 512, 512, 512, 512), C(512, 512, 512, 512, 512, 512) }, "T_St_Poster01B");
            Surf("slant", L.T("Schräge Wand"), "T_st02_05_stickerA_01_D", 2, new[] {
                C(0, 140, 357, 372, 360, 382).In(9, 148, 344, 357), C(0, 0, 357, 140, 357, 140),
                C(357, 0, 155, 267, 155, 267), C(357, 267, 155, 245, 155, 245) }, "T_st02_05_stickerA_01_mask");
            Surf("arcade", L.T("Spielhalle"), "T_st02_gamecenter__01_D", 3, Grid(1024, 3, 2, 5, 342, 512));
            Surf("music", L.T("Plattenladen"), "T_st02_toprecords_02_D", 2, Grid(1024, 2, 3, 6, 512, 341).Select((c, i) => i == 1 ? c : C(c.Bounds.X, c.Bounds.Y, c.Bounds.Width, c.Bounds.Height, 341, 512, true)).ToArray());
            Surf("long", L.T("Langposter"), "T_st02_05_longposter_01", 2, Grid(512, 2, 2, 4, 256, 256));
            Surf("wide1-", L.T("Breitposter 1"), "T_st02_05_wideposter_01", 2, Grid(1024, 2, 2, 4, 512, 512));
            Surf("wide2-", L.T("Breitposter 2"), "T_st02_05_wideposter_02", 2, Grid(1024, 2, 2, 4, 512, 512));
            Surf("packed", L.T("Plakatwand"), "T_st02_05_GenericPoster_01_W_Packed", 2, Grid(1024, 2, 2, 4, 512, 512));
            for (int i = 2; i <= 5; i++) Surf("print" + i + "-", "Poster 0" + i, "T_St_Poster0" + i + "A", 2, Grid(1024, 2, 2, i == 5 ? 3 : 4, 512, 512));
            Surf("stick", L.T("Kleine Aufkleber"), "T_st01_sticker_D", 3, new[] {
                C(53, 733, 149, 247, 149, 247), C(578, 773, 140, 211, 140, 211), C(752, 715, 220, 251, 220, 251) }, "T_st01_stickerA_02_Mask");
        }
    }

    /// <summary>Rahmen, Maske und Leuchteffekt der Level-up-Karte.</summary>
    static class CardParts
    {
        public static readonly Int32Rect Front = new Int32Rect(12, 161, 236, 337), Rear = new Int32Rect(265, 162, 237, 336), Icon = new Int32Rect(69, 45, 117, 166);
        public static readonly byte[] MaskExp, MaskBulk, GlowExp, GlowBulk, SheetFrame, IconFrame;
        static readonly byte[][] sheetSizes, sheetBlocks, iconSizes, iconBlocks;
        public static readonly BitmapSource FrontView, RearView, IconView;

        static CardParts()
        {
            using (var r = Catalog.OpenResource("trim"))
            {
                MaskExp = Catalog.Blob(r); MaskBulk = Catalog.Blob(r); GlowExp = Catalog.Blob(r); GlowBulk = Catalog.Blob(r);
                SheetFrame = Catalog.Blob(r); ReadBlocks(r, out sheetSizes, out sheetBlocks);
                IconFrame = Catalog.Blob(r); ReadBlocks(r, out iconSizes, out iconBlocks);
            }
            FrontView = Pixels.ToBitmap(Pixels.Crop(SheetFrame, 512, new Int32Rect(0, 151, 256, 360)), 256, 360);
            RearView = Pixels.ToBitmap(Pixels.Orient(Pixels.Crop(SheetFrame, 512, new Int32Rect(256, 151, 256, 360)), 256, 360, 0, true), 256, 360);
            IconView = Pixels.ToBitmap(IconFrame, 256, 256);
        }
        static void ReadBlocks(BinaryReader r, out byte[][] sizes, out byte[][] blocks)
        {
            int n = r.ReadInt32(); sizes = new byte[n][]; blocks = new byte[n][];
            for (int i = 0; i < n; i++) { sizes[i] = Catalog.Blob(r); blocks[i] = Catalog.Blob(r); }
        }
        /// <summary>Setzt die unveränderten Originalblöcke des Rahmens wieder ein, damit er verlustfrei bleibt.</summary>
        public static void RestoreFrame(bool icon, int mip, byte[] data)
        {
            var size = (icon ? iconSizes : sheetSizes)[mip]; var orig = (icon ? iconBlocks : sheetBlocks)[mip];
            if (orig.Length != data.Length) throw new InvalidDataException(L.T("Kartenauflösung passt nicht."));
            int unit = orig.Length / size.Length;
            for (int i = 0; i < size.Length; i++) if (size[i] > 0) Buffer.BlockCopy(orig, i * unit, data, i * unit, size[i]);
        }
    }
}
