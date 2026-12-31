using System;
using System.IO;
using System.Threading.Tasks;

namespace RumbleStudio
{
    /// <summary>
    /// Texturkompression für DXT1, DXT5 und BC5. Farbblöcke: Startwerte über die Hauptachse,
    /// dann kleinste Quadrate, zuletzt eine Nachbarschaftssuche im 565-Raster.
    /// </summary>
    static class BlockCodec
    {
        static readonly int[] five = new int[32], six = new int[64];
        static readonly byte[][] solid5, solid6;
        static readonly float[] share = { 1f, 0f, 2f / 3f, 1f / 3f };

        static BlockCodec()
        {
            for (int i = 0; i < 32; i++) five[i] = (i << 3) | (i >> 2);
            for (int i = 0; i < 64; i++) six[i] = (i << 2) | (i >> 4);
            solid5 = Solid(five); solid6 = Solid(six);
        }
        // Für einfarbige Blöcke: das Paar, dessen 2/3-Mischung den Zielwert am besten trifft.
        static byte[][] Solid(int[] ex)
        {
            var t = new byte[256][];
            for (int v = 0; v < 256; v++)
            {
                int best = int.MaxValue; var p = new byte[2];
                for (int a = 0; a < ex.Length; a++) for (int b = 0; b < ex.Length; b++)
                    { int e = Math.Abs((2 * ex[a] + ex[b]) / 3 - v) * 64 + Math.Abs(ex[a] - ex[b]) / 8; if (e < best) { best = e; p[0] = (byte)a; p[1] = (byte)b; } }
                t[v] = p;
            }
            return t;
        }

        public static int BlockSize(string format) { return format == "DXT1" ? 8 : 16; }

        public static byte[] Encode(byte[] bgra, int w, int h, string format)
        {
            if (format == "B8G8R8A8") return (byte[])bgra.Clone();
            if (format == "BC7") return Bc7.Encode(bgra, w, h);
            if (format != "DXT1" && format != "DXT5" && format != "BC5") throw new NotSupportedException(format);
            int bw = (w + 3) / 4, bh = (h + 3) / 4, size = BlockSize(format); var dst = new byte[bw * bh * size];
            Parallel.For(0, bh, () => new Worker(), (by, state, k) =>
            {
                for (int bx = 0; bx < bw; bx++)
                {
                    k.Load(bgra, w, h, bx * 4, by * 4); int o = (by * bw + bx) * size;
                    if (format == "DXT1") k.Color(dst, o);
                    else if (format == "DXT5") { k.Channel(3, dst, o); k.Color(dst, o + 8); }
                    else { k.Channel(2, dst, o); k.Channel(1, dst, o + 8); }
                }
                return k;
            }, k => { });
            return dst;
        }

        sealed class Worker
        {
            readonly int[][] px = { new int[16], new int[16], new int[16], new int[16] }; // B G R A
            readonly float[] weight = new float[16];
            readonly byte[] idx = new byte[16], bestIdx = new byte[16];
            readonly int[] cur = new int[6], best = new int[6];
            float bestErr;

            public void Load(byte[] s, int w, int h, int x0, int y0)
            {
                for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++)
                {
                    int i = (Math.Min(h - 1, y0 + y) * w + Math.Min(w - 1, x0 + x)) * 4, k = y * 4 + x;
                    px[0][k] = s[i]; px[1][k] = s[i + 1]; px[2][k] = s[i + 2]; px[3][k] = s[i + 3];
                    weight[k] = s[i + 3] == 255 ? 1f : 0.02f + s[i + 3] / 260f;
                }
            }

            // Fehler des Endpunktpaars e (r5 g6 b5 | r5 g6 b5); füllt idx.
            float Try(int[] e, float stop)
            {
                int r0 = five[e[0]], g0 = six[e[1]], b0 = five[e[2]], r1 = five[e[3]], g1 = six[e[4]], b1 = five[e[5]];
                int r2 = (2 * r0 + r1) / 3, g2 = (2 * g0 + g1) / 3, b2 = (2 * b0 + b1) / 3, r3 = (r0 + 2 * r1) / 3, g3 = (g0 + 2 * g1) / 3, b3 = (b0 + 2 * b1) / 3;
                float sum = 0; int[] B = px[0], G = px[1], R = px[2];
                for (int i = 0; i < 16; i++)
                {
                    int r = R[i], g = G[i], b = B[i], x, y, z;
                    x = r - r0; y = g - g0; z = b - b0; int d = x * x + y * y + z * z; byte n = 0;
                    x = r - r1; y = g - g1; z = b - b1; int t = x * x + y * y + z * z; if (t < d) { d = t; n = 1; }
                    x = r - r2; y = g - g2; z = b - b2; t = x * x + y * y + z * z; if (t < d) { d = t; n = 2; }
                    x = r - r3; y = g - g3; z = b - b3; t = x * x + y * y + z * z; if (t < d) { d = t; n = 3; }
                    idx[i] = n; sum += d * weight[i]; if (sum >= stop) return float.MaxValue;
                }
                return sum;
            }
            bool Take(int[] e)
            {
                float err = Try(e, bestErr); if (err >= bestErr) return false;
                bestErr = err; Array.Copy(e, best, 6); Buffer.BlockCopy(idx, 0, bestIdx, 0, 16); return true;
            }
            static int Q(float v, int max) { int q = (int)(v * max / 255f + 0.5f); return q < 0 ? 0 : q > max ? max : q; }
            void Set(float r0, float g0, float b0, float r1, float g1, float b1)
            { cur[0] = Q(r0, 31); cur[1] = Q(g0, 63); cur[2] = Q(b0, 31); cur[3] = Q(r1, 31); cur[4] = Q(g1, 63); cur[5] = Q(b1, 31); }

            // Bestmögliche Endpunkte zu einer festen Indexverteilung.
            bool Solve()
            {
                double aa = 0, bb = 0, ab = 0; double[] pa = new double[3], pb = new double[3];
                for (int i = 0; i < 16; i++)
                {
                    double w = weight[i], a = share[bestIdx[i]], b = 1 - a; aa += w * a * a; bb += w * b * b; ab += w * a * b;
                    for (int c = 0; c < 3; c++) { pa[c] += w * a * px[2 - c][i]; pb[c] += w * b * px[2 - c][i]; }
                }
                double det = aa * bb - ab * ab; if (Math.Abs(det) < 1e-6) return false;
                Set((float)((pa[0] * bb - pb[0] * ab) / det), (float)((pa[1] * bb - pb[1] * ab) / det), (float)((pa[2] * bb - pb[2] * ab) / det),
                    (float)((pb[0] * aa - pa[0] * ab) / det), (float)((pb[1] * aa - pa[1] * ab) / det), (float)((pb[2] * aa - pa[2] * ab) / det));
                return true;
            }

            public void Color(byte[] dst, int o)
            {
                int[] B = px[0], G = px[1], R = px[2]; bool flat = true;
                for (int i = 1; i < 16 && flat; i++) flat = B[i] == B[0] && G[i] == G[0] && R[i] == R[0];
                if (flat)
                {
                    var r = solid5[R[0]]; var g = solid6[G[0]]; var b = solid5[B[0]];
                    best[0] = r[0]; best[1] = g[0]; best[2] = b[0]; best[3] = r[1]; best[4] = g[1]; best[5] = b[1];
                    for (int i = 0; i < 16; i++) bestIdx[i] = 2;
                    Emit(dst, o); return;
                }
                float mr = 0, mg = 0, mb = 0, sw = 0;
                for (int i = 0; i < 16; i++) { float w = weight[i]; mr += R[i] * w; mg += G[i] * w; mb += B[i] * w; sw += w; }
                mr /= sw; mg /= sw; mb /= sw;
                float rr = 0, rg = 0, rb = 0, gg = 0, gb = 0, bb = 0;
                for (int i = 0; i < 16; i++) { float w = weight[i], r = R[i] - mr, g = G[i] - mg, b = B[i] - mb; rr += w * r * r; rg += w * r * g; rb += w * r * b; gg += w * g * g; gb += w * g * b; bb += w * b * b; }
                float ax = rr >= gg && rr >= bb ? rr : gg >= bb ? rg : rb, ay = rr >= gg && rr >= bb ? rg : gg >= bb ? gg : gb, az = rr >= gg && rr >= bb ? rb : gg >= bb ? gb : bb;
                for (int k = 0; k < 8; k++)
                {
                    float x = rr * ax + rg * ay + rb * az, y = rg * ax + gg * ay + gb * az, z = rb * ax + gb * ay + bb * az, m = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z)));
                    if (m < 1e-6f) break; ax = x / m; ay = y / m; az = z / m;
                }
                float len = (float)Math.Sqrt(ax * ax + ay * ay + az * az); if (len > 0) { ax /= len; ay /= len; az /= len; }
                float lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < 16; i++) { float t = (R[i] - mr) * ax + (G[i] - mg) * ay + (B[i] - mb) * az; if (t < lo) lo = t; if (t > hi) hi = t; }

                bestErr = float.MaxValue;
                for (int start = 0; start < 3; start++)
                {
                    float inset = (hi - lo) * (start == 0 ? 0 : start == 1 ? 0.0625f : 0.16f), h = hi - inset, l = lo + inset;
                    Set(mr + ax * h, mg + ay * h, mb + az * h, mr + ax * l, mg + ay * l, mb + az * l);
                    if (!Take(cur)) continue;
                    for (int k = 0; k < 6 && Solve(); k++) if (!Take(cur)) break;
                }
                // Nachbarschaft: einzelne Komponenten und beide Enden gemeinsam um eine Stufe verschieben.
                for (int pass = 0; pass < 6; pass++)
                {
                    bool better = false;
                    for (int c = 0; c < 9; c++) for (int s = -1; s <= 1; s += 2)
                    {
                        Array.Copy(best, cur, 6);
                        if (c < 6) { if (!Step(c, s)) continue; } else { if (!Step(c - 6, s) || !Step(c - 3, s)) continue; }
                        if (Take(cur)) better = true;
                    }
                    if (!better) break;
                    if (Solve()) Take(cur);
                }
                Emit(dst, o);
            }
            bool Step(int c, int s) { int v = cur[c] + s; if (v < 0 || v > (c % 3 == 1 ? 63 : 31)) return false; cur[c] = v; return true; }

            void Emit(byte[] dst, int o)
            {
                int a = best[0] << 11 | best[1] << 5 | best[2], b = best[3] << 11 | best[4] << 5 | best[5]; uint bits = 0; int flip = 0;
                if (a < b) { int t = a; a = b; b = t; flip = 1; }
                if (a != b) for (int i = 15; i >= 0; i--) bits = bits << 2 | (uint)(bestIdx[i] ^ flip);
                dst[o] = (byte)a; dst[o + 1] = (byte)(a >> 8); dst[o + 2] = (byte)b; dst[o + 3] = (byte)(b >> 8);
                dst[o + 4] = (byte)bits; dst[o + 5] = (byte)(bits >> 8); dst[o + 6] = (byte)(bits >> 16); dst[o + 7] = (byte)(bits >> 24);
            }

            readonly int[] ramp = new int[8]; readonly byte[] chanIdx = new byte[16], chanBest = new byte[16];
            int ChannelErr(int[] v, int a0, int a1, int stop)
            {
                Ramp(ramp, a0, a1); int sum = 0;
                for (int i = 0; i < 16; i++)
                {
                    int d = int.MaxValue; byte n = 0; for (byte k = 0; k < 8; k++) { int e = v[i] - ramp[k]; e *= e; if (e < d) { d = e; n = k; } }
                    chanIdx[i] = n; sum += d; if (sum >= stop) return int.MaxValue;
                }
                return sum;
            }
            public void Channel(int c, byte[] dst, int o)
            {
                var v = px[c]; int lo = 255, hi = 0, lo2 = 255, hi2 = 0;
                foreach (int x in v) { if (x < lo) lo = x; if (x > hi) hi = x; if (x > 0 && x < lo2) lo2 = x; if (x < 255 && x > hi2) hi2 = x; }
                int b0 = hi, b1 = lo, err = ChannelErr(v, hi, lo, int.MaxValue); Buffer.BlockCopy(chanIdx, 0, chanBest, 0, 16);
                if (err > 0)
                {
                    int span = Math.Min(6, (hi - lo) / 8 + 1);
                    for (int i = 0; i <= span; i++) for (int j = 0; j <= span; j++)
                        if (hi - i > lo + j) { int e = ChannelErr(v, hi - i, lo + j, err); if (e < err) { err = e; b0 = hi - i; b1 = lo + j; Buffer.BlockCopy(chanIdx, 0, chanBest, 0, 16); } }
                    if (lo2 <= hi2) { int e = ChannelErr(v, lo2, hi2, err); if (e < err) { err = e; b0 = lo2; b1 = hi2; Buffer.BlockCopy(chanIdx, 0, chanBest, 0, 16); } }
                }
                ulong bits = 0; for (int i = 15; i >= 0; i--) bits = bits << 3 | chanBest[i];
                dst[o] = (byte)b0; dst[o + 1] = (byte)b1; for (int i = 0; i < 6; i++) dst[o + 2 + i] = (byte)(bits >> (8 * i));
            }
        }

        static void Ramp(int[] r, int a0, int a1)
        {
            r[0] = a0; r[1] = a1;
            if (a0 > a1) for (int i = 1; i < 7; i++) r[i + 1] = ((7 - i) * a0 + i * a1) / 7;
            else { for (int i = 1; i < 5; i++) r[i + 1] = ((5 - i) * a0 + i * a1) / 5; r[6] = 0; r[7] = 255; }
        }

        /// <summary>Entpackt eine Textur. null heißt: BC7-Blöcke in einem Modus, den die App nicht liest.</summary>
        public static byte[] Decode(byte[] src, int offset, int w, int h, string format)
        {
            if (format == "BC7") return Bc7.Decode(src, offset, w, h);
            var d = new byte[w * h * 4];
            if (format == "B8G8R8A8") { Buffer.BlockCopy(src, offset, d, 0, d.Length); return d; }
            int bw = (w + 3) / 4, bh = (h + 3) / 4, size = BlockSize(format);
            Parallel.For(0, bh, by =>
            {
                var pal = new int[16]; var r0 = new int[8]; var r1 = new int[8];
                for (int bx = 0; bx < bw; bx++)
                {
                    int o = offset + (by * bw + bx) * size, co = format == "DXT5" ? o + 8 : o; ulong a0 = 0, a1 = 0; uint bits = 0;
                    if (format != "DXT1") { Ramp(r0, src[o], src[o + 1]); a0 = Six(src, o + 2); }
                    if (format == "BC5") { Ramp(r1, src[o + 8], src[o + 9]); a1 = Six(src, o + 10); }
                    else { Palette(pal, src[co] | src[co + 1] << 8, src[co + 2] | src[co + 3] << 8, format == "DXT1"); bits = BitConverter.ToUInt32(src, co + 4); }
                    for (int i = 0; i < 16; i++)
                    {
                        int x = bx * 4 + i % 4, y = by * 4 + i / 4; if (x >= w || y >= h) continue; int p = (y * w + x) * 4;
                        if (format == "BC5") { d[p] = 255; d[p + 1] = (byte)r1[(int)(a1 >> (3 * i)) & 7]; d[p + 2] = (byte)r0[(int)(a0 >> (3 * i)) & 7]; d[p + 3] = 255; continue; }
                        int k = (int)(bits >> (2 * i) & 3) * 4; d[p] = (byte)pal[k]; d[p + 1] = (byte)pal[k + 1]; d[p + 2] = (byte)pal[k + 2];
                        d[p + 3] = format == "DXT5" ? (byte)r0[(int)(a0 >> (3 * i)) & 7] : (byte)pal[k + 3];
                    }
                }
            });
            return d;
        }
        static ulong Six(byte[] s, int o) { ulong v = 0; for (int i = 5; i >= 0; i--) v = v << 8 | s[o + i]; return v; }
        static void Palette(int[] p, int a, int b, bool dxt1)
        {
            p[0] = five[a & 31]; p[1] = six[a >> 5 & 63]; p[2] = five[a >> 11]; p[4] = five[b & 31]; p[5] = six[b >> 5 & 63]; p[6] = five[b >> 11]; p[3] = p[7] = p[11] = p[15] = 255;
            for (int c = 0; c < 3; c++)
                if (a > b || !dxt1) { p[8 + c] = (2 * p[c] + p[4 + c]) / 3; p[12 + c] = (p[c] + 2 * p[4 + c]) / 3; }
                else { p[8 + c] = (p[c] + p[4 + c]) / 2; p[12 + c] = 0; p[15] = 0; }
        }

        /// <summary>Halbiert eine quadratische Textur in linearem Licht, nach Alpha gewichtet.</summary>
        public static byte[] Half(byte[] s, int w, int h)
        {
            int dw = Math.Max(1, w / 2), dh = Math.Max(1, h / 2); var d = new byte[dw * dh * 4];
            Parallel.For(0, dh, y =>
            {
                for (int x = 0; x < dw; x++)
                {
                    float b = 0, g = 0, r = 0, a = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int i = (Math.Min(h - 1, y * 2 + k / 2) * w + Math.Min(w - 1, x * 2 + k % 2)) * 4; float q = s[i + 3] / 255f;
                        b += Pixels.ToLinear[s[i]] * q; g += Pixels.ToLinear[s[i + 1]] * q; r += Pixels.ToLinear[s[i + 2]] * q; a += q;
                    }
                    int o = (y * dw + x) * 4; if (a > 0) { d[o] = Pixels.FromLinear(b / a); d[o + 1] = Pixels.FromLinear(g / a); d[o + 2] = Pixels.FromLinear(r / a); }
                    d[o + 3] = (byte)(a * 255 / 4 + 0.5f);
                }
            });
            return d;
        }
    }
}
