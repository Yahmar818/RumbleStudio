using System;
// Schreibt das eingebaute Icon als .ico für build.ps1.
namespace RumbleStudio{static class MakeIcon{[STAThread]static void Main(string[] a){MainWindow.WriteDefaultIcon(a[0]);}}}
