using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace RumbleStudio
{
    /// <summary>Projektdateien, Export und alle Dialoge, die als Blatt über dem Fenster liegen.</summary>
    sealed partial class MainWindow
    {
        Action sheetEscape; StackPanel sheetFoot; bool exporting; string exportFolder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

        // ---------- Blatt ----------
        StackPanel OpenSheet(string title, double width, Action escape)
        {
            var p = new StackPanel { Width = width }; if (title != null) { var h = Label(title, "Head", new Thickness(0, 0, 0, 12)); h.FontSize = 20; h.TextWrapping = TextWrapping.Wrap; p.Children.Add(h); }
            var dock = new DockPanel(); sheetFoot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(sheetFoot, Dock.Bottom); dock.Children.Add(sheetFoot); dock.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); Get<Border>("Sheet").Child = dock; var host = Get<Grid>("SheetHost"); if (host.Visibility != Visibility.Visible) FadeIn(host); host.Visibility = Visibility.Visible; sheetEscape = escape; return p;
        }
        public void CloseSheet() { Get<Grid>("SheetHost").Visibility = Visibility.Collapsed; Get<Border>("Sheet").Child = null; sheetEscape = null; }
        void Actions(Panel p, params Button[] b)
        {
            sheetFoot.Margin = new Thickness(0, 22, 0, 0); foreach (var x in b) { x.Margin = new Thickness(8, 0, 0, 0); x.MinHeight = 36; sheetFoot.Children.Add(x); } if (b.Length > 0) Window.Dispatcher.BeginInvoke(new Action(() => b[b.Length - 1].Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }
        void AskSave(Action then)
        {
            var p = OpenSheet(L.T("Änderungen speichern?"), 430, CloseSheet); p.Children.Add(Label(L.T("Ohne Speichern gehen deine letzten Änderungen am Projekt verloren."), "Dim", new Thickness(0)));
            Actions(p, Btn(L.T("Abbrechen"), CloseSheet), Btn(L.T("Nicht speichern"), () => { CloseSheet(); then(); }), Btn(L.T("Speichern"), () => { CloseSheet(); if (SaveProject(false)) then(); }, "Primary"));
        }
        void IfClean(Action then) { Doc.Commit(null); if (Doc.Dirty && Doc.Used.Any()) AskSave(then); else then(); }

        // ---------- Projekt ----------
        public void NewProject() { IfClean(() => { Doc.Reset(null, null); DropBackup(); Show(Page); }); }
        public void OpenProject(string path)
        {
            if (path == null)
            {
                var d = new Microsoft.Win32.OpenFileDialog { Title = L.T("Projekt oder Mod öffnen"), Filter = L.T("Projekte und Mods|*.motiv;*.rumble;*.pak"), Multiselect = true }; if (d.ShowDialog(Window) != true) return;
                var mods = d.FileNames.Where(IsMod).ToArray(); if (mods.Length > 0) { var ignore = OpenMods(mods); return; } path = d.FileName;
            }
            IfClean(() => Guard(() => LoadProject(path, false)));
        }
        public void LoadProject(string path, bool recovered)
        {
            var notes = new List<string>(); var d = ProjectFile.Load(path, notes); int gone = Filter.Clean(d); bool own = Path.GetExtension(path).ToLowerInvariant() == ".motiv"; Doc.Reset(d, own && !recovered ? path : null); if (recovered || !own) Doc.SavedRevision = -1;
            var first = Pages.FirstOrDefault(p => p.Slots.Any(s => Doc.Has(s.Id))) ?? Pages[0]; Show(first); UpdateHeader(); if (notes.Count > 0) ShowToast(string.Join(" ", notes.Take(2)) + (notes.Count > 2 ? L.T(" Und ") + (notes.Count - 2) + L.T(" weitere Hinweise.") : "")); else if (!own) ShowToast(L.T("Projekt aus dem alten RumbleStudio übernommen. Beim Speichern entsteht eine neue .motiv-Datei.")); if (gone > 0) BlockedSheet((gone == 1 ? L.T("1 Bild") : gone + L.T(" Bilder")) + L.T(" entfernt: ") + Filter.Message);
        }
        public bool SaveProject(bool ask)
        {
            Doc.Commit(null); if (!Doc.Used.Any()) { ShowToast(L.T("Es gibt noch nichts zu speichern.")); return false; } string path = Doc.Path;
            if (ask || path == null) { var d = new Microsoft.Win32.SaveFileDialog { Title = L.T("Projekt speichern"), Filter = L.T("RumbleStudio-Projekt|*.motiv"), FileName = path == null ? L.T("Meine Motive.motiv") : Path.GetFileName(path), AddExtension = true, DefaultExt = ".motiv" }; if (d.ShowDialog(Window) != true) return false; path = d.FileName; }
            try { ProjectFile.SaveFile(path, Doc); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; ShowToast(L.T("Speichern hat nicht geklappt: ") + e.Message); return false; }
            Doc.Path = path; Doc.SavedRevision = Doc.Revision; DropBackup(); UpdateHeader(); ShowToast(L.T("Gespeichert: ") + Path.GetFileName(path)); return true;
        }
        void AutoSave()
        {
            if (!Doc.Dirty || Doc.Pending || Doc.Revision == autoRevision || !Doc.Used.Any()) return; autoRevision = Doc.Revision; var snap = Doc.Snapshot(); Task.Run(() => { try { Directory.CreateDirectory(DataFolder); ProjectFile.SaveFile(Backup, snap); } catch (Exception) { } });
        }
        void DropBackup() { try { if (File.Exists(Backup)) File.Delete(Backup); } catch (Exception) { } }
        public void OfferBackup()
        {
            if (!File.Exists(Backup)) return; var p = OpenSheet(L.T("Arbeit wiederherstellen?"), 440, null); p.Children.Add(Label(L.T("RumbleStudio wurde beim letzten Mal nicht normal beendet. Es gibt eine automatische Sicherung vom ") + File.GetLastWriteTime(Backup).ToString(L.T("d. MMMM, HH:mm")) + L.T(" Uhr."), "Dim", new Thickness(0)));
            Actions(p, Btn(L.T("Verwerfen"), () => { CloseSheet(); DropBackup(); }), Btn(L.T("Wiederherstellen"), () => { CloseSheet(); LoadProject(Backup, true); }, "Primary"));
        }
        void SavePng()
        {
            if (Slot == null || !Doc.Has(Slot.Id)) return; var d = new Microsoft.Win32.SaveFileDialog { Title = L.T("Motiv als PNG speichern"), Filter = "PNG|*.png", FileName = Slot.Title + ".png" }; if (Filter.Blocks(Slot, Doc.Get(Slot.Id))) { BlockedSheet(Filter.Message); return; } if (d.ShowDialog(Window) != true) return; var px = Painter.Render(Slot, Doc.Get(Slot.Id), Slot.W, Slot.H); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(Pixels.ToBitmap(px, Slot.W, Slot.H))); ProjectFile.WriteSafely(d.FileName, s => { var m = new MemoryStream(); e.Save(m); m.WriteTo(s); }); ShowToast(L.T("Gespeichert: ") + Path.GetFileName(d.FileName));
        }

        // ---------- Export ----------
        public void ExportSheet()
        {
            StopFilm(); Doc.Commit(null); var p = OpenSheet(L.T("Als PAK exportieren"), 520, CloseSheet); p.Children.Add(Label(L.T("Jeder Bereich wird eine eigene Datei. Danach öffnet RumbleStudio jede Datei noch einmal und prüft sie."), "Dim", new Thickness(0, 0, 0, 14))); var picks = new List<Tuple<Category, CheckBox>>(); Button go = null;
            Action update = () => { int n = picks.Count(x => x.Item2.IsChecked == true); if (go != null) { go.Content = n == 1 ? L.T("1 PAK speichern") : L.F("{0} PAKs speichern", n); go.IsEnabled = n > 0; } };
            foreach (Category c in Enum.GetValues(typeof(Category))) { int n = Doc.Count(Catalog.In(c).Where(s => s.Parent == null)); if (n == 0) continue; var d = new DockPanel(); var t = new TextBlock { Text = c == Category.Title && CurrentFilm != null ? "Video, " + Clock(CurrentFilm.Seconds) : c == Category.Card || c == Category.Title ? "" : n + (n == 1 ? L.T(" Motiv") : L.T(" Motive")), HorizontalAlignment = HorizontalAlignment.Right }; t.SetResourceReference(TextBlock.ForegroundProperty, "DimInk"); DockPanel.SetDock(t, Dock.Right); d.Children.Add(t); d.Children.Add(new TextBlock { Text = Exporter.Names[(int)c] }); var b = new CheckBox { Content = d, IsChecked = true, Height = 34, HorizontalContentAlignment = HorizontalAlignment.Stretch }; b.Click += (s, e) => update(); picks.Add(Tuple.Create(c, b)); p.Children.Add(b); }
            var bare = EmptySurfaces(Doc); if (bare.Length > 0 && bare.Length < Catalog.Surfaces.Count) p.Children.Add(Label(L.T("Poster ohne eigenes Motiv bleiben im Spiel original: ") + string.Join(", ", bare.Select(s => s.Name)) + ".", "Dim", new Thickness(0, 8, 0, 0)));
            p.Children.Add(Label(L.T("Zielordner"), "Dim", new Thickness(0, 14, 0, 6))); var row = new DockPanel(); var folder = new TextBox { Text = exportFolder, IsReadOnly = true }; var change = Btn(L.T("Ändern"), () => { using (var f = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = exportFolder, Description = L.T("Ordner außerhalb des Spiels wählen") }) if (f.ShowDialog() == System.Windows.Forms.DialogResult.OK) { Exporter.CheckTarget(Path.Combine(f.SelectedPath, "x.pak")); exportFolder = folder.Text = f.SelectedPath; SaveSettings(); } }); change.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(change, Dock.Right); row.Children.Add(change); row.Children.Add(folder); p.Children.Add(row);
            p.Children.Add(Label(L.T("My Hero Ultra Rumble untersagt Änderungen am Spiel. Mods können zu einer Kontosperre führen. RumbleStudio installiert nichts."), "Dim", new Thickness(0, 14, 0, 0))); go = Btn("", () => { var ignore = RunExport(picks.Where(x => x.Item2.IsChecked == true).Select(x => x.Item1).ToArray(), exportFolder); }, "Primary"); update(); Actions(p, Btn(L.T("Abbrechen"), CloseSheet), go);
        }
        public async Task<List<PakResult>> RunExport(Category[] cats, string folder)
        {
            StopFilm(); halt = false; var p = OpenSheet(L.T("Export läuft"), 520, null); var film = cats.Contains(Category.Title) ? CurrentFilm : null; if (film != null) { film = film.Clone(); p.Children.Add(Label(L.T("Ein Video umzuwandeln dauert ein paar Minuten."), "Dim", new Thickness(0, 0, 0, 8))); Actions(p, Btn(L.T("Abbrechen"), () => halt = true)); } var note = Label(L.T("Texturen werden berechnet …"), "Dim", new Thickness(0, 0, 0, 12)); p.Children.Add(note); var track = new Grid { Height = 4 }; var bg = new Rectangle(); bg.SetResourceReference(Shape.FillProperty, "Lifted"); var line = new Rectangle { HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }; line.SetResourceReference(Shape.FillProperty, "Paper"); track.Children.Add(bg); track.Children.Add(line); p.Children.Add(track);
            exporting = true; var snap = Doc.Snapshot(); var results = new List<PakResult>(); string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss"), current = null; var clock = Stopwatch.StartNew(); double total = 1, before = 0;
            try
            {
                current = L.T("Bildfilter"); note.Text = L.T("Motive werden geprüft …"); await RenderThread.Heavy(() => { if (cats.Contains(Category.Icon)) Icons.Complete(snap); Filter.Demand(snap, cats.SelectMany(Catalog.In)); return true; }); total = cats.Sum(c => Composer.TexturesFor(c, snap).Count);
                foreach (var c in cats)
                {
                    current = Exporter.Names[(int)c]; string path = Path.Combine(folder, "RumbleStudio-" + current.Replace(' ', '-') + "-" + stamp + "-WindowsNoEditor_P.pak"); Exporter.CheckTarget(path); double b0 = before;
                    var r = await RenderThread.Heavy(() =>
                    {
                        Dictionary<TextureTemplate, double> q = null; ProjectFile.WriteSafely(path, s => q = Exporter.Build(s, c, snap, (i, n, name) => { if (halt) throw new OperationCanceledException(); int size = Composer.TexturesFor(c, snap).Count; Window.Dispatcher.BeginInvoke(new Action(() => { note.Text = current + ": " + name; line.Width = 520 * Math.Min(1, (b0 + (double)i / n * size) / total); })); }));
                        Window.Dispatcher.BeginInvoke(new Action(() => note.Text = current + L.T(": Datei wird geprüft …"))); var x = Exporter.Inspect(path, 300); foreach (var t in x.Textures) { double v; if (q.TryGetValue(t.Texture, out v)) t.Psnr = v; } if (x.Unknown.Count > 0 || x.Textures.Any(t => t.Problem != null || t.Other) || x.Textures.Count != Composer.TexturesFor(c, snap).Count) throw new InvalidDataException(L.T("Die Prüfung der fertigen Datei ist fehlgeschlagen.")); if (c == Category.Title && film != null) { FilmExport.Verify(path, film); foreach (var t in x.Textures) { t.Thumb = null; if (t.Texture.IsArt) t.Thumb = Painter.Thumb(Catalog.Find("title"), snap.Get("title"), 300, 169); } } return x;
                    });
                    results.Add(r); before += Composer.TexturesFor(c, snap).Count;
                }
                Report(results, clock.Elapsed.TotalSeconds, folder);
            }
            catch (Exception e)
            {
                if (e is OperationCanceledException) { CloseSheet(); ShowToast(L.T("Export abgebrochen")); return results; } if (e.Data.Contains("gesperrt")) { BlockedSheet(e.Message); return results; }
                p = OpenSheet(L.T("Export abgebrochen"), 480, CloseSheet); p.Children.Add(Label(current + ": " + e.Message, "Dim", new Thickness(0))); if (results.Count > 0) p.Children.Add(Label(L.T("Bereits fertig: ") + string.Join(", ", results.Select(r => Path.GetFileName(r.Path))), "Dim", new Thickness(0, 10, 0, 0))); Actions(p, Btn(L.T("Schließen"), CloseSheet, "Primary"));
            }
            finally { exporting = false; CheckFilm(); }
            return results;
        }
        static string Size(long b) { return b > 1 << 20 ? (b / 1048576.0).ToString("0.0") + " MB" : b / 1024 + " KB"; }
        void Report(List<PakResult> all, double secs, string folder)
        {
            var p = OpenSheet(all.Count == 1 ? L.T("1 PAK erstellt und geprüft") : all.Count + L.T(" PAKs erstellt und geprüft"), 640, CloseSheet); p.Children.Add(Label(all.All(r => r.Film) ? L.F("Fertig nach {0} Sekunden. Teste die Mod im Spiel, bevor du sie weitergibst.", secs.ToString("0")) : all.Sum(r => r.Textures.Count) + L.T(" Texturen in ") + secs.ToString("0.0") + L.T(" Sekunden. Die Bilder unten stammen aus den fertigen Dateien."), "Dim", new Thickness(0, 0, 0, 6))); foreach (var r in all) ResultBlock(p, r);
            Actions(p, Btn(L.T("Ordner öffnen"), () => Process.Start("explorer.exe", "/select,\"" + all[0].Path + "\"")), Btn(L.T("Fertig"), CloseSheet, "Primary"));
        }
        void ResultBlock(Panel p, PakResult r, int show = 24)
        {
            var h = new TextBlock { Text = Path.GetFileName(r.Path), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 16, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = r.Path }; p.Children.Add(h); var q = r.Textures.Where(t => !double.IsNaN(t.Psnr) && t.Psnr < 98).Select(t => t.Psnr).ToArray(); p.Children.Add(Label(r.Film ? Size(r.Bytes) + ", Video" : Size(r.Bytes) + ", " + (r.Textures.Count == 1 ? L.T("1 Textur") : r.Textures.Count + L.T(" Texturen")) + (r.Textures.Any(t => !double.IsNaN(t.Psnr)) ? q.Length > 0 ? L.T(", Bildtreue ") + q.Min().ToString("0") + (q.Length > 1 ? L.T(" bis ") + q.Max().ToString("0") : "") + " dB" : L.T(", verlustfrei") : ""), "Dim", new Thickness(0, 0, 0, 8)));
            var art = r.Textures.Where(t => t.Thumb != null && t.Texture.IsArt).ToArray(); int extra = r.Film ? 0 : r.Textures.Count(t => !t.Texture.IsArt); var w = new WrapPanel(); p.Children.Add(w); foreach (var t in art.Take(show)) { var img = new Image { Source = t.Thumb, Height = 78, Margin = new Thickness(0, 0, 6, 6), ToolTip = t.Texture.ShortName + "\n" + t.Texture.Width + " × " + t.Texture.Height + ", " + t.Texture.Format + (t.Problem == null ? "" : "\n" + t.Problem) }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); var b = new Border { Child = img }; w.Children.Add(b); } if (art.Length > show) p.Children.Add(Label(L.T("Und ") + (art.Length - show) + L.T(" weitere."), "Dim", new Thickness(0))); if (extra > 0) p.Children.Add(Label(L.T("Dazu ") + (extra == 1 ? L.T("eine Begleittextur") : extra + L.T(" Begleittexturen")) + L.T(" (andere Größen, Masken, Effekte)."), "Dim", new Thickness(0)));
        }

        // ---------- Fertige Mods öffnen ----------
        public Task InspectPak(string path) { return OpenMods(path == null ? null : new[] { path }); }
        /// <summary>Zeigt, was in Mod-Dateien steckt, und holt die Bilder auf Wunsch ins Projekt.</summary>
        public async Task OpenMods(string[] paths)
        {
            if (paths == null) { var d = new Microsoft.Win32.OpenFileDialog { Title = L.T("Mod öffnen"), Filter = L.T("Mod-Dateien|*.pak"), Multiselect = true }; if (d.ShowDialog(Window) != true) return; paths = d.FileNames; }
            ShowToast(paths.Length == 1 ? L.T("Mod wird gelesen …") : L.F("{0} Mods werden gelesen …", paths.Length), false); var good = new List<PakResult>(); var bad = new List<string>();
            foreach (var path in paths)
            {
                try { good.Add(await RenderThread.Heavy(() => Exporter.Inspect(path, 200))); }
                catch (Exception e) { bad.Add(Path.GetFileName(path) + ": " + (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException ? e.Message : L.T("Diese Datei lässt sich nicht lesen."))); }
            }
            HideToast(); if (good.Count == 0) { ShowToast(string.Join(" ", bad.Take(2))); return; } var slots = good.SelectMany(Exporter.SlotsIn).Distinct().ToArray(); int n = slots.Length;
            var p = OpenSheet(n == 0 ? L.T("Keine passenden Bilder gefunden") : n == 1 ? L.T("1 Bild gefunden") : L.F("{0} Bilder gefunden", n), 640, CloseSheet);
            p.Children.Add(Label(n == 0 ? L.T("In dieser Mod ist nichts, was RumbleStudio bearbeiten kann. Es kennt Ladebilder, Titelbild, Level-up-Karte, Charakter-Icons, Namensschilder und Poster.") : string.Join(", ", slots.GroupBy(s => s.Category).Select(g => Exporter.Names[(int)g.Key] + " " + g.Count())) + ". " + L.T("Du kannst sie ins Projekt holen, einzelne tauschen und neu exportieren."), "Dim", new Thickness(0)));
            foreach (var r in good) ResultBlock(p, r, good.Count == 1 ? 24 : 12);
            var rest = good.SelectMany(r => r.Unknown).Select(Path.GetFileNameWithoutExtension).Distinct().ToArray();
            if (rest.Length > 0 && n > 0) p.Children.Add(Label(L.T("Das hier kann RumbleStudio nicht übernehmen, in deiner neuen Mod fehlt es also: ") + string.Join(", ", rest.Take(4)) + (rest.Length > 4 ? L.T(" und ") + (rest.Length - 4) + L.T(" weitere") : "") + ".", "Dim", new Thickness(0, 10, 0, 0)));
            if (bad.Count > 0) p.Children.Add(Label(L.T("Nicht lesbar: ") + string.Join(" ", bad.Take(3)), "Dim", new Thickness(0, 10, 0, 0)));
            if (good.Any(r => r.Film)) p.Children.Add(Label(L.T("Der Startbildschirm dieser Mod ist ein Video. Das lässt sich nicht zurückholen."), "Dim", new Thickness(0, 10, 0, 0))); var close = Btn(L.T("Schließen"), CloseSheet, n > 0 ? null : "Primary"); if (n == 0) { Actions(p, close); return; }
            int hit = slots.Count(s => Doc.Has(s.Id)); if (hit > 0) p.Children.Add(Label(hit == 1 ? L.T("1 belegter Platz in deinem Projekt wird ersetzt.") : L.F("{0} belegte Plätze in deinem Projekt werden ersetzt.", hit), "Dim", new Thickness(0, 10, 0, 0)));
            p.Children.Add(Label(L.T("Die Mod ist von jemand anderem? Dann frag, bevor du eine geänderte Version veröffentlichst."), "Dim", new Thickness(0, 10, 0, 0)));
            Actions(p, close, Btn(L.T("Bilder ins Projekt holen"), () => { var ignore = TakeMods(good.Select(r => r.Path).ToArray()); }, "Primary"));
        }
        /// <summary>Holt die Bilder. Jedes läuft durch den Filter, bevor es ins Projekt kommt.</summary>
        async Task TakeMods(string[] paths)
        {
            CloseSheet(); ShowToast(L.T("Bilder werden entpackt …"), false);
            try
            {
                int gone = 0; string[] lost = null; var d = await RenderThread.Heavy(() => { var all = new Document(); foreach (var path in paths) { var one = Exporter.Recover(path); foreach (var id in one.Used.ToArray()) all.Put(id, one.Get(id)); } var had = all.Used.ToArray(); gone = Filter.Clean(all); lost = had.Where(i => !all.Has(i)).Select(i => Catalog.Find(i).Title).ToArray(); return Icons.Tidy(all); });
                var ids = d.Used.ToArray(); HideToast(); if (ids.Length == 0) { if (gone > 0) BlockedSheet(Filter.Message); else ShowToast(L.T("In dieser Datei liegen keine übernehmbaren Bilder.")); return; }
                int hit = ids.Count(Doc.Has); Doc.Change(L.T("Aus Mod übernehmen"), ids, () => { foreach (var i in ids) Doc.Put(i, d.Get(i)); }); Show(Pages.First(x => x.Slots.Any(s => s.Id == ids[0])));
                ShowToast((ids.Length == 1 ? L.T("1 Bild übernommen") : ids.Length + L.T(" Bilder übernommen")) + (hit > 0 ? ", " + hit + L.T(" davon ersetzt") : "") + (gone > 0 ? ". " + L.F("Der Filter hat {0} gesperrt, dort bleibt das Original: ", gone) + string.Join("; ", lost.Take(4)) + (lost.Length > 4 ? L.T(" und ") + (lost.Length - 4) + L.T(" weitere") : "") : "") + ".", true, true);
            }
            catch (Exception e) { HideToast(); ShowToast(L.T("Übernehmen nicht möglich: ") + e.Message); }
        }

        void HelpSheet()
        {
            var p = OpenSheet(L.T("So funktioniert RumbleStudio"), 600, CloseSheet); Action<string, string> part = (h, t) => { p.Children.Add(Label(h, "Head", new Thickness(0, 12, 0, 4))); p.Children.Add(Label(t, "Dim", new Thickness(0))); };
            part(L.T("Bilder verteilen"), L.T("Links den Bereich wählen, dann Bilder oder einen ganzen Ordner auf die Wand ziehen. Kacheln tauschst du durch Ziehen, mit Strg wird kopiert. Strg- und Umschalt-Klick wählen mehrere aus.")); part(L.T("Namensschilder"), L.T("Der Balken hinter deinem Namen. Such mit Strg+F deine Figur oder leg ein Bild auf alle Schilder. Im Editor kannst du ein fertiges Motiv auf andere Schilder kopieren.")); part(L.T("Motiv gestalten"), L.T("Ein Klick auf eine Kachel öffnet den Editor. Dort kannst du Bilder und Texte übereinanderlegen, ziehen, drehen und in der Größe ändern. Umschalt rastet die Drehung in 15°-Schritten ein, Alt schaltet das Einrasten beim Ziehen ab.")); part(L.T("Video als Startbildschirm"), L.T("Beim Titelbild kannst du auch ein Video oder ein bewegtes GIF hineinziehen. Rechts stellst du Anfang, Ende, Ton und Lautstärke ein. Der Filter prüft jedes einzelne Bild, gesperrte Stellen kannst du mit einem Klick überbrücken oder rausschneiden. Das Video selbst liegt nicht im Projekt, lass die Datei also an ihrem Platz.")); part(L.T("Spielansicht"), L.T("Zeigt das Bild so, wie es nach der Texturkompression aus der fertigen Datei kommt.")); part(L.T("Exportieren"), L.T("Pro Bereich entsteht eine PAK-Datei. RumbleStudio legt nichts im Spielordner ab. Mods sind laut Spielbedingungen untersagt, die Nutzung ist dein Risiko.")); part(L.T("Bildfilter"), L.T("Freizügige und pornografische Bilder werden beim Einfügen und beim Export gesperrt. Die Prüfung läuft nur auf deinem PC, es wird nichts hochgeladen. Der Filter kann sich irren.")); part(L.T("Tasten"), L.T("Strg+Z und Strg+Y: rückgängig, wiederholen.  Strg+I: Bild.  T: Text.  G: Spielansicht.  O: Original.  Strg+D: Ebene verdoppeln.  Entf: entfernen.  Bild auf und ab: Platz wechseln.  Esc: zurück.")); Actions(p, Btn(L.T("Lizenzen"), LicenseSheet), Btn(L.T("Schließen"), CloseSheet, "Primary"));
        }
        /// <summary>Freundliche Nachricht bei gesperrten Bildern, ohne Vorwurf, weil der Filter sich irren kann.</summary>
        void BlockedSheet(string what)
        {
            HideToast(); var p = OpenSheet(L.T("Das wurde gesperrt"), 480, CloseSheet); Action<string> say = x => { var b = Label(x, "Dim", new Thickness(0, 0, 0, 12)); b.SetResourceReference(TextBlock.ForegroundProperty, "Ink"); p.Children.Add(b); }; say(what);
            say(L.T("Mit Pornografie aufhören lohnt sich. Falls du öfter damit zu tun hast: Es ist nicht leicht, aber du schaffst das, einen Tag nach dem anderen. Ein Rückfall macht deinen Fortschritt nicht kaputt. Und wenn es schwer wird, rede mit jemandem, dem du vertraust."));
            p.Children.Add(Label(L.T("War das Bild harmlos? Dann hat sich der Filter geirrt und du bist nicht gemeint. Versuch es mit einem anderen Ausschnitt oder einem anderen Bild."), "Dim", new Thickness(0))); Actions(p, Btn(L.T("Verstanden"), CloseSheet, "Primary"));
        }
        /// <summary>Wechselt die Sprache und startet die App dafür neu.</summary>
        void SwitchLanguage()
        {
            IfClean(() =>
            {
                L.English = !L.English; SaveSettings(); string open = Doc.Path; closing = true; DropBackup(); Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location, open == null ? "" : "\"" + open + "\""); Window.Close();
            });
        }
        void LicenseSheet()
        {
            var p = OpenSheet(L.T("Lizenzen"), 600, CloseSheet); using (var r = new StreamReader(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("lizenzen"))) p.Children.Add(Label(r.ReadToEnd(), "Dim", new Thickness(0))); Actions(p, Btn(L.T("Schließen"), CloseSheet, "Primary"));
        }
    }
}
