using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    /// <summary>
    /// 内置地图库：每张图有明确的战术意图，不是"随机撒点"。
    ///
    /// 三条硬规则，任何一张图都不能破：
    ///   1. **180° 旋转对称**：每个特征都按 (x,y) → (n-1-x, n-1-y) 画两遍，
    ///      双方到资源的距离、到隘口的距离完全一致，没有"运气好的一边"。
    ///   2. **两个主城必须连通**：否则谁也打不到谁，对局永远打不完。
    ///      所有障碍都留了明确的缺口，`SimBench maps` 会逐张验证连通性。
    ///   3. **主城脚下留空**：3×3 主城 + 一圈走位空间，不能把城摆进山里。
    ///
    /// 为什么用代码生成而不是存成地图文件：这些图是**规则**（一道山脊、两条河），
    /// 不是手绘像素。代码生成能同时适配 64/96/128 三种地图尺寸，
    /// 也不会因为改一个数字就要重画一张图。
    /// </summary>
    public static class MapLibrary
    {
        public struct Preset
        {
            public string Name;
            public string Intent;   // 一句话说明这张图想考什么
        }

        /// <summary>下标 0 是"随机（程序生成）"，其余是内置图。顺序要和设置面板的循环顺序一致。</summary>
        public static readonly Preset[] Presets =
        {
            new Preset { Name = "随机",       Intent = "程序生成，每局地形不同" },
            new Preset { Name = "峡口会战",   Intent = "一道山脊把地图分成两半，只有一个缺口——逼出正面决战" },
            new Preset { Name = "双河渡口",   Intent = "两条河、四个渡口，谁控住渡口谁控住战场" },
            new Preset { Name = "密林绕行",   Intent = "大片森林切成迷宫，木材管够但视野和行军都受限" },
            new Preset { Name = "中央金矿",   Intent = "金矿几乎全在地图中央，不出去抢就养不起军队" },
            new Preset { Name = "环形要塞",   Intent = "每个基地被山环住，只有一个朝内的城门——守方占便宜" },
            new Preset { Name = "开阔平原",   Intent = "几乎没有障碍，纯拼兵种搭配和操作，骑兵最强" },
        };

        public static int Count { get { return Presets.Length; } }

        private static readonly Random PickRandom = new Random();

        /// <summary>“随机”对局：从所有内置战术图里随机抽一张，而不是每局都回到固定默认图。</summary>
        public static MapData BuildRandom(int size, int perSide)
        {
            int preset = 1 + PickRandom.Next(Presets.Length - 1);
            return Build(preset, size, perSide);
        }

        /// <summary>0 = 随机（返回 null，调用方走 World.CreateDefault）。</summary>
        public static MapData Build(int preset, int size)
        {
            return Build(preset, size, 1);
        }

        /// <summary>
        /// <paramref name="perSide"/> = 每边几个玩家（2v2 是 2，3v3 是 3）。
        ///
        /// 2026-12-11：以前内置图固定"每边一座城"，2v2/3v3 只能靠 MatchSetup 事后补基地 ——
        /// 补出来的城和地形没关系，经常贴在山里或者贴着边。现在直接按**一簇**排：
        /// 沿角平分线（45°）展开，间距 18 格（调研：队友 18~26 格，能互相支援但不会挤在一起）。
        /// </summary>
        public static MapData Build(int preset, int size, int perSide)
        {
            if (preset <= 0 || preset >= Presets.Length) return null;

            int n = Math.Max(48, size);
            var data = new MapData(n);
            // 主城位置：n/5（不是 n/4）。两个主城的直线距离从 0.71n 拉到 0.85n，
            // 96 图上约 81 格 ≈ 33 秒 —— 落在竞技 RTS 的"接敌 33~38 秒"区间（2026-12-11 按调研改）。
            int b = n / 5;                       // 基地中心
            perSide = Math.Max(1, Math.Min(3, perSide));

            AddSideBases(data, n, b, 0, perSide);          // 蓝方（我方）
            AddSideBases(data, n, b, 1, perSide);          // 红方（AI），180° 对称

            switch (preset)
            {
                case 1: BuildChokepoint(data, n, b); break;
                case 2: BuildRiver(data, n, b); break;
                case 3: BuildForestMaze(data, n, b); break;
                case 4: BuildCenterGold(data, n, b); break;
                case 5: BuildRingFortress(data, n, b); break;
                default: BuildOpenPlain(data, n, b); break;
            }

            // 每个主城脚下和出生点必须干净：3×3 城 + 农民站位 + 一圈活动空间
            for (int i = 0; i < data.Bases.Count; i++)
                Clear(data, data.Bases[i].X, data.Bases[i].Y, 4);

            AddStandardNodes(data, preset, n, b);
            // 除了"中央金矿"（那张图自己就有中心矿区），其余每张图的中央都补一圈争夺点：
            // 调研里"中央必须有意义"——没有目标的开阔地带会让对局变成两边各自推线。
            if (preset != 4) AddContestedNodes(data, n);
            return data;
        }

        /// <summary>
        /// 一边的 <paramref name="perSide"/> 座主城：沿 45° 方向排开，整簇关于地图中心对称。
        /// 偏移按"第 i 座偏离中心多少"算，1v1 时偏移为 0，和以前完全一致。
        /// </summary>
        private static void AddSideBases(MapData d, int n, int b, int side, int perSide)
        {
            const float Spacing = 18f;
            const float k = 0.70711f;    // 45°：x 和 y 各让一半，整簇看起来是一个"角"

            for (int i = 0; i < perSide; i++)
            {
                float o = (i - (perSide - 1) * 0.5f) * Spacing;
                int dx = (int)Math.Round(o * k);
                int x = side == 0 ? b + dx : n - 1 - b - dx;
                int y = side == 0 ? b - dx : n - 1 - b + dx;

                x = Math.Max(3, Math.Min(n - 4, x));
                y = Math.Max(3, Math.Min(n - 4, y));
                d.AddBase(x, y, side);
            }
        }

        // ==================== 各张地图 ====================

        /// <summary>峡口：竖直山脊 + 正中一个主缺口 + 侧面一条远道——两条路线，不是单口互推。</summary>
        private static void BuildChokepoint(MapData d, int n, int b)
        {
            int mid = n / 2;
            // 缺口半宽：96 图上 = 2（宽度 5 格）。调研给的通行隘口是 3~6 格，
            // 以前是 n/18 = 5（宽 11 格），根本不算隘口，两军就是在这里对着堆兵。
            int gap = Math.Max(1, n / 48);
            int half = Math.Max(1, n / 64);         // 山脊半厚
            int flank = n / 6;                      // 侧面远道的位置
            int flankGap = Math.Max(1, n / 40);

            for (int y = 0; y < n; y++)
            {
                bool mainGap = Math.Abs(y - mid) <= gap;
                // 侧面远道：y 在两处对称位置，绕远但能过 —— 给"打不下正面"的一方一条路
                bool sideGap = Math.Abs(y - flank) <= flankGap || Math.Abs(y - (n - 1 - flank)) <= flankGap;
                if (mainGap || sideGap) continue;

                for (int x = mid - half; x < mid + half; x++)
                    d.Set(x, y, Terrain.Mountain);
            }

            // 缺口铺一条横路：让玩家一眼看出"这里能过"
            for (int y = mid - gap; y <= mid + gap; y++)
                for (int x = mid - half - 1; x <= mid + half; x++)
                    if (d.Get(x, y) == Terrain.Grass) d.Set(x, y, Terrain.Road);

            // 两侧林地，给弓兵一点掩体（同时也是木材点位置）
            Disc(d, b + 6, b - 8, Math.Max(2, n / 24), Terrain.Forest);
            Disc(d, n - 1 - b - 6, n - 1 - b + 8, Math.Max(2, n / 24), Terrain.Forest);
            Disc(d, mid - n / 6, mid + n / 6, Math.Max(2, n / 28), Terrain.Forest);
            Disc(d, n - 1 - (mid - n / 6), n - 1 - (mid + n / 6), Math.Max(2, n / 28), Terrain.Forest);
        }

        /// <summary>双河：两条横河，各自两个渡口。</summary>
        private static void BuildRiver(MapData d, int n, int b)
        {
            int r1 = n / 3, r2 = 2 * n / 3;
            int thick = Math.Max(2, n / 32);
            // 渡口宽 5（n/40 是半宽）：太宽就不叫渡口了，谁都能过 = 河白挖
            int fordW = Math.Max(2, n / 40);
            int f1 = n / 4, f2 = 3 * n / 4;

            for (int y = -thick; y <= thick; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    bool ford = Math.Abs(x - f1) <= fordW || Math.Abs(x - f2) <= fordW;
                    if (ford) continue;
                    d.Set(x, r1 + y, Terrain.Water);
                    d.Set(x, r2 - y, Terrain.Water);   // 镜像画另一条，保证对称
                }
            }

            // 渡口铺石板路
            for (int y = r1 - thick - 1; y <= r1 + thick + 1; y++)
                for (int x = 0; x < n; x++)
                    if (Math.Abs(x - f1) <= fordW || Math.Abs(x - f2) <= fordW)
                        if (d.Get(x, y) == Terrain.Grass) d.Set(x, y, Terrain.Road);

            for (int y = r2 - thick - 1; y <= r2 + thick + 1; y++)
                for (int x = 0; x < n; x++)
                    if (Math.Abs(x - f1) <= fordW || Math.Abs(x - f2) <= fordW)
                        if (d.Get(x, y) == Terrain.Grass) d.Set(x, y, Terrain.Road);

            // 河间沙洲上零星林地
            Disc(d, n / 2, n / 2, Math.Max(2, n / 30), Terrain.Marsh);
            Disc(d, n / 2 - 1, n / 2 - 1, Math.Max(2, n / 30), Terrain.Marsh);
        }

        /// <summary>密林迷宫：4×4 网格上的林块，留出斜向通道。</summary>
        private static void BuildForestMaze(MapData d, int n, int b)
        {
            int cells = 4;
            int step = n / cells;
            int r = Math.Max(3, n / 22);

            for (int gy = 0; gy < cells; gy++)
            {
                for (int gx = 0; gx < cells; gx++)
                {
                    int cx = step / 2 + gx * step;
                    int cy = step / 2 + gy * step;

                    // 中间两格留空，形成"中间开阔、四周林地"的结构
                    if (gx >= 1 && gx <= cells - 2 && gy >= 1 && gy <= cells - 2) continue;

                    Disc(d, cx, cy, r, Terrain.Forest);
                    Disc(d, n - 1 - cx, n - 1 - cy, r, Terrain.Forest);
                }
            }

            // 一条斜向空走廊：保证两个基地一定连通（斜线在 180° 旋转下自映射）
            for (int i = 0; i < n; i++)
            {
                for (int w = -1; w <= 1; w++)
                {
                    int x = i + w;
                    int y = i;
                    if (x >= 0 && y >= 0 && x < n && y < n && d.Get(x, y) == Terrain.Forest)
                        d.Set(x, y, Terrain.Grass);
                }
            }
        }

        /// <summary>中央金矿：金矿集中在中心，各自基地只有一小块。</summary>
        private static void BuildCenterGold(MapData d, int n, int b)
        {
            int mid = n / 2;

            // 中心一圈石山（留两个对称的入口）
            int rOuter = Math.Max(6, n / 10);
            int rInner = Math.Max(4, n / 16);
            for (int y = -rOuter; y <= rOuter; y++)
            {
                for (int x = -rOuter; x <= rOuter; x++)
                {
                    int d2 = x * x + y * y;
                    if (d2 > rOuter * rOuter || d2 < rInner * rInner) continue;
                    // 留出朝两个基地的缺口（±x 与 ±y 各留一条）
                    if (Math.Abs(y) <= 2 || Math.Abs(x) <= 2) continue;
                    d.Set(mid + x, mid + y, Terrain.Mountain);
                }
            }

            // 中心地面压成石头色（视觉上区分"金矿区"）
            Disc(d, mid, mid, rInner - 1, Terrain.Marsh);

            // 外围零散林地
            Disc(d, b + 8, b + 10, Math.Max(2, n / 26), Terrain.Forest);
            Disc(d, n - 1 - b - 8, n - 1 - b - 10, Math.Max(2, n / 26), Terrain.Forest);
        }

        /// <summary>环形要塞：每个基地被山围住，城门朝向地图中心。</summary>
        private static void BuildRingFortress(MapData d, int n, int b)
        {
            // 城门半角 0.30（≈17°）：96 图上半径 8 → 缺口约 5 格。
            // 以前是 0.55（≈31°，缺口 8.8 格），"城门"比兵营还宽，山墙等于没有。
            int r = Math.Max(6, n / 12);
            RingWithGate(d, b, b, r, Math.Max(1, n / 64), 45f, 0.30f, Terrain.Mountain);
            RingWithGate(d, n - 1 - b, n - 1 - b, r, Math.Max(1, n / 64), 45f, 0.30f, Terrain.Mountain);

            // 城外零星林地（对称）
            Disc(d, n / 2, n / 6, Math.Max(2, n / 26), Terrain.Forest);
            Disc(d, n - 1 - n / 2, n - 1 - n / 6, Math.Max(2, n / 26), Terrain.Forest);
            Disc(d, n / 6, n / 2, Math.Max(2, n / 26), Terrain.Forest);
            Disc(d, n - 1 - n / 6, n - 1 - n / 2, Math.Max(2, n / 26), Terrain.Forest);
        }

        /// <summary>开阔平原：没有天然的墙，靠"中央岩丘 + 几块林地"给远程和骑兵一点地形可用。</summary>
        private static void BuildOpenPlain(MapData d, int n, int b)
        {
            // 只有几块小林地当参照物（对称）
            int r = Math.Max(2, n / 30);
            Disc(d, b + 10, b - 6, r, Terrain.Forest);
            Disc(d, n - 1 - b - 10, n - 1 - b + 6, r, Terrain.Forest);
            Disc(d, b - 6, b + 10, r, Terrain.Forest);
            Disc(d, n - 1 - (b - 6), n - 1 - (b + 10), r, Terrain.Forest);

            // 中央岩丘：原本这张图中间什么都没有，争夺点也就没有掩护。
            // 现在中间是唯一的地标，绕它走 = 多花时间，绕不过去就只能正面打。
            Disc(d, n / 2, n / 2, Math.Max(3, n / 20), Terrain.Mountain);

            // 中线两侧各一块林地（180° 对称）：绕行和埋伏的落点
            Disc(d, n / 2 - n / 6, n / 2 + n / 6, Math.Max(2, n / 22), Terrain.Forest);
            Disc(d, n - 1 - (n / 2 - n / 6), n - 1 - (n / 2 + n / 6), Math.Max(2, n / 22), Terrain.Forest);
        }

        // ==================== 资源点 ====================

        /// <summary>
        /// 标准资源：每边 3 金 2 木 1 石，各自镜像。
        /// 不同地图额外加的（中央金矿、密林木材）在下面单独处理。
        /// </summary>
        /// <summary>
        /// 资源点储量统一乘这个系数（2026-12-03）。
        ///
        /// 原来一张图的金矿够 3 个农民采 62 分钟，而一局 10 分钟 —— 抢矿、扩张、控图全无意义。
        /// 乘 0.375 之后：金约 14 分钟、木约 4.3 分钟、石约 5 分钟（3 人、扣再生），
        /// 中后期必须往地图中间走。所有内置图共用这个系数，改平衡只改一处。
        /// </summary>
        public const float NodeAmountScale = 0.375f;

        private static void AddStandardNodes(MapData d, int preset, int n, int b)
        {
            switch (preset)
            {
                case 4:   // 中央金矿：每边只有一小块金 + 石头，大头在中间
                    NodePair(d, b + 5, b + 1, ResType.Gold, 1500);
                    NodePair(d, b + 1, b + 5, ResType.Wood, 1400);
                    NodePair(d, b - 5, b + 2, ResType.Wood, 1400);
                    NodePair(d, b + 2, b - 5, ResType.Stone, 900);

                    // 中央矿脉：四簇金，绕中心对称
                    int mid = n / 2;
                    int r = Math.Max(2, n / 22);
                    NodePair(d, mid - r, mid - r, ResType.Gold, 4000);
                    NodePair(d, mid + r, mid + r, ResType.Gold, 4000);
                    NodePair(d, mid - r, mid + r, ResType.Gold, 3000);
                    NodePair(d, mid + r, mid - r, ResType.Gold, 3000);
                    break;

                case 3:   // 密林：木材管够
                    NodePair(d, b + 6, b + 2, ResType.Gold, 3500);
                    NodePair(d, b + 2, b + 7, ResType.Gold, 2500);
                    NodePair(d, b - 5, b + 4, ResType.Wood, 2200);
                    NodePair(d, b + 4, b - 5, ResType.Wood, 2200);
                    NodePair(d, b - 7, b - 2, ResType.Wood, 1800);
                    NodePair(d, b + 8, b - 4, ResType.Stone, 900);
                    break;

                default:
                    NodePair(d, b + 6, b + 2, ResType.Gold, 4000);
                    NodePair(d, b + 2, b + 7, ResType.Gold, 4000);
                    NodePair(d, b - 5, b + 5, ResType.Gold, 3000);
                    NodePair(d, b - 6, b - 2, ResType.Wood, 1400);
                    NodePair(d, b - 2, b - 6, ResType.Wood, 1400);
                    NodePair(d, b + 8, b - 4, ResType.Stone, 900);

                    // 2026-12-05：玩家要求"多放一些资源"。每边再加 2 金 1 木 1 石，
                    // 位置故意放在基地的另一侧（外圈），逼农民走出去而不是全挤在门口。
                    NodePair(d, b + 9, b + 9, ResType.Gold, 2500);
                    NodePair(d, b - 9, b - 3, ResType.Gold, 2200);
                    NodePair(d, b + 3, b - 7, ResType.Wood, 1300);
                    NodePair(d, b - 10, b + 2, ResType.Stone, 700);

                    // 第二片矿区（"自然分矿"）：离主城约 0.25 张图，朝地图中心方向。
                    // 调研给的比例是 主矿 : 自然 : 三矿 ≈ 1 : 0.83 : 0.67 ——
                    // 以前只有"城门口"和"中央"两档，中间是空的，中期没有可抢的目标。
                    NodePair(d, b + n / 4, b + n / 8, ResType.Gold, 3200);
                    NodePair(d, b + n / 8, b + n / 4, ResType.Gold, 3200);
                    NodePair(d, b + n / 5, b + n / 5, ResType.Wood, 1500);
                    NodePair(d, b + n / 5 + 3, b + n / 5 - 3, ResType.Stone, 800);
                    break;
            }
        }

        /// <summary>
        /// 中央争夺点：围绕地图中心摆几对资源，位置在**垂直于两主城连线**的方向上 ——
        /// 离双方等距，谁先到都不亏，谁想长期占住就得分兵守（调研里"争夺型分矿"的定义）。
        /// NodePair 自己会做 180° 镜像，所以这里每写一处就等于两侧各一处。
        /// </summary>
        private static void AddContestedNodes(MapData d, int n)
        {
            int mid = n / 2;
            int r = Math.Max(3, n / 8);

            NodePair(d, mid - r, mid + r, ResType.Gold, 2600);    // 中心两侧的金
            NodePair(d, mid - r / 2, mid + r / 2, ResType.Wood, 1800);
            NodePair(d, mid + r / 2, mid - r / 2, ResType.Stone, 1200);
        }

        /// <summary>加一对镜像资源点。落点会自动挪到最近的空地上，保证不会种在山里。</summary>
        private static void NodePair(MapData d, int x, int y, ResType kind, float amount)
        {
            if (!FindFree(d, ref x, ref y)) return;

            // 储量统一乘系数：上面那些数字是"旧平衡"下的原始值，方便对照，
            // 实际落地的是压缩后的量（见 NodeAmountScale）。
            float scaled = Math.Max(50f, amount * NodeAmountScale);
            d.AddNode(x, y, kind, scaled);

            int mx = d.Size - 1 - x, my = d.Size - 1 - y;
            if (mx == x && my == y) return;
            d.AddNode(mx, my, kind, scaled);
        }

        private static bool FindFree(MapData d, ref int x, ref int y)
        {
            for (int r = 0; r <= 4; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= d.Size || ny >= d.Size) continue;
                        if (!IsWalkable(d.Get(nx, ny))) continue;
                        x = nx; y = ny;
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool IsWalkable(Terrain t)
        {
            return t != Terrain.Mountain && t != Terrain.Water;
        }

        // ==================== 画图工具 ====================

        private static void Disc(MapData d, int cx, int cy, int r, Terrain t)
        {
            for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (x < 0 || y < 0 || x >= d.Size || y >= d.Size) continue;
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r) continue;
                    d.Set(x, y, t);
                }
        }

        /// <summary>环形山墙，朝 gateAngleDeg 方向留一个角宽 halfAngle 的缺口。</summary>
        private static void RingWithGate(MapData d, int cx, int cy, int r, int thick,
                                         float gateAngleDeg, float halfAngle, Terrain t)
        {
            float gate = gateAngleDeg * (float)Math.PI / 180f;

            for (int y = cy - r - thick; y <= cy + r + thick; y++)
            {
                for (int x = cx - r - thick; x <= cx + r + thick; x++)
                {
                    if (x < 0 || y < 0 || x >= d.Size || y >= d.Size) continue;

                    float dx = x - cx, dy = y - cy;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (dist < r - thick || dist > r + thick) continue;

                    // 城门缺口
                    float ang = (float)Math.Atan2(dy, dx);
                    float diff = Math.Abs(NormalizeAngle(ang - gate));
                    if (diff < halfAngle) continue;

                    d.Set(x, y, t);
                }
            }
        }

        private static float NormalizeAngle(float a)
        {
            while (a > (float)Math.PI) a -= 2f * (float)Math.PI;
            while (a < -(float)Math.PI) a += 2f * (float)Math.PI;
            return a;
        }

        // ==================== 多阵营平衡图（二/三方，每方 1~6） ====================

        private static readonly int[] MultiSizes = { 64, 96, 128, 160, 192, 224, 256 };

        /// <summary>
        /// 新模式的地图尺寸：先保证基地能按间距排下，再向上取界面已有的档位。
        /// 例如 6v6 自动到 128，6v6v6 自动到 256；用户选得更大则尊重用户。
        /// </summary>
        public static int MultiSideSize(int sides, int[] sideCounts, int requested)
        {
            int maxCount = 1;
            if (sideCounts != null)
                for (int s = 0; s < sides && s < sideCounts.Length; s++)
                    if (sideCounts[s] > maxCount) maxCount = sideCounts[s];
            maxCount = Math.Max(1, Math.Min(Teams.MaxPlayersPerSide, maxCount));
            int half = (maxCount - 1) * 18 / 2;

            int minPx;
            if (sides >= 3)
            {
                // 三方底边两侧的基地簇中心在 0.20n / 0.80n；最左一座必须有边距。
                int leftFit = (int)Math.Ceiling((half + 6) / 0.20);
                int topFit = 2 * (half + 6);
                minPx = Math.Max(leftFit, topFit);
            }
            else
            {
                minPx = 2 * (half + 6);
            }
            minPx = Math.Max(96, minPx);
            if (requested < minPx) requested = minPx;
            for (int i = 0; i < MultiSizes.Length; i++)
                if (MultiSizes[i] >= requested) return MultiSizes[i];
            return MultiSizes[MultiSizes.Length - 1];
        }

        /// <summary>
        /// 新组合（不等人数、超过 3 人、或三方）的通用平衡图。旧 1v1/2v2/3v3 预设图不走这里。
        /// 全部是草地，基地按方分行/三角排，每个玩家有自己的 2 金 1 木 1 石，中央再放争夺金矿。
        /// 不引入山/水，保证任意两方都能走到；后续要地形风格再单独加。
        /// </summary>
        public static MapData BuildMultiSide(int sides, int[] sideCounts, int requestedSize)
        {
            if (sides < 2 || sides > Teams.MaxSides || sideCounts == null) return null;
            for (int s = 0; s < sides; s++)
                if (sideCounts[s] < 1 || sideCounts[s] > Teams.MaxPlayersPerSide) return null;

            int n = MultiSideSize(sides, sideCounts, requestedSize);
            var d = new MapData(n);

            if (sides == 2)
            {
                int y0 = Math.Max(8, n * 21 / 100);
                int y1 = n - 1 - y0;
                AddBaseRow(d, n, 0, sideCounts[0], n / 2, y0);
                AddBaseRow(d, n, 1, sideCounts[1], n / 2, y1);
            }
            else
            {
                // 三角：蓝方在上，红方左下，紫方右下。
                int topY = Math.Max(8, n * 21 / 100);
                int bottomY = Math.Min(n - 9, n * 76 / 100);
                AddBaseRow(d, n, 0, sideCounts[0], n / 2, topY);
                AddBaseRow(d, n, 1, sideCounts[1], n / 5, bottomY);
                AddBaseRow(d, n, 2, sideCounts[2], n - 1 - n / 5, bottomY);
            }

            for (int i = 0; i < d.Bases.Count; i++)
                AddBaseResources(d, sides, d.Bases[i]);

            // 通用平衡图不再是一整块草地：中央加可通行湿地，给新模式的交战区一点地形差异。
            // Marsh 只增加移动成本、不阻断，任意两方仍然都能走到，不会破坏“任意人数可玩”。
            Disc(d, n / 2, n / 2, Math.Max(2, n / 18), Terrain.Marsh);
            if (sides == 2)
            {
                Disc(d, n / 3, n / 2, Math.Max(2, n / 28), Terrain.Marsh);
                Disc(d, n - 1 - n / 3, n / 2, Math.Max(2, n / 28), Terrain.Marsh);

                int gapR = Math.Max(2, n / 40);
                int gapA = n / 3, gapB = n - 1 - n / 3;
                bool riverVariant = PickRandom.Next(2) == 0;
                if (riverVariant)
                {
                    // 随机给部分两边图一条中央河：两个对称渡口/桥，水不可走、桥面是道路。
                    for (int y = n / 2 - 1; y <= n / 2; y++)
                    {
                        for (int x = 0; x < n; x++)
                        {
                            bool bridge = Math.Abs(x - gapA) <= gapR || Math.Abs(x - gapB) <= gapR;
                            d.Set(x, y, bridge ? Terrain.Road : Terrain.Water);
                        }
                    }
                }
                else
                {
                    // 否则是一条中央山脊，只留两个对称隘口；两端不封边，外侧仍可绕。
                    for (int y = n / 2 - 1; y <= n / 2; y++)
                    {
                        for (int x = 3; x < n - 3; x++)
                        {
                            if (Math.Abs(x - gapA) <= gapR || Math.Abs(x - gapB) <= gapR) continue;
                            d.Set(x, y, Terrain.Mountain);
                        }
                    }
                }
            }
            else
            {
                // 三方图：每个方向放一块对称岩丘，避免三角中心完全空旷；岩丘之间留足绕行空间。
                for (int s = 0; s < 3; s++)
                {
                    int bx = 0, by = 0, bc = 0;
                    for (int i = 0; i < d.Bases.Count; i++)
                    {
                        var b = d.Bases[i];
                        if (b.Side != s) continue;
                        bx += b.X;
                        by += b.Y;
                        bc++;
                    }
                    if (bc == 0) continue;
                    int mx = n / 2 + (int)((bx / (float)bc - n / 2) * 0.52f);
                    int my = n / 2 + (int)((by / (float)bc - n / 2) * 0.52f);
                    Disc(d, mx, my, Math.Max(2, n / 22), Terrain.Mountain);
                }
            }

            if (sides == 2)
            {
                PlaceNodeNear(d, n / 2, n * 36 / 100, ResType.Gold, 800f);
                PlaceNodeNear(d, n / 2, n * 64 / 100, ResType.Gold, 800f);
            }
            else
            {
                PlaceNodeNear(d, n / 2, n * 39 / 100, ResType.Gold, 900f);
                PlaceNodeNear(d, n * 39 / 100, n * 56 / 100, ResType.Gold, 900f);
                PlaceNodeNear(d, n * 61 / 100, n * 56 / 100, ResType.Gold, 900f);
            }
            return d;
        }

        private static void AddBaseRow(MapData d, int n, int side, int count, int centerX, int y)
        {
            const float spacing = 18f;
            for (int i = 0; i < count; i++)
            {
                int x = centerX + (int)Math.Round((i - (count - 1) * 0.5f) * spacing);
                x = Math.Max(4, Math.Min(n - 5, x));
                y = Math.Max(5, Math.Min(n - 6, y));
                d.AddBase(x, y, side);
            }
        }

        private static void AddBaseResources(MapData d, int sides, MapData.MapBase b)
        {
            // 局部坐标：t = 沿基地排的方向，o = 背离地图中心/基地的一侧。
            float tx, tz, ox, oz;
            if (sides == 2)
            {
                tx = 1f; tz = 0f;
                ox = 0f; oz = b.Side == 0 ? -1f : 1f;
            }
            else if (b.Side == 0)
            {
                tx = 1f; tz = 0f; ox = 0f; oz = -1f;
            }
            else if (b.Side == 1)
            {
                tx = 0.7071f; tz = 0.7071f; ox = -0.7071f; oz = 0.7071f;
            }
            else
            {
                tx = -0.7071f; tz = 0.7071f; ox = 0.7071f; oz = 0.7071f;
            }

            AddBaseNode(d, b, tx, tz, ox, oz, 4f, 4f, ResType.Gold, 600f);
            AddBaseNode(d, b, tx, tz, ox, oz, -5f, 3f, ResType.Gold, 450f);
            AddBaseNode(d, b, tx, tz, ox, oz, -6f, 1f, ResType.Wood, 350f);
            AddBaseNode(d, b, tx, tz, ox, oz, 5f, 6f, ResType.Stone, 220f);
        }

        private static void AddBaseNode(MapData d, MapData.MapBase b, float tx, float tz, float ox, float oz,
            float tAmount, float oAmount, ResType kind, float amount)
        {
            int x = b.X + (int)Math.Round(tx * tAmount + ox * oAmount);
            int y = b.Y + (int)Math.Round(tz * tAmount + oz * oAmount);
            PlaceNodeNear(d, x, y, kind, amount);
        }

        private static void PlaceNodeNear(MapData d, int x, int y, ResType kind, float amount)
        {
            int n = d.Size;
            for (int r = 0; r <= 5; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (r > 0 && Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int px = x + dx, py = y + dy;
                        if (px < 2 || py < 2 || px >= n - 2 || py >= n - 2) continue;
                        if (NearBase(d, px, py)) continue;
                        if (NodeAt(d, px, py)) continue;
                        d.AddNode(px, py, kind, amount);
                        return;
                    }
                }
            }
        }

        private static bool NearBase(MapData d, int x, int y)
        {
            for (int i = 0; i < d.Bases.Count; i++)
            {
                var b = d.Bases[i];
                if (Math.Abs(b.X - x) <= 2 && Math.Abs(b.Y - y) <= 2) return true;
            }
            return false;
        }

        private static bool NodeAt(MapData d, int x, int y)
        {
            for (int i = 0; i < d.Nodes.Count; i++)
                if (d.Nodes[i].X == x && d.Nodes[i].Y == y) return true;
            return false;
        }

        private static void Clear(MapData d, int cx, int cy, int half)
        {
            for (int y = cy - half; y <= cy + half; y++)
                for (int x = cx - half; x <= cx + half; x++)
                {
                    if (x < 0 || y < 0 || x >= d.Size || y >= d.Size) continue;
                    d.Set(x, y, Terrain.Grass);
                }
        }
    }
}
