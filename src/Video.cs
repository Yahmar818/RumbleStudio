using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace RumbleStudio
{
    /// <summary>Die Teile von Media Foundation, die RumbleStudio braucht. Das steckt in Windows, es muss nichts installiert werden.</summary>
    static class Mf
    {
        [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] public static extern int MFCreateAttributes(out Attributes a, int size);
        [DllImport("mfplat.dll")] public static extern int MFCreateMediaType([MarshalAs(UnmanagedType.IUnknown)] out object t);
        [DllImport("mfplat.dll")] public static extern int MFCreateSample(out Sample s);
        [DllImport("mfplat.dll")] public static extern int MFCreateMemoryBuffer(int size, out Buffer b);
        [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] public static extern int MFCreateSourceReaderFromURL(string url, Attributes a, out Reader r);
        static bool ready; static readonly object gate = new object();
        public static void Start() { lock (gate) { if (ready) return; Check(MFStartup(0x20070, 1)); ready = true; } }
        public static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface Attributes
        {
            void a0(); void a1(); void a2(); void a3(); [PreserveSig] int GetUINT32(ref Guid k, out int v); [PreserveSig] int GetUINT64(ref Guid k, out long v); void a6(); [PreserveSig] int GetGUID(ref Guid k, out Guid v); void a8(); void a9(); void a10(); void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17();
            void SetUINT32(ref Guid k, int v); void SetUINT64(ref Guid k, long v); void a20(); void SetGUID(ref Guid k, ref Guid v); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29();
        }
        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface Sample
        {
            void a0(); void a1(); void a2(); void a3(); void a4(); void a5(); void a6(); void a7(); void a8(); void a9(); void a10(); void a11(); void a12(); void a13(); void a14(); void a15(); void a16(); void a17(); void a18(); void a19(); void a20(); void a21(); void a22(); void a23(); void a24(); void a25(); void a26(); void a27(); void a28(); void a29();
            void s0(); void s1(); void GetSampleTime(out long t); void SetSampleTime(long t); void s4(); void SetSampleDuration(long t); void s6(); void s7(); void ConvertToContiguousBuffer(out Buffer b); void AddBuffer(Buffer b); void s10(); void s11(); void s12(); void s13();
        }
        [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface Buffer { void Lock(out IntPtr p, out int max, out int size); void Unlock(); void GetCurrentLength(out int n); void SetCurrentLength(int n); void GetMaxLength(out int n); }
        [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface Reader
        {
            void r0(); void SetStreamSelection(int s, bool on); [PreserveSig] int GetNativeMediaType(int s, int i, [MarshalAs(UnmanagedType.IUnknown)] out object t); void GetCurrentMediaType(int s, [MarshalAs(UnmanagedType.IUnknown)] out object t);
            [PreserveSig] int SetCurrentMediaType(int s, IntPtr zero, [MarshalAs(UnmanagedType.IUnknown)] object t); void SetCurrentPosition(ref Guid format, ref PropVariant at); [PreserveSig] int ReadSample(int s, int flags, out int actual, out int state, out long time, out Sample sample); void r7(); void r8(); [PreserveSig] int GetPresentationAttribute(int s, ref Guid k, out PropVariant v);
        }
        [ComImport, Guid("bf94c121-5b05-4e6f-8000-ba598961414d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface Transform
        {
            void t0(); void t1(); void t2(); void t3(); void GetOutputStreamInfo(int id, out StreamInfo i); void t5(); void t6(); void t7(); void t8(); void t9(); void t10(); void t11(); void SetInputType(int id, [MarshalAs(UnmanagedType.IUnknown)] object t, int flags); void SetOutputType(int id, [MarshalAs(UnmanagedType.IUnknown)] object t, int flags);
            void t14(); void t15(); void t16(); void t17(); void t18(); void t19(); void ProcessMessage(int m, IntPtr p); [PreserveSig] int ProcessInput(int id, Sample s, int flags); [PreserveSig] int ProcessOutput(int flags, int n, [In, Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] OutputData[] d, out int state);
        }
        [ComImport, Guid("901db4c7-31ce-41a2-85dc-8fa0bf41b8da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface Codec { void c0(); void c1(); void c2(); void c3(); void c4(); void c5(); [PreserveSig] int SetValue(ref Guid k, ref object v); }
        [StructLayout(LayoutKind.Sequential)] public struct StreamInfo { public int Flags, Size, Align; }
        [StructLayout(LayoutKind.Sequential)] public struct OutputData { public int Id; public IntPtr Sample; public int State; public IntPtr Events; }
        [StructLayout(LayoutKind.Explicit, Size = 24)] public struct PropVariant { [FieldOffset(0)] public short Type; [FieldOffset(8)] public long Value; }

        static Guid Media(uint four) { return new Guid((int)four, 0, 0x10, 0x80, 0, 0, 0xaa, 0, 0x38, 0x9b, 0x71); }
        public static readonly Guid Video = Media(0x73646976), Audio = Media(0x73647561), Rgb32 = Media(22), Nv12 = Media(0x3231564E), H264 = Media(0x34363248), Pcm = Media(1);
        public static Guid Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"), Aspect = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Interlace = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), Rotation = new Guid("c380465d-2271-428c-9b83-ecea3b4a85c1"), Stride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"), Bitrate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), Profile = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036"), Level = new Guid("96f66574-11c5-4015-8666-bff516436da7"),
            Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), Rate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), Block = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d"), PerSecond = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731"), Duration = new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a"), Advanced = new Guid("0f81da2c-b537-4672-a8b2-a681b17307a3"), Matrix = new Guid("3e23d450-2c75-4d25-a00e-b91670d12327"), Range = new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11"),
            Mode = new Guid("1c0608e9-370c-4710-8a58-cb6181c42423"), Mean = new Guid("f7222374-2144-4815-b550-a37f8e12ee52"), Peak = new Guid("9651eae4-39b9-4ebf-85ef-d7f444ec7465"), Gop = new Guid("95f31b26-95a4-41aa-9303-246a7fc6eef1"), BPictures = new Guid("8d390aac-dc5c-4200-b57f-814d04babab2");
        public static Attributes Type(Guid major, Guid sub) { object o; Check(MFCreateMediaType(out o)); var t = (Attributes)o; t.SetGUID(ref Major, ref major); t.SetGUID(ref Subtype, ref sub); return t; }
        public static int Int(Attributes a, ref Guid k, int def) { int v; return a.GetUINT32(ref k, out v) < 0 ? def : v; }
        public static bool Pair(Attributes a, ref Guid k, out int hi, out int lo) { long v; if (a.GetUINT64(ref k, out v) < 0) { hi = lo = 0; return false; } hi = (int)(v >> 32); lo = (int)v; return true; }
        public static long Two(int hi, int lo) { return (long)hi << 32 | (uint)lo; }
        public static byte[] Bytes(Sample s) { Buffer b; s.ConvertToContiguousBuffer(out b); IntPtr p; int max, n; b.Lock(out p, out max, out n); try { var d = new byte[n]; Marshal.Copy(p, d, 0, n); return d; } finally { b.Unlock(); Marshal.ReleaseComObject(b); } }
        public static Sample Make(byte[] d, int n, long time, long length)
        {
            Buffer b; Check(MFCreateMemoryBuffer(n, out b)); IntPtr p; int max, cur; b.Lock(out p, out max, out cur); if (d != null) Marshal.Copy(d, 0, p, n); b.Unlock(); b.SetCurrentLength(d == null ? 0 : n); Sample s; Check(MFCreateSample(out s)); s.AddBuffer(b); s.SetSampleTime(time); s.SetSampleDuration(length); Marshal.ReleaseComObject(b); return s;
        }
    }

    /// <summary>Ein Video oder ein bewegtes GIF auf der Platte. Zeiten in Sekunden.</summary>
    sealed class Clip
    {
        public const double MaxLength = 60, MinLength = 1; static readonly string[] kinds = { ".mp4", ".m4v", ".mov", ".webm", ".mkv", ".avi", ".wmv", ".gif" };
        public static string[] Kinds { get { return kinds; } }
        public string Path, Id; public int W, H, RateN, RateD; public double Length; public bool HasSound, IsGif; int turn, codedW, codedH; bool turned, wild; double zero; List<Tuple<double, byte[]>> gif;
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
        public static bool Maybe(string path) { return kinds.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant()); }
        /// <summary>GIFs mit nur einem Bild sind normale Bilder.</summary>
        public static bool Moves(string path)
        {
            if (!Maybe(path)) return false; if (System.IO.Path.GetExtension(path).ToLowerInvariant() != ".gif") return true;
            try { using (var s = File.OpenRead(path)) return BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames.Count > 1; } catch (Exception) { return false; }
        }

        public static Clip Open(string path)
        {
            var c = new Clip { Path = path }; var info = new FileInfo(path); if (!info.Exists) throw new InvalidDataException(L.F("Das Video „{0}“ ist nicht mehr da. Leg es wieder an seinen Platz oder zieh es neu herein.", c.Name));
            try { if (System.IO.Path.GetExtension(path).ToLowerInvariant() == ".gif") c.OpenGif(); else c.OpenVideo(); }
            catch (InvalidDataException) { throw; }
            catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException) throw; throw new InvalidDataException(e is DllNotFoundException ? L.T("Auf diesem Windows fehlt das „Media Feature Pack“. Ohne das kann RumbleStudio keine Videos lesen.") : L.F("Windows kann „{0}“ nicht lesen. Am besten klappt ein normales MP4 (H.264).", c.Name), e); }
            if (c.W < 16 || c.H < 16 || (long)c.W * c.H > 4100L * 4100) throw new InvalidDataException(L.F("„{0}“ ist zu groß oder zu klein. Bis 4K geht alles.", c.Name)); if (c.Length < 0.2) throw new InvalidDataException(L.F("„{0}“ ist zu kurz.", c.Name));
            c.Id = "film:" + BitConverter.ToString(PakWriter.Sha(System.Text.Encoding.UTF8.GetBytes(Mark(path)))).Replace("-", "").ToLowerInvariant(); return c;
        }
        /// <summary>Erkennt, ob es noch dieselbe Datei ist: Größe und Stücke vom Anfang, aus der Mitte und vom Ende.</summary>
        static string Mark(string path)
        {
            using (var s = File.OpenRead(path)) { var b = new byte[1 << 18]; var all = s.Length + ""; foreach (long at in new[] { 0, s.Length / 3, s.Length * 2 / 3, Math.Max(0, s.Length - b.Length) }) { s.Position = at; int n = 0, k; while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k; all += BitConverter.ToString(PakWriter.Sha(b.Take(n).ToArray())); } return all; }
        }

        // ---------- Video ----------
        const int FirstVideo = -4, FirstAudio = -3, All = -2, Source = -1;
        Mf.Reader Read(bool picture)
        {
            Mf.Start(); Mf.Attributes a; Mf.Check(Mf.MFCreateAttributes(out a, 1)); if (picture) a.SetUINT32(ref Mf.Advanced, 1); Mf.Reader r; Mf.Check(Mf.MFCreateSourceReaderFromURL(Path, a, out r)); r.SetStreamSelection(All, false); return r;
        }
        void OpenVideo()
        {
            var r = Read(true);
            try
            {
                object o; if (r.GetNativeMediaType(FirstVideo, 0, out o) < 0) throw new InvalidDataException(L.F("In „{0}“ ist kein Bild.", Name)); var t = (Mf.Attributes)o; if (!Mf.Pair(t, ref Mf.FrameSize, out codedW, out codedH)) throw new InvalidDataException(L.F("In „{0}“ ist kein Bild.", Name));
                if (!Mf.Pair(t, ref Mf.FrameRate, out RateN, out RateD) || RateD <= 0 || RateN <= 0) { RateN = 30; RateD = 1; } int px, py; if (!Mf.Pair(t, ref Mf.Aspect, out px, out py) || px <= 0 || py <= 0) px = py = 1; turn = Mf.Int(t, ref Mf.Rotation, 0) / 90 % 4;
                Mf.PropVariant v; if (r.GetPresentationAttribute(Source, ref Mf.Duration, out v) >= 0) Length = v.Value / 1e7; W = Math.Max(2, (int)Math.Round((double)codedW * px / py / 2) * 2); H = codedH; HasSound = r.GetNativeMediaType(FirstAudio, 0, out o) >= 0;
                if (turn % 2 == 1) { int x = W; W = H; H = x; } wild = !new[] { ".mp4", ".m4v", ".mov" }.Contains(System.IO.Path.GetExtension(Path).ToLowerInvariant()); Pixels32(r);
                // Manche Videos fangen laut Windows erst nach ein paar Bildern an. Sonst liefe das Bild dem Ton hinterher.
                int n, state; long time = 0; Mf.Sample s = null; for (int i = 0; i < 200 && s == null; i++) { Mf.Check(r.ReadSample(FirstVideo, 0, out n, out state, out time, out s)); if ((state & 3) != 0) break; } if (s == null) throw new InvalidDataException(L.F("In „{0}“ ist kein Bild.", Name)); Marshal.ReleaseComObject(s); if (time > 0 && time < 3000000) zero = time / 1e7;
            }
            finally { Marshal.FinalReleaseComObject(r); }
        }
        /// <summary>Lässt Windows in RGB umrechnen und liefert den Zeilenabstand.</summary>
        int Pixels32(Mf.Reader r)
        {
            r.SetStreamSelection(FirstVideo, true); var want = Mf.Type(Mf.Video, Mf.Rgb32); want.SetUINT64(ref Mf.FrameSize, Mf.Two(W, H)); want.SetUINT64(ref Mf.Aspect, Mf.Two(1, 1)); if (wild) want.SetUINT64(ref Mf.FrameRate, Mf.Two(60, 1)); want.SetUINT32(ref Mf.Rotation, 0); if (r.SetCurrentMediaType(FirstVideo, IntPtr.Zero, want) >= 0) turned = true; else Mf.Check(r.SetCurrentMediaType(FirstVideo, IntPtr.Zero, Mf.Type(Mf.Video, Mf.Rgb32)));
            object o; r.GetCurrentMediaType(FirstVideo, out o); var t = (Mf.Attributes)o; int w, h; if (Mf.Pair(t, ref Mf.FrameSize, out w, out h)) { codedW = w; codedH = h; } return Mf.Int(t, ref Mf.Stride, codedW * 4);
        }
        /// <summary>Alle Bilder von start bis end der Reihe nach, mit ihrer Zeit. Aufrecht, in BGRA.</summary>
        public IEnumerable<Tuple<double, byte[]>> Raw(double start, double end)
        {
            if (IsGif) { for (int i = 0; i < gif.Count; i++) { double until = i + 1 < gif.Count ? gif[i + 1].Item1 : Length; if (until > start && gif[i].Item1 < end) yield return Tuple.Create(gif[i].Item1, Gif(i)); } yield break; }
            var r = Read(true);
            try
            {
                int stride = Pixels32(r); if (start > 0) { var fmt = Guid.Empty; var at = new Mf.PropVariant { Type = 20, Value = (long)(Math.Max(0, start + zero - 0.05) * 1e7) }; r.SetCurrentPosition(ref fmt, ref at); }
                double held = -1; byte[] keep = null;
                while (true)
                {
                    int n, state; long time; Mf.Sample s; Mf.Check(r.ReadSample(FirstVideo, 0, out n, out state, out time, out s)); if ((state & 1) != 0) throw new IOException(L.T("Das Video ist beschädigt.")); if ((state & 32) != 0) { stride = Current(r); }
                    if (s == null) { if ((state & 2) != 0) break; continue; } double sec = time / 1e7 - zero; byte[] d = null; try { d = Mf.Bytes(s); } finally { Marshal.ReleaseComObject(s); }
                    if (sec >= end) break; if (sec <= start) { held = sec; keep = d; continue; } if (keep != null) { yield return Tuple.Create(held, Upright(keep, stride)); keep = null; } yield return Tuple.Create(sec, Upright(d, stride));
                }
                if (keep != null) yield return Tuple.Create(held, Upright(keep, stride));
            }
            finally { Marshal.FinalReleaseComObject(r); }
        }
        int Current(Mf.Reader r) { object o; r.GetCurrentMediaType(FirstVideo, out o); var t = (Mf.Attributes)o; int w, h; if (Mf.Pair(t, ref Mf.FrameSize, out w, out h)) { codedW = w; codedH = h; } return Mf.Int(t, ref Mf.Stride, codedW * 4); }
        byte[] Upright(byte[] s, int stride)
        {
            int w = codedW, h = codedH, line = w * 4, step = Math.Abs(stride); var d = new byte[line * h]; for (int y = 0; y < h; y++) System.Buffer.BlockCopy(s, (stride < 0 ? h - 1 - y : y) * step, d, y * line, line); for (int i = 3; i < d.Length; i += 4) d[i] = 255;
            if (!turned) d = Pixels.Orient(d, w, h, turn, false); if (!turned && turn % 2 == 1) { int t = w; w = h; h = t; } return w == W && h == H ? d : Pixels.Resize(d, w, h, W, H);
        }
        // ---------- Fester Takt ----------
        // Bild k gehört immer zur Zeit k / Takt ab Dateianfang, egal wo der Ausschnitt beginnt.
        public int Frames { get { int n, d; Pace(out n, out d); return Math.Max(1, (int)Math.Floor(Length * n / d + 0.01)); } }
        public int Frame(double seconds) { int n, d; Pace(out n, out d); return (int)Math.Round(seconds * n / d); }
        public double Time(int frame) { int n, d; Pace(out n, out d); return (double)frame * d / n; }
        /// <summary>Kürzer als eine Sekunde geht nicht, außer die Datei selbst ist kürzer.</summary>
        public int Least { get { return Math.Min(Frames, Frame(MinLength)); } }
        /// <summary>Bilder von from bis vor to. Ändert sich nichts, kommt dasselbe Feld noch einmal.</summary>
        public IEnumerable<byte[]> Steady(int from, int to)
        {
            int k = from; byte[] now = null; if (to <= from) yield break; foreach (var f in Raw(Time(from) + 0.004, Time(to - 1) + 0.005)) { while (now != null && k < to && Time(k) + 0.004 < f.Item1) { yield return now; k++; } now = f.Item2; } if (now == null) throw new InvalidDataException(L.T("Das Video ist beschädigt.")); while (k < to) { yield return now; k++; }
        }
        // ---------- Standbilder für den Editor ----------
        readonly System.Collections.Concurrent.ConcurrentDictionary<int, ImageAsset> stills = new System.Collections.Concurrent.ConcurrentDictionary<int, ImageAsset>(); int wanted = -1, busy; ImageAsset shown; public static event Action StillReady;
        /// <summary>Lädt ein Standbild und prüft es. Gesperrte Bilder erscheinen als graue Fläche.</summary>
        public ImageAsset Grab(int k)
        {
            ImageAsset a; if (stills.TryGetValue(k, out a)) return a; byte[] px = null; foreach (var x in Steady(k, k + 1)) px = x; var state = FilmGuard.States(this); if (k < state.Length && state[k] == FilmGuard.Open) state[k] = (byte)(1 + Filter.Judge(px, W, H));
            if (k >= state.Length || state[k] != FilmGuard.Fine) { px = new byte[W * H * 4]; for (int i = 0; i < px.Length; i++) px[i] = (byte)(i % 4 == 3 ? 255 : 70); } a = ImageAsset.FromBytes(Name, Png(px, W, H)); if (stills.Count > 80) stills.Clear(); return stills[k] = a;
        }
        /// <summary>Standbild, sofern schon da. Sonst wird es im Hintergrund geholt und so lange das vorige gezeigt.</summary>
        public ImageAsset Still(int k)
        {
            ImageAsset a; if (stills.TryGetValue(k, out a)) return shown = a; wanted = k; if (System.Threading.Interlocked.Exchange(ref busy, 1) == 0) Task.Run(() => { try { int n; do { n = wanted; Grab(n); } while (n != wanted); } catch (Exception) { } finally { busy = 0; } if (StillReady != null) StillReady(); }); return shown;
        }
        /// <summary>Bild zu einer Zeit, für Vorschau und Editor.</summary>
        public byte[] At(double time) { byte[] last = null; foreach (var f in Raw(Math.Max(0, Math.Min(time, Length - 0.05)), Length + 1)) { last = f.Item2; break; } if (last == null) throw new InvalidDataException(L.T("Das Video ist beschädigt.")); return last; }
        /// <summary>Bilder in festem Takt. Fehlt eines, wiederholt sich das vorige.</summary>
        public IEnumerable<byte[]> Steady(double start, double end, int rateN, int rateD)
        {
            int total = Count(start, end, rateN, rateD), done = 0; byte[] now = null; foreach (var f in Raw(start, end)) { double t = f.Item1 - start; while (now != null && done < total && (double)done * rateD / rateN < t - 0.004) { yield return now; done++; } now = f.Item2; } if (now == null) throw new InvalidDataException(L.T("Das Video ist beschädigt.")); while (done < total) { yield return now; done++; }
        }
        public static int Count(double start, double end, int rateN, int rateD) { return Math.Max(1, (int)Math.Round((end - start) * rateN / rateD)); }
        /// <summary>Bildtakt in der Mod: der des Videos, höchstens 30 je Sekunde.</summary>
        public void Pace(out int n, out int d) { double f = (double)RateN / RateD; n = RateN; d = RateD; if (IsGif || f < 20 || f > 61) { n = 30; d = 1; } else if (f > 31) { if (f > 45) d *= 2; else { n = 30; d = 1; } } }

        /// <summary>Ton als 48 kHz Stereo, genau so lang wie der Ausschnitt.</summary>
        public short[] Sound(double start, double end)
        {
            int want = (int)Math.Round((end - start) * 48000); var all = new short[want * 2]; if (!HasSound) return all; var r = Read(false); bool any = false;
            try
            {
                r.SetStreamSelection(FirstAudio, true); var t = Mf.Type(Mf.Audio, Mf.Pcm); t.SetUINT32(ref Mf.Channels, 2); t.SetUINT32(ref Mf.Rate, 48000); t.SetUINT32(ref Mf.Bits, 16); t.SetUINT32(ref Mf.Block, 4); t.SetUINT32(ref Mf.PerSecond, 192000);
                if (r.SetCurrentMediaType(FirstAudio, IntPtr.Zero, t) < 0) throw new InvalidDataException(L.T("Windows kann den Ton dieses Videos nicht lesen. Schalte den Ton aus, dann geht es.")); if (start > 0.5) { var fmt = Guid.Empty; var at = new Mf.PropVariant { Type = 20, Value = (long)((start - 0.5) * 1e7) }; r.SetCurrentPosition(ref fmt, ref at); }
                while (true)
                {
                    int n, state; long time; Mf.Sample s; Mf.Check(r.ReadSample(FirstAudio, 0, out n, out state, out time, out s)); if (s == null) { if ((state & 3) != 0) break; continue; } byte[] d; try { d = Mf.Bytes(s); } finally { Marshal.ReleaseComObject(s); }
                    long at = (long)Math.Round((time / 1e7 - start) * 48000); if (at >= want) break; int skip = (int)Math.Max(0, -at), len = Math.Min(d.Length / 4 - skip, (int)(want - Math.Max(0, at))); if (len > 0) { System.Buffer.BlockCopy(d, skip * 4, all, (int)Math.Max(0, at) * 4, len * 4); any = true; }
                }
            }
            finally { Marshal.FinalReleaseComObject(r); }
            if (any) Soft(all); return all;
        }
        /// <summary>Ein Hundertstel Ein- und Ausblenden, damit es beim Neustart des Videos nicht knackt.</summary>
        static void Soft(short[] s) { int n = s.Length / 2, k = Math.Min(480, n / 2); for (int i = 0; i < k; i++) for (int c = 0; c < 2; c++) { s[i * 2 + c] = (short)(s[i * 2 + c] * i / k); int j = (n - 1 - i) * 2 + c; s[j] = (short)(s[j] * i / k); } }

        // ---------- GIF ----------
        static int Query(BitmapMetadata m, string q, int def) { try { var v = m == null ? null : m.GetQuery(q); return v == null ? def : Convert.ToInt32(v); } catch (Exception) { return def; } }
        /// <summary>Setzt die Teilbilder zusammen. Gemerkt wird jedes fertige Bild als PNG, damit lange GIFs nicht den Speicher füllen.</summary>
        void OpenGif()
        {
            IsGif = true; RateN = 30; RateD = 1; gif = new List<Tuple<double, byte[]>>(); if (new FileInfo(Path).Length > ImageAsset.MaxBytes) throw new InvalidDataException(L.T("„") + Name + L.T("“ ist größer als 96 MB."));
            using (var file = new MemoryStream(File.ReadAllBytes(Path)))
            {
                var dec = new GifBitmapDecoder(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand); W = Query(dec.Metadata, "/logscrdesc/Width", dec.Frames[0].PixelWidth); H = Query(dec.Metadata, "/logscrdesc/Height", dec.Frames[0].PixelHeight); if (W < 1 || H < 1 || (long)W * H > 4100L * 4100) return; var canvas = new byte[W * H * 4]; byte[] back = null; double t = 0;
                foreach (var f in dec.Frames)
                {
                    var m = f.Metadata as BitmapMetadata; int x0 = Query(m, "/imgdesc/Left", 0), y0 = Query(m, "/imgdesc/Top", 0), delay = Query(m, "/grctlext/Delay", 10), rid = Query(m, "/grctlext/Disposal", 0), fw = f.PixelWidth, fh = f.PixelHeight; if (delay < 2) delay = 10; if (rid == 3) back = (byte[])canvas.Clone(); var px = Pixels.FromBitmap(f);
                    for (int y = 0; y < fh; y++) for (int x = 0; x < fw; x++) { int i = (y * fw + x) * 4, tx = x + x0, ty = y + y0; if (px[i + 3] < 128 || tx < 0 || ty < 0 || tx >= W || ty >= H) continue; int o = (ty * W + tx) * 4; canvas[o] = px[i]; canvas[o + 1] = px[i + 1]; canvas[o + 2] = px[i + 2]; canvas[o + 3] = 255; }
                    gif.Add(Tuple.Create(t, Png(canvas, W, H))); t += delay / 100.0; if (t > 600) break;
                    if (rid == 2) for (int y = Math.Max(0, y0); y < Math.Min(H, y0 + fh); y++) Array.Clear(canvas, (y * W + Math.Max(0, x0)) * 4, Math.Max(0, Math.Min(W, x0 + fw) - Math.Max(0, x0)) * 4); else if (rid == 3) canvas = back;
                }
                Length = t;
            }
        }
        byte[] Gif(int i) { using (var m = new MemoryStream(gif[i].Item2)) return Pixels.FromBitmap(BitmapDecoder.Create(m, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0]); }
        public static byte[] Png(byte[] px, int w, int h) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(Pixels.ToBitmap(px, w, h))); var m = new MemoryStream(); e.Save(m); return m.ToArray(); }
    }

    /// <summary>Macht aus Bildern einen H.264-Strom, mit dem Umwandler, der in Windows steckt. Gleiche Bauart wie die Abspannfilme des Spiels.</summary>
    sealed class Encoder : IDisposable
    {
        // Das Format arbeitet in Blöcken von 16 Zeilen, deshalb 1088 statt 1080. Das Bild füllt die ganze Höhe, der Unterschied ist nicht zu sehen.
        public const int W = 1920, H = 1088; public readonly List<byte[]> Pictures = new List<byte[]>(); public readonly List<bool> Keys = new List<bool>();
        [ComImport, Guid("6ca50344-051a-4ded-9779-a43305165e35")] class Windows264 { }
        Mf.Transform t; readonly int rateN, rateD, need; int count; bool open;
        public Encoder(int rateN, int rateD)
        {
            this.rateN = rateN; this.rateD = rateD; Mf.Start(); try { t = (Mf.Transform)new Windows264(); } catch (Exception e) { throw new InvalidDataException(L.T("Auf diesem Windows fehlt das „Media Feature Pack“. Ohne das kann RumbleStudio keine Videos schreiben."), e); }
            int gop = Math.Max(1, (int)Math.Round((double)rateN / rateD)); var c = (Mf.Codec)t; Action<Guid, object> set = (k, v) => { var q = k; c.SetValue(ref q, ref v); }; set(Mf.Mode, 1u); set(Mf.Mean, 10000000u); set(Mf.Peak, 20000000u); set(Mf.Gop, (uint)gop); set(Mf.BPictures, 0u);
            var o = Mf.Type(Mf.Video, Mf.H264); o.SetUINT32(ref Mf.Bitrate, 10000000); o.SetUINT32(ref Mf.Profile, 100); o.SetUINT32(ref Mf.Level, 40); Shape(o); t.SetOutputType(0, o, 0); var i = Mf.Type(Mf.Video, Mf.Nv12); Shape(i); t.SetInputType(0, i, 0); set(Mf.Gop, (uint)gop); set(Mf.BPictures, 0u);
            Mf.StreamInfo info; t.GetOutputStreamInfo(0, out info); need = Math.Max(info.Size, W * H * 2); t.ProcessMessage(0x10000000, IntPtr.Zero); t.ProcessMessage(0x10000003, IntPtr.Zero); open = true;
        }
        void Shape(Mf.Attributes a) { a.SetUINT64(ref Mf.FrameSize, Mf.Two(W, H)); a.SetUINT64(ref Mf.FrameRate, Mf.Two(rateN, rateD)); a.SetUINT64(ref Mf.Aspect, Mf.Two(1, 1)); a.SetUINT32(ref Mf.Interlace, 2); }
        long Time(int i) { return (long)(i * 1e7 * rateD / rateN); }
        public void Add(byte[] bgra)
        {
            var s = Mf.Make(Nv12(bgra, W, H), W * H * 3 / 2, Time(count), Time(count + 1) - Time(count)); count++; int hr; while ((hr = t.ProcessInput(0, s, 0)) == unchecked((int)0xC00D36B5)) if (!Take()) break; Mf.Check(hr); Marshal.ReleaseComObject(s); while (Take()) { }
        }
        bool Take()
        {
            var s = Mf.Make(null, need, 0, 0); var p = Marshal.GetIUnknownForObject(s); try { var d = new[] { new Mf.OutputData { Sample = p } }; int state, hr = t.ProcessOutput(0, 1, d, out state); if (d[0].Events != IntPtr.Zero) Marshal.Release(d[0].Events); if (hr == unchecked((int)0xC00D6D72)) return false; Mf.Check(hr); Keep(Mf.Bytes(s)); return true; } finally { Marshal.Release(p); Marshal.ReleaseComObject(s); }
        }
        /// <summary>Zerlegt ein Bild in seine Teile und setzt es so zusammen wie im Spiel: Trennmarke, Kopf nur bei ganzen Bildern, Bilddaten.</summary>
        void Keep(byte[] b)
        {
            var parts = new List<Tuple<int, int>>(); int from = -1; for (int i = 0; i + 3 < b.Length; i++) if (b[i] == 0 && b[i + 1] == 0 && b[i + 2] == 1) { if (from >= 0) parts.Add(Tuple.Create(from, (b[i - 1] == 0 ? i - 1 : i) - from)); from = i + 3; i += 2; } if (from >= 0) parts.Add(Tuple.Create(from, b.Length - from));
            bool key = parts.Any(x => (b[x.Item1] & 31) == 5); var m = new MemoryStream(); Action<byte[], int, int> put = (d, o, n) => { m.Write(new byte[] { 0, 0, 0, 1 }, 0, 4); m.Write(d, o, n); }; put(new byte[] { 9, (byte)(key ? 0x10 : 0x30) }, 0, 2); foreach (var x in parts) if ((b[x.Item1] & 31) != 9) put(b, x.Item1, x.Item2); Pictures.Add(m.ToArray()); Keys.Add(key);
        }
        public void Finish() { t.ProcessMessage(0x10000002, IntPtr.Zero); t.ProcessMessage(1, IntPtr.Zero); while (Take()) { } if (Pictures.Count != count || count == 0 || !Keys[0]) throw new InvalidDataException(L.T("Das Umwandeln des Videos hat nicht geklappt.") + " (" + Pictures.Count + "/" + count + ")"); }
        public void Dispose() { if (!open) return; open = false; Marshal.FinalReleaseComObject(t); t = null; }

        /// <summary>RGB zu YUV nach BT.601 mit Fernsehbereich. Genau so rechnet das Spiel seine Filme zurück, auch die in HD.</summary>
        public static byte[] Nv12(byte[] s, int w, int h)
        {
            var d = new byte[w * h * 3 / 2]; Parallel.For(0, h / 2, r =>
            {
                for (int y = r * 2; y < r * 2 + 2; y++) for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; d[y * w + x] = (byte)((16828 * s[i + 2] + 33038 * s[i + 1] + 6416 * s[i] + 1081344) >> 16); }
                for (int x = 0; x < w; x += 2)
                {
                    int i = (r * 2 * w + x) * 4, j = i + w * 4, R = s[i + 2] + s[i + 6] + s[j + 2] + s[j + 6], G = s[i + 1] + s[i + 5] + s[j + 1] + s[j + 5], B = s[i] + s[i + 4] + s[j] + s[j + 4], o = w * h + r * w + x;
                    d[o] = (byte)((-9713 * R - 19070 * G + 28784 * B + 33685504) >> 18); d[o + 1] = (byte)((28784 * R - 24103 * G - 4681 * B + 33685504) >> 18);
                }
            }); return d;
        }
    }
}
