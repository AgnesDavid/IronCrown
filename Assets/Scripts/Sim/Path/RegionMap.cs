using System;

namespace IronCrown.Sim
{
    /// <summary>
    /// 连通域。这一层**不做寻路**，只回答一个问题：这两个格子通不通。
    ///
    /// 这就是 0 A.D. 里那个 hierarchical pathfinder 的职责 —— 它不算路径，
    /// 只负责两点之间的连通性，于是寻路器不必为了"走不到"白搜一遍全图。
    /// 对我们最直接的好处有两个：
    ///   1) 目标在孤岛上时 O(1) 就否掉，不再反复重试（当前是每个单位每 0.25 秒一次）；
    ///   2) AI 派兵前能先问一句"过不过得去"，省掉一堆必然失败的指令。
    ///
    /// 只有地图通行性变化（建筑落地 / 拆毁）才重建，96×96 一次约 0.1 ms。
    /// </summary>
    public sealed class RegionMap
    {
        /// <summary>不可通行格子的区域编号。</summary>
        public const int None = 0;

        private readonly GridMap _map;
        private readonly int[] _region;
        private readonly int[] _queue;
        private int _builtVersion = -1;

        /// <summary>当前连通域个数（不含不可通行）。</summary>
        public int RegionCount { get; private set; }

        /// <summary>重建次数，用来确认"是不是真的没在每帧重建"。</summary>
        public int Rebuilds { get; private set; }

        public RegionMap(GridMap map)
        {
            _map = map;
            _region = new int[map.CellCount];
            _queue = new int[map.CellCount];
        }

        /// <summary>地图变过就重建，没变直接返回。</summary>
        public void EnsureFresh()
        {
            if (_builtVersion == _map.Version) return;
            Rebuild();
        }

        public int RegionAt(int x, int y)
        {
            if (!_map.InBounds(x, y)) return None;
            return _region[_map.Index(x, y)];
        }

        public bool SameRegion(int ax, int ay, int bx, int by)
        {
            int a = RegionAt(ax, ay);
            if (a == None) return false;
            return a == RegionAt(bx, by);
        }

        public bool SameRegionWorld(float ax, float az, float bx, float bz)
        {
            EnsureFresh();
            int x0, y0, x1, y1;
            _map.WorldToCell(ax, az, out x0, out y0);
            _map.WorldToCell(bx, bz, out x1, out y1);
            return SameRegion(x0, y0, x1, y1);
        }

        private void Rebuild()
        {
            Array.Clear(_region, 0, _region.Length);
            RegionCount = 0;

            int size = _map.Size;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (_region[y * size + x] != None) continue;
                    if (!_map.IsPassable(x, y)) continue;
                    RegionCount++;
                    Flood(x, y, RegionCount);
                }
            }

            _builtVersion = _map.Version;
            Rebuilds++;
        }

        /// <summary>
        /// 八邻域洪泛，斜向同样要求两个正交邻格通行 —— 必须和 A* 的规则一致，
        /// 否则会出现"连通域说通、A* 走不过去"的矛盾。
        /// </summary>
        private void Flood(int sx, int sy, int id)
        {
            int size = _map.Size;
            int head = 0;
            int tail = 0;

            _queue[tail++] = sy * size + sx;
            _region[sy * size + sx] = id;

            while (head < tail)
            {
                int cell = _queue[head++];
                int cx = cell % size;
                int cy = cell / size;

                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = cx + dx;
                        int ny = cy + dy;
                        if (nx < 0 || ny < 0 || nx >= size || ny >= size) continue;
                        int ni = ny * size + nx;
                        if (_region[ni] != None) continue;
                        if (!_map.IsPassable(nx, ny)) continue;
                        if (dx != 0 && dy != 0)
                        {
                            if (!_map.IsPassable(cx + dx, cy)) continue;
                            if (!_map.IsPassable(cx, cy + dy)) continue;
                        }
                        _region[ni] = id;
                        _queue[tail++] = ni;
                    }
                }
            }
        }
    }
}
