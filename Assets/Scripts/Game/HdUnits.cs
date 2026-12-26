using System.Collections.Generic;
using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 高清单位渲染（2026-12-13 第四版：按单位 id 复用实例）。
    ///
    /// 每个兵种一个 Prefab + Animator（Idle/Walk/Run/Attack/Death），由 UnitState 驱动。
    ///
    /// **不做数量上限、不做 80 米裁剪**：所有存活且不在迷雾里的单位都创建实例，
    /// 屏幕外剔除交给引擎相机。人数多时也只从对象池取，不再每帧把单位踢出再塞回来。
    /// 2026-12-15 实测：旧的上限 192 在 3v3 里会每帧 EvictOldest + Create，
    /// 反复 SetActive 以约 4 MB/帧泄漏原生内存（326 个可见单位时）；106 个单位时完全不涨。
    ///
    /// **第四版修的两个毛病**（玩家反馈"农民会突然消失一两秒"、"帧率从 200 掉到 60"）：
    ///   1. 旧版按"第几个可见单位"分配槽位，单位一出 90 米或前后顺序变了，槽位的兵种就变，
    ///      于是 `Destroy` + `Instantiate` 一个 SkinnedMeshRenderer —— 每帧都可能发生。
    ///      现在改成 **unitId → 实例** 的字典，单位在视野里就一直用同一个实例，不会闪。
    ///   2. 实例不再销毁：按兵种进池子（`_free`），离场只是 `SetActive(false)`，
    ///      0.4 秒宽限再收（防止在距离边界上来回抖）。
    /// </summary>
    public sealed class HdUnits : MonoBehaviour
    {
        // 2026-12-15：删掉了旧 Capacity=192 硬上限和 MaxDistance=80 距离裁剪。
        // 2026-12-16：只按"存活 + 迷雾可见"建实例会把镜头外单位也一直更新 Animator /
        // SkinnedMeshRenderer；3v3 几百兵时 FPS 掉、内存仍增长。现在在对象池之上加一层
        // 相机视锥裁剪：屏幕内单位全部保留（不按数量/距离裁），视锥外先 SetActive(false)，
        // 过了 GraceSeconds 回池；重新入镜复用原对象，不 Create。
        /// <summary>所有高清兵统一到这个身高（米）：0 A.D. 是 1.85、KayKit 是 3.4，不统一就会"长枪兵只有半个农民高"。
        /// 2026-12-14 玩家反馈"士兵和农民整体再放大一些"：1.8 → 2.2 m（+22%），
        /// 建筑（3~6 m）旁边的比例更接近 RTS 的常规观感。
        /// **这是唯一的身高来源**：`ZeroAdUnitBuilder` 烘 Prefab、`HdUnitCheck` 验收都读它。</summary>
        public const float TargetHeight = 2.2f;
        /// <summary>骑兵是**连人带马**的高度，不能按人高归一化，否则人马会被压成一块。</summary>
        public const float TargetHeightCavalry = 2.6f;

        public static float TargetHeightFor(int type)
        {
            return type == 4 ? TargetHeightCavalry : TargetHeight;
        }
        /// <summary>离开视野/迷雾多久才真正回收：太短会在可见边界上来回闪。</summary>
        private const float GraceSeconds = 0.4f;

        private static readonly string[] PrefabNames =
        {
            "rogue_hooded", // 农民
            "knight",       // 步兵
            "rogue",        // 弓兵
            "barbarian",    // 长枪兵
            "knight",       // 骑兵（先用骑士，马以后加）
        };

        private sealed class Live
        {
            public GameObject Go;
            public Transform Tr;
            /// <summary>骑兵有两套骨架（马/骑手各一个 Animator），其余兵种 1 个。</summary>
            public Animator[] Anims;
            /// <summary>骑兵：骑手模型每帧对齐到马的 prop_rider 骨（见 LateUpdate）。</summary>
            public Transform RiderModel;
            public Transform Saddle;
            public Transform RiderHip;
            public int Type;
            public int LastTeam = -1;
            public float AttackUntil;
            public float LastSeen;
            /// <summary>动画参数缓存：数值没变就不写 Animator，避免几百个单位每帧四次 native 调用。</summary>
            public bool AnimInit;
            public float AnimSpeed;
            public float AnimPlayback;
            public bool AnimGather;
            public bool AnimAttack;
            /// <summary>正在播"倒下"过渡（从 World.Remains 里取到的刚死单位）。</summary>
            public bool Dead;
            public bool DeathDone;
            public float DeadAt;
            public Quaternion DeadRot;
            public Vector3 DeadPos;
        }

        /// <summary>攻击动作的保持时间（秒）。攻击状态中间会闪回 Idle，不保持就只挥一下就断。</summary>
        private const float AttackHoldSeconds = 1.0f;
        /// <summary>
        /// 倒地过渡时长（秒，按**游戏内模拟时间**计）。2026-12-15 玩家反馈"农民死亡有延迟"：
        /// 原来的 1.1 秒对每种兵都看得见；高清档还误用了实时 Time.time，而 DeadAt 是
        /// World.Time（模拟时钟）。只要本局开过 2×/4×，World.Time 就会跑到 Time.time 前面，
        /// 尸体要等实时钟追上来才肯倒 —— 可能是几分钟，而且之后把倍速调回 1× 也补不回来。
        /// 现在缩到 0.35 秒并统一用 World.Time；0.35 秒仍是可看见的倒地，但不再像"站着等死"。
        /// 所有兵种共用这一个值，避免只修农民、别的兵种仍然延迟。
        /// </summary>
        public const float CorpseSeconds = 0.35f;

        /// <summary>
        /// 队伍色（2026-12-14 玩家问"敌我两方的军队怎么区分"）。
        /// 高清兵的材质是从 FBX 来的共享材质，不能直接改（一改全场都变），所以用
        /// `MaterialPropertyBlock` 给每个实例乘一个 `_Color`。选的是**接近白**的乘色，
        /// 乘完之后皮肤和布料还看得出本色，蓝/绿/红一眼能分出敌我 —— 这也是 AoE2 的做法。
        ///
        /// 2026-12-14 第二版：**不能再按 `Team` 枚举硬判**。多人局里对手是 `P2..P5` 而不是
        /// `Enemy`，按枚举判会把敌人画成盟友色（玩家当场发现"盟友和敌人的颜色标反了"）。
        /// 现在一律以**和玩家的同盟关系**为准：`World.IsAlly(Player, x)`。
        /// </summary>
        private static readonly Color TintPlayer = new Color(0.60f, 0.76f, 1.00f, 1f);
        private static readonly Color TintAlly = new Color(0.60f, 1.00f, 0.72f, 1f);
        private static readonly Color TintFoe = new Color(1.00f, 0.64f, 0.56f, 1f);
        private static readonly Color TintFoe2 = new Color(0.80f, 0.64f, 1.00f, 1f);

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SpeedId = Animator.StringToHash("Speed");
        private static readonly int GatherId = Animator.StringToHash("Gather");
        private static readonly int AttackId = Animator.StringToHash("Attack");
        /// <summary>Init 里才建：MonoBehaviour 字段初始化器里建原生对象在编辑器批处理下会抛
        /// "CreateImpl is not allowed to be called from a MonoBehaviour constructor"。</summary>
        private MaterialPropertyBlock _block;

        private Color TeamTint(Team team)
        {
            return TeamTintFor(_world, team);
        }

        internal static Color TeamTintFor(World world, Team team)
        {
            if (team == Team.Player) return TintPlayer;
            if (world != null)
            {
                int side = world.Alliance[(int)team];
                if (side == 0) return TintAlly;
                if (side == 1) return TintFoe;
                return TintFoe2;
            }
            return TintFoe;
        }

        private World _world;
        private Camera _cam;
        private CameraRig _rig;
        private readonly Plane[] _frustum = new Plane[6];
        private GameObject _root;
        private readonly GameObject[] _prefab = new GameObject[5];
        /// <summary>每个 Prefab 的归一化缩放（统一身高 = TargetHeight）。</summary>
        private readonly float[] _prefabScale = new float[5];
        private readonly float[] _prefabHeight = new float[5];
        /// <summary>
        /// 每个兵种 Walk / Run 动画"脚不打滑"时对应的地面速度（米/秒），Init 时从剪辑采样算出来。
        /// 玩家 2026-12-14 反馈"农民的步伐和实际走过的距离不符，有漂移感"：以前动画永远按 1 倍速播，
        /// 逻辑速度却是 3~4.2 m/s，脚自然一路打滑。现在 Animator.speed = 实际速度 / 参考速度。
        /// </summary>
        private readonly float[] _walkRef = new float[5];
        private readonly float[] _runRef = new float[5];
        private readonly List<GameObject>[] _free = new List<GameObject>[5];
        private readonly Dictionary<int, Live> _live = new Dictionary<int, Live>(512);
        private readonly List<int> _expired = new List<int>(512);
        /// <summary>
        /// 新开一局时最多保留多少只旧高清对象跨局复用。池子跨局保留会让“总实例”永远只增不减，
        /// 2026-12-17 日志已经看到池 2008 / 本局新 900；这里在每局开头回收多余对象。
        /// </summary>
        public const int PoolRetainAtNewWorld = 400;
        /// <summary>自检用：Create 被调用了几次（包括从池里取）。稳定场面下这个数不应每帧增长。</summary>
        private int _createCalls;
        private int _newInstances;

        /// <summary>
        /// 本局新建高清实例上限（默认/测试值）。2026-12-17 玩家实机日志：0.9.0.94 把 803 个存活单位
        /// 直接触发成批次，但当时真正建出来的高清实例只有 320 个，原生内存只有 423MB。
        /// 说明“总单位数”不是内存成本；实际成本是高清实例数量。
        /// 以后只在真实新建的高清实例达到这个上限时回退，不再按存活单位总数误杀 6v6v6。
        /// </summary>
        public const int BatchFallbackInstanceThreshold = 900;
        private bool _batchFallback;
        /// <summary>
        /// 0.9.0.102 之后：BattleBootstrap 会打开真正的 VAT 渲染路径。
        /// 默认 false，保留旧的每兵一个 GameObject 路径，HdUnitCheck 的旧回归测试仍可跑。
        /// </summary>
        public static bool UseVat;
        private HdVatRenderer _vat;
        public bool VatActive { get { return UseVat && _vat != null && _vat.Ready; } }
        /// <summary>当前这帧 VAT 是否在投主光阴影（超过单位预算后改由批次低模代理）。</summary>
        public bool VatShadowsActive { get { return VatActive && _vat.ShadowsActive; } }

        public bool Ready { get; private set; }
        public bool BatchFallback { get { return _batchFallback; } }
        public int NewInstances { get { return _newInstances; } }
        public int PoolCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _free.Length; i++) n += _free[i].Count;
                return n;
            }
        }
        /// <summary>当前 HD 对象总数（活 + 池）。池会跨局保留，所以它可能大于本局新实例。</summary>
        public int TotalCount { get { return LiveCount + PoolCount; } }
        /// <summary>地图编辑器里要看见全图，和批次渲染的 editorView 一样跳过迷雾裁剪。</summary>
        public bool SuppressFog;

        /// <summary>当前真正在画的个数（给 `[渲染统计]` 用：区分"高清兵"和批次兵）。</summary>
        public int LiveCount { get { return VatActive ? _vat.VisibleCount : _live.Count; } }
        /// <summary>自检用：看有没有每帧反复从池里取/换单位。</summary>
        public int CreateCalls { get { return _createCalls; } }

        public void Init(World world, Camera cam)
        {
            _world = world;
            _cam = cam;
            _rig = cam != null ? cam.GetComponent<CameraRig>() : null;
            _block = new MaterialPropertyBlock();

            for (int i = 0; i < 5; i++)
            {
                _prefab[i] = Resources.Load<GameObject>("Models/UnitsKayKit/" + PrefabNames[i]);
                _free[i] = new List<GameObject>(8);
            }

            // 0 A.D. 资产目前只有两个：长枪兵（头+盔+枪）和农民（只有头）。
            // 其余兵种仍用 KayKit —— 混搭是暂时的，等弓/剑/骑补齐再统一。
            var spear = Resources.Load<GameObject>("Models/Units0AD/Spearman");
            if (spear != null) _prefab[3] = spear;
            else Debug.LogWarning("[高清] 没找到 Models/Units0AD/Spearman，长枪兵继续用 KayKit");

            var villager = Resources.Load<GameObject>("Models/Units0AD/Villager");
            if (villager != null) _prefab[0] = villager;
            else Debug.LogWarning("[高清] 没找到 Models/Units0AD/Villager，农民继续用 KayKit");

            var archer = Resources.Load<GameObject>("Models/Units0AD/Archer");
            if (archer != null) _prefab[2] = archer;
            else Debug.LogWarning("[高清] 没找到 Models/Units0AD/Archer，弓兵继续用 KayKit");

            var swordsman = Resources.Load<GameObject>("Models/Units0AD/Swordsman");
            if (swordsman != null) _prefab[1] = swordsman;
            else Debug.LogWarning("[高清] 没找到 Models/Units0AD/Swordsman，步兵继续用 KayKit");

            // 骑兵：0 A.D. 的马 + 骑手（2026-12-14）。找不到时留 KayKit 的骑士兜底。
            var cavalry = Resources.Load<GameObject>("Models/Units0AD/Cavalry");
            if (cavalry != null) _prefab[4] = cavalry;
            else Debug.LogWarning("[高清] 没找到 Models/Units0AD/Cavalry，骑兵继续用 KayKit");

            // 统一身高：KayKit 的 glb 是 3.4 米高、0 A.D. 的是 1.85 米，不归一化就会
            // "长枪兵只有半个农民高"（玩家 2026-12-13 反馈）。
            //
            // 量身高**不能**信包围盒：
            //   · `SkinnedMeshRenderer.bounds` 渲染前不更新，常常接近 0 → 算出 90 倍巨人；
            //   · `sharedMesh.bounds` 对 KayKit 只有 0.3 m（离真实 3.4 m 差 11 倍）。
            // 所以直接读网格顶点、按 world 矩阵算 Y 范围 —— 确定、离线和运行时一致。
            for (int i = 0; i < 5; i++)
            {
                _prefabScale[i] = 1f;
                _prefabHeight[i] = 0f;
                if (_prefab[i] == null) continue;

                float h = MeasureHeight(_prefab[i]);
                _prefabHeight[i] = h;
                if (h > 0.1f) _prefabScale[i] = TargetHeightFor(i) / h;

                // 步频参考是从实例化后的 Prefab 里量的。0 A.D. Prefab 通常已经在生成时
                // 归一到目标身高（缩放≈1），但 KayKit 兜底 Prefab 会在运行时再缩放；
                // 这里把同一份运行时缩放乘进去，避免兜底兵种多走/少走一截。
                _walkRef[i] = MeasureGaitSpeed(_prefab[i], false, i, _prefabScale[i]);
                _runRef[i] = MeasureGaitSpeed(_prefab[i], true, i, _prefabScale[i]);
            }
            Debug.Log("[高清] 归一化：长枪兵 " + _prefabHeight[3].ToString("0.00") + "m × "
                      + _prefabScale[3].ToString("0.00") + "，农民 " + _prefabHeight[0].ToString("0.00")
                      + "m × " + _prefabScale[0].ToString("0.00") + "，步兵 " + _prefabHeight[1].ToString("0.00")
                      + "m × " + _prefabScale[1].ToString("0.00") + "，目标 " + TargetHeight + " m");
            Debug.Log("[高清] 步频参考：农民 Walk " + _walkRef[0].ToString("0.00")
                      + " / Run " + _runRef[0].ToString("0.00")
                      + "，步兵 Walk " + _walkRef[1].ToString("0.00") + " / Run " + _runRef[1].ToString("0.00")
                      + "，长枪兵 Walk " + _walkRef[3].ToString("0.00") + " / Run " + _runRef[3].ToString("0.00")
                      + "，骑兵 Walk " + _walkRef[4].ToString("0.00") + " / Run " + _runRef[4].ToString("0.00") + " m/s");

            // 队伍色能不能生效取决于材质里有没有 `_Color`（Standard 有；glTF 的 PBR 材质可能没有）。
            // 这条日志是为了下次"改了颜色没反应"时不用猜。
            var tintProbe = _prefab[1] != null ? _prefab[1].GetComponentInChildren<Renderer>(true) : null;
            bool canTint = tintProbe != null && tintProbe.sharedMaterial != null
                           && tintProbe.sharedMaterial.HasProperty("_Color");
            Debug.Log("[高清] 队伍色：" + (canTint
                ? "材质支持 _Color（蓝=我方 绿=盟友 红=敌人，农民和士兵同一套规则）"
                : "材质没有 _Color，队伍色不生效（需要换材质或改用地面色环）"));

            Ready = _prefab[1] != null;
            if (!Ready)
            {
                Debug.LogWarning("[高清] 缺 KayKit Prefab（Resources/Models/UnitsKayKit）");
                return;
            }

            _root = new GameObject("HdUnits");
            _root.transform.SetParent(transform, false);

            if (UseVat)
            {
                try
                {
                    _vat = new HdVatRenderer();
                    if (!_vat.Build(_prefab, _prefabScale, _walkRef, _runRef))
                    {
                        _vat.Dispose();
                        _vat = null;
                        Debug.LogWarning("[高清VAT] 构建失败，退回每兵一个 SkinnedMeshRenderer");
                    }
                }
                catch (System.Exception e)
                {
                    if (_vat != null)
                    {
                        _vat.Dispose();
                        _vat = null;
                    }
                    _vat = null;
                    Debug.LogWarning("[高清VAT] 构建异常，退回每兵一个模型：" + e.Message);
                }
            }
        }

        public void SetWorld(World world)
        {
            _world = world;
            _batchFallback = false;
            if (_vat != null) _vat.Reset();
            // 每局重新计"本局新建实例"：上一局的大战已经把池子填满，新局应优先复用，
            // 不能因为上一局的累计数 >= 900 就整局强制批次渲染。池子仍保留（内存有上限）。
            _newInstances = 0;
            HideAll();
            if (_free[0] != null) TrimFreePool(PoolRetainAtNewWorld);
        }

        /// <summary>回收空池：按类型轮流丢弃，保留不超过 keep 只。用于开局/测试控制内存上限。</summary>
        public int TrimFreePool(int keep)
        {
            if (keep < 0) keep = 0;
            int total = 0;
            for (int t = 0; t < _free.Length; t++) total += _free[t].Count;
            int removed = 0;
            while (total > keep)
            {
                int pick = -1, largest = 0;
                for (int t = 0; t < _free.Length; t++)
                    if (_free[t].Count > largest) { largest = _free[t].Count; pick = t; }
                if (pick < 0) break;
                var go = _free[pick][_free[pick].Count - 1];
                _free[pick].RemoveAt(_free[pick].Count - 1);
                Destroy(go);
                total--;
                removed++;
            }
            if (removed > 0)
                Debug.Log("[高清] 新局回收费池 " + removed + " 只，保留 " + total + " 只（跨局复用上限）");
            return removed;
        }

        /// <summary>
        /// 量一个单位 Prefab 的**真实身高**（米）：取所有蒙皮网格的顶点，按各自的世界矩阵算 Y 范围。
        /// 不用包围盒 —— 两种包围盒都实测过不可靠（见 Init 里的注释）。
        /// </summary>
        public static float MeasureHeight(GameObject prefab)
        {
            if (prefab == null) return 0f;
            var go = Instantiate(prefab);
            float min = float.MaxValue, max = float.MinValue;
            var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int s = 0; s < smrs.Length; s++)
            {
                var mesh = smrs[s].sharedMesh;
                if (mesh == null) continue;
                var mtx = smrs[s].transform.localToWorldMatrix;
                var vs = mesh.vertices;
                for (int i = 0; i < vs.Length; i++)
                {
                    float y = mtx.MultiplyPoint3x4(vs[i]).y;
                    if (y < min) min = y;
                    if (y > max) max = y;
                }
            }
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
            return max > min ? max - min : 0f;
        }

        /// <summary>
        /// 量一段走/跑剪辑"脚贴着地面时向后蹬的速度"（米/秒），也就是这段动画不打滑时
        /// 角色该有的地面速度。采样办法（和 Blender 探针一致）：
        ///   1. 按 48 Hz 用 `AnimationClip.SampleAnimation` 取左右脚踝的世界坐标；
        ///   2. 只取脚底最低点以上 5 cm 内的帧（支撑相）；
        ///   3. 支撑相里脚的水平位移 × 采样率 = 地面速度；
        ///   4. 左右脚各取中位数再平均（抗单帧抖动）。
        /// 找不到脚骨/剪辑时返回 0，调用方退回不缩放的 1 倍速。
        /// </summary>
        public static float MeasureGaitSpeed(GameObject prefab, bool run, int type, float runtimeScale = 1f)
        {
            if (prefab == null) return 0f;
            var go = Instantiate(prefab);
            go.SetActive(true);

            float result = 0f;
            var anim = go.GetComponentInChildren<Animator>(true);
            var ctrl = anim != null ? anim.runtimeAnimatorController : null;
            if (ctrl != null)
            {
                AnimationClip clip = null;
                var clips = ctrl.animationClips;
                for (int c = 0; c < clips.Length; c++)
                {
                    var cl = clips[c];
                    if (cl == null || cl.length < 0.05f) continue;
                    string n = cl.name.ToLowerInvariant();
                    bool hit = run
                        ? (n.Contains("run") || n.Contains("gallop"))
                        : n.Contains("walk");
                    if (!hit) continue;
                    // 两个都命中时优先 0 A.D. 的原始名（run_relax / walk_relax）
                    if (clip == null || n.Contains(run ? "run_relax" : "walk_relax"))
                        clip = cl;
                }

                if (clip != null)
                {
                    Transform fl = null, fr = null;
                    // 采样根必须是 Animator 所在的那个模型（Prefab 多包了一层根，用根采样路径匹配不上）。
                    // 脚骨也要从这个模型下面找 —— 骑兵的 horse/rider 都有 foot 骨，不能跨模型混用。
                    var sampleRoot = anim.gameObject;
                    var all = sampleRoot.GetComponentsInChildren<Transform>(true);
                    for (int i = 0; i < all.Length; i++)
                    {
                        string n = all[i].name.ToLowerInvariant();
                        if (type == 4)
                        {
                            if (fl == null && n == "hoof_f_l") fl = all[i];
                            else if (fr == null && n == "hoof_f_r") fr = all[i];
                        }
                        else if (fl == null && n == "foot_l")
                            fl = all[i];
                        else if (fr == null && n == "foot_r")
                            fr = all[i];
                    }

                    if (fl != null || fr != null)
                    {
                        int samples = Mathf.Max(16, Mathf.CeilToInt(clip.length * 48f));
                        var pl = new Vector3[samples + 1];
                        var pr = new Vector3[samples + 1];
                        for (int i = 0; i <= samples; i++)
                        {
                            clip.SampleAnimation(sampleRoot, clip.length * i / samples);
                            if (fl != null) pl[i] = fl.position;
                            if (fr != null) pr[i] = fr.position;
                        }

                        float rate = samples / clip.length;
                        var footMedians = new List<float>(2);
                        if (fl != null) AddContactSpeed(pl, rate, footMedians);
                        if (fr != null) AddContactSpeed(pr, rate, footMedians);
                        if (footMedians.Count > 0)
                        {
                            float sum = 0f;
                            for (int i = 0; i < footMedians.Count; i++) sum += footMedians[i];
                            result = sum / footMedians.Count;
                        }
                    }
                }
            }

            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
            result *= Mathf.Max(0.01f, runtimeScale);
            return result > 0.15f ? Mathf.Min(result, 100f) : 0f;
        }

        private static void AddContactSpeed(Vector3[] pts, float rate, List<float> into)
        {
            float minY = float.MaxValue;
            for (int i = 0; i < pts.Length; i++) if (pts[i].y < minY) minY = pts[i].y;
            float th = minY + 0.05f;      // 5 cm：脚踝贴地
            var speeds = new List<float>(16);
            for (int i = 1; i < pts.Length; i++)
            {
                if (pts[i - 1].y > th || pts[i].y > th) continue;
                float dx = pts[i].x - pts[i - 1].x;
                float dz = pts[i].z - pts[i - 1].z;
                speeds.Add((float)System.Math.Sqrt(dx * dx + dz * dz) * rate);
            }
            if (speeds.Count == 0) return;
            speeds.Sort();
            into.Add(speeds[speeds.Count / 2]);
        }

        private void Update()
        {
            long perf = PerfAudit.Start();
            UpdateBody();
            PerfAudit.Add(PerfAudit.HdUnits, perf);
        }

        private void UpdateBody()
        {
            if (!Ready || _world == null) return;

            if (GameSettings.RenderStyle != RenderStyle.Hd)
            {
                HideAll();
                return;
            }

            if (VatActive)
            {
                _batchFallback = false;
                long perfVat = PerfAudit.Start();
                _vat.Render(_world, _cam, _rig, SuppressFog);
                PerfAudit.Add(PerfAudit.HdVat, perfVat);
                return;
            }

            // 0 = 玩家主动关闭保护。默认 900，宽松 1800（设置里可改）。
            int hdLimit = GameSettings.HdBudgetLimit;
            if (!_batchFallback && hdLimit > 0 && _newInstances >= hdLimit)
            {
                FallbackToBatch(hdLimit);
                return;
            }
            if (_batchFallback) return;

            float now = Time.time;
            // 尸体动画的起点是 World.Time（模拟时钟），这里不能再用实时 Time.time：
            // 2×/4× 倍速下游戏时间比实时快，DeadAt 会跑到 now 前面，尸体就会"站着不倒下"。
            float simNow = _world.Time;
            int fogged = 0;
            int offscreen = 0;
            bool cull = _cam != null;
            if (cull) GeometryUtility.CalculateFrustumPlanes(_cam, _frustum);

            for (int i = 0; i < _world.Units.Count; i++)
            {
                if (hdLimit > 0 && _newInstances >= hdLimit)
                {
                    FallbackToBatch(hdLimit);
                    return;
                }
                var u = _world.Units[i];
                if (!u.Alive) continue;

                // 距离 LOD：近景用高清，远景交给批次层画。与 RenderBatches 共用 HdLod，
                // 所以两边不会出现"高清和批次各画一半"或都画/都不画。编辑器里强制全部高清。
                if (!HdLod.Near(_rig, _cam, u.X, u.Z, SuppressFog))
                {
                    Live far;
                    if (_live.TryGetValue(u.Id, out far)) far.LastSeen = now - GraceSeconds - 1f;
                    offscreen++;
                    continue;
                }

                if (!SuppressFog && GameSettings.Fog && !_world.IsVisible(u.X, u.Z)) { fogged++; continue; }

                var p = new Vector3(u.X, 0f, u.Z);
                if (cull)
                {
                    // 像素级精确裁剪不必；留 4 米余量，保证屏幕边缘、贴地/高单位的包围盒不被误杀。
                    var bounds = new Bounds(new Vector3(u.X, 1.5f, u.Z), new Vector3(8f, 8f, 8f));
                    if (!GeometryUtility.TestPlanesAABB(_frustum, bounds)) { offscreen++; continue; }
                }

                Live live;
                if (!_live.TryGetValue(u.Id, out live))
                {
                    live = Create(u.Type);
                    if (live == null) continue;
                    _live[u.Id] = live;
                }

                live.LastSeen = now;
                live.Tr.position = p;
                live.Tr.rotation = FaceRotation(u, live.Tr.rotation, Time.deltaTime);

                // 队伍色：只在换队/第一次出现时写一次 PropertyBlock（每帧写 80 个也不贵，
                // 但没必要）。玩家看蓝、盟友看绿、敌人看红。
                if (live.LastTeam != (int)u.Team)
                {
                    live.LastTeam = (int)u.Team;
                    ApplyTeamTint(live, u.Team);
                }

                if (live.Anims != null && live.Anims.Length > 0)
                {
                    // Speed → 控制器分三档：<0.6 待机、0.6~4.5 走路、>4.5 跑。
                    // 农民只有 3.5（走路），士兵 8（跑），这样"农民迈步、士兵冲锋"看得出来。
                    float speed;
                    float playback = 1f;
                    switch (u.State)
                    {
                        case UnitState.Moving:
                            speed = u.Type == UnitType.Peasant ? 3.5f : 8f;
                            playback = GaitPlayback(u, live.Type, false, GroundSpeed(u));
                            break;
                        case UnitState.Returning:
                            speed = 3.5f;       // 背着资源走回仓库，也是走路
                            playback = GaitPlayback(u, live.Type, true, GroundSpeed(u));
                            break;
                        default:
                            speed = 0f;
                            break;
                    }
                    bool gather = u.State == UnitState.Gathering;
                    if (u.State == UnitState.Attacking) live.AttackUntil = now + AttackHoldSeconds;
                    bool attack = now < live.AttackUntil;
                    bool speedChanged = !live.AnimInit || !Mathf.Approximately(live.AnimSpeed, speed);
                    bool playbackChanged = !live.AnimInit || !Mathf.Approximately(live.AnimPlayback, playback);
                    bool gatherChanged = !live.AnimInit || live.AnimGather != gather;
                    bool attackChanged = !live.AnimInit || live.AnimAttack != attack;
                    if (speedChanged || playbackChanged || gatherChanged || attackChanged)
                    {
                        for (int a = 0; a < live.Anims.Length; a++)
                        {
                            var anim = live.Anims[a];
                            if (anim == null) continue;
                            if (speedChanged) anim.SetFloat(SpeedId, speed);
                            // 脚不打滑：逻辑速度 / 这段动画自身的参考速度。攻击/采集回到 1 倍速。
                            if (playbackChanged) anim.speed = playback;
                            if (gatherChanged) anim.SetBool(GatherId, gather);
                            if (attackChanged) anim.SetBool(AttackId, attack);
                        }
                        live.AnimInit = true;
                        live.AnimSpeed = speed;
                        live.AnimPlayback = playback;
                        live.AnimGather = gather;
                        live.AnimAttack = attack;
                    }
                }
            }

            // 超过宽限时间的收回去（对象留在池子里，下次同兵种直接复用）
            // 刚死的单位：从 Remains 里接管，播 CorpseSeconds 倒地下沉，别啪一下消失（玩家 2026-12-14）。
            for (int i = 0; i < _world.Remains.Count; i++)
            {
                var du = _world.Remains[i] as Unit;
                if (du == null) continue;
                Live deadLive;
                if (!_live.TryGetValue(du.Id, out deadLive) || deadLive.Dead || deadLive.DeathDone) continue;
                deadLive.Dead = true;
                deadLive.DeadAt = du.DiedAt;
                deadLive.DeadRot = deadLive.Tr.rotation;
                deadLive.DeadPos = deadLive.Tr.position;
                deadLive.LastSeen = now;
                if (deadLive.Anims != null)
                {
                    for (int a = 0; a < deadLive.Anims.Length; a++)
                    {
                        var da = deadLive.Anims[a];
                        if (da == null) continue;
                        da.SetFloat(SpeedId, 0f);
                        da.SetBool(AttackId, false);
                        da.SetBool(GatherId, false);
                        da.speed = 0f;
                    }
                }
            }

            // 倒地动画：CorpseSeconds 内绕本地 X 轴倒 90°，同时下沉 0.35 m。
            foreach (var kv in _live)
            {
                var live = kv.Value;
                if (!live.Dead) continue;
                float t = Mathf.Clamp01((simNow - live.DeadAt) / CorpseSeconds);
                if (t >= 1f)
                {
                    // 下一段回收逻辑会把它还回池子
                    live.Dead = false;
                    live.DeathDone = true;
                    live.LastSeen = now - GraceSeconds - 1f;
                    continue;
                }
                float e = t * t * (3f - 2f * t);
                live.Tr.rotation = live.DeadRot * Quaternion.AngleAxis(90f * e, Vector3.right);
                live.Tr.position = live.DeadPos + new Vector3(0f, -0.35f * e, 0f);
            }

            _expired.Clear();
            foreach (var kv in _live)
            {
                if (now - kv.Value.LastSeen <= GraceSeconds || kv.Value.Dead) continue;
                _expired.Add(kv.Key);
            }
            for (int i = 0; i < _expired.Count; i++)
            {
                int id = _expired[i];
                var live = _live[id];
                _live.Remove(id);
                live.Go.SetActive(false);
                _free[live.Type].Add(live.Go);
            }

            // 一个都没画出来时打个日志说明原因（全在迷雾里/全在 LOD 远景也算正常）。
            if (_live.Count == 0 && !_loggedEmpty && _world.Units.Count > 0)
            {
                _loggedEmpty = true;
                Debug.Log("[高清] 本帧高清 0：单位 " + _world.Units.Count + "，迷雾 " + fogged
                          + "，镜头外或远景 " + offscreen);
            }
        }

        private void FallbackToBatch(int limit)
        {
            if (_batchFallback) return;
            _batchFallback = true;
            int units = _world != null ? _world.Units.Count : 0;
            HideAll();
            Debug.LogWarning("[高清] 本局新建高清实例已达保护上限 " + _newInstances + "/" + limit
                             + "（存活单位 " + units
                             + "），切换为批次渲染（不再创建高清实例）");
        }

        private bool _loggedEmpty;

        private Live Create(UnitType type)
        {
            _createCalls++;
            int t = Mathf.Clamp((int)type, 0, 4);
            GameObject go = null;
            var pool = _free[t];
            if (pool.Count > 0)
            {
                go = pool[pool.Count - 1];
                pool.RemoveAt(pool.Count - 1);
            }
            if (go == null)
            {
                var prefab = _prefab[t];
                if (prefab == null) return null;
                go = Instantiate(prefab, _root.transform);
                _newInstances++;
                go.name = "HD_" + PrefabNames[t];
                go.transform.localScale = Vector3.one * _prefabScale[t];

                // 高清蒙皮模型不直接投 shadow map（逐只投影太贵）；开阴影时由批次层用
                // ShadowsOnly 的低模代理投，高清模型仍接收阴影以保持观感。
                var rs = go.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < rs.Length; r++)
                {
                    rs[r].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rs[r].receiveShadows = true;
                }

                // 蒙皮网格的包围盒默认"离开屏幕就不更新"（updateWhenOffscreen = false），
                // 相机一变角度就可能用上一帧的旧盒子做剔除，整只兵啪一下消失。这里两个都堵上：
                // 每帧更新包围盒 + 给一个足够大的本地盒子（2.2 m 身高 + 长枪/马匹的余量）。
                var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int s = 0; s < smrs.Length; s++)
                {
                    smrs[s].updateWhenOffscreen = true;
                    smrs[s].localBounds = new Bounds(new Vector3(0f, 2.5f, 0f), new Vector3(4f, 6f, 4f));
                }
            }

            go.SetActive(true);
            var live = new Live
            {
                Go = go,
                Tr = go.transform,
                Anims = go.GetComponentsInChildren<Animator>(true),
                Type = t,
                LastSeen = Time.time,
            };
            if (t == 4)
            {
                // 拆分后的骑兵 Prefab：horse + rider 两个子模型。骑手自己播骑乘动画，
                // 每帧把它的 hip 对齐到马的 prop_rider（见 LateUpdate）。
                var horseTr = FindDeep(go.transform, "horse");
                var riderTr = FindDeep(go.transform, "rider");
                if (horseTr != null && riderTr != null)
                {
                    live.Saddle = FindDeep(horseTr, "prop_rider");
                    live.RiderHip = FindDeep(riderTr, "hip");
                    live.RiderModel = riderTr;
                }
            }
            return live;
        }

        /// <summary>Animator 在 Update 里只设参数；骨骼姿态要到 LateUpdate 才更新完，
        /// 所以骑手对鞍骨的贴合放在 LateUpdate（否则会读到上一帧的姿态）。</summary>
        private void LateUpdate()
        {
            if (!Ready || _world == null) return;
            if (GameSettings.RenderStyle != RenderStyle.Hd) return;
            foreach (var kv in _live)
            {
                var live = kv.Value;
                if (live.Dead || live.RiderModel == null || live.Saddle == null || live.RiderHip == null) continue;
                Vector3 delta = live.Saddle.position - live.RiderHip.position;
                live.RiderModel.position += delta;
            }
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            for (int i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name == name) return c;
                var hit = FindDeep(c, name);
                if (hit != null) return hit;
            }
            if (root.name == name) return root;
            return null;
        }

        /// <summary>给一个已经建好的实例写队伍色（乘色）。共享材质不动，所以不同队伍的实例互不影响。
        /// **只染布料**：0 A.D. 是给"玩家色通道"上色（actor 里 `player_trans_*` 材质只染衣服的那块），
        /// 我们拿不到那套材质，所以按材质名筛出袍子/裙子，皮肤、金属、木头都不动 ——
        /// 整身乘色会把农民染成一个蓝人（玩家 2026-12-14："染色能不能更真实一点"）。</summary>
        private void ApplyTeamTint(Live live, Team team)
        {
            if (live.Go == null) return;
            Color c = TeamTint(team);
            _block.SetColor(ColorId, c);
            var rs = live.Go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                var mats = rs[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null || !IsCloth(mats[m])) continue;
                    rs[i].SetPropertyBlock(_block, m);
                }
            }
        }

        /// <summary>布料材质判定：0 A.D. 的袍子材质名形如 `tunic_01_01.png@m_tunic_short`。</summary>
        internal static bool IsCloth(Material m)
        {
            string n = m.name.ToLowerInvariant();
            return n.Contains("tunic") || n.Contains("dress") || n.Contains("cloth")
                   || n.Contains("robe") || n.Contains("skirt");
        }

        private static Quaternion FaceRotation(Unit u, Quaternion fallback)
        {
            float dx = u.X - u.PrevX, dz = u.Z - u.PrevZ;
            if (dx * dx + dz * dz < 1e-6f) return fallback;
            return Quaternion.LookRotation(new Vector3(dx, 0f, dz), Vector3.up);
        }

        /// <summary>
        /// 朝向：优先用模拟层给的 FaceX/FaceZ（站着打架/采集时也会对着目标），
        /// 再按 720°/s 平滑转过去，避免目标切换时瞬间翻面。
        /// </summary>
        internal static Quaternion FaceRotation(Unit u, Quaternion fallback, float dt)
        {
            float fx = u.FaceX, fz = u.FaceZ;
            if (fx * fx + fz * fz < 1e-6f)
            {
                fx = u.X - u.PrevX;
                fz = u.Z - u.PrevZ;
                if (fx * fx + fz * fz < 1e-6f) return fallback;
            }
            var target = Quaternion.LookRotation(new Vector3(fx, 0f, fz), Vector3.up);
            return Quaternion.RotateTowards(fallback, target, 720f * Mathf.Max(0f, dt));
        }

        /// <summary>
        /// 逻辑层一拍（20 Hz）真实走过的水平距离。动画必须跟**这个**同步，不能跟
        /// `Def.Speed` 同步：玩家在参数面板里改移速、单位被墙/人群减速、到达终点前最后
        /// 半格只走一半，都只有实际位移才是对的。这样自定义速度、卡墙、短距离移动
        /// 三种情况才是同一个公式，不会各自漂移。
        /// </summary>
        internal static float GroundSpeed(Unit u)
        {
            float dx = u.X - u.PrevX;
            float dz = u.Z - u.PrevZ;
            return (float)System.Math.Sqrt(dx * dx + dz * dz) / ReplayRunner.Dt;
        }

        /// <summary>走路/跑步时 Animator.speed = 实际地面速度 / 这段动画的参考速度。</summary>
        private float GaitPlayback(Unit u, int prefabType, bool walkClip, float actualSpeed)
        {
            bool useWalk = walkClip || u.Type == UnitType.Peasant;
            float reference = useWalk ? _walkRef[prefabType] : _runRef[prefabType];
            return GaitPlaybackScale(actualSpeed, reference);
        }

        /// <summary>
        /// 地面速度 → Animator.speed 的唯一公式。自检也调用它，保证"把速度填到上限
        /// 时不会偷偷被旧钳制截断"；正常可调范围（1~50 m/s）里比例就是精确的 速度/参考速。
        /// </summary>
        public static float GaitPlaybackScale(float groundSpeed, float reference)
        {
            if (reference <= 0.05f) return 1f;
            // 不再用 0.35~3.5 的窄钳制：参数面板允许 1~50 m/s，钳制会把"自定义速度"直接
            // 变成另一种漂移。只保留防止零/负数和极端异常的护栏，正常可调范围全部按真实比例播。
            return Mathf.Clamp(groundSpeed / reference, 0.02f, 100f);
        }

        private void HideAll()
        {
            foreach (var kv in _live)
            {
                var live = kv.Value;
                if (live.Go == null) continue;
                live.Go.SetActive(false);
                _free[live.Type].Add(live.Go);   // 回池子，别丢
            }
            _live.Clear();
        }

        private void OnDestroy()
        {
            if (_vat != null)
            {
                _vat.Dispose();
                _vat = null;
            }
        }

        /// <summary>自检用：批处理里没有 Update 循环，手动跑一拍。</summary>
        public void DebugUpdateOnce()
        {
            Update();
        }
    }

    /// <summary>
    /// 高清/批次的距离切换。HdUnits 和 BattleBootstrap.RenderBatches 都调这里，
    /// 半径随正交缩放变化，避免"镜头拉远后高清还全画"和"两边判断不一致"。
    /// </summary>
    public static class HdLod
    {
        /// <summary>
        /// 可见高模兵上限收紧后的半径；float.MaxValue 表示不限制。
        /// 2026-12-26：之前只按镜头半径判远近，镜头一拉远，屏幕内高模兵可以涨到一千以上；
        /// 现在超出「高清保护」实例上限时只保留最近的那批，外圈可见兵由批次低模接管。
        /// </summary>
        private static float _budgetRadius = float.MaxValue;
        private static float _nextBudgetAt;
        private static readonly List<float> _budgetDists = new List<float>(1024);
        private static readonly Plane[] _budgetFrustum = new Plane[6];
        public static float BudgetRadius { get { return _budgetRadius; } }

        public static float Radius(Camera cam, CameraRig rig)
        {
            float zoom = rig != null ? rig.Zoom : (cam != null ? cam.orthographicSize : 16f);
            // 2026-12-18 玩家截图：视野边缘的兵也被降成批次几何体，视觉上不可接受。
            // 大半径按“屏幕对角线可覆盖”给：正交高度 zoom，横向 aspect×zoom，
            // 俯角58°时地面纵深约1.18×zoom，对角线约2.2×zoom；再加20m余量覆盖旋转镜头。
            // 默认屏幕内走高清；只有可见高清兵超过「高清保护」上限时，UpdateBudget 才会
            // 把 _budgetRadius 收紧，外圈再交给批次低模（避免镜头拉远后上千个高模兵）。
            return Mathf.Max(24f, zoom * 2.2f + 20f);
        }

        /// <summary>
        /// 每 0.25s 按可见（含迷雾/视锥筛选）高模候选数收紧一次距离预算。
        /// 计数用未收紧的基础半径，避免"收紧后数量达标→下一帧放开"的来回跳。
        /// cap 来自设置的「高清保护」；0 = 不限制。
        /// </summary>
        public static void UpdateBudget(World world, CameraRig rig, Camera cam, bool forceNear, int cap)
        {
            if (forceNear || rig == null || world == null || cap <= 0 || world.Units.Count <= cap)
            {
                _budgetRadius = float.MaxValue;
                return;
            }
            float now = Time.unscaledTime;
            if (now < _nextBudgetAt) return;
            _nextBudgetAt = now + 0.25f;

            float baseR = Radius(cam, rig);
            float baseR2 = baseR * baseR;
            bool cull = cam != null;
            if (cull) GeometryUtility.CalculateFrustumPlanes(cam, _budgetFrustum);
            bool fog = GameSettings.Fog;
            _budgetDists.Clear();
            for (int i = 0; i < world.Units.Count; i++)
            {
                var u = world.Units[i];
                if (!u.Alive) continue;
                if (fog && u.Team != Team.Player && !world.IsVisible(u.X, u.Z)) continue;
                float dx = u.X - rig.FocusX;
                float dz = u.Z - rig.FocusZ;
                float d2 = dx * dx + dz * dz;
                if (d2 > baseR2) continue;
                if (cull && !GeometryUtility.TestPlanesAABB(_budgetFrustum,
                        new Bounds(new Vector3(u.X, 1.5f, u.Z), new Vector3(8f, 8f, 8f))))
                    continue;
                _budgetDists.Add(d2);
            }

            if (_budgetDists.Count <= cap)
            {
                _budgetRadius = float.MaxValue;
                return;
            }
            _budgetDists.Sort();
            float r = Mathf.Sqrt(_budgetDists[cap - 1]) + 2f;
            _budgetRadius = Mathf.Min(baseR, r);
        }

        public static bool Near(CameraRig rig, Camera cam, float x, float z, bool forceNear)
        {
            if (forceNear || rig == null) return true;
            float r = Radius(cam, rig);
            if (_budgetRadius < r) r = _budgetRadius;
            float dx = x - rig.FocusX;
            float dz = z - rig.FocusZ;
            return dx * dx + dz * dz <= r * r;
        }
    }
}
