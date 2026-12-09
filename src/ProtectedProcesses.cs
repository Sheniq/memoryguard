using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MemoryGuard
{
    /// <summary>
    /// 系统进程保护。
    ///
    /// 程序默认限制「除系统软件外」的所有进程，所以这里是安全底线。判断用三重判据，
    /// 任一命中即视为系统进程、既不显示也不限制：
    ///
    ///   1. 名字在保护名单里（覆盖常见系统进程与反作弊驱动）
    ///   2. 可执行文件位于 Windows 目录下 —— 系统组件必然在此，用户软件几乎不会
    ///   3. 运行在会话 0 —— 只有服务宿主在那里，用户软件都在交互会话
    ///   4. 读不到可执行文件路径 —— 保守起见当作系统进程跳过（多为受保护/高权限进程）
    ///
    /// 只用名字做黑名单的问题是：Windows 每次大版本更新都会新增后台进程，
    /// 漏掉一个就可能被当成"用户软件"压缩内存，轻则任务栏异常，重则蓝屏。
    /// 用路径和会话号做兜底，就不依赖名单是否完整。
    /// </summary>
    public static class ProtectedProcesses
    {
        public static readonly HashSet<string> Names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // ---------- 内核与系统核心 ----------
            "system", "idle", "registry", "memory compression", "secure system",
            "smss", "csrss", "wininit", "winlogon", "logonui", "userinit",
            "services", "lsass", "lsm", "svchost", "sppsvc", "msdtc",
            "dwm", "fontdrvhost", "wudfhost", "audiodg", "conhost",
            "ntoskrnl", "win32kfull", "win32kbase",

            // ---------- 桌面与外壳 ----------
            "explorer", "sihost", "taskhostw", "runtimebroker", "startmenuexperiencehost",
            "shellexperiencehost", "searchhost", "searchapp", "searchindexer",
            "searchprotocolhost", "searchfilterhost", "textinputhost", "ctfmon",
            "dllhost", "shellhost", "lockapp", "applicationframehost", "systemsettings",
            "useroobebroker", "smartscreen", "backgroundtaskhost", "spoolsv",
            "wmiprvse", "unsecapp", "dashost", "sppsvc", "sihost",
            "widgets", "widgetservice", "phoneexperiencehost", "crossdeviceservice",
            "yourphone", "inputapp", "comsurrogate", "prevhost", "thumbnailextractionhost",
            "taskmgr", "snippingtool", "screenclippinghost", "pickerhost",
            "securityhealthhost", "securityhealthagent", "securityhealthsystray",

            // ---------- 安全、更新与虚拟化 ----------
            "msmpeng", "nissrv", "mpdefendercoreservice", "mssense", "sensecncproxy",
            "securityhealthservice", "tiworker", "trustedinstaller", "usoclient",
            "msiexec", "vssvc", "srtasks", "wuauclt", "mpcmdrun",
            "vmcompute", "vmmem", "vmwp", "vmms", "wslservice", "vmmemwsl",

            // ---------- 输入法、音频、网络等系统服务 ----------
            "audiosrv", "audioendpointbuilder", "spoolsv", "printisolationhost",
            "dnscache", "nsi", "dhcp", "dnscache", "wlansvc", "wlansec",
            "rtsuvc", "rtkauduservice64", "rtkbtmanserv", "igfxtray",
            "nvcontainer", "nvdisplay.container", "nvsphelper64", "nvtelemetrycontainer",
            "nvidia overlay", "nvidia share", "nvtopps", "nvcplui", "nvbackend",
            "amdow", "amdfendrsr", "amdrsserv", "atiesrxx", "atieclxx", "cnext",
            "radeonsoftware", "amdryzenmasterservice",

            // ---------- 游戏栏与 Xbox（全屏时最容易误伤，必须放行） ----------
            "gamebar", "gamebarftserver", "xboxgamebarwidgets", "xboxgamebar",
            "gamingservices", "gamingservicesnet", "gameinputsvc",
            "gameinputredistservice", "gameinputredist",

            // ---------- 反作弊与内核级防护（绝不能碰，否则可能判定作弊） ----------
            "vgc", "vgtray", "vgk", "easyanticheat", "easyanticheat_eos",
            "beservice", "bedaisy", "beclient", "mhyprot", "mhyprot2", "mhyprot3",
            "anticheatexpert", "ace-game", "aceservice", "sguard", "sguard64",
            "tenprotect", "tensafe", "tp3helper", "xigncode", "nprotect",
            "gameguard", "npggnt", "blackxp", "vanguard", "riotclientservices",
            "steamservice", "steamwebhelper", "gameoverlayui",

            // ---------- 本程序自身 ----------
            "memoryguard"
        };

        private static readonly Dictionary<string, bool> SysCache =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private static readonly string WinDir =
            (Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows").TrimEnd('\\');

        /// <summary>只按名字判断（用于已知键的快速路径）。</summary>
        public static bool IsProtected(string key)
        {
            if (string.IsNullOrEmpty(key)) return true;
            return Names.Contains(key);
        }

        /// <summary>
        /// 综合判断某个进程是否属于系统进程，是则不应参与限制。
        /// 名字命中直接返回；否则看路径与会话号。结果按进程名缓存，避免每轮重复读模块信息。
        /// </summary>
        public static bool IsSystemProcess(string key, Process p)
        {
            if (string.IsNullOrEmpty(key) || p == null) return true;
            if (Names.Contains(key)) return true;

            bool cached;
            if (SysCache.TryGetValue(key, out cached)) return cached;

            bool isSystem = true;   // 判不出来就当作系统进程，宁可少压也不误伤

            try
            {
                // 会话 0 = 服务会话，只有系统服务和驱动宿主
                int sid = 0;
                bool gotSid = true;
                try { sid = p.SessionId; } catch { gotSid = false; }
                if (gotSid && sid == 0) { SysCache[key] = true; return true; }

                string path = null;
                try { path = p.MainModule.FileName; } catch { }

                if (!string.IsNullOrEmpty(path))
                {
                    isSystem = path.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase);
                    // 能读到路径就说明判断可靠，缓存下来；下次同名的进程直接命中
                    SysCache[key] = isSystem;
                }
                // 读不到路径（受保护进程或高权限进程）不进缓存，下轮再试；
                // 本轮按系统进程处理，避免误压。
            }
            catch
            {
                isSystem = true;
            }

            return isSystem;
        }

        /// <summary>配置或规则变动后清空缓存，保证判断跟着实际情况走。</summary>
        public static void ResetCache()
        {
            SysCache.Clear();
        }
    }
}
