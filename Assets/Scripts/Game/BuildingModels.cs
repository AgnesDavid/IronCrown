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
        private static Texture2D _palette;
        private static bool _paletteTried;

        /// <summary>拼好的建筑网格；资源缺失或网格不可读时返回 null。</summary>
        public static Mesh Get(BuildingType type)
        {
            Mesh m;
            if (_built.TryGetValue(type, out m)) return m;
            if (_failed.Contains(type)) return null;

            m = Build(type);
            if (m == null) { _failed.Add(type); return null; }
            _built[type] = m;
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

        private static Mesh Build(BuildingType type)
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
                    Corners(list, n, 0f);
                    RoofFlat(list, n, 2f);
                    // 中央主楼：1×1 小塔 + 尖顶
                    Ring(list, 1, 2f, "wall", "wall");
                    Add(list, "roof-point", new Vector3(0f, 3f, 0f), 0f);
                    break;

                case BuildingType.Barracks:
                    Ring(list, n, 0f, "wall", "wall-doorway-square");
                    Ring(list, n, 1f, "wall", "wall-window-round");
                    Corners(list, n, 0f);
                    Corners(list, n, 1f);
                    RoofFlat(list, n, 2f);
                    Add(list, "banner-red", new Vector3(half - 0.5f, 2f, -half + 0.5f), 0f);
                    break;

                case BuildingType.House:
                    Ring(list, n, 0f, "wall", "wall-doorway-square");
                    Add(list, "roof-gable", new Vector3(0f, 1f, 0f), 0f);
                    Add(list, "chimney", new Vector3(0.22f, 1.35f, 0.2f), 0f);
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
                    // 农场渲染高度是 0.5，栅栏 0.38 → 归一化后正好是一圈矮栅栏。
                    for (int i = 0; i < n; i++)
                        for (int k = 0; k < n; k++)
                            Add(list, "planks", new Vector3(-half + 0.5f + i, 0.02f, -half + 0.5f + k), 0f);
                    RingHalf(list, n, "fence");
                    break;

                default:   // 城墙：一个实心方块最像"墙段"
                    Add(list, "wall-corner", new Vector3(0f, 0f, 0f), 0f);
                    break;
            }

            if (list.Count == 0) return null;
            return Combine(type, list);
        }

        /// <summary>四面墙：每面沿长度方向铺 n 段，正面（+Z）用 front 零件（一般是门洞）。</summary>
        private static void Ring(List<CombineInstance> list, int n, float y, string side, string front)
        {
            float half = n * 0.5f;
            float off = half - 0.5f;

            for (int i = 0; i < n; i++)
            {
                float t = -half + 0.5f + i;

                // +Z 面：yaw -90 让墙的外侧朝 +Z；其中 i==0 那段换成门洞
                Add(list, i == 0 && front != side ? front : side, new Vector3(t, y, off), -90f);
                // -Z 面：yaw +90
                Add(list, side, new Vector3(t, y, -off), 90f);
            }

            for (int i = 0; i < n; i++)
            {
                float t = -half + 0.5f + i;
                Add(list, side, new Vector3(off, y, t), 0f);
                Add(list, side, new Vector3(-off, y, t), 180f);
            }
        }

        /// <summary>只有半高墙（农场用）：四周一圈，不开门。</summary>
        private static void RingHalf(List<CombineInstance> list, int n, string part)
        {
            float half = n * 0.5f;
            float off = half - 0.5f;
            for (int i = 0; i < n; i++)
            {
                float t = -half + 0.5f + i;
                Add(list, part, new Vector3(t, 0f, off), -90f);
                Add(list, part, new Vector3(t, 0f, -off), 90f);
                Add(list, part, new Vector3(off, 0f, t), 0f);
                Add(list, part, new Vector3(-off, 0f, t), 180f);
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
        private static Mesh Combine(BuildingType type, List<CombineInstance> list)
        {
            var arr = list.ToArray();
            var merged = new Mesh();
            merged.name = "IronCrown.Build." + type;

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