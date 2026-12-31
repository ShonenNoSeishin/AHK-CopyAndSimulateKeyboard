using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using CopyAndSimulateKeyboard.Core;

namespace CopyAndSimulateKeyboard
{
    /// <summary>The two interface languages, side by side at each use.</summary>
    internal static class L
    {
        public static bool French = true;
        public static void Set(string language) =>
            French = (language == "" ? CultureInfo.InstalledUICulture.TwoLetterISOLanguageName : language) == "fr";
        public static string T(string fr, string en) => French ? fr : en;
        public static string Name(KeyboardLayout l) => T(l.NameFr, l.NameEn);
        public static string Name(Speed s) => s == Speed.Fast ? T("Rapide", "Fast") : s == Speed.Slow ? T("Lente (console lente)", "Slow (slow console)") : T("Normale", "Normal");
        public static string Name(TypingMode m) => m == TypingMode.Physical
            ? T("Touches physiques (VM, consoles, RDP)", "Physical keys (VMs, consoles, RDP)")
            : T("Caractères (applications Windows)", "Characters (Windows applications)");
    }

    internal static class Program
    {
        public const string Name = "CopyAndSimulateKeyboard";

        [STAThread]
        private static void Main(string[] args)
        {
            using (var mutex = new Mutex(true, @"Local\" + Name, out bool first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + Name + ".Show"))
            {
                if (!first) { show.Set(); return; } // already running: ask it to open its settings
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name, "settings.ini");
                bool firstRun = !File.Exists(path);
                var settings = Settings.Load(path);
                L.Set(settings.Language);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                // The message only: never the clipboard content.
                Application.ThreadException += (s, e) => MessageBox.Show(e.Exception.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                using (var app = new TrayApp(settings, path, show, firstRun)) Application.Run(app);
                GC.KeepAlive(mutex);
            }
        }
    }
}
