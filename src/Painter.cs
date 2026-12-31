using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RumbleStudio
{
    /// <summary>Zwischenspeicher für entpackte Bilder. Verwirft zuerst, was am längsten nicht gebraucht wurde.</summary>
    static class Bitmaps
    {
        sealed class Item { public string Key; public BitmapSource Image; public byte[] Raw; public int W, H; public long Size; }
        static readonly LinkedList<Item> order = new LinkedList<Item>();
        static readonly Dictionary<string, LinkedListNode<Item>> map = new Dictionary<string, LinkedListNode<Item>>();
        static long used; const long Budget = 700L << 20;

        static Item Get(string key, Func<Item> make)
        {
            if (key.StartsWith("bild:", StringComparison.Ordinal)) return make();
            lock (map) { LinkedListNode<Item> n; if (map.TryGetValue(key, out n)) { order.Remove(n); order.AddFirst(n); return n.Value; } }
            var item = make(); item.Key = key; item.Size = (long)item.W * item.H * 4;
            lock (map)
            {
                if (!map.ContainsKey(key))
                {
                    map[key] = order.AddFirst(item); used += item.Size;
                    while (used > Budget && order.Count > 1) { var last = order.Last; order.RemoveLast(); map.Remove(last.Value.Key); used -= last.Value.Size; }
                }
            }
            return item;
        }
        static Item Raw(ImageAsset a, int side)
        {
            return Get(a.Id + "/raw" + side, () =>
            {
                if (side == 0) return new Item { Raw = a.Decode(), W = a.W, H = a.H };
                double s = Math.Min(1, (double)side / Math.Max(a.W, a.H)); int w = Math.Max(1, (int)Math.Round(a.W * s)), h = Math.Max(1, (int)Math.Round(a.H * s));
                Item from = side < 1600 && a.Raw == null ? Raw(a, 1600) : new Item { Raw = a.Decode(), W = a.W, H = a.H };
                return new Item { Raw = Pixels.Resize(from.Raw, from.W, from.H, w, h), W = w, H = h };
            });
        }
        /// <summary>Korrigierte Pixel. side = 0 liefert volle Auflösung, sonst die längste Kante.</summary>
        public static byte[] Bytes(ImageAsset a, int side, Adjust adj, out int w, out int h)
        {
            var raw = Raw(a, side); w = raw.W; h = raw.H; return Pixels.Apply(raw.Raw, w, h, adj);
        }
        public static BitmapSource Image(ImageAsset a, int side, Adjust adj)
        {
            if (a.Screen != null) return a.Screen;
            return Get(a.Id + "/img" + side + "/" + adj.Key, () => { int w, h; var b = Bytes(a, side, adj, out w, out h); return new Item { Image = Pixels.ToBitmap(b, w, h), W = w, H = h }; }).Image;
        }
        /// <summary>Kleine, weichgezeichnete und abgedunkelte Fassung als Hintergrund.</summary>
        public static BitmapSource Backdrop(ImageAsset a, Adjust adj)
        {
            if (a.Behind != null) return a.Behind; var c = adj.Clone(); c.Blur = 0; c.Sharpen = 0;
            return Get(a.Id + "/back/" + c.Key, () =>
            {
                int w, h; var b = Pixels.Blur(Bytes(a, 200, c, out w, out h), w, h, 6);
                for (int i = 0; i < b.Length; i += 4) { int al = b[i + 3]; for (int k = 0; k < 3; k++) b[i + k] = (byte)(b[i + k] * al * 62 / 25500); b[i + 3] = 255; }
                return new Item { Image = Pixels.ToBitmap(b, w, h), W = w, H = h };
            }).Image;
        }
    }

    static class Painter
    {
        public static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        public static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }

        // ---------- Text ----------
        static double FontSize(Layer l, double w, double h) { return Math.Max(1, Math.Min(w, h) * 0.16 * l.Scale); }
        static Geometry TextShape(Layer l, double w, double h)
        {
            var face = new Typeface(new FontFamily(l.Font), l.Italic ? FontStyles.Italic : FontStyles.Normal, l.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
#pragma warning disable 618
            var t = new FormattedText(string.IsNullOrWhiteSpace(l.Text) ? "Text" : l.Text, CultureInfo.GetCultureInfo("de-DE"), FlowDirection.LeftToRight, face, FontSize(l, w, h), Brushes.White) { TextAlignment = TextAlignment.Center };
#pragma warning restore 618
            return t.BuildGeometry(new Point(0, 0));
        }
        public static Rect TextBounds(Layer l, double w, double h) { var b = TextShape(l, w, h).Bounds; return b.IsEmpty ? new Rect(0, 0, 1, 1) : b; }
        static void DrawText(DrawingContext dc, Layer l, double w, double h)
        {
            var g = TextShape(l, w, h); var b = g.Bounds; if (b.IsEmpty) return; double fs = FontSize(l, w, h);
            dc.PushTransform(new TranslateTransform(-b.X - b.Width / 2, -b.Y - b.Height / 2));
            Pen pen = l.OutlineWidth > 0 ? new Pen(B(l.Outline), fs * l.OutlineWidth / 100 * 2) { LineJoin = PenLineJoin.Round } : null;
            if (l.Shadow > 0)
            {
                double d = fs * l.Shadow / 100 * 0.22; dc.PushTransform(new TranslateTransform(d, d)); dc.DrawGeometry(B(l.Outline), pen, g); dc.Pop();
            }
            if (pen != null) dc.DrawGeometry(null, pen, g);
            dc.DrawGeometry(B(l.Color), null, g); dc.Pop();
        }

        // ---------- Vorschau: schnell, für Bildschirm und Kacheln ----------
        /// <summary>Icons haben keinen Hintergrund, solange man keine Farbe wählt.</summary>
        static bool Open(Motif m, bool clear) { return clear && m.Backdrop == RumbleStudio.Backdrop.Blur; }
        static void Backdrop(DrawingContext dc, Motif m, double w, double h)
        {
            dc.DrawRectangle(B(m.Color), null, new Rect(0, 0, w, h)); var l = m.Base; if (m.Backdrop != RumbleStudio.Backdrop.Blur || l == null) return;
            var fill = new Layer { Kind = LayerKind.Image, Image = l.Image, Fit = Fit.Fill, Angle = l.Quarter * 90, Scale = 1.08 }; var s = fill.Measure(w, h);
            dc.PushTransform(new TranslateTransform(w / 2, h / 2)); dc.PushTransform(new RotateTransform(fill.Angle)); if (l.Flip) dc.PushTransform(new ScaleTransform(-1, 1));
            dc.DrawImage(Bitmaps.Backdrop(l.Image, l.Adjust), new Rect(-s.Width / 2, -s.Height / 2, s.Width, s.Height)); if (l.Flip) dc.Pop(); dc.Pop(); dc.Pop();
        }
        static void Place(DrawingContext dc, Layer l, double w, double h, Action draw)
        {
            dc.PushOpacity(l.Opacity / 100); dc.PushTransform(new TranslateTransform(w * (0.5 + l.X), h * (0.5 + l.Y))); dc.PushTransform(new RotateTransform(l.Angle)); dc.PushTransform(new ScaleTransform(l.Flip ? -1 : 1, 1));
            draw(); dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
        }
        public static void Draw(DrawingContext dc, Motif m, double w, double h, int side, bool clear = false)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h))); if (!Open(m, clear)) Backdrop(dc, m, w, h);
            foreach (var l in m.Layers.Where(x => x.Visible && x.Opacity > 0))
                Place(dc, l, w, h, () => { if (l.Kind == LayerKind.Text) DrawText(dc, l, w, h); else { var s = l.Measure(w, h); dc.DrawImage(Bitmaps.Image(l.Image, side, l.Adjust), new Rect(-s.Width / 2, -s.Height / 2, s.Width, s.Height)); } });
            dc.Pop();
        }
        public static BitmapSource Raster(int w, int h, BitmapScalingMode mode, Action<DrawingContext> draw)
        {
            var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, mode); using (var dc = v.RenderOpen()) draw(dc);
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r;
        }
        public static BitmapSource Thumb(Slot slot, Motif m, int maxW, int maxH)
        {
            double s = Math.Min((double)maxW / slot.W, (double)maxH / slot.H); int w = Math.Max(1, (int)(slot.W * s)), h = Math.Max(1, (int)(slot.H * s));
            return Raster(w, h, BitmapScalingMode.HighQuality, dc => { dc.PushTransform(new ScaleTransform((double)w / slot.W, (double)h / slot.H)); Draw(dc, m, slot.W, slot.H, 480, slot.Clear); dc.Pop(); });
        }

        // ---------- Export: pixelgenau ----------
        /// <summary>
        /// Rendert ein Motiv in genau pw × ph Pixel. Bilder werden mit Lanczos direkt auf Zielgröße gerechnet
        /// und auf ganzen Pixeln abgelegt. Nur bei freien Winkeln muss danach noch interpoliert werden.
        /// </summary>
        public static byte[] Render(Slot slot, Motif m, int pw, int ph)
        {
            double sx = (double)pw / slot.W, sy = (double)ph / slot.H; int W = slot.W, H = slot.H;
            bool open = Open(m, slot.Clear);
            var canvas = open ? new byte[pw * ph * 4] : Pixels.FromBitmap(Raster(pw, ph, BitmapScalingMode.HighQuality, dc => { dc.PushTransform(new ScaleTransform(sx, sy)); Backdrop(dc, m, W, H); dc.Pop(); }));
            foreach (var l in m.Layers.Where(x => x.Visible && x.Opacity > 0))
            {
                byte[] top;
                if (l.Kind == LayerKind.Text) top = Pixels.FromBitmap(Raster(pw, ph, BitmapScalingMode.HighQuality, dc => { dc.PushTransform(new ScaleTransform(sx, sy)); Place(dc, l, W, H, () => DrawText(dc, l, W, H)); dc.Pop(); }));
                else top = ImageLayer(l, W, H, pw, ph, sx, sy);
                if (top != null) Pixels.Over(canvas, top);
            }
            if (!open) for (int i = 3; i < canvas.Length; i += 4) canvas[i] = 255;
            return canvas;
        }
        /// <summary>
        /// Zeichnet die Bilder eines Videos nacheinander. Alles, was sich nicht bewegt, wird nur einmal berechnet:
        /// was unter dem Video liegt und was darüber liegt.
        /// </summary>
        public static Func<ImageAsset, byte[]> Movie(Slot slot, Motif m, int pw, int ph)
        {
            double sx = (double)pw / slot.W, sy = (double)ph / slot.H; var film = m.Moving; int at = m.Layers.IndexOf(film); bool blur = m.Backdrop == RumbleStudio.Backdrop.Blur && m.Base == film; Func<IEnumerable<Layer>, Motif> only = x => { var c = m.Clone(); c.Layers = x.Select(l => l.Clone()).ToList(); return c; };
            byte[] under = blur ? null : Render(slot, only(m.Layers.Take(at)), pw, ph), over = null; var above = m.Layers.Skip(at + 1).Where(l => l.Visible && l.Opacity > 0).ToArray(); if (above.Length > 0) { var clear = new Slot { Id = slot.Id, W = slot.W, H = slot.H, Clear = true }; var c = only(above); c.Backdrop = RumbleStudio.Backdrop.Blur; over = Render(clear, c, pw, ph); }
            return img =>
            {
                var l = film.Clone(); l.Film = null; l.Image = img; byte[] canvas;
                var top = ImageLayer(l, slot.W, slot.H, pw, ph, sx, sy); bool all = top != null; if (all) for (int i = 3; i < top.Length; i += 4) if (top[i] != 255) { all = false; break; } if (all) canvas = top;
                else { if (blur) { var c = only(new[] { film }); c.Layers[0] = l; canvas = Pixels.FromBitmap(Raster(pw, ph, BitmapScalingMode.HighQuality, dc => { dc.PushTransform(new ScaleTransform(sx, sy)); Backdrop(dc, c, slot.W, slot.H); dc.Pop(); })); } else canvas = (byte[])under.Clone(); if (top != null) Pixels.Over(canvas, top); }
                if (over != null) Pixels.Over(canvas, over); for (int i = 3; i < canvas.Length; i += 4) canvas[i] = 255; return canvas;
            };
        }
        static byte[] ImageLayer(Layer l, double W, double H, int pw, int ph, double sx, double sy)
        {
            int iw, ih; var src = Bitmaps.Bytes(l.Image, 0, l.Adjust, out iw, out ih); var size = l.Measure(W, H); var full = new byte[pw * ph * 4];
            bool square = Math.Abs(l.Angle - Math.Round(l.Angle / 90) * 90) < 0.01;
            if (square)
            {
                bool odd = l.Quarter % 2 == 1; src = Pixels.Orient(src, iw, ih, l.Quarter, l.Flip); if (odd) { int t = iw; iw = ih; ih = t; }
                int tw = Math.Max(1, (int)Math.Round((odd ? size.Height : size.Width) * sx)), th = Math.Max(1, (int)Math.Round((odd ? size.Width : size.Height) * sy));
                int left = (int)Math.Round(pw * (0.5 + l.X) - tw / 2.0), top = (int)Math.Round(ph * (0.5 + l.Y) - th / 2.0);
                int x0 = Math.Max(0, left), y0 = Math.Max(0, top), x1 = Math.Min(pw, left + tw), y1 = Math.Min(ph, top + th); if (x1 <= x0 || y1 <= y0) return null;
                var win = Pixels.Resize(src, iw, ih, tw, th, new Int32Rect(x0 - left, y0 - top, x1 - x0, y1 - y0));
                for (int y = y0; y < y1; y++) Buffer.BlockCopy(win, (y - y0) * (x1 - x0) * 4, full, (y * pw + x0) * 4, (x1 - x0) * 4);
            }
            else
            {
                double cap = Math.Min(1, 6000 / Math.Max(size.Width * sx, size.Height * sy)); int tw = Math.Max(1, (int)Math.Round(size.Width * sx * cap)), th = Math.Max(1, (int)Math.Round(size.Height * sy * cap));
                var bmp = Pixels.ToBitmap(Pixels.Resize(src, iw, ih, tw, th), tw, th); double op = l.Opacity; var plain = l.Clone(); plain.Opacity = 100;
                full = Pixels.FromBitmap(Raster(pw, ph, BitmapScalingMode.HighQuality, dc => { dc.PushTransform(new ScaleTransform(sx, sy)); Place(dc, plain, W, H, () => dc.DrawImage(bmp, new Rect(-size.Width / 2, -size.Height / 2, size.Width, size.Height))); dc.Pop(); }));
            }
            if (l.Opacity < 100) for (int i = 3; i < full.Length; i += 4) full[i] = (byte)Math.Round(full[i] * l.Opacity / 100);
            return full;
        }
    }

    /// <summary>Schätzt den wichtigen Bildteil über Kanten, Farbigkeit und Hauttöne und legt den Ausschnitt dorthin.</summary>
    static class AutoCrop
    {
        /// <summary>Sucht Flecken mit viel Hautton innen und wenig ringsum. Hautfarbene Hintergründe fallen dadurch heraus.</summary>
        static void Faces(int[] map, int w, int h, Action<int, int, double> hit)
        {
            int W = w + 1; for (int y = 1; y <= h; y++) for (int x = 1; x <= w; x++) map[y * W + x] += map[y * W + x - 1] + map[(y - 1) * W + x] - map[(y - 1) * W + x - 1];
            Func<int, int, int, int, int> sum = (l, t, r, b) => map[b * W + r] - map[t * W + r] - map[b * W + l] + map[t * W + l];
            foreach (double part in new[] { 0.08, 0.12, 0.18, 0.26, 0.38 })
            {
                int s = (int)Math.Round(Math.Min(w, h) * part); if (s < 5) continue; int step = Math.Max(1, s / 5), m = s / 2;
                for (int y = 0; y + s <= h; y += step) for (int x = 0; x + s <= w; x += step)
                {
                    int l = Math.Max(0, x - m), t = Math.Max(0, y - m), r = Math.Min(w, x + s + m), b = Math.Min(h, y + s + m), inner = sum(x, y, x + s, y + s); double near = (double)inner / (s * s), far = (sum(l, t, r, b) - inner) / Math.Max(1.0, (r - l) * (b - t) - s * s), c = near - far;
                    if (near > 0.6 && c > 0.4) hit(x + s / 2, y + s / 2, (c - 0.4) * s * s * step * step);
                }
            }
        }
        public static void Place(Layer l, double w, double h)
        {
            l.X = l.Y = 0; if (l.Kind != LayerKind.Image || l.Quarter != 0) return;
            var size = l.Measure(w, h); bool vertical = size.Height / h > size.Width / w; double over = vertical ? size.Height / h : size.Width / w; if (over < 1.02) return;
            int iw, ih; var b = Bitmaps.Bytes(l.Image, 160, new Adjust(), out iw, out ih); int n = vertical ? ih : iw; var line = new double[n]; var skin = new double[n]; double skinSum = 0; var map = new int[(iw + 1) * (ih + 1)];
            for (int y = 1; y < ih - 1; y++) for (int x = 1; x < iw - 1; x++)
            {
                int i = (y * iw + x) * 4; double e = 0; for (int c = 0; c < 3; c++) e += Math.Abs(b[i + 4 + c] - b[i - 4 + c]) + Math.Abs(b[i + iw * 4 + c] - b[i - iw * 4 + c]);
                int B = b[i], G = b[i + 1], R = b[i + 2], hi = Math.Max(R, Math.Max(G, B)), lo = Math.Min(R, Math.Min(G, B)); e = Math.Min(e, 240) + (hi - lo) * 0.25;
                bool face = R > 150 && R > G && G > B * 0.85 && R - B > 18 && R - B < 120 && G > 95 && b[i + 3] > 128;
                e *= b[i + 3] / 255.0; int k = vertical ? y : x; int xs = l.Flip ? iw - 1 - x : x; if (face) map[(y + 1) * (iw + 1) + xs + 1] = 1; line[vertical ? y : xs] += e * (vertical ? 1.25 - 0.55 * k / n : 1);
            }
            Faces(map, iw, ih, (x, y, v) => { int k = vertical ? y : x; double f = v * (vertical ? 1.4 - 0.9 * k / n : 1); skin[k] += f; skinSum += f; });
            var sum = new double[n + 1]; for (int i = 0; i < n; i++) sum[i + 1] = sum[i] + line[i];
            int span = Math.Max(1, (int)Math.Round(n / over)); double best = -1, at = (n - span) / 2.0, trust = skinSum > 0 ? 1.6 : 0, aim = vertical ? 0.42 : 0.5;
            for (int s = 0; s + span <= n; s++)
            {
                int q = span / 5; double inner = sum[s + span - q] - sum[s + q], all = sum[s + span] - sum[s], center = 1 - 0.12 * Math.Abs(2.0 * s / Math.Max(1, n - span) - 1);
                double f = 0; if (trust > 0) { for (int k = s; k < s + span; k++) { double d = ((k - s + 0.5) / span - aim) / 0.42; f += skin[k] * Math.Max(0, 1 - d * d); } f /= skinSum; }
                double v = ((all + inner * 0.8) / (1.8 * Math.Max(1, sum[n])) + f * trust) * center; if (v > best) { best = v; at = s; }
            }
            double off = (0.5 - (at + span / 2.0) / n) * over, max = (over - 1) / 2; off = Math.Max(-max, Math.Min(max, off)); if (vertical) l.Y = off; else l.X = off;
        }
    }

    /// <summary>Ein einzelner STA-Thread für alles, was WPF im Hintergrund zeichnen soll.</summary>
    static class RenderThread
    {
        static readonly BlockingCollection<Action> fast = new BlockingCollection<Action>(), slow = new BlockingCollection<Action>();
        static RenderThread() { Start(fast, "Kacheln"); Start(slow, "Export"); }
        static void Start(BlockingCollection<Action> q, string name)
        {
            var t = new Thread(() => { foreach (var a in q.GetConsumingEnumerable()) a(); }) { IsBackground = true, Name = name }; t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        static Task<T> Run<T>(BlockingCollection<Action> q, Func<T> f)
        {
            var c = new TaskCompletionSource<T>(); q.Add(() => { try { c.SetResult(f()); } catch (Exception e) { c.SetException(e); } }); return c.Task;
        }
        public static Task<T> Tile<T>(Func<T> f) { return Run(fast, f); }
        public static Task<T> Heavy<T>(Func<T> f) { return Run(slow, f); }
    }
}
