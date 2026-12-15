using System.IO;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// FingerEmpire 建筑包（28 种 × Lv1~5 的 GLB）→ 游戏 Prefab（2026-12-13 第二轮）。
    ///
    /// 第二轮改了两件事：
    ///   1. **按等级出 Prefab**：`<Type>_Lv1..Lv3`（`Defs.MaxBuildingLevel = 3`），
    ///      以前只有 Lv3 一种外形，升级了看不出来；
    ///   2. 每种等级单独归一化（底面 1×1、脚底 y=0），并把实测高度写进日志 ——
    ///      `HdBuildings` 要靠这个高度反算建造动画的 y 缩放。
    ///
    /// 城墙（城墙直段）包里只有 Lv3，五个等级共用那一份，这是资产本身的限制。
    /// </summary>
    public static class FingerBuildingBuilder
    {
        private const string SrcDir = "Assets/Art/FingerEmpire/Buildings";
        private const string OutDir = "Assets/Resources/Models/BuildingsFinger";
        private const int MaxLevel = 3;

        /// <summary>游戏类型 → 素材文件名前缀。</summary>
        private static readonly string[,] Map =
        {
            { "Castle",    "城堡" },
            { "Barracks",  "兵营" },
            { "House",     "民居" },
            { "Farm",      "风车磨坊" },
            { "Tower",     "箭塔" },
            { "Wall",      "城墙直段" },
            { "Warehouse", "仓库" },
        };

        /// <summary>
        /// 城墙不走 Finger 的「城墙直段」（3.69×4.86 m 的塔状块，每格 1 m 铺会互相压 1 m），
        /// 用 `Tools/Blender/make_wall.py` 生成的标准墙节：1×1 m 底面、2 m 高、四面垛口。
        /// </summary>
        private static readonly string WallSource = "Assets/Art/FingerEmpire/Wall/wall_tile.fbx";
        private const int WallTypeIndex = 5;
        /// <summary>农田地块（make_field.py 生成），Farm 的三个等级各一份。</summary>
        private const string FieldDir = "Assets/Art/FingerEmpire/Field";

        public static void Build()
        {
            Directory.CreateDirectory(OutDir);
            int ok = 0, missing = 0;

            for (int i = 0; i < Map.GetLength(0); i++)
            {
                string type = Map[i, 0], prefix = Map[i, 1];

                for (int lv = 1; lv <= MaxLevel; lv++)
                {
                    string file = prefix + "_Lv" + lv;
                    string path = SrcDir + "/" + file + ".glb";

                    // 2026-12-14 玩家"不喜欢现在的城堡，想要中世纪那种"：
                    // 原本用的是 `城堡_Lv*`（白灰墙面 + 锥顶的乡宅），现在换成 `主城_Lv*`
                    // 的三档 —— 木主楼（Lv1）→ 石砌主楼带垛口和角楼（Lv2）→ 大型石堡（Lv3），
                    // 升级一眼能看出来，也确实是中世纪城堡的轮廓。
                    if (type == "Castle")
                    {
                        // 2026-12-14 玩家："只留一种城堡"、"白色部分太白太亮"、"材质是石就行"。
                        // 统一用 `主城_Lv3`：深灰石砌 + 垛口 + 锥顶角楼（Lv5 用的是 white_stone，
                        // 亮得像石膏）。三个等级同一份素材、同一个缩放。
                        file = "主城_Lv3";
                        path = SrcDir + "/" + file + ".glb";
                    }
                    else if (type == "Farm")
                    {
                        // 2026-12-14 玩家"农场改成农田"：以前借的是 `风车磨坊`（一栋磨坊房子）。
                        // 现在用 `Tools/Blender/make_field.py` 生成的麦田地块：1×1 m，Lv1~3 加垄加高。
                        file = "field_Lv" + lv;
                        path = FieldDir + "/" + file + ".fbx";
                    }
                    else if (i == WallTypeIndex)
                    {
                        // 墙节只有一个模型，三个等级共用
                        file = "wall_tile";
                        path = WallSource;
                    }
                    else if (type == "Tower" && lv >= 2)
                    {
                        // 2026-12-14 玩家："箭塔 Lv1 太大了，升级之后又变得有点小了"。
                        // 根因是包里 箭塔_Lv2/3 是"塔 + 10 米围墙院子"，按占地归一会把塔压成
                        // 3 m 宽 / 1 m 高的平板。Tools/Blender/make_tower.py 已把塔本体裁出来
                        // （只留塔中心 2.15 m 半径内的几何），这里用裁好的版本。
                        file = "tower_Lv" + lv;
                        path = "Assets/Art/FingerEmpire/Tower/" + file + ".glb";
                    }
                    else if (!File.Exists(path))
                    {
                        // 只有部分等级时退回最接近的，而不是缺一个 Prefab
                        string fallback = FindLevel(prefix, lv);
                        if (fallback == null)
                        {
                            Debug.LogWarning("[Finger] 缺素材 " + path);
                            missing++;
                            continue;
                        }
                        file = fallback;
                        path = SrcDir + "/" + file + ".glb";
                    }

                    if (!BuildOne(type, lv, file, path)) { missing++; continue; }
                    ok++;
                }
            }

            // 旧版只有 "<Type>.prefab"，现已按等级命名；留着会有两份真相
            for (int i = 0; i < Map.GetLength(0); i++)
            {
                string old = OutDir + "/" + Map[i, 0] + ".prefab";
                if (File.Exists(old)) AssetDatabase.DeleteAsset(old);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[Finger] 生成 " + ok + "/" + (Map.GetLength(0) * MaxLevel) + " 个 Prefab，缺失 " + missing);
            EditorApplication.Exit(ok > 0 ? 0 : 1);
        }

        private static bool BuildOne(string type, int level, string file, string path)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (src == null)
            {
                Debug.LogWarning("[Finger] 导入失败 " + path);
                return false;
            }

            var model = (GameObject)Object.Instantiate(src);
            model.name = type + "_model";

            Bounds b = Bounds(model);
            float s = 1f / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
            // 城堡只有一种外形（玩家 2026-12-14 要求"不要升降机变化"），所以**不再按等级放大**。
            var root = new GameObject(type);
            model.transform.SetParent(root.transform, false);
            model.transform.localScale = Vector3.one * s;
            model.transform.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);

            string texName = FirstTex(model) != null ? FirstTex(model).name : "无";
            float h = b.size.y * s;

            PrefabUtility.SaveAsPrefabAsset(root, OutDir + "/" + type + "_Lv" + level + ".prefab");
            Object.DestroyImmediate(root);

            Debug.Log("[Finger] " + type + "_Lv" + level + " ← " + file + "：高 " + h.ToString("0.00")
                      + "（底面 1×1），贴图 " + texName);
            return true;
        }

        /// <summary>找同前缀里最接近的等级（城墙只有 Lv3）。</summary>
        private static string FindLevel(string prefix, int want)
        {
            string best = null;
            int bestGap = int.MaxValue;
            for (int lv = 1; lv <= 5; lv++)
            {
                string f = prefix + "_Lv" + lv;
                if (!File.Exists(SrcDir + "/" + f + ".glb")) continue;
                int gap = Mathf.Abs(lv - want);
                if (gap < bestGap) { bestGap = gap; best = f; }
            }
            return best;
        }

        private static Bounds Bounds(GameObject go)
        {
            var mfs = go.GetComponentsInChildren<MeshFilter>(true);
            bool has = false; Bounds all = default;
            for (int i = 0; i < mfs.Length; i++)
            {
                var m = mfs[i].sharedMesh;
                if (m == null) continue;
                var bb = new Bounds(mfs[i].transform.TransformPoint(m.bounds.center),
                                    Vector3.Scale(m.bounds.size, mfs[i].transform.lossyScale));
                if (!has) { all = bb; has = true; } else all.Encapsulate(bb);
            }
            return all;
        }

        private static Texture FirstTex(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
                if (rs[i].sharedMaterial != null && rs[i].sharedMaterial.mainTexture != null)
                    return rs[i].sharedMaterial.mainTexture;
            return null;
        }
    }
}
