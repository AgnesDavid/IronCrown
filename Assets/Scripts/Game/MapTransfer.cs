using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using IronCrown.Sim;

namespace IronCrown.Game
{
    /// <summary>
    /// 地图导入/导出的纯逻辑（2027-01-02，0.325）。
    /// 不弹任何系统对话框；文件选择由 PortableFiles 负责，这里只管校验、落槽位和导出命名。
    /// 自检可以直接用临时目录调用，不需要真机/模态框。
    /// </summary>
    public static class MapTransfer
    {
        public const string Ext = ".txt";
        public const int MaxTextBytes = 2 * 1024 * 1024;

        /// <summary>去掉 UTF-8 BOM；地图/回放的魔数都在第一行，带 BOM 会直接判成坏文件。</summary>
        public static string StripBom(string text)
        {
            return text == null ? null : text.TrimStart('\uFEFF');
        }

        /// <summary>
        /// 解析并校验地图文本。先查文件大小/尺寸白名单，再调用 MapData.Parse，
        /// 避免坏文件里的超大 size 直接分配 size² 内存；MapData.Parse 内部 int.Parse 也可能抛异常。
        /// </summary>
        public static bool TryParse(string raw, out MapData data, out string error)
        {
            data = null;
            error = null;
            if (string.IsNullOrEmpty(raw)) { error = "文件为空"; return false; }
            if (Encoding.UTF8.GetByteCount(raw) > MaxTextBytes) { error = "文件超过 2 MB"; return false; }
            string text = StripBom(raw);
            int size = PeekSize(text);
            if (size <= 0) { error = "不是 IronCrown 地图文件（缺少 size 行或格式头不对）"; return false; }
            if (!IsAllowedSize(size)) { error = "地图尺寸不支持：" + size + "×" + size; return false; }
            try
            {
                data = MapData.Parse(text);
            }
            catch (Exception e)
            {
                error = "地图解析失败：" + e.Message;
                return false;
            }
            if (data == null || data.Size != size || data.Cells == null || data.Cells.Length != size * size)
            {
                error = "不是 IronCrown 地图文件（格式不对）";
                data = null;
                return false;
            }
            return true;
        }

        public static int PeekSize(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            string[] lines = text.Replace("\r", "").Split('\n');
            if (lines.Length < 2) return 0;
            if (!lines[0].Trim().StartsWith("IRONCROWNMAP", StringComparison.Ordinal)) return 0;
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (!line.StartsWith("size ", StringComparison.Ordinal)) continue;
                string[] parts = line.Split(' ');
                if (parts.Length < 2) return 0;
                int n;
                return int.TryParse(parts[1], out n) ? n : 0;
            }
            return 0;
        }

        public static bool IsAllowedSize(int size)
        {
            int[] sizes = GameSettings.MapSizes;
            for (int i = 0; i < sizes.Length; i++) if (sizes[i] == size) return true;
            return false;
        }

        /// <summary>导入时优先用当前空槽位；否则找第一个空槽；全满返回 0（绝不静默覆盖已有地图）。</summary>
        public static int NextEmptySlot(int preferredSlot)
        {
            int slots = CustomMaps.Slots;
            if (preferredSlot >= 1 && preferredSlot <= slots && !CustomMaps.Exists(preferredSlot)) return preferredSlot;
            for (int i = 1; i <= slots; i++)
                if (!CustomMaps.Exists(i)) return i;
            return 0;
        }

        /// <summary>当前对局模式能否直接读取这张图；不兼容时仍可保存到槽位，但不要切世界。</summary>
        public static bool CompatibleWithCurrentMode(MapData data)
        {
            if (data == null) return false;
            if (GameSettings.IsStandardMode)
            {
                int per = GameSettings.SideCounts[0];
                return MatchSetup.MapCovers(data, 2, new[] { per, per });
            }
            return MatchSetup.MapCovers(data, GameSettings.Sides, GameSettings.SideCounts);
        }

        /// <summary>从导入文件名取地图名（去掉扩展名、非法字符；CustomMaps.SetName 还会再清洗并截到 16 字）。</summary>
        public static string NameFromFile(string fileName, string fallback)
        {
            string name = string.IsNullOrEmpty(fileName) ? "" : Path.GetFileName(fileName);
            name = Path.GetFileNameWithoutExtension(name ?? "");
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < bad.Length; i++) name = name.Replace(bad[i], '_');
            name = name.Trim();
            if (name.Length > 16) name = name.Substring(0, 16);
            if (string.IsNullOrEmpty(name)) name = fallback ?? "导入";
            return name;
        }

        public static string SuggestedExportName(int slot)
        {
            string name = CustomMaps.GetName(slot);
            if (string.IsNullOrEmpty(name))
            {
                string label = CustomMaps.Label(slot);
                // 未命名槽位用 mapN，避免把「自定义 3（空）」这种界面文案当文件名。
                name = "map" + slot;
            }
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < bad.Length; i++) name = name.Replace(bad[i], '_');
            if (string.IsNullOrEmpty(name)) name = "map" + slot;
            return name;
        }

        /// <summary>导入前记下标准模式当前选中的自定义槽位；导入到更靠前的新槽后恢复下标，防止玩家选项漂移。</summary>
        public static int CaptureSelectedCustomSlot()
        {
            if (!GameSettings.IsStandardMode) return 0;
            if (GameSettings.MapPreset < MapLibrary.Count) return 0;
            return CustomMaps.SlotAt(GameSettings.MapPreset - MapLibrary.Count);
        }

        public static void RestoreSelectedCustomSlot(int slot)
        {
            if (slot <= 0 || !GameSettings.IsStandardMode) return;
            List<int> slots = CustomMaps.ExistingSlots();
            int idx = slots.IndexOf(slot);
            if (idx < 0) return;
            int want = MapLibrary.Count + idx;
            if (GameSettings.MapPreset == want) return;
            GameSettings.MapPreset = want;
            GameSettings.Save();
        }
    }
}
