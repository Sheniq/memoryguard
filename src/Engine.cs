using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MemoryGuard
{
    /// <summary>进程扫描器：把同名进程聚合成组，并识别出主进程。</summary>
    public static class Scanner
    {
        public static List<ProcGroup> Scan()
        {
            List<ProcGroup> result = new List<ProcGroup>();
            Dictionary<string, ProcGroup> map = new Dictionary<string, ProcGroup>();
            Dictionary<string, DateTime> firstSeen = new Dictionary<string, DateTime>();

            Process[] all = Process.GetProcesses();
            try
            {
                foreach (Process p in all)
                {
                    try
                    {
                        string name = p.ProcessName;
                        if (string.IsNullOrEmpty(name)) continue;

                        string key = name.ToLowerInvariant();
                        if (BuiltinRules.IsProtected(key)) continue;

                        long ws = 0, pv = 0;
                        DateTime started = DateTime.MaxValue;

                        try { ws = p.WorkingSet64; } catch { }
                        try { pv = p.PrivateMemorySize64; } catch { }
                        try { started = p.StartTime; } catch { }

                        ProcGroup g;
                        if (!map.TryGetValue(key, out g))
                        {
                            g = new ProcGroup();
                            g.Key = key;
                            g.Name = name;
                            map[key] = g;
                            result.Add(g);
                            firstSeen[key] = DateTime.MaxValue;
                        }

                        g.Pids.Add(p.Id);
                        g.WorkingMB += ws / (1024 * 1024);
                        g.PrivateMB += pv / (1024 * 1024);

                        // 组内最早启动的进程即主进程（容器/子进程都由它拉起）
                        if (started < firstSeen[key])
                        {
                            firstSeen[key] = started;
                            g.MainPid = p.Id;
                        }
                    }
                    catch { }
                }
            }
            finally
            {
                foreach (Process p in all) { try { p.Dispose(); } catch { } }
            }

            result.Sort(delegate (ProcGroup a, ProcGroup b)
            {
                return b.WorkingMB.CompareTo(a.WorkingMB);
            });
            return result;
        }
    }

    /// <summary>限制执行器。</summary>
    public static class Limiter
    {
        /// <summary>
        /// 对一组进程施加限制。返回被压缩的进程数。
        /// 主进程只降级不压缩，避免切回界面时整屏重绘。
        /// </summary>
        public static int ApplyGroup(ProcGroup g, long limitMB, bool useEco, bool lowerPriority)
        {
            if (g == null || g.Pids.Count == 0) return 0;
            bool overLimit = g.WorkingMB > limitMB;

            int trimmed = 0;
            foreach (int pid in g.Pids)
            {
                if (useEco) Native.SetEcoQos(pid, true);

                if (lowerPriority)
                {
                    try
                    {
                        using (Process p = Process.GetProcessById(pid))
                            p.PriorityClass = ProcessPriorityClass.BelowNormal;
                    }
                    catch { }
                }

                if (overLimit && pid != g.MainPid)
                {
                    if (Native.TrimWorkingSet(pid)) trimmed++;
                }
            }
            return trimmed;
        }

        /// <summary>解除限制并把优先级恢复正常。</summary>
        public static void Release(IEnumerable<int> pids)
        {
            if (pids == null) return;
            foreach (int pid in pids)
            {
                Native.SetEcoQos(pid, false);
                try
                {
                    using (Process p = Process.GetProcessById(pid))
                        p.PriorityClass = ProcessPriorityClass.Normal;
                }
                catch { }
            }
        }
    }

    /// <summary>监控核心：定时扫描 → 判断全屏 → 施加/解除限制。</summary>
    public class Monitor
    {
        public AppConfig Config;
        public List<ProcGroup> Groups = new List<ProcGroup>();

        public bool FullscreenActive;
        public string FullscreenTitle = "";
        public string FullscreenExe = "";
        public bool LimitingActive;
        public int LimitedGroupCount;
        public long LimitedSavedMB;

        /// <summary>最近一次操作日志（供界面显示）。</summary>
        public string LastMessage = "";

        private HashSet<int> _limitedPids = new HashSet<int>();
        private Dictionary<string, DateTime> _lastTrim = new Dictionary<string, DateTime>();

        /// <summary>同一组进程两次压缩的最小间隔，避免反复换入换出造成抖动。</summary>
        private const int TrimCooldownSeconds = 10;

        public Monitor(AppConfig cfg) { Config = cfg; }

        public void Tick()
        {
            Groups = Scanner.Scan();

            string title, exe;
            FullscreenActive = Native.IsForegroundFullscreen(out title, out exe);
            FullscreenTitle = title;
            FullscreenExe = exe;

            bool shouldLimit = !Config.Paused &&
                               (Config.OnlyInFullscreen ? FullscreenActive : true);

            if (shouldLimit) Apply();
            else ReleaseAll();
        }

        private void Apply()
        {
            long savedTotal = 0;
            int groups = 0;
            int trimmedCount = 0;

            foreach (ProcGroup g in Groups)
            {
                ProcRule rule = Config.FindRule(g.Key);
                if (rule == null || !rule.Enabled) continue;
                if (BuiltinRules.IsProtected(g.Key)) continue;

                long limit = rule.LimitMB > 0 ? rule.LimitMB : Config.DefaultLimitMB;
                if (g.WorkingMB <= limit) continue;   // 未超限，完全不打扰

                // 冷却：刚压过的组先等一会儿，防止反复换入换出
                DateTime last;
                if (_lastTrim.TryGetValue(g.Key, out last) &&
                    (DateTime.Now - last).TotalSeconds < TrimCooldownSeconds)
                {
                    groups++;   // 仍算在被限制的范围内，只是这轮不重复压缩
                    foreach (int pid in g.Pids) _limitedPids.Add(pid);
                    continue;
                }

                long before = g.WorkingMB;
                int t = Limiter.ApplyGroup(g, limit, Config.UseEcoQos, Config.LowerPriority);
                trimmedCount += t;
                _lastTrim[g.Key] = DateTime.Now;

                foreach (int pid in g.Pids) _limitedPids.Add(pid);

                long after = 0;
                foreach (int pid in g.Pids)
                {
                    try
                    {
                        using (Process p = Process.GetProcessById(pid))
                            after += p.WorkingSet64 / (1024 * 1024);
                    }
                    catch { }
                }
                savedTotal += Math.Max(0, before - after);
                groups++;
            }

            // 全屏期间只要还挂着被限制的进程，就保持"限制中"状态，避免临界抖动
            LimitingActive = groups > 0 || _limitedPids.Count > 0;
            LimitedGroupCount = groups;
            LimitedSavedMB = savedTotal;

            // 只有真正压缩了内存才写日志；进出限制状态由 Release 单独记录
            if (trimmedCount > 0)
            {
                LastMessage = string.Format("{0} 限制 {1} 组进程，压缩 {2} 个，释放约 {3} MB",
                    DateTime.Now.ToString("HH:mm:ss"), groups, trimmedCount, savedTotal);
            }
        }

        private void ReleaseAll()
        {
            if (_limitedPids.Count == 0)
            {
                LimitingActive = false;
                LimitedGroupCount = 0;
                LimitedSavedMB = 0;
                return;
            }

            Limiter.Release(_limitedPids);
            LastMessage = string.Format("{0} 解除限制，恢复 {1} 个进程",
                DateTime.Now.ToString("HH:mm:ss"), _limitedPids.Count);
            _limitedPids.Clear();
            _lastTrim.Clear();

            LimitingActive = false;
            LimitedGroupCount = 0;
            LimitedSavedMB = 0;
        }

        /// <summary>程序退出时务必调用，保证不留下降级状态。</summary>
        public void Shutdown()
        {
            ReleaseAll();
        }
    }
}
