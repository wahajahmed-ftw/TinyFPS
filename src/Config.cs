using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TinyFPS
{
    // Settings live in %APPDATA%\TinyFPS\config.ini, as plain key=value lines the user can edit.
    class Config
    {
        public const string DefaultIgnore =
            "explorer.exe, dwm.exe, searchhost.exe, startmenuexperiencehost.exe, shellexperiencehost.exe, " +
            "textinputhost.exe, lockapp.exe, applicationframehost.exe, " +
            "chrome.exe, msedge.exe, firefox.exe, opera.exe, opera_gx.exe, brave.exe, vivaldi.exe, " +
            "vlc.exe, mpc-hc64.exe, mpc-be64.exe, potplayermini64.exe, wmplayer.exe, microsoft.media.player.exe, " +
            "stremio.exe, stremio-shell-ng.exe, mpv.exe, kodi.exe, plex.exe, plex htpc.exe, msedgewebview2.exe, " +
            "discord.exe, obs64.exe, spotify.exe, code.exe, claude.exe, ms-teams.exe, slack.exe, whatsapp.exe, telegram.exe, " +
            "steam.exe, steamwebhelper.exe, epicgameslauncher.exe, battle.net.exe, eadesktop.exe, " +
            "galaxyclient.exe, ubisoftconnect.exe, riotclientservices.exe, riotclientux.exe";

        public string Path;
        public bool IsNew;                    // true when this run created the file (first launch)

        public string Mode = "auto";          // auto | always | hidden
        public string Corner = "topright";    // topright | topleft | bottomright | bottomleft
        public int Margin = 10;
        public int FontSize = 15;             // pixels at 100% display scaling
        public int BackgroundOpacity = 140;   // 0 (none) .. 255 (solid)
        public bool ShowFrameTime = false;
        public bool ShowOnePercentLow = false;
        public int GoodFps = 60;
        public int OkFps = 30;
        public string Hotkey = "Ctrl+Shift+F11";
        public bool StartWithWindows = true;
        public bool DebugLog = false;
        public HashSet<string> Ignore = ParseList(DefaultIgnore);
        public HashSet<string> AlwaysShow = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static Config Load(string path)
        {
            var c = new Config();
            c.Path = path;
            if (!File.Exists(path))
            {
                c.IsNew = true;
                c.Save();
                return c;
            }
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "mode": c.Mode = Pick(val, c.Mode, "auto", "always", "hidden"); break;
                    case "corner": c.Corner = Pick(val, c.Corner, "topright", "topleft", "bottomright", "bottomleft"); break;
                    case "margin": c.Margin = Int(val, c.Margin, 0, 500); break;
                    case "fontsize": c.FontSize = Int(val, c.FontSize, 8, 72); break;
                    case "backgroundopacity": c.BackgroundOpacity = Int(val, c.BackgroundOpacity, 0, 255); break;
                    case "showframetime": c.ShowFrameTime = Bool(val, c.ShowFrameTime); break;
                    case "showonepercentlow": c.ShowOnePercentLow = Bool(val, c.ShowOnePercentLow); break;
                    case "goodfps": c.GoodFps = Int(val, c.GoodFps, 1, 1000); break;
                    case "okfps": c.OkFps = Int(val, c.OkFps, 1, 1000); break;
                    case "hotkey": c.Hotkey = val; break;
                    case "startwithwindows": c.StartWithWindows = Bool(val, c.StartWithWindows); break;
                    case "debuglog": c.DebugLog = Bool(val, c.DebugLog); break;
                    case "ignore": c.Ignore = ParseList(val); break;
                    case "alwaysshow": c.AlwaysShow = ParseList(val); break;
                }
            }
            return c;
        }

        public void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# TinyFPS settings. Save this file and the overlay picks up the changes within a few seconds.");
            sb.AppendLine();
            sb.AppendLine("# auto = show only while a game is in front | always = show on every app | hidden");
            sb.AppendLine("mode=" + Mode);
            sb.AppendLine("# topright | topleft | bottomright | bottomleft");
            sb.AppendLine("corner=" + Corner);
            sb.AppendLine("# distance from the screen (or game window) edge, in pixels");
            sb.AppendLine("margin=" + Margin);
            sb.AppendLine("# text size in pixels at 100% display scaling");
            sb.AppendLine("fontSize=" + FontSize);
            sb.AppendLine("# background darkness: 0 = no background, 255 = solid black");
            sb.AppendLine("backgroundOpacity=" + BackgroundOpacity);
            sb.AppendLine("# extras, off by default");
            sb.AppendLine("showFrameTime=" + B(ShowFrameTime));
            sb.AppendLine("showOnePercentLow=" + B(ShowOnePercentLow));
            sb.AppendLine("# FPS colour: green at goodFps and above, yellow at okFps and above, red below");
            sb.AppendLine("goodFps=" + GoodFps);
            sb.AppendLine("okFps=" + OkFps);
            sb.AppendLine("# switches mode: auto -> always -> hidden. Modifiers: Ctrl, Alt, Shift, Win");
            sb.AppendLine("hotkey=" + Hotkey);
            sb.AppendLine("startWithWindows=" + B(StartWithWindows));
            sb.AppendLine("# writes extra detection details to tinyfps.log");
            sb.AppendLine("debugLog=" + B(DebugLog));
            sb.AppendLine();
            sb.AppendLine("# apps that never count as games (exe names, comma separated)");
            sb.AppendLine("ignore=" + string.Join(", ", Sorted(Ignore)));
            sb.AppendLine("# apps that always count as games, even in a small window (e.g. minecraft.exe, javaw.exe)");
            sb.AppendLine("alwaysShow=" + string.Join(", ", Sorted(AlwaysShow)));
            File.WriteAllText(Path, sb.ToString());
        }

        static HashSet<string> ParseList(string s)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in s.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = part.Trim();
                if (name.Length > 0) set.Add(name);
            }
            return set;
        }

        static List<string> Sorted(HashSet<string> set)
        {
            var list = new List<string>(set);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        static string Pick(string val, string fallback, params string[] allowed)
        {
            string v = val.ToLowerInvariant().Replace("-", "").Replace(" ", "");
            foreach (string a in allowed) if (a == v) return a;
            return fallback;
        }

        static int Int(string val, int fallback, int min, int max)
        {
            int n;
            if (!int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return fallback;
            return Math.Max(min, Math.Min(max, n));
        }

        static bool Bool(string val, bool fallback)
        {
            string v = val.ToLowerInvariant();
            if (v == "true" || v == "yes" || v == "1" || v == "on") return true;
            if (v == "false" || v == "no" || v == "0" || v == "off") return false;
            return fallback;
        }

        static string B(bool b) { return b ? "true" : "false"; }
    }
}
