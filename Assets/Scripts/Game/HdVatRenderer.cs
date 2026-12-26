using System;
using System.Collections.Generic;
using IronCrown.Sim;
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

        private sealed class VatUnit
        {
            public int State = -1;
            public float StateTime;
            public float AttackUntil;
            public Quaternion Rot = Quaternion.identity;
            public float LastSeen;
            public float RowA, RowB, Blend;
            public bool HasRows;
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
        private readonly Dictionary<int, VatUnit> _units = new Dictionary<int, VatUnit>(512);

        private Matrix4x4[][] _matrices;
        private Vector4[][] _anims;
        private Vector4[][] _tints;
        private int[] _counts;

        public bool Ready { get; private set; }
        public int VisibleCount { get; private set; }
        public float BuildSeconds { get; private set; }

        public bool Build(GameObject[] prefabs, float[] prefabScale, float[] walkRef, float[] runRef)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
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
            for (int t = 0; t < _counts.Length; t++) _counts[t] = 0;
            VisibleCount = 0;
        }

        public void Render(World world, Camera cam, CameraRig rig, bool suppressFog)
        {
            if (!Ready || world == null) return;
            VisibleCount = 0;
            for (int t = 0; t < TypeCount; t++) _counts[t] = 0;

            bool cull = cam != null;
            if (cull) GeometryUtility.CalculateFrustumPlanes(cam, _frustum);
            float now = Time.time;
            float dt = Time.deltaTime;
            bool fog = !suppressFog && GameSettings.Fog;

            for (int i = 0; i < world.Units.Count; i++)
            {
                var u = world.Units[i];
                if (!u.Alive) continue;
                if (!HdLod.Near(rig, cam, u.X, u.Z, suppressFog)) continue;
                if (fog && !world.IsVisible(u.X, u.Z)) continue;
                if (cull)
                {
                    var bounds = new Bounds(new Vector3(u.X, 1.5f, u.Z), new Vector3(8f, 8f, 8f));
                    if (!GeometryUtility.TestPlanesAABB(_frustum, bounds)) continue;
                }

                VatUnit live;
                if (!_units.TryGetValue(u.Id, out live))
                {
                    live = new VatUnit
                    {
                        StateTime = (u.Id % 13) * 0.08f,
                        Rot = Quaternion.identity,
                    };
                    var face = new Vector3(u.FaceX, 0f, u.FaceZ);
                    if (face.sqrMagnitude > 0.0001f) live.Rot = Quaternion.LookRotation(face, Vector3.up);
                    _units[u.Id] = live;
                }
                live.LastSeen = now;

                int type = (int)u.Type;
                if (type < 0 || type >= TypeCount || _types[type] == null) continue;

                float speed = 0f;
                float playback = 1f;
                switch (u.State)
                {
                    case UnitState.Moving:
                        speed = u.Type == UnitType.Peasant ? 3.5f : 8f;
                        playback = HdUnits.GaitPlaybackScale(HdUnits.GroundSpeed(u),
                            u.Type == UnitType.Peasant ? _walkRef[type] : _runRef[type]);
                        break;
                    case UnitState.Returning:
                        speed = 3.5f;
                        playback = HdUnits.GaitPlaybackScale(HdUnits.GroundSpeed(u), _walkRef[type]);
                        break;
                }

                if (u.State == UnitState.Attacking) live.AttackUntil = now + AttackHoldSeconds;
                bool attack = now < live.AttackUntil;
                bool gather = u.State == UnitState.Gathering;
                int target;
                if (attack) target = StateAttack;
                else if (gather) target = StateGather;
                else if (speed > 4.5f) target = StateRun;
                else if (speed > 0.6f) target = StateWalk;
                else target = StateIdle;

                if (target != live.State)
                {
                    live.State = target;
                    live.StateTime = 0f;
                }
                live.StateTime += dt * ((target == StateWalk || target == StateRun) ? playback : 1f);

                float duration = _types[type].StateLength[target];
                if (duration <= 0.05f) duration = 1f;
                float phase = live.StateTime / duration;
                phase -= Mathf.Floor(phase);
                float ff = phase * FrameCount;
                int frameA = (int)ff;
                if (frameA >= FrameCount) frameA = FrameCount - 1;
                if (frameA < 0) frameA = 0;
                int frameB = (frameA + 1) % FrameCount;
                float blend = ff - Mathf.Floor(ff);
                int rowA = target * FrameCount + frameA;
                int rowB = target * FrameCount + frameB;
                live.RowA = rowA;
                live.RowB = rowB;
                live.Blend = blend;
                live.HasRows = true;

                live.Rot = HdUnits.FaceRotation(u, live.Rot, dt);
                var m = Matrix4x4.TRS(new Vector3(u.X, 0f, u.Z), live.Rot,
                    Vector3.one * _prefabScale[type]);

                EnsureCapacity(type, _counts[type] + 1);
                int n = _counts[type]++;
                _matrices[type][n] = m;
                _anims[type][n] = new Vector4(rowA, rowB, blend, 0f);
                Color tint = HdUnits.TeamTintFor(world, u.Team);
                _tints[type][n] = new Vector4(tint.r, tint.g, tint.b, tint.a);
                VisibleCount++;
            }

            // 刚死的兵：VAT 没有 Death 烘焙列，用最后一帧姿态 + 0.35 秒倒地下沉。
            // 关键是**仍然用高清模型**；批次层在同模式下已经不再画尸体。
            for (int i = 0; i < world.Remains.Count; i++)
            {
                var du = world.Remains[i] as Unit;
                if (du == null || du.DiedAt < 0f) continue;
                VatUnit live;
                if (!_units.TryGetValue(du.Id, out live)) continue;
                int type = (int)du.Type;
                if (type < 0 || type >= TypeCount || _types[type] == null) continue;
                float t = (world.Time - du.DiedAt) / HdUnits.CorpseSeconds;
                if (t < 0f || t >= 1f) continue;
                float e = t * t * (3f - 2f * t);
                var rot = live.Rot * Quaternion.AngleAxis(90f * e, Vector3.right);
                var m = Matrix4x4.TRS(new Vector3(du.X, -0.35f * e, du.Z), rot,
                    Vector3.one * _prefabScale[type]);
                EnsureCapacity(type, _counts[type] + 1);
                int n = _counts[type]++;
                _matrices[type][n] = m;
                _anims[type][n] = live.HasRows
                    ? new Vector4(live.RowA, live.RowB, live.Blend, 0f)
                    : new Vector4(0f, 1f, 0f, 0f);
                Color tint = HdUnits.TeamTintFor(world, du.Team);
                _tints[type][n] = new Vector4(tint.r, tint.g, tint.b, tint.a);
            }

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
                    DrawPart(part, _matrices[t], _anims[t], _tints[t], count);
                }
            }
        }

        private void DrawPart(Part part, Matrix4x4[] matrices, Vector4[] anims, Vector4[] tints, int count)
        {
            if (count <= DrawBatchLimit)
            {
                Dispatch(part, matrices, anims, tints, count);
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
                Dispatch(part, m, a, c, n);
            }
        }

        private void Dispatch(Part part, Matrix4x4[] matrices, Vector4[] anims, Vector4[] tints, int count)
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
                    VisualQualityScaler.EffectiveShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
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
            _types = null;
            _units.Clear();
            _shader = null;
            _block = null;
        }
    }
}
