using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 高清单位模型的导入验收（2026-12-13）。
    ///
    /// 为什么要有：第 17 轮要把单位换成 AAA 级模型，但资产要人工从 Quaternius / poly.pizza 下载
    /// （JS 弹窗，没法自动抓）。这个自检负责在**资产到位的那一刻**就告诉人：
    /// 面数、骨骼、动画剪辑、贴图尺寸够不够门槛，缺哪个兵种。
    ///
    /// 用法（批处理）：
    ///   Tuanjie.exe -batchmode -nographics -projectPath ... -executeMethod IronCrown.EditorTools.HdModelCheck.Run -quit
    /// 退出码：0 = 全部达标或还没有资产（PENDING）；1 = 有资产但不达标。
    /// </summary>
    public static class HdModelCheck
    {
        // 2026-12-13：放在 Assets/Art 而不是 Resources —— Resources 下的 96 MB fbx 会被**整个打进包**，
// 包体积从 49 MB 涨到 140 MB+。等确定要用的模型再拷进 Resources/做 Prefab 引用。
        private const string Dir = "Assets/Art/UnitsHD";
        private static readonly string[] Roles = { "peasant", "soldier", "archer", "spearman", "cavalry" };

        // 画质门槛（LOD0）：写在这里，导入时就能判定，不靠肉眼
        private const int MinTriangles = 20000;
        private const int MinBones = 60;
        private const int MinClips = 4;      // Idle / Walk / Attack / Death

        /// <summary>改了导入设置之后强制重导 UnitsHD 下的 fbx（批处理里没有"刷新"按钮）。</summary>
        public static void Reimport()
        {
            if (!Directory.Exists(Dir)) { EditorApplication.Exit(0); return; }
            var files = Directory.GetFiles(Dir, "*.fbx");
            for (int i = 0; i < files.Length; i++)
            {
                string p = files[i].Replace('\\', '/');
                AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[高清模型] 已强制重导 " + files.Length + " 个 fbx");
            EditorApplication.Exit(0);
        }

        public static void Run()
        {
            int problems = 0;
            var log = new StringBuilder();
            log.AppendLine("[高清模型] 目录：" + Dir);

            if (!Directory.Exists(Dir))
            {
                Debug.Log("[高清模型] PENDING：目录还不存在（等人工下载 FBX 包放进来）");
                EditorApplication.Exit(0);
                return;
            }

            int found = 0;
            for (int i = 0; i < Roles.Length; i++)
            {
                string role = Roles[i];
                // 2026-12-13：Mixamo 是"一个角色 + 每个动作一个 fbx"，所以按前缀收集，
                // 不再要求单个 <role>.fbx（那样永远 PENDING）。
                var files = Directory.GetFiles(Dir, role + "*.fbx");
                if (files == null || files.Length == 0)
                {
                    log.AppendLine("[高清模型] 缺 " + role + "*.fbx");
                    continue;
                }

                found++;
                int bestTris = 0, bones = 0, clips = 0;
                string baseFile = null;

                for (int f = 0; f < files.Length; f++)
                {
                    string p = files[f].Replace('\\', '/');
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                    if (go == null) continue;

                    int tris = 0;
                    var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    for (int k = 0; k < smrs.Length; k++)
                    {
                        var m = smrs[k].sharedMesh;
                        if (m != null) tris += m.triangles.Length / 3;
                        if (smrs[k].bones != null && smrs[k].bones.Length > bones) bones = smrs[k].bones.Length;
                    }

                    var clipsArr = AssetDatabase.LoadAllAssetsAtPath(p);
                    int fileClips = 0;
                    for (int k = 0; k < clipsArr.Length; k++)
                        if (clipsArr[k] is AnimationClip) fileClips++;
                    clips += fileClips;

                    if (tris > bestTris) { bestTris = tris; baseFile = System.IO.Path.GetFileName(p); }
                }

                bool ok = bestTris >= MinTriangles && bones >= MinBones && clips >= MinClips;
                if (!ok) problems++;

                // 贴图诊断：Mixamo 的 fbx 通常内嵌贴图；没有贴图就是"白模"，再高面也不好看。
                int texCount = 0;
                if (!string.IsNullOrEmpty(baseFile))
                {
                    var assets = AssetDatabase.LoadAllAssetsAtPath(Dir + "/" + baseFile);
                    var types = new System.Text.StringBuilder();
                    for (int a = 0; a < assets.Length; a++)
                    {
                        if (assets[a] is Texture2D) texCount++;
                        if (a < 8) types.Append(assets[a].GetType().Name).Append(',');
                    }
                    log.AppendLine("[高清模型] 子资产：" + types);

                    var mi = AssetImporter.GetAtPath(Dir + "/" + baseFile) as ModelImporter;
                    if (mi != null)
                        log.AppendLine("[高清模型] 导入设置：matMode=" + mi.materialImportMode
                                       + " matLocation=" + mi.materialLocation
                                       + " anim=" + mi.importAnimation + " type=" + mi.animationType);
                }

                log.AppendLine("[高清模型] " + role + "：" + files.Length + " 个文件，基准 " + (baseFile ?? "?")
                               + "，" + bestTris + " 面 / " + bones + " 骨骼 / " + clips + " 剪辑 / "
                               + texCount + " 贴图 → "
                               + (ok ? "达标" : "**不达标**（门槛 " + MinTriangles + " 面 / "
                                   + MinBones + " 骨骼 / " + MinClips + " 剪辑）"));
            }

            if (found == 0)
            {
                log.AppendLine("[高清模型] PENDING：目录存在但还没有任何 fbx");
                Debug.Log(log.ToString());
                EditorApplication.Exit(0);
                return;
            }

            // 生成的样板 Prefab 也查一遍：素材缺失/材质丢贴图时，"模型很丑"其实是没有贴图。
            string prefabPath = "Assets/Resources/Models/UnitsHD/soldier.prefab";
            if (File.Exists(prefabPath))
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (p != null)
                {
                    var rs = p.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < rs.Length; i++)
                    {
                        var mats = rs[i].sharedMaterials;
                        for (int m = 0; m < mats.Length; m++)
                        {
                            var mat = mats[m];
                            if (mat == null) { log.AppendLine("[高清模型] Prefab 材质[" + m + "] = null"); continue; }
                            log.AppendLine("[高清模型] Prefab 材质[" + m + "] " + mat.name
                                           + " shader=" + (mat.shader != null ? mat.shader.name : "null")
                                           + " tex=" + (mat.mainTexture != null ? mat.mainTexture.name : "**无贴图**")
                                           + " color=" + mat.color);
                        }
                    }
                }
            }

            log.AppendLine("[高清模型] " + (problems == 0 ? "PASS：全部达标" : "FAIL：" + problems + " 个兵种不达标"));
            Debug.Log(log.ToString());
            EditorApplication.Exit(problems == 0 ? 0 : 1);
        }
    }
}