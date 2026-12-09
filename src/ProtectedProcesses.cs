using System;
using System.Collections.Generic;

namespace MemoryGuard
{
    /// <summary>
    /// 系统关键进程保护名单。
    ///
    /// 程序默认限制「除系统软件外」的所有进程，因此这份名单是安全底线：
    /// 名单内的进程既不会出现在列表里，也永远不会被压缩内存或降优先级。
    /// 误压其中任何一个都可能导致蓝屏、桌面卡死、输入法失灵或音频中断。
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

            // ---------- 桌面与外壳 ----------
            "explorer", "sihost", "taskhostw", "runtimebroker", "startmenuexperiencehost",
            "shellexperiencehost", "searchhost", "searchapp", "searchindexer",
            "textinputhost", "ctfmon", "dllhost", "shellhost", "lockapp",
            "applicationframehost", "systemsettings", "useroobebroker", "smartscreen",
            "backgroundtaskhost", "spoolsv", "wmiprvse", "unsecapp", "dashost",

            // ---------- 安全与更新 ----------
            "msmpeng", "nissrv", "securityhealthservice", "securityhealthsystray",
            "mpdefendercoreservice", "tiworker", "trustedinstaller", "usoclient",
            "msiexec", "vssvc", "srtasks",

            // ---------- 显卡与厂商服务 ----------
            "nvcontainer", "nvdisplay.container", "nvsphelper64", "amdow", "amdfendrsr",
            "igfxtray", "rtsuvc", "rtkauduservice64",

            // ---------- 本程序自身 ----------
            "memoryguard"
        };

        public static bool IsProtected(string key)
        {
            if (string.IsNullOrEmpty(key)) return true;
            return Names.Contains(key);
        }
    }
}
