using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>GLB 样例导入检查（2026-12-13，glTFast 已装）。</summary>
    public static class SampleCheck
    {
        public static void Run()
        {
            var log = new StringBuilder();
            string dir = "Assets/Art/Samples";
            if (!Directory.Exists(dir)) { Debug.Log("[样例] 没有 Samples 目录"); EditorApplication.Exit(0); return; }

            var files = Directory.GetFiles(dir, "*.glb", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                string p = files[i].Replace('\\', '/');
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go == null) { log.AppendLine("[样例] " + p + " 导入失败"); continue; }

                var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var mfs = go.GetComponentsInChildren<MeshFilter>(true);
                int tris = 0, bones = 0;
                for (int k = 0; k < smrs.Length; k++)
                {
                    if (smrs[k].sharedMesh != null) tris += smrs[k].sharedMesh.triangles.Length / 3;
                    if (smrs[k].bones != null) bones = Mathf.Max(bones, smrs[k].bones.Length);
                }
                for (int k = 0; k < mfs.Length; k++)
                    if (mfs[k].sharedMesh != null) tris += mfs[k].sharedMesh.triangles.Length / 3;

                var anim = go.GetComponent<Animator>();
                int clips = 0;
                var names = new StringBuilder();
                foreach (var a in AssetDatabase.LoadAllAssetsAtPath(p))
                    if (a is AnimationClip && !((AnimationClip)a).name.StartsWith("__preview__"))
                    {
                        clips++;
                        if (clips <= 12) names.Append(((AnimationClip)a).name).Append(" | ");
                    }

                log.AppendLine("[样例] " + Path.GetFileName(p) + "：" + tris + " 面 / 骨骼 " + bones
                               + " / 蒙皮网格 " + smrs.Length + " / 动画 " + clips
                               + " / Animator " + (anim != null ? anim.runtimeAnimatorController != null ? "有控制器" : "无控制器" : "无"));
                if (clips > 0) log.AppendLine("[样例] 剪辑名：" + names);
            }
            Debug.Log(log.ToString());
            EditorApplication.Exit(0);
        }
    }
}