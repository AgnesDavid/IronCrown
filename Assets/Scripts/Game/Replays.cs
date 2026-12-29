using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 录像存档：一局打完自动存一份，启动页的「回放」里列出来重看。
    ///
    /// 和 <see cref="CustomMaps"/> 一样放在 Game 层：路径要用 Unity 的 persistentDataPath，
    /// 而 IronCrown.Sim 是引擎无关的。文件格式本身（读写）在 Sim 里，这里只管"存哪、叫什么、列哪个"。
    /// </summary>
    public static class Replays
    {
        /// <summary>扩展名。故意不用 .txt：录像不是给人读的（虽然确实是纯文本）。</summary>
        public const string Ext = ".icr";

        /// <summary>出厂最多留多少份。超了删最旧的 —— 一份 10 分钟的对局才十几 KB。</summary>
        public const int DefaultMaxFiles = 100;
        /// <summary>槽位上限的硬上限（F4「其它」页可调，范围 10..500）。</summary>
        public const int MaxAllowedFiles = 500;
        private static int _maxFiles = DefaultMaxFiles;

        /// <summary>当前最多保留的录像份数。2026-12-29 起由 F4「其它」页调整，立即生效。</summary>
        public static int MaxFiles
        {
            get { return _maxFiles; }
            set { _maxFiles = Mathf.Clamp(value, 1, MaxAllowedFiles); }
        }

        /// <summary>自检用：把目录指到临时目录，避免碰到玩家真正的存档。</summary>
        public static string DirOverride;

        public static string Dir
        {
            get
            {
                if (!string.IsNullOrEmpty(DirOverride)) return DirOverride;
                return Path.Combine(Application.persistentDataPath, "replays");
            }
        }

        public sealed class Entry
        {
            public string Path;
            public string FileName;
            public DateTime When;
            public long Bytes;
            public ReplayHeader Header;

            /// <summary>列表里那一行字：规模 · 结果 · 时长 · 地图。</summary>
            public string Title;
        }

        public static string Save(Replay replay, string tag = null)
        {
            if (replay == null || replay.Header == null) return null;

            try
            {
                Directory.CreateDirectory(Dir);

                string when = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string result = replay.Header.Winner == Team.Player ? "win" : "loss";
                string mode = ModeLabel(replay.Header);
                string name = when + "-" + mode
                              + "-" + result + (string.IsNullOrEmpty(tag) ? "" : "-" + tag) + Ext;

                string path = Path.Combine(Dir, name);
                File.WriteAllText(path, replay.Serialize());
                Prune();
                return path;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 存录像失败：" + e.Message);
                return null;
            }
        }

        /// <summary>最近 <paramref name="max"/> 份，新的在前。读不出来 / 不是录像的文件直接跳过。</summary>
        public static List<Entry> List(int max = 8)
        {
            var list = new List<Entry>();
            try
            {
                if (!Directory.Exists(Dir)) return list;

                string[] files = Directory.GetFiles(Dir, "*" + Ext);
                for (int i = 0; i < files.Length; i++)
                {
                    var e = TryRead(files[i]);
                    if (e != null) list.Add(e);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 列录像失败：" + e.Message);
            }

            list.Sort((a, b) => b.When.CompareTo(a.When));
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }

        private static Entry TryRead(string path)
        {
            try
            {
                var info = new FileInfo(path);
                // 只读文件头部就够了，但一局才十几 KB，整读更简单也更稳
                var replay = Replay.Parse(File.ReadAllText(path));
                if (replay == null || replay.Header == null) return null;

                var h = replay.Header;
                return new Entry
                {
                    Path = path,
                    FileName = info.Name,
                    When = info.LastWriteTime,
                    Bytes = info.Length,
                    Header = h,
                    Title = Describe(h),
                };
            }
            catch
            {
                return null;
            }
        }

        private static string Describe(ReplayHeader h)
        {
            string mode = ModeLabel(h);
            string result = h.GameOver
                ? (h.Winner == Team.Player ? "我方胜" : "我方败")
                : "没有打完";
            int sec = Mathf.Max(0, Mathf.RoundToInt(h.Duration));
            string dur = (sec / 60) + ":" + (sec % 60).ToString("00");
            return mode + "  ·  " + result + "  ·  " + dur;
        }

        /// <summary>
        /// 回放规模：三方/多方按各联盟人数写成 6v6v6、3v6v6；旧的两方录像没有 Sides
        /// 字段，继续按 PerSide 写 3v3。文件名校验和列表标题共用这一处。
        /// </summary>
        public static string ModeLabel(ReplayHeader h)
        {
            if (h == null) return "?";
            if (h.Sides >= 2)
            {
                var sb = new StringBuilder(16);
                int n = Math.Min(h.Sides, Teams.MaxSides);
                bool any = false;
                for (int s = 0; s < n; s++)
                {
                    int count = h.SideCounts[s];
                    if (count < 1) continue;
                    if (any) sb.Append('v');
                    sb.Append(count);
                    any = true;
                }
                if (any) return sb.ToString();
            }
            return h.PerSide + "v" + h.PerSide;
        }

        public static Replay Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                return Replay.Parse(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 读录像失败：" + e.Message);
                return null;
            }
        }

        public static void Delete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception e) { Debug.LogWarning("[IronCrown] 删录像失败：" + e.Message); }
        }

        /// <summary>现在占了多少：<paramref name="count"/> 份、共多少字节。面板顶部显示用。</summary>
        public static long Usage(out int count)
        {
            count = 0;
            long bytes = 0;
            try
            {
                if (!Directory.Exists(Dir)) return 0;

                string[] files = Directory.GetFiles(Dir, "*" + Ext);
                for (int i = 0; i < files.Length; i++)
                {
                    count++;
                    bytes += new FileInfo(files[i]).Length;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 统计录像占用失败：" + e.Message);
            }
            return bytes;
        }

        /// <summary>一次删光（面板上的「清空」）。</summary>
        public static int DeleteAll()
        {
            int n = 0;
            try
            {
                if (!Directory.Exists(Dir)) return 0;
                string[] files = Directory.GetFiles(Dir, "*" + Ext);
                for (int i = 0; i < files.Length; i++)
                {
                    File.Delete(files[i]);
                    n++;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 清空录像失败：" + e.Message);
            }
            return n;
        }

        /// <summary>超过上限就按修改时间从旧到新删。</summary>
        private static void Prune()
        {
            try
            {
                string[] files = Directory.GetFiles(Dir, "*" + Ext);
                if (files.Length <= MaxFiles) return;

                Array.Sort(files, delegate (string a, string b)
                {
                    return File.GetLastWriteTime(a).CompareTo(File.GetLastWriteTime(b));
                });

                for (int i = 0; i < files.Length - MaxFiles; i++)
                    File.Delete(files[i]);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IronCrown] 清理旧录像失败：" + e.Message);
            }
        }
    }
}
