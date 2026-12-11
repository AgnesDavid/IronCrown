namespace IronCrown.Game
{
    /// <summary>
    /// 版本号。**唯一来源是 `Tools/version.txt`**（`0.9.0.12` 这样的四段）：
    /// 构建脚本每次打包把末段（build）加一并写回，同时塞进 `PlayerSettings.bundleVersion`，
    /// 所以 exe 属性、`Application.version`、界面右上角显示的是同一个字符串。
    ///
    /// 为什么不做成 Resources 里的一个文本：那要在打包过程中改资源、触发导入，
    /// 反而容易把构建搞坏。`Application.version` 本来就等于 bundleVersion，直接读它最稳。
    /// </summary>
    public static class VersionInfo
    {
        public static readonly int Major;
        public static readonly int Minor;
        public static readonly int Patch;
        public static readonly int Build;

        static VersionInfo()
        {
            string raw = UnityEngine.Application.version;
            if (string.IsNullOrEmpty(raw)) raw = "0.0.0.0";

            string[] parts = raw.Split('.');
            Major = Part(parts, 0);
            Minor = Part(parts, 1);
            Patch = Part(parts, 2);
            Build = Part(parts, 3);
        }

        private static int Part(string[] parts, int i)
        {
            if (i >= parts.Length) return 0;
            int v;
            return int.TryParse(parts[i], out v) ? v : 0;
        }

        /// <summary>"v0.9.0"。</summary>
        public static string Short { get { return "v" + Major + "." + Minor + "." + Patch; } }

        /// <summary>
        /// 完整四段版本："v0.9.0.31"。
        /// 2026-12-11 玩家反馈"右下角版本号小数点最后几位没了"——以前是 "v0.9.0 · build 31"，
        /// 看起来像被截断。直接给完整版本号，和 exe 属性页、日志里那行完全一致。
        /// </summary>
        public static string Text { get { return "v" + Major + "." + Minor + "." + Patch + "." + Build; } }

        /// <summary>启动时写进 Player.log 的那一行 —— 玩家发日志回来，第一眼就能对上版本。</summary>
        public static string LogLine
        {
            get { return "[IronCrown] 版本 " + Text + "（Application.version=" + UnityEngine.Application.version + "）"; }
        }
    }
}
