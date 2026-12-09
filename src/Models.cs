using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace MemoryGuard
{
    /// <summary>一条限制规则。Key 用进程名（不含 .exe、小写），保证换台设备也能匹配到。</summary>
    public class ProcRule
    {
        public string Key = "";
        public string Display = "";
        public string Category = "";
        public int LimitMB = 150;
        public bool Enabled = false;
        public string Note = "";
        public bool Custom = false;

        public ProcRule() { }

        public ProcRule(string key, string display, string category, int limit, bool on, string note)
        {
            Key = key.ToLowerInvariant();
            Display = display;
            Category = category;
            LimitMB = limit;
            Enabled = on;
            Note = note;
        }
    }

    [XmlRoot("MemoryGuardConfig")]
    public class AppConfig
    {
        /// <summary>未单独设置上限的程序，统一使用这个值。</summary>
        public int DefaultLimitMB = 150;
        /// <summary>只在检测到前台全屏时才限制。</summary>
        public bool OnlyInFullscreen = true;
        /// <summary>启用 Windows 效率模式(EcoQoS)。</summary>
        public bool UseEcoQos = true;
        /// <summary>把被限制进程的优先级降到 BelowNormal。</summary>
        public bool LowerPriority = true;
        /// <summary>扫描间隔(毫秒)。</summary>
        public int ScanIntervalMs = 2000;
        /// <summary>关闭窗口时最小化到托盘。</summary>
        public bool MinimizeToTray = true;
        /// <summary>开机自动启动（写入 HKCU Run）。</summary>
        public bool AutoStart = false;
        /// <summary>暂停所有自动限制。</summary>
        public bool Paused = false;

        public List<ProcRule> Rules = new List<ProcRule>();

        public ProcRule FindRule(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string k = key.ToLowerInvariant();
            for (int i = 0; i < Rules.Count; i++)
                if (Rules[i].Key == k) return Rules[i];
            return null;
        }
    }

    /// <summary>运行期的进程组（同名进程聚合）。</summary>
    public class ProcGroup
    {
        public string Key = "";
        public string Name = "";
        public List<int> Pids = new List<int>();
        public int MainPid = 0;
        public long WorkingMB = 0;
        public long PrivateMB = 0;

        public int Count { get { return Pids.Count; } }
    }

    public static class ConfigIO
    {
        public static string Dir
        {
            get
            {
                string d = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "MemoryGuard");
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string FilePath
        {
            get { return Path.Combine(Dir, "config.xml"); }
        }

        public static AppConfig Load()
        {
            AppConfig cfg = null;
            try
            {
                if (File.Exists(FilePath))
                {
                    using (FileStream fs = File.OpenRead(FilePath))
                    {
                        XmlSerializer ser = new XmlSerializer(typeof(AppConfig));
                        cfg = (AppConfig)ser.Deserialize(fs);
                    }
                }
            }
            catch { cfg = null; }

            if (cfg == null) cfg = new AppConfig();
            if (cfg.Rules == null) cfg.Rules = new List<ProcRule>();
            if (cfg.DefaultLimitMB <= 0) cfg.DefaultLimitMB = 150;
            if (cfg.ScanIntervalMs < 500) cfg.ScanIntervalMs = 2000;

            // 内置规则更新后自动补齐，不覆盖用户已改过的条目
            foreach (ProcRule b in BuiltinRules.All)
            {
                if (cfg.FindRule(b.Key) == null) cfg.Rules.Add(b);
            }
            return cfg;
        }

        public static void Save(AppConfig cfg)
        {
            try
            {
                using (FileStream fs = File.Create(FilePath))
                {
                    XmlSerializer ser = new XmlSerializer(typeof(AppConfig));
                    ser.Serialize(fs, cfg);
                }
            }
            catch { }
        }
    }
}
