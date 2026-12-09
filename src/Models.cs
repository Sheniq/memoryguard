using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace MemoryGuard
{
    /// <summary>软件分组里的单个进程实例。</summary>
    public class PidInfo
    {
        public int Pid;
        public long WorkingMB;
        public long PrivateMB;
        /// <summary>组内占用最大的进程，限制时保留它的工作集，避免界面整屏重绘。</summary>
        public bool IsMain;
    }

    /// <summary>
    /// 用户对某个软件的覆盖设置。只有手动改过才存在；
    /// 不存在覆盖时一律按全局默认上限限制，也就是默认全部参与。
    /// </summary>
    public class ProcRule
    {
        public string Key = "";
        /// <summary>单独上限；0 表示跟随全局默认。</summary>
        public int LimitMB = 0;
        /// <summary>false 表示明确排除，不参与限制。</summary>
        public bool Enabled = true;

        public ProcRule() { }

        public ProcRule(string key, int limitMB, bool enabled)
        {
            Key = (key ?? "").ToLowerInvariant();
            LimitMB = limitMB;
            Enabled = enabled;
        }
    }

    /// <summary>运行期的软件分组：同名进程归为一组，展开后看单个进程。</summary>
    public class ProcGroup
    {
        public string Key = "";
        public string Name = "";
        /// <summary>可执行文件自带的产品描述，取不到则为空。</summary>
        public string Desc = "";
        public List<PidInfo> Items = new List<PidInfo>();
        public long WorkingMB = 0;
        public long PrivateMB = 0;
        /// <summary>扫描时判定的「可参与限制」标记。系统进程为 false，永不施加限制。</summary>
        public bool Limitable = true;
        /// <summary>分层：0=应用（有窗口），1=后台进程，2=Windows 进程（系统，不参与限制）。</summary>
        public int Category = 1;

        public int Count { get { return Items.Count; } }

        /// <summary>列表里显示的名字，优先用文件描述，其次用进程名。</summary>
        public string Caption
        {
            get
            {
                string exe = Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    ? Name : Name + ".exe";
                if (string.IsNullOrEmpty(Desc)) return exe;
                if (string.Equals(Desc, exe, StringComparison.OrdinalIgnoreCase)) return exe;
                if (string.Equals(Desc, Name, StringComparison.OrdinalIgnoreCase)) return exe;
                return Desc + "  (" + exe + ")";
            }
        }
    }

    [XmlRoot("MemoryGuardConfig")]
    public class AppConfig
    {
        /// <summary>全局统一上限，默认 100 MB。</summary>
        public int DefaultLimitMB = 100;
        /// <summary>只在检测到前台全屏时才限制。</summary>
        public bool OnlyInFullscreen = true;
        /// <summary>启用 Windows 效率模式(EcoQoS)。固定开启，不在界面暴露。</summary>
        public bool UseEcoQos = true;
        /// <summary>把被限制进程的优先级降到 BelowNormal。固定开启，不在界面暴露。</summary>
        public bool LowerPriority = true;
        /// <summary>扫描间隔(毫秒)。</summary>
        public int ScanIntervalMs = 2000;
        /// <summary>关闭窗口时最小化到托盘。</summary>
        public bool MinimizeToTray = true;
        /// <summary>开机自动启动（写入 HKCU Run）。</summary>
        public bool AutoStart = false;

        /// <summary>只存放用户改过的覆盖项，默认是空列表。</summary>
        public List<ProcRule> Rules = new List<ProcRule>();

        public ProcRule FindRule(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string k = key.ToLowerInvariant();
            for (int i = 0; i < Rules.Count; i++)
                if (Rules[i].Key == k) return Rules[i];
            return null;
        }

        /// <summary>
        /// 是否参与限制。用户显式设置优先；没设过的话，
        /// 输入法和游戏加速器默认不参与（压它们只会换来打字卡顿和掉线）。
        /// </summary>
        public bool IsEnabled(string key)
        {
            ProcRule r = FindRule(key);
            if (r != null) return r.Enabled;
            return !DefaultExclusions.Contains(key);
        }

        /// <summary>该软件的内存上限。</summary>
        public long LimitFor(string key)
        {
            ProcRule r = FindRule(key);
            if (r != null && r.LimitMB > 0) return r.LimitMB;
            return DefaultLimitMB;
        }

        public ProcRule EnsureRule(string key)
        {
            ProcRule r = FindRule(key);
            if (r == null)
            {
                r = new ProcRule(key, 0, true);
                Rules.Add(r);
            }
            return r;
        }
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

        /// <summary>
        /// v2 配置。旧的 config.xml 用的是「规则库勾选」模型，
        /// 与现在的默认全部限制不兼容，因此换文件名重新开始。
        /// </summary>
        public static string FilePath
        {
            get { return Path.Combine(Dir, "config.v2.xml"); }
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

            if (cfg == null)
            {
                cfg = new AppConfig();
                try
                {
                    string old = Path.Combine(Dir, "config.xml");
                    if (File.Exists(old)) File.Delete(old);
                }
                catch { }
            }

            if (cfg.Rules == null) cfg.Rules = new List<ProcRule>();
            if (cfg.DefaultLimitMB <= 0) cfg.DefaultLimitMB = 100;
            if (cfg.ScanIntervalMs < 500) cfg.ScanIntervalMs = 2000;
            // 限制手段固定开启，不允许旧配置把它们关掉
            cfg.UseEcoQos = true;
            cfg.LowerPriority = true;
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
