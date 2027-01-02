using System;
using System.IO;
using System.Text;
using IronCrown.Sim;

namespace IronCrown.Game
{
    /// <summary>
    /// 回放导入/导出的纯逻辑（2027-01-02，0.325）。
    /// 导入前严格验证：Replay.Parse + 内嵌地图 + 开局规模覆盖，避免把「点了没反应」的坏文件塞进列表。
    /// </summary>
    public static class ReplayTransfer
    {
        public const string Ext = ".icr";
        public const int MaxTextBytes = 16 * 1024 * 1024;

        private static readonly string[] Reserved =
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        public static bool TryValidate(string raw, out Replay replay, out string error)
        {
            replay = null;
            error = null;
            if (string.IsNullOrEmpty(raw)) { error = "文件为空"; return false; }
            if (Encoding.UTF8.GetByteCount(raw) > MaxTextBytes) { error = "文件超过 16 MB"; return false; }
            string text = MapTransfer.StripBom(raw);
            try
            {
                replay = Replay.Parse(text);
            }
            catch (Exception e)
            {
                error = "回放解析失败：" + e.Message;
                return false;
            }
            if (replay == null || replay.Header == null)
            {
                error = "不是 IronCrown 回放文件";
                return false;
            }
            ReplayHeader h = replay.Header;
            if (h.Map == null)
            {
                error = "回放缺少内嵌地图";
                replay = null;
                return false;
            }
            if (h.Duration < 0f || float.IsNaN(h.Duration) || float.IsInfinity(h.Duration))
            {
                error = "回放时长无效";
                replay = null;
                return false;
            }

            // 和 MatchSetup.Build 一样：非多阵营按每方人数，多阵营按各联盟人数。
            // 如果内嵌地图覆盖不了这个规模，播放时会静默退回程序生成的图，玩家看到的地图就不是录像里的图。
            if (h.Sides >= 2)
            {
                if (h.Sides > Teams.MaxSides || h.SideCounts == null)
                {
                    error = "回放开局规模无效";
                    replay = null;
                    return false;
                }
                int total = 0;
                for (int s = 0; s < h.Sides; s++)
                {
                    int c = h.SideCounts[s];
                    if (c < 1 || c > Teams.MaxPlayersPerSide)
                    {
                        error = "回放开局人数无效";
                        replay = null;
                        return false;
                    }
                    total += c;
                }
                if (total < 2 || total > Teams.MaxSlots || !MatchSetup.MapCovers(h.Map, h.Sides, h.SideCounts))
                {
                    error = "回放内嵌地图与开局规模不匹配";
                    replay = null;
                    return false;
                }
            }
            else
            {
                if (h.PerSide < 1 || h.PerSide > Teams.MaxPlayersPerSide
                    || !MatchSetup.MapCovers(h.Map, 2, new[] { h.PerSide, h.PerSide }))
                {
                    error = "回放内嵌地图与开局规模不匹配";
                    replay = null;
                    return false;
                }
            }
            return true;
        }

        /// <summary>导入到 replays 目录，返回保存的完整路径和显示名；不覆盖同名文件，自动追加 -2/-3…。</summary>
        public static bool ImportText(string sourceName, string raw, out string savedPath, out string error)
        {
            savedPath = null;
            error = null;
            Replay replay;
            if (!TryValidate(raw, out replay, out error)) return false;
            string text = MapTransfer.StripBom(raw);
            try
            {
                string dir = Replays.Dir;
                Directory.CreateDirectory(dir);
                string baseName = SafeBaseName(Path.GetFileNameWithoutExtension(sourceName ?? ""),
                    "import-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                string path = UniquePath(dir, baseName, ReplayTransfer.Ext);
                File.WriteAllText(path, text, new UTF8Encoding(false));
                savedPath = path;
                return true;
            }
            catch (Exception e)
            {
                error = "写入失败：" + e.Message;
                return false;
            }
        }

        private static string SafeBaseName(string name, string fallback)
        {
            string n = string.IsNullOrEmpty(name) ? "" : name.Trim();
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < bad.Length; i++) n = n.Replace(bad[i], '_');
            if (n.Length > 80) n = n.Substring(0, 80);
            if (string.IsNullOrEmpty(n)) n = fallback;
            for (int i = 0; i < Reserved.Length; i++)
                if (string.Equals(n, Reserved[i], StringComparison.OrdinalIgnoreCase)) { n = "_" + n; break; }
            return n;
        }

        private static string UniquePath(string dir, string baseName, string ext)
        {
            string path = Path.Combine(dir, baseName + ext);
            if (!File.Exists(path)) return path;
            for (int i = 2; i < 1000; i++)
            {
                path = Path.Combine(dir, baseName + "-" + i + ext);
                if (!File.Exists(path)) return path;
            }
            return Path.Combine(dir, baseName + "-" + DateTime.Now.Ticks + ext);
        }
    }
}
