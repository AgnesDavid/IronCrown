using System;
using System.Collections.Generic;
using System.IO;
using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 玩家自己存的几张地图（地图编辑器的"槽位"）。
    ///
    /// 为什么要多个槽位：编辑器原来只有一个固定文件 `custom_map.txt`，
    /// 于是"另开一张图"等于把上一张覆盖掉 —— 玩家实测反馈"只能编辑一张地图"。
    ///
    /// 文件格式就是 <see cref="MapData.Serialize"/> 的纯文本，和以前完全一样，
    /// 所以老的单文件存档可以直接当成 1 号槽位用（<see cref="ImportLegacy"/>）。
    ///
    /// 放在 Game 层而不是 Sim：路径要用 Unity 的 persistentDataPath，
    /// 而 IronCrown.Sim 是引擎无关的（`noEngineReferences`）。
    /// </summary>
    public static class CustomMaps
    {
        /// <summary>出厂槽位数。下拉列表由 UiDropdown 自动分页。</summary>
        public const int DefaultSlots = 100;
        /// <summary>槽位上限的硬上限（F4「其它」页可调，范围 10..500）。</summary>
        public const int MaxAllowedSlots = 500;
        private static int _slots = DefaultSlots;

        /// <summary>当前可用槽位数量。2026-12-29 起由 F4「其它」页调整，立即生效。</summary>
        public static int Slots
        {
            get { return _slots; }
            set { _slots = Mathf.Clamp(value, 1, MaxAllowedSlots); }
        }

        /// <summary>自检用：把目录指到临时目录，避免碰到玩家真正的存档。</summary>
        public static string DirOverride;

        public static string Dir
        {
            get
            {
                if (!string.IsNullOrEmpty(DirOverride)) return DirOverride;
                return Path.Combine(Application.persistentDataPath, "custom_maps");
            }
        }

        public static string PathFor(int slot)
        {
            if (slot < 1) slot = 1;
            if (slot > Slots) slot = Slots;
            return Path.Combine(Dir, "map" + slot + ".txt");
        }

        /// <summary>老版本的单文件存档位置（只有一个槽位时的路径）。</summary>
        public static string LegacyPath
        {
            get { return Path.Combine(Application.persistentDataPath, "custom_map.txt"); }
        }

        public static bool Exists(int slot)
        {
            return File.Exists(PathFor(slot));
        }

        public static MapData Load(int slot)
        {
            try
            {
                string path = PathFor(slot);
                if (!File.Exists(path)) return null;
                return MapData.Parse(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 读地图失败（槽位 " + slot + "）：" + e.Message);
                return null;
            }
        }

        public static bool Save(int slot, MapData data)
        {
            if (data == null) return false;

            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(PathFor(slot), data.Serialize());
                _cache.Remove(slot);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 存地图失败（槽位 " + slot + "）：" + e.Message);
                return false;
            }
        }

        public static bool Delete(int slot)
        {
            try
            {
                string path = PathFor(slot);
                if (!File.Exists(path)) return false;
                File.Delete(path);
                _cache.Remove(slot);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 删地图失败（槽位 " + slot + "）：" + e.Message);
                return false;
            }
        }

        // ---------------- 列表 / 标签 ----------------

        private static readonly Dictionary<int, string> _cache = new Dictionary<int, string>(DefaultSlots);

        // ---------------- 名字 ----------------

        private static string NamesPath
        {
            get { return Path.Combine(Dir, "names.txt"); }
        }

        /// <summary>槽位的名字（玩家自己起的）；没起过就返回"自定义 N"。</summary>
        public static string GetName(int slot)
        {
            var names = LoadNames();
            string n;
            if (names.TryGetValue(slot, out n) && !string.IsNullOrEmpty(n)) return n;
            return "自定义 " + slot;
        }

        /// <summary>给槽位起名（空名字等于恢复默认）。</summary>
        public static void SetName(int slot, string name)
        {
            var names = LoadNames();
            if (string.IsNullOrWhiteSpace(name))
            {
                names.Remove(slot);
            }
            else
            {
                // 去掉换行和分隔符，别把存档文件写坏
                string clean = name.Replace("\n", " ").Replace("\r", " ").Replace("=", " ");
                names[slot] = clean.Length > 16 ? clean.Substring(0, 16) : clean;
            }
            SaveNames(names);
            _cache.Remove(slot);
        }

        private static Dictionary<int, string> LoadNames()
        {
            var map = new Dictionary<int, string>(Slots);
            try
            {
                if (!File.Exists(NamesPath)) return map;
                string[] lines = File.ReadAllLines(NamesPath);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (string.IsNullOrEmpty(line)) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    int slot;
                    if (!int.TryParse(line.Substring(0, eq), out slot)) continue;
                    map[slot] = line.Substring(eq + 1);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 读地图名失败：" + e.Message);
            }
            return map;
        }

        private static void SaveNames(Dictionary<int, string> names)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new System.Text.StringBuilder();
                foreach (var kv in names) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
                File.WriteAllText(NamesPath, sb.ToString());
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 存地图名失败：" + e.Message);
            }
        }

        /// <summary>有存档的槽位，升序。下拉列表、"对战地图"选项都用它。</summary>
        public static List<int> ExistingSlots()
        {
            var list = new List<int>(Slots);
            for (int i = 1; i <= Slots; i++)
                if (Exists(i)) list.Add(i);
            return list;
        }

        /// <summary>下拉列表里第 index 个自定义地图对应的槽位；越界返回 0。</summary>
        public static int SlotAt(int index)
        {
            var list = ExistingSlots();
            if (index < 0 || index >= list.Count) return 0;
            return list[index];
        }

        /// <summary>
        /// 下拉列表里显示的名字，例如"自定义 1 · 96×96 · 12 资源点"。
        /// 结果按槽位缓存（文件变了会自动失效），因为下拉列表每次打开都会重建。
        /// </summary>
        public static string Label(int slot)
        {
            string path = PathFor(slot);
            if (!File.Exists(path)) return "自定义 " + slot + "（空）";

            DateTime stamp;
            try { stamp = File.GetLastWriteTime(path); }
            catch { stamp = DateTime.MinValue; }

            // 名字也算进缓存键：改了名字要立刻生效
            string key = slot + "@" + stamp.Ticks + "@" + GetName(slot).GetHashCode();
            string cached;
            if (_cache.TryGetValue(slot, out cached) && cached.StartsWith(key, StringComparison.Ordinal))
                return cached.Substring(key.Length);

            string label;
            try
            {
                var data = MapData.Parse(File.ReadAllText(path));
                if (data == null) label = GetName(slot) + "（文件损坏）";
                else label = GetName(slot) + " · " + data.Size + "×" + data.Size + " · " + data.Nodes.Count + " 资源";
            }
            catch
            {
                label = GetName(slot) + "（读不出）";
            }

            _cache[slot] = key + label;
            return label;
        }

        /// <summary>
        /// 老版本只有一个 `custom_map.txt`：如果 1 号槽位是空的、而且老文件还在，就搬进来。
        /// 不删老文件 —— 万一搬错了还能找回来。
        /// </summary>
        public static void ImportLegacy()
        {
            try
            {
                if (!File.Exists(LegacyPath) || Exists(1)) return;
                var data = MapData.Parse(File.ReadAllText(LegacyPath));
                if (data == null) return;
                if (Save(1, data))
                    Debug.Log("[IronCrown] 旧地图已导入 1 号槽位：" + PathFor(1));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 导入旧地图失败：" + e.Message);
            }
        }
    }
}
