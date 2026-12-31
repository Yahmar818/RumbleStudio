using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Windows.AI.MachineLearning;
using Windows.Storage.Streams;

namespace RumbleStudio
{
    /// <summary>
    /// Schneidet die Figur aus einem Bild aus. Der Erkenner (U²-Net, kleine Fassung) steckt in der App und läuft nur auf diesem PC.
    /// Er liefert eine grobe Maske mit 320 × 320 Punkten, für Icons reicht das gut.
    /// </summary>
    static class Cutout
    {
        const int Side = 320, Longest = 2048; static LearningModelSession session; static readonly object gate = new object();

        /// <summary>Neues Bild mit durchsichtigem Hintergrund oder null, wenn sich keine klare Figur findet.</summary>
        public static ImageAsset Run(ImageAsset a)
        {
            int w, h; var px = Bitmaps.Bytes(a, 1600, new Adjust(), out w, out h); var mask = Mask(px, w, h); if (!Clear(mask)) return null;
            double s = Math.Min(1, (double)Longest / Math.Max(a.W, a.H)); int fw = Math.Max(1, (int)Math.Round(a.W * s)), fh = Math.Max(1, (int)Math.Round(a.H * s)); var full = Pixels.Resize(a.Decode(), a.W, a.H, fw, fh); if (ReferenceEquals(full, a.Raw)) full = (byte[])full.Clone();
            var m = new byte[Side * Side * 4]; for (int i = 0; i < mask.Length; i++) { m[i * 4] = m[i * 4 + 1] = m[i * 4 + 2] = 255; m[i * 4 + 3] = (byte)(255 * Hard(mask[i]) + 0.5f); } var big = Pixels.Resize(m, Side, Side, fw, fh); var o = (byte[])full.Clone(); for (int i = 3; i < o.Length; i += 4) o[i] = (byte)(o[i] * big[i] / 255);
            string name = Path.GetFileNameWithoutExtension(a.Name) + ".png"; return ImageAsset.FromBytes(name, Clip.Png(o, fw, fh));
        }
        static float Hard(float v) { return Math.Max(0, Math.Min(1, (v - 0.1f) / 0.8f)); }
        /// <summary>Hat das Bild schon einen durchsichtigen Hintergrund?</summary>
        public static bool Already(ImageAsset a) { int w, h; var px = Bitmaps.Bytes(a, 160, new Adjust(), out w, out h); int open = 0; for (int i = 3; i < px.Length; i += 4) if (px[i] < 128) open++; return open > px.Length / 4 * 0.03; }
        /// <summary>Klar ist eine Maske, wenn sie weder fast leer noch fast voll ist und sich bei den meisten Punkten festlegt.</summary>
        static bool Clear(float[] m) { double on = 0, half = 0; foreach (float v in m) { if (v > 0.85f) on++; else if (v > 0.15f) half++; } double all = on + half; return on > m.Length * 0.04 && all < m.Length * 0.97 && half < all * 0.3; }

        /// <summary>Wert je Punkt von 0 (Hintergrund) bis 1 (Figur).</summary>
        public static float[] Mask(byte[] px, int w, int h)
        {
            var q = Pixels.Resize(px, w, h, Side, Side); int n = Side * Side; var v = new float[3 * n]; float top = 1; for (int i = 0; i < q.Length; i++) if (i % 4 != 3) top = Math.Max(top, q[i]); float[] mean = { 0.485f, 0.456f, 0.406f }, spread = { 0.229f, 0.224f, 0.225f };
            for (int i = 0; i < n; i++) for (int c = 0; c < 3; c++) v[c * n + i] = (q[i * 4 + 2 - c] / top - mean[c]) / spread[c];
            try
            {
                lock (gate)
                {
                    if (session == null) session = Load(); var b = new LearningModelBinding(session); b.Bind(session.Model.InputFeatures[0].Name, TensorFloat.CreateFromArray(new long[] { 1, 3, Side, Side }, v)); var r = ((TensorFloat)session.Evaluate(b, "").Outputs[session.Model.OutputFeatures[0].Name]).GetAsVectorView().ToArray();
                    float lo = r.Min(), hi = r.Max(); if (r.Length != n || float.IsNaN(hi) || hi < 0.3f) return new float[n]; for (int i = 0; i < n; i++) r[i] = (r[i] - lo) / (hi - lo); return r;
                }
            }
            catch (Exception e) { throw new InvalidDataException(L.T("Das Ausschneiden startet auf diesem Windows nicht.") + " (" + e.Message.Trim() + ")", e); }
        }
        static LearningModelSession Load()
        {
            byte[] b; using (var r = Assembly.GetExecutingAssembly().GetManifestResourceStream("cutout")) using (var m = new MemoryStream()) { r.CopyTo(m); b = m.ToArray(); }
            var mem = new InMemoryRandomAccessStream(); var w = new DataWriter(mem); w.WriteBytes(b); var op = w.StoreAsync(); while (op.Status == Windows.Foundation.AsyncStatus.Started) Thread.Sleep(1); op.GetResults(); w.DetachStream();
            return new LearningModelSession(LearningModel.LoadFromStream(RandomAccessStreamReference.CreateFromStream(mem)), new LearningModelDevice(LearningModelDeviceKind.Cpu));
        }
    }

    sealed partial class MainWindow
    {
        /// <summary>Ersetzt das Bild der Ebene durch die ausgeschnittene Figur. Rückgängig holt das alte zurück.</summary>
        public async void CutBackground()
        {
            var slot = Slot; var l = Stage.Current; if (slot == null || l == null || l.Image == null || l.Film != null || busy) return; int id = l.Id; var from = l.Image; if (Cutout.Already(from)) { ShowToast(L.T("Der Hintergrund ist schon durchsichtig.")); return; } busy = true; ShowToast(L.T("Hintergrund wird entfernt …"), false);
            try
            {
                bool blocked = false; var made = await System.Threading.Tasks.Task.Run(() => { var x = Cutout.Run(from); blocked = x != null && Filter.Blocks(x); return x; }); HideToast(); if (made == null) { ShowToast(L.T("Hier ist keine klare Figur zu erkennen. Am besten klappt es mit einer einzelnen Figur vor ruhigem Hintergrund.")); return; } if (blocked) { BlockedSheet(Filter.Message); return; }
                var m = Doc.Get(slot.Id); var now = m == null ? null : m.Find(id); if (now == null || now.Image != from) return; Doc.Change(L.T("Hintergrund entfernen"), new[] { slot.Id }, () => { var x = Doc.Get(slot.Id).Find(id); x.Image = made; x.Name = made.Name; }); ShowToast(L.T("Hintergrund entfernt."), true, true);
            }
            catch (InvalidDataException e) { HideToast(); ShowToast(e.Message); }
            finally { busy = false; }
        }
    }
}
