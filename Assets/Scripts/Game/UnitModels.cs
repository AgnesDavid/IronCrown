using System.Collections.Generic;
using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 兵种模型：Kenney Blocky Characters（CC0）的 5 个整身人物。
    ///
    /// 和建筑那边的差别：
    ///   · 建筑是**模块拼**的（一堆墙/屋顶合成一个网格）；
    ///   · 人物包本身就是整身网格，一人一张贴图（texture-a…f），不需要拼。
    /// 共同点是**归一化成单位立方体**：渲染时实例缩放是 (宽, 高, 宽)，只有先归一化，
    /// 人物比例才和原来的胶囊/方块一致，血条和选中圈的位置才不用跟着改。
    ///
    /// 缺资源时返回 null，调用方退回胶囊 —— 美术资源缺失不能把兵画没。
    /// </summary>
    public static class UnitModels
    {
        private static readonly Dictionary<UnitType, Mesh> _meshes = new Dictionary<UnitType, Mesh>();
        private static readonly Dictionary<UnitType, Texture2D> _tex = new Dictionary<UnitType, Texture2D>();
        private static readonly HashSet<UnitType> _meshFailed = new HashSet<UnitType>();
        private static readonly HashSet<UnitType> _texFailed = new HashSet<UnitType>();

        /// <summary>兵种 → 资源名（Resources/Models/Units/ 下）。</summary>
        private static string RoleOf(UnitType t)
        {
            switch (t)
            {
                case UnitType.Peasant: return "peasant";
                case UnitType.Soldier: return "soldier";
                case UnitType.Archer: return "archer";
                case UnitType.Spearman: return "spearman";
                case UnitType.Cavalry: return "cavalry";
                default: return "soldier";
            }
        }

        public static Mesh Get(UnitType type)
        {
            Mesh m;
            if (_meshes.TryGetValue(type, out m)) return m;
            if (_meshFailed.Contains(type)) return null;

            string role = RoleOf(type);
            var go = Resources.Load<GameObject>("Models/Units/" + role);
            if (go == null)
            {
                Debug.LogWarning("[兵种模型] 缺 Resources/Models/Units/" + role + "，这个兵种退回胶囊。");
                _meshFailed.Add(type);
                return null;
            }

            // 人物是 **6 个网格**（腿×2 / 躯干 / 臂×2 / 头），不是一整块 ——
            // 只取 GetComponentInChildren<MeshFilter>() 会拿到一个 24 顶点的方块，
            // 画面上就是"人变成一块砖"（2026-12-11 自检当场抓到：顶点 24）。
            var filters = go.GetComponentsInChildren<MeshFilter>(true);
            var parts = new List<CombineInstance>(filters.Length);
            for (int i = 0; i < filters.Length; i++)
            {
                var mf = filters[i];
                if (mf.sharedMesh == null) continue;
                parts.Add(new CombineInstance
                {
                    mesh = mf.sharedMesh,
                    // 相对 prefab 根的变换：保留各部件的位置/朝向
                    transform = go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix,
                });
            }

            if (parts.Count == 0)
            {
                Debug.LogWarning("[兵种模型] " + role + " 里没有可用网格。");
                _meshFailed.Add(type);
                return null;
            }

            var merged = new Mesh();
            merged.name = "IronCrown.Unit.raw." + role;
            try
            {
                merged.CombineMeshes(parts.ToArray(), true, true);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[兵种模型] 合并 " + role + " 失败（检查 Read/Write）：" + e.Message);
                Object.DestroyImmediate(merged);
                _meshFailed.Add(type);
                return null;
            }

            m = Normalize(merged, "IronCrown.Unit." + role);
            if (m == null) { _meshFailed.Add(type); return null; }

            _meshes[type] = m;
            return m;
        }

        public static Texture2D TextureOf(UnitType type)
        {
            Texture2D t;
            if (_tex.TryGetValue(type, out t)) return t;
            if (_texFailed.Contains(type)) return null;

            t = Resources.Load<Texture2D>("Models/Units/" + RoleOf(type) + "-tex");
            if (t == null)
            {
                Debug.LogWarning("[兵种模型] 缺贴图 Models/Units/" + RoleOf(type) + "-tex");
                _texFailed.Add(type);
                return null;
            }

            t.filterMode = FilterMode.Point;   // 低多边形硬边，线性过滤会糊
            _tex[type] = t;
            return t;
        }

        /// <summary>兵种材质：贴图 + 队伍色调；必须开实例化（DrawMeshInstanced 的硬性要求）。</summary>
        public static Material CreateMaterial(Shader shader, UnitType type, Color tint)
        {
            var mat = new Material(shader);
            mat.enableInstancing = true;

            var tex = TextureOf(type);
            if (tex != null) mat.mainTexture = tex;

            mat.color = tint;
            return mat;
        }

        /// <summary>把模型缩成单位立方体并居中（和建筑同一套约定）。</summary>
        private static Mesh Normalize(Mesh src, string name)
        {
            Mesh m = null;
            try
            {
                m = Object.Instantiate(src);
                var b = m.bounds;
                if (b.size.x < 0.001f || b.size.y < 0.001f || b.size.z < 0.001f) return null;

                var verts = m.vertices;
                Vector3 center = b.center;
                var inv = new Vector3(1f / b.size.x, 1f / b.size.y, 1f / b.size.z);
                for (int i = 0; i < verts.Length; i++)
                    verts[i] = Vector3.Scale(verts[i] - center, inv);

                m.vertices = verts;
                m.RecalculateBounds();
                m.RecalculateNormals();
                m.UploadMeshData(false);
                m.name = name;
                return m;
            }
            catch (System.Exception e)
            {
                // 最常见：FBX 导入没开 Read/Write（ModelImportSettings 会设，但资源可能是后加的）
                Debug.LogWarning("[兵种模型] 处理 " + name + " 失败（检查 Read/Write）：" + e.Message);
                return null;
            }
        }
    }
}