using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;

namespace RumbleStudio
{
    /// <summary>
    /// Kleine Vorschaubilder der Originale, damit man sieht, was man ersetzt. Sie dienen nur der Anzeige und landen nie in einer PAK.
    /// Die Datei res/originals.bin darf fehlen, dann zeigt die App leere Plätze.
    /// </summary>
    static class Originals
    {
        static readonly Dictionary<string, byte[]> data = Read(); static readonly Dictionary<string, BitmapSource> ready = new Dictionary<string, BitmapSource>();
        public static bool Any { get { return data.Count > 0; } }
        static Dictionary<string, byte[]> Read()
        {
            var d = new Dictionary<string, byte[]>(); var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("originals"); if (s == null) return d;
            using (var r = new BinaryReader(s)) for (int n = r.ReadInt32(); n > 0; n--) { string id = r.ReadString(); d[id] = r.ReadBytes(r.ReadInt32()); } return d;
        }
        /// <summary>Vorschaubild eines Platzes oder null.</summary>
        public static BitmapSource Get(Slot s)
        {
            BitmapSource b; if (s == null) return null; if (ready.TryGetValue(s.Id, out b)) return b; byte[] raw; if (!data.TryGetValue(s.Id, out raw)) return null;
            var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = new MemoryStream(raw); i.EndInit(); i.Freeze(); return ready[s.Id] = i;
        }
    }
}
