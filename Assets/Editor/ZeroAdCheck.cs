using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 0 A.D.（CC-BY-SA 3.0）建筑资源导入检查（2026-12-13）。
    ///
    /// 已经从 GitHub API 下到 `Assets/Art/0AD/Meshes/*.dae` 与 `Textures/celt_struct_1.*`。
    /// 这个自检只回答三个问题：模型导入成功没有、面数/包围盒多大、材质有没有贴上贴图。
    /// 后续再接 `BuildingModels` 的"高清建筑"档。
    /// </summary>
    public static class ZeroAdCheck
    {
        private const string MeshDir = "Assets/Art/0AD/Meshes";
        private const string TexDir = "Assets/Art/0AD/Textures";

        public static void Run()
        {
            var log = new StringBuilder();
            if (!Directory.Exists(MeshDir))
            {
                Debug.Log("[0AD] PENDING：没有 Meshes 目录");
                EditorApplication.Exit(0);
                return;
            }

            var files = Directory.GetFiles(MeshDir, "*.dae");
            int problems = 0;
            int ok = 0;

            for (int i = 0; i < files.Length; i++)
            {
                string p = files[i].Replace('\\', '/');
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go == null)
                {
                    problems++;
                    log.AppendLine("[0AD] " + Path.GetFileName(p) + " 导入失败");
                    continue;
                }

                var mfs = go.GetComponentsInChildren<MeshFilter>(true);
                var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                int tris = 0;
                Bounds b = default;
                bool has = false;
                for (int k = 0; k < mfs.Length; k++)
                {
                    var m = mfs[k].sharedMesh;
                    if (m == null) continue;
                    tris += m.triangles.Length / 3;
                    if (!has) { b = m.bounds; has = true; } else b.Encapsulate(m.bounds);
                }
                for (int k = 0; k < smrs.Length; k++)
                {
                    var m = smrs[k].sharedMesh;
                    if (m != null) tris += m.triangles.Length / 3;
                }

                var rs = go.GetComponentsInChildren<Renderer>(true);
                var mat = rs.Length > 0 ? rs[0].sharedMaterial : null;
                string shader = mat != null && mat.shader != null ? mat.shader.name : "null";
                string tex = mat != null && mat.mainTexture != null ? mat.mainTexture.name : "无贴图";

                ok++;
                log.AppendLine("[0AD] " + Path.GetFileName(p) + "：" + tris + " 面 / 网格 "
                               + (mfs.Length + smrs.Length) + " / 包围盒 " + b.size.ToString("F2")
                               + " / " + shader + " / " + tex);
            }

            log.AppendLine("[0AD] 可导入 " + ok + " 个，失败 " + problems + " 个");
            Debug.Log(log.ToString());
            EditorApplication.Exit(problems == 0 ? 0 : 1);
        }
    }
}