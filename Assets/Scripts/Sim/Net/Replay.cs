using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace IronCrown.Sim
{
    /// <summary>
    /// 一局录像的头部：怎么开的局、谁赢了、最后的统计。
    /// 地图原样内嵌（`MapData` 的文本格式），所以换了内置地图库也能回放。
    /// </summary>
    public sealed class ReplayHeader
    {
        public MapData Map;
        public int PerSide = 1;
        /// <summary>0 = 旧录像的两边等人数；2/3 = 新录像的方数，配合 SideCounts/SideScales。</summary>
        public int Sides;
        public readonly int[] SideCounts = new int[Teams.MaxSides];
        public readonly float[] SideScales = new float[Teams.MaxSides];
        public int MapSize = 96;
        public float ResourceScale = 1f;
        public float AiScale = 1f;
        public float AllyScale = 1f;
        public int Persona;

        /// <summary>录制时的参数快照（<see cref="SimTuning.Snapshot"/>）。回放必须用同一套数。</summary>
        public string Tuning = "";

        /// <summary>录制时的游戏版本（"v0.9.0 · build 12"）。老录像里没有这一行，读成空串即可。</summary>
        public string Version = "";

        /// <summary>这局打了多久（秒）。</summary>
        public float Duration;

        public Team Winner;
        public bool GameOver;

        // ---- 战后统计（每个槽位一行，回放列表直接显示，不用重放一遍） ----
        public readonly int[] Killed = new int[Teams.MaxSlots];
        public readonly int[] Lost = new int[Teams.MaxSlots];
        public readonly int[] Razed = new int[Teams.MaxSlots];
        public readonly float[] Gathered = new float[Teams.MaxSlots];
        public readonly float[] FoodProduced = new float[Teams.MaxSlots];
    }

    /// <summary>
    /// 录像文件：头部 + 玩家指令序列。
    ///
    /// 只存**玩家**的指令。AI 是确定性的（没有随机数，只看世界状态），
    /// 回放时它自己会照着同样的状态再走一遍 —— 于是十分钟的一局只有几百行，
    /// 文件几十 KB，而不是每 tick 存一次全场。
    ///
    /// 格式是纯 ASCII 文本，出问题能直接打开看：
    ///   IRONCROWNREPLAY1
    ///   perSide 1 / mapSize 96 / resScale 1 / aiScale 1.3 / allyScale 1 / persona 2
    ///   duration 516.4 / winner 0 / gameOver 1
    ///   tune AiMinArmyToPush=8;...
    ///   stat 0 12 30 3 5400 3200        击杀 损失 拆楼 采集 产粮
    ///   map-begin
    ///   （MapData 的文本，第一行是 IRONCROWNMAP2）
    ///   map-end
    ///   c <tick> <side> <type> <a> <b> <c> <d> <x> <z> <ids 逗号分隔>
    /// </summary>
    public sealed class Replay
    {
        public const string Magic = "IRONCROWNREPLAY1";

        public ReplayHeader Header = new ReplayHeader();

        /// <summary>按 tick 升序；同一 tick 内保持录制顺序（后下的覆盖先下的）。</summary>
        public readonly List<SimCommand> Commands = new List<SimCommand>();

        public int TickCount
        {
            get { return (int)Math.Ceiling(Header.Duration / ReplayRunner.Dt); }
        }

        // ---------------- 写 ----------------

        public string Serialize()
        {
            var h = Header;
            var sb = new StringBuilder(8192);
            sb.Append(Magic).Append('\n');
            sb.Append("perSide ").Append(h.PerSide).Append('\n');
            if (h.Sides >= 2)
            {
                sb.Append("sides ").Append(h.Sides).Append('\n');
                sb.Append("sideCounts");
                for (int i = 0; i < h.Sides; i++) sb.Append(' ').Append(h.SideCounts[i]);
                sb.Append('\n');
                sb.Append("sideScales");
                for (int i = 0; i < h.Sides; i++) sb.Append(' ').Append(F(h.SideScales[i]));
                sb.Append('\n');
            }
            sb.Append("mapSize ").Append(h.MapSize).Append('\n');
            sb.Append("resScale ").Append(F(h.ResourceScale)).Append('\n');
            sb.Append("aiScale ").Append(F(h.AiScale)).Append('\n');
            sb.Append("allyScale ").Append(F(h.AllyScale)).Append('\n');
            sb.Append("persona ").Append(h.Persona).Append('\n');
            sb.Append("duration ").Append(F(h.Duration)).Append('\n');
            sb.Append("winner ").Append((int)h.Winner).Append('\n');
            sb.Append("gameOver ").Append(h.GameOver ? 1 : 0).Append('\n');
            sb.Append("tune ").Append(h.Tuning ?? "").Append('\n');
            sb.Append("ver ").Append(h.Version ?? "").Append('\n');

            for (int i = 0; i < Teams.MaxSlots; i++)
            {
                sb.Append("stat ").Append(i)
                  .Append(' ').Append(h.Killed[i])
                  .Append(' ').Append(h.Lost[i])
                  .Append(' ').Append(h.Razed[i])
                  .Append(' ').Append(F(h.Gathered[i]))
                  .Append(' ').Append(F(h.FoodProduced[i]))
                  .Append('\n');
            }

            sb.Append("map-begin\n");
            if (h.Map != null) sb.Append(h.Map.Serialize());
            sb.Append("map-end\n");

            for (int i = 0; i < Commands.Count; i++)
            {
                var c = Commands[i];
                sb.Append("c ").Append(c.Tick)
                  .Append(' ').Append(c.Side)
                  .Append(' ').Append((int)c.Type)
                  .Append(' ').Append(c.A)
                  .Append(' ').Append(c.B)
                  .Append(' ').Append(c.C)
                  .Append(' ').Append(c.D)
                  .Append(' ').Append(F(c.X))
                  .Append(' ').Append(F(c.Z))
                  .Append(' ');

                if (c.Ids != null)
                    for (int k = 0; k < c.Ids.Length; k++)
                    {
                        if (k > 0) sb.Append(',');
                        sb.Append(c.Ids[k]);
                    }
                sb.Append('\n');
            }

            return sb.ToString();
        }

        private static string F(float v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        // ---------------- 读 ----------------

        public static Replay Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;

            string[] lines = text.Replace("\r", "").Split('\n');
            if (lines.Length < 2) return null;
            if (lines[0].Trim() != Magic) return null;

            var r = new Replay();
            var h = r.Header;
            var mapLines = new StringBuilder();
            bool inMap = false;

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.Trim();
                if (trimmed.Length == 0) continue;

                if (inMap)
                {
                    if (trimmed == "map-end") { inMap = false; continue; }
                    mapLines.Append(line).Append('\n');
                    continue;
                }

                string[] p = trimmed.Split(' ');
                switch (p[0])
                {
                    case "map-begin": inMap = true; break;
                    case "perSide": h.PerSide = I(p, 1); break;
                    case "sides": h.Sides = I(p, 1); break;
                    case "sideCounts":
                        for (int s = 0; s < h.Sides && s < Teams.MaxSides && s + 1 < p.Length; s++)
                            h.SideCounts[s] = I(p, s + 1);
                        break;
                    case "sideScales":
                        for (int s = 0; s < h.Sides && s < Teams.MaxSides && s + 1 < p.Length; s++)
                            h.SideScales[s] = Fl(p, s + 1, 1f);
                        break;
                    case "mapSize": h.MapSize = I(p, 1); break;
                    case "resScale": h.ResourceScale = Fl(p, 1, 1f); break;
                    case "aiScale": h.AiScale = Fl(p, 1, 1f); break;
                    case "allyScale": h.AllyScale = Fl(p, 1, 1f); break;
                    case "persona": h.Persona = I(p, 1); break;
                    case "duration": h.Duration = Fl(p, 1, 0f); break;
                    case "winner": h.Winner = (Team)I(p, 1); break;
                    case "gameOver": h.GameOver = I(p, 1) != 0; break;
                    case "tune": h.Tuning = trimmed.Length > 5 ? trimmed.Substring(5) : ""; break;
                    case "ver": h.Version = trimmed.Length > 4 ? trimmed.Substring(4) : ""; break;
                    case "stat":
                        {
                            int slot = I(p, 1);
                            if (slot < 0 || slot >= Teams.MaxSlots) break;
                            h.Killed[slot] = I(p, 2);
                            h.Lost[slot] = I(p, 3);
                            h.Razed[slot] = I(p, 4);
                            h.Gathered[slot] = Fl(p, 5, 0f);
                            h.FoodProduced[slot] = Fl(p, 6, 0f);
                            break;
                        }
                    case "c": r.AddParsedCommand(p); break;
                }
            }

            h.Map = MapData.Parse(mapLines.ToString());
            r.SortByTick();
            return r;
        }

        private void AddParsedCommand(string[] p)
        {
            if (p.Length < 10) return;

            var c = new SimCommand
            {
                Tick = I(p, 1),
                Side = (byte)I(p, 2),
                Type = (CommandType)I(p, 3),
                A = I(p, 4),
                B = I(p, 5),
                C = I(p, 6),
                D = I(p, 7),
                X = Fl(p, 8, 0f),
                Z = Fl(p, 9, 0f),
            };

            string ids = p.Length > 10 ? p[10] : "";
            if (ids.Length > 0 && ids != "-")
            {
                string[] parts = ids.Split(',');
                var list = new int[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                    int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out list[i]);
                c.Ids = list;
            }

            Commands.Add(c);
        }

        /// <summary>
        /// 按 tick 排序，**稳定**：同一 tick 内保持写入顺序。
        /// 用插入排序（文件本来就基本有序），也避免 `List.Sort` 的不稳定性把
        /// "先移动再停止"变成"先停止再移动"。
        /// </summary>
        private void SortByTick()
        {
            for (int i = 1; i < Commands.Count; i++)
            {
                var c = Commands[i];
                int j = i - 1;
                while (j >= 0 && Commands[j].Tick > c.Tick)
                {
                    Commands[j + 1] = Commands[j];
                    j--;
                }
                Commands[j + 1] = c;
            }
        }

        private static int I(string[] p, int i)
        {
            if (i >= p.Length) return 0;
            int v;
            int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
            return v;
        }

        private static float Fl(string[] p, int i, float fallback)
        {
            if (i >= p.Length) return fallback;
            float v;
            if (!float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return fallback;
            return v;
        }
    }

    /// <summary>
    /// 回放器：按录像造一个一模一样的局，然后一 tick 一 tick 往前推。
    ///
    /// 用它而不是"重新开一局再把指令塞进去"，是因为**构造世界的那段逻辑必须只有一份**：
    /// 开局经济、难度倍率、AI 性格全在 <see cref="MatchSetup.Build"/> 里，
    /// 这里只是把录音里的参数填进去。
    /// </summary>
    public sealed class ReplayRunner
    {
        /// <summary>固定 20 Hz。和 `BattleBootstrap` 的 tickHz 一致 —— 不一致回放就会漂。</summary>
        public const float Dt = 1f / 20f;

        public readonly Replay Replay;
        public readonly World World;

        /// <summary>已经模拟了多少 tick（= 录像里的 tick 号）。</summary>
        public int Tick;

        private int _cursor;

        private ReplayRunner(Replay replay, World world)
        {
            Replay = replay;
            World = world;
        }

        public static ReplayRunner Create(Replay replay)
        {
            if (replay == null || replay.Header == null || replay.Header.Map == null) return null;

            // 参数必须还原成录制时那套，否则同样的指令会算出不同的经济
            SimTuning.Restore(replay.Header.Tuning);

            var h = replay.Header;
            var setup = new MatchSetup
            {
                Map = h.Map,
                PerSide = h.PerSide,
                MapSize = h.MapSize,
                ResourceScale = h.ResourceScale,
                AiScale = h.AiScale,
                AllyScale = h.AllyScale,
                Persona = h.Persona,
            };
            if (h.Sides >= 2)
            {
                setup.Sides = h.Sides;
                for (int s = 0; s < h.Sides && s < Teams.MaxSides; s++)
                {
                    setup.SideCounts[s] = h.SideCounts[s];
                    setup.SideScales[s] = h.SideScales[s];
                }
            }

            var w = setup.Build();
            if (w == null) return null;

            w.Recorder = null;   // 回放不录制（否则 Execute 会把自己再记一遍）
            w.RulesLocked = true;
            return new ReplayRunner(replay, w);
        }

        /// <summary>推进一个 tick：先把这一 tick 的指令全执行掉，再 tick。</summary>
        public void Step()
        {
            int next = Tick + 1;

            while (_cursor < Replay.Commands.Count)
            {
                var c = Replay.Commands[_cursor];
                if (c.Tick > next) break;
                _cursor++;
                World.Execute(c);
            }

            World.Tick(Dt);
            Tick = next;
        }

        /// <summary>推进到指定 tick（不会越过录像长度）。返回是否真的到了。</summary>
        public void RunTo(int tick)
        {
            while (Tick < tick && !World.GameOver) Step();
        }

        /// <summary>跑到结束。返回跑了多少 tick。</summary>
        public int RunAll()
        {
            int limit = Replay.TickCount + 40;   // 预留几秒，等 AI 把最后一波打完
            while (Tick < limit && !World.GameOver) Step();
            return Tick;
        }
    }
}
