using System;

namespace IronCrown.Sim
{
    /// <summary>
    /// 长程 A*：八方向、禁切角，产出格子序列（台阶状）。由 PathService 统一调用，
    /// 出来之后还会被 LOS 拉直成拐点，所以这里不用管"好不好看"，只管"对不对"。
    ///
    /// 和"集团走廊"的关系：一个集团只跑一次这里（从队伍中心到目标），
    /// 不是每个单位跑一次 —— 那才是 RTS 里寻路开销的主要来源。
    /// </summary>
    public sealed class GridPathFinder
    {
        private readonly GridMap _map;

        private readonly float[] _g;
        private readonly int[] _came;
        private readonly int[] _stamp;
        private readonly int[] _closedStamp;
        private int _currentStamp;

        private readonly int[] _heapNode;
        private readonly float[] _heapKey;
        private int _heapCount;

        /// <summary>单次搜索最多展开多少格；超过就认输（正常地图走不满）。</summary>
        public int MaxExpand;
        public int LastExpanded;

        public GridPathFinder(GridMap map)
        {
            _map = map;
            int n = map.CellCount;
            MaxExpand = n;
            _g = new float[n];
            _came = new int[n];
            _stamp = new int[n];
            _closedStamp = new int[n];
            _heapNode = new int[n * 4 + 16];
            _heapKey = new float[n * 4 + 16];
        }

        /// <summary>
        /// 找路。结果写进 outCells（格子索引，不含起点，含终点），返回航点数量；0 表示不可达。
        /// </summary>
        public int Find(int sx, int sy, int gx, int gy, int[] outCells, int maxCells)
        {
            LastExpanded = 0;
            if (!_map.InBounds(sx, sy) || !_map.InBounds(gx, gy)) return 0;
            if (!_map.IsPassable(gx, gy)) return 0;
            if (sx == gx && sy == gy) return 0;

            _currentStamp++;
            if (_currentStamp == int.MaxValue)
            {
                Array.Clear(_stamp, 0, _stamp.Length);
                Array.Clear(_closedStamp, 0, _closedStamp.Length);
                _currentStamp = 1;
            }

            int start = _map.Index(sx, sy);
            int goal = _map.Index(gx, gy);
            float[] pathCosts = _map.GetPathCosts();

            _heapCount = 0;
            _g[start] = 0f;
            _stamp[start] = _currentStamp;
            _came[start] = -1;
            Push(start, Heuristic(sx, sy, gx, gy));

            int size = _map.Size;
            int expanded = 0;

            while (_heapCount > 0 && expanded < MaxExpand)
            {
                float key;
                int node;
                Pop(out node, out key);
                if (_closedStamp[node] == _currentStamp) continue;
                _closedStamp[node] = _currentStamp;
                expanded++;

                if (node == goal)
                {
                    LastExpanded = expanded;
                    return Rebuild(goal, start, outCells, maxCells);
                }

                int cx = node % size;
                int cy = node / size;
                float cg = _g[node];
                float fromCost = pathCosts[node];

                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = cx + dx;
                        int ny = cy + dy;
                        if (nx < 0 || ny < 0 || nx >= size || ny >= size) continue;

                        int ni = ny * size + nx;
                        // 已闭合格不会再被放宽；先跳过它，省掉寻路格代价/斜切角检查。
                        if (_closedStamp[ni] == _currentStamp) continue;
                        float cellCost = pathCosts[ni];
                        if (cellCost >= GridMap.Impassable) continue;

                        if (dx != 0 && dy != 0)
                        {
                            if (pathCosts[cy * size + nx] >= GridMap.Impassable) continue;
                            if (pathCosts[ny * size + cx] >= GridMap.Impassable) continue;
                        }

                        float step = (dx != 0 && dy != 0) ? 1.41421356f : 1f;
                        float tentative = cg + (fromCost + cellCost) * 0.5f * step;

                        if (_stamp[ni] != _currentStamp || tentative < _g[ni])
                        {
                            _stamp[ni] = _currentStamp;
                            _g[ni] = tentative;
                            _came[ni] = node;
                            Push(ni, tentative + Heuristic(nx, ny, gx, gy));
                        }
                    }
                }
            }

            LastExpanded = expanded;
            return 0;
        }

        private int Rebuild(int goal, int start, int[] outCells, int maxCells)
        {
            // 先回溯到临时栈，再反转写入
            int count = 0;
            int cur = goal;
            int guard = 0;
            while (cur != start && cur >= 0 && guard++ < _map.CellCount)
            {
                count++;
                cur = _came[cur];
            }
            if (cur != start) return 0;
            if (count == 0 || count > maxCells) return 0;

            int i = count - 1;
            cur = goal;
            while (cur != start && i >= 0)
            {
                outCells[i] = cur;
                i--;
                cur = _came[cur];
            }
            return count;
        }

        /// <summary>八方向启发式（octile），与真实步长一致，保证可采纳。</summary>
        private static float Heuristic(int ax, int ay, int bx, int by)
        {
            int dx = ax > bx ? ax - bx : bx - ax;
            int dy = ay > by ? ay - by : by - ay;
            int min = dx < dy ? dx : dy;
            int max = dx < dy ? dy : dx;
            return max + 0.41421356f * min;
        }

        private void Push(int node, float key)
        {
            if (_heapCount >= _heapNode.Length) return;
            int i = _heapCount++;
            _heapNode[i] = node;
            _heapKey[i] = key;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (_heapKey[p] <= _heapKey[i]) break;
                Swap(p, i);
                i = p;
            }
        }

        private void Pop(out int node, out float key)
        {
            node = _heapNode[0];
            key = _heapKey[0];
            _heapCount--;
            if (_heapCount > 0)
            {
                _heapNode[0] = _heapNode[_heapCount];
                _heapKey[0] = _heapKey[_heapCount];
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1;
                    int r = l + 1;
                    int s = i;
                    if (l < _heapCount && _heapKey[l] < _heapKey[s]) s = l;
                    if (r < _heapCount && _heapKey[r] < _heapKey[s]) s = r;
                    if (s == i) break;
                    Swap(i, s);
                    i = s;
                }
            }
        }

        private void Swap(int a, int b)
        {
            int tn = _heapNode[a]; _heapNode[a] = _heapNode[b]; _heapNode[b] = tn;
            float tk = _heapKey[a]; _heapKey[a] = _heapKey[b]; _heapKey[b] = tk;
        }
    }
}
