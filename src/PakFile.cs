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
        public string Name; public long Offset, Size, RawSize; public int Method; public byte[] Hash; public long[] Blocks; public bool Encrypted; public int BlockSize;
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
                s.Position = s.Length - 44;
                if (r.ReadUInt32() != PakWriter.Magic || r.ReadInt32() != 3) throw new InvalidDataException(L.T("Kein lesbares Mod-Paket. Unterstützt wird das PAK-Format 3 ohne Verschlüsselung."));
                long at = r.ReadInt64(), size = r.ReadInt64(); var sha = r.ReadBytes(20);
                if (at < 0 || size < 8 || at + size > s.Length || size > 64 << 20) throw new InvalidDataException(L.T("Das Inhaltsverzeichnis ist beschädigt."));
                s.Position = at; var index = r.ReadBytes((int)size);
                if (!PakWriter.Sha(index).SequenceEqual(sha)) throw new InvalidDataException(L.T("Die Prüfsumme des Inhaltsverzeichnisses stimmt nicht."));
                using (var q = new BinaryReader(new MemoryStream(index)))
                {
                    Mount = Name(q); int n = q.ReadInt32(); if (n < 0 || n > 100000) throw new InvalidDataException(L.T("Das Inhaltsverzeichnis ist beschädigt."));
                    for (int i = 0; i < n; i++) { string nm = Name(q); var e = PakEntry.Read(q); e.Name = nm; Entries.Add(e); }
                }
            }
            catch { s.Dispose(); throw; }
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
            if (e.Method > 1 || e.RawSize < 0 || e.RawSize > 1 << 29 || e.Size < 0 || e.Offset + e.HeaderSize + e.Size > s.Length) throw new InvalidDataException(L.T("Eintrag beschädigt: ") + e.Name);
            s.Position = e.Offset; var head = PakEntry.Read(r);
            if (head.Size != e.Size || head.RawSize != e.RawSize || head.Method != e.Method) throw new InvalidDataException(L.T("Kopf und Verzeichnis widersprechen sich: ") + e.Name);
            s.Position = e.Offset + e.HeaderSize; var body = r.ReadBytes((int)e.Size);
            if (!PakWriter.Sha(body).SequenceEqual(e.Hash)) throw new InvalidDataException(L.T("Prüfsumme stimmt nicht: ") + e.Name);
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
