using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace TinyFPS
{
    class FrameStats
    {
        public double Fps;
        public double FrameMs;
        public double OnePercentLow;   // 0 when not computed
    }

    // Runs PresentMon hidden, reads its CSV rows (one row per frame any app presents)
    // and keeps the last few seconds of frame times per process.
    class FrameSource
    {
        const string SessionName = "TinyFPS";
        const long KeepMs = 10000;

        // Only frame timing is needed: GPU, display and input tracking stay off to keep PresentMon light.
        const string Args =
            "--output_stdout --no_console_stats --no_track_display --no_track_gpu --no_track_input " +
            "--session_name " + SessionName + " --stop_existing_session";

        struct Frame { public long T; public double Ms; }

        class ProcFrames
        {
            public string Name;
            public long LastMs;
            public readonly Dictionary<string, Queue<Frame>> Chains = new Dictionary<string, Queue<Frame>>();
        }

        class Columns
        {
            public int App = -1, Pid = -1, Swap = -1, Ms = -1, Busy = -1, Wait = -1, Count;

            public bool Usable { get { return Pid >= 0 && (Ms >= 0 || (Busy >= 0 && Wait >= 0)); } }

            public static Columns Parse(string header)
            {
                string[] h = header.Split(',');
                var c = new Columns { Count = h.Length };
                for (int i = 0; i < h.Length; i++)
                {
                    switch (h[i].Trim())
                    {
                        case "Application": c.App = i; break;
                        case "ProcessID": c.Pid = i; break;
                        case "SwapChainAddress": c.Swap = i; break;
                        case "MsBetweenPresents": c.Ms = i; break;
                        case "MsCPUBusy": c.Busy = i; break;
                        case "MsCPUWait": c.Wait = i; break;
                    }
                }
                return c;
            }
        }

        readonly string exePath;
        readonly object gate = new object();
        readonly Dictionary<uint, ProcFrames> procs = new Dictionary<uint, ProcFrames>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        IntPtr job;
        Thread thread;
        volatile Process proc;
        volatile bool stopping;

        public volatile string Status = "Starting";
        public volatile bool Healthy;

        public FrameSource(string presentMonPath) { exePath = presentMonPath; }

        public void Start()
        {
            job = Native.CreateKillOnCloseJob();
            thread = new Thread(Run) { IsBackground = true, Name = "PresentMon reader" };
            thread.Start();
        }

        public void Stop()
        {
            stopping = true;
            Process p = proc;
            if (p != null)
            {
                try { if (!p.HasExited) p.Kill(); } catch { }
            }
            // Killing PresentMon leaves its trace session behind; ask it to close the session.
            try
            {
                var psi = new ProcessStartInfo(exePath, "--terminate_existing_session --session_name " + SessionName)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process t = Process.Start(psi)) t.WaitForExit(3000);
            }
            catch { }
        }

        void Run()
        {
            int backoff = 2000;
            while (!stopping)
            {
                var started = DateTime.UtcNow;
                try { RunOnce(); }
                catch (Exception ex)
                {
                    Status = "PresentMon failed: " + ex.Message;
                    Log.Write(Status);
                }
                Healthy = false;
                if (stopping) break;
                if ((DateTime.UtcNow - started).TotalSeconds > 60) backoff = 2000;
                Thread.Sleep(backoff);
                backoff = Math.Min(backoff * 2, 60000);
            }
        }

        void RunOnce()
        {
            if (!File.Exists(exePath)) throw new FileNotFoundException("PresentMon.exe not found next to the app");

            var psi = new ProcessStartInfo(exePath, Args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(exePath)
            };
            var errors = new StringBuilder();
            using (Process p = Process.Start(psi))
            {
                proc = p;
                if (job != IntPtr.Zero) Native.AssignProcessToJobObject(job, p.Handle);
                p.ErrorDataReceived += (s, e) =>
                {
                    if (e.Data == null) return;
                    lock (errors) { if (errors.Length < 4000) errors.AppendLine(e.Data.Trim()); }
                };
                p.BeginErrorReadLine();
                Log.Write("PresentMon started (pid " + p.Id + ")");

                Columns cols = null;
                long rows = 0;
                string line;
                while ((line = p.StandardOutput.ReadLine()) != null)
                {
                    if (cols == null)
                    {
                        if (!line.StartsWith("Application,")) continue;
                        cols = Columns.Parse(line);
                        Log.Write("PresentMon columns: " + line);
                        if (!cols.Usable) throw new InvalidDataException("PresentMon output has no frame time column");
                        Status = "Running";
                        Healthy = true;
                        continue;
                    }
                    if (AddRow(line, cols)) rows++;
                    if (rows == 1) Log.Write("First frame received");
                }
                p.WaitForExit(5000);
                string err;
                lock (errors) err = errors.ToString().Trim();
                int code = p.HasExited ? p.ExitCode : -1;
                if (!stopping)
                {
                    Status = err.Length > 0 ? "PresentMon: " + FirstLine(err) : "PresentMon stopped (code " + code + ")";
                    Log.Write("PresentMon exited, code " + code + ", " + rows + " frames read. " + err);
                }
                proc = null;
            }
        }

        static string FirstLine(string s)
        {
            int nl = s.IndexOfAny(new[] { '\r', '\n' });
            return nl < 0 ? s : s.Substring(0, nl);
        }

        bool AddRow(string line, Columns c)
        {
            string[] f = line.Split(',');
            if (f.Length < c.Count) return false;

            uint pid;
            if (!uint.TryParse(f[c.Pid], NumberStyles.Integer, CultureInfo.InvariantCulture, out pid)) return false;

            double ms;
            if (c.Ms >= 0)
            {
                if (!TryNum(f[c.Ms], out ms)) return false;
            }
            else
            {
                double busy, wait;
                if (!TryNum(f[c.Busy], out busy) || !TryNum(f[c.Wait], out wait)) return false;
                ms = busy + wait;
            }
            if (ms <= 0 || ms > 5000) return false;

            string chain = c.Swap >= 0 ? f[c.Swap] : "";
            long now = clock.ElapsedMilliseconds;

            lock (gate)
            {
                ProcFrames pf;
                if (!procs.TryGetValue(pid, out pf))
                {
                    pf = new ProcFrames();
                    procs[pid] = pf;
                }
                if (c.App >= 0) pf.Name = f[c.App];
                pf.LastMs = now;

                Queue<Frame> q;
                if (!pf.Chains.TryGetValue(chain, out q))
                {
                    q = new Queue<Frame>();
                    pf.Chains[chain] = q;
                }
                q.Enqueue(new Frame { T = now, Ms = ms });
                while (q.Count > 0 && q.Peek().T < now - KeepMs) q.Dequeue();
            }
            return true;
        }

        static bool TryNum(string s, out double v)
        {
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        // True when the process has shown a frame in the last 2.5 seconds.
        public bool IsPresenting(uint pid)
        {
            lock (gate)
            {
                ProcFrames pf;
                return procs.TryGetValue(pid, out pf) && clock.ElapsedMilliseconds - pf.LastMs < 2500;
            }
        }

        public FrameStats Get(uint pid, bool wantLow)
        {
            lock (gate)
            {
                ProcFrames pf;
                if (!procs.TryGetValue(pid, out pf)) return null;
                long now = clock.ElapsedMilliseconds;

                // A game can own several swap chains (launcher, overlay); the busiest one is the game itself.
                Queue<Frame> best = null;
                int bestCount = -1;
                foreach (Queue<Frame> q in pf.Chains.Values)
                {
                    int n = CountSince(q, now - 1500);
                    if (n > bestCount) { best = q; bestCount = n; }
                }
                if (best == null || best.Count == 0) return null;

                // PresentMon delivers rows in small bursts, so average over a short window, widening it at low FPS.
                int count; double sum;
                SumSince(best, now - 1500, out count, out sum);
                if (count < 3) SumSince(best, now - 3000, out count, out sum);
                if (count == 0 || sum <= 0) return null;

                var st = new FrameStats { Fps = count * 1000.0 / sum, FrameMs = sum / count };
                if (wantLow && best.Count >= 20)
                {
                    var times = new double[best.Count];
                    int i = 0;
                    foreach (Frame fr in best) times[i++] = fr.Ms;
                    Array.Sort(times);
                    double p99 = times[(int)Math.Floor(0.99 * (times.Length - 1))];
                    if (p99 > 0) st.OnePercentLow = 1000.0 / p99;
                }
                return st;
            }
        }

        static int CountSince(Queue<Frame> q, long since)
        {
            int n = 0;
            foreach (Frame f in q) if (f.T >= since) n++;
            return n;
        }

        static void SumSince(Queue<Frame> q, long since, out int count, out double sum)
        {
            count = 0;
            sum = 0;
            foreach (Frame f in q)
            {
                if (f.T < since) continue;
                count++;
                sum += f.Ms;
            }
        }

        // Drops processes that stopped presenting a while ago.
        public void Cleanup()
        {
            lock (gate)
            {
                long cutoff = clock.ElapsedMilliseconds - 30000;
                var dead = new List<uint>();
                foreach (var kv in procs) if (kv.Value.LastMs < cutoff) dead.Add(kv.Key);
                foreach (uint pid in dead) procs.Remove(pid);
            }
        }

        // For the debug log: every process currently presenting, with its FPS.
        public string Describe()
        {
            var parts = new List<string>();
            List<uint> pids;
            lock (gate) pids = new List<uint>(procs.Keys);
            foreach (uint pid in pids)
            {
                if (!IsPresenting(pid)) continue;
                FrameStats st = Get(pid, false);
                string name;
                lock (gate) { ProcFrames pf; name = procs.TryGetValue(pid, out pf) ? pf.Name : "?"; }
                parts.Add(name + "(" + pid + ")=" + (st == null ? "?" : Math.Round(st.Fps).ToString(CultureInfo.InvariantCulture)));
            }
            return parts.Count == 0 ? "(none)" : string.Join(", ", parts);
        }
    }
}
