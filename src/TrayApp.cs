using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace TinyFPS
{
    // The app itself: tray icon and menu, plus a 4-times-a-second check of what is in front.
    class TrayApp : ApplicationContext
    {
        static readonly Color Good = Color.FromArgb(120, 230, 120);
        static readonly Color Ok = Color.FromArgb(245, 205, 80);
        static readonly Color Bad = Color.FromArgb(245, 95, 85);
        static readonly Color Label = Color.FromArgb(205, 208, 214);
        static readonly Color Dim = Color.FromArgb(150, 153, 160);

        const int HotkeyId = 1;

        readonly string exePath = Application.ExecutablePath;
        readonly uint ownPid = (uint)Process.GetCurrentProcess().Id;
        readonly Stopwatch clock = Stopwatch.StartNew();

        Config cfg;
        DateTime cfgWrite;
        readonly FrameSource frames;
        readonly GameDetector detector;
        readonly OverlayWindow overlay;
        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer timer;

        ToolStripMenuItem statusItem, miAuto, miAlways, miHidden, miFrameTime, miLow, miStartup;
        readonly Dictionary<string, ToolStripMenuItem> cornerItems = new Dictionary<string, ToolStripMenuItem>();
        readonly Dictionary<int, ToolStripMenuItem> sizeItems = new Dictionary<int, ToolStripMenuItem>();

        bool hotkeyOk, warnedPresentMon, exiting;
        uint lastPid;
        long lastTextAt, lastCfgCheck, lastCleanup, lastDebug, flashUntil;
        string lastDecision, flashText;
        List<Seg> segs;

        public TrayApp()
        {
            string dir = Path.GetDirectoryName(exePath);
            cfg = Config.Load(Path.Combine(Program.DataDir, "config.ini"));
            cfgWrite = File.GetLastWriteTimeUtc(cfg.Path);

            detector = new GameDetector(() => cfg);
            overlay = new OverlayWindow();
            IntPtr unused = overlay.Handle; // create the window now, hidden
            overlay.HotkeyPressed += CycleMode;

            tray = new NotifyIcon { Icon = LoadIcon(), Text = "TinyFPS", ContextMenuStrip = BuildMenu(), Visible = true };
            tray.DoubleClick += (s, e) => CycleMode();
            if (cfg.IsNew)
                tray.ShowBalloonTip(10000, "TinyFPS is running",
                    "It shows in the top-right corner while you play a game. Right-click this icon for options, " +
                    "or press " + cfg.Hotkey + " to switch modes.", ToolTipIcon.Info);

            RegisterHotkey();
            UpdateMenu();
            if (cfg.StartWithWindows) ThreadPool.QueueUserWorkItem(_ => Startup.Enable(exePath));

            frames = new FrameSource(Path.Combine(dir, "PresentMon.exe"));
            frames.Start();

            Application.ApplicationExit += (s, e) => Shutdown();
            timer = new System.Windows.Forms.Timer { Interval = 250 };
            timer.Tick += (s, e) =>
            {
                try { Tick(); }
                catch (Exception ex) { Log.Write("Tick error: " + ex); }
            };
            timer.Start();
        }

        void Tick()
        {
            long now = clock.ElapsedMilliseconds;
            if (now - lastCfgCheck > 2000) { lastCfgCheck = now; ReloadConfigIfChanged(); }
            if (now - lastCleanup > 10000) { lastCleanup = now; frames.Cleanup(); }
            UpdateStatus(now);

            IntPtr fg = Native.GetForegroundWindow();
            uint pid = 0;
            if (fg != IntPtr.Zero) Native.GetWindowThreadProcessId(fg, out pid);
            bool fullscreen;
            Rectangle monitor = GameDetector.Monitor(fg, out fullscreen);
            float scale = Scale(fg);

            if (now < flashUntil && !monitor.IsEmpty)
            {
                overlay.ShowOverlay(new List<Seg> { new Seg(flashText, Label, false) }, monitor, cfg, scale);
                return;
            }
            if (cfg.Mode == "hidden" || fg == IntPtr.Zero || pid == ownPid || monitor.IsEmpty || Native.IsIconic(fg))
            {
                overlay.HideOverlay();
                return;
            }

            string path = detector.ExePath(pid);
            string exe = path.Length > 0 ? Path.GetFileName(path) : "";
            bool presenting = frames.IsPresenting(pid);
            bool ignored = exe.Length > 0 && detector.IsIgnored(exe);
            bool alwaysShow = exe.Length > 0 && detector.IsAlwaysShow(exe);
            bool known = detector.IsKnownGame(path);
            bool isGame = presenting && !ignored && (alwaysShow || fullscreen || known);
            bool show = cfg.Mode == "always" || isGame;

            string decision = string.Format("{0} (pid {1}): drawing frames={2}, fullscreen={3}, known game={4}, ignored={5} -> {6}",
                exe.Length > 0 ? exe : "?", pid, presenting, fullscreen, known || alwaysShow, ignored, show ? "SHOW" : "hide");
            if (decision != lastDecision) { Log.Write(decision); lastDecision = decision; }
            if (cfg.DebugLog && now - lastDebug > 10000) { lastDebug = now; Log.Write("Apps drawing frames: " + frames.Describe()); }

            if (!show)
            {
                overlay.HideOverlay();
                return;
            }

            if (segs == null || pid != lastPid || now - lastTextAt >= 500)
            {
                segs = BuildSegs(presenting ? frames.Get(pid, cfg.ShowOnePercentLow) : null);
                lastTextAt = now;
                lastPid = pid;
            }

            // Fullscreen: corner of the screen. Windowed game: corner of the game's own window.
            Rectangle anchor = monitor;
            if (isGame && !fullscreen)
            {
                Rectangle client = GameDetector.ClientArea(fg);
                if (client.Width >= 100 && client.Height >= 60) anchor = client;
            }
            overlay.ShowOverlay(segs, anchor, cfg, scale);
        }

        List<Seg> BuildSegs(FrameStats st)
        {
            var list = new List<Seg>();
            if (st == null)
            {
                list.Add(new Seg("--", Dim, true));
                list.Add(new Seg("FPS", Label, false));
                return list;
            }
            int fps = (int)Math.Round(st.Fps);
            Color c = fps >= cfg.GoodFps ? Good : fps >= cfg.OkFps ? Ok : Bad;
            list.Add(new Seg(fps.ToString(CultureInfo.InvariantCulture), c, true));
            list.Add(new Seg("FPS", Label, false));
            if (cfg.ShowFrameTime)
                list.Add(new Seg(st.FrameMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms", Label, false));
            if (cfg.ShowOnePercentLow && st.OnePercentLow > 0)
                list.Add(new Seg("1% " + Math.Round(st.OnePercentLow).ToString(CultureInfo.InvariantCulture), Label, false));
            return list;
        }

        // Display scaling of the monitor the window is on (125%, 150%...). Taken from the monitor, not the
        // game window, because older games report 100% even on a scaled screen.
        static float Scale(IntPtr hwnd)
        {
            IntPtr mon = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
            uint dpiX, dpiY;
            if (mon == IntPtr.Zero || Native.GetDpiForMonitor(mon, 0, out dpiX, out dpiY) != 0 || dpiX == 0) return 1f;
            return dpiX / 96f;
        }

        void UpdateStatus(long now)
        {
            string status = frames.Healthy ? "running" : frames.Status;
            string text = "TinyFPS: " + ModeName(cfg.Mode) + (frames.Healthy ? "" : " (" + status + ")");
            if (text.Length > 63) text = text.Substring(0, 63);
            if (tray.Text != text) tray.Text = text;
            if (statusItem != null)
            {
                string s = frames.Healthy ? "FPS capture is running" : status;
                if (statusItem.Text != s) statusItem.Text = s;
            }
            if (!frames.Healthy && !warnedPresentMon && now > 15000)
            {
                warnedPresentMon = true;
                tray.ShowBalloonTip(8000, "TinyFPS can't read frames", frames.Status, ToolTipIcon.Warning);
            }
        }

        // ---- modes, hotkey, settings ----

        static string ModeName(string mode)
        {
            return mode == "always" ? "Always show" : mode == "hidden" ? "Hidden" : "Auto (games only)";
        }

        void CycleMode()
        {
            string next = cfg.Mode == "auto" ? "always" : cfg.Mode == "always" ? "hidden" : "auto";
            SetMode(next);
        }

        void SetMode(string mode)
        {
            cfg.Mode = mode;
            SaveConfig();
            UpdateMenu();
            flashText = "TinyFPS: " + ModeName(mode);
            flashUntil = clock.ElapsedMilliseconds + 1500;
            Tick();
        }

        void RegisterHotkey()
        {
            if (hotkeyOk) Native.UnregisterHotKey(overlay.Handle, HotkeyId);
            hotkeyOk = false;
            uint mods = Native.MOD_NOREPEAT, vk = 0;
            foreach (string raw in cfg.Hotkey.Split('+'))
            {
                string t = raw.Trim();
                switch (t.ToLowerInvariant())
                {
                    case "ctrl": case "control": mods |= Native.MOD_CONTROL; break;
                    case "alt": mods |= Native.MOD_ALT; break;
                    case "shift": mods |= Native.MOD_SHIFT; break;
                    case "win": case "windows": mods |= Native.MOD_WIN; break;
                    default:
                        Keys key;
                        if (t.Length == 1 && char.IsDigit(t[0])) vk = (uint)Keys.D0 + (uint)(t[0] - '0');
                        else if (Enum.TryParse(t, true, out key)) vk = (uint)key;
                        break;
                }
            }
            if (vk == 0) { Log.Write("Hotkey not understood: " + cfg.Hotkey); return; }
            hotkeyOk = Native.RegisterHotKey(overlay.Handle, HotkeyId, mods, vk);
            if (!hotkeyOk) Log.Write("Hotkey " + cfg.Hotkey + " is already used by another app");
        }

        void SaveConfig()
        {
            try
            {
                cfg.Save();
                cfgWrite = File.GetLastWriteTimeUtc(cfg.Path);
            }
            catch (Exception ex) { Log.Write("Could not save settings: " + ex.Message); }
        }

        void ReloadConfigIfChanged()
        {
            DateTime t;
            try { t = File.GetLastWriteTimeUtc(cfg.Path); }
            catch { return; }
            if (t == cfgWrite) return;
            Config next;
            try { next = Config.Load(cfg.Path); }
            catch (IOException) { return; } // still being saved; try again shortly
            bool hotkeyChanged = !string.Equals(next.Hotkey, cfg.Hotkey, StringComparison.OrdinalIgnoreCase);
            bool startupChanged = next.StartWithWindows != cfg.StartWithWindows;
            cfg = next;
            cfgWrite = t;
            if (hotkeyChanged) RegisterHotkey();
            if (startupChanged) ApplyStartup();
            segs = null;
            UpdateMenu();
            Log.Write("Settings reloaded");
        }

        void ApplyStartup()
        {
            bool on = cfg.StartWithWindows;
            ThreadPool.QueueUserWorkItem(_ => { if (on) Startup.Enable(exePath); else Startup.Disable(); });
        }

        // ---- tray menu ----

        ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();
            var title = new ToolStripMenuItem("TinyFPS " + Application.ProductVersion) { Enabled = false };
            title.Font = new Font(title.Font, FontStyle.Bold);
            statusItem = new ToolStripMenuItem("Starting") { Enabled = false };
            menu.Items.Add(title);
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());

            miAuto = Item("Auto (show in games)", () => SetMode("auto"));
            miAlways = Item("Always show", () => SetMode("always"));
            miHidden = Item("Hidden", () => SetMode("hidden"));
            menu.Items.AddRange(new ToolStripItem[] { miAuto, miAlways, miHidden, new ToolStripSeparator() });

            var corner = new ToolStripMenuItem("Corner");
            foreach (var pair in new[] { new[] { "topright", "Top right" }, new[] { "topleft", "Top left" },
                                         new[] { "bottomright", "Bottom right" }, new[] { "bottomleft", "Bottom left" } })
            {
                string value = pair[0];
                ToolStripMenuItem mi = Item(pair[1], () => { cfg.Corner = value; Changed(); });
                cornerItems[value] = mi;
                corner.DropDownItems.Add(mi);
            }
            var size = new ToolStripMenuItem("Size");
            foreach (var pair in new[] { new object[] { 12, "Small" }, new object[] { 15, "Medium" }, new object[] { 20, "Large" } })
            {
                int px = (int)pair[0];
                ToolStripMenuItem mi = Item((string)pair[1], () => { cfg.FontSize = px; Changed(); });
                sizeItems[px] = mi;
                size.DropDownItems.Add(mi);
            }
            var extras = new ToolStripMenuItem("Extras");
            miFrameTime = Item("Frame time (ms)", () => { cfg.ShowFrameTime = !cfg.ShowFrameTime; Changed(); });
            miLow = Item("1% low FPS", () => { cfg.ShowOnePercentLow = !cfg.ShowOnePercentLow; Changed(); });
            extras.DropDownItems.AddRange(new ToolStripItem[] { miFrameTime, miLow });
            menu.Items.AddRange(new ToolStripItem[] { corner, size, extras, new ToolStripSeparator() });

            miStartup = Item("Start with Windows", () =>
            {
                cfg.StartWithWindows = !cfg.StartWithWindows;
                ApplyStartup();
                Changed();
            });
            menu.Items.Add(miStartup);
            menu.Items.Add(Item("Edit settings file", () => Open("notepad.exe", "\"" + cfg.Path + "\"")));
            menu.Items.Add(Item("Open log", () => Open("notepad.exe", "\"" + Log.FilePath + "\"")));
            // Through explorer.exe so the browser opens with normal rights, not this app's admin rights.
            menu.Items.Add(Item("Help (GitHub page)", () => Open("explorer.exe", "\"https://github.com/wahajahmed-ftw/TinyFPS\"")));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("Exit", () => ExitThread()));
            return menu;
        }

        static ToolStripMenuItem Item(string text, Action onClick)
        {
            var mi = new ToolStripMenuItem(text);
            mi.Click += (s, e) => onClick();
            return mi;
        }

        void Changed()
        {
            SaveConfig();
            segs = null;
            UpdateMenu();
        }

        void UpdateMenu()
        {
            miAuto.Checked = cfg.Mode == "auto";
            miAlways.Checked = cfg.Mode == "always";
            miHidden.Checked = cfg.Mode == "hidden";
            foreach (var kv in cornerItems) kv.Value.Checked = kv.Key == cfg.Corner;
            foreach (var kv in sizeItems) kv.Value.Checked = kv.Key == cfg.FontSize;
            miFrameTime.Checked = cfg.ShowFrameTime;
            miLow.Checked = cfg.ShowOnePercentLow;
            miStartup.Checked = cfg.StartWithWindows;
            miAuto.Text = "Auto (show in games)" + (hotkeyOk ? "    " + cfg.Hotkey + " to switch" : "");
        }

        static void Open(string exe, string args)
        {
            try { Process.Start(exe, args); }
            catch (Exception ex) { Log.Write("Could not open " + args + ": " + ex.Message); }
        }

        static Icon LoadIcon()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TinyFPS.app.ico"))
                    if (s != null) return new Icon(s, SystemInformation.SmallIconSize);
            }
            catch { }
            return SystemIcons.Application;
        }

        void Shutdown()
        {
            if (exiting) return;
            exiting = true;
            timer.Stop();
            if (hotkeyOk) Native.UnregisterHotKey(overlay.Handle, HotkeyId);
            tray.Visible = false;
            frames.Stop();
            Log.Write("Stopped");
        }

        protected override void ExitThreadCore()
        {
            Shutdown();
            tray.Dispose();
            overlay.Dispose();
            base.ExitThreadCore();
        }
    }
}
