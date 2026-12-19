using System;
using System.Collections.Generic;
using System.Drawing;
using Microsoft.Win32;

namespace TinyFPS
{
    // Decides whether the app in front is a game.
    class GameDetector
    {
        // Folders that game stores and players commonly install games into.
        static readonly string[] GameFolders =
        {
            @"\steamapps\common\", @"\epic games\", @"\xboxgames\", @"\riot games\", @"\gog games\",
            @"\gog galaxy\games\", @"\ubisoft game launcher\games\", @"\ea games\", @"\rockstar games\",
            @"\games\"
        };

        readonly Func<Config> config;
        HashSet<string> knownGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        DateTime knownGamesLoaded = DateTime.MinValue;

        class CachedPath { public string Path; public DateTime At; }
        readonly Dictionary<uint, CachedPath> paths = new Dictionary<uint, CachedPath>();

        public GameDetector(Func<Config> config) { this.config = config; }

        public string ExePath(uint pid)
        {
            CachedPath c;
            if (paths.TryGetValue(pid, out c) && (DateTime.UtcNow - c.At).TotalSeconds < 30) return c.Path;
            string p = Native.GetProcessPath(pid) ?? "";
            if (paths.Count > 500) paths.Clear();
            paths[pid] = new CachedPath { Path = p, At = DateTime.UtcNow };
            return p;
        }

        public bool IsIgnored(string exeName) { return config().Ignore.Contains(exeName); }

        public bool IsAlwaysShow(string exeName) { return config().AlwaysShow.Contains(exeName); }

        public bool IsKnownGame(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            RefreshKnownGames();
            if (knownGames.Contains(path)) return true;
            string lower = path.ToLowerInvariant();
            foreach (string folder in GameFolders) if (lower.Contains(folder)) return true;
            return false;
        }

        // Windows Game Bar keeps a list of every game it has recognized on this PC.
        void RefreshKnownGames()
        {
            if ((DateTime.UtcNow - knownGamesLoaded).TotalSeconds < 60) return;
            knownGamesLoaded = DateTime.UtcNow;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                {
                    if (root != null)
                    {
                        foreach (string name in root.GetSubKeyNames())
                        {
                            using (RegistryKey k = root.OpenSubKey(name))
                            {
                                string exe = k == null ? null : k.GetValue("MatchedExeFullPath") as string;
                                if (!string.IsNullOrEmpty(exe)) set.Add(exe);
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("Could not read the Game Bar game list: " + ex.Message); }
            knownGames = set;
        }

        // The monitor the window is on, and whether the window covers all of it (fullscreen or borderless).
        public static Rectangle Monitor(IntPtr hwnd, out bool fullscreen)
        {
            fullscreen = false;
            var mi = new Native.MONITORINFO();
            mi.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MONITORINFO));
            IntPtr mon = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
            if (mon == IntPtr.Zero || !Native.GetMonitorInfo(mon, ref mi)) return Rectangle.Empty;
            Native.RECT m = mi.rcMonitor;
            var monitor = Rectangle.FromLTRB(m.Left, m.Top, m.Right, m.Bottom);

            Native.RECT r;
            if (hwnd != IntPtr.Zero && Native.GetWindowRect(hwnd, out r))
            {
                string cls = Native.GetClassName(hwnd);
                bool shell = cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd";
                fullscreen = !shell && r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
            }
            return monitor;
        }

        public static Rectangle ClientArea(IntPtr hwnd)
        {
            Native.RECT r;
            if (!Native.GetClientRect(hwnd, out r)) return Rectangle.Empty;
            var p = new Native.POINT(0, 0);
            Native.ClientToScreen(hwnd, ref p);
            return new Rectangle(p.X, p.Y, r.Right - r.Left, r.Bottom - r.Top);
        }
    }
}
