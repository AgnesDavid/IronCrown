using System;

namespace IronCrown.Sim
{
    /// <summary>
    /// "这一局怎么开"的完整描述：地图 + 分边 + 开局经济 + 难度 + AI 性格。
    ///
    /// 存在的理由：开工和回放必须造出**一模一样**的世界。以前这段逻辑写在
    /// `BattleBootstrap.BuildWorld` 里，只在 Game 层，录像要在引擎外回放就抄不到它 ——
    /// 抄一份的结果是"回放和实战慢慢就不一样了"。现在两边都调这里。
    /// </summary>
    public sealed class MatchSetup
    {
        /// <summary>地图数据。null = 按 <see cref="PerSide"/> 和 <see cref="MapSize"/> 程序生成。</summary>
        public MapData Map;

        /// <summary>每边几个玩家（1 = 1v1，2 = 2v2，3 = 3v3）。</summary>
        public int PerSide = 1;

        /// <summary>没有地图数据时程序生成地图用的尺寸。</summary>
        public int MapSize = 96;

        /// <summary>
        /// 新模式：0 = 旧的两边等人数路径；2/3 = 任意二/三方。
        /// 为 0 时完全沿用 PerSide/AiScale/AllyScale，老回放和 SimBench 的旧路径不受影响。
        /// </summary>
        public int Sides;

        /// <summary>每方人数（1~6），仅 Sides≥2 时使用；槽位按方连续排列。</summary>
        public readonly int[] SideCounts = new int[Teams.MaxSides];

        /// <summary>每方 AI 的收入倍率，仅 Sides≥2 时使用；0 号槽（人类）永远是 1。</summary>
        public readonly float[] SideScales = new float[Teams.MaxSides];

        /// <summary>起始资源倍率（设置里的 ×0.5 / ×1 / ×2）。</summary>
        public float ResourceScale = 1f;

        /// <summary>红方（敌人）的收入倍率，就是 AI 难度。</summary>
        public float AiScale = 1f;

        /// <summary>蓝方队友的收入倍率。</summary>
        public float AllyScale = 1f;

        /// <summary>AI 性格：0 = 随机（按主城抽签），1 = 激进，2 = 均衡，3 = 龟缩。</summary>
        public int Persona;

        /// <summary>
        /// 造世界。0 号槽永远是"玩家自己"（不挂 AI、收入倍率 1），其余槽位一律挂 AI。
        /// 回放也用这套 —— 所以回放里 0 号槽的指令来自录像，别的槽位是 AI 自己打的。
        /// </summary>
        public World Build()
        {
            if (Sides >= 2) return BuildMulti();

            World w = Map != null ? World.CreateCustom(Map, PerSide) : null;

            if (w == null && PerSide > 1) w = World.CreateTeamMatch(PerSide, MapSize);
            if (w == null) w = World.CreateDefault(MapSize);
            if (w == null) return null;

            // 起始资源/农民：参数面板里的数（我方、AI 两套）× 设置里的「起始资源」倍率。
            // CreateCustom/CreateDefault 内部已经发过一次默认值，这里是"覆盖"不是"追加"。
            w.ApplyStartupEconomy(ResourceScale);

            for (int i = 0; i < w.PlayerCount; i++)
            {
                if (i == 0) { w.IncomeScale[i] = 1f; continue; }
                bool blue = w.Alliance[i] == 0;
                w.IncomeScale[i] = blue ? AllyScale : AiScale;
            }

            w.Ais.Clear();
            for (int i = 1; i < w.PlayerCount; i++)
                w.Ais.Add(new SimpleAi((Team)i, Persona));

            return w;
        }

        /// <summary>二/三方任意人数：图不够就生成平衡图，预算/难度/联盟都按方写。</summary>
        private World BuildMulti()
        {
            if (SideCounts == null || Sides < 2 || Sides > Teams.MaxSides) return null;

            int total = 0;
            for (int s = 0; s < Sides; s++)
            {
                int count = SideCounts[s];
                if (count < 1 || count > Teams.MaxPlayersPerSide) return null;
                total += count;
            }
            if (total < 2 || total > Teams.MaxSlots) return null;

            // 玩家选的地图（内置/自定义）只有提供够所有参战方的主城时才沿用。
            if (!MapCovers(Map, Sides, SideCounts))
            {
                Map = MapLibrary.BuildMultiSide(Sides, SideCounts, MapSize);
                if (Map == null) return null;
            }

            var w = World.CreateCustom(Map, Sides, SideCounts);
            if (w == null)
            {
                // 自定义图的主城被地形/建筑卡住时退回生成图，不能把一个造不出来的局丢给 Game 层。
                Map = MapLibrary.BuildMultiSide(Sides, SideCounts, MapSize);
                if (Map == null) return null;
                w = World.CreateCustom(Map, Sides, SideCounts);
            }
            if (w == null) return null;

            MapSize = Map.Size;
            w.ApplyStartupEconomy(ResourceScale);
            for (int i = 0; i < w.PlayerCount; i++)
            {
                if (i == 0) { w.IncomeScale[i] = 1f; continue; }
                int side = w.Alliance[i];
                float scale = side >= 0 && side < Teams.MaxSides ? SideScales[side] : 1f;
                w.IncomeScale[i] = scale > 0f ? scale : 1f;
            }

            w.Ais.Clear();
            for (int i = 1; i < w.PlayerCount; i++)
                w.Ais.Add(new SimpleAi((Team)i, Persona));
            return w;
        }

        public static bool MapCovers(MapData map, int sides, int[] counts)
        {
            if (map == null) return false;
            for (int s = 0; s < sides; s++)
                if (counts[s] < 1 || map.CountBases(s) < counts[s]) return false;
            return true;
        }
    }
}
