using System.Collections.Generic;
using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 用 Kenney Fantasy Town Kit 的**模块化零件**拼出七种建筑（2026-12-10）。
    ///
    /// 为什么是"拼"而不是"导入现成房子"：那套包里没有完整建筑，只有墙段（0.1×1×1）、
    /// 屋顶（坡顶 1.1×0.57、尖顶 1.1×0.5）、柱子、门洞这些 1 米模块 —— 本来就是让人拼的。
    /// 所以这里用配方（零件 + 局部位置 + 绕 Y 的旋转）拼好，再 `Mesh.CombineMeshes` 合成**一个网格**，
    /// 渲染路径完全不用改：仍然是一个建筑一个实例、仍然走 `DrawMeshInstanced`。
    ///
    /// 三个约定（错了画面就会歪，改之前先看这里）：
    ///   1. 零件朝向：墙段的厚度轴是 +X、宽度轴是 Z，外侧在 +X；
    ///      所以 +X 面用 yaw 0、-X 面用 180°、+Z 面用 -90°、-Z 面用 +90°。
    ///   2. 落位：墙的外侧要贴着 footprint 边界，物体原点在内侧面上，所以偏移量是 `half - 0.5`。
    ///   3. 合成后归一化成**单位立方体**（X/Z 除以 footprint、Y 除以自然高度）：
    ///      渲染时实例缩放是 (Size, visualHeight, Size)，归一化之后模型比例才能和方块版一致。
    ///
    /// 缺资源/网格不可读时 `Get` 返回 null，调用方退回方块 —— 绝不因为美术资源缺失把游戏画没。
    /// </summary>
    public static class BuildingModels
    {

        private static readonly Dictionary<string, Mesh> _parts = new Dictionary<string, Mesh>();
        private static readonly Dictionary<BuildingType, Mesh> _built = new Dictionary<BuildingType, Mesh>();
        private static readonly HashSet<BuildingType> _failed = new HashSet<BuildingType>();
        // "石砌堡垒"档单独一份缓存：两档的网格不一样，不能共用
        private static readonly Dictionary<BuildingType, Mesh> _builtFort = new Dictionary<BuildingType, Mesh>();
        private static readonly HashSet<BuildingType> _failedFort = new HashSet<BuildingType>();
        private static Texture2D _palette;
        private static bool _paletteTried;

        /// <summary>拼好的建筑网格；资源缺失或网格不可读时返回 null。</summary>
        public static Mesh Get(BuildingType type)
        {
            return Get(type, false);
        }

        /// <summary>
        /// <paramref name="fortified"/> = true 时返回"石砌堡垒"那一版（同一套零件 + 一圈垛口 / 角柱）。
        /// 两档分开缓存：切换外观时只是换一块网格，不重新合并。
        /// </summary>
        public static Mesh Get(BuildingType type, bool fortified)
        {
            var cache = fortified ? _builtFort : _built;
            var failed = fortified ? _failedFort : _failed;

            Mesh m;
            if (cache.TryGetValue(type, out m)) return m;
            if (failed.Contains(type)) return null;

            m = Build(type, fortified);
            if (m == null) { failed.Add(type); return null; }
            cache[type] = m;
            return m;
        }

        /// <summary>模型版建筑用的材质：调色板贴图 + 队伍色调。</summary>
        public static Material CreateMaterial(Shader shader, Color tint)
        {
            var tex = Palette();
            var mat = new Material(shader);
            // DrawMeshInstanced 的硬性条件：材质必须开实例化，否则每帧抛
            // InvalidOperationException: Material needs to enable instancing —— 表现就是
            // "选了低多边形模型之后建筑全都不见了"（2026-12-10 玩家实测踩到）。
            mat.enableInstancing = true;
            if (tex != null)
            {
                mat.mainTexture = tex;
                // 调色板是硬边色块：必须最近邻采样，否则边缘会糊成一圈脏色
                tex.filterMode = FilterMode.Point;
            }
            mat.color = tint;
            return mat;
        }

        private static Texture2D Palette()
        {
            if (_paletteTried) return _palette;
            _paletteTried = true;
            _palette = Resources.Load<Texture2D>("Models/Town/colormap");
            if (_palette == null)
                Debug.LogWarning("[建筑模型] 找不到 Resources/Models/Town/colormap.png，模型会用纯色画出。");
            return _palette;
        }

        // ---------------- 配方 ----------------

        private static Mesh Build(BuildingType type, bool fortified)
        {
            int n;
            switch (type)
            {
                case BuildingType.Castle: n = 3; break;
                case BuildingType.Barracks: n = 2; break;
                case BuildingType.Farm: n = 2; break;
                default: n = 1; break;
            }

            var list = new List<CombineInstance>(48);
            float half = n * 0.5f;

            switch (type)
            {
                case BuildingType.Castle:
                    Ring(list, n, 0f, "wall", "wall-window-round");     // 一层
                    Ring(list, n, 1f, "wall", "wall-doorway-square");   // 二层，正面开大门洞
                    // 四角砌实心方楼（1×1×1 的角块），两层都砌，看起来才像"角楼"
                    Corners(list, n, 0f);
                    Corners(list, n, 1f);
                    RoofFlat(list, n, 2f);
                    // 中央主楼：1×1 小塔 + 尖顶
                    Ring(list, 1, 2f, "wall", "wall");
                    Add(list, "roof-point", new Vector3(0f, 3f, 0f), 0f);
                    break;

                case BuildingType.Barracks:
                    // 两层墙 + 平屋顶，中间是空的（别再用角块把 2×2 填成实心方块：
                    // 那样墙全被埋进方块里，白算一遍）
                    Ring(list, n, 0f, "wall", "wall-doorway-square");
                    Ring(list, n, 1f, "wall", "wall-window-round");
                    RoofFlat(list, n, 2f);
                    Add(list, "banner-red", new Vector3(half - 0.5f, 2f, -half + 0.5f), 0f);
                    break;

                case BuildingType.House:
                    Ring(list, n, 0f, "wall", "wall-doorway-square");
                    Add(list, "roof-gable", new Vector3(0f, 1f, 0f), 0f);
                    // 烟囱要压矮一半：零件本身是 1 米高，原样放上去会从屋脊上窜出 0.78 米，
                    // 归一化时还会把整栋房子"压扁"（屋顶占比变大，实测俯视图整块都是屋顶）
                    AddScaled(list, "chimney", new Vector3(0.22f, 1.0f, 0.2f), 0f, 0.6f);
                    break;

                case BuildingType.Warehouse:
                    Ring(list, n, 0f, "wall", "wall-doorway-square");
                    Add(list, "roof-gable", new Vector3(0f, 1f, 0f), 0f);
                    break;

                case BuildingType.Tower:
                    Ring(list, n, 0f, "wall", "wall");
                    Ring(list, n, 1f, "wall", "wall-window-round");
                    Ring(list, n, 2f, "wall", "wall");
                    Add(list, "roof-point", new Vector3(0f, 3f, 0f), 0f);
                    break;

                case BuildingType.Farm:
                    // 农田（2026-12-11 玩家要求）：不盖房子，铺木板当地垄 + 一圈木栅栏。
                    // 农场渲染高度是 0.5，栅栏压到 0.42 → 归一化后正好是一圈矮栅栏。
                    for (int i = 0; i < n; i++)
                        for (int k = 0; k < n; k++)
                            Add(list, "planks", new Vector3(-half + 0.5f + i, 0.02f, -half + 0.5f + k), 0f);
                    RingFence(list, n, "fence");
                    break;

                default:   // 城墙：一个实心方块最像"墙段"
                    Add(list, "wall-corner", new Vector3(0f, 0f, 0f), 0f);
                    break;
            }

            if (fortified) Fortify(list, type, n);

            if (list.Count == 0) return null;
            return Combine(type, list, fortified);
        }

        /// <summary>
        /// "石砌堡垒"档（2026-12-11）：在原有配方上再压一圈**垛口**，有坡屋顶的房子换成**四角石柱**。
        ///
        /// 为什么不做成一整套新模型：Kenney Town Kit 里没有现成的城墙/塔楼，但它有 `wall-half`
        /// （0.1 × 0.5 × 1.0）—— 压到 0.3 高、隔一格摆一个，就是低多边形城堡最常见的垛口读法。
        /// 一座主城加起来只多 8~12 段，顶点数增加不到 15%。
        /// </summary>
        private static void Fortify(List<CombineInstance> list, BuildingType type, int n)
        {
            if (type == BuildingType.Farm) return;      // 农田加固没有意义

            // 每种建筑的"墙顶高度"，和 Build() 里的层数对齐
            float top;
            switch (type)
            {
                case BuildingType.Castle: top = 2.13f; break;     // 两层墙 + 平屋顶
                case BuildingType.Barracks: top = 2.13f; break;   // 同上
                case BuildingType.Tower: top = 3.0f; break;       // 三层墙
                case BuildingType.Wall: top = 1.0f; break;
                default: top = 1.0f; break;                       // 房子 / 仓库
            }

            float half = n * 0.5f;
            float off = half - 0.5f;

            // ---- 坡屋顶：不摆垛口（会从屋脊里戳出来），改成四角石柱 ----
            if (type == BuildingType.House || type == BuildingType.Warehouse)
            {
                float k = 0.9f;                                   // 石柱压到 0.9 高，略低于屋檐
                AddScaled(list, "pillar-stone", new Vector3(half - 0.10f, 0f, half - 0.10f), 0f, k);
                AddScaled(list, "pillar-stone", new Vector3(-half + 0.10f, 0f, half - 0.10f), 0f, k);
                AddScaled(list, "pillar-stone", new Vector3(half - 0.10f, 0f, -half + 0.10f), 0f, k);
                AddScaled(list, "pillar-stone", new Vector3(-half + 0.10f, 0f, -half + 0.10f), 0f, k);
                return;
            }

            // ---- 平顶建筑：四面墙顶隔一格一个垛口 ----
            float yScale = 0.30f / 0.50f;                         // wall-half 高 0.5 → 压到 0.3
            for (int i = 0; i < n; i += 2)
            {
                float t = -half + 0.5f + i;

                AddScaled(list, "wall-half", new Vector3(off, top, t), 180f, yScale);   // +X
                AddScaled(list, "wall-half", new Vector3(-off, top, t), 0f, yScale);    // -X
                AddScaled(list, "wall-half", new Vector3(t, top, off), 90f, yScale);    // +Z
                AddScaled(list, "wall-half", new Vector3(t, top, -off), -90f, yScale);  // -Z
            }
        }

        /// <summary>
        /// 四面墙：每面沿长度方向铺 n 段，正面（+Z）用 front 零件（一般是门洞）。
        ///
        /// **零件的约定是"原点在格子中心、墙贴在这一格的某一侧边上"**（实测 wall 的顶点在
        /// 局部 x∈[-0.5,-0.4]，fence 在 x∈[-0.5,-0.42]）。所以：把墙摆到 +Z 边 = 绕 Y 转 +90°，
        /// +X 边 = 转 180°，-Z 边 = -90°，-X 边 = 0°。
        ///
        /// 2026-12-11 修正：以前四个面的朝向全反了 180°，1×1 的房子恰好没错（那一格既是
        /// "最外格"也是"唯一格"），但 2×2 以上的墙会落到正中间 —— 农场栅栏那个"十字架"
        /// 就是同一个错误，玩家截图里看得一清二楚。
        /// </summary>
        private static void Ring(List<CombineInstance> list, int n, float y, string side, string front)
        {
            float half = n * 0.5f;
            float off = half - 0.5f;

            for (int i = 0; i < n; i++)
            {
                float t = -half + 0.5f + i;
                Add(list, side, new Vector3(t, y, off), 90f);     // +Z 边
                Add(list, side, new Vector3(t, y, -off), -90f);   // -Z 边
            }

            // 正面（+Z）换门洞：只换一段，不然整面墙都是门
            if (front != side && n > 0)
                Add(list, front, new Vector3(-half + 0.5f, y, off), 90f);

            for (int i = 0; i < n; i++)
            {
                float t = -half + 0.5f + i;
                Add(list, side, new Vector3(off, y, t), 180f);    // +X 边
                Add(list, side, new Vector3(-off, y, t), 0f);     // -X 边
            }
        }

        /// <summary>
        /// 农场四周的矮栅栏。和 <see cref="Ring"/> 的区别只有"压矮"这一条，方向和落位用同一套规则
        /// （零件的原点在格子中心、栏杆贴在格子外侧边）。实测 fence 是 0.08 × 0.38 × 1.00（长轴 Z），
        /// 所以 +Z 边转 90°、+X 边转 180°。
        ///
        /// 2026-12-11 修正：以前照"墙贴 footprint 内侧"的写法，2×2 的田里栅栏正好落在两条中线上，
        /// 玩家看到的是一个十字架；而且没压高度，栏杆比整块田还高。
        /// </summary>
        private static void RingFence(List<CombineInstance> list, int n, string part)
        {
            var mesh = Part(part);
            if (mesh == null) return;

            float half = n * 0.5f;
            float off = half - 0.5f;
            float yScale = 0.42f / Mathf.Max(0.0001f, mesh.bounds.size.y);

            for (int i = 0; i < n; i++)
            {
                float t = -half + 0.5f + i;
                AddScaled(list, part, new Vector3(off, 0f, t), 180f, yScale);    // +X 边
                AddScaled(list, part, new Vector3(-off, 0f, t), 0f, yScale);     // -X 边
                AddScaled(list, part, new Vector3(t, 0f, off), 90f, yScale);     // +Z 边
                AddScaled(list, part, new Vector3(t, 0f, -off), -90f, yScale);   // -Z 边
            }
        }

        /// <summary>四角立柱：1×1 的角块，补齐两片墙相交处的缺口。</summary>
        private static void Corners(List<CombineInstance> list, int n, float y)
        {
            if (n < 2) return;
            float off = n * 0.5f - 0.5f;
            Add(list, "wall-corner", new Vector3(off, y, off), 0f);
            Add(list, "wall-corner", new Vector3(-off, y, off), 90f);
            Add(list, "wall-corner", new Vector3(off, y, -off), 270f);
            Add(list, "wall-corner", new Vector3(-off, y, -off), 180f);
        }

        /// <summary>平屋顶：n×n 块 1×1 瓦片铺满。</summary>
        private static void RoofFlat(List<CombineInstance> list, int n, float y)
        {
            float half = n * 0.5f;
            for (int i = 0; i < n; i++)
                for (int k = 0; k < n; k++)
                    Add(list, "roof-flat", new Vector3(-half + 0.5f + i, y, -half + 0.5f + k), 0f);
        }

        // ---------------- 合并 ----------------

        private static void Add(List<CombineInstance> list, string part, Vector3 pos, float yaw)
        {
            var mesh = Part(part);
            if (mesh == null) return;
            list.Add(new CombineInstance
            {
                mesh = mesh,
                transform = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one),
            });
        }

        /// <summary>同上，但可以只压 Y（栅栏要矮一点）。只绕 Y 旋转时，局部 Y 仍是世界高度。</summary>
        private static void AddScaled(List<CombineInstance> list, string part, Vector3 pos, float yaw, float yScale)
        {
            var mesh = Part(part);
            if (mesh == null) return;
            list.Add(new CombineInstance
            {
                mesh = mesh,
                transform = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), new Vector3(1f, yScale, 1f)),
            });
        }

        private static Mesh Part(string name)
        {
            Mesh m;
            if (_parts.TryGetValue(name, out m)) return m;

            var go = Resources.Load<GameObject>("Models/Town/" + name);
            var mf = go != null ? go.GetComponentInChildren<MeshFilter>() : null;
            m = mf != null ? mf.sharedMesh : null;
            if (m == null)
            {
                Debug.LogWarning("[建筑模型] 缺零件 Models/Town/" + name + "，这个部件会被跳过。");
                _parts[name] = null;
                return null;
            }

            _parts[name] = m;
            return m;
        }

        /// <summary>合并 + 归一化成单位立方体（渲染时的 (Size, 高度, Size) 会把它拉回真实大小）。</summary>
        private static Mesh Combine(BuildingType type, List<CombineInstance> list, bool fortified)
        {
            var arr = list.ToArray();
            var merged = new Mesh();
            merged.name = "IronCrown.Build." + type + (fortified ? ".Fort" : "");

            try
            {
                merged.CombineMeshes(arr, true, true);
            }
            catch (System.Exception e)
            {
                // 最常见的原因：FBX 导入时没勾 Read/Write，网格在内存里读不到
                Debug.LogWarning("[建筑模型] 合并 " + type + " 失败（检查模型 Read/Write）：" + e.Message);
                Object.Destroy(merged);
                return null;
            }

            var b = merged.bounds;
            if (b.size.x < 0.001f || b.size.y < 0.001f || b.size.z < 0.001f) return null;

            // 按**合并后的真实包围盒**归一化，不能按配方里的名义高度：
            // 屋顶会向外挑出 0.05（坡顶 1.10 宽）、两层墙比名义高度高半格，
            // 用名义高度除完就是 (1.00, 1.43, 1.00) 这种歪包围盒（自检当场抓到过）。
            var verts = merged.vertices;
            Vector3 center = b.center;
            var inv = new Vector3(1f / b.size.x, 1f / b.size.y, 1f / b.size.z);
            for (int i = 0; i < verts.Length; i++)
                verts[i] = Vector3.Scale(verts[i] - center, inv);

            merged.vertices = verts;
            merged.RecalculateBounds();
            merged.RecalculateNormals();
            merged.UploadMeshData(false);
            return merged;
        }
    }
}