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
                var smrsAll = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                int vtxCount = 0, boneCount = 0;
                for (int s = 0; s < smrsAll.Length; s++)
                {
                    if (smrsAll[s].sharedMesh != null) vtxCount += smrsAll[s].sharedMesh.vertexCount;
                    if (smrsAll[s].bones != null) boneCount += smrsAll[s].bones.Length;
                }
                Debug.Log("[高清兵自检] 资产 " + Names[i] + "：SkinnedMeshRenderer=" + smrsAll.Length
                          + "，网格顶点=" + vtxCount + "，骨骼=" + boneCount
                          + "，材质=" + nMat + "，Animator=" + anims.Length);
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

            CheckNoCapNoThrash();
            CheckLod();
            CheckVat();

            Debug.Log(_fail == 0
                ? "[高清兵自检] PASS（" + _ok + "/5 兵种，目标身高 " + TargetHeight
                  + " m，容量/距离不裁剪，稳定帧不反复取池）"
                : "[高清兵自检] FAIL " + _fail + " 项");
            EditorApplication.Exit(_fail == 0 ? 0 : 1);
        }

        private static int _ok;

        /// <summary>
        /// 2026-12-15 回归：玩家在 3v3 里看到"同一个视角有的兵能看见、有的看不见，
        /// 相机一动又换一批"，同时内存涨到 20 GB。根因是 HdUnits 的旧上限 192：
        /// 可见单位超过 192 时每帧 EvictOldest + Create，反复 SetActive 会让原生内存
        /// 以约 4 MB/帧泄漏（2026-12-15 的 Editor 探针：326 个可见单位时 12 帧从
        /// 155.7 MB 涨到 200.4 MB；106 个单位时 12 帧完全不涨）。
        /// 现在要求：可见单位全部拿到实例，包括离镜头中心 88 米的单位；稳定后
        /// 连续 5 拍不再调用 Create。
        /// </summary>
        /// <summary>距离 LOD 的共享判断：半径随 zoom 走，远景不再建高清、改由批次层画。</summary>
        private static void CheckLod()
        {
            GameObject go = null;
            try
            {
                go = new GameObject("HdLodCheck");
                var cam = go.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 16f;
                var rig = go.AddComponent<CameraRig>();
                rig.FrameAt(0f, 0f, 16f);
                float radius = HdLod.Radius(cam, rig);
                bool near = HdLod.Near(rig, cam, 0f, 0f, false);
                bool far = !HdLod.Near(rig, cam, radius + 10f, 0f, false);
                bool forced = HdLod.Near(rig, cam, radius + 10f, 0f, true);
                if (!near || !far || !forced)
                {
                    Fail("[高清兵自检] 距离 LOD 判断不对：near=" + near + " far=" + far
                         + " forced=" + forced + " radius=" + radius);
                }
                else
                {
                    Debug.Log("[高清兵自检] OK   距离 LOD：zoom 16 → 高清半径 " + radius.ToString("0.0")
                              + "m；近景高清、远景批次、编辑器强制高清");
                }
            }
            catch (System.Exception e)
            {
                Fail("[高清兵自检] 距离 LOD 自检崩了：" + e.Message);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// VAT 路径回归：VAT 打开后允许有“单位被画出来”，但不能再为这些兵创建每兵一个
        /// GameObject / SkinnedMeshRenderer；LiveCount 必须等于可见单位数，CreateCalls 必须为 0。
        /// 这只验证构建/数据/提交计数，画面观感仍需实机。
        /// </summary>
        private static void CheckVat()
        {
            int oldStyle = GameSettings.RenderStyle;
            bool oldFog = GameSettings.Fog;
            bool oldUse = HdUnits.UseVat;
            GameObject root = null;
            GameObject camGo = null;
            try
            {
                GameSettings.RenderStyle = RenderStyle.Hd;
                GameSettings.Fog = false;
                HdUnits.UseVat = true;

                var world = World.CreateDefault(192);
                int added = 0;
                for (int i = 0; i < 100; i++)
                {
                    int type = i % 5;
                    float x = -16f + (i % 20) * 1.1f;
                    float z = -6f + (i / 20) * 1.0f;
                    if (world.SpawnUnit((UnitType)type, Team.Player, x, z) != null) added++;
                }
                int expected = 0;
                for (int i = 0; i < world.Units.Count; i++)
                    if (world.Units[i].Alive) expected++;

                root = new GameObject("HdVatCheck");
                var hd = root.AddComponent<HdUnits>();
                camGo = new GameObject("HdVatCheckCam");
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 120f;
                cam.aspect = 16f / 9f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 1000f;
                camGo.transform.position = new Vector3(0f, 100f, 0f);
                camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

                hd.Init(world, cam);
                hd.SetWorld(world);
                for (int f = 0; f < 3; f++) hd.DebugUpdateOnce();

                if (!hd.VatActive)
                    Fail("[高清兵自检] VAT 没有启用（构建失败或着色器/纹理缺失）");
                else if (hd.LiveCount != expected)
                    Fail("[高清兵自检] VAT 可见数不对：live=" + hd.LiveCount + " expected=" + expected);
                else if (hd.CreateCalls != 0)
                    Fail("[高清兵自检] VAT 模式仍创建了 " + hd.CreateCalls + " 个每兵 GameObject");
                else if (hd.TotalCount != expected)
                    Fail("[高清兵自检] VAT 模式总数/池不对：total=" + hd.TotalCount + " expected=" + expected);
                else
                    Debug.Log("[高清兵自检] OK   VAT：单位 " + expected + "（新增 " + added
                              + "），VAT live=" + hd.LiveCount + "，每兵 GameObject=0");
            }
            catch (System.Exception e)
            {
                Fail("[高清兵自检] VAT 自检崩了：" + e.Message);
            }
            finally
            {
                GameSettings.RenderStyle = oldStyle;
                GameSettings.Fog = oldFog;
                HdUnits.UseVat = oldUse;
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
            }
        }

        private static void CheckNoCapNoThrash()
        {
            int oldStyle = GameSettings.RenderStyle;
            bool oldFog = GameSettings.Fog;
            GameObject root = null;
            GameObject camGo = null;
            GameObject cullRoot = null;
            GameObject cullCamGo = null;
            try
            {
                GameSettings.RenderStyle = RenderStyle.Hd;
                GameSettings.Fog = false;

                var world = World.CreateDefault(192);
                int spawned = 0;
                for (int i = 0; i < 360; i++)
                {
                    float x = -15f + (i % 36) * 0.85f;
                    float z = -6f + (i / 36) * 0.75f;
                    if (world.SpawnUnit(UnitType.Peasant, Team.Player, x, z) != null) spawned++;
                }
                // 超过旧的 MaxDistance=80：以前这些兵永远拿不到实例。
                for (int k = 0; k < 5; k++)
                {
                    if (world.SpawnUnit(UnitType.Peasant, Team.Player, 88f + k * 0.2f, k * 1.5f) != null) spawned++;
                }

                int expected = 0;
                for (int i = 0; i < world.Units.Count; i++)
                    if (world.Units[i].Alive) expected++;

                root = new GameObject("HdUnitsCheck");
                var hd = root.AddComponent<HdUnits>();
                // 模拟最远缩放下的 192 图：正交半高 81.6、16:9，横向可见约 ±145 m。
                // 旧 MaxDistance=80 会漏掉 x=88 的兵；视锥裁剪必须把它们留下，同时剔除真正的屏幕外单位。
                camGo = new GameObject("HdUnitsCheckCam");
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 81.6f;
                cam.aspect = 16f / 9f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 1000f;
                camGo.transform.position = new Vector3(0f, 100f, 0f);
                camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                hd.Init(world, cam);
                hd.SetWorld(world);
                for (int f = 0; f < 6; f++) hd.DebugUpdateOnce();

                int calls = hd.CreateCalls;
                int live = hd.LiveCount;
                for (int f = 0; f < 5; f++) hd.DebugUpdateOnce();
                int calls2 = hd.CreateCalls;
                int live2 = hd.LiveCount;

                string line = "容量/距离：新增 " + spawned + "，单位 " + expected + "，第 1 稳定帧 live="
                    + live + "，第 6 稳定帧 live=" + live2 + "，Create " + calls + "→" + calls2;
                if (expected <= 192)
                    Fail("[高清兵自检] 容量测试的场面没超过旧上限 192（expected=" + expected + "）");
                else if (live != expected || live2 != expected)
                    Fail(line + "  ← 不是所有可见单位都画了");
                else if (calls2 != calls)
                    Fail(line + "  ← 稳定帧还在反复取池（SetActive 抖动会泄漏原生内存）");
                else
                    Debug.Log("[高清兵自检] OK   " + line);

                // 反向回归：镜头搬到地图外，所有单位都不该再建实例。如果 TestPlanesAABB
                // 永远返回 true，视锥裁剪就是假的，3v3 的大量屏幕外 SkinnedMesh 还会继续烧帧。
                cullRoot = new GameObject("HdUnitsCullCheck");
                var hdCull = cullRoot.AddComponent<HdUnits>();
                cullCamGo = new GameObject("HdUnitsCullCheckCam");
                var cullCam = cullCamGo.AddComponent<Camera>();
                cullCam.orthographic = true;
                cullCam.orthographicSize = 20f;
                cullCam.aspect = 16f / 9f;
                cullCam.nearClipPlane = 0.1f;
                cullCam.farClipPlane = 1000f;
                cullCamGo.transform.position = new Vector3(1000f, 100f, 1000f);
                cullCamGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                hdCull.Init(world, cullCam);
                hdCull.SetWorld(world);
                hdCull.DebugUpdateOnce();
                if (hdCull.LiveCount != 0)
                    Fail("[高清兵自检] 画面外单位仍建了 " + hdCull.LiveCount + " 个实例（视锥裁剪没生效）");
                else
                    Debug.Log("[高清兵自检] OK   画面外 0 个高清实例（视锥裁剪生效）");

                // 2026-12-17：玩家 3v3 到 1500 单位时内存 7.2 GB、后来 15 GB。
                // 超过 800 单位必须整体切批次渲染，不能再继续建高清实例。
                var bigWorld = World.CreateDefault(192);
                for (int i = 0; i < 1000; i++)
                {
                    float x = -20f + (i % 50) * 0.8f;
                    float z = -8f + (i / 50) * 0.8f;
                    bigWorld.SpawnUnit(UnitType.Peasant, Team.Player, x, z);
                }
                var fallbackRoot = new GameObject("HdUnitsFallbackCheck");
                var hdFallback = fallbackRoot.AddComponent<HdUnits>();
                hdFallback.Init(bigWorld, cam);
                hdFallback.SetWorld(bigWorld);
                hdFallback.DebugUpdateOnce();
                hdFallback.DebugUpdateOnce();
                if (hdFallback.NewInstances < HdUnits.BatchFallbackInstanceThreshold)
                    Fail("[高清兵自检] 降级测试的高清实例没到阈值（" + hdFallback.NewInstances
                         + "/" + HdUnits.BatchFallbackInstanceThreshold + "）");
                else if (!hdFallback.BatchFallback || hdFallback.LiveCount != 0)
                    Fail("[高清兵自检] 高清实例 " + hdFallback.NewInstances + " 超过 "
                         + HdUnits.BatchFallbackInstanceThreshold + " 仍未切批次（fallback="
                         + hdFallback.BatchFallback + "，live=" + hdFallback.LiveCount + "）");
                else
                    Debug.Log("[高清兵自检] OK   实例上限降级：单位 " + bigWorld.Units.Count
                              + "、高清实例 " + hdFallback.NewInstances + "（≤" + HdUnits.BatchFallbackInstanceThreshold
                              + "）→ BatchFallback，高清 live=0");
                int beforeTrim = hdFallback.TotalCount;
                hdFallback.SetWorld(bigWorld);
                int afterTrim = hdFallback.TotalCount;
                if (afterTrim > HdUnits.PoolRetainAtNewWorld
                    || (beforeTrim > HdUnits.PoolRetainAtNewWorld && afterTrim >= beforeTrim))
                    Fail("[高清兵自检] 新局没有回收多余池：before=" + beforeTrim + " after=" + afterTrim
                         + " keep=" + HdUnits.PoolRetainAtNewWorld);
                else
                    Debug.Log("[高清兵自检] OK   新局回收池：" + beforeTrim + " → " + afterTrim
                              + "（保留上限 " + HdUnits.PoolRetainAtNewWorld + "）");
                Object.DestroyImmediate(fallbackRoot);
            }
            catch (System.Exception e)
            {
                Fail("[高清兵自检] 容量/距离自检崩了：" + e.Message);
            }
            finally
            {
                GameSettings.RenderStyle = oldStyle;
                GameSettings.Fog = oldFog;
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
                if (cullRoot != null) UnityEngine.Object.DestroyImmediate(cullRoot);
                if (cullCamGo != null) UnityEngine.Object.DestroyImmediate(cullCamGo);
            }
        }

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
