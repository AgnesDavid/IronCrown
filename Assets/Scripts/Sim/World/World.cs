using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    public sealed class PlayerState
    {
        public Team Team;
        public int Gold;
        public int Wood;
        public int Food;
        public int Stone;
        public float FoodFraction;
        public int Pop;
        public int PopCap;
        /// <summary>每种单位的升级等级：0=基础，1、2 = 升过一次/两次。</summary>
        public readonly int[] UnitLevel = new int[5];

        /// <summary>
        /// 每种建筑已经解锁到的等级（1~3）。建筑升级是**按类型**的永久进度：
        /// 升过同类建筑后，再建同类建筑直接从该等级开始，和兵种升级一样。
        /// </summary>
        public readonly int[] BuildingLevel = new int[8] { 1, 1, 1, 1, 1, 1, 1, 1 };
    }

    /// <summary>
    /// 一局游戏的全部状态与规则。纯 C#，不引用 UnityEngine。
    /// 规则参考 FingerEmpire：农民采集 → 建兵营 → 出兵 → 拆主城判胜负；
    /// AI 走"生产 → 发展 → 进攻"三阶段。
    /// </summary>
    public sealed class World
    {
        public readonly GridMap Map;

        /// <summary>寻路唯一入口：连通域预判 → A* → LOS 拉直 → 缓存。</summary>
        public readonly PathService Paths;

        public readonly List<Unit> Units = new List<Unit>(256);
        public readonly List<Building> Buildings = new List<Building>(64);
        /// <summary>
        /// 2026-12-25：建筑索引。GatherBonus / NearestDropoff / HealNearCastles 之前是每个农民、
        /// 每个伤兵每 tick 扫全部 3,495 座建筑；map6 上光 GatherBonus 就约 520 万次循环/tick。
        /// 索引按"类型 + 队伍"分桶，另保留主城和交货点的插入顺序列表；
        /// 查询只读索引，不再扫 Buildings。索引维护点只有 PlaceBuilding / RemoveScenarioBuilding /
        /// Cleanup 和 MoveSide（改归属时整表重建）。
        /// </summary>
        private const int BuildingTypeCount = (int)BuildingType.Watchtower + 1;
        private readonly List<Building>[,] _buildingsByTypeTeam =
            new List<Building>[BuildingTypeCount, Teams.MaxSlots];
        /// <summary>
        /// 建筑中心点的粗网格（8m/格）。NearestEnemy 的自动索敌需要对每个空转/行军兵
        /// 查周围敌人；之前虽然先算距离再查视线，仍要扫全图几千座建筑。建筑比单位少动得多，
        /// 这里按中心格增量维护，查询只看半径覆盖的格子。只索引中心，距离语义和旧扫描一致。
        /// </summary>
        private const float BuildingGridCell = 8f;
        private List<Building>[] _buildingGrid;
        private int _buildingGridCols;
        private readonly List<Building>[] _dropoffsByTeam = new List<Building>[Teams.MaxSlots];
        private readonly List<Building> _castles = new List<Building>(16);
        public readonly List<ResNode> Nodes = new List<ResNode>(64);
        /// <summary>
        /// 刚死的单位/建筑，给表现层播"倒下/倒塌"过渡用（渲染只读，逻辑层不看）。
        /// 只是视觉残留，不参与寻路/战斗/胜负；1.2 秒后清掉。
        /// </summary>
        public readonly List<Entity> Remains = new List<Entity>(32);
        public const float DeathLinger = 1.2f;

        /// <summary>地图预置对象的 Id；FromWorld/回放头只导出这些，不把临时造的兵固化进地图。</summary>
        public readonly HashSet<int> ScenarioUnitIds = new HashSet<int>();
        public readonly HashSet<int> ScenarioBuildingIds = new HashSet<int>();
        /// <summary>地图数据已完成开局单位固化时，不再自动刷初始农民。</summary>
        public bool SuppressStartingPeasants;

        /// <summary>
        /// 玩家槽位状态。固定 6 个（3v3 上限），前 <see cref="PlayerCount"/> 个才是本局参战的。
        /// 用定长数组而不是 List：索引就是 (int)Team，热路径里不想走 List 的开销。
        /// </summary>
        public readonly PlayerState[] Players = new PlayerState[Teams.MaxSlots];

        /// <summary>本局有几个玩家（2 = 1v1，4 = 2v2，6 = 3v3）。</summary>
        public int PlayerCount = 2;

        /// <summary>
        /// 每个槽位属于哪一边（0 = 蓝方，1 = 红方）。原来是"Player 一定对 Enemy"，
        /// 现在敌我靠这张表判断 —— `IsAlly` / `IsFoe` 是唯一入口，别再写 `a != b` 这种判断。
        /// </summary>
        public readonly int[] Alliance = new int[Teams.MaxSlots];

        public bool IsActive(Team t)
        {
            int i = (int)t;
            return i >= 0 && i < PlayerCount;
        }

        /// <summary>某一方有几个玩家（蓝/红/紫）。地图编辑器按方摆城用。</summary>
        public int SideCount(int side)
        {
            int n = 0;
            for (int i = 0; i < PlayerCount; i++) if (Alliance[i] == side) n++;
            return n;
        }

        /// <summary>本局实际用了几方（0..2）。旧的世界没有显式 Sides 字段，从联盟表推出来。</summary>
        public int SideTotal()
        {
            int max = 0;
            for (int i = 0; i < PlayerCount; i++)
                if (Alliance[i] > max) max = Alliance[i];
            return max + 1;
        }

        /// <summary>某一方的第 index 个玩家槽位（0 起）。</summary>
        public Team TeamAtSide(int side, int index)
        {
            int k = 0;
            for (int i = 0; i < PlayerCount; i++)
            {
                if (Alliance[i] != side) continue;
                if (k == index) return (Team)i;
                k++;
            }
            return Team.Player;
        }

        /// <summary>同一个联盟就是盟友（包含自己）。</summary>
        public bool IsAlly(Team a, Team b)
        {
            if (!IsActive(a) || !IsActive(b)) return false;
            return Alliance[(int)a] == Alliance[(int)b];
        }

        /// <summary>参战、且不在同一个联盟。</summary>
        public bool IsFoe(Team a, Team b)
        {
            if (!IsActive(a) || !IsActive(b)) return false;
            return Alliance[(int)a] != Alliance[(int)b];
        }

        public bool GameOver;
        public Team Winner;
        public float Time;

        /// <summary>还在和平期里吗（<see cref="SimTuning.PeaceMinutes"/> 分钟之前）。</summary>
        public bool InPeace { get { return Time < SimTuning.PeaceMinutes * 60f; } }

        // ---- 结算用的累计统计（只增不减，读的地方是停局面板）----
        /// <summary>杀掉的敌方单位数（按"谁杀的"记在攻击方头上）。</summary>
        public readonly int[] UnitsKilled = new int[Teams.MaxSlots];
        /// <summary>自己损失的单位数。</summary>
        public readonly int[] UnitsLost = new int[Teams.MaxSlots];
        /// <summary>拆掉的敌方建筑数（记在攻击方头上）。</summary>
        public readonly int[] BuildingsRazed = new int[Teams.MaxSlots];
        /// <summary>累计训练出来的单位数（不含开局白送的农民）—— 结算面板的「出兵」。</summary>
        public readonly int[] UnitsTrained = new int[Teams.MaxSlots];

        /// <summary>按兵种细分的损失数 [槽位, (int)UnitType] —— 「死了多少农民」是骚扰有没有奏效的唯一硬指标。</summary>
        public readonly int[,] LostByType = new int[Teams.MaxSlots, 5];
        /// <summary>累计采回来的资源（金木石，按数量相加；粮食另算）。</summary>
        public readonly float[] Gathered = new float[Teams.MaxSlots];
        /// <summary>累计产出的粮食（农场 + 收割）。</summary>
        public readonly float[] FoodProduced = new float[Teams.MaxSlots];

        /// <summary>结算页曲线用的轻量采样：每 2 秒记一次三方累计击杀。</summary>
        public struct MatchHistoryPoint
        {
            public float Time;
            public int Kills0, Kills1, Kills2;
        }
        public readonly List<MatchHistoryPoint> MatchHistory = new List<MatchHistoryPoint>(128);
        private float _matchHistoryTimer;

        public float LastTickMs;
        public float MaxTickMs;

        /// <summary>集团寻路次数（一次指令算一次，不是每个单位一次）。</summary>
        public int GroupMoves;

        /// <summary>调试开关：打印每次出兵的来源建筑与落点。默认关闭，不影响正常游戏。</summary>
        public static bool LogSpawns;
        /// <summary>调试开关：路线反复撞墙最终放弃时打印原因（默认关闭）。</summary>
        public bool DebugLogStuck;

        /// <summary>表现层事件队列（音效/粒子）。由视图每帧取走并清空。</summary>
        public readonly List<GameEvent> Events = new List<GameEvent>(256);

        /// <summary>
        /// 每秒收入统计：[队伍, 0金/1木/2石/3食]，每秒刷新一次。
        /// AI 用它算"还要多久才能填满缺口"，而不是只看库存。
        /// </summary>
        public readonly float[,] Income = new float[Teams.MaxSlots, 4];
        private readonly float[,] _incomeAccum = new float[Teams.MaxSlots, 4];
        /// <summary>开局至今的分资源累计（用来算平均速率，界面上的 +N/分）。</summary>
        private readonly float[,] _incomeTotal = new float[Teams.MaxSlots, 4];
        private float _incomeTimer = 1f;

        private void AddIncome(Team team, int kind, float amount)
        {
            float scaled = amount * IncomeScale[(int)team];
            _incomeAccum[(int)team, kind] += scaled;

            // 累计量：界面上的"+N/分"用"总量 / 时长"算，而不是"最近 1 秒"。
            // 采集是脉冲式的（农民一次交 20、十几秒才交一次），任何短窗口都会让读数在 0 和峰值之间跳。
            _incomeTotal[(int)team, kind] += scaled;
        }

        /// <summary>
        /// 每队的收入倍率（AI 难度用）。1 = 正常；困难 AI 给 1.3 就是"采集更快"，
        /// 而不是偷偷改数值表 —— 这样玩家看得懂自己在跟什么打。
        /// 多人对战时每方可以分别设（2v2 里红方两个 AI 可以一个普通一个困难）。
        /// </summary>
        public readonly float[] IncomeScale = new float[Teams.MaxSlots];

        private void UpdateIncome(float dt)
        {
            _incomeTimer -= dt;
            if (_incomeTimer > 0f) return;
            _incomeTimer = 1f;

            // 界面上的 "+N/分" 是**当前速率估算**，不是历史平均：
            //   每个正在采这种资源的农民，按"背一趟的量 ÷ 一趟的周期"算，
            //   周期 = 采集时间（载重/采集速度）+ 来回走路时间（到资源点 + 资源点到交货点）。
            // 好处是"再加一个农民"、"仓库搬到矿边"这种操作，数字会立刻变；累计平均做不到。
            for (int t = 0; t < PlayerCount; t++)
            {
                for (int k = 0; k < 4; k++)
                    Income[t, k] = EstimateRate((Team)t, k) * IncomeScale[t];
            }
        }

        private float EstimateRate(Team team, int kind)
        {
            if (kind == 3) return EstimateFoodRate(team);   // 粮食来自农场里的农民

            float carry = Math.Max(1f, Defs.CarryCapacity);
            float rate = 0f;

            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive || u.Team != team) continue;
                if (u.State != UnitState.Gathering) continue;
                if ((int)u.CarryKind != kind) continue;

                var node = GetEntity(u.TargetId) as ResNode;
                if (node == null || !node.Alive) continue;

                float speed = Math.Max(0.6f, u.Def.Speed);
                float toNode = Dist(u.X, u.Z, node.X, node.Z);
                var drop = NearestDropoff(team, node.X, node.Z);
                float toDrop = drop != null ? Dist(node.X, node.Z, drop.X, drop.Z) : 16f;

                float gatherRate = Math.Max(0.05f, Defs.GatherRateFor((ResType)kind) * GatherBonus(team, node.X, node.Z));
                float cycle = carry / gatherRate + (toNode + toDrop) / speed;

                // 采集位递减：一个矿只有 3 个"全额"位，第 4 个人开始总产出不变
                // （World.UpdateGathering 里按 3/N 打折）。估算不带这个的话，
                // 6 个人挤一个矿会被估成 214 金/分，实际只有 120 —— 高估 78%。
                float crowd = node.Gatherers > Defs.NodeGatherSlots
                    ? (float)Defs.NodeGatherSlots / node.Gatherers
                    : 1f;

                rate += carry / Math.Max(1.5f, cycle) * crowd;
            }

            return rate;
        }

        /// <summary>粮食：只有农场里派了农民才有产出（主城和空农场都不产）。</summary>
        private float EstimateFoodRate(Team team)
        {
            float rate = 0f;
            var farms = _buildingsByTypeTeam[(int)BuildingType.Farm, (int)team];
            for (int i = 0; i < farms.Count; i++)
            {
                var b = farms[i];
                if (!b.Alive || b.Team != team || b.Type != BuildingType.Farm) continue;
                if (!b.Complete) continue;

                int workers = b.FarmWorkers;
                if (workers <= 0) continue;

                rate += FarmFoodPerSecond(b);
            }
            return rate;
        }

        /// <summary>
        /// 一座农场当前的产粮速度（食/秒）。**唯一口径**：模拟、HUD 面板、自检都调这一个函数，
        /// 以前三处各写一遍，改参数时必然出现"面板显示的和实际产的不是一个数"。
        ///
        /// 前 <see cref="Defs.FarmWorkerSlots"/>（2）个农民全额，第 3 个起每人只算 50%——
        /// 这就是"一个农场最多几个农民"的答案：不封顶，但多出来的人只值半个。
        /// </summary>
        public static float FarmFoodPerSecond(Building b)
        {
            if (b == null || b.Type != BuildingType.Farm) return 0f;

            int workers = b.FarmWorkers;
            int full = Math.Min(workers, Defs.FarmWorkerSlots);
            int extra = Math.Max(0, workers - Defs.FarmWorkerSlots);
            float rate = SimTuning.FarmFoodRate * (full + extra * 0.5f);
            return rate * (1f + SimTuning.FarmFoodPerLevel * (b.Level - 1));
        }

        /// <summary>某种资源的当前存储上限：基础值 + 每座仓库的加成。</summary>
        public int CapFor(Team team, ResType kind)
        {
            int warehouses = CountBuildings(team, BuildingType.Warehouse);
            return Defs.BaseResourceCap + Defs.WarehouseCapBonus * warehouses;
        }

        /// <summary>某一边活着的单位总数（起步口粮用）。</summary>
        private int CountUnitsOfTeam(Team team)
        {
            int n = 0;
            for (int i = 0; i < Units.Count; i++)
                if (Units[i].Alive && Units[i].Team == team) n++;
            return n;
        }

        /// <summary>粮食的上限（ResType 里没有 Food，所以要单独一条）。</summary>
        public int FoodCap(Team team)
        {
            int warehouses = CountBuildings(team, BuildingType.Warehouse);
            return Defs.BaseResourceCap + Defs.WarehouseCapBonus * warehouses;
        }

        private static int ResourceOf(PlayerState p, ResType kind)
        {
            switch (kind)
            {
                case ResType.Gold: return p.Gold;
                case ResType.Wood: return p.Wood;
                case ResType.Stone: return p.Stone;
                default: return p.Food;
            }
        }

        private static float Dist(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        private void Emit(GameEventType type, float x, float z, Team team, int kind = -1, int level = 1)
        {
            if (Events.Count >= 512) return;
            Events.Add(new GameEvent { Type = type, X = x, Z = z, Team = team, Kind = kind, Level = level });
        }

        /// <summary>
        /// 射箭事件：只带"从哪到哪"，伤害已经结算完，表现层拿它画一根飞出去的杆子。
        /// </summary>
        private void EmitArrow(float fromX, float fromZ, Entity target, Team team,
                               int sourceKind = -1, int sourceLevel = 0)
        {
            if (Events.Count >= 512) return;
            Events.Add(new GameEvent
            {
                Type = GameEventType.ArrowShot,
                X = target.X,
                Z = target.Z,
                FromX = fromX,
                FromZ = fromZ,
                Team = team,
                // 表现层用 Kind 区分射手（-1）和箭塔（BuildingType.Tower），Level 给塔高。
                Kind = sourceKind,
                Level = sourceLevel,
            });
        }

        private readonly Dictionary<int, Entity> _byId = new Dictionary<int, Entity>(512);
        private int _nextId = 1;

        // 每 tick 的寻路预算：别人可以无限下指令，但每帧只允许这么多。
        //
        // 第二条预算是**确定的节点数**，不是时间。早先它是"每帧最多花 2 ms，用 Stopwatch 量"，
        // 于是同一份录像在快机器上多算两条路、慢机器上少算两条，单位走位一岔开，
        // 十分钟后就不是同一局棋了（2026-12-04 做录像时发现的）。
        // 录像回放和以后的帧同步都靠这条，别改回按时间算。
        public const int PathBudgetPerTick = 48;
        /// <summary>
        /// 每 tick 允许发起的寻路请求数。48 是按 6 槽对局调的；15 槽（3+6+6）回放里
        /// 需求把 48/tick 顶满整局、被挡 4170 万次，所以从 6 槽起按 8 条/槽线性放大；
        /// 2~6 槽仍保持 48（bigmove 和全部核心回归的基线不变）。只放大请求数，
        /// 节点上限 262144 先不动；若节点开始被挡，再单独评估。
        /// </summary>
        public int PathBudgetLimit
        {
            get { return System.Math.Max(PathBudgetPerTick, PlayerCount * 8); }
        }
        /// <summary>测试/CLI 开关：关掉后工人路径版本复用回到旧的“每版清路径”行为。</summary>
        public static bool PathReuseEnabled = true;
        /// <summary>
        /// 每 tick 最多展开多少格。取 65536：比"4 条路各自铺满 128×128 地图"还宽，
        /// 所以真正起作用的约束是上面的 4 条请求数，节点数只是兜底 ——
        /// 定得太紧会把以前能算出来的路砍掉，AI 的节奏就跟着变了（试过 24000，rush 探针当场变红）。
        /// </summary>
        private const int PathNodesPerTick = 262144;
        private int _pathBudget;
        private int _pathNodes;
        // 诊断：有些单位长时间 PathLen=0，先分清是“每 tick 48 条”还是“节点预算”挡住。
        public int PathBuilds;
        public int PathBudgetBlocked;
        public int PathNodeBlocked;
        // 2026-12-24：拿不到预算的 Moving 单位进入 FIFO，下一 tick 优先处理；不再原地每 0.25s 重试。
        private readonly Queue<int> _pathWaiters = new Queue<int>();
        public int PathQueueMax;
        public int PathQueueServed;
        public long PathQueueWaitTicksTotal;
        public int PathQueueWaitTicksMax;
        private readonly float[] _groupCorridorX = new float[PathService.MaxWaypoints];
        private readonly float[] _groupCorridorZ = new float[PathService.MaxWaypoints];

        /// <summary>寻路调用来源（P4 观测）：单位路径、集团走廊、资源走廊、风筝候选。</summary>
        public long PathCallsUnit, PathCallsGroup, PathCallsWorker, PathCallsKite;
        public long FlowCacheHits, FlowBuilds;
        public readonly long[] PathBuildsByType = new long[5];
        public readonly long[] PathBuildsByState = new long[6];
        public readonly long[] PathBlockedByType = new long[5];
        public readonly long[] PathAStarByType = new long[5];
        public readonly long[] PathAStarByState = new long[6];
        public readonly long[] PathFailByType = new long[5];
        public readonly long[] PathFailByState = new long[6];
        public long PathBuildsAttackMove, PathBuildsKiting;
        public long PathAStarAttackMove, PathAStarKiting;
        public long PathBuildOk, PathBuildZero, PathBuildFail;
        /// <summary>P4：采集/返回状态 A* 的目标分类，用来看农民到底在为矿点还是农场重算路径。</summary>
        public long PathAStarGatherNode, PathAStarGatherFarm, PathAStarGatherOther;
        /// <summary>地图版本变化时农民复用/清路径的次数；可复用=旧路径验证仍通畅。</summary>
        public int WorkerVersionClears, WorkerVersionReusable, WorkerVersionReuses;
        /// <summary>诊断探针：开着才做农民旧路径可复用检查，正常对局关掉以省掉无用的 PathStillClear。</summary>
        public bool ProbeWorkerPathReuse;
        /// <summary>地图只有开路变化时，军队旧路径直接保留（没有重扫 PathStillClear）的次数。</summary>
        public int MilitaryVersionReuses;

        // 2026-12-25：农民按“资源点↔交货点”共享路线。地图版本变化时先验证旧路线，
        // 最多 32 个版本增量强制刷新一次，避免长期拿旧路线绕远路。
        private const int WorkerLaneRefreshVersions = 32;
        private const float WorkerLaneJoinRadius = 12f;
        private readonly Dictionary<long, WorkerLane> _workerLanes = new Dictionary<long, WorkerLane>();
        private readonly float[] _workerLaneTmpX = new float[PathService.MaxWaypoints];
        private readonly float[] _workerLaneTmpZ = new float[PathService.MaxWaypoints];
        public int WorkerLaneHits, WorkerLaneBuilds, WorkerLaneNoJoin;
        /// <summary>新建筑落地时被挪出占地的单位数（含农民）；用于探针确认不会把人封在墙里。</summary>
        public int UnitsEvacuatedFromFootprint;
        public int WorkerGatherFallbacks, WorkerDropoffFallbacks;
        public int WorkerLaneRouteCount { get { return _workerLanes.Count; } }

        // 空闲农民自动采集：金/木/石比例来自自定义参数（0 = 不自动去该类），
        // 只补 Idle、不重排已有命令；选最近且不拥堵的可达矿点。
        private const float AutoGatherInterval = 0.25f;
        private readonly int[] _autoGatherCounts = new int[3];
        private readonly List<int> _autoGatherIds = new List<int>(1);
        private float _autoGatherTimer;

        /// <summary>
        /// 测试探针：构建/取用“去矿”共享路线，检查末点是否真的落在采集距离内。
        /// 2026-12-27 的玩家回放里，倒序路线把“资源点→仓库”的第一段远端当成终点，
        /// 农民会在仓库边反复走；这个查询给探针钉住终点几何，不改正常对局。
        /// </summary>
        public bool DebugLaneToNodeReaches(ResNode node, Building dropoff, out int length, out float gap)
        {
            length = 0;
            gap = -1f;
            if (node == null || dropoff == null) return false;
            WorkerLane lane;
            if (!TryGetWorkerLane(node, dropoff, true, out lane) || lane.ToNodeLen <= 0) return false;
            length = lane.ToNodeLen;
            gap = node.DistTo(lane.ToNodeX[lane.ToNodeLen - 1], lane.ToNodeZ[lane.ToNodeLen - 1]);
            return gap <= node.Radius + Defs.Unit(UnitType.Peasant).Radius + 0.6f + 0.05f;
        }

        /// <summary>多久重新判一次"能不能直走"。</summary>
        private const float RepathInterval = 0.25f;
        /// <summary>超过这个距离就不试直走了（LineClear 遍历的格子太多，不值）。</summary>
        private const float DirectSightRange = 40f;
        /// <summary>离航点多近算"到了这个拐点"。</summary>
        private const float WaypointReach = 0.7f;
        /// <summary>
        /// 撞墙卡多久就认定这条航点不可用、强制重算。
        /// 2026-12-15：从 1.2s 降到 0.35s —— 玩家反馈拐角/山凹槽会僵住一段时间；
        /// 每次检测只在**确实撞墙**的单位上多跑几条寻路，正常行军不受影响。
        /// </summary>
        private const float StuckRepathDelay = 0.35f;

        // 战争迷雾：0 号联盟 = 玩家侧（渲染/小地图用）；每个联盟各有一份可见/已探索，
        // AI 决策用 IsVisibleTo/IsExploredTo，不再全知。
        public readonly bool[] VisibleCells;
        public readonly bool[] ExploredCells;
        private readonly bool[][] _sideVisible = new bool[Teams.MaxSides][];
        private readonly bool[][] _sideExplored = new bool[Teams.MaxSides][];
        // 建筑不会移动；把“建筑提供的可见格”做成缓存，单位每 0.2s 只需再叠加自己的视野。
        // 建筑增删/完工/换队/瞭望塔升级时签名变化才重建；探索格仍只增不减。
        private readonly bool[][] _sideBuildingVisible = new bool[Teams.MaxSides][];
        private ulong _buildingFogSignature;
        private bool _buildingFogBuilt;
        private readonly bool[] _sideVisibilityNeeded = new bool[Teams.MaxSides];
        private float _fogTimer;

        public SimpleAi Ai;

        /// <summary>挂在这局上的所有 AI（通常一个敌方 AI；测试时两侧都挂）。</summary>
        public readonly List<SimpleAi> Ais = new List<SimpleAi>(2);

        public World(GridMap map)
        {
            Map = map;
            InitBuildingGrid();
            Paths = new PathService(map);
            VisibleCells = new bool[map.CellCount];
            ExploredCells = new bool[map.CellCount];
            _sideVisible[0] = VisibleCells;
            _sideExplored[0] = ExploredCells;
            _sideBuildingVisible[0] = new bool[map.CellCount];
            for (int i = 0; i < IncomeScale.Length; i++) IncomeScale[i] = 1f;
            for (int s = 1; s < Teams.MaxSides; s++)
            {
                _sideVisible[s] = new bool[map.CellCount];
                _sideExplored[s] = new bool[map.CellCount];
                _sideBuildingVisible[s] = new bool[map.CellCount];
            }
            // 6 个槽位全部初始化：索引就是 (int)Team，未参战的槽位也要有合法状态，
            // 免得任何一处忘记判 IsActive 就读到 null。
            for (int i = 0; i < Teams.MaxSlots; i++)
            {
                // 默认 1v1：0 号蓝方、1 号红方，其余槽位先都算红方（反正没参战）
                Alliance[i] = i == 0 ? 0 : 1;
                _allAttackSustainedTarget[i] = -1;

                // 起始资源走可调参数（默认 200/200/320/0），玩家可以在参数面板里改。
                // 我方和 AI 是两套数（0 号槽 = 玩家，其余默认按 AI 那套填）。
                Players[i] = new PlayerState
                {
                    Team = (Team)i,
                    Gold = i == 0 ? SimTuning.StartGold : SimTuning.AiStartGold,
                    Wood = i == 0 ? SimTuning.StartWood : SimTuning.AiStartWood,
                    Food = i == 0 ? SimTuning.StartFood : SimTuning.AiStartFood,
                    Stone = i == 0 ? SimTuning.StartStone : SimTuning.AiStartStone,
                };
            }
            for (int t = 0; t < BuildingTypeCount; t++)
                for (int i = 0; i < Teams.MaxSlots; i++)
                    _buildingsByTypeTeam[t, i] = new List<Building>();
            for (int i = 0; i < Teams.MaxSlots; i++)
                _dropoffsByTeam[i] = new List<Building>();
        }

        /// <summary>
        /// 队伍对战：每边 <paramref name="perSide"/> 个玩家（2 = 2v2，3 = 3v3）。
        ///
        /// 地形沿用 <see cref="CreateDefault"/>（一张对称的默认图），额外玩家的基地沿"垂直中线"排开 ——
        /// 也就是在 A→B 轴线的法线方向上左右各挪 14 米，这样两边仍然严格对称。
        /// 每个额外玩家都有一份独立的资源、人口、主城和农民，联盟关系写进 <see cref="Alliance"/>。
        /// </summary>
        public static World CreateTeamMatch(int perSide, int size = 96)
        {
            perSide = Math.Clamp(perSide, 1, 3);
            var w = CreateDefault(size);
            if (perSide <= 1) return w;

            SetupTeamBases(w, perSide);
            return w;
        }

        /// <summary>把一整边的建筑和单位改属另一个玩家槽（连带修正人口上限）。</summary>
        private static void MoveSide(World w, Team from, Team to)
        {
            if (from == to) return;

            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Alive && b.Team == from) b.Team = to;
            }
            w.RebuildBuildingIndex();
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (u.Alive && u.Team == from) u.Team = to;
            }

            // 人口上限跟着主城走：重算这两个槽位
            w.Players[(int)from].PopCap = 0;
            w.Players[(int)to].PopCap = 0;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || b.Type != BuildingType.Castle) continue;
                if (b.Team == from || b.Team == to) w.Players[(int)b.Team].PopCap += b.Def.PopCap;
            }
        }

        /// <summary>
        /// 给"额外基地"配一簇家门口的资源。
        ///
        /// 不配的后果：3v3 里 2/3 号玩家的农民要横穿半张地图去抢 0 号位旁边的矿，
        /// 开局就废掉一半经济，看起来像"资源没随人数增加"。
        /// </summary>
        private static void SpawnHomeResources(World w, Building castle)
        {
            int cx = castle.CellX, cy = castle.CellZ;

            // 额外基地门口的资源（2v2/3v3）。按同样的比例下调，不然多人大地图里
            // 每个玩家门口都是一座"无限矿"，扩张压力全没了。
            w.SpawnNode(ResType.Gold, cx + 4, cy + 3, 600f);
            w.SpawnNode(ResType.Gold, cx + 5, cy - 3, 450f);
            w.SpawnNode(ResType.Wood, cx - 4, cy + 4, 350f);
            w.SpawnNode(ResType.Stone, cx - 4, cy - 5, 220f);
        }

        /// <summary>
        /// 在离 (gx,gy) 最近的一块空地上摆一座**已建成**的主城（由近及远，最多找 14 格）。
        /// 摆不下返回 null —— 调用方自己决定"换位置再试"还是"认了"。
        /// </summary>
        private static Building PlaceCastleNear(World w, Team team, int gx, int gy)
        {
            for (int r = 0; r <= 14; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (r > 0 && Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        if (!w.CanPlaceBuilding(team, BuildingType.Castle, gx + dx, gy + dy, true)) continue;

                        var c = w.PlaceBuilding(team, BuildingType.Castle, gx + dx, gy + dy, true);
                        if (c == null) continue;

                        c.SetProgress(1f);
                        w.Players[(int)team].PopCap += c.Def.PopCap;
                        return c;
                    }
                }
            }
            return null;
        }

        /// <summary>按世界坐标摆主城（内部换算成格子）。</summary>
        private static Building PlaceCastleNearWorld(World w, Team team, float x, float z)
        {
            int gx, gy;
            w.Map.WorldToCell(x, z, out gx, out gy);
            return PlaceCastleNear(w, team, gx, gy);
        }

        /// <summary>在指定位置附近摆一个主城 + 门口资源（农民统一在最后按开局参数补）。摆不下返回 false。</summary>
        private static bool SpawnSideBase(World w, Team team, float x, float z)
        {
            var castle = PlaceCastleNearWorld(w, team, x, z);
            if (castle == null) return false;
            SpawnHomeResources(w, castle);
            return true;
        }

        /// <summary>设置某个槽位属于哪一边（0 = 蓝方，1 = 红方）。</summary>
        public void SetAlliance(Team team, int alliance)
        {
            int i = (int)team;
            if (i < 0 || i >= Teams.MaxSlots) return;
            Alliance[i] = alliance;
        }

        // ---------------- 初始化 ----------------

        /// <summary>生成一张 96×96 的对战地图：两侧基地、中间山脊留缺口、金矿与森林。</summary>
        public static World CreateDefault(int size = 96)
        {
            var map = new GridMap(size);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    map.SetTerrain(x, y, Terrain.Grass);

            // 中间山脊：用偶数宽度（47,48）保证 180° 旋转后还是同一组格子
            int wallX = size / 2 - 1;
            int gapY = size / 2 - 2;
            for (int y = 0; y < size; y++)
            {
                if (y >= gapY && y < gapY + 5) continue;
                for (int x = wallX; x <= wallX + 1; x++) map.SetTerrain(x, y, Terrain.Mountain);
            }

            // 森林：只定义左下半边，右上半边用 180° 旋转镜像，保证两边完全对称
            int[,] forests = new int[,] { { 20, 30 }, { 26, 62 } };
            for (int f = 0; f < 2; f++)
            {
                int cx = forests[f, 0];
                int cy = forests[f, 1];
                PaintForest(map, cx, cy);
                PaintForest(map, size - 1 - cx, size - 1 - cy);
            }

            var world = new World(map);
            // 基地位置跟地图大小成比例，但不能贴到边界外（小地图时 size/2-38 会变负数）
            int baseX = Math.Max(8, size / 2 - 38);
            int baseY = Math.Max(8, size / 2 - 38);
            world.BuildBase(Team.Player, baseX, baseY, false);
            world.BuildBase(Team.Enemy, baseX, baseY, true);

            // 中立矿带（2026-12-05）：玩家要求"多放一些资源"。这里的每一对坐标都按 180° 旋转
            // 成对出现，保证两边完全镜像 —— 资源位置不公平比资源少更糟。
            // 中立矿带：**条数随地图面积走**。
            // 以前固定两条，64 和 192 都是同样多矿点 —— 大地图中间一大片是空的，
            // 玩家把地图调大之后反而更"荒"（2026-12-11 实测：64 与 192 资源点数量一模一样）。
            int bands = Math.Max(1, (size + 48) / 96);   // 96→1、128→1、160→2、192→2
            for (int i = 0; i < bands; i++)
            {
                float f = 0.30f + 0.20f * i;
                int ax = Math.Max(6, (int)(size * f));
                int ay = size - 1 - ax;

                world.SpawnNode(ResType.Gold, ax, ay, 2600);
                world.SpawnNode(ResType.Gold, ay, ax, 2600);
                world.SpawnNode(ResType.Stone, ax, ax, 900);
                world.SpawnNode(ResType.Stone, ay, ay, 900);
            }

            // 山脊缺口两侧各一富矿：谁控住缺口谁控住金
            int gapCellX = size / 2 - 3;
            int gapCellY = size / 2;
            world.SpawnNode(ResType.Gold, gapCellX, gapCellY, 1800);
            world.SpawnNode(ResType.Gold, size - 1 - gapCellX, size - 1 - gapCellY, 1800);

            world.ApplyStartupEconomy();
            world.SpawnStartingPeasants();
            return world;
        }

        /// <summary>编辑器用：把某方主城挪到指定格（旧位置解除阻挡，新位置清地形并阻挡）。</summary>
        public bool MoveCastle(Team team, int cx, int cy)
        {
            var castle = NearestCastle(team, 0f, 0f);
            if (castle == null) return false;

            BuildingFootprint.Bounds(castle.Type, cx, cy, out int nx0, out int ny0, out int nx1, out int ny1);
            if (nx0 < 2 || ny0 < 2 || nx1 >= Map.Size - 2 || ny1 >= Map.Size - 2)
                return false;

            // 主城不能挪到另一座建筑/资源占用上：地图编辑器里拖主城笔刷时最容易撞上。
            // 旧主城自己的格子允许重合（小步平移）；其它任何 blocked 格都算重叠。
            BuildingFootprint.Bounds(castle.Type, castle.CellX, castle.CellZ, out int ox0, out int oy0, out int ox1, out int oy1);
            for (int y = ny0; y <= ny1; y++)
            {
                for (int x = nx0; x <= nx1; x++)
                {
                    if (!Map.InBounds(x, y)) return false;
                    bool oldCastleCell = x >= ox0 && x <= ox1 && y >= oy0 && y <= oy1;
                    if (Map.IsBlocked(x, y) && !oldCastleCell) return false;
                }
            }

            for (int y = oy0; y <= oy1; y++)
                for (int x = ox0; x <= ox1; x++)
                    if (Map.InBounds(x, y)) Map.SetBlocked(x, y, false);

            for (int y = ny0; y <= ny1; y++)
            {
                for (int x = nx0; x <= nx1; x++)
                {
                    if (!Map.InBounds(x, y)) continue;
                    Map.SetTerrain(x, y, Terrain.Grass);
                    Map.SetBlocked(x, y, true);
                }
            }

            castle.CellX = cx;
            castle.CellZ = cy;
            BuildingFootprint.CenterWorld(Map, castle.Type, cx, cy, out castle.X, out castle.Z);
            return true;
        }

        /// <summary>设置某方的起始资源（自定义对局的"起始资源倍率"用）。</summary>
        public void SetStartResources(Team team, int gold, int wood, int food, int stone)
        {
            var p = Players[(int)team];
            p.Gold = gold;
            p.Wood = wood;
            p.Food = food;
            p.Stone = stone;
        }

        /// <summary>某个槽位开局白送几个农民（0 号槽 = 玩家，其余全是 AI —— 队友 AI 也算 AI）。</summary>
        public static int StartPeasantsFor(int slot)
        {
            return Math.Max(0, slot == 0 ? SimTuning.StartPeasants : SimTuning.AiStartPeasants);
        }

        /// <summary>
        /// 按"我方 / AI"两套开局参数发资源和农民，<paramref name="scale"/> 是设置里的「起始资源 ×0.5/×1/×2」。
        ///
        /// 以前这段散在两处：World 构造函数读 SimTuning，BattleBootstrap.Restart 又写死 200/200/320 覆盖一遍 ——
        /// 结果参数面板里的「起始金」根本不生效。现在只有这一个入口。
        /// 只改资源；农民在城堡造出来的那一刻就刷好了（数量取当时的 alliance）。
        /// </summary>
        public void ApplyStartupEconomy(float scale = 1f)
        {
            if (scale <= 0f) scale = 1f;

            for (int i = 0; i < PlayerCount; i++)
            {
                // 只有 0 号槽是玩家。队友 AI（2v2/3v3 的 1、2 号槽）也必须吃「AI」那套 ——
                // 以前按联盟分支，结果队友拿的是玩家的开局资源，看起来就像"自定义参数套到了每个 AI 头上"。
                bool ai = i != 0;
                SetStartResources((Team)i,
                    (int)Math.Round((ai ? SimTuning.AiStartGold : SimTuning.StartGold) * scale),
                    (int)Math.Round((ai ? SimTuning.AiStartWood : SimTuning.StartWood) * scale),
                    (int)Math.Round((ai ? SimTuning.AiStartFood : SimTuning.StartFood) * scale),
                    (int)Math.Round((ai ? SimTuning.AiStartStone : SimTuning.StartStone) * scale));
            }
        }

        /// <summary>
        /// 每个参战槽位在主城旁刷开局农民（数量见 <see cref="StartPeasantsFor"/>）。
        ///
        /// 用"补到目标数"而不是"直接刷 target 个"：队伍对战是先在 1v1 世界上刷过一遍、
        /// 再把红方基地过户给 2 号槽的，直接刷会让 0 号槽和过户过去的槽位都拿双份
        /// （2v2 实测玩家 4 个农民、敌方第一个槽 14 个）。
        /// </summary>
        public void SpawnStartingPeasants()
        {
            for (int i = 0; i < PlayerCount; i++)
            {
                var team = (Team)i;
                var c = NearestCastle(team, 0f, 0f);
                if (c == null) continue;

                int want = StartPeasantsFor(i);
                int have = 0;
                for (int u = 0; u < Units.Count; u++)
                {
                    var unit = Units[u];
                    if (unit.Alive && unit.Team == team && unit.Type == UnitType.Peasant) have++;
                }
                if (have < want) SpawnPeasantsAround(team, c.CellX, c.CellZ, want - have);
            }
        }

        /// <summary>
        /// 从地图数据构造一个世界（地图编辑器"试玩"、内置地图、自定义地图都走这条路）。
        /// 和 CreateDefault 的区别：地形、资源点、主城位置全部来自数据，不是写死的。
        ///
        /// `perSide` 是"每边几个玩家"：
        ///   0 或不传 → 按地图自己写的（两侧基点数取较小值）；
        ///   1/2/3   → 按设置里的对局规模，**数据里不够就沿垂直中线自动补**（22/16/12 米依次试）。
        /// 手摆的基地优先，自动补的只是兜底 —— 所以"编辑器里摆 3 座城再打 3v3"是精确的。
        /// </summary>
        public static World CreateCustom(MapData data) { return CreateCustom(data, 0); }

        public static World CreateCustom(MapData data, int perSide)
        {
            if (data == null || data.Size <= 4) return null;
            if (data.CountBases(0) == 0 || data.CountBases(1) == 0) return null;

            int avail = Math.Min(data.CountBases(0), data.CountBases(1));
            int n = perSide <= 0 ? avail : perSide;
            n = Math.Clamp(n, 1, 3);

            var map = new GridMap(data.Size);
            for (int y = 0; y < data.Size; y++)
                for (int x = 0; x < data.Size; x++)
                    map.SetTerrain(x, y, data.Get(x, y));

            // 主城要占 3×3，先把每座城的脚下清出来，免得编辑器把城摆在山里导致开局就输
            for (int i = 0; i < data.Bases.Count; i++)
            {
                var b = data.Bases[i];
            if (b.X >= 0 && b.Y >= 0) ClearArea(map, b.X, b.Y, 3);
            }

            var world = new World(map);
            world.PlayerCount = n * 2;
            world.SuppressStartingPeasants = data.SuppressStartingPeasants;

            // 槽位顺序：0..n-1 蓝方、n..2n-1 红方（1v1 就是 0 蓝 1 红，和以前完全一致）
            for (int i = 0; i < world.PlayerCount; i++) world.SetAlliance((Team)i, i < n ? 0 : 1);

            // 先摆数据里写了的基地：第 i 个蓝方槽用第 i 个蓝方基点，红方同理
            var castles = new Building[n, 2];
            for (int i = 0; i < n; i++)
            {
                for (int side = 0; side < 2; side++)
                {
                    if (i >= data.CountBases(side)) continue;   // 数据里没这么多，下面自动补
                    var b = data.BaseAt(side, i);
                    castles[i, side] = PlaceCastleNear(world, (Team)SlotOf(side, i, n), b.X, b.Y);
                }
            }

            // 数据里不够的（比如 2v2 打一张 1v1 的图）：沿"垂直中线"自动补，规则和 CreateTeamMatch 一样
            FillMissingTeamBases(world, n, castles);

            for (int i = 0; i < data.Nodes.Count; i++)
            {
                var node = data.Nodes[i];
                world.SpawnNode(node.Kind, node.X, node.Y, node.Amount);
            }
            SpawnPlacedObjects(world, data);

            // 联盟/槽位刚定下来（2v2 里 1 号槽是蓝方），开局资源要按新的归属重算一遍
            world.ApplyStartupEconomy();
            if (!data.SuppressStartingPeasants) world.SpawnStartingPeasants();
            return world;
        }

        /// <summary>
        /// 任意 2/3 方、每方 1~6 人：地图数据必须为每个参战方提供足够的主城点。
        /// 槽位按方连续编号（0..c0-1 蓝、接着红、最后紫），新模式的生成图走这条路。
        /// 旧的两边等人数模式继续走上面的 CreateCustom(data, perSide)，不改既有随机/自动补基地行为。
        /// </summary>
        public static World CreateCustom(MapData data, int sides, int[] sideCounts)
        {
            if (data == null || data.Size <= 4 || sideCounts == null) return null;
            if (sides < 2 || sides > Teams.MaxSides) return null;

            int total = 0;
            int[] slotStart = new int[Teams.MaxSides];
            for (int s = 0; s < sides; s++)
            {
                int count = sideCounts[s];
                if (count < 1 || count > Teams.MaxPlayersPerSide) return null;
                if (data.CountBases(s) < count) return null;
                slotStart[s] = total;
                total += count;
            }
            if (total < 2 || total > Teams.MaxSlots) return null;

            var map = new GridMap(data.Size);
            for (int y = 0; y < data.Size; y++)
                for (int x = 0; x < data.Size; x++)
                    map.SetTerrain(x, y, data.Get(x, y));

            // 3×3 主城脚下和农民站位必须是空的；自定义图也可能把主城摆在山里。
            for (int i = 0; i < data.Bases.Count; i++)
            {
                var b = data.Bases[i];
            if (b.X >= 0 && b.Y >= 0) ClearArea(map, b.X, b.Y, 3);
            }

            var world = new World(map);
            world.PlayerCount = total;
            world.SuppressStartingPeasants = data.SuppressStartingPeasants;
            for (int s = 0; s < sides; s++)
                for (int i = 0; i < sideCounts[s]; i++)
                    world.Alliance[slotStart[s] + i] = s;

            for (int s = 0; s < sides; s++)
            {
                for (int i = 0; i < sideCounts[s]; i++)
                {
                    var basePt = data.BaseAt(s, i);
                    var castle = PlaceCastleNear(world, (Team)(slotStart[s] + i), basePt.X, basePt.Y);
                    if (castle == null) return null;
                }
            }

            for (int i = 0; i < data.Nodes.Count; i++)
            {
                var node = data.Nodes[i];
                world.SpawnNode(node.Kind, node.X, node.Y, node.Amount);
            }
            SpawnPlacedObjects(world, data);

            world.ApplyStartupEconomy();
            if (!data.SuppressStartingPeasants) world.SpawnStartingPeasants();
            return world;
        }

        /// <summary>第 i 个玩家在第 side 侧（0 蓝 / 1 红）的世界槽位号。</summary>
        public static int SlotOf(int side, int index, int perSide)
        {
            return side == 0 ? index : perSide + index;
        }

        /// <summary>把地图数据里的场景预置建筑/单位放进新世界；建筑直接建成，单位按格子定位。</summary>
        private static void SpawnPlacedObjects(World w, MapData data)
        {
            if (w == null || data == null) return;

            for (int i = 0; i < data.PlacedBuildings.Count; i++)
            {
                var pb = data.PlacedBuildings[i];
                if (pb.Type == BuildingType.Castle) continue;
                if (pb.Side < 0 || pb.Slot < 0) continue;
                if (pb.Side >= Teams.MaxSides || pb.Slot >= w.SideCount(pb.Side)) continue;
                var team = w.TeamAtSide(pb.Side, pb.Slot);
                w.PlaceScenarioBuilding(team, pb.Type, pb.X, pb.Y);
            }

            for (int i = 0; i < data.PlacedUnits.Count; i++)
            {
                var pu = data.PlacedUnits[i];
                if (pu.Side < 0 || pu.Slot < 0) continue;
                if (pu.Side >= Teams.MaxSides || pu.Slot >= w.SideCount(pu.Side)) continue;
                var team = w.TeamAtSide(pu.Side, pu.Slot);
                float wx, wz;
                w.Map.CellToWorld(pu.X, pu.Y, out wx, out wz);
                w.SpawnScenarioUnit(pu.Type, team, wx, wz);
            }
        }

        /// <summary>
        /// 给"数据里没有基地"的槽位自动补一座城 + 门口资源。
        /// 主城按 A→B 轴线的垂直方向左右交替（22 → 16 → 12 米依次试），保证一定摆得下。
        /// </summary>
        private static void FillMissingTeamBases(World w, int perSide, Building[,] castles)
        {
            if (perSide <= 1) return;

            var a = castles[0, 0] != null ? castles[0, 0] : w.NearestCastle(Team.Player, 0f, 0f);
            var b = castles[0, 1] != null ? castles[0, 1] : w.NearestCastle(Team.Enemy, 0f, 0f);
            if (a == null || b == null) return;

            float dx = b.X - a.X, dz = b.Z - a.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 0.001f) { dx = 1f; dz = 1f; len = 1.414f; }
            float px = -dz / len, pz = dx / len;   // 垂直方向

            for (int i = 1; i < perSide; i++)
            {
                float sign = (i % 2 == 1) ? 1f : -1f;
                float[] tries = { 22f, 16f, 12f };

                bool blue = castles[i, 0] != null, red = castles[i, 1] != null;
                for (int t = 0; t < tries.Length && (!blue || !red); t++)
                {
                    float off = tries[t] * sign;
                    if (!blue) blue = SpawnSideBase(w, (Team)SlotOf(0, i, perSide), a.X + px * off, a.Z + pz * off);
                    if (!red) red = SpawnSideBase(w, (Team)SlotOf(1, i, perSide), b.X - px * off, b.Z - pz * off);
                }
            }
        }

        /// <summary>
        /// 把一个"两边各一个主城"的世界扩成每边 perSide 个玩家：
        /// 改人口槽、写联盟、把红方基地过户给红方 1 号槽，再沿垂直方向补出队友基地。
        /// </summary>
        public static void SetupTeamBases(World w, int perSide)
        {
            if (w == null || perSide <= 1) return;

            w.PlayerCount = perSide * 2;

            // 联盟：前 perSide 个是蓝方，后 perSide 个是红方
            for (int i = 0; i < w.PlayerCount; i++) w.SetAlliance((Team)i, i < perSide ? 0 : 1);

            var a = w.NearestCastle(Team.Player, 0f, 0f);
            var b = w.NearestCastle(Team.Enemy, 0f, 0f);
            if (a == null || b == null) return;

            // 1 号槽原本代表红方：队伍对战里 1 号槽是蓝方，所以先把它过户给红方第一个玩家
            var redFirst = (Team)perSide;
            MoveSide(w, Team.Enemy, redFirst);

            float dx = b.X - a.X, dz = b.Z - a.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 0.001f) { dx = 1f; dz = 1f; len = 1.414f; }
            float px = -dz / len, pz = dx / len;   // 垂直方向

            for (int i = 1; i < perSide; i++)
            {
                // 一侧摆一个，方向交替（+/-），否则 3 号玩家会被推到 52 米外、直接出界摆不下。
                // 距离从 22 往回收：地图边角上 22 摆不下就试 16、12，保证每个玩家都有基地。
                float sign = (i % 2 == 1) ? 1f : -1f;
                float[] tries = { 22f, 16f, 12f };

                bool blue = false, red = false;
                for (int t = 0; t < tries.Length && (!blue || !red); t++)
                {
                    float off = tries[t] * sign;
                    if (!blue) blue = SpawnSideBase(w, (Team)i, a.X + px * off, a.Z + pz * off);
                    if (!red) red = SpawnSideBase(w, (Team)(perSide + i), b.X - px * off, b.Z - pz * off);
                }
            }

            // 联盟刚改过（蓝图位变了），开局资源要按新的归属重算；农民也在这里统一补
            w.ApplyStartupEconomy();
            w.SpawnStartingPeasants();
        }

        private static void ClearArea(GridMap map, int cx, int cy, int half)
        {
            for (int y = cy - half; y <= cy + half; y++)
                for (int x = cx - half; x <= cx + half; x++)
                    if (map.InBounds(x, y)) map.SetTerrain(x, y, Terrain.Grass);
        }

        /// <summary>在主城周围摆 count 个农民（由内向外一圈圈找，最多 6 圈）。</summary>
        private void SpawnPeasantsAround(Team team, int cx, int cy, int count)
        {
            int spawned = 0;
            for (int r = 2; r <= 12 && spawned < count; r++)
            {
                for (int dy = -r; dy <= r && spawned < count; dy++)
                {
                    for (int dx = -r; dx <= r && spawned < count; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;
                        if (!Map.IsPassable(cx + dx, cy + dy)) continue;
                        SpawnPeasantAtCell(team, cx + dx, cy + dy);
                        spawned++;
                    }
                }
            }
        }

        private static void PaintForest(GridMap map, int cx, int cy)
        {
            for (int y = cy - 3; y <= cy + 3; y++)
            {
                for (int x = cx - 3; x <= cx + 3; x++)
                {
                    if (map.InBounds(x, y) && map.GetTerrain(x, y) == Terrain.Grass)
                        map.SetTerrain(x, y, Terrain.Forest);
                }
            }
        }

        /// <summary>
        /// 摆一个基地。mirror=true 时整个布局绕地图中心旋转 180°，
        /// 保证双方资源分布、与基地的距离完全一致。
        /// </summary>
        private void BuildBase(Team team, int px, int py, bool mirror)
        {
            int X(int x) { return mirror ? Map.Size - 1 - x : x; }
            int Y(int y) { return mirror ? Map.Size - 1 - y : y; }

            var castle = PlaceBuilding(team, BuildingType.Castle, X(px), Y(py), true);
            if (castle != null)
            {
                castle.SetProgress(1f);
                // 起始主城直接算建成，人口上限要立刻生效
                Players[(int)team].PopCap += castle.Def.PopCap;
            }

            // 储量（2026-12-03 下调）：原来 4000/4000/3000 让 3 个农民要采 62 分钟才见底，
            // 而一局才 10 分钟 —— 等于金矿永远用不完，"抢矿/扩张"就没有意义。
            // 现在单点 1500/1500/1100：3 人约 14 分钟采空，中后期必须往中间走。
            SpawnNode(ResType.Gold, X(px + 7), Y(py + 2), 1500);
            SpawnNode(ResType.Gold, X(px + 2), Y(py + 8), 1500);
            SpawnNode(ResType.Gold, X(px - 6), Y(py + 6), 1100);
            SpawnNode(ResType.Wood, X(px - 7), Y(py - 3), 500);
            SpawnNode(ResType.Wood, X(px - 3), Y(py - 8), 500);
            SpawnNode(ResType.Stone, X(px + 9), Y(py - 5), 350);

            // 2026-12-05：玩家要求"多放一些资源"。每边再加 2 金 2 木 1 石，
            // 位置铺在基地外圈，开局就能四五个农民同时采，不用先抢。
            SpawnNode(ResType.Gold, X(px - 2), Y(py + 9), 900);
            SpawnNode(ResType.Gold, X(px + 10), Y(py + 7), 750);
            SpawnNode(ResType.Wood, X(px - 9), Y(py + 1), 600);
            SpawnNode(ResType.Wood, X(px + 1), Y(py - 9), 550);
            SpawnNode(ResType.Stone, X(px - 8), Y(py - 7), 450);
        }

        private void SpawnPeasantAtCell(Team team, int cx, int cy)
        {
            float wx, wz;
            Map.CellToWorld(cx, cy, out wx, out wz);
            SpawnUnit(UnitType.Peasant, team, wx, wz);
        }

        // ---------------- 生成 ----------------

        public ResNode SpawnNode(ResType kind, int gx, int gy, float amount)
        {
            if (!Map.NearestPassable(gx + 0.5f - Map.Size * 0.5f, gy + 0.5f - Map.Size * 0.5f, out gx, out gy)) return null;
            var n = new ResNode { Kind = kind, Amount = amount, MaxAmount = amount, Radius = 0.9f, Hp = 1f, MaxHp = 1f };
            n.Team = Team.Player;
            Map.CellToWorld(gx, gy, out n.X, out n.Z);
            n.Id = _nextId++;
            Nodes.Add(n);
            _byId[n.Id] = n;
            Map.SetBlocked(gx, gy, false); // 资源点不挡路，单位可以贴上去采
            return n;
        }

        /// <summary>新兵之间至少隔这么远，避免一出生就叠在一起。</summary>
        private const float MinSpawnSpacing = 1.1f;

        /// <summary>在给定点附近找一个可通行、而且没有单位站着的格子（由近及远）。</summary>
        private bool FindFreeCellNear(float wx, float wz, float spacing, out int gx, out int gy)
        {
            Map.WorldToCell(wx, wz, out gx, out gy);
            float spacing2 = spacing * spacing;

            for (int r = 0; r <= 10; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (r > 0 && Math.Abs(dx) != r && Math.Abs(dy) != r) continue;

                        int cx = gx + dx;
                        int cy = gy + dy;
                        if (!Map.InBounds(cx, cy) || !Map.IsPassable(cx, cy)) continue;

                        float px, pz;
                        Map.CellToWorld(cx, cy, out px, out pz);
                        if (IsCellOccupied(px, pz, spacing2)) continue;

                        gx = cx;
                        gy = cy;
                        return true;
                    }
                }
            }
            return false;
        }

        private bool IsCellOccupied(float x, float z, float sqrSpacing)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive) continue;
                float dx = u.X - x;
                float dz = u.Z - z;
                if (dx * dx + dz * dz < sqrSpacing) return true;
            }
            return false;
        }

        /// <summary>
        /// 当前队列头部还要多久造好（秒）。建筑等级越高越快。
        /// 逻辑和 UI 都从这里取，避免"进度条算的时长"和"实际训练时长"对不上。
        /// </summary>
        public static float TrainSeconds(Building b)
        {
            if (b == null || b.Queue.Count == 0) return 0f;
            float speedFactor = 1f - SimTuning.BuildingTrainSpeedPerLevel * (b.Level - 1);
            // 2026-12-22 玩家：兵营/主城升级后生产军队或农民的速度要提升。
            if (speedFactor < 0.05f) speedFactor = 0.05f;
            return Defs.Unit(b.Queue[0]).BuildTime * speedFactor;
        }

        /// <summary>当前队列头部的训练进度（0~1），没有队列返回 0。</summary>
        public static float TrainProgress(Building b)
        {
            float total = TrainSeconds(b);
            if (total <= 0.01f) return 0f;
            return Math.Min(1f, Math.Max(0f, b.QueueTimer / total));
        }

        public Unit SpawnUnit(UnitType type, Team team, float x, float z)
        {
            // 出兵时找一个"没人站"的格子：新兵全挤在同一个点上，
            // 分离逻辑会先把它们互相推开，画面上一出生就散开乱窜。
            int freeX, freeY;
            if (FindFreeCellNear(x, z, MinSpawnSpacing, out freeX, out freeY))
            {
                Map.CellToWorld(freeX, freeY, out x, out z);
            }
            else
            {
                Map.NearestPassable(x, z, out freeX, out freeY);
                Map.CellToWorld(freeX, freeY, out x, out z);
            }

            var def = Defs.Unit(type);
            // 升级过的兵种：新兵一出生就带着当前等级的加成（生命 +15%/级）。
            // 攻击/护甲不用写在这里 —— 那两项是在 Damage() 里按"攻方/守方等级"实时算的。
            int unitLvl = Players[(int)team].UnitLevel[(int)type];
            float maxHp = def.Hp * (1f + SimTuning.UnitHpPerLevel * unitLvl);

            var u = new Unit
            {
                Type = type,
                Def = def,
                Team = team,
                X = x,
                Z = z,
                PrevX = x,
                PrevZ = z,
                Radius = def.Radius,
                Hp = maxHp,
                MaxHp = maxHp,
                State = UnitState.Idle,
            };
            u.Id = _nextId++;
            Units.Add(u);
            _byId[u.Id] = u;
            Players[(int)team].Pop += def.Pop;
            // 0.327：带兵种给表现层（马嘶/训练音区分），不改变模拟逻辑。
            Emit(GameEventType.UnitTrained, x, z, team, (int)type);
            return u;
        }

        /// <summary>地图编辑器放置的场景单位：正常生成并登记，存盘时只导出这一类。</summary>
        public Unit SpawnScenarioUnit(UnitType type, Team team, float x, float z)
        {
            var u = SpawnUnit(type, team, x, z);
            if (u != null) ScenarioUnitIds.Add(u.Id);
            return u;
        }

        /// <summary>地图编辑器删除场景单位：只允许删预置对象，不动默认开局农民。</summary>
        public bool RemoveScenarioUnit(Unit u)
        {
            if (u == null || !u.Alive || !ScenarioUnitIds.Contains(u.Id)) return false;
            var p = Players[(int)u.Team];
            p.Pop = Math.Max(0, p.Pop - u.Def.Pop);
            u.Alive = false;
            ScenarioUnitIds.Remove(u.Id);
            // 地图编辑器是删除，不是战死：不要留下 Remains 让渲染层继续画尸体。
            Units.Remove(u);
            _byId.Remove(u.Id);
            return true;
        }

        /// <summary>地图编辑器移动场景单位到另一格；目标格必须可走且没有别的单位。</summary>
        public bool MoveScenarioUnit(Unit u, int gx, int gy)
        {
            if (u == null || !u.Alive || !ScenarioUnitIds.Contains(u.Id)) return false;
            if (!Map.InBounds(gx, gy) || !Map.IsPassable(gx, gy)) return false;
            for (int i = 0; i < Units.Count; i++)
            {
                var o = Units[i];
                if (o == u || !o.Alive) continue;
                int ox, oy;
                Map.WorldToCell(o.X, o.Z, out ox, out oy);
                if (ox == gx && oy == gy) return false;
            }
            float wx, wz;
            Map.CellToWorld(gx, gy, out wx, out wz);
            u.X = wx;
            u.Z = wz;
            u.PrevX = wx;
            u.PrevZ = wz;
            u.GoalX = wx;
            u.GoalZ = wz;
            u.State = UnitState.Idle;
            u.PathLen = 0;
            u.PathIdx = 0;
            u.DirectOk = true;
            u.StuckTime = 0f;
            u.StuckTries = 0;
            u.GhostUntil = 0f;
            return true;
        }

        /// <summary>
        /// 这一格能不能放建筑。预览高亮和真正放置共用同一个判断，
        /// 避免出现"显示绿色但点了没反应"。
        /// </summary>
        public bool CanPlaceBuilding(Team team, BuildingType type, int gx, int gy, bool ignoreCost = false)
        {
            var def = Defs.Building(type);
            BuildingFootprint.Bounds(type, gx, gy, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (!Map.InBounds(x, y)) return false;
                    if (!Map.IsPassable(x, y)) return false;
                }
            }

            if (ignoreCost) return true;
            var p = Players[(int)team];
            return p.Wood >= def.CostWood && p.Stone >= def.CostStone;
        }

        public Building PlaceBuilding(Team team, BuildingType type, int gx, int gy, bool free = false)
        {
            var def = Defs.Building(type);
            if (!CanPlaceBuilding(team, type, gx, gy, free)) return null;

            var p = Players[(int)team];
            if (!free)
            {
                p.Wood -= def.CostWood;
                p.Stone -= def.CostStone;
            }

            var b = new Building
            {
                Type = type,
                Def = def,
                Team = team,
                Radius = def.Footprint * 0.5f,
                // 同类建筑已经升过级：新建筑直接按已解锁等级建，不从 Lv1 重来。
                // 升级费是"按类型"的科技进度，已有建筑一起升过；这样再造同类不会再掉回 1 级。
                Level = Math.Max(1, p.BuildingLevel[(int)type]),
                Progress = 0f,
                CellX = gx,
                CellZ = gy,
            };
            b.MaxHp = def.Hp * (1f + SimTuning.BuildingHpPerLevel * (b.Level - 1));
            b.Id = _nextId++;
            BuildingFootprint.CenterWorld(Map, type, gx, gy, out b.X, out b.Z);
            b.SetProgress(0f);

            BuildingFootprint.Bounds(type, gx, gy, out int px0, out int py0, out int px1, out int py1);
            for (int y = py0; y <= py1; y++)
                for (int x = px0; x <= px1; x++)
                    Map.SetBlocked(x, y, true);
            // 2026-12-26 玩家反馈：建筑可以压在农民脚下，人就被封在新占地里。
            // 落地后把占地里的单位推到最近的可通行格；不清状态/目标，下一步会重新寻路。
            EvacuateUnitsFromFootprint(px0, py0, px1, py1);

            Buildings.Add(b);
            _byId[b.Id] = b;
            IndexBuilding(b);
            // 不用手动清缓存：Map.Version 变了，PathService 的缓存和连通域下一 tick 自动重建。
            return b;
        }

        /// <summary>建筑占地刚被标成阻挡后，把站在里面的单位挪到最近可通行格，避免人被困死。</summary>
        private void EvacuateUnitsFromFootprint(int x0, int y0, int x1, int y1)
        {
            if (Units.Count == 0) return;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                // 只救没有 AI 接管的玩家单位：AI 建造节奏对单位被挤出很敏感（opening/economy
                // 基准会漂移），AI 保留旧行为；玩家的新手/采集单位不再被工地封死。
                if (!u.Alive || u.Team != Team.Player || IsAiControlled(u.Team)) continue;
                Map.WorldToCell(u.X, u.Z, out int ux, out int uy);
                if (ux < x0 || ux > x1 || uy < y0 || uy > y1) continue;
                if (!Map.NearestPassable(u.X, u.Z, out int nx, out int ny)) continue;
                Map.CellToWorld(nx, ny, out u.X, out u.Z);
                u.PathLen = 0;
                u.PathIdx = 0;
                u.DirectOk = false;
                u.PathFailed = false;
                u.RepathTimer = 0f;
                u.StuckTime = 0f;
                u.StuckTries = 0;
                UnitsEvacuatedFromFootprint++;
            }
        }

        /// <summary>地图编辑器放置的场景建筑：免费建成并登记，存盘时只导出这一类。</summary>
        public Building PlaceScenarioBuilding(Team team, BuildingType type, int gx, int gy)
        {
            var b = PlaceBuilding(team, type, gx, gy, true);
            if (b == null) return null;
            b.SetProgress(1f);
            Players[(int)team].PopCap += b.Def.PopCap;
            ScenarioBuildingIds.Add(b.Id);
            return b;
        }

        /// <summary>地图编辑器删除场景建筑：退人口上限、解除阻挡；不计战损。</summary>
        public bool RemoveScenarioBuilding(Building b)
        {
            if (b == null || !b.Alive || !ScenarioBuildingIds.Contains(b.Id)) return false;
            if (b.Complete && b.Def.PopCap > 0)
            {
                int perLevel = b.Type == BuildingType.Castle
                    ? SimTuning.CastlePopPerLevel : SimTuning.OtherPopPerLevel;
                int gain = b.Def.PopCap + perLevel * (b.Level - 1);
                var p = Players[(int)b.Team];
                p.PopCap = Math.Max(0, p.PopCap - gain);
            }
            BuildingFootprint.Bounds(b.Type, b.CellX, b.CellZ, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (Map.InBounds(x, y)) Map.SetBlocked(x, y, false);
            b.Alive = false;
            b.Hp = 0f;
            ScenarioBuildingIds.Remove(b.Id);
            UnindexBuilding(b);
            Buildings.Remove(b);
            _byId.Remove(b.Id);
            return true;
        }

        /// <summary>地图编辑器移动场景建筑：旧占地先腾空再按新位置重判；目标格有单位则拒绝。</summary>
        public bool MoveScenarioBuilding(Building b, int gx, int gy)
        {
            if (b == null || !b.Alive || !ScenarioBuildingIds.Contains(b.Id)) return false;
            BuildingFootprint.Bounds(b.Type, b.CellX, b.CellZ, out int ox0, out int oy0, out int ox1, out int oy1);
            for (int y = oy0; y <= oy1; y++)
                for (int x = ox0; x <= ox1; x++)
                    if (Map.InBounds(x, y)) Map.SetBlocked(x, y, false);

            if (!CanPlaceBuilding(b.Team, b.Type, gx, gy, true))
            {
                for (int y = oy0; y <= oy1; y++)
                    for (int x = ox0; x <= ox1; x++)
                        if (Map.InBounds(x, y)) Map.SetBlocked(x, y, true);
                return false;
            }

            int nx0, ny0, nx1, ny1;
            BuildingFootprint.Bounds(b.Type, gx, gy, out nx0, out ny0, out nx1, out ny1);
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive) continue;
                int ux, uy;
                Map.WorldToCell(u.X, u.Z, out ux, out uy);
                if (ux >= nx0 && ux <= nx1 && uy >= ny0 && uy <= ny1)
                {
                    for (int y = oy0; y <= oy1; y++)
                        for (int x = ox0; x <= ox1; x++)
                            if (Map.InBounds(x, y)) Map.SetBlocked(x, y, true);
                    return false;
                }
            }

            for (int y = ny0; y <= ny1; y++)
                for (int x = nx0; x <= nx1; x++)
                    if (Map.InBounds(x, y)) Map.SetBlocked(x, y, true);
            b.CellX = gx;
            b.CellZ = gy;
            BuildingFootprint.CenterWorld(Map, b.Type, gx, gy, out b.X, out b.Z);
            return true;
        }

        // ---------------- 状态查询 ----------------

        public Entity GetEntity(int id)
        {
            Entity e;
            return _byId.TryGetValue(id, out e) ? e : null;
        }

        private void IndexBuilding(Building b)
        {
            _buildingsByTypeTeam[(int)b.Type, (int)b.Team].Add(b);
            if (_buildingGrid != null)
                _buildingGrid[BuildingGridIndex(b.X, b.Z)].Add(b);
            if (b.Type == BuildingType.Castle)
            {
                _castles.Add(b);
                _dropoffsByTeam[(int)b.Team].Add(b);
            }
            else if (b.Type == BuildingType.Warehouse)
            {
                _dropoffsByTeam[(int)b.Team].Add(b);
            }
        }

        private void UnindexBuilding(Building b)
        {
            _buildingsByTypeTeam[(int)b.Type, (int)b.Team].Remove(b);
            if (_buildingGrid != null)
                _buildingGrid[BuildingGridIndex(b.X, b.Z)].Remove(b);
            if (b.Type == BuildingType.Castle)
            {
                _castles.Remove(b);
                _dropoffsByTeam[(int)b.Team].Remove(b);
            }
            else if (b.Type == BuildingType.Warehouse)
            {
                _dropoffsByTeam[(int)b.Team].Remove(b);
            }
        }

        /// <summary>改建筑归属（队伍对战过户）后重建；只在开局/编辑器会走，不在热路径。</summary>
        private void RebuildBuildingIndex()
        {
            for (int t = 0; t < BuildingTypeCount; t++)
                for (int i = 0; i < Teams.MaxSlots; i++)
                    _buildingsByTypeTeam[t, i].Clear();
            for (int i = 0; i < Teams.MaxSlots; i++) _dropoffsByTeam[i].Clear();
            _castles.Clear();
            if (_buildingGrid != null)
                for (int i = 0; i < _buildingGrid.Length; i++) _buildingGrid[i].Clear();
            for (int i = 0; i < Buildings.Count; i++) IndexBuilding(Buildings[i]);
        }

        private void InitBuildingGrid()
        {
            _buildingGridCols = Math.Max(1, (int)Math.Ceiling(Map.Size / BuildingGridCell));
            _buildingGrid = new List<Building>[_buildingGridCols * _buildingGridCols];
            for (int i = 0; i < _buildingGrid.Length; i++)
                _buildingGrid[i] = new List<Building>(4);
        }

        private int BuildingGridIndex(float x, float z)
        {
            float half = Map.Size * 0.5f;
            int cx = (int)Math.Floor((x + half) / BuildingGridCell);
            int cz = (int)Math.Floor((z + half) / BuildingGridCell);
            if (cx < 0) cx = 0; else if (cx >= _buildingGridCols) cx = _buildingGridCols - 1;
            if (cz < 0) cz = 0; else if (cz >= _buildingGridCols) cz = _buildingGridCols - 1;
            return cz * _buildingGridCols + cx;
        }

        /// <summary>
        /// 2026-12-25：给 AI/查询读建筑索引。返回内部列表，**只读**，调用方不得修改；
        /// 和 Buildings 一样可能短暂包含已死建筑，遍历时仍要判 Alive。
        /// </summary>
        public IReadOnlyList<Building> BuildingsOf(Team team, BuildingType type)
        {
            return _buildingsByTypeTeam[(int)type, (int)team];
        }

        /// <summary>全部主城（只读）；AI 选主城目标时不用再扫全部建筑。</summary>
        public IReadOnlyList<Building> Castles
        {
            get { return _castles; }
        }

        public Building NearestCastle(Team team, float x, float z)
        {
            CallsNearestCastle++;
            Building best = null;
            float bestD = float.MaxValue;
            var list = _buildingsByTypeTeam[(int)BuildingType.Castle, (int)team];
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (!b.Alive || b.Type != BuildingType.Castle || b.Team != team || !b.Complete) continue;
                float d = b.DistTo(x, z);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        /// <summary>本联盟任意玩家的主城。自己的城没了但盟友还在时，AI 继续在盟友家运作。</summary>
        public Building NearestAlliedCastle(Team team, float x, float z)
        {
            CallsNearestAlliedCastle++;
            Building best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < _castles.Count; i++)
            {
                var b = _castles[i];
                if (!b.Alive || b.Type != BuildingType.Castle || !b.Complete) continue;
                if (!IsAlly(team, b.Team)) continue;
                float d = b.DistTo(x, z);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        /// <summary>
        /// 最近的可交货点：主城或仓库（都必须已建成）。
        /// 农民采满一趟就往这里跑，所以仓库盖在矿区旁边能实打实省掉路上时间。
        /// </summary>
        public Building NearestDropoff(Team team, float x, float z)
        {
            CallsNearestDropoff++;
            Building best = null;
            float bestD = float.MaxValue;
            var list = _dropoffsByTeam[(int)team];
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (!b.Alive || b.Team != team || !b.Complete) continue;
                if (b.Type != BuildingType.Castle && b.Type != BuildingType.Warehouse) continue;
                float d = b.DistTo(x, z);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        /// <summary>B 周围至少有一格可通行、且该格与农民连通。只给“原目标不可达”的回退路径用。</summary>
        private bool DropoffReachableFrom(float sx, float sz, Building b)
        {
            BuildingFootprint.Bounds(b.Type, b.CellX, b.CellZ, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0 - 1; y <= y1 + 1; y++)
                for (int x = x0 - 1; x <= x1 + 1; x++)
                {
                    if (x >= x0 && x <= x1 && y >= y0 && y <= y1) continue;
                    if (!Map.InBounds(x, y) || !Map.IsPassable(x, y)) continue;
                    Map.CellToWorld(x, y, out float wx, out float wz);
                    if (Paths.CanReach(sx, sz, wx, wz)) return true;
                }
            return false;
        }

        /// <summary>去掉不可达的最近交货点，找下一座真正可达的主城/仓库。</summary>
        private Building NearestReachableDropoff(Team team, float x, float z, int excludeId)
        {
            Building best = null;
            float bestD = float.MaxValue;
            var list = _dropoffsByTeam[(int)team];
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (!b.Alive || b.Team != team || !b.Complete || b.Id == excludeId) continue;
                if (b.Type != BuildingType.Castle && b.Type != BuildingType.Warehouse) continue;
                float d = b.DistTo(x, z);
                if (d >= bestD) continue;
                if (!DropoffReachableFrom(x, z, b)) continue;
                bestD = d;
                best = b;
            }
            return best;
        }

        /// <summary>
        /// 仓库光环：在半径内有己方仓库时，采集速度倍率（没有仓库就是 1.0）。
        /// 2026-12-25 起只查该队伍的仓库索引（通常个位数），不再扫全部建筑。
        /// </summary>
        public float GatherBonus(Team team, float x, float z)
        {
            CallsGatherBonus++;
            var list = _buildingsByTypeTeam[(int)BuildingType.Warehouse, (int)team];
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (!b.Alive || b.Team != team || !b.Complete || b.Type != BuildingType.Warehouse) continue;
                float dx = b.X - x;
                float dz = b.Z - z;
                if (dx * dx + dz * dz <= Defs.WarehouseBonusRadius * Defs.WarehouseBonusRadius)
                    return 1f + Defs.WarehouseGatherBonus;
            }
            return 1f;
        }

        public Building NearestBuilding(Team team, BuildingType type, float x, float z)
        {
            CallsNearestBuilding++;
            Building best = null;
            float bestD = float.MaxValue;
            var list = _buildingsByTypeTeam[(int)type, (int)team];
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (!b.Alive || b.Type != type || b.Team != team || !b.Complete) continue;
                float d = b.DistTo(x, z);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        public ResNode NearestNode(ResType kind, float x, float z)
        {
            ResNode best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < Nodes.Count; i++)
            {
                var n = Nodes[i];
                if (!n.Alive || n.Kind != kind || n.Amount <= 0f) continue;
                float d = n.DistTo(x, z);
                if (d < bestD) { bestD = d; best = n; }
            }
            return best;
        }

        /// <summary>该建筑占地是否包含活资源点。仅玩家放置 UI 用它做提示/拦截；AI 不改选址，避免经济 A/B 漂移。</summary>
        public bool FootprintHasAliveNode(int gx, int gy, int cells)
        {
            BuildingFootprint.Bounds(cells, gx, gy, out int x0, out int y0, out int x1, out int y1);
            for (int i = 0; i < Nodes.Count; i++)
            {
                var n = Nodes[i];
                if (!n.Alive) continue;
                Map.WorldToCell(n.X, n.Z, out int nx, out int ny);
                if (nx >= x0 && nx <= x1 && ny >= y0 && ny <= y1) return true;
            }
            return false;
        }

        /// <summary>矿点不可达时的备用目标：只挑与农民连通的同类矿，避免原地无限重算。</summary>
        private ResNode NearestReachableNode(ResType kind, float x, float z, int excludeId)
        {
            ResNode best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < Nodes.Count; i++)
            {
                var n = Nodes[i];
                if (!n.Alive || n.Kind != kind || n.Amount <= 0f || n.Id == excludeId) continue;
                float d = n.DistTo(x, z);
                if (d >= bestD) continue;
                if (!Paths.CanReach(x, z, n.X, n.Z)) continue;
                bestD = d;
                best = n;
            }
            return best;
        }

        /// <summary>
        /// 最近的敌人。**敌我判定走联盟**（IsFoe），不是"队伍不同"——
        /// 2v2 里盟友的兵就站在旁边，不能当成敌人打。
        /// </summary>
        public Entity NearestEnemy(Team team, float x, float z, float range, Entity source = null)
        {
            Entity best = null;
            float bestD = range;
            int bestId = int.MaxValue;

            // 2026-12-12 万兵优化：只查"半径覆盖的格子"，不再扫全表。
            // range 很大（比如塔/调试查询）时退回线性扫描，避免网格范围退化成全图。
            if (_grid != null && range <= 20f)
            {
                int cx0, cz0, cx1, cz1;
                _grid.Range(x, z, range, out cx0, out cz0, out cx1, out cz1);
                for (int cz = cz0; cz <= cz1; cz++)
                {
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        int cell = cz * _grid.Cols + cx;
                        int end = _grid.CellEnd(cell);
                        for (int k = _grid.CellStart(cell); k < end; k++)
                        {
                            // 网格里存的是 Units 的**下标**，而 Units 会在单位死亡时压缩。
                            // 建筑（箭塔）这一帧是在 UpdateUnits 之前调的，网格可能是上一拍的，
                            // 下标就越界了 —— 2026-12-14 SimBench 实测直接抛 ArgumentOutOfRange。
                            // 越界/已失效的格子跳过即可：同样的 tick 顺序在回放里也跳过同样的条目，不影响确定性。
                            int wi = _grid.ItemAt(k);
                            if (wi < 0 || wi >= Units.Count) continue;
                            var u = Units[wi];
                            if (!u.Alive || !IsFoe(team, u.Team)) continue;
                            float d = u.DistTo(x, z);
                            if (d > bestD + 1e-5f) continue;
                            if (d > bestD - 1e-5f && u.Id >= bestId) continue;
                            if (!IsVisibleTo(team, u.X, u.Z)) continue;
                            if (!HasAttackSight(u, x, z, source)) continue;
                            if (d < bestD - 1e-5f || (Math.Abs(d - bestD) <= 1e-5f && u.Id < bestId))
                            {
                                bestD = d; best = u; bestId = u.Id;
                            }
                        }
                    }
                }
            }
            else
            {
                for (int i = 0; i < Units.Count; i++)
                {
                    var u = Units[i];
                    if (!u.Alive || !IsFoe(team, u.Team)) continue;
                    float d = u.DistTo(x, z);
                    if (d > bestD + 1e-5f) continue;
                    if (d > bestD - 1e-5f && u.Id >= bestId) continue;
                    if (!IsVisibleTo(team, u.X, u.Z)) continue;
                    if (!HasAttackSight(u, x, z, source)) continue;
                    if (d < bestD - 1e-5f || (Math.Abs(d - bestD) <= 1e-5f && u.Id < bestId))
                    {
                        bestD = d; best = u; bestId = u.Id;
                    }
                }
            }

            // 自定义地图可能有几千座预置建筑（早期缓存区里就有上万格墙/房屋/箭塔）。
            // 旧版虽然先测距再查视线，仍要每兵扫全图建筑。现在走建筑粗网格，只看
            // 查询半径覆盖的格子；距离与“同距取建筑列表先出现者”的取舍保持不变
            // （列表按创建顺序=Id升序，同距取更小 Id）。
            float unitBestD = bestD;
            if (_buildingGrid != null && range <= 20f)
            {
                float half = Map.Size * 0.5f;
                int cx0 = (int)Math.Floor((x - range + half) / BuildingGridCell);
                int cy0 = (int)Math.Floor((z - range + half) / BuildingGridCell);
                int cx1 = (int)Math.Floor((x + range + half) / BuildingGridCell);
                int cy1 = (int)Math.Floor((z + range + half) / BuildingGridCell);
                if (cx0 < 0) cx0 = 0; else if (cx0 >= _buildingGridCols) cx0 = _buildingGridCols - 1;
                if (cx1 < 0) cx1 = 0; else if (cx1 >= _buildingGridCols) cx1 = _buildingGridCols - 1;
                if (cy0 < 0) cy0 = 0; else if (cy0 >= _buildingGridCols) cy0 = _buildingGridCols - 1;
                if (cy1 < 0) cy1 = 0; else if (cy1 >= _buildingGridCols) cy1 = _buildingGridCols - 1;
                Building bestB = null;
                float bestBD = 0f;
                int bestBId = int.MaxValue;
                for (int cz = cy0; cz <= cy1; cz++)
                {
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        var cell = _buildingGrid[cz * _buildingGridCols + cx];
                        for (int k = 0; k < cell.Count; k++)
                        {
                            var b = cell[k];
                            if (!b.Alive || !IsFoe(team, b.Team)) continue;
                            float d = b.DistTo(x, z);
                            if (d >= unitBestD) continue;
                            if (bestB != null)
                            {
                                if (d > bestBD) continue;
                                if (d == bestBD && b.Id >= bestBId) continue;
                            }
                            if (!IsVisibleTo(team, b.X, b.Z)) continue;
                            if (!HasAttackSight(b, x, z, source)) continue;
                            if (bestB == null || d < bestBD || (d == bestBD && b.Id < bestBId))
                            {
                                bestB = b;
                                bestBD = d;
                                bestBId = b.Id;
                            }
                        }
                    }
                }
                if (bestB != null) return bestB;
            }
            else
            {
                for (int i = 0; i < Buildings.Count; i++)
                {
                    var b = Buildings[i];
                    if (!b.Alive || !IsFoe(team, b.Team)) continue;
                    float d = b.DistTo(x, z);
                    if (d >= bestD) continue;
                    if (!IsVisibleTo(team, b.X, b.Z)) continue;
                    if (!HasAttackSight(b, x, z, source)) continue;
                    bestD = d; best = b;
                }
            }
            return best;
        }

        /// <summary>
        /// 自动索敌的可达性：目标在对岸/墙后时，直线被地形挡住，近战会一直往水里挤。
        /// 检查到目标边缘的直线（建筑中心格本身是 blocked，不能拿中心格查）。
        /// 玩家明确点的攻击仍走寻路，不受这条自动索敌限制。
        /// </summary>
        private bool HasAttackSight(Entity target, float fromX, float fromZ, Entity source = null)
        {
            if (target == null) return false;
            float dx = target.X - fromX;
            float dz = target.Z - fromZ;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            float tx = target.X, tz = target.Z;
            // 建筑占地是方形，角落比 Radius 远；往目标退到外接圆以外再查直线，
            // 否则斜着打主城会被自己的占地格判成"看不见"。
            float stop = target.IsBuilding ? target.Radius * 1.75f + 0.6f : target.Radius + 0.6f;
            if (len <= stop) return true;
            if (len > stop && len > 0.001f)
            {
                float s = stop / len;
                tx -= dx * s;
                tz -= dz * s;
            }
            float sx = fromX, sz = fromZ;
            // 箭塔的中心格本身就是 blocked：直线检测必须先跨过自己的占地，
            // 否则 Map.LineClear 从起点格就被判 false，塔永远找不到目标。
            if (source is Building sb)
            {
                float skip = sb.Def.Footprint * 0.5f + 0.9f;
                // 贴脸的敌人（站在塔脚/建筑边上）不要因为"跳过自己占地"后起点超过终点
                // 被判成没有视线；否则塔会漏掉正在拆自己的近战兵，只打远处目标。
                if (len <= skip + stop + 0.25f) return true;
                if (len > skip && len > 0.001f)
                {
                    sx += dx / len * skip;
                    sz += dz / len * skip;
                }
            }
            return Map.LineClear(sx, sz, tx, tz);
        }

        public bool CanAfford(Team team, UnitType type)
        {
            var d = Defs.Unit(type);
            var p = Players[(int)team];
            return p.Gold >= d.CostGold && p.Wood >= d.CostWood && p.Food >= d.CostFood;
        }

        public bool CanAffordBuilding(Team team, BuildingType type)
        {
            var d = Defs.Building(type);
            var p = Players[(int)team];
            return p.Wood >= d.CostWood && p.Stone >= d.CostStone;
        }

        /// <summary>
        /// 队列里占了多少人口。
        /// 训练下单时就按"现有 + 队列 + 这一个"算人口上限，否则会出现
        /// "排了 8 个兵却只能出 2 个"，玩家还以为是 bug。
        /// </summary>
        public int QueuedPop(Team team)
        {
            int pop = 0;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (!b.Alive || b.Team != team) continue;
                for (int q = 0; q < b.Queue.Count; q++)
                    pop += Defs.Unit(b.Queue[q]).Pop;
            }
            return pop;
        }

        /// <summary>
        /// 人口够不够再排一个（含队列）。训练和"点生产时的提示"都走它，
        /// 所以玩家看到的上限就是实际的上限。
        /// </summary>
        public bool HasPopRoom(Team team, UnitType type)
        {
            var p = Players[(int)team];
            return p.Pop + QueuedPop(team) + Defs.Unit(type).Pop <= p.PopCap;
        }

        // ---------------- 指令录制 / 回放 ----------------

        /// <summary>已经跑完的 tick 数（1 起）。指令按"下一 tick"盖章，回放按它对齐。</summary>
        public int NowTick;

        /// <summary>
        /// 非 null 时，**玩家**的每条指令都会同时进这里。
        /// AI 在 Tick 内部下的指令不记（AI 是确定性的，回放时它自己会再走一遍），
        /// 记了等于同一件事做两遍 —— 训练会 double 扣钱。
        /// </summary>
        public CommandRecorder Recorder;

        /// <summary>Tick 内部跑 AI 的这段时间。见 <see cref="Recorder"/>。</summary>
        private bool _aiPhase;

        /// <summary>回放/联机时锁住规则档；单机实战允许玩家显式切换并写入 Rule 事件。</summary>
        public bool RulesLocked;

        /// <summary>已经录制/回放的规则事件数（诊断）。</summary>
        public int RuleEvents;

        private void Record(CommandType type, IList<int> ids,
                            int a = 0, int b = 0, int c = 0, int d = 0, float x = 0f, float z = 0f)
        {
            if (Recorder == null || _aiPhase) return;

            int[] copy = null;
            byte side = 0;
            if (ids != null && ids.Count > 0)
            {
                copy = new int[ids.Count];
                for (int i = 0; i < ids.Count; i++) copy[i] = ids[i];

                var e = GetEntity(copy[0]);
                if (e != null) side = (byte)e.Team;
            }

            Recorder.Add(new SimCommand
            {
                Tick = NowTick + 1,   // 下一 tick 才生效，和"界面上点完、下一帧执行"一致
                Side = side,
                Type = type,
                A = a, B = b, C = c, D = d,
                X = x, Z = z,
                Ids = copy,
            });
        }

        private void RecordTeam(CommandType type, Team team, int a = 0, int b = 0)
        {
            if (Recorder == null || _aiPhase) return;
            Recorder.Add(new SimCommand
            {
                Tick = NowTick + 1,
                Side = (byte)team,
                Type = type,
                A = a, B = b,
            });
        }

        /// <summary>
        /// 单机对局中显式切换性能档规则（目前是 AI 思考间隔）。先立即生效，再录一条下一 tick 的
        /// Rule 事件供回放重现；没有录制器、回放/联机锁定或处于 AI 阶段时拒绝。
        /// </summary>
        public bool RequestAiThinkInterval(float interval)
        {
            if (_aiPhase || GameOver) return false;
            if (!SimRuleGuard.CanRequestMidMatch(Recorder != null, RulesLocked)) return false;
            if (!SimRuleGuard.IsValidAiThinkInterval(interval)) return false;
            if (Math.Abs(SimTuning.AiThinkInterval - interval) <= 0.0001f) return false;
            if (!SimRuleGuard.ApplyRule(SimRuleGuard.RuleAiThinkInterval, interval)) return false;

            RuleEvents++;
            Recorder.Add(new SimCommand
            {
                Tick = NowTick + 1,
                Side = 0,
                Type = CommandType.Rule,
                A = SimRuleGuard.RuleAiThinkInterval,
                X = interval,
            });
            return true;
        }

        /// <summary>
        /// 执行一条录下来的指令。回放和以后的网络输入都从这里进。
        /// 返回值 = 这条指令有没有产生效果（训练没钱、建造位置不合法就是 false）。
        /// </summary>
        public bool Execute(SimCommand cmd)
        {
            var ids = cmd.Ids;
            switch (cmd.Type)
            {
                case CommandType.Move: CommandMove(ids, cmd.X, cmd.Z); return true;
                case CommandType.AttackMove: CommandAttackMove(ids, cmd.X, cmd.Z); return true;
                case CommandType.Attack: CommandAttack(ids, cmd.A); return true;
                case CommandType.Gather: CommandGather(ids, cmd.A); return true;
                case CommandType.Build: return CommandBuild(cmd.A, (BuildingType)cmd.B, cmd.C, cmd.D);
                case CommandType.Train: return CommandTrain(cmd.A, (UnitType)cmd.B);
                case CommandType.Stop: CommandStop(ids); return true;
                case CommandType.ResumeBuild: return CommandResumeBuild(ids, cmd.A);
                case CommandType.UpgradeUnit: return CommandUpgradeUnit((Team)cmd.Side, (UnitType)cmd.A);
                case CommandType.UpgradeBuilding: return CommandUpgradeBuilding((Team)cmd.Side, cmd.A);
                case CommandType.AllAttack: return CommandAllAttack((Team)cmd.Side) > 0;
                case CommandType.AllAttackSustained: return CommandAllAttackSustained((Team)cmd.Side) > 0;
                case CommandType.AllAttackSustainedStop:
                    CommandAllAttackSustainedStop((Team)cmd.Side);
                    return true;
                case CommandType.AllRetreat: return CommandAllRetreat((Team)cmd.Side) > 0;
                case CommandType.SellFood: return SellFood((Team)cmd.Side, cmd.A);
                case CommandType.SellWood: return SellWood((Team)cmd.Side, cmd.A);
                case CommandType.UpgradeBuildingAll: return CommandUpgradeBuildingAll((Team)cmd.Side, cmd.A);
                case CommandType.DemolishBuilding: return CommandDemolishBuilding((Team)cmd.Side, cmd.A);
                case CommandType.Rule:
                    if (!SimRuleGuard.ApplyRule(cmd.A, cmd.X)) return false;
                    RuleEvents++;
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 整局状态的校验码。录像回放每隔几十 tick 比一次：对不上就说明两边已经不是同一局棋了，
        /// 越早发现越好找（单位位置、血量、资源、采集量、人口全在里面）。
        ///
        /// 浮点先量化到 1/1024 再进哈希：同一台机器上本来就是逐位相同的，
        /// 量化只是为了让"几乎一样"不会被误判成"不一样"。
        /// </summary>
        public ulong Checksum()
        {
            ulong h = 14695981039346656037UL;
            Mix(ref h, NowTick);
            Mix(ref h, Q(Time));

            for (int i = 0; i < PlayerCount; i++)
            {
                var p = Players[i];
                Mix(ref h, p.Gold); Mix(ref h, p.Wood); Mix(ref h, p.Food); Mix(ref h, p.Stone);
                Mix(ref h, p.Pop); Mix(ref h, p.PopCap);
                for (int k = 0; k < p.UnitLevel.Length; k++) Mix(ref h, p.UnitLevel[k]);
            }

            Mix(ref h, Units.Count);
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                Mix(ref h, u.Id); Mix(ref h, (int)u.Team); Mix(ref h, (int)u.Type);
                Mix(ref h, (int)u.State); Mix(ref h, u.TargetId);
                Mix(ref h, Q(u.X)); Mix(ref h, Q(u.Z)); Mix(ref h, Q(u.Hp));
                Mix(ref h, Q(u.Carry)); Mix(ref h, u.PathLen); Mix(ref h, u.PathIdx);
                Mix(ref h, u.AttackMove ? 1 : 0);
            }

            Mix(ref h, Buildings.Count);
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                Mix(ref h, b.Id); Mix(ref h, (int)b.Team); Mix(ref h, (int)b.Type);
                Mix(ref h, Q(b.Hp)); Mix(ref h, Q(b.Progress)); Mix(ref h, b.Level);
                Mix(ref h, b.Queue.Count);
            }

            Mix(ref h, Nodes.Count);
            for (int i = 0; i < Nodes.Count; i++)
            {
                var n = Nodes[i];
                Mix(ref h, n.Id); Mix(ref h, n.Alive ? 1 : 0); Mix(ref h, Q(n.Amount));
            }

            Mix(ref h, GameOver ? 1 : 0);
            Mix(ref h, (int)Winner);
            for (int i = 0; i < Teams.MaxSlots; i++)
            {
                Mix(ref h, UnitsKilled[i]); Mix(ref h, UnitsLost[i]);
                Mix(ref h, BuildingsRazed[i]); Mix(ref h, UnitsTrained[i]);
                Mix(ref h, Q(Gathered[i])); Mix(ref h, Q(FoodProduced[i]));
            }
            return h;
        }

        private static int Q(float v)
        {
            float s = v * 1024f;
            if (s > 2147483000f) return 2147483000;
            if (s < -2147483000f) return -2147483000;
            return (int)s;
        }

        private static void Mix(ref ulong h, int v)
        {
            h ^= (uint)v;
            h *= 1099511628211UL;
        }

        // ---------------- 玩家/AI 指令 ----------------

        public void CommandMove(IList<int> ids, float x, float z)
        {
            Record(CommandType.Move, ids, x: x, z: z);
            CancelAttackSustainedForPlayerOrder(ids);
            IssueGroupMove(ids, x, z, false);
        }

        public void CommandAttackMove(IList<int> ids, float x, float z)
        {
            Record(CommandType.AttackMove, ids, x: x, z: z);
            CancelAttackSustainedForPlayerOrder(ids);
            IssueGroupMove(ids, x, z, true);
        }

        private readonly List<int> _allAttackIds = new List<int>(128);
        /// <summary>
        /// 每槽位“持续进攻”锁定的目标建筑 id，-1 = 未开启。
        /// 2026-12-24：目标活着时绝不重算；只有被拆/丢失后才按全军重心选下一座。
        /// </summary>
        private readonly int[] _allAttackSustainedTarget = new int[Teams.MaxSlots];

        /// <summary>
        /// 全军进攻：把某一方所有作战单位一起派去打对方主城；主城没了就打最近的敌方建筑。
        /// 目标按**全军当前重心**选，不再用地图原点（旧实现会在三方/自定义图上选到意外的城）。
        /// 返回实际参战的人数，0 = 没兵或者没目标。
        /// 走的是和玩家手动下令完全相同的 CommandAttackMove，所以阵型和寻路表现一致。
        /// 默认 G 是单次命令：这里会清掉同槽位的“持续进攻”状态。
        /// </summary>
        public int CommandAllAttack(Team team)
        {
            RecordTeam(CommandType.AllAttack, team);
            CancelAttackSustainedForPlayerOrder(team);
            return IssueAllAttack(team, false);
        }

        /// <summary>
        /// 持续进攻：和全军进攻同一次出击，但锁定目标，目标被拆后自动换下一座。
        /// 必须由玩家显式开启；默认的全军进攻（G）不改变语义。
        /// </summary>
        public int CommandAllAttackSustained(Team team)
        {
            RecordTeam(CommandType.AllAttackSustained, team);
            // 重新开启/刷新时先清掉旧锁定；真选出目标后再写回去。
            ClearAttackSustained(team);
            return IssueAllAttack(team, true);
        }

        /// <summary>玩家关闭持续进攻：当前战斗照常打，只是不再自动换下一座。</summary>
        public bool CommandAllAttackSustainedStop(Team team)
        {
            RecordTeam(CommandType.AllAttackSustainedStop, team);
            int i = (int)team;
            bool was = i >= 0 && i < Teams.MaxSlots && _allAttackSustainedTarget[i] >= 0;
            ClearAttackSustained(team);
            return was;
        }

        public bool IsAllAttackSustained(Team team)
        {
            int i = (int)team;
            return i >= 0 && i < Teams.MaxSlots && _allAttackSustainedTarget[i] >= 0;
        }

        /// <summary>当前持续进攻锁定的建筑 id；未开启 = -1。探针/界面用。</summary>
        public int AllAttackSustainedTargetId(Team team)
        {
            int i = (int)team;
            return i >= 0 && i < Teams.MaxSlots ? _allAttackSustainedTarget[i] : -1;
        }

        /// <summary>和命令走同一套目标选择，供探针/界面查询。</summary>
        public Building DebugAllAttackTarget(Team team)
        {
            int n = CollectMilitaryUnits(team, out float cx, out float cz);
            if (n == 0) return null;
            return PickAllAttackTarget(team, cx, cz);
        }

        /// <summary>
        /// 选全军进攻目标：优先敌主城，其次任何敌方建筑；按**己方军队重心**排序。
        /// 旧实现用 DistTo(0,0)（地图左下角），三方图/自定义图会把队伍送向意外的城。
        /// 并列保留建筑列表顺序，保证回放确定性。
        /// </summary>
        private Building PickAllAttackTarget(Team team, float ax, float az)
        {
            Building bestCastle = null;
            Building bestAny = null;
            float bestCastleD = float.MaxValue;
            float bestAnyD = float.MaxValue;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (!b.Alive || !IsFoe(team, b.Team)) continue;
                float dx = b.X - ax;
                float dz = b.Z - az;
                float d = dx * dx + dz * dz;
                if (d < bestAnyD) { bestAnyD = d; bestAny = b; }
                if (b.Type == BuildingType.Castle && d < bestCastleD)
                {
                    bestCastleD = d;
                    bestCastle = b;
                }
            }
            return bestCastle ?? bestAny;
        }

        /// <summary>收集某方所有存活作战单位，同时返回重心。</summary>
        private int CollectMilitaryUnits(Team team, out float cx, out float cz)
        {
            _allAttackIds.Clear();
            float sx = 0f, sz = 0f;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive || u.Team != team || !u.IsMilitary) continue;
                _allAttackIds.Add(u.Id);
                sx += u.X;
                sz += u.Z;
            }
            int n = _allAttackIds.Count;
            cx = n > 0 ? sx / n : 0f;
            cz = n > 0 ? sz / n : 0f;
            return n;
        }

        private int IssueAllAttack(Team team, bool sustained)
        {
            int n = CollectMilitaryUnits(team, out float cx, out float cz);
            if (n == 0)
            {
                if (sustained) ClearAttackSustained(team);
                return 0;
            }
            Building target = PickAllAttackTarget(team, cx, cz);
            if (target == null)
            {
                if (sustained) ClearAttackSustained(team);
                return 0;
            }
            // 走内部入口，不要再记一条录像：持续进攻的后续换城也要靠状态重放，不能重复录。
            IssueGroupMove(_allAttackIds, target.X, target.Z, true);
            if (sustained) _allAttackSustainedTarget[(int)team] = target.Id;
            return n;
        }

        /// <summary>
        /// 持续进攻的自动换城：目标死亡/不再有效，并且玩家没有用新指令取消时，
        /// 按当前全军重心锁定下一座。目标活着时不重选，避免左右摇摆。
        /// 在 Tick 末尾、CheckVictory 之前调用；玩家指令在下一 tick 执行时会取消本状态。
        /// </summary>
        private void UpdateAllAttackSustained()
        {
            if (GameOver) { ClearAllAttackSustained(); return; }
            for (int ti = 0; ti < Teams.MaxSlots; ti++)
            {
                int targetId = _allAttackSustainedTarget[ti];
                if (targetId < 0) continue;
                Team team = (Team)ti;
                // 兵打光了就把状态收掉；否则后面补出来的兵会在“旧目标终于被盟友拆掉”时
                // 突然被拉去续攻，玩家会以为这个开关还在自动工作。
                if (!HasMilitaryUnits(team)) { ClearAttackSustained(team); continue; }
                var target = GetEntity(targetId) as Building;
                if (target != null && target.Alive && IsFoe(team, target.Team)) continue;

                int n = CollectMilitaryUnits(team, out float cx, out float cz);
                if (n == 0) { ClearAttackSustained(team); continue; }
                Building next = PickAllAttackTarget(team, cx, cz);
                if (next == null) { ClearAttackSustained(team); continue; }
                IssueGroupMove(_allAttackIds, next.X, next.Z, true);
                _allAttackSustainedTarget[ti] = next.Id;
            }
        }

        private bool HasMilitaryUnits(Team team)
        {
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (u.Alive && u.Team == team && u.IsMilitary) return true;
            }
            return false;
        }

        private void ClearAttackSustained(Team team)
        {
            int i = (int)team;
            if (i >= 0 && i < Teams.MaxSlots) _allAttackSustainedTarget[i] = -1;
        }

        private void ClearAllAttackSustained()
        {
            for (int i = 0; i < Teams.MaxSlots; i++) _allAttackSustainedTarget[i] = -1;
        }

        /// <summary>
        /// 玩家新指令会中止持续进攻。用 Tick 已有的 _aiPhase 区分来源：
        /// AI 阶段自己的移动/采集不会误取消；回放里玩家指令从 Execute 进来时标志为 false，行为一致。
        /// </summary>
        private void CancelAttackSustainedForPlayerOrder(Team team)
        {
            if (_aiPhase) return;
            ClearAttackSustained(team);
        }

        private void CancelAttackSustainedForPlayerOrder(IList<int> ids)
        {
            if (_aiPhase || ids == null) return;
            for (int i = 0; i < ids.Count; i++)
            {
                var e = GetEntity(ids[i]);
                if (e != null) ClearAttackSustained(e.Team);
            }
        }

        private void CancelAttackSustainedForPlayerOrder(int id)
        {
            if (_aiPhase) return;
            var e = GetEntity(id);
            if (e != null) ClearAttackSustained(e.Team);
        }

        /// <summary>
        /// 全军撤退：所有作战单位撤回主城附近。
        ///
        /// 两个细节都不能省：
        ///   1. 清掉 `AttackMove` —— 不清的话，退到半路又被"走到敌城再打"的旧指令拉回去；
        ///   2. 目标点用**主城旁边最近的可通行格**，而不是主城坐标本身 ——
        ///      主城那几格是被建筑占住的，路径算不出来。
        /// 返回实际撤退的人数，0 = 没兵。
        /// </summary>
        public int CommandAllRetreat(Team team)
        {
            RecordTeam(CommandType.AllRetreat, team);
            CancelAttackSustainedForPlayerOrder(team);

            var castle = NearestCastle(team, 0f, 0f);
            if (castle == null) return 0;

            _allAttackIds.Clear();
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive || u.Team != team || !u.IsMilitary) continue;
                u.AttackMove = false;
                _allAttackIds.Add(u.Id);
            }
            if (_allAttackIds.Count == 0) return 0;

            float gx = castle.X, gz = castle.Z;
            int cx, cy;
            if (Map.NearestPassable(castle.X, castle.Z, out cx, out cy))
                Map.CellToWorld(cx, cy, out gx, out gz);

            // 同 CommandAllAttack：走内部入口，免得录像里多出一条同义的"移动"
            IssueGroupMove(_allAttackIds, gx, gz, false);
            return _allAttackIds.Count;
        }

        // ---------- 集团移动 ----------

        private readonly List<Unit> _moveUnits = new List<Unit>(64);
        /// <summary>一次集团指令里已经分出去的阵位格（一格一个目的地，绝不把两个人塞进同一格）。</summary>
        private readonly HashSet<int> _slotClaims = new HashSet<int>();
        private float[] _slotX = new float[64];
        private float[] _slotZ = new float[64];
        private float[] _slotLateral = new float[64];
        private float[] _unitLateral = new float[64];
        private int[] _slotOrder = new int[64];
        private int[] _unitOrder = new int[64];

        /// <summary>
        /// 集团移动。这是 AoE / SC2 的标准做法，也是和"每个单位各算一条路"最大的区别：
        ///   1. 整队只寻路一次（队伍中心 → 目标），得到一条**走廊**；
        ///   2. 到目标点排阵位，阵位按横向坐标就近分配，单位和阵位都不交叉；
        ///   3. 每个单位把走廊整体横向平移，占一条自己的车道。
        /// 于是二十个兵过同一个缺口时是"一队人挤过去"，而不是二十条互相穿过的路线。
        /// </summary>
        public void IssueGroupMove(IList<int> ids, float x, float z, bool attackMove)
        {
            _moveUnits.Clear();
            float cx = 0f;
            float cz = 0f;
            for (int i = 0; i < ids.Count; i++)
            {
                var u = GetEntity(ids[i]) as Unit;
                if (u == null || !u.Alive) continue;
                _moveUnits.Add(u);
                cx += u.X;
                cz += u.Z;
            }

            int n = _moveUnits.Count;
            if (n == 0) return;
            if (!_aiPhase)
            {
                for (int i = 0; i < n; i++)
                {
                    Unit mu = _moveUnits[i];
                    if (mu.Kiting || mu.KiteHoldUntil > 0f || mu.KiteReenterAt > 0f
                        || mu.KiteGroupManaged || mu.KiteGroupHasSlot)
                    {
                        ClearKiting(mu);
                    }
                }
            }
            cx /= n;
            cz /= n;
            _slotClaims.Clear();

            EnsureMoveBuffers(n);

            // 2026-12-24 全军进攻/反复下令：
            //   1. 同目标、同类型的集团命令重复到达时，正在移动/交战的单位不再重排阵型，
            //      保留原目标、航点和朝向；
            //   2. 只给新单位/空闲单位补阵位；
            //   3. 目标点落在一座敌建筑上时记下它，单位到阵位后继续打这座建筑，
            //      否则大阵型的外圈会停在 12m 索敌圈外永远待命。
            int[] assaultByTeam = attackMove ? new int[Teams.MaxSlots] : null;
            if (assaultByTeam != null)
                for (int i = 0; i < assaultByTeam.Length; i++) assaultByTeam[i] = -2;

            bool allActiveRepeat = true;
            for (int i = 0; i < n; i++)
            {
                var qu = _moveUnits[i];
                if (!SameGroupOrder(qu, x, z, attackMove)
                    || (qu.State != UnitState.Moving && qu.State != UnitState.Attacking))
                {
                    allActiveRepeat = false;
                    break;
                }
            }
            if (allActiveRepeat)
            {
                if (attackMove)
                {
                    for (int i = 0; i < n; i++)
                    {
                        var qu = _moveUnits[i];
                        int ti = (int)qu.Team;
                        if (assaultByTeam[ti] == -2) assaultByTeam[ti] = FindAssaultBuildingId(qu.Team, x, z);
                        qu.AssaultTargetId = assaultByTeam[ti];
                    }
                }
                else
                {
                    for (int i = 0; i < n; i++) _moveUnits[i].AssaultTargetId = -1;
                }
                return;
            }
            int orderId = ++_nextOrderId;

            // 被跳过的活跃单位仍占着原阵位；先把它们的格子保留下来，
            // 免得补阵位的新单位被分到同一个格。
            for (int i = 0; i < n; i++)
            {
                var qu = _moveUnits[i];
                if (!SameGroupOrder(qu, x, z, attackMove)
                    || (qu.State != UnitState.Moving && qu.State != UnitState.Attacking))
                    continue;
                int qx, qy;
                Map.WorldToCell(qu.ResumeX, qu.ResumeZ, out qx, out qy);
                if (Map.InBounds(qx, qy) && Map.IsPassable(qx, qy)) _slotClaims.Add(Map.Index(qx, qy));
                Map.WorldToCell(qu.GoalX, qu.GoalZ, out qx, out qy);
                if (Map.InBounds(qx, qy) && Map.IsPassable(qx, qy)) _slotClaims.Add(Map.Index(qx, qy));
            }

            // 朝向 = 队伍中心 → 目标；横队垂直于它
            float fx = x - cx;
            float fz = z - cz;
            float flen = (float)Math.Sqrt(fx * fx + fz * fz);
            if (flen < 0.01f) { fx = 1f; fz = 0f; }
            else { fx /= flen; fz /= flen; }
            float px = -fz;
            float pz = fx;

            BuildSlots(n, x, z, fx, fz, px, pz);
            MatchSlotsToUnits(n, cx, cz, px, pz);
            // 2026-12-23 E：自动阵型开启时，远程兵优先占据后排阵位。
            // 在这里按单位是否远程重排 _unitOrder，保持 slot 编号不变但不破坏横向就近。
            if (SimTuning.AutoFormation && n >= 3)
            {
                var rangeOrder = new List<int>(n);
                var meleeOrder = new List<int>(n);
                for (int ri = 0; ri < n; ri++)
                {
                    if (_moveUnits[_unitOrder[ri]].Def.Range > 2f) rangeOrder.Add(_unitOrder[ri]);
                    else meleeOrder.Add(_unitOrder[ri]);
                }
                if (rangeOrder.Count > 0 && meleeOrder.Count > 0)
                {
                    // 把远程兵放到排序后的末尾：槽位顺序里后排深度更大。
                    int k = 0;
                    for (int ri = 0; ri < meleeOrder.Count; ri++) _unitOrder[k++] = meleeOrder[ri];
                    for (int ri = 0; ri < rangeOrder.Count; ri++) _unitOrder[k++] = rangeOrder[ri];
                }
            }
            int targetGx, targetGy;
            bool targetOnLand = Map.NearestPassable(x, z, out targetGx, out targetGy);
            float landX = x, landZ = z;
            if (targetOnLand) Map.CellToWorld(targetGx, targetGy, out landX, out landZ);

            // 2026-12-13 玩家选项：关掉"自动列阵"就所有人冲向目标点，
            // 靠分离自然散开（省掉阵位分配，观感更像"一窝蜂"而不是排队）。
            if (!SimTuning.AutoFormation)
            {
                for (int i = 0; i < n; i++)
                {
                    int k = (i * 37) % 9;
                    _slotX[i] = x + ((k % 3) - 1) * 0.7f;
                    _slotZ[i] = z + ((k / 3) - 1) * 0.7f;
                    _slotLateral[i] = 0f;
                    _slotOrder[i] = i;
                    _unitOrder[i] = i;
                }
            }

            // 2026-12-12：人多就换算法。≥64 人同一个目标 → 流场（一次 Dijkstra，全体查表）；
// 否则维持共享走廊（1 次 A* + 每单位烘车道）。
            int corridorLen = 0;
            FlowField flow = null;
            if (n >= SimTuning.FlowFieldUnits)
            {
                int fgx, fgy;
                Map.WorldToCell(x, z, out fgx, out fgy);
                if (Map.NearestPassable(x, z, out fgx, out fgy))
                {
                    flow = GetFlow(fgx, fgy);
                    GroupMoves++;
                }
            }

            if (flow == null)
            {
                PathCallsGroup++;
                corridorLen = Paths.FindPath(cx, cz, x, z, _groupCorridorX, _groupCorridorZ, PathService.MaxWaypoints);
                if (corridorLen > 0) GroupMoves++;
            }

            for (int r = 0; r < n; r++)
            {
                var u = _moveUnits[_unitOrder[r]];
                int slot = _slotOrder[r];

                // 重复的同目标集团命令：已经移动/交战的单位保持原样，
                // 不重新分配阵位、不清航点、不清目标（朝向也就不会翻）。
                bool sameOrder = SameGroupOrder(u, x, z, attackMove);
                if (sameOrder && (u.State == UnitState.Moving || u.State == UnitState.Attacking))
                {
                    if (attackMove)
                    {
                        int ti = (int)u.Team;
                        if (assaultByTeam[ti] == -2) assaultByTeam[ti] = FindAssaultBuildingId(u.Team, x, z);
                        u.AssaultTargetId = assaultByTeam[ti];
                    }
                    else
                    {
                        u.AssaultTargetId = -1;
                    }
                    continue;
                }
                u.HasGroupOrder = true;
                u.OrderId = orderId;
                u.KiteSlot = -1;
                u.KiteGroupManaged = false;
                u.KiteGroupThreat = false;
                u.KiteGroupHasSlot = false;
                u.LastGroupX = x;
                u.LastGroupZ = z;
                u.LastGroupAttackMove = attackMove;
                if (attackMove)
                {
                    int ti = (int)u.Team;
                    if (assaultByTeam[ti] == -2) assaultByTeam[ti] = FindAssaultBuildingId(u.Team, x, z);
                    u.AssaultTargetId = assaultByTeam[ti];
                }
                else
                {
                    u.AssaultTargetId = -1;
                }

                float sx = _slotX[slot];
                float sz = _slotZ[slot];
                int gx, gy;
                Map.WorldToCell(sx, sz, out gx, out gy);
                // 2026-12-21 玩家："自动列阵不整齐"。
                // 旧实现把每个 1.3m 间距的理想阵位再吸到 1m 格中心，整队于是变成歪歪扭扭的格子；
                // 开阔地上直接保留理想阵位（只按格占用判重），只有被占/被挡的才退回格中心。
                if (Map.IsPassable(gx, gy) && _slotClaims.Add(Map.Index(gx, gy)))
                {
                    // 保留理想坐标，不作格心吸附
                }
                else if (ClaimSlotCell(sx, sz, gx, gy, out gx, out gy))
                    Map.CellToWorld(gx, gy, out sx, out sz);
                else if (Map.NearestPassable(sx, sz, out gx, out gy))
                    Map.CellToWorld(gx, gy, out sx, out sz);

                // 阵位如果落到与目标不连通的连通域（山坳/河对岸/封闭凹槽），
                // 这个兵永远走不到；改分配到目标这一侧的最近空位。
                // 这里判断“连通域”而不是“直线穿过水/山”：同域但隔着山脊的阵位
                // 仍保留原阵型（否则几万人会全吸到一个点，bigmove 78% 的老问题）。
                bool slotDisconnected = targetOnLand && !Paths.CanReach(sx, sz, landX, landZ);
                if (targetOnLand && (slotDisconnected || Map.LineCrossesWater(sx, sz, landX, landZ)))
                {
                    if (ClaimSlotCell(landX, landZ, targetGx, targetGy, out gx, out gy))
                        Map.CellToWorld(gx, gy, out sx, out sz);
                    else if (Map.NearestPassable(landX, landZ, out gx, out gy))
                        Map.CellToWorld(gx, gy, out sx, out sz);
                }

                // 2026-12-22 玩家：点全军进攻/大量交战，士兵朝向突然转过去又回来。
                // 目标阵位不变且已有有效路径/正在攻击时，重复同目标命令保留状态。
                // 不用“命令目标中心相同”来粗判：队伍移动后阵位会重排，必须仍按单位目标
                // 精确判断，避免漏掉需要重新分配的阵位。
                // 2026-12-23 路径卡住：原来还要求 u.DirectOk，但沿走廊/A* 航点走的单位
                // DirectOk 一定是 false。AI 每 5 秒重下同一个攻击移动时，这些单位反复
                // 被清 PathLen/PathIdx、退回第一个航点，在角落来回走。
                if (u.State == UnitState.Moving && u.AttackMove == attackMove
                    && u.PathLen >= 0
                    && Math.Abs(u.GoalX - sx) < 0.05f && Math.Abs(u.GoalZ - sz) < 0.05f)
                    continue;
                if (attackMove && u.AttackMove && u.State == UnitState.Attacking
                    && u.TargetId >= 0
                    && Math.Abs(u.ResumeX - sx) < 0.05f && Math.Abs(u.ResumeZ - sz) < 0.05f)
                    continue;
                if (attackMove && u.State == UnitState.Attacking && u.TargetId >= 0
                    && Math.Abs(u.ResumeX - sx) < 0.05f && Math.Abs(u.ResumeZ - sz) < 0.05f)
                    continue;

                u.GoalX = sx;
                u.GoalZ = sz;
                u.AttackMove = attackMove;
                u.ResumeX = sx;
                u.ResumeZ = sz;
                u.TargetId = -1;
                u.PathLen = 0;
                u.PathIdx = 0;
                u.PathGoalX = gx;
                u.PathGoalZ = gy;
                u.DirectOk = true;
                u.StuckTime = 0f;
                u.StuckTries = 0;
                u.RepathTimer = 0f;

                // 已经在阵位 0.75 m 内的闲置单位不再被重新下令（不然 AI 每拍重下同一个集结令，
                // 一堆人就会原地反复起步/停步，看起来像不停闪）。新指令的其它单位照常走。
                if (u.State == UnitState.Idle && u.DistTo(sx, sz) <= 0.75f) continue;
                u.State = UnitState.Moving;

                if (flow != null)
                {
                    // 开阔地直接走向自己的阵位；直线上有墙/障碍的兵才走共享流场。
                    // 否则大集团会先绕到集结点再折回阵位（bigmove 10000/120s 实测 90% → 79%）。
                    if (Map.LineClear(u.X, u.Z, sx, sz))
                    {
                        u.PathLen = 0;
                        u.PathIdx = 0;
                        u.DirectOk = true;
                    }
                    else
                    {
                        // 流场烘焙：从单位所在格顺着场走到目标，再把"自己的阵位"接在最后。
                        int ugx, ugy;
                        Map.WorldToCell(u.X, u.Z, out ugx, out ugy);
                        int baked = flow.Bake(ugx, ugy, u.PathX, u.PathZ, PathService.MaxWaypoints - 1);
                        if (baked > 0)
                        {
                            if (baked < PathService.MaxWaypoints)
                            {
                                u.PathX[baked] = sx;
                                u.PathZ[baked] = sz;
                                baked++;
                            }
                            u.PathLen = baked;
                            u.PathIdx = 0;
                            // 必须带上地图版本，否则 StepTowards 第一拍会因 PathVersion=0 != Map.Version
                            // 把刚烘好的流场航点整批丢掉，退回每单位 A*（大集团于是走走停停）。
                            u.PathVersion = Map.Version;
                            u.PathBlockVersion = Map.PathBlockVersion;
                            u.PathBuiltVersion = Map.Version;
                            u.DirectOk = false;   // 有航点就按航点走
                        }
                        else
                        {
                            u.PathLen = 0;
                            u.DirectOk = true;    // 场里没有这条路（自己那格不可达）：直走兜底
                        }
                    }
                }
                else if (corridorLen > 0)
                    BakeCorridor(u, corridorLen, _slotLateral[slot], px, pz, sx, sz);
            }
        }

        private static bool SameGroupOrder(Unit u, float x, float z, bool attackMove)
        {
            return u.HasGroupOrder && u.LastGroupAttackMove == attackMove
                && Math.Abs(u.LastGroupX - x) <= 0.5f && Math.Abs(u.LastGroupZ - z) <= 0.5f;
        }

        /// <summary>
        /// 2026-12-24：集团攻击移动的目标点落在一座敌建筑上时返回它的 Id。
        /// AllAttack 直接传主城坐标，AI 的推进也传建筑坐标；单位到达外围阵位后
        /// 凭这个目标继续进攻，而不是站在 12m 索敌圈外整队待命。
        /// </summary>
        private int FindAssaultBuildingId(Team team, float x, float z)
        {
            Building best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (!b.Alive || !IsFoe(team, b.Team)) continue;
                float reach = b.Radius + 1.5f;
                if (reach < 2.5f) reach = 2.5f;
                float d = b.DistTo(x, z);
                if (d <= reach && d < bestD) { bestD = d; best = b; }
            }
            return best != null ? best.Id : -1;
        }

        /// <summary>
        /// 2026-12-24：攻击移动的单位到阵位（或意外停在原地）时，如果集团目标是一座
        /// 还活着的敌建筑，就接着打它。负责把“排好阵就结束”变成“排完阵继续进攻”。
        /// </summary>
        private bool TryStartAssault(Unit u)
        {
            if (!u.AttackMove || u.AssaultTargetId < 0) return false;
            var at = GetEntity(u.AssaultTargetId);
            if (at == null || !at.Alive || !IsFoe(u.Team, at.Team))
            {
                u.AssaultTargetId = -1;
                return false;
            }
            u.TargetId = at.Id;
            u.ResumeX = u.GoalX;
            u.ResumeZ = u.GoalZ;
            u.Leashed = true;
            u.LeashX = u.X;
            u.LeashZ = u.Z;
            u.State = UnitState.Attacking;
            return true;
        }

        private void EnsureMoveBuffers(int n)
        {
            if (_slotX.Length >= n) return;
            int cap = 64;
            while (cap < n) cap *= 2;
            _slotX = new float[cap];
            _slotZ = new float[cap];
            _slotLateral = new float[cap];
            _unitLateral = new float[cap];
            _slotOrder = new int[cap];
            _unitOrder = new int[cap];
        }

        /// <summary>方阵：前排居中，后排往后排，避免所有人挤在同一个点上。</summary>
        private void BuildSlots(int n, float x, float z, float fx, float fz, float px, float pz)
        {
            // 阵位间隔 1.3 米：实测 2.0 米会把队列拉成 140 米长、后排要走更远（到达率反而掉到 68%），
            // 所以维持 1.3；5000 人落位后 4~8 米偏差是软分离造成的，可接受。
            const float spacing = 1.3f;
            int cols = (int)Math.Ceiling(Math.Sqrt(n));

            for (int k = 0; k < n; k++)
            {
                int row = k / cols;
                int col = k % cols;
                int inRow = Math.Min(cols, n - row * cols);
                float lateral = (col - (inRow - 1) * 0.5f) * spacing;
                float depth = row * spacing;

                _slotX[k] = x + px * lateral - fx * depth;
                _slotZ[k] = z + pz * lateral - fz * depth;
                _slotLateral[k] = lateral;
            }
        }

        /// <summary>
        /// 阵位分配：单位和阵位各自按"横向坐标"排序后一一对应。
        /// 这样左边的人去左边的位子，谁都不用横穿队列 —— 这一步做错，
        /// 整队到点之后会原地换位，看着像一群无头苍蝇。
        /// </summary>
        private void MatchSlotsToUnits(int n, float cx, float cz, float px, float pz)
        {
            for (int i = 0; i < n; i++)
            {
                _unitOrder[i] = i;
                _unitLateral[i] = (_moveUnits[i].X - cx) * px + (_moveUnits[i].Z - cz) * pz;
            }
            for (int i = 0; i < n; i++) _slotOrder[i] = i;

            InsertionSort(_slotOrder, _slotLateral, n);
            InsertionSort(_unitOrder, _unitLateral, n);
        }

        /// <summary>
        /// 给一个阵位抢一个"没被本指令其它人占用的可通行格"。原来直接 NearestPassable：
        /// 目标点在墙角/凹陷里时，许多阵位会被吸附到同一格，几十个人抢一个点 → 互相推挤、
        /// 走不到、看起来一直在闪。现在按离目标格由近到远的环找空位（最多 8 格），
        /// 一格只给一个人；实在找不到才退回最近的可通行格。
        /// </summary>
        private bool ClaimSlotCell(float wantX, float wantZ, int gx, int gy, out int ox, out int oy)
        {
            ox = gx;
            oy = gy;
            if (Map.InBounds(gx, gy) && Map.IsPassable(gx, gy)
                && _slotClaims.Add(Map.Index(gx, gy)))
                return true;

            int bestX = -1, bestY = -1;
            float bestD = float.MaxValue;
            for (int r = 1; r <= 8; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        int x = gx + dx, y = gy + dy;
                        if (!Map.InBounds(x, y) || !Map.IsPassable(x, y)) continue;
                        if (_slotClaims.Contains(Map.Index(x, y))) continue;
                        float wx, wz;
                        Map.CellToWorld(x, y, out wx, out wz);
                        float ddx = wx - wantX, ddz = wz - wantZ;
                        float d = ddx * ddx + ddz * ddz;
                        if (d < bestD) { bestD = d; bestX = x; bestY = y; }
                    }
                }
                if (bestX >= 0) break;
            }
            if (bestX >= 0)
            {
                _slotClaims.Add(Map.Index(bestX, bestY));
                ox = bestX;
                oy = bestY;
                return true;
            }

            // 周围 8 格都没有空位（超大地图极端拥挤）：退回最近的可通行格
            if (Map.NearestPassable(wantX, wantZ, out ox, out oy)) return true;
            return false;
        }

        private static void InsertionSort(int[] order, float[] key, int n)
        {
            // 2026-12-12 万兵：原来是插入排序，n=10000 时是 1 亿次比较 ——
            // 一次"全军移动"光排队就要几百毫秒。改成 Array.Sort（n log n），
            // 并且用"键相同按下标"比较，保持原来的**稳定**顺序（确定性不受影响）。
            Array.Sort(order, 0, n, Comparer<int>.Create((a, b) =>
            {
                int c = key[a].CompareTo(key[b]);
                return c != 0 ? c : a.CompareTo(b);
            }));
        }

        /// <summary>
        /// 把共享走廊烘成这个单位自己的航点：整条走廊横向平移，人人一条车道。
        /// 平移后撞墙就减半、再不行就贴回中心线 —— 宁可变道也不穿墙。
        /// 如果连走廊起点都直线走不过去（人散得太开），就放弃烘培，
        /// 交给每 tick 的单点 A* 兜底。
        /// </summary>
        private void BakeCorridor(Unit u, int len, float lateral, float px, float pz, float goalX, float goalZ)
        {
            float firstX, firstZ;
            OffsetPoint(_groupCorridorX[0], _groupCorridorZ[0], px, pz, lateral, u.X, u.Z, out firstX, out firstZ);
            if (!Map.LineClear(u.X, u.Z, firstX, firstZ)) return;

            int n = 0;
            float lastX = u.X;
            float lastZ = u.Z;
            int max = PathService.MaxWaypoints - 1;

            for (int k = 0; k < len && n < max; k++)
            {
                float ox, oz;
                OffsetPoint(_groupCorridorX[k], _groupCorridorZ[k], px, pz, lateral, lastX, lastZ, out ox, out oz);
                u.PathX[n] = ox;
                u.PathZ[n] = oz;
                n++;
                lastX = ox;
                lastZ = oz;
            }

            u.PathX[n] = goalX;
            u.PathZ[n] = goalZ;
            n++;

            u.PathLen = n;
            u.PathIdx = 0;
            u.PathVersion = Map.Version;
            u.PathBlockVersion = Map.PathBlockVersion;
            u.PathBuiltVersion = Map.Version;
        }

        /// <summary>取走廊点 + 横向偏移；完整偏移撞墙就减半，还不行就贴中心线。</summary>
        private void OffsetPoint(float bx, float bz, float px, float pz, float lateral,
                                 float fromX, float fromZ, out float ox, out float oz)
        {
            for (int t = 0; t < 3; t++)
            {
                float l = t == 0 ? lateral : (t == 1 ? lateral * 0.5f : 0f);
                ox = bx + px * l;
                oz = bz + pz * l;
                int cx, cy;
                Map.WorldToCell(ox, oz, out cx, out cy);
                if (!Map.IsPassable(cx, cy)) continue;
                if (!Map.LineClear(fromX, fromZ, ox, oz)) continue;
                return;
            }
            ox = bx;
            oz = bz;
        }

        /// <summary>
        /// 继续建造一栋没盖完的建筑。
        ///
        /// 以前只能"放下去时顺带派一个农民"，农民一旦被调走，这栋楼就永远停在原地 ——
        /// 因为右键点它只会得到一条移动指令。这个入口就是补上"重新派工"。
        /// </summary>
        public bool CommandResumeBuild(IList<int> ids, int buildingId)
        {
            Record(CommandType.ResumeBuild, ids, a: buildingId);
            CancelAttackSustainedForPlayerOrder(ids);

            var b = GetEntity(buildingId) as Building;
            if (b == null || !b.Alive || b.Complete) return false;

            bool any = false;
            for (int i = 0; i < ids.Count; i++)
            {
                var u = GetEntity(ids[i]) as Unit;
                if (u == null || !u.Alive) continue;
                if (u.Type != UnitType.Peasant || u.Team != b.Team) continue;

                u.State = UnitState.Building;
                u.TargetId = b.Id;
                u.PathLen = 0;
                u.PathIdx = 0;
                u.AssaultTargetId = -1;
                u.HasGroupOrder = false;
                u.PathFailed = false;
                u.ReturnDropoffId = -1;
                any = true;
            }
            return any;
        }

        public void CommandAttack(IList<int> ids, int targetId)
        {
            Record(CommandType.Attack, ids, a: targetId);
            CancelAttackSustainedForPlayerOrder(ids);
            ClearPlayerKiting(ids);

            for (int i = 0; i < ids.Count; i++)
            {
                var u = GetEntity(ids[i]) as Unit;
                if (u == null || !u.Alive) continue;
                // 2026-12-22：同一个目标已经被点名的攻击命令不要重置状态/路径。
                // 大量军队交战或反复点"全军进攻"时，重复命令会让朝向和寻路每拍重置。
                if (u.State == UnitState.Attacking && u.TargetId == targetId
                    && u.PathLen >= 0)
                    continue;
                u.State = UnitState.Attacking;
                u.TargetId = targetId;
                u.ResumeX = u.GoalX;
                u.ResumeZ = u.GoalZ;
                u.Leashed = false;   // 玩家点名的目标：不管追多远都要打
                u.PathLen = 0;
                u.PathIdx = 0;
            }
        }

        /// <summary>
        /// 派农民去采集。目标既可以是资源点，也可以是**自己的农场**（去打工产粮）。
        /// 两种目标的 id 空间是同一套，所以这里只按实体类型分派。
        /// </summary>
        public void CommandGather(IList<int> ids, int nodeId)
        {
            Record(CommandType.Gather, ids, a: nodeId);
            CancelAttackSustainedForPlayerOrder(ids);

            var node = GetEntity(nodeId) as ResNode;
            var farm = node == null ? GetEntity(nodeId) as Building : null;
            if (farm != null && farm.Type != BuildingType.Farm) farm = null;

            for (int i = 0; i < ids.Count; i++)
            {
                var u = GetEntity(ids[i]) as Unit;
                if (u == null || !u.Alive || u.Type != UnitType.Peasant) continue;
                // 改去采集后旧集团命令作废，避免以后同目标移动时被当成“还在执行原命令”。
                u.AssaultTargetId = -1;
                u.HasGroupOrder = false;
                u.PathFailed = false;
                u.ReturnDropoffId = -1;

                if (node != null)
                {
                    if (!node.Alive) continue;
                    u.State = UnitState.Gathering;
                    u.TargetId = node.Id;
                    u.CarryKind = node.Kind;
                    u.Carry = 0f;
                    u.PathLen = 0;
                    u.PathIdx = 0;
                    continue;
                }

                if (farm != null && farm.Alive && farm.Team == u.Team)
                {
                    u.State = UnitState.Gathering;
                    u.TargetId = farm.Id;
                    u.CarryKind = ResType.Gold;   // 农场不产生携带物，这里只是为了不留脏值
                    u.Carry = 0f;
                    u.PathLen = 0;
                    u.PathIdx = 0;
                }
            }
        }

        public bool CommandBuild(int peasantId, BuildingType type, int gx, int gy)
        {
            Record(CommandType.Build, null, a: peasantId, b: (int)type, c: gx, d: gy);
            CancelAttackSustainedForPlayerOrder(peasantId);

            var u = GetEntity(peasantId) as Unit;
            if (u == null || !u.Alive || u.Type != UnitType.Peasant) return false;
            var b = PlaceBuilding(u.Team, type, gx, gy, false);
            if (b == null) return false;
            u.State = UnitState.Building;
            u.TargetId = b.Id;
            u.PathLen = 0;
            u.PathIdx = 0;
            u.PathFailed = false;
            u.ReturnDropoffId = -1;
            u.AssaultTargetId = -1;
            u.HasGroupOrder = false;

            // 闲着没事干的农民自己过来帮忙：玩家不用一个个点名，
            // 但只找"真正空闲"的（正在采集/打仗的不动），最多再叫 2 个。
            AssignIdleHelpers(u.Team, b, u.Id, 2);
            return true;
        }

        /// <summary>把附近空闲的农民派去修同一座建筑（最多 maxCount 个）。</summary>
        private void AssignIdleHelpers(Team team, Building site, int excludeId, int maxCount)
        {
            for (int n = 0; n < maxCount; n++)
            {
                Unit best = null;
                float bestDist = float.MaxValue;

                for (int i = 0; i < Units.Count; i++)
                {
                    var u = Units[i];
                    if (!u.Alive || u.Team != team || u.Type != UnitType.Peasant) continue;
                    if (u.Id == excludeId) continue;
                    if (u.State != UnitState.Idle) continue;

                    float d = u.DistTo(site);
                    if (d >= bestDist) continue;
                    bestDist = d;
                    best = u;
                }

                if (best == null) return;

                best.State = UnitState.Building;
                best.TargetId = site.Id;
                best.PathLen = 0;
                best.PathIdx = 0;
            }
        }

        public bool CommandTrain(int buildingId, UnitType type)
        {
            Record(CommandType.Train, null, a: buildingId, b: (int)type);

            var b = GetEntity(buildingId) as Building;
            if (b == null || !b.Alive || !b.Complete) return false;
            if (!Defs.CanTrain(b.Type, type)) return false;
            if (b.Queue.Count >= Defs.QueueCapacity) return false;
            if (!CanAfford(b.Team, type)) return false;
            if (!HasPopRoom(b.Team, type)) return false;

            var d = Defs.Unit(type);
            var p = Players[(int)b.Team];
            p.Gold -= d.CostGold;
            p.Wood -= d.CostWood;
            p.Food -= d.CostFood;
            if (b.Queue.Count == 0) b.QueueTimer = 0f;
            b.Queue.Add(type);
            return true;
        }

        // ---------------- 市场（泄压阀） ----------------

        /// <summary>
        /// 把富余的食物按 40% 折成金子。对应 AoE 的市场：某种资源堆着没用时
        /// 可以换成卡住的那种，避免"没金出兵、食物堆成山"的死锁。
        /// </summary>
        public bool SellFood(Team team, int amount)
        {
            RecordTeam(CommandType.SellFood, team, a: amount);

            var p = Players[(int)team];
            if (amount <= 0 || p.Food < amount) return false;
            p.Food -= amount;
            p.Gold += (int)(amount * 0.4f);
            return true;
        }

        public bool SellWood(Team team, int amount)
        {
            RecordTeam(CommandType.SellWood, team, a: amount);

            var p = Players[(int)team];
            if (amount <= 0 || p.Wood < amount) return false;
            p.Wood -= amount;
            p.Gold += (int)(amount * 0.4f);
            return true;
        }

        // ---------------- 升级（无科技树，纯花资源） ----------------

        /// <summary>升级一种兵：立即对全体同类型单位生效（攻击 +20%/级、护甲 +1/级）。</summary>
        public bool CommandUpgradeUnit(Team team, UnitType type)
        {
            RecordTeam(CommandType.UpgradeUnit, team, a: (int)type);

            var p = Players[(int)team];
            int lvl = p.UnitLevel[(int)type];
            if (lvl >= Defs.MaxUnitLevel) return false;

            int gold = Defs.UnitUpgradeGold(lvl);
            int food = Defs.UnitUpgradeFood(lvl);
            if (p.Gold < gold || p.Food < food) return false;

            p.Gold -= gold;
            p.Food -= food;
            p.UnitLevel[(int)type] = lvl + 1;

            // 生命加成要**立即作用到已经在场的同类型单位**（不只是以后造的新兵），
            // 否则"升级"对现有部队毫无感觉 —— 玩家升完看血条不变会以为没生效。
            // 补的是"新增的那部分上限"，已损失的血量保持不补（不白送治疗）。
            float k = 1f + SimTuning.UnitHpPerLevel * (lvl + 1);
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive || u.Team != team || u.Type != type) continue;
                float newMax = u.Def.Hp * k;
                if (newMax <= u.MaxHp + 0.001f) continue;
                u.Hp += newMax - u.MaxHp;
                u.MaxHp = newMax;
            }

            Emit(GameEventType.Upgrade, 0f, 0f, team);
            return true;
        }

        /// <summary>升级一栋建筑（1~3 级）：加血、加功能，不加时代。</summary>
        public bool CommandUpgradeBuilding(Team team, int buildingId)
        {
            RecordTeam(CommandType.UpgradeBuilding, team, a: buildingId);

            var b = GetEntity(buildingId) as Building;
            if (b == null || !b.Alive || b.Team != team || !b.Complete) return false;
            if (b.Level >= Defs.MaxBuildingLevel) return false;

            var p = Players[(int)team];
            int wood = Defs.BuildingUpgradeWood(b.Level);
            int stone = Defs.BuildingUpgradeStone(b.Level);
            if (p.Wood < wood || p.Stone < stone) return false;

            p.Wood -= wood;
            p.Stone -= stone;

            ApplyBuildingUpgrade(b, team);
            return true;
        }

        /// <summary>
        /// 同类建筑升级按“文明科技”处理：研究一次，所有现有同类（含施工中）和以后新建的同类
        /// 都直接到下一级。费用只付一次科技价，不乘建筑数量 —— 否则“给现有建筑付费、
        /// 却让以后建筑免费继承”会自相矛盾。
        /// </summary>
        public bool CommandUpgradeBuildingAll(Team team, int buildingId)
        {
            RecordTeam(CommandType.UpgradeBuildingAll, team, a: buildingId);

            var seed = GetEntity(buildingId) as Building;
            if (seed == null || !seed.Alive || seed.Team != team || !seed.Complete) return false;
            var p = Players[(int)team];
            int current = Math.Max(seed.Level, p.BuildingLevel[(int)seed.Type]);
            int target = current + 1;
            if (target > Defs.MaxBuildingLevel) return false;

            int wood = Defs.BuildingUpgradeWood(current);
            int stone = Defs.BuildingUpgradeStone(current);
            if (p.Wood < wood || p.Stone < stone) return false;
            p.Wood -= wood;
            p.Stone -= stone;

            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (!b.Alive || b.Team != team || b.Type != seed.Type) continue;
                while (b.Level < target) ApplyBuildingUpgrade(b, team);
            }
            return true;
        }

        /// <summary>
        /// 同类科技升到 targetLevel 的“单次科技价”与受影响座数。
        /// 注意 wood/stone 不是按座数相乘的总价。
        /// </summary>
        public void UpgradeAllCost(Team team, BuildingType type, int targetLevel,
                                   out int wood, out int stone, out int count)
        {
            count = 0;
            if (targetLevel <= 1)
            {
                wood = 0;
                stone = 0;
                return;
            }
            if (targetLevel > Defs.MaxBuildingLevel) targetLevel = Defs.MaxBuildingLevel;
            wood = Defs.BuildingUpgradeWood(targetLevel - 1);
            stone = Defs.BuildingUpgradeStone(targetLevel - 1);

            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (!b.Alive || b.Team != team || b.Type != type) continue;
                if (b.Level >= targetLevel) continue;
                count++;
            }
        }

        /// <summary>旧名兼容；sum 已经不再按座数累加，统一走单次科技价。</summary>
        public void SumUpgradeAllCost(Team team, BuildingType type, int targetLevel,
                                      out int wood, out int stone, out int count)
        {
            UpgradeAllCost(team, type, targetLevel, out wood, out stone, out count);
        }

        private void ApplyBuildingUpgrade(Building b, Team team)
        {
            var p = Players[(int)team];
            b.Level++;
            if (p.BuildingLevel[(int)b.Type] < b.Level)
                p.BuildingLevel[(int)b.Type] = b.Level;
            float oldMax = b.MaxHp;
            b.MaxHp = b.Def.Hp * (1f + SimTuning.BuildingHpPerLevel * (b.Level - 1));
            // 升级只补"新增的上限"，不白送一次满血（围城时点升级不能当治疗用）
            b.Hp = Math.Min(b.MaxHp, b.Hp + (b.MaxHp - oldMax));
            if (b.Def.PopCap > 0)
                p.PopCap += b.Type == BuildingType.Castle ? SimTuning.CastlePopPerLevel : SimTuning.OtherPopPerLevel;
            Emit(GameEventType.Upgrade, b.X, b.Z, team);
        }

        /// <summary>
        /// 玩家主动拆除自己的建筑：退一半已投入的木材/石头（含升级费），队列里没出完的兵全额退。
        /// 不做确认弹窗（RTS 节奏），界面按钮做成"再点一次确认"的二次确认。
        /// </summary>
        public bool CommandDemolishBuilding(Team team, int buildingId)
        {
            RecordTeam(CommandType.DemolishBuilding, team, a: buildingId);

            var b = GetEntity(buildingId) as Building;
            if (b == null || !b.Alive || b.Team != team) return false;

            var p = Players[(int)team];
            int wood = b.Def.CostWood, stone = b.Def.CostStone;
            for (int l = 1; l < b.Level; l++)
            {
                wood += Defs.BuildingUpgradeWood(l);
                stone += Defs.BuildingUpgradeStone(l);
            }
            p.Wood += wood / 2;
            p.Stone += stone / 2;
            for (int i = 0; i < b.Queue.Count; i++)
            {
                var d = Defs.Unit(b.Queue[i]);
                p.Gold += d.CostGold;
                p.Wood += d.CostWood;
                p.Food += d.CostFood;
            }
            b.Queue.Clear();
            b.QueueTimer = 0f;

            if (b.Complete && b.Def.PopCap > 0)
            {
                int perLevel = b.Type == BuildingType.Castle ? SimTuning.CastlePopPerLevel : SimTuning.OtherPopPerLevel;
                int gain = b.Def.PopCap + perLevel * (b.Level - 1);
                p.PopCap = Math.Max(0, p.PopCap - gain);
            }

            // 腾出占地格；Map.Version 会自动让寻路缓存/单位航点失效
            BuildingFootprint.Bounds(b.Type, b.CellX, b.CellZ, out int dx0, out int dy0, out int dx1, out int dy1);
            for (int y = dy0; y <= dy1; y++)
                for (int x = dx0; x <= dx1; x++)
                    if (Map.InBounds(x, y)) Map.SetBlocked(x, y, false);

            b.Alive = false;
            b.Hp = 0f;
            b.DiedAt = Time;
            Remains.Add(b);
            Emit(GameEventType.BuildingDestroyed, b.X, b.Z, team, (int)b.Type, b.Level);
            return true;
        }

        public void CommandStop(IList<int> ids)
        {
            Record(CommandType.Stop, ids);
            CancelAttackSustainedForPlayerOrder(ids);
            ClearPlayerKiting(ids);

            for (int i = 0; i < ids.Count; i++)
            {
                var u = GetEntity(ids[i]) as Unit;
                if (u == null || !u.Alive) continue;
                u.State = UnitState.Idle;
                u.TargetId = -1;
                u.AttackMove = false;
                u.AssaultTargetId = -1;
                u.HasGroupOrder = false;
            }
        }

        // ---------------- 主循环 ----------------

        /// <summary>万兵优化用的单位空间网格（惰性创建，跟着地图尺寸走）。</summary>
        private UnitGrid _grid;

        /// <summary>本 tick 哪些槽位挂着 AI（KiteMode=1 时用来判断"仅 AI"）。</summary>
        private readonly bool[] _aiControlled = new bool[Teams.MaxSlots];
        /// <summary>上一 tick 生效的风筝模式；-1 表示还没同步过。</summary>
        private int _kiteModeApplied = -1;
        /// <summary>
        /// 风筝结束后的保持/再进入迟滞：刚退完先站住，不立刻掉回 AttackMove 前压；
        /// 同时给近战威胁一个短暂清除窗口，避免 0.6 秒周期的反复进入/退出。
        /// </summary>
        private const float KiteHoldSeconds = 1.2f;
        private const float KiteReenterSeconds = 0.5f;
        private const float KiteNoThreatExitSeconds = 0.4f;
        /// <summary>
        /// 群体槽位集中 pass：每 0.6s 一次，同队+同 OrderId+18m 内连通的远程兵算一簇。
        /// 方向带 40° 迟滞，槽位编号按单位保留。
        /// </summary>
        private const float KiteGroupInterval = 0.6f;
        private const float KiteGroupClusterRadius = 18f;
        private const float KiteGroupClusterRadiusSq = KiteGroupClusterRadius * KiteGroupClusterRadius;
        private const float KiteGroupDirCos = 0.76604444f; // cos(40°)
        private const float KiteGroupSpacing = 1.3f;
        private const float KiteGroupBack = 4f;
        private const int KiteGroupDirKeepTicks = 300;
        private const float KiteGroupMinDistSq = 0.25f;
        private float _kiteGroupAcc;
        private int _nextOrderId;
        private readonly Dictionary<long, KiteGroupDir> _kiteGroupDirs = new Dictionary<long, KiteGroupDir>();
        private readonly List<long> _kiteGroupDirPrune = new List<long>();
        public int KiteGroupPasses, KiteGroupClusters, KiteGroupTriggered, KiteGroupMembers, KiteGroupFallbacks;
        public int KiteNoThreatExits;

        private sealed class KiteGroupDir
        {
            public float X, Z;
            public bool Has;
            public int LastSeenTick;
        }

        /// <summary>
        /// 流场缓存：同一目的地 + 同一地图版本才直接复用（放建筑/拆墙会 Version+1）。
        /// 换目标/版本时复用同一个 FlowField 的数组重建，避免每次构建都分配一套大数组触发 GC。
        /// </summary>
        private FlowField _flow;
        private int _flowGx = -1, _flowGy = -1, _flowVersion = -1;

        private FlowField GetFlow(int gx, int gy)
        {
            if (_flow != null && _flowVersion == Map.Version && _flowGx == gx && _flowGy == gy)
            {
                FlowCacheHits++;
                return _flow;
            }

            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_flow == null || _flow.Size != Map.Size)
                _flow = new FlowField(Map, gx, gy, Map.Version);
            else
                _flow.Rebuild(gx, gy, Map.Version);
            FlowBuilds++;
            _flowFieldMsTotal += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0
                                 / System.Diagnostics.Stopwatch.Frequency;
            _flowGx = gx;
            _flowGy = gy;
            _flowVersion = Map.Version;
            return _flow;
        }

        /// <summary>上一 tick 的分段耗时（毫秒），只给探针/日志看，不参与模拟。</summary>
        public double MsUnits, MsSeparate, MsOther;
        /// <summary>上一 tick 的 AI 阶段耗时（毫秒，含各 SimpleAi.Tick）；只给探针/日志看。</summary>
        public double MsAi;
        /// <summary>tick 里"单位更新之前"（建筑/采集统计/再生/收入）和"之后"（AI/清理/胜负）的耗时。</summary>
        public double MsPreMs, MsPostMs;

        /// <summary>
        /// 上一 tick 内发生的寻路耗时（PathService 搜索 + 流场构建）；它是 MsUnits/MsAi 的一部分，
        /// 不是另一个互斥分段。玩家在 tick 之外下单产生的寻路不计入这里，但计入 PathMsTotal。
        /// </summary>
        public double MsPath;

        /// <summary>上一 tick 的寻路计数（和上面的累计计数分开，HUD 只看这一拍）。</summary>
        public int PathBuildsTick, PathBudgetBlockedTick, PathNodeBlockedTick, PathSearchesTick, PathExpandedTick;
        private int _pathSearchesAtTickStart;
        private long _pathExpandedAtTickStart;

        /// <summary>上一 tick 的 UpdateFog 耗时（MsOther 的子项）；给探针/日志看。</summary>
        public double MsFog;

        /// <summary>整个世界生命周期内的寻路总耗时（含 tick 外指令里的寻路）。只给探针/日志看。</summary>
        public double PathMsTotal { get { return Paths.TotalMs + _flowFieldMsTotal; } }

        public double PathFlowMsTotal { get { return _flowFieldMsTotal; } }

        private double _flowFieldMsTotal;
        private double _pathMsAtTickStart;

        // P0 调用计数（累计，只给探针看；名字明确的普通字段，避免反射/字符串分配）。
        public long CallsGatherBonus, CallsNearestDropoff, CallsNearestCastle, CallsNearestAlliedCastle;
        public long CallsNearestBuilding, CallsCountUnits, CallsCountBuildings, CallsHealNearCastles;

        private void EnsureGrid()
        {
            if (_grid != null) return;
            float half = Map.Size * 0.5f;
            int cols = (int)Math.Ceiling(Map.Size / 2f) + 2;   // 2 米一格 + 出界余量
            _grid = new UnitGrid(2f, -half, -half, cols, cols);
        }

        public void Tick(float dt)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Time += dt;
            NowTick++;
            _pathBudget = PathBudgetLimit;
            _pathNodes = PathNodesPerTick;
            _pathMsAtTickStart = PathMsTotal;
            _pathSearchesAtTickStart = Paths.Searches;
            _pathExpandedAtTickStart = Paths.ExpandedTotal;
            PathBuildsTick = 0;
            PathBudgetBlockedTick = 0;
            PathNodeBlockedTick = 0;
            PathSearchesTick = 0;
            PathExpandedTick = 0;
            MsPath = 0.0;
            MsFog = 0.0;
            if (GameOver) { _tickMs(t0); return; }

            RefreshAiTeams();
            ApplyKiteModeChange();

            // 记录上一帧位置，渲染层用它插值（20 Hz 逻辑 → 60+ Hz 画面）
            for (int i = 0; i < Units.Count; i++)
            {
                var pu = Units[i];
                pu.PrevX = pu.X;
                pu.PrevZ = pu.Z;
            }

            UpdateBuildings(dt);
            RefreshGathererCounts(dt);
            RegenNodes(dt);
            UpdateIncome(dt);
            long tPre = System.Diagnostics.Stopwatch.GetTimestamp();
            MsPreMs = (tPre - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

            long tUnits = System.Diagnostics.Stopwatch.GetTimestamp();
            UpdateUnits(dt);
            long tAfterUnits = System.Diagnostics.Stopwatch.GetTimestamp();
            MsUnits = (tAfterUnits - tUnits) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

            HealNearCastles(dt);
            RepairBuildings(dt);
            long tFog = System.Diagnostics.Stopwatch.GetTimestamp();
            UpdateFog(dt);
            MsFog = (System.Diagnostics.Stopwatch.GetTimestamp() - tFog) * 1000.0
                    / System.Diagnostics.Stopwatch.Frequency;
            long tOther = System.Diagnostics.Stopwatch.GetTimestamp();
            MsOther = (tOther - tAfterUnits) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            long tAi = System.Diagnostics.Stopwatch.GetTimestamp();
            _aiPhase = true;
            try
            {
                for (int i = 0; i < Ais.Count; i++) Ais[i].Tick(this, dt);
            }
            finally
            {
                _aiPhase = false;   // AI 的指令不录；异常也别把标志留在 true 上
            }
            MsAi = (System.Diagnostics.Stopwatch.GetTimestamp() - tAi) * 1000.0
                   / System.Diagnostics.Stopwatch.Frequency;
            Cleanup();
            _matchHistoryTimer += dt;
            if (_matchHistoryTimer >= 2f)
            {
                _matchHistoryTimer = 0f;
                SampleMatchHistory();
            }
            UpdateAllAttackSustained();
            CheckVictory();
            MsPath = PathMsTotal - _pathMsAtTickStart;
            PathSearchesTick = Paths.Searches - _pathSearchesAtTickStart;
            long expanded = Paths.ExpandedTotal - _pathExpandedAtTickStart;
            PathExpandedTick = expanded > int.MaxValue ? int.MaxValue : (int)expanded;
            MsPostMs = (System.Diagnostics.Stopwatch.GetTimestamp() - tOther) * 1000.0
                       / System.Diagnostics.Stopwatch.Frequency;
            _tickMs(t0);
        }

        private void SampleMatchHistory()
        {
            int[] k = new int[3];
            for (int i = 0; i < Teams.MaxSlots; i++)
            {
                if (!IsActive((Team)i)) continue;
                int s = Alliance[i];
                if (s < 0 || s > 2) continue;
                k[s] += UnitsKilled[i];
            }
            MatchHistory.Add(new MatchHistoryPoint { Time = Time, Kills0 = k[0], Kills1 = k[1], Kills2 = k[2] });
        }

        private float _gathererTimer;

        /// <summary>
        /// 治疗：自己的单位待在主城附近，按 <see cref="SimTuning.HealMode"/> 决定怎么回血。
        ///
        ///   1 主城光环：免费的，每秒回 <c>CastleHealRate</c>，慢慢回；
        ///   2 花资源换血：一次付清，**花费 = 失去血量比例 × 该兵种生产成本**（金/木/食分别四舍五入）；
        ///     付不起就一点不回（不是"付一半回一半"，那样玩家算不清账）；
        ///   0 关闭：什么都不发生。
        ///
        /// 没有治疗的时候，"残血撤退"是伪命题 —— 兵退回家也永远不会好。
        /// </summary>
        /// <summary>模式 2 花掉的钱（探针和界面都用得上：AI 到底在治疗上花了多少）。</summary>
        public int HealCount, HealGold, HealFood;

        private void HealNearCastles(float dt)
        {
            CallsHealNearCastles++;
            int mode = SimTuning.HealMode;
            if (mode <= 0 || dt <= 0f) return;

            float r2 = SimTuning.CastleHealRadius * SimTuning.CastleHealRadius;
            float add = SimTuning.CastleHealRate * dt;

            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive || u.Hp >= u.MaxHp) continue;

                for (int b = 0; b < _castles.Count; b++)
                {
                    var bd = _castles[b];
                    if (!bd.Alive || !bd.Complete || bd.Type != BuildingType.Castle) continue;
                    if (!IsAlly(u.Team, bd.Team)) continue;

                    float dx = u.X - bd.X;
                    float dz = u.Z - bd.Z;
                    if (dx * dx + dz * dz > r2) continue;

                    if (mode == 1)
                    {
                        u.Hp = Math.Min(u.MaxHp, u.Hp + add);
                        break;
                    }

                    // 模式 2：按"失去的血量比例"付钱，付得起就一次回满
                    float missing = 1f - u.Hp / Math.Max(1f, u.MaxHp);
                    var d = u.Def;
                    float k = missing * SimTuning.HealCostScale;
                    int gold = (int)Math.Round(d.CostGold * k, MidpointRounding.AwayFromZero);
                    int wood = (int)Math.Round(d.CostWood * k, MidpointRounding.AwayFromZero);
                    int food = (int)Math.Round(d.CostFood * k, MidpointRounding.AwayFromZero);

                    // 全舍成 0 也要收一点：不然"残 1 点血"会永远免费回满
                    if (gold + wood + food <= 0) gold = 1;

                    var p = Players[(int)u.Team];
                    if (p.Gold < gold || p.Wood < wood || p.Food < food) break;   // 付不起，先不回

                    p.Gold -= gold;
                    p.Wood -= wood;
                    p.Food -= food;
                    u.Hp = u.MaxHp;
                    HealCount++;
                    HealGold += gold;
                    HealFood += food;
                    break;
                }
            }
        }

        /// <summary>
        /// 建筑自修（2026-12-11 玩家要求"建筑被打残之后就永远残着，能不能修"）。
        ///
        /// 规则刻意保守，免得变成"推不掉":
        ///   * 只修**已完工**的建筑 —— 在建的是进度，不是损伤；
        ///   * 只回血、不复活：塌掉的建筑不会自己站起来（那要靠重建）；
        ///   * 按 <see cref="SimTuning.RepairScale"/> 决定快慢，关掉就是 0（默认档位标准 = 1.5 HP/秒，
        ///     一座 600 血的箭塔从半血修回来要三分多钟，打下来的伤害仍然"留得住"）。
        /// </summary>
        private void RepairBuildings(float dt)
        {
            float rate = SimTuning.BuildingRepairRate * SimTuning.RepairScale;
            if (rate <= 0f || dt <= 0f) return;

            float add = rate * dt;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (!b.Alive || !b.Complete || b.Hp >= b.MaxHp) continue;
                b.Hp = Math.Min(b.MaxHp, b.Hp + add);
            }
        }

        /// <summary>
        /// 资源再生：只让**还没采空**的点缓慢回补；采空后节点永久消失，不再复活。
        /// 2026-12-22 玩家反馈：采空后突然重新出现很出戏；同时保留部分回补，
        /// 避免一个点被采到 1 点后永远只有 1 点。
        /// </summary>
        private void RegenNodes(float dt)
        {
            for (int i = 0; i < Nodes.Count; i++)
            {
                var n = Nodes[i];
                if (!n.Alive) continue;          // 采空 = 永久消失
                if (n.Amount >= n.MaxAmount) continue;

                n.Amount = Math.Min(n.MaxAmount, n.Amount + Defs.NodeRegenPerSecond * dt);
            }
        }

        /// <summary>每 0.2 秒统计一次"每格矿有几个农民 / 每座农场有几个打工的"，用于边际递减。</summary>
        private void RefreshGathererCounts(float dt)
        {
            _gathererTimer -= dt;
            if (_gathererTimer > 0f) return;
            _gathererTimer = 0.2f;

            for (int i = 0; i < Nodes.Count; i++) Nodes[i].Gatherers = 0;
            for (int t = 0; t < Teams.MaxSlots; t++)
            {
                var farms = _buildingsByTypeTeam[(int)BuildingType.Farm, t];
                for (int i = 0; i < farms.Count; i++) farms[i].FarmWorkers = 0;
            }

            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive || u.State != UnitState.Gathering) continue;

                var n = GetEntity(u.TargetId) as ResNode;
                if (n != null) { n.Gatherers++; continue; }

                var farm = GetEntity(u.TargetId) as Building;
                if (farm != null && farm.Type == BuildingType.Farm && farm.Complete) farm.FarmWorkers++;
            }
        }

        private void _tickMs(long t0)
        {
            float ms = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            LastTickMs = ms;
            if (ms > MaxTickMs) MaxTickMs = ms;
        }

        // ---------------- 战争迷雾 ----------------

        private void UpdateFog(float dt)
        {
            _fogTimer -= dt;
            if (_fogTimer > 0f) return;
            _fogTimer = 0.2f;

            // 0 号联盟永远要算（渲染/小地图/玩家指令）；有 AI 的联盟，以及任何
            // 还有单位/建筑的联盟也要算——否则那些兵自动索敌时会看不到任何敌人。
            for (int s = 0; s < Teams.MaxSides; s++) _sideVisibilityNeeded[s] = s == 0;
            for (int i = 0; i < Ais.Count; i++)
            {
                var ai = Ais[i];
                if (ai == null || !IsActive(ai.Team)) continue;
                int side = Alliance[(int)ai.Team];
                if (side >= 0 && side < Teams.MaxSides) _sideVisibilityNeeded[side] = true;
            }
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (u.Alive && IsActive(u.Team))
                {
                    int side = Alliance[(int)u.Team];
                    if (side >= 0 && side < Teams.MaxSides) _sideVisibilityNeeded[side] = true;
                }
            }
            ulong buildingFogSig = 1469598103934665603UL;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (b.Alive && IsActive(b.Team))
                {
                    int side = Alliance[(int)b.Team];
                    if (side >= 0 && side < Teams.MaxSides) _sideVisibilityNeeded[side] = true;
                    // 变更签名只覆盖会影响可见格的东西：谁/哪方/是否完工/等级/位置。
                    buildingFogSig = (buildingFogSig ^ (ulong)(uint)b.Id) * 1099511628211UL;
                    buildingFogSig = (buildingFogSig ^ (ulong)(uint)((int)b.Team + 1)) * 1099511628211UL;
                    buildingFogSig = (buildingFogSig ^ (b.Complete ? 1UL : 0UL)) * 1099511628211UL;
                    buildingFogSig = (buildingFogSig ^ (ulong)(uint)b.Level) * 1099511628211UL;
                    buildingFogSig = (buildingFogSig ^ (ulong)(uint)b.CellX) * 1099511628211UL;
                    buildingFogSig = (buildingFogSig ^ (ulong)(uint)b.CellZ) * 1099511628211UL;
                    buildingFogSig = (buildingFogSig
                        ^ (ulong)BitConverter.DoubleToInt64Bits(Defs.VisionOf(b))) * 1099511628211UL;
                }
            }
            for (int s = 0; s < Teams.MaxSides; s++)
            {
                if (!_sideVisibilityNeeded[s]) continue;
                var vis = _sideVisible[s];
                for (int i = 0; i < vis.Length; i++) vis[i] = false;
            }

            if (!_buildingFogBuilt || _buildingFogSignature != buildingFogSig)
            {
                for (int s = 0; s < Teams.MaxSides; s++)
                {
                    var bv = _sideBuildingVisible[s];
                    for (int i = 0; i < bv.Length; i++) bv[i] = false;
                }
                for (int i = 0; i < Buildings.Count; i++)
                {
                    var b = Buildings[i];
                    if (!b.Alive || !b.Complete || !IsActive(b.Team)) continue;
                    int side = Alliance[(int)b.Team];
                    if (side < 0 || side >= Teams.MaxSides) continue;
                    RevealInto(_sideBuildingVisible[side], _sideExplored[side],
                               b.X, b.Z, Defs.VisionOf(b));
                }
                _buildingFogSignature = buildingFogSig;
                _buildingFogBuilt = true;
            }

            for (int s = 0; s < Teams.MaxSides; s++)
            {
                if (!_sideVisibilityNeeded[s]) continue;
                Array.Copy(_sideBuildingVisible[s], _sideVisible[s], _sideVisible[s].Length);
            }

            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive || !IsActive(u.Team)) continue;
                int side = Alliance[(int)u.Team];
                if (side < 0 || side >= Teams.MaxSides || !_sideVisibilityNeeded[side]) continue;
                RevealInto(_sideVisible[side], _sideExplored[side], u.X, u.Z, u.Def.Vision);
            }
        }

        private void RevealInto(bool[] visible, bool[] explored, float wx, float wz, float radius)
        {
            int size = Map.Size;
            Map.WorldToCell(wx, wz, out int cx, out int cy);
            int r = (int)Math.Ceiling(radius);
            int rr = r * r;
            for (int dy = -r; dy <= r; dy++)
            {
                int y = cy + dy;
                if (y < 0 || y >= size) continue;
                int rowBase = y * size;
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dy * dy > rr) continue;
                    int x = cx + dx;
                    if (x < 0 || x >= size) continue;
                    visible[rowBase + x] = true;
                    explored[rowBase + x] = true;
                }
            }
        }

        public bool IsVisible(float wx, float wz)
        {
            int x, y;
            Map.WorldToCell(wx, wz, out x, out y);
            if (!Map.InBounds(x, y)) return false;
            return VisibleCells[y * Map.Size + x];
        }

        public bool IsExplored(float wx, float wz)
        {
            int x, y;
            Map.WorldToCell(wx, wz, out x, out y);
            if (!Map.InBounds(x, y)) return false;
            return ExploredCells[y * Map.Size + x];
        }

        /// <summary>某个玩家槽位的联盟此刻能不能看见该点（AI 决策用，按联盟共享视野）。</summary>
        public bool IsVisibleTo(Team viewer, float wx, float wz)
        {
            if (!IsActive(viewer)) return false;
            int side = Alliance[(int)viewer];
            if (side < 0 || side >= Teams.MaxSides) return false;
            int x, y;
            Map.WorldToCell(wx, wz, out x, out y);
            if (!Map.InBounds(x, y)) return false;
            return _sideVisible[side][y * Map.Size + x];
        }

        public bool IsExploredTo(Team viewer, float wx, float wz)
        {
            if (!IsActive(viewer)) return false;
            int side = Alliance[(int)viewer];
            if (side < 0 || side >= Teams.MaxSides) return false;
            int x, y;
            Map.WorldToCell(wx, wz, out x, out y);
            if (!Map.InBounds(x, y)) return false;
            return _sideExplored[side][y * Map.Size + x];
        }

        private void UpdateBuildings(float dt)
        {
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (!b.Alive || !b.Complete) continue;

                var def = b.Def;
                var owner = Players[(int)b.Team];

                // 食物只来自"有农民打工的农场"。
                // 例外：主城在人口 ≤4 时给一点**起步口粮**——否则开局没有农场、也没有食物收入，
                // 农民（40 食一个）造不出来，农场也就永远造不出来，经济死锁。
                // 这个口粮一旦人口超过 4 就停，所以"没农民种田就没粮食"依然成立。
                if (b.Type == BuildingType.Farm || b.Type == BuildingType.Castle)
                {
                    float rate;
                    if (b.Type == BuildingType.Farm)
                    {
                        rate = FarmFoodPerSecond(b);
                    }
                    else
                    {
                        rate = CountUnitsOfTeam(b.Team) <= 4 ? Defs.CastleBootstrapFood : 0f;
                    }

                    if (rate > 0f)
                    {
                        // 收成也吃 AI 难度倍率（和采集交货同一个口径）
                        owner.FoodFraction += rate * dt * IncomeScale[(int)b.Team];
                    }
                    if (owner.FoodFraction >= 1f)
                    {
                        int whole = (int)owner.FoodFraction;
                        int cap = FoodCap(b.Team);
                        int space = Math.Max(0, cap - owner.Food);
                        whole = Math.Min(whole, space);
                        owner.Food += whole;
                        owner.FoodFraction -= (int)owner.FoodFraction;
                        AddIncome(b.Team, 3, whole);
                        FoodProduced[(int)b.Team] += whole;
                    }
                }

                // 箭塔：自动攻击射程内的敌人（复用 QueueTimer 当攻击冷却，塔不生产单位）
                if (def.Attack > 0f && def.Range > 0f)
                {
                    b.QueueTimer -= dt;
                    if (b.QueueTimer <= 0f)
                    {
                        float range = def.Range + SimTuning.TowerRangePerLevel * (b.Level - 1);
                        var target = NearestEnemy(b.Team, b.X, b.Z, range + b.Radius, b);
                        if (target != null)
                        {
                            b.QueueTimer = def.Cooldown;
                            // 2026-12-21 玩家问"箭塔威力够吗"：原塔 6 攻/1.5秒且无单位升级，
                            // 对步兵/骑兵只剩 4/3 伤害（DPS 2.7/2.0），100木60石换600血几乎不吓人。
                            // 改为随塔等级成长的箭塔攻击，并按"箭矢"轻甲目标（弓兵/农民）有克制；
                            // 不改变建筑/兵种克制表，塔仍是防守支点而不是无敌单位。
                            float towerDamage = def.Attack + SimTuning.TowerAttackPerLevel * (b.Level - 1);
                            float crit = 1f;
                            var tu = target as Unit;
                            if (tu != null)
                            {
                                if (tu.Type == UnitType.Archer || tu.Type == UnitType.Peasant) crit = 1.25f;
                                else if (tu.Type == UnitType.Cavalry) crit = 1.10f;
                            }
                            Damage(target, towerDamage * crit, null);

                            // 箭塔也是"射"的：从塔顶到目标画一根箭
                            EmitArrow(b.X, b.Z, target, b.Team, (int)BuildingType.Tower, b.Level);
                        }
                        else
                        {
                            b.QueueTimer = 0.2f;
                        }
                    }
                    continue;
                }

                if (b.Queue.Count == 0) continue;

                b.QueueTimer += dt;
                var first = b.Queue[0];
                float trainTime = TrainSeconds(b);
                if (b.QueueTimer >= trainTime)
                {
                    b.QueueTimer = 0f;
                    b.Queue.RemoveAt(0);
                    // 2026-12-14 玩家："农民和军队刚生成的时候希望生成在建筑外面"。
                    // 以前固定 +1.4 m，对 6×6 的城堡就是**在墙里面**。现在按建筑占地半宽往外推：
                    // 半宽 + 0.9 m 的余量，单位就站在门口外侧了。
                    float off = System.Math.Max(1.2f, b.Def.Footprint * 0.5f + 0.9f);
                    var spawned = SpawnUnit(first, b.Team, b.X + off, b.Z + off);
                    UnitsTrained[(int)b.Team]++;
                    if (LogSpawns)
                    {
                        Console.WriteLine(string.Format(
                            "[spawn] 来源 {0} id={1} → 新单位 id={2} 落点 ({3:F1},{4:F1})",
                            b.Def.Name, b.Id, spawned.Id, spawned.X, spawned.Z));
                    }
                }
            }
        }

        private void UpdateUnits(float dt)
        {
            // 2026-12-12 万兵优化：每个 tick 重建一次空间网格（1 万次插入，计数排序、零分配），
            // 供 NearestEnemy / Separate 用；不然 10k 兵就是 1 亿次两两距离。
            EnsureGrid();
            _grid.Rebuild(Units);
            _kiteGroupAcc += dt;
            if (_kiteGroupAcc >= KiteGroupInterval)
            {
                _kiteGroupAcc = 0f;
                UpdateKiteGroups();
            }
            ProcessPathWaiters();

            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive) continue;

                switch (u.State)
                {
                    case UnitState.Moving: UpdateMoving(u, dt); break;
                    case UnitState.Attacking: UpdateAttacking(u, dt); break;
                    case UnitState.Gathering: UpdateGathering(u, dt); break;
                    case UnitState.Returning: UpdateReturning(u, dt); break;
                    case UnitState.Building: UpdateBuilding(u, dt); break;
                    case UnitState.Idle: UpdateIdle(u, dt); break;
                }
            }

            Separate(dt);
            UpdateTrafficStuck(dt);
            UpdateAutoGather(dt);
        }

        /// <summary>
        /// 设置里的「空闲农民自动采集」：每 0.25 秒只领走一个玩家 Idle 农民，
        /// 按 金/木/石 的当前采集人数 / 自定义比例 选最缺人的资源，再选最近且不拥堵的
        /// 可达矿点。比例来自自定义参数（0 = 不自动去该类，全 0 则不采集）。
        /// 生成的指令是系统行为，不算玩家输入，所以不录进回放命令；开关和比例都进
        /// SimTuning 快照，回放会按同一组值重算。农场打工不在此列，仍由玩家指派。
        /// </summary>
        private void UpdateAutoGather(float dt)
        {
            if (!SimTuning.AutoGatherIdlePeasants) return;
            _autoGatherTimer -= dt;
            if (_autoGatherTimer > 0f) return;
            _autoGatherTimer = AutoGatherInterval;

            _autoGatherCounts[0] = 0;
            _autoGatherCounts[1] = 0;
            _autoGatherCounts[2] = 0;
            int idleId = -1;
            float idleX = 0f, idleZ = 0f;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive || u.Team != Team.Player || u.Type != UnitType.Peasant) continue;
                if (u.State == UnitState.Idle)
                {
                    if (idleId < 0) { idleId = u.Id; idleX = u.X; idleZ = u.Z; }
                    continue;
                }
                if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;

                int kind = -1;
                var target = GetEntity(u.TargetId);
                if (target is ResNode node) kind = (int)node.Kind;
                else if (u.State == UnitState.Returning || target == null) kind = (int)u.CarryKind;
                if (kind >= 0 && kind < 3) _autoGatherCounts[kind]++;
            }
            if (idleId < 0) return;

            int tried = 0;
            int targetId = -1;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                int best = -1;
                for (int k = 0; k < 3; k++)
                {
                    if ((tried & (1 << k)) != 0) continue;
                    if (AutoGatherWeight(k) <= 0) continue;
                    if (best < 0 || AutoGatherRatioBetter(k, best)) best = k;
                }
                if (best < 0) break;
                tried |= 1 << best;
                var node = PickAutoGatherNode((ResType)best, idleX, idleZ);
                if (node == null) continue;
                targetId = node.Id;
                break;
            }
            if (targetId < 0) return;

            _autoGatherIds.Clear();
            _autoGatherIds.Add(idleId);
            bool oldAiPhase = _aiPhase;
            _aiPhase = true;   // 系统代下的采集令，不是玩家指令，不写回放
            try
            {
                CommandGather(_autoGatherIds, targetId);
            }
            finally
            {
                _aiPhase = oldAiPhase;
            }
        }

        private static int AutoGatherWeight(int kind)
        {
            var weights = SimTuning.AutoGatherWeight;
            if (weights == null || kind < 0 || kind >= weights.Length) return 0;
            return weights[kind] < 0 ? 0 : weights[kind];
        }

        private bool AutoGatherRatioBetter(int a, int b)
        {
            long wa = AutoGatherWeight(a);
            long wb = AutoGatherWeight(b);
            long lhs = (long)_autoGatherCounts[a] * wb;
            long rhs = (long)_autoGatherCounts[b] * wa;
            if (lhs != rhs) return lhs < rhs;
            if (wa != wb) return wa > wb;
            return a < b;
        }

        private ResNode PickAutoGatherNode(ResType kind, float x, float z)
        {
            ResNode best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < Nodes.Count; i++)
            {
                var n = Nodes[i];
                if (!n.Alive || n.Kind != kind || n.Amount <= 0f) continue;
                if (!Paths.CanReach(x, z, n.X, n.Z)) continue;
                float d = n.DistTo(x, z);
                float score = d + (n.Gatherers >= Defs.NodeGatherSlots ? 25f : n.Gatherers * 3f);
                if (score < bestScore) { bestScore = score; best = n; }
            }
            return best;
        }

        /// <summary>
        /// 交通堵塞检测：正常移动一 tick 走 0.13~0.21 m；连续 0.8 秒净位移 &lt; 0.03 m，
        /// 说明不是地图挡路，而是人堆互相推。给一个短“幽灵”窗口，Separate 忽略它；
        /// 地形卡住仍由 StepTowards 的 StuckTries/侧移处理。
        /// </summary>
        private void UpdateTrafficStuck(float dt)
        {
            float now = Time;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (!u.Alive || u.State != UnitState.Moving)
                {
                    u.NoProgressTime = 0f;
                    u.NoProgressTries = 0;
                    u.NetRefAt = 0f;
                    continue;
                }

                // 4 秒净位移兜底：只处理“仍显示 Moving、实际在原地打转”的单位。
                // 正常行军/推挤净位移会超过阈值；真正卡死的单位退出假 Moving，避免无限原地。
                if (u.NetRefAt <= 0f)
                {
                    u.NetRefX = u.X;
                    u.NetRefZ = u.Z;
                    u.NetRefAt = now;
                }
                else if (now - u.NetRefAt >= 4f)
                {
                    float ndx = u.X - u.NetRefX, ndz = u.Z - u.NetRefZ;
                    if (ndx * ndx + ndz * ndz < 0.5f * 0.5f)
                    {
                        u.State = UnitState.Idle;
                        u.TargetId = -1;
                        u.PathLen = 0;
                        u.PathIdx = 0;
                        u.DirectOk = false;
                        u.NoProgressTime = 0f;
                        u.NoProgressTries = 0;
                        u.NetRefAt = 0f;
                        continue;
                    }
                    u.NetRefX = u.X;
                    u.NetRefZ = u.Z;
                    u.NetRefAt = now;
                }

                float dx = u.X - u.PrevX;
                float dz = u.Z - u.PrevZ;
                if (dx * dx + dz * dz < 0.03f * 0.03f)
                {
                    u.NoProgressTime += dt;
                    if (u.NoProgressTime > 0.8f && now >= u.GhostUntil)
                        u.GhostUntil = now + 0.8f;

                    // 幽灵推挤只解决“人挤人”。如果连续 1.4 秒还是不动，说明可能在
                    // 山凹/拐角里被滑动规则卡住；主动侧移一格并重算路径，最多 4 次。
                    if (u.NoProgressTime > 1.4f && u.NoProgressTries < 4 && TryTrafficSideStep(u))
                    {
                        u.NoProgressTries++;
                        u.NoProgressTime = 0f;
                    }
                    // 侧移 4 次仍然完全不动：退出假 Moving，别让单位一直显示在走却原地不动。
                    else if (u.NoProgressTime > 4f && u.NoProgressTries >= 4)
                    {
                        u.State = UnitState.Idle;
                        u.TargetId = -1;
                        u.PathLen = 0;
                        u.PathIdx = 0;
                        u.DirectOk = false;
                        u.NoProgressTime = 0f;
                        u.NoProgressTries = 0;
                    }
                }
                else
                {
                    u.NoProgressTime = 0f;
                    u.NoProgressTries = 0;
                }
            }
        }

        /// <summary>把一动不动超过 1.4 秒的单位挪到相邻可走格，清掉旧航点。</summary>
        private bool TryTrafficSideStep(Unit u)
        {
            int ccx, ccy;
            Map.WorldToCell(u.X, u.Z, out ccx, out ccy);
            for (int k = 0; k < 8; k++)
            {
                int ang = ((u.Id + u.NoProgressTries + k) % 8) * 45;
                double rad = ang * Math.PI / 180.0;
                float sx = u.X + (float)Math.Cos(rad) * 0.7f;
                float sz = u.Z + (float)Math.Sin(rad) * 0.7f;
                int ncx, ncy;
                if (!Map.NearestPassable(sx, sz, out ncx, out ncy)) continue;
                if (ncx == ccx && ncy == ccy) continue;
                Map.CellToWorld(ncx, ncy, out sx, out sz);
                u.X = sx;
                u.Z = sz;
                u.PathLen = 0;
                u.PathIdx = 0;
                u.DirectOk = false;
                u.StuckTime = 0f;
                u.GhostUntil = Time + 0.4f;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 自动索敌的重试相位：按 Id 低 4 位散开 0~150ms。全队同刻重置 RetargetTimer
        /// 会让上千个单位在同一 tick 一起查 NearestEnemy，这是可直接看到的模拟尖峰。
        /// </summary>
        private static float RetargetJitter(int id)
        {
            return (id & 15) * 0.01f;
        }

        private void UpdateIdle(Unit u, float dt)
        {
            if (!u.IsMilitary) return;
            // 2026-12-24：集团攻击移动的单位如果停在阵位/被挤停，仍要继续打目标建筑。
            if (TryStartAssault(u)) return;
            u.RetargetTimer -= dt;
            if (u.RetargetTimer > 0f) return;
            u.RetargetTimer = 0.6f + RetargetJitter(u.Id);
            var e = NearestEnemy(u.Team, u.X, u.Z, Defs.AggroRange);
            if (e != null)
            {
                u.State = UnitState.Attacking;
                u.TargetId = e.Id;
                u.ResumeX = u.X;
                u.ResumeZ = u.Z;
                u.Leashed = true;      // 自己找的目标：追一段就回来
                u.LeashX = u.X;
                u.LeashZ = u.Z;
            }
        }

        /// <summary>把朝向转向目标点（只在目标与当前位置不重合时改，避免零向量）。</summary>
        private static void FaceTarget(Unit u, float tx, float tz)
        {
            float dx = tx - u.X, dz = tz - u.Z;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-5f) return;
            u.FaceX = dx / len;
            u.FaceZ = dz / len;
        }

        /// <summary>
        /// 2026-12-25：只让 AI 控制的队伍自动风筝。每 tick 刷新一次槽位表，
        /// 槽位 0 在正常对局里没有 AI；SimBench 的全 AI 对局把 AI 挂在 0 号时仍然算 AI。
        /// </summary>
        private void RefreshAiTeams()
        {
            for (int i = 0; i < Teams.MaxSlots; i++) _aiControlled[i] = false;
            for (int i = 0; i < Ais.Count; i++)
            {
                var ai = Ais[i];
                if (ai == null) continue;
                int slot = (int)ai.Team;
                if (slot >= 0 && slot < Teams.MaxSlots) _aiControlled[slot] = true;
            }
        }

        private bool KiteAllowed(Team team, int mode)
        {
            if (mode <= 0) return false;
            if (mode >= 2) return true;
            return IsAiControlled(team);
        }

        private bool IsAiControlled(Team team)
        {
            int slot = (int)team;
            return slot >= 0 && slot < Teams.MaxSlots && _aiControlled[slot];
        }

        /// <summary>模式切换时清理已经进入风筝状态的单位（关闭/仅 AI/全部之间切换）。</summary>
        private void ApplyKiteModeChange()
        {
            int mode = Math.Clamp(SimTuning.KiteMode, 0, 2);
            if (mode == _kiteModeApplied) return;
            _kiteModeApplied = mode;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                if (u.Kiting && !KiteAllowed(u.Team, mode)) ClearKiting(u);
            }
        }

        private static void ClearKiting(Unit u)
        {
            u.Kiting = false;
            u.KiteTargetId = -1;
            u.KiteHoldUntil = 0f;
            u.KiteReenterAt = 0f;
            u.KiteNoThreatSince = -1f;
            u.KiteGroupManaged = false;
            u.KiteGroupThreat = false;
            u.KiteGroupHasSlot = false;
            u.PathLen = 0;
            u.PathIdx = 0;
            u.DirectOk = false;
            u.RepathTimer = 0f;
        }

        /// <summary>玩家显式下令时清掉风筝/保持意图；AI 在 Tick 内的自主指令不受影响。</summary>
        private void ClearPlayerKiting(IList<int> ids)
        {
            if (_aiPhase || ids == null) return;
            for (int i = 0; i < ids.Count; i++)
            {
                Unit u = GetEntity(ids[i]) as Unit;
                if (u == null || !u.Alive) continue;
                if (u.Kiting || u.KiteHoldUntil > 0f || u.KiteReenterAt > 0f
                    || u.KiteGroupManaged || u.KiteGroupHasSlot)
                {
                    ClearKiting(u);
                }
            }
        }

        private void UpdateMoving(Unit u, float dt)
        {
            if (u.AttackMove && u.IsMilitary)
            {
            u.RetargetTimer -= dt;
            if (u.RetargetTimer <= 0f)
            {
                u.RetargetTimer = 0.5f + RetargetJitter(u.Id);
                    var e = NearestEnemy(u.Team, u.X, u.Z, Defs.AggroRange);
                    if (e != null)
                    {
                        u.State = UnitState.Attacking;
                        u.TargetId = e.Id;
                        u.ResumeX = u.GoalX;
                        u.ResumeZ = u.GoalZ;
                        u.Leashed = true;
                        u.LeashX = u.X;
                        u.LeashZ = u.Z;
                        return;
                    }
                }
            }

            if (u.DistTo(u.GoalX, u.GoalZ) <= 0.5f + u.Radius)
            {
                // 阵位到了、索敌圈里没敌人，并不代表这次进攻结束：
                // 集团目标是敌建筑时继续打它（外圈阵位常在 12m 索敌圈之外）。
                if (TryStartAssault(u)) return;
                u.State = UnitState.Idle;
                return;
            }
            StepTowards(u, u.GoalX, u.GoalZ, 0.5f + u.Radius, dt);
        }

        private void UpdateAttacking(Unit u, float dt)
        {
            var t = GetEntity(u.TargetId);
            if (t == null || !t.Alive)
            {
                // 集团目标建筑被打掉后，清掉攻势标记，避免一直回头找同一个死目标。
                if (u.AssaultTargetId == u.TargetId) u.AssaultTargetId = -1;
                u.TargetId = -1;
                // 2026-12-25：玩家队（非 AI 控制）的局部目标死亡时，如果集团攻坚建筑还活着，
                // 直接继续攻坚，不再先回 Resume（原阵位）。旧行为每杀一个房子/敌兵就后退一次，
                // 并且 UpdateMoving 会在回阵位路上再次自动索敌，形成“击杀→后退→再索敌”的循环。
                // AI 保持 0.244 的既有行为，避免影响刚结束的另一条 AI 调参分支。
                if (!IsAiControlled(u.Team) && u.AttackMove && u.AssaultTargetId >= 0)
                {
                    if (u.Kiting) ClearKiting(u);
                    u.PathLen = 0;
                    u.PathIdx = 0;
                    u.DirectOk = false;
                    u.RepathTimer = 0f;
                    u.StuckTries = 0;
                    u.StuckTime = 0f;
                    if (TryStartAssault(u)) return;
                }
                if (u.AttackMove) { u.State = UnitState.Moving; u.GoalX = u.ResumeX; u.GoalZ = u.ResumeZ; }
                else u.State = UnitState.Idle;
                return;
            }

            float reach = u.Def.Range + u.Radius + t.Radius;
            float d = u.DistTo(t);
            // 2026-12-23：远程风筝。近战敌人贴脸时，弓兵一边保持当前目标一边后撤；
            // 目标仍可按冷却继续射击（优先打原目标，原目标太远则打射程内威胁）。
            bool kiteAllowed = KiteAllowed(u.Team, _kiteModeApplied);
            if (u.Kiting && !kiteAllowed) ClearKiting(u);
            if (u.Kiting)
            {
                // 近战威胁消失 0.4s 才退出：追兵被甩开/打死时，别继续跑去已经没意义的退点。
                bool meleeThreat = (u.KiteGroupManaged && u.KiteGroupThreat) || IsMeleeThreatNear(u);
                if (meleeThreat)
                {
                    u.KiteNoThreatSince = -1f;
                }
                else if (u.KiteNoThreatSince < 0f)
                {
                    u.KiteNoThreatSince = Time;
                }
                else if (Time - u.KiteNoThreatSince >= KiteNoThreatExitSeconds)
                {
                    u.Kiting = false;
                    u.KiteNoThreatSince = -1f;
                    u.KiteHoldUntil = Time + KiteHoldSeconds;
                    u.KiteReenterAt = Time + KiteReenterSeconds;
                    u.PathLen = 0;
                    u.PathIdx = 0;
                    u.DirectOk = false;
                    u.RepathTimer = 0f;
                    u.StuckTime = 0f;
                    u.StuckTries = 0;
                    KiteNoThreatExits++;
                }
            }
            bool kiteEnter = kiteAllowed && u.Def.Range > 2f && u.AttackMove && !u.Kiting
                             && Time >= u.KiteReenterAt
                             && (u.KiteGroupManaged ? u.KiteGroupThreat : IsMeleeThreatNear(u))
                             && !(u.KiteGroupHasSlot && u.DistTo(u.KiteX, u.KiteZ) <= 0.6f);
            if (kiteAllowed && u.Def.Range > 2f && (u.Kiting || kiteEnter)
                && !(u.AttackMove && u.Leashed && u.DistTo(u.LeashX, u.LeashZ) > Defs.LeashRange))
            {
                if (!u.Kiting)
                {
                    float kx = u.X, kz = u.Z;
                    // 同一批远程兵交替选择左右后方，避免多人叠成一条线。
                    u.KiteSide = (u.Id & 1) == 0 ? 1 : -1;
                    if (u.KiteGroupHasSlot)
                    {
                        kx = u.KiteX;
                        kz = u.KiteZ;
                    }
                    else PickKiteDestination(u, out kx, out kz);
                    u.Kiting = true;
                    u.KiteNoThreatSince = -1f;
                    u.KiteX = kx; u.KiteZ = kz;
                    u.KiteTargetId = u.TargetId;
                    u.KiteRepath = Time + 0.6f;
                }
                StepTowards(u, u.KiteX, u.KiteZ, 0.0f, dt);
                // 若当前风筝落点被墙/山隔开，按 A* 航点走，而不是直顶障碍。
                if (u.Kiting && u.DistTo(u.KiteX, u.KiteZ) > 0.8f
                    && !Map.LineClear(u.X, u.Z, u.KiteX, u.KiteZ)
                    && u.PathLen > 0 && u.PathIdx < u.PathLen)
                {
                    float wx = u.PathX[u.PathIdx];
                    float wz = u.PathZ[u.PathIdx];
                    if (u.DistTo(wx, wz) <= 0.5f && u.PathIdx < u.PathLen - 1) u.PathIdx++;
                    wx = u.PathX[u.PathIdx];
                    wz = u.PathZ[u.PathIdx];
                    StepTowards(u, wx, wz, 0.0f, dt);
                }
                if (u.Kiting) TryKiteShoot(u, t, dt);
                if (u.Kiting && u.DistTo(u.KiteX, u.KiteZ) <= 0.6f)
                {
                    u.Kiting = false;
                    u.KiteNoThreatSince = -1f;
                    u.KiteHoldUntil = Time + KiteHoldSeconds;
                    u.KiteReenterAt = Time + KiteReenterSeconds;
                }
                // 多步：到达落点仍有贴脸威胁时，按冷却重新选下一段（带交替侧向偏置）。
                if (!u.Kiting && !u.KiteGroupManaged
                    && Time >= u.KiteRepath && Time >= u.KiteReenterAt && IsMeleeThreatNear(u))
                {
                    float nx, nz;
                    u.KiteSide = -u.KiteSide;
                    PickKiteDestination(u, out nx, out nz);
                    if (u.DistTo(nx, nz) > 0.8f)
                    {
                        u.Kiting = true;
                        u.KiteNoThreatSince = -1f;
                        u.KiteX = nx; u.KiteZ = nz;
                        u.KiteRepath = Time + 0.6f;
                    }
                    else
                    {
                        // 无路可退：保持攻击，不再原地卡在 Kiting。
                        u.Kiting = false;
                        u.KiteNoThreatSince = -1f;
                        u.KiteHoldUntil = Time + KiteHoldSeconds;
                        u.KiteReenterAt = Time + KiteReenterSeconds;
                    }
                }
                return;
            }
            if (d > reach)
            {
                // 已到群体槽位、但整组仍被近战压着：原地保持并打射程内目标，不回到 AttackMove 前压。
                if (u.KiteGroupManaged && u.KiteGroupThreat && u.KiteGroupHasSlot
                    && u.DistTo(u.KiteX, u.KiteZ) <= 0.6f)
                {
                    TryKiteShoot(u, t, dt);
                    return;
                }
                // 2026-12-25 P3：风筝结束后的短 Hold。原目标还不在射程时先站住，
                // 不立刻让 AttackMove 把弓兵拉回去；只对原目标有效，原目标换了就继续按新命令走。
                if (u.AttackMove && Time < u.KiteHoldUntil && u.TargetId == u.KiteTargetId)
                {
                    TryKiteShoot(u, t, dt);
                    return;
                }
                // 顺手反击的单位不许追出太远：否则一个小兵能被引着跑遍全图，
                // 玩家看到的就是"我的兵被一个弓兵钓走了"。玩家明确下的攻击移动不受限制。
                if (!u.AttackMove && u.Leashed && u.DistTo(u.LeashX, u.LeashZ) > Defs.LeashRange)
                {
                    u.TargetId = -1;
                    u.GoalX = u.ResumeX;
                    u.GoalZ = u.ResumeZ;
                    u.PathLen = 0;
                    u.State = UnitState.Moving;
                    return;
                }

                StepTowards(u, t.X, t.Z, reach, dt);
                return;
            }

            u.Timer -= dt;
            if (u.Timer <= 0f)
            {
                u.Timer = u.Def.Cooldown;
                Damage(t, u.Def.Attack, u);
            }

            // 进入射程/近战距离后**面向目标**（不再靠最后一次移动方向）。
            // 两个兵对砍时各自朝对方；弓兵站着放箭也会转身拉弓。
            FaceTarget(u, t.X, t.Z);
        }

        /// <summary>
        /// 风筝/保持中射击：原目标在射程就继续打原目标；原目标不在射程时临时打射程内最高威胁敌军。
        /// 只改 Face 和本次伤害，不改 TargetId / Resume / AssaultTargetId，长线命令保持不变。
        /// </summary>
        private bool TryKiteShoot(Unit u, Entity primary, float dt)
        {
            Entity target = null;
            if (primary != null && primary.Alive
                && u.DistTo(primary) <= u.Def.Range + u.Radius + primary.Radius)
                target = primary;
            if (target == null) target = PickKiteShotTarget(u);
            if (target == null) return false;

            u.Timer -= dt;
            if (u.Timer <= 0f)
            {
                u.Timer = u.Def.Cooldown;
                Damage(target, u.Def.Attack, u);
            }
            FaceTarget(u, target.X, target.Z);
            return true;
        }

        /// <summary>在射程内选一个临时射击目标（只选单位，优先高威胁兵种）；不改长线目标。</summary>
        private Unit PickKiteShotTarget(Unit u)
        {
            EnsureGrid();
            float query = u.Def.Range + u.Radius + 1.0f + KiteGridMargin();
            _grid.Range(u.X, u.Z, query, out int cx0, out int cz0, out int cx1, out int cz1);
            Unit best = null;
            float bestScore = float.MinValue;
            int bestId = int.MaxValue;
            for (int cz = cz0; cz <= cz1; cz++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    int cell = cz * _grid.Cols + cx;
                    int end = _grid.CellEnd(cell);
                    for (int k = _grid.CellStart(cell); k < end; k++)
                    {
                        int idx = _grid.ItemAt(k);
                        if ((uint)idx >= (uint)Units.Count) continue;
                        Unit e = Units[idx];
                        if (!e.Alive || !IsFoe(u.Team, e.Team) || !e.IsMilitary) continue;
                        float d = e.DistTo(u.X, u.Z);
                        if (d > u.Def.Range + u.Radius + e.Radius) continue;
                        if (!IsVisibleTo(u.Team, e.X, e.Z)) continue;
                        if (!HasAttackSight(e, u.X, u.Z, u)) continue;
                        float score = ThreatScore(u, e, d);
                        if (score > bestScore + 1e-4f
                            || (Math.Abs(score - bestScore) <= 1e-4f && e.Id < bestId))
                        {
                            best = e;
                            bestScore = score;
                            bestId = e.Id;
                        }
                    }
                }
            }
            return best;
        }

        /// <summary>
        /// P3 群体槽位：每 0.6s 一次集中处理同队、同 OrderId、18m 内连通的远程 AttackMove 单位。
        /// 本 pass 先默认清掉所有标记；只有“簇内有近战威胁且整簇槽位都可达”才启用整组退。
        /// 否则回落单兵逻辑。槽位编号在该簇内保留，方向过 40° 迟滞。
        /// </summary>
        private void UpdateKiteGroups()
        {
            KiteGroupPasses++;
            Dictionary<long, List<Unit>> buckets = null;
            for (int i = 0; i < Units.Count; i++)
            {
                Unit u = Units[i];
                u.KiteGroupManaged = false;
                u.KiteGroupThreat = false;
                u.KiteGroupHasSlot = false;
                if (!u.Alive || !u.AttackMove || !u.HasGroupOrder || u.OrderId <= 0
                    || !u.IsMilitary || u.Def.Range <= 2f
                    || !KiteAllowed(u.Team, _kiteModeApplied))
                    continue;
                long key = ((long)(int)u.Team << 32) | (uint)u.OrderId;
                if (buckets == null) buckets = new Dictionary<long, List<Unit>>();
                if (!buckets.TryGetValue(key, out List<Unit> bucket))
                {
                    bucket = new List<Unit>();
                    buckets[key] = bucket;
                }
                bucket.Add(u);
            }

            if (buckets != null)
            {
                foreach (List<Unit> bucket in buckets.Values)
                {
                    int m = bucket.Count;
                    if (m == 1)
                    {
                        ProcessKiteCluster(bucket);
                        continue;
                    }

                    int[] parent = new int[m];
                    for (int i = 0; i < m; i++) parent[i] = i;
                    var cells = new Dictionary<long, List<int>>();
                    for (int i = 0; i < m; i++)
                    {
                        Unit u = bucket[i];
                        int ccx = (int)Math.Floor(u.X / KiteGroupClusterRadius);
                        int ccz = (int)Math.Floor(u.Z / KiteGroupClusterRadius);
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (!cells.TryGetValue(KiteGroupCellKey(ccx + dx, ccz + dz),
                                                       out List<int> nearby))
                                    continue;
                                for (int k = 0; k < nearby.Count; k++)
                                {
                                    int j = nearby[k];
                                    Unit v = bucket[j];
                                    float ddx = u.X - v.X, ddz = u.Z - v.Z;
                                    if (ddx * ddx + ddz * ddz <= KiteGroupClusterRadiusSq)
                                        KiteGroupUnion(parent, i, j);
                                }
                            }
                        }
                        long own = KiteGroupCellKey(ccx, ccz);
                        if (!cells.TryGetValue(own, out List<int> ownList))
                        {
                            ownList = new List<int>();
                            cells[own] = ownList;
                        }
                        ownList.Add(i);
                    }

                    var comps = new Dictionary<int, List<Unit>>();
                    for (int i = 0; i < m; i++)
                    {
                        int root = KiteGroupFind(parent, i);
                        if (!comps.TryGetValue(root, out List<Unit> comp))
                        {
                            comp = new List<Unit>();
                            comps[root] = comp;
                        }
                        comp.Add(bucket[i]);
                    }
                    foreach (List<Unit> comp in comps.Values) ProcessKiteCluster(comp);
                }
            }

            if (_kiteGroupDirs.Count == 0) return;
            _kiteGroupDirPrune.Clear();
            foreach (KeyValuePair<long, KiteGroupDir> kv in _kiteGroupDirs)
            {
                if (NowTick - kv.Value.LastSeenTick > KiteGroupDirKeepTicks)
                    _kiteGroupDirPrune.Add(kv.Key);
            }
            for (int i = 0; i < _kiteGroupDirPrune.Count; i++)
                _kiteGroupDirs.Remove(_kiteGroupDirPrune[i]);
        }

        private static long KiteGroupCellKey(int x, int z)
        {
            return ((long)x << 32) ^ (uint)z;
        }

        private static int KiteGroupFind(int[] parent, int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }
            return x;
        }

        private static void KiteGroupUnion(int[] parent, int a, int b)
        {
            int ra = KiteGroupFind(parent, a);
            int rb = KiteGroupFind(parent, b);
            if (ra != rb) parent[rb] = ra;
        }

        private void ProcessKiteCluster(List<Unit> members)
        {
            int n = members.Count;
            if (n == 0) return;
            KiteGroupClusters++;
            float cx = 0f, cz = 0f;
            for (int i = 0; i < n; i++)
            {
                cx += members[i].X;
                cz += members[i].Z;
            }
            cx /= n;
            cz /= n;

            bool threatened = false;
            float tx = 0f, tz = 0f, tw = 0f;
            for (int i = 0; i < n; i++)
            {
                Unit threat = BestKiteThreat(members[i]);
                if (threat == null) continue;
                threatened = true;
                float w = ThreatScore(members[i], threat, threat.DistTo(members[i]));
                if (w < 0.1f) w = 0.1f;
                tx += threat.X * w;
                tz += threat.Z * w;
                tw += w;
            }
            if (!threatened || tw <= 0f) return;

            float dx = cx - tx / tw;
            float dz = cz - tz / tw;
            float d2 = dx * dx + dz * dz;
            if (d2 < KiteGroupMinDistSq) return;
            float dl = (float)Math.Sqrt(d2);
            float desiredX = dx / dl, desiredZ = dz / dl;

            int seedId = int.MaxValue;
            int orderId = members[0].OrderId;
            for (int i = 0; i < n; i++)
                if (members[i].Id < seedId) seedId = members[i].Id;
            long dirKey = ((long)seedId << 32) | (uint)orderId;
            if (!_kiteGroupDirs.TryGetValue(dirKey, out KiteGroupDir state))
            {
                state = new KiteGroupDir();
                _kiteGroupDirs[dirKey] = state;
            }
            float dirX, dirZ;
            if (state.Has && desiredX * state.X + desiredZ * state.Z >= KiteGroupDirCos)
            {
                dirX = state.X;
                dirZ = state.Z;
            }
            else
            {
                dirX = state.X = desiredX;
                dirZ = state.Z = desiredZ;
                state.Has = true;
            }
            state.LastSeenTick = NowTick;

            var used = new HashSet<int>();
            int maxSlot = -1;
            for (int i = 0; i < n; i++)
            {
                int slot = members[i].KiteSlot;
                if (slot >= 0 && used.Add(slot))
                {
                    if (slot > maxSlot) maxSlot = slot;
                }
                else
                {
                    members[i].KiteSlot = -1;
                }
            }
            for (int i = 0; i < n; i++)
            {
                if (members[i].KiteSlot >= 0) continue;
                int slot = 0;
                while (used.Contains(slot)) slot++;
                members[i].KiteSlot = slot;
                used.Add(slot);
                if (slot > maxSlot) maxSlot = slot;
            }

            int capacity = Math.Max(n, maxSlot + 1);
            int cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(capacity)));
            float half = (cols - 1) * 0.5f;
            float perpX = -dirZ, perpZ = dirX;
            float rangedQuery = RangedKiteQueryRadius();
            for (int i = 0; i < n; i++)
            {
                Unit u = members[i];
                int slot = u.KiteSlot;
                int col = slot % cols;
                int row = slot / cols;
                float lateral = (col - half) * KiteGroupSpacing;
                float depth = KiteGroupBack + row * KiteGroupSpacing;
                float sx = cx - dirX * depth + perpX * lateral;
                float sz = cz - dirZ * depth + perpZ * lateral;
                if (!IsKiteGroupSlotValid(u, sx, sz, rangedQuery))
                {
                    // 有任何一人的槽位不可达：整簇回落单兵风筝，避免只退一半造成队形撕裂。
                    KiteGroupFallbacks++;
                    return;
                }
                u.KiteGroupManaged = true;
                u.KiteGroupThreat = true;
                u.KiteGroupHasSlot = true;
                u.KiteX = sx;
                u.KiteZ = sz;
            }
            KiteGroupTriggered++;
            KiteGroupMembers += n;
        }

        private bool IsKiteGroupSlotValid(Unit u, float x, float z, float rangedQuery)
        {
            Map.WorldToCell(x, z, out int gx, out int gz);
            if (!Map.InBounds(gx, gz) || !Map.IsPassable(gx, gz)) return false;
            if (!Map.LineClear(u.X, u.Z, x, z)) return false;
            if (Map.LineCrossesWater(u.X, u.Z, x, z)) return false;
            if (RangedThreatAt(u, x, z, rangedQuery)) return false;
            if (HostileTowerThreatAt(u.Team, x, z)) return false;
            return true;
        }

        /// <summary>对威胁单位的兵种权重；风筝逃向、射程内临时目标和 AI 集火共用，别再各写一套。</summary>
        public static float ThreatWeight(Unit e)
        {
            switch (e.Type)
            {
                case UnitType.Cavalry: return 4f;
                case UnitType.Archer: return 3f;
                case UnitType.Spearman: return 2.5f;
                case UnitType.Soldier: return 2f;
                default: return 0.5f;
            }
        }

        /// <summary>
        /// 带 viewer 的威胁分：兵种基权为主，叠加克制（敌方兵种克制 viewer / 被 viewer 克制）、
        /// 是否正在攻击己方（目标单位或建筑），最后减去距离。风筝选落点、临时射击和 AI 集火都走这里。
        /// 不改全局自动索敌（NearestEnemy）。
        /// </summary>
        public float ThreatScore(Unit viewer, Unit enemy, float dist)
        {
            if (enemy == null) return 0f;
            float score = ThreatWeight(enemy) * 10f;
            if (viewer != null)
            {
                float counter = Defs.Counter(enemy.Type, viewer.Type);
                if (counter > 1f) score *= 1f + (counter - 1f) * 0.35f;
                else if (counter < 1f) score *= 1f - (1f - counter) * 0.2f;

                if (enemy.TargetId >= 0)
                {
                    Entity target = GetEntity(enemy.TargetId);
                    if (target != null && target.Alive && target.Team == viewer.Team)
                    {
                        if (target == viewer) score *= 1.25f;
                        else if (target is Unit) score *= 1.12f;
                        else score *= 1.06f;
                    }
                }
            }
            return score - dist;
        }

        /// <summary>
        /// 网格重建发生在 tick 开头，而这里在逐单位更新里才查询；单位随后可能已移动。
        /// 查询圈加两拍最大移速再留 0.5m，覆盖快照到当前帧之间的位移，防止漏掉刚贴近的近战。
        /// 这是性能余量，不参与任何规则判定。
        /// </summary>
        private float KiteGridMargin()
        {
            float maxSpeed = 0f;
            for (int t = 0; t < SimTuning.UnitSpeed.Length; t++)
                if (SimTuning.UnitSpeed[t] > maxSpeed) maxSpeed = SimTuning.UnitSpeed[t];
            return maxSpeed * 0.1f + 0.5f;
        }

        private float MeleeKiteQueryRadius(Unit u)
        {
            float max = 0f;
            for (int t = 0; t < SimTuning.UnitRange.Length; t++)
            {
                if (SimTuning.UnitRange[t] > 2f) continue;
                float r = SimTuning.UnitRange[t] + Defs.Units[t].Radius + u.Radius + 2f;
                if (r > max) max = r;
            }
            return max + KiteGridMargin();
        }

        private float RangedKiteQueryRadius()
        {
            float max = 0f;
            for (int t = 0; t < SimTuning.UnitRange.Length; t++)
            {
                if (SimTuning.UnitRange[t] <= 2f) continue;
                float r = SimTuning.UnitRange[t] + Defs.Units[t].Radius + 1.5f;
                if (r > max) max = r;
            }
            return max + KiteGridMargin();
        }

        /// <summary>
        /// 2026-12-23：检测远程单位附近贴脸的敌方近战。
        /// 2026-12-25：改用 UnitGrid 邻居查询；原实现每个远程兵每 tick 扫全 Units，map6 是主要峰值之一。
        /// 半开区间/距离条件、军队过滤保持原样。
        /// </summary>
        private bool IsMeleeThreatNear(Unit u)
        {
            EnsureGrid();
            _grid.Range(u.X, u.Z, MeleeKiteQueryRadius(u), out int cx0, out int cz0, out int cx1, out int cz1);
            for (int cz = cz0; cz <= cz1; cz++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    int cell = cz * _grid.Cols + cx;
                    int end = _grid.CellEnd(cell);
                    for (int k = _grid.CellStart(cell); k < end; k++)
                    {
                        int idx = _grid.ItemAt(k);
                        if ((uint)idx >= (uint)Units.Count) continue;
                        Unit e = Units[idx];
                        if (!e.Alive || !IsFoe(u.Team, e.Team) || !e.IsMilitary || e.Def.Range > 2f) continue;
                        if (e.DistTo(u.X, u.Z) <= e.Def.Range + e.Radius + u.Radius + 2f) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 风筝选落点时取 ThreatScore 最高的贴脸近战（不再是单纯的最近）。
        /// 网格按格子顺序返回，分数相同者用单位下标兜底，保持确定性。
        /// </summary>
        private Unit BestKiteThreat(Unit u)
        {
            EnsureGrid();
            _grid.Range(u.X, u.Z, MeleeKiteQueryRadius(u), out int cx0, out int cz0, out int cx1, out int cz1);
            Unit bestUnit = null;
            float bestScore = float.MinValue;
            int bestIndex = int.MaxValue;
            for (int cz = cz0; cz <= cz1; cz++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    int cell = cz * _grid.Cols + cx;
                    int end = _grid.CellEnd(cell);
                    for (int k = _grid.CellStart(cell); k < end; k++)
                    {
                        int idx = _grid.ItemAt(k);
                        if ((uint)idx >= (uint)Units.Count) continue;
                        Unit e = Units[idx];
                        if (!e.Alive || !IsFoe(u.Team, e.Team) || !e.IsMilitary || e.Def.Range > 2f) continue;
                        float d = e.DistTo(u.X, u.Z);
                        if (d > e.Def.Range + e.Radius + u.Radius + 2f) continue;
                        float score = ThreatScore(u, e, d);
                        if (score > bestScore + 0.0001f
                            || (Math.Abs(score - bestScore) <= 0.0001f && idx < bestIndex))
                        {
                            bestUnit = e;
                            bestScore = score;
                            bestIndex = idx;
                        }
                    }
                }
            }
            return bestUnit;
        }

        /// <summary>风筝落点的敌方远程危险区；候选圈内查网格，而不是每个候选扫全单位。</summary>
        private bool RangedThreatAt(Unit u, float x, float z, float queryRadius)
        {
            EnsureGrid();
            _grid.Range(x, z, queryRadius, out int cx0, out int cz0, out int cx1, out int cz1);
            for (int cz = cz0; cz <= cz1; cz++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    int cell = cz * _grid.Cols + cx;
                    int end = _grid.CellEnd(cell);
                    for (int k = _grid.CellStart(cell); k < end; k++)
                    {
                        int idx = _grid.ItemAt(k);
                        if ((uint)idx >= (uint)Units.Count) continue;
                        Unit e = Units[idx];
                        if (!e.Alive || !IsFoe(u.Team, e.Team) || !e.IsMilitary || e.Def.Range <= 2f) continue;
                        if (e.DistTo(x, z) <= e.Def.Range + e.Radius + 1.5f) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// 风筝落点的敌方箭塔/瞭望塔危险区。建筑索引已按类型×队伍维护，
        /// 不再为了两个塔类型扫全部 3,500 座建筑；可达性判定与原来一致（只判 Alive 与阵营）。
        /// </summary>
        private bool HostileTowerThreatAt(Team team, float x, float z)
        {
            for (int t = 0; t < Teams.MaxSlots; t++)
            {
                Team enemy = (Team)t;
                if (!IsFoe(team, enemy)) continue;
                var towers = BuildingsOf(enemy, BuildingType.Tower);
                for (int i = 0; i < towers.Count; i++)
                {
                    var b = towers[i];
                    if (b.Alive && b.DistTo(x, z) <= b.Def.Range + 1.5f) return true;
                }
                var watches = BuildingsOf(enemy, BuildingType.Watchtower);
                for (int i = 0; i < watches.Count; i++)
                {
                    var b = watches[i];
                    if (b.Alive && b.DistTo(x, z) <= Defs.Building(BuildingType.Watchtower).Vision + 1f) return true;
                }
            }
            return false;
        }

        /// <summary>2026-12-23：选择可行且远离近战威胁的风筝落点。</summary>
        private void PickKiteDestination(Unit u, out float kx, out float kz)
        {
            kx = u.X; kz = u.Z;
            Unit threat = BestKiteThreat(u);
            if (threat == null) return;
            float baseX = u.X - threat.X, baseZ = u.Z - threat.Z;
            float blen = (float)Math.Sqrt(baseX * baseX + baseZ * baseZ);
            if (blen < 0.01f) { baseX = 1f; baseZ = 0f; blen = 1f; }
            baseX /= blen; baseZ /= blen;
            // 优先正后方 4m；若不可走，向左右偏转寻找可行方向，并进行简单路径检查。
            float[] angles = { 0f, 35f, -35f, 70f, -70f, 110f, -110f, 180f };
            float rangedQuery = RangedKiteQueryRadius();
            // 交替侧向让相邻远程兵不会选中完全相同的退路。
            int side = u.KiteSide;
            for (int a = 0; a < angles.Length; a++)
            {
                float angle = angles[a];
                if (u.KiteSide == 1 && a % 2 == 1) angle = -angle;
                else if (u.KiteSide == -1 && a % 2 == 1) angle = Math.Abs(angle);
                if (Math.Abs(angle) > 0.1f) angle += side * 5f;
                double rad = angle * Math.PI / 180.0;
                float cs = (float)Math.Cos(rad), sn = (float)Math.Sin(rad);
                float dx = baseX * cs - baseZ * sn;
                float dz = baseX * sn + baseZ * cs;
                float tx = u.X + dx * 4f;
                float tz = u.Z + dz * 4f;
                int gx, gy;
                Map.WorldToCell(tx, tz, out gx, out gy);
                if (!Map.InBounds(gx, gy)) continue;
                if (!Map.LineClear(u.X, u.Z, tx, tz)) continue;
                if (Map.LineCrossesWater(u.X, u.Z, tx, tz)) continue;
                int sx, sz;
                Map.WorldToCell(tx, tz, out sx, out sz);
                if (!Map.IsPassable(sx, sz)) continue;
                if (!Paths.CanReach(u.X, u.Z, tx, tz)) continue;
                // 多步 A*：候选落点不仅要直连，还要能生成可行航点；被墙挡住时沿航点绕行。
                if (!Map.LineClear(u.X, u.Z, tx, tz))
                {
                    PathCallsKite++;
                    int pathCount = Paths.FindPath(u.X, u.Z, tx, tz, u.PathX, u.PathZ, 16);
                    if (pathCount <= 0) continue;
                    if (pathCount > 0)
                    {
                        u.PathLen = pathCount;
                        u.PathIdx = 0;
                        u.PathGoalX = sx;
                        u.PathGoalZ = sz;
                        u.PathVersion = Map.Version;
                        u.PathBlockVersion = Map.PathBlockVersion;
                        u.PathBuiltVersion = Map.Version;
                    }
                }
                // 避免落进敌方远程单位射程或敌方瞭望塔/箭塔覆盖。
                // 2026-12-25：候选点按网格查敌方远程，塔只查索引里的敌方塔/瞭望塔，不再扫全图。
                if (RangedThreatAt(u, tx, tz, rangedQuery)) continue;
                if (HostileTowerThreatAt(u.Team, tx, tz)) continue;
                kx = tx; kz = tz;
                return;
            }
        }

        /// <summary>资源点↔交货点的共享路线。正反两个方向都存一份，单位只抄自己需要的后缀。</summary>
        private sealed class WorkerLane
        {
            public int Version = -1;
            public int BuiltVersion = -1;
            public int NodeId = -1;
            public int DropoffId = -1;
            public int ToNodeLen;
            public int ToDropLen;
            public readonly float[] ToNodeX = new float[PathService.MaxWaypoints];
            public readonly float[] ToNodeZ = new float[PathService.MaxWaypoints];
            public readonly float[] ToDropX = new float[PathService.MaxWaypoints];
            public readonly float[] ToDropZ = new float[PathService.MaxWaypoints];
        }

        private static long WorkerLaneKey(int nodeId, int dropoffId)
        {
            return ((long)nodeId << 32) | (uint)dropoffId;
        }

        /// <summary>
        /// 路线按“资源点 + 交货点”共享。地图版本变化时先用 LineClear 验证旧路线，
        /// 几何仍通则继续用；被新墙挡住或超过刷新周期才重算。
        /// </summary>
        private bool TryGetWorkerLane(ResNode node, Building dropoff, bool toNode, out WorkerLane lane)
        {
            long key = WorkerLaneKey(node.Id, dropoff.Id);
            if (!_workerLanes.TryGetValue(key, out lane))
            {
                lane = new WorkerLane { NodeId = node.Id, DropoffId = dropoff.Id };
                _workerLanes[key] = lane;
            }
            if (lane.Version == Map.Version)
                return toNode ? lane.ToNodeLen > 0 : lane.ToDropLen > 0;

            if (lane.Version >= 0 && lane.ToDropLen > 0
                && Map.Version - lane.BuiltVersion < WorkerLaneRefreshVersions
                && WorkerLaneStillClear(lane))
            {
                lane.Version = Map.Version;
                return toNode ? lane.ToNodeLen > 0 : lane.ToDropLen > 0;
            }

            lane.Version = Map.Version;
            lane.BuiltVersion = Map.Version;
            lane.NodeId = node.Id;
            lane.DropoffId = dropoff.Id;
            lane.ToNodeLen = 0;
            lane.ToDropLen = 0;
            WorkerLaneBuilds++;

            PathCallsWorker++;
            int len = Paths.FindPath(node.X, node.Z, dropoff.X, dropoff.Z,
                                     _workerLaneTmpX, _workerLaneTmpZ, PathService.MaxWaypoints);
            if (len <= 0) return false;

            for (int k = 0; k < len; k++)
            {
                lane.ToDropX[k] = _workerLaneTmpX[k];
                lane.ToDropZ[k] = _workerLaneTmpZ[k];
                lane.ToNodeX[k] = _workerLaneTmpX[len - 1 - k];
                lane.ToNodeZ[k] = _workerLaneTmpZ[len - 1 - k];
            }
            lane.ToDropLen = len;
            lane.ToNodeLen = len;
            // 路线只存“拐点”，不含起点。把 node→dropoff 的拐点倒过来后，最后一点只是
            // 第一段直线的远端，不是资源点本身；直接拿它当去矿路线会让农民停在半路
            // （仓库/建筑多起来后第一段可能超过 10 米，表现就是城边来回走、矿边不采集）。
            // 补上资源点这一端，倒序路线才真正到达目标；倒序的首点仍沿用原终点，
            // 从仓库出发时距离为 0，不会破坏共享接入。
            // 末点本来就在采集距离内的路线保持原样，避免多数本来正常的 AI 路线
            // 因为多走一步而改变经济节奏；只有末点够不着资源点时才补终点。
            float tailX = lane.ToNodeX[len - 1], tailZ = lane.ToNodeZ[len - 1];
            float gatherReach = node.Radius + Defs.Unit(UnitType.Peasant).Radius + 0.6f;
            float gapX = node.X - tailX, gapZ = node.Z - tailZ;
            if (len < PathService.MaxWaypoints && gapX * gapX + gapZ * gapZ > gatherReach * gatherReach)
            {
                int ncx, ncy;
                Map.WorldToCell(node.X, node.Z, out ncx, out ncy);
                float endX = node.X, endZ = node.Z;
                if (!Map.IsPassable(ncx, ncy))
                {
                    // 资源点格被建筑占住时，最后一步只能走到最近可通行格；保持与
                    // FindPath 的 SnapToPassable 一致的落点。
                    if (Map.NearestPassable(node.X, node.Z, out int sx, out int sy))
                        Map.CellToWorld(sx, sy, out endX, out endZ);
                }
                lane.ToNodeX[len] = endX;
                lane.ToNodeZ[len] = endZ;
                lane.ToNodeLen = len + 1;
            }
            return toNode ? lane.ToNodeLen > 0 : lane.ToDropLen > 0;
        }

        private bool WorkerLaneStillClear(WorkerLane lane)
        {
            // 地图版本变化只重扫原始方向；倒序方向的大部分线段与它重合，唯一新增的
            // 资源点末段最多留到下一个 32 版本强制刷新。每版都重扫两遍会改变 AI 的
            // 寻路/建造节奏，opening/grow 这类时点敏感回归会跟着漂；先保持原验证范围。
            return WorkerLanePathStillClear(lane.ToDropX, lane.ToDropZ, lane.ToDropLen);
        }

        private bool WorkerLanePathStillClear(float[] xs, float[] zs, int len)
        {
            for (int k = 0; k < len; k++)
            {
                int cx, cz;
                Map.WorldToCell(xs[k], zs[k], out cx, out cz);
                if (!Map.InBounds(cx, cz) || !Map.IsPassable(cx, cz)) return false;
            }
            for (int k = 0; k + 1 < len; k++)
            {
                if (!Map.LineClear(xs[k], zs[k], xs[k + 1], zs[k + 1]))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// 农民本来要重算路径时，先尝试从共享路线接入：找一条在 JoinRadius 内且当前
        /// 直线可达的航点，抄它的后缀。接不上就返回 false，让原有 A* 兜底。
        /// </summary>
        private bool TryApplyWorkerLane(Unit u, ResNode node, Building dropoff, bool toNode,
                                        float targetX, float targetZ)
        {
            int gx, gy;
            Map.WorldToCell(targetX, targetZ, out gx, out gy);
            if (u.PathLen > 0 && u.PathVersion == Map.Version && u.PathGoalX == gx && u.PathGoalZ == gy)
                return false;

            WorkerLane lane;
            if (!TryGetWorkerLane(node, dropoff, toNode, out lane)) return false;

            float[] lx = toNode ? lane.ToNodeX : lane.ToDropX;
            float[] lz = toNode ? lane.ToNodeZ : lane.ToDropZ;
            int len = toNode ? lane.ToNodeLen : lane.ToDropLen;

            int join = -1;
            float r2 = WorkerLaneJoinRadius * WorkerLaneJoinRadius;
            for (int k = 0; k < len; k++)
            {
                float dx = lx[k] - u.X;
                float dz = lz[k] - u.Z;
                if (dx * dx + dz * dz > r2) continue;
                if (!Map.LineClear(u.X, u.Z, lx[k], lz[k])) continue;
                join = k;
                break;
            }
            if (join < 0)
            {
                WorkerLaneNoJoin++;
                return false;
            }

            int count = len - join;
            for (int k = 0; k < count; k++)
            {
                u.PathX[k] = lx[join + k];
                u.PathZ[k] = lz[join + k];
            }
            u.PathLen = count;
            u.PathIdx = 0;
            u.PathGoalX = gx;
            u.PathGoalZ = gy;
            u.PathVersion = Map.Version;
            u.PathBlockVersion = Map.PathBlockVersion;
            u.PathBuiltVersion = Map.Version;
            u.DirectOk = false;
            WorkerLaneHits++;
            return true;
        }

        private void UpdateGathering(Unit u, float dt)
        {
            var n = GetEntity(u.TargetId) as ResNode;

            // 目标不是矿 → 可能是农场（派来的农民在这里打工，产粮算在建筑头上）
            if (n == null)
            {
                var farm = GetEntity(u.TargetId) as Building;
                if (farm != null && farm.Type == BuildingType.Farm)
                {
                    UpdateFarming(u, farm, dt);
                    return;
                }
            }

            if (n == null || !n.Alive || n.Amount <= 0f)
            {
                var next = NearestNode(u.CarryKind, u.X, u.Z);
                if (next == null) { u.State = UnitState.Idle; return; }
                u.TargetId = next.Id;
                u.PathFailed = false;
                return;
            }

            float reach = n.Radius + u.Radius + 0.6f;
            if (u.DistTo(n) > reach)
            {
                if (u.PathLen <= 0 || u.PathVersion != Map.Version)
                {
                    var drop = u.LastDropoffId >= 0 ? GetEntity(u.LastDropoffId) as Building : null;
                    if (drop != null && drop.Alive && drop.Team == u.Team)
                        TryApplyWorkerLane(u, n, drop, true, n.X, n.Z);
                }
                StepTowards(u, n.X, n.Z, reach, dt);
                // 连通域否决：当前矿被墙/新建筑封死，换最近的同类可达矿；否则退待命。
                if (u.PathFailed)
                {
                    u.PathFailed = false;
                    var alt = NearestReachableNode(n.Kind, u.X, u.Z, n.Id);
                    if (alt != null)
                    {
                        u.TargetId = alt.Id;
                        WorkerGatherFallbacks++;
                        u.PathLen = 0;
                        u.PathIdx = 0;
                        u.DirectOk = false;
                        u.RepathTimer = 0f;
                        u.StuckTime = 0f;
                        u.StuckTries = 0;
                    }
                    else
                    {
                        u.State = UnitState.Idle;
                        u.TargetId = -1;
                    }
                }
                return;
            }

            // 站到矿面前就面向矿，别再背对着挖。
            FaceTarget(u, n.X, n.Z);

            float rate = Defs.GatherRateFor(n.Kind) * GatherBonus(u.Team, u.X, u.Z);
            // 采集位：超过 3 个农民挤同一格就开始排队，边际递减
            if (n.Gatherers > Defs.NodeGatherSlots)
                rate *= (float)Defs.NodeGatherSlots / n.Gatherers;

            float want = rate * dt;
            float got = Math.Min(want, n.Amount);
            n.Amount -= got;
            u.Carry += got;
            u.CarryKind = n.Kind;

            if (n.Amount <= 0f)
            {
                n.Alive = false;
                n.DiedAt = Time;
                Emit(GameEventType.NodeDepleted, n.X, n.Z, n.Team, (int)n.Kind, 1);
            }

            if (u.Carry >= Defs.CarryCapacity || n.Amount <= 0f)
            {
                u.State = UnitState.Returning;
                u.ReturnDropoffId = -1;
                u.ReturnDropoffVersion = -1;
                u.PathFailed = false;
            }
        }

        /// <summary>
        /// 农民在农场里打工：走到农场边上站住，产粮由建筑统一结算（见 UpdateBuildings）。
        /// 不做"背回来"那套 —— 农场就在家门口，来回一趟没什么意义，只会让手感变钝。
        /// </summary>
        private void UpdateFarming(Unit u, Building farm, float dt)
        {
            if (!farm.Alive)
            {
                u.State = UnitState.Idle;
                u.TargetId = -1;
                return;
            }

            if (!farm.Complete)
            {
                // 农场没盖完就先去盖（顺带把"右键农场"变成"继续施工"的补救入口）
                u.State = UnitState.Building;
                return;
            }

            float reach = farm.Radius + u.Radius + 0.9f;
            if (u.DistTo(farm) > reach) StepTowards(u, farm.X, farm.Z, reach, dt);
            else FaceTarget(u, farm.X, farm.Z);
            // 站住不动就是在干活，产出由建筑的 FarmWorkers 计数决定
        }

        private void UpdateReturning(Unit u, float dt)
        {
            // 交货点：主城或仓库，取最近的那个。最近的那个若被新建筑/围墙封死，
            // 本趟记住可达的备用点（ReturnDropoffId），不要再每 tick 选回死路。
            Building castle = null;
            if (u.ReturnDropoffId >= 0)
            {
                castle = GetEntity(u.ReturnDropoffId) as Building;
                if (castle == null || !castle.Alive || !castle.Complete || castle.Team != u.Team)
                    castle = null;
            }
            if (castle == null)
            {
                // 第一次选交货点就跳过被建筑围死的最近点；否则 A* 只会在墙外反复打转。
                castle = NearestReachableDropoff(u.Team, u.X, u.Z, -1);
                u.ReturnDropoffId = castle != null ? castle.Id : -1;
                u.ReturnDropoffVersion = Map.Version;
            }
            else if (u.ReturnDropoffVersion != Map.Version)
            {
                // 运回途中新建筑落地：货仓可能被封死，只有失效时才重新挑。
                if (!DropoffReachableFrom(u.X, u.Z, castle))
                {
                    castle = NearestReachableDropoff(u.Team, u.X, u.Z, castle.Id);
                    u.ReturnDropoffId = castle != null ? castle.Id : -1;
                }
                u.ReturnDropoffVersion = Map.Version;
            }
            if (castle == null) { u.State = UnitState.Idle; return; }

            float reach = castle.Radius + u.Radius + 1.4f;
            if (u.DistTo(castle) > reach)
            {
                if (u.PathLen <= 0 || u.PathVersion != Map.Version)
                {
                    var node = GetEntity(u.TargetId) as ResNode;
                    if (node != null && node.Alive)
                        TryApplyWorkerLane(u, node, castle, false, castle.X, castle.Z);
                }
                StepTowards(u, castle.X, castle.Z, reach, dt);

                // 最近交货点被围死：换一座真正可达的主城/仓库；一座都没有才退待命。
                // 以前这里固定退回待命，哪怕主城就在旁边可达。
                if (u.PathFailed)
                {
                    u.PathFailed = false;
                    var alt = NearestReachableDropoff(u.Team, u.X, u.Z, castle.Id);
                    if (alt != null)
                    {
                        u.ReturnDropoffId = alt.Id;
                        WorkerDropoffFallbacks++;
                        u.ReturnDropoffVersion = Map.Version;
                        u.PathLen = 0;
                        u.PathIdx = 0;
                        u.DirectOk = false;
                        u.RepathTimer = 0f;
                        return;
                    }
                    u.State = UnitState.Idle;
                    u.TargetId = -1;
                    u.ReturnDropoffId = -1;
                    u.ReturnDropoffVersion = -1;
                }
                return;
            }

            // 走到交货点就面向它（卸货），别对着来路。
            FaceTarget(u, castle.X, castle.Z);

            var p = Players[(int)u.Team];
            int amount = (int)u.Carry;

            // 上限：仓库提高上限；满了就只收得下差额（玩家的农民不会白跑一趟，
            // 但也不会溢出——溢出才是"资源上限"真正要拦的东西）
            int cap = CapFor(u.Team, u.CarryKind);
            int space = Math.Max(0, cap - ResourceOf(p, u.CarryKind));
            int delivered = Math.Min(amount, space);

            // AI 难度（简单 0.8 / 困难 1.3）要真的作用在**到手量**上。
            // 以前只乘进了收入统计：面板写着"收入 ×1.3"，金库一个子儿没多 —— 那是个假设置。
            float scale = IncomeScale[(int)u.Team];
            int gained = delivered;
            if (scale != 1f) gained = (int)Math.Round(delivered * scale);

            if (u.CarryKind == ResType.Gold) p.Gold += gained;
            else if (u.CarryKind == ResType.Wood) p.Wood += gained;
            else p.Stone += gained;

            AddIncome(u.Team, (int)u.CarryKind, delivered);
            Gathered[(int)u.Team] += gained;
            u.Carry = 0f;
            u.LastDropoffId = castle.Id;
            u.ReturnDropoffId = -1;
            u.ReturnDropoffVersion = -1;

            var n = GetEntity(u.TargetId) as ResNode;
            if (n != null && n.Alive && n.Amount > 0f) u.State = UnitState.Gathering;
            else
            {
                var next = NearestNode(u.CarryKind, u.X, u.Z);
                if (next != null) { u.TargetId = next.Id; u.State = UnitState.Gathering; }
                else u.State = UnitState.Idle;
            }
        }

        private void UpdateBuilding(Unit u, float dt)
        {
            var b = GetEntity(u.TargetId) as Building;
            if (b == null || !b.Alive) { u.State = UnitState.Idle; return; }
            if (b.Complete) { u.State = UnitState.Idle; return; }

            float reach = b.Radius + u.Radius + 1.6f;
            if (u.DistTo(b) > reach)
            {
                // 工地中心本身是阻挡格，直接以中心为目标时 LineClear 必然失败，
                // 连走得动的农民也会退成 A*。先试“朝自己这一侧、工地外缘 reach 处”
                // 的直线：能直达就不寻路，绕不过来再回退旧的中心 A*。
                float dx = u.X - b.X, dz = u.Z - b.Z;
                float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                if (dist > 0.001f && dist < DirectSightRange)
                {
                    float stop = Math.Max(0.5f, reach - 0.35f);
                    float ax = b.X + dx / dist * stop;
                    float az = b.Z + dz / dist * stop;
                    if (Map.LineClear(u.X, u.Z, ax, az))
                    {
                        StepTowards(u, ax, az, 0.15f, dt);
                        return;
                    }
                }
                StepTowards(u, b.X, b.Z, reach, dt);
                return;
            }

            FaceTarget(u, b.X, b.Z);

            float before = b.Progress;
            b.SetProgress(b.Progress + dt / Math.Max(1f, b.Def.BuildTime));
            if (before < 1f && b.Progress >= 1f)
            {
                // 科技等级在施工期间也可能被别的同类建筑解锁（升级同类是"按类型"的）。
                // 这座城/兵营放下时是 Lv1，施工期间科技升到 Lv3，完工时必须跟上，
                // 否则玩家看到的就是"一座 Lv3、其它刚建好的还是 Lv1"（2026-12-17 玩家实测）。
                var owner = Players[(int)b.Team];
                int unlocked = Math.Max(1, owner.BuildingLevel[(int)b.Type]);
                if (b.Level < unlocked)
                {
                    b.Level = unlocked;
                    b.MaxHp = b.Def.Hp * (1f + SimTuning.BuildingHpPerLevel * (b.Level - 1));
                }
                b.SetProgress(1f);
                int perLevel = b.Type == BuildingType.Castle ? SimTuning.CastlePopPerLevel : SimTuning.OtherPopPerLevel;
                int extra = perLevel * (b.Level - 1);
                owner.PopCap += b.Def.PopCap + extra;
                Emit(GameEventType.BuildingDone, b.X, b.Z, b.Team);
                u.State = UnitState.Idle;
            }
        }

        /// <summary>
        /// 所有队伍的 Gathering/Building 路径预算一致版本。
        /// 只有旧逻辑本来就要开 A*（DirectOk=false 且请求预算可用）时才复用，并照旧扣一条请求预算；
        /// 这样其他单位的寻路预算竞争不变，用来隔离“预算重分配”与“旧路线本身”的影响。
        /// </summary>
        private bool TryReuseWorkerPathBudgetConsistent(Unit u, float targetX, float targetZ)
        {
            if (!PathReuseEnabled) return false;
            if (u.State != UnitState.Building && u.State != UnitState.Gathering) return false;
            if (u.DirectOk) return false;
            if (u.PathLen <= 0 || u.PathVersion == Map.Version) return false;
            if (_pathBudget <= 0 || _pathNodes <= 0) return false;

            int gx, gy;
            Map.WorldToCell(targetX, targetZ, out gx, out gy);
            if (u.PathGoalX != gx || u.PathGoalZ != gy) return false;
            if (Map.Version - u.PathBuiltVersion >= WorkerLaneRefreshVersions) return false;

            if (u.PathBlockVersion != Map.PathBlockVersion)
            {
                if (!PathStillClear(u)) return false;
                u.PathBlockVersion = Map.PathBlockVersion;
            }

            _pathBudget--;
            u.PathVersion = Map.Version;
            WorkerVersionReuses++;
            if (ProbeWorkerPathReuse) WorkerVersionReusable++;
            return true;
        }

        /// <summary>
        /// 仅 Moving/Returning 且地图变化只是“开路”（PathBlockVersion 未变）时，预算一致地复用旧路；
        /// 仍要求旧逻辑本来就要开 A*：DirectOk=false 且请求预算有货。新增阻挡一律照旧清路。
        /// </summary>
        private bool TryReuseOpenOnlyWorkerPath(Unit u, float targetX, float targetZ)
        {
            if (!PathReuseEnabled) return false;
            if (u.IsMilitary) return false;
            if (u.State != UnitState.Moving && u.State != UnitState.Returning) return false;
            if (u.DirectOk) return false;
            if (u.PathLen <= 0 || u.PathVersion == Map.Version) return false;
            if (u.PathBlockVersion != Map.PathBlockVersion) return false;
            if (_pathBudget <= 0 || _pathNodes <= 0) return false;

            int gx, gy;
            Map.WorldToCell(targetX, targetZ, out gx, out gy);
            if (u.PathGoalX != gx || u.PathGoalZ != gy) return false;
            if (Map.Version - u.PathBuiltVersion >= WorkerLaneRefreshVersions) return false;

            _pathBudget--;
            u.PathVersion = Map.Version;
            WorkerVersionReuses++;
            if (ProbeWorkerPathReuse) WorkerVersionReusable++;
            return true;
        }

        /// <summary>
        /// 朝目标走一步。三层策略（和 AoE / 0 A.D. 的分层是一个思路）：
        /// 1) 看得见目标 → 直走，连路都不用算（农民采集基本都走这条）；
        /// 2) 已有航点（集团走廊烘出来的，或上次 A* 的结果）→ 沿航点走；
        /// 3) 都没有 → 单点 A*，算一次存起来，每 tick 有数量 + 时间双重预算。
        /// </summary>
        private void StepTowards(Unit u, float tx, float tz, float stopRange, float dt)
        {
            float dx = tx - u.X;
            float dz = tz - u.Z;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist <= stopRange || dist < 0.001f) return;

            int gx, gy;
            Map.WorldToCell(tx, tz, out gx, out gy);

            u.RepathTimer -= dt;
            if (u.RepathTimer <= 0f)
            {
                u.RepathTimer = RepathInterval;
                // 已经卡住时不能每 0.25s 又把"直走"打开：目标是同一条直线时，
                // 它会重新选回那条被墙挡住的路线，永远等下一次 1.2s 超时。
                // 让卡住的单位先沿寻路航点走，直到真的移动起来再恢复直走判定。
                if (u.StuckTries == 0)
                    u.DirectOk = dist < DirectSightRange && Map.LineClear(u.X, u.Z, tx, tz);
                if (u.PathGoalX != gx || u.PathGoalZ != gy)
                {
                    // 目标格变了，旧航点作废
                    u.PathLen = 0;
                    u.PathIdx = 0;
                    u.PathGoalX = gx;
                    u.PathGoalZ = gy;
                }
            }

            // 地图变了（有建筑落地 / 拆毁）：旧航点可能穿墙。
            // 军事路径只在新堵路/地形变化时可能失效；拆楼/开路只会增加可通行格，
            // 旧路径不会因此穿墙，所以能跳过整条 PathStillClear 重扫。
            // 所有队伍的 Gathering/Building 可在不超过32版本时预算一致地复用旧路；
            // Moving/Returning 只在开路变化时复用。新增阻挡、超出寿命或预算不足仍照旧清路。
            if (u.PathLen != 0 && u.PathVersion != Map.Version)
            {
                if (u.IsMilitary)
                {
                    if (u.PathBlockVersion == Map.PathBlockVersion)
                    {
                        u.PathVersion = Map.Version;
                        MilitaryVersionReuses++;
                    }
                    else if (PathStillClear(u))
                    {
                        u.PathVersion = Map.Version;
                        u.PathBlockVersion = Map.PathBlockVersion;
                    }
                    else
                    {
                        u.PathLen = 0;
                        u.PathIdx = 0;
                    }
                }
                else
                {
                    if (u.PathLen > 0 && TryReuseWorkerPathBudgetConsistent(u, tx, tz))
                    {
                        // 所有队伍的 Gathering/Building 路径：扣了请求预算后复用。
                    }
                    else if (u.PathLen > 0 && TryReuseOpenOnlyWorkerPath(u, tx, tz))
                    {
                        // Moving/Returning 只有在开路变化时才复用，也扣请求预算。
                    }
                    else
                    {
                        if (u.PathLen >= 0)
                        {
                            WorkerVersionClears++;
                            if (ProbeWorkerPathReuse && PathStillClear(u)) WorkerVersionReusable++;
                        }
                        u.PathLen = 0;
                        u.PathIdx = 0;
                    }
                }
            }

            // 这条目标根本走不到：如果还在 Moving，就退出移动状态，避免永远显示
            // “正在走”却原地不动（多半是阵位被后来落下的建筑封死）。
            if (!u.DirectOk && u.PathLen < 0)
            {
                u.PathLen = 0;
                u.PathIdx = 0;
                u.PathFailed = true;
                if (u.State == UnitState.Moving)
                {
                    u.State = UnitState.Idle;
                    u.TargetId = -1;
                }
                return;
            }

            float dirX = 0f;
            float dirZ = 0f;
            bool haveDir = false;

            if (u.DirectOk)
            {
                dirX = dx / dist;
                dirZ = dz / dist;
                haveDir = true;
            }
            else
            {
                if (u.PathLen == 0)
                {
                    if (u.State == UnitState.Moving && u.PathQueued)
                    {
                        // 已在公平队列里等：不要在列表顺序里每 0.25s 插队重试，等 ProcessPathWaiters 轮到。
                    }
                    else if (!TryBuildPath(u, tx, tz, gx, gy) && u.State == UnitState.Moving)
                    {
                        QueuePathRequest(u);
                    }
                }
                haveDir = FollowPath(u, out dirX, out dirZ);
            }

            if (!haveDir)
            {
                dirX = dx / dist;
                dirZ = dz / dist;
            }

            float step = u.Def.Speed * dt;
            if (step > dist) step = dist;
            float nx = u.X + dirX * step;
            float nz = u.Z + dirZ * step;
            Map.ClampToMap(ref nx, ref nz);

            int ccx, ccy;
            Map.WorldToCell(u.X, u.Z, out ccx, out ccy);
            int ncx, ncy;
            Map.WorldToCell(nx, nz, out ncx, out ncy);

            // 斜向移动也不能切墙角：两个正交相邻格都必须可走。A* / LineClear 已经这么判，
            // 走到这里再补一次，防止单位在拐角/山凹槽处被滑步顶进墙缝。
            bool diagonal = ncx != ccx && ncy != ccy;
            bool blocked = !Map.IsPassable(ncx, ncy)
                           || (diagonal && (!Map.IsPassable(ncx, ccy) || !Map.IsPassable(ccx, ncy)));

            if (blocked)
            {
                // 撞墙：试着只沿 X 或只沿 Z 滑一步，避免卡在墙角永远不动
                // 2026-12-23 路径卡住：滑动必须真的换格。原来正西/正东被挡住时，
                // 第二个分支检查的 (ccx, ncy) 就是当前所在格（永远可走），nx 被扣回 u.X，
                // 位移变成 0，却不进入下面的卡住计数。单位贴着墙“Moving”直到交通侧移。
                bool slideX = ncx != ccx && Map.IsPassable(ncx, ccy);
                bool slideZ = ncy != ccy && Map.IsPassable(ccx, ncy);
                if (slideX) { nz = u.Z; }
                else if (slideZ) { nx = u.X; }
                else
                {
                    u.StuckTime += dt;
                    if (u.StuckTime > StuckRepathDelay)
                    {
                        u.StuckTime = 0f;
                        u.StuckTries++;

                        // 2026-12-12 迷宫/窄口：老实现只会"清路径重算"，
                        // 目标没变、障碍没变 → 算出来还是同一条路，于是原地死循环，
                        // 还每 1.2 秒把整个路径缓存清一次（越卡越慢）。
                        // 现在分三档：
                        //   1~2 次：正常重算（可能是被临时挡住）；
                        //   3~8 次：**侧移一步**换条路线（按 id+次数选方向，确定性）；
                        //   >8 次：放弃，转待命（保留目标点，让玩家/AI 重新下令）。
                        if (u.StuckTries <= 2)
                        {
                            u.PathLen = 0;
                            u.PathIdx = 0;
                            u.DirectOk = false;
                            u.RepathTimer = 0f;
                        }
                        else if (u.StuckTries <= 8)
                        {
                            bool moved = false;
                            for (int k = 0; k < 8; k++)
                            {
                                int ang = ((u.Id + u.StuckTries + k) % 8) * 45;
                                double rad = ang * Math.PI / 180.0;
                                float sx = u.X + (float)Math.Cos(rad) * 0.7f;
                                float sz = u.Z + (float)Math.Sin(rad) * 0.7f;
                                if (Map.NearestPassable(sx, sz, out ncx, out ncy))
                                {
                                    // 侧移必须换一格；NearestPassable 可能退回当前格，
                                    // 那样"移了"等于没移，下一轮继续卡。
                                    if (ncx == ccx && ncy == ccy) continue;
                                    Map.CellToWorld(ncx, ncy, out sx, out sz);
                                    u.X = sx;
                                    u.Z = sz;
                                    moved = true;
                                    break;
                                }
                            }
                            u.PathLen = 0;
                            u.PathIdx = 0;
                            u.DirectOk = false;
                            u.RepathTimer = 0f;
                            if (!moved) u.StuckTries = 9;
                        }
                        else
                        {
                            if (DebugLogStuck)
                            {
                                int sx0, sy0, gx0, gy0;
                                Map.WorldToCell(u.X, u.Z, out sx0, out sy0);
                                Map.WorldToCell(u.GoalX, u.GoalZ, out gx0, out gy0);
                                Console.WriteLine(string.Format(
                                    "[stuck] #{0} at=({1:F1},{2:F1}) goal=({3:F1},{4:F1}) startCell=({5},{6}) goalCell=({7},{8}) terrain={9}/{10} goalPassable={11} lineClear={12} pathLen={13} idx={14} direct={15} tries={16}",
                                    u.Id, u.X, u.Z, u.GoalX, u.GoalZ, sx0, sy0, gx0, gy0,
                                    Map.GetTerrain(sx0, sy0), Map.GetTerrain(gx0, gy0),
                                    Map.IsPassable(gx0, gy0), Map.LineClear(u.X, u.Z, u.GoalX, u.GoalZ),
                                    u.PathLen, u.PathIdx, u.DirectOk, u.StuckTries));
                            }
                            u.State = UnitState.Idle;
                            u.TargetId = -1;
                            u.StuckTries = 0;
                        }
                    }
                    return;
                }
            }

            u.StuckTime = 0f;
            u.StuckTries = 0;
            // 朝向只跟着**真正走出来的位移**走（撞墙滑步后也以最终位移为准），
            // 这样站着被卡住时不会原地乱转。
            float mvx = nx - u.X, mvz = nz - u.Z;
            float mlen = (float)Math.Sqrt(mvx * mvx + mvz * mvz);
            // 2026-12-25：人群里被挤着“挪了不到 1cm”时也按位移方向改 Face，
            // 每拍方向都可能翻，画面就是原地乱转。只有真正走出一步才更新朝向。
            if (mlen > 0.01f)
            {
                u.FaceX = mvx / mlen;
                u.FaceZ = mvz / mlen;
            }
            u.X = nx;
            u.Z = nz;
        }

        /// <summary>检查从当前位置起的剩余航点是否仍然通（只给地图版本变化时用）。</summary>
        private bool PathStillClear(Unit u)
        {
            if (u.PathLen <= 0 || u.PathIdx < 0 || u.PathIdx >= u.PathLen) return false;
            float px = u.X, pz = u.Z;
            for (int k = u.PathIdx; k < u.PathLen; k++)
            {
                if (!Map.LineClear(px, pz, u.PathX[k], u.PathZ[k])) return false;
                px = u.PathX[k];
                pz = u.PathZ[k];
            }
            return true;
        }

        /// <summary>沿着航点走一步的方向；返回 false 表示没有可用的航点。</summary>
        private bool FollowPath(Unit u, out float dirX, out float dirZ)
        {
            dirX = 0f;
            dirZ = 0f;

            while (u.PathLen > 0 && u.PathIdx < u.PathLen)
            {
                float wx = u.PathX[u.PathIdx];
                float wz = u.PathZ[u.PathIdx];
                float ddx = wx - u.X;
                float ddz = wz - u.Z;
                float dd = (float)Math.Sqrt(ddx * ddx + ddz * ddz);
                if (dd < WaypointReach) { u.PathIdx++; continue; }
                dirX = ddx / dd;
                dirZ = ddz / dd;
                return true;
            }

            u.PathLen = 0; // 走完了 / 本来就没有
            u.PathIdx = 0;
            return false;
        }

        /// <summary>单点 A*（带预算）。算不出来记 -1；返回 false 表示预算/节点被别处用完，本次没尝试。</summary>
        private bool TryBuildPath(Unit u, float tx, float tz, int gx, int gy)
        {
            if (_pathBudget <= 0) { PathBudgetBlocked++; PathBudgetBlockedTick++; PathBlockedByType[(int)u.Type]++; return false; }
            if (_pathNodes <= 0) { PathNodeBlocked++; PathNodeBlockedTick++; PathBlockedByType[(int)u.Type]++; return false; }
            _pathBudget--;
            PathBuilds++;
            PathBuildsTick++;
            PathCallsUnit++;
            PathBuildsByType[(int)u.Type]++;
            PathBuildsByState[(int)u.State]++;
            if (u.AttackMove) PathBuildsAttackMove++;
            if (u.Kiting) PathBuildsKiting++;
            int searchesBefore = Paths.Searches;
            int n = Paths.FindPath(u.X, u.Z, tx, tz, u.PathX, u.PathZ, PathService.MaxWaypoints);
            if (Paths.Searches != searchesBefore)
            {
                PathAStarByType[(int)u.Type]++;
                PathAStarByState[(int)u.State]++;
                if (u.AttackMove) PathAStarAttackMove++;
                if (u.Kiting) PathAStarKiting++;
                if (u.State == UnitState.Gathering)
                {
                    Entity target = u.TargetId >= 0 ? GetEntity(u.TargetId) : null;
                    if (target is ResNode) PathAStarGatherNode++;
                    else if (target is Building b && b.Type == BuildingType.Farm) PathAStarGatherFarm++;
                    else PathAStarGatherOther++;
                }
            }
            if (n > 0) PathBuildOk++;
            else if (n == 0) PathBuildZero++;
            else
            {
                PathBuildFail++;
                PathFailByType[(int)u.Type]++;
                PathFailByState[(int)u.State]++;
            }
            _pathNodes -= Paths.LastChargedExpanded;   // 确定的开销计量：原始格缓存命中也按首次展开数扣，行为不变

            u.PathLen = n > 0 ? n : (n < 0 ? -1 : 0);
            // FollowPath 会把 -1 也清成 0，不能等下一 tick 再判断不可达；在这里立刻留事件。
            u.PathFailed = n < 0;
            u.PathIdx = 0;
            u.PathGoalX = gx;
            u.PathGoalZ = gy;
            u.PathVersion = Map.Version;
            u.PathBlockVersion = Map.PathBlockVersion;
            u.PathBuiltVersion = Map.Version;
            return true;
        }

        /// <summary>把暂时拿不到寻路预算的 Moving 单位放进 FIFO；每个单位只占一个位置。</summary>
        private void QueuePathRequest(Unit u)
        {
            if (u.PathQueued) return;
            u.PathQueued = true;
            u.PathQueuedAt = NowTick;
            _pathWaiters.Enqueue(u.Id);
            if (_pathWaiters.Count > PathQueueMax) PathQueueMax = _pathWaiters.Count;
        }

        /// <summary>
        /// 每个 tick 开头先用预算服务等待最久的路径请求。队列里的单位不再在 StepTowards 里
        /// 按单位列表顺序插队重试；这样新来的请求不能一直饿死老请求（FIFO/aging 的最简版）。
        /// </summary>
        private void ProcessPathWaiters()
        {
            while (_pathWaiters.Count > 0)
            {
                if (_pathBudget <= 0 || _pathNodes <= 0) return;
                int id = _pathWaiters.Peek();
                var u = GetEntity(id) as Unit;
                if (u == null || !u.Alive || !u.PathQueued)
                {
                    _pathWaiters.Dequeue();
                    continue;
                }
                if (u.State != UnitState.Moving || u.PathLen != 0 || u.DirectOk)
                {
                    u.PathQueued = false;
                    _pathWaiters.Dequeue();
                    continue;
                }
                int gx, gy;
                Map.WorldToCell(u.GoalX, u.GoalZ, out gx, out gy);
                if (!TryBuildPath(u, u.GoalX, u.GoalZ, gx, gy)) return;
                _pathWaiters.Dequeue();
                u.PathQueued = false;
                int waited = NowTick - u.PathQueuedAt;
                PathQueueServed++;
                PathQueueWaitTicksTotal += waited;
                if (waited > PathQueueWaitTicksMax) PathQueueWaitTicksMax = waited;
            }
        }

        /// <summary>每 tick 单靠"互相挤开"最多移动多少米（0.10 m × 20 Hz ≈ 2 m/s）。</summary>
        private const float MaxSeparationStep = 0.10f;

        private float[] _sepX = new float[512];
        private float[] _sepZ = new float[512];

        /// <summary>
        /// 单位互相挤开。
        ///
        /// 关键：**先把所有推力累加，再统一限制单帧位移**。
        /// 早先是"每对单位直接改坐标"，一堆单位叠在同一个点时，
        /// 每个单位会累加到十几二十次推力，单帧就能被弹飞几十米
        /// （曾经把刚出生的农民弹到地图角落，然后再也回不来）。
        /// </summary>
        private void Separate(float dt)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            int n = Units.Count;
            if (n > _sepX.Length)
            {
                int cap = _sepX.Length;
                while (cap < n) cap *= 2;
                _sepX = new float[cap];
                _sepZ = new float[cap];
            }
            Array.Clear(_sepX, 0, n);
            Array.Clear(_sepZ, 0, n);

            for (int i = 0; i < n; i++)
            {
                var a = Units[i];
                if (!a.Alive) continue;

                // 2026-12-12：只和"半径加起来够得着"的邻居算，不再两两配对。
                // 搜索半径取 a.Radius + 1.0（最大单位半径约 0.46），2 米格子覆盖 3×3 即可。
                float searchR = a.Radius + 1.0f;
                int cx0, cz0, cx1, cz1;
                if (_grid != null)
                    _grid.Range(a.X, a.Z, searchR, out cx0, out cz0, out cx1, out cz1);
                else { cx0 = 0; cz0 = 0; cx1 = -1; cz1 = -1; }

                for (int cz = cz0; cz <= cz1; cz++)
                {
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        int cell = cz * _grid.Cols + cx;
                        int end = _grid.CellEnd(cell);
                        for (int k = _grid.CellStart(cell); k < end; k++)
                        {
                            int j = _grid.ItemAt(k);
                            if (j <= i) continue;      // 每对只处理一次（与旧实现一致）
                            var b = Units[j];
                            if (!b.Alive) continue;
                            if (a.GhostUntil > Time || b.GhostUntil > Time) continue;

                            float dx = b.X - a.X;
                            float dz = b.Z - a.Z;
                            float min = a.Radius + b.Radius;
                            float d2 = dx * dx + dz * dz;
                            if (d2 >= min * min) continue;

                            float d;
                            if (d2 < 1e-8f)
                            {
                                float ang = (float)(((i * 37 + j * 17) % 360) * 0.0174532925);
                                dx = (float)Math.Cos(ang);
                                dz = (float)Math.Sin(ang);
                                d = 0.001f;
                            }
                            else d = (float)Math.Sqrt(d2);

                            float push = (min - d) * 0.5f;

                            // 2026-12-12 拐角/窄口拥堵：同队且在行军的两个人，推挤只算 35%。
                            // 2026-12-16：3v3 的盟友是不同 Team，但共用同一个出口，推挤也按 15% 处理。
                            // 流场/走廊会让全队挤成一条"蚂蚁队列"，全额推挤会把队首顶回去、
                            // 队尾挤成一团（jdxdev 的流场实测也是这个现象）。军令优先，
                            // 允许轻微重叠，换队伍能通过窄口。敌人/站桩单位仍然全额推。
            if (a.State == UnitState.Moving && b.State == UnitState.Moving)
            {
                // 同队/盟友行军都恢复 15% 推挤：玩家不喜欢大军队叠成一团。
                if (IsAlly(a.Team, b.Team)) push *= 0.15f;
            }

                            float ux = dx / d;
                            float uz = dz / d;
                            _sepX[i] -= ux * push;
                            _sepZ[i] -= uz * push;
                            _sepX[j] += ux * push;
                            _sepZ[j] += uz * push;
                        }
                    }
                }
            }

            for (int i = 0; i < n; i++)
            {
                var u = Units[i];
                if (!u.Alive) continue;

                float sx = _sepX[i];
                float sz = _sepZ[i];
                float len = (float)Math.Sqrt(sx * sx + sz * sz);
                if (len > MaxSeparationStep)
                {
                    float k = MaxSeparationStep / len;
                    sx *= k;
                    sz *= k;
                }
                u.X += sx;
                u.Z += sz;

                Map.ClampToMap(ref u.X, ref u.Z);
                int cx, cy;
                Map.WorldToCell(u.X, u.Z, out cx, out cy);
                if (Map.InBounds(cx, cy) && Map.IsPassable(cx, cy)) continue;
                if (Map.NearestPassable(u.X, u.Z, out cx, out cy)) Map.CellToWorld(cx, cy, out u.X, out u.Z);
            }

            MsSeparate = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0
                         / System.Diagnostics.Stopwatch.Frequency;
        }

        /// <summary>
        /// 挨打就还手。
        ///
        /// 原来只有"待命"的单位才会自动索敌（见 UpdateIdle），正在移动的单位被打了会继续
        /// 闷头走到目的地 —— 玩家看到的就是"敌人贴脸、兵在挨打，就是不还手"。
        /// 这里让挨打的作战单位立刻转向攻击者，并记住原来的目的地，打完接着走。
        ///
        /// 限制：只对作战单位生效（农民照旧干活）；攻击者必须在 12 米内，
        /// 免得被地图另一头的塔"隔空激怒"。
        /// </summary>
        private void Retaliate(Entity target, Unit attacker)
        {
            if (attacker == null || !attacker.Alive) return;

            var u = target as Unit;
            if (u == null || !u.Alive || !u.IsMilitary) return;
            if (u.State == UnitState.Attacking) return;                        // 已经在打，不打断
            if (u.DistTo(attacker.X, attacker.Z) > Defs.AggroRange) return;    // 太远，当没看见
            // 2026-12-22：正在攻击移动的部队早已有目标时，不要被旁边刚打一下的单位
            // 反复改 TargetId；目标切换会让 UpdateAttacking 每拍 FaceTarget 面向不同敌人，
            // 画面就是朝向来回跳。只有原目标死亡/丢失才会进入这里。
            if (u.AttackMove && u.TargetId >= 0) return;

            if (u.State == UnitState.Moving)
            {
                // 打完继续去原来的目的地：AttackMove 的收尾逻辑正好就是"回到 Resume"
                u.ResumeX = u.GoalX;
                u.ResumeZ = u.GoalZ;
                u.AttackMove = true;
            }
            else
            {
                u.ResumeX = u.X;
                u.ResumeZ = u.Z;
            }

            u.State = UnitState.Attacking;
            u.TargetId = attacker.Id;
            u.Timer = 0f;   // 立刻还手，别让他白挨一次冷却
            u.Leashed = true;
            u.LeashX = u.X;
            u.LeashZ = u.Z;
        }

        private void Damage(Entity target, float amount, Unit attacker)
        {
            if (!target.Alive) return;

            // 和平期：一滴血都不掉（2026-12-11 玩家要求"前 N 分钟不能交战"）。
            // 放在最前面，连"挨打还手"都不会触发 —— 表现层看到的就是两支军队擦肩而过。
            if (InPeace) return;

            // 表现层（警报/血条闪红）只读这个时间戳，Sim 逻辑不依赖它
            target.LastHurtAt = Time;

            // 单位升级：攻击按等级加成（对全体同类型单位生效）
            if (attacker != null)
            {
                int aLvl = Players[(int)attacker.Team].UnitLevel[(int)attacker.Type];
                amount *= 1f + SimTuning.UnitAttackPerLevel * aLvl;
            }

            // 护甲减免（只有单位有护甲，建筑按全额）
            var tu = target as Unit;
            if (tu != null)
            {
                int tLvl = Players[(int)tu.Team].UnitLevel[(int)tu.Type];
                amount -= tu.Def.Armor + tLvl * SimTuning.UnitArmorPerLevel;
                // 兵种克制（长枪→骑兵、骑兵→弓兵、弓兵→步兵、步兵→长枪，外加打农民加成）
                if (attacker != null) amount *= Defs.Counter(attacker.Type, tu.Type);
            }
            else if (target is Building && attacker != null)
            {
                // 建筑不吃护甲，但吃"兵种打建筑系数"：弓箭和锄头对石墙没用，步兵 1.25 是攻城主力。
                // 见 Defs.DamageVsBuilding —— 没有这一条，7 个弓兵 7 秒就能扒开一段城墙。
                amount *= Defs.DamageVsBuilding(attacker.Type);
            }
            if (amount < 1f) amount = 1f;

            // 0.327：带攻方兵种给表现层选音效（弓手不播刀剑；骑兵带马嘶）；不改变伤害/状态。
            if (attacker != null) Emit(GameEventType.Attack, target.X, target.Z, attacker.Team, (int)attacker.Type);

            // 弓箭手：额外发一个射箭事件，表现层据此画飞行中的箭
            if (attacker != null && attacker.Type == UnitType.Archer)
                EmitArrow(attacker.X, attacker.Z, target, attacker.Team);

            target.Hp -= amount;
            if (target.Hp > 0f)
            {
                Retaliate(target, attacker);
                return;
            }

            target.Hp = 0f;
            target.Alive = false;
            target.DiedAt = Time;
            Remains.Add(target);
            if (target is Unit deadUnit)
                Emit(GameEventType.UnitDied, target.X, target.Z, target.Team, (int)deadUnit.Type, 1);
            else if (target is Building deadBuilding)
                Emit(GameEventType.BuildingDestroyed, target.X, target.Z, target.Team,
                    (int)deadBuilding.Type, deadBuilding.Level);

            var u = target as Unit;
            if (u != null)
            {
                Players[(int)u.Team].Pop -= u.Def.Pop;
                UnitsLost[(int)u.Team]++;
                LostByType[(int)u.Team, (int)u.Type]++;
                if (attacker != null) UnitsKilled[(int)attacker.Team]++;
            }

            var b = target as Building;
            if (b != null)
            {
                // 被拆掉的建筑要把人口上限还回去；以前只有主动拆除（CommandDemolishBuilding）
                // 会减，战斗摧毁不减 → 房子/主城被拆了，玩家还带着幽灵人口继续出兵。
                if (b.Complete && b.Def.PopCap > 0)
                {
                    int perLevel = b.Type == BuildingType.Castle ? SimTuning.CastlePopPerLevel : SimTuning.OtherPopPerLevel;
                    int gain = b.Def.PopCap + perLevel * (b.Level - 1);
                    var owner = Players[(int)b.Team];
                    owner.PopCap = Math.Max(0, owner.PopCap - gain);
                }
                if (attacker != null) BuildingsRazed[(int)attacker.Team]++;
                BuildingFootprint.Bounds(b.Type, b.CellX, b.CellZ, out int dx0, out int dy0, out int dx1, out int dy1);
                for (int y = dy0; y <= dy1; y++)
                    for (int x = dx0; x <= dx1; x++)
                        if (Map.InBounds(x, y)) Map.SetBlocked(x, y, false);
                // 通行性变了，Map.Version 会自动让缓存和所有单位航点失效
            }
        }

        private void Cleanup()
        {
            Units.RemoveAll(IsDeadUnit);
            // 索引里的死建筑也先摘掉；仅靠查询时过滤 Alive 会让索引只增不减。
            for (int i = 0; i < Buildings.Count; i++)
                if (!Buildings[i].Alive) UnindexBuilding(Buildings[i]);
            Buildings.RemoveAll(IsDeadBuilding);
            // 资源点**不删**：采空的矿要留着让 RegenNodes 把它喂回来。
            // 提前删掉的后果是"再生"永远不生效 —— 这个 bug 被 SimBench regen 抓过。
            // 场景里那 12 个点很小，留着不占什么，所有遍历方（渲染/标注/拾取）都已经判断 Alive。
            for (int i = Remains.Count - 1; i >= 0; i--)
            {
                if (Time - Remains[i].DiedAt > DeathLinger) Remains.RemoveAt(i);
            }
        }

        private static bool IsDeadUnit(Unit u) { return !u.Alive; }
        private static bool IsDeadBuilding(Building b) { return !b.Alive; }

        /// <summary>
        /// 胜负判定：**按联盟算**。某个联盟的主城全没了才算输 —— 2v2 里死一个队友不等于输，
        /// 只要同盟还有人站着就继续打（这也是队伍对战和 1v1 最大的规则差别）。
        /// </summary>
        private void CheckVictory()
        {
            if (GameOver) return;

            int[] castles = new int[Teams.MaxSides];
            for (int i = 0; i < Buildings.Count; i++)
            {
                var b = Buildings[i];
                if (!b.Alive || b.Type != BuildingType.Castle) continue;
                if (!IsActive(b.Team)) continue;
                int side = Alliance[(int)b.Team];
                if (side >= 0 && side < Teams.MaxSides) castles[side]++;
            }

            int aliveSides = 0, onlySide = -1;
            for (int s = 0; s < Teams.MaxSides; s++)
                if (castles[s] > 0) { aliveSides++; onlySide = s; }

            if (aliveSides == 0)
            {
                ClearAllAttackSustained();
                GameOver = true;
                Winner = Team.Player;
                return;
            }  // 同归于尽算平
            if (aliveSides == 1)
            {
                ClearAllAttackSustained();
                GameOver = true;
                Winner = FirstOf(onlySide);
                return;
            }

            // 玩家的 0 号方出局就结束本局（三方里另外两家谁赢，按剩余主城数结算）。
            // 这是为单机玩家设计的胜负节奏；AI-vs-AI 多模式探针也按同样规则。
            if (castles[0] == 0)
            {
                int winSide = 1;
                for (int s = 2; s < Teams.MaxSides; s++)
                    if (castles[s] > castles[winSide]) winSide = s;
                ClearAllAttackSustained();
                GameOver = true;
                Winner = FirstOf(winSide);
            }
        }

        /// <summary>某个联盟里第一个参战的玩家（用来填 Winner 字段）。</summary>
        private Team FirstOf(int alliance)
        {
            for (int i = 0; i < PlayerCount; i++)
                if (Alliance[i] == alliance) return (Team)i;
            return Team.Player;
        }

        public int CountUnits(Team team, UnitType type)
        {
            CallsCountUnits++;
            int c = 0;
            for (int i = 0; i < Units.Count; i++)
                if (Units[i].Alive && Units[i].Team == team && Units[i].Type == type) c++;
            return c;
        }

        /// <summary>
        /// 索引与 Buildings 是否逐项一致（顺序也算）：只在探针里调用，不参与每 tick 逻辑。
        /// 顺序必须一致，因为 NearestCastle / NearestDropoff 用严格小于比较距离，平局取列表里先出现的。
        /// </summary>
        public bool ValidateBuildingIndex(out string error)
        {
            error = null;

            for (int type = 0; type < BuildingTypeCount; type++)
            {
                for (int team = 0; team < Teams.MaxSlots; team++)
                {
                    var actual = _buildingsByTypeTeam[type, team];
                    int k = 0;
                    for (int bi = 0; bi < Buildings.Count; bi++)
                    {
                        var b = Buildings[bi];
                        if (b.Type != (BuildingType)type || (int)b.Team != team) continue;
                        if (k >= actual.Count || !ReferenceEquals(actual[k], b))
                        {
                            error = "类型 " + (BuildingType)type + " / 槽 " + team + " 的第 " + k
                                    + " 项不一致（Buildings 数量 " + Buildings.Count
                                    + "，索引数量 " + actual.Count + "）";
                            return false;
                        }
                        k++;
                    }
                    if (k != actual.Count)
                    {
                        error = "类型 " + (BuildingType)type + " / 槽 " + team + " 多出 " + (actual.Count - k) + " 项";
                        return false;
                    }
                }
            }

            int castleIndex = 0;
            for (int bi = 0; bi < Buildings.Count; bi++)
            {
                var b = Buildings[bi];
                if (b.Type != BuildingType.Castle) continue;
                if (castleIndex >= _castles.Count || !ReferenceEquals(_castles[castleIndex], b))
                {
                    error = "主城索引的第 " + castleIndex + " 项不一致";
                    return false;
                }
                castleIndex++;
            }
            if (castleIndex != _castles.Count)
            {
                error = "主城索引多出 " + (_castles.Count - castleIndex) + " 项";
                return false;
            }

            for (int team = 0; team < Teams.MaxSlots; team++)
            {
                var actual = _dropoffsByTeam[team];
                int k = 0;
                for (int bi = 0; bi < Buildings.Count; bi++)
                {
                    var b = Buildings[bi];
                    if ((int)b.Team != team) continue;
                    if (b.Type != BuildingType.Castle && b.Type != BuildingType.Warehouse) continue;
                    if (k >= actual.Count || !ReferenceEquals(actual[k], b))
                    {
                        error = "交货点索引 / 槽 " + team + " 的第 " + k + " 项不一致";
                        return false;
                    }
                    k++;
                }
                if (k != actual.Count)
                {
                    error = "交货点索引 / 槽 " + team + " 多出 " + (actual.Count - k) + " 项";
                    return false;
                }
            }

            return true;
        }

        public int CountBuildings(Team team, BuildingType type)
        {
            CallsCountBuildings++;
            int c = 0;
            var list = _buildingsByTypeTeam[(int)type, (int)team];
            for (int i = 0; i < list.Count; i++)
                if (list[i].Alive) c++;
            return c;
        }
    }
}
