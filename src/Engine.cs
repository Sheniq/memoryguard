using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MemoryGuard
{
    /// <summary>进程扫描器：把同名进程聚合成「软件」，并记录每个子进程的占用。</summary>
    public static class Scanner
    {
        /// <summary>产品描述缓存。进程名到描述的映射不会变，读一次即可，避免每轮都查模块信息。</summary>
        private static readonly Dictionary<string, string> DescCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static List<ProcGroup> Scan()
        {
            List<ProcGroup> result = new List<ProcGroup>();
            Dictionary<string, ProcGroup> map = new Dictionary<string, ProcGroup>();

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
                        if (ProtectedProcesses.IsProtected(key)) continue;

                        long ws = 0, pv = 0;
                        try { ws = p.WorkingSet64; } catch { }
                        try { pv = p.PrivateMemorySize64; } catch { }

                        ProcGroup g;
                        if (!map.TryGetValue(key, out g))
                        {
                            g = new ProcGroup();
                            g.Key = key;
                            g.Name = name;
                            g.Desc = Describe(p, key);
                            map[key] = g;
                            result.Add(g);
                        }

                        PidInfo it = new PidInfo();
                        it.Pid = p.Id;
                        it.WorkingMB = ws / (1024 * 1024);
                        it.PrivateMB = pv / (1024 * 1024);
                        g.Items.Add(it);

                        g.WorkingMB += it.WorkingMB;
                        g.PrivateMB += it.PrivateMB;
                    }
                    catch { }
                }
            }
            finally
            {
                foreach (Process p in all) { try { p.Dispose(); } catch { } }
            }

            foreach (ProcGroup g in result)
            {
                // 子进程按占用从大到小排，展开时一眼看到大头
                g.Items.Sort(delegate (PidInfo a, PidInfo b)
                {
                    int c = b.WorkingMB.CompareTo(a.WorkingMB);
                    return c != 0 ? c : a.Pid.CompareTo(b.Pid);
                });
                // 占用最大的那个保留工作集，其余压缩，避免整个软件被换出后无法响应
                if (g.Items.Count > 1) g.Items[0].IsMain = true;
            }

            result.Sort(delegate (ProcGroup a, ProcGroup b)
            {
                return b.WorkingMB.CompareTo(a.WorkingMB);
            });
            return result;
        }

        private static string Describe(Process p, string key)
        {
            string d;
            if (DescCache.TryGetValue(key, out d)) return d;

            d = "";
            try
            {
                FileVersionInfo vi = p.MainModule.FileVersionInfo;
                if (vi != null && !string.IsNullOrEmpty(vi.FileDescription))
                    d = vi.FileDescription.Trim();
            }
            catch { }

            DescCache[key] = d;
            return d;
        }
    }

    /// <summary>限制执行器。</summary>
    public static class Limiter
    {
        /// <summary>
        /// 对一个软件分组施加限制，返回被压缩的进程数。
        /// 组内最大的进程只降级不压缩，避免切回界面时整屏重绘。
        /// </summary>
        public static int ApplyGroup(ProcGroup g, bool useEco, bool lowerPriority)
        {
            if (g == null || g.Items.Count == 0) return 0;

            int trimmed = 0;
            foreach (PidInfo it in g.Items)
            {
                if (useEco) Native.SetEcoQos(it.Pid, true);

                if (lowerPriority)
                {
                    try
                    {
                        using (Process p = Process.GetProcessById(it.Pid))
                            p.PriorityClass = ProcessPriorityClass.BelowNormal;
                    }
                    catch { }
                }

                if (!it.IsMain)
                {
                    if (Native.TrimWorkingSet(it.Pid)) trimmed++;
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
        /// <summary>当前前台窗口所属进程名（不含 .exe），前台程序不参与限制。</summary>
        public string ForegroundExe = "";
        public bool LimitingActive;
        public int LimitedGroupCount;
        public long LimitedSavedMB;

        /// <summary>最近一次操作日志（供界面显示）。</summary>
        public string LastMessage = "";

        private HashSet<int> _limitedPids = new HashSet<int>();
        private Dictionary<string, DateTime> _lastTrim = new Dictionary<string, DateTime>();

        /// <summary>同一个软件两次压缩的最小间隔，避免反复换入换出造成抖动。</summary>
        private const int TrimCooldownSeconds = 10;

        public Monitor(AppConfig cfg) { Config = cfg; }

        public void Tick()
        {
            Groups = Scanner.Scan();

            string title, exe;
            FullscreenActive = Native.IsForegroundFullscreen(out title, out exe);
            FullscreenTitle = title;
            ForegroundExe = string.IsNullOrEmpty(exe) ? Native.GetForegroundProcessName() : exe;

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

            string fgKey = (ForegroundExe ?? "").ToLowerInvariant();

            foreach (ProcGroup g in Groups)
            {
                if (g.Items.Count == 0) continue;
                if (ProtectedProcesses.IsProtected(g.Key)) continue;

                // 前台程序（正在玩的游戏、正在用的软件）永远不动
                if (g.Key == fgKey) continue;

                // 用户手动排除的软件
                if (!Config.IsEnabled(g.Key)) continue;

                long limit = Config.LimitFor(g.Key);
                if (g.WorkingMB <= limit) continue;   // 未超限，完全不打扰

                // 冷却：刚压过的先等一会儿，防止反复换入换出
                DateTime last;
                if (_lastTrim.TryGetValue(g.Key, out last) &&
                    (DateTime.Now - last).TotalSeconds < TrimCooldownSeconds)
                {
                    groups++;   // 仍算在被限制的范围内，只是这轮不重复压缩
                    foreach (PidInfo it in g.Items) _limitedPids.Add(it.Pid);
                    continue;
                }

                long before = g.WorkingMB;
                int t = Limiter.ApplyGroup(g, Config.UseEcoQos, Config.LowerPriority);
                trimmedCount += t;
                _lastTrim[g.Key] = DateTime.Now;

                foreach (PidInfo it in g.Items) _limitedPids.Add(it.Pid);

                long after = 0;
                foreach (PidInfo it in g.Items)
                {
                    try
                    {
                        using (Process p = Process.GetProcessById(it.Pid))
                            after += p.WorkingSet64 / (1024 * 1024);
                    }
                    catch { }
                }
                savedTotal += Math.Max(0, before - after);
                groups++;
            }

            // 全屏期间只要还挂着被限制的进程，就保持「限制中」状态，避免临界抖动
            LimitingActive = groups > 0 || _limitedPids.Count > 0;
            LimitedGroupCount = groups;
            LimitedSavedMB = savedTotal;

            // 只在真正压缩了内存时写日志
            if (trimmedCount > 0)
            {
                LastMessage = string.Format("{0} 限制 {1} 个软件，压缩 {2} 个进程，释放约 {3} MB",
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
