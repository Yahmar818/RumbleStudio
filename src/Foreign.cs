using System;
using System.Linq;
using System.Threading.Tasks;

namespace RumbleStudio
{
    /// <summary>
    /// Liest Texturen aus Mods, die mit anderen Programmen gemacht wurden. Größe, Format und Lage der Pixel stehen in der Datei selbst,
    /// sie muss also nicht so aussehen wie die Vorlage.
    /// </summary>
    static class Foreign
    {
        static readonly string[] formats = { "DXT1", "DXT5", "BC7", "B8G8R8A8" };

        /// <summary>Pixel der größten Stufe als BGRA oder null, wenn die Textur nicht lesbar ist.</summary>
        public static byte[] Read(byte[] exp, byte[] bulk, out int w, out int h)
        {
            w = h = 0; if (exp == null) return null; int p = -1, len = 0;
            for (int i = 20; i < Math.Min(exp.Length - 40, 4096); i++)
            {
                if (exp[i] != 'P' || exp[i + 1] != 'F' || exp[i + 2] != '_') continue; len = BitConverter.ToInt32(exp, i - 4);
                if (len > 4 && len < 30 && i + len + 32 <= exp.Length && exp[i + len - 1] == 0) { p = i; break; }
            }
            if (p < 0) return null; string format = System.Text.Encoding.ASCII.GetString(exp, p + 3, len - 4); if (!formats.Contains(format)) return null;
            int x = BitConverter.ToInt32(exp, p - 16), y = BitConverter.ToInt32(exp, p - 12); if (x < 1 || y < 1 || x > 8192 || y > 8192) return null;
            int q = p + len + 8, flags = BitConverter.ToInt32(exp, q + 4), at = q + 24; if ((flags & 0x2000) != 0) return null; // 64-Bit-Längen kommen bei Oberflächenbildern nicht vor
            byte[] src = exp; if ((flags & 0x40) == 0 && (flags & 0x101) != 0) { if ((flags & 0x100) == 0 || bulk == null || bulk.Length == 0) return null; src = bulk; at = 0; }
            long need = format == "B8G8R8A8" ? 4L * x * y : (long)((x + 3) / 4) * ((y + 3) / 4) * BlockCodec.BlockSize(format); if (at + need > src.Length) return null;
            w = x; h = y; return BlockCodec.Decode(src, at, x, y, format);
        }

        /// <summary>Dasselbe, aber auf die Größe der Vorlage gerechnet, damit alle Plätze wieder stimmen.</summary>
        public static byte[] Read(TextureTemplate t, byte[] exp, byte[] bulk)
        {
            int w, h; var px = Read(exp, bulk, out w, out h); if (px == null) return null; double a = (double)w / h, b = (double)t.Width / t.Height; if (a / b > 1.06 || b / a > 1.06) return null;
            return w == t.Width && h == t.Height ? px : Pixels.Resize(px, w, h, t.Width, t.Height);
        }
    }

    /// <summary>Entpackt BC7 in allen acht Modi. Zum Speichern reicht der App Modus 6, fremde Mods und das Spiel benutzen alle.</summary>
    static class Bc7Any
    {
        // Je Modus: Bereiche, Bits für die Aufteilung, Drehung, Umschalter, Farbe, Deckkraft, eigenes und geteiltes Zusatzbit, erste und zweite Verteilung
        static readonly int[][] modes = { new[] { 3, 4, 0, 0, 4, 0, 1, 0, 3, 0 }, new[] { 2, 6, 0, 0, 6, 0, 0, 1, 3, 0 }, new[] { 3, 6, 0, 0, 5, 0, 0, 0, 2, 0 }, new[] { 2, 6, 0, 0, 7, 0, 1, 0, 2, 0 }, new[] { 1, 0, 2, 1, 5, 6, 0, 0, 2, 3 }, new[] { 1, 0, 2, 0, 7, 8, 0, 0, 2, 2 }, new[] { 1, 0, 0, 0, 7, 7, 1, 0, 4, 0 }, new[] { 2, 6, 0, 0, 5, 5, 1, 0, 2, 0 } };
        static readonly int[][] weights = { null, null, new[] { 0, 21, 43, 64 }, new[] { 0, 9, 18, 27, 37, 46, 55, 64 }, new[] { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 } };
        // Aufteilungen des Blocks in zwei (ein Bit je Pixel) und drei Bereiche (zwei Bit je Pixel), wie im Standard festgelegt
        static readonly ushort[] two = { 52428, 34952, 61166, 60616, 51328, 65260, 65224, 60544, 51200, 65516, 65152, 59392, 65512, 65280, 65520, 61440, 63248, 142, 28928, 2254, 140, 29456, 12544, 36046, 2188, 12560, 26214, 13932, 6120, 4080, 29070, 14748, 43690, 61680, 23130, 13260, 15420, 21930, 38550, 42330, 29646, 5064, 12876, 15324, 27030, 49980, 39270, 1632, 626, 1252, 20032, 10016, 51510, 37740, 14790, 25500, 37686, 40134, 33150, 59160, 52464, 4044, 30532, 60962 };
        static readonly uint[] three = { 2858963024, 1784303680, 1515864576, 1414570152, 2779054080, 2694860880, 1431675040, 1515868240, 2857697280, 2857719040, 2863289600, 2425393296, 2492765332, 2762253476, 2846200912, 705315408, 2777960512, 172118100, 2779096320, 1436590240, 2829603924, 1785348160, 2762231808, 437912832, 5285028, 2862977168, 342452500, 1768494080, 2693105056, 2860651540, 1352967248, 1784283648, 2846195712, 1351655592, 2829094992, 606348324, 11162880, 613566756, 608801316, 1352993360, 1342874960, 2863285316, 1717960704, 2778768800, 1352683680, 1764256040, 1152035396, 1717986816, 2856600644, 1420317864, 2508232064, 2526451200, 2824098984, 2157286784, 2853442580, 2526412800, 2863272980, 2689618080, 2695210400, 2516582400, 1082146944, 2846402984, 2863311428, 709513812 };
        static readonly byte[] anchor2 = { 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2, 15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15 };
        static readonly byte[] anchor3a = { 3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15, 8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3 };
        static readonly byte[] anchor3b = { 15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8, 15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8 };

        struct Bits
        {
            ulong lo, hi; public Bits(byte[] s, int o) { lo = BitConverter.ToUInt64(s, o); hi = BitConverter.ToUInt64(s, o + 8); }
            public int Take(int n) { if (n == 0) return 0; int v = (int)(lo & ((1UL << n) - 1)); lo = lo >> n | hi << (64 - n); hi >>= n; return v; }
        }

        public static byte[] Decode(byte[] s, int offset, int w, int h)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4; var d = new byte[w * h * 4];
            Parallel.For(0, bh, () => new int[24], (by, state, e) =>
            {
                var i1 = new int[16]; var i2 = new int[16];
                for (int bx = 0; bx < bw; bx++)
                {
                    int o = offset + (by * bw + bx) * 16, mode = 0; while (mode < 8 && (s[o] >> mode & 1) == 0) mode++; if (mode == 8) continue;
                    var m = modes[mode]; var b = new Bits(s, o); b.Take(mode + 1); int n = m[0], part = b.Take(m[1]), turn = b.Take(m[2]), swap = b.Take(m[3]), cb = m[4], ab = m[5];
                    for (int c = 0; c < 3; c++) for (int k = 0; k < n * 2; k++) e[k * 4 + c] = b.Take(cb); for (int k = 0; k < n * 2; k++) e[k * 4 + 3] = ab > 0 ? b.Take(ab) : 255;
                    int extra = 0; if (m[6] == 1) { extra = 1; for (int k = 0; k < n * 2; k++) { int p = b.Take(1); for (int c = 0; c < (ab > 0 ? 4 : 3); c++) e[k * 4 + c] = e[k * 4 + c] << 1 | p; } }
                    if (m[7] == 1) { extra = 1; for (int k = 0; k < n; k++) { int p = b.Take(1); for (int c = 0; c < 3; c++) { e[k * 8 + c] = e[k * 8 + c] << 1 | p; e[k * 8 + 4 + c] = e[k * 8 + 4 + c] << 1 | p; } } }
                    for (int k = 0; k < n * 2; k++) for (int c = 0; c < (ab > 0 ? 4 : 3); c++) { int bits = (c == 3 ? ab : cb) + extra, v = e[k * 4 + c] << (8 - bits); e[k * 4 + c] = v | v >> bits; }
                    int a1 = n == 2 ? anchor2[part] : n == 3 ? anchor3a[part] : 0, a2 = n == 3 ? anchor3b[part] : 0;
                    for (int i = 0; i < 16; i++) i1[i] = b.Take(i == 0 || n > 1 && i == a1 || n > 2 && i == a2 ? m[8] - 1 : m[8]); if (m[9] > 0) for (int i = 0; i < 16; i++) i2[i] = b.Take(i == 0 ? m[9] - 1 : m[9]);
                    for (int i = 0; i < 16; i++)
                    {
                        int x = bx * 4 + i % 4, y = by * 4 + i / 4; if (x >= w || y >= h) continue; int set = n == 1 ? 0 : n == 2 ? two[part] >> i & 1 : (int)(three[part] >> (2 * i)) & 3, q = set * 8;
                        int wc = weights[m[8]][i1[i]], wa = wc; if (m[9] > 0) { wa = weights[m[9]][i2[i]]; if (swap == 1) { int t = wc; wc = wa; wa = t; } }
                        int r = Mix(e[q], e[q + 4], wc), g = Mix(e[q + 1], e[q + 5], wc), l = Mix(e[q + 2], e[q + 6], wc), a = ab > 0 ? Mix(e[q + 3], e[q + 7], wa) : 255, z;
                        if (turn == 1) { z = a; a = r; r = z; } else if (turn == 2) { z = a; a = g; g = z; } else if (turn == 3) { z = a; a = l; l = z; }
                        int to = (y * w + x) * 4; d[to] = (byte)l; d[to + 1] = (byte)g; d[to + 2] = (byte)r; d[to + 3] = (byte)a;
                    }
                }
                return e;
            }, e => { });
            return d;
        }
        static int Mix(int a, int b, int q) { return ((64 - q) * a + q * b + 32) >> 6; }
    }
}
