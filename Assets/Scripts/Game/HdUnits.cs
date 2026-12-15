using System.Collections.Generic;
using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 高清单位渲染（2026-12-13 第四版：按单位 id 复用实例）。
    ///
    /// 每个兵种一个 Prefab + Animator（Idle/Walk/Run/Attack/Death），由 UnitState 驱动。
    /// 只渲染 90 米内、最多 160 个；万兵渲染（VAT + LOD）还没做。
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
        /// <summary>
        /// 同时存在的蒙皮实例上限。以前是 80 —— 大图上单位超过 80 个时，**排在后面的那些兵
        /// 永远不会被创建**；相机一转，超出 MaxDistance 的单位换了一批，于是玩家看到
        /// "这个角度只有农民、那个角度只有士兵"（2026-12-14 反馈）。现在按单位数留足，
        /// 并且满了以后按"最久没出现"淘汰，不会再有单位被静默丢掉。
        /// </summary>
        private const int Capacity = 192;
        /// <summary>**水平**可视半径（米）。不能用三维距离：正交镜头拉远后相机高度就有几十米，
        /// 用 (单位 - 相机) 的三维距离会把全场都判成"太远"（2026-12-13 实测高清兵 0 个）。</summary>
        private const float MaxDistance = 80f;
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
        /// <summary>离开视野多久才真正回收：太短会在 60 米边界上闪。</summary>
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

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

        private Color TeamTint(Team team)
        {
            if (team == Team.Player) return TintPlayer;
            if (_world != null && _world.IsAlly(Team.Player, team)) return TintAlly;
            return TintFoe;
        }

        private World _world;
        private Camera _cam;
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
        private readonly Dictionary<int, Live> _live = new Dictionary<int, Live>(Capacity);
        private readonly List<int> _expired = new List<int>(Capacity);

        public bool Ready { get; private set; }

        /// <summary>当前真正在画的个数（给 `[渲染统计]` 用：区分"高清兵"和批次兵）。</summary>
        public int LiveCount { get { return _live.Count; } }

        public void Init(World world, Camera cam)
        {
            _world = world;
            _cam = cam;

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
        }

        public void SetWorld(World world)
        {
            _world = world;
            HideAll();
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
            if (!Ready || _world == null || _cam == null) return;

            if (GameSettings.RenderStyle != RenderStyle.Hd)
            {
                HideAll();
                return;
            }

            float now = Time.time;
            // 尸体动画的起点是 World.Time（模拟时钟），这里不能再用实时 Time.time：
            // 2×/4× 倍速下游戏时间比实时快，DeadAt 会跑到 now 前面，尸体就会"站着不倒下"。
            float simNow = _world.Time;
            var camPos = _cam.transform.position;
            float maxSq = MaxDistance * MaxDistance;
            int tooFar = 0, fogged = 0;

            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;

                // 只比水平距离（见 MaxDistance 的注释）
                float dx = u.X - camPos.x, dz = u.Z - camPos.z;
                if (dx * dx + dz * dz > maxSq) { tooFar++; continue; }
                if (GameSettings.Fog && !_world.IsVisible(u.X, u.Z)) { fogged++; continue; }

                var p = new Vector3(u.X, 0f, u.Z);

                Live live;
                if (!_live.TryGetValue(u.Id, out live))
                {
                    // 满员时**淘汰最久没出现的那一个**（把它的对象还回池子），而不是直接跳过 ——
                    // 跳过就等于这个兵这一帧凭空消失，而且消失的总是列表后面那几个。
                    if (_live.Count >= Capacity) EvictOldest(now);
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
                    for (int a = 0; a < live.Anims.Length; a++)
                    {
                        var anim = live.Anims[a];
                        if (anim == null) continue;
                        anim.SetFloat("Speed", speed);
                        // 脚不打滑：逻辑速度 / 这段动画自身的参考速度。攻击/采集回到 1 倍速。
                        anim.speed = playback;
                        anim.SetBool("Gather", u.State == UnitState.Gathering);
                        if (u.State == UnitState.Attacking) live.AttackUntil = now + AttackHoldSeconds;
                        anim.SetBool("Attack", now < live.AttackUntil);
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
                        da.SetFloat("Speed", 0f);
                        da.SetBool("Attack", false);
                        da.SetBool("Gather", false);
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

            // 一个都没画出来时打个日志说明原因（别下次又在日志里猜"高清兵 0"）
            if (_live.Count == 0 && !_loggedEmpty && _world.Units.Count > 0)
            {
                _loggedEmpty = true;
                Debug.LogWarning("[高清] 一个兵都没画：单位 " + _world.Units.Count + "，太远 " + tooFar
                                 + "，迷雾 " + fogged + "，相机高度 " + camPos.y.ToString("0.0")
                                 + "，半径 " + MaxDistance + " 米");
            }
        }

        private bool _loggedEmpty;

        /// <summary>满员时淘汰"最久没出现"的实例，把对象还回它自己的类型池。</summary>
        private void EvictOldest(float now)
        {
            int victim = -1;
            float oldest = float.MaxValue;
            foreach (var kv in _live)
            {
                if (kv.Value.LastSeen < oldest)
                {
                    oldest = kv.Value.LastSeen;
                    victim = kv.Key;
                }
            }
            if (victim < 0) return;
            var live = _live[victim];
            _live.Remove(victim);
            if (live.Go != null)
            {
                live.Go.SetActive(false);
                _free[live.Type].Add(live.Go);
            }
        }

        private Live Create(UnitType type)
        {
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
                go.name = "HD_" + PrefabNames[t];
                go.transform.localScale = Vector3.one * _prefabScale[t];

                // 不投影、不接收阴影：几十个蒙皮模型各投一遍阴影是这里最贵的一项，
                // 关掉能明显回帧（2026-12-13 玩家报 40~50 fps）
                var rs = go.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < rs.Length; r++)
                {
                    rs[r].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rs[r].receiveShadows = false;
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
        private static bool IsCloth(Material m)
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
        private static Quaternion FaceRotation(Unit u, Quaternion fallback, float dt)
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
        private static float GroundSpeed(Unit u)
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
    }
}
