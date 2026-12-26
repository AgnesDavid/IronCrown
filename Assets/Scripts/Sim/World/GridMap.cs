using System;

namespace IronCrown.Sim
{
    /// <summary>地表类型。数值会写进存档/网络包，不要随意改。</summary>
    public enum Terrain : byte
    {
        Grass = 0,
        Mountain = 1,
        Water = 2,
        Forest = 3,
        Marsh = 4,
        Road = 5,
    }

    /// <summary>
    /// 逻辑世界的唯一真相：一张 Size×Size 的方格地图，一格 1 米。
    /// 纯 C#，不引用 UnityEngine —— 所以可以在编辑器之外编译和测试。
    /// 坐标约定：格子 (x, y) 的中心在世界坐标 (x + 0.5 - Size/2, y + 0.5 - Size/2)。
    /// </summary>
    public sealed class GridMap
    {
        public const float Impassable = 999f;

        public readonly int Size;
        public readonly float CellSize;
        public readonly int CellCount;

        private readonly Terrain[] _terrain;
        private readonly bool[] _blocked;
        private readonly float[] _cost;
        /// <summary>
        /// 墙边惩罚（只给寻路用，不改 PutCost/IsPassable 的语义）：贴着建筑/山/水走的格子
        /// 每多一个不可通行邻居就加 0.25 的代价，让 A* 和流场尽量离开墙角 1 格走。
        /// 玩家 2026-12-14："军队经常被卡在拐角处，或者凹陷的地方" —— 全体贴墙角是主因。
        /// 按地图版本缓存，建筑落地时才重算一次；不在每 tick 的移动里做。
        /// </summary>
        private float[] _wallPenalty;
        private int _wallPenaltyVersion = -1;
        private float[] _pathCost;
        private int _pathCostVersion = -1;

        // 通行性每变一次就 +1。寻路缓存 / 连通域都靠它判断"要不要重算"，
        // 而不是靠调用方记得手动 Invalidate —— 少一个能忘掉的约定。
        private int _version;
        // 只对“可能让已有路径失效”的变化递增：新堵路、地形变化。
        // 拆楼/开路只增加可通行格，旧路径不会因此穿墙，所以军队路径校验可跳过重扫。
        private int _pathBlockVersion;

        public GridMap(int size, float cellSize = 1f)
        {
            if (size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
            Size = size;
            CellSize = cellSize;
            CellCount = size * size;
            _terrain = new Terrain[CellCount];
            _blocked = new bool[CellCount];
            _cost = new float[CellCount];
            for (int i = 0; i < CellCount; i++) _cost[i] = BaseCost(Terrain.Grass);
        }

        public int Index(int x, int y) { return y * Size + x; }

        /// <summary>通行性版本号。建筑落地 / 拆毁时会变，缓存据此失效。</summary>
        public int Version { get { return _version; } }

        /// <summary>只增不减的“路径阻碍版本”：新堵路/地形变化递增，开路不递增。</summary>
        public int PathBlockVersion { get { return _pathBlockVersion; } }

        public bool InBounds(int x, int y) { return x >= 0 && y >= 0 && x < Size && y < Size; }

        public Terrain GetTerrain(int x, int y) { return _terrain[Index(x, y)]; }

        public void SetTerrain(int x, int y, Terrain t)
        {
            // 森林已停用：编辑器和运行时写进来的 Forest 一律落成草地（见 MapData.Set 的注释）
            if (t == Terrain.Forest) t = Terrain.Grass;
            int i = Index(x, y);
            if (_terrain[i] == t) return;
            _terrain[i] = t;
            _cost[i] = BaseCost(t);
            _version++;
            _pathBlockVersion++;
        }

        public void SetBlocked(int x, int y, bool blocked)
        {
            int i = Index(x, y);
            if (_blocked[i] == blocked) return;
            _blocked[i] = blocked;
            _version++;
            if (blocked) _pathBlockVersion++;
        }

        public bool IsBlocked(int x, int y) { return _blocked[Index(x, y)]; }

        /// <summary>走这一格的时间成本（相对值，1 = 平地一格的耗时）。不可通行返回 Impassable。</summary>
        public float GetCost(int x, int y)
        {
            int i = Index(x, y);
            if (_blocked[i]) return Impassable;
            return _cost[i];
        }

        public bool IsPassable(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return false;
            return GetCost(x, y) < Impassable;
        }

        /// <summary>
        /// 寻路专用代价 = 地形代价 + 墙边惩罚。A*/流场用它，实际移动/建筑放置仍用 GetCost。
        /// 不改变 IsPassable 的判定（所以不会把 1 格宽的缺口封死），只是让路更愿意离墙一格。
        /// </summary>
        public float GetPathCost(int x, int y)
        {
            int i = Index(x, y);
            if (_blocked[i] || _cost[i] >= Impassable) return Impassable;
            EnsureWallPenalty();
            return _cost[i] + _wallPenalty[i];
        }

        /// <summary>
        /// 寻路专用代价的扁平数组（A*/流场内层直接按下标读，省掉每邻居的 Index/墙惩罚检查）。
        /// 只在当前地图版本第一次查询时构建；与 GetPathCost 的数值和不可通行判定逐格一致。
        /// A*/流场一次 Find 内地图不会被改写，调用方缓存这个引用即可。
        /// </summary>
        public float[] GetPathCosts()
        {
            EnsureWallPenalty();
            if (_pathCost == null)
            {
                _pathCost = new float[CellCount];
                _pathCostVersion = -1;
            }
            if (_pathCostVersion != _version)
            {
                for (int i = 0; i < CellCount; i++)
                {
                    _pathCost[i] = (_blocked[i] || _cost[i] >= Impassable)
                        ? Impassable
                        : _cost[i] + _wallPenalty[i];
                }
                _pathCostVersion = _version;
            }
            return _pathCost;
        }

        private void EnsureWallPenalty()
        {
            if (_wallPenalty != null && _wallPenaltyVersion == _version) return;
            if (_wallPenalty == null) _wallPenalty = new float[CellCount];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int i = Index(x, y);
                    if (_blocked[i] || _cost[i] >= Impassable) { _wallPenalty[i] = 0f; continue; }
                    int walls = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = x + dx, ny = y + dy;
                            if (!InBounds(nx, ny) || !IsPassable(nx, ny)) walls++;
                        }
                    }
                    _wallPenalty[i] = walls * 0.25f;
                }
            }
            _wallPenaltyVersion = _version;
        }

        public void WorldToCell(float wx, float wz, out int cx, out int cz)
        {
            float half = Size * CellSize * 0.5f;
            cx = (int)Math.Floor((wx + half) / CellSize);
            cz = (int)Math.Floor((wz + half) / CellSize);
        }

        public void CellToWorld(int x, int y, out float wx, out float wz)
        {
            float half = Size * CellSize * 0.5f;
            wx = x * CellSize + CellSize * 0.5f - half;
            wz = y * CellSize + CellSize * 0.5f - half;
        }

        /// <summary>把任意世界坐标夹到地图内部，避免单位被推出边界后取不到格子。</summary>
        public void ClampToMap(ref float wx, ref float wz)
        {
            float half = Size * CellSize * 0.5f - 0.01f;
            if (wx < -half) wx = -half;
            if (wx > half) wx = half;
            if (wz < -half) wz = -half;
            if (wz > half) wz = half;
        }

        /// <summary>
        /// 两点之间是否全程可通行。用体素遍历（Amanatides-Woo DDA）逐格走一遍，
        /// 不做等距采样 —— 采样会漏掉细长障碍，而这条判定是"拉直路径"的地基，
        /// 一旦漏判单位就会穿墙。
        /// 正好穿过格点时必须两个相邻格都通，否则等于从墙缝里挤过去。
        /// </summary>
        public bool LineClear(float x0, float z0, float x1, float z1)
        {
            float half = Size * CellSize * 0.5f;
            float ax = (x0 + half) / CellSize;
            float az = (z0 + half) / CellSize;
            float bx = (x1 + half) / CellSize;
            float bz = (z1 + half) / CellSize;

            int cx = (int)Math.Floor(ax);
            int cz = (int)Math.Floor(az);
            int ex = (int)Math.Floor(bx);
            int ez = (int)Math.Floor(bz);
            if (!CellOpen(cx, cz)) return false;

            float dx = bx - ax;
            float dz = bz - az;
            if (dx == 0f && dz == 0f) return true;

            int stepX = dx > 0f ? 1 : (dx < 0f ? -1 : 0);
            int stepZ = dz > 0f ? 1 : (dz < 0f ? -1 : 0);
            float tDeltaX = stepX == 0 ? float.PositiveInfinity : Math.Abs(1f / dx);
            float tDeltaZ = stepZ == 0 ? float.PositiveInfinity : Math.Abs(1f / dz);

            float tMaxX = stepX == 0 ? float.PositiveInfinity
                : (stepX > 0 ? (cx + 1 - ax) : (ax - cx)) * tDeltaX;
            float tMaxZ = stepZ == 0 ? float.PositiveInfinity
                : (stepZ > 0 ? (cz + 1 - az) : (az - cz)) * tDeltaZ;

            int cellBudget = Size * 3;
            while (cx != ex || cz != ez)
            {
                if (--cellBudget < 0) return false; // 不该发生，防止浮点误差导致死循环

                if (tMaxX < tMaxZ)
                {
                    cx += stepX;
                    tMaxX += tDeltaX;
                }
                else if (tMaxZ < tMaxX)
                {
                    cz += stepZ;
                    tMaxZ += tDeltaZ;
                }
                else
                {
                    if (!CellOpen(cx + stepX, cz) || !CellOpen(cx, cz + stepZ)) return false;
                    cx += stepX;
                    cz += stepZ;
                    tMaxX += tDeltaX;
                    tMaxZ += tDeltaZ;
                }

                if (!CellOpen(cx, cz)) return false;
            }
            return true;
        }

        /// <summary>
        /// 这条直线有没有经过水格。阵位修正只对"隔河"生效：
        /// 中央岩丘/城墙造成的直线遮挡不该把后排全部吸到同一点（bigmove 会掉到达率）。
        /// </summary>
        public bool LineCrossesWater(float x0, float z0, float x1, float z1)
        {
            float half = Size * CellSize * 0.5f;
            float ax = (x0 + half) / CellSize;
            float az = (z0 + half) / CellSize;
            float bx = (x1 + half) / CellSize;
            float bz = (z1 + half) / CellSize;

            int cx = (int)Math.Floor(ax);
            int cz = (int)Math.Floor(az);
            int ex = (int)Math.Floor(bx);
            int ez = (int)Math.Floor(bz);
            if (InBounds(cx, cz) && GetTerrain(cx, cz) == Terrain.Water) return true;

            float dx = bx - ax;
            float dz = bz - az;
            if (dx == 0f && dz == 0f) return false;

            int stepX = dx > 0f ? 1 : (dx < 0f ? -1 : 0);
            int stepZ = dz > 0f ? 1 : (dz < 0f ? -1 : 0);
            float tDeltaX = stepX == 0 ? float.PositiveInfinity : Math.Abs(1f / dx);
            float tDeltaZ = stepZ == 0 ? float.PositiveInfinity : Math.Abs(1f / dz);
            float tMaxX = stepX == 0 ? float.PositiveInfinity
                : (stepX > 0 ? (cx + 1 - ax) : (ax - cx)) * tDeltaX;
            float tMaxZ = stepZ == 0 ? float.PositiveInfinity
                : (stepZ > 0 ? (cz + 1 - az) : (az - cz)) * tDeltaZ;

            int cellBudget = Size * 3;
            while (cx != ex || cz != ez)
            {
                if (--cellBudget < 0) return false;

                if (tMaxX < tMaxZ)
                {
                    cx += stepX;
                    tMaxX += tDeltaX;
                }
                else if (tMaxZ < tMaxX)
                {
                    cz += stepZ;
                    tMaxZ += tDeltaZ;
                }
                else
                {
                    if (InBounds(cx + stepX, cz) && GetTerrain(cx + stepX, cz) == Terrain.Water) return true;
                    if (InBounds(cx, cz + stepZ) && GetTerrain(cx, cz + stepZ) == Terrain.Water) return true;
                    cx += stepX;
                    cz += stepZ;
                    tMaxX += tDeltaX;
                    tMaxZ += tDeltaZ;
                }

                if (InBounds(cx, cz) && GetTerrain(cx, cz) == Terrain.Water) return true;
            }
            return false;
        }

        private bool CellOpen(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Size && y < Size && IsPassable(x, y);
        }

        /// <summary>找离给定世界坐标最近的可通行格（螺旋扫描）。</summary>
        public bool NearestPassable(float wx, float wz, out int gx, out int gy)
        {
            WorldToCell(wx, wz, out gx, out gy);
            if (InBounds(gx, gy) && IsPassable(gx, gy)) return true;
            for (int r = 1; r <= 20; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        int x = gx + dx;
                        int y = gy + dy;
                        if (!InBounds(x, y)) continue;
                        if (!IsPassable(x, y)) continue;
                        gx = x; gy = y;
                        return true;
                    }
                }
            }
            return false;
        }

        public static float BaseCost(Terrain t)
        {
            switch (t)
            {
                case Terrain.Grass: return 1.0f;
                case Terrain.Road: return 0.8f;
                case Terrain.Forest: return 1.45f;
                case Terrain.Marsh: return 1.85f;
                case Terrain.Water: return Impassable;
                case Terrain.Mountain: return Impassable;
                default: return Impassable;
            }
        }

        /// <summary>铺一张测试用地图：中间一道山墙，墙中间留一个 4 格宽的缺口。</summary>
        public static GridMap CreateTestMap(int size = 96, int wallX = 48, int gapY = 40, int gapWidth = 4, bool closeGap = false)
        {
            var map = new GridMap(size);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    map.SetTerrain(x, y, Terrain.Grass);
                }
            }
            // 一条贯穿南北的山脉，只在 gapY..gapY+gapWidth 处开口。
            for (int y = 0; y < size; y++)
            {
                bool inGap = !closeGap && y >= gapY && y < gapY + gapWidth;
                if (inGap) continue;
                for (int x = wallX; x < wallX + 3; x++)
                {
                    if (x < size) map.SetTerrain(x, y, Terrain.Mountain);
                }
            }
            // 几片森林，用来验证不同地形成本确实会影响路线。
            for (int y = 10; y < 22; y++)
            {
                for (int x = 20; x < 34; x++)
                {
                    map.SetTerrain(x, y, Terrain.Forest);
                }
            }
            return map;
        }
    }
}
