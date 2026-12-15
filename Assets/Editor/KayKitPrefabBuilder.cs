using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// KayKit Adventurers（CC0）→ 游戏 Prefab（2026-12-13）。
    ///
    /// 五个职业共用同一套 41 骨骼 / 76 剪辑，所以这里只做三件事：
    ///   1. 把 glb 实例化成 Prefab；
    ///   2. 用同名 png 建 Standard 材质；
    ///   3. 从 76 个剪辑里挑 Idle / Walk / Run / Attack / Death 建 Animator。
    /// 输出到 Resources/Models/UnitsKayKit/&lt;Class&gt;.prefab。
    /// </summary>
    public static class KayKitPrefabBuilder
    {
        private const string SrcDir = "Assets/Art/Samples/KayKitAdventurers";
        private const string OutDir = "Assets/Resources/Models/UnitsKayKit";

        private static readonly string[] Classes =
        {
            "knight", "barbarian", "mage", "rogue", "rogue_hooded",
        };

        public static void Build()
        {
            Directory.CreateDirectory(OutDir);
            int ok = 0;

            for (int i = 0; i < Classes.Length; i++)
            {
                string cls = Classes[i];
                string glbPath = SrcDir + "/" + cls + ".glb";
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
                if (src == null) { Debug.LogWarning("[KayKit] 导入失败 " + glbPath); continue; }

                var root = (GameObject)Object.Instantiate(src);
                root.name = cls;

                // 材质：glb 自带材质可能没贴图，这里显式贴同名 png
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SrcDir + "/" + cls + ".png");
                if (tex != null)
                {
                    // 2026-12-13：材质必须存成**资源**再引用。直接 new Material 塞进 Prefab，
                    // 打包后 shader 会被剥离，游戏里就是一片洋红（玩家截图）。
                    string matDir = OutDir + "/Materials";
                    Directory.CreateDirectory(matDir);
                    string matPath = matDir + "/" + cls + "_mat.mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null)
                    {
                        mat = new Material(Shader.Find("Standard"));
                        AssetDatabase.CreateAsset(mat, matPath);
                    }
                    mat.shader = Shader.Find("Standard");
                    mat.mainTexture = tex;
                    mat.SetFloat("_Glossiness", 0.2f);
                    EditorUtility.SetDirty(mat);
                    var rs = root.GetComponentsInChildren<Renderer>(true);
                    for (int r = 0; r < rs.Length; r++)
                    {
                        var mats = new Material[rs[r].sharedMaterials.Length];
                        for (int m = 0; m < mats.Length; m++) mats[m] = mat;
                        rs[r].sharedMaterials = mats;
                    }
                }

                // 剪辑：按关键字挑（KayKit 命名是 Idle / Walking_A / Running_A / 1H_Melee_Attack_* / Death_A）
                AnimationClip idle = Pick(glbPath, "Idle");
                AnimationClip walk = Pick(glbPath, "Walking");
                AnimationClip run = Pick(glbPath, "Running");
                AnimationClip attack = Pick(glbPath, "1H_Melee_Attack_Chop");
                AnimationClip death = Pick(glbPath, "Death");
                if (walk == null) walk = run;
                if (run == null) run = walk;

                string ctrlPath = OutDir + "/" + cls + ".controller";
                var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
                ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
                ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
                ctrl.AddParameter("Die", AnimatorControllerParameterType.Trigger);

                var sm = ctrl.layers[0].stateMachine;
                var sIdle = sm.AddState("Idle", new Vector3(200, 0, 0)); sIdle.motion = idle != null ? idle : attack;
                var sWalk = sm.AddState("Walk", new Vector3(400, 0, 0)); sWalk.motion = walk;
                var sRun = sm.AddState("Run", new Vector3(400, 120, 0)); sRun.motion = run;
                var sAtk = sm.AddState("Attack", new Vector3(200, 240, 0)); sAtk.motion = attack;
                var sDie = sm.AddState("Death", new Vector3(200, 360, 0)); sDie.motion = death != null ? death : attack;
                sm.defaultState = sIdle;

                var toRun = sIdle.AddTransition(sRun);
                toRun.AddCondition(AnimatorConditionMode.Greater, 5f, "Speed");
                toRun.hasExitTime = false; toRun.duration = 0.1f;
                var toWalk = sIdle.AddTransition(sWalk);
                toWalk.AddCondition(AnimatorConditionMode.Greater, 0.2f, "Speed");
                toWalk.hasExitTime = false; toWalk.duration = 0.1f;
                var toIdle = sRun.AddTransition(sIdle);
                toIdle.AddCondition(AnimatorConditionMode.Less, 0.2f, "Speed");
                toIdle.hasExitTime = false; toIdle.duration = 0.1f;
                var a1 = sIdle.AddTransition(sAtk);
                a1.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                a1.hasExitTime = false; a1.duration = 0.06f;
                var a2 = sRun.AddTransition(sAtk);
                a2.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                a2.hasExitTime = false; a2.duration = 0.06f;
                var back = sAtk.AddTransition(sIdle);
                back.hasExitTime = true; back.exitTime = 1f; back.duration = 0.1f;
                var d1 = sIdle.AddTransition(sDie);
                d1.AddCondition(AnimatorConditionMode.If, 0f, "Die");
                d1.hasExitTime = false; d1.duration = 0.1f;

                var anim = root.GetComponent<Animator>();
                if (anim == null) anim = root.AddComponent<Animator>();
                // 和 0 A.D. 的 builder 一样：控制器只决定播哪段，把剪辑绑到骨骼上要靠 Avatar。
                // 少了它 Animator 一直空转、骨头一动不动，玩家看到的是"兵在滑行"（2026-12-14）。
                if (anim.avatar == null)
                {
                    var sub = AssetDatabase.LoadAllAssetsAtPath(glbPath);
                    for (int ai = 0; ai < sub.Length; ai++)
                    {
                        var av = sub[ai] as Avatar;
                        if (av != null) { anim.avatar = av; break; }
                    }
                }
                anim.runtimeAnimatorController = ctrl;
                anim.applyRootMotion = false;

                PrefabUtility.SaveAsPrefabAsset(root, OutDir + "/" + cls + ".prefab");
                Object.DestroyImmediate(root);

                Debug.Log("[KayKit] " + cls + "：面数材质贴图 " + (tex != null)
                          + "，剪辑 Idle=" + (idle != null) + " Walk=" + (walk != null)
                          + " Run=" + (run != null) + " Attack=" + (attack != null) + " Death=" + (death != null));
                ok++;
            }

            Debug.Log("[KayKit] 生成 " + ok + "/5 个 Prefab");
            EditorApplication.Exit(ok > 0 ? 0 : 1);
        }

        private static AnimationClip Pick(string glb, string keyword)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(glb);
            for (int i = 0; i < assets.Length; i++)
            {
                var c = assets[i] as AnimationClip;
                if (c == null || c.name.StartsWith("__preview__")) continue;
                if (c.name.IndexOf(keyword, System.StringComparison.OrdinalIgnoreCase) >= 0) return c;
            }
            return null;
        }
    }
}