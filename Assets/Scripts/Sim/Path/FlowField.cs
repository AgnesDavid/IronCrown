using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    /// <summary>
    /// 流场：对一个目标格做一次 Dijkstra，得到"每格下一步该往哪走"。
    ///
    /// 为什么需要（2026-12-12）：1 万单位集团移动时，即便有共享走廊，
    /// 每单位仍要各自烘车道 + 卡住后各自重算；流场让**一个目的地只算一次**，
    /// 单位只做数组查表（Game AI Pro 第 23 章 / Supreme Commander 2 的做法）。
    ///
    /// 实现要点：
    ///   · 八方向，斜向代价 1.414，且**禁止穿角**（两个正交邻居都得能走）；
    ///   · 用二叉堆做 Dijkstra（Sim 不能依赖 .NET 6 的 PriorityQueue）；
    ///   · `Next[cell]` 存"朝目标的下一个格子"，-1 表示不可达/未访问；
    ///   · 地图版本变了（放建筑/拆墙）就整份作废，由调用方缓存。
    /// </summary>
    public sealed class FlowField
    {
        public readonly int Size;
        public int DestCell;
        public int Version;

        private readonly GridMap _map;
        private readonly int[] _next;      // 下一格（-1 = 不可达）
        private readonly float[] _cost;
        private int[] _heap;      // 二叉堆（存格子下标）
        private float[] _heapKey;
        private int _heapCount;

        private static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] Dz = { 0, 0, 1, -1, 1, -1, 1, -1 };

        public FlowField(GridMap map, int destX, int destY, int version)
        {
            _map = map;
            Size = map.Size;

            int cells = Size * Size;
            _next = new int[cells];
            _cost = new float[cells];
            _heap = new int[cells * 2];
            _heapKey = new float[cells * 2];
            Rebuild(destX, destY, version);
        }

        /// <summary>
        /// 同一地图尺寸下复用已经分配的数组，只重置内容后重新 Dijkstra（2026-12-28）。
        /// 以前每次换目标/地图版本都 new 一套 256×256 的 next/cost/heap 数组（约 1.5 MB LOH/次），
        /// 289 次流场构建在 1200 秒回放里分配 516 MB、触发 48 次 Gen2；复用不改变任何寻路结果。
        /// </summary>
        public void Rebuild(int destX, int destY, int version)
        {
            DestCell = destY * Size + destX;
            Version = version;
            int cells = Size * Size;
            for (int i = 0; i < cells; i++) { _next[i] = -1; _cost[i] = float.MaxValue; }
            _heapCount = 0;
            Build(destX, destY);
        }

        private void Build(int dx, int dy)
        {
            if (!_map.InBounds(dx, dy) || !_map.IsPassable(dx, dy)) return;
            float[] pathCosts = _map.GetPathCosts();

            int start = dy * Size + dx;
            _cost[start] = 0f;
            Push(start, 0f);

            while (_heapCount > 0)
            {
                float c;
                int cell = Pop(out c);
                if (c > _cost[cell] + 1e-5f) continue;   // 过期堆项

                int cx = cell % Size;
                int cz = cell / Size;

                for (int k = 0; k < 8; k++)
                {
                    int nx = cx + Dx[k];
                    int nz = cz + Dz[k];
                    if (!_map.InBounds(nx, nz) || pathCosts[nz * Size + nx] >= GridMap.Impassable) continue;

                    // 禁止穿角：斜向要求两个正交邻居都可走（否则会"从墙角缝里滑过去"）
                    bool diag = Dx[k] != 0 && Dz[k] != 0;
                    if (diag && (pathCosts[cz * Size + nx] >= GridMap.Impassable
                                 || pathCosts[nz * Size + cx] >= GridMap.Impassable)) continue;

                    float step = diag ? 1.4142f : 1f;
                    // 和 A* 用同一个代价口径：地形 + 墙边惩罚（原来流场完全忽略地形成本）
                    float nc = c + step * pathCosts[nz * Size + nx];
                    int nCell = nz * Size + nx;
                    if (nc >= _cost[nCell] - 1e-5f) continue;

                    _cost[nCell] = nc;
                    _next[nCell] = cell;     // 从 nCell 往目标走，下一步是 cell
                    Push(nCell, nc);
                }
            }
        }

        /// <summary>这一格能不能顺着场走到目标。</summary>
        public bool Reachable(int x, int z)
        {
            if (x < 0 || z < 0 || x >= Size || z >= Size) return false;
            return _next[z * Size + x] >= 0 || (z * Size + x) == DestCell;
        }

        /// <summary>
        /// 把"从 (x,z) 到目标"的格子序列写进 outX/outZ，返回拐点数（最多 max）。
        /// 直接按格子中心写；调用方的拉直（LineClear）可以之后再压一次。
        /// </summary>
        public int Bake(int x, int z, float[] outX, float[] outZ, int max)
        {
            if (max <= 0) return 0;
            int cell = z * Size + x;
            if (cell < 0 || cell >= Size * Size) return 0;
            if (!Reachable(x, z)) return 0;

            int n = 0;
            int guard = Size * Size;
            int prevDx = 0, prevDz = 0;
            bool hasPrev = false;
            while (cell != DestCell && n < max && guard-- > 0)
            {
                int next = _next[cell];
                if (next < 0) break;
                int dx = next % Size - cell % Size;
                int dz = next / Size - cell / Size;
                // 只在拐角（方向改变前所在的格）和终点落航点。
                // 不能写转弯后的 next，否则上一段直线会斜切过墙角。
                if (hasPrev && (dx != prevDx || dz != prevDz))
                {
                    float wx, wz;
                    _map.CellToWorld(cell % Size, cell / Size, out wx, out wz);
                    outX[n] = wx;
                    outZ[n] = wz;
                    n++;
                }
                prevDx = dx;
                prevDz = dz;
                hasPrev = true;
                cell = next;
            }
            if (cell == DestCell && n < max)
            {
                float wx, wz;
                _map.CellToWorld(DestCell % Size, DestCell / Size, out wx, out wz);
                outX[n] = wx;
                outZ[n] = wz;
                n++;
            }
            return n;
        }

        // ---------------- 二叉堆（最小堆） ----------------

        private void Push(int cell, float key)
        {
            if (_heapCount >= _heap.Length)
            {
                // 一个格子可能因为更优路径被重复入堆，最多与 8 条入边同量级；
                // cells*2 的初始容量在复杂山体上会满。以前满堆直接 return 会静默丢掉
                // 更优项，导致部分格子不可达或流场路线错误；按需扩容，绝不丢。
                int cap = Math.Max(8, _heap.Length * 2);
                Array.Resize(ref _heap, cap);
                Array.Resize(ref _heapKey, cap);
            }
            int i = _heapCount++;
            _heap[i] = cell;
            _heapKey[i] = key;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (_heapKey[p] <= _heapKey[i]) break;
                Swap(i, p);
                i = p;
            }
        }

        private int Pop(out float key)
        {
            int top = _heap[0];
            key = _heapKey[0];
            _heapCount--;
            if (_heapCount > 0)
            {
                _heap[0] = _heap[_heapCount];
                _heapKey[0] = _heapKey[_heapCount];
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < _heapCount && _heapKey[l] < _heapKey[m]) m = l;
                    if (r < _heapCount && _heapKey[r] < _heapKey[m]) m = r;
                    if (m == i) break;
                    Swap(i, m);
                    i = m;
                }
            }
            return top;
        }

        private void Swap(int a, int b)
        {
            int t = _heap[a]; _heap[a] = _heap[b]; _heap[b] = t;
            float f = _heapKey[a]; _heapKey[a] = _heapKey[b]; _heapKey[b] = f;
        }
    }
}
