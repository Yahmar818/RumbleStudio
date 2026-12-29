using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Path = System.IO.Path;

namespace RumbleStudio
{
    /// <summary>Eigenes App-Icon: ein Bild auf das Logo ziehen oder es anklicken. Gilt sofort für Fenster, Taskleiste und die Desktop-Verknüpfung.</summary>
    sealed partial class MainWindow
    {
        public static string DesktopFolder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        static string IconPicture { get { return Path.Combine(DataFolder, "icon.png"); } }
        static string Exe { get { return Assembly.GetExecutingAssembly().Location; } }
        /// <summary>Die .ico-Datei bekommt jedes Mal einen neuen Namen, weil Windows Icons unter gleichem Namen zwischenspeichert.</summary>
        static string[] IconFiles { get { return Directory.Exists(DataFolder) ? Directory.GetFiles(DataFolder, "icon-*.ico") : new string[0]; } }
        public bool OwnIcon { get; private set; }

        void WireIcon()
        {
            var logo = Get<Canvas>("Logo"); logo.AllowDrop = true; logo.Cursor = Cursors.Hand; logo.ToolTip = L.T("Eigenes App-Icon: Bild hierher ziehen oder klicken"); ShowIcon();
            logo.MouseLeftButtonUp += (s, e) => { e.Handled = true; PickIcon(); };
            logo.DragOver += (s, e) => { bool ok = e.Data.GetDataPresent(DataFormats.FileDrop); e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None; logo.Opacity = ok ? 0.55 : 1; e.Handled = true; }; logo.DragLeave += (s, e) => logo.Opacity = 1;
            logo.Drop += (s, e) => { logo.Opacity = 1; e.Handled = true; var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && f.Length > 0) { var ignore = SetIcon(f[0]); } };
        }
        void PickIcon()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = L.T("App-Icon auswählen"), Filter = L.T("Bilder|") + string.Join(";", kinds.Select(k => "*" + k)) }; if (d.ShowDialog(Window) == true) { var ignore = SetIcon(d.FileName); }
        }
        /// <summary>Zeigt das eigene Icon, sonst das eingebaute.</summary>
        void ShowIcon()
        {
            BitmapSource b = null; try { if (File.Exists(IconPicture)) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = new MemoryStream(File.ReadAllBytes(IconPicture)); i.EndInit(); i.Freeze(); b = i; } } catch (Exception) { }
            OwnIcon = b != null; if (b == null) b = LogoImage(256); var brush = new ImageBrush(b); RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality); Get<Canvas>("Logo").Background = brush; Window.Icon = b;
        }
        public async Task SetIcon(string file)
        {
            try
            {
                if (!Filter.Ready) ShowToast(L.T("Bildfilter wird gestartet, das kann ein paar Sekunden dauern …"), false);
                var a = await RenderThread.Heavy(() => { var x = ImageAsset.FromFile(file); return Filter.Blocks(x) ? null : x; }); if (a == null) { BlockedSheet(Filter.Message); return; }
                Directory.CreateDirectory(DataFolder); var old = IconFiles; var sizes = new[] { 256, 64, 48, 32, 24, 16 }; var pics = sizes.Select(n => Png(IconImage(a, n))).ToArray();
                File.WriteAllBytes(IconPicture, pics[0]); string ico = Path.Combine(DataFolder, "icon-" + DateTime.Now.Ticks + ".ico"); WriteIco(ico, sizes, pics); ShowIcon(); if (File.Exists(Link) && IsOurs(Link)) WriteLink(Link);
                foreach (var f in old) File.Delete(f); ShowToast(L.T("Neues App-Icon ist drin."));
            }
            catch (InvalidDataException e) { ShowToast(e.Message); } catch (IOException e) { ShowToast(e.Message); } catch (UnauthorizedAccessException e) { ShowToast(L.T("Kein Zugriff: ") + e.Message); }
        }
        public void ResetIcon()
        {
            var old = IconFiles; File.Delete(IconPicture); foreach (var f in old) File.Delete(f); ShowIcon(); if (File.Exists(Link) && IsOurs(Link)) WriteLink(Link); ShowToast(L.T("Das normale Icon ist zurück."));
        }
        /// <summary>Freigestellte Bilder bleiben ganz, alle anderen werden quadratisch zugeschnitten und bekommen runde Ecken.</summary>
        static BitmapSource IconImage(ImageAsset a, int px)
        {
            int w, h; var p = Bitmaps.Bytes(a, 512, new Adjust(), out w, out h); bool cut = new[] { 0, w - 1, (h - 1) * w, h * w - 1 }.Any(i => p[i * 4 + 3] < 128); var pic = Pixels.ToBitmap(p, w, h); var all = new Rect(0, 0, px, px);
            return Painter.Raster(px, px, BitmapScalingMode.HighQuality, dc =>
            {
                if (cut) { double k = (double)px / Math.Max(w, h); dc.DrawImage(pic, new Rect((px - w * k) / 2, (px - h * k) / 2, w * k, h * k)); return; }
                var l = new Layer { Kind = LayerKind.Image, Image = a, Fit = Fit.Fill }; AutoCrop.Place(l, 256, 256); var m = new Motif(); m.Layers.Add(l);
                dc.PushClip(new RectangleGeometry(all, px / 4.0, px / 4.0)); dc.PushTransform(new ScaleTransform(px / 256.0, px / 256.0)); Painter.Draw(dc, m, 256, 256, 512); dc.Pop(); dc.Pop();
            });
        }
        static byte[] Png(BitmapSource b) { var m = new MemoryStream(); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); e.Save(m); return m.ToArray(); }
        static void WriteIco(string path, int[] sizes, byte[][] pics)
        {
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length); int at = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++) { w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(pics[i].Length); w.Write(at); at += pics[i].Length; }
                foreach (var p in pics) w.Write(p);
            }
        }
        /// <summary>Das eingebaute Icon als Datei, für den Bau der exe.</summary>
        public static void WriteDefaultIcon(string path) { var s = new[] { 256, 64, 48, 32, 24, 16 }; WriteIco(path, s, s.Select(n => Png(LogoImage(n))).ToArray()); }

        // ---------- Desktop-Verknüpfung ----------
        /// <summary>Unsere Verknüpfung. Gehört der Name schon einem anderen Programm, wird ausgewichen statt überschrieben.</summary>
        static string Link { get { string a = Path.Combine(DesktopFolder, "RumbleStudio.lnk"); return !File.Exists(a) || IsOurs(a) ? a : Path.Combine(DesktopFolder, "RumbleStudio 2.lnk"); } }
        static object Call(object o, string name, BindingFlags kind, params object[] a) { return o.GetType().InvokeMember(name, kind, null, o, a); }
        static object OpenLink(string path) { return Call(Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")), "CreateShortcut", BindingFlags.InvokeMethod, path); }
        static bool IsOurs(string path) { try { return string.Equals((string)Call(OpenLink(path), "TargetPath", BindingFlags.GetProperty), Exe, StringComparison.OrdinalIgnoreCase); } catch (Exception) { return false; } }
        static void WriteLink(string path)
        {
            try { var l = OpenLink(path); Call(l, "TargetPath", BindingFlags.SetProperty, Exe); Call(l, "WorkingDirectory", BindingFlags.SetProperty, Path.GetDirectoryName(Exe)); Call(l, "IconLocation", BindingFlags.SetProperty, (IconFiles.OrderBy(f => f).LastOrDefault() ?? Exe) + ",0"); Call(l, "Save", BindingFlags.InvokeMethod); }
            catch (Exception e) { throw new IOException(L.T("Die Verknüpfung ließ sich nicht anlegen."), e); }
        }
        public void PutOnDesktop() { WriteLink(Link); ShowToast(L.T("RumbleStudio liegt jetzt auf dem Desktop.")); }
    }
}