using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MemoryGuard
{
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
        public static extern bool SetProcessDPIAware();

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

        /// <summary>
        /// 判断前台窗口是否处于全屏（含无边框窗口全屏），并返回窗口标题与进程名。
        /// 判定条件：窗口覆盖整个显示器 + 无标题栏 + 可见 + 非最小化 + 非桌面。
        /// </summary>
        public static bool IsForegroundFullscreen(out string title, out string exeName)
        {
            title = "";
            exeName = "";

            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return false;
            if (!IsWindowVisible(h)) return false;
            if (IsIconic(h)) return false;

            // 桌面 / 任务栏不算
            StringBuilder cls = new StringBuilder(256);
            GetClassName(h, cls, cls.Capacity);
            string cn = cls.ToString();
            if (cn == "Progman" || cn == "WorkerW" || cn == "Shell_TrayWnd")
                return false;

            // 有标题栏的窗口不算（排除"最大化"的普通窗口）
            int style = GetWindowLong(h, GWL_STYLE);
            if ((style & WS_CAPTION) == WS_CAPTION) return false;

            RECT r;
            if (!GetWindowRect(h, out r)) return false;

            IntPtr monitor = MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST);
            MONITORINFO mi = new MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            if (!GetMonitorInfo(monitor, ref mi)) return false;

            const int tol = 2;
            bool covers =
                r.Left <= mi.rcMonitor.Left + tol &&
                r.Top <= mi.rcMonitor.Top + tol &&
                r.Right >= mi.rcMonitor.Right - tol &&
                r.Bottom >= mi.rcMonitor.Bottom - tol;

            if (!covers) return false;

            StringBuilder t = new StringBuilder(512);
            GetWindowText(h, t, t.Capacity);
            title = t.ToString();

            uint pid;
            GetWindowThreadProcessId(h, out pid);
            try
            {
                using (System.Diagnostics.Process p = System.Diagnostics.Process.GetProcessById((int)pid))
                    exeName = p.ProcessName;
            }
            catch { exeName = ""; }

            return true;
        }

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }
}
