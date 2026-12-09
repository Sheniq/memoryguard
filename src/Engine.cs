using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace MemoryGuard
{
    /// <summary>进程扫描器：把同名进程聚合成「软件」，并记录每个子进程的占用。</summary>
    public static class Scanner
    {
        /// <summary>产品描述缓存。进程名到描述的映射不会变，读一次即可，避免每轮都查模块信息。</summary>
        private static readonly Dictionary<string, string> DescCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>是否在列表里显示 Windows 进程（像任务管理器那样）。只显示，不限制。</summary>
        public static bool ShowSystemProcesses = true;

        public static List<ProcGroup> Scan()
        {
            List<ProcGroup> result = new List<ProcGroup>();
            Dictionary<string, ProcGroup> map = new Dictionary<string, ProcGroup>();
            HashSet<int> withWindow = Native.PidsWithVisibleWindow();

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

                        // 系统进程也显示出来（像任务管理器那样分到「Windows 进程」），
                        // 但标记为不可限制，绝不施加任何压缩或降级。
                        bool sys = ProtectedProcesses.IsSystemProcess(key, p);
                        if (sys && !ShowSystemProcesses) continue;

                        long ws = 0, pv = 0;
                        try { ws = p.WorkingSet64; } catch { }
                        try { pv = p.PrivateMemorySize64; } catch { }

                        int pid = 0;
                        try { pid = p.Id; } catch { }

                        ProcGroup g;
                        if (!map.TryGetValue(key, out g))
                        {
                            g = new ProcGroup();
                            g.Key = key;
                            g.Name = name;
                            g.Desc = Describe(p, key);
                            g.Limitable = !sys;
                            g.Category = sys ? 2 : 1;
                            map[key] = g;
                            result.Add(g);
                        }

                        // 同名进程里只要有一个带可见窗口，整组算「应用」
                        if (!sys && withWindow.Contains(pid)) g.Category = 0;

                        PidInfo it = new PidInfo();
                        it.Pid = pid;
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
                if (a.Category != b.Category) return a.Category.CompareTo(b.Category);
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
        private Dictionary<string, DateTime> _nextTrim = new Dictionary<string, DateTime>();
        /// <summary>手动执行后的保持截止时间。</summary>
        private DateTime _manualHold = DateTime.MinValue;

        /// <summary>压得下去之后，多久才允许再看一次。</summary>
        private const int BackoffNormalSeconds = 120;
        /// <summary>压完依然超限（软件确实需要这么多内存），多久内不再折腾它。</summary>
        private const int BackoffStuckSeconds = 600;

        public Monitor(AppConfig cfg) { Config = cfg; }

        /// <summary>
        /// 手动立即执行一次：不看全屏状态，直接按当前规则压一轮。
        /// 保护判据（系统进程、前台程序、用户排除）照常生效。
        /// </summary>
        public void ApplyOnce()
        {
            if (Config != null && Config.Paused) return;
            Groups = Scanner.Scan();
            Apply();
            // 手动执行后保持一段时间，避免下一轮扫描立刻"解除限制"造成日志自相矛盾
            _manualHold = DateTime.Now.AddSeconds(60);
        }

        public void Tick()
        {
            Groups = Scanner.Scan();

            string title, exe;
            FullscreenActive = Native.IsForegroundFullscreen(out title, out exe);
            FullscreenTitle = title;
            ForegroundExe = string.IsNullOrEmpty(exe) ? Native.GetForegroundProcessName() : exe;

            bool shouldLimit = !Config.Paused &&
                               ((Config.OnlyInFullscreen ? FullscreenActive : true) ||
                                DateTime.Now < _manualHold);

            if (shouldLimit) Apply();
            else ReleaseAll();
        }

        private void Apply()
        {
            long savedTotal = 0;
            int groups = 0;
            int trimmedCount = 0;
            List<string> names = new List<string>();

            string fgKey = (ForegroundExe ?? "").ToLowerInvariant();

            foreach (ProcGroup g in Groups)
            {
                if (g.Items.Count == 0) continue;
                // 扫描阶段已过滤系统进程，这里再兜一次，防止旧配置里残留系统进程的规则
                if (!g.Limitable) continue;
                if (ProtectedProcesses.IsProtected(g.Key)) continue;

                // 前台程序（正在玩的游戏、正在用的软件）永远不动
                if (g.Key == fgKey) continue;

                // 用户手动排除的软件
                if (!Config.IsEnabled(g.Key)) continue;

                long limit = Config.LimitFor(g.Key);
                if (g.WorkingMB <= limit) continue;   // 未超限，完全不打扰

                // 退避：压过一次就等，绝不每几秒重压。这是「飞书变卡」的根因——
                // 一个几百 MB 的软件压到 100 MB 后必然重新加载，反复压会让它一直从硬盘读页面。
                DateTime next;
                if (_nextTrim.TryGetValue(g.Key, out next) && DateTime.Now < next)
                {
                    groups++;   // 仍算在被限制的范围内，只是这轮不重复压缩
                    foreach (PidInfo it in g.Items) _limitedPids.Add(it.Pid);
                    continue;
                }

                long before = g.WorkingMB;
                int t = Limiter.ApplyGroup(g, Config.UseEcoQos, Config.LowerPriority);
                trimmedCount += t;
                if (t > 0) names.Add(g.Name);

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

                // 压完还远超上限，说明这个软件确实需要那么多内存，长期退避；
                // 压得下去的，按常规间隔再看一次。
                _nextTrim[g.Key] = DateTime.Now.AddSeconds(
                    after > limit ? BackoffStuckSeconds : BackoffNormalSeconds);

                groups++;
            }

            // 全屏期间只要还挂着被限制的进程，就保持「限制中」状态，避免临界抖动
            LimitingActive = groups > 0 || _limitedPids.Count > 0;
            LimitedGroupCount = groups;
            LimitedSavedMB = savedTotal;

            // 只在真正压缩了内存时写日志，并带上软件名，方便事后核对压的是谁
            if (trimmedCount > 0)
            {
                StringBuilder who = new StringBuilder();
                int show = Math.Min(names.Count, 6);
                for (int i = 0; i < show; i++)
                {
                    if (i > 0) who.Append('、');
                    who.Append(names[i]);
                }
                if (names.Count > show) who.Append(" 等");

                LastMessage = string.Format("{0} 限制 {1} 个软件，压缩 {2} 个进程，释放约 {3} MB{4}",
                    DateTime.Now.ToString("HH:mm:ss"), groups, trimmedCount, savedTotal,
                    who.Length > 0 ? "（" + who + "）" : "");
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
            _nextTrim.Clear();
            _manualHold = DateTime.MinValue;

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
