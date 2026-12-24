using System.Collections.Generic;
using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 高清建筑渲染（2026-12-13 第三版）：FingerEmpire 建筑包，**按等级换模型 + 队伍色**。
    ///
    /// 和单位的区别：建筑数量少（几十座），可以直接每座一个 GameObject，不需要实例化批次。
    /// Prefab 由 `FingerBuildingBuilder` 生成：底面归一化 1×1、脚底 y=0，
    /// 命名 `<Type>_Lv<1..3>`；运行时按 (size, h/h0, size) 缩放，h0 从 Prefab 包围盒反算。
    ///
    /// 队伍色只染名字里带 `team` 的材质（这个包把屋顶瓦片/布幔做成了队伍色通道）。
    /// 以前的写法是整身乘色，会把石墙木梁一起洗掉，所以一直没开；现在按材质名精确挑。
    /// </summary>
    public sealed class HdBuildings : MonoBehaviour
    {
        private const int Types = 7;
        private const int MaxLevel = 3;
        /// <summary>
        /// 箭塔三档的目标世界高度（米）。玩家 2026-12-14："箭塔 Lv1 太大了，升级之后又变得有点小了"。
        /// 现在每级统一按"目标高度 / 模型每米底面高度"反算占地，保证 Lv1 &lt; Lv2 &lt; Lv3，
        /// 而不是三档各按自己的占地归一（Lv1 8.5 m、Lv2 3 m、Lv3 2.8 m）。
        /// HdBuildingCheck 会按这三个数验证。
        /// </summary>
        public static readonly float[] TowerTargetHeight = { 6.0f, 7.0f, 8.0f };
        /// <summary>瞭望塔复用箭塔模型，但整体更矮、更小；占地仍是 1×1。</summary>
        public static readonly float[] WatchtowerTargetHeight = { 4.0f, 4.5f, 5.0f };

        private static int HdArtType(BuildingType type)
        {
            return type == BuildingType.Watchtower ? (int)BuildingType.Tower : (int)type;
        }

        private World _world;
        private Camera _cam;
        private GameObject _root;

        private readonly GameObject[,] _prefab = new GameObject[Types, MaxLevel];
        private readonly float[,] _h0 = new float[Types, MaxLevel];
        private readonly List<PoolItem>[,] _pool = new List<PoolItem>[Types, MaxLevel];
        private readonly Dictionary<Material, Material[]> _teamCache = new Dictionary<Material, Material[]>();
        private readonly List<Ghost> _ghosts = new List<Ghost>(8);
        private int _frame;
        /// <summary>倒塌过渡时长（按模拟时间）。建筑一直和批次层一样用 World.Time，没有死亡时钟错位问题。</summary>
        public const float CollapseSeconds = 1.25f;

        private sealed class Ghost
        {
            public PoolItem Item;
            public float T0;
            public Vector3 BasePos;
            public Vector3 BaseScale;
        }

        // 队伍色是**乘**在队伍色贴图上的（`team_shingle`/`team_cloth`/`team_thatch`），
        // 所以别用高饱和的纯色：那会把屋顶瓦片烧成一片亮红（玩家 2026-12-14："敌人建筑的红色太亮了"）。
        // 现在都压到"染过的布/瓦"那个明度，远看仍然一眼能分敌我。
        private static readonly Color TeamBlue = new Color(0.34f, 0.47f, 0.72f);
        private static readonly Color TeamAlly = new Color(0.28f, 0.58f, 0.52f);
        private static readonly Color TeamRed = new Color(0.60f, 0.25f, 0.21f);
        private static readonly Color TeamPurple = new Color(0.44f, 0.29f, 0.60f);

        private sealed class PoolItem
        {
            public GameObject Go;
            public int Team = -1;
            /// <summary>最近一次被使用的帧号：帧末据此收起没用到的。</summary>
            public int Frame = -1;
        }

        public bool Ready { get; private set; }
        /// <summary>地图编辑器里要看见全图，和批次渲染的 editorView 一样跳过迷雾裁剪。</summary>
        public bool SuppressFog;

        /// <summary>这一帧真正画出来的栋数（给 `[渲染统计]` 用）。</summary>
        public int LiveCount { get; private set; }

        public void Init(World world, Camera cam)
        {
            _world = world;
            _cam = cam;

            _root = new GameObject("HdBuildings");
            _root.transform.SetParent(transform, false);

            for (int t = 0; t < Types; t++)
            {
                for (int lv = 0; lv < MaxLevel; lv++)
                {
                    string name = ((BuildingType)t).ToString() + "_Lv" + (lv + 1);
                    var p = Resources.Load<GameObject>("Models/BuildingsFinger/" + name);
                    _prefab[t, lv] = p;
                    _pool[t, lv] = new List<PoolItem>(4);
                    _h0[t, lv] = 1f;
                    if (p == null) continue;

                    var probe = Instantiate(p);
                    // 必须 includeInactive + 合并所有 Renderer：旧写法在 SetActive(false) 之后
                    // 用 GetComponentInChildren<Renderer>() 会拿到 null，h0 恒等于 1，
                    // 结果箭塔被纵向拉了 3.8 倍、农场被压成煎饼。
                    var rs = probe.GetComponentsInChildren<Renderer>(true);
                    bool has = false;
                    Bounds bb = default(Bounds);
                    for (int i = 0; i < rs.Length; i++)
                    {
                        if (!has) { bb = rs[i].bounds; has = true; }
                        else bb.Encapsulate(rs[i].bounds);
                    }
                    if (has && bb.size.y > 0.05f) _h0[t, lv] = bb.size.y;
                    probe.SetActive(false);
                    Destroy(probe);
                }
            }

            int have = 0;
            for (int t = 0; t < Types; t++)
                if (_prefab[t, 0] != null) have++;

            Ready = have >= Types;
            if (!Ready)
                Debug.LogWarning("[高清建筑] Prefab 不齐（" + have + "/" + Types + "），高清建筑档退回旧模型");
            else
                Debug.Log("[高清建筑] Lv1~" + MaxLevel + " 就绪，队伍色材质 "
                          + (_teamCache.Count > 0 ? "已缓存" : "按需生成"));
        }

        public void SetWorld(World world)
        {
            _world = world;
            HideAll();
        }

        private void Update()
        {
            if (!Ready || _world == null) return;

            if (EffectiveStyle() != BuildingStyle.Hd)
            {
                HideAll();
                return;
            }

            // 以前这里是"每帧全部 SetActive(false) 再逐个开"：几十座楼每帧两次
            // SetActive，会让渲染器反复注销/注册，帧率掉得厉害（玩家反馈 200 → 60）。
            // 现在只给"这一帧用到的"打标记，帧末把没打标记的收起来。
            _frame++;
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive) continue;
                if (!SuppressFog && GameSettings.Fog && b.Team != Team.Player && !_world.IsVisible(b.X, b.Z)) continue;

                int t = HdArtType(b.Type);
                if (t < 0 || t >= Types) continue;
                int lv = Mathf.Clamp(b.Level, 1, MaxLevel) - 1;
                if (_prefab[t, lv] == null) continue;

                var item = Take(t, lv, TeamIndex(b.Team), _frame);
                if (item == null) continue;
                ApplyBuildingTransform(item, b);
            }

            // 被拆/被打掉的建筑：从 Remains 接管，播 CollapseSeconds（1.25 秒）"压扁下沉"，别瞬间消失。
            SpawnCollapseGhosts();
            UpdateCollapseGhosts();

            // 帧末清理：这一帧没被用到的（建筑被拆 / 进了迷雾）收起来
            LiveCount = 0;
            for (int t = 0; t < Types; t++)
                for (int lv = 0; lv < MaxLevel; lv++)
                {
                    var list = _pool[t, lv];
                    if (list == null) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var it = list[i];
                        if (it.Frame == _frame) { LiveCount++; continue; }
                        if (it.Go.activeSelf) it.Go.SetActive(false);
                    }
                }
        }

        /// <summary>活着的建筑按等级/进度摆好位置与缩放（干净建筑与倒塌幽灵共用）。</summary>
        private void ApplyBuildingTransform(PoolItem item, Building b)
        {
            int t = Mathf.Clamp(HdArtType(b.Type), 0, Types - 1);
            int lv = Mathf.Clamp(b.Level, 1, MaxLevel) - 1;
            float footprint = b.Def.Footprint;
            float full;
            if (b.Type == BuildingType.Watchtower)
            {
                full = WatchtowerTargetHeight[Mathf.Clamp(lv, 0, WatchtowerTargetHeight.Length - 1)];
            }
            else if (b.Type == BuildingType.Tower)
            {
                // 箭塔三档按目标高度等差递增；占地固定走统一 footprint（2×2），
                // 避免视觉比阻挡大一截，单位看起来会站进塔里。
                full = TowerTargetHeight[Mathf.Clamp(lv, 0, TowerTargetHeight.Length - 1)];
            }
            else
            {
                // 高度保持玩家之前认可的 2 倍观感（箭塔特殊），但底面必须等于
                // 逻辑占地 footprint；否则视觉建筑会比碰撞格大，出现重叠和单位没入。
                float[] grow = { 2.0f, 2.0f, 2.0f, 2.0f, 3.0f, 1.0f, 2.0f };
                full = _h0[t, lv] * b.Def.Size * grow[t];
            }
            float h = Mathf.Lerp(0.35f, full, Mathf.Clamp01(b.Progress));
            var tr = item.Go.transform;
            tr.position = new Vector3(b.X, 0f, b.Z);
            tr.rotation = Quaternion.identity;
            tr.localScale = new Vector3(footprint,
                h / Mathf.Max(0.05f, _h0[t, lv]), footprint);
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
                    if (_ghosts[g].Item != null && _ghosts[g].Item.Go != null
                        && _ghosts[g].T0 == b.DiedAt && _ghosts[g].BasePos.x == b.X
                        && _ghosts[g].BasePos.z == b.Z) { already = true; break; }
                if (already) continue;

                int t = HdArtType(b.Type);
                int lv = Mathf.Clamp(b.Level, 1, MaxLevel) - 1;
                if (t < 0 || t >= Types || _prefab[t, lv] == null) continue;
                var item = Take(t, lv, TeamIndex(b.Team), _frame);
                if (item == null) continue;
                ApplyBuildingTransform(item, b);
                _ghosts.Add(new Ghost
                {
                    Item = item,
                    T0 = b.DiedAt,
                    BasePos = item.Go.transform.position,
                    BaseScale = item.Go.transform.localScale,
                });
            }
        }

        private void UpdateCollapseGhosts()
        {
            for (int i = _ghosts.Count - 1; i >= 0; i--)
            {
                var g = _ghosts[i];
                if (g.Item == null || g.Item.Go == null) { _ghosts.RemoveAt(i); continue; }
                float t = (_world.Time - g.T0) / CollapseSeconds;
                if (t >= 1f)
                {
                    g.Item.Frame = -1;   // 下一帧清理会把它 SetActive(false)
                    _ghosts.RemoveAt(i);
                    continue;
                }
                t = Mathf.Clamp01(t);
                float e = t * t * (3f - 2f * t);
                g.Item.Frame = _frame;   // 别被本帧的清理收掉
                var tr = g.Item.Go.transform;
                tr.position = g.BasePos + new Vector3(0f, -0.45f * e, 0f);
                tr.localScale = new Vector3(
                    g.BaseScale.x * (1f + 0.12f * e),
                    g.BaseScale.y * (1f - 0.82f * e),
                    g.BaseScale.z * (1f + 0.12f * e));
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

        private PoolItem Take(int type, int level, int team, int frame)
        {
            var list = _pool[type, level];
            PoolItem pick = null;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Frame != frame) { pick = list[i]; break; }

            if (pick == null)
            {
                var go = Instantiate(_prefab[type, level], _root.transform);
                pick = new PoolItem { Go = go, Team = -1 };
                // 高清楼不直接投 shadow map（每栋 7 个材质，几十栋会翻倍）；开阴影时
                // 由批次层低模以 ShadowsOnly 投，高清楼负责接收阴影。
                var rs = go.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rs.Length; i++)
                {
                    rs[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rs[i].receiveShadows = true;
                }
                list.Add(pick);
            }

            if (pick.Team != team)
            {
                ApplyTeamColor(pick.Go, team);
                pick.Team = team;
            }
            if (!pick.Go.activeSelf) pick.Go.SetActive(true);
            pick.Frame = frame;
            return pick;
        }

        /// <summary>只替换名字里带 team 的材质槽，其余（石墙/木梁/门窗）保持原样。</summary>
        private void ApplyTeamColor(GameObject go, int team)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                var mats = rs[i].sharedMaterials;
                bool changed = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    var src = mats[m];
                    if (src == null || src.name.IndexOf("team", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    mats[m] = TeamVariant(src, team);
                    changed = true;
                }
                if (changed) rs[i].sharedMaterials = mats;
            }
        }

        private Material TeamVariant(Material src, int team)
        {
            Material[] arr;
            if (!_teamCache.TryGetValue(src, out arr))
            {
                arr = new Material[4];
                _teamCache[src] = arr;
            }
            if (arr[team] == null)
            {
                var m = new Material(src);
                m.name = src.name + "_team" + team;
                m.color = team == 0 ? TeamBlue : team == 1 ? TeamAlly : team == 2 ? TeamRed : TeamPurple;
                arr[team] = m;
            }
            return arr[team];
        }

        private void HideAll()
        {
            LiveCount = 0;
            _ghosts.Clear();
            for (int t = 0; t < Types; t++)
                for (int lv = 0; lv < MaxLevel; lv++)
                {
                    if (_pool[t, lv] == null) continue;
                    for (int i = 0; i < _pool[t, lv].Count; i++)
                        if (_pool[t, lv][i].Go.activeSelf) _pool[t, lv][i].Go.SetActive(false);
                }
        }

        private static int EffectiveStyle()
        {
            return BuildingStyle.FromMenu(GameSettings.BuildStyle);
        }
    }
}
