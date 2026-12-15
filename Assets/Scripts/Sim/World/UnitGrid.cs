using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    /// <summary>
    /// 单位的均匀网格（空间哈希），用来把"每个兵都要扫全表"的 O(n²) 降成 O(n)。
    ///
    /// 为什么要有它（2026-12-12）：`SimBench big 10000` 实测平均 **111.77 ms/tick**，
    /// 20 Hz 下预算只有 50 ms、目标是 8 ms。热点就两处：
    ///   · `NearestEnemy` 每个兵每 tick 扫全部单位（10000² = 1 亿次距离）；
    ///   · `Separate` 两两配对（同样是 1 亿次）。
    /// 这两件事都是"只关心附近几米"，用网格把候选缩到 9 个格子即可。
    ///
    /// 实现是**计数排序 + 扁平数组**，不是 `List&lt;int&gt;[]`：
    /// 每 tick 重建 1 万次插入不能产生垃圾，否则 GC 会把收益吃掉。
    /// 遍历顺序固定（先格子、再格子内按单位下标升序），保证确定性/录像可复现。
    /// </summary>
    public sealed class UnitGrid
    {
        private readonly float _cell;
        private readonly float _minX;
        private readonly float _minZ;
        private readonly int _cols;
        private readonly int _rows;

        private int[] _start;      // 每个格子在本 tick 的起始下标（长度 = 格子数 + 1）
        private int[] _items;      // 格子里的单位下标（长度 ≥ 单位数）
        private int[] _cursor;     // 填充游标

        public UnitGrid(float cellSize, float minX, float minZ, int cols, int rows)
        {
            _cell = Math.Max(0.5f, cellSize);
            _minX = minX;
            _minZ = minZ;
            _cols = Math.Max(1, cols);
            _rows = Math.Max(1, rows);

            int cells = _cols * _rows;
            _start = new int[cells + 1];
            _cursor = new int[cells];
            _items = new int[256];
        }

        public int Cols { get { return _cols; } }
        public int Rows { get { return _rows; } }
        public float CellSize { get { return _cell; } }

        /// <summary>重建：O(单位数 + 格子数)，零分配（容量不够才扩容）。</summary>
        public void Rebuild(List<Unit> units)
        {
            int n = units.Count;
            if (_items.Length < n)
            {
                int cap = _items.Length;
                while (cap < n) cap *= 2;
                _items = new int[cap];
            }

            int cells = _cols * _rows;
            Array.Clear(_start, 0, _start.Length);
            Array.Clear(_cursor, 0, _cursor.Length);

            // 1) 数每个格子有多少个
            for (int i = 0; i < n; i++)
            {
                var u = units[i];
                if (!u.Alive) continue;
                int c = CellIndex(u.X, u.Z);
                if (c < 0) continue;
                _start[c + 1]++;
            }

            // 2) 前缀和 → 每格起点
            for (int c = 0; c < cells; c++) _start[c + 1] += _start[c];

            // 3) 填充（下标升序，所以格子内天然有序）
            Array.Copy(_start, _cursor, cells);
            for (int i = 0; i < n; i++)
            {
                var u = units[i];
                if (!u.Alive) continue;
                int c = CellIndex(u.X, u.Z);
                if (c < 0) continue;
                _items[_cursor[c]++] = i;
            }
        }

        /// <summary>格子下标；出界返回 -1。</summary>
        public int CellIndex(float x, float z)
        {
            int cx = (int)Math.Floor((x - _minX) / _cell);
            int cz = (int)Math.Floor((z - _minZ) / _cell);
            if (cx < 0 || cz < 0 || cx >= _cols || cz >= _rows) return -1;
            return cz * _cols + cx;
        }

        public int CellStart(int cell) { return _start[cell]; }
        public int CellEnd(int cell) { return _start[cell + 1]; }
        public int ItemAt(int index) { return _items[index]; }

        /// <summary>把 (x,z) 半径 radius 覆盖的格子范围夹到地图内。</summary>
        public void Range(float x, float z, float radius, out int cx0, out int cz0, out int cx1, out int cz1)
        {
            cx0 = (int)Math.Floor((x - radius - _minX) / _cell);
            cz0 = (int)Math.Floor((z - radius - _minZ) / _cell);
            cx1 = (int)Math.Floor((x + radius - _minX) / _cell);
            cz1 = (int)Math.Floor((z + radius - _minZ) / _cell);
            if (cx0 < 0) cx0 = 0;
            if (cz0 < 0) cz0 = 0;
            if (cx1 >= _cols) cx1 = _cols - 1;
            if (cz1 >= _rows) cz1 = _rows - 1;
        }
    }
}