using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    public enum GameEventType
    {
        Attack = 0,
        UnitDied = 1,
        BuildingDone = 2,
        UnitTrained = 3,
        BuildingDestroyed = 4,
        Upgrade = 5,
        /// <summary>弓箭手/箭塔射了一箭。纯表现用：伤害早就结算完了，这个事件只为了让箭飞出去。</summary>
        ArrowShot = 6,
        /// <summary>资源点被采空（表现层据此播"资源消失"过渡，不需要等再生）。</summary>
        NodeDepleted = 7,
    }

    /// <summary>给表现层（音效/粒子）消费的轻量事件，结构体，不产生 GC。</summary>
    public struct GameEvent
    {
        public GameEventType Type;
        public float X;
        public float Z;
        public Team Team;

        /// <summary>射箭的起点（只有 ArrowShot 用）。X/Z 记的是落点。</summary>
        public float FromX;
        public float FromZ;

        /// <summary>
        /// 事件里带的"是什么"：Attack / UnitTrained / UnitDied 是 (int)UnitType，
        /// BuildingDestroyed 是 (int)BuildingType，NodeDepleted 是 (int)ResType。
        /// ArrowShot 里 -1 = 弓箭手、BuildingType.Tower = 箭塔；
        /// 表现层靠它选模型/箭的起点高度/音效，不用再回头查实体（实体已经被 Cleanup 删了）。
        /// </summary>
        public int Kind;
        /// <summary>建筑等级（UnitDied 不用）。</summary>
        public int Level;
    }

    public abstract class Entity
    {
        public int Id = -1;
        public Team Team;
        public float X;
        public float Z;
        public float PrevX;
        public float PrevZ;
        public float Hp;
        public float MaxHp;
        public float Radius;
        public bool Alive = true;

        /// <summary>
        /// 最后一次被击中的游戏时间（秒）。表现层靠它做"基地被攻击"警报，
        /// 不用额外维护事件队列，也不用关心是箭塔还是骑兵打的。
        /// </summary>
        public float LastHurtAt = -999f;
        /// <summary>
        /// 死亡/被采空/被拆除的时间（秒）。-1 = 还活着。
        /// 实体本体仍会从 Units/Buildings 里移除，但 World.Remains 会留它一小段时间给表现层播过渡。
        /// </summary>
        public float DiedAt = -1f;

        public virtual bool IsBuilding { get { return false; } }

        public float DistTo(Entity other)
        {
            float dx = other.X - X;
            float dz = other.Z - Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public float DistTo(float x, float z)
        {
            float dx = x - X;
            float dz = z - Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }

    public sealed class Unit : Entity
    {
        public UnitType Type;
        public UnitState State = UnitState.Idle;
        public UnitDef Def;

        // 当前要去的地方（世界坐标），移动逻辑只认这个
        public float GoalX;
        public float GoalZ;
        public float StopRange;

        // 目标实体（攻击/采集/建造对象）
        public int TargetId = -1;

        public float Timer;        // 攻击冷却 / 采集计时
        public float Carry;        // 身上携带的资源
        public ResType CarryKind;

        public float RetargetTimer;
        public float RepathTimer;
        public float StuckTime;
        /// <summary>连续多少秒“状态是 Moving，但实际位置没前进”。地形卡住由 StuckTime 负责；
        /// 这里专门抓单位互相挤住的交通堵塞（拐角/山凹口常见）。</summary>
        public float NoProgressTime;
        public float NetRefX, NetRefZ, NetRefAt;
        /// <summary>临时忽略单位间推挤到这个世界时间，让堵死的单位能从人堆里穿出去。</summary>
        public float GhostUntil;
        /// <summary>本轮连续不动时已经做过几次侧移，防止在死角里无限瞬移。</summary>
        public int NoProgressTries;
        /// <summary>
        /// 朝向（单位向量，X/Z）。由模拟层写入，渲染层只读。
        /// 以前渲染层拿 Prev→Now 的位置差算朝向，于是"站着打架"时朝向冻结在最后移动方向，
        /// 两个兵会背对背砍；农民站着采集时也对着空气。现在打架/采集/施工/走路的方向都算进这里。
        /// </summary>
        public float FaceX;
        public float FaceZ = 1f;
        /// <summary>连续卡住的次数（2026-12-12）：到阈值就侧移换路，再不行就放弃转待命。</summary>
        public int StuckTries;
        public bool DirectOk = true;

        // 攻击移动：打完继续走向原目标
        public bool AttackMove;
        public float ResumeX;
        public float ResumeZ;

        // 2026-12-24 全军进攻：
        //   AssaultTargetId = 集团目标点落在一座敌建筑上时，到达阵位后要继续打的建筑；
        //   其余几个字段记住“上一次集团命令的目标点/是否攻击移动”，让重复的同目标命令
        //   不重排阵型、不清航点，已经移动/交战的单位因此不会回退或翻转朝向。
        public int AssaultTargetId = -1;
        public bool HasGroupOrder;
        public float LastGroupX;
        public float LastGroupZ;
        public bool LastGroupAttackMove;

        /// <summary>农民上一次交货的建筑 Id；用于把 Gathering 的起点接到共享路线。</summary>
        public int LastDropoffId = -1;
        /// <summary>这一趟“运回”已经选定的交货点；最近点被墙围死时改用它，避免每 tick 重新选回不可达点。</summary>
        public int ReturnDropoffId = -1;
        /// <summary>选交货点时的地图版本；新建筑/拆墙后重验它是否仍可达。</summary>
        public int ReturnDropoffVersion = -1;
        /// <summary>StepTowards 触发了“连通域拒绝”；由 Gathering/Returning 的消费者处理一次备选目标。</summary>
        public bool PathFailed;

        // 2026-12-23：远程风筝。攻击中的弓兵被近战贴脸时，临时后退但保留目标与状态。
        public bool Kiting;
        public float KiteX, KiteZ;
        public int KiteTargetId = -1;
        public float KiteRepath;
        public int KiteSide;
        public float KiteSideUntil;
        // 2026-12-25 P3：退出风筝后的短保持/重新进入迟滞，避免刚退完就立刻前压或反复切状态。
        public float KiteHoldUntil;
        public float KiteReenterAt;
        /// <summary>本次 Kiting 里第一次“看不到近战威胁”的时间；连续 0.4s 无威胁就提前退出。</summary>
        public float KiteNoThreatSince = -1f;
        // 2026-12-25 P3：集团 OrderId 让同一次集团命令的远程单位聚成风筝阵型；
        // 槽位编号在重算间保留，减少换位交叉。分组/方向/槽位由 World 的 tick 级 pass 计算。
        public int OrderId;
        public int KiteSlot = -1;
        public bool KiteGroupManaged;
        public bool KiteGroupThreat;
        public bool KiteGroupHasSlot;

        /// <summary>
        /// 这一次交战是"被动卷入"还是"玩家点名"。被动的只许追 LeashRange 就走回去，
        /// 否则一个小兵能被弓兵钓着跑遍全图；玩家点名的（Leashed=false）不管多远都追。
        /// 起点必须单独存：Resume 是"打完回哪"，两者语义不同（曾经混用，导致下令攻击当场放弃）。
        /// </summary>
        public bool Leashed;
        public float LeashX;
        public float LeashZ;

        /// <summary>
        /// 航点（世界坐标的拐点，已经由 PathService 拉直过）。
        /// PathLen：0 = 还没算，-1 = 走不到，&gt;0 = 拐点数量。
        /// </summary>
        public readonly float[] PathX = new float[PathService.MaxWaypoints];
        public readonly float[] PathZ = new float[PathService.MaxWaypoints];
        public int PathLen;
        public int PathIdx;
        public int PathGoalX = -1;
        public int PathGoalZ = -1;

        /// <summary>这条航点是按哪一版地图算的。地图/建筑一变就作废，不用谁记得清缓存。</summary>
        public int PathVersion;
        /// <summary>写这条航点时的“只增不减路障版本”；军队仅在出现新堵路时才需要重验旧路径。</summary>
        public int PathBlockVersion;
        /// <summary>最近一次真正算出这条航点时的 Map.Version；复用旧路不会刷新它。</summary>
        public int PathBuiltVersion;

        // 2026-12-24 路径请求公平队列：PathLen=0 又拿不到每 tick 预算时进入 FIFO；
        // 队列里的单位不再在 StepTowards 里每 0.25s 重试，等轮到时一次性算。
        public bool PathQueued;
        public int PathQueuedAt;

        public bool IsMilitary { get { return Type != UnitType.Peasant; } }
    }

    public sealed class Building : Entity
    {
        public BuildingType Type;
        public BuildingDef Def;

        /// <summary>0 = 刚放下，1 = 建成。</summary>
        public float Progress;

        public readonly List<UnitType> Queue = new List<UnitType>(4);
        public float QueueTimer;

        public int CellX;
        public int CellZ;

        /// <summary>建筑等级 1~3，花资源升级，不加时代。</summary>
        public int Level = 1;

        /// <summary>正在这座农场里打工的农民数（每 0.2 秒刷新一次），只有农场会用。</summary>
        public int FarmWorkers;

        public bool Complete { get { return Progress >= 1f; } }

        public override bool IsBuilding { get { return true; } }

        public void SetProgress(float p)
        {
            Progress = Math.Min(1f, Math.Max(0f, p));
            // 施工中的建筑血量按比例上涨，建好就是满血。
            Hp = MaxHp * (0.2f + 0.8f * Progress);
        }
    }

    public sealed class ResNode : Entity
    {
        public ResType Kind;
        public float Amount;
        public float MaxAmount;
        /// <summary>当前有几个农民在采这一格（每 0.2 秒刷新），用于边际递减。</summary>
        public int Gatherers;
    }
}
