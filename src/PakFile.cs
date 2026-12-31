using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace RumbleStudio
{
    class PakEntry
    {
        public string Name; public long Offset, Size, RawSize; public int Method; public byte[] Hash; public long[] Blocks; public bool Encrypted; public int BlockSize; /// <summary>Name eines Packverfahrens, das die App nicht kennt.</summary>
        public string Alien;
        public int HeaderSize { get { return Method == 0 ? 53 : 57 + 8 * Blocks.Length; } }
        public void Write(BinaryWriter w, bool index)
        {
            w.Write(index ? Offset : 0L); w.Write(Size); w.Write(RawSize); w.Write(Method); w.Write(Hash);
            if (Method != 0) { w.Write(Blocks.Length / 2); foreach (var b in Blocks) w.Write(b); }
            w.Write((byte)0); w.Write(Method != 0 ? (int)Math.Min(65536, RawSize) : 0);
        }
        public static PakEntry Read(BinaryReader r)
        {
            var e = new PakEntry { Offset = r.ReadInt64(), Size = r.ReadInt64(), RawSize = r.ReadInt64(), Method = r.ReadInt32(), Hash = r.ReadBytes(20) };
            if (e.Method != 0) { int n = r.ReadInt32(); if (n < 0 || n > 200000) throw new InvalidDataException(L.T("Ungültige Blockliste.")); e.Blocks = new long[n * 2]; for (int i = 0; i < n * 2; i++) e.Blocks[i] = r.ReadInt64(); }
            e.Encrypted = r.ReadByte() != 0; e.BlockSize = r.ReadInt32(); return e;
        }
    }

    /// <summary>Schreibt Unreal-Pakete im Format 3, wie UE4 sie für lose Mods liest.</summary>
    sealed class PakWriter
    {
        public const uint Magic = 0x5A6F12E1;
        readonly Stream s; readonly BinaryWriter w; readonly List<PakEntry> entries = new List<PakEntry>();
        public PakWriter(Stream stream) { s = stream; w = new BinaryWriter(stream, Encoding.UTF8, true); }

        public static byte[] Sha(byte[] b) { using (var h = SHA1.Create()) return h.ComputeHash(b); }
        static byte[] Zlib(byte[] b, int o, int n)
        {
            using (var m = new MemoryStream())
            {
                m.WriteByte(0x78); m.WriteByte(0x9C);
                using (var z = new DeflateStream(m, CompressionLevel.Optimal, true)) z.Write(b, o, n);
                uint a = 1, c = 0; for (int i = o; i < o + n; i++) { a += b[i]; if (a >= 65521) a -= 65521; c += a; if (c >= 65521) c -= 65521; }
                m.WriteByte((byte)(c >> 8)); m.WriteByte((byte)c); m.WriteByte((byte)(a >> 8)); m.WriteByte((byte)a); return m.ToArray();
            }
        }
        public void Add(string name, byte[] data, bool compress)
        {
            var e = new PakEntry { Name = name, Offset = s.Position, RawSize = data.Length }; byte[] body = data;
            if (compress && data.Length > 0)
            {
                int n = (data.Length + 65535) / 65536; var parts = new byte[n][];
                Parallel.For(0, n, i => parts[i] = Zlib(data, i * 65536, Math.Min(65536, data.Length - i * 65536)));
                e.Method = 1; e.Blocks = new long[n * 2]; long at = e.Offset + e.HeaderSize;
                for (int i = 0; i < n; i++) { e.Blocks[i * 2] = at; at += parts[i].Length; e.Blocks[i * 2 + 1] = at; }
                body = new byte[parts.Sum(p => p.Length)]; int o = 0; foreach (var p in parts) { Buffer.BlockCopy(p, 0, body, o, p.Length); o += p.Length; }
            }
            e.Size = body.Length; e.Hash = Sha(body); entries.Add(e); e.Write(w, false); w.Write(body);
        }
        static void Name(BinaryWriter w, string n) { var b = Encoding.ASCII.GetBytes(n); w.Write(b.Length + 1); w.Write(b); w.Write((byte)0); }
        public void Finish(string mount)
        {
            long at = s.Position; byte[] index;
            using (var m = new MemoryStream()) using (var iw = new BinaryWriter(m))
            { Name(iw, mount); iw.Write(entries.Count); foreach (var e in entries) { Name(iw, e.Name); e.Write(iw, true); } iw.Flush(); index = m.ToArray(); }
            w.Write(index); w.Write(Magic); w.Write(3); w.Write(at); w.Write((long)index.Length); w.Write(Sha(index)); w.Flush();
        }
    }

    /// <summary>Liest lose, unverschlüsselte Mod-Pakete und prüft dabei jede Prüfsumme.</summary>
    sealed class PakReader : IDisposable
    {
        readonly FileStream s; readonly BinaryReader r;
        public string Mount; public List<PakEntry> Entries = new List<PakEntry>();
        public PakReader(string path)
        {
            if (Path.GetFileName(path).StartsWith("HerovsGame-", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.ChangeExtension(path, ".sig")))
                throw new InvalidDataException(L.T("Das ist ein Archiv des Spiels. RumbleStudio öffnet nur einzelne Mod-Dateien."));
            s = File.OpenRead(path); r = new BinaryReader(s);
            try
            {
                if (s.Length < 44) throw new InvalidDataException(L.T("Die Datei ist zu kurz für ein PAK."));
                // Bis Fassung 3 ist der Fuß 44 Bytes lang. Neuere hängen die Namen der Packverfahren an, deshalb wird die Kennung gesucht.
                int tail = (int)Math.Min(s.Length, 300), foot = -1; s.Position = s.Length - tail; var end = r.ReadBytes(tail); for (int i = tail - 44; i >= 0 && foot < 0; i--) if (BitConverter.ToUInt32(end, i) == PakWriter.Magic) foot = i;
                int version = foot < 0 ? 0 : BitConverter.ToInt32(end, foot + 4); if (version < 3 || version > 11) throw new InvalidDataException(L.T("Das ist keine lesbare Mod-Datei."));
                if (version >= 4 && foot > 0 && end[foot - 1] != 0) throw new InvalidDataException(L.T("Diese Mod ist verschlüsselt und lässt sich nicht öffnen."));
                var methods = new List<string> { "" }; for (int i = foot + 44 + (version == 9 ? 1 : 0); version >= 8 && i + 32 <= tail; i += 32) methods.Add(Encoding.ASCII.GetString(end, i, 32).TrimEnd('\0'));
                long at = BitConverter.ToInt64(end, foot + 8), size = BitConverter.ToInt64(end, foot + 16); var index = Part(at, size, end.Skip(foot + 24).Take(20).ToArray());
                using (var q = new BinaryReader(new MemoryStream(index)))
                {
                    Mount = Name(q); int n = q.ReadInt32(); if (n < 0 || n > 300000) throw new InvalidDataException(L.T("Das Inhaltsverzeichnis ist beschädigt."));
                    if (version < 10) for (int i = 0; i < n; i++) { string nm = Name(q); var e = PakEntry.Read(q); e.Name = nm; Entries.Add(e); }
                    else Folders(q);
                }
                foreach (var e in Entries)
                {
                    if (version >= 5 && version < 10 && e.Blocks != null) for (int i = 0; i < e.Blocks.Length; i++) e.Blocks[i] += e.Offset;
                    if (version >= 8 && e.Method != 0) { string m = e.Method < methods.Count ? methods[e.Method] : ""; if (!m.Equals("Zlib", StringComparison.OrdinalIgnoreCase)) e.Alien = m == "" ? "?" : m; }
                    if (version < 8 && e.Method > 1) e.Alien = "?";
                }
            }
            catch { s.Dispose(); throw; }
        }
        byte[] Part(long at, long size, byte[] sha)
        {
            if (at < 0 || size < 4 || at + size > s.Length || size > 64 << 20) throw new InvalidDataException(L.T("Das Inhaltsverzeichnis ist beschädigt.")); s.Position = at; var b = r.ReadBytes((int)size);
            if (!PakWriter.Sha(b).SequenceEqual(sha)) throw new InvalidDataException(L.T("Die Prüfsumme des Inhaltsverzeichnisses stimmt nicht.")); return b;
        }
        /// <summary>Ab Fassung 10 stehen die Dateinamen nach Ordnern sortiert in einem eigenen Teil. Der volle Eintrag steht dann vor den Daten.</summary>
        void Folders(BinaryReader q)
        {
            q.ReadInt64(); if (q.ReadInt32() != 0) q.ReadBytes(36); if (q.ReadInt32() == 0) throw new InvalidDataException(L.T("In dieser Mod fehlen die Dateinamen.")); long at = q.ReadInt64(), size = q.ReadInt64(); var sha = q.ReadBytes(20); int len = q.ReadInt32(); if (len < 0 || len > 64 << 20) throw new InvalidDataException(L.T("Das Inhaltsverzeichnis ist beschädigt."));
            var packed = q.ReadBytes(len); int loose = q.ReadInt32(); if (loose < 0 || loose > 300000) throw new InvalidDataException(L.T("Das Inhaltsverzeichnis ist beschädigt.")); var single = Enumerable.Range(0, loose).Select(i => PakEntry.Read(q)).ToArray();
            using (var d = new BinaryReader(new MemoryStream(Part(at, size, sha))))
                for (int dirs = d.ReadInt32(); dirs > 0; dirs--)
                {
                    string dir = Name(d).TrimStart('/'); for (int files = d.ReadInt32(); files > 0; files--)
                    {
                        string file = Name(d); int p = d.ReadInt32(); long offset; bool secret; if (p == int.MinValue) continue; if (p < 0) { if (-p > loose) continue; offset = single[-p - 1].Offset; secret = single[-p - 1].Encrypted; } else { if (p + 12 > packed.Length) throw new InvalidDataException(L.T("Das Inhaltsverzeichnis ist beschädigt.")); uint f = BitConverter.ToUInt32(packed, p); int o = p + 4 + ((f & 63) == 63 ? 4 : 0); offset = (f >> 31) != 0 ? BitConverter.ToUInt32(packed, o) : BitConverter.ToInt64(packed, o); secret = (f >> 22 & 1) != 0; }
                        if (offset < 0 || offset + 53 > s.Length) throw new InvalidDataException(L.T("Eintrag beschädigt: ") + file); s.Position = offset; var e = PakEntry.Read(r); e.Name = dir + file; e.Offset = offset; e.Encrypted = secret; if (e.Blocks != null) for (int i = 0; i < e.Blocks.Length; i++) e.Blocks[i] += offset; Entries.Add(e);
                    }
                }
        }
        static string Name(BinaryReader q)
        {
            int n = q.ReadInt32(); if (n == 0) return ""; if (n > 4096 || n < -4096) throw new InvalidDataException(L.T("Ungültiger Dateiname im Paket."));
            return n > 0 ? Encoding.ASCII.GetString(q.ReadBytes(n)).TrimEnd('\0') : Encoding.Unicode.GetString(q.ReadBytes(-n * 2)).TrimEnd('\0');
        }
        Dictionary<string, PakEntry> byPath;
        public PakEntry Find(string fullPath)
        {
            if (byPath == null) { byPath = new Dictionary<string, PakEntry>(StringComparer.OrdinalIgnoreCase); foreach (var x in Entries) if (!byPath.ContainsKey(Mount + x.Name)) byPath.Add(Mount + x.Name, x); } PakEntry e; return byPath.TryGetValue(fullPath, out e) ? e : null;
        }
        public byte[] Read(PakEntry e)
        {
            if (e.Encrypted) throw new InvalidDataException(L.T("Verschlüsselte Einträge werden nicht gelesen."));
            if (e.Alien != null) throw new InvalidDataException(L.F("Diese Mod ist mit {0} gepackt. Das kann RumbleStudio nicht lesen.", e.Alien));
            if (e.RawSize < 0 || e.RawSize > 1 << 29 || e.Size < 0 || e.Offset + e.HeaderSize + e.Size > s.Length) throw new InvalidDataException(L.T("Eintrag beschädigt: ") + e.Name);
            s.Position = e.Offset; var head = PakEntry.Read(r);
            if (head.Size != e.Size || head.RawSize != e.RawSize || head.Method != e.Method) throw new InvalidDataException(L.T("Kopf und Verzeichnis widersprechen sich: ") + e.Name);
            s.Position = e.Offset + e.HeaderSize; var body = r.ReadBytes((int)e.Size);
            if (e.Hash.Any(b => b != 0) && !PakWriter.Sha(body).SequenceEqual(e.Hash)) throw new InvalidDataException(L.T("Prüfsumme stimmt nicht: ") + e.Name);
            if (e.Method == 0) return body;
            var d = new byte[e.RawSize]; int at = 0; long start = e.Offset + e.HeaderSize;
            for (int i = 0; i < e.Blocks.Length; i += 2)
                using (var z = new DeflateStream(new MemoryStream(body, (int)(e.Blocks[i] - start) + 2, (int)(e.Blocks[i + 1] - e.Blocks[i]) - 2), CompressionMode.Decompress))
                { int want = Math.Min(e.BlockSize, d.Length - at), got; while (want > 0 && (got = z.Read(d, at, want)) > 0) { at += got; want -= got; } }
            if (at != d.Length) throw new InvalidDataException(L.T("Eintrag unvollständig: ") + e.Name);
            return d;
        }
        public void Dispose() { r.Dispose(); s.Dispose(); }
    }
}
