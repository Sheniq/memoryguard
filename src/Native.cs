using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace MemoryGuard
{
    /// <summary>一次全屏检测的完整结果，供界面自检显示。</summary>
    internal class FullscreenProbe
    {
        public bool HasWindow;
        public string Title = "";
        public string Exe = "";
        public string ClassName = "";
        public bool Visible;
        public bool Iconic;
        public bool HasCaption;
        public Native.RECT Window;
        public Native.RECT Monitor;
        public Native.RECT Work;
        public Native.RECT Virtual;
        public bool CoversMonitor;
        public bool CoversWork;
        public bool CoversVirtual;
        /// <summary>最终判定：是否处于全屏。</summary>
        public bool IsFullscreen;
        /// <summary>判定依据的人话说明。</summary>
        public string Reason = "";
    }

    /// <summary>Win32 互操作层。编译目标 .NET Framework 4.8，使用 C# 5 语法。</summary>
    internal static class Native
    {
        // ---------- 结构体 ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POWER_THROTTLING_STATE
        {
            public uint Version;
            public uint ControlMask;
            public uint StateMask;
        }

        // ---------- 常量 ----------
        public const uint PROCESS_SET_QUOTA = 0x0100;
        public const uint PROCESS_SET_INFORMATION = 0x0200;
        public const uint PROCESS_QUERY_INFORMATION = 0x0400;
        public const uint PROCESS_QUERY_LIMITED = 0x1000;

        private const uint ECOQOS_EXECUTION_SPEED = 0x1;
        private const int ProcessPowerThrottling = 4;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int GWL_STYLE = -16;
        private const int WS_CAPTION = 0x00C00000;

        private const int SM_XVIRTUALSCREEN = 76;
        private const int SM_YVIRTUALSCREEN = 77;
        private const int SM_CXVIRTUALSCREEN = 78;
        private const int SM_CYVIRTUALSCREEN = 79;

        /// <summary>允许的像素误差。高分屏缩放、无边框窗口的 1-2 px 边框都在这之内。</summary>
        private const int EdgeTolerance = 8;

        // ---------- kernel32 / psapi ----------
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr h);

        [DllImport("psapi.dll", SetLastError = true)]
        public static extern bool EmptyWorkingSet(IntPtr h);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetProcessInformation(
            IntPtr h, int infoClass, ref POWER_THROTTLING_STATE state, uint size);

        // ---------- user32 ----------
        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr h, out RECT r);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr h);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr h);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr h);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetWindowLong(IntPtr h, int index);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        // ---------- 窗口枚举（一次遍历，给进程分层用） ----------
        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetWindowTextLength(IntPtr h);

        /// <summary>
        /// 一次枚举所有顶层窗口，返回「有可见标题窗口」的进程 ID 集合。
        /// 按任务管理器的方式区分「应用」和「后台进程」就靠这个。
        /// </summary>
        public static HashSet<int> PidsWithVisibleWindow()
        {
            HashSet<int> set = new HashSet<int>();
            try
            {
                EnumWindows(delegate (IntPtr h, IntPtr l)
                {
                    if (!IsWindowVisible(h)) return true;
                    if (GetWindowTextLength(h) == 0) return true;
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid != 0) set.Add((int)pid);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return set;
        }

        // ---------- 封装 ----------

        /// <summary>把进程的工作集压回页面文件，立即释放物理内存。</summary>
        public static bool TrimWorkingSet(int pid)
        {
            IntPtr h = OpenProcess(
                PROCESS_SET_QUOTA | PROCESS_QUERY_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return false;
            try { return EmptyWorkingSet(h); }
            finally { CloseHandle(h); }
        }

        /// <summary>开/关 Windows 11 效率模式（EcoQoS）。</summary>
        public static bool SetEcoQos(int pid, bool on)
        {
            IntPtr h = OpenProcess(
                PROCESS_SET_INFORMATION | PROCESS_QUERY_LIMITED, false, pid);
            if (h == IntPtr.Zero) return false;
            try
            {
                POWER_THROTTLING_STATE st = new POWER_THROTTLING_STATE();
                st.Version = 1;
                st.ControlMask = ECOQOS_EXECUTION_SPEED;
                st.StateMask = on ? ECOQOS_EXECUTION_SPEED : 0u;
                return SetProcessInformation(h, ProcessPowerThrottling, ref st,
                    (uint)Marshal.SizeOf(typeof(POWER_THROTTLING_STATE)));
            }
            finally { CloseHandle(h); }
        }

        private static string ExeOfWindow(IntPtr h)
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == 0) return "";
            try
            {
                using (System.Diagnostics.Process p =
                    System.Diagnostics.Process.GetProcessById((int)pid))
                    return p.ProcessName;
            }
            catch { return ""; }
        }

        /// <summary>当前前台窗口所属进程名（不含 .exe）。前台程序永不被限制。</summary>
        public static string GetForegroundProcessName()
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return "";
            return ExeOfWindow(h);
        }

        /// <summary>
        /// 判断某个矩形是否铺满参照矩形。允许 EdgeTolerance 像素误差。
        /// 只要稍微超出参照区域也算覆盖（有些窗口会比屏幕大几像素）。
        /// </summary>
        private static bool Covers(RECT w, RECT target)
        {
            if (target.Width <= 0 || target.Height <= 0) return false;
            return w.Left <= target.Left + EdgeTolerance
                && w.Top <= target.Top + EdgeTolerance
                && w.Right >= target.Right - EdgeTolerance
                && w.Bottom >= target.Bottom - EdgeTolerance;
        }

        /// <summary>
        /// 详细全屏检测。
        ///
        /// 判据一：前台窗口（唯一）可见、非最小化、不是桌面/任务栏。
        /// 判据二：没有标题栏（WS_CAPTION）。这条把「最大化的普通窗口」排除掉，
        ///         否则看网页、看视频也会误判。
        /// 判据三：窗口矩形铺满以下任意一个参照区域：
        ///         · 所在显示器的完整范围  —— 独占全屏、无边框全屏
        ///         · 所在显示器的工作区    —— 最大化式无边框（任务栏可见）
        ///         · 整个虚拟桌面          —— 多屏拼接全屏
        ///         三者任一命中即算全屏，避免只认某一种全屏方式。
        /// </summary>
        public static FullscreenProbe Probe()
        {
            FullscreenProbe r = new FullscreenProbe();

            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero)
            {
                r.Reason = "没有前台窗口";
                return r;
            }
            r.HasWindow = true;
            r.Exe = ExeOfWindow(h);

            StringBuilder cls = new StringBuilder(256);
            GetClassName(h, cls, cls.Capacity);
            r.ClassName = cls.ToString();

            StringBuilder t = new StringBuilder(512);
            GetWindowText(h, t, t.Capacity);
            r.Title = t.ToString();

            r.Visible = IsWindowVisible(h);
            r.Iconic = IsIconic(h);

            // 桌面、任务栏、开始菜单这类 shell 窗口不算
            if (r.ClassName == "Progman" || r.ClassName == "WorkerW" ||
                r.ClassName == "Shell_TrayWnd" || r.ClassName == "Shell_SecondaryTrayWnd")
            {
                r.Reason = "前台是桌面或任务栏";
                return r;
            }

            if (!r.Visible) { r.Reason = "前台窗口不可见"; return r; }
            if (r.Iconic) { r.Reason = "前台窗口已最小化"; return r; }

            int style = GetWindowLong(h, GWL_STYLE);
            r.HasCaption = (style & WS_CAPTION) == WS_CAPTION;

            RECT wr;
            if (!GetWindowRect(h, out wr)) { r.Reason = "取不到窗口位置"; return r; }
            r.Window = wr;

            IntPtr mon = MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST);
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (GetMonitorInfo(mon, ref mi))
            {
                r.Monitor = mi.rcMonitor;
                r.Work = mi.rcWork;
            }

            r.Virtual.Left = GetSystemMetrics(SM_XVIRTUALSCREEN);
            r.Virtual.Top = GetSystemMetrics(SM_YVIRTUALSCREEN);
            r.Virtual.Right = r.Virtual.Left + GetSystemMetrics(SM_CXVIRTUALSCREEN);
            r.Virtual.Bottom = r.Virtual.Top + GetSystemMetrics(SM_CYVIRTUALSCREEN);

            r.CoversMonitor = Covers(wr, r.Monitor);
            r.CoversWork = Covers(wr, r.Work);
            r.CoversVirtual = Covers(wr, r.Virtual);

            bool covers = r.CoversMonitor || r.CoversWork || r.CoversVirtual;

            if (!covers)
            {
                r.Reason = string.Format("窗口 {0}×{1}，未铺满屏幕 {2}×{3}",
                    wr.Width, wr.Height, r.Monitor.Width, r.Monitor.Height);
                return r;
            }

            if (r.HasCaption)
            {
                r.Reason = "窗口铺满屏幕但有标题栏，判定为普通最大化窗口";
                return r;
            }

            r.IsFullscreen = true;
            r.Reason = r.CoversMonitor ? "铺满显示器且无标题栏"
                     : r.CoversWork ? "铺满工作区且无标题栏"
                     : "铺满整个虚拟桌面且无标题栏";
            return r;
        }

        /// <summary>前台是否全屏；同时输出窗口标题与进程名。</summary>
        public static bool IsForegroundFullscreen(out string title, out string exeName)
        {
            FullscreenProbe p = Probe();
            title = p.Title;
            exeName = p.Exe;
            return p.IsFullscreen;
        }
    }
}
