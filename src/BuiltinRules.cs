using System.Collections.Generic;

namespace MemoryGuard
{
    /// <summary>
    /// 内置常见软件规则库。
    /// 匹配键一律使用「进程名(不含 .exe, 小写)」，不写死安装路径，
    /// 这样换任何一台电脑、任何安装目录都能匹配到同一款软件。
    /// </summary>
    public static class BuiltinRules
    {
        public static readonly List<ProcRule> All = new List<ProcRule>
        {
            // ========== 办公协作(默认启用) ==========
            new ProcRule("weixin",        "微信 主程序",     "办公协作", 200, true,  ""),
            new ProcRule("wechat",        "微信 3.x 主程序", "办公协作", 200, true,  ""),
            new ProcRule("wechatappex",   "微信 小程序容器", "办公协作", 120, true,  "微信内存大头，可放心限制"),
            new ProcRule("wechatapp",     "微信 内置应用",   "办公协作", 120, true,  ""),
            new ProcRule("wechatxweb",    "微信 内置浏览器", "办公协作", 120, true,  ""),
            new ProcRule("wechatocr",     "微信 OCR",        "办公协作", 80,  true,  ""),
            new ProcRule("wechatutility", "微信 工具进程",   "办公协作", 80,  true,  ""),
            new ProcRule("wxwork",        "企业微信",        "办公协作", 250, true,  ""),
            new ProcRule("feishu",        "飞书",            "办公协作", 300, true,  ""),
            new ProcRule("lark",          "飞书 国际版",     "办公协作", 300, true,  ""),
            new ProcRule("dingtalk",      "钉钉",            "办公协作", 250, true,  ""),
            new ProcRule("dingtalkapp",   "钉钉 子进程",     "办公协作", 120, true,  ""),
            new ProcRule("qq",            "QQ",              "办公协作", 200, true,  ""),
            new ProcRule("qqnt",          "QQ NT",           "办公协作", 200, true,  ""),
            new ProcRule("qqexternal",    "QQ 外部组件",     "办公协作", 100, true,  ""),
            new ProcRule("tim",           "TIM",             "办公协作", 200, true,  ""),
            new ProcRule("wemeetapp",     "腾讯会议",        "办公协作", 200, true,  ""),
            new ProcRule("slack",         "Slack",           "办公协作", 250, true,  ""),
            new ProcRule("ms-teams",      "Microsoft Teams", "办公协作", 250, true,  ""),
            new ProcRule("teams",         "Teams 旧版",      "办公协作", 250, true,  ""),
            new ProcRule("discord",       "Discord",         "办公协作", 300, false, "语音通话时限制可能影响音质"),
            new ProcRule("aliwangwang",   "阿里旺旺",        "办公协作", 200, true,  ""),

            // ========== 输入法(默认关闭) ==========
            new ProcRule("sogoucloud",      "搜狗输入法 云服务", "输入法", 120, false, "限制后可能影响联想与云词库，打字会顿"),
            new ProcRule("sogouimebroker",  "搜狗输入法 核心",   "输入法", 120, false, "限制后可能影响打字流畅度"),
            new ProcRule("sogoutsf",        "搜狗输入法 TSF",    "输入法", 100, false, ""),
            new ProcRule("wetype_server",   "微信输入法 服务",   "输入法", 120, false, "限制后可能影响打字流畅度"),
            new ProcRule("wetype_update",   "微信输入法 更新",   "输入法", 60,  false, ""),
            new ProcRule("wetype_renderer", "微信输入法 渲染",   "输入法", 100, false, ""),
            new ProcRule("baidupinyin",     "百度输入法",        "输入法", 120, false, ""),
            new ProcRule("qqpinyin",        "QQ 输入法",         "输入法", 120, false, ""),

            // ========== 下载网盘(默认启用) ==========
            new ProcRule("baidunetdisk",  "百度网盘",   "下载网盘", 250, true, ""),
            new ProcRule("netdiskhost",   "百度网盘 组件", "下载网盘", 120, true, ""),
            new ProcRule("thunder",       "迅雷",       "下载网盘", 250, true, ""),
            new ProcRule("thunderplatform","迅雷 平台", "下载网盘", 150, true, ""),
            new ProcRule("xlliveud",      "迅雷 升级",  "下载网盘", 100, true, ""),
            new ProcRule("nutstore",      "坚果云",     "下载网盘", 150, true, ""),
            new ProcRule("aliyundrive",   "阿里云盘",   "下载网盘", 200, true, ""),
            new ProcRule("adrive",        "阿里云盘 新版","下载网盘", 200, true, ""),

            // ========== 影音娱乐(默认启用) ==========
            new ProcRule("cloudmusic",      "网易云音乐", "影音娱乐", 250, true,  ""),
            new ProcRule("qqmusic",         "QQ 音乐",    "影音娱乐", 250, true,  ""),
            new ProcRule("kugou",           "酷狗音乐",   "影音娱乐", 250, true,  ""),
            new ProcRule("kuwo",            "酷我音乐",   "影音娱乐", 250, true,  ""),
            new ProcRule("qyclient",        "爱奇艺",     "影音娱乐", 300, true,  ""),
            new ProcRule("bilibili",        "哔哩哔哩",   "影音娱乐", 300, true,  ""),
            new ProcRule("douyin",          "抖音",       "影音娱乐", 300, true,  ""),
            new ProcRule("spotify",         "Spotify",    "影音娱乐", 250, false, "正在播放时限制可能卡顿"),
            new ProcRule("potplayermini64", "PotPlayer",  "影音娱乐", 150, true,  ""),

            // ========== 游戏平台(默认启用) ==========
            new ProcRule("steam",              "Steam",            "游戏平台", 250, true,  "游戏运行时 Steam 客户端不需要保持活跃"),
            new ProcRule("steamwebhelper",     "Steam 内置浏览器",  "游戏平台", 200, true,  ""),
            new ProcRule("epicgameslauncher",  "Epic 启动器",       "游戏平台", 250, true,  ""),
            new ProcRule("battle.net",         "战网",             "游戏平台", 200, true,  ""),
            new ProcRule("wegame",             "WeGame",           "游戏平台", 250, true,  ""),
            new ProcRule("eadesktop",          "EA App",           "游戏平台", 250, true,  ""),
            new ProcRule("uu",                 "网易UU加速器",      "游戏平台", 150, false, "【勿限制】加速器被压制会导致游戏掉线/高延迟"),

            // ========== 浏览器(默认关闭) ==========
            new ProcRule("chrome",         "Chrome",     "浏览器", 400, false, "你可能正在使用，建议手动开启"),
            new ProcRule("msedge",         "Edge",       "浏览器", 400, false, "你可能正在使用，建议手动开启"),
            new ProcRule("msedgewebview2", "Edge WebView","浏览器", 300, false, ""),
            new ProcRule("firefox",        "Firefox",    "浏览器", 400, false, ""),
            new ProcRule("360se",          "360 浏览器", "浏览器", 400, false, ""),
            new ProcRule("qqbrowser",      "QQ 浏览器",  "浏览器", 400, false, ""),
            new ProcRule("sogouexplorer",  "搜狗浏览器", "浏览器", 400, false, ""),
            new ProcRule("opera",          "Opera",      "浏览器", 400, false, ""),
            new ProcRule("brave",          "Brave",      "浏览器", 400, false, ""),

            // ========== 办公套件(默认关闭) ==========
            new ProcRule("wps",          "WPS 文字",    "办公套件", 250, false, ""),
            new ProcRule("et",           "WPS 表格",    "办公套件", 250, false, ""),
            new ProcRule("wpp",          "WPS 演示",    "办公套件", 250, false, ""),
            new ProcRule("wpscloudsvr",  "WPS 云服务",  "办公套件", 150, false, ""),
            new ProcRule("winword",      "Word",        "办公套件", 300, false, ""),
            new ProcRule("excel",        "Excel",       "办公套件", 300, false, ""),
            new ProcRule("powerpnt",     "PowerPoint",  "办公套件", 300, false, ""),
            new ProcRule("onenote",      "OneNote",     "办公套件", 300, false, ""),
            new ProcRule("acrobat",      "Acrobat",     "办公套件", 300, false, ""),
            new ProcRule("acrord32",     "Acrobat Reader","办公套件", 250, false, ""),

            // ========== 设计创作(默认关闭) ==========
            new ProcRule("photoshop",    "Photoshop",   "设计创作", 800, false, "占用大，但压缩后切回会明显卡顿"),
            new ProcRule("illustrator",  "Illustrator", "设计创作", 800, false, ""),
            new ProcRule("afterfx",      "After Effects","设计创作", 1000, false, ""),
            new ProcRule("jianyingpro",  "剪映专业版",  "设计创作", 600, false, ""),
            new ProcRule("capcut",       "CapCut",      "设计创作", 600, false, ""),

            // ========== 远程控制(默认关闭) ==========
            new ProcRule("todesk",          "ToDesk",      "远程控制", 200, false, "【勿限制】正在远程时会导致画面卡死"),
            new ProcRule("sunloginclient",  "向日葵",      "远程控制", 200, false, "【勿限制】正在远程时会导致画面卡死"),
            new ProcRule("anydesk",         "AnyDesk",     "远程控制", 200, false, "【勿限制】正在远程时会导致画面卡死"),
            new ProcRule("rustdesk",        "RustDesk",    "远程控制", 200, false, "【勿限制】正在远程时会导致画面卡死"),
            new ProcRule("teamviewer",      "TeamViewer",  "远程控制", 200, false, ""),

            // ========== 厂商工具(默认关闭) ==========
            new ProcRule("legionzone",  "联想拯救者中心", "厂商工具", 150, false, ""),
            new ProcRule("lztray",      "联想 托盘服务",  "厂商工具", 100, false, ""),
            new ProcRule("armourycrate","华硕 奥创中心",  "厂商工具", 200, false, ""),
            new ProcRule("icue",        "海盗船 iCUE",    "厂商工具", 200, false, ""),
            new ProcRule("razercentral","雷蛇 控制中心",  "厂商工具", 200, false, ""),
            new ProcRule("msiafterburner","微星 小飞机",  "厂商工具", 150, false, ""),
        };

        /// <summary>绝对不允许加入限制的进程（系统关键组件）。</summary>
        public static readonly HashSet<string> Protected = new HashSet<string>
        {
            "system", "idle", "registry", "memory compression", "secure system",
            "smss", "csrss", "wininit", "winlogon", "services", "lsass", "lsm",
            "svchost", "dwm", "explorer", "sihost", "taskhostw", "fontdrvhost",
            "msmpeng", "nissrv", "securityhealthservice", "mpdefendercoreservice",
            "audiodg", "conhost", "runtimebroker", "searchindexer", "searchhost",
            "startmenuexperiencehost", "shellexperiencehost", "textinputhost",
            "ctfmon", "dllhost", "wudfhost", "spoolsv", "searchapp",
            "nvcontainer", "nvdisplay.container", "amdow", "amdfendrsr"
        };

        public static bool IsProtected(string key)
        {
            if (string.IsNullOrEmpty(key)) return true;
            return Protected.Contains(key.ToLowerInvariant());
        }
    }
}
