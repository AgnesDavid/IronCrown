using System.IO;
using IronCrown.Game;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 0 A.D. 单位 → 游戏 Prefab（2026-12-13 第五版：长枪兵 + 农民两个变体）。
    ///
    /// 以前是"运行时把 body.dae + 3 个 prop.dae 拼起来"，结果道具缩放只有 0.025、
    /// 头/盔/枪全错位（实测挂上去是个 9 毫米的头）。现在改由 Blender **离线**拼：
    /// `Tools/Blender/make_0ad_unit.py` 把 body + 头(+盔+枪) 合成一个带骨骼的网格、
    /// 4 段动画压成 Action，导出 `Assets/Art/Units0AD/<unit>.fbx`。
    /// 这个 builder 只负责"包 Prefab + 连 Animator"，不再碰几何。
    /// </summary>
    public static class ZeroAdUnitBuilder
    {
        private const string SrcDir = "Assets/Art/Units0AD";
        private const string OutDir = "Assets/Resources/Models/Units0AD";

        /// <summary>五个变体同一套骨架/两套骨架都走这里：步兵/农民/弓兵/剑兵是两足，骑兵是马+骑手。</summary>
        private static readonly string[] Units = { "spearman", "villager", "archer", "swordsman", "cavalry" };

        private static string _currentSrc;

        public static void Build()
        {
            Directory.CreateDirectory(OutDir);
            int ok = 0;

            // 先按**当前导入设置**重导一次 FBX：`ModelImportSettings` 里对 Units0AD 的几个开关
            // （importCameras / isReadable）只在导入时生效，Blender 刚覆盖过文件也不一定走新代码。
            // 不重导就可能把"带相机"的旧模型包进 Prefab —— 那个相机一生成就整屏清成天空色。
            for (int i = 0; i < Units.Length; i++)
            {
                string fbx = SrcDir + "/" + Units[i] + ".fbx";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(fbx) != null)
                    AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);
            }
            // 骑兵双骨架（2026-12-15）：马/骑手各一个 FBX + 各一个 Animator，
            // 骑手由 HdUnits 每帧对齐到马的 prop_rider 骨上。
            string hcav = SrcDir + "/cavalry_horse.fbx";
            string rcav = SrcDir + "/cavalry_rider.fbx";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(hcav) != null)
                AssetDatabase.ImportAsset(hcav, ImportAssetOptions.ForceUpdate);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(rcav) != null)
                AssetDatabase.ImportAsset(rcav, ImportAssetOptions.ForceUpdate);

            for (int i = 0; i < Units.Length; i++)
            {
                if (BuildOne(Units[i])) ok++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[0AD兵] 生成 " + ok + "/" + Units.Length + " 个 Prefab");
            EditorApplication.Exit(ok == Units.Length ? 0 : 1);
        }

        private static bool BuildOne(string unit)
        {
            if (unit == "cavalry"
                && AssetDatabase.LoadAssetAtPath<GameObject>(SrcDir + "/cavalry_horse.fbx") != null
                && AssetDatabase.LoadAssetAtPath<GameObject>(SrcDir + "/cavalry_rider.fbx") != null)
                return BuildCavalrySplit();

            _currentSrc = SrcDir + "/" + unit + ".fbx";
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(_currentSrc);
            if (src == null)
            {
                Debug.LogError("[0AD兵] 找不到 " + _currentSrc + "（先跑 Tools\\Blender\\make_0ad_unit.py）");
                return false;
            }
            string prefabName = char.ToUpper(unit[0]) + unit.Substring(1);

            var model = (GameObject)PrefabUtility.InstantiatePrefab(src);
            model.name = "model";

            // Blender 导出的 FBX 是 1:1 的（人高 3.85 单位），游戏里的兵统一到 HdUnits.TargetHeight。
            // 骑兵是连人带马，目标高度单独一档（2.6 m），按人高归一化会把人马压成一块。
            // 量身高必须用 HdUnits.MeasureHeight（顶点口径）：`sharedMesh.bounds` 对蒙皮模型不可靠
            // （KayKit 实测包围盒只有真实高度的 1/11）。烘进来的缩放和运行时算的必须是同一个数。
            float target = unit == "cavalry" ? HdUnits.TargetHeightCavalry : HdUnits.TargetHeight;
            float h = HdUnits.MeasureHeight(src);
            float k = h > 0.1f ? target / h : 1f;
            model.transform.localScale = Vector3.one * k;

            var root = new GameObject(prefabName);
            model.transform.SetParent(root.transform, false);

            var anim = model.GetComponent<Animator>();
            if (anim == null) anim = model.AddComponent<Animator>();

            // 2026-12-14：**必须有 Avatar**。控制器只能决定"播哪段"，把剪辑绑到骨骼上要靠 Avatar；
            // 没有 Avatar 时 Animator 一直在播、骨骼一动不动 —— 玩家看到的就是"兵在滑行"。
            var avatar = AvatarOf(_currentSrc);
            if (avatar != null) anim.avatar = avatar;

            var idleClip = Clip("idle_relax_01") ?? Clip("Idle");
            var walkClip = Clip("walk_relax") ?? Clip("Walk");
            var runClip = Clip("run_relax") ?? Clip("Run");
            var atkClip = unit == "archer"
                ? (Clip("attack_ranged") ?? Clip("attack_melee_04") ?? Clip("Attack"))
                : (Clip("attack_melee_04") ?? Clip("Attack"));
            var ctrl = BuildController(_currentSrc, OutDir + "/" + prefabName + ".controller", unit == "archer");

            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;

            var rs = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
                for (int m = 0; m < rs[i].sharedMaterials.Length; m++)
                {
                    var mat = rs[i].sharedMaterials[m];
                    if (mat != null) mat.enableInstancing = true;
                }

            PrefabUtility.SaveAsPrefabAsset(root, OutDir + "/" + prefabName + ".prefab");
            Object.DestroyImmediate(root);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(OutDir + "/" + prefabName + ".prefab");
            var smr = prefab != null ? prefab.GetComponentInChildren<SkinnedMeshRenderer>() : null;
            Debug.Log("[0AD兵] " + prefabName + "：网格 " + (smr != null ? smr.sharedMesh.vertexCount : 0)
                      + " 顶点，缩放 " + k.ToString("0.000")
                      + "（Idle=" + (idleClip != null) + " Run=" + (runClip != null)
                      + " Attack=" + (atkClip != null) + "）");
            return smr != null;
        }

        /// <summary>
        /// 2026-12-15：0 A.D. 骑兵拆成「马 + 骑手」两个 FBX、两个 Animator（骑手的骑乘动画
        /// idle/trot/gallop/attack 真的在播，不再像以前那样烘成静态坐姿）。骑手每帧由
        /// HdUnits.LateUpdate 对齐到马的 prop_rider 骨。
        /// </summary>
        private static bool BuildCavalrySplit()
        {
            string hsrc = SrcDir + "/cavalry_horse.fbx";
            string rsrc = SrcDir + "/cavalry_rider.fbx";
            var hAsset = AssetDatabase.LoadAssetAtPath<GameObject>(hsrc);
            var rAsset = AssetDatabase.LoadAssetAtPath<GameObject>(rsrc);
            if (hAsset == null || rAsset == null)
            {
                Debug.LogError("[0AD兵] 骑兵拆分 FBX 缺失 horse=" + (hAsset != null) + " rider=" + (rAsset != null));
                return false;
            }

            var root = new GameObject("Cavalry");
            var horse = (GameObject)PrefabUtility.InstantiatePrefab(hAsset);
            horse.name = "horse";
            horse.transform.SetParent(root.transform, false);
            var rider = (GameObject)PrefabUtility.InstantiatePrefab(rAsset);
            rider.name = "rider";
            rider.transform.SetParent(root.transform, false);

            float h = HdUnits.MeasureHeight(root);
            float target = HdUnits.TargetHeightCavalry;
            float k = h > 0.1f ? target / h : 1f;
            horse.transform.localScale = Vector3.one * k;
            rider.transform.localScale = Vector3.one * k;

            var hAnim = horse.GetComponent<Animator>();
            if (hAnim == null) hAnim = horse.AddComponent<Animator>();
            var ha = AvatarOf(hsrc);
            if (ha != null) hAnim.avatar = ha;
            hAnim.runtimeAnimatorController = BuildController(hsrc, OutDir + "/Cavalry_Horse.controller", false);
            hAnim.applyRootMotion = false;

            var rAnim = rider.GetComponent<Animator>();
            if (rAnim == null) rAnim = rider.AddComponent<Animator>();
            var ra = AvatarOf(rsrc);
            if (ra != null) rAnim.avatar = ra;
            rAnim.runtimeAnimatorController = BuildController(rsrc, OutDir + "/Cavalry_Rider.controller", false);
            rAnim.applyRootMotion = false;

            var rs = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
                for (int m = 0; m < rs[i].sharedMaterials.Length; m++)
                {
                    var mat = rs[i].sharedMaterials[m];
                    if (mat != null) mat.enableInstancing = true;
                }

            PrefabUtility.SaveAsPrefabAsset(root, OutDir + "/Cavalry.prefab");
            Object.DestroyImmediate(root);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(OutDir + "/Cavalry.prefab");
            Debug.Log("[0AD兵] Cavalry(split)：两套骨架/两个 Animator，马高 " + h.ToString("0.00")
                      + " × " + k.ToString("0.000") + " → " + target + " m");
            return prefab != null;
        }

        /// <summary>按 0 A.D. 的常用状态机（Idle/Walk/Run/Gather/Attack）建一个控制器。</summary>
        private static AnimatorController BuildController(string src, string path, bool ranged)
        {
            _currentSrc = src;
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Gather", AnimatorControllerParameterType.Bool);

            var sm = ctrl.layers[0].stateMachine;
            var idle = sm.AddState("Idle", new Vector3(200, 0, 0));
            var walk = sm.AddState("Walk", new Vector3(400, 0, 0));
            var run = sm.AddState("Run", new Vector3(600, 0, 0));
            var gather = sm.AddState("Gather", new Vector3(200, 160, 0));
            var atk = sm.AddState("Attack", new Vector3(200, 320, 0));

            var idleClip = Clip("idle_relax_01") ?? Clip("Idle");
            var walkClip = Clip("walk_relax") ?? Clip("Walk");
            var runClip = Clip("run_relax") ?? Clip("Run");
            var atkClip = ranged
                ? (Clip("attack_ranged") ?? Clip("attack_melee_04") ?? Clip("Attack"))
                : (Clip("attack_melee_04") ?? Clip("attack_melee_01") ?? Clip("Attack"));
            var gatherClip = Clip("gather_wood") ?? Clip("Gather");

            idle.motion = idleClip;
            walk.motion = walkClip;
            run.motion = runClip;
            gather.motion = gatherClip;
            atk.motion = atkClip;
            sm.defaultState = idle;

            LoopState(idle);
            LoopState(walk);
            LoopState(run);
            LoopState(gather);
            LoopState(atk);

            // 移动状态之间不做混合：起步/停步的 0.10 s 混合里，逻辑位置已经全速走，
            // 腿却还在从 Idle 慢慢摆出来 —— 短距离移动看起来就是"漂移"。
            // Animator.speed 已经按**实际位移**逐帧对齐；这里直接切入对应步态，脚速才对得上。
            Link(idle, walk, AnimatorConditionMode.Greater, 0.6f, "Speed", 0f);
            Link(walk, idle, AnimatorConditionMode.Less, 0.6f, "Speed", 0f);
            Link(walk, run, AnimatorConditionMode.Greater, 4.5f, "Speed", 0f);
            Link(run, walk, AnimatorConditionMode.Less, 4.5f, "Speed", 0f);
            Link(run, idle, AnimatorConditionMode.Less, 0.6f, "Speed", 0f);

            Link(idle, gather, AnimatorConditionMode.If, 0f, "Gather", 0.08f);
            Link(walk, gather, AnimatorConditionMode.If, 0f, "Gather", 0.08f);
            LinkFalse(gather, "Gather", idle, AnimatorConditionMode.Less, 0.6f, 0.10f);
            LinkFalse(gather, "Gather", walk, AnimatorConditionMode.Greater, 0.6f, 0.10f);

            Link(idle, atk, AnimatorConditionMode.If, 0f, "Attack", 0.06f);
            Link(walk, atk, AnimatorConditionMode.If, 0f, "Attack", 0.06f);
            Link(run, atk, AnimatorConditionMode.If, 0f, "Attack", 0.06f);
            LinkFalse(atk, "Attack", idle, AnimatorConditionMode.Less, 0.6f, 0.12f);
            LinkFalse(atk, "Attack", run, AnimatorConditionMode.Greater, 4.5f, 0.12f);
            var aWalk = atk.AddTransition(walk);
            aWalk.AddCondition(AnimatorConditionMode.IfNot, 0f, "Attack");
            aWalk.AddCondition(AnimatorConditionMode.Greater, 0.6f, "Speed");
            aWalk.AddCondition(AnimatorConditionMode.Less, 4.5f, "Speed");
            aWalk.hasExitTime = false; aWalk.duration = 0.12f;
            return ctrl;
        }

        /// <summary>让一个状态循环：播到 95% 时回到自己（剪辑本身 loopTime 关着也能循环）。</summary>
        private static void LoopState(AnimatorState state)
        {
            var t = state.AddTransition(state);
            t.hasExitTime = true;
            t.exitTime = 0.95f;
            t.duration = 0f;          // 不混合，直接重播
            t.canTransitionToSelf = true;
        }

        /// <summary>状态间连一条"某参数 比较 阈值"的转移（无退出时间，立刻切）。</summary>
        private static void Link(AnimatorState from, AnimatorState to, AnimatorConditionMode mode,
                                 float threshold, string param, float duration)
        {
            var t = from.AddTransition(to);
            t.AddCondition(mode, threshold, param);
            t.hasExitTime = false;
            t.duration = duration;
        }

        /// <summary>状态间连一条"布尔参数为假 + Speed 与阈值比较"的转移。</summary>
        private static void LinkFalse(AnimatorState from, string boolParam, AnimatorState to,
                                      AnimatorConditionMode speedMode, float speed, float duration)
        {
            var t = from.AddTransition(to);
            t.AddCondition(AnimatorConditionMode.IfNot, 0f, boolParam);
            t.AddCondition(speedMode, speed, "Speed");
            t.hasExitTime = false;
            t.duration = duration;
        }

        /// <summary>FBX 里自带的 Avatar（Generic 动画必需）。没有它 Animator 只会空转，骨骼不动。</summary>
        private static Avatar AvatarOf(string fbxPath)
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < all.Length; i++)
            {
                var a = all[i] as Avatar;
                if (a != null) return a;
            }
            return null;
        }

        private static AnimationClip Clip(string name)
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(_currentSrc);
            for (int i = 0; i < all.Length; i++)
            {
                var c = all[i] as AnimationClip;
                if (c != null && c.name == name) return c;
            }
            // FBX 导入后剪辑名可能带 "Armature|Armature|Idle" 这类前缀，按后缀再试一次
            for (int i = 0; i < all.Length; i++)
            {
                var c = all[i] as AnimationClip;
                if (c != null && (c.name.EndsWith("|" + name) || c.name.EndsWith(name)))
                    return c;
            }
            // 名字带后缀（run_relax.001）时退一步按前缀找
            for (int i = 0; i < all.Length; i++)
            {
                var c = all[i] as AnimationClip;
                if (c != null && c.name.StartsWith(name)) return c;
            }
            return null;
        }
    }
}
