using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace RumbleStudio
{
    /// <summary>
    /// Ein Video als Ebene: welcher Teil läuft, was herausgeschnitten ist, Ton und Logo.
    /// Gezählt wird in Bildern ab dem Anfang der Datei. So bezieht sich das Ergebnis des Filters immer auf genau dieselben Bilder.
    /// </summary>
    sealed class Film
    {
        public Clip Clip; public int From, To; public List<int[]> Cuts = new List<int[]>(); public bool Sound = true, Logo; public double Volume = 50;
        /// <summary>Gesperrte Stellen zeigen das letzte erlaubte Bild, statt herausgeschnitten zu werden. Der Ton läuft durch.</summary>
        public bool Hold;
        public Film Clone() { var f = (Film)MemberwiseClone(); f.Cuts = Cuts.Select(c => (int[])c.Clone()).ToList(); return f; }
        public string Key { get { return string.Join("/", Clip.Id, From, To, string.Join(",", Cuts.Select(c => c[0] + "-" + c[1])), Sound, Logo, Hold, Volume.ToString("R")); } }
        public static Film Of(Clip c) { return new Film { Clip = c, From = 0, To = Math.Min(c.Frames, c.Frame(Clip.MaxLength)), Sound = c.HasSound }; }
        bool Cut(int k) { foreach (var c in Cuts) if (k >= c[0] && k < c[1]) return true; return false; }
        /// <summary>Alle Bilder, die in der Mod laufen, der Reihe nach.</summary>
        public int[] Kept { get { return Enumerable.Range(From, Math.Max(0, To - From)).Where(k => !Cut(k)).ToArray(); } }
        /// <summary>Zusammenhängende Stücke daraus: erstes Bild und Bild nach dem letzten.</summary>
        public static List<int[]> Runs(IEnumerable<int> sorted, int gap = 1) { var l = new List<int[]>(); foreach (int k in sorted) if (l.Count > 0 && k - l[l.Count - 1][1] < gap) l[l.Count - 1][1] = k + 1; else l.Add(new[] { k, k + 1 }); return l; }
        public double Seconds { get { return Clip.Time(Kept.Length); } }

        // ---------- Bild auf dem Schirm ----------
        /// <summary>Beim Ziehen am Ende das letzte Bild zeigen, sonst das erste.</summary>
        public bool ShowEnd; public static volatile ImageAsset Live;
        public ImageAsset Picture { get { return Live ?? Clip.Still(ShowEnd ? Math.Max(From, To - 1) : From); } }

        // ---------- Projektdatei ----------
        public XElement Save() { return new XElement("film", new XAttribute("path", Clip.Path), new XAttribute("from", From), new XAttribute("to", To), new XAttribute("cuts", string.Join(",", Cuts.Select(c => c[0] + "-" + c[1]))), new XAttribute("sound", Sound ? 1 : 0), new XAttribute("logo", Logo ? 1 : 0), new XAttribute("hold", Hold ? 1 : 0), new XAttribute("volume", Math.Round(Volume))); }
        /// <summary>Das Video selbst liegt nicht im Projekt, nur sein Pfad. Fehlt die Datei, bleibt ein Standbild.</summary>
        public static Film Load(XElement e, List<string> notes)
        {
            Func<string, string> at = n => { var a = e.Attribute(n); return a == null ? "" : a.Value; }; Func<string, int, int> num = (n, def) => { int v; return int.TryParse(at(n), out v) ? v : def; };
            try
            {
                var c = Clip.Open(at("path")); var f = Of(c); f.From = Math.Max(0, Math.Min(c.Frames - c.Least, num("from", 0))); f.To = Math.Max(f.From + c.Least, Math.Min(Math.Min(c.Frames, f.From + c.Frame(Clip.MaxLength)), num("to", f.To))); f.Sound = at("sound") == "1" && c.HasSound; f.Logo = at("logo") == "1"; f.Hold = at("hold") == "1"; f.Volume = Math.Max(0, Math.Min(100, num("volume", 50)));
                foreach (var p in at("cuts").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) { var q = p.Split('-'); int a, b; if (q.Length == 2 && int.TryParse(q[0], out a) && int.TryParse(q[1], out b) && b > a) f.Cuts.Add(new[] { a, b }); } if (f.Kept.Length < c.Least) f.Cuts.Clear(); return f;
            }
            catch (Exception x) { if (!(x is InvalidDataException || x is IOException || x is UnauthorizedAccessException || x is ArgumentException || x is NotSupportedException)) throw; notes.Add(x.Message + " " + L.T("Im Projekt steht jetzt ein Standbild.")); return null; }
        }

        /// <summary>Tonspur aller Stücke hintereinander, in der gewählten Lautstärke. null ohne Ton.</summary>
        public short[] Audio()
        {
            if (!Sound || !Clip.HasSound || Volume < 1) return null; double gain = Math.Pow(Volume / 100, 2); var all = new List<short[]>(); foreach (var r in Runs(Kept)) all.Add(Clip.Sound(Clip.Time(r[0]), Clip.Time(r[1])));
            var o = new short[all.Sum(x => x.Length)]; int at = 0; foreach (var x in all) { for (int i = 0; i < x.Length; i++) o[at + i] = (short)Math.Round(x[i] * gain); at += x.Length; } return o;
        }
    }

    /// <summary>Prüft Videos Bild für Bild mit dem Filter und merkt sich das Ergebnis, solange die App läuft.</summary>
    static class FilmGuard
    {
        static readonly ConcurrentDictionary<string, byte[]> known = new ConcurrentDictionary<string, byte[]>(); public const byte Open = 0, Fine = 1, Bad = 2, Sure = 3;
        public static byte[] States(Clip c) { return known.GetOrAdd(c.Id, x => new byte[c.Frames]); }
        public static void Forget() { known.Clear(); }
        /// <summary>
        /// Was geprüft sein muss: jedes Bild, das läuft, dazu 60 Stichproben aus der ganzen Datei.
        /// So hilft es nicht, aus einem gesperrten Video nur ein harmloses Stück zu nehmen.
        /// </summary>
        static int[] Needed(Film f) { int n = f.Clip.Frames, p = Math.Min(60, n); return f.Kept.Concat(Enumerable.Range(0, p).Select(i => (int)((long)i * n / p))).Distinct().OrderBy(k => k).ToArray(); }
        public static int Total(Film f) { return Math.Max(1, Needed(f).Length); }
        public static int Missing(Film f) { var s = States(f.Clip); return Needed(f).Count(k => s[k] == Open); }
        /// <summary>Ein Video ist ganz gesperrt, wenn mehrere Bilder eindeutig sind oder der größte Teil gesperrt ist. Dann hilft auch kein Rausschneiden.</summary>
        public static bool Locked(Film f) { var s = States(f.Clip); int sure = 0, bad = 0, seen = 0; foreach (byte b in s) { if (b != Open) seen++; if (b >= Bad) bad++; if (b == Sure) sure++; } return sure >= 3 || seen > 0 && bad > seen * 0.2 && Missing(f) == 0; }
        /// <summary>Gesperrte Stellen im gewählten Teil. Liegt weniger als eine halbe Sekunde dazwischen, zählen sie als eine.</summary>
        public static List<int[]> Blocked(Film f) { var s = States(f.Clip); return Film.Runs(f.Kept.Where(k => s[k] >= Bad), Math.Max(2, f.Clip.Frame(0.5))); }
        /// <summary>Bleiben ohne die gesperrten Bilder noch genug übrig?</summary>
        public static bool Enough(Film f) { var s = States(f.Clip); return f.Kept.Count(k => s[k] == Fine) >= f.Clip.Least; }
        public static string Times(Film f, List<int[]> runs, int show = 6) { Func<int, string> t = k => { double s = f.Clip.Time(k); return (int)s / 60 + ":" + (s % 60).ToString("00.0"); }; return string.Join(", ", runs.Take(show).Select(r => t(r[0]) + L.T(" bis ") + t(r[1]))) + (runs.Count > show ? L.T(" und ") + (runs.Count - show) + L.T(" weitere") : ""); }

        /// <summary>Prüft alle Bilder, die noch kein Ergebnis haben. Wiederholte Bilder zählen nur einmal. Bricht der Filter ab, bleibt das Bild ungeprüft und damit gesperrt.</summary>
        public static void Check(Film f, Action<int, int> progress, Func<bool> stop)
        {
            var state = States(f.Clip); var todo = Needed(f).Where(k => state[k] == Open).ToArray(); var wanted = new HashSet<int>(todo); int total = todo.Length, done = 0; if (total == 0) return; Exception fail = null;
            using (var q = new BlockingCollection<Tuple<List<int>, byte[]>>(4))
            {
                // Eine Prüfung nach der anderen, denn der Erkenner nutzt schon alle Kerne. Das Lesen läuft daneben weiter.
                var work = Task.Factory.StartNew(() =>
                {
                    foreach (var x in q.GetConsumingEnumerable()) { if (fail != null || stop()) continue; try { byte r = (byte)(1 + Filter.Judge(x.Item2, f.Clip.W, f.Clip.H)); foreach (int k in x.Item1) state[k] = r; int n = Interlocked.Add(ref done, x.Item1.Count); if (progress != null) progress(n, total); } catch (Exception e) { fail = e; } }
                }, TaskCreationOptions.LongRunning);
                try
                {
                    foreach (var run in Film.Runs(todo, 30))
                    {
                        byte[] last = null; List<int> same = null; int k = run[0]; foreach (var px in f.Clip.Steady(run[0], run[1])) { if (fail != null || stop()) break; if (!wanted.Contains(k)) { k++; continue; } if (px != last) { if (same != null) q.Add(Tuple.Create(same, last)); same = new List<int>(); last = px; } same.Add(k++); } if (same != null && same.Count > 0) q.Add(Tuple.Create(same, last)); if (fail != null || stop()) break;
                    }
                }
                finally { q.CompleteAdding(); work.Wait(); }
            }
            if (fail is OperationCanceledException) throw fail; if (fail != null) throw new InvalidDataException(fail.Message, fail);
        }
        /// <summary>Letzte Schranke vor dem Export: jedes Bild muss geprüft und erlaubt sein.</summary>
        public static void Demand(Film f, Action<int, int> progress)
        {
            Check(f, progress, () => Locked(f)); if (Locked(f)) { var all = new InvalidDataException(Filter.Message + " " + L.T("Dieses Video ist ganz gesperrt, Rausschneiden hilft hier nicht.")); all.Data["gesperrt"] = true; throw all; }
            if (Missing(f) > 0) throw new InvalidDataException(L.T("Der Bildfilter konnte nicht alle Bilder prüfen.")); var bad = Blocked(f); if (bad.Count == 0 || f.Hold && Enough(f)) return;
            var stop = new InvalidDataException(Filter.Message + " " + L.T("Diese Stellen im Video sind betroffen: ") + Times(f, bad) + ". " + L.T("Beim Titelbild kannst du sie überbrücken oder rausschneiden.")); stop.Data["gesperrt"] = true; throw stop;
        }
    }

    /// <summary>Baut die Mod für ein Video als Startbildschirm.</summary>
    static class FilmExport
    {
        public static Film Of(Document doc) { var m = doc.Get("title"); var l = m == null ? null : m.Moving; return l == null ? null : l.Film; }
        public static ImageAsset Frame(Clip c, int k, byte[] px) { return new ImageAsset { Id = "bild:" + c.Id + "/" + k, Name = c.Name, W = c.W, H = c.H, Raw = px }; }
        /// <param name="progress">Anteil von 0 bis 1 und was gerade passiert.</param>
        public static void Build(Stream output, Document doc, Action<double, string> progress)
        {
            var slot = Catalog.Find("title"); var m = doc.Get("title").Clone(); var film = m.Moving.Film; Action<double, string> say = progress ?? ((p, t) => { }); Filter.Demand(doc, new[] { slot });
            FilmGuard.Demand(film, (i, n) => say(0.5 * i / n, L.F("Video wird geprüft, Bild {0} von {1}", i, n))); var c = film.Clip; int rn, rd; c.Pace(out rn, out rd); var kept = film.Kept; if (kept.Length < c.Least) throw new InvalidDataException(L.T("Vom Video ist zu wenig übrig. Es muss mindestens eine Sekunde lang sein."));
            var paint = Painter.Movie(slot, m, Encoder.W, Encoder.H); bool whole = Filter.NeedsWhole(slot, m); int done = 0; List<byte[]> pics; List<bool> keys;
            using (var e = new Encoder(rn, rd))
            {
                byte[] last = null, made = null; var state = FilmGuard.States(c);
                Action<int, byte[]> draw = (k, px) => { made = paint(Frame(c, k, px)); last = px; if (whole && Filter.Blocks(made, Encoder.W, Encoder.H)) { var stop = new InvalidDataException(Filter.Message + " " + L.T("Diese Stellen im Video sind betroffen: ") + FilmGuard.Times(film, new List<int[]> { new[] { k, k + 1 } }) + "."); stop.Data["gesperrt"] = true; throw stop; } };
                // Beginnt der Teil mit einer gesperrten Stelle, steht dort das erste erlaubte Bild. In die Mod kommt nur, was der Filter erlaubt hat.
                if (state[kept[0]] != FilmGuard.Fine) { int first = kept.First(k => state[k] == FilmGuard.Fine); foreach (var px in c.Steady(first, first + 1)) draw(first, px); }
                foreach (var run in Film.Runs(kept)) { int k = run[0]; foreach (var px in c.Steady(run[0], run[1])) { if (state[k] != FilmGuard.Fine) { if (!film.Hold) throw new InvalidDataException(L.T("Der Bildfilter konnte nicht alle Bilder prüfen.")); } else if (px != last) draw(k, px); e.Add(made); k++; if (++done % 5 == 0) say(0.5 + 0.45 * done / kept.Length, L.F("Video wird umgewandelt, Bild {0} von {1}", done, kept.Length)); } }
                e.Finish(); pics = e.Pictures; keys = e.Keys;
            }
            if (pics.Count != kept.Length) throw new InvalidDataException(L.T("Das Umwandeln des Videos hat nicht geklappt.")); say(0.96, L.T("Ton wird gemischt …")); var sound = film.Audio(); var ms = new MemoryStream(); int chunk; Usm.Write(ms, pics, keys, 5, Encoder.W, Encoder.H, rn, rd, TitleFilm.New, sound, out chunk); say(0.98, L.T("Datei wird geschrieben …"));
            var w = new PakWriter(output); foreach (var x in TitleFilm.Files(ms.ToArray(), Encoder.W, Encoder.H, pics.Count, (double)rn / rd, sound == null ? 0 : sound.Length / 2, chunk, film.Logo)) w.Add(x.Item1, x.Item2, x.Item3);
            foreach (var t in Catalog.Textures.Where(t => t.Group == 1)) { var exp = t.Skeleton(); var mip = t.Mips[0]; for (int o = mip.Offset; o < mip.Offset + mip.Length; o += 16) exp[o + 1] = 1; string n = (t.Mount + t.Name).Replace(Mount, ""); w.Add(n + ".uasset", t.Header, true); w.Add(n + ".uexp", exp, true); }
            w.Finish(Mount);
        }
        const string Mount = "../../../HerovsGame/Content/";
        /// <summary>Liest die fertige Datei noch einmal: sind alle Teile da, und stimmt die Zahl der Bilder?</summary>
        public static void Verify(string path, Film film)
        {
            using (var pak = new PakReader(path))
            {
                var e = pak.Find(Mount + TitleFilm.FilmFile); if (e == null) throw new InvalidDataException(L.T("Die Prüfung der fertigen Datei ist fehlgeschlagen.")); var d = pak.Read(e); int at = 0, pics = 0; Func<int, int> big = o => d[o] << 24 | d[o + 1] << 16 | d[o + 2] << 8 | d[o + 3];
                while (at + 32 <= d.Length) { if (d[at] == '@' && d[at + 3] == 'V' && d[at + 15] == 0) pics++; at += 8 + big(at + 4); } if (at != d.Length || pics != film.Kept.Length) throw new InvalidDataException(L.T("Die Prüfung der fertigen Datei ist fehlgeschlagen."));
            }
        }
    }
}
