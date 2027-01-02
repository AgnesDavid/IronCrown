using System.Collections.Generic;
using IronCrown.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace IronCrown.Game
{
    /// <summary>
    /// 高清建筑渲染（2026-12-26 第四版）：**不再每栋楼实例化一个 GameObject**。
    ///
    /// 2026-12-26 实测后期一帧里有 15,843 个 Renderer（3,756 栋楼 × 约4个网格），
    /// 光是 HdBuildings.Update 就占主线程 11.8~12.4ms。现在启动时把 Prefab 拆成
    /// (Mesh, submesh, 材质, root-local 矩阵) 的部件表，运行时只收集矩阵，
    /// 每帧用 Graphics.DrawMeshInstanced 按 (等级模型, 队伍色) 合批。
    /// 建筑、倒塌幽灵、施工高度和升级换模型都保持原来的视觉规则。
    ///
    /// 队伍色只染名字里带 `team` 的材质（这个包把屋顶瓦片/布幔做成了队伍色通道）；
    /// 其他石墙/木梁共用原始材质。所有材质都开 enableInstancing。
    /// </summary>
    public sealed class HdBuildings : MonoBehaviour
    {
        private const int Types = 7;
        private const int MaxLevel = 3;
        private const int TeamCount = 4;
        /// <summary>Graphics.DrawMeshInstanced 单次上限。</summary>
        private const int DrawBatchLimit = 1023;

        /// <summary>
        /// 箭塔三档的目标世界高度（米）。玩家 2026-12-14："箭塔 Lv1 太大了，升级之后又变得有点小了"。
        /// 现在每级统一按"目标高度 / 模型每米底面高度"反算占地，保证 Lv1 &lt; Lv2 &lt; Lv3。
        /// HdBuildingCheck 会按这三个数验证。
        /// </summary>
        public static readonly float[] TowerTargetHeight = { 6.0f, 7.0f, 8.0f };
        /// <summary>瞭望塔复用箭塔模型，但整体更矮、更小；占地仍是 1×1。</summary>
        public static readonly float[] WatchtowerTargetHeight = { 4.0f, 4.5f, 5.0f };
        /// <summary>从建筑表反算高度时的类型倍率（箭塔/瞭望塔另算）。</summary>
        private static readonly float[] Grow = { 2.0f, 2.0f, 2.0f, 2.0f, 3.0f, 1.0f, 2.0f };

        private static int HdArtType(BuildingType type)
        {
            return type == BuildingType.Watchtower ? (int)BuildingType.Tower : (int)type;
        }

        // 队伍色是**乘**在队伍色贴图上的（`team_shingle`/`team_cloth`/`team_thatch`），
        // 所以别用高饱和的纯色：那会把屋顶瓦片烧成一片亮红（玩家 2026-12-14："敌人建筑的红色太亮了"）。
        private static readonly Color TeamBlue = new Color(0.34f, 0.47f, 0.72f);
        private static readonly Color TeamAlly = new Color(0.28f, 0.58f, 0.52f);
        private static readonly Color TeamRed = new Color(0.60f, 0.25f, 0.21f);
        private static readonly Color TeamPurple = new Color(0.44f, 0.29f, 0.60f);

        private sealed class Part
        {
            public Mesh Mesh;
            public int Submesh;
            public Material Source;
            public bool TeamTinted;
            public Matrix4x4 Local;
            public int Layer;
            public int RenderQueue;
        }

        private sealed class Variant
        {
            public GameObject Prefab;
            public int ArtType;
            public int Level;
            public float H0;
            public Bounds LocalBounds;
            public Part[] Parts;
            public bool HasPlainParts;
            public bool HasTeamParts;
            public Matrix4x4[] AllMatrices;
            public int AllCount;
            public Matrix4x4[][] TeamMatrices;
            public int[] TeamCounts;
        }

        private sealed class Ghost
        {
            public Variant Variant;
            public int TeamIndex;
            public float T0;
            public float X, Z;
            public float BaseScaleXZ;
            public float BaseScaleY;
        }

        private World _world;
        private Camera _cam;
        private CameraRig _rig;
        private readonly Variant[,] _variants = new Variant[Types, MaxLevel];
        private readonly Dictionary<Material, Material[]> _teamCache = new Dictionary<Material, Material[]>();
        /// <summary>Android 上把 FBX 内嵌的 Standard 材质换成 glTF 实例化材质的缓存（城墙/农场）。</summary>
        private readonly Dictionary<Material, Material> _androidSafeCache = new Dictionary<Material, Material>();
        private int _androidConverted;
        private readonly List<Ghost> _ghosts = new List<Ghost>(16);
        private readonly Plane[] _frustum = new Plane[6];
        private readonly Matrix4x4[] _drawChunk = new Matrix4x4[DrawBatchLimit];

        public bool Ready { get; private set; }
        /// <summary>地图编辑器里要看见全图，和批次渲染的 editorView 一样跳过迷雾裁剪。</summary>
        public bool SuppressFog;

        /// <summary>这一帧真正提交的楼栋数（含倒塌幽灵，给 `[渲染统计]` 用）。</summary>
        public int LiveCount { get; private set; }
        /// <summary>这一帧 HdBuildings 自己发出的 DrawMeshInstanced 调用数。</summary>
        public int LastDrawCalls { get; private set; }
        /// <summary>这一帧提交的部件实例总数（楼栋数 × 每栋的材质子网格数）。</summary>
        public int LastPartInstances { get; private set; }
        /// <summary>倒塌过渡时长（按模拟时间）。</summary>
        public const float CollapseSeconds = 1.25f;

        public void Init(World world, Camera cam)
        {
            _world = world;
            _cam = cam;
            _rig = cam != null ? cam.GetComponent<CameraRig>() : null;

            int have = 0;
            int variantCount = 0, partCount = 0, teamPartCount = 0;
            for (int t = 0; t < Types; t++)
            {
                for (int lv = 0; lv < MaxLevel; lv++)
                {
                    string name = ((BuildingType)t).ToString() + "_Lv" + (lv + 1);
                    var p = Resources.Load<GameObject>("Models/BuildingsFinger/" + name);
                    Variant v = p != null ? BuildVariant(p, t, lv) : null;
                    _variants[t, lv] = v;
                    if (v != null)
                    {
                        variantCount++;
                        partCount += v.Parts.Length;
                        for (int i = 0; i < v.Parts.Length; i++) if (v.Parts[i].TeamTinted) teamPartCount++;
                    }
                    if (lv == 0 && v != null) have++;
                }
            }

            if (DeviceInput.IsAndroid)
                Debug.Log("[高清建筑] Android 材质兼容：Standard→glTF " + _androidConverted
                          + " 个（城墙/农场继续走 DrawMeshInstanced）");

            Ready = have >= Types;
            if (!Ready)
            {
                Debug.LogWarning("[高清建筑] Prefab 不齐（" + have + "/" + Types + "），高清建筑档退回旧模型");
                return;
            }

            Debug.Log("[高清建筑] 批渲染就绪：Lv1~" + MaxLevel + "，等级模型 " + variantCount
                      + "，材质子网格 " + partCount + "（队伍色 " + teamPartCount + "），"
                      + "用 DrawMeshInstanced 合批（不再每栋建 Renderer）");
        }

        public void SetWorld(World world)
        {
            _world = world;
            _ghosts.Clear();
            LiveCount = 0;
            LastDrawCalls = 0;
            LastPartInstances = 0;
            ResetCounts();
        }

        private Variant BuildVariant(GameObject prefab, int art, int lv)
        {
            var probe = Instantiate(prefab);
            probe.transform.position = Vector3.zero;
            probe.transform.rotation = Quaternion.identity;
            probe.transform.localScale = Vector3.one;

            // 高度必须和旧实现完全一致：所有 Renderer 的世界包围盒高度（旧版在 SetActive(false)
            // 之后取不到 bounds，h0 恒为1 的坑已有注释）。
            var allRenderers = probe.GetComponentsInChildren<Renderer>(true);
            bool hasAll = false;
            Bounds all = default(Bounds);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                if (!hasAll) { all = allRenderers[i].bounds; hasAll = true; }
                else all.Encapsulate(allRenderers[i].bounds);
            }
            float h0 = (hasAll && all.size.y > 0.05f) ? all.size.y : 1f;

            var mrs = probe.GetComponentsInChildren<MeshRenderer>(true);
            var parts = new List<Part>(mrs.Length * 2);
            bool hasBounds = false;
            Bounds localBounds = default(Bounds);
            Matrix4x4 rootInv = probe.transform.worldToLocalMatrix;
            for (int i = 0; i < mrs.Length; i++)
            {
                var mr = mrs[i];
                if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mesh = mf.sharedMesh;
                if (mesh.subMeshCount <= 0) continue;

                Matrix4x4 local = rootInv * mr.transform.localToWorldMatrix;
                var mats = mr.sharedMaterials;
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    Material src = (mats != null && sm < mats.Length) ? mats[sm] : null;
                    if (src == null) continue;
                    // 0.325：高清建筑里只有城墙/农场是 FBX 内嵌 Standard 材质（其余是 glTF 材质）。
                    // Android 上 Standard 纹理材质走 DrawMeshInstanced 会像资源点一样消失；
                    // 换成我们已经验证能在 Android 实例化的 glTF 材质，不改成逐对象绘制，性能不变。
                    if (DeviceInput.IsAndroid && src.shader != null && src.shader.name == "Standard")
                    {
                        Material safe = AndroidSafeStandard(src);
                        if (safe != null) src = safe;
                    }
                    src.enableInstancing = true;
                    parts.Add(new Part
                    {
                        Mesh = mesh,
                        Submesh = sm,
                        Source = src,
                        TeamTinted = src.name.IndexOf("team", System.StringComparison.OrdinalIgnoreCase) >= 0,
                        Local = local,
                        Layer = mr.gameObject.layer,
                        RenderQueue = src.renderQueue,
                    });
                }

                // 根空间包围盒用来做逐栋视锥裁剪（旧版由引擎对每个 Renderer 自动裁剪）。
                Bounds mb = TransformBounds(mesh.bounds, local);
                if (!hasBounds) { localBounds = mb; hasBounds = true; }
                else localBounds.Encapsulate(mb);
            }

            probe.SetActive(false);
            // 编辑器自检（无窗口批处理）不是 Play Mode，Destroy 会延迟到下一帧；
            // 立刻销毁，避免自检里留下未清理的探测对象。
            if (Application.isPlaying) Destroy(probe);
            else DestroyImmediate(probe);
            if (parts.Count == 0 || !hasBounds) return null;

            var parr = parts.ToArray();
            // 半透明材质最后画，和 Renderer 的材质队列顺序一致；批内不透明实例无依赖。
            System.Array.Sort(parr, (a, b) => a.RenderQueue.CompareTo(b.RenderQueue));
            bool hasPlain = false, hasTeam = false;
            for (int i = 0; i < parr.Length; i++)
            {
                if (parr[i].TeamTinted) hasTeam = true; else hasPlain = true;
            }

            var v = new Variant
            {
                Prefab = prefab,
                ArtType = art,
                Level = lv,
                H0 = h0,
                LocalBounds = localBounds,
                Parts = parr,
                HasPlainParts = hasPlain,
                HasTeamParts = hasTeam,
                AllMatrices = hasPlain ? new Matrix4x4[64] : null,
                AllCount = 0,
                TeamMatrices = new Matrix4x4[TeamCount][],
                TeamCounts = new int[TeamCount],
            };
            if (hasTeam)
            {
                for (int team = 0; team < TeamCount; team++) v.TeamMatrices[team] = new Matrix4x4[64];
            }
            return v;
        }

        /// <summary>
        /// 把不透明的默认 Standard 材质转成 glTF/PbrMetallicRoughness 实例化材质。
        /// 只用于 Android 的 FBX 内嵌材质（0.325 城墙/农场）；转换失败返回 null，调用方保留原材质。
        /// 必须在构建 Variant 时调用一次，运行期不再重复创建材质。
        /// </summary>
        public static Material ConvertStandardOpaque(Material src)
        {
            if (src == null || src.shader == null || src.shader.name != "Standard") return null;
            // 只碰默认不透明材质；带关键字/混合模式的 Standard 不在这里处理，避免误伤。
            var kws = src.shaderKeywords;
            if (kws != null && kws.Length > 0) return null;
            Shader shader = Shader.Find("glTF/PbrMetallicRoughness");
            if (shader == null) return null;

            var m = new Material(shader) { name = src.name + "_gltf" };
            m.enableInstancing = true;
            Texture tex = src.mainTexture;
            if (tex == null) tex = src.GetTexture("_MainTex");
            if (tex != null) m.SetTexture("baseColorTexture", tex);
            Color c = src.color;
            m.SetColor("baseColorFactor", new Color(c.r, c.g, c.b, 1f));
            float metallic = src.HasProperty("_Metallic") ? src.GetFloat("_Metallic") : 0f;
            float smooth = src.HasProperty("_Glossiness") ? src.GetFloat("_Glossiness") : 0.5f;
            if (m.HasProperty("metallicFactor")) m.SetFloat("metallicFactor", Mathf.Clamp01(metallic));
            if (m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", Mathf.Clamp01(1f - smooth));
            if (m.HasProperty("_CullMode"))
                m.SetFloat("_CullMode", src.HasProperty("_Cull") ? src.GetFloat("_Cull") : 2f);
            m.renderQueue = src.renderQueue;
            return m;
        }

        private Material AndroidSafeStandard(Material src)
        {
            Material cached;
            if (_androidSafeCache.TryGetValue(src, out cached)) return cached;
            Material safe = ConvertStandardOpaque(src);
            _androidSafeCache[src] = safe;
            if (safe != null)
            {
                _androidConverted++;
                Texture tex = safe.GetTexture("baseColorTexture");
                Debug.Log("[高清建筑] Android 材质兼容：" + src.name + " Standard → glTF/PbrMetallicRoughness"
                          + " tex=" + (tex != null ? tex.width + "×" + tex.height : "无") + " instancing=True");
            }
            else
            {
                Debug.LogWarning("[高清建筑] Android 材质兼容失败，保留 Standard：" + src.name
                                 + "（可能是带关键字材质或缺少 glTF/PbrMetallicRoughness）");
            }
            return safe;
        }

        private static Bounds TransformBounds(Bounds local, Matrix4x4 m)
        {
            Vector3 c = m.MultiplyPoint3x4(local.center);
            Vector3 e = local.extents;
            Vector3 ax = m.MultiplyVector(new Vector3(e.x, 0f, 0f));
            Vector3 ay = m.MultiplyVector(new Vector3(0f, e.y, 0f));
            Vector3 az = m.MultiplyVector(new Vector3(0f, 0f, e.z));
            return new Bounds(c, new Vector3(
                Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z)) * 2f);
        }

        private void Update()
        {
            long perf = PerfAudit.Start();
            UpdateBody();
            PerfAudit.Add(PerfAudit.HdBuildings, perf);
        }

        private void UpdateBody()
        {
            // 每帧先清零，再决定是否画；建筑更新频繁，数组容量复用。
            ResetCounts();
            LiveCount = 0;
            LastDrawCalls = 0;
            LastPartInstances = 0;
            if (!Ready || _world == null) return;

            if (EffectiveStyle() != BuildingStyle.Hd)
            {
                _ghosts.Clear();
                return;
            }

            bool cull = _cam != null;
            if (cull) GeometryUtility.CalculateFrustumPlanes(_cam, _frustum);
            bool fog = GameSettings.Fog && !SuppressFog;
            float simNow = _world.Time;
            // 便宜的距离预筛：建筑中心在镜头对角半径外一大截时，连每栋的高度/包围盒
            // 和矩阵都不用算（AABB 仍在预筛之后做精确相机裁剪）。地图编辑器里不裁。
            float viewR2 = 0f;
            bool prefilter = !SuppressFog && _rig != null && _cam != null;
            if (prefilter)
            {
                float hw = _rig.Zoom * Mathf.Max(0.1f, _cam.aspect);
                float hz = _rig.Zoom / Mathf.Max(0.2f, Mathf.Sin(_rig.pitch * Mathf.Deg2Rad));
                float viewR = Mathf.Sqrt(hw * hw + hz * hz) + 10f;
                viewR2 = viewR * viewR;
            }

            // 建筑本体：雾里看不见的敌人不画；玩家/队友照旧。
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive) continue;
                if (fog && b.Team != Team.Player && !_world.IsVisible(b.X, b.Z)) continue;
                if (prefilter)
                {
                    float dx = b.X - _rig.FocusX;
                    float dz = b.Z - _rig.FocusZ;
                    if (dx * dx + dz * dz > viewR2) continue;
                }

                int t = HdArtType(b.Type);
                if (t < 0 || t >= Types) continue;
                int lv = Mathf.Clamp(b.Level, 1, MaxLevel) - 1;
                var v = _variants[t, lv];
                if (v == null || v.Parts == null) continue;

                float footprint = b.Def.Footprint;
                float full = FullHeight(b, v);
                float h = Mathf.Lerp(0.35f, full, Mathf.Clamp01(b.Progress));
                float yScale = h / Mathf.Max(0.05f, v.H0);
                if (cull && !GeometryUtility.TestPlanesAABB(_frustum,
                        ScaledBounds(v.LocalBounds, b.X, 0f, b.Z, footprint, yScale, footprint)))
                    continue;

                var m = Matrix4x4.TRS(new Vector3(b.X, 0f, b.Z), Quaternion.identity,
                    new Vector3(footprint, yScale, footprint));
                AddInstance(v, m, TeamIndex(b.Team));
                LiveCount++;
            }

            // 被拆/被打掉的建筑：从 Remains 接管，播 CollapseSeconds 的压扁下沉。
            SpawnCollapseGhosts();
            for (int i = _ghosts.Count - 1; i >= 0; i--)
            {
                var g = _ghosts[i];
                float t = (simNow - g.T0) / CollapseSeconds;
                if (t >= 1f) { _ghosts.RemoveAt(i); continue; }
                t = Mathf.Clamp01(t);
                float e = t * t * (3f - 2f * t);
                float sx = g.BaseScaleXZ * (1f + 0.12f * e);
                float sy = g.BaseScaleY * (1f - 0.82f * e);
                float y = -0.45f * e;
                if (cull && !GeometryUtility.TestPlanesAABB(_frustum,
                        ScaledBounds(g.Variant.LocalBounds, g.X, y, g.Z, sx, sy, sx)))
                    continue;
                var m = Matrix4x4.TRS(new Vector3(g.X, y, g.Z), Quaternion.identity,
                    new Vector3(sx, sy, sx));
                AddInstance(g.Variant, m, g.TeamIndex);
                LiveCount++;
            }

            DrawAll();
        }

        private void SpawnCollapseGhosts()
        {
            for (int i = 0; i < _world.Remains.Count; i++)
            {
                var b = _world.Remains[i] as Building;
                if (b == null) continue;
                if (!SuppressFog && GameSettings.Fog && b.Team != Team.Player && !_world.IsVisible(b.X, b.Z)) continue;
                bool already = false;
                for (int g = 0; g < _ghosts.Count; g++)
                    if (_ghosts[g].T0 == b.DiedAt && _ghosts[g].X == b.X && _ghosts[g].Z == b.Z) { already = true; break; }
                if (already) continue;

                int t = HdArtType(b.Type);
                if (t < 0 || t >= Types) continue;
                int lv = Mathf.Clamp(b.Level, 1, MaxLevel) - 1;
                var v = _variants[t, lv];
                if (v == null || v.Parts == null) continue;
                float full = FullHeight(b, v);
                float h = Mathf.Lerp(0.35f, full, Mathf.Clamp01(b.Progress));
                _ghosts.Add(new Ghost
                {
                    Variant = v,
                    TeamIndex = TeamIndex(b.Team),
                    T0 = b.DiedAt,
                    X = b.X,
                    Z = b.Z,
                    BaseScaleXZ = b.Def.Footprint,
                    BaseScaleY = h / Mathf.Max(0.05f, v.H0),
                });
            }
        }

        private float FullHeight(Building b, Variant v)
        {
            int lv = Mathf.Clamp(b.Level, 1, MaxLevel) - 1;
            if (b.Type == BuildingType.Watchtower)
                return WatchtowerTargetHeight[Mathf.Clamp(lv, 0, WatchtowerTargetHeight.Length - 1)];
            if (b.Type == BuildingType.Tower)
                return TowerTargetHeight[Mathf.Clamp(lv, 0, TowerTargetHeight.Length - 1)];
            return v.H0 * b.Def.Size * Grow[Mathf.Clamp(v.ArtType, 0, Grow.Length - 1)];
        }

        private static Bounds ScaledBounds(Bounds local, float x, float y, float z, float sx, float sy, float sz)
        {
            Vector3 c = local.center;
            Vector3 s = local.size;
            return new Bounds(
                new Vector3(x + c.x * sx, y + c.y * sy, z + c.z * sz),
                new Vector3(s.x * Mathf.Abs(sx), s.y * Mathf.Abs(sy), s.z * Mathf.Abs(sz)));
        }

        private void ResetCounts()
        {
            for (int t = 0; t < Types; t++)
                for (int lv = 0; lv < MaxLevel; lv++)
                {
                    var v = _variants[t, lv];
                    if (v == null) continue;
                    v.AllCount = 0;
                    for (int team = 0; team < TeamCount; team++) v.TeamCounts[team] = 0;
                }
        }

        private void AddInstance(Variant v, Matrix4x4 m, int team)
        {
            if (v.HasPlainParts)
            {
                EnsureCapacity(ref v.AllMatrices, v.AllCount + 1);
                v.AllMatrices[v.AllCount++] = m;
            }
            if (v.HasTeamParts)
            {
                var arr = v.TeamMatrices[team];
                int c = v.TeamCounts[team];
                EnsureCapacity(ref arr, c + 1);
                v.TeamMatrices[team] = arr;
                arr[c] = m;
                v.TeamCounts[team] = c + 1;
            }
        }

        private static void EnsureCapacity(ref Matrix4x4[] arr, int need)
        {
            if (arr != null && arr.Length >= need) return;
            int cap = arr != null ? arr.Length : 64;
            while (cap < need) cap *= 2;
            var next = new Matrix4x4[cap];
            if (arr != null) System.Array.Copy(arr, next, arr.Length);
            arr = next;
        }

        private void DrawAll()
        {
            int drawCalls = 0, partInstances = 0;
            for (int t = 0; t < Types; t++)
                for (int lv = 0; lv < MaxLevel; lv++)
                {
                    var v = _variants[t, lv];
                    if (v == null || v.Parts == null) continue;
                    for (int p = 0; p < v.Parts.Length; p++)
                    {
                        var part = v.Parts[p];
                        if (part.Mesh == null) continue;
                        if (part.TeamTinted)
                        {
                            for (int team = 0; team < TeamCount; team++)
                            {
                                int count = v.TeamCounts[team];
                                if (count <= 0) continue;
                                var mat = TeamVariant(part.Source, team);
                                DrawInstanced(part, mat, v.TeamMatrices[team], count, ref drawCalls, ref partInstances);
                            }
                        }
                        else
                        {
                            int count = v.AllCount;
                            if (count <= 0) continue;
                            DrawInstanced(part, part.Source, v.AllMatrices, count, ref drawCalls, ref partInstances);
                        }
                    }
                }
            LastDrawCalls = drawCalls;
            LastPartInstances = partInstances;
        }

        private void DrawInstanced(Part part, Material mat, Matrix4x4[] src, int count,
            ref int drawCalls, ref int partInstances)
        {
            if (mat == null || count <= 0 || src == null) return;
            // 旧版 Renderer 会按图层被相机裁掉，这里保持同一规则。
            if (_cam != null && (_cam.cullingMask & (1 << part.Layer)) == 0) return;

            for (int start = 0; start < count; start += DrawBatchLimit)
            {
                int n = Mathf.Min(DrawBatchLimit, count - start);
                // 实例矩阵目前是"建筑根节点"的 TRS；每个部件的子网格还必须乘上
                // 它在 prefab 里的 root-local 矩阵（归一化缩放、模型偏移、子节点旋转）。
                // 2026-12-26 玩家反馈城堡/箭塔/兵营巨大：漏掉这一步会把原始 GLB 尺寸直接画出来。
                for (int k = 0; k < n; k++) _drawChunk[k] = src[start + k] * part.Local;
                // 高清楼不直接进 shadow map；开阴影时由批次层低模 ShadowsOnly 投，
                // 这里只接收阴影、关闭探针（场景没有探针，旧 Renderer 也是 Off）。
                Graphics.DrawMeshInstanced(part.Mesh, part.Submesh, mat, _drawChunk, n, null,
                    ShadowCastingMode.Off, true, part.Layer, _cam, LightProbeUsage.Off, null);
                drawCalls++;
                partInstances += n;
            }
        }

        private int TeamIndex(Team team)
        {
            if (team == Team.Player) return 0;
            if (_world == null) return 2;
            int side = _world.Alliance[(int)team];
            if (side == 0) return 1;
            return side == 1 ? 2 : 3;
        }

        private Material TeamVariant(Material src, int team)
        {
            Material[] arr;
            if (!_teamCache.TryGetValue(src, out arr))
            {
                arr = new Material[TeamCount];
                _teamCache[src] = arr;
            }
            if (arr[team] == null)
            {
                var m = new Material(src);
                m.name = src.name + "_team" + team;
                m.enableInstancing = true;
                m.color = team == 0 ? TeamBlue : team == 1 ? TeamAlly : team == 2 ? TeamRed : TeamPurple;
                arr[team] = m;
            }
            return arr[team];
        }

        private static int EffectiveStyle()
        {
            return BuildingStyle.FromMenu(GameSettings.BuildStyle);
        }
    }
}
