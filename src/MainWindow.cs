using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

namespace RumbleStudio
{
    /// <summary>Eine Seite der Navigation: Ladebilder, Titelbild, Karte oder eine Posterfläche.</summary>
    sealed class Page { public string Title, Info; public Category Category; public Surface Surface; public Slot[] Slots; public TextBlock Count; public RadioButton Button; public Ellipse Dot; }

    sealed partial class MainWindow
    {
        public readonly Window Window; public readonly Document Doc = new Document(); public readonly List<Page> Pages = new List<Page>();
        public Page Page; public Slot Slot; public readonly Stage Stage = new Stage(); public readonly Dictionary<string, Tile> Tiles = new Dictionary<string, Tile>(); public readonly HashSet<string> Selection = new HashSet<string>();
        readonly Dictionary<string, BitmapSource> thumbs = new Dictionary<string, BitmapSource>(); readonly Dictionary<string, int> versions = new Dictionary<string, int>();
        readonly ScrollViewer wall = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Background = Brushes.Transparent, AllowDrop = true }; readonly StackPanel wallStack = new StackPanel { Margin = new Thickness(10, 0, 6, 20) };
        readonly DispatcherTimer gameTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) }, toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }, saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(40) };
        readonly TextBlock stageNote = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(20, 0, 20, 14), IsHitTestVisible = false };
        readonly Grid editor = new Grid(); Motif clipMotif; Layer clipLayer; bool light, closing, busy; int autoRevision; string clipStamp;
        public static string DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RumbleStudio");
        static string Backup { get { return Path.Combine(DataFolder, "sicherung.motiv"); } }
        static string Settings { get { return Path.Combine(DataFolder, "einstellungen.txt"); } }

        T Get<T>(string name) where T : class { var t = Window.FindName(name) as T; if (t == null) throw new InvalidOperationException(name); return t; }
        static object Xaml(string name) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) using (var r = new StreamReader(s)) return XamlReader.Parse(L.Xaml(r.ReadToEnd())); }

        public MainWindow()
        {
            Filter.Warm(); LoadSettings(); L.Apply();
            if (Application.Current != null) Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)Xaml("Theme.xaml"));
            Window = (Window)Xaml("Window.xaml"); RestoreWindow(); ApplyTheme(); WireIcon();
            Stage.Doc = Doc; Stage.Margin = new Thickness(0, 0, 0, 30); editor.Children.Add(Stage); stageNote.SetResourceReference(TextBlock.ForegroundProperty, "DimInk"); editor.Children.Add(stageNote); wall.Content = wallStack; Get<Grid>("Center").Children.Add(wall); Get<Grid>("Center").Children.Add(editor);
            BuildPages(); Wire(); WireFilm(); UpdateHeader(); Show(Pages[0]);
        }

        // ---------- Aussehen ----------
        void LoadSettings()
        {
            light = false; try { var v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0); light = v is int && (int)v == 1; } catch (Exception) { }
            try { if (File.Exists(Settings)) foreach (var l in File.ReadAllLines(Settings)) { if (l == "ansicht=hell") light = true; if (l == "ansicht=dunkel") light = false; if (l == "sprache=de") L.English = false; if (l == "sprache=en") L.English = true; if (l.StartsWith("ziel=") && Directory.Exists(l.Substring(5))) exportFolder = l.Substring(5); if (l.StartsWith("fenster=")) window = l.Substring(8).Split(' '); } } catch (IOException) { }
        }
        void SaveSettings() { try { Directory.CreateDirectory(DataFolder); File.WriteAllLines(Settings, new[] { "ansicht=" + (light ? "hell" : "dunkel"), "ziel=" + exportFolder, "sprache=" + (L.English ? "en" : "de"), "fenster=" + WindowSize() }); } catch (Exception) { } }
        string[] window;
        string WindowSize() { var r = Window.RestoreBounds; return r.IsEmpty ? window == null ? "" : string.Join(" ", window) : (int)r.Width + " " + (int)r.Height + (Window.WindowState == WindowState.Maximized ? " voll" : ""); }
        /// <summary>Öffnet das Fenster so groß, wie es zuletzt war, aber nie größer als der Bildschirm.</summary>
        void RestoreWindow()
        {
            int w, h; if (window == null || window.Length < 2 || !int.TryParse(window[0], out w) || !int.TryParse(window[1], out h)) return; var a = SystemParameters.WorkArea; Window.Width = Math.Max(Window.MinWidth, Math.Min(a.Width, w)); Window.Height = Math.Max(Window.MinHeight, Math.Min(a.Height, h)); if (window.Length > 2) Window.WindowState = WindowState.Maximized;
        }
        public void ApplyTheme()
        {
            var p = light ? "Canvas #F6F6F7|Panel #FFFFFF|Raised #EAEBED|Lifted #DDDFE2|Well #FFFFFF|Line #DFE1E4|Ink #17181A|DimInk #5C6066|Paper #17181A|PaperInk #FFFFFF|Accent #DB3E2C"
                          : "Canvas #131416|Panel #1A1B1E|Raised #212326|Lifted #303338|Well #131416|Line #2A2C30|Ink #F2F2F3|DimInk #9DA1A7|Paper #F2F2F3|PaperInk #131416|Accent #FF6152";
            foreach (var x in p.Split('|')) { var a = x.Split(' '); Window.Resources[a[0]] = Painter.B(a[1]); if (Application.Current != null) Application.Current.Resources[a[0]] = Painter.B(a[1]); } foreach (var t in Tiles.Values) t.InvalidateVisual(); Stage.InvalidateVisual(); ApplyTitleBar();
        }
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        /// <summary>Titelleiste passend zur Ansicht. Ältere Windows-Versionen ohne diese Funktion lassen sie einfach hell.</summary>
        void ApplyTitleBar() { var h = new System.Windows.Interop.WindowInteropHelper(Window).Handle; if (h == IntPtr.Zero) return; int on = light ? 0 : 1; try { DwmSetWindowAttribute(h, 20, ref on, 4); } catch (Exception) { } }
        /// <summary>Ein R mit einem Blitz als Bein auf einem Comic-Stern. Selbst gezeichnet, ohne Logos oder Figuren aus dem Spiel.</summary>
        static void Logo(DrawingContext dc)
        {
            var star = new StreamGeometry(); using (var s = star.Open()) for (int i = 0; i < 24; i++) { double a = 0.13 + Math.PI * i / 12, r = i % 2 == 1 ? 12.6 : i % 4 == 0 ? 19.5 : 17.2; var p = new Point(15 + Math.Cos(a) * r, 15 + Math.Sin(a) * r); if (i == 0) s.BeginFigure(p, true, true); else s.LineTo(p, true, true); }
            var letter = Geometry.Parse("F0 M6.6,4.8 L16.4,4.8 C21.4,4.8 24,7.2 24,11 C24,13.7 22.6,15.7 20.2,16.7 L25,17 L15.8,27.6 L17.3,21 L12.2,21 L12.2,25 L6.6,25 Z M12.2,9.2 L12.2,13.6 L16,13.6 C17.7,13.6 18.5,12.7 18.5,11.4 C18.5,10 17.7,9.2 16,9.2 Z"); var ink = Painter.B("#15161A");
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, 30, 30), 7, 7)); dc.DrawRectangle(Painter.B("#E5322D"), null, new Rect(0, 0, 30, 30)); dc.DrawGeometry(Painter.B("#FFC91F"), null, star);
            dc.PushTransform(new TranslateTransform(-0.7, -0.9)); dc.DrawGeometry(ink, new Pen(ink, 2.8) { LineJoin = PenLineJoin.Round }, letter); dc.DrawGeometry(Brushes.White, null, letter); dc.Pop(); dc.Pop();
        }
        public static BitmapSource LogoImage(int px) { return Painter.Raster(px, px, BitmapScalingMode.HighQuality, dc => { dc.PushTransform(new ScaleTransform(px / 30.0, px / 30.0)); Logo(dc); dc.Pop(); }); }

        // ---------- Navigation ----------
        static readonly Dictionary<Category, string> icons = new Dictionary<Category, string> { { Category.Loading, "\uE8B9" }, { Category.Title, "\uE7F4" }, { Category.Card, "\uE8C7" }, { Category.Plate, "\uE77B" }, { Category.Icon, "\uE716" } };
        void BuildPages()
        {
            var nav = Get<StackPanel>("Nav"); Action<string> head = t => { var b = new TextBlock { Text = t, FontSize = 12, Margin = new Thickness(10, nav.Children.Count == 0 ? 2 : 15, 8, 5) }; b.SetResourceReference(TextBlock.ForegroundProperty, "DimInk"); nav.Children.Add(b); };
            Action<Page> add = p =>
            {
                var d = new DockPanel(); p.Count = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(p.Count, Dock.Right); d.Children.Add(p.Count); string icon;
                if (icons.TryGetValue(p.Category, out icon)) d.Children.Add(new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontWeight = FontWeights.Normal, FontSize = 14, Width = 26, VerticalAlignment = VerticalAlignment.Center });
                else { p.Dot = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Margin = new Thickness(4, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center }; d.Children.Add(p.Dot); }
                d.Children.Add(new TextBlock { Text = p.Title, VerticalAlignment = VerticalAlignment.Center });
                p.Button = new RadioButton { Content = d, GroupName = "nav", Style = (Style)Window.FindResource("Nav") }; System.Windows.Automation.AutomationProperties.SetName(p.Button, p.Title); p.Button.Click += (s, e) => Show(p); nav.Children.Add(p.Button); Pages.Add(p);
            };
            head(L.T("Bildschirm")); add(new Page { Title = L.T("Ladebilder"), Category = Category.Loading, Slots = Catalog.In(Category.Loading).ToArray(), Info = L.T("Erscheinen beim Laden und in der Galerie.") });
            add(new Page { Title = L.T("Titelbild"), Category = Category.Title, Slots = Catalog.In(Category.Title).ToArray(), Info = L.T("Hintergrund des Startbildschirms.") });
            head(L.T("Im Spiel")); add(new Page { Title = L.T("Level-up-Karte"), Category = Category.Card, Slots = Catalog.In(Category.Card).ToArray(), Info = L.T("Ein Bild für die Vorderseite reicht, das Inventar übernimmt es.") });
            add(new Page { Title = L.T("Charakter-Icons"), Category = Category.Icon, Slots = Catalog.In(Category.Icon).Where(s => s.Parent == null).ToArray(), Info = L.T("Die Bilder der Figuren in der Auswahl und in der Runde. Ein Bild pro Figur reicht.") });
            add(new Page { Title = L.T("Namensschilder"), Category = Category.Plate, Slots = Catalog.In(Category.Plate).ToArray(), Info = L.T("Der Balken hinter deinem Namen. Das Spiel schreibt deinen Namen darüber.") });
            head(L.T("Poster in der Stadt")); foreach (var s in Catalog.Surfaces) add(new Page { Title = s.Name, Category = Category.Poster, Surface = s, Slots = s.Slots.ToArray(), Info = L.T("Freie Plätze wiederholen die belegten Motive dieser Fläche.") });
        }
        public void Show(Page p)
        {
            StopFilm(); Doc.Commit(null); if (Page != p) search.Text = ""; Page = p; p.Button.IsChecked = true; Selection.Clear(); if (p.Slots.Length == 1) { Open(p.Slots[0]); return; }
            Slot = null; Stage.Slot = null; Stage.ShowGame = Stage.ShowOriginal = false; editor.Visibility = Visibility.Collapsed; wall.Visibility = Visibility.Visible; BuildWall(); UpdateHead(); BuildSide();
        }
        public void Open(Slot s)
        {
            StopFilm(); Doc.Commit(null); Stage.ShowOriginal = false; Slot = s; Page = Pages.First(p => p.Slots.Contains(s.Parent ?? s)); Page.Button.IsChecked = true; Selection.Clear(); Stage.Slot = s; var m = Doc.Get(s.Id); Stage.Selected = m == null || m.IsEmpty ? 0 : m.Layers[m.Layers.Count - 1].Id;
            wall.Visibility = Visibility.Collapsed; editor.Visibility = Visibility.Visible; UpdateHead(); BuildSide(); if (Stage.ShowGame) QueueGame(); UpdateNote(); Stage.Focus();
        }
        public void Back() { if (Slot != null && Slot.Parent != null) { Open(Slot.Parent); return; } if (Slot != null && Page.Slots.Length > 1) { string id = Slot.Id; Show(Page); Tile t; if (Tiles.TryGetValue(id, out t)) Window.Dispatcher.BeginInvoke(new Action(() => { t.BringIntoView(); t.Focus(); }), DispatcherPriority.Loaded); } }
        void Neighbor(int d) { if (Slot == null || Page.Slots.Length < 2) return; var here = Slot.Parent ?? Slot; var all = Shown.Contains(here) ? Shown : Page.Slots; int i = Array.IndexOf(all, here); Open(all[(i + d + all.Length) % all.Length]); }

        /// <summary>Im kleinen Fenster bleibt neben den Knöpfen nur Platz für den Pfeil und den Namen des Platzes.</summary>
        bool Narrow { get { return Window.ActualWidth > 0 && Window.ActualWidth < 1240; } }
        void UpdateHead()
        {
            var back = Get<Button>("Back"); back.Visibility = Slot != null && Page.Slots.Length > 1 ? Visibility.Visible : Visibility.Collapsed; back.Content = Narrow ? "←" : "←  " + (Slot != null && Slot.Parent != null ? Slot.Parent.Title : Page.Title); back.ToolTip = Page.Title; Get<TextBlock>("PageTitle").Text = Slot == null || Page.Slots.Length == 1 ? Page.Title : Slot.Category == Category.Loading || Slot.IsCard || Slot.Group != null ? Slot.Title.Replace(L.T("Ladebild "), "") : Slot.Short;
            var info = Get<TextBlock>("PageInfo"); var tools = Get<StackPanel>("HeadTools"); tools.Children.Clear();
            if (Slot == null) { info.Text = Doc.Count(Page.Slots) + L.T(" von ") + Page.Slots.Length + L.T(" belegt"); if (Grouped) tools.Children.Add(SearchBox()); return; }
            info.Text = Slot.IsCard ? "" : Slot.W + " × " + Slot.H;
            if (Doc.Has(Slot.Id))
            {
                var seg = Box(); var a = Segment(L.T("Entwurf"), "stage", !Stage.ShowGame && !Stage.ShowOriginal, () => SetGame(false)); var b = Segment(L.T("Spielansicht"), "stage", Stage.ShowGame, () => SetGame(true)); b.ToolTip = L.T("So kommt das Bild nach der Texturkompression an (G)"); seg.Item2.Children.Add(a); if (Doc.Get(Slot.Id).Moving == null) seg.Item2.Children.Add(b); if (Originals.Get(Slot) != null) { var o = Segment(L.T("Original"), "stage", Stage.ShowOriginal, () => SetOriginal(true)); o.ToolTip = L.T("Zeigt, was hier im Spiel normalerweise zu sehen ist (O)"); seg.Item2.Children.Add(o); } tools.Children.Add(seg.Item1);
                var png = new Button { Content = "PNG", Style = (Style)Window.FindResource("Quiet"), Margin = new Thickness(8, 0, 0, 0), ToolTip = L.T("Dieses Motiv als PNG speichern") }; png.Click += (s, e) => SavePng(); tools.Children.Add(png);
            }
            if (Page.Slots.Length > 1) { tools.Children.Add(Glyph("\uE76B", L.T("Vorheriger Platz (Bild auf)"), () => Neighbor(-1))); tools.Children.Add(Glyph("\uE76C", L.T("Nächster Platz (Bild ab)"), () => Neighbor(1))); }
        }
        void UpdateHeader()
        {
            Get<Button>("Undo").IsEnabled = Doc.UndoLabel != null; Get<Button>("Undo").ToolTip = L.T("Rückgängig") + (Doc.UndoLabel == null ? "" : ": " + Doc.UndoLabel) + L.T(" (Strg+Z)"); Get<Button>("Redo").IsEnabled = Doc.RedoLabel != null; Get<Button>("Redo").ToolTip = L.T("Wiederholen") + (Doc.RedoLabel == null ? "" : ": " + Doc.RedoLabel) + L.T(" (Strg+Y)");
            string n = Doc.Path == null ? L.T("Unbenanntes Projekt") : Path.GetFileNameWithoutExtension(Doc.Path); Get<TextBlock>("ProjectName").Text = n + (Doc.Dirty && Doc.Used.Any() ? L.T("  (nicht gespeichert)") : ""); Window.Title = n + " – RumbleStudio"; Get<Button>("Export").IsEnabled = Doc.Used.Any();
            Get<Button>("Export").ToolTip = Doc.Used.Any() ? L.T("Strg+E") : L.T("Erst ein Bild hinzufügen, dann kannst du exportieren");
            foreach (var p in Pages) { int c = Doc.Count(p.Slots); if (p.Dot != null) p.Dot.SetResourceReference(Shape.FillProperty, c > 0 ? "Accent" : "Lifted"); p.Count.Text = c == 0 ? "" : p.Slots.Length == 1 ? L.T("belegt") : c == p.Slots.Length ? L.T("alle") : c + "/" + p.Slots.Length; }
        }

        // ---------- Übersicht ----------
        void BuildWall()
        {
            Tiles.Clear(); wallStack.Children.Clear(); wall.ScrollToTop(); IEnumerable<IGrouping<string, Slot>> groups = Page.Category == Category.Loading ? Page.Slots.GroupBy(s => s.Id.Substring(0, 1)) : OnPlates ? Shown.GroupBy(s => s.Group) : OnIcons ? Shown.GroupBy(s => "") : Page.Slots.GroupBy(s => "");
            if (Grouped && !Shown.Any()) wallStack.Children.Add(Label(OnIcons ? L.T("Keine Figur gefunden. Versuch es mit einem anderen Namen.") : L.T("Kein Schild gefunden. Versuch es mit dem Namen der Figur, einer Farbe oder der Nummer."), "Dim", new Thickness(14, 4, 14, 0)));
            foreach (var g in groups)
            {
                if (OnPlates) wallStack.Children.Add(PlateHead(g.Key, g.ToArray())); else if (g.Key != "") { var t = new TextBlock { Text = L.T("Reihe ") + g.Key, Margin = new Thickness(14, wallStack.Children.Count == 0 ? 2 : 16, 0, 0), Style = (Style)Window.FindResource("Head") }; wallStack.Children.Add(t); }
                var panel = new WrapPanel(); wallStack.Children.Add(panel);
                foreach (var s in g)
                {
                    double w, h; if (s.Category == Category.Loading) { w = 164; h = Math.Round(w * s.H / s.W); } else if (OnPlates) { w = 213; h = 36; } else if (OnIcons) { w = 107; h = Math.Round(w * s.H / s.W); } else if (s.IsCard) { h = 330; w = s.Id == "hud" ? 235 : Math.Round(h * 256 / 360); if (s.Id == "hud") h = 235; }
                    else { double area = Page.Slots.Length <= 4 ? 62000 : 46000, r = (double)s.W / s.H; h = Math.Round(Math.Sqrt(area / r)); w = Math.Round(h * r); if (w > 380) { w = 380; h = Math.Round(w / r); } if (h > 330) { h = 330; w = Math.Round(h * r); } }
                    var t = new Tile(s, w, h) { VerticalAlignment = VerticalAlignment.Top }; if (s.IsCard) t.InheritNote = L.T("wie Vorderseite"); Tiles[s.Id] = t; WireTile(t); panel.Children.Add(t);
                }
            }
            RefreshTiles();
        }
        Slot Source(Slot s) { return Doc.Has(s.Id) ? s : s.Surface != null ? Composer.PosterSource(s.Surface, s.Position, Doc) : s.IsCard ? Composer.CardSource(s.Id, Doc) : null; }
        /// <summary>Holt fehlende Vorschaubilder im Hintergrund nach und zeichnet die Kacheln neu.</summary>
        void RefreshTiles()
        {
            foreach (var t in Tiles.Values)
            {
                t.Own = Doc.Has(t.Slot.Id); t.Selected = Selection.Contains(t.Slot.Id); var src = Source(t.Slot); if (src == null) { t.Thumb = null; t.InvalidateVisual(); continue; }
                string key = t.Slot.Id + "<" + src.Id; BitmapSource b; if (thumbs.TryGetValue(key, out b)) { t.Thumb = b; t.InvalidateVisual(); continue; }
                int v = Version(src.Id); var motif = Doc.Get(src.Id).Clone(); var slot = t.Slot; var tile = t; double w = t.Width - 28, h = t.Height - 50;
                RenderThread.Tile(() => Ui.Tile(slot, motif, w * 1.25, h * 1.25)).ContinueWith(r => Window.Dispatcher.BeginInvoke(new Action(() => { if (r.IsFaulted || v != Version(src.Id)) return; thumbs[key] = r.Result; var now = Source(slot); if (now == src) { tile.Thumb = r.Result; tile.InvalidateVisual(); } })));
            }
        }
        int Version(string id) { int v; return versions.TryGetValue(id, out v) ? v : 0; }
        void WireTile(Tile t)
        {
            Point down = new Point(); bool armed = false; string id = t.Slot.Id;
            t.MouseLeftButtonDown += (s, e) => { down = e.GetPosition(t); armed = true; t.Focus(); e.Handled = true; };
            t.MouseMove += (s, e) => { if (!armed || e.LeftButton != MouseButtonState.Pressed || !t.Own) return; if ((e.GetPosition(t) - down).Length < 6) return; armed = false; DragDrop.DoDragDrop(t, new DataObject("rumblestudio-platz", id), DragDropEffects.Move | DragDropEffects.Copy); };
            t.MouseLeftButtonUp += (s, e) => { if (!armed) return; armed = false; e.Handled = true; Click(t, Keyboard.Modifiers); };
            t.KeyDown += (s, e) => { if (e.Key == Key.Enter) { Click(t, ModifierKeys.None); e.Handled = true; } if (e.Key == Key.Space) { Click(t, ModifierKeys.Control); e.Handled = true; } };
            t.DragOver += (s, e) => { bool ok = CanDrop(e); e.Effects = !ok ? DragDropEffects.None : e.Data.GetDataPresent("rumblestudio-platz") && !e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) ? DragDropEffects.Move : DragDropEffects.Copy; if (ok != t.Target) { t.Target = ok; t.InvalidateVisual(); } e.Handled = true; };
            t.DragLeave += (s, e) => { t.Target = false; t.InvalidateVisual(); };
            t.Drop += (s, e) => { t.Target = false; t.InvalidateVisual(); e.Handled = true; if (e.Data.GetDataPresent("rumblestudio-platz")) Swap((string)e.Data.GetData("rumblestudio-platz"), id, e.KeyStates.HasFlag(DragDropKeyStates.ControlKey)); else DropOn(e.Data, t.Slot); };
            t.ContextMenuOpening += (s, e) => { if (!Selection.Contains(id)) { Selection.Clear(); Selection.Add(id); RefreshTiles(); BuildSide(); } t.ContextMenu = TileMenu(t); }; t.ContextMenu = new ContextMenu();
        }
        ContextMenu MoreMenu()
        {
            var m = new ContextMenu(); Action<string, Action> item = (n, a) => { var i = new MenuItem { Header = n }; i.Click += (s, e) => Guard(a); m.Items.Add(i); };
            item(L.T("Mod öffnen …"), () => { var ignore = OpenMods(null); }); item(light ? L.T("Dunkle Ansicht") : L.T("Helle Ansicht"), () => { light = !light; ApplyTheme(); SaveSettings(); }); item(L.T("App-Icon ändern …"), PickIcon); if (OwnIcon) item(L.T("Normales Icon zurückholen"), ResetIcon); item(L.T("Auf den Desktop legen"), PutOnDesktop); item(L.English ? "Auf Deutsch umstellen" : "Switch to English", SwitchLanguage); item(L.T("Hilfe (F1)"), HelpSheet); return m;
        }
        ContextMenu TileMenu(Tile t)
        {
            var m = new ContextMenu(); Action<string, bool, Action> item = (n, on, a) => { var i = new MenuItem { Header = n, IsEnabled = on }; i.Click += (s, e) => a(); m.Items.Add(i); };
            item(L.T("Bearbeiten"), true, () => Open(t.Slot)); item(L.T("Bild auswählen …"), true, () => PickImages(t.Slot)); item(L.T("Kopieren"), t.Own, CopyMotif); item(L.T("Einfügen"), clipMotif != null || Clipboard.ContainsImage() || Clipboard.ContainsFileDropList(), Paste); item(Selection.Count > 1 ? L.F("{0} Plätze leeren", Selection.Count) : L.T("Leeren"), Selection.Any(Doc.Has), ClearSelection); return m;
        }
        public void Click(Tile t, ModifierKeys k)
        {
            string id = t.Slot.Id;
            if (k.HasFlag(ModifierKeys.Shift) && Selection.Count > 0) { var all = Shown; int a = Array.FindIndex(all, s => s.Id == Selection.Last()), b = Array.IndexOf(all, t.Slot); for (int i = Math.Max(0, Math.Min(a, b)); i <= Math.Max(a, b); i++) Selection.Add(all[i].Id); }
            else if (k.HasFlag(ModifierKeys.Control)) { if (!Selection.Remove(id)) Selection.Add(id); }
            else if (Doc.Has(id)) { Open(t.Slot); return; } else { PickImages(t.Slot); return; }
            RefreshTiles(); BuildSide();
        }
        public void Swap(string from, string to, bool copy)
        {
            if (from == to || !Doc.Has(from)) return;
            Doc.Change(copy ? L.T("Kopieren") : L.T("Tauschen"), Icons.Both(new[] { from, to }), () => { string fa = Icons.FaceOf(from), fb = Icons.FaceOf(to); if (fa != null && fb != null) { var x = Doc.Has(fa) ? Doc.Get(fa).Clone() : null; var y = Doc.Has(fb) ? Doc.Get(fb).Clone() : null; Doc.Put(fb, copy && x != null ? x.Copy() : x); if (!copy) Doc.Put(fa, y); } var a = Doc.Get(from).Clone(); var b = Doc.Has(to) ? Doc.Get(to).Clone() : null; Doc.Put(to, copy ? a.Copy() : a); if (!copy) Doc.Put(from, b); });
        }

        // ---------- Bilder hereinholen ----------
        static bool CanDrop(DragEventArgs e) { return e.Data.GetDataPresent("rumblestudio-platz") || e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.Bitmap); }
        static readonly string[] kinds = { ".png", ".jpg", ".jpeg", ".jfif", ".bmp", ".gif", ".tif", ".tiff", ".webp" };
        static string[] Expand(IEnumerable<string> paths) { return paths.SelectMany(p => Directory.Exists(p) ? Directory.GetFiles(p).Where(f => kinds.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase) : new[] { p }.AsEnumerable()).ToArray(); }
        void DropOn(IDataObject d, Slot target)
        {
            if (d.GetDataPresent(DataFormats.FileDrop)) { var f = (string[])d.GetData(DataFormats.FileDrop); if (f.Length == 1 && IsProject(f[0])) { OpenProject(f[0]); return; } var paks = f.Where(IsMod).ToArray(); if (paks.Length > 0) { var ignore = OpenMods(paks); if (paks.Length < f.Length) f = f.Where(x => !IsMod(x)).ToArray(); else return; if (Expand(f).Length == 0) return; } AddFiles(Expand(f), target); }
            else if (d.GetDataPresent(DataFormats.Bitmap)) AddBitmap(d.GetData(DataFormats.Bitmap) as BitmapSource, target);
        }
        static bool IsMod(string p) { return Path.GetExtension(p).ToLowerInvariant() == ".pak"; }
        static bool IsProject(string p) { var e = Path.GetExtension(p).ToLowerInvariant(); return e == ".motiv" || e == ".rumble"; }
        void PickImages(Slot target, Slot[] spread = null)
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = L.T("Bilder auswählen"), Multiselect = true, Filter = Page.Category == Category.Title ? FilmPattern : L.T("Bilder|") + string.Join(";", kinds.Select(k => "*" + k)) }; if (d.ShowDialog(Window) == true) AddFiles(d.FileNames, target, spread);
        }
        void AddBitmap(BitmapSource b, Slot target)
        {
            if (b == null) return; var m = new MemoryStream(); var e = new PngBitmapEncoder(); var px = Pixels.FromBitmap(b); if (Enumerable.Range(0, px.Length / 4).All(i => px[i * 4 + 3] == 0)) for (int i = 3; i < px.Length; i += 4) px[i] = 255; e.Frames.Add(BitmapFrame.Create(Pixels.ToBitmap(px, b.PixelWidth, b.PixelHeight))); e.Save(m); var a = ImageAsset.FromBytes(L.T("Zwischenablage"), m.ToArray()); if (Filter.Blocks(a)) { BlockedSheet(Filter.Message); return; } Place(new[] { a }, target);
        }
        static Layer ImageLayer(ImageAsset a, Slot s) { var l = new Layer { Kind = LayerKind.Image, Image = a, Name = a.Name, Fit = Fit.Fill }; AutoCrop.Place(l, s.W, s.H); return l; }
        /// <summary>Liest Bilder parallel ein. Unlesbare werden gemeldet, der Rest kommt trotzdem an.</summary>
        public async Task AddFiles(string[] files, Slot target, Slot[] spread = null)
        {
            if (files.Length == 0 || busy) return; var film = Page.Category == Category.Title ? files.FirstOrDefault(Clip.Moves) : null; if (film != null) { await AddFilm(film); return; }
            if (files.Any(f => Clip.Maybe(f) && !kinds.Contains(Path.GetExtension(f).ToLowerInvariant()))) { files = files.Where(f => !Clip.Maybe(f) || kinds.Contains(Path.GetExtension(f).ToLowerInvariant())).ToArray(); ShowToast(L.T("Videos gehen nur beim Titelbild. Klick links auf „Titelbild“ und zieh es dort hinein.")); if (files.Length == 0) return; } busy = true; int blocked = 0; var problems = new List<string>(); if (!Filter.Ready) ShowToast(L.T("Bildfilter wird gestartet, das kann ein paar Sekunden dauern …"), false); else if (files.Length > 3) ShowToast(files.Length + L.T(" Bilder werden gelesen …"), false);
            try
            {
                var loaded = await Task.Run(() => files.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(f => { try { var a = ImageAsset.FromFile(f); Bitmaps.Image(a, 480, new Adjust()); if (Filter.Blocks(a)) { lock (problems) blocked++; return null; } return a; } catch (Exception e) { lock (problems) problems.Add(e is InvalidDataException ? e.Message : L.T("„") + Path.GetFileName(f) + L.T("“ lässt sich nicht lesen.")); return null; } }).Where(a => a != null).ToArray());
                busy = false; HideToast(); if (loaded.Length > 0) Place(loaded, target, spread); if (blocked > 0) BlockedSheet((blocked == 1 ? L.T("1 Bild") : blocked + L.T(" Bilder")) + L.T(" nicht übernommen: ") + Filter.Message + (problems.Count > 0 ? L.T(" Außerdem unlesbar: ") + problems.Count + "." : "")); else if (problems.Count > 0) ShowToast(problems.Count == 1 ? problems[0] : problems.Count + L.T(" Dateien ließen sich nicht lesen. Erste: ") + problems[0]);
            }
            finally { busy = false; }
        }
        public void Place(ImageAsset[] images, Slot target, Slot[] spread = null)
        {
            if (spread != null) { Spread(images, spread); return; }
            if (Slot != null && images.Length == 1) { AddLayer(ImageLayer(images[0], Slot), images[0]); return; }
            if (OnPlates && target == null && Selection.Count == 0) { var free = Shown.Where(s => !Doc.Has(s.Id)).ToArray(); Spread(images, free.Length > 0 ? free : Shown); return; }
            var slots = target == null ? Shown : Page.Slots; int start = target == null ? -1 : Array.IndexOf(slots, target); Slot[] goal;
            if (target != null) goal = slots.Skip(start).Take(images.Length).ToArray(); else if (Selection.Count > 0) goal = slots.Where(s => Selection.Contains(s.Id)).Take(images.Length).ToArray(); else goal = slots.Where(s => !Doc.Has(s.Id)).Take(images.Length).ToArray();
            if (goal.Length == 0) { ShowToast(L.T("Hier ist kein Platz mehr frei. Zieh ein Bild direkt auf eine Kachel, um sie zu ersetzen.")); return; }
            Doc.Change(goal.Length == 1 ? L.T("Bild einsetzen") : L.F("{0} Bilder einsetzen", goal.Length), Icons.Both(goal.Select(s => s.Id)), () => { for (int i = 0; i < goal.Length; i++) { var m = new Motif(); m.Layers.Add(ImageLayer(images[i], goal[i])); Doc.Put(goal[i].Id, m); Icons.Fresh(Doc, goal[i].Id); } });
            if (goal.Length < images.Length) ShowToast(images.Length - goal.Length + L.T(" Bilder passten nicht mehr auf die freien Plätze.")); else if (goal.Length == 1 && images.Length == 1) Open(goal[0]);
        }
        void AddLayer(Layer l, ImageAsset img)
        {
            bool first = !Doc.Has(Slot.Id); if (!first && l.Kind == LayerKind.Image) { l.Fit = Fit.Contain; l.Scale = 0.55; l.X = l.Y = 0; }
            Doc.Change(l.Kind == LayerKind.Text ? L.T("Text hinzufügen") : first ? L.T("Bild einsetzen") : L.T("Bild als Ebene"), new[] { Slot.Id }, () => { Doc.Ensure(Slot.Id).Layers.Add(l); Stage.Selected = l.Id; }); UpdateHead(); BuildSide(); Stage.InvalidateVisual();
        }
        public void AddText() { if (Slot == null) return; AddLayer(new Layer { Kind = LayerKind.Text, Name = "Text", Text = L.T("Dein Text"), Y = Slot.Category == Category.Plate ? 0 : 0.3, Scale = Slot.Category == Category.Plate ? 3 : 1, Shadow = 40 }, null); if (textBox != null) { textBox.Focus(); textBox.SelectAll(); } }
        /// <summary>Verteilt die vorhandenen Motive gemischt auf alle freien Plätze der Seite, ohne direkte Wiederholung.</summary>
        public void FillRest()
        {
            var have = Page.Slots.Where(s => Doc.Has(s.Id)).ToArray(); var free = Page.Slots.Where(s => !Doc.Has(s.Id)).ToArray(); if (have.Length == 0 || free.Length == 0) return; var rnd = new Random(); var deck = new List<Slot>(); Slot last = null;
            Doc.Change(L.T("Rest auffüllen"), free.Select(s => s.Id), () => { foreach (var f in free) { if (deck.Count == 0) { deck = have.OrderBy(x => rnd.Next()).ToList(); if (deck.Count > 1 && deck[0] == last) { deck.RemoveAt(0); deck.Add(last); } } last = deck[0]; deck.RemoveAt(0); Doc.Put(f.Id, Doc.Get(last.Id).Copy()); } }); ShowToast(free.Length + L.T(" Plätze aufgefüllt."), true, true);
        }

        public static Surface[] EmptySurfaces(Document doc) { return Catalog.Surfaces.Where(s => !s.Slots.Any(x => doc.Has(x.Id))).ToArray(); }
        /// <summary>Belegt jeden Platz der noch leeren Posterflächen reihum mit den vorhandenen Postern und passt den Ausschnitt an.</summary>
        public void FillSurfaces()
        {
            var have = Catalog.In(Category.Poster).Where(s => Doc.Has(s.Id)).ToArray(); var empty = EmptySurfaces(Doc); var goal = empty.SelectMany(s => s.Slots).ToArray(); if (have.Length == 0 || goal.Length == 0) return; int n = 0;
            Doc.Change(L.T("Posterflächen füllen"), goal.Select(s => s.Id), () => { foreach (var g in goal) { var m = Doc.Get(have[n++ % have.Length].Id).Copy(); foreach (var l in m.Layers.Where(l => l == m.Base && l.Fit == Fit.Fill)) { l.Scale = 1; AutoCrop.Place(l, g.W, g.H); } Doc.Put(g.Id, m); } }); ShowToast(empty.Length + L.T(" leere Flächen gefüllt."), true, true);
        }

        // ---------- Zwischenablage ----------
        void CopyMotif()
        {
            if (Slot != null && Stage.Current != null) { clipLayer = Stage.Current.Clone(); clipMotif = null; ShowToast(L.T("Ebene kopiert")); } else { var id = Slot != null ? Slot.Id : Selection.FirstOrDefault(Doc.Has); if (id == null) return; clipMotif = Doc.Get(id).Clone(); clipLayer = null; ShowToast(L.T("Motiv kopiert")); }
            clipStamp = "rumblestudio:" + Guid.NewGuid(); try { Clipboard.SetText(clipStamp); } catch (Exception) { }
        }
        void Paste()
        {
            try
            {
                bool ours = Clipboard.ContainsText() && Clipboard.GetText() == clipStamp; var goal = Slot ?? Page.Slots.FirstOrDefault(s => Selection.Contains(s.Id));
                if (ours && clipLayer != null && Slot != null) { var l = clipLayer.Copy(); if (l.Film != null) { l.Image = l.Image; l.Film = null; } l.X += 0.03; l.Y += 0.03; Doc.Change(L.T("Ebene einfügen"), new[] { Slot.Id }, () => { Doc.Ensure(Slot.Id).Layers.Add(l); Stage.Selected = l.Id; }); UpdateHead(); BuildSide(); return; }
                if (ours && clipMotif != null) { var ids = Slot != null ? new[] { Slot.Id } : Selection.ToArray(); if (ids.Length > 0) Doc.Change(L.T("Motiv einfügen"), Icons.Both(ids), () => { foreach (var i in ids) Icons.Fresh(Doc, i); foreach (var i in ids) Doc.Put(i, i == "title" ? clipMotif.Copy() : clipMotif.Copy().Frozen()); }); if (Slot != null) Open(Slot); return; }
                if (Clipboard.ContainsFileDropList()) AddFiles(Expand(Clipboard.GetFileDropList().Cast<string>()), goal); else if (Clipboard.ContainsImage()) AddBitmap(Clipboard.GetImage(), goal); else ShowToast(L.T("In der Zwischenablage liegt kein Bild."));
            }
            catch (System.Runtime.InteropServices.COMException) { ShowToast(L.T("Die Zwischenablage ist gerade belegt. Bitte noch einmal versuchen.")); }
        }
        public void ClearSelection() { var ids = Selection.Where(Doc.Has).ToArray(); if (ids.Length == 0) return; Doc.Change(ids.Length == 1 ? L.T("Leeren") : L.F("{0} Plätze leeren", ids.Length), Icons.Both(ids), () => { foreach (var i in ids) { Doc.Put(i, null); Icons.Fresh(Doc, i); } }); Selection.Clear(); RefreshTiles(); BuildSide(); ShowToast(ids.Length == 1 ? L.T("1 Platz geleert.") : L.F("{0} Plätze geleert.", ids.Length), true, true); }

        // ---------- Spielansicht ----------
        public void SetOriginal(bool on) { if (Slot == null || !Doc.Has(Slot.Id) || Originals.Get(Slot) == null) return; Stage.ShowGame = false; Stage.ShowOriginal = on; UpdateHead(); UpdateNote(); Stage.InvalidateVisual(); }
        public void SetGame(bool on) { if (Slot == null || !Doc.Has(Slot.Id) || on && Doc.Get(Slot.Id).Moving != null) return; StopFilm(); Stage.ShowOriginal = false; Stage.ShowGame = on; Stage.Game = null; if (on) QueueGame(); UpdateHead(); UpdateNote(); Stage.InvalidateVisual(); }
        void QueueGame() { gameTimer.Stop(); gameTimer.Start(); }
        async Task RenderGame()
        {
            gameTimer.Stop(); if (Slot == null || !Stage.ShowGame || !Doc.Has(Slot.Id)) return; var slot = Slot; int rev = Doc.Revision; var snap = Doc.Snapshot();
            try { var g = await RenderThread.Heavy(() => Composer.Game(slot, snap)); if (Slot != slot || !Stage.ShowGame) return; Stage.Game = g.Image; stageNote.Text = g.Format == "B8G8R8A8" ? L.T("Unkomprimierte Textur, ") + g.W + " × " + g.H + L.T(". Hier geht nichts verloren.") : L.T("Textur ") + g.W + " × " + g.H + " in " + g.Format + L.T(". Übereinstimmung mit dem Entwurf: ") + g.Psnr.ToString("0.0") + " dB (" + (g.Psnr >= 36 ? L.T("sehr gut") : g.Psnr >= 31 ? L.T("gut") : L.T("sichtbare Kompression")) + ")."; Stage.InvalidateVisual(); if (rev != Doc.Revision) QueueGame(); }
            catch (Exception e) { ShowToast(L.T("Spielansicht nicht möglich: ") + e.Message); }
        }
        void UpdateNote() { FilmStatus(); stageNote.Text = Slot == null || !Doc.Has(Slot.Id) ? "" : Stage.ShowOriginal ? L.T("Das ist das Original aus dem Spiel, als kleine Vorschau.") : Stage.ShowGame ? L.T("Wird berechnet …") : L.T("Ziehen verschiebt, Mausrad ändert die Größe, Pfeiltasten rücken fein."); }

        // ---------- Verdrahtung ----------
        void Wire()
        {
            Action<string, Action> on = (n, a) => Get<Button>(n).Click += (s, e) => Guard(a); on("ToastUndo", () => { HideToast(); Doc.Undo(); }); on("Undo", Doc.Undo); on("Redo", Doc.Redo); on("Back", Back); on("New", NewProject); on("Open", () => OpenProject(null)); on("OpenMod", () => { var ignore = OpenMods(null); }); on("Save", () => SaveProject(false)); on("Export", ExportSheet); on("More", () => { var m = MoreMenu(); m.PlacementTarget = Get<Button>("More"); m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; m.IsOpen = true; });
            Window.SourceInitialized += (s, e) => ApplyTitleBar();
            gameTimer.Tick += (s, e) => { var ignore = RenderGame(); }; toastTimer.Tick += (s, e) => HideToast(); saveTimer.Tick += (s, e) => AutoSave(); saveTimer.Start();
            // Der Knopf in der Meldung gilt nur für genau diesen Schritt. Kommt ein neuer dazu, verschwindet er.
            Window.SizeChanged += (s, e) => { if (Slot != null && (e.PreviousSize.Width < 1240) != (e.NewSize.Width < 1240)) UpdateHead(); };
            Doc.HistoryChanged += () => { UpdateHeader(); if (Get<Button>("ToastUndo").Visibility == Visibility.Visible) HideToast(); }; Doc.Changed += ids =>
            {
                foreach (var id in ids) { versions[id] = Version(id) + 1; foreach (var k in thumbs.Keys.Where(k => k.EndsWith("<" + id)).ToArray()) thumbs.Remove(k); }
                if (!Doc.Pending) { UpdateHeader(); if (Slot == null) { RefreshTiles(); UpdateHead(); BuildSide(); } }
                if (Slot != null && ids.Contains(Slot.Id)) { var m = Doc.Get(Slot.Id); if (!Doc.Pending && (m == null || m.Find(Stage.Selected) == null)) { Stage.Selected = m == null || m.IsEmpty ? 0 : m.Layers.Last().Id; if (m == null || m.IsEmpty) Stage.ShowGame = Stage.ShowOriginal = false; UpdateHead(); UpdateNote(); } RefreshSide(); Stage.InvalidateVisual(); if (Stage.ShowGame) QueueGame(); }
            };
            Stage.SelectionChanged += BuildSide; Stage.AskImage += () => PickImages(Slot); Stage.Edit += l => { if (l.Kind == LayerKind.Text && textBox != null) { textBox.Focus(); textBox.SelectAll(); } };
            Window.PreviewKeyDown += Keys; Window.DragOver += (s, e) => { if (e.Handled) return; bool ok = CanDrop(e) && !e.Data.GetDataPresent("rumblestudio-platz") && Get<Grid>("SheetHost").Visibility != Visibility.Visible; e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None; if (Slot != null && ok != Stage.Dropping) { Stage.Dropping = ok; Stage.InvalidateVisual(); } e.Handled = true; };
            Window.DragLeave += (s, e) => { if (Stage.Dropping) { Stage.Dropping = false; Stage.InvalidateVisual(); } }; Window.Drop += (s, e) => { Stage.Dropping = false; Stage.InvalidateVisual(); if (e.Data.GetDataPresent("rumblestudio-platz") || Get<Grid>("SheetHost").Visibility == Visibility.Visible) return; Guard(() => DropOn(e.Data, Slot)); };
            wall.MouseLeftButtonDown += (s, e) => { if (Selection.Count > 0) { Selection.Clear(); RefreshTiles(); BuildSide(); } };
            Window.Closed += (s, e) => SaveSettings(); Window.Closing += (s, e) => { if (exporting) { e.Cancel = true; return; } if (closing || !Doc.Dirty || !Doc.Used.Any()) { DropBackup(); return; } e.Cancel = true; AskSave(() => { closing = true; DropBackup(); Window.Close(); }); };
        }
        void Guard(Action a) { try { a(); } catch (InvalidDataException e) { ShowToast(e.Message); } catch (IOException e) { ShowToast(e.Message); } catch (UnauthorizedAccessException e) { ShowToast(L.T("Kein Zugriff: ") + e.Message); } }
        void Keys(object sender, KeyEventArgs e)
        {
            bool sheet = Get<Grid>("SheetHost").Visibility == Visibility.Visible; if (sheet) { if (e.Key == Key.Escape && sheetEscape != null) { sheetEscape(); e.Handled = true; } return; }
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), typing = Keyboard.FocusedElement is TextBox; Action a = null; var k = e.Key;
            if (ctrl) { if (k == Key.S) a = () => SaveProject(shift); else if (k == Key.O) a = () => OpenProject(null); else if (k == Key.N) a = NewProject; else if (k == Key.E && Doc.Used.Any()) a = ExportSheet; else if (!typing && k == Key.Z) a = shift ? (Action)Doc.Redo : Doc.Undo; else if (!typing && k == Key.Y) a = Doc.Redo; else if (!typing && k == Key.C) a = CopyMotif; else if (!typing && k == Key.V) a = Paste; else if (k == Key.I) a = () => PickImages(Slot); else if (!typing && k == Key.D && Slot != null) a = DuplicateLayer; else if (!typing && k == Key.A && Slot == null) a = () => { foreach (var s in Shown) Selection.Add(s.Id); RefreshTiles(); BuildSide(); }; else if (k == Key.F) a = FindPlate; }
            else if (k == Key.F1) a = HelpSheet;
            else if (k == Key.Escape) { if (search.IsKeyboardFocused) a = () => { if (search.Text != "") search.Text = ""; else Keyboard.ClearFocus(); }; else if (typing) a = () => Stage.Focus(); else if (Slot != null) a = Back; else a = () => { Selection.Clear(); RefreshTiles(); BuildSide(); }; }
            else if (!typing)
            {
                if (k == Key.Delete) { if (Slot != null) a = RemoveLayer; else a = ClearSelection; } else if (Slot != null && k == Key.PageUp) a = () => Neighbor(-1); else if (Slot != null && k == Key.PageDown) a = () => Neighbor(1); else if (Slot != null && k == Key.G) a = () => SetGame(!Stage.ShowGame); else if (Slot != null && k == Key.O) a = () => SetOriginal(!Stage.ShowOriginal); else if (Slot != null && k == Key.T) a = AddText; else if (Slot != null && Slot.Id == "title" && k == Key.Space && CurrentFilm != null && !(Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase)) a = TogglePlay;
                else if (Slot != null && Stage.IsKeyboardFocused && Stage.Current != null && !Stage.ShowGame && !Stage.ShowOriginal && (k == Key.Left || k == Key.Right || k == Key.Up || k == Key.Down)) { double d = shift ? 10 : 1; a = () => Doc.Change(L.T("Verschieben"), new[] { Slot.Id }, () => { var l = Stage.Current; if (k == Key.Left) l.X -= d / Slot.W; if (k == Key.Right) l.X += d / Slot.W; if (k == Key.Up) l.Y -= d / Slot.H; if (k == Key.Down) l.Y += d / Slot.H; }); }
            }
            if (a != null) { e.Handled = true; Guard(a); }
        }
        /// <summary>Kurze Meldung unten. Mit undo bekommt sie einen Knopf, der den letzten Schritt zurücknimmt.</summary>
        public void ShowToast(string t, bool hide = true, bool undo = false) { Get<TextBlock>("ToastText").Text = t; Get<Button>("ToastUndo").Visibility = undo ? Visibility.Visible : Visibility.Collapsed; var box = Get<Border>("Toast"); if (box.Visibility != Visibility.Visible) FadeIn(box); box.Visibility = Visibility.Visible; toastTimer.Stop(); if (hide) { toastTimer.Interval = TimeSpan.FromSeconds(Math.Max(undo ? 7 : 3, t.Length / 14.0)); toastTimer.Start(); } }
        static void FadeIn(UIElement e) { if (SystemParameters.ClientAreaAnimation) e.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop }); }
        void HideToast() { toastTimer.Stop(); Get<Border>("Toast").Visibility = Visibility.Collapsed; }
    }
}
