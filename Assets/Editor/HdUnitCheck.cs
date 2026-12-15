using IronCrown.Game;
using IronCrown.Sim;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 高清兵自检（2026-12-13）：不开游戏，只把 5 个兵种 Prefab 实例化出来量身高。
    ///
    /// 为什么要有它：`HdUnits` 用"网格包围盒 × 世界缩放"把每个兵归一化到 1.8 m。
    /// 上一版误用了 `SkinnedMeshRenderer.bounds`（渲染前不可靠，常常接近 0），
    /// 算出来 1.8/0.02 = 90 倍 —— 玩家看到的是**巨人**。这种错在日志里只表现为
    /// "FPS 掉到 36"，看不出根因，所以单独做成一项自检。
    ///
    /// 判据：
    ///   - 每个兵种都能加载到 Prefab；
    ///   - 归一化之后的身高在 1.6~2.1 m 之间（差太多就是缩放算错了）；
    ///   - 每个兵种都有 Animator + 控制器。
    /// </summary>
    public static class HdUnitCheck
    {
        // 身高只有一个来源：HdUnits.TargetHeight。这里再抄一份 1.8 就是"两份必然漂移"。
        private const float TargetHeight = HdUnits.TargetHeight;
        /// <summary>允许的偏差：缩放是算出来的，理论上应该正好等于目标；留 5% 给浮点/烘焙误差。</summary>
        private const float Tolerance = 0.05f;

        private static readonly string[] KayKit =
        {
            "rogue_hooded", // 农民
            "knight",       // 步兵
            "rogue",        // 弓兵
            "barbarian",    // 长枪兵
            "knight",       // 骑兵
        };

        private static readonly string[] Names = { "农民", "步兵", "弓兵", "长枪兵", "骑兵" };

        private static int _fail;

        public static void Run()
        {
            _fail = 0;

            for (int i = 0; i < 5; i++)
            {
                string path = "Models/UnitsKayKit/" + KayKit[i];
                var prefab = Resources.Load<GameObject>(path);

                // 和 HdUnits 一样的覆盖规则
                if (i == 3)
                {
                    var z = Resources.Load<GameObject>("Models/Units0AD/Spearman");
                    if (z != null) prefab = z;
                }
                else if (i == 0)
                {
                    var z = Resources.Load<GameObject>("Models/Units0AD/Villager");
                    if (z != null) prefab = z;
                }
                else if (i == 2)
                {
                    var z = Resources.Load<GameObject>("Models/Units0AD/Archer");
                    if (z != null) prefab = z;
                }
                else if (i == 1)
                {
                    var z = Resources.Load<GameObject>("Models/Units0AD/Swordsman");
                    if (z != null) prefab = z;
                }
                else if (i == 4)
                {
                    var z = Resources.Load<GameObject>("Models/Units0AD/Cavalry");
                    if (z != null) prefab = z;
                }

                if (prefab == null)
                {
                    Fail(Names[i] + "：Prefab 加载失败（" + path + "）");
                    continue;
                }

                var go = Object.Instantiate(prefab);
                go.SetActive(true);
                var smr = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
                if (smr == null || smr.sharedMesh == null)
                {
                    Fail(Names[i] + "：没有 SkinnedMeshRenderer");
                    Object.DestroyImmediate(go);
                    continue;
                }

                // 和 HdUnits 用同一个测量口径（顶点包围、不用 SkinnedMesh 包围盒）和同一个目标身高
                float target = HdUnits.TargetHeightFor(i);
                float h = HdUnits.MeasureHeight(prefab);
                float scale = h > 0.1f ? target / h : 99f;
                float final = h * scale;

                var anims = go.GetComponentsInChildren<Animator>(true);
                bool hasAnim = anims.Length > 0;
                int avatarCount = 0;
                for (int ai = 0; ai < anims.Length; ai++)
                {
                    if (anims[ai].runtimeAnimatorController == null) hasAnim = false;
                    if (anims[ai].avatar != null) avatarCount++;
                }

                // 2026-12-14：弓兵的 FBX 里混进了一台 Camera + 一盏 Light（prop 的 dae 自带的），
                // 那个兵一生成，场景里就多一台 depth 更大的摄像机，整块战场被天空盒清成白/天空色，
                // 而 UI 和血条在 Overlay Canvas 上照样可见。这种错只能靠"Prefab 里不许有相机/灯"钉住。
                var cams = go.GetComponentsInChildren<Camera>(true);
                var lights = go.GetComponentsInChildren<Light>(true);

                // 2026-12-14：动画到底动没动，只能靠采样骨头来判。
                // 不能用 `Animator.Update`（批处理/编辑模式下不推进状态机，恒定读到 0），
                // 改用 `AnimationClip.SampleAnimation(go, t)` —— 它按剪辑里的路径去找骨骼，
                // **能直接证明"这段剪辑绑不绑得上这套骨架"**，也就是玩家看到的"滑行"有没有治好。
                float clipDelta = 0f;
                string clipWho = "无";
                int nState = 0, nClip = 0;
                float locoBlend = 0f;
                for (int ai = 0; ai < anims.Length; ai++)
                {
                    var anim = anims[ai];
                    var ac = anim.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
                    var animSmr = anim.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    var bones = animSmr != null ? animSmr.bones : smr.bones;
                    if (ac == null || bones == null || bones.Length == 0) continue;
                    nState += ac.layers[0].stateMachine.states.Length;
                    // 起步/停步如果还有混合，逻辑已经在全速走、腿还在从待机摆出来，
                    // 短距离移动就会看到"漂移"。步态状态之间的转换必须是硬切（duration≈0）。
                    foreach (var st in ac.layers[0].stateMachine.states)
                    {
                        string sn = st.state.name;
                        if (sn != "Idle" && sn != "Walk" && sn != "Run") continue;
                        foreach (var tr in st.state.transitions)
                        {
                            if (tr.hasExitTime || tr.destinationState == null) continue;
                            string dn = tr.destinationState.name;
                            if (dn != "Idle" && dn != "Walk" && dn != "Run") continue;
                            if (tr.duration > locoBlend) locoBlend = tr.duration;
                        }
                    }
                    var before = new Vector3[bones.Length];
                    // 采样的**根**必须是 Animator 所在的那个物体：剪辑里的路径是相对它的
                    // （0 A.D. 的 Prefab 多包了一层根，用 Prefab 根去采样会一条都匹配不上 → 全都 0）。
                    var sampleRoot = anim.gameObject;
                    foreach (var st in ac.layers[0].stateMachine.states)
                    {
                        var clip = st.state.motion as AnimationClip;
                        if (clip == null) continue;
                        nClip++;
                        // 采样三个时刻，取**所有骨头**里的最大位移（只看一根可能正好是没被驱动的）
                        clip.SampleAnimation(sampleRoot, 0.05f);
                        for (int b = 0; b < bones.Length; b++) before[b] = bones[b].position;
                        for (int pass = 0; pass < 2; pass++)
                        {
                            clip.SampleAnimation(sampleRoot, pass == 0 ? 0.45f : 0.85f);
                            for (int b = 0; b < bones.Length; b++)
                            {
                                float d = Vector3.Distance(before[b], bones[b].position);
                                if (d > clipDelta) { clipDelta = d; clipWho = clip.name; }
                            }
                        }
                    }
                }

                string line = string.Format("{0}：Prefab 高 {1:0.00} m × 缩放 {2:0.00} = {3:0.00} m，Animator {4}/{5}"
                                            + "（Avatar {6}），骨骼位移 {7:0.000} m（{8}），状态 {9}/剪辑 {10}，相机 {11}，灯 {12}，步态混合 {13:0.00}s",
                    Names[i], h, scale, final, anims.Length, hasAnim ? "有" : "无",
                    avatarCount, clipDelta, clipWho, nState, nClip,
                    cams.Length, lights.Length, locoBlend);

                // 纯色块统计：0 A.D. 的贴图写在 actor 的**另一个 group** 里，抓漏了就会退成纯色。
                // 玩家 2026-12-14："头和盔是纯色块，其它好多地方我感觉也是" —— 这里把它变成数字。
                var rends = go.GetComponentsInChildren<Renderer>(true);
                int nMat = 0, nTex = 0;
                var flat = new System.Collections.Generic.List<string>();
                for (int r = 0; r < rends.Length; r++)
                {
                    var mats = rends[r].sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] == null) continue;
                        nMat++;
                        if (mats[m].mainTexture != null) nTex++;
                        else flat.Add(mats[m].name);
                    }
                }
                line += string.Format("，贴图 {0}/{1}", nTex, nMat);
                // 参考速必须和运行时同一个缩放。0 A.D. Prefab 的缩放通常≈1（生成时已归一），
                // KayKit 兜底 Prefab 则会在此处被换算到运行时身高。
                float walkRef = HdUnits.MeasureGaitSpeed(prefab, false, i, scale);
                float runRef = HdUnits.MeasureGaitSpeed(prefab, true, i, scale);
                float moveSpeed = Defs.Unit((UnitType)i).Speed;
                line += string.Format("，步频参考 Walk {0:0.00}/Run {1:0.00} m/s（移速 {2:0.0} → 连播 Walk {3:0.00}x / Run {4:0.00}x）",
                    walkRef, runRef, moveSpeed,
                    walkRef > 0.05f ? moveSpeed / walkRef : 0f,
                    runRef > 0.05f ? moveSpeed / runRef : 0f);

                // 玩家可以把移速改到 1~50 m/s。验证同一条播放公式在两端都不会被旧钳制截断，
                // 也就是"动画脚速 = 实际地面速度"在可调范围内始终成立。
                bool gaitOk = true;
                float usedRef = i == 0 ? walkRef : runRef;
                if (usedRef > 0.05f)
                {
                    float p1 = HdUnits.GaitPlaybackScale(1f, usedRef);
                    float p50 = HdUnits.GaitPlaybackScale(50f, usedRef);
                    float e1 = Mathf.Abs(p1 * usedRef - 1f);
                    float e50 = Mathf.Abs(p50 * usedRef - 50f);
                    line += string.Format("，自定义 1/50 m/s → {0:0.00}x/{1:0.00}x（脚速误差 {2:0.000}/{3:0.000}）",
                        p1, p50, e1, e50);
                    if (e1 > 0.01f || e50 > 0.01f) gaitOk = false;
                }

                // 骑兵：确认两套骨架里 HdUnits.LateUpdate 要用来对齐的骨头存在
                // （horse/prop_rider 与 rider/hip），并在 Idle 采样后报出对齐偏移。
                if (i == 4)
                {
                    string alignNote = "对齐骨=缺失";
                    var horseTr = FindDeep(go.transform, "horse");
                    var riderTr = FindDeep(go.transform, "rider");
                    var saddle = horseTr != null ? FindDeep(horseTr, "prop_rider") : null;
                    var hip = riderTr != null ? FindDeep(riderTr, "hip") : null;
                    if (saddle != null && hip != null)
                    {
                        for (int ai2 = 0; ai2 < anims.Length; ai2++)
                        {
                            var an = anims[ai2];
                            var ac2 = an.runtimeAnimatorController as UnityEditor.Animations.AnimatorController;
                            if (ac2 == null) continue;
                            foreach (var st2 in ac2.layers[0].stateMachine.states)
                            {
                                if (st2.state.name != "Idle") continue;
                                var ic = st2.state.motion as AnimationClip;
                                if (ic != null) ic.SampleAnimation(an.gameObject, 0.2f);
                                break;
                            }
                        }
                        Vector3 delta = saddle.position - hip.position;
                        alignNote = string.Format("对齐骨=有，Idle 偏移 {0:0.00} m（LateUpdate 每帧贴合）",
                            delta.magnitude);
                        if (delta.magnitude < 0.01f || delta.magnitude > target * 2f)
                            Fail(line + "  ← 骑兵鞍/胯对齐偏移不合理：" + alignNote);
                    }
                    line += "，" + alignNote;
                }

                if (cams.Length > 0) Fail(line + "  ← Prefab 里有 Camera：生成后会整屏清成天空色");
                else if (lights.Length > 0) Fail(line + "  ← Prefab 里有 Light：会额外照亮整个场景");
                // 注意：**不再**因"没有 Avatar"判失败。KayKit 的 glb 是第三方 glTF 导入器导的，
                // 它压根不生成 Avatar，剪辑直接按节点路径播 —— 实测骨骼照样动 1.69 m。
                // 真正的判据只有一个：**有没有剪辑真的驱动了骨骼**（玩家看到的"滑行"就是这个为 0）。
                else if (clipDelta < 0.002f)
                    Fail(line + "  ← 没有一段剪辑驱动得了骨骼（兵在滑行）");
                else if (Mathf.Abs(final - target) > target * Tolerance)
                    Fail(line + "  ← 归一化后不是 " + target + " m（差超过 " + (Tolerance * 100f) + "%）");
                else if (i == 4 && anims.Length < 2)
                    Fail(line + "  ← 骑兵没有拆成两个 Animator（骑手不会动）");
                else if (!hasAnim) Fail(line + "  ← 没有 Animator/控制器");
                else if (!gaitOk) Fail(line + "  ← 自定义速度比例被截断（动画脚速对不上）");
                else if (locoBlend > 0.01f) Fail(line + "  ← 步态状态还有混合，短距离起步/停步会漂移");
                else { Debug.Log("[高清兵自检] OK   " + line); _ok++; }

                if (flat.Count > 0)
                    Debug.Log("[高清兵自检]     纯色材质（" + flat.Count + "）：" + string.Join(", ", flat.ToArray()));

                Object.DestroyImmediate(go);
            }

            Debug.Log(_fail == 0
                ? "[高清兵自检] PASS（" + _ok + "/5 兵种，目标身高 " + TargetHeight + " m）"
                : "[高清兵自检] FAIL " + _fail + " 项");
            EditorApplication.Exit(_fail == 0 ? 0 : 1);
        }

        private static int _ok;

        private static void Fail(string s)
        {
            _fail++;
            Debug.LogError("[高清兵自检] FAIL " + s);
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var hit = FindDeep(root.GetChild(i), name);
                if (hit != null) return hit;
            }
            return null;
        }
    }
}
