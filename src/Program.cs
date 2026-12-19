using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TinyFPS
{
    static class Program
    {
        // Settings and the log live in %APPDATA%\TinyFPS, so they stay editable without admin rights
        // and survive reinstalls. The program files themselves stay in a protected folder.
        public static readonly string DataDir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TinyFPS");

        [STAThread]
        static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, @"Global\TinyFPS.SingleInstance", out first))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                if (!first)
                {
                    MessageBox.Show("TinyFPS is already running.\n\nLook for its icon (three green bars) in the system tray, " +
                                    "near the clock. Right-click it for options.",
                                    "TinyFPS", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Directory.CreateDirectory(DataDir);
                Log.Init(DataDir);
                Log.Write("Starting TinyFPS " + Application.ProductVersion);
                Application.ThreadException += (s, e) => Log.Write("UI error: " + e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Crash: " + e.ExceptionObject);

                Application.Run(new TrayApp());
            }
        }
    }
}
