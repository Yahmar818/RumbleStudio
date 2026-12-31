using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RumbleStudio
{
    static class Ui
    {
        public static Brush Brush(FrameworkElement e, string key) { return (Brush)e.TryFindResource(key) ?? Brushes.Magenta; }
        public static FormattedText Text(string s, double size, Brush b, bool display = false, bool bold = false)
        {
            return new FormattedText(s, CultureInfo.GetCultureInfo("de-DE"), FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b, 1.0);
        }
        /// <summary>Ansicht eines Platzes: Gesamtgröße, Lage des Motivs darin und der Rahmen darüber.</summary>
        public static void SlotView(Slot s, out Size view, out Rect art, out ImageSource frame)
        {
            if (s.Id == "hud") { view = new Size(256, 256); art = new Rect(69, 45, 117, 166); frame = CardParts.IconView; }
            else if (s.Id == "box") { view = new Size(256, 360); art = new Rect(12, 10, 236, 337); frame = CardParts.FrontView; }
            else { view = new Size(s.W, s.H); art = new Rect(0, 0, s.W, s.H); frame = null; }
        }
        public static BitmapSource Tile(Slot s, Motif m, double maxW, double maxH)
        {
            Size v; Rect a; ImageSource f; SlotView(s, out v, out a, out f); double k = Math.Min(maxW / v.Width, maxH / v.Height); int w = Math.Max(1, (int)Math.Round(v.Width * k)), h = Math.Max(1, (int)Math.Round(v.Height * k));
            return Painter.Raster(w, h, BitmapScalingMode.HighQuality, dc =>
            {
                dc.PushTransform(new ScaleTransform(k, k)); dc.PushTransform(new TranslateTransform(a.X, a.Y)); dc.PushTransform(new ScaleTransform(a.Width / s.W, a.Height / s.H));
                Painter.Draw(dc, m, s.W, s.H, 480, s.Clear); dc.Pop(); dc.Pop(); if (f != null) dc.DrawImage(f, new Rect(v)); dc.Pop();
            });
        }
    }

    /// <summary>Die Arbeitsfläche im Editor: zeichnet das Motiv und bearbeitet Ebenen direkt.</summary>
    sealed class Stage : FrameworkElement
    {
        public Document Doc; public int Selected; public BitmapSource Game; public bool ShowGame, ShowOriginal, Dropping;
        public event Action SelectionChanged; public event Action<Layer> Edit; public event Action AskImage;
        Slot slot; enum Drag { None, Move, Scale, Turn } Drag drag; Point down; double x0, y0, s0, a0, dist0, ang0; bool moved, guideX, guideY;

        public Stage() { Focusable = true; FocusVisualStyle = null; ClipToBounds = true; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }
        public Slot Slot { get { return slot; } set { slot = value; Game = null; InvalidateVisual(); } }
        Motif Motif { get { return slot == null ? null : Doc.Get(slot.Id); } }
        public Layer Current { get { var m = Motif; return m == null ? null : m.Find(Selected); } }

        // ---------- Geometrie ----------
        double k; Point origin; Rect artRect; Size view; Rect art; ImageSource frame;
        void Fit()
        {
            Ui.SlotView(slot, out view, out art, out frame); k = Math.Max(0.01, Math.Min((ActualWidth - 96) / view.Width, (ActualHeight - 92) / view.Height));
            origin = new Point(Math.Round((ActualWidth - view.Width * k) / 2), Math.Round((ActualHeight - view.Height * k) / 2)); artRect = new Rect(origin.X + art.X * k, origin.Y + art.Y * k, art.Width * k, art.Height * k);
        }
        Matrix ToScreen(Layer l) { var m = Matrix.Identity; m.Rotate(l.Angle); m.Translate(slot.W * (0.5 + l.X), slot.H * (0.5 + l.Y)); m.Scale(artRect.Width / slot.W, artRect.Height / slot.H); m.Translate(artRect.X, artRect.Y); return m; }
        Point[] Corners(Layer l)
        {
            var s = l.Measure(slot.W, slot.H); double w = s.Width / 2, h = s.Height / 2; var p = new[] { new Point(-w, -h), new Point(w, -h), new Point(w, h), new Point(-w, h) }; ToScreen(l).Transform(p); return p;
        }
        static Point Mid(Point a, Point b) { return new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2); }
        Point Pull(Point p) { return new Point(Math.Max(9, Math.Min(ActualWidth - 9, p.X)), Math.Max(9, Math.Min(ActualHeight - 9, p.Y))); }
        Point TurnHandle(Layer l) { var c = Corners(l); var top = Mid(c[0], c[1]); var v = top - Center(l); if (v.Length < 1) v = new Vector(0, -1); v.Normalize(); return Pull(top + v * 26); }
        Point Center(Layer l) { return ToScreen(l).Transform(new Point(0, 0)); }

        /// <summary>Karomuster hinter Motiven, die durchsichtig sein dürfen.</summary>
        void Checker(DrawingContext dc, Rect r)
        {
            dc.DrawRectangle(Ui.Brush(this, "Raised"), null, r); dc.PushClip(new RectangleGeometry(r)); var b = Ui.Brush(this, "Lifted"); const double n = 14; for (int y = 0; y * n < r.Height; y++) for (int x = y % 2; x * n < r.Width; x += 2) dc.DrawRectangle(b, null, new Rect(r.X + x * n, r.Y + y * n, n, n)); dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); if (slot == null || ActualWidth < 40) return; Fit(); var m = Motif; var whole = new Rect(origin.X, origin.Y, view.Width * k, view.Height * k);
            if (slot.Clear) Checker(dc, whole);
            if (ShowOriginal && Originals.Get(slot) != null) { dc.PushClip(new RectangleGeometry(whole, slot.Round * k, slot.Round * k)); dc.DrawImage(Originals.Get(slot), whole); dc.Pop(); return; }
            if (frame == null && slot.Round == 0) { var edge = whole; edge.Inflate(0.5, 0.5); dc.DrawRectangle(null, new Pen(Ui.Brush(this, "Line"), 1), edge); }
            if (ShowGame && Game != null) { dc.DrawImage(Game, whole); return; }
            if (m == null || m.IsEmpty) { Empty(dc, whole); return; }
            if (frame != null) dc.DrawRectangle(Ui.Brush(this, "Raised"), null, artRect);
            dc.PushClip(new RectangleGeometry(artRect, slot.Round * k, slot.Round * k)); dc.PushTransform(new MatrixTransform(artRect.Width / slot.W, 0, 0, artRect.Height / slot.H, artRect.X, artRect.Y)); Painter.Draw(dc, m, slot.W, slot.H, 1600, slot.Clear); dc.Pop(); dc.Pop();
            if (frame != null) dc.DrawImage(frame, whole);
            var mag = new Pen(Ui.Brush(this, "Accent"), 1); if (guideX) dc.DrawLine(mag, new Point(artRect.X + artRect.Width / 2, artRect.Top - 8), new Point(artRect.X + artRect.Width / 2, artRect.Bottom + 8)); if (guideY) dc.DrawLine(mag, new Point(artRect.Left - 8, artRect.Y + artRect.Height / 2), new Point(artRect.Right + 8, artRect.Y + artRect.Height / 2));
            var l = Current; if (l != null && l.Visible && Film.Live == null) Handles(dc, l);
            if (Dropping) dc.DrawRectangle(null, new Pen(Ui.Brush(this, "Accent"), 3), whole);
        }
        void Handles(DrawingContext dc, Layer l)
        {
            var cyan = Ui.Brush(this, "Accent"); var pen = new Pen(cyan, 1.5); var under = new Pen(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), 3.5); var c = Corners(l); var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(c[0], false, true); s.PolyLineTo(new[] { c[1], c[2], c[3] }, true, true); }
            dc.DrawGeometry(null, under, g); dc.DrawGeometry(null, pen, g); var t = TurnHandle(l); dc.DrawLine(pen, Pull(Mid(c[0], c[1])), t);
            foreach (var p in c.Select(Pull)) dc.DrawRectangle(Brushes.White, pen, new Rect(p.X - 5, p.Y - 5, 10, 10)); dc.DrawEllipse(Brushes.White, pen, t, 6, 6);
        }
        void Empty(DrawingContext dc, Rect r)
        {
            var old = Originals.Get(slot); dc.DrawRectangle(Ui.Brush(this, "Raised"), null, r); if (old != null) { dc.PushOpacity(0.3); dc.DrawImage(old, r); dc.Pop(); } else if (frame != null) dc.DrawImage(frame, r); var pen = new Pen(Ui.Brush(this, Dropping ? "Accent" : "DimInk"), Dropping ? 3 : 1) { DashStyle = new DashStyle(new double[] { 5, 4 }, 0) }; var a = artRect; a.Inflate(-10, -10); if (a.Width > 20 && a.Height > 20) dc.DrawRectangle(null, pen, a);
            double y = artRect.Y + artRect.Height / 2; var h = Ui.Text(Dropping ? L.T("Loslassen") : slot.Id == "title" ? L.T("Bild oder Video hierher ziehen") : L.T("Bild hierher ziehen"), Math.Min(22, artRect.Width / 11), Ui.Brush(this, "Ink"), true, true); dc.DrawText(h, new Point(artRect.X + (artRect.Width - h.Width) / 2, y - h.Height));
            var t = Ui.Text(L.T("oder klicken und auswählen"), 13, Ui.Brush(this, "DimInk")); if (t.Width < artRect.Width) dc.DrawText(t, new Point(artRect.X + (artRect.Width - t.Width) / 2, y + 6));
        }

        // ---------- Maus ----------
        bool Hit(Layer l, Point p)
        {
            var m = ToScreen(l); if (!m.HasInverse) return false; m.Invert(); var q = m.Transform(p); var s = l.Measure(slot.W, slot.H); return Math.Abs(q.X) <= s.Width / 2 && Math.Abs(q.Y) <= s.Height / 2;
        }
        Drag HandleAt(Point p) { var l = Current; if (l == null || !l.Visible) return Drag.None; if ((p - TurnHandle(l)).Length < 12) return Drag.Turn; return Corners(l).Any(c => (p - Pull(c)).Length < 12) ? Drag.Scale : Drag.None; }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus(); if (Press(e.GetPosition(this), e.ClickCount)) { CaptureMouse(); e.Handled = true; }
        }
        /// <summary>Beginnt eine Geste. Liefert true, wenn danach Mausbewegungen zählen.</summary>
        public bool Press(Point p, int clicks)
        {
            if (slot == null || ShowGame || ShowOriginal) return false; var m = Motif; if (m == null || m.IsEmpty) { if (artRect.Contains(p) && AskImage != null) AskImage(); return false; }
            Fit(); drag = HandleAt(p);
            if (drag == Drag.None)
            {
                var hit = Enumerable.Reverse(m.Layers).FirstOrDefault(l => l.Visible && Hit(l, p) && artRect.Contains(p)); int id = hit == null ? 0 : hit.Id;
                if (id != Selected) { Selected = id; if (SelectionChanged != null) SelectionChanged(); InvalidateVisual(); }
                if (hit == null) return false; if (clicks == 2 && Edit != null) { Edit(hit); return false; } drag = Drag.Move;
            }
            var c = Current; down = p; x0 = c.X; y0 = c.Y; s0 = c.Scale; a0 = c.Angle; var v = p - Center(c); dist0 = Math.Max(4, v.Length); ang0 = Math.Atan2(v.Y, v.X); moved = false; return true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            if (drag == Drag.None) { if (slot != null && !ShowGame && !ShowOriginal && ActualWidth > 40) { var h = HandleAt(p); var m = Motif; Cursor = h == Drag.Scale ? Cursors.SizeNWSE : h == Drag.Turn ? Cursors.Hand : m == null || m.IsEmpty ? Cursors.Hand : m.Layers.Any(l => l.Visible && Hit(l, p)) && artRect.Contains(p) ? Cursors.SizeAll : Cursors.Arrow; } return; }
            MoveTo(p, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
        }
        public void MoveTo(Point p, bool shift, bool free)
        {
            var cur = Current; if (cur == null) return; if (!moved) { if ((p - down).Length < 3) return; moved = true; Doc.Begin(slot.Id); cur = Current; }
            guideX = guideY = false;
            if (drag == Drag.Move)
            {
                cur.X = x0 + (p.X - down.X) / artRect.Width; cur.Y = y0 + (p.Y - down.Y) / artRect.Height; if (shift) { if (Math.Abs(p.X - down.X) > Math.Abs(p.Y - down.Y)) cur.Y = y0; else cur.X = x0; }
                if (!free) Snap(cur);
            }
            else if (drag == Drag.Scale) cur.Scale = Math.Max(0.05, Math.Min(12, s0 * (p - Center(cur)).Length / dist0));
            else { var v = p - Center(cur); double a = a0 + (Math.Atan2(v.Y, v.X) - ang0) * 180 / Math.PI; a = Norm(a); double step = shift ? 15 : 90, n = Math.Round(a / step) * step; if (shift || Math.Abs(a - n) < 2.5) a = n; cur.Angle = Norm(a); }
            Doc.Touch(); InvalidateVisual();
        }
        public static double Norm(double a) { a %= 360; if (a > 180) a -= 360; if (a <= -180) a += 360; return Math.Round(a, 1); }
        void Snap(Layer l)
        {
            double tx = 7 / artRect.Width, ty = 7 / artRect.Height; if (Math.Abs(l.X) < tx) { l.X = 0; guideX = true; } if (Math.Abs(l.Y) < ty) { l.Y = 0; guideY = true; }
            if (Math.Abs(l.Angle - Math.Round(l.Angle / 90) * 90) > 0.01) return; var s = l.Measure(slot.W, slot.H); bool odd = l.Quarter % 2 == 1; double w = (odd ? s.Height : s.Width) / slot.W / 2, h = (odd ? s.Width : s.Height) / slot.H / 2;
            foreach (double e in new[] { 0.5 - w, w - 0.5 }) if (!guideX && Math.Abs(l.X - e) < tx) l.X = e; foreach (double e in new[] { 0.5 - h, h - 0.5 }) if (!guideY && Math.Abs(l.Y - e) < ty) l.Y = e;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { End(); }
        protected override void OnLostMouseCapture(MouseEventArgs e) { End(); }
        public void End()
        {
            if (drag == Drag.None) return; var d = drag; drag = Drag.None; guideX = guideY = false; if (IsMouseCaptured) ReleaseMouseCapture(); if (moved) Doc.Commit(d == Drag.Move ? L.T("Verschieben") : d == Drag.Scale ? L.T("Größe") : L.T("Drehen")); moved = false; InvalidateVisual();
        }
        System.Windows.Threading.DispatcherTimer wheel;
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            var l = Current; if (l == null || ShowGame || drag != Drag.None) return; e.Handled = true;
            if (wheel == null) { wheel = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) }; wheel.Tick += (s, a) => { wheel.Stop(); if (Doc.Pending && drag == Drag.None) Doc.Commit(L.T("Größe")); }; }
            if (!wheel.IsEnabled) { Doc.Begin(slot.Id); l = Current; } wheel.Stop(); wheel.Start(); l.Scale = Math.Max(0.05, Math.Min(12, l.Scale * Math.Pow(1.0008, e.Delta))); Doc.Touch(); InvalidateVisual();
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo i) { InvalidateVisual(); }
        public Rect ArtOnScreen { get { Fit(); return artRect; } }
        public Point HandleForTest(bool turn) { Fit(); return turn ? TurnHandle(Current) : Pull(Corners(Current)[2]); }
    }

    /// <summary>Eine Kachel in der Übersicht.</summary>
    sealed class Tile : FrameworkElement
    {
        public readonly Slot Slot; public BitmapSource Thumb; public bool Own, Selected, Target; readonly double w, h; public string InheritNote = L.T("wiederholt");
        public Tile(Slot s, double w, double h) { Slot = s; this.w = w; this.h = h; Width = w + 28; Height = h + 50; Focusable = true; FocusVisualStyle = null; AllowDrop = true; Cursor = Cursors.Hand; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); System.Windows.Automation.AutomationProperties.SetName(this, s.Title); }
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() { return new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); }
        protected override void OnMouseEnter(MouseEventArgs e) { InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { InvalidateVisual(); }
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize)); var r = new Rect(14, 14, w, h); Brush dim = Ui.Brush(this, "DimInk"), ink = Ui.Brush(this, "Ink"); bool hot = IsMouseOver || IsKeyboardFocused; double round = Slot.IsCard ? 0 : Slot.Round > 0 ? 4 : 8; var tone = Plates.Tone(Slot.Tone);
            if (Slot.Clear) dc.DrawRoundedRectangle(Ui.Brush(this, hot ? "Lifted" : "Raised"), null, r, round, round);
            if (Thumb != null) { if (!Own) dc.PushOpacity(0.32); dc.PushClip(new RectangleGeometry(r, round, round)); dc.DrawImage(Thumb, r); dc.Pop(); if (!Own) dc.Pop(); if (hot && Own) dc.DrawRoundedRectangle(null, new Pen(ink, 1.5) , r, round, round); }
            else if (Originals.Get(Slot) != null)
            {
                dc.PushOpacity(hot ? 0.85 : 0.5); dc.PushClip(new RectangleGeometry(r, round, round)); dc.DrawImage(Originals.Get(Slot), r); dc.Pop(); dc.Pop();
                if (hot) { var c = new Point(Math.Round(r.X + w / 2), Math.Round(r.Y + h / 2)); dc.DrawEllipse(Ui.Brush(this, "Canvas"), null, c, 14, 14); var plus = new Pen(ink, 2); dc.DrawLine(plus, new Point(c.X - 6, c.Y), new Point(c.X + 6, c.Y)); dc.DrawLine(plus, new Point(c.X, c.Y - 6), new Point(c.X, c.Y + 6)); }
            }
            else
            {
                dc.DrawRoundedRectangle(Ui.Brush(this, hot ? "Lifted" : "Raised"), null, r, round > 0 ? round : 8, round > 0 ? round : 8); if (tone != null) { dc.PushOpacity(hot ? 0.75 : 0.45); dc.DrawRoundedRectangle(tone, null, r, round, round); dc.Pop(); }
                if (hot || tone == null) { var c = new Point(Math.Round(r.X + w / 2), Math.Round(r.Y + h / 2)); var plus = new Pen(hot ? ink : Ui.Brush(this, "Lifted"), 2); dc.DrawLine(plus, new Point(c.X - 8, c.Y), new Point(c.X + 8, c.Y)); dc.DrawLine(plus, new Point(c.X, c.Y - 8), new Point(c.X, c.Y + 8)); }
            }
            if (Selected || Target || IsKeyboardFocused) { var o = r; o.Inflate(3, 3); dc.DrawRoundedRectangle(null, new Pen(Selected || Target ? Ui.Brush(this, "Accent") : ink, 2), o, round + 3, round + 3); }
            var t = Ui.Text(Slot.Short, 12.5, Own ? ink : dim, false, Own); dc.DrawText(t, new Point(r.X, r.Bottom + 9)); if (!Own && Thumb != null) { var q = Ui.Text(InheritNote, 12, dim); if (t.Width + q.Width + 8 < w) dc.DrawText(q, new Point(r.Right - q.Width, r.Bottom + 9)); }
        }
    }
}
