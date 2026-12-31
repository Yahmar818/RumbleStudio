using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace RumbleStudio
{
    /// <summary>
    /// Kopf einer Unreal-Datei (.uasset oder .umap) samt Daten (.uexp), so weit zerlegt, dass sich Namen, Verweise und Objekte ergänzen lassen.
    /// Passt genau zu den Dateien dieses Spiels (UE 4.27, gepackt).
    /// </summary>
    sealed class UeAsset
    {
        public class Import { public string Package, Class, Name; public int Outer; }
        public class Export { public int Class, Super, Template, Outer, Flags; public string Name; public byte[] Rest, Data; public List<int>[] Needs = new List<int>[4]; }
        public readonly List<string> Names = new List<string>(); public readonly List<Import> Imports = new List<Import>(); public readonly List<Export> Exports = new List<Export>();
        readonly byte[] head, tail; readonly Dictionary<string, int> at = new Dictionary<string, int>();

        public UeAsset(byte[] asset, byte[] exp)
        {
            var r = new BinaryReader(new MemoryStream(asset)); Func<string, int> field = n => { at[n] = (int)r.BaseStream.Position; return r.ReadInt32(); };
            if (r.ReadUInt32() != 0x9E2A83C1) throw new InvalidDataException("uasset"); r.ReadBytes(16); r.ReadBytes(20 * r.ReadInt32()); int total = field("total"); Text(r); r.ReadInt32();
            int nameC = field("nameC"), nameO = field("nameO"); field("gatC"); field("gatO"); int expC = field("expC"), expO = field("expO"), impC = field("impC"), impO = field("impO"), depO = field("depO"); r.ReadBytes(16);
            r.ReadBytes(16); if (r.ReadInt32() != 1) throw new InvalidDataException("gens"); field("genE"); field("genN"); for (int i = 0; i < 2; i++) { r.ReadBytes(10); Text(r); } r.ReadInt32(); r.ReadBytes(16 * r.ReadInt32()); r.ReadInt32(); if (r.ReadInt32() != 0) throw new InvalidDataException("cook");
            int regO = field("regO"); field("bulkO"); r.ReadInt32(); r.ReadInt32(); r.ReadBytes(4 * r.ReadInt32()); int preC = field("preC"), preO = field("preO"); if (r.BaseStream.Position != nameO) throw new InvalidDataException("kopf"); head = asset.Take(nameO).ToArray();
            for (int i = 0; i < nameC; i++) { Names.Add(Text(r)); r.ReadInt32(); } r.BaseStream.Position = impO; for (int i = 0; i < impC; i++) { var m = new Import { Package = Name(r), Class = Name(r), Outer = r.ReadInt32(), Name = Name(r) }; Imports.Add(m); }
            r.BaseStream.Position = preO; var pre = Enumerable.Range(0, preC).Select(i => r.ReadInt32()).ToArray(); r.BaseStream.Position = expO;
            for (int i = 0; i < expC; i++)
            {
                var e = new Export { Class = r.ReadInt32(), Super = r.ReadInt32(), Template = r.ReadInt32(), Outer = r.ReadInt32(), Name = Name(r), Flags = r.ReadInt32() }; int size = (int)r.ReadInt64(), off = (int)r.ReadInt64(); e.Data = exp.Skip(off - total).Take(size).ToArray(); e.Rest = r.ReadBytes(40);
                int first = r.ReadInt32(); for (int k = 0; k < 4; k++) { int n = r.ReadInt32(); e.Needs[k] = pre.Skip(Math.Max(0, first)).Take(n).ToList(); first += n; } Exports.Add(e);
            }
            tail = exp.Skip(Exports.Sum(e => e.Data.Length)).ToArray(); if (tail.Length != 4) throw new InvalidDataException("ende");
        }
        static string Text(BinaryReader r) { int n = r.ReadInt32(); if (n == 0) return ""; if (n > 0) return Encoding.ASCII.GetString(r.ReadBytes(n)).TrimEnd('\0'); return Encoding.Unicode.GetString(r.ReadBytes(-n * 2)).TrimEnd('\0'); }
        static void Text(BinaryWriter w, string s) { if (s.All(c => c < 128)) { w.Write(s.Length + 1); w.Write(Encoding.ASCII.GetBytes(s)); w.Write((byte)0); } else { w.Write(-s.Length - 1); w.Write(Encoding.Unicode.GetBytes(s)); w.Write((short)0); } }
        // Name_3 steht als Name mit angehängter Zahl in der Datei. Hier wird die Zahl hinter einem Nullzeichen mitgeführt, damit nichts verwechselt wird.
        string Name(BinaryReader r) { int i = r.ReadInt32(), n = r.ReadInt32(); return Names[i] + (n > 0 ? "\0" + n : ""); }
        public int Index(string s) { int i = Names.IndexOf(s); if (i < 0) { i = Names.Count; Names.Add(s); } return i; }
        void Name(BinaryWriter w, string s) { var p = s.Split('\0'); w.Write(Index(p[0])); w.Write(p.Length > 1 ? int.Parse(p[1]) : 0); }

        /// <summary>Nummer eines Verweises, wie Unreal sie schreibt (negativ). Fehlt er, wird er angelegt.</summary>
        public int Need(string package, string cls, string name, int outer) { int i = Imports.FindIndex(m => m.Package == package && m.Class == cls && m.Name == name && m.Outer == outer); if (i < 0) { i = Imports.Count; Imports.Add(new Import { Package = package, Class = cls, Name = name, Outer = outer }); } return -i - 1; }
        public int Package(string path) { return Need("/Script/CoreUObject", "Package", path, 0); }
        public int Find(string name) { int i = Exports.FindIndex(e => e.Name == name); if (i < 0) throw new InvalidDataException(name); return i + 1; }

        /// <summary>Baut die Eigenschaften eines Objekts.</summary>
        public byte[] Props(Action<BinaryWriter> write) { var m = new MemoryStream(); write(new BinaryWriter(m)); return m.ToArray(); }
        public void Prop(BinaryWriter w, string name, string type, byte[] value, params string[] extra) { Name(w, name); Name(w, type); w.Write(type == "BoolProperty" ? 0 : value.Length); w.Write(0); if (type == "BoolProperty") w.Write(value[0]); foreach (var x in extra) Name(w, x); w.Write((byte)0); if (type != "BoolProperty") w.Write(value); }
        public void Tag(BinaryWriter w, string name, string type, int size, string kind) { Name(w, name); Name(w, type); w.Write(size); w.Write(0); Name(w, kind); }
        public void None(BinaryWriter w) { Name(w, "None"); }
        public void Object(BinaryWriter w, string name, int target) { Prop(w, name, "ObjectProperty", BitConverter.GetBytes(target)); }
        public void Number(BinaryWriter w, string name, int v) { Prop(w, name, "IntProperty", BitConverter.GetBytes(v)); }
        public void Choice(BinaryWriter w, string name, string kind, string value) { Prop(w, name, "EnumProperty", Props(x => Name(x, value)), kind); }
        public void End(BinaryWriter w) { Name(w, "None"); w.Write(0); }
        /// <summary>Hängt Eigenschaften vor das Ende eines vorhandenen Objekts.</summary>
        public void Append(Export e, Action<BinaryWriter> write, int end = 12) { int none = Index("None"), i = e.Data.Length - end; if (BitConverter.ToInt32(e.Data, i) != none || BitConverter.ToInt64(e.Data, i + 4) != 0) throw new InvalidDataException(e.Name); e.Data = e.Data.Take(i).Concat(Props(write)).Concat(e.Data.Skip(i)).ToArray(); }

        public void Save(out byte[] asset, out byte[] exp)
        {
            // Erst alles schreiben, was Namen braucht, damit die Namensliste vollständig ist.
            var imp = Props(w => { foreach (var m in Imports) { Name(w, m.Package); Name(w, m.Class); w.Write(m.Outer); Name(w, m.Name); } }); foreach (var e in Exports) Index(e.Name.Split('\0')[0]);
            var names = Props(w => { foreach (var n in Names) { Text(w, n); w.Write(0); } }); int nameO = head.Length, impO = nameO + names.Length, expO = impO + imp.Length, depO = expO + Exports.Count * 104, regO = depO + Exports.Count * 4, preO = regO + 4, preC = Exports.Sum(e => e.Needs.Sum(n => n.Count)), total = preO + preC * 4; int first = 0, off = total;
            var ex = Props(w => { foreach (var e in Exports) { w.Write(e.Class); w.Write(e.Super); w.Write(e.Template); w.Write(e.Outer); Name(w, e.Name); w.Write(e.Flags); w.Write((long)e.Data.Length); w.Write((long)off); off += e.Data.Length; w.Write(e.Rest); int n = e.Needs.Sum(x => x.Count); w.Write(n == 0 ? -1 : first); first += n; foreach (var x in e.Needs) w.Write(x.Count); } });
            var h = (byte[])head.Clone(); Action<string, int> set = (n, v) => BitConverter.GetBytes(v).CopyTo(h, at[n]); set("total", total); set("nameC", Names.Count); set("nameO", nameO); set("expC", Exports.Count); set("expO", expO); set("impC", Imports.Count); set("impO", impO); set("depO", depO); set("genE", Exports.Count); set("genN", Names.Count); set("regO", regO); set("preC", preC); set("preO", preO);
            exp = Exports.SelectMany(e => e.Data).Concat(tail).ToArray(); BitConverter.GetBytes((long)(total + exp.Length - 4)).CopyTo(h, at["bulkO"]);
            asset = h.Concat(names).Concat(imp).Concat(ex).Concat(new byte[Exports.Count * 4 + 4]).Concat(Exports.SelectMany(e => e.Needs.SelectMany(n => n)).SelectMany(BitConverter.GetBytes)).ToArray(); if (asset.Length != total) throw new InvalidDataException("länge");
        }
    }

    /// <summary>
    /// Video im Startbildschirm. Das Spiel kann seinen Menühintergrund schon als Film abspielen. Der Umbau benutzt genau diese Teile:
    /// eine umbenannte Kopie des Menüfilms, dessen Abspieler in der Startkarte und das Filmbild als Hintergrund.
    /// </summary>
    static class TitleFilm
    {
        // Beide Namen müssen gleich lang sein, dann ändert sich an den kopierten Dateien nichts außer dem Namen.
        public const string Old = "MainMenu_Dot_Yellow_BG", New = "RumbleStudio_TitleVid1"; const string Movies = "/Game/GUI/Common/Movies/", Cri = "/Script/CriWareRuntime", Engine = "/Script/Engine", Core = "/Script/CoreUObject";

        public static byte[] Rename(byte[] d)
        {
            var a = Encoding.ASCII.GetBytes(Old); var b = Encoding.ASCII.GetBytes(New); d = (byte[])d.Clone(); for (int i = 0; i <= d.Length - a.Length; i++) { int k = 0; while (k < a.Length && d[i + k] == a[k]) k++; if (k == a.Length) b.CopyTo(d, i); } return d;
        }
        /// <summary>Trägt eine Tonspur (ADX, 48 kHz, Stereo) in die Beschreibung des Films ein.</summary>
        public static void Sound(UeAsset u, int samples)
        {
            var track = u.Props(w => { u.Number(w, "NumChannels", 2); u.Number(w, "SamplingRate", 48000); u.Number(w, "TotalSamples", samples); u.Choice(w, "Type", "EManaSoundType", "EManaSoundType::Adx"); u.None(w); });
            u.Append(u.Exports[0], w => u.Prop(w, "AudioTracks", "ArrayProperty", u.Props(x => { x.Write(1); u.Tag(x, "AudioTracks", "StructProperty", track.Length, "ManaAudioTrackInfo"); x.Write(new byte[17]); x.Write(track); }), "StructProperty"), 14);
        }
        /// <summary>Beschreibt den Film neu: H.264, Größe, Takt, Länge und Tonspur.</summary>
        public static void Movie(UeAsset u, int w, int h, int frames, double fps, int samples, int buffer, int chunk)
        {
            var e = u.Exports[0]; var end = e.Data.Skip(e.Data.Length - 6).ToArray(); Func<int, int, byte[]> point = (x, y) => BitConverter.GetBytes(x).Concat(BitConverter.GetBytes(y)).ToArray(); var file = Encoding.ASCII.GetBytes("Movies/" + Old + ".usm\0");
            Action<BinaryWriter, string, int, int> size = (q, n, x, y) => { u.Tag(q, n, "StructProperty", 8, "IntPoint"); q.Write(new byte[17]); q.Write(point(x, y)); };
            var track = u.Props(q => { size(q, "TextureDimensions", w, h); size(q, "DisplayDimensions", w, h); u.Prop(q, "FrameRate", "FloatProperty", BitConverter.GetBytes((float)fps)); u.Number(q, "TotalFrames", frames); u.Prop(q, "bIsAlpha", "BoolProperty", new byte[1]); u.Choice(q, "Type", "EManaMovieType", "EManaMovieType::H264"); u.None(q); });
            e.Data = u.Props(q =>
            {
                u.Prop(q, "FilePath", "StrProperty", BitConverter.GetBytes(file.Length).Concat(file).ToArray()); u.Prop(q, "VideoTracks", "ArrayProperty", u.Props(x => { x.Write(1); u.Tag(x, "VideoTracks", "StructProperty", track.Length, "ManaVideoTrackInfo"); x.Write(new byte[17]); x.Write(track); }), "StructProperty");
                u.Number(q, "MinBufferSize", buffer); u.Number(q, "MaxChunkSize", chunk); u.None(q); q.Write(end);
            });
            if (samples > 0) Sound(u, samples);
        }
        /// <summary>Größe der drei Farbebenen, aus denen das Spiel das Bild zusammensetzt.</summary>
        public static void Planes(UeAsset u, int w, int h)
        {
            foreach (var e in u.Exports.Where(x => x.Name.EndsWith("_Y") || x.Name.EndsWith("_U") || x.Name.EndsWith("_V"))) { bool full = e.Name.EndsWith("_Y"); Set(u, e, "SizeX", full ? w : w / 2); Set(u, e, "SizeY", full ? h : h / 2); }
        }
        static void Set(UeAsset u, UeAsset.Export e, string name, int v)
        {
            var old = u.Props(q => u.Number(q, name, 0)); int n = old.Length - 4, hits = 0; for (int i = 0; i + old.Length <= e.Data.Length; i++) { int k = 0; while (k < n && e.Data[i + k] == old[k]) k++; if (k == n) { BitConverter.GetBytes(v).CopyTo(e.Data, i + n); hits++; } } if (hits != 1) throw new InvalidDataException(name + " " + hits);
        }
        /// <summary>Alle Dateien für den Videohintergrund, fertig für das Paket.</summary>
        public static List<Tuple<string, byte[], bool>> Files(byte[] usm, int w, int h, int frames, double fps, int samples, int chunk, bool logo)
        {
            var raw = new Dictionary<string, byte[]>(); using (var r = Catalog.OpenResource("film")) for (int n = r.ReadInt32(); n > 0; n--) { var name = Encoding.ASCII.GetString(Catalog.Blob(r)); raw[name] = Catalog.Blob(r); }
            var list = new List<Tuple<string, byte[], bool>>(); Action<string, string, Action<UeAsset>> make = (name, ext, change) =>
            {
                byte[] a = raw[name + ext], x = raw[name + ".uexp"]; if (change != null) { var u = new UeAsset(a, x); change(u); u.Save(out a, out x); } bool movie = name.Contains(Old); list.Add(Tuple.Create(name.Replace(Old, New) + ext, movie ? Rename(a) : a, true)); list.Add(Tuple.Create(name.Replace(Old, New) + ".uexp", movie ? Rename(x) : x, true));
            };
            string m = "GUI/Common/Movies/" + Old; make(m, ".uasset", u => Movie(u, w, h, frames, fps, samples, chunk * 2 + 1888, chunk)); make(m + "_Texture", ".uasset", u => Planes(u, w, h)); make(m + "_Texture_Mat", ".uasset", null); make(m + "_Texture_Mat_Image", ".uasset", null); make("GUI/OutGame/Title/PL_Title", ".umap", Level); make("GUI/OutGame/Title/WBP_Title", ".uasset", u => Screen(u, logo));
            // Ohne eigenen Ton läuft die Musik des Spiels weiter.
            if (samples > 0) foreach (var n in new[] { "Sound/Bgm_Title", "Sound/Bgm_Title_st" }) { list.Add(Tuple.Create(n + ".uasset", raw[n + ".uasset"], true)); list.Add(Tuple.Create(n + ".uexp", Mute(raw[n + ".uexp"]), true)); }
            list.Add(Tuple.Create(FilmFile, usm, false)); return list;
        }
        public const string FilmFile = "CriWare/Movies/" + New + ".usm";
        /// <summary>Gehört diese Datei einer Mod zum Videohintergrund?</summary>
        public static bool Owns(string name) { return name.Contains(New) || name.Contains("OutGame/Title/PL_Title.") || name.Contains("OutGame/Title/WBP_Title.") || name.Contains("Sound/Bgm_Title"); }
        /// <summary>Lässt die Titelmusik auf einen Klang zeigen, den es nicht gibt. Die Musikdatei des Spiels bleibt unberührt.</summary>
        public static byte[] Mute(byte[] exp)
        {
            var a = Encoding.ASCII.GetBytes("Bgm_Title"); var d = (byte[])exp.Clone(); int n = 0; for (int i = 0; i + a.Length <= d.Length; i++) if (a.Select((b, k) => d[i + k] == b).All(x => x)) { d[i + a.Length - 1] = (byte)'0'; n++; } if (n != 1) throw new InvalidDataException("Titelmusik " + n); return d;
        }
        /// <summary>Setzt den Abspieler in die Karte des Startbildschirms.</summary>
        public static void Level(UeAsset u)
        {
            string player = "/Game/GUI/OutGame/Common/BP_OutBgMoviePlayer", movie = Movies + New + "_Texture"; int mp = u.Package(movie), tex = u.Need(Cri, "ManaTexture", New + "_Texture", mp), pp = u.Package(player), cls = u.Need(Engine, "BlueprintGeneratedClass", "BP_OutBgMoviePlayer_C", pp), def = u.Need(player, "BP_OutBgMoviePlayer_C", "Default__BP_OutBgMoviePlayer_C", pp);
            int cri = u.Package(Cri), en = u.Package(Engine), mc = u.Need(Core, "Class", "ManaComponent", cri), md = u.Need(Cri, "ManaComponent", "ManaComponent", def), sc = u.Need(Core, "Class", "SceneComponent", en), sd = u.Need(Engine, "SceneComponent", "DefaultSceneRoot_GEN_VARIABLE", cls);
            int level = u.Find("PersistentLevel"), a = u.Exports.Count + 1, m = a + 1, s = a + 2; var rest = u.Exports[level - 1].Rest; Func<IEnumerable<int>, List<int>> list = x => x.ToList();
            u.Exports.Add(new UeAsset.Export { Class = cls, Template = def, Outer = level, Name = "BP_OutBgMoviePlayer\0" + 4, Flags = 8, Rest = rest, Needs = new[] { list(new int[0]), list(new[] { s, m }), list(new[] { cls, def, md }), list(new[] { level }) },
                Data = u.Props(w => { u.Object(w, "DefaultSceneRoot", s); u.Object(w, "_manaComponent", m); u.Object(w, "RootComponent", s); u.Prop(w, "BlueprintCreatedComponents", "ArrayProperty", BitConverter.GetBytes(1).Concat(BitConverter.GetBytes(s)).ToArray(), "ObjectProperty"); u.End(w); }) });
            u.Exports.Add(new UeAsset.Export { Class = mc, Template = md, Outer = a, Name = "ManaComponent", Flags = 0x40008, Rest = rest, Needs = new[] { list(new int[0]), list(new[] { def, cls, tex }), list(new[] { mc, md }), list(new[] { a }) }, Data = u.Props(w => { u.Object(w, "Movie", tex); u.End(w); }) });
            u.Exports.Add(new UeAsset.Export { Class = sc, Template = sd, Outer = a, Name = "DefaultSceneRoot", Flags = 0, Rest = rest, Needs = new[] { list(new int[0]), list(new[] { cls }), list(new[] { sc, sd }), list(new[] { a }) },
                Data = u.Props(w => { u.Number(w, "UCSSerializationIndex", 0); u.Prop(w, "bNetAddressable", "BoolProperty", new byte[] { 1 }); u.Choice(w, "CreationMethod", "EComponentCreationMethod", "EComponentCreationMethod::SimpleConstructionScript"); u.End(w); }) });
            // Liste der Dinge in der Karte: vor den ersten echten Eintrag nach den Welteinstellungen
            var l = u.Exports[level - 1]; int world = u.Find("WorldSettings"), hit = -1; for (int i = 0; i + 12 < l.Data.Length; i++) if (BitConverter.ToInt32(l.Data, i) > 2 && BitConverter.ToInt32(l.Data, i) < 64 && BitConverter.ToInt32(l.Data, i + 4) == world && BitConverter.ToInt32(l.Data, i + 8) == 0) hit = i; if (hit < 0) throw new InvalidDataException("karte");
            var d = l.Data.ToList(); d.InsertRange(hit + 12, BitConverter.GetBytes(a)); l.Data = d.ToArray(); BitConverter.GetBytes(BitConverter.ToInt32(l.Data, hit) + 1).CopyTo(l.Data, hit); l.Needs[1].Add(a);
            // Die Bedienfläche muss über dem Film liegen
            u.Append(u.Exports[u.Find("WidgetCreator1") - 1], w => { u.Choice(w, "_priority", "EAppWidgetPriority", "EAppWidgetPriority::HUDBackground"); u.Number(w, "_totalPriority", 100); });
        }
        /// <summary>Zeigt im Startbildschirm das Filmbild statt des Musters. Auf Wunsch verschwindet das Logo des Spiels.</summary>
        public static void Screen(UeAsset u, bool logo)
        {
            string mat = New + "_Texture_Mat_Image"; int was = u.Need(Engine, "Texture2D", "T_ui_common_bg01", u.Package("/Game/GUI/InGame/BG/T_ui_common_bg01")), now = u.Need(Engine, "Material", mat, u.Package(Movies + mat)); var bg = u.Exports[u.Find("BG") - 1]; var old = BitConverter.GetBytes(was); int n = 0;
            for (int i = 0; i + 4 <= bg.Data.Length; i++) if (bg.Data.Skip(i).Take(4).SequenceEqual(old)) { BitConverter.GetBytes(now).CopyTo(bg.Data, i); n++; } if (n != 1) throw new InvalidDataException("BG " + n); foreach (var x in bg.Needs) for (int i = 0; i < x.Count; i++) if (x[i] == was) x[i] = now;
            if (!logo) u.Append(u.Exports[u.Find("TitleLogo_Root") - 1], w => u.Choice(w, "Visibility", "ESlateVisibility", "ESlateVisibility::Collapsed"));
        }
    }

    /// <summary>Schreibt das Filmformat des Spiels (USM).</summary>
    static class Usm
    {
        const int Align = 32;
        class Table
        {
            readonly string name; readonly List<string> cols = new List<string>(); readonly List<int> types = new List<int>(); readonly List<object> fix = new List<object>(); public readonly List<object[]> Rows = new List<object[]>(); public Table(string n) { name = n; }
            public Table Col(string n, int type, object same = null) { cols.Add(n); types.Add(type); fix.Add(same); return this; }
            static void Big(List<byte> b, long v, int n) { for (int i = n - 1; i >= 0; i--) b.Add((byte)(v >> (8 * i))); }
            public byte[] Bytes()
            {
                var text = new List<byte>(); var known = new Dictionary<string, int>(); Func<string, int> str = s => { int o; if (!known.TryGetValue(s, out o)) { known[s] = o = text.Count; text.AddRange(Encoding.ASCII.GetBytes(s)); text.Add(0); } return o; }; str("<NULL>"); int title = str(name); foreach (var c in cols) str(c);
                Action<List<byte>, int, object> put = (b, t, v) => { int k = t & 15; if (k == 10) Big(b, str((string)v), 4); else Big(b, Convert.ToInt64(v), k < 2 ? 1 : k < 4 ? 2 : k < 6 ? 4 : 8); };
                var head = new List<byte>(); for (int i = 0; i < cols.Count; i++) { head.Add((byte)types[i]); Big(head, str(cols[i]), 4); if ((types[i] & 0xF0) == 0x30) put(head, types[i], fix[i]); } var rows = new List<byte>(); foreach (var r in Rows) { int j = 0; for (int i = 0; i < cols.Count; i++) if ((types[i] & 0xF0) == 0x50) put(rows, types[i], r[j++]); }
                int ro = 24 + head.Count, so = ro + rows.Count, end = so + text.Count; var o2 = new List<byte>(Encoding.ASCII.GetBytes("@UTF")); Big(o2, end, 4); Big(o2, ro, 4); Big(o2, so, 4); Big(o2, end, 4); Big(o2, title, 4); Big(o2, cols.Count, 2); Big(o2, Rows.Count == 0 ? 0 : rows.Count / Rows.Count, 2); Big(o2, Rows.Count, 4); return o2.Concat(head).Concat(rows).Concat(text).ToArray();
            }
        }
        static byte[] Chunk(string sig, int type, byte[] data, int time, int rate, int full = 0)
        {
            int size = full > 0 ? full : (32 + data.Length + Align - 1) / Align * Align; var b = new byte[size]; Encoding.ASCII.GetBytes(sig).CopyTo(b, 0); Action<int, int, int> big = (o, v, n) => { for (int i = 0; i < n; i++) b[o + i] = (byte)(v >> (8 * (n - 1 - i))); };
            big(4, size - 8, 4); b[9] = 24; big(10, size - 32 - data.Length, 2); b[15] = (byte)type; big(16, time, 4); big(20, rate, 4); data.CopyTo(b, 32); return b;
        }
        /// <summary>Zerlegt den Strom in Bilder. Köpfe gehören zum Bild, das ihnen folgt.</summary>
        static List<Tuple<int, int, bool>> Pictures(byte[] v)
        {
            var list = new List<Tuple<int, int, bool>>(); int start = -1; bool seen = false, key = false;
            for (int i = 0; i + 5 < v.Length; i++)
            {
                if (v[i] != 0 || v[i + 1] != 0 || v[i + 2] != 1) continue; int c = v[i + 3];
                if (c == 0xB3 || c == 0xB8 || c == 0) { if (seen) { list.Add(Tuple.Create(start, i - start, key)); seen = false; start = i; } if (start < 0) start = i; if (c == 0) { seen = true; key = (v[i + 5] >> 3 & 7) == 1; } } else if (c == 0xB7 && seen) { list.Add(Tuple.Create(start, i + 4 - start, key)); seen = false; start = i + 4; } i += 3;
            }
            if (seen) list.Add(Tuple.Create(start, v.Length - start, key)); return list;
        }
        public static int Write(Stream to, byte[] mpeg, int w, int h, int rateN, int rateD, string name, short[] sound = null)
        {
            var p = Pictures(mpeg); int big; if (p.Count == 0 || !p[0].Item3) throw new InvalidDataException("mpeg"); return Write(to, p.Select(x => { var d = new byte[x.Item2]; Buffer.BlockCopy(mpeg, x.Item1, d, 0, d.Length); return d; }).ToList(), p.Select(x => x.Item3).ToList(), 1, w, h, rateN, rateD, name, sound, out big);
        }
        /// <param name="codec">1 = MPEG-1, 5 = H.264</param>
        public static int Write(Stream to, IList<byte[]> pics, IList<bool> key, int codec, int w, int h, int rateN, int rateD, string name, short[] sound, out int max)
        {
            // Ton: ein Kopf und je Bild ein Stück, so wie in den Filmen des Spiels
            var voice = new List<byte[]>(); if (sound != null) { var adx = Adx.Encode(sound); voice.Add(adx.Take(Adx.Head).ToArray()); int blocks = (adx.Length - Adx.Head - 18) / 36, done = 0; for (int i = 0; done < blocks; i++) { int until = Math.Min(blocks, (int)((i + 1) * 1500L * rateD / rateN)); var part = new byte[(until - done) * 36]; Buffer.BlockCopy(adx, Adx.Head + done * 36, part, 0, part.Length); voice.Add(part); done = until; } voice.Add(adx.Skip(adx.Length - 18).ToArray()); }
            long total = pics.Sum(p => (long)p.Length); int rate = (int)Math.Round(100.0 * rateN / rateD); Func<int, int> pad = n => (32 + n + Align - 1) / Align * Align; max = pics.Max(p => pad(p.Length)); int keys = key.Count(p => p);
            Func<int[], byte[]> seek = ofs => { var t = new Table("VIDEO_SEEKINFO").Col("ofs_byte", 0x56).Col("ofs_frmid", 0x55).Col("num_skip", 0x33, 0).Col("resv", 0x33, 0); int k = 0; for (int i = 0; i < pics.Count; i++) if (key[i]) t.Rows.Add(new object[] { ofs[k++], i }); return Chunk("@SFV", 3, t.Bytes(), 0, 30); };
            int meta = seek(new int[keys]).Length, at = 0x800 + 0x200 + 0x40 + meta + 0x40 + (sound == null ? 0 : 0x100 + 0x40); var where = new List<int>(); int pos = at, turn = 0; foreach (var p in pics) { if (key[turn]) where.Add(pos); pos += pad(p.Length); foreach (var v in Turn(voice, turn++, pics.Count)) pos += pad(v.Item1.Length); } int file = pos + (sound == null ? 0x40 : 0x80); int loud = sound == null ? 0 : voice.Max(v => pad(v.Length)), bytes = voice.Sum(v => v.Length); int avg = (int)Math.Min(int.MaxValue, 8.0 * total * rateN / rateD / pics.Count);
            var dir = new Table("CRIUSF_DIR_STREAM").Col("fmtver", 0x34, 0).Col("filename", 0x5A).Col("filesize", 0x54).Col("datasize", 0x34, 0).Col("stmid", 0x54).Col("chno", 0x52).Col("minchk", 0x52).Col("minbuf", 0x54).Col("avbps", 0x54); int hum = sound == null ? 0 : 432073; dir.Rows.Add(new object[] { name + ".usm", file, 0, 65535, 1, max * 2 + loud, avg + hum }); dir.Rows.Add(new object[] { name + (codec == 5 ? ".264" : ".mp4"), total, 0x40534656, 0, 3, max, avg }); if (sound != null) dir.Rows.Add(new object[] { name + ".mp4", bytes, 0x40534641, 0, 1, loud, hum });
            var hdr = new Table("VIDEO_HDRINFO"); foreach (var c in "width height mat_width mat_height disp_width disp_height scrn_width".Split(' ')) hdr.Col(c, 0x54); hdr.Col("mpeg_dcprec", 0x50).Col("mpeg_codec", 0x50); foreach (var c in "alpha_type total_frames framerate_n framerate_d metadata_count metadata_size ixsize pre_padding max_picture_size color_space picture_type".Split(' ')) hdr.Col(c, 0x54);
            hdr.Rows.Add(new object[] { w, h, w, h, w, h, 0, 11, codec, 0, pics.Count, rateN, rateD, 1, meta, max, 0, 0, 0, 0 }); Action<byte[]> put = b => to.Write(b, 0, b.Length); Func<string, byte[]> mark = s => Encoding.ASCII.GetBytes(s.PadRight(16) + "===============\0");
            put(Chunk("CRID", 1, dir.Bytes(), 0, 30, 0x800)); put(Chunk("@SFV", 1, hdr.Bytes(), 0, 30, 0x200));
            if (sound != null) { var a = new Table("AUDIO_HDRINFO").Col("audio_codec", 0x50).Col("sampling_rate", 0x54).Col("total_samples", 0x54).Col("num_channels", 0x50).Col("metadata_count", 0x54).Col("metadata_size", 0x54).Col("ixsize", 0x54).Col("ambisonics", 0x50); a.Rows.Add(new object[] { 2, 48000, sound.Length / 2, 2, 0, 0, loud, 0 }); put(Chunk("@SFA", 1, a.Bytes(), 0, 30, 0x100)); }
            put(Chunk("@SFV", 2, mark("#HEADER END"), 0, 30)); if (sound != null) put(Chunk("@SFA", 2, mark("#HEADER END"), 0, 30)); put(seek(where.ToArray())); put(Chunk("@SFV", 2, mark("#METADATA END"), 0, 30));
            for (int i = 0; i < pics.Count; i++) { put(Chunk("@SFV", 0, pics[i], codec == 5 ? i * 100 : Math.Max(0, i * 100 - 1), rate)); foreach (var v in Turn(voice, i, pics.Count)) put(Chunk("@SFA", 0, v.Item1, v.Item2, rate)); }
            put(Chunk("@SFV", 2, mark("#CONTENTS END"), 0, 30)); if (sound != null) put(Chunk("@SFA", 2, mark("#CONTENTS END"), 0, 30)); return pics.Count;
        }
        /// <summary>Tonstücke, die nach einem Bild kommen: beim ersten auch der Kopf, beim letzten der ganze Rest.</summary>
        static IEnumerable<Tuple<byte[], int>> Turn(List<byte[]> voice, int i, int count)
        {
            if (i == 0 && voice.Count > 0) yield return Tuple.Create(voice[0], 0); for (int k = i + 1; k < voice.Count && (k == i + 1 || i == count - 1); k++) yield return Tuple.Create(voice[k], (k - 1) * 100);
        }
    }

    /// <summary>Tonformat des Spiels: ADX, 48 kHz, Stereo. Jeder Block fasst 32 Werte in 18 Bytes zusammen.</summary>
    static class Adx
    {
        public const int Head = 288; const double Cut = 500, Rate = 48000;
        public static byte[] Encode(short[] s)
        {
            double a = Math.Sqrt(2) - Math.Cos(2 * Math.PI * Cut / Rate), b = Math.Sqrt(2) - 1, c = (a - Math.Sqrt((a + b) * (a - b))) / b; int k1 = (int)Math.Floor(c * 8192), k2 = (int)Math.Floor(c * c * -4096), n = s.Length / 2, blocks = (n + 31) / 32; var o = new byte[Head + blocks * 36 + 18];
            Action<int, int, int> big = (at, v, size) => { for (int i = 0; i < size; i++) o[at + i] = (byte)(v >> (8 * (size - 1 - i))); }; big(0, 0x8000, 2); big(2, Head - 4, 2); o[4] = 3; o[5] = 18; o[6] = 4; o[7] = 2; big(8, 48000, 4); big(12, n, 4); big(16, 500, 2); o[18] = 4; Encoding.ASCII.GetBytes("(c)CRI").CopyTo(o, Head - 6);
            for (int ch = 0; ch < 2; ch++)
            {
                int h1 = 0, h2 = 0; for (int q = 0; q < blocks; q++)
                {
                    int max = 0, min = 0, p1 = h1, p2 = h2; for (int i = 0; i < 32; i++) { int x = q * 32 + i < n ? s[(q * 32 + i) * 2 + ch] : 0, d = x - (k1 * p1 + k2 * p2 >> 12); max = Math.Max(max, d); min = Math.Min(min, d); p2 = p1; p1 = x; }
                    int scale = Math.Max(1, Math.Min(0x1000, Math.Max((max + 6) / 7, (-min + 7) / 8))), at = Head + q * 36 + ch * 18; big(at, scale - 1, 2);
                    for (int i = 0; i < 32; i++) { int x = q * 32 + i < n ? s[(q * 32 + i) * 2 + ch] : 0, guess = k1 * h1 + k2 * h2 >> 12, v = Math.Max(-8, Math.Min(7, (int)Math.Round((double)(x - guess) / scale))), y = Math.Max(-32768, Math.Min(32767, guess + v * scale)); o[at + 2 + i / 2] |= (byte)((v & 15) << (i % 2 == 0 ? 4 : 0)); h2 = h1; h1 = y; }
                }
            }
            big(o.Length - 18, 0x8001, 2); big(o.Length - 16, 14, 2); return o;
        }
    }
}
