using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RumbleStudio
{
    /// <summary>Zeitleiste eines Videos: heller Teil läuft in der Mod, Rot ist gesperrt, Lücken sind herausgeschnitten.</summary>
    sealed class FilmBar : FrameworkElement
    {
        public Func<Film> Film; public Func<int> Head;
        public FilmBar() { Height = 18; Margin = new Thickness(0, 8, 4, 0); SnapsToDevicePixels = true; System.Windows.Automation.AutomationProperties.SetName(this, L.T("Zeitleiste")); }
        protected override void OnRender(DrawingContext dc)
        {
            var f = Film(); if (f == null || ActualWidth < 10) return; double w = ActualWidth, h = ActualHeight, n = f.Clip.Frames; Action<Brush, int, int> part = (b, a, z) => dc.DrawRectangle(b, null, new Rect(a / n * w, 0, Math.Max(1.5, (z - a) / n * w), h));
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 4, 4)); dc.DrawRectangle(Ui.Brush(this, "Raised"), null, new Rect(0, 0, w, h)); var state = FilmGuard.States(f.Clip); var kept = f.Kept; dc.PushOpacity(0.35); foreach (var r in RumbleStudio.Film.Runs(kept)) part(Ui.Brush(this, "DimInk"), r[0], r[1]); dc.Pop();
            dc.PushOpacity(0.8); foreach (var r in RumbleStudio.Film.Runs(kept.Where(k => state[k] == FilmGuard.Fine), 3)) part(Ui.Brush(this, "DimInk"), r[0], r[1]); dc.Pop(); foreach (var r in FilmGuard.Blocked(f)) part(Ui.Brush(this, "Accent"), r[0], r[1]);
            int at = Head(); if (at >= 0) part(Ui.Brush(this, "Ink"), at, at); dc.Pop();
        }
    }

    /// <summary>Videos im Editor: einsetzen, zuschneiden, prüfen, abspielen.</summary>
    sealed partial class MainWindow
    {
        FilmBar bar; StackPanel status; Button play, big; string filmTrouble; bool checking, told; volatile string filmKey; volatile bool playing, halt; volatile int head = -1; System.Media.SoundPlayer speaker; int playRound;
        static string Clock(double s) { return (int)s / 60 + ":" + (s % 60).ToString("00.0"); }
        /// <summary>Das Video im Startbildschirm oder null.</summary>
        public Film CurrentFilm { get { return FilmExport.Of(Doc); } }
        static string FilmPattern { get { return L.T("Bilder und Videos|") + string.Join(";", kinds.Concat(Clip.Kinds).Distinct().Select(k => "*" + k)); } }

        void WireFilm()
        {
            // Großer Knopf direkt unter dem Bild, damit man das Abspielen nicht suchen muss
            big = Btn(L.T("▶  Abspielen"), TogglePlay, null, L.T("Zeigt das Video so, wie es im Spiel läuft (Leertaste)")); big.HorizontalAlignment = HorizontalAlignment.Center; big.VerticalAlignment = VerticalAlignment.Bottom; big.Margin = new Thickness(0, 0, 0, 42); big.MinWidth = 150; big.MinHeight = 34; big.Focusable = false; big.Visibility = Visibility.Collapsed; editor.Children.Add(big);
            Clip.StillReady += () => Window.Dispatcher.BeginInvoke(new Action(() => { Stage.InvalidateVisual(); })); Doc.Changed += ids => { if (!ids.Contains("title")) return; StopFilm(); CheckFilm(); }; Window.Closed += (s, e) => StopFilm();
        }
        /// <summary>Setzt ein Video ein. Es ersetzt das Video oder das große Bild, Texte und kleine Bilder bleiben darüber liegen.</summary>
        public async Task AddFilm(string path)
        {
            if (busy) return; busy = true; StopFilm(); ShowToast(Filter.Ready ? L.T("Video wird geöffnet …") : L.T("Bildfilter wird gestartet, das kann ein paar Sekunden dauern …"), false); var slot = Catalog.Find("title");
            try
            {
                ImageAsset first = null; var c = await Task.Run(() => { var x = Clip.Open(path); first = x.Grab(0); return x; }); HideToast(); told = false; filmTrouble = null;
                var l = new Layer { Kind = LayerKind.Image, Film = Film.Of(c), Image = first, Name = c.Name, Fit = (double)c.W / c.H < 1.5 ? Fit.Contain : Fit.Fill };
                Doc.Change(L.T("Video einsetzen"), new[] { slot.Id }, () => { var m = Doc.Ensure(slot.Id); var old = m.Layers.FirstOrDefault(x => x.Film != null) ?? m.Base; int i = old == null ? 0 : m.Layers.IndexOf(old); if (old != null) m.Layers.RemoveAt(i); m.Layers.Insert(i, l); }); Open(slot); Stage.Selected = l.Id; BuildSide(); Stage.InvalidateVisual();
                if (c.Length > Clip.MaxLength + 0.05) ShowToast(L.F("Das Video ist länger als {0} Sekunden. Welcher Teil läuft, stellst du rechts ein.", (int)Clip.MaxLength));
            }
            catch (Exception e) { if (!(e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)) throw; ShowToast(e.Message); }
            finally { busy = false; }
        }

        void FilmSide(Panel p, Layer l)
        {
            var c = l.Film.Clip; int rn, rd; c.Pace(out rn, out rd); p.Children.Add(Label("Video", "Head", new Thickness(0, 0, 0, 4))); var info = Label("", "Dim", new Thickness(0)); p.Children.Add(info); Func<Film> now = () => Stage.Current == null ? null : Stage.Current.Film;
            Action text = () => { var f = now(); if (f != null) info.Text = c.W + " × " + c.H + ", " + ((double)rn / rd).ToString("0.##") + L.T(" Bilder je Sekunde. In der Mod: ") + Clock(f.Seconds) + "."; }; text(); refresh.Add(text);
            bar = new FilmBar { Film = now, Head = () => head }; p.Children.Add(bar); var b = bar; refresh.Add(() => b.InvalidateVisual()); int most = c.Frame(Clip.MaxLength), least = c.Least, all = c.Frames;
            if (all > least)
            {
                AddSlider(p, L.T("Anfang"), 0, c.Time(all - least), 0, x => c.Time(x.Film.From), (x, v) => { var f = x.Film; f.From = Math.Max(0, Math.Min(all - least, c.Frame(v))); f.To = Math.Min(f.From + most, Math.Max(f.From + least, f.To)); f.ShowEnd = false; }, Clock);
                AddSlider(p, L.T("Ende"), c.Time(least), c.Time(all), c.Time(Math.Min(all, most)), x => c.Time(x.Film.To), (x, v) => { var f = x.Film; f.To = Math.Max(least, Math.Min(all, c.Frame(v))); f.From = Math.Max(f.To - most, Math.Min(f.To - least, f.From)); f.ShowEnd = true; }, Clock);
            }
            status = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; p.Children.Add(status); FilmStatus(); refresh.Add(FilmStatus);
            if (c.HasSound) { var on = new CheckBox { Content = L.T("Ton aus dem Video"), IsChecked = l.Film.Sound, Margin = new Thickness(0, 8, 0, 0) }; on.Click += (s, e) => LayerChange(L.T("Ton"), x => x.Film.Sound = on.IsChecked == true); refresh.Add(() => { var f = now(); if (f != null) on.IsChecked = f.Sound; }); p.Children.Add(on); AddSlider(p, L.T("Lautstärke"), 0, 100, 50, x => x.Film.Volume, (x, v) => x.Film.Volume = Math.Round(v), Pct); p.Children.Add(Label(L.T("Mit Ton ist die Musik im Startbildschirm aus. Was gesagt oder gesungen wird, kann der Filter nicht prüfen."), "Dim", new Thickness(0, 4, 0, 0))); }
            else p.Children.Add(Label(L.T("Dieses Video hat keinen Ton. Die Musik des Spiels läuft weiter."), "Dim", new Thickness(0, 8, 0, 0)));
            var logo = new CheckBox { Content = L.T("Logo des Spiels zeigen"), IsChecked = l.Film.Logo, Margin = new Thickness(0, 6, 0, 0) }; logo.Click += (s, e) => LayerChange(L.T("Logo"), x => x.Film.Logo = logo.IsChecked == true); refresh.Add(() => { var f = now(); if (f != null) logo.IsChecked = f.Logo; }); p.Children.Add(logo); Rule(p);
        }
        /// <summary>Was der Filter gerade macht oder gefunden hat, samt passenden Knöpfen.</summary>
        void FilmStatus()
        {
            var live = CurrentFilm; bool shows = Slot != null && Slot.Id == "title" && live != null && !Stage.ShowOriginal; big.Visibility = shows ? Visibility.Visible : Visibility.Collapsed; if (shows) { big.Content = playing ? L.T("■  Anhalten") : L.T("▶  Abspielen"); big.IsEnabled = playing || Playable(live).Length > 0; }
            if (status == null) return; var f = Stage.Current == null ? null : Stage.Current.Film; status.Children.Clear(); if (bar != null) bar.InvalidateVisual(); if (f == null) return; bool locked = FilmGuard.Locked(f); Action<string> say = t => status.Children.Add(Label(t, "Dim", new Thickness(0, 0, 0, 8))); int open = FilmGuard.Missing(f), all = FilmGuard.Total(f); var bad = FilmGuard.Blocked(f);
            if (filmTrouble != null) say(filmTrouble); else if (open > 0) say(L.F("Der Filter prüft jedes Bild: {0} %. Du kannst weiterarbeiten.", (all - open) * 100 / all)); else if (bad.Count == 0) say(L.T("Alle Bilder geprüft, nichts gesperrt."));
            if (locked) say(L.T("Dieses Video ist ganz gesperrt, Rausschneiden hilft hier nicht."));
            else if (bad.Count > 0)
            {
                if (f.Hold && FilmGuard.Enough(f)) say(L.F("Gesperrte Stellen sind überbrückt ({0}): Dort bleibt kurz das letzte erlaubte Bild stehen, der Ton läuft weiter.", bad.Count));
                else say(L.T("Der Filter sperrt: ") + FilmGuard.Times(f, bad, 4) + ". " + L.T("Er kann sich irren, aber so lässt sich das Video nicht exportieren.")); int rest = f.Kept.Length - bad.Sum(r => r[1] - r[0]);
                if (open == 0 && !FilmGuard.Enough(f)) say(L.T("Ohne diese Stellen bleibt zu wenig übrig. Nimm einen anderen Teil oder ein anderes Video."));
                else if (open == 0 && !f.Hold)
                {
                    // Kurze Stellen fallen überbrückt kaum auf, lange stehen sichtbar still. Danach richtet sich, welcher Knopf hervorsticht.
                    bool brief = bad.Max(r => r[1] - r[0]) <= f.Clip.Frame(1.5); var hold = Btn(L.T("Gesperrte Stellen überbrücken"), () => LayerChange(L.T("Gesperrte Stellen überbrücken"), x => x.Film.Hold = true), brief ? "Primary" : null, L.T("Zeigt so lange das letzte erlaubte Bild. Der Ton läuft weiter.")); hold.Margin = new Thickness(0, 0, 4, 6); status.Children.Add(hold);
                    if (rest >= f.Clip.Least) { var cut = Btn(L.T("Gesperrte Stellen rausschneiden"), CutBlocked, brief ? null : "Primary", L.T("Bild und Ton fehlen dort, das Video wird kürzer.")); cut.Margin = new Thickness(0, 0, 4, 8); status.Children.Add(cut); }
                }
            }
            play = Btn(playing ? L.T("Anhalten") : L.T("Abspielen"), TogglePlay); play.IsEnabled = playing || Playable(f).Length > 0; play.ToolTip = open == 0 ? null : L.T("Spielt den Teil, der schon geprüft ist"); var back = Btn(L.T("Schnitte zurück"), () => LayerChange(L.T("Schnitte zurück"), x => { x.Film.Cuts.Clear(); x.Film.Hold = false; })); back.IsEnabled = f.Cuts.Count > 0 || f.Hold; var row = Row(play, back); ((FrameworkElement)row).Margin = new Thickness(0, 0, 4, 0); status.Children.Add(row);
        }
        public void CutBlocked()
        {
            var f = CurrentFilm; if (f == null) return; var bad = FilmGuard.Blocked(f); if (bad.Count == 0) return; double before = f.Seconds; Doc.Change(L.T("Gesperrte Stellen rausschneiden"), new[] { "title" }, () => Doc.Get("title").Moving.Film.Cuts.AddRange(bad)); ShowToast(L.F("{0} Stellen herausgeschnitten, übrig bleiben {1}.", bad.Count, Clock(CurrentFilm.Seconds)), true, true);
        }

        // ---------- Prüfen im Hintergrund ----------
        static string Range(Film f) { return f == null ? null : f.Clip.Id + f.From + "/" + f.To + "/" + string.Join(",", f.Cuts.Select(c => c[0] + "-" + c[1])); }
        /// <summary>Prüft das Video, während man weiterarbeitet. Beim Export ist dann meist schon alles fertig.</summary>
        public async void CheckFilm()
        {
            filmKey = Range(CurrentFilm); if (checking || filmKey == null) return; checking = true;
            try
            {
                while (true)
                {
                    while (Doc.Pending || exporting || playing) await Task.Delay(250); var f = CurrentFilm; string key = filmKey = Range(f); if (f == null || FilmGuard.Missing(f) == 0) break; f = f.Clone(); filmTrouble = null; long last = 0; var clock = Stopwatch.StartNew();
                    try { await Task.Run(() => FilmGuard.Check(f, (i, n) => { long t = clock.ElapsedMilliseconds; if (t - Interlocked.Read(ref last) < 300) return; Interlocked.Exchange(ref last, t); Window.Dispatcher.BeginInvoke(new Action(FilmStatus)); }, () => key != filmKey || exporting || playing || closing || FilmGuard.Locked(f))); }
                    catch (Exception e) { filmTrouble = e.Message; break; }
                    if (closing || FilmGuard.Locked(f)) break;
                }
                while (Doc.Pending && !closing) await Task.Delay(100); if (closing || exporting) return; var gone = CurrentFilm;
                if (gone != null && filmTrouble == null && FilmGuard.Locked(gone)) { Doc.Change(L.T("Gesperrtes Video entfernen"), new[] { "title" }, () => Doc.Get("title").Layers.RemoveAll(l => l.Film != null)); if (Slot != null && Slot.Id == "title") Open(Slot); BlockedSheet(L.T("Das Video wurde entfernt: ") + Filter.Message); return; }
                var done = CurrentFilm; if (done != null && filmTrouble == null) { int n = FilmGuard.Blocked(done).Count; if (n > 0 && !told && !exporting && !done.Hold) { told = true; bool enough = done.Kept.Length - FilmGuard.Blocked(done).Sum(r => r[1] - r[0]) >= done.Clip.Least; ShowToast(!enough ? L.T("Der Filter hat das Video gesperrt.") : n == 1 ? L.T("Der Filter hat eine Stelle im Video gesperrt. Rechts kannst du sie überbrücken oder rausschneiden.") : L.F("Der Filter hat {0} Stellen im Video gesperrt. Rechts kannst du sie überbrücken oder rausschneiden.", n)); } }
            }
            finally { checking = false; FilmStatus(); }
        }
        public bool FilmReady { get { var f = CurrentFilm; return f != null && !checking && FilmGuard.Missing(f) == 0; } }

        // ---------- Abspielen ----------
        public bool Playing { get { return playing; } }
        public void TogglePlay() { if (playing) StopFilm(); else PlayFilm(); }
        /// <summary>Alles bis zum ersten Bild, das der Filter noch nicht gesehen hat. Unter einer Sekunde lohnt es sich nicht.</summary>
        static int[] Playable(Film f) { if (FilmGuard.Locked(f)) return new int[0]; var s = FilmGuard.States(f.Clip); var k = f.Kept.TakeWhile(x => s[x] != FilmGuard.Open).ToArray(); return k.Length >= f.Clip.Least ? k : new int[0]; }
        /// <summary>Spielt das Video so ab, wie es in der Mod läuft: mit Schnitten, Ausschnitt und Lautstärke.</summary>
        public async void PlayFilm()
        {
            var f = CurrentFilm; if (f == null || playing || exporting) return; f = f.Clone(); var ready = Playable(f); if (ready.Length == 0) return; bool part = ready.Length < f.Kept.Length; f.To = ready[ready.Length - 1] + 1; if (Stage.ShowOriginal) SetGame(false); playing = true; int round = ++playRound; FilmStatus(); var adjust = Doc.Get("title").Moving.Adjust.Clone(); Func<bool> on = () => playing && round == playRound; var c = f.Clip; var state = FilmGuard.States(c);
            try
            {
                var wav = await Task.Run(() => { var s = f.Audio(); return s == null ? null : Wav(s); }); if (!on()) return; if (wav != null) { speaker = new System.Media.SoundPlayer(new MemoryStream(wav)); speaker.Load(); } bool started = false; var clock = new Stopwatch();
                await Task.Run(() =>
                {
                    int i = 0; foreach (var run in Film.Runs(f.Kept)) { int k = run[0]; foreach (var px in c.Steady(run[0], run[1])) { if (!on()) return; if (!started) { started = true; clock.Start(); if (speaker != null) speaker.Play(); } double due = c.Time(i) * 1000, late = clock.Elapsed.TotalMilliseconds - due; if (late < 90 && state[k] == FilmGuard.Fine) { var a = OnScreen(c, k, px, adjust); double wait = due - clock.Elapsed.TotalMilliseconds; if (wait > 1) Thread.Sleep((int)wait); if (!on()) return; Film.Live = a; head = k; Window.Dispatcher.BeginInvoke(new Action(() => { Stage.InvalidateVisual(); if (bar != null) bar.InvalidateVisual(); })); } i++; k++; } }
                    double end = c.Time(i) * 1000 - clock.Elapsed.TotalMilliseconds; if (end > 0) Thread.Sleep((int)end);
                });
            }
            catch (Exception e) { if (!(e is InvalidDataException || e is IOException || e is System.Runtime.InteropServices.COMException || e is InvalidOperationException)) throw; ShowToast(e.Message); }
            finally { if (round == playRound) { StopFilm(); if (part) ShowToast(L.T("Bis hier ist das Video geprüft. Der Rest folgt gleich.")); } }
        }
        /// <summary>Macht ein Videobild fertig für den Schirm, damit die Oberfläche nur noch zeichnen muss.</summary>
        static ImageAsset OnScreen(Clip c, int k, byte[] px, Adjust adjust)
        {
            var a = FilmExport.Frame(c, k, px); int w = c.W, h = c.H; double s = Math.Min(1, 1280.0 / Math.Max(w, h)); if (s < 1) { w = (int)(w * s); h = (int)(h * s); px = Half(px, c.W, c.H, w, h); } a.Behind = Bitmaps.Backdrop(new ImageAsset { Id = a.Id, W = w, H = h, Raw = px }, adjust); a.Screen = Pixels.ToBitmap(Pixels.Apply(px, w, h, adjust), w, h); return a;
        }
        /// <summary>Schnelles Verkleinern nur für die Vorschau.</summary>
        static byte[] Half(byte[] s, int sw, int sh, int w, int h) { var d = new byte[w * h * 4]; Parallel.For(0, h, y => { int sy = y * sh / h, ty = Math.Min(sh - 1, sy + 1); for (int x = 0; x < w; x++) { int sx = x * sw / w, tx = Math.Min(sw - 1, sx + 1), o = (y * w + x) * 4; for (int c = 0; c < 4; c++) d[o + c] = (byte)((s[(sy * sw + sx) * 4 + c] + s[(sy * sw + tx) * 4 + c] + s[(ty * sw + sx) * 4 + c] + s[(ty * sw + tx) * 4 + c] + 2) >> 2); } }); return d; }
        static byte[] Wav(short[] s)
        {
            var m = new MemoryStream(); var w = new BinaryWriter(m); Action<string> id = t => w.Write(System.Text.Encoding.ASCII.GetBytes(t)); int n = s.Length * 2; id("RIFF"); w.Write(36 + n); id("WAVE"); id("fmt "); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(48000); w.Write(192000); w.Write((short)4); w.Write((short)16); id("data"); w.Write(n); var b = new byte[n]; Buffer.BlockCopy(s, 0, b, 0, n); w.Write(b); return m.ToArray();
        }
        public void StopFilm() { playRound++; if (!playing && Film.Live == null) return; playing = false; Film.Live = null; head = -1; if (speaker != null) { speaker.Stop(); speaker.Dispose(); speaker = null; } FilmStatus(); Stage.InvalidateVisual(); }
    }
}
