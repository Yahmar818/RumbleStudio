using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace RumbleStudio
{
    /// <summary>Rechte Spalte: Seitenaktionen in der Übersicht, Ebenen und Werte im Editor.</summary>
    sealed partial class MainWindow
    {
        readonly List<Action> refresh = new List<Action>(); bool quiet; string sideKey; TextBox textBox; static List<string> fonts;

        // ---------- Bausteine ----------
        static TextBlock Label(string t, string style, Thickness m) { var b = new TextBlock { Text = t, Margin = m }; b.SetResourceReference(FrameworkElement.StyleProperty, style); return b; }
        Button Btn(string t, Action a, string style = null, string tip = null) { var b = new Button { Content = t, ToolTip = tip }; if (style != null) b.Style = (Style)Window.FindResource(style); b.Click += (s, e) => Guard(a); return b; }
        Button Glyph(string g, string tip, Action a) { var b = Btn(g, a, "Glyph", tip); System.Windows.Automation.AutomationProperties.SetName(b, tip); return b; }
        Tuple<Border, StackPanel> Box() { var p = new StackPanel { Orientation = Orientation.Horizontal }; var b = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(2), Child = p }; b.SetResourceReference(Border.BackgroundProperty, "Raised"); return Tuple.Create(b, p); }
        RadioButton Segment(string t, string group, bool on, Action a) { var r = new RadioButton { Content = t, GroupName = group, IsChecked = on, Style = (Style)Window.FindResource("Seg") }; r.Click += (s, e) => Guard(a); return r; }
        Border Segments(string group, string[] names, Func<int> get, Action<int> set)
        {
            var g = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 }; var b = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(2), Child = g, Margin = new Thickness(0, 0, 4, 0) }; b.SetResourceReference(Border.BackgroundProperty, "Raised"); var all = names.Select((n, i) => { var r = Segment(n, group, get() == i, () => set(i)); r.Padding = new Thickness(4, 0, 4, 0); g.Children.Add(r); return r; }).ToArray(); refresh.Add(() => { int v = get(); for (int i = 0; i < all.Length; i++) all[i].IsChecked = v == i; }); return b;
        }
        static UIElement Row(params UIElement[] c) { var g = new Grid(); for (int i = 0; i < c.Length; i++) { g.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(c[i], i); ((FrameworkElement)c[i]).Margin = new Thickness(i == 0 ? 0 : 3, 0, i == c.Length - 1 ? 0 : 3, 0); g.Children.Add(c[i]); } return g; }
        void Rule(Panel p) { var r = new Rectangle { Height = 1, Margin = new Thickness(0, 18, 4, 16) }; r.SetResourceReference(Shape.FillProperty, "Line"); p.Children.Add(r); }

        /// <summary>Regler für einen Wert der gewählten Ebene. Eine Zugbewegung ergibt genau einen Schritt im Verlauf.</summary>
        Slider AddSlider(Panel p, string name, double min, double max, double def, Func<Layer, double> get, Action<Layer, double> set, Func<double, string> show, Func<double, double> toSlider = null, Func<double, double> fromSlider = null)
        {
            Func<double, double> id = v => v; toSlider = toSlider ?? id; fromSlider = fromSlider ?? id; var head = new DockPanel { Margin = new Thickness(0, 7, 4, 0), Background = Brushes.Transparent, ToolTip = L.T("Doppelklick setzt zurück") }; var val = new TextBlock { FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Right }; val.SetResourceReference(TextBlock.ForegroundProperty, "DimInk"); DockPanel.SetDock(val, Dock.Right); head.Children.Add(val); head.Children.Add(new TextBlock { Text = name, FontSize = 12.5 });
            var s = new Slider { Minimum = toSlider(min), Maximum = toSlider(max), Margin = new Thickness(-8, 0, -4, 0) }; s.SmallChange = (s.Maximum - s.Minimum) / 100; s.LargeChange = s.SmallChange * 10; if (min < 0 && max == -min) s.Tag = "mid"; System.Windows.Automation.AutomationProperties.SetName(s, name); p.Children.Add(head); p.Children.Add(s);
            Action pull = () => { var l = Stage.Current; if (l == null) return; double v = get(l); quiet = true; s.Value = toSlider(v); quiet = false; val.Text = show(v); }; pull(); refresh.Add(pull); bool hold = false;
            Action<double> put = v => { var l = Stage.Current; if (l != null) set(l, v); };
            s.PreviewMouseLeftButtonDown += (o, e) => { hold = true; Doc.Begin(Slot.Id); }; Action end = () => { if (!hold) return; hold = false; Doc.Commit(name); }; s.PreviewMouseLeftButtonUp += (o, e) => Window.Dispatcher.BeginInvoke(end); s.LostMouseCapture += (o, e) => { if (Mouse.LeftButton == MouseButtonState.Released) end(); };
            s.ValueChanged += (o, e) => { if (quiet) return; double v = fromSlider(s.Value); if (s.Tag != null && hold && Math.Abs(v) < (max - min) * 0.012) v = 0; if (hold) { put(v); Doc.Touch(); } else Doc.Change(name, new[] { Slot.Id }, () => put(v)); };
            head.MouseLeftButtonDown += (o, e) => { if (e.ClickCount == 2) Doc.Change(name, new[] { Slot.Id }, () => put(def)); }; return s;
        }
        void LayerChange(string label, Action<Layer> a) { if (Slot == null || Stage.Current == null) return; Doc.Change(label, new[] { Slot.Id }, () => a(Stage.Current)); }

        // ---------- Aufbau ----------
        string Signature()
        {
            if (Slot == null) return "wand" + Page.Title + Selection.Count + "/" + Doc.Count(Page.Slots); var m = Doc.Get(Slot.Id); if (m == null || m.IsEmpty) return "leer" + Slot.Id; var b = m.Base; string face = Icons.FaceOf(Slot.Id); return Slot.Id + (face != null && Doc.Has(face) ? "+" : "") + "|" + Stage.Selected + "|" + m.Backdrop + "|" + (b == null ? "" : b.Film != null ? b.Film.Clip.Id : b.Image.Id) + "|" + string.Join(",", m.Layers.Select(l => l.Id + (l.Visible ? "s" : "h") + l.Name));
        }
        void RefreshSide() { if (Signature() != sideKey) { if (!Doc.Pending) BuildSide(); return; } foreach (var a in refresh) a(); }
        void BuildSide()
        {
            var p = Get<StackPanel>("Side"); p.Children.Clear(); refresh.Clear(); bar = null; status = null; textBox = null; sideKey = Signature(); if (Slot == null) WallSide(p); else if (!Doc.Has(Slot.Id)) EmptySide(p); else EditSide(p);
        }
        void WallSide(Panel p)
        {
            if (OnPlates) { PlateSide(p); FillSide(p); SelectionSide(p); return; } if (OnIcons) { IconSide(p); SelectionSide(p); return; }
            p.Children.Add(Label(Page.Info, "Dim", new Thickness(0, 0, 0, 14))); var add = Btn(L.T("Bilder hinzufügen"), () => PickImages(null), "Primary", L.T("Strg+I")); add.MinHeight = 36; add.Margin = new Thickness(0, 0, 4, 0); p.Children.Add(add);
            p.Children.Add(Label(L.T("Du kannst auch mehrere Dateien oder einen ganzen Ordner auf die Wand ziehen. Kacheln lassen sich untereinander tauschen."), "Dim", new Thickness(0, 10, 0, 0)));
            int have = Doc.Count(Page.Slots); if (Page.Category == Category.Loading) FillSide(p);
            if (Page.Surface != null && have > 0)
            {
                Rule(p); p.Children.Add(Label(L.T("Fertige Textur"), "Head", new Thickness(0, 0, 0, 6))); p.Children.Add(Label(L.T("So liegen die Poster in der Spieldatei. Gedrehte Plätze stimmen im Spiel wieder."), "Dim", new Thickness(0, 0, 0, 10))); var img = new Image { MaxHeight = 262, Margin = new Thickness(0, 0, 4, 0), HorizontalAlignment = HorizontalAlignment.Left }; p.Children.Add(img); var snap = Doc.Snapshot(); var tex = Page.Surface.Main; string key = sideKey;
                RenderThread.Heavy(() => { var px = Pixels.Resize(Composer.Compose(tex, snap), tex.Width, tex.Height, 400, 400); return Pixels.ToBitmap(px, 400, 400); }).ContinueWith(t => Window.Dispatcher.BeginInvoke(new Action(() => { if (!t.IsFaulted && key == sideKey) img.Source = t.Result; })));
            }
            var bare = EmptySurfaces(Doc); if (Page.Surface != null && bare.Length > 0 && bare.Length < Catalog.Surfaces.Count) { Rule(p); p.Children.Add(Label(L.T("Leere Flächen"), "Head", new Thickness(0, 0, 0, 6))); p.Children.Add(Label(L.T("Im Spiel bleibt das Original: ") + string.Join(", ", bare.Select(s => s.Name)) + ".", "Dim", new Thickness(0, 0, 0, 10))); var all = Btn(L.T("Mit meinen Postern füllen"), FillSurfaces); all.Margin = new Thickness(0, 0, 4, 0); p.Children.Add(all); }
            SelectionSide(p);
        }
        void FillSide(Panel p)
        {
            int have = Doc.Count(Page.Slots), free = Page.Slots.Length - have; if (have == 0 || free == 0) return; Rule(p);
            p.Children.Add(Label(L.T("Freie Plätze"), "Head", new Thickness(0, 0, 0, 6))); p.Children.Add(Label(L.T("Noch ") + free + (free == 1 ? L.T(" Platz zeigt") : L.T(" Plätze zeigen")) + L.T(" das Original. ") + (have == 1 ? L.T("Du kannst sie alle mit deinem Motiv füllen.") : L.T("Du kannst sie mit deinen ") + have + L.T(" Motiven gemischt auffüllen.")), "Dim", new Thickness(0, 0, 0, 10))); var fill = Btn(L.T("Rest auffüllen"), FillRest); fill.Margin = new Thickness(0, 0, 4, 0); p.Children.Add(fill);
        }
        void SelectionSide(Panel p)
        {
            if (Selection.Count > 0) { Rule(p); int own = Selection.Count(Doc.Has); p.Children.Add(Label(Selection.Count == 1 ? L.T("1 Platz ausgewählt") : Selection.Count + L.T(" Plätze ausgewählt"), "Head", new Thickness(0, 0, 0, 10))); var copy = Btn(L.T("Kopieren"), CopyMotif); copy.IsEnabled = own > 0; var clear = Btn(L.T("Leeren"), ClearSelection, null, L.T("Entf")); clear.IsEnabled = own > 0; var acts = Row(copy, Btn(L.T("Einfügen"), Paste), clear); ((FrameworkElement)acts).Margin = new Thickness(0, 0, 4, 0); p.Children.Add(acts); }
        }
        void EmptySide(Panel p)
        {
            p.Children.Add(Label(Slot.Note, "Dim", new Thickness(0, 0, 0, 14))); var add = Btn(Slot.Id == "title" ? L.T("Bild oder Video auswählen") : L.T("Bild auswählen"), () => PickImages(Slot), "Primary", L.T("Strg+I")); add.MinHeight = 36; add.Margin = new Thickness(0, 0, 4, 0); p.Children.Add(add); p.Children.Add(Label(L.T("PNG, JPG, BMP, GIF, TIFF oder WebP. Strg+V fügt ein kopiertes Bild ein."), "Dim", new Thickness(0, 10, 0, 0))); if (Slot.Id == "title") p.Children.Add(Label(L.T("Videos gehen als MP4, WebM oder bewegtes GIF, bis 60 Sekunden und auf Wunsch mit Ton."), "Dim", new Thickness(0, 10, 0, 0)));
            if (Slot.IsCard && Slot.Id != "box" && Doc.Has("box")) { Rule(p); p.Children.Add(Btn(L.T("Motiv der Vorderseite übernehmen"), () => { Doc.Change(L.T("Übernehmen"), new[] { Slot.Id }, () => Doc.Put(Slot.Id, Doc.Get("box").Copy())); Open(Slot); })); p.Children.Add(Label(L.T("Danach kannst du den Ausschnitt hier unabhängig anpassen."), "Dim", new Thickness(0, 8, 0, 0))); }
        }

        void EditSide(Panel p)
        {
            var m = Doc.Get(Slot.Id); var head = new DockPanel { Margin = new Thickness(0, -4, 0, 6) }; var tools = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(tools, Dock.Right); tools.Children.Add(Btn(L.T("+ Bild"), () => PickImages(Slot), "Quiet", L.T("Bild als Ebene (Strg+I)"))); tools.Children.Add(Btn("+ Text", AddText, "Quiet", L.T("Textebene (T)"))); head.Children.Add(tools); var ht = Label(L.T("Ebenen"), "Head", new Thickness(0)); ht.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ht); p.Children.Add(head);
            foreach (var l in Enumerable.Reverse(m.Layers)) p.Children.Add(LayerRow(l));
            var cur = Stage.Current; if (cur != null) { var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-4, 4, 0, 0) }; bar.Children.Add(Glyph("\uE74A", L.T("Nach vorn"), () => MoveLayer(1))); bar.Children.Add(Glyph("\uE74B", L.T("Nach hinten"), () => MoveLayer(-1))); bar.Children.Add(Glyph("\uE8C8", L.T("Verdoppeln (Strg+D)"), DuplicateLayer)); bar.Children.Add(Glyph("\uE74D", L.T("Entfernen (Entf)"), RemoveLayer)); p.Children.Add(bar); }
            if (OnIcons) IconParts(p);
            if (cur != null) { Rule(p); if (cur.Kind == LayerKind.Image) ImageSide(p, cur); else TextSide(p, cur); }
            Rule(p); p.Children.Add(Label(L.T("Hintergrund"), "Head", new Thickness(0, 0, 0, 8))); var seg = Segments("grund", new[] { Slot.Clear ? L.T("Durchsichtig") : L.T("Weichgezeichnet"), L.T("Farbe") }, () => { var q = Doc.Get(Slot.Id); return q != null && q.Backdrop == Backdrop.Color ? 1 : 0; }, i => Doc.Change(L.T("Hintergrund"), new[] { Slot.Id }, () => Doc.Get(Slot.Id).Backdrop = i == 1 ? Backdrop.Color : Backdrop.Blur)); p.Children.Add(seg);
            if (m.Backdrop == Backdrop.Color) p.Children.Add(Colors(() => Doc.Get(Slot.Id).Color, c => Doc.Change(L.T("Hintergrund"), new[] { Slot.Id }, () => Doc.Get(Slot.Id).Color = c))); else p.Children.Add(Label(Slot.Clear ? L.T("Wo dein Bild durchsichtig ist oder nicht hinreicht, bleibt auch das Icon durchsichtig.") : L.T("Sichtbar, wo das Bild die Fläche nicht füllt."), "Dim", new Thickness(0, 8, 0, 0)));
            if (OnPlates) PlateCopy(p);
        }
        UIElement LayerRow(Layer l)
        {
            var d = new DockPanel { Height = 34 }; var eye = Glyph(l.Visible ? "\uE7B3" : "\uED1A", l.Visible ? L.T("Ausblenden") : L.T("Einblenden"), () => Doc.Change(L.T("Sichtbarkeit"), new[] { Slot.Id }, () => { var x = Doc.Get(Slot.Id).Find(l.Id); x.Visible = !x.Visible; })); DockPanel.SetDock(eye, Dock.Right); d.Children.Add(eye);
            var icon = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(3), Margin = new Thickness(5, 0, 9, 0) }; icon.SetResourceReference(Border.BackgroundProperty, "Well"); if (l.Kind == LayerKind.Image) icon.Background = new ImageBrush(Bitmaps.Image(l.Image, 160, new Adjust())) { Stretch = Stretch.UniformToFill }; else icon.Child = new TextBlock { Text = "T", FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; d.Children.Add(icon);
            var n = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = l.Visible ? 1 : 0.5 }; Action name = () => { var x = Doc.Get(Slot.Id); var y = x == null ? null : x.Find(l.Id); if (y != null) n.Text = y.Kind == LayerKind.Text ? y.Text.Replace("\r", "").Replace("\n", " ") : y.Name; }; name(); refresh.Add(name); d.Children.Add(n);
            var b = new Border { CornerRadius = new CornerRadius(7), Child = d, Cursor = Cursors.Hand, Margin = new Thickness(-5, 0, 0, 2) }; b.SetResourceReference(Border.BackgroundProperty, l.Id == Stage.Selected ? "Lifted" : "Panel"); b.MouseLeftButtonDown += (s, e) => { Stage.Selected = l.Id; Stage.InvalidateVisual(); BuildSide(); Stage.Focus(); }; return b;
        }
        static string Pct(double v) { return Math.Round(v) + " %"; }
        static string Sign(double v) { double r = Math.Round(v); return r > 0 ? "+" + r : r.ToString(); }
        void Common(Panel p, double maxScale)
        {
            Func<double, double> log = v => Math.Log(Math.Max(0.05, v)), exp = Math.Exp; AddSlider(p, L.T("Größe"), 0.1, maxScale, 1, l => l.Scale, (l, v) => l.Scale = v, v => Pct(v * 100), log, exp); AddSlider(p, L.T("Drehung"), -180, 180, 0, l => l.Angle, (l, v) => l.Angle = Math.Round(v, 1), v => v.ToString("0.#") + "°"); AddSlider(p, L.T("Deckkraft"), 0, 100, 100, l => l.Opacity, (l, v) => l.Opacity = v, Pct);
        }
        void ImageSide(Panel p, Layer l)
        {
            if (l.Film != null) FilmSide(p, l);
            p.Children.Add(Label(L.T("Ausschnitt"), "Head", new Thickness(0, 0, 0, 8))); p.Children.Add(Segments("fit", new[] { L.T("Füllen"), L.T("Einpassen"), L.T("Strecken") }, () => Stage.Current == null ? 0 : (int)Stage.Current.Fit, i => LayerChange(L.T("Einpassung"), x => { x.Fit = (Fit)i; x.Scale = 1; x.X = x.Y = 0; if (i == 0) AutoCrop.Place(x, Slot.W, Slot.H); }))); Common(p, 6);
            var row = Row(Btn(L.T("90° drehen"), () => LayerChange(L.T("Drehen"), x => x.Angle = Stage.Norm(x.Angle + 90))), Btn(L.T("Spiegeln"), () => LayerChange(L.T("Spiegeln"), x => x.Flip = !x.Flip))); ((FrameworkElement)row).Margin = new Thickness(0, 10, 4, 0); p.Children.Add(row);
            var row2 = Row(Btn(L.T("Motiv suchen"), () => LayerChange(L.T("Motiv suchen"), x => { x.Fit = Fit.Fill; x.Scale = 1; x.Angle = 0; AutoCrop.Place(x, Slot.W, Slot.H); }), null, L.T("Legt den Ausschnitt auf den auffälligsten Bildteil")), Btn(L.T("Ersetzen"), ReplaceImage)); ((FrameworkElement)row2).Margin = new Thickness(0, 6, 4, 0); p.Children.Add(row2); if (l.Film == null) { var cut = Btn(L.T("Hintergrund entfernen"), CutBackground, null, L.T("Schneidet die Figur aus. Klappt am besten bei einer einzelnen Figur.")); cut.Margin = new Thickness(0, 6, 4, 0); p.Children.Add(cut); }
            Rule(p); var h = new DockPanel { Margin = new Thickness(0, -4, 0, 2) }; var reset = Btn(L.T("Zurücksetzen"), () => LayerChange(L.T("Korrektur zurücksetzen"), x => x.Adjust = new Adjust()), "Quiet"); DockPanel.SetDock(reset, Dock.Right); h.Children.Add(reset); var t = Label(L.T("Farbe und Schärfe"), "Head", new Thickness(0)); t.VerticalAlignment = VerticalAlignment.Center; h.Children.Add(t); p.Children.Add(h);
            AddSlider(p, L.T("Helligkeit"), -100, 100, 0, x => x.Adjust.Brightness, (x, v) => x.Adjust.Brightness = v, Sign); AddSlider(p, L.T("Kontrast"), -100, 100, 0, x => x.Adjust.Contrast, (x, v) => x.Adjust.Contrast = v, Sign); AddSlider(p, L.T("Sättigung"), -100, 100, 0, x => x.Adjust.Saturation, (x, v) => x.Adjust.Saturation = v, Sign); AddSlider(p, L.T("Wärme"), -100, 100, 0, x => x.Adjust.Warmth, (x, v) => x.Adjust.Warmth = v, Sign); AddSlider(p, L.T("Schärfe"), 0, 100, 0, x => x.Adjust.Sharpen, (x, v) => x.Adjust.Sharpen = v, Sign); AddSlider(p, L.T("Weichzeichner"), 0, 100, 0, x => x.Adjust.Blur, (x, v) => x.Adjust.Blur = v, Sign);
            int others = Page.Slots.Count(s => s != Slot && Doc.Has(s.Id)); if (others > 0) { var b = Btn(L.T("Look auf ") + (others == 1 ? L.T("das andere Motiv") : others + L.T(" andere Motive")) + L.T(" übertragen"), () => { var a = Stage.Current.Adjust.Clone(); var ids = Page.Slots.Where(s => s != Slot && Doc.Has(s.Id)).Select(s => s.Id).ToArray(); Doc.Change(L.T("Look übertragen"), ids, () => { foreach (var i in ids) foreach (var x in Doc.Get(i).Layers.Where(y => y.Kind == LayerKind.Image)) x.Adjust = a.Clone(); }); ShowToast(L.T("Übertragen auf ") + ids.Length + (ids.Length == 1 ? L.T(" Motiv.") : L.T(" Motive."))); }); b.Margin = new Thickness(0, 12, 4, 0); p.Children.Add(b); }
        }
        void ReplaceImage()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = L.T("Bild ersetzen"), Filter = Slot.Id == "title" ? FilmPattern : L.T("Bilder|") + string.Join(";", kinds.Select(k => "*" + k)) }; if (d.ShowDialog(Window) != true) return; if (Slot.Id == "title" && Clip.Moves(d.FileName)) { var ignore = AddFilm(d.FileName); return; } var a = ImageAsset.FromFile(d.FileName); if (Filter.Blocks(a)) { BlockedSheet(Filter.Message); return; } Doc.Change(L.T("Bild ersetzen"), Icons.Both(new[] { Slot.Id }), () => { Icons.Fresh(Doc, Slot.Id); var l = Stage.Current; if (l == null) return; l.Film = null; l.Image = a; l.Name = a.Name; if (l.Fit == Fit.Fill) AutoCrop.Place(l, Slot.W, Slot.H); });
        }
        void TextSide(Panel p, Layer l)
        {
            p.Children.Add(Label("Text", "Head", new Thickness(0, 0, 0, 8))); var t = textBox = new TextBox { Text = l.Text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 58, MaxLength = 400, Margin = new Thickness(0, 0, 4, 8) }; p.Children.Add(t); int id = l.Id; string start = l.Text;
            t.TextChanged += (s, e) => { if (quiet) return; var x = Stage.Current; if (x == null || x.Id != id || x.Text == t.Text) return; if (!Doc.Pending) Doc.Begin(Slot.Id); x = Stage.Current; x.Text = t.Text; Doc.Touch(); }; t.LostKeyboardFocus += (s, e) => { if (Doc.Pending) Doc.Commit("Text"); }; refresh.Add(() => { var x = Stage.Current; if (x != null && x.Text != t.Text) { quiet = true; t.Text = x.Text; quiet = false; } });
            if (fonts == null) { var have = new HashSet<string>(Fonts.SystemFontFamilies.Select(f => f.Source)); fonts = new[] { "Impact", "Bahnschrift", "Arial Black", "Segoe UI Black", "Segoe UI", "Comic Sans MS", "Ink Free", "Georgia", "Consolas" }.Where(have.Contains).ToList(); fonts.AddRange(have.Except(fonts).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)); }
            var c = new ComboBox { ItemsSource = fonts, SelectedItem = l.Font, Margin = new Thickness(0, 0, 4, 8), IsTextSearchEnabled = true }; System.Windows.Automation.AutomationProperties.SetName(c, L.T("Schriftart")); c.SelectionChanged += (s, e) => { if (!quiet && c.SelectedItem != null) LayerChange(L.T("Schrift"), x => x.Font = (string)c.SelectedItem); }; refresh.Add(() => { var x = Stage.Current; if (x != null) { quiet = true; c.SelectedItem = x.Font; quiet = false; } }); p.Children.Add(c);
            var bold = new CheckBox { Content = L.T("Fett"), IsChecked = l.Bold }; var it = new CheckBox { Content = L.T("Kursiv"), IsChecked = l.Italic }; bold.Click += (s, e) => LayerChange(L.T("Fett"), x => x.Bold = bold.IsChecked == true); it.Click += (s, e) => LayerChange(L.T("Kursiv"), x => x.Italic = it.IsChecked == true); refresh.Add(() => { var x = Stage.Current; if (x != null) { bold.IsChecked = x.Bold; it.IsChecked = x.Italic; } }); p.Children.Add(Row(bold, it)); Common(p, 6);
            p.Children.Add(Label(L.T("Farbe"), "Dim", new Thickness(0, 10, 0, 0))); p.Children.Add(Colors(() => Stage.Current == null ? "#FFFFFF" : Stage.Current.Color, v => LayerChange(L.T("Textfarbe"), x => x.Color = v))); p.Children.Add(Label(L.T("Kontur und Schatten"), "Dim", new Thickness(0, 10, 0, 0))); p.Children.Add(Colors(() => Stage.Current == null ? "#111111" : Stage.Current.Outline, v => LayerChange(L.T("Konturfarbe"), x => x.Outline = v)));
            AddSlider(p, L.T("Kontur"), 0, 30, 8, x => x.OutlineWidth, (x, v) => x.OutlineWidth = v, v => Math.Round(v).ToString()); AddSlider(p, L.T("Schatten"), 0, 100, 0, x => x.Shadow, (x, v) => x.Shadow = v, v => Math.Round(v).ToString());
        }
        /// <summary>Farbauswahl: Schwarz, Weiß und die prägenden Farben des Bildes, dazu ein Hexfeld.</summary>
        UIElement Colors(Func<string> get, Action<string> set)
        {
            var p = new DockPanel { Margin = new Thickness(0, 7, 4, 0), LastChildFill = false }; var box = new TextBox { Width = 76, Text = get(), MaxLength = 7, Padding = new Thickness(5, 3, 3, 3), VerticalContentAlignment = VerticalAlignment.Center }; System.Windows.Automation.AutomationProperties.SetName(box, L.T("Farbwert")); DockPanel.SetDock(box, Dock.Right); p.Children.Add(box); var all = new List<Tuple<string, Border>>(); var m = Doc.Get(Slot.Id); var list = new[] { "#FFFFFF", "#111111" }.Concat(m == null || m.Base == null ? new[] { "#FFD23C", "#E5383B", "#2BB9EA", "#2FA866" } : Palette(m.Base.Image, 4)).ToArray();
            Action mark = () => { string v = get(); foreach (var a in all) a.Item2.SetResourceReference(Border.BorderBrushProperty, string.Equals(a.Item1, v, StringComparison.OrdinalIgnoreCase) ? "Accent" : "Line"); if (!box.IsKeyboardFocused) box.Text = v; };
            foreach (var h in list) { var b = new Border { Width = 23, Height = 23, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(2), Background = Painter.B(h), Margin = new Thickness(0, 0, 3, 0), Cursor = Cursors.Hand, ToolTip = h }; b.MouseLeftButtonDown += (s, e) => { set(h); mark(); }; all.Add(Tuple.Create(h, b)); p.Children.Add(b); }
            Action apply = () => { var v = box.Text.Trim(); if (!v.StartsWith("#")) v = "#" + v; if (System.Text.RegularExpressions.Regex.IsMatch(v, "^#[0-9A-Fa-f]{6}$")) { v = v.ToUpperInvariant(); if (v != get()) set(v); } mark(); }; box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { apply(); e.Handled = true; } }; box.LostKeyboardFocus += (s, e) => { apply(); box.Text = get(); }; mark(); refresh.Add(mark); return p;
        }
        static readonly Dictionary<string, string[]> palettes = new Dictionary<string, string[]>();
        public static string[] Palette(ImageAsset a, int n)
        {
            string[] got; if (palettes.TryGetValue(a.Id, out got)) return got; int w, h; var b = Bitmaps.Bytes(a, 160, new Adjust(), out w, out h); var bins = new Dictionary<int, double[]>();
            for (int i = 0; i < b.Length; i += 4) { if (b[i + 3] < 128) continue; int k = (b[i + 2] >> 5) << 10 | (b[i + 1] >> 5) << 5 | b[i] >> 5; double[] v; if (!bins.TryGetValue(k, out v)) bins[k] = v = new double[4]; v[0]++; v[1] += b[i + 2]; v[2] += b[i + 1]; v[3] += b[i]; }
            var cand = bins.Values.Select(v => new { R = v[1] / v[0], G = v[2] / v[0], B = v[3] / v[0], N = v[0] }).Select(c => new { c.R, c.G, c.B, S = Math.Sqrt(c.N) * (0.35 + (Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B))) / 255) }).OrderByDescending(c => c.S).ToList(); var pick = cand.Take(0).ToList();
            foreach (double gap in new double[] { 85, 50, 22, 0 }) foreach (var c in cand) { if (pick.Count >= n) break; if (!pick.Contains(c) && pick.All(q => Math.Sqrt((q.R - c.R) * (q.R - c.R) + (q.G - c.G) * (q.G - c.G) + (q.B - c.B) * (q.B - c.B)) > gap)) pick.Add(c); }
            return palettes[a.Id] = pick.Select(c => "#" + ((int)c.R).ToString("X2") + ((int)c.G).ToString("X2") + ((int)c.B).ToString("X2")).ToArray();
        }

        void MoveLayer(int d) { Doc.Change(L.T("Reihenfolge"), new[] { Slot.Id }, () => { var m = Doc.Get(Slot.Id); var l = Stage.Current; int i = m.Layers.IndexOf(l), j = Math.Max(0, Math.Min(m.Layers.Count - 1, i + d)); m.Layers.RemoveAt(i); m.Layers.Insert(j, l); }); }
        public void DuplicateLayer() { if (Slot == null || Stage.Current == null || Stage.Current.Film != null) return; var c = Stage.Current.Copy(); c.X += 0.04; c.Y += 0.04; Doc.Change(L.T("Verdoppeln"), new[] { Slot.Id }, () => { var m = Doc.Get(Slot.Id); m.Layers.Insert(m.Layers.IndexOf(Stage.Current) + 1, c); Stage.Selected = c.Id; }); BuildSide(); }
        public void RemoveLayer() { if (Slot == null || Stage.Current == null) return; Doc.Change(L.T("Entfernen"), new[] { Slot.Id }, () => Doc.Get(Slot.Id).Layers.Remove(Stage.Current)); BuildSide(); }
    }
}
