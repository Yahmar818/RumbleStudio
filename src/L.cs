using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace RumbleStudio
{
    /// <summary>Sprache der Oberfläche. Im Quelltext steht Deutsch, res/english.txt enthält je Zeile Deutsch, Tab, Englisch.</summary>
    static class L
    {
        static readonly Dictionary<string, string> english = Read();
        /// <summary>Muss feststehen, bevor Fenster und Katalog entstehen. Ein Wechsel startet die App deshalb neu.</summary>
        public static bool English = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "de";

        static Dictionary<string, string> Read()
        {
            var d = new Dictionary<string, string>();
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("english"))) { string l; while ((l = r.ReadLine()) != null) { int i = l.IndexOf('\t'); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); } }
            return d;
        }
        public static string T(string german) { string e; return English && english.TryGetValue(german, out e) ? e : german; }
        public static string F(string german, params object[] a) { return string.Format(T(german), a); }
        /// <summary>Übersetzt Beschriftungen in einer XAML-Datei.</summary>
        public static string Xaml(string xaml) { return !English ? xaml : Regex.Replace(xaml, "(Content|ToolTip|Text)=\"([^\"&{]+)\"", m => m.Groups[1].Value + "=\"" + System.Security.SecurityElement.Escape(T(m.Groups[2].Value)) + "\""); }
        /// <summary>Zahlen und Monatsnamen passend zur Sprache.</summary>
        public static void Apply() { if (!English) return; var c = CultureInfo.GetCultureInfo("en-US"); CultureInfo.DefaultThreadCurrentCulture = c; System.Threading.Thread.CurrentThread.CurrentCulture = c; }
    }
}
