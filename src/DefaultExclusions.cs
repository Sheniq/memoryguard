using System;
using System.Collections.Generic;

namespace MemoryGuard
{
    /// <summary>
    /// 默认不限制的软件：输入法与游戏加速器。
    ///
    /// 这两类被压缩工作集的代价远大于收益——输入法要常驻词库和候选窗，
    /// 加速器要保持长连接，一压就表现为打字一顿、切输入法卡一下、加速中途掉线。
    /// 而它们通常只占几十 MB，放它们一马对游戏几乎没有影响。
    ///
    /// 只是「默认不勾选」，用户仍然可以在列表里勾上强制限制。
    /// </summary>
    public static class DefaultExclusions
    {
        private static readonly HashSet<string> Exact = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // ---------- 输入法 ----------
            "sogoucloud", "sgtool", "sogouinput", "sogouime", "sogoupy", "sginput",
            "qqpinyin", "baidupinyin", "baiduime",
            "weasel", "rime", "wetype", "wetype_update", "wetypeupdate",
            "chsime", "msime", "mscandui", "imebroker", "iflyinput",

            // ---------- 游戏加速器 ----------
            "xunyou", "xunyouacc", "xunyoucore",
            "leigod", "leigodacc",
            "qiyou", "qyacc",
            "uugamebooster", "uuaccelerator", "neteaseuu",
            "steampp", "steam++", "watt", "watttoolkit",
            "gamebooster", "tencentbooster", "tgpplatform"
        };

        /// <summary>品牌关键词，覆盖同厂不同版本、不同安装方式带来的命名差异。</summary>
        private static readonly string[] Keywords =
        {
            "sogou", "pinyin", "wetype", "shurufa", "xunyou", "leigod", "qiyou",
            "acceler", "booster", "watt", "steampp"
        };

        public static bool Contains(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (Exact.Contains(key)) return true;
            for (int i = 0; i < Keywords.Length; i++)
                if (key.IndexOf(Keywords[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }
}
