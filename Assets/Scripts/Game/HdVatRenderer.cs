using System;
using System.Collections.Generic;
using IronCrown.Sim;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace IronCrown.Game
{
    /// <summary>
    /// 高清兵的骨骼动画烘焙成顶点位置纹理，再用 DrawMeshInstanced 一次性画同兵种的所有实例。
    /// 目的：把“每兵一个 SkinnedMeshRenderer + Animator”的每实例成本，降成几张纹理 + 几次批绘制。
    ///
    /// 数据布局：
    ///   · 每个 SkinnedMeshRenderer 一份 RGBAFloat 动画纹理，宽=顶点数，高=5个状态×12帧；
    ///   · 网格的 uv1.x 预存 (顶点索引+0.5)/顶点数，shader 用它采样位置；
    ///   · 每个实例的 _Anim=(rowA,rowB,blend,0)、_Tint=布料队伍色 由 MaterialPropertyBlock 数组传入。
    ///
    /// 限制（第一版）：
    ///   · 活着的兵画 VAT 动画；刚死的兵用最后一帧姿态做 0.35 秒倒地，
    ///     不再切回批次几何体（2026-12-19 玩家反馈死亡时冒出方块）；
    ///   · 服装/皮肤颜色沿用原贴图；法线仍是绑定姿态法线；没有逐实例骨骼/布料；
    ///   · 骑兵 horse/rider 两套 Animator 都已烘焙，骑手对齐鞍骨的偏移在烘焙时应用。
    /// </summary>
    internal sealed class HdVatRenderer
    {
        private const int TypeCount = 5;
        private const int StateIdle = 0;
        private const int StateWalk = 1;
        private const int StateRun = 2;
        private const int StateAttack = 3;
        private const int StateGather = 4;
        private const int StateCount = 5;
        private const int FrameCount = 12;
        private const int TotalRows = StateCount * FrameCount;
        private const float AttackHoldSeconds = 1f;
        private const int DrawBatchLimit = 1023;

        private sealed class Part
        {
            public Mesh Mesh;
            public Material[] Materials;
            public Texture2D AnimTex;
            public int VertexCount;
        }

        private sealed class TypeData
        {
            public Part[] Parts;
            public float[] StateLength = new float[StateCount];
        }

        private struct VatUnitInput
        {
            public int Slot;
            public int State;
            public int UnitId;
            public float X, Z, PrevX, PrevZ;
            public float FaceX, FaceZ;
            public Vector4 Tint;
        }

        private struct VatUnitState
        {
            public int State;
            public float StateTime;
            public float AttackUntil;
            public Quaternion Rot;
            public float RowA, RowB, Blend;
            public int HasRows;
        }

        /// <summary>
        /// 每个兵种一个 IJobParallelFor；输入已经通过距离/迷雾/视锥筛选，只做状态机和矩阵/动画行计算。
        /// 每个兵种的输入、状态、输出都是独立 NativeArray，因此 5 个兵种可以并行跑。
        /// </summary>
        private struct VatTypeJob : IJobParallelFor
        {
            public NativeArray<VatUnitInput> Inputs;
            public NativeArray<VatUnitState> States;
            public NativeArray<Matrix4x4> Matrices;
            public NativeArray<Vector4> Anims;
            public NativeArray<Vector4> Tints;
            public NativeArray<int> ThreadIds;
            public int Type;
            public float Now, Dt, GroundSpeedDt, PrefabScale, WalkRef, RunRef;
            public float StateLen0, StateLen1, StateLen2, StateLen3, StateLen4;
            public bool CollectThreadIds;

            private float StateLength(int state)
            {
                switch (state)
                {
                    case 0: return StateLen0;
                    case 1: return StateLen1;
                    case 2: return StateLen2;
                    case 3: return StateLen3;
                    default: return StateLen4;
                }
            }

            private float GroundSpeed(VatUnitInput input)
            {
                float dx = input.X - input.PrevX;
                float dz = input.Z - input.PrevZ;
                return (float)System.Math.Sqrt(dx * dx + dz * dz) / GroundSpeedDt;
            }

            private static float Gait(float groundSpeed, float reference)
            {
                if (reference <= 0.05f) return 1f;
                return Mathf.Clamp(groundSpeed / reference, 0.02f, 100f);
            }

            public void Execute(int index)
            {
                VatUnitInput input = Inputs[index];
                VatUnitState state = States[input.Slot];
                if (state.State < 0)
                {
                    state = new VatUnitState
                    {
                        State = -1,
                        Rot = Quaternion.identity,
                    };
                    var face = new Vector3(input.FaceX, 0f, input.FaceZ);
                    if (face.sqrMagnitude > 0.0001f) state.Rot = Quaternion.LookRotation(face, Vector3.up);
                }

                bool peasant = (UnitType)Type == UnitType.Peasant;
                UnitState motion = (UnitState)input.State;
                float speed = 0f;
                float playback = 1f;
                if (motion == UnitState.Moving)
                {
                    speed = peasant ? 3.5f : 8f;
                    playback = Gait(GroundSpeed(input), peasant ? WalkRef : RunRef);
                }
                else if (motion == UnitState.Returning)
                {
                    speed = 3.5f;
                    playback = Gait(GroundSpeed(input), WalkRef);
                }

                if (motion == UnitState.Attacking) state.AttackUntil = Now + AttackHoldSeconds;
                bool attack = Now < state.AttackUntil;
                bool gather = motion == UnitState.Gathering;
                int target;
                if (attack) target = StateAttack;
                else if (gather) target = StateGather;
                else if (speed > 4.5f) target = StateRun;
                else if (speed > 0.6f) target = StateWalk;
                else target = StateIdle;

                if (target != state.State)
                {
                    state.State = target;
                    state.StateTime = 0f;
                }
                state.StateTime += Dt * ((target == StateWalk || target == StateRun) ? playback : 1f);

                float duration = StateLength(target);
                if (duration <= 0.05f) duration = 1f;
                float phase = state.StateTime / duration;
                phase -= Mathf.Floor(phase);
                float ff = phase * FrameCount;
                int frameA = (int)ff;
                if (frameA >= FrameCount) frameA = FrameCount - 1;
                if (frameA < 0) frameA = 0;
                int frameB = (frameA + 1) % FrameCount;
                float blend = ff - Mathf.Floor(ff);
                int rowA = target * FrameCount + frameA;
                int rowB = target * FrameCount + frameB;
                state.RowA = rowA;
                state.RowB = rowB;
                state.Blend = blend;
                state.HasRows = 1;

                float fx = input.FaceX, fz = input.FaceZ;
                if (fx * fx + fz * fz < 1e-6f)
                {
                    fx = input.X - input.PrevX;
                    fz = input.Z - input.PrevZ;
                }
                if (fx * fx + fz * fz >= 1e-6f)
                {
                    var targetRot = Quaternion.LookRotation(new Vector3(fx, 0f, fz), Vector3.up);
                    state.Rot = Quaternion.RotateTowards(state.Rot, targetRot, 720f * Mathf.Max(0f, Dt));
                }

                Matrices[index] = Matrix4x4.TRS(new Vector3(input.X, 0f, input.Z),
                    state.Rot, Vector3.one * PrefabScale);
                Anims[index] = new Vector4(rowA, rowB, blend, 0f);
                Tints[index] = input.Tint;
                if (CollectThreadIds)
                    ThreadIds[index] = System.Threading.Thread.CurrentThread.ManagedThreadId;
                States[input.Slot] = state;
            }
        }

        private static readonly int AnimId = Shader.PropertyToID("_Anim");
        private static readonly int TintId = Shader.PropertyToID("_Tint");

        private TypeData[] _types;
        private float[] _prefabScale;
        private float[] _walkRef;
        private float[] _runRef;
        private Shader _shader;
        private MaterialPropertyBlock _block;
        private readonly Plane[] _frustum = new Plane[6];
        private Matrix4x4[][] _matrices;
        private Vector4[][] _anims;
        private Vector4[][] _tints;
        private int[] _counts;
        private NativeArray<VatUnitInput>[] _jobInputs = new NativeArray<VatUnitInput>[TypeCount];
        private NativeArray<VatUnitState>[] _jobStates = new NativeArray<VatUnitState>[TypeCount];
        private NativeArray<Matrix4x4>[] _jobMatrices = new NativeArray<Matrix4x4>[TypeCount];
        private NativeArray<Vector4>[] _jobAnims = new NativeArray<Vector4>[TypeCount];
        private NativeArray<Vector4>[] _jobTints = new NativeArray<Vector4>[TypeCount];
        private NativeArray<int>[] _jobThreadIds = new NativeArray<int>[TypeCount];
        private readonly int[] _jobInputCounts = new int[TypeCount];
        private readonly int[] _jobStateUsed = new int[TypeCount];
        private readonly JobHandle[] _jobHandles = new JobHandle[TypeCount];
        private int[] _seenThreadIds = new int[128];
        private int[] _slotById = new int[0];

        public bool Ready { get; private set; }
        public int VisibleCount { get; private set; }
        public float BuildSeconds { get; private set; }
        /// <summary>
        /// VAT 自己往主光阴影里投的单位数预算。超过后关掉 VAT 的 shadow pass，
        /// 近景改由批次层低模代理投 ShadowsOnly；大批队时省掉成千上万高模的阴影顶点。
        /// </summary>
        public const int ShadowUnitBudget = 200;
        public bool ShadowsActive { get; private set; }

        /// <summary>测试/诊断计数：VAT 是否在跑 Job，以及上一帧通过筛选的单位数。</summary>
        public static long JobFrames;
        public static long SerialFrames;
        public static int LastEligible;
        public static int LastJobThreads;
        public static bool UseJobs = true;
        public static bool CollectJobThreads;

        public bool Build(GameObject[] prefabs, float[] prefabScale, float[] walkRef, float[] runRef)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            UseJobs = true;
            CollectJobThreads = false;
            string[] cli = Environment.GetCommandLineArgs();
            for (int a = 0; a + 1 < cli.Length; a++)
            {
                if (cli[a] == "-vatjob")
                {
                    string value = cli[a + 1].Trim().ToLowerInvariant();
                    UseJobs = !(value == "off" || value == "0" || value == "false");
                }
                else if (cli[a] == "-vatjobthreads")
                {
                    string value = cli[a + 1].Trim().ToLowerInvariant();
                    CollectJobThreads = !(value == "off" || value == "0" || value == "false");
                }
            }
            _prefabScale = (float[])prefabScale.Clone();
            _walkRef = (float[])walkRef.Clone();
            _runRef = (float[])runRef.Clone();
            _block = new MaterialPropertyBlock();
            _shader = Resources.Load<Shader>("Shaders/IronCrownVatUnit");
            if (_shader == null)
            {
                Debug.LogError("[高清VAT] 找不到 Resources/Shaders/IronCrownVatUnit.shader，继续用每兵一个模型");
                return false;
            }

            _types = new TypeData[TypeCount];
            _matrices = new Matrix4x4[TypeCount][];
            _anims = new Vector4[TypeCount][];
            _tints = new Vector4[TypeCount][];
            _counts = new int[TypeCount];
            for (int t = 0; t < TypeCount; t++)
            {
                if (!BuildType(t, prefabs[t])) return false;
                _matrices[t] = new Matrix4x4[256];
                _anims[t] = new Vector4[256];
                _tints[t] = new Vector4[256];
            }

            BuildSeconds = (float)sw.Elapsed.TotalSeconds;
            Ready = true;
            Debug.Log("[高清VAT] 就绪：5 兵种，帧 " + FrameCount + "×" + StateCount
                      + "，构建 " + BuildSeconds.ToString("0.00") + "s");
            return true;
        }

        private bool BuildType(int type, GameObject prefab)
        {
            if (prefab == null)
            {
                Debug.LogError("[高清VAT] 兵种 " + type + " 没有 Prefab");
                return false;
            }

            GameObject go = null;
            var tempMeshes = new List<Mesh>();
            try
            {
                go = UnityEngine.Object.Instantiate(prefab);
                go.transform.position = Vector3.zero;
                go.transform.rotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                go.SetActive(true);

                var anims = go.GetComponentsInChildren<Animator>(true);
                var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (anims.Length == 0 || smrs.Length == 0)
                {
                    Debug.LogError("[高清VAT] 兵种 " + type + " 缺 Animator/SkinnedMeshRenderer");
                    return false;
                }

                var stateClips = new AnimationClip[anims.Length][];
                for (int a = 0; a < anims.Length; a++)
                {
                    stateClips[a] = new AnimationClip[StateCount];
                    for (int s = 0; s < StateCount; s++)
                    {
                        AnimationClip clip = PickClip(anims[a], s);
                        if (clip == null) clip = PickClip(anims[a], StateIdle);
                        if (clip == null) clip = FirstClip(anims[a]);
                        stateClips[a][s] = clip;
                    }
                }

                var td = new TypeData();
                for (int s = 0; s < StateCount; s++)
                {
                    float len = 0f;
                    for (int a = 0; a < anims.Length && len <= 0.05f; a++)
                    {
                        if (stateClips[a][s] != null) len = stateClips[a][s].length;
                    }
                    td.StateLength[s] = len > 0.05f ? len : 1f;
                }

                var parts = new Part[smrs.Length];
                var pixels = new Color[smrs.Length][];
                for (int p = 0; p < smrs.Length; p++)
                {
                    var smr = smrs[p];
                    var shared = smr.sharedMesh;
                    if (shared == null)
                    {
                        Debug.LogError("[高清VAT] 兵种 " + type + " 的 SMR 没有网格");
                        return false;
                    }

                    int vc = shared.vertexCount;
                    if (vc <= 0)
                    {
                        Debug.LogError("[高清VAT] 兵种 " + type + " 的网格没有顶点");
                        return false;
                    }

                    var bm = UnityEngine.Object.Instantiate(shared);
                    bm.name = shared.name + "_VAT";
                    var uv1 = new Vector2[vc];
                    for (int i = 0; i < vc; i++) uv1[i] = new Vector2((i + 0.5f) / vc, 0f);
                    bm.SetUVs(1, uv1);
                    // 顶点位置在 shader 里被动画纹理替换；给批绘制一个足够大的包围盒，
                    // 避免引擎按绑定姿态的窄包围盒把整批判成不可见。
                    bm.bounds = new Bounds(new Vector3(0f, 1.5f, 0f), new Vector3(16f, 16f, 16f));

                    var tex = new Texture2D(vc, TotalRows, TextureFormat.RGBAFloat, false, true)
                    {
                        name = "Vat_" + type + "_" + p,
                        filterMode = FilterMode.Point,
                        wrapMode = TextureWrapMode.Clamp,
                        anisoLevel = 0,
                    };
                    pixels[p] = new Color[vc * TotalRows];

                    int subCount = bm.subMeshCount;
                    var mats = new Material[subCount];
                    var sourceMats = smr.sharedMaterials;
                    for (int m = 0; m < subCount; m++)
                    {
                        Material source = sourceMats != null && sourceMats.Length > 0
                            ? sourceMats[Mathf.Min(m, sourceMats.Length - 1)] : null;
                        var mat = new Material(_shader);
                        mat.name = "VAT_" + (source != null ? source.name : "mat" + m);
                        if (source != null)
                        {
                            if (source.mainTexture != null) mat.SetTexture("_MainTex", source.mainTexture);
                            if (source.HasProperty("_Color")) mat.SetColor("_Color", source.color);
                        }
                        mat.SetTexture("_AnimTex", tex);
                        mat.SetFloat("_FrameCount", TotalRows);
                        mat.SetFloat("_UseTint", source != null && HdUnits.IsCloth(source) ? 1f : 0f);
                        mat.enableInstancing = true;
                        mats[m] = mat;
                    }

                    parts[p] = new Part
                    {
                        Mesh = bm,
                        Materials = mats,
                        AnimTex = tex,
                        VertexCount = vc,
                    };
                }

                // 骑兵：HdUnits 每帧把骑手根移动鞍骨 prop_rider 和 hip 的差值；烘焙时做同样的事。
                Transform riderModel = null, saddle = null, riderHip = null;
                Vector3 riderInitial = Vector3.zero;
                bool cavalry = type == 4;
                bool[] riderParts = new bool[smrs.Length];
                Vector3 riderDelta = Vector3.zero;
                if (cavalry)
                {
                    var horseTr = FindDeep(go.transform, "horse");
                    var riderTr = FindDeep(go.transform, "rider");
                    if (horseTr != null && riderTr != null)
                    {
                        saddle = FindDeep(horseTr, "prop_rider");
                        riderHip = FindDeep(riderTr, "hip");
                        riderModel = riderTr;
                        riderInitial = riderModel.localPosition;
                        for (int p = 0; p < smrs.Length; p++)
                            if (smrs[p].transform.IsChildOf(riderModel)) riderParts[p] = true;
                    }
                }

                var tmp = new Mesh[smrs.Length];
                for (int p = 0; p < tmp.Length; p++) { tmp[p] = new Mesh(); tempMeshes.Add(tmp[p]); }

                Matrix4x4 rootInv = go.transform.worldToLocalMatrix;
                float minY = float.MaxValue, maxY = float.MinValue;
                for (int s = 0; s < StateCount; s++)
                {
                    for (int f = 0; f < FrameCount; f++)
                    {
                        if (riderModel != null) riderModel.localPosition = riderInitial;

                        for (int a = 0; a < anims.Length; a++)
                        {
                            var clip = stateClips[a][s];
                            if (clip == null) continue;
                            float t = clip.length > 0f ? (f / (float)FrameCount) * clip.length : 0f;
                            clip.SampleAnimation(anims[a].gameObject, t);
                        }

                        // 0.9.0.121：BakeMesh 的顶点在蒙皮根空间里烘焙，直接挪 rider 根节点
                        // 会和 SMR 一起平移而被抵消（玩家看到“人跑到马下面”）。改成把鞍/胯
                        // 差值直接加到骑手部件的烘焙顶点上，再统一换回 Prefab 根空间。
                        riderDelta = riderModel != null && saddle != null && riderHip != null
                            ? saddle.position - riderHip.position : Vector3.zero;

                        int row = s * FrameCount + f;
                        for (int p = 0; p < smrs.Length; p++)
                        {
                            var smr = smrs[p];
                            smr.BakeMesh(tmp[p], false);
                            var verts = tmp[p].vertices;
                            if (verts.Length != parts[p].VertexCount)
                            {
                                Debug.LogError("[高清VAT] 兵种 " + type + " 烘焙顶点数漂移："
                                               + parts[p].VertexCount + " vs " + verts.Length);
                                return false;
                            }

                            int baseIndex = row * parts[p].VertexCount;
                            for (int i = 0; i < verts.Length; i++)
                            {
                                // BakeMesh(useScale=false) 给的是已经带父级/骨架缩放的姿态；
                                // 只需再换到 Prefab 根空间，运行时用 prefabScale 统一缩放。
                                Vector3 local = rootInv.MultiplyPoint3x4(verts[i]);
                                if (riderParts[p]) local += rootInv.MultiplyVector(riderDelta);
                                pixels[p][baseIndex + i] = new Color(local.x, local.y, local.z, 1f);
                                if (local.y < minY) minY = local.y;
                                if (local.y > maxY) maxY = local.y;
                            }
                        }
                    }
                }

                for (int p = 0; p < parts.Length; p++)
                {
                    parts[p].AnimTex.SetPixels(pixels[p]);
                    parts[p].AnimTex.Apply(false, false);
                }

                td.Parts = parts;
                _types[type] = td;
                int totalVerts = 0;
                for (int p = 0; p < parts.Length; p++) totalVerts += parts[p].VertexCount;
                float finalHeight = (maxY - minY) * _prefabScale[type];
                float targetHeight = HdUnits.TargetHeightFor(type);
                Debug.Log("[高清VAT] 兵种 " + type + "：SMR " + parts.Length
                          + "，顶点 " + totalVerts + "，纹理行 " + TotalRows
                          + "，烘焙高 " + finalHeight.ToString("0.00") + "m（目标 "
                          + targetHeight.ToString("0.00") + "m）");
                // 目标身高是绑定姿态量出来的；实际动画会抬手/举弓/骑马，包围高度可以高一些。
                // 这里只拦“缩放错了一个数量级”的硬错误（旧版错乘 SMR 缩放时会只剩 0.57 倍）。
                if (finalHeight < targetHeight * 0.7f || finalHeight > targetHeight * 1.6f)
                {
                    Debug.LogError("[高清VAT] 兵种 " + type + " 烘焙身高不对："
                                   + finalHeight.ToString("0.00") + " vs " + targetHeight.ToString("0.00"));
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[高清VAT] 兵种 " + type + " 构建崩了：" + e);
                return false;
            }
            finally
            {
                for (int i = 0; i < tempMeshes.Count; i++)
                    if (tempMeshes[i] != null) UnityEngine.Object.Destroy(tempMeshes[i]);
                if (go != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(go);
                    else UnityEngine.Object.DestroyImmediate(go);
                }
            }
        }

        private static AnimationClip FirstClip(Animator anim)
        {
            if (anim == null) return null;
            var ctrl = anim.runtimeAnimatorController;
            if (ctrl == null) return null;
            var clips = ctrl.animationClips;
            AnimationClip fallback = null;
            for (int i = 0; i < clips.Length; i++)
            {
                var c = clips[i];
                if (c == null || c.length < 0.05f) continue;
                fallback = c;
                if (c.name.ToLowerInvariant().Contains("idle")) return c;
            }
            return fallback;
        }

        private static AnimationClip PickClip(Animator anim, int state)
        {
            if (anim == null) return null;
            var ctrl = anim.runtimeAnimatorController;
            if (ctrl == null) return null;
            var clips = ctrl.animationClips;
            AnimationClip pick = null;
            for (int i = 0; i < clips.Length; i++)
            {
                var c = clips[i];
                if (c == null || c.length < 0.05f) continue;
                string n = c.name.ToLowerInvariant();
                bool hit;
                switch (state)
                {
                    case StateIdle: hit = n.Contains("idle"); break;
                    case StateWalk: hit = n.Contains("walk"); break;
                    case StateRun: hit = n.Contains("run") || n.Contains("gallop"); break;
                    case StateAttack: hit = n.Contains("attack"); break;
                    case StateGather: hit = n.Contains("gather"); break;
                    default: hit = false; break;
                }
                if (!hit) continue;
                if (pick == null) { pick = c; continue; }
                if (state == StateWalk && n.Contains("walk_relax")) pick = c;
                else if (state == StateRun && n.Contains("run_relax")) pick = c;
            }
            return pick;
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

        public void Reset()
        {
            if (_counts != null)
                for (int t = 0; t < _counts.Length; t++) _counts[t] = 0;
            for (int t = 0; t < TypeCount; t++)
            {
                _jobInputCounts[t] = 0;
                _jobStateUsed[t] = 0;
            }
            if (_slotById.Length > 0) Array.Clear(_slotById, 0, _slotById.Length);
            VisibleCount = 0;
        }

        public void Render(World world, Camera cam, CameraRig rig, bool suppressFog)
        {
            if (!Ready || world == null) return;
            VisibleCount = 0;
            ShadowsActive = false;
            for (int t = 0; t < TypeCount; t++)
            {
                _counts[t] = 0;
                _jobInputCounts[t] = 0;
            }

            bool cull = cam != null;
            if (cull) GeometryUtility.CalculateFrustumPlanes(cam, _frustum);
            // 和 RenderBatches 同口径的距离预筛：圆外的单位连 HdLod/迷雾/视锥
            // 判断都省掉；地图编辑器（suppressFog）不裁。
            bool viewCull = !suppressFog && rig != null && cam != null;
            float viewR2 = 0f;
            if (viewCull)
            {
                float hw = rig.Zoom * Mathf.Max(0.1f, cam.aspect);
                float hz = rig.Zoom / Mathf.Max(0.2f, Mathf.Sin(rig.pitch * Mathf.Deg2Rad));
                float vr = Mathf.Sqrt(hw * hw + hz * hz) + 10f;
                viewR2 = vr * vr;
            }
            float now = Time.time;
            float dt = Time.deltaTime;
            bool fog = !suppressFog && GameSettings.Fog;
            int maxUnits = Mathf.Max(1, world.Units.Count);
            for (int t = 0; t < TypeCount; t++) EnsureJobBuffers(t, maxUnits);

            int totalEligible = 0;
            for (int i = 0; i < world.Units.Count; i++)
            {
                var u = world.Units[i];
                if (!u.Alive) continue;
                if (viewCull)
                {
                    float dx = u.X - rig.FocusX;
                    float dz = u.Z - rig.FocusZ;
                    if (dx * dx + dz * dz > viewR2) continue;
                }
                if (!HdLod.Near(rig, cam, u.X, u.Z, suppressFog)) continue;
                if (fog && !world.IsVisible(u.X, u.Z)) continue;
                if (cull)
                {
                    var bounds = new Bounds(new Vector3(u.X, 1.5f, u.Z), new Vector3(8f, 8f, 8f));
                    if (!GeometryUtility.TestPlanesAABB(_frustum, bounds)) continue;
                }

                int type = (int)u.Type;
                if (type < 0 || type >= TypeCount || _types[type] == null) continue;

                int id = u.Id;
                EnsureSlotIdCapacity(id + 1);
                int encoded = _slotById[id];
                int slot;
                if (encoded == 0)
                {
                    slot = _jobStateUsed[type]++;
                    EnsureStateCapacity(type, slot + 1);
                    _jobStates[type][slot] = new VatUnitState
                    {
                        State = -1,
                        Rot = Quaternion.identity,
                    };
                    _slotById[id] = slot + 1;
                }
                else
                {
                    slot = encoded - 1;
                }
                Color tint = HdUnits.TeamTintFor(world, u.Team);
                int idx = _jobInputCounts[type]++;
                _jobInputs[type][idx] = new VatUnitInput
                {
                    Slot = slot,
                    State = (int)u.State,
                    UnitId = id,
                    X = u.X,
                    Z = u.Z,
                    PrevX = u.PrevX,
                    PrevZ = u.PrevZ,
                    FaceX = u.FaceX,
                    FaceZ = u.FaceZ,
                    Tint = new Vector4(tint.r, tint.g, tint.b, tint.a),
                };
                totalEligible++;
            }
            LastEligible = totalEligible;

            bool useJobs = UseJobs && totalEligible >= 64
                           && Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount > 1;
            if (useJobs)
            {
                int handleCount = 0;
                for (int t = 0; t < TypeCount; t++)
                {
                    int count = _jobInputCounts[t];
                    if (count <= 0) continue;
                    _jobHandles[handleCount++] = MakeJob(t, now, dt).Schedule(count, Mathf.Clamp(count / 4, 1, 64));
                }
                for (int h = 0; h < handleCount; h++) _jobHandles[h].Complete();
                JobFrames++;
                LastJobThreads = CollectJobThreads ? CountJobThreads() : 0;
            }
            else
            {
                for (int t = 0; t < TypeCount; t++)
                {
                    int count = _jobInputCounts[t];
                    if (count <= 0) continue;
                    VatTypeJob job = MakeJob(t, now, dt);
                    for (int i = 0; i < count; i++) job.Execute(i);
                }
                if (totalEligible > 0) SerialFrames++;
                LastJobThreads = 0;
            }

            for (int t = 0; t < TypeCount; t++)
            {
                int count = _jobInputCounts[t];
                if (count <= 0) continue;
                _counts[t] = 0;
                EnsureCapacity(t, count);
                for (int i = 0; i < count; i++)
                {
                    _matrices[t][i] = _jobMatrices[t][i];
                    _anims[t][i] = _jobAnims[t][i];
                    _tints[t][i] = _jobTints[t][i];
                }
                _counts[t] = count;
                VisibleCount += count;
            }

            // 刚死的兵：VAT 没有 Death 烘焙列，用最后一帧姿态 + 0.35 秒倒地下沉。
            // 关键是**仍然用高清模型**；批次层在同模式下已经不再画尸体。
            for (int i = 0; i < world.Remains.Count; i++)
            {
                var du = world.Remains[i] as Unit;
                if (du == null || du.DiedAt < 0f) continue;
                int type = (int)du.Type;
                if (type < 0 || type >= TypeCount || _types[type] == null) continue;
                if (du.Id < 0 || du.Id >= _slotById.Length) continue;
                int encoded = _slotById[du.Id];
                if (encoded == 0) continue;
                int slot = encoded - 1;
                if (!_jobStates[type].IsCreated || slot >= _jobStates[type].Length) continue;
                VatUnitState live = _jobStates[type][slot];
                if (live.State < 0) continue;
                float t = (world.Time - du.DiedAt) / HdUnits.CorpseSeconds;
                if (t < 0f || t >= 1f) continue;
                float e = t * t * (3f - 2f * t);
                var rot = live.Rot * Quaternion.AngleAxis(90f * e, Vector3.right);
                var m = Matrix4x4.TRS(new Vector3(du.X, -0.35f * e, du.Z), rot,
                    Vector3.one * _prefabScale[type]);
                EnsureCapacity(type, _counts[type] + 1);
                int n = _counts[type]++;
                _matrices[type][n] = m;
                _anims[type][n] = live.HasRows != 0
                    ? new Vector4(live.RowA, live.RowB, live.Blend, 0f)
                    : new Vector4(0f, 1f, 0f, 0f);
                Color tint = HdUnits.TeamTintFor(world, du.Team);
                _tints[type][n] = new Vector4(tint.r, tint.g, tint.b, tint.a);
                VisibleCount++;
            }

            // 单位阴影模式：真实（默认）、混合预算200、全部低模代理。
            // 关闭总阴影时一律不投；RenderBatches 会用 VatShadowsActive 决定是否让低模代理接管。
            bool shadowsOn = VisualQualityScaler.EffectiveShadows;
            int shadowMode = Mathf.Clamp(PerformanceProfile.EffectiveUnitShadowIndex,
                0, GameSettings.UnitShadowNames.Length - 1);
            if (shadowMode == 0) ShadowsActive = shadowsOn;
            else if (shadowMode == 1) ShadowsActive = shadowsOn && VisibleCount <= ShadowUnitBudget;
            else ShadowsActive = false;
            for (int t = 0; t < TypeCount; t++)
            {
                int count = _counts[t];
                if (count == 0) continue;
                var td = _types[t];
                if (td == null || td.Parts == null) continue;
                for (int p = 0; p < td.Parts.Length; p++)
                {
                    var part = td.Parts[p];
                    if (part == null || part.Mesh == null) continue;
                    DrawPart(part, _matrices[t], _anims[t], _tints[t], count, ShadowsActive);
                }
            }
        }

        private VatTypeJob MakeJob(int type, float now, float dt)
        {
            var td = _types[type];
            return new VatTypeJob
            {
                Inputs = _jobInputs[type],
                States = _jobStates[type],
                Matrices = _jobMatrices[type],
                Anims = _jobAnims[type],
                Tints = _jobTints[type],
                ThreadIds = _jobThreadIds[type],
                Type = type,
                Now = now,
                Dt = dt,
                GroundSpeedDt = ReplayRunner.Dt,
                PrefabScale = _prefabScale[type],
                WalkRef = _walkRef[type],
                RunRef = _runRef[type],
                StateLen0 = td.StateLength[0],
                StateLen1 = td.StateLength[1],
                StateLen2 = td.StateLength[2],
                StateLen3 = td.StateLength[3],
                StateLen4 = td.StateLength[4],
                CollectThreadIds = CollectJobThreads,
            };
        }

        private void EnsureJobBuffers(int type, int need)
        {
            bool created = _jobInputs[type].IsCreated;
            if (created && _jobInputs[type].Length >= need) return;
            int cap = created ? _jobInputs[type].Length : 64;
            while (cap < need) cap *= 2;
            if (created)
            {
                _jobInputs[type].Dispose();
                _jobMatrices[type].Dispose();
                _jobAnims[type].Dispose();
                _jobTints[type].Dispose();
                _jobThreadIds[type].Dispose();
            }
            _jobInputs[type] = new NativeArray<VatUnitInput>(cap, Allocator.Persistent);
            _jobMatrices[type] = new NativeArray<Matrix4x4>(cap, Allocator.Persistent);
            _jobAnims[type] = new NativeArray<Vector4>(cap, Allocator.Persistent);
            _jobTints[type] = new NativeArray<Vector4>(cap, Allocator.Persistent);
            _jobThreadIds[type] = new NativeArray<int>(cap, Allocator.Persistent);
        }

        /// <summary>诊断用：统计上一帧真正执行 VAT job 的 worker 线程数（排除调用线程）。</summary>
        private int CountJobThreads()
        {
            int mainId = System.Threading.Thread.CurrentThread.ManagedThreadId;
            int used = 0;
            for (int t = 0; t < TypeCount; t++)
            {
                int count = _jobInputCounts[t];
                for (int i = 0; i < count; i++)
                {
                    int id = _jobThreadIds[t][i];
                    if (id == mainId) continue;
                    bool found = false;
                    for (int s = 0; s < used; s++)
                    {
                        if (_seenThreadIds[s] == id)
                        {
                            found = true;
                            break;
                        }
                    }
                    if (found) continue;
                    if (used >= _seenThreadIds.Length)
                        Array.Resize(ref _seenThreadIds, _seenThreadIds.Length * 2);
                    _seenThreadIds[used++] = id;
                }
            }
            return used;
        }

        private void EnsureStateCapacity(int type, int need)
        {
            if (_jobStates[type].IsCreated && _jobStates[type].Length >= need) return;
            int cap = _jobStates[type].IsCreated ? _jobStates[type].Length : 64;
            while (cap < need) cap *= 2;
            var next = new NativeArray<VatUnitState>(cap, Allocator.Persistent);
            if (_jobStates[type].IsCreated)
            {
                for (int i = 0; i < _jobStates[type].Length; i++) next[i] = _jobStates[type][i];
                _jobStates[type].Dispose();
            }
            _jobStates[type] = next;
        }

        private void EnsureSlotIdCapacity(int need)
        {
            if (_slotById.Length >= need) return;
            int cap = Mathf.Max(64, _slotById.Length);
            while (cap < need) cap *= 2;
            Array.Resize(ref _slotById, cap);
        }

        private void DrawPart(Part part, Matrix4x4[] matrices, Vector4[] anims, Vector4[] tints, int count,
            bool castShadows)
        {
            if (count <= DrawBatchLimit)
            {
                Dispatch(part, matrices, anims, tints, count, castShadows);
                return;
            }

            for (int start = 0; start < count; start += DrawBatchLimit)
            {
                int n = Mathf.Min(DrawBatchLimit, count - start);
                var m = new Matrix4x4[n];
                var a = new Vector4[n];
                var c = new Vector4[n];
                Array.Copy(matrices, start, m, 0, n);
                Array.Copy(anims, start, a, 0, n);
                Array.Copy(tints, start, c, 0, n);
                Dispatch(part, m, a, c, n, castShadows);
            }
        }

        private void Dispatch(Part part, Matrix4x4[] matrices, Vector4[] anims, Vector4[] tints, int count,
            bool castShadows)
        {
            _block.Clear();
            _block.SetVectorArray(AnimId, anims);
            _block.SetVectorArray(TintId, tints);
            for (int sm = 0; sm < part.Materials.Length; sm++)
            {
                var mat = part.Materials[sm];
                if (mat == null) continue;
                // 高模 VAT 自己进 shadow map（shader 加 addshadow），单位影子才有头/肩/
                // 武器/马匹的轮廓，而不是低模胶囊代理投出的椭圆。
                Graphics.DrawMeshInstanced(part.Mesh, sm, mat, matrices, count, _block,
                    castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    VisualQualityScaler.EffectiveShadows, 0, null);
            }
        }

        private void EnsureCapacity(int type, int need)
        {
            if (_matrices[type].Length >= need) return;
            int cap = _matrices[type].Length;
            while (cap < need) cap *= 2;
            var m = new Matrix4x4[cap];
            var a = new Vector4[cap];
            var c = new Vector4[cap];
            Array.Copy(_matrices[type], m, _counts[type]);
            Array.Copy(_anims[type], a, _counts[type]);
            Array.Copy(_tints[type], c, _counts[type]);
            _matrices[type] = m;
            _anims[type] = a;
            _tints[type] = c;
        }

        public void Dispose()
        {
            Ready = false;
            if (_types != null)
            {
                for (int t = 0; t < _types.Length; t++)
                {
                    var td = _types[t];
                    if (td == null || td.Parts == null) continue;
                    for (int p = 0; p < td.Parts.Length; p++)
                    {
                        var part = td.Parts[p];
                        if (part == null) continue;
                        if (part.Mesh != null) UnityEngine.Object.Destroy(part.Mesh);
                        if (part.AnimTex != null) UnityEngine.Object.Destroy(part.AnimTex);
                        if (part.Materials != null)
                        {
                            for (int m = 0; m < part.Materials.Length; m++)
                                if (part.Materials[m] != null) UnityEngine.Object.Destroy(part.Materials[m]);
                        }
                    }
                }
            }
            for (int t = 0; t < TypeCount; t++)
            {
                if (_jobInputs[t].IsCreated) _jobInputs[t].Dispose();
                if (_jobStates[t].IsCreated) _jobStates[t].Dispose();
                if (_jobMatrices[t].IsCreated) _jobMatrices[t].Dispose();
                if (_jobAnims[t].IsCreated) _jobAnims[t].Dispose();
                if (_jobTints[t].IsCreated) _jobTints[t].Dispose();
                if (_jobThreadIds[t].IsCreated) _jobThreadIds[t].Dispose();
            }
            _types = null;
            _slotById = new int[0];
            _shader = null;
            _block = null;
        }
    }
}
