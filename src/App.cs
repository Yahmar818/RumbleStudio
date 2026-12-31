using System;
using System.IO;
using System.Reflection;
using System.Windows;

[assembly: AssemblyTitle("RumbleStudio")]
[assembly: AssemblyProduct("RumbleStudio")]
[assembly: AssemblyDescription("Eigene Motive für My Hero Ultra Rumble gestalten")]
[assembly: AssemblyTrademark(RumbleStudio.Filter.Notice)]
[assembly: AssemblyVersion("2.2.0.0")]
[assembly: AssemblyFileVersion("2.2.0.0")]

namespace RumbleStudio
{
    static class App
    {
        [STAThread]
        static void Main(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose }; MainWindow w = null;
            app.DispatcherUnhandledException += (s, e) =>
            {
                e.Handled = true; try { Directory.CreateDirectory(MainWindow.DataFolder); File.AppendAllText(Path.Combine(MainWindow.DataFolder, "fehler.txt"), DateTime.Now + "\r\n" + e.Exception + "\r\n\r\n"); } catch (Exception) { }
                if (w != null) w.ShowToast(L.T("Das hat nicht geklappt: ") + e.Exception.Message); else { MessageBox.Show(e.Exception.Message, "RumbleStudio"); app.Shutdown(1); }
            };
            w = new MainWindow(); app.MainWindow = w.Window;
            w.Window.Loaded += (s, e) => { if (args.Length > 0 && File.Exists(args[0])) { if (Path.GetExtension(args[0]).ToLowerInvariant() == ".pak") { var ignore = w.InspectPak(args[0]); } else w.OpenProject(args[0]); } else w.OfferBackup(); };
            app.Run(w.Window);
        }
    }
}
