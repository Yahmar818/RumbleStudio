using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RumbleStudio
{
    /// <summary>Werte der Bildkorrektur, jeweils -100 bis 100 (Schärfe und Weichzeichner 0 bis 100).</summary>
    class Adjust
    {
        public double Brightness, Contrast, Saturation, Warmth, Sharpen, Blur;
        public Adjust Clone() { return (Adjust)MemberwiseClone(); }
        public bool IsNeutral { get { return Brightness == 0 && Contrast == 0 && Saturation == 0 && Warmth == 0 && Sharpen == 0 && Blur == 0; } }
        public string Key { get { return IsNeutral ? "" : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.#}|{1:0.#}|{2:0.#}|{3:0.#}|{4:0.#}|{5:0.#}", Brightness, Contrast, Saturation, Warmth, Sharpen, Blur); } }
    }

    /// <summary>Pixelarbeit auf BGRA-Puffern (Alpha nicht vormultipliziert).</summary>
    static class Pixels
    {
        public static readonly float[] ToLinear = new float[256];
        static readonly byte[] fromLinear = new byte[16385];
        static Pixels()
        {
            for (int i = 0; i < 256; i++) { double s = i / 255.0; ToLinear[i] = (float)(s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4)); }
            for (int i = 0; i <= 16384; i++) { double l = i / 16384.0; fromLinear[i] = (byte)Math.Round(255 * (l <= 0.0031308 ? 12.92 * l : 1.055 * Math.Pow(l, 1 / 2.4) - 0.055)); }
        }
        public static byte FromLinear(float v) { return v <= 0 ? (byte)0 : v >= 1 ? (byte)255 : fromLinear[(int)(v * 16384 + 0.5f)]; }
        static byte Clamp(float v) { return v <= 0 ? (byte)0 : v >= 255 ? (byte)255 : (byte)(v + 0.5f); }

        public static BitmapSource ToBitmap(byte[] bgra, int w, int h)
        {
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4); b.Freeze(); return b;
        }
        public static byte[] FromBitmap(BitmapSource src)
        {
            BitmapSource s = src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            var d = new byte[s.PixelWidth * s.PixelHeight * 4]; s.CopyPixels(d, s.PixelWidth * 4, 0); return d;
        }
        public static byte[] Crop(byte[] src, int srcW, Int32Rect r)
        {
            var d = new byte[r.Width * r.Height * 4];
            for (int y = 0; y < r.Height; y++) Buffer.BlockCopy(src, ((y + r.Y) * srcW + r.X) * 4, d, y * r.Width * 4, r.Width * 4);
            return d;
        }
        /// <summary>Spiegelt optional waagerecht und dreht dann um Vierteldrehungen im Uhrzeigersinn.</summary>
        public static byte[] Orient(byte[] s, int w, int h, int quarter, bool mirror)
        {
            quarter = ((quarter % 4) + 4) % 4;
            if (quarter == 0 && !mirror) return s;
            int dw = quarter % 2 == 0 ? w : h, dh = quarter % 2 == 0 ? h : w;
            var d = new byte[s.Length];
            Parallel.For(0, dh, y =>
            {
                for (int x = 0; x < dw; x++)
                {
                    int sx, sy;
                    if (quarter == 0) { sx = x; sy = y; }
                    else if (quarter == 1) { sx = y; sy = h - 1 - x; }
                    else if (quarter == 2) { sx = w - 1 - x; sy = h - 1 - y; }
                    else { sx = w - 1 - y; sy = x; }
                    if (mirror) sx = w - 1 - sx;
                    int a = (sy * w + sx) * 4, b = (y * dw + x) * 4;
                    d[b] = s[a]; d[b + 1] = s[a + 1]; d[b + 2] = s[a + 2]; d[b + 3] = s[a + 3];
                }
            });
            return d;
        }
        /// <summary>Legt ein Bild mit Alpha über ein anderes derselben Größe.</summary>
        public static void Over(byte[] dst, byte[] top)
        {
            for (int i = 0; i < dst.Length; i += 4)
            {
                int a = top[i + 3]; if (a == 0) continue;
                int da = dst[i + 3], oa = a * 255 + da * (255 - a);
                for (int c = 0; c < 3; c++) dst[i + c] = (byte)((top[i + c] * a * 255 + dst[i + c] * da * (255 - a) + oa / 2) / oa);
                dst[i + 3] = (byte)((oa + 127) / 255);
            }
        }

        struct Tap { public int First; public float[] W; }
        static Tap[] Taps(int src, int dst, int start, int count)
        {
            var t = new Tap[count]; double ratio = (double)src / dst, scale = Math.Max(1, ratio), radius = 3 * scale;
            for (int i = 0; i < count; i++)
            {
                double c = (i + start + 0.5) * ratio - 0.5; int a = (int)Math.Ceiling(c - radius), b = (int)Math.Floor(c + radius);
                int first = Math.Max(0, a), last = Math.Min(src - 1, b); var w = new float[last - first + 1]; double sum = 0;
                for (int k = a; k <= b; k++)
                {
                    double x = (k - c) / scale, v = Math.Abs(x) < 1e-9 ? 1 : Math.Abs(x) >= 3 ? 0 : 3 * Math.Sin(Math.PI * x) * Math.Sin(Math.PI * x / 3) / (Math.PI * Math.PI * x * x);
                    w[Math.Min(last, Math.Max(first, k)) - first] += (float)v; sum += v;
                }
                for (int k = 0; k < w.Length; k++) w[k] /= (float)sum;
                t[i] = new Tap { First = first, W = w };
            }
            return t;
        }
        /// <summary>Lanczos-Skalierung. Verkleinert wird in linearem Licht, damit feine helle Linien nicht abdunkeln.</summary>
        public static byte[] Resize(byte[] s, int sw, int sh, int dw, int dh) { return Resize(s, sw, sh, dw, dh, new Int32Rect(0, 0, dw, dh)); }
        /// <summary>Wie oben, berechnet aber nur den Ausschnitt "win" des Zielbilds.</summary>
        public static byte[] Resize(byte[] s, int sw, int sh, int fullW, int fullH, Int32Rect win)
        {
            if (sw == fullW && sh == fullH) return win.Width == sw && win.Height == sh ? s : Crop(s, sw, win);
            bool linear = fullW < sw || fullH < sh; int dw = win.Width, dh = win.Height;
            var tx = Taps(sw, fullW, win.X, dw); var ty = Taps(sh, fullH, win.Y, dh); var mid = new float[dw * sh * 4];
            Parallel.For(ty[0].First, ty[dh - 1].First + ty[dh - 1].W.Length, y =>
            {
                var row = new float[sw * 4];
                for (int x = 0; x < sw; x++)
                {
                    int i = (y * sw + x) * 4; float a = s[i + 3] / 255f;
                    for (int c = 0; c < 3; c++) row[x * 4 + c] = (linear ? ToLinear[s[i + c]] : s[i + c] / 255f) * a;
                    row[x * 4 + 3] = a;
                }
                for (int x = 0; x < dw; x++)
                {
                    float b = 0, g = 0, r = 0, a = 0; var w = tx[x].W; int k = tx[x].First * 4;
                    for (int j = 0; j < w.Length; j++, k += 4) { float v = w[j]; b += row[k] * v; g += row[k + 1] * v; r += row[k + 2] * v; a += row[k + 3] * v; }
                    int o = (y * dw + x) * 4; mid[o] = b; mid[o + 1] = g; mid[o + 2] = r; mid[o + 3] = a;
                }
            });
            var d = new byte[dw * dh * 4];
            Parallel.For(0, dh, y =>
            {
                var acc = new float[dw * 4]; var w = ty[y].W;
                for (int j = 0; j < w.Length; j++) { float v = w[j]; int o = (ty[y].First + j) * dw * 4; for (int x = 0; x < acc.Length; x++) acc[x] += mid[o + x] * v; }
                for (int x = 0; x < dw; x++)
                {
                    int i = x * 4, o = (y * dw + x) * 4; float a = acc[i + 3]; if (a <= 0.0005f) continue; if (a > 1) a = 1;
                    for (int c = 0; c < 3; c++) { float v = acc[i + c] / a; d[o + c] = linear ? FromLinear(v) : Clamp(v * 255); }
                    d[o + 3] = Clamp(a * 255);
                }
            });
            return d;
        }

        static void BoxBlur(float[] p, int w, int h, int r)
        {
            var q = new float[p.Length]; float n = 1f / (2 * r + 1);
            Parallel.For(0, h, y => { for (int c = 0; c < 4; c++) { float sum = 0; int o = y * w * 4 + c;
                for (int k = -r; k <= r; k++) sum += p[o + Math.Max(0, Math.Min(w - 1, k)) * 4];
                for (int x = 0; x < w; x++) { q[o + x * 4] = sum * n; sum += p[o + Math.Min(w - 1, x + r + 1) * 4] - p[o + Math.Max(0, x - r) * 4]; } } });
            Parallel.For(0, w, x => { for (int c = 0; c < 4; c++) { float sum = 0; int o = x * 4 + c, st = w * 4;
                for (int k = -r; k <= r; k++) sum += q[o + Math.Max(0, Math.Min(h - 1, k)) * st];
                for (int y = 0; y < h; y++) { p[o + y * st] = sum * n; sum += q[o + Math.Min(h - 1, y + r + 1) * st] - q[o + Math.Max(0, y - r) * st]; } } });
        }
        public static byte[] Blur(byte[] s, int w, int h, double radius)
        {
            int r = (int)Math.Round(radius); if (r < 1) return s;
            r = Math.Min(r, Math.Max(1, Math.Min(w, h) / 2 - 1));
            var f = new float[s.Length];
            Parallel.For(0, h, y => { for (int i = y * w * 4; i < (y + 1) * w * 4; i += 4) { float a = s[i + 3] / 255f; f[i] = s[i] * a; f[i + 1] = s[i + 1] * a; f[i + 2] = s[i + 2] * a; f[i + 3] = s[i + 3]; } });
            for (int k = 0; k < 3; k++) BoxBlur(f, w, h, r);
            var d = new byte[s.Length];
            Parallel.For(0, h, y => { for (int i = y * w * 4; i < (y + 1) * w * 4; i += 4) { float a = f[i + 3]; if (a < 0.5f) continue; for (int c = 0; c < 3; c++) d[i + c] = Clamp(f[i + c] * 255 / a); d[i + 3] = Clamp(a); } });
            return d;
        }

        /// <summary>Wendet die Bildkorrektur an. Radien beziehen sich auf die lange Bildkante, damit Vorschau und Export gleich aussehen.</summary>
        public static byte[] Apply(byte[] src, int w, int h, Adjust a)
        {
            if (a == null || a.IsNeutral) return src;
            double edge = Math.Max(w, h); var s = src;
            if (a.Blur > 0) s = Blur(s, w, h, edge * 0.012 * Math.Pow(a.Blur / 100, 1.4) * 1.5);
            byte[] soft = a.Sharpen > 0 ? Blur(s, w, h, Math.Max(1, edge / 1400)) : null;
            float sharp = (float)(a.Sharpen / 100 * 1.6), con = (float)(a.Contrast >= 0 ? 1 + a.Contrast / 100 * 1.2 : 1 + a.Contrast / 100 * 0.8);
            float sat = (float)(a.Saturation >= 0 ? 1 + a.Saturation / 100 * 1.3 : 1 + a.Saturation / 100), warm = (float)(a.Warmth / 100 * 34);
            double gamma = Math.Pow(2, -a.Brightness / 100 * 1.15); var lut = new float[256];
            for (int i = 0; i < 256; i++) lut[i] = (float)((Math.Pow(i / 255.0, gamma) - 0.5) * con + 0.5) * 255;
            var d = new byte[s.Length]; var input = s;
            Parallel.For(0, h, y =>
            {
                for (int i = y * w * 4, e = i + w * 4; i < e; i += 4)
                {
                    float b = input[i], g = input[i + 1], r = input[i + 2];
                    if (soft != null) { b += (b - soft[i]) * sharp; g += (g - soft[i + 1]) * sharp; r += (r - soft[i + 2]) * sharp; }
                    b = lut[Clamp(b)] - warm; g = lut[Clamp(g)]; r = lut[Clamp(r)] + warm;
                    float l = 0.114f * b + 0.587f * g + 0.299f * r;
                    d[i] = Clamp(l + (b - l) * sat); d[i + 1] = Clamp(l + (g - l) * sat); d[i + 2] = Clamp(l + (r - l) * sat); d[i + 3] = input[i + 3];
                }
            });
            return d;
        }
        /// <summary>Qualitätsmaß in Dezibel: höher ist näher am Original.</summary>
        public static double Psnr(byte[] a, byte[] b)
        {
            double sum = 0; long n = 0;
            for (int i = 0; i < a.Length; i += 4) for (int c = 0; c < 3; c++) { double d = a[i + c] - b[i + c]; sum += d * d; n++; }
            return sum == 0 ? 99 : 10 * Math.Log10(255.0 * 255.0 * n / sum);
        }
    }
}
