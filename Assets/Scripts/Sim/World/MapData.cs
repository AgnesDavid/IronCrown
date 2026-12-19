using System;
using System.Collections.Generic;
using System.Text;

namespace IronCrown.Sim
{
    /// <summary>
    /// 一张地图的数据描述：地形 + 资源点 + 每个玩家的主城位置。
    ///
    /// 单独抽出来的原因：原来的 `World.CreateDefault` 把"地图长什么样"和"怎么生成世界"焊死在一起，
    /// 地图编辑器就没有东西可编辑。现在地图是数据，游戏是"从数据构造世界"，
    /// 编辑器只需要改数据、存成字符串、再调 `World.CreateCustom` 就能试玩。
    ///
    /// 2026-12-03：基地从"两个坐标"改成**列表**。原来只有 BaseAX/BaseBX 一对，
    /// 一张图天生只能描述 1v1；2v2/3v3 的队友基地是程序沿中线自动补的，玩家摆不了。
    /// 现在每个玩家的主城都是列表里的一条（带阵营），编辑器想摆几个就摆几个。
    ///
    /// 序列化用手写文本而不是 JsonUtility / System.Text.Json：
    /// Sim 是纯 C# 工程（引擎外要能跑测试），不引用 Unity，也不能假设有第三方 JSON 库。
    /// </summary>
    public sealed class MapData
    {
        public int Size;

        /// <summary>每格的地表类型，长度 = Size * Size，索引 = y * Size + x。
        /// 字段名不叫 Terrain，否则会遮蔽同名的地形枚举类型。</summary>
        public byte[] Cells;

        public readonly List<MapNode> Nodes = new List<MapNode>();

        /// <summary>所有主城。每个玩家一条，顺序 = 槽位顺序（蓝方在前、红方在后）。</summary>
        public readonly List<MapBase> Bases = new List<MapBase>();

        /// <summary>场景预置对象；默认开局自动刷的农民/临时造的兵不算地图内容。</summary>
        public readonly List<MapPlacedUnit> PlacedUnits = new List<MapPlacedUnit>();
        public readonly List<MapPlacedBuilding> PlacedBuildings = new List<MapPlacedBuilding>();
        /// <summary>编辑器已经把开局农民固化成场景单位时，读图不再自动补农民。</summary>
        public bool SuppressStartingPeasants;

        public struct MapNode
        {
            public int X, Y;
            public ResType Kind;
            public float Amount;
        }

        /// <summary>一个主城：位置 + 阵营（0 = 蓝方/我方，1 = 红方/AI）。</summary>
        public struct MapBase
        {
            public int X, Y;
            public int Side;
        }

        /// <summary>Side = 蓝/红/紫；Slot = 该方第几个玩家（0 起）。</summary>
        public struct MapPlacedUnit
        {
            public int X, Y, Side, Slot;
            public UnitType Type;
        }

        public struct MapPlacedBuilding
        {
            public int X, Y, Side, Slot;
            public BuildingType Type;
        }

        public MapData(int size)
        {
            Size = size;
            Cells = new byte[size * size];
            for (int i = 0; i < Cells.Length; i++) Cells[i] = (byte)Terrain.Grass;
        }

        public Terrain Get(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return Terrain.Grass;
            return (Terrain)Cells[y * Size + x];
        }

        public void Set(int x, int y, Terrain t)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            // 森林地形**已停用**（玩家 2026-12-14："森林做的不像森林，反正已经有树了，把这个地形删掉"）。
            // 枚举值保留（录像/存档里有 3 这个字节），但任何写入都落成草地 —— 生成器、地图编辑器、
            // 预设地图全走这里，所以一处就够，不需要去改十几处 `Terrain.Forest` 调用。
            if (t == Terrain.Forest) t = Terrain.Grass;
            Cells[y * Size + x] = (byte)t;
        }

        public void AddNode(int x, int y, ResType kind, float amount)
        {
            Nodes.Add(new MapNode { X = x, Y = y, Kind = kind, Amount = amount });
        }

        public void AddBase(int x, int y, int side)
        {
            Bases.Add(new MapBase { X = x, Y = y, Side = side });
        }

        public void AddPlacedUnit(int x, int y, int side, int slot, UnitType type)
        {
            PlacedUnits.Add(new MapPlacedUnit { X = x, Y = y, Side = side, Slot = slot, Type = type });
        }

        public void AddPlacedBuilding(int x, int y, int side, int slot, BuildingType type)
        {
            PlacedBuildings.Add(new MapPlacedBuilding { X = x, Y = y, Side = side, Slot = slot, Type = type });
        }

        /// <summary>某一侧有几个主城。</summary>
        public int CountBases(int side)
        {
            int c = 0;
            for (int i = 0; i < Bases.Count; i++) if (Bases[i].Side == side) c++;
            return c;
        }

        /// <summary>某一侧的"第 index 个"主城。越界时退回该侧最后一个；该侧一个都没有时 X = -1。</summary>
        public MapBase BaseAt(int side, int index)
        {
            int k = 0;
            MapBase last = new MapBase { X = -1, Y = -1, Side = side };
            for (int i = 0; i < Bases.Count; i++)
            {
                if (Bases[i].Side != side) continue;
                if (k == index) return Bases[i];
                last = Bases[i];
                k++;
            }
            return last;
        }

        // ---------------- 序列化 ----------------

        /// <summary>当前格式版本。读到 IRONCROWNMAP1 也认（老存档不能作废）。</summary>
        private const string Magic = "IRONCROWNMAP2";
        private const string LegacyMagic = "IRONCROWNMAP1";
        private const string MagicPrefix = "IRONCROWNMAP";

        /// <summary>
        /// 文本格式（纯 ASCII，便于排查）：
        ///   IRONCROWNMAP2
        ///   size 96
        ///   base 10 10 0           主城（x y 阵营）；几个玩家就几行
        ///   base 85 85 1
        ///   rle 4608,0 144,1 ...   地形游程（数量,类型）
        ///   node 17 12 0 3000      资源点（x y 类型 数量）
        /// 地形用游程编码：一整张草地只要一个 token。
        /// 老格式（v1）是 `bases x1 y1 x2 y2` 一行两个基地，Parse 仍然接受。
        /// </summary>
        public string Serialize()
        {
            var sb = new StringBuilder(4096);
            sb.Append(Magic).Append('\n');
            sb.Append("size ").Append(Size).Append('\n');

            for (int i = 0; i < Bases.Count; i++)
            {
                var b = Bases[i];
                sb.Append("base ").Append(b.X).Append(' ').Append(b.Y).Append(' ')
                  .Append(b.Side).Append('\n');
            }
            if (SuppressStartingPeasants) sb.Append("noauto 1\n");

            sb.Append("rle");
            int run = 1;
            for (int i = 1; i <= Cells.Length; i++)
            {
                if (i < Cells.Length && Cells[i] == Cells[i - 1]) { run++; continue; }
                sb.Append(' ').Append(run).Append(',').Append(Cells[i - 1]);
                run = 1;
            }
            sb.Append('\n');

            for (int i = 0; i < Nodes.Count; i++)
            {
                var n = Nodes[i];
                sb.Append("node ").Append(n.X).Append(' ').Append(n.Y).Append(' ')
                  .Append((int)n.Kind).Append(' ')
                  // 储量要带小数：内置图会按尺寸缩放（337.5 这种），写整型会把小数截掉，
                  // 于是"存盘→读盘"的资源储量和原来差一截（录像回放就是靠这个抓出来的）。
                  .Append(n.Amount.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
                  .Append('\n');
            }

            for (int i = 0; i < PlacedBuildings.Count; i++)
            {
                var b = PlacedBuildings[i];
                sb.Append("building ").Append(b.X).Append(' ').Append(b.Y).Append(' ')
                  .Append(b.Side).Append(' ').Append(b.Slot).Append(' ')
                  .Append((int)b.Type).Append('\n');
            }
            for (int i = 0; i < PlacedUnits.Count; i++)
            {
                var u = PlacedUnits[i];
                sb.Append("unit ").Append(u.X).Append(' ').Append(u.Y).Append(' ')
                  .Append(u.Side).Append(' ').Append(u.Slot).Append(' ')
                  .Append((int)u.Type).Append('\n');
            }
            return sb.ToString();
        }

        public static MapData Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;

            string[] lines = text.Replace("\r", "").Split('\n');
            if (lines.Length < 2) return null;

            string head = lines[0].Trim();
            if (!head.StartsWith(MagicPrefix, StringComparison.Ordinal)) return null;

            bool legacy = head == LegacyMagic;
            MapData data = null;
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;

                string[] parts = line.Split(' ');
                switch (parts[0])
                {
                    case "size":
                        if (parts.Length < 2) return null;
                        data = new MapData(int.Parse(parts[1]));
                        break;

                    // 新格式：一个主城一行
                    case "base":
                        if (data == null || parts.Length < 4) return null;
                        data.AddBase(int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]));
                        break;

                    // 老格式：一行两个主城，左蓝右红
                    case "bases":
                        if (data == null || parts.Length < 5) return null;
                        data.AddBase(int.Parse(parts[1]), int.Parse(parts[2]), 0);
                        data.AddBase(int.Parse(parts[3]), int.Parse(parts[4]), 1);
                        break;

                    case "rle":
                        if (data == null) return null;
                        int cursor = 0;
                        for (int k = 1; k < parts.Length; k++)
                        {
                            string[] rp = parts[k].Split(',');
                            if (rp.Length < 2) continue;
                            int count = int.Parse(rp[0]);
                            byte type = byte.Parse(rp[1]);
                            for (int c = 0; c < count && cursor < data.Cells.Length; c++)
                                data.Cells[cursor++] = type;
                        }
                        break;
                    case "node":
                        if (data == null || parts.Length < 5) return null;
                        data.AddNode(
                            int.Parse(parts[1]), int.Parse(parts[2]),
                            (ResType)int.Parse(parts[3]),
                            float.Parse(parts[4], System.Globalization.CultureInfo.InvariantCulture));
                        break;
                    case "building":
                        if (data == null || parts.Length < 6) return null;
                        data.AddPlacedBuilding(
                            int.Parse(parts[1]), int.Parse(parts[2]),
                            int.Parse(parts[3]), int.Parse(parts[4]),
                            (BuildingType)int.Parse(parts[5]));
                        break;
                    case "unit":
                        if (data == null || parts.Length < 6) return null;
                        data.AddPlacedUnit(
                            int.Parse(parts[1]), int.Parse(parts[2]),
                            int.Parse(parts[3]), int.Parse(parts[4]),
                            (UnitType)int.Parse(parts[5]));
                        break;
                    case "noauto":
                        if (data == null || parts.Length < 2) return null;
                        data.SuppressStartingPeasants = int.Parse(parts[1]) != 0;
                        break;
                }
            }

            // 老存档里可能一个 base 都没有（早期试玩版），按地图四分之一处补两个，
            // 否则读进来是一个没有主城的世界 —— 开局就结束，看起来像"读盘坏了"。
            if (data != null && data.Bases.Count == 0)
            {
                int q = data.Size / 4;
                data.AddBase(q, q, 0);
                data.AddBase(data.Size - 1 - q, data.Size - 1 - q, 1);
            }

            if (data != null && legacy && data.CountBases(0) == 0 && data.CountBases(1) == 0) return null;
            return data;
        }

        /// <summary>把当前世界导出成数据（编辑器"从现有地图开始改"的入口）。</summary>
        public static MapData FromWorld(World w)
        {
            var map = w.Map;
            var data = new MapData(map.Size);
            for (int y = 0; y < map.Size; y++)
                for (int x = 0; x < map.Size; x++)
                    data.Cells[y * map.Size + x] = (byte)map.GetTerrain(x, y);

            // 每个参战槽位的主城都导出去：蓝方在前、红方在后，和 CreateCustom 的槽位顺序一致。
            // 只导两座的话，2v2 里队友的主城一存盘就丢了（读回来变成程序自动摆的位置）。
            for (int i = 0; i < w.PlayerCount; i++)
            {
                var c = w.NearestCastle((Team)i, 0f, 0f);
                if (c == null) continue;
                data.AddBase(c.CellX, c.CellZ, w.Alliance[i]);
            }

            for (int i = 0; i < w.Nodes.Count; i++)
            {
                var n = w.Nodes[i];
                // 采空/被删掉的资源点不要导出，否则"存盘→读盘"会把它们复活
                if (!n.Alive) continue;
                int cx, cy;
                map.WorldToCell(n.X, n.Z, out cx, out cy);
                data.AddNode(cx, cy, n.Kind, n.Amount);
            }

            // 只导场景预置对象，不导开局自动刷的农民或临时造的兵。
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || b.Type == BuildingType.Castle) continue;
                if (!w.ScenarioBuildingIds.Contains(b.Id)) continue;
                if (!TrySideSlot(w, b.Team, out int side, out int slot)) continue;
                data.AddPlacedBuilding(b.CellX, b.CellZ, side, slot, b.Type);
            }
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || !w.ScenarioUnitIds.Contains(u.Id)) continue;
                if (!TrySideSlot(w, u.Team, out int side, out int slot)) continue;
                int ux, uy;
                map.WorldToCell(u.X, u.Z, out ux, out uy);
                data.AddPlacedUnit(ux, uy, side, slot, u.Type);
            }
            data.SuppressStartingPeasants = w.SuppressStartingPeasants;

            // 最后兜底：一座主城都没有的世界（编辑器里把城删光了）也别说"没有基点"
            if (data.Bases.Count == 0)
            {
                int q = data.Size / 4;
                data.AddBase(q, q, 0);
                data.AddBase(data.Size - 1 - q, data.Size - 1 - q, 1);
            }
            return data;
        }

        /// <summary>
        /// 按比例缩放到新边长：地形最近邻采样、主城和资源点按比例搬过去，阵营保留。
        /// 地图编辑器换尺寸以前直接新建空白两城图，会丢玩家/队友基地；现在用它保住整张图。
        /// </summary>
        public MapData Scaled(int newSize)
        {
            int old = Size;
            if (newSize == old) return this;
            newSize = Math.Max(16, newSize);
            var d = new MapData(newSize);
            d.SuppressStartingPeasants = SuppressStartingPeasants;
            for (int y = 0; y < newSize; y++)
            {
                int sy = (int)((long)y * old / newSize);
                if (sy >= old) sy = old - 1;
                for (int x = 0; x < newSize; x++)
                {
                    int sx = (int)((long)x * old / newSize);
                    if (sx >= old) sx = old - 1;
                    d.Cells[y * newSize + x] = Cells[sy * old + sx];
                }
            }

            for (int i = 0; i < Bases.Count; i++)
            {
                var b = Bases[i];
                int bx = ClampScaled(b.X, old, newSize);
                int by = ClampScaled(b.Y, old, newSize);
                d.AddBase(bx, by, b.Side);
            }

            for (int i = 0; i < Nodes.Count; i++)
            {
                var n = Nodes[i];
                int nx = ClampScaled(n.X, old, newSize);
                int ny = ClampScaled(n.Y, old, newSize);
                d.AddNode(nx, ny, n.Kind, n.Amount);
            }
            for (int i = 0; i < PlacedBuildings.Count; i++)
            {
                var b = PlacedBuildings[i];
                d.AddPlacedBuilding(ClampScaled(b.X, old, newSize), ClampScaled(b.Y, old, newSize),
                    b.Side, b.Slot, b.Type);
            }
            for (int i = 0; i < PlacedUnits.Count; i++)
            {
                var u = PlacedUnits[i];
                d.AddPlacedUnit(ClampScaled(u.X, old, newSize), ClampScaled(u.Y, old, newSize),
                    u.Side, u.Slot, u.Type);
            }
            return d;
        }

        private static int ClampScaled(int value, int oldSize, int newSize)
        {
            int v = (int)Math.Round((value + 0.5) * newSize / oldSize - 0.5);
            if (v < 2) v = 2;
            if (v > newSize - 3) v = newSize - 3;
            return v;
        }

        private static bool TrySideSlot(World w, Team team, out int side, out int slot)
        {
            side = 0;
            slot = -1;
            if (w == null || (int)team < 0 || (int)team >= Teams.MaxSlots) return false;
            side = w.Alliance[(int)team];
            for (int i = 0; i < w.PlayerCount; i++)
            {
                if (w.Alliance[i] != side) continue;
                slot++;
                if ((int)team == i) return true;
            }
            return false;
        }
    }
}
