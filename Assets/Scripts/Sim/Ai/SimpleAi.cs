using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    public enum AiPhase { Production = 0, Development = 1, Assault = 2 }

    /// <summary>
    /// 三阶段 AI（生产 → 发展 → 进攻）+ 防守响应。
    ///
    /// 设计要点（不是写死的 if 链，而是"先算态势，再分层决策"）：
    ///   1. 每 0.5 秒拍一张态势快照（Situation），后面所有决策都读它，避免重复遍历世界；
    ///   2. 决策顺序按"紧迫程度"：防守 > 经济 > 生产 > 军事；
    ///   3. 防守分三档（守军够 / 局部回援 / 全军回援），参考 RTS AI 常用的"相对兵力"分档；
    ///   4. 进攻不看固定数量，看"火力优势比"（Churchill 的 RTS AI 论文里指出火力优势与胜率强相关）；
    ///   5. 兵种配比按对手构成反制（长枪打骑兵、骑兵打弓兵、弓兵打长枪）。
    /// </summary>
    public sealed class SimpleAi
    {
        // ---------------- 可调参数 ----------------

        public int DesiredPeasants = 10;
        public int DesiredArmy = 14;

        /// <summary>
        /// 农民目标随时间抬头：每 <see cref="PeasantRampSeconds"/> 秒 +1，直到 <see cref="PeasantTargetCap"/>。
        /// 这三个数由性格决定（激进 8→16 / 均衡 10→22 / 龟缩 12→24）。
        ///
        /// 为什么要按时间抬：前期每个农民 40 食物，一口气铺开会把出兵的粮吃掉；
        /// 但一局打到 10 分钟，18 个农民的采集量已经撑不起 40 个兵 —— 收入必须跟着时间涨。
        /// </summary>
        public float PeasantRampSeconds = 45f;
        public int PeasantTargetCap = 22;

        /// <summary>第一次发起进攻的时间（秒），-1 = 还没打过。测试用来比较三种性格的节奏。</summary>
        public float FirstPushAt = -1f;

        /// <summary>发起过几次进攻（诊断用：激进性格"打完一波就没劲了"时看这个）。</summary>
        public int PushCount;

        /// <summary>想要几座箭塔（0 = 这个性格不立塔）。</summary>
        public int TowerTarget = 1;

        /// <summary>正在攒钱/攒粮准备升级（这段时间不造农民、不造兵）。</summary>
        private bool SavingForUpgrade(World w) { return w != null && w.Time < _upgradeSaveEnd; }

        private float _upgradeSaveEnd = -1f;
        private float _upgradeRetryAt;

        /// <summary>侦察间隔（秒）。激进侦察勤，龟缩基本不看。</summary>
        public float ScoutInterval = 45f;

        /// <summary>军队目标到这个数就要第二座兵营（激进更早）。</summary>
        public int BarracksTwoAtArmy = 14;

        /// <summary>低于这个兵力不主动进攻，先在家里集结。</summary>
        public int MinArmyToPush = 8;

        /// <summary>
        /// 这一局该养多少兵 = **人口上限扣掉农民之后的空间**，上限 <see cref="MaxArmyTarget"/>。
        ///
        /// 早先写死 14，玩家会看到"军队永远停在 14"；后来改成"人口能装多少就多少"，
        /// 但硬上限是 24 —— 于是**到后期资源堆成山、军队却停在 24**（玩家实测："后期不把资源变成兵力"）。
        /// 现在上限 40，并且加了一道**时间闸门**：开局不许一口气冲满（那会把经济砸死），
        /// 每 15 秒放开 1 个位置，10 分钟自然长到 40。
        /// </summary>
        public int ArmyTargetFor(World w)
        {
            if (w == null) return DesiredArmy;

            var p = w.Players[(int)Team];
            int peasants = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (u.Alive && u.Team == Team && u.Type == UnitType.Peasant) peasants++;
            }

            int room = p.PopCap - peasants;               // 剩下还能站多少个兵
            int gate = 6 + (int)(w.Time / 15f);           // 每 15 秒放开 1 个：2 分钟 14、5 分钟 26、8 分钟 38
            int target = Math.Min(room, gate);

            // 自定义开局给了大量资源时，资源堆在库里花不出去（玩家 2026-12-16：
            // 3v3 的 AI 各带 9k 金木食，600 秒仍只有 43 个兵、7k 库存）。
            // 金木食都超过 4000 时视为“资源过剩”：不再按时间闸门/60 兵上限卡，
            // 把人口装满；人口不够就由 HouseTargetFor 继续要房。标准局资源通常
            // 低于这个阈值，因此不会改变普通 1v1 的节奏。阈值以下仍保持原上限。
            if (IsSurplusRich(w))
            {
                target = room;
                return Math.Max(4, target);
            }
            return Math.Clamp(target, 4, MaxArmyTarget);
        }

        /// <summary>自定义/长局资源过剩判定：金木食同时 ≥4000。只在制定生产目标时读取，不改收入。</summary>
        private bool IsSurplusRich(World w)
        {
            var p = w.Players[(int)Team];
            return p.Gold >= 4000f && p.Wood >= 4000f && p.Food >= 4000f;
        }

        /// <summary>
        /// 农民该有多少：10 → 18，每 75 秒放一个。
        /// 农民是所有收入的唯一来源，10 个农民的采集量撑不起 30+ 的军队。
        ///
        /// 注意这里**不能**因为"粮食少"就把目标压回 10：农民正是产粮的人，
        /// 停掉农民＝停掉唯一的收入增长，AI 会锁死在"10 农民 / 4 农场 / 20 个兵"的低水平
        /// （实测 600 秒就卡在那条线上）。粮荒时只把节奏放慢到"一次再多一个"。
        /// </summary>
        public int PeasantTargetFor(World w)
        {
            if (w == null) return DesiredPeasants;

            int target = DesiredPeasants + (int)(w.Time / Math.Max(10f, PeasantRampSeconds));
            target = Math.Min(target, PeasantTargetCap);

            var p = w.Players[(int)Team];
            int have = s_Peasants(w);

            // 留 6 个人口给军队，别把人口全铺成农民
            target = Math.Min(target, Math.Max(6, p.PopCap - 6));

            if (p.Food < 60) target = Math.Min(target, have + 1);
            return Math.Max(target, 0);
        }

        private int s_Peasants(World w)
        {
            int n = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (u.Alive && u.Team == Team && u.Type == UnitType.Peasant) n++;
            }
            return n;
        }

        /// <summary>农场目标：农民越多越需要粮。6 座封顶（每座 60 木，再多就没木头盖房/兵营了）。</summary>
        private int FarmTargetFor(World w)
        {
            int peasants = PeasantTargetFor(w);
            if (peasants >= 16) return 6;
            if (peasants >= 13) return 5;
            return 4;
        }

        /// <summary>
        /// 该有几座房：把"农民目标 + 军队目标 + 2 个训练余量"装进去。
        /// 主城和它的升级也提供人口，所以先把自己那座房的人口减出去，再算还差几座。
        /// </summary>
        public int HouseTargetFor(World w)
        {
            if (w == null) return 0;

            int wantPop = PeasantTargetFor(w) + ArmyTargetFor(w) + 2;
            var p = w.Players[(int)Team];
            int houses = s_Houses(w);
            int castlePop = p.PopCap - 10 * houses;     // 主城 + 主城升级给的人口
            if (castlePop < 0) castlePop = 0;

            int need = wantPop - castlePop;
            if (need <= 0) return 0;
            return Math.Min(MaxHousesFor(w), (need + 9) / 10);
        }

        private int s_Houses(World w)
        {
            int n = 0;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Alive && b.Team == Team && b.Complete && b.Type == BuildingType.House) n++;
            }
            return n;
        }

        /// <summary>
        /// 军队目标的硬上限。
        ///
        /// 2026-12-12 从 40 提到 60：玩家开了 20 分钟和平期之后发现"AI 后期军队涨得很慢"，
        /// 探针实测（`SimBench peace 20`）是军队卡在 40、金库贴着 1000 上限、金收入 200+/分
        /// —— 不是采不到，是**花不出去**。上限 40 是给 60 人口的旧地图定的；
        /// 现在主城 25 + 5 座房 50 = 85 人口，22 个农民 + 60 兵刚好放得下。
        /// </summary>
        public const int MaxArmyTarget = 60;

        /// <summary>农民目标的绝对上限（任何性格都不会超过它）。</summary>
        public const int MaxPeasantTarget = 24;

        /// <summary>房屋上限：一座 +10 人口，主城 15，全场 60。</summary>
        private const int MaxHouses = 5;
        /// <summary>资源过剩时允许把人口/兵营扩到自定义大图能承受的规模；标准局不会走到这里。</summary>
        private const int RichMaxHouses = 20;

        private int MaxHousesFor(World w)
        {
            return IsSurplusRich(w) ? RichMaxHouses : MaxHouses;
        }

        /// <summary>兵营上限。</summary>
        public const int MaxBarracks = 3;

        /// <summary>
        /// 本局实际允许建几座兵营。默认 **2**，这是量出来的，不是拍的：
        ///
        /// `SimBench grow` 把上限分别设成 1 / 2 / 3 跑 600 秒 ——
        ///   1 座：军队 20，金库每秒进 5.9（353/分）却花不出去，因为一座兵营 14 秒才出一个兵；
        ///   2 座：军队 40（撞人口上限），资源正好花光；
        ///   3 座：和 2 座完全一样 —— 第三座 150 木是纯浪费，因为下一个瓶颈变成了粮食和木头。
        ///
        /// 所以"多盖兵营"只在**你攒着金花不出去、队列永远满**的时候有意义；
        /// 资源本来就吃紧时，多一座只是把买兵的木头变成了空转的产能。
        /// </summary>
        public int BarracksCap = 2;

        /// <summary>
        /// 兵种升到 Lv2 之前，至少要有多少个这种兵（见 <see cref="PickUpgradeTarget"/> 的算法）。
        ///
        /// 10 是"100 金换全队 +20% 攻击 +1 甲"的回本线，但 AI 的兵种是分散造的：
        /// 2026-12-07 实测，一局里步兵 22、弓兵 12、长枪 6、骑兵 0 —— 单兵种 ≥10 只有两个能升，
        /// 长枪永远卡在 6 上不去。降到 6 让"第三种兵"也能升，代价是早一点花掉 200 金。
        /// </summary>
        public int UpgradeMinCount = 6;

        /// <summary>火力优势比：我方总血量 / 敌方总血量 达到多少才推。</summary>
        public float PushAdvantage = 1.25f;

        /// <summary>
        /// 只守不出（2026-12-11 加，给新手教程用）：仍然造兵、升级、防守，但**不主动推出去**。
        /// 教程前 5 步都在教"造房子/农场/兵营"，新玩家还没出兵，AI 的 8 个兵就已经到了 —— 那次反馈之后加的。
        /// 正式对局永远是 false，`Tutorial` 在第 8 步把它放开。
        /// </summary>
        public bool HoldAttacks;

        /// <summary>家里这个半径内出现敌人就算"被骚扰"。</summary>
        public float DefenseRadius = 22f;

        /// <summary>局部防守时，离基地多远的部队会被叫回来。</summary>
        public float RecallRadius = 34f;

        // ---------------- 运行时状态 ----------------

        private float _thinkTimer;
        private float _rebalanceTimer;
        private float _pushCooldown;
        /// <summary>防守模式：0 = 没在防守，1 = 缩回主城，2 = 追出去打。</summary>
        private int _defendMode;
        /// <summary>当前模式还要保持多久（秒）。防止比值在门槛附近抖动导致整队来回翻。</summary>
        private float _defendHold;
        private int _defendTargetId = -1;

        /// <summary>已经下过防守令的兵：同一个兵不重复下令，否则路径每拍被重置（`_sentHome` 那次的老坑）。</summary>
        private readonly HashSet<int> _defendOrdered = new HashSet<int>();
        /// <summary>还有几秒才重新下一次防守令（3 秒一次，见 Defend 里的说明）。</summary>
        private float _defendReissue = 3f;
        private readonly List<int> _defendIds = new List<int>(32);

        /// <summary>低于它才缩回主城。</summary>
        private const float HoldRatio = 0.9f;
        /// <summary>高于它才追出去（0.9～1.35 之间保持上一拍的选择，这就是死区）。</summary>
        private const float ChaseRatio = 1.35f;
        private const float DefendHoldSeconds = 3f;

        private bool _pushing;
        private bool _allIn;

        // 兵种计划：两个主力，30 秒刷新一次（避免在几个兵种之间来回跳）
        private UnitType _planPrimary = UnitType.Soldier;
        private UnitType _planSecondary = UnitType.Archer;
        private float _planTimer;        private float _pushStrengthAtStart;

        /// <summary>
        /// 进攻时钟：兵攒够了却一直不打的时间（秒）。
        /// 双方兵力接近时火力比永远到不了 PushAdvantage，没有这个计时器就会无限僵持。
        /// </summary>
        private float _waitingToPush;

        /// <summary>本次进攻已经持续多久（秒），用来定期"再催一次"攻击移动。</summary>
        private float _pushElapsed;

        // 侦察：派一个兵去对方基地附近看兵种构成
        private float _scoutTimer;
        private int _scoutUnitId = -1;
        /// <summary>派出去过几次侦察兵（诊断用：一直是 0 说明卡在"兵太少"或没找到目标）。</summary>
        public int ScoutDispatches;
        /// <summary>派出去的侦察兵是不是已经阵亡（面板区分"没派"和"死了"）。</summary>
        private bool _scoutLost;
        private readonly EnemyIntel _intel = new EnemyIntel();

        public bool HasScouted { get { return _intel.IsFresh(0f, float.MaxValue) && _intel.Total > 0; } }
        public int KnownEnemyCavalry { get { return _intel.Cavalry; } }
        public int KnownEnemyArchers { get { return _intel.Archers; } }
        public int KnownEnemySoldiers { get { return _intel.Soldiers; } }
        public int KnownEnemySpears { get { return _intel.Spears; } }

        /// <summary>性格抽签结果（0 = 随机）。由 Game 层从设置里传进来。</summary>
        private readonly int _persona;

        /// <summary>persona：0 = 随机（按主城坐标抽签），1 = 激进，2 = 均衡，3 = 龟缩。</summary>
        public SimpleAi(Team team, int persona = 0)
        {
            Team = team;
            _persona = persona;
        }

        public Team Team;

        /// <summary>
        /// 开局定下的"性格"，整局不变。
        ///
        /// 参考星际 AIUR：它在开局从几种 mood 里选一种并坚持到底，
        /// 这样 AI 既有可读的策略倾向，又不会每一秒都改主意。
        /// Civ 的 agenda 也是同一个思路——让玩家能"读出"对手想干什么。
        /// </summary>
        public enum Posture
        {
            Rush = 0,      // 激进：早出兵、低门槛进攻、农民少一点
            Balanced = 1,  // 均衡
            Turtle = 2,    // 龟缩：多农民、多塔、攒够优势才打
        }

        public Posture Stance { get; private set; }
        public string StanceName
        {
            get
            {
                switch (Stance)
                {
                    case Posture.Rush: return "激进";
                    case Posture.Turtle: return "龟缩";
                    default: return "均衡";
                }
            }
        }

        private bool _postureChosen;

        /// <summary>
        /// 用主城坐标做种子：确定（同样开局永远同样性格，测试可复现），
        /// 但两个阵营主城位置不同，所以性格大概率不一样。
        /// </summary>
        private void ChoosePosture(World w)
        {
            _postureChosen = true;

            // 设置里指定了性格就用它（1 = 激进 … 3 = 龟缩），0 = 随机
            if (_persona > 0)
            {
                Stance = (Posture)Math.Clamp(_persona - 1, 0, 2);
                ApplyStance();
                return;
            }

            var castle = w.NearestCastle(Team, 0f, 0f);
            if (castle == null) return;

            int seed = (int)(castle.X * 31f) ^ (int)(castle.Z * 17f);
            int pick = Math.Abs(seed) % 3;
            Stance = (Posture)pick;
            ApplyStance();
        }

        /// <summary>
        /// 把当前 <see cref="Stance"/> 的参数写进各字段。
        /// 单拆出来是为了测试能强制指定性格（`SimpleAi.ForceStance`），不用去猜种子。
        ///
        /// 2026-12-03：五个"策略旋钮"改成 **参数面板的基准值 × 性格系数**。
        /// 以前这里是三张写死的数字表，面板里加多少项都改不动 AI —— 那等于没法定制。
        /// 系数选得让默认值正好还原原来的表（8×0.625=5、22×16/22=16 …），
        /// 所以不改参数时三种性格的行为和以前一模一样。
        /// </summary>
        private void ApplyStance()
        {
            // 性格系数
            float armyF, advF, capF, towerF, scoutF;
            OpeningSpec spec;

            switch (Stance)
            {
                case Posture.Rush:
                    // 抢节奏：农民少、出兵早、门槛低、一座塔都不修
                    DesiredPeasants = 8;
                    PeasantRampSeconds = 75f;
                    BarracksTwoAtArmy = 10;
                    DefenseRadius = 18f;
                    RecallRadius = 28f;
                    armyF = 5f / 8f; advF = 0.80f; capF = 16f / 22f; towerF = 0f; scoutF = 30f / 45f;
                    // `SimBench search 1` 搜出来的（评分 1407 → 1431）
                    // 按"被动对手"搜出来的。也拿 rush 对手搜过一遍，激进本来就扛得住（它自己就是 rush），
                    // 换了反而掉 8% 经济 —— 见 README「用会打的对手再搜一遍」。
                    spec = new OpeningSpec { Peasants = 7, BarracksAt = 60f, Farms = 3, Soldiers = 6, Peasants2 = 10 };
                    break;

                case Posture.Turtle:
                    // 攒优势：农民最多、三座塔、要 45% 火力优势才出门、被人摸了叫回更多兵
                    DesiredPeasants = 12;
                    PeasantRampSeconds = 40f;
                    BarracksTwoAtArmy = 18;
                    DefenseRadius = 26f;
                    RecallRadius = 42f;
                    armyF = 11f / 8f; advF = 1.16f; capF = 24f / 22f; towerF = 3f; scoutF = 60f / 45f;
                    // `SimBench search 3` 搜出来的（评分 1557 → 1706）
                    // `SimBench search 3 rush`：抗 rush 版（场 2 / 兵 6）
                    spec = new OpeningSpec { Peasants = 12, BarracksAt = 30f, Farms = 4, Soldiers = 6, Peasants2 = 20 };
                    break;

                default:
                    DesiredPeasants = 10;
                    PeasantRampSeconds = 45f;
                    BarracksTwoAtArmy = 14;
                    DefenseRadius = 22f;
                    RecallRadius = 34f;
                    armyF = 1f; advF = 1f; capF = 1f; towerF = 1f; scoutF = 1f;
                    // `SimBench search 2` 搜出来的（评分 1905 → 2003）
                    // 按"被动对手"搜出来的。rush 对手下最好的一套也只有 716 分（照样输），
                    // 而且农 10 比农 9 还差 13% —— 说明**开局不是抗 rush 的杠杆**，别在这里加参数。
                    spec = new OpeningSpec { Peasants = 12, BarracksAt = 60f, Farms = 2, Soldiers = 4, Peasants2 = 16 };
                    break;
            }

            SetOpening(spec);
            if (Stance == Posture.Balanced) SetOpeningSteps(BalancedSteps);   // 序列版（见 BalancedSteps）
            ApplyHealPolicy();

            MinArmyToPush = Math.Max(1, (int)Math.Round(SimTuning.AiMinArmyToPush * armyF));
            PushAdvantage = Math.Max(0.5f, SimTuning.AiPushAdvantage * advF);
            PeasantTargetCap = Math.Max(DesiredPeasants,
                                        (int)Math.Round(SimTuning.AiPeasantTargetCap * capF));
            TowerTarget = Math.Max(0, (int)Math.Round(SimTuning.AiTowerTarget * towerF));
            ScoutInterval = Math.Max(20f, SimTuning.AiScoutInterval * scoutF);
        }

        /// <summary>一句话人设（AI 情报面板第一行）。</summary>
        public string StanceMotto
        {
            get
            {
                switch (Stance)
                {
                    case Posture.Rush: return "抢节奏：少农民、早出兵、不修塔";
                    case Posture.Turtle: return "攒优势：多农民、三座塔、晚出兵";
                    default: return "均衡：按对手配比打，不冒进";
                }
            }
        }

        // ==================== 治疗方式 → 打法 ====================
        //
        // 三种治疗方式改的不只是"能不能回血"，而是**换命的代价**，所以 AI 的取舍必须跟着变：
        //
        //   0 关闭：残血是**永久**的。撤回来的兵再也回不到满血，只能当守军。
        //           → 更早撤（50%）、不再分兵骚扰（分出去的小队永远补不回来）、
        //             进攻门槛抬高（没有修复能力，就打不起消耗战）。
        //   1 主城光环（默认）：回血免费，贴着家门口可以反复消耗。
        //           → 35% 才撤，骚扰可用，门槛不变；集结点挪进治疗半径（不然"待命"的兵永远回不满）。
        //   2 花资源换血：每次回血都是**真金白银**（花费 = 失去血量比例 × 兵种成本）。
        //           → 40% 撤，而且要**按兵种算**够不够付：骑兵 60 金贵、弓兵 0 金便宜。
        //             进攻门槛略抬，别用残兵去换命。

        /// <summary>残血多少就撤回（按治疗方式变）。</summary>
        private float _woundThreshold = 0.35f;

        /// <summary>这种治疗方式下还值不值得分兵骚扰。</summary>
        public bool AllowHarass = true;

        /// <summary>集结点离主城多远。治疗开着时要挪进 9 米的治疗圈。</summary>
        public float RallyDistance = 10f;

        private void ApplyHealPolicy()
        {
            switch (SimTuning.HealMode)
            {
                case 0:
                    _woundThreshold = 0.50f;
                    AllowHarass = false;
                    RallyDistance = 10f;
                    PushAdvantage *= 1.10f;
                    break;

                case 2:
                    _woundThreshold = 0.40f;
                    AllowHarass = true;
                    RallyDistance = 6f;
                    PushAdvantage *= 1.05f;
                    break;

                default:
                    _woundThreshold = 0.35f;
                    AllowHarass = true;
                    RallyDistance = 6f;
                    break;
            }
        }

        /// <summary>测试/调试用：强制指定性格（跳过"按主城坐标抽签"）。</summary>
        public void ForceStance(Posture stance)
        {
            Stance = stance;
            _postureChosen = true;
            ApplyStance();
        }

        /// <summary>这个性格的具体数字（AI 情报面板第二行）。用整数百分比，避免小数点跟着系统语言变。</summary>
        public string StanceDetail
        {
            get
            {
                return "农民 " + DesiredPeasants + "→" + PeasantTargetCap
                     + "　进攻 " + MinArmyToPush + " 兵 / 优势 " + (int)(PushAdvantage * 100f) + "%"
                     + "　箭塔 " + TowerTarget + "　侦察 " + (int)ScoutInterval + " 秒";
            }
        }

        public AiPhase Phase = AiPhase.Production;

        public void Tick(World w, float dt)
        {
            if (!_postureChosen) ChoosePosture(w);

            _pushCooldown -= dt;

            _planTimer -= dt;
            if (_planTimer <= 0f)
            {
                _planTimer = 30f;
                BuildPlan(w, w.Time);
            }

            // 采集改派走独立节奏（3 秒），不受决策节拍影响
            _rebalanceTimer -= dt;
            if (_rebalanceTimer <= 0f)
            {
                _rebalanceTimer = 3f;
                RebalanceGatherers(w);
            }

            _thinkTimer -= dt;
            if (_thinkTimer > 0f) return;
            _thinkTimer = 0.5f;

            var s = Situation.Capture(w, Team, DefenseRadius, RallyDistance);
            if (s.Castle == null) return;

            UpdatePhase(s);
            UpdateScouting(w, s);

            if (Defend(w, s)) { TicksDefend++; return; }   // 家里有事，优先处理

            // 开局表优先：这一拍它下了单，经济/生产就让开。
            // 它没事干（等资源、或者表已经走完）时仍然走自适应逻辑，所以不会卡死。
            bool openingBusy = false;
            if (OpeningActive(w))
            {
                openingBusy = StepOpening(w, s);
                if (openingBusy) TicksOpening++;
            }

            // 经济和生产每拍最多做一件，避免同一帧大量下单；
            // 但军事层不能被它们挡住 —— 早先是 Production 返回 true 就 return，
            // 结果 AI 只要还能训练就一直训练，永远不进攻。
            if (!openingBusy)
            {
                if (Economy(w, s)) TicksEconomy++;
                else if (Production(w, s)) TicksProduction++;
            }

            TicksMilitary++;
            Military(w, s);
        }

        // 决策分布统计：用来查"AI 为什么不进攻"，比猜快得多
        public int TicksDefend, TicksEconomy, TicksProduction, TicksMilitary, TicksOpening;

        /// <summary>
        /// 给界面看的只读快照（AI 情报面板用）。不影响任何决策，
        /// 只是把私有状态抄成一份值类型，免得界面反射或改可见性。
        /// </summary>
        public struct Snapshot
        {
            public string Stance;
            /// <summary>一句话人设（"抢节奏：少农民、早出兵、不修塔"）。</summary>
            public string StanceMotto;
            /// <summary>性格的具体数字（农民 8→16 / 进攻 5 兵 / 优势 100% / 箭塔 0）。</summary>
            public string StanceDetail;
            public string PhaseName;
            public bool Pushing;
            public float WaitToPush;
            public int Peasants, Army;
            /// <summary>当前的目标军队规模（跟着人口上限变），界面显示"军队 12 / 18"用的是它。</summary>
            public int ArmyTarget;
            public int Barracks, Houses, Farms, Towers;
            public int TicksDefend, TicksEconomy, TicksProduction, TicksMilitary;
            public string Plan;
            public bool Scouted;
            /// <summary>已经走出去的兵（离自家主城 &gt; 24 米）。</summary>
            public int Attackers;
            /// <summary>还守在家的兵。</summary>
            public int AtHome;
            /// <summary>侦察兵状态：0 = 没派，1 = 在外面，2 = 阵亡了。</summary>
            public int ScoutState;
            /// <summary>侦察兵离自家主城的距离（米）；没派或阵亡时 = -1。</summary>
            public float ScoutDist;
            public int KnownCavalry, KnownArchers;
            /// <summary>看到过的步兵 / 长枪兵（以前面板只写骑兵和弓兵，另外两种直接被忽略了）。</summary>
            public int KnownSoldiers, KnownSpears;
            /// <summary>看到过的敌军总数（按兵种上界相加，不是精确同时数）。</summary>
            public int KnownTotal;
            /// <summary>情报有多旧（秒）。-1 = 还没看到过。超过 90 秒就不再影响兵种选择。</summary>
            public float IntelAge;
            public float DistToEnemy;
            public bool AllIn;
        }

        public Snapshot Capture(World w)
        {
            var s = new Snapshot();
            s.Stance = StanceName;
            s.StanceMotto = StanceMotto;
            s.StanceDetail = StanceDetail;
            s.PhaseName = Phase == AiPhase.Production ? "生产" : Phase == AiPhase.Development ? "发展" : "进攻";
            s.Pushing = _pushing;
            s.AllIn = _allIn;
            s.WaitToPush = _waitingToPush;
            s.Plan = PlanText();
            s.Scouted = HasScouted;
            s.KnownCavalry = KnownEnemyCavalry;
            s.KnownArchers = KnownEnemyArchers;
            s.KnownSoldiers = KnownEnemySoldiers;
            s.KnownSpears = KnownEnemySpears;
            s.KnownTotal = s.KnownCavalry + s.KnownArchers + s.KnownSoldiers + s.KnownSpears;
            s.IntelAge = w != null && _intel.Total > 0 ? w.Time - _intel.LastSeenTime : -1f;
            s.TicksDefend = TicksDefend;
            s.TicksEconomy = TicksEconomy;
            s.TicksProduction = TicksProduction;
            s.TicksMilitary = TicksMilitary;
            s.ArmyTarget = ArmyTargetFor(w);

            if (w != null)
            {
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (!b.Alive || b.Team != Team || !b.Complete) continue;
                    if (b.Type == BuildingType.Barracks) s.Barracks++;
                    else if (b.Type == BuildingType.House) s.Houses++;
                    else if (b.Type == BuildingType.Farm) s.Farms++;
                    else if (b.Type == BuildingType.Tower) s.Towers++;
                }

                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != Team) continue;
                    if (u.Type == UnitType.Peasant) s.Peasants++;
                    else s.Army++;
                }

                var mine = w.NearestCastle(Team, 0f, 0f);
                var foe = NearestFoeCastle(w);
                s.DistToEnemy = (mine != null && foe != null) ? mine.DistTo(foe.X, foe.Z) : -1f;

                // "在不在路上、几个人"：面板要写清楚，不能只说"正在进攻"
                if (mine != null)
                {
                    for (int i = 0; i < w.Units.Count; i++)
                    {
                        var u = w.Units[i];
                        // 面板上的"军队 N/M"只数这一位 AI 自己的兵，前线/在家也要同口径；
                        // 用 IsAlly 会把玩家的部队写成这个 AI 的前线（玩家 2026-12-16 截图中的 368 兵）。
                        if (!u.Alive || u.Team != Team || !u.IsMilitary) continue;
                        if (u.DistTo(mine.X, mine.Z) > 24f) s.Attackers++;
                        else s.AtHome++;
                    }
                }

                s.ScoutState = _scoutUnitId >= 0 ? 1 : (_scoutLost ? 2 : 0);
                s.ScoutDist = -1f;
                if (_scoutUnitId >= 0 && mine != null)
                {
                    var sc = w.GetEntity(_scoutUnitId) as Unit;
                    if (sc != null && sc.Alive) s.ScoutDist = sc.DistTo(mine.X, mine.Z);
                }
            }

            return s;
        }

        /// <summary>测试/调试用：直接把一次观测喂给情报（不经过侦察兵，省得等它走过去）。</summary>
        public void DebugObserve(World w, float x, float z, float radius, int selfId = -1)
        {
            if (w == null) return;
            _intel.Observe(w, PrimaryFoe(w), x, z, radius, w.Time, selfId);
        }

        /// <summary>测试/调试用：清空已看到的情报（等同"新派一次侦察"）。</summary>
        public void DebugClearIntel() { _intel.Reset(); }

        /// <summary>给测试用的一行诊断：军队在哪、有没有在打、等了多久。</summary>
        public string Diag(World w)
        {
            var castle = NearestFoeCastle(w);
            int mil = 0;
            float cx = 0f, cz = 0f;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || !u.IsMilitary) continue;
                mil++;
                cx += u.X;
                cz += u.Z;
            }
            if (mil > 0) { cx /= mil; cz /= mil; }

            float dist = -1f;
            if (castle != null && mil > 0)
            {
                float dx = castle.X - cx, dz = castle.Z - cz;
                dist = (float)Math.Sqrt(dx * dx + dz * dz);
            }

            return "pushing=" + _pushing + " 军队=" + mil + " 距敌城=" + dist.ToString("F0")
                   + "m 等待=" + _waitingToPush.ToString("F0") + "s";
        }

        private void UpdatePhase(Situation s)
        {
            if (s.TotalMilitary >= DesiredArmy) Phase = AiPhase.Assault;
            else if (s.Barracks > 0 && s.Peasants >= 6) Phase = AiPhase.Development;
            else Phase = AiPhase.Production;
        }

        // ==================== 侦察 ====================

        /// <summary>
        /// 每 45 秒派一个兵去对方基地附近转一圈。侦察兵视野内的敌人会被记进 EnemyIntel，
        /// 之后的兵种选择就按"看到的构成"来，而不是全知全能。
        /// 侦察兵死了情报就断了，只能等下一轮。
        /// </summary>
        private void UpdateScouting(World w, Situation s)
        {
            // 持续观测：侦察兵活着就一直更新它视野里的情报
            if (_scoutUnitId >= 0)
            {
                var scout = w.GetEntity(_scoutUnitId) as Unit;
                if (scout == null || !scout.Alive)
                {
                    _scoutUnitId = -1;
                    _scoutLost = true;     // 面板要能区分"没派过"和"派出去了但死了"
                }
                else
                {
                    // 侦察兵视野比普通单位大一点：它的任务就是看。
                    // 传 selfId：正在打它的敌人也要算"看到"（见 EnemyIntel 的注释）。
                    _intel.Observe(w, PrimaryFoe(w), scout.X, scout.Z, 18f, w.Time, scout.Id);
                }
            }

            _scoutTimer -= 0.5f;
            if (_scoutTimer > 0f) return;

            // 条件不满足时 10 秒后再看，而不是直接推到下一个侦察间隔：
            // 以前一挡就是整整 45~60 秒，而 AI 前 6 分钟兵力在 2~3 之间反复，
            // 每次都恰好踩不到"≥4"那个点 —— 整局都是"还没派出侦察兵"。
            if (s.TotalMilitary < 2) { _scoutTimer = 10f; return; }   // 兵太少，先别分兵
            if (_scoutUnitId >= 0) { _scoutTimer = 10f; return; }     // 上一个还在外面

            var enemyCastle = NearestFoeCastle(w);
            var scoutUnit = enemyCastle != null ? PickScout(w) : null;
            if (scoutUnit == null) { _scoutTimer = 10f; return; }

            _scoutTimer = Math.Max(20f, ScoutInterval);

            _scoutUnitId = scoutUnit.Id;
            _scoutLost = false;
            ScoutDispatches++;

            // 注意：**不要**在这里清空情报。清了就会出现"侦察兵一出门，面板从
            // '已看到 8 兵'变成'还没看到'"的错觉（玩家反馈的正是这个）。
            // 旧情报会不会误导决策？不会 —— BuildPlan 只认 90 秒内的情报，
            // 面板上也会标出"多少秒前看到的"。

            w.CommandMove(new List<int>(1) { scoutUnit.Id },
                enemyCastle.X + 10f, enemyCastle.Z + 10f);
        }

        /// <summary>优先派骑兵（跑得快），没有就派一个步兵。</summary>
        private Unit PickScout(World w)
        {
            Unit soldier = null;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || !u.IsMilitary) continue;
                if (u.Type == UnitType.Cavalry) return u;
                if (soldier == null && u.Type == UnitType.Soldier) soldier = u;
            }
            return soldier;
        }

        /// <summary>
        /// 侦察到的敌方构成。
        ///
        /// 两个坑（玩家在面板上直接看出来了）：
        ///   1. 原来每次观测都**整个覆盖**：侦察兵先在对方基地看到 6 个兵，回程路上又只看到 2 个，
        ///      面板就变成"骑兵 1 弓兵 1" —— 前面看到的大部队凭空消失了。现在按兵种取"单次最多看到过几个"。
        ///   2. 原来只数 18 米内的兵：正在和它交战的单位（隔着 20 米放箭的弓兵、塔）不算"看到"。
        ///      现在凡是把它当目标的敌人，无论距离都记进情报。
        /// </summary>
        private sealed class EnemyIntel
        {
            public int Soldiers, Archers, Spears, Cavalry;
            public float LastSeenTime = -9999f;

            public int Total { get { return Soldiers + Archers + Spears + Cavalry; } }

            public bool IsFresh(float now, float window)
            {
                return now - LastSeenTime <= window;
            }

            /// <summary>新派一次侦察：把上一轮的情报清掉，避免"上一局的印象"一直压着兵种选择。</summary>
            public void Reset()
            {
                Soldiers = Archers = Spears = Cavalry = 0;
                LastSeenTime = -9999f;
            }

            public void Observe(World w, Team foe, float x, float z, float radius, float now, int selfId = -1)
            {
                float r2 = radius * radius;
                int s = 0, a = 0, p = 0, c = 0;

                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != foe) continue;
                    // 农民不是战斗力：以前 switch 的 default 分支把它算成"步兵"，
                    // 于是"看到 5 个步兵"里混着 3 个农民，兵种反制被带偏
                    if (!u.IsMilitary) continue;

                    float dx = u.X - x;
                    float dz = u.Z - z;
                    bool inRange = dx * dx + dz * dz <= r2;
                    // 正在打侦察兵的单位，哪怕站在视野边缘外也算"看到了"（弓兵/箭塔就是靠这个漏掉的）
                    bool engaged = selfId >= 0 && u.TargetId == selfId;
                    if (!inRange && !engaged) continue;

                    switch (u.Type)
                    {
                        case UnitType.Archer: a++; break;
                        case UnitType.Spearman: p++; break;
                        case UnitType.Cavalry: c++; break;
                        default: s++; break;
                    }
                }

                if (s + a + p + c == 0) return;   // 什么都没看到，保留旧情报

                // 取并集的上界：后一次只看到零星几个，不能把先看到的大部队抹掉
                if (s > Soldiers) Soldiers = s;
                if (a > Archers) Archers = a;
                if (p > Spears) Spears = p;
                if (c > Cavalry) Cavalry = c;
                LastSeenTime = now;
            }
        }

        // ==================== 防守 ====================

        /// <summary>
        /// 三档防守：守军本来就够 → 不管；守军能打平 → 只叫回附近的；
        /// 守军打不过 → 全军回援。返回 true 表示本 tick 的军事动作已被防守占用。
        /// </summary>
        private bool Defend(World w, Situation s)
        {
            if (s.HomeIntruders == 0)
            {
                // 敌人清空了先在家收拢几秒再出去，别刚打完转头就跑空家门
                if (_defendMode != 0) _pushCooldown = Math.Max(_pushCooldown, 5f);
                _defendTargetId = -1;
                _defendMode = 0;
                _defendOrdered.Clear();
                return false;
            }

            Entity threat = s.NearestIntruder;
            if (threat == null) return false;

            // 塔在射程内就是实打实的战力 —— 但只在"入侵者真的站在塔下"时折算。
            // 之前把塔无条件算进 HomeStrength，AI 觉得到处都守得住、更懒得进攻，
            // 整局打成僵局（已撤回）；这里是"这一座塔确实在打他"，性质不同。
            float home = s.HomeStrength;
            if (TowerCovering(Team, threat.X, threat.Z, w)) home += Situation.TowerStrength * 0.5f;

            float ratio = home / Math.Max(1f, s.IntruderStrength);

            // ---- 模式迟滞：跨过门槛才换，换完至少保持 3 秒 ----
            //
            // 2026-12-05 修"回防时反复移动"：以前判据是 ratio ≥ 1 追、< 1 缩，
            // 而守军血量会随回防部队到位/被打而上下浮动，比值在 1.0 附近来回穿越，
            // 于是整队每 0.5 秒掉一次头（复现：12 个兵 120 秒折返 147 次、走了 218 米）。
            _defendHold -= 0.5f;
            int want = _defendMode;
            if (want == 0) want = ratio < HoldRatio ? 1 : 2;
            else if (_defendHold <= 0f)
            {
                if (ratio >= ChaseRatio) want = 2;
                else if (ratio < HoldRatio) want = 1;
            }
            if (want != _defendMode)
            {
                _defendMode = want;
                _defendHold = DefendHoldSeconds;
                _defendOrdered.Clear();
            }

            // 追的时候换目标要重新点名；缩的时候不换 —— 回防部队已经在路上，别反复重置路径
            if (_defendMode == 2 && threat.Id != _defendTargetId)
            {
                _defendTargetId = threat.Id;
                _defendOrdered.Clear();
            }
            _defendTargetId = threat.Id;

            bool chase = _defendMode == 2;

            // 重下令节流：**每 3 秒**把"已下令"名单清一次。
            // 为什么还要重下：只下一次的话，兵一旦在途中被地形/友军挡住就永远停在那儿
            // （2026-12-07 复现：12 个回防兵里有 8 个停在 73 米处不动）。
            // 3 秒是折中：原来是每 0.5 秒重下（还叠加了"追/缩"整队翻转，实测折返 147 次）。
            _defendReissue -= 0.5f;
            if (_defendReissue <= 0f)
            {
                _defendReissue = 3f;
                _defendOrdered.Clear();
            }

            // 追：只动防守半径内的兵，外围部队不打断（原来这里 recallRadius=0 时过滤条件恒假，
            //     等于全军被叫回来打那个兵 —— 注释写"别打断外围部队"，代码做的是相反的事）。
            // 缩：全军回援，一个兵只下一次令。
            float radius = chase ? DefenseRadius * 1.2f : float.MaxValue;

            _defendIds.Clear();
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || !u.IsMilitary) continue;
                if (IsScout(u)) continue;
                if (_defendOrdered.Contains(u.Id)) continue;
                if (radius < float.MaxValue && u.DistTo(s.Castle.X, s.Castle.Z) > radius) continue;
                _defendIds.Add(u.Id);
            }

            if (_defendIds.Count > 0)
            {
                // 打不过的时候**不要追出去**：缩回主城，靠治疗光环和集中兵力让对方走进来打。
                // 打得过才追，那时候追是为了歼灭，不是为了换命。
                if (chase) w.CommandAttack(_defendIds, threat.Id);
                else w.CommandMove(_defendIds, s.Castle.X, s.Castle.Z);
                // 撤退用纯移动、不用 attack-move：attack-move 会一路停下来打路过的农民，
                // 12 个兵能被打散在半路上（2026-12-07 复现：7/12 卡在 64 米处交战不回防）。

                for (int i = 0; i < _defendIds.Count; i++) _defendOrdered.Add(_defendIds[i]);
            }

            _pushing = false;   // 回援期间放弃进攻姿态
            if (_defendMode == 1) _pushCooldown = Math.Max(_pushCooldown, 10f);
            return true;
        }

        // ==================== 经济 ====================

        /// <summary>返回 true 表示本 tick 已经下过单。</summary>
        private bool Economy(World w, Situation s)
        {
            var p = w.Players[(int)Team];

            // 食物堆着没用、金又卡住 → 卖粮换金（市场泄压，对应 AoE 的市场）
            // 阈值从 260 提到 420：农民吃食物，粮仓里留厚一点，别卖了粮造不起农民。
            if (p.Gold < 120 && p.Food > 420)
            {
                if (w.SellFood(Team, Math.Min(p.Food - 400, 200))) return true;
            }

            // 接下来最想盖的东西要先攒木头，否则永远被 60/50 的小单吃掉：
            //   没兵营 → 留 200（兵营 150 + 余量）
            //   要第二座兵营 → 留 220
            //   要立塔（龟缩性格）→ 留 140，且房子/农场都得等它付完
            // 实测：不攒的时候整局只有 1 座兵营，龟缩性格一座塔都立不起来。
            int reserve = 60;
            if (s.Barracks == 0) reserve = 200;
            // 龟缩性格的塔要排在房子前面：它的"人设"就是家门口一排塔，
            // 否则农民越铺越多、房子永远没盖完，一座塔都立不起来（实测 3 座 → 1 座）。
            else if (TowerTarget >= 2 && s.Towers < TowerTarget) reserve = 140;
            else if (s.Houses < HouseTargetFor(w)) reserve = 60;   // 房子优先：为兵营/塔卡住房是亏的
            else if (s.Barracks < 2 && ArmyTargetFor(w) >= BarracksTwoAtArmy) reserve = 220;
            else if (s.Towers < TowerTarget) reserve = 140;

            // 龟缩性格还要额外给塔留出 100 木：它的塔和房子抢同一片林地，
            // 房子 50 木一张，很容易在塔面前把木头吃干净（实测一座塔都立不起来）。
            int woodPad = (TowerTarget >= 2 && s.Towers < TowerTarget) ? 100 : 0;

            // 食物紧张 → 补农场。上限按农民数量走（最多 6 座）：粮是硬瓶颈，
            // 而农场本身要吃 60 木，所以到封顶就停，留木头给房屋和兵营。
            //
            // **饿肚子时农场要插队**：上面那段 reserve 在"要给第二座兵营攒 220 木"时会压到 220，
            // 于是农场（60 木）要等到木头 ≥ 280 才盖得起来 —— 实测激进性格前 3 分钟 0 座农场、
            // 库存食 10、每分钟产粮 0，第一波兵送完就再也造不出兵（玩家反馈"第一轮之后没再战之力"）。
            // 粮食见底时把门槛降回 60 木，先有粮再谈兵营。
            //
            // 但**只在"没有塔要攒"的时候**插队：龟缩/均衡的塔是它们的人设（`SimBench stances` 按塔数验收），
            // 让农场抢塔的木头会把"龟缩 3 座塔"打回 2 座。
            bool towerPending = TowerTarget > 0 && s.Towers < TowerTarget;
            bool foodStarved = p.Food < 100 && s.Farms < FarmTargetFor(w) && !towerPending;
            int farmReserve = foodStarved ? 60 : reserve;
            if (p.Food < 300 && s.Farms < FarmTargetFor(w) && p.Wood >= farmReserve + 60 + woodPad)
            {
                if (TryBuild(w, BuildingType.Farm)) return true;
            }

            // 人口装不下"农民目标 + 军队目标" → 盖房。
            //
            // 这是"后期不把资源变成兵力"的根因之一：老逻辑只在"人口快满了"时补**一座**，
            // 军队目标被人口上限卡死，AI 就永远停在 24 个兵。现在按目标算缺口。
            int wantHouses = HouseTargetFor(w);
            if (s.Houses < wantHouses && p.Wood >= reserve + woodPad)
            {
                if (TryBuild(w, BuildingType.House)) return true;
            }

            // 农民：先保底 6 个（经济崩了满盘皆输），再按时间表往 22/24 走
            //
            // 但如果手上正好够买一次升级，就先别造农民：农民 40 食、升级 40 食，
            // 两边抢同一口粮，抢输了升级就永远攒不出来（实测 600 秒全 Lv1）。
            int wantPeasants = PeasantTargetFor(w);
            if (s.Peasants < 6 && wantPeasants < 6) wantPeasants = 6;

            bool upgradeReady = SavingForUpgrade(w);
            if (!upgradeReady && s.TotalMilitary >= 8)
            {
                var up = PickUpgradeTarget(w);
                if (up != UnitType.Peasant)
                {
                    int lv = p.UnitLevel[(int)up];
                    upgradeReady = p.Gold >= Defs.UnitUpgradeGold(lv) && p.Food >= Defs.UnitUpgradeFood(lv);
                }
            }

            if (!upgradeReady && s.Peasants < wantPeasants
                && w.CanAfford(Team, UnitType.Peasant) && w.HasPopRoom(Team, UnitType.Peasant))
            {
                if (w.CommandTrain(s.Castle.Id, UnitType.Peasant)) return true;
            }

            return false;
        }

        // ==================== 生产 ====================

        private bool Production(World w, Situation s)
        {
            var p = w.Players[(int)Team];
            int armyGoal = ArmyTargetFor(w);

            if (s.Barracks == 0 && p.Wood >= 150)
            {
                if (TryBuild(w, BuildingType.Barracks)) return true;
            }

            // 多兵营：一座兵营一次只训练一个兵，40 个兵根本排不过来。
            // 按时间/军队规模放开（军队目标已经到 16/30 就该有第二、第三座）。
            int wantBarracks = WantBarracks(w, s.TotalMilitary);
            if (s.Barracks > 0 && s.Barracks < wantBarracks && p.Wood >= 150)
            {
                if (TryBuild(w, BuildingType.Barracks)) return true;
            }

            // 有石头就立塔（防守资源，不需要就不采）。
            // 但**必须先有兵营、而且木头要留出余量**：塔和兵营都吃木头，
            // 实测 AI 会拿着刚好 100 的木头连续立塔，木头永远到不了兵营需要的 150，
            // 4 分钟一个兵都没有（scout 测试就是这么红的）。
            // 立塔：一根 100 木 + 60 石。木头门槛原来是 200，实测**永远达不到**
            // （房子/农场/兵营把木头吃干），所以龟缩性格一座塔都没立起来过。
            // 兵营已经有一座之后，留在手里的 140 木足够付塔钱 + 余量。
            if (s.Towers < TowerTarget && s.Barracks > 0 && p.Stone >= 60 && p.Wood >= 100)
            {
                if (TryBuild(w, BuildingType.Tower)) return true;
            }

            // 升级：先攒、再升，最后才造兵。
            //
            // 为什么必须"停一停产"：AI 的金收入（约 200/分）低于两座兵营的消耗（约 340/分），
            // 金库长期只有 0~40，而一次升级要 80 —— 只要不停产就永远攒不出来。
            // 实测（`SimBench grow`）改之前整局四个兵种全是 Lv1，玩家在面板里一眼就看出来了。
            //
            // 只在"兵已经够用"（目标的 3/5）时才攒，早期不会为了升级断兵。
            // ---- 升级：攒一次、升一次 ----
            //
            // AI 的经济是"吃满"的（金收入 ≈ 两座兵营的消耗），不主动攒就永远差那 80 金 40 食 ——
            // 实测整局四个兵种全是 Lv1。所以这里做一件很像人的事：
            // 兵够用（目标的 3/5）就**停 30 秒生产**，把钱粮攒够，升完再继续打。
            if (w.Time < _upgradeSaveEnd)
            {
                var saving = PickUpgradeTarget(w);
                if (saving == UnitType.Peasant)
                {
                    _upgradeSaveEnd = -1f;      // 都升完了（AI 只升到 Lv2），别再攒
                }
                else
                {
                    int lvSave = p.UnitLevel[(int)saving];
                    if (p.Gold >= Defs.UnitUpgradeGold(lvSave) && p.Food >= Defs.UnitUpgradeFood(lvSave))
                    {
                        if (w.CommandUpgradeUnit(Team, saving))
                        {
                            _upgradeSaveEnd = -1f;
                            return true;
                        }
                    }
                    return false;              // 还在攒，这一拍不下兵单
                }
            }

            if (s.TotalMilitary >= 8)
            {
                var t = PickUpgradeTarget(w);
                if (t != UnitType.Peasant)
                {
                    int lv = p.UnitLevel[(int)t];
                    int goldNeed = Defs.UnitUpgradeGold(lv);
                    int foodNeed = Defs.UnitUpgradeFood(lv);

                    if (p.Gold >= goldNeed && p.Food >= foodNeed)
                    {
                        if (w.CommandUpgradeUnit(Team, t)) return true;
                    }
                    else if (w.Time >= _upgradeRetryAt
                             && s.TotalMilitary >= Math.Max(8, armyGoal * 3 / 5)
                             && goldNeed - p.Gold <= 130 && foodNeed - p.Food <= 90)
                    {
                        // 差得不多 → 开始攒；差太多就是现在不该升，等下一轮
                        _upgradeSaveEnd = w.Time + 30f;
                        _upgradeRetryAt = w.Time + 150f;
                        return false;
                    }
                }
            }

            // 训练：扫**所有**兵营，挑队列最短的那座下单。
            // 原来只用"离主城最近的那一座"，2 号营建好了也是摆设，产能白加。
            //
            // 但农民没到位时**先让出兵的食物**：农民是唯一的收入来源，
            // 抢那 40 食物造一个兵，等于把后面 10 个兵一起拖住（实测 600 秒只有 17 个兵）。
            //
            // 只在"手里还没兵"时让：有了 8 个兵之后两边一起造，
            // 否则会走成另一个极端 —— AI vs AI 里 500 秒只有 2~4 个兵，等于不设防。
            bool peasantShort = s.Peasants < PeasantTargetFor(w);
            bool saveFoodForPeasants = peasantShort && p.Food < 80 && s.TotalMilitary < 8;
            if (s.Barracks > 0 && s.TotalMilitary < armyGoal && !saveFoodForPeasants)
            {
                Building best = null;
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (!b.Alive || !b.Complete || b.Team != Team || b.Type != BuildingType.Barracks) continue;
                    if (b.Queue.Count >= Defs.QueueCapacity) continue;
                    if (best == null || b.Queue.Count < best.Queue.Count) best = b;
                }

                if (best != null)
                {
                    var pick = ChooseUnit(w, s);
                    if (w.CanAfford(Team, pick) && w.HasPopRoom(Team, pick))
                    {
                        if (w.CommandTrain(best.Id, pick)) return true;
                    }
                }
            }

            // 主城升级（+10 人口上限、血量 ×1.5）。同样等有兵再说：
            // 石头也要放低标准（原来要求 110 石，而 AI 整局石头就在 40~100 之间晃）。
            if (s.TotalMilitary >= 8 && p.Wood > 200 && p.Stone >= 80 && s.Castle.Level < Defs.MaxBuildingLevel)
            {
                if (w.CommandUpgradeBuilding(Team, s.Castle.Id)) return true;
            }

            // 主城满级之后升兵营：兵营等级直接减训练时间（每级 -15%），是后期唯一的产能提升。
            // 原来只升主城，兵营永远停在 Lv1（2026-12-07 实测 30 分钟模拟）。
            if (s.TotalMilitary >= 8 && p.Wood > 200 && p.Stone >= 80
                && s.Castle.Level >= Defs.MaxBuildingLevel)
            {
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (!b.Alive || b.Team != Team || !b.Complete) continue;
                    if (b.Type != BuildingType.Barracks || b.Level >= Defs.MaxBuildingLevel) continue;
                    if (w.CommandUpgradeBuilding(Team, b.Id)) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 定这一波造什么：每 30 秒重算一次各兵种的目标占比（<see cref="_weight"/>）。
        ///
        /// 1. 有侦察情报 → 按**克制矩阵**打分：Σ(对手各兵种占比 × 克制系数) ÷ 造价系数。
        ///    贵的兵（骑兵 60 金 30 食）要打出更多价值才值得造，所以除以造价。
        /// 2. 没情报 → 按开局性格给底子（激进偏步兵/骑兵，龟缩偏弓兵/长枪）。
        /// 3. 取分数最高的三种，按 50/30/20 分配。
        ///
        /// 为什么是三种：只出一两种会被单一克制打穿（AoE2 的老结论，见 README 里引的资料）；
        /// 但"每种都造一点"同样打不动，所以是"两个主力 + 一个变化"。
        /// </summary>
        private void BuildPlan(World w, float now)
        {
            for (int i = 0; i < _weight.Length; i++) _weight[i] = 0f;

            bool scouted = _intel.IsFresh(now, 90f) && _intel.Total > 0;

            var foeShare = new float[5];
            if (scouted)
            {
                float inv = 1f / Math.Max(1, _intel.Total);
                foeShare[1] = _intel.Soldiers * inv;
                foeShare[2] = _intel.Archers * inv;
                foeShare[3] = _intel.Spears * inv;
                foeShare[4] = _intel.Cavalry * inv;
            }

            var score = new float[5];
            for (int a = 1; a <= 4; a++)
            {
                float s;
                if (scouted)
                {
                    s = 0f;
                    for (int t = 1; t <= 4; t++) s += foeShare[t] * Defs.Counter((UnitType)a, (UnitType)t);
                }
                else
                {
                    // 没情报时的"性格底子"：可读的风格，不是随机
                    bool top = Stance == Posture.Rush
                               ? (a == (int)UnitType.Soldier || a == (int)UnitType.Cavalry)
                               : Stance == Posture.Turtle
                                 ? (a == (int)UnitType.Archer || a == (int)UnitType.Spearman)
                                 : (a == (int)UnitType.Soldier || a == (int)UnitType.Archer);
                    s = top ? 1.0f : 0.65f;
                }

                var d = Defs.Units[a];
                float cost = d.CostGold + 0.5f * d.CostWood + 0.5f * d.CostFood;
                score[a] = s / Math.Max(1f, cost / 40f);
            }

            int[] order = { 1, 2, 3, 4 };
            for (int i = 0; i < order.Length; i++)
                for (int j = i + 1; j < order.Length; j++)
                    if (score[order[j]] > score[order[i]]) { int tmp = order[i]; order[i] = order[j]; order[j] = tmp; }

            float[] share = { 0.50f, 0.30f, 0.20f };
            for (int i = 0; i < share.Length; i++) _weight[order[i]] = share[i];

            _planPrimary = (UnitType)order[0];
            _planSecondary = (UnitType)order[1];
        }

        /// <summary>
        /// 具体下哪一单：在目标占比里挑"最落后"的那一个。
        ///
        /// 这样配比会稳定在 50/30/20 附近，而不是"先猛造主力造到目标、再补副兵种"
        /// （那样中期永远只有一种兵，正好被对手的单一克制吃干净）。
        /// 买不起就退到买得起的那个 —— 金一断就彻底停产，是后期最常见的卡死。
        /// </summary>
        private UnitType ChooseUnit(World w, Situation s)
        {
            int[] have = { 0, s.Soldiers, s.Archers, s.Spears, s.Cavalry };
            int total = s.Soldiers + s.Archers + s.Spears + s.Cavalry;

            // 粮荒时躲开"吃粮大户"：弓兵 35 食、骑兵 30 食，步兵/长枪兵只要 15。
            // 不加这条，AI 会在粮仓见底时继续排弓兵，然后一直卡在"差 20 食物出不了兵"。
            int food = w.Players[(int)Team].Food;
            bool foodTight = food < 140;

            int pick = -1;
            float worst = 0f;
            for (int a = 1; a <= 4; a++)
            {
                if (_weight[a] <= 0.001f) continue;

                float deficit = _weight[a] - (total > 0 ? (float)have[a] / total : 0f);
                // 粮荒时**降权**而不是禁掉：弓兵 35 食、骑兵 30 食，步兵/长枪兵只要 15。
                // 完全禁掉会让配比退化成"只有步/枪两种"（实测弓兵 0 个），
                // 降权则是有粮就先出贵的、没粮就让位。
                if (foodTight && Defs.Units[a].CostFood >= 30) deficit *= 0.35f;

                if (pick < 0 || deficit > worst) { pick = a; worst = deficit; }
            }
            if (pick < 0) pick = (int)_planPrimary;

            if (!w.CanAfford(Team, (UnitType)pick) || !w.HasPopRoom(Team, (UnitType)pick))
            {
                for (int a = 1; a <= 4; a++)
                {
                    if (!w.CanAfford(Team, (UnitType)a)) continue;
                    if (!w.HasPopRoom(Team, (UnitType)a)) continue;
                    return (UnitType)a;
                }
            }
            return (UnitType)pick;
        }

        /// <summary>各兵种的目标占比（下标 = UnitType，1..4）。由 BuildPlan 每 30 秒重算。</summary>
        private readonly float[] _weight = new float[5];

        /// <summary>界面用的一句话配比："步兵 50% · 弓兵 30% · 长枪兵 20%"。</summary>
        private string PlanText()
        {
            var sb = new System.Text.StringBuilder(32);
            for (int a = 1; a <= 4; a++)
            {
                if (_weight[a] <= 0.001f) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(Defs.Unit((UnitType)a).Name).Append(' ')
                  .Append((int)Math.Round(_weight[a] * 100f)).Append('%');
            }
            return sb.Length > 0 ? sb.ToString() : "—";
        }

        /// <summary>
        /// 挑下一个要升的兵种：**数量最多的那个，而且数量要够本**。
        ///
        /// AI 只升到 **Lv2**（`p.UnitLevel` 0 → 1）就停：再往上是 200 金，
        /// 收益远不如多 5 个兵。玩家自己当然可以继续往上升。
        ///
        /// 2026-12-04 改：原来是"取等级最低的那个"，等于四个兵种轮流升。
        /// 算一下就露馅 —— Lv1→2 要 **100 金 = 2.5 个步兵**，换全队 +20% 攻击 +1 护甲：
        ///   · 19 个步兵升 → 相当于白赚 3.8 个兵，值；
        ///   · 5 个弓兵升 → 只赚 1 个兵，**亏 1.5 个兵**；
        ///   · 3 个长枪兵升 → **亏 1.9 个兵**。
        /// 实测 `grow` 600 秒三个兵种全升到 Lv2 = 300 金 ≈ 7.5 个兵，
        /// 而当时军队只有 27/40 —— 差的 13 个里有一大半是这笔"升级税"。
        /// 按 20% 攻击 + 1 甲折算，回本线大约 10 个，所以门槛定 10。
        /// </summary>
        private UnitType PickUpgradeTarget(World w)
        {
            var p = w.Players[(int)Team];
            UnitType best = UnitType.Peasant;
            int bestCount = 0;

            // 等级上限随"钱多不多"放开（2026-12-12）：
            //   · 正常情况只升到 Lv2 —— 100 金换全队 +20% 攻/+2 甲，约 10 个兵才回本；
            //   · 金库已经超过 700（金收入跑满、花不出去）时允许冲 Lv3，
            //     否则后期会出现"1000 金躺在库里、军队卡在上限"的僵局（`peace` 探针实测）。
            int maxTop = p.Gold >= 700 ? Defs.MaxUnitLevel : 1;

            for (int i = 1; i < 5; i++)
            {
                if (p.UnitLevel[i] >= maxTop) continue;
                int n = CountOwn(w, (UnitType)i);
                if (n < UpgradeMinCount) continue;      // 人少的时候升级不回本，钱留给兵
                if (n > bestCount) { bestCount = n; best = (UnitType)i; }
            }
            return best;
        }

        /// <summary>自己场上 + 队列里某个兵种有多少个（升级要不要做，按这个数算）。</summary>
        private int CountOwn(World w, UnitType type)
        {
            int n = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (u.Alive && u.Team == Team && u.Type == type) n++;
            }
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || b.Team != Team) continue;
                for (int q = 0; q < b.Queue.Count; q++) if (b.Queue[q] == type) n++;
            }
            return n;
        }

        // ==================== 军事 ====================

        private void Military(World w, Situation s)
        {
            // 和平期：只攒兵、不出去打（2026-12-11 玩家要求"前 N 分钟不能交战"）。
            // 伤害在 World.Damage 里就被掐掉了，这里再提前拦住，省得 AI 把兵派出去白跑一趟。
            if (w.InPeace)
            {
                _pushing = false;
                _waitingToPush = 0f;
                GatherIdle(w, s);
                return;
            }

            // 对面主力出门了才分兵：这时候他们的矿边没人守，3 个兵就能换一堆农民。
            // 2026-12-12 教程反馈：新手保护期间 AI 还是会派兵去打玩家（第 7~8 步就被灭）。
            // 原因是 `Harass` 在 HoldAttacks 判断**之前**就执行了 —— 只挡住了"总攻"，没挡住骚扰。
            if (!HoldAttacks) Harass(w, s);

            // 打崩了就撤：投入时的兵力掉到 50% 以下，回集结点补
            // 但"总攻"（拖太久）阶段不许撤，否则会变成永远打不下来的拉锯
            if (_pushing && !_allIn && s.MyStrength < _pushStrengthAtStart * 0.50f)
            {
                _pushing = false;
                _pushCooldown = 20f;
                MoveArmy(w, s.RallyX, s.RallyZ);
                return;
            }

            // 兵力不够 → 在家门口集结，不要一个两个去送
            if (s.AliveMilitary < MinArmyToPush)
            {
                _waitingToPush = 0f;
                GatherIdle(w, s);
                return;
            }

            // 新手保护：够兵也只守不推（教程用；正式对局恒为 false，见 HoldAttacks）
            if (HoldAttacks && !_pushing)
            {
                _waitingToPush = 0f;
                GatherIdle(w, s);
                return;
            }

            // 夹住进攻时钟：攒够了却一直等优势，就逐步降低门槛
            _waitingToPush += 0.5f;

            // 塔不再抬高进攻门槛。试过"每座塔 +8%"，结果两边互相不敢动，整局 900 秒僵死。
            float required = PushAdvantage;
            _allIn = false;
            if (_waitingToPush > 180f)
            {
                required = 0.75f;   // 三分钟还没打起来：全军压上，不再撤
                _allIn = true;
            }
            else if (_waitingToPush > 120f) required = Math.Min(required, 0.95f);
            else if (_waitingToPush > 60f) required = Math.Min(required, 1.05f);

            // 火力优势够不够：只和我方部队比，不把对方建筑血算进来
            float advantage = s.MyStrength / Math.Max(1f, s.EnemyArmyStrength);
            if (!_pushing && advantage >= required && _pushCooldown <= 0f)
            {
                var enemyCastle = NearestFoeCastle(w);
                if (enemyCastle != null)
                {
                    _pushing = true;
                    PushCount++;
                    if (FirstPushAt < 0f) FirstPushAt = w.Time;
                    _waitingToPush = 0f;
                    _pushElapsed = 0f;
                    _pushStrengthAtStart = s.MyStrength;
                    _pushCooldown = 20f;

                    var ids = new List<int>();
                    for (int i = 0; i < w.Units.Count; i++)
                    {
                        var u = w.Units[i];
                        if (u.Alive && u.Team == Team && u.IsMilitary && !IsScout(u)) ids.Add(u.Id);
                    }

                    // 打哪里：不再一律"冲主城"，而是挑最值钱、最好拆的那座建筑（见 PickAttackTarget）。
                    var aim = PickAttackTarget(w, s);
                    _raidTargetId = aim != null ? aim.Id : -1;
                    float ax = aim != null ? aim.X : enemyCastle.X;
                    float az = aim != null ? aim.Z : enemyCastle.Z;
                    if (ids.Count > 0) w.CommandAttackMove(ids, ax, az);
                    return;
                }
            }

            // 正在进攻时绝不"收拢闲置单位"：兵刚打完一场、状态变回 Idle 是正常的，
            // 这时候把他们拽回集结点，等于每次进攻都被自己拆散。
            //
            // 但"只下单一次就撒手"会卡死：部队走到半路被地形/拥挤卡住，或者走散了，
            // 就永远停在原地不打也不撤（实测 1200 秒僵局，两边各 3~10 个兵干瞪眼）。
            // 所以进攻中每 25 秒重新下一次攻击移动，相当于"再催一次"。
            if (_pushing)
            {
                // 残血兵先撤回家回血。不撤的话它们就是给对方送击杀；
                // 退回来十几秒满血，下一波还在（主城有治疗光环，见 World.HealNearCastles）。
                // 总攻阶段（_allIn）不撤：那时候就是拼命。
                // 只在"这一仗打不赢"时才撤残兵：优势推进时把人抽走，等于自己把优势让掉。
                // （不看优势、所有残兵都撤的版本会让 2v2/3v3 打不完 —— 两边都在跑来跑去。）
                if (!_allIn) PullWoundedHome(w, s);

                // 集火：每 4 秒给前排点一个共同目标（见 FocusFireTick）
                if (FocusFire) FocusFireTick(w);

                _pushElapsed += 0.5f;
                if (_pushElapsed > 25f)
                {
                    _pushElapsed = 0f;
                    var aim = PickAttackTarget(w, s);   // 上个目标多半已经被拆了
                    if (aim != null) { _raidTargetId = aim.Id; AttackMoveArmy(w, aim.X, aim.Z); }
                }
                return;
            }

            GatherIdle(w, s);
        }

        /// <summary>
        /// 二矿扩张：家里的金矿快采完了，就去"离家 20 米以外最富的那片金矿"建一座仓库、派两个农民过去。
        ///
        /// 以前 AI 只会围着家里那三座矿转（`nodes` 探针：一个点 3 个农民约 14 分钟采空），
        /// 采空之后经济就停在那儿了 —— 兵还在造，钱不再来。仓库是这游戏的"分矿"：
        /// 半径 12 米内采集 +25%，还多 500 上限，所以扩张必须连仓库一起修。
        ///
        /// 三条门槛，缺一条就会赔本：
        ///   1. 开局 240 秒内不扩张（主力还得攒）；
        ///   2. 家里金还剩 5 分钟以上时不扩张（跑一趟远路不划算）；
        ///   3. 木 &lt; 120 不盖（和房屋/兵营抢木，会把自己卡死）。
        /// </summary>
        private void Expand(World w)
        {
            _expandTimer -= 3f;
            if (_expandTimer > 0f) return;
            _expandTimer = 30f;

            if (w.Time < 240f) return;

            // 只看"家门口还剩多少金"，不看全图 —— `_outlook` 是**全图**储量，
            // 中间那两座富矿一加进去，AI 就以为自己的金永远采不完（实测 expand 探针永远不触发）。
            var p0 = w.Players[(int)Team];
            var castle = w.NearestCastle(Team, 0f, 0f);
            if (castle == null) return;

            float homeGold = 0f;
            for (int i = 0; i < w.Nodes.Count; i++)
            {
                var n = w.Nodes[i];
                if (!n.Alive || n.Kind != ResType.Gold) continue;
                if (n.DistTo(castle) > 25f) continue;
                homeGold += n.Amount;
            }
            // 注意：**不要**在这里 `return`。家门口的矿采空之后会再生，`homeGold` 又会涨回
            // 1200 以上 —— 一旦在这里返回，已经建好的分矿就再也没人去上班了
            // （实测 `expand`：仓库建好、远处矿上 0 个人）。这条门槛只拦"新开分矿"。
            var p = w.Players[(int)Team];
            var foeCastle = NearestFoeCastle(w);
            if (foeCastle == null) return;

            // ① 先看"农民已经在远处干活、但附近没仓库"的那片矿 —— 这是最该补仓库的地方。
            // 玩家 2026-12-12 反馈"AI 似乎不会在离得远的资源点修建仓库"：老逻辑要等家门口金矿
            // 快采空（homeGold ≤ 1200）才开分矿，于是 20 分钟和平期里 AI 一直在家门口挖，
            // 偶尔跑远也是白跑（没有交货点）。`peace` 探针里"25 米外 10 个农民、仓库 0 座"就是这个。
            ResNode busy = PickBusyFarNode(w, castle, foeCastle, out int busyCount);

            // ② 没有"已经在挖的远矿"时，才挑储量最多的那片。
            // 离敌人主城 14 米以外这条不能省：默认图上的矿全在两个主城门口，
            // 不加这条，AI 会派农民去对面家里挖矿。
            ResNode target = busy;
            float bestAmount = 0f;
            if (target == null)
            {
                for (int i = 0; i < w.Nodes.Count; i++)
                {
                    var n = w.Nodes[i];
                    if (!n.Alive || n.Kind != ResType.Gold || n.Amount <= 300f) continue;
                    if (n.DistTo(castle) < 20f) continue;
                    if (n.DistTo(foeCastle) < 14f) continue;
                    if (n.Amount <= bestAmount) continue;
                    bestAmount = n.Amount;
                    target = n;
                }
            }
            if (target == null) return;

            // 那边已经有自己的仓库了吗
            Building depot = null;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || b.Team != Team || b.Type != BuildingType.Warehouse) continue;
                if (b.DistTo(target) > Defs.WarehouseBonusRadius) continue;
                depot = b;
                break;
            }

            if (depot == null)
            {
                // 仓库别无限铺：回放里出现过"5 座仓库、0 座农场"（3 号槽位）。
                // 3 座足够覆盖家门口 + 两个远处的矿点。
                if (CountDepots(w) >= 3) return;
                // 家门口还有 1200 的量（约 5 分钟）就先不折腾。
                // 例外：① 已经有人在远处挖（busyCount ≥ 2）；② 金库贴着上限、时间过了 8 分钟 ——
                // 说明"家门口够用，但钱花不出去"，这时候开分矿是唯一能继续扩大收入的选择；
                // ③ 经济已经养得起（10 分钟后、木 ≥160、14 个农民、一座仓库都没有）：
                //    提前布一个分矿，后面主矿采空时不用现攒木、现跑路（玩家实测 20 分钟和平期 AI 零仓库）。
                bool rich = p.Gold >= (int)(Defs.BaseResourceCap * 0.9f);
                bool invest = w.Time > 600f && p.Wood >= 160f
                              && w.CountUnits(Team, UnitType.Peasant) >= 14
                              && CountDepots(w) == 0;
                if (busyCount < 2 && homeGold > 1200f && !rich && !invest) return;

                // 没仓库：派人去盖。木的门槛分两档 —— 家里金还有 2 分钟以上就等攒够 120，
                // 真快采空了 60 木也认（再不开分矿，经济就断在 300 秒）。
                float woodNeed = homeGold < 500f ? 60f : 120f;
                if (p.Wood < woodNeed) return;

                var builder = PickFreePeasant(w, target);
                // 全在砍木头/种田时，`PickFreePeasant` 会拒绝抽人（rank 4）——
                // 但"在远处那片矿上干活的人"正是最该去盖仓库的人，从他们里抽一个。
                if (builder == null && busyCount > 0) builder = PickWorkerAt(w, target);
                if (builder == null) return;

                int gx, gy;
                w.Map.WorldToCell(target.X + 3f, target.Z + 3f, out gx, out gy);
                if (!w.Map.NearestPassable(target.X + 3f, target.Z + 3f, out gx, out gy)) return;
                w.CommandBuild(builder.Id, BuildingType.Warehouse, gx, gy);
                return;
            }

            // 有仓库：保证至少 2 个农民在这片矿上
            int here = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;
                var n = w.GetEntity(u.TargetId) as ResNode;
                if (n == null || n.Kind != ResType.Gold) continue;
                if (n.DistTo(depot) <= Defs.WarehouseBonusRadius) here++;
            }
            if (here >= 2) return;

            for (int k = 0; k < 2 - here; k++)
            {
                var mover = PickFreePeasant(w, target);
                if (mover == null) return;
                w.CommandGather(new List<int>(1) { mover.Id }, target.Id);
            }
        }

        /// <summary>正在这片矿上干活的农民里，离它最近的那个（用来盖仓库/调人）。</summary>
        private Unit PickWorkerAt(World w, ResNode n)
        {
            Unit best = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;
                var t = w.GetEntity(u.TargetId) as ResNode;
                if (t == null || !t.Alive) continue;
                if (t.DistTo(n) > Defs.WarehouseBonusRadius) continue;
                float d = u.DistTo(n);
                if (d >= bestD) continue;
                bestD = d;
                best = u;
            }
            return best;
        }

        /// <summary>农民已经在远处干活、但附近没有仓库的那片矿（取人最多的）。没有就返回 null。</summary>
        private ResNode PickBusyFarNode(World w, Building castle, Building foeCastle, out int count)
        {
            count = 0;
            ResNode best = null;
            int bestCount = 0;
            int total = 0;

            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;

                var n = w.GetEntity(u.TargetId) as ResNode;
                if (n == null || !n.Alive) continue;
                if (n.DistTo(castle) <= 22f) continue;      // 家门口不算
                if (n.DistTo(foeCastle) < 14f) continue;    // 别往对面家跑
                if (DepotNear(w, n)) continue;              // 这片已经有仓库了

                int c = CountGatherersNear(w, n);
                total += c;
                if (c <= bestCount) continue;
                bestCount = c;
                best = n;
            }

            // 门槛按"远处总人数"算，不按单点：10 个人散在 5 片矿上，每片只有 2 个，
            // 按单点判会永远凑不够 2 个（实测 `peace` 探针：farNode=10 但仓库 0 座）。
            count = total;
            return total >= 2 ? best : null;
        }

        /// <summary>自己有幾座仓库（在建的也算，避免同时下好几张单）。</summary>
        private int CountDepots(World w)
        {
            int n = 0;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Alive && b.Team == Team && b.Type == BuildingType.Warehouse) n++;
            }
            return n;
        }

        /// <summary>这片矿的光环范围里有没有自己的仓库（正在建的不算）。</summary>
        private bool DepotNear(World w, ResNode n)
        {
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || b.Team != Team || !b.Complete || b.Type != BuildingType.Warehouse) continue;
                if (b.DistTo(n) <= Defs.WarehouseBonusRadius) return true;
            }
            return false;
        }

        /// <summary>目标就是这片矿、正在赶路/采/运回的农民数。</summary>
        private int CountGatherersNear(World w, ResNode n)
        {
            int c = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;
                var t = w.GetEntity(u.TargetId) as ResNode;
                if (t == null || !t.Alive) continue;
                if (t.DistTo(n) <= Defs.WarehouseBonusRadius) c++;
            }
            return c;
        }

        /// <summary>
        /// 挑一个人去做扩张这件事：优先**闲置**的，其次"正在快采空的家门口金矿上"的农民。
        /// 只认闲置的话永远挑不到人 —— 300 秒时 AI 十几个农民全在干活（实测 `expand` 探针 FAIL）。
        /// </summary>
        private Unit PickFreePeasant(World w, ResNode target)
        {
            Unit best = null;
            float bestD = float.MaxValue;

            // 分档挑人（rank 越小越优先）：
            //   0 闲置
            //   1 在"快采完"的金矿上（Amount < 200）
            //   2 在"挤满"的金矿上（一个点只有 3 个全额工位，抽走第 4 个人几乎不减产）
            //   3 在普通金矿上（还有余量，最后一档）
            //   4 在采木/农场里干活 —— **不抽**，抽了就是拆东墙
            //
            // 为什么要有 2 和 3：矿采空之后会再生，`Amount < 200` 就不成立了；
            // 而农民会按"点已经有人"的惩罚分散到多个点上，`Gatherers >= 3` 也可能一个都不满足。
            // 只留前两档的话会出现"仓库建好了、矿上 0 个人"（`expand` 探针实测）。
            int bestRank = int.MaxValue;

            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                if (u.State == UnitState.Building || u.State == UnitState.Moving) continue;

                int rank;
                if (u.State == UnitState.Idle) rank = 0;
                else
                {
                    var n = w.GetEntity(u.TargetId) as ResNode;
                    if (n == null || n.Kind != ResType.Gold) rank = 4;
                    else if (n.Amount < 200f) rank = 1;
                    else if (n.Gatherers >= Defs.NodeGatherSlots) rank = 2;
                    else rank = 3;
                }

                if (rank > bestRank) continue;
                float d = u.DistTo(target);
                if (rank == bestRank && d >= bestD) continue;
                bestRank = rank;
                bestD = d;
                best = u;
            }

            return bestRank >= 4 ? null : best;
        }

        private float _expandTimer = 30f;

        /// <summary>
        /// 骚扰：**只在对面的主力不在家时**派 3 个最快的兵去他们的金矿。
        ///
        /// 前三次都失败，全是同一个原因：对面兵在家时，3 个兵打矿区就是白送
        /// （交换比 1.36 → 0.49 / 0.40 / 0.49，农民损失反而上升）。
        /// 所以这次加了硬条件：敌方主城 25 米内一个敌方军事单位都没有才派 —— 也就是
        /// "他们全军压到我门口"的那一刻，正面战场我反正守不住，不如去他家拆矿。
        /// </summary>
        private void Harass(World w, Situation s)
        {
            _harassTimer -= 0.5f;
            if (_harassTimer > 0f) return;
            _harassTimer = 20f;

            if (!AllowHarass) return;                      // 没有治疗时，分出去的小队永远补不回来
            if (s.AliveMilitary < MinArmyToPush) return;   // 自己兵不够，别分

            var foeCastle = NearestFoeCastle(w);
            if (foeCastle == null) return;

            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || !u.IsMilitary) continue;
                if (!w.IsFoe(Team, u.Team)) continue;
                if (!w.IsVisibleTo(Team, u.X, u.Z)) continue;
                if (u.DistTo(foeCastle) < 25f) return;     // 有人守家，不去
            }

            // 目标：离对面主城最近的金矿
            ResNode target = null;
            float bestD = float.MaxValue;
            for (int i = 0; i < w.Nodes.Count; i++)
            {
                var n = w.Nodes[i];
                if (!n.Alive || n.Kind != ResType.Gold || n.Amount <= 0f) continue;
                float d = n.DistTo(foeCastle);
                if (d < bestD) { bestD = d; target = n; }
            }
            if (target == null) return;

            _harassIds.Clear();
            for (int pick = 0; pick < 3; pick++)
            {
                Unit best = null;
                float bestSpeed = -1f;
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != Team || !u.IsMilitary) continue;
                    if (IsScout(u) || _sentHome.Contains(u.Id)) continue;
                    if (_harassIds.Contains(u.Id)) continue;
                    if (u.Def.Speed <= bestSpeed) continue;
                    bestSpeed = u.Def.Speed;
                    best = u;
                }
                if (best == null) break;
                _harassIds.Add(best.Id);
            }
            if (_harassIds.Count == 0) return;

            w.CommandAttackMove(_harassIds, target.X, target.Z);
            HarassCount++;
        }

        private float _harassTimer = 20f;
        private readonly List<int> _harassIds = new List<int>(4);

        /// <summary>派出去骚扰的次数（测试用）。</summary>
        public int HarassCount { get; private set; }

        /// <summary>
        /// 残血撤退：进攻中把自己这边血少于 35% 的兵送回主城。
        ///
        /// 关键是**每个兵只下一次令**（`_sentHome`）。原来试过每拍都下 `CommandMove`，
        /// 结果路径每 0.5 秒被重算一次，兵在原地打转回不了家。
        /// 血回到 35% 以上就从名单里摘掉，下次进攻自然会带上。
        /// </summary>
        private void PullWoundedHome(World w, Situation s)
        {
            var castle = w.NearestCastle(Team, 0f, 0f);
            if (castle == null) return;

            var money = w.Players[(int)Team];

            // 明显占优就别撤：这时候撤兵等于把优势让出去，会把对局拖成拉锯
            if (s.MyStrength >= s.EnemyArmyStrength * 1.05f) return;

            _woundedIds.Clear();
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || !u.IsMilitary) continue;
                if (IsScout(u)) continue;

                // 阈值随治疗方式变（见 ApplyHealPolicy）：没有治疗时撤回去也永远好不了，只能当守军
                if (u.Hp > u.MaxHp * _woundThreshold)
                {
                    _sentHome.Remove(u.Id);
                    continue;
                }

                if (_sentHome.Contains(u.Id)) continue;
                if (u.State == UnitState.Idle) continue;   // 已经在家了，不用再下令
                if (u.DistTo(castle) < 6f) continue;

                // 付费治疗：**按这个兵**算够不够付（不是全局 120 金那条线）
                if (SimTuning.HealMode == 2 && !CanPayHeal(money, u)) continue;

                _sentHome.Add(u.Id);
                _woundedIds.Add(u.Id);
            }

            if (_woundedIds.Count > 0) w.CommandMove(_woundedIds, castle.X, castle.Z);
        }

        /// <summary>
        /// 这个兵回满要花多少，付不付得起。
        /// 留 60 金 / 60 食 / 40 木给生产 —— 把金库抽干去回血，等于用兵换兵。
        /// 按兵种算自然就分出轻重：弓兵（25 木 35 食）便宜，骑兵（60 金）贵。
        /// </summary>
        private bool CanPayHeal(PlayerState p, Unit u)
        {
            float miss = 1f - u.Hp / Math.Max(1f, u.MaxHp);
            float k = miss * SimTuning.HealCostScale;
            return u.Def.CostGold * k <= p.Gold - 60f
                && u.Def.CostFood * k <= p.Food - 60f
                && u.Def.CostWood * k <= p.Wood - 40f;
        }

        private readonly List<int> _woundedIds = new List<int>(16);
        private readonly HashSet<int> _sentHome = new HashSet<int>();

        // ==================== 目标选择（打谁 / 打哪座建筑） ====================

        /// <summary>进攻时集火。关掉用来做 A/B（`SimBench micro`）。</summary>
        public bool FocusFire = true;

        /// <summary>正在集火的目标。同一个目标不重复下令 —— 每 4 秒刷一次命令会让兵原地打转
        /// （`_sentHome` 那次教训）。</summary>
        private int _focusTargetId = -1;
        private float _focusTimer;

        /// <summary>这一波在拆哪座建筑（诊断/面板用）。</summary>
        public int RaidTargetId { get { return _raidTargetId; } }
        private int _raidTargetId = -1;

        /// <summary>
        /// 这个单位是不是正在外面侦察。
        ///
        /// 军队那些"把所有兵叫来"的命令必须放过它：`CommandMove` 只是先记下目标，
        /// 真正铺路要等下一个 tick 的寻路预算；这中间它还是 Idle，
        /// 于是同一拍的 GatherIdle 会把它又拽回集结点 —— 侦察兵永远走不出家门
        /// （实测 360 秒里派了 2 次，最远只离主城 18.9 米，就是集结点）。
        /// </summary>
        private bool IsScout(Unit u)
        {
            return u != null && _scoutUnitId >= 0 && u.Id == _scoutUnitId;
        }

        /// <summary>把闲置的军队挪到集结点，避免散落在矿点旁边。</summary>
        private void GatherIdle(World w, Situation s)
        {
            var ids = new List<int>();
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || !u.IsMilitary) continue;
                if (IsScout(u)) continue;             // 侦察兵有自己的目的地
                if (u.State != UnitState.Idle) continue;
                if (u.DistTo(s.RallyX, s.RallyZ) < 3f) continue;
                ids.Add(u.Id);
            }
            if (ids.Count > 0) w.CommandMove(ids, s.RallyX, s.RallyZ);
        }

        /// <summary>
        /// 全军攻击移动（不是普通移动）：路上遇到敌人会打，打完继续走。
        /// 进攻途中"催一次"用的就是这个 —— 普通移动会让部队无视拦路的敌人。
        /// </summary>
        private void AttackMoveArmy(World w, float x, float z)
        {
            _armyIds.Clear();
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (u.Alive && u.Team == Team && u.IsMilitary && !IsScout(u)) _armyIds.Add(u.Id);
            }
            if (_armyIds.Count > 0) w.CommandAttackMove(_armyIds, x, z);
        }

        private readonly List<int> _armyIds = new List<int>(64);

        /// <summary>
        /// 打哪座建筑：**价值 ÷ 血量**，再扣掉"塔盖着"和"离得远"。
        ///
        /// 以前一律 `CommandAttackMove(全军, 敌主城)` —— 那是全图最硬的目标。
        /// 人类会先拆兵营（断产能）、农场（断粮）、分矿仓库（断金），最后才啃主城。
        /// 对方没兵的时候反过来：主城就是胜利条件，直接冲。
        /// </summary>
        private Building PickAttackTarget(World w, Situation s)
        {
            var foeCastle = NearestFoeCastle(w);
            var foe = PrimaryFoe(w);
            bool noArmy = s.EnemyArmyStrength < Math.Max(40f, s.MyStrength * 0.25f);

            Building best = null;
            float bestScore = 0f;

            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || b.Complete == false) continue;
                if (!w.IsFoe(Team, b.Team)) continue;
                if (!w.IsExploredTo(Team, b.X, b.Z)) continue;

                float value;
                switch (b.Type)
                {
                    case BuildingType.Barracks: value = 3.2f; break;      // 断产能
                    case BuildingType.Warehouse: value = 2.6f; break;     // 断分矿
                    case BuildingType.Farm: value = 2.4f; break;          // 断粮
                    case BuildingType.House: value = 1.4f; break;         // 断人口
                    case BuildingType.Tower: value = 1.0f; break;
                    case BuildingType.Castle: value = noArmy ? 9f : 2.2f; break;
                    default: value = 0.8f; break;
                }

                float score = value * 120f / (b.Hp + 120f);              // 血少的"性价比"高
                if (TowerCovering(foe, b.X, b.Z, w)) score *= 0.55f;      // 塔盖着的先绕开
                if (foeCastle != null)
                {
                    float d = b.DistTo(foeCastle);
                    score *= 1f - Math.Min(0.3f, d / 300f);               // 离对方主城远 = 守军到得慢
                }

                if (score > bestScore) { bestScore = score; best = b; }
            }

            return best != null ? best : foeCastle;
        }

        /// <summary>point 附近有没有 <paramref name="team"/> 的箭塔在射程内（留 1.5 米余量）。</summary>
        private bool TowerCovering(Team team, float x, float z, World w)
        {
            float r = Defs.Building(BuildingType.Tower).Range + 1.5f;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || !b.Complete || b.Team != team || b.Type != BuildingType.Tower) continue;
                if (!w.IsExploredTo(Team, b.X, b.Z)) continue;
                if (b.DistTo(x, z) <= r) return true;
            }
            return false;
        }

        /// <summary>
        /// 集火：把**前排**的兵一起点向同一个目标，而不是"谁近打谁"。
        ///
        /// `World` 的自动选目标是 `NearestEnemy(aggroRange)`，每 0.5 秒重挑 —— 于是
        /// 弓兵站在塔后面、农民在矿边，AI 的兵会去打最近的那个，而不是"先弄死弓兵"。
        /// 目标优先级：能打死的优先（价值 ÷ 血量）、远程加权（先手最危险）、农民加权（断经济）。
        /// 只在"目标离我军队重心 20 米内"时集火，否则部队会为了一个远处的农民散开。
        /// </summary>
        private void FocusFireTick(World w)
        {
            _focusTimer -= 0.5f;
            if (_focusTimer > 0f) return;
            _focusTimer = 4f;

            float cx = 0f, cz = 0f;
            int n = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || !u.IsMilitary || IsScout(u)) continue;
                cx += u.X; cz += u.Z; n++;
            }
            if (n == 0) return;
            cx /= n; cz /= n;

            var target = PickFocusTarget(w, cx, cz, 20f);
            if (target == null) { _focusTargetId = -1; return; }
            if (target.Id == _focusTargetId) return;      // 同一个目标不重复下令

            _focusTargetId = target.Id;

            // **只让远程集火，而且只打射程内的**。
            //
            // 试过"全员集火"：`SimBench micro` 的 8v8 里集火方损失 8、对方只损失 5 ——
            // 全军扑一个人，等于自己走进对方的阵型里挨打。改成远程点名后变成 7 比 8，
            // 因为弓兵本来就在后面，换目标不需要离开位置。
            _armyIds.Clear();
            float r2 = 28f * 28f;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || !u.IsMilitary || IsScout(u)) continue;
                if (u.Def.Range <= 2f) continue;                 // 近战保持"谁近打谁"
                float dx = u.X - cx, dz = u.Z - cz;
                if (dx * dx + dz * dz > r2) continue;            // 后方的援军不跟着跑
                if (u.DistTo(target) > u.Def.Range + 3f) continue;  // 别为了点名跑过去
                _armyIds.Add(u.Id);
            }
            if (_armyIds.Count > 0) w.CommandAttack(_armyIds, target.Id);
        }

        private Unit PickFocusTarget(World w, float cx, float cz, float radius)
        {
            Unit best = null;
            float bestScore = 0f;
            float r2 = radius * radius;

            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || !w.IsFoe(Team, u.Team)) continue;
                if (!w.IsVisibleTo(Team, u.X, u.Z)) continue;

                float dx = u.X - cx, dz = u.Z - cz;
                float d2 = dx * dx + dz * dz;
                if (d2 > r2) continue;

                var d = u.Def;
                float value = d.CostGold + d.CostFood * 0.5f + d.CostWood * 0.5f;
                if (value < 1f) value = 20f;

                float score = value / (u.Hp + 10f);              // 又快打死又贵的
                if (u.Type == UnitType.Peasant) score *= 1.4f;   // 断经济
                if (d.Range > 2f) score *= 1.3f;                 // 远程先手最危险
                score *= 1f - 0.25f * (float)Math.Sqrt(d2) / radius;

                if (score > bestScore) { bestScore = score; best = u; }
            }
            return best;
        }

        private void MoveArmy(World w, float x, float z)
        {
            var ids = new List<int>();
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (u.Alive && u.Team == Team && u.IsMilitary && !IsScout(u)) ids.Add(u.Id);
            }
            if (ids.Count > 0) w.CommandMove(ids, x, z);
        }

        // ==================== 开局 build order ====================
        //
        // 为什么需要：AI 原来是"当下缺什么补什么" —— 农民、农场、房子、兵营、兵
        // 同时抢同一份木头和粮食，于是每个时间点都刚好差一点。
        // 人类开局是**有序**的：几个农 → 兵营 → 几座农场 → 一波兵。这里就是那张顺序表。
        //
        // 前 3.5 分钟按表走，之后交回自适应逻辑；表里某一步 15 秒还做不成就跳过，
        // 所以不会像死脚本那样卡死。
        //
        // 表由 <see cref="OpeningSpec"/> 生成（5 个参数），`SimBench search` 用同一份代码
        // 离线搜参数：sim 是确定性的，一局 600 秒只要 0.34 秒，搜几十套一分钟就够。

        public enum OpeningKind { Peasant, House, Farm, Barracks, Tower, Soldier, Archer, Spearman, Cavalry }

        public struct OpeningStep
        {
            public float At;        // 最早什么时候开始做
            public OpeningKind Kind;
            public int Count;       // 做到几个
        }

        /// <summary>开局参数（`SimBench search` 的搜索空间）。</summary>
        public struct OpeningSpec
        {
            public int Peasants;      // 先造到几个农民再下兵营
            public float BarracksAt;  // 兵营最早什么时候下（秒）
            public int Farms;         // 兵营之后补几座农场
            public int Soldiers;      // 第一波要几个兵
            public int Peasants2;     // 这一波之后农民继续造到几个
        }

        /// <summary>顺序表。三套默认值来自 `SimBench search`（见 README「开局 build order」）。</summary>
        public readonly System.Collections.Generic.List<OpeningStep> Opening
            = new System.Collections.Generic.List<OpeningStep>(8);

        /// <summary>表走到这里就交回自适应逻辑（秒）。</summary>
        public float OpeningUntil = 210f;

        public bool UseOpening = true;

        /// <summary>表走完的时间（诊断：-1 = 没走完）。</summary>
        public float OpeningFinishedAt = -1f;

        private int _openingIndex;
        private float _openingBlocked;

        /// <summary>当前开局参数（换性格时重设）。</summary>
        public OpeningSpec Spec;

        /// <summary>
        /// 直接给一串**动作序列**（`SimBench beam` 搜出来的就是这种）。
        ///
        /// `At` 全填 0 就是"做完一件做下一件"—— 步骤达成才往前走，卡住 15 秒就跳过。
        /// 这条路让开局不再被"5 个数字的模板"限制：集束搜索可以拼出任意顺序。
        /// </summary>
        public void SetOpeningSteps(System.Collections.Generic.IList<OpeningStep> steps, float until = 240f)
        {
            Opening.Clear();
            for (int i = 0; i < steps.Count; i++) Opening.Add(steps[i]);
            _openingIndex = 0;
            _openingBlocked = 0f;
            OpeningFinishedAt = -1f;
            OpeningUntil = until;
        }

        /// <summary>
        /// 均衡性格的默认开局：`SimBench beam` 集束搜索找出来的**动作序列**，
        /// 模板（5 个数字）表达不出这个顺序：先补一张房、两座农场，然后直接攒 4 个兵。
        ///
        /// 实测：资产曲线积分 2885，模板版 2510（+15%）；循环赛对模板 12 战全胜
        /// （`SimBench tourney`）。中间没有"造兵营"这一步 —— 兵营是自适应逻辑自己补的，
        /// 这正好说明"表和自适应逻辑混合"比纯脚本稳。
        /// </summary>
        private static readonly OpeningStep[] BalancedSteps =
        {
            new OpeningStep { Kind = OpeningKind.House, Count = 1 },
            new OpeningStep { Kind = OpeningKind.Farm, Count = 2 },
            new OpeningStep { Kind = OpeningKind.Soldier, Count = 4 },
        };

        /// <summary>按参数生成顺序表。</summary>
        public void SetOpening(OpeningSpec spec)
        {
            Spec = spec;
            Opening.Clear();
            _openingIndex = 0;
            _openingBlocked = 0f;
            OpeningFinishedAt = -1f;

            Opening.Add(new OpeningStep { At = 0f, Kind = OpeningKind.Peasant, Count = spec.Peasants });
            Opening.Add(new OpeningStep { At = spec.BarracksAt, Kind = OpeningKind.Barracks, Count = 1 });
            Opening.Add(new OpeningStep { At = spec.BarracksAt, Kind = OpeningKind.Farm, Count = spec.Farms });
            Opening.Add(new OpeningStep { At = spec.BarracksAt, Kind = OpeningKind.Soldier, Count = spec.Soldiers });
            Opening.Add(new OpeningStep { At = spec.BarracksAt + 45f, Kind = OpeningKind.Peasant, Count = spec.Peasants2 });
        }

        public bool OpeningActive(World w)
        {
            return UseOpening && w != null && w.Time < OpeningUntil && _openingIndex < Opening.Count;
        }

        /// <summary>
        /// 走一步表。返回 true = 这一拍已经下过单（经济/生产就别再动了）。
        ///
        /// 三个细节：
        ///   1. 人口要满时先补房 —— 不然表里的"造 6 个兵"永远排不进去；
        ///   2. 资源不够就**等**，但等超过 15 秒就跳过（死脚本卡住的经典死法）；
        ///   3. 表没走完也不耽误自适应逻辑：这一拍没事干就返回 false，让它接管。
        /// </summary>
        private bool StepOpening(World w, Situation s)
        {
            var p = w.Players[(int)Team];

            if (p.Pop >= p.PopCap - 1 && s.Houses < MaxHousesFor(w) && p.Wood >= 50)
            {
                if (TryBuild(w, BuildingType.House)) return true;
            }

            int guard = 0;
            while (_openingIndex < Opening.Count && guard++ < 8)
            {
                var step = Opening[_openingIndex];
                if (w.Time < step.At) return false;
                if (OpeningDone(s, step)) { _openingIndex++; _openingBlocked = 0f; continue; }

                if (OpeningDo(w, s, step)) { _openingBlocked = 0f; return true; }

                // 前置条件没满足（兵营还在盖、没有空闲农民）不算"卡住"：
                // 这时跳步会把"造 6 个兵"在兵营盖好之前就跳掉（实测 180 秒 0 兵）。
                if (OpeningPrereqMissing(w, s, step)) return false;

                _openingBlocked += 0.5f;
                if (_openingBlocked < 15f) return false;

                _openingIndex++;          // 卡太久：跳过这一步
                _openingBlocked = 0f;
            }

            if (_openingIndex >= Opening.Count && OpeningFinishedAt < 0f) OpeningFinishedAt = w.Time;
            return false;
        }

        private bool OpeningDone(Situation s, OpeningStep step)
        {
            switch (step.Kind)
            {
                case OpeningKind.Peasant: return s.Peasants >= step.Count;
                case OpeningKind.House: return s.Houses >= step.Count;
                case OpeningKind.Farm: return s.Farms >= step.Count;
                case OpeningKind.Barracks: return s.Barracks >= step.Count;
                case OpeningKind.Tower: return s.Towers >= step.Count;
                case OpeningKind.Soldier: return s.Soldiers >= step.Count;
                case OpeningKind.Archer: return s.Archers >= step.Count;
                case OpeningKind.Spearman: return s.Spears >= step.Count;
                case OpeningKind.Cavalry: return s.Cavalry >= step.Count;
            }
            return true;
        }

        private bool OpeningDo(World w, Situation s, OpeningStep step)
        {
            switch (step.Kind)
            {
                case OpeningKind.Peasant:
                    return w.CanAfford(Team, UnitType.Peasant)
                        && w.HasPopRoom(Team, UnitType.Peasant)
                        && s.Castle != null
                        && w.CommandTrain(s.Castle.Id, UnitType.Peasant);

                case OpeningKind.House: return TryBuild(w, BuildingType.House);
                case OpeningKind.Farm: return TryBuild(w, BuildingType.Farm);
                case OpeningKind.Barracks: return TryBuild(w, BuildingType.Barracks);
                case OpeningKind.Tower: return TryBuild(w, BuildingType.Tower);

                default:
                    {
                        var t = UnitOf(step.Kind);
                        if (!w.CanAfford(Team, t) || !w.HasPopRoom(Team, t)) return false;
                        var b = ShortestBarracks(w);
                        return b != null && w.CommandTrain(b.Id, t);
                    }
            }
        }

        /// <summary>这一步"还没条件做"（而不是"资源不够"）。</summary>
        private bool OpeningPrereqMissing(World w, Situation s, OpeningStep step)
        {
            switch (step.Kind)
            {
                case OpeningKind.Peasant:
                    return s.Castle == null || s.Castle.Queue.Count >= Defs.QueueCapacity;

                case OpeningKind.House:
                case OpeningKind.Farm:
                case OpeningKind.Barracks:
                case OpeningKind.Tower:
                    return PickBuilder(w, s.Castle != null ? s.Castle.X : 0f,
                                          s.Castle != null ? s.Castle.Z : 0f) == null;

                default:
                    return ShortestBarracks(w) == null;
            }
        }

        private static UnitType UnitOf(OpeningKind k)
        {
            switch (k)
            {
                case OpeningKind.Archer: return UnitType.Archer;
                case OpeningKind.Spearman: return UnitType.Spearman;
                case OpeningKind.Cavalry: return UnitType.Cavalry;
                default: return UnitType.Soldier;
            }
        }

        /// <summary>队列最短的兵营（多兵营时轮流下单，2 号营才不是摆设）。</summary>
        private Building ShortestBarracks(World w)
        {
            Building best = null;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || !b.Complete || b.Team != Team || b.Type != BuildingType.Barracks) continue;
                if (b.Queue.Count >= Defs.QueueCapacity) continue;
                if (best == null || b.Queue.Count < best.Queue.Count) best = b;
            }
            return best;
        }

        // ==================== 采集 ====================

        /// <summary>
        /// 某类资源还剩多少、还要多久见底。每 3 秒（随采集改派）重算一次。
        ///
        /// 为什么需要这个：AI 原来只看"库存够不够"，完全不知道**矿本身**快空了。
        /// 一整类资源被采光时，十个农民会同时变成待命，再等 3 秒的改派 ——
        /// 中间那几十秒是白扔的。
        /// </summary>
        private struct KindOutlook
        {
            /// <summary>还有余量的点数。</summary>
            public int Points;
            /// <summary>总余量。</summary>
            public float Amount;
            /// <summary>正在采的人数（矿上的 Gatherers 计数）。</summary>
            public int Gatherers;
            /// <summary>净消耗（每秒被采走 - 每秒再生）。</summary>
            public float NetPerSec;
            /// <summary>按当前净消耗，还有多少秒见底；不消耗时是无穷。</summary>
            public float SecondsLeft;
        }

        private readonly KindOutlook[] _outlook = new KindOutlook[3];

        /// <summary>
        /// 扫一遍地图上所有资源点，算出"金/木/石 各自还能撑多久"。
        ///
        /// 净消耗用的就是采集速率表（`Defs.GatherRateFor`）× 矿上的实际人数 × 仓库光环，
        /// 再减掉再生 —— 和 `World.EstimateRate` 是同一套口径，所以两边数字对得上。
        /// </summary>
        private void UpdateOutlook(World w)
        {
            for (int k = 0; k < 3; k++) _outlook[k] = default;

            for (int i = 0; i < w.Nodes.Count; i++)
            {
                var n = w.Nodes[i];
                if (!n.Alive || n.Amount <= 0f) continue;

                int k = (int)n.Kind;
                var o = _outlook[k];
                o.Points++;
                o.Amount += n.Amount;
                o.Gatherers += n.Gatherers;

                // 净消耗要按**有效人手**算：一个点只有 3 个全额采集位，
                // 挤上去的第 4 个人几乎不增加总产量（World 里按 3/N 打折）。
                int effective = n.Gatherers > Defs.NodeGatherSlots ? Defs.NodeGatherSlots : n.Gatherers;
                o.NetPerSec += effective * Defs.GatherRateFor(n.Kind) * w.GatherBonus(Team, n.X, n.Z)
                               - Defs.NodeRegenPerSecond;
                _outlook[k] = o;
            }

            for (int k = 0; k < 3; k++)
            {
                var o = _outlook[k];
                o.SecondsLeft = o.NetPerSec > 0.01f ? o.Amount / o.NetPerSec : float.MaxValue;
                if (o.Points == 0) o.SecondsLeft = 0f;
                _outlook[k] = o;
            }
        }

        /// <summary>这种资源还有多少秒被采光（供调试/测试读）。</summary>
        public float SecondsUntilEmpty(ResType kind) { return _outlook[(int)kind].SecondsLeft; }

        /// <summary>这种资源还有几个点有余量。</summary>
        public int NodePointsOf(ResType kind) { return _outlook[(int)kind].Points; }

        /// <summary>
        /// 挑一个**还有余量、而且没被挤满**的同类矿。
        ///
        /// 原来直接调 `NearestNode`：所有空闲农民按距离挑，全扑到最近的那一个点上。
        /// 一个点只有 3 个"全额"采集位，第 4 个人开始效率按 3/N 打折 ——
        /// 实测最多挤到 6 个人（此时每人只有一半效率，等于白扔 3 个人的产能）。
        /// </summary>
        private ResNode PickNodeFor(World w, ResType kind, float x, float z)
        {
            // 别把农民派到"敌人主城 14 米以内"的矿上去（2026-12-12）：
            // `peace` 探针里出现过"10 个农民贴着玩家主城挖矿、家里仓库 0 座"——
            // 和平期没有战斗，AI 就一路往中间/对面走，等和平期一结束这批人全是白送的。
            var foeCastle = NearestFoeCastle(w);

            ResNode best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < w.Nodes.Count; i++)
            {
                var n = w.Nodes[i];
                if (!n.Alive || n.Amount <= 0f || n.Kind != kind) continue;
                if (foeCastle != null && n.DistTo(foeCastle) < 14f) continue;

                float score = n.DistTo(x, z);
                if (n.Gatherers >= Defs.NodeGatherSlots) score += 25f;   // 挤满：宁可多走 25 米
                else score += n.Gatherers * 3f;                          // 已经有人在采，稍微便宜点

                if (score < bestScore) { bestScore = score; best = n; }
            }

            // 极端情况（整张图只剩敌人家门口那点矿）：宁可去挖，也别站着不动
            if (best == null && foeCastle != null)
            {
                for (int i = 0; i < w.Nodes.Count; i++)
                {
                    var n = w.Nodes[i];
                    if (!n.Alive || n.Amount <= 0f || n.Kind != kind) continue;
                    float score = n.DistTo(x, z) + (n.Gatherers >= Defs.NodeGatherSlots ? 25f : n.Gatherers * 3f);
                    if (score < bestScore) { bestScore = score; best = n; }
                }
            }

            return best;
        }

        /// <summary>
        /// 这类资源还值不值得再派人过去。
        /// 见底 < 60 秒时降权（派过去几十秒就要重新找活），但**库存真的很缺时照派** ——
        /// 剩下的那点也要抢回来，不然连兵都造不出来。
        /// </summary>
        private float RiskFactor(ResType kind, int bank)
        {
            var o = _outlook[(int)kind];
            if (o.Points == 0) return 0f;
            if (o.SecondsLeft > 60f) return 1f;
            if (bank < 120) return 1f;
            return 0.25f;
        }

        /// <summary>
        /// 木头想攒到多少。
        ///
        /// 还在盖东西（房子没到数 / 兵营不足 / 农场不足）时要 **320** —— 房子 50、农场 60、兵营 150 全吃木头，
        /// 200 的目标几乎永远被下一张小单吃掉，于是"想盖的永远差一点"。等不用盖了再降回 200。
        /// </summary>
        private int WoodGoal(World w)
        {
            bool building = w.CountBuildings(Team, BuildingType.House) < HouseTargetFor(w)
                         || w.CountBuildings(Team, BuildingType.Barracks) < 2
                         || w.CountBuildings(Team, BuildingType.Farm) < FarmTargetFor(w);
            return building ? 320 : 200;
        }

        /// <summary>
        /// 需求驱动 + 改派：缺口 ÷ 收入 ÷ 人手 决定优先级；
        /// 已经在采某种资源但那种资源过剩时，把 1~3 个人挪去更缺的。
        /// </summary>
        private void RebalanceGatherers(World w)
        {
            if (w.GameOver) return;
            var p = w.Players[(int)Team];

            UpdateOutlook(w);

            int golders = 0, wooders = 0, stoners = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;

                var n = w.GetEntity(u.TargetId) as ResNode;

                // 农场打工的不算"采集者"，否则会被当成在采金而误判配比
                var fb = n == null ? w.GetEntity(u.TargetId) as Building : null;
                if (fb != null && fb.Type == BuildingType.Farm) continue;

                ResType k = n != null ? n.Kind : u.CarryKind;
                if (k == ResType.Gold) golders++;
                else if (k == ResType.Wood) wooders++;
                else stoners++;
            }

            // 0) 农场先派人：空农场只有一半产出，这是农业的核心机制
            AssignFarmWorkers(w);

            // 0.5) 二矿扩张：家门口的金快采完了，去远处最富的那片矿建仓库、派人
            Expand(w);

            // 0.6) 把"贴着敌人主城挖矿"的农民撤回来（2026-12-12）：
            // 和平期里 AI 会把农民一路派到对面家门口，和平一结束这些人就是白送的；
            // 而且他们会占住"远处散点"，让分矿判定以为没人需要仓库。
            var foeCastle = NearestFoeCastle(w);
            if (foeCastle != null)
            {
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                    if (u.State != UnitState.Gathering && u.State != UnitState.Returning) continue;
                    var n = w.GetEntity(u.TargetId) as ResNode;
                    if (n == null || !n.Alive || n.DistTo(foeCastle) >= 14f) continue;

                    var safe = PickNodeFor(w, n.Kind, u.X, u.Z);
                    if (safe != null) w.CommandGather(new List<int>(1) { u.Id }, safe.Id);
                    else { u.State = UnitState.Idle; u.TargetId = -1; }
                }
            }

            // 1) 闲置农民先派活
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Idle) continue;

                ResType kind = PickResource(w, p, golders, wooders, stoners);
                if (kind == ResType.Gold) golders++;
                else if (kind == ResType.Wood) wooders++;
                else stoners++;

                var node = PickNodeFor(w, kind, u.X, u.Z);
                if (node == null) continue;
                w.CommandGather(new List<int>(1) { u.Id }, node.Id);
            }

            // 2) 已在采的做再平衡：**按"未来 120 秒的支出"算目标人数**。
            //
            // 旧版是"缺口占比 vs 实际占比"，差值 > 0.18 才动人。问题是三边缺口都不大时
            // （金 20、木 104、粮 21 这种"刚好差一点"的状态）差值永远到不了 0.18，
            // 于是 10 个挖金 / 4 个砍树 / 0 个采石的配比一路维持到结束 —— 实测 600 秒就是这样。
            int total = golders + wooders + stoners;
            if (total < 4) return;

            var plan = PlanWorkers(w);
            int gapGold = plan.Gold - golders;
            int gapWood = plan.Wood - wooders;
            int gapStone = plan.Stone - stoners;

            ResType scarce, surplus;
            int bestGap, worstGap;
            if (gapGold >= gapWood && gapGold >= gapStone) { scarce = ResType.Gold; bestGap = gapGold; }
            else if (gapWood >= gapStone) { scarce = ResType.Wood; bestGap = gapWood; }
            else { scarce = ResType.Stone; bestGap = gapStone; }

            if (gapGold <= gapWood && gapGold <= gapStone) { surplus = ResType.Gold; worstGap = gapGold; }
            else if (gapWood <= gapStone) { surplus = ResType.Wood; worstGap = gapWood; }
            else { surplus = ResType.Stone; worstGap = gapStone; }

            // 谁都不缺（bestGap ≤ 0）= 人手够了，别再折腾；
            // 没人富余（worstGap ≥ 0）= 总人手不够，该加农民而不是挪人。
            if (bestGap <= 0 || worstGap >= 0 || scarce == surplus) return;

            int movers = Math.Min(Math.Min(bestGap, -worstGap), 3);
            for (int k = 0; k < movers; k++)
            {
                var peasant = FindGatherer(w, surplus, RetentionRadius);
                if (peasant == null) return;
                var node = PickNodeFor(w, scarce, peasant.X, peasant.Z);
                if (node == null) return;
                w.CommandGather(new List<int>(1) { peasant.Id }, node.Id);
            }

            // 3) 快采空的资源别继续堆人。
            //
            // 剩下的量 60 秒内就能采完时，多出来的人现在就该走 —— 否则整类矿一采光，
            // 十几个农民会在同一秒变成待命，白等下一轮改派。
            // 但**库存真的很缺**时不撤：剩下的那点也要抢回来。
            for (int k = 0; k < 3; k++)
            {
                var o = _outlook[k];
                if (o.Points == 0 || o.SecondsLeft > 60f) continue;

                float per = Math.Max(0.1f, Defs.GatherRateFor((ResType)k));
                int keep = Math.Max(1, (int)(o.Amount / (per * 60f)));   // 60 秒能采完的量只需要这么多人
                if (o.Gatherers <= keep) continue;
                if (BankOf(p, (ResType)k) < 150) continue;

                ResType other = NextNeed(w, p, (ResType)k);
                if (other == (ResType)k) continue;

                var mover = FindGatherer(w, (ResType)k, RetentionRadius);
                if (mover == null) continue;
                var node = PickNodeFor(w, other, mover.X, mover.Z);
                if (node == null) continue;

                w.CommandGather(new List<int>(1) { mover.Id }, node.Id);
                break;   // 一拍只挪一个，避免整类资源瞬间空掉
            }
        }

        private static int BankOf(PlayerState p, ResType k)
        {
            return k == ResType.Gold ? p.Gold : (k == ResType.Wood ? p.Wood : p.Stone);
        }

        /// <summary>除 except 之外最该去的资源（同样按缺口÷收入排序，并考虑快采空的降权）。</summary>
        private ResType NextNeed(World w, PlayerState p, ResType except)
        {
            float g = except == ResType.Gold ? -1f
                    : Math.Max(0f, 250f - p.Gold) / (w.Income[(int)Team, 0] + 0.05f)
                      * RiskFactor(ResType.Gold, p.Gold);
            float wd = except == ResType.Wood ? -1f
                    : Math.Max(0f, WoodGoal(w) - p.Wood) / (w.Income[(int)Team, 1] + 0.05f)
                      * RiskFactor(ResType.Wood, p.Wood);
            float s = except == ResType.Stone ? -1f
                    : (w.CountBuildings(Team, BuildingType.Tower) < TowerTarget ? Math.Max(0f, 90f - p.Stone) : 0f)
                      / (w.Income[(int)Team, 2] + 0.05f) * RiskFactor(ResType.Stone, p.Stone);

            if (s >= g && s >= wd) return ResType.Stone;
            if (wd >= g) return ResType.Wood;
            return ResType.Gold;
        }

        // ---------------- 采集配比：按"未来 120 秒要花多少"算人手 ----------------
        //
        // 2026-12-04 改。原来用的是**库存**目标（`250 - 金`、`320 - 木`），两个毛病：
        //   1. 库存刚好卡在目标线附近时，三边缺口都不大，改派永远不触发 ——
        //      实测 600 秒时金 20 / 木 104，10 个挖金、4 个砍树，`worstDef > -0.18`
        //      这道闸门把改派挡死，谁都不动；
        //   2. 建筑的木头支出是**持续**的（10 人口 = 50 木房子、农场 60、兵营 150），
        //      库存目标完全看不见"接下来还要花"的那部分。
        // 现在改成流水账：先算 120 秒内要花多少木/金/石、要吃多少粮，再折算成"需要几个人"。

        private const float PlanWindow = 120f;

        /// <summary>
        /// 名义采集速率要扣掉走路和往返。实测 4 人砍树 108 木/分 → 27 木/人/分，
        /// 名义是 0.70×60 = 42 木/分，效率 0.64，取 0.62 保守一点。
        /// </summary>
        private const float GatherEfficiency = 0.62f;

        /// <summary>农场工人的实际产粮（名义 0.45/秒，扣掉走路约 0.38）。</summary>
        private const float FarmWorkerEffective = 0.40f;

        /// <summary>
        /// 改派时**不动**离主城超过这个距离的农民。扩张派出去的人通常离家 40 米开外，
        /// 一挪回门口的富矿，分矿就白开了（`expand` 探针就是这么红的）。
        /// </summary>
        private const float RetentionRadius = 22f;

        private struct WorkerPlan
        {
            public int Farm, Gold, Wood, Stone;       // 想要的人数（Farm 也占人手）
            public float FoodSpend, GoldSpend, WoodSpend, StoneSpend;
        }

        /// <summary>
        /// 把"未来 120 秒的支出"折成"该派几个人"。
        ///
        /// 顺序很关键：**先算农场要几个人**（粮食只来自农场里的农民，见 World.UpdateBuildings），
        /// 剩下的才分给金/木/石。人手不够时按比例缩，并保留"木头 2 人、金 3 人"的保底。
        /// </summary>
        private WorkerPlan PlanWorkers(World w)
        {
            var plan = new WorkerPlan();
            var p = w.Players[(int)Team];

            int farms = w.CountBuildings(Team, BuildingType.Farm);
            int houses = w.CountBuildings(Team, BuildingType.House);
            int rax = w.CountBuildings(Team, BuildingType.Barracks);
            int towers = w.CountBuildings(Team, BuildingType.Tower);
            int peasants = s_Peasants(w);

            // ---- 木头：还欠着的建筑 + 一张小单的保险 ----
            float wood = 40f;
            int dh = HouseTargetFor(w) - houses;
            int df = FarmTargetFor(w) - farms;
            int db = Math.Max(0, WantBarracks(w) - rax);
            int dt = Math.Max(0, TowerTarget - towers);
            if (dh > 0) wood += dh * Defs.Building(BuildingType.House).CostWood;
            if (df > 0) wood += df * Defs.Building(BuildingType.Farm).CostWood;
            if (db > 0) wood += db * Defs.Building(BuildingType.Barracks).CostWood;
            if (dt > 0) wood += dt * Defs.Building(BuildingType.Tower).CostWood;

            // 二矿：家门口的金矿快采完了，就得给仓库留一份木头。
            // 不算进来会怎样：流水账把木头全部分给房子/农场/兵营，仓库那 60 木永远攒不出来
            // （实测 `expand`：300 秒时木 0，仓库连地基都没下）。
            var homeCastle = w.NearestCastle(Team, 0f, 0f);
            if (homeCastle != null && w.Time > 200f)
            {
                float homeGold = 0f;
                for (int i = 0; i < w.Nodes.Count; i++)
                {
                    var n = w.Nodes[i];
                    if (!n.Alive || n.Kind != ResType.Gold) continue;
                    if (n.DistTo(homeCastle) > 25f) continue;
                    homeGold += n.Amount;
                }
                if (homeGold < 1200f) wood += Defs.Building(BuildingType.Warehouse).CostWood;
            }

            plan.WoodSpend = wood;

            // ---- 金 / 粮：这 120 秒想造出来的兵 ----
            //
            // 三个上限取最小：① 军队目标的缺口 ② 兵营产能 ③ 手上 + 这段时间能挣到的金。
            // ③ 不能省：只按产能算会得出"这 120 秒能造 12 个兵"，于是把一半农民赶去种田，
            // 结果金根本不够、兵造不出来，粮也白产（实测 300 秒时 15 个农民有 8 个在种田）。
            int army = CountArmyField(w);
            int capacity = Math.Max(1, rax) * 6;      // 一座兵营 120 秒最多 6 个（14 秒一个）

            float avgGold = AvgCost(true), avgFood = AvgCost(false);
            float goldNow = p.Gold + w.Income[(int)Team, 0] * PlanWindow * 0.9f;
            int affordable = (int)Math.Floor(goldNow / Math.Max(1f, avgGold));
            int buildable = Math.Min(Math.Min(Math.Max(0, ArmyTargetFor(w) - army), capacity), affordable);

            // 农民：主城 10 秒一个，120 秒最多 12 个
            int peasWant = Math.Min(Math.Min(Math.Max(0, PeasantTargetFor(w) - peasants), 10), 12);

            float gold = buildable * avgGold;
            float food = buildable * avgFood + peasWant * Defs.Unit(UnitType.Peasant).CostFood + 40f;

            // 升级是纯金支出
            if (PickUpgradeTarget(w) != UnitType.Peasant) gold += 100f;

            float stone = Math.Max(0, TowerTarget - towers) * Defs.Building(BuildingType.Tower).CostStone;

            // 建筑升级也要石头（主城/兵营每级 80）。以前这里只算箭塔：
            // 龟缩性格的塔一造完、或者激进性格 TowerTarget=0 时，plan.Stone 恒为 0 → 没人采石 →
            // 石头整局是 0 → 「石 ≥ 80」永远不成立 → AI 的建筑等级永远停在 Lv1。
            // 2026-12-07 实测：30 分钟模拟，主城/兵营全 Lv1、石头一直 0。
            if (army >= 8 && p.Wood >= 200f) stone += 80f;

            // ---- 扣掉库存 ----
            // 库存就是"已经挣到手的钱"，不扣掉会把农民过量赶去种田（粮库存 200 一点没算）。
            // 但留一点缓冲，别把库存花到 0 才想起来补人。
            wood = Math.Max(0f, wood - Math.Max(0f, p.Wood - 30f));
            gold = Math.Max(0f, gold - Math.Max(0f, p.Gold - 50f));
            food = Math.Max(0f, food - Math.Max(0f, p.Food - 70f));
            stone = Math.Max(0f, stone - Math.Max(0f, p.Stone - 20f));

            plan.GoldSpend = gold;
            plan.FoodSpend = food;
            plan.WoodSpend = wood;
            plan.StoneSpend = stone;

            // ---- 农场：粮食**只**来自农场里的农民（空农场不产粮）----
            int farmWorkers = (int)Math.Ceiling(food / PlanWindow / FarmWorkerEffective);
            // 一座农场 2 个全额工位，超出的收益减半，不值得
            plan.Farm = Math.Clamp(farmWorkers, 0, farms * Defs.FarmWorkerSlots);

            // ---- 剩下的分给金 / 木 / 石 ----
            int rest = Math.Max(0, peasants - plan.Farm);

            float yGold = SimTuning.GatherRate[0] * GatherEfficiency * PlanWindow;
            float yWood = SimTuning.GatherRate[1] * GatherEfficiency * PlanWindow;
            float yStone = SimTuning.GatherRate[2] * GatherEfficiency * PlanWindow;

            int wg = (int)Math.Ceiling(gold / yGold);
            int ww = (int)Math.Ceiling(wood / yWood);
            int ws = (int)Math.Ceiling(stone / yStone);

            // 采光的种类不再派人
            if (_outlook[(int)ResType.Gold].Points == 0) wg = 0;
            if (_outlook[(int)ResType.Wood].Points == 0) ww = 0;
            if (_outlook[(int)ResType.Stone].Points == 0) ws = 0;

            // 记下"本来想要几个"，缩放之后要按它保底
            bool wantStone = ws > 0, wantWood = ww > 0;

            // 保底：木头 2 个（随时补房子/农场），金 3 个（兵和升级都吃金）
            if (ww > 0 && ww < 2) ww = 2;
            if (wg > 0 && wg < 3) wg = 3;

            int sum = wg + ww + ws;
            if (sum > rest && sum > 0)
            {
                float k = rest / (float)sum;
                wg = (int)Math.Floor(wg * k);
                ww = (int)Math.Floor(ww * k);
                ws = (int)Math.Floor(ws * k);

                // 缩完之后把"最该有的"补回来：石头被舍成 0，塔就永远立不起来
                if (wantStone && ws == 0 && rest >= 4) { ws = 1; if (wg > 2) wg--; else if (ww > 2) ww--; }
                if (wantWood && ww == 0 && rest >= 4) { ww = 1; if (wg > 2) wg--; }

                int left = rest - (wg + ww + ws);
                while (left-- > 0)
                {
                    if (wg > ww && wg > ws) wg++;
                    else if (ww >= ws) ww++;
                    else ws++;
                }

                // 石头最容易被舍掉：一个人 120 秒只产 33 石，而一座塔要 60 石。
                // 有塔要立的时候保底 2 个人，否则"差 60 石"会一直拖到 300 秒还没解决
                // （`stances` 里均衡的 1 座塔就是这么丢的）。
                if (wantStone && rest >= 5 && ws < 2)
                {
                    int add = 2 - ws;
                    while (add-- > 0) { if (wg > 2) wg--; else if (ww > 2) ww--; ws++; }
                }
            }

            plan.Gold = wg;
            plan.Wood = ww;
            plan.Stone = ws;
            return plan;
        }

        /// <summary>按当前兵种计划算平均造价（金 / 粮）。没配比时给个中庸值。</summary>
        private float AvgCost(bool gold)
        {
            float sum = 0f, wsum = 0f;
            for (int i = 1; i <= 4; i++)
            {
                float wt = _weight[i];
                if (wt <= 0f) continue;
                var d = Defs.Units[i];
                sum += wt * (gold ? d.CostGold : d.CostFood);
                wsum += wt;
            }
            return wsum > 0.01f ? sum / wsum : (gold ? 40f : 20f);
        }

        /// <summary>场上的军事单位（不含队列）。</summary>
        private int CountArmyField(World w)
        {
            int n = 0;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (u.Alive && u.Team == Team && u.IsMilitary) n++;
            }
            return n;
        }

        /// <summary>该有几座兵营。军事规模用参数传（生产用含队列的数，配比用场上的数）。</summary>
        private int WantBarracks(World w, int military)
        {
            int armyTarget = ArmyTargetFor(w);
            int want = 1;
            if (armyTarget >= BarracksTwoAtArmy || military >= 8) want = 2;
            if (armyTarget >= 30 || military >= 20) want = Math.Min(want + 1, BarracksCap);
            // 资源过剩时目标军队可能被抬到 200+；4 座兵营的产出根本吃不完库存。
            // 允许按目标规模建到 10 座；标准局资源低于过剩阈值，仍按原 BarracksCap。
            if (IsSurplusRich(w))
            {
                int richWant = Math.Min(10, 2 + armyTarget / 30);
                if (richWant > want) want = richWant;
            }
            return want;
        }

        private int WantBarracks(World w) { return WantBarracks(w, CountArmyField(w)); }

        /// <summary>闲置农民该去干什么：挑"离目标人数差得最多"的那一种。</summary>
        private ResType PickResource(World w, PlayerState p, int golders, int wooders, int stoners)
        {
            var plan = PlanWorkers(w);
            int gGap = plan.Gold - golders;
            int wGap = plan.Wood - wooders;
            int sGap = plan.Stone - stoners;

            if (sGap > 0 && sGap >= gGap && sGap >= wGap) return ResType.Stone;
            if (wGap >= gGap) return ResType.Wood;
            return ResType.Gold;
        }

        /// <summary>
        /// 给农场派工人（每座最多 2 个全额工人，见 Defs.FarmWorkerSlots）。
        /// 抽调顺序：闲置农民 → 石料采集者（石头通常富余）→ 金/木里库存多的那个。
        /// 采集人数太少（&lt; 7）时只派闲置的，不抽正在干活的人 —— 否则会把经济抽穿。
        ///
        /// **关键是"按缺口派人"**：一座有 2 个工人的农场产 1.4 食/秒，比一个农民高得多，
        /// 所以一旦按"每座农场都塞满"来派，人力会被农场吸干 ——
        /// 实测后果是木头永远卡在 100，兵营（150 木）造不出来，AI 4 分钟一个兵都没有。
        /// 所以：粮食低于 260 才填满，富余时每座只留 1 个，木头告急时把农场的全部抽去砍树。
        /// </summary>
        private void AssignFarmWorkers(World w)
        {
            int farms = 0, working = 0, gatherers = 0;

            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (b.Alive && b.Team == Team && b.Complete && b.Type == BuildingType.Farm) farms++;
            }
            if (farms == 0) return;

            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering) continue;

                gatherers++;
                var b = w.GetEntity(u.TargetId) as Building;
                if (b != null && b.Type == BuildingType.Farm) working++;
            }

            var p = w.Players[(int)Team];

            // 目标人数由"未来 120 秒要吃多少粮"算出来（见 PlanWorkers），
            // 不再用"粮食富余就每座留 1 个 / 木头 <120 就砍到每座 1 个"这种库存规则 ——
            // 那条规则在 600 秒时把农场从 2 人/座压到 1 人/座，产粮直接腰斩。
            //
            // 注意粮食**只**来自农场里的农民（`World.UpdateBuildings`：空农场不产粮），
            // 所以 want 不能是 0 而粮食又有缺口。
            int want = PlanWorkers(w).Farm;
            if (want < farms && p.Food < 60) want = farms;   // 粮见底时每座至少留 1 个，别踩死循环

            // 2026-12-12（玩家回放）：空农场不产粮，但 AI 在"军队已满、粮还够今天"时
            // 会把农场全部抽空 —— 画面就是"6 座农场、0 个农民、粮食一动不动、木成山"。
            // 规则：**人口还有空位**（能继续造兵）或粮食没到 300 时，每座农场至少留 1 个工人，
            // 让粮仓继续长（最多 6 个，别把金矿/木材的人抽干）。
            int armyRoom = Math.Max(0, p.PopCap - p.Pop);
            int foodTarget = armyRoom > 6 ? 600 : 300;
            if (p.Food < foodTarget) want = Math.Max(want, Math.Min(farms, 6));

            if (working > want)
            {
                // 抽人回来：优先补最缺的那种资源
                ResType need = p.Wood < 150 ? ResType.Wood : (p.Gold < 150 ? ResType.Gold : ResType.Wood);
                for (int k = working; k > want; k--)
                {
                    var u = FindFarmWorker(w);
                    if (u == null) return;
                    var node = PickNodeFor(w, need, u.X, u.Z);
                    if (node == null) return;
                    w.CommandGather(new List<int>(1) { u.Id }, node.Id);
                }
                return;
            }

            int need2 = want - working;
            if (need2 <= 0) return;

            for (int k = 0; k < need2; k++)
            {
                Unit pick = null;

                for (int i = 0; i < w.Units.Count && pick == null; i++)
                {
                    var u = w.Units[i];
                    if (u.Alive && u.Team == Team && u.Type == UnitType.Peasant && u.State == UnitState.Idle) pick = u;
                }

                if (pick == null && (gatherers > 7 || p.Food < 100))
                    pick = FindGatherer(w, ResType.Stone, RetentionRadius);
                if (pick == null && (gatherers > 9 || p.Food < 100))
                    pick = FindGatherer(w, p.Gold >= p.Wood ? ResType.Gold : ResType.Wood, RetentionRadius);

                // 为什么加了 `p.Food < 100` 这两个口子：
                // 激进性格前期正好 8 个农民，`gatherers > 7` 只放行"抽石匠"，
                // 而它压根没有石匠；`gatherers > 9` 又够不到 —— 于是农场盖好了却**一个人都不派**。
                // 实测 180 秒时 3 座农场、0 个工人、每分钟产粮 0，第一波兵送完就再也造不出兵。

                if (pick == null) return;

                var farm = NearestOwnFarm(w, pick.X, pick.Z);
                if (farm == null) return;

                w.CommandGather(new List<int>(1) { pick.Id }, farm.Id);
            }
        }

        /// <summary>随便找一个正在农场打工的农民。</summary>
        private Unit FindFarmWorker(World w)
        {
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering) continue;
                var b = w.GetEntity(u.TargetId) as Building;
                if (b != null && b.Type == BuildingType.Farm) return u;
            }
            return null;
        }

        private Building NearestOwnFarm(World w, float x, float z)
        {
            Building best = null;
            float bd = float.MaxValue;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || b.Team != Team || !b.Complete || b.Type != BuildingType.Farm) continue;
                float d = b.DistTo(x, z);
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }

        /// <summary>
        /// 找一个正在采 <paramref name="kind"/> 的农民。
        ///
        /// <paramref name="maxHomeDist"/> 用来保护**分矿的人**：扩张派出去的农民离家 40 多米，
        /// 如果改派时把他当普通矿工挑走，一挪回门口的家矿，分矿就白开了
        /// （`expand` 探针：仓库建好了，远处矿上 0 个人）。
        /// </summary>
        private Unit FindGatherer(World w, ResType kind, float maxHomeDist = float.MaxValue)
        {
            var home = maxHomeDist < float.MaxValue ? w.NearestCastle(Team, 0f, 0f) : null;
            Unit carrying = null;
            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;
                if (u.State != UnitState.Gathering) continue;

                var n = w.GetEntity(u.TargetId) as ResNode;
                // 农场工人不算"某类资源的采集者"：他们的 TargetId 是建筑，
                // 老代码退化成 `u.CarryKind == kind`，于是一个"以前挖过金、现在在农场"的农民
                // 会被当成金矿工抽走 —— 农场被抽空，粮食立刻停（2026-12-12 回放里
                // "木堆成山、食物/金币见底、没人采集"很可能就是这条）。
                if (n == null) continue;

                bool matches = n.Kind == kind;
                if (!matches) continue;

                // 分矿的人（正在往远处的矿走，或者已经在远处）不要动
                if (home != null)
                {
                    if (u.DistTo(home.X, home.Z) > maxHomeDist) continue;
                    if (n != null && n.DistTo(home.X, home.Z) > maxHomeDist) continue;
                }

                if (u.Carry < 0.1f) return u;
                if (carrying == null) carrying = u;
            }
            return carrying;
        }

        // ==================== 建造 ====================

        /// <summary>
        /// 在**主城周围**找一块空地盖房，然后派离主城最近的农民去造。
        ///
        /// 两条被实测逼出来的限制：
        ///   1. 以主城为中心找地，而不是以"挑中的那个农民"为中心 —— 农民可能在地图另一端采石，
        ///      房子会盖到矿区去，基地散成一地；
        ///   2. **只往背对敌人的半平面扩**，且离主城至少 4 格 —— 房子把主城围成一圈之后，
        ///      自家农民回不了交货点，13 个农民卡在"运回"状态，收入直接归零（实测）。
        /// </summary>
        private bool TryBuild(World w, BuildingType type)
        {
            var castle = w.NearestCastle(Team, 0f, 0f);
            float cx = castle != null ? castle.X : 0f;
            float cz = castle != null ? castle.Z : 0f;

            var builder = PickBuilder(w, cx, cz);
            if (builder == null) return false;

            // 朝敌方主城的方向：这个方向上的一个扇区要留空，当"城门走廊"
            float dirX = 0f, dirZ = 0f;
            var foe = NearestFoeCastle(w);
            if (foe != null && castle != null)
            {
                dirX = foe.X - castle.X;
                dirZ = foe.Z - castle.Z;
                float len = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
                if (len > 0.01f) { dirX /= len; dirZ /= len; }
                else { dirX = 0f; dirZ = 0f; }
            }

            int cells = Defs.Building(type).Footprint;
            w.Map.WorldToCell(cx, cz, out int bx, out int by);

            for (int r = 4; r <= 16; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Abs(dx) != r && Math.Abs(dy) != r) continue;

                        int gx = bx + dx, gy = by + dy;
                        if (!CanPlace(w, gx, gy, cells)) continue;

                        if (dirX != 0f || dirZ != 0f)
                        {
                            float wx, wz;
                            w.Map.CellToWorld(gx, gy, out wx, out wz);
                            float ox = wx - cx, oz = wz - cz;
                            float len = (float)Math.Sqrt(ox * ox + oz * oz);
                            // cos > 0.75 ≈ 正对敌方 ±41° 的扇区：留空当"城门走廊"。
                            // 全方向都能盖，但家门口这条路不许堵 —— 堵上之后自家农民回不了交货点。
                            if (len > 0.01f && (ox * dirX + oz * dirZ) / len > 0.75f) continue;
                        }

                        return w.CommandBuild(builder.Id, type, gx, gy);
                    }
                }
            }
            return false;
        }

        private static bool CanPlace(World w, int gx, int gy, int cells)
        {
            BuildingFootprint.Bounds(cells, gx, gy, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (!w.Map.InBounds(x, y)) return false;
                    if (!w.Map.IsPassable(x, y)) return false;
                    if (w.Map.IsBlocked(x, y)) return false;
                }
            }
            return true;
        }

        /// <summary>
        /// 挑一个造房子的农民：优先**闲置**的，其次是离目标最近的那个。
        /// 有农民正在造 → 返回 null（一次只造一座，避免把人力全压在工地上）。
        /// </summary>
        private Unit PickBuilder(World w, float x, float z)
        {
            Unit idle = null;
            Unit near = null;
            float idleDist = float.MaxValue;
            float nearDist = float.MaxValue;

            for (int i = 0; i < w.Units.Count; i++)
            {
                var u = w.Units[i];
                if (!u.Alive || u.Team != Team || u.Type != UnitType.Peasant) continue;

                // 2026-12-12（回放诊断）：老代码是"只要有一个人在施工就 return null"——
                // 于是一个农民在盖仓库/房子的 10 秒里，AI **不能开始任何新建筑**；
                // 如果那个人永远在排队盖东西，整个 AI 就锁死在"不盖房、不盖农场"。
                // 回放 20261212-152501 的 3 号槽位就是这样：6 个农民全在砍木头、
                // 人口 14/15 卡死、0 座农场、食物 20、木头上千。
                if (u.State == UnitState.Building) continue;

                float d = u.DistTo(x, z);
                if (u.State == UnitState.Idle)
                {
                    if (d < idleDist) { idleDist = d; idle = u; }
                }
                else if (d < nearDist) { nearDist = d; near = u; }
            }
            return idle != null ? idle : near;
        }

        /// <summary>
        /// 最近的敌方主城：多人对战时敌方有多个主城，取离**我方主城**最近的那个。
        /// （用地图中心做参照会把远处的城算近，进攻方向就错了。）
        /// </summary>
        private Building NearestFoeCastle(World w)
        {
            if (w == null) return null;

            var mine = w.NearestCastle(Team, 0f, 0f);
            float ox = mine != null ? mine.X : 0f;
            float oz = mine != null ? mine.Z : 0f;

            Building best = null;
            float bd = float.MaxValue;
            for (int i = 0; i < w.Buildings.Count; i++)
            {
                var b = w.Buildings[i];
                if (!b.Alive || !b.Complete || b.Type != BuildingType.Castle) continue;
                if (!w.IsFoe(Team, b.Team)) continue;
                float d = b.DistTo(ox, oz);
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }

        /// <summary>第一个敌方玩家（侦察/观察用；多人时只看一家，够用）。</summary>
        private Team PrimaryFoe(World w)
        {
            if (w == null) return Team.Player;
            for (int i = 0; i < w.PlayerCount; i++)
            {
                var t = (Team)i;
                if (w.IsFoe(Team, t)) return t;
            }
            return Team.Player;
        }

        private static Team Enemy(Team t) { return t == Team.Player ? Team.Enemy : Team.Player; }

        // ==================== 态势快照 ====================

        /// <summary>
        /// 一次遍历把决策需要的数字全算出来。每个 tick 只算一次，
        /// 后面的经济/生产/军事决策都读这份快照，避免到处重复 CountUnits。
        /// </summary>
        private sealed class Situation
        {
            public Building Castle;

            public int Peasants;
            public int Soldiers, Archers, Spears, Cavalry;
            /// <summary>含兵营队列里的（"我有多少兵"）。</summary>
            public int TotalMilitary;
            /// <summary>已经站在地上的兵（不含队列）。进攻门槛必须用这个：
            /// 用 TotalMilitary 会在 36 秒就"攒够 5 个兵"—— 其实那 5 个还在训练，
            /// 派出去的是一个送死的独苗。</summary>
            public int AliveMilitary;

            public int Barracks, Houses, Farms, Towers;
            public int EnemyTowers;

            /// <summary>一座箭塔在防守里折算成多少"血量"的战力：它站在自家门口输出，不能当成没有。</summary>
            public const float TowerStrength = 110f;

            public float MyStrength;      // 全军血量
            public float EnemyStrength;   // 敌方全军血量 + 建筑折算（用于判断"整体局势"）
            /// <summary>敌方**部队**血量，不含建筑。
            /// 进攻判定必须用这个：建筑血算进来会让 AI 永远觉得打不过，
            /// 于是攻击时钟推到 385 秒也不敢上（实测僵局就是这么来的）。</summary>
            public float EnemyArmyStrength;

            // 家门口的威胁
            public int HomeIntruders;
            public float IntruderStrength;
            public float HomeStrength;    // 我方在防守半径内的兵力
            public Entity NearestIntruder;

            public float RallyX, RallyZ;

            public static Situation Capture(World w, Team team, float defenseRadius, float rallyDist = 10f)
            {
                var s = new Situation();
                s.Castle = w.NearestCastle(team, 0f, 0f);
                if (s.Castle == null) s.Castle = w.NearestAlliedCastle(team, 0f, 0f);
                if (s.Castle == null) return s;

                float defR2 = defenseRadius * defenseRadius;
                // 三方里"两个敌人的兵合起来"不等于任何一个对手的兵。进攻判定要找一个
                // 可以打的对手（取可见敌军最少的一方），否则 1v1v1/3v3v3 谁都觉得自己打不过。
                float[] enemySideArmy = new float[Teams.MaxSides];

                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (!b.Alive || b.Team != team) continue;
                    if (b.Type == BuildingType.Barracks) s.Barracks++;
                    else if (b.Type == BuildingType.House) s.Houses++;
                    else if (b.Type == BuildingType.Farm) s.Farms++;
                    else if (b.Type == BuildingType.Tower) s.Towers++;

                    // 队列里还没出来的单位也要算进"已有数量"。
                    // 不算的后果：队列上限是 8，AI 每次决策都看到"农民才 10 个"，
                    // 于是一路下单，队列里的 8 个出完就变成 18 个农民（实测就是 18）。
                    for (int q = 0; q < b.Queue.Count; q++)
                    {
                        var t = b.Queue[q];
                        if (t == UnitType.Peasant) { s.Peasants++; continue; }

                        s.TotalMilitary++;
                        switch (t)
                        {
                            case UnitType.Archer: s.Archers++; break;
                            case UnitType.Spearman: s.Spears++; break;
                            case UnitType.Cavalry: s.Cavalry++; break;
                            default: s.Soldiers++; break;
                        }
                    }
                }

                // 敌我按**联盟**判断：2v2 里盟友的血量算我方战力，
                // 敌方两个玩家的部队合起来算"敌方战力"（不然会以为只有一半敌人在打自己）
                for (int i = 0; i < w.Units.Count; i++)
                {
                    var u = w.Units[i];
                    if (!u.Alive || !w.IsActive(u.Team)) continue;

                    if (w.IsAlly(team, u.Team))
                    {
                        s.MyStrength += u.Hp;
                        if (u.Type == UnitType.Peasant)
                        {
                            // 联盟战力可以算盟友，但"我有多少农民/兵"只能数本队：
                            // 以前把玩家的 100 个农民、461 个兵算进盟友 AI 的家底，
                            // 3v3 里每个 AI 都以为自己兵多粮足，于是停工/不补农民。
                            if (u.Team == team) s.Peasants++;
                            continue;
                        }

                        if (u.Team == team)
                        {
                            s.TotalMilitary++;
                            s.AliveMilitary++;
                            switch (u.Type)
                            {
                                case UnitType.Archer: s.Archers++; break;
                                case UnitType.Spearman: s.Spears++; break;
                                case UnitType.Cavalry: s.Cavalry++; break;
                                default: s.Soldiers++; break;
                            }
                        }

                        float dx = u.X - s.Castle.X;
                        float dz = u.Z - s.Castle.Z;
                        if (dx * dx + dz * dz <= defR2) s.HomeStrength += u.Hp;
                    }
                    else if (w.IsFoe(team, u.Team))
                    {
                        if (!w.IsVisibleTo(team, u.X, u.Z)) continue;
                        s.EnemyStrength += u.Hp;
                        int uside = w.Alliance[(int)u.Team];
                        if (uside >= 0 && uside < Teams.MaxSides) enemySideArmy[uside] += u.Hp;

                        float dx = u.X - s.Castle.X;
                        float dz = u.Z - s.Castle.Z;
                        if (dx * dx + dz * dz <= defR2)
                        {
                            s.HomeIntruders++;
                            s.IntruderStrength += u.Hp;
                            if (s.NearestIntruder == null ||
                                (dx * dx + dz * dz) < Sq(s.NearestIntruder.X - s.Castle.X, s.NearestIntruder.Z - s.Castle.Z))
                            {
                                s.NearestIntruder = u;
                            }
                        }
                    }
                }

                float weakestFoe = float.MaxValue;
                int ownSide = w.Alliance[(int)team];
                for (int s2 = 0; s2 < Teams.MaxSides; s2++)
                {
                    if (s2 == ownSide) continue;
                    bool activeSide = false;
                    for (int p = 0; p < w.PlayerCount; p++)
                        if (w.Alliance[p] == s2) { activeSide = true; break; }
                    if (!activeSide) continue;
                    if (enemySideArmy[s2] < weakestFoe) weakestFoe = enemySideArmy[s2];
                }
                if (weakestFoe != float.MaxValue) s.EnemyArmyStrength = weakestFoe;

                // 塔不计入防守战力。试过计入（每座 110），结果是 AI 觉得自己守得住、
                // 更懒得进攻，整局打成僵局 —— 撤回，防守只按部队血量算。
                // s.HomeStrength += s.Towers * Situation.TowerStrength;

                // 敌方建筑也算战力：拆家需要时间，别把它当成"没有兵"
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (!b.Alive || !w.IsFoe(team, b.Team)) continue;
                    if (!w.IsExploredTo(team, b.X, b.Z)) continue;
                    if (b.Type == BuildingType.Tower) s.EnemyTowers++;
                    s.EnemyStrength += b.Hp * 0.25f;
                }

                // 集结点：主城朝向敌方主城 10 米
                var enemyCastle = Situation.NearestFoeCastle(w, team, s.Castle);
                float dirX = 0f, dirZ = 0f;
                if (enemyCastle != null)
                {
                    dirX = enemyCastle.X - s.Castle.X;
                    dirZ = enemyCastle.Z - s.Castle.Z;
                    float len = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
                    if (len > 0.01f) { dirX /= len; dirZ /= len; }
                }
                // 集结点距离：治疗开着时是 6 米（在 9 米的治疗圈里，待命的兵能回满），
                // 否则 10 米。这条以前写死 10 米，于是"集结等进攻"的兵永远站在圈外。
                s.RallyX = s.Castle.X + dirX * rallyDist;
                s.RallyZ = s.Castle.Z + dirZ * rallyDist;

                return s;
            }

            private static float Sq(float x, float z) { return x * x + z * z; }

            /// <summary>离我方主城最近的敌方主城（多人时敌方有多个）。</summary>
            public static Building NearestFoeCastle(World w, Team team, Building mine)
            {
                Building best = null;
                float bd = float.MaxValue;
                for (int i = 0; i < w.Buildings.Count; i++)
                {
                    var b = w.Buildings[i];
                    if (!b.Alive || !b.Complete || b.Type != BuildingType.Castle) continue;
                    if (!w.IsFoe(team, b.Team)) continue;
                    float d = mine != null ? b.DistTo(mine.X, mine.Z) : b.DistTo(0f, 0f);
                    if (d < bd) { bd = d; best = b; }
                }
                return best;
            }
        }
    }
}
