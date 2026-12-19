using System;

namespace IronCrown.Sim
{
    /// <summary>
    /// 建筑占地的唯一口径。
    /// gx/gy 是放置时鼠标所在的格子（锚点）；奇数边长以该格中心为中心，
    /// 偶数边长以该格右上角（格子边界）为中心——这样 2×2/4×4/6×6 都能
    /// 正好对齐整数格，而不是旧代码 `Size/2` 闭区间把 Size=2 变成 3×3。
    /// </summary>
    public static class BuildingFootprint
    {
        public static int Cells(BuildingType type)
        {
            return Defs.Building(type).Footprint;
        }

        public static void Bounds(BuildingType type, int gx, int gy,
            out int x0, out int y0, out int x1, out int y1)
        {
            Bounds(Cells(type), gx, gy, out x0, out y0, out x1, out y1);
        }

        public static void Bounds(int cells, int gx, int gy,
            out int x0, out int y0, out int x1, out int y1)
        {
            cells = Math.Max(1, cells);
            int half = cells / 2;
            if ((cells & 1) == 1)
            {
                x0 = gx - half;
                y0 = gy - half;
                x1 = gx + half;
                y1 = gy + half;
            }
            else
            {
                x0 = gx - half + 1;
                y0 = gy - half + 1;
                x1 = gx + half;
                y1 = gy + half;
            }
        }

        /// <summary>建筑中心的世界坐标；偶数建筑落在格线交点上。</summary>
        public static void CenterWorld(GridMap map, BuildingType type, int gx, int gy,
            out float wx, out float wz)
        {
            map.CellToWorld(gx, gy, out wx, out wz);
            if ((Cells(type) & 1) == 0)
            {
                wx += map.CellSize * 0.5f;
                wz += map.CellSize * 0.5f;
            }
        }

        public static bool Contains(BuildingType type, int gx, int gy, int px, int py)
        {
            Bounds(type, gx, gy, out int x0, out int y0, out int x1, out int y1);
            return px >= x0 && px <= x1 && py >= y0 && py <= y1;
        }
    }
}
