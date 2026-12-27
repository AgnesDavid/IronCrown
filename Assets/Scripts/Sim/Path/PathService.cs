using System;

namespace IronCrown.Sim
{
    /// <summary>
    /// 寻路的唯一入口。把三层职责串起来，调用方只看到"给我一条从 A 到 B 的航点":
    ///
    ///   1. RegionMap    —— 连通域预判：走不到就别算（0 A.D. 的 hierarchical pathfinder 干这个）；
    ///   2. GridPathFinder —— 长程 A*，八方向、禁切角，产出格子序列；
    ///   3. 本类          —— LOS 拉直（string pulling）：把格子台阶压成拐点，
    ///                       用的是体素遍历的 LineClear，不会漏判细障碍。
    ///
    /// 外加一个按 (起点格, 终点格) 索引的航点缓存：农民来回跑同一条路，
    /// 第二趟起直接命中，不再搜索。地图通行性一变（Map.Version 变）缓存自动作废。
    /// </summary>
    public sealed class PathService
    {
        /// <summary>单条路径最多几个拐点。拉直之后远超这个数的路径基本不存在，超了就截断。</summary>
        public const int MaxWaypoints = 128;

        private const int CacheSlots = 128;
        private const int SmoothLookahead = 96;
        // P4：A* 原始格序列缓存。和上面 128 槽“已拉直航点”缓存分开：
        // 命中后仍用当前起点重新拉直，且按缓存记录的展开数扣节点预算，路径/行为与重新跑 A* 一致。
        private const int RawCacheSlots = 512;
        private const int RawCacheCells = 256;

        private readonly GridMap _map;
        private readonly GridPathFinder _finder;
        private readonly RegionMap _regions;

        private readonly int[] _raw;

        private readonly long[] _cacheKey = new long[CacheSlots];
        private readonly int[] _cacheLen = new int[CacheSlots];
        private readonly int[] _cacheVersion = new int[CacheSlots];
        private readonly float[] _cacheX = new float[CacheSlots * MaxWaypoints];
        private readonly float[] _cacheZ = new float[CacheSlots * MaxWaypoints];
        private int _nextSlot;

        private readonly long[] _rawKey = new long[RawCacheSlots];
        private readonly int[] _rawVersion = new int[RawCacheSlots];
        private readonly int[] _rawLen = new int[RawCacheSlots];
        private readonly int[] _rawExpanded = new int[RawCacheSlots];
        private readonly int[] _rawCells = new int[RawCacheSlots * RawCacheCells];
        private int _rawNextSlot;

        // 统计（测试与 HUD 用，参与逻辑的地方一次都没有）
        public int Searches;
        public int SearchOkCount;
        public int RegionRejects;
        public int CacheHits;
        public int RawCells;
        public int Waypoints;

        // P0 观测（只给探针/日志看）：所有 FindPath 调用累计耗时和调用次数。
        // 时间只影响统计，不参与任何模拟判断；逐 tick 的增量在 World 里取。
        public double TotalMs;
        public int Calls;
        public long ExpandedTotal;
        // P4 观测（只在探针里打开，避免给正式运行增加两个 Stopwatch）：
        // A* 搜索与 LOS 拉直各占寻路多少。
        public bool ProfileBreakdown;
        public double AStarMs, SmoothMs;

        /// <summary>
        /// 上一次 <see cref="FindPath"/> 展开了几格（命中缓存 = 0）。
        /// 寻路预算按它扣，而不是按真实耗时 —— 预算必须是确定的量，否则录像/帧同步会分叉。
        /// </summary>
        public int LastExpanded;
        /// <summary>这一条请求要扣的节点预算：正常 A*=本次展开；原始格缓存命中=首次搜索时记录的展开。</summary>
        public int LastChargedExpanded;
        public int RawCacheHits;
        public int RawCacheStores;
        public int RawCacheSkipsLong;
        /// <summary>测试/诊断开关；默认开着。关闭后与0.266行为完全一致，只用于 A/B。</summary>
        public bool RawCacheEnabled = true;

        public PathService(GridMap map)
        {
            _map = map;
            _finder = new GridPathFinder(map);
            _regions = new RegionMap(map);
            _raw = new int[map.CellCount]; // A* 最坏情况要走满全图，缓冲区必须给够
        }

        public RegionMap Regions { get { return _regions; } }

        /// <summary>地图改了之后什么都不用调 —— 版本号对不上就是未命中。</summary>
        public void Refresh()
        {
            _regions.EnsureFresh();
        }

        /// <summary>
        /// 清空航点缓存。单位卡住时调一次：说明这条缓存和实际位置对不上
        /// （缓存按格子建，同一个格子里的不同站位可能差一点），别让它反复命中同一条坏路。
        /// </summary>
        public void InvalidateCache()
        {
            for (int i = 0; i < CacheSlots; i++) _cacheKey[i] = 0;
        }

        public bool CanReach(float sx, float sz, float gx, float gz)
        {
            return _regions.SameRegionWorld(sx, sz, gx, gz);
        }

        /// <summary>
        /// 找一条路。返回拐点数量（写进 outX/outZ），0 = 起点终点同格（不用走），
        /// -1 = 不可达或搜不出来。
        /// </summary>
        public int FindPath(float sx, float sz, float gx, float gz, float[] outX, float[] outZ, int capacity)
        {
            Calls++;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                int result = FindPathCore(sx, sz, gx, gz, outX, outZ, capacity);
                ExpandedTotal += LastExpanded;
                return result;
            }
            finally
            {
                TotalMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0
                           / System.Diagnostics.Stopwatch.Frequency;
            }
        }

        private int FindPathCore(float sx, float sz, float gx, float gz, float[] outX, float[] outZ, int capacity)
        {
            LastExpanded = 0;
            LastChargedExpanded = 0;

            int startX, startY, goalX, goalY;
            _map.WorldToCell(sx, sz, out startX, out startY);
            _map.WorldToCell(gx, gz, out goalX, out goalY);

            // 同格且在可通行格上：后面 SnapToPassable 不会动，区域检查也不会改变 0 的结果。
            // 这占实际寻路调用的一大块（t60 测试同格/零长度 26,038 / 67,976），先把这条快路走掉。
            if (startX == goalX && startY == goalY && _map.IsPassable(startX, startY))
                return 0;

            _regions.EnsureFresh();

            if (!SnapToPassable(ref sx, ref sz, ref startX, ref startY)) return -1;
            if (!SnapToPassable(ref gx, ref gz, ref goalX, ref goalY)) return -1;
            if (startX == goalX && startY == goalY) return 0;

            if (!_regions.SameRegion(startX, startY, goalX, goalY))
            {
                RegionRejects++;
                return -1;
            }

            int startCell = _map.Index(startX, startY);
            int goalCell = _map.Index(goalX, goalY);
            long key = ((long)startCell << 32) | (uint)goalCell;

            int hit = FindInCache(key, outX, outZ, capacity);
            if (hit >= 0) return hit;

            int raw;
            if (RawCacheEnabled && TryRawCache(key, out raw, out int rawExpanded))
            {
                LastChargedExpanded = rawExpanded;
                LastExpanded = 0;
                RawCacheHits++;
            }
            else
            {
                long astarStarted = 0L;
                if (ProfileBreakdown) astarStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                raw = _finder.Find(startX, startY, goalX, goalY, _raw, _raw.Length);
                if (ProfileBreakdown)
                    AStarMs += (System.Diagnostics.Stopwatch.GetTimestamp() - astarStarted) * 1000.0
                               / System.Diagnostics.Stopwatch.Frequency;
                LastExpanded = _finder.LastExpanded;
                LastChargedExpanded = LastExpanded;
                Searches++;
                if (raw <= 0) return -1;

                RawCells += raw;
                SearchOkCount++;
                if (RawCacheEnabled) StoreRawCache(key, raw, LastExpanded);
            }
            if (raw <= 0) return -1;
            long smoothStarted = 0L;
            if (ProfileBreakdown) smoothStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            int count = Smooth(sx, sz, gx, gz, raw, outX, outZ, capacity);
            if (ProfileBreakdown)
                SmoothMs += (System.Diagnostics.Stopwatch.GetTimestamp() - smoothStarted) * 1000.0
                            / System.Diagnostics.Stopwatch.Frequency;
            if (count <= 0) return 0;

            Waypoints += count;
            StoreInCache(key, count, outX, outZ);
            return count;
        }

        /// <summary>
        /// 把格子序列压成拐点：从当前位置出发，尽量一次直走到最远的那个格子；
        /// 站得住就跳过去，站不住就退回上一格。剩下的台阶全部消失。
        /// </summary>
        private int Smooth(float sx, float sz, float gx, float gz,
                           int rawCount, float[] outX, float[] outZ, int capacity)
        {
            int limit = capacity < MaxWaypoints ? capacity : MaxWaypoints;
            int n = 0;
            int i = 0;
            float ax = sx;
            float az = sz;

            while (i < rawCount && n < limit)
            {
                int best = i;
                float bestX, bestY;
                CellCenter(_raw[i], out bestX, out bestY);

                // 找到"从当前锚点还能直线走到"的最远格子
                int scan = i + 1 + SmoothLookahead;
                for (int j = i + 1; j < rawCount && j < scan; j++)
                {
                    float jx, jy;
                    CellCenter(_raw[j], out jx, out jy);
                    if (!_map.LineClear(ax, az, jx, jy)) break;
                    best = j;
                    bestX = jx;
                    bestY = jy;
                }

                outX[n] = bestX;
                outZ[n] = bestY;
                n++;
                ax = bestX;
                az = bestY;
                i = best + 1;
            }

            // 最后一格换成真正的目标点（在格子中心之外时更准）。
            // 2026-12-26：旧实现只查“末航点→真目标”，但替换的是末航点，等于把
            // “上一航点→末航点”也一起换成了“上一航点→真目标”，没查这条线；
            // fuzz 有 41/2873 条路在最后一段切墙。这里改查上一航点；若上一航点
            // 直达不了真目标，则在还有容量时追加真目标，保留原末航点。
            if (n > 0)
            {
                float prevX = n >= 2 ? outX[n - 2] : sx;
                float prevZ = n >= 2 ? outZ[n - 2] : sz;
                if (_map.LineClear(prevX, prevZ, gx, gz))
                {
                    outX[n - 1] = gx;
                    outZ[n - 1] = gz;
                }
                else if (n < limit && _map.LineClear(ax, az, gx, gz))
                {
                    outX[n] = gx;
                    outZ[n] = gz;
                    n++;
                }
            }
            return n;
        }

        private void CellCenter(int cell, out float wx, out float wz)
        {
            int size = _map.Size;
            _map.CellToWorld(cell % size, cell / size, out wx, out wz);
        }

        /// <summary>目标点落在墙里时，挪到最近的可通行格，别让整条路直接失败。</summary>
        private bool SnapToPassable(ref float wx, ref float wz, ref int cx, ref int cy)
        {
            if (_map.InBounds(cx, cy) && _map.IsPassable(cx, cy)) return true;
            int nx, ny;
            if (!_map.NearestPassable(wx, wz, out nx, out ny)) return false;
            _map.CellToWorld(nx, ny, out wx, out wz);
            cx = nx;
            cy = ny;
            return true;
        }

        private int FindInCache(long key, float[] outX, float[] outZ, int capacity)
        {
            int baseIndex = 0;
            for (int i = 0; i < CacheSlots; i++)
            {
                if (_cacheKey[i] != key) continue;
                if (_cacheVersion[i] != _map.Version) return -1; // 地图变了，这条作废
                int len = _cacheLen[i];
                if (len > capacity) return -1;

                baseIndex = i * MaxWaypoints;
                for (int k = 0; k < len; k++)
                {
                    outX[k] = _cacheX[baseIndex + k];
                    outZ[k] = _cacheZ[baseIndex + k];
                }
                CacheHits++;
                return len;
            }
            return -1;
        }


        private void StoreInCache(long key, int len, float[] outX, float[] outZ)
        {
            if (len > MaxWaypoints) return;
            int slot = _nextSlot;
            _nextSlot = (_nextSlot + 1) % CacheSlots;

            _cacheKey[slot] = key;
            _cacheLen[slot] = len;
            _cacheVersion[slot] = _map.Version;

            int baseIndex = slot * MaxWaypoints;
            for (int k = 0; k < len; k++)
            {
                _cacheX[baseIndex + k] = outX[k];
                _cacheZ[baseIndex + k] = outZ[k];
            }
        }

        private bool TryRawCache(long key, out int len, out int expanded)
        {
            len = 0;
            expanded = 0;
            int version = _map.Version;
            for (int i = 0; i < RawCacheSlots; i++)
            {
                if (_rawLen[i] <= 0 || _rawKey[i] != key || _rawVersion[i] != version) continue;
                len = _rawLen[i];
                expanded = _rawExpanded[i];
                Array.Copy(_rawCells, i * RawCacheCells, _raw, 0, len);
                return true;
            }
            return false;
        }

        private void StoreRawCache(long key, int len, int expanded)
        {
            if (len <= 0) return;
            if (len > RawCacheCells)
            {
                RawCacheSkipsLong++;
                return;
            }
            int slot = _rawNextSlot;
            _rawNextSlot = (_rawNextSlot + 1) % RawCacheSlots;
            _rawKey[slot] = key;
            _rawVersion[slot] = _map.Version;
            _rawLen[slot] = len;
            _rawExpanded[slot] = expanded;
            Array.Copy(_raw, 0, _rawCells, slot * RawCacheCells, len);
            RawCacheStores++;
        }
    }
}
