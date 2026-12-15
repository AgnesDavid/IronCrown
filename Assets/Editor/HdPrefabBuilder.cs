using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 用 Mixamo 的 9 个动作拼一个**样板兵 Prefab**（2026-12-13）。
    ///
    /// 输入：`Assets/Art/UnitsHD/soldier_*.fbx`（每个文件一个动作）。
    /// 输出：`Assets/Resources/Models/UnitsHD/soldier.prefab` +
    ///       `.../Soldier.controller`（Animator 四态：Idle / Run / Attack / Death）。
    ///
    /// 为什么用代码生成而不是手拖：这个工程没有 GUI 会话，Prefab 和 AnimatorController
    /// 都必须在批处理里可复现；而且动作文件换一套（比如玩家又下了几个）只要重跑一次。
    /// </summary>
    public static class HdPrefabBuilder
    {
        private const string SrcDir = "Assets/Art/UnitsHD";
        private const string OutDir = "Assets/Resources/Models/UnitsHD";
        private const string PrefabPath = OutDir + "/soldier.prefab";
        private const string CtrlPath = OutDir + "/Soldier.controller";

        public static void Build()
        {
            Directory.CreateDirectory(OutDir);

            // 1) 收集每个动作的剪辑
            AnimationClip idle = LoadClip("soldier_idle"), run = LoadClip("soldier_run");
            AnimationClip atk1 = LoadClip("soldier_attack1"), atk2 = LoadClip("soldier_attack2");
            AnimationClip death = LoadClip("soldier_death");

            if (idle == null)
            {
                Debug.LogError("[高清] 找不到 soldier_idle.fbx 的动画剪辑");
                EditorApplication.Exit(1);
                return;
            }

            // 2) 控制器
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(CtrlPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Attack2", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Die", AnimatorControllerParameterType.Trigger);

            var sm = ctrl.layers[0].stateMachine;
            var sIdle = sm.AddState("Idle", new Vector3(200, 0, 0));
            sIdle.motion = idle;
            var sRun = sm.AddState("Run", new Vector3(400, 0, 0));
            sRun.motion = run != null ? run : idle;
            var sAtk = sm.AddState("Attack", new Vector3(200, 120, 0));
            sAtk.motion = atk1 != null ? atk1 : idle;
            var sAtk2 = sm.AddState("Attack2", new Vector3(200, 240, 0));
            sAtk2.motion = atk2 != null ? atk2 : idle;
            var sDie = sm.AddState("Death", new Vector3(200, 360, 0));
            sDie.motion = death != null ? death : idle;

            sm.defaultState = sIdle;

            // Idle <-> Run：Speed 阈值
            var toRun = sIdle.AddTransition(sRun);
            toRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            toRun.hasExitTime = false;
            toRun.duration = 0.12f;
            var toIdle = sRun.AddTransition(sIdle);
            toIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");
            toIdle.hasExitTime = false;
            toIdle.duration = 0.12f;

            // 攻击/死亡：从 Idle/Run 进，播完回 Idle（Death 不回）
            Link(sIdle, sAtk, "Attack"); Link(sRun, sAtk, "Attack");
            Link(sIdle, sAtk2, "Attack2"); Link(sRun, sAtk2, "Attack2");
            Link(sIdle, sDie, "Die"); Link(sRun, sDie, "Die");
            Back(sAtk, sIdle); Back(sAtk2, sIdle);

            // 3) 模型实例
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(SrcDir + "/soldier_idle.fbx");
            if (src == null)
            {
                Debug.LogError("[高清] 找不到 soldier_idle.fbx");
                EditorApplication.Exit(1);
                return;
            }

            var root = (GameObject)Object.Instantiate(src);
            root.name = "soldier";
            var anim = root.GetComponent<Animator>();
            if (anim == null) anim = root.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;

            // 2026-12-13：团结 1.9 的 ModelImporter 不把 Mixamo 的内嵌 PNG 导出来
            // （材质一直是纯白、无贴图 → 玩家看到的"白模"）。这里直接从 fbx 二进制里
            // 抽出第一张 PNG 存成贴图，再建一个 Standard 材质贴到所有 SkinnedMeshRenderer 上。
            string texPath = OutDir + "/knight.png";
            if (!File.Exists(texPath)) ExtractFirstPng(SrcDir + "/soldier_idle.fbx", texPath);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex != null)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(OutDir + "/soldier_mat.mat");
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Standard")) { name = "soldier_mat" };
                    AssetDatabase.CreateAsset(mat, OutDir + "/soldier_mat.mat");
                }
                mat.mainTexture = tex;
                mat.color = Color.white;
                mat.SetFloat("_Glossiness", 0.25f);
                EditorUtility.SetDirty(mat);
                var smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < smrs.Length; i++)
                {
                    var mats = new Material[smrs[i].sharedMaterials.Length];
                    for (int m = 0; m < mats.Length; m++) mats[m] = mat;
                    smrs[i].sharedMaterials = mats;
                }
                Debug.Log("[高清] 贴图已抽出：" + texPath + "（" + tex.width + "×" + tex.height + "）");
            }

            // 队伍色遮罩先不做（双材质要改 FBX 材质），这里只保证 Prefab 可用
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);

            Debug.Log("[高清] 样板兵 Prefab 已生成：" + PrefabPath
                      + "（Idle/Run/Attack/Attack2/Death，剪辑 "
                      + (idle != null ? 1 : 0) + (run != null ? 1 : 0) + (atk1 != null ? 1 : 0)
                      + (atk2 != null ? 1 : 0) + (death != null ? 1 : 0) + "/5）");
            EditorApplication.Exit(0);
        }

        /// <summary>从 fbx 二进制里抽出第一张内嵌 PNG（Mixamo 的贴图就在里面）。</summary>
        private static void ExtractFirstPng(string fbx, string outPath)
        {
            if (!File.Exists(fbx)) return;
            var bytes = File.ReadAllBytes(fbx);
            int start = -1;
            for (int i = 0; i < bytes.Length - 8; i++)
            {
                if (bytes[i] == 0x89 && bytes[i + 1] == 0x50 && bytes[i + 2] == 0x4E && bytes[i + 3] == 0x47)
                { start = i; break; }
            }
            if (start < 0) { Debug.LogWarning("[高清] fbx 里没找到 PNG"); return; }

            // IEND 结束块：49 45 4E 44 AE 42 60 82
            int end = -1;
            for (int i = start; i < bytes.Length - 8; i++)
            {
                if (bytes[i] == 0x49 && bytes[i + 1] == 0x45 && bytes[i + 2] == 0x4E && bytes[i + 3] == 0x44
                    && bytes[i + 4] == 0xAE && bytes[i + 5] == 0x42 && bytes[i + 6] == 0x60 && bytes[i + 7] == 0x82)
                { end = i + 8; break; }
            }
            if (end <= start) { Debug.LogWarning("[高清] PNG 没有 IEND"); return; }

            var png = new byte[end - start];
            System.Array.Copy(bytes, start, png, 0, png.Length);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
            File.WriteAllBytes(outPath, png);
        }

        private static AnimationClip LoadClip(string file)
        {
            string path = SrcDir + "/" + file + ".fbx";
            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            for (int i = 0; i < assets.Length; i++)
                if (assets[i] is AnimationClip && !((AnimationClip)assets[i]).name.StartsWith("__preview__"))
                    return (AnimationClip)assets[i];
            return null;
        }

        private static void Link(AnimatorState from, AnimatorState to, string trigger)
        {
            var t = from.AddTransition(to);
            t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            t.hasExitTime = false;
            t.duration = 0.08f;
        }

        private static void Back(AnimatorState from, AnimatorState to)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = 1f;
            t.duration = 0.1f;
        }
    }
}