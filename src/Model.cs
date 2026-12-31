using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace RumbleStudio
{
    /// <summary>Ein eingelesenes Originalbild. Die Bytes bleiben unverändert, Pixel werden bei Bedarf entpackt.</summary>
    sealed class ImageAsset
    {
        public string Id, Name; public byte[] Bytes; public int W, H, Turn; public bool Mirror;
        /// <summary>Nur bei Videobildern: schon entpackte Pixel und das Bild für den Schirm. Sie werden nicht zwischengespeichert.</summary>
        public byte[] Raw; public BitmapSource Screen, Behind;
        public const int MaxBytes = 96 << 20; public const long MaxPixels = 120000000;

        public static ImageAsset FromFile(string path)
        {
            if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException(L.T("„") + Path.GetFileName(path) + L.T("“ ist größer als 96 MB."));
            return FromBytes(Path.GetFileName(path), File.ReadAllBytes(path));
        }
        public static ImageAsset FromBytes(string name, byte[] bytes)
        {
            try
            {
                using (var m = new MemoryStream(bytes, false))
                {
                    var f = BitmapDecoder.Create(m, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                    var a = new ImageAsset { Name = name, Bytes = bytes, W = f.PixelWidth, H = f.PixelHeight };
                    if ((long)a.W * a.H > MaxPixels) throw new InvalidDataException(L.T("„") + name + L.T("“ hat mehr als 120 Megapixel."));
                    int o = 1; try { var md = f.Metadata as BitmapMetadata; object v = md == null ? null : md.GetQuery("/app1/ifd/{ushort=274}"); if (v != null) o = Convert.ToInt32(v); } catch (Exception) { }
                    a.Mirror = o == 2 || o == 4 || o == 5 || o == 7; a.Turn = o == 3 || o == 4 ? 2 : o == 6 || o == 7 ? 1 : o == 5 || o == 8 ? 3 : 0;
                    if (a.Turn % 2 == 1) { int t = a.W; a.W = a.H; a.H = t; }
                    a.Id = BitConverter.ToString(PakWriter.Sha(bytes)).Replace("-", "").ToLowerInvariant(); return a;
                }
            }
            catch (InvalidDataException) { throw; }
            catch (Exception e) { throw new InvalidDataException(L.T("„") + name + L.T("“ ist kein lesbares Bild. Geeignet sind PNG, JPG, BMP, GIF, TIFF und, wenn Windows es kann, WebP."), e); }
        }
        public byte[] Decode()
        {
            if (Raw != null) return Raw;
            using (var m = new MemoryStream(Bytes, false))
            {
                BitmapSource f; try { f = BitmapDecoder.Create(m, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0]; }
                catch (Exception) { m.Position = 0; f = BitmapDecoder.Create(m, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0]; }
                return Pixels.Orient(Pixels.FromBitmap(f), f.PixelWidth, f.PixelHeight, Turn, Mirror);
            }
        }
    }

    enum Fit { Fill, Contain, Stretch }
    enum LayerKind { Image, Text }

    /// <summary>Eine Ebene. X und Y sind der Abstand der Mitte zur Flächenmitte, als Anteil von Breite und Höhe.</summary>
    sealed class Layer
    {
        static int next; public int Id = System.Threading.Interlocked.Increment(ref next);
        public LayerKind Kind; public string Name = ""; public bool Visible = true; public double X, Y, Scale = 1, Angle, Opacity = 100; public bool Flip;
        public Film Film; ImageAsset image; public Fit Fit;
        /// <summary>Das Bild der Ebene. Bei einem Video ist es das Bild, das gerade zu sehen ist.</summary>
        public ImageAsset Image { get { var f = Film; return f == null ? image : f.Picture ?? image; } set { image = value; } }
        public ImageAsset Still { get { return image; } } public Adjust Adjust = new Adjust();
        public string Text = "", Font = "Impact"; public bool Bold, Italic; public string Color = "#FFFFFF", Outline = "#111111"; public double OutlineWidth = 8, Shadow = 0;
        public Layer Clone() { var l = (Layer)MemberwiseClone(); l.Adjust = Adjust.Clone(); if (Film != null) l.Film = Film.Clone(); return l; }
        public Layer Copy() { var l = Clone(); l.Id = System.Threading.Interlocked.Increment(ref next); return l; }
        public int Quarter { get { return (((int)Math.Round(Angle / 90)) % 4 + 4) % 4; } }

        /// <summary>Größe vor der Drehung, in Einheiten der Fläche.</summary>
        public Size Measure(double w, double h)
        {
            if (Kind == LayerKind.Text) { var b = Painter.TextBounds(this, w, h); return new Size(Math.Max(1, b.Width), Math.Max(1, b.Height)); }
            bool odd = Quarter % 2 == 1;
            if (Fit == Fit.Stretch) return odd ? new Size(h * Scale, w * Scale) : new Size(w * Scale, h * Scale);
            double iw = odd ? Image.H : Image.W, ih = odd ? Image.W : Image.H, s = (Fit == Fit.Fill ? Math.Max(w / iw, h / ih) : Math.Min(w / iw, h / ih)) * Scale;
            return new Size(Image.W * s, Image.H * s);
        }
    }

    enum Backdrop { Color, Blur }

    sealed class Motif
    {
        public Backdrop Backdrop = Backdrop.Blur; public string Color = "#14161A"; public List<Layer> Layers = new List<Layer>();
        public Motif Clone() { var m = (Motif)MemberwiseClone(); m.Layers = Layers.Select(l => l.Clone()).ToList(); return m; }
        public Motif Copy() { var m = Clone(); m.Layers = Layers.Select(l => l.Copy()).ToList(); return m; }
        public bool IsEmpty { get { return Layers.Count == 0; } }
        /// <summary>Alle Werte als Text, um echte Änderungen von leeren Schritten zu unterscheiden.</summary>
        public string State { get { return Backdrop + Color + string.Concat(Layers.Select(l => string.Join("|", "\n" + l.Id, l.Name, l.Visible, l.X.ToString("R"), l.Y.ToString("R"), l.Scale.ToString("R"), l.Angle.ToString("R"), l.Opacity.ToString("R"), l.Flip, l.Still == null ? "" : l.Still.Id, l.Film == null ? "" : l.Film.Key, l.Fit, l.Adjust.Key, l.Text, l.Font, l.Bold, l.Italic, l.Color, l.Outline, l.OutlineWidth.ToString("R"), l.Shadow.ToString("R")))); } }
        /// <summary>Wie State, aber ohne die Nummern der Ebenen: Kopien desselben Motivs sehen gleich aus und haben denselben Look.</summary>
        public string Look { get { var m = Clone(); foreach (var l in m.Layers) l.Id = 0; return m.State; } }
        public Layer Base { get { return Layers.FirstOrDefault(l => l.Kind == LayerKind.Image && l.Visible); } }
        /// <summary>Die Ebene mit dem Video, wenn eines zu sehen ist.</summary>
        public Layer Moving { get { return Layers.FirstOrDefault(l => l.Film != null && l.Visible && l.Opacity > 0); } }
        /// <summary>Macht aus Videos Standbilder, für Plätze, die keine Videos können.</summary>
        public Motif Frozen() { foreach (var l in Layers.Where(l => l.Film != null)) { l.Image = l.Image; l.Film = null; } return this; }
        public Layer Find(int id) { return Layers.FirstOrDefault(l => l.Id == id); }
    }

    /// <summary>Alle Motive samt Verlauf für Rückgängig und Wiederholen.</summary>
    sealed class Document
    {
        class Step { public string Label; public Dictionary<string, Motif> Before, After; }
        readonly Dictionary<string, Motif> motifs = new Dictionary<string, Motif>();
        readonly List<Step> undo = new List<Step>(), redo = new List<Step>();
        Dictionary<string, Motif> pending; const int Limit = 200;
        public event Action<ICollection<string>> Changed; public event Action HistoryChanged;
        public string Path; public int Revision, SavedRevision;
        public bool Dirty { get { return Revision != SavedRevision; } }

        public Motif Get(string id) { Motif m; return motifs.TryGetValue(id, out m) ? m : null; }
        public bool Has(string id) { var m = Get(id); return m != null && !m.IsEmpty; }
        public Motif Ensure(string id) { Motif m; if (!motifs.TryGetValue(id, out m)) motifs[id] = m = new Motif(); return m; }
        public void Put(string id, Motif m) { if (m == null || m.IsEmpty) motifs.Remove(id); else motifs[id] = m; }
        public IEnumerable<string> Used { get { return motifs.Where(p => !p.Value.IsEmpty).Select(p => p.Key); } }
        public int Count(IEnumerable<Slot> slots) { return slots.Count(s => Has(s.Id)); }
        /// <summary>Unabhängige Kopie für Hintergrundarbeit.</summary>
        public Document Snapshot() { var d = new Document(); foreach (var p in motifs) if (!p.Value.IsEmpty) d.motifs[p.Key] = p.Value.Clone(); return d; }

        Dictionary<string, Motif> Capture(IEnumerable<string> ids) { return ids.Distinct().ToDictionary(i => i, i => Has(i) ? Get(i).Clone() : null); }
        public void Begin(params string[] ids) { Commit(null); pending = Capture(ids); }
        public bool Pending { get { return pending != null; } }
        public void Touch() { if (pending != null) { Revision++; Raise(pending.Keys); } }
        public void Commit(string label)
        {
            if (pending == null) return; var before = pending; pending = null;
            foreach (var id in before.Keys) if (motifs.ContainsKey(id) && motifs[id].IsEmpty) motifs.Remove(id);
            var after = Capture(before.Keys); if (before.All(p => (p.Value == null ? "" : p.Value.State) == (after[p.Key] == null ? "" : after[p.Key].State))) return;
            undo.Add(new Step { Label = label ?? L.T("Änderung"), Before = before, After = after }); if (undo.Count > Limit) undo.RemoveAt(0);
            redo.Clear(); Revision++; Raise(before.Keys); if (HistoryChanged != null) HistoryChanged();
        }
        public void Change(string label, IEnumerable<string> ids, Action act) { Begin(ids.ToArray()); act(); Commit(label); }
        void Raise(ICollection<string> ids) { if (Changed != null) Changed(ids.ToArray()); }
        public string UndoLabel { get { return undo.Count == 0 ? null : undo[undo.Count - 1].Label; } }
        public string RedoLabel { get { return redo.Count == 0 ? null : redo[redo.Count - 1].Label; } }
        void Move(List<Step> from, List<Step> to, bool back)
        {
            Commit(null); if (from.Count == 0) return; var s = from[from.Count - 1]; from.RemoveAt(from.Count - 1); to.Add(s);
            foreach (var p in back ? s.Before : s.After) Put(p.Key, p.Value == null ? null : p.Value.Clone());
            Revision++; Raise(s.Before.Keys); if (HistoryChanged != null) HistoryChanged();
        }
        public void Undo() { Move(undo, redo, true); }
        public void Redo() { Move(redo, undo, false); }
        public void Reset(Document other, string path)
        {
            pending = null; var ids = motifs.Keys.ToList(); motifs.Clear(); undo.Clear(); redo.Clear();
            if (other != null) foreach (var p in other.motifs) { motifs[p.Key] = p.Value; ids.Add(p.Key); }
            Path = path; Revision++; SavedRevision = Revision; Raise(ids.Distinct().ToArray()); if (HistoryChanged != null) HistoryChanged();
        }
    }

    /// <summary>Projektdateien: eigenes Format (.motiv, ein ZIP) und Übernahme von .rumble.</summary>
    static class ProjectFile
    {
        static string N(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }
        static double D(XElement e, string n, double def, double min, double max)
        {
            var a = e.Attribute(n); double v; if (a == null) return def;
            if (!double.TryParse(a.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || double.IsInfinity(v)) throw new InvalidDataException(L.T("Ungültiger Wert für ") + n + ".");
            return Math.Max(min, Math.Min(max, v));
        }
        static string S(XElement e, string n, string def) { var a = e.Attribute(n); return a == null ? def : a.Value; }
        static bool B(XElement e, string n, bool def) { return S(e, n, def ? "1" : "0") == "1"; }
        static T E<T>(XElement e, string n, T def) where T : struct { T v; return Enum.TryParse(S(e, n, def.ToString()), out v) && Enum.IsDefined(typeof(T), v) ? v : def; }
        static string Hex(string v, string def) { return v != null && System.Text.RegularExpressions.Regex.IsMatch(v, "^#[0-9A-Fa-f]{6}$") ? v : def; }

        public static void Save(Stream target, Document doc)
        {
            var root = new XElement("rumblestudio", new XAttribute("version", 1)); var images = new Dictionary<string, ImageAsset>();
            foreach (var id in doc.Used.OrderBy(x => x, StringComparer.Ordinal))
            {
                var m = doc.Get(id); var e = new XElement("motif", new XAttribute("slot", id), new XAttribute("backdrop", m.Backdrop), new XAttribute("color", m.Color));
                foreach (var l in m.Layers)
                {
                    var x = new XElement("layer", new XAttribute("kind", l.Kind), new XAttribute("name", l.Name), new XAttribute("visible", l.Visible ? 1 : 0), new XAttribute("x", N(l.X)), new XAttribute("y", N(l.Y)),
                        new XAttribute("scale", N(l.Scale)), new XAttribute("angle", N(l.Angle)), new XAttribute("opacity", N(l.Opacity)), new XAttribute("flip", l.Flip ? 1 : 0));
                    if (l.Kind == LayerKind.Image)
                    {
                        images[l.Image.Id] = l.Image; var a = l.Adjust; if (l.Film != null) x.Add(l.Film.Save());
                        x.Add(new XAttribute("image", l.Image.Id), new XAttribute("fit", l.Fit), new XAttribute("brightness", N(a.Brightness)), new XAttribute("contrast", N(a.Contrast)), new XAttribute("saturation", N(a.Saturation)),
                            new XAttribute("warmth", N(a.Warmth)), new XAttribute("sharpen", N(a.Sharpen)), new XAttribute("blur", N(a.Blur)));
                    }
                    else x.Add(new XAttribute("font", l.Font), new XAttribute("bold", l.Bold ? 1 : 0), new XAttribute("italic", l.Italic ? 1 : 0), new XAttribute("fill", l.Color), new XAttribute("outline", l.Outline),
                        new XAttribute("outlineWidth", N(l.OutlineWidth)), new XAttribute("shadow", N(l.Shadow)), new XElement("text", l.Text));
                    e.Add(x);
                }
                root.Add(e);
            }
            foreach (var i in images.Values) root.Add(new XElement("image", new XAttribute("id", i.Id), new XAttribute("name", i.Name)));
            using (var zip = new ZipArchive(target, ZipArchiveMode.Create, true))
            {
                using (var s = zip.CreateEntry("projekt.xml").Open()) new XDocument(root).Save(s);
                foreach (var i in images.Values) using (var s = zip.CreateEntry("bilder/" + i.Id, CompressionLevel.NoCompression).Open()) s.Write(i.Bytes, 0, i.Bytes.Length);
            }
        }
        /// <summary>Schreibt erst daneben und tauscht dann aus, damit ein Abbruch die alte Datei nicht zerstört.</summary>
        public static void SaveFile(string path, Document doc) { WriteSafely(path, s => Save(s, doc)); }
        public static void WriteSafely(string path, Action<Stream> write)
        {
            string tmp = path + ".teil";
            try
            {
                using (var s = new FileStream(tmp, FileMode.Create, FileAccess.ReadWrite)) { write(s); s.Flush(true); }
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        public static Document Load(string path, List<string> notes)
        {
            using (var s = File.OpenRead(path)) { int a = s.ReadByte(), b = s.ReadByte(); if (a != 'P' || b != 'K') return LoadRumble(path, notes); }
            try
            {
                using (var zip = ZipFile.OpenRead(path))
                {
                    var entry = zip.GetEntry("projekt.xml"); if (entry == null) throw new InvalidDataException(L.T("Das ist kein RumbleStudio-Projekt."));
                    XElement root; using (var s = entry.Open()) root = XDocument.Load(s).Root;
                    if (root.Name != "rumblestudio" && root.Name != "motivwerk" || (int)D(root, "version", 0, 0, 999) != 1) throw new InvalidDataException(L.T("Dieses Projekt stammt aus einer anderen Version."));
                    var images = new Dictionary<string, ImageAsset>();
                    foreach (var e in root.Elements("image"))
                    {
                        string id = S(e, "id", ""); var z = zip.GetEntry("bilder/" + id); if (z == null || z.Length > ImageAsset.MaxBytes) throw new InvalidDataException(L.T("Im Projekt fehlt ein Bild."));
                        using (var s = z.Open()) using (var m = new MemoryStream()) { s.CopyTo(m); images[id] = ImageAsset.FromBytes(S(e, "name", L.T("Bild")), m.ToArray()); }
                    }
                    var doc = new Document();
                    foreach (var e in root.Elements("motif"))
                    {
                        string slot = S(e, "slot", ""); if (slot == "back") { if (doc.Has("box")) continue; slot = "box"; } if (Catalog.Find(slot) == null) { notes.Add(L.T("Unbekannter Platz übersprungen: ") + slot); continue; }
                        var m = new Motif { Backdrop = E(e, "backdrop", Backdrop.Blur), Color = Hex(S(e, "color", null), "#14161A") };
                        foreach (var x in e.Elements("layer"))
                        {
                            var l = new Layer { Kind = E(x, "kind", LayerKind.Image), Name = S(x, "name", ""), Visible = B(x, "visible", true), X = D(x, "x", 0, -20, 20), Y = D(x, "y", 0, -20, 20), Scale = D(x, "scale", 1, 0.02, 20), Angle = D(x, "angle", 0, -360, 360), Opacity = D(x, "opacity", 100, 0, 100), Flip = B(x, "flip", false) };
                            if (l.Kind == LayerKind.Image)
                            {
                                ImageAsset a; if (!images.TryGetValue(S(x, "image", ""), out a)) throw new InvalidDataException(L.T("Im Projekt fehlt ein Bild.")); l.Image = a; l.Fit = E(x, "fit", Fit.Fill);
                                l.Adjust = new Adjust { Brightness = D(x, "brightness", 0, -100, 100), Contrast = D(x, "contrast", 0, -100, 100), Saturation = D(x, "saturation", 0, -100, 100), Warmth = D(x, "warmth", 0, -100, 100), Sharpen = D(x, "sharpen", 0, 0, 100), Blur = D(x, "blur", 0, 0, 100) }; if (x.Element("film") != null && slot == "title") l.Film = Film.Load(x.Element("film"), notes);
                            }
                            else { l.Text = (string)x.Element("text") ?? ""; l.Font = S(x, "font", "Impact"); l.Bold = B(x, "bold", false); l.Italic = B(x, "italic", false); l.Color = Hex(S(x, "fill", null), "#FFFFFF"); l.Outline = Hex(S(x, "outline", null), "#111111"); l.OutlineWidth = D(x, "outlineWidth", 8, 0, 40); l.Shadow = D(x, "shadow", 0, 0, 100); }
                            m.Layers.Add(l);
                        }
                        doc.Put(slot, m);
                    }
                    return doc;
                }
            }
            catch (InvalidDataException) { throw; }
            catch (System.Xml.XmlException) { throw new InvalidDataException(L.T("Die Projektdatei ist beschädigt.")); }
        }

        static Document LoadRumble(string path, List<string> notes)
        {
            var doc = new Document(); string[] accents = { "#FFB15B", "#FF6966", "#F5DE65", "#74E3C5", "#75B5FF", "#C39AFA" };
            using (var r = new BinaryReader(File.OpenRead(path)))
            {
                try
                {
                    string head = r.ReadString(); if (head != "RumbleStudio1" && head != "RumbleStudio2" && head != "RumbleStudio3") throw new InvalidDataException(L.T("Unbekanntes Projektformat."));
                    r.ReadString(); int n = r.ReadInt32(); if (n < 0 || n > 1000) throw new InvalidDataException(L.T("Die Projektdatei ist beschädigt."));
                    for (int i = 0; i < n; i++)
                    {
                        string key = r.ReadString(); r.ReadInt32(); r.ReadInt32(); int mode = r.ReadByte(), turns = r.ReadInt32(); double x = r.ReadDouble(), y = r.ReadDouble(), zoom = r.ReadDouble();
                        string title = r.ReadString(), tag = r.ReadString(); bool label = r.ReadBoolean(); int accent = r.ReadInt32(); if (!r.ReadBoolean()) continue;
                        string name = r.ReadString(); int len = r.ReadInt32(); if (len < 1 || len > ImageAsset.MaxBytes || len > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException(L.T("Die Projektdatei ist beschädigt."));
                        var bytes = r.ReadBytes(len); if (key == "back") { if (doc.Has("box")) continue; key = "box"; } if (Catalog.Find(key) == null) { notes.Add(L.T("„") + key + L.T("“ gibt es hier nicht und wurde ausgelassen.")); continue; }
                        var m = new Motif { Backdrop = Backdrop.Color, Color = "#10141C" };
                        m.Layers.Add(new Layer { Kind = LayerKind.Image, Name = name, Image = ImageAsset.FromBytes(name, bytes), Fit = mode == 0 ? Fit.Fill : mode == 1 ? Fit.Contain : Fit.Stretch, Angle = turns * 90 % 360, X = x, Y = y, Scale = zoom });
                        if (label)
                        {
                            if (title != "") m.Layers.Add(new Layer { Kind = LayerKind.Text, Name = L.T("Titel"), Text = title, Font = "Bahnschrift", Bold = true, Y = 0.33, Scale = 0.65, OutlineWidth = 4 });
                            if (tag != "") m.Layers.Add(new Layer { Kind = LayerKind.Text, Name = L.T("Unterzeile"), Text = tag, Font = "Segoe UI", Y = 0.42, Scale = 0.28, OutlineWidth = 4, Color = accents[Math.Max(0, Math.Min(5, accent))] });
                            if (title != "" || tag != "") notes.Add(Catalog.Find(key).Title + L.T(": Die Schrift ist jetzt eine eigene Ebene und kann etwas anders sitzen."));
                        }
                        doc.Put(key, m);
                    }
                }
                catch (EndOfStreamException) { throw new InvalidDataException(L.T("Die Projektdatei ist unvollständig.")); }
            }
            return doc;
        }
    }
}
