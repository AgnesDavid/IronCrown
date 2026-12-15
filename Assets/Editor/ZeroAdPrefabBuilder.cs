using System.IO;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 把 0 A.D.（CC-BY-SA 3.0）的 7 个建筑 dae 做成 Prefab（2026-12-13）。
    ///
    /// 归一化规则和现有建筑一致：**底面 1×1、脚底在 y=0**，运行时按 (size, h/h0, size) 缩放。
    /// 材质：Collada 里没有贴图，这里用 `celt_struct_1.dds`（城墙用 `celt_murus.png`）建 Standard 材质。
    /// </summary>
    public static class ZeroAdPrefabBuilder
    {
        private const string MeshDir = "Assets/Art/0AD/Meshes";
        private const string TexDir = "Assets/Art/0AD/Textures";
        private const string OutDir = "Assets/Resources/Models/Buildings0AD";

        // 2026-12-13：改成**精确文件名**（同前缀有多个 dae，FindByPrefix 会挑错）；
        // 房屋用仓库模型（玩家要求），塔用 gaul_wall_tower（之前的 wooden_tower 是栅栏）。
        private static readonly string[,] Map =
        {
            { "House",     "warehouse_celt_storehouse.dae", "celt_struct_1.dds" },
            { "Barracks",  "barracks_gaul_barracks.dae",    "celt_struct_1.dds" },
            // 城堡换成 athen_cc_struct（希腊市政厅：柱子+多层屋顶，比 celt_civic3 气派）
            { "Castle",    "castle_athen_cc_struct.dae",    "celt_struct_1.dds" },
            { "Tower",     "tower_gaul_wall_tower.dae",     "celt_struct_1.dds" },
            { "Farm",      "farm_celt_farmstead.dae",       "celt_struct_1.dds" },
            { "Warehouse", "warehouse_celt_storehouse.dae", "celt_struct_1.dds" },
            { "Wall",      "wall_gaul_wall_medium.dae",     "celt_murus.png" },
        };

        public static void Build()
        {
            Directory.CreateDirectory(OutDir);
            int ok = 0;

            for (int i = 0; i < Map.GetLength(0); i++)
            {
                string type = Map[i, 0], file = Map[i, 1], texName = Map[i, 2];
                string dae = MeshDir + "/" + file;
                if (!File.Exists(dae)) { Debug.LogWarning("[0AD] 缺 " + file); continue; }

                var src = AssetDatabase.LoadAssetAtPath<GameObject>(dae);
                if (src == null) { Debug.LogWarning("[0AD] 导入失败 " + dae); continue; }

                var model = (GameObject)Object.Instantiate(src);
                model.name = type + "_model";

                // 底面归一化到 1×1，脚底 y=0
                Bounds b = CalcBounds(model);
                float s = 1f / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
                var root = new GameObject(type);
                model.transform.SetParent(root.transform, false);
                model.transform.localScale = Vector3.one * s;
                model.transform.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);

                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/" + texName);
                var mat = new Material(Shader.Find("Standard"));
                mat.name = type + "_mat";
                if (tex != null) mat.mainTexture = tex;
                mat.SetFloat("_Glossiness", 0.15f);
                mat.color = Color.white;
                AssetDatabase.CreateAsset(mat, OutDir + "/" + type + "_mat.mat");

                var rs = model.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < rs.Length; r++)
                {
                    var mats = new Material[rs[r].sharedMaterials.Length];
                    for (int m = 0; m < mats.Length; m++) mats[m] = mat;
                    rs[r].sharedMaterials = mats;
                }

                PrefabUtility.SaveAsPrefabAsset(root, OutDir + "/" + type + ".prefab");
                Object.DestroyImmediate(root);

                float h0 = b.size.y * s;
                Debug.Log("[0AD] " + type + " ← " + Path.GetFileName(dae)
                          + "：高比 h0=" + h0.ToString("0.00") + "，贴图 " + (tex != null ? texName : "无"));
                ok++;
            }

            Debug.Log("[0AD] 生成 " + ok + " 个建筑 Prefab");
            EditorApplication.Exit(ok > 0 ? 0 : 1);
        }

        private static string FindByPrefix(string dir, string prefix)
        {
            if (!Directory.Exists(dir)) return null;
            var files = Directory.GetFiles(dir, prefix + "*.dae");
            if (files.Length == 0) return null;
            return files[0].Replace('\\', '/');
        }

        private static Bounds CalcBounds(GameObject go)
        {
            var mfs = go.GetComponentsInChildren<MeshFilter>(true);
            bool has = false;
            Bounds all = default;
            for (int i = 0; i < mfs.Length; i++)
            {
                var m = mfs[i].sharedMesh;
                if (m == null) continue;
                var world = mfs[i].transform.TransformPoint(m.bounds.center);
                var size = Vector3.Scale(m.bounds.size, mfs[i].transform.lossyScale);
                var bb = new Bounds(world, size);
                if (!has) { all = bb; has = true; } else all.Encapsulate(bb);
            }
            return all;
        }
    }
}