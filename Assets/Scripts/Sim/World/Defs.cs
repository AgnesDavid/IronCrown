using System;

namespace IronCrown.Sim
{
    /// <summary>
    /// 玩家槽位。名字保留 Player/Enemy，是为了让已有的 90 处 `Team.Player` / `Team.Enemy`
    /// 在 1v1 下**一个字的语义都不用改**；多人对战时 P2~P17 是额外的玩家槽，
    /// 谁和谁一边由 <see cref="World.Alliance"/> 决定，不再靠枚举值猜。
    /// </summary>
    public enum Team
    {
        Player = 0, Enemy = 1, P2 = 2, P3 = 3, P4 = 4, P5 = 5,
        P6 = 6, P7 = 7, P8 = 8, P9 = 9, P10 = 10, P11 = 11,
        P12 = 12, P13 = 13, P14 = 14, P15 = 15, P16 = 16, P17 = 17,
    }

    /// <summary>最多几个玩家槽（3 方各 6 人 = 18）；最多 3 个联盟。</summary>
    public static class Teams
    {
        public const int MaxSlots = 18;
        public const int MaxSides = 3;
        public const int MaxPlayersPerSide = 6;
    }
    public enum UnitType { Peasant = 0, Soldier = 1, Archer = 2, Spearman = 3, Cavalry = 4 }
    public enum BuildingType { Castle = 0, Barracks = 1, House = 2, Farm = 3, Tower = 4, Wall = 5, Warehouse = 6, Watchtower = 7 }
    public enum ResType { Gold = 0, Wood = 1, Stone = 2 }

    public enum UnitState
    {
        Idle = 0,
        Moving = 1,
        Attacking = 2,
        Gathering = 3,
        Returning = 4,
        Building = 5,
    }

    public struct UnitDef
    {
        public string Name;
        public int CostGold;
        public int CostWood;
        public int CostFood;
        public float Hp;
        public float Speed;
        public float Radius;
        public float Attack;
        public float Armor;
        public float Range;
        public float Cooldown;
        public int Pop;
        public float BuildTime;
        public float Vision;
        public float Height;
    }

    public struct BuildingDef
    {
        public string Name;
        public int CostWood;
        public int CostStone;
        public float Hp;
        public int Size;
        /// <summary>实际占地边长（格）。0.9.0.106 起放置/阻挡/预览统一用它；
        /// Size 仍给美术缩放用（HD 建筑视觉 = Size×grow）。</summary>
        public int Footprint;
        public float BuildTime;
        public int PopCap;
        public float FoodRate;
        public float Range;
        public float Attack;
        public float Cooldown;
        public float Vision;
    }

    /// <summary>
    /// 数值表：改这里就能改平衡，代码不用动。
    /// </summary>
    public static class Defs
    {

        /// <summary>
        /// 农民一趟能背多少。现在是可调参数（见 <see cref="SimTuning.CarryCapacity"/>）。
        /// 这个数直接决定"来回跑的时间占多少"：名义 0.65 金/秒，背 12 时实际到手只有 0.45。
        /// </summary>
        public static float CarryCapacity { get { return SimTuning.CarryCapacity; } }

        // 2026-12-18：8→12。玩家反馈“敌人走近一大堆军队时只有一小部分兵上前”；
        // 8m 只有约 4 个 2m 格，密集阵型后排根本不在自动索敌范围。14m 实跑 3v3
        // 会让 AI 军团被拉扯到 2400 秒打不完（teammatch 失败）；12m 是实测平衡点。
        // Leash 同步从 14 调到 18，避免刚接敌就被拉回。
        public const float AggroRange = 12f;

        /// <summary>每种资源的基础存储上限（金木食石各自独立）。</summary>
        public const int BaseResourceCap = 1000;

        /// <summary>每座仓库额外提供的上限。</summary>
        public const int WarehouseCapBonus = 500;

        /// <summary>
        /// 主城的"起步口粮"。现在**关掉**（0）：开局白送 3 个农民，食物完全靠农场里的农民，
        /// 想涨粮就必须派人种田。留常量是为了万一又出现"开局无粮死锁"能一键打开。
        /// </summary>
        public const float CastleBootstrapFood = 0f;

        /// <summary>
        /// 追多远就放弃。待命单位被远程摸一下会去追，但不该追到地图另一头。
        /// 只有"顺手反击"的单位受这个限制；玩家明确下的攻击移动不受影响。
        /// </summary>
        public const float LeashRange = 18f;

        /// <summary>
        /// 资源点再生速度（每秒，每个点）。默认 0.35，可在参数面板里改；
        /// 设置面板的「资源再生」是**倍率**（0/0.5/1/2），乘在这个基准值上。
        /// 攒到 20 才算"复活"、才能重新被采（见 World.RegenNodes）。
        /// </summary>
        public static float NodeRegenPerSecond { get { return SimTuning.NodeRegen * SimTuning.NodeRegenScale; } }

        /// <summary>
        /// 一座建筑最多能排多少个训练单。原来是写死的 4，现在默认 8 且可在参数面板里改。
        /// </summary>
        public static int QueueCapacity { get { return SimTuning.QueueCapacity; } }

        /// <summary>单格资源的采集位。超过这个人数就开始排队，是 AoE 那种边际递减的来源。</summary>
        public const int NodeGatherSlots = 3;

        /// <summary>
        /// 农场：自己产 0.5 食/秒（见 BuildingDef.FoodRate），**派农民去打工会更多**。
        /// 第 N 个工人的产出，超出 2 个之后收益减半 —— 和资源点的采集位是同一个思路。
        /// </summary>
        public const float FarmWorkerRate = 0.45f;
        public const int FarmWorkerSlots = 2;

        /// <summary>仓库光环：半径内的农民采集速度 ×1.25。</summary>
        public const float WarehouseBonusRadius = 12f;
        public const float WarehouseGatherBonus = 0.25f;

        /// <summary>
        /// 每种资源的采集速率（每秒，名义值）。默认 0.65/0.70/0.45，可在参数面板里改。
        /// 参考 AoE2：木 0.388 / 金 0.379 / 石 0.359 —— 本作地图小、兵便宜，所以给得更高。
        /// </summary>
        public static float GatherRateFor(ResType kind)
        {
            switch (kind)
            {
                case ResType.Gold: return SimTuning.GatherRate[0];
                case ResType.Wood: return SimTuning.GatherRate[1];
                case ResType.Stone: return SimTuning.GatherRate[2];
                default: return SimTuning.GatherRate[0];
            }
        }

        /// <summary>
        /// 打**建筑**的伤害系数（2026-12-04 加）。下标 = UnitType。
        ///
        /// 为什么要单独一档：原来建筑吃**全额**伤害，于是弓兵海（9 伤 / 1.4 秒 / 6 米射程）
        /// 拆家和步兵一样快 —— 城墙 600 血，7 个弓兵 7 秒就扒开一段，"围一圈"完全没有意义。
        /// 加了这个系数之后，**拆墙/拆家变成步兵的活**：
        ///   · 步兵 1.25（唯一超过 1 的：攻城主力）
        ///   · 长枪兵 1.00 / 骑兵 0.90（能拆，但不是本行）
        ///   · 弓兵 0.55 / 农民 0.50（箭和锄头对石头没用）
        /// AI 的典型配比 50% 步 + 30% 弓 + 20% 枪 平均系数 = 0.97，
        /// 也就是**对混编部队几乎中性**，只惩罚"纯远程拆家"这一种打法。
        ///
        /// 弓兵系数从最初写的 0.50 调到 0.55：0.50 时 3v3 整局会拖过 1500 秒打不完（`teammatch` 实测），
        /// 0.55 收住了（3v3 1217 秒结束），而"弓兵拆墙比步兵慢一倍以上"这条还成立（实测 3.8 倍）。
        /// </summary>
        public static float DamageVsBuilding(UnitType t)
        {
            switch (t)
            {
                case UnitType.Soldier: return 1.25f;
                case UnitType.Spearman: return 1.00f;
                case UnitType.Cavalry: return 0.90f;
                case UnitType.Archer: return 0.55f;
                default: return 0.50f;   // 农民
            }
        }

        /// <summary>兵种克制：长枪兵打骑兵伤害 ×1.8。</summary>
        public const float SpearVsCavalry = 1.8f;

        /// <summary>
        /// 完整克制表（攻击方 → 受击方）。三条主线，互为循环：
        ///   长枪 → 骑兵（1.8）    骑兵 → 弓兵（1.6）    弓兵 → 步兵（1.35）    步兵 → 长枪（1.25）
        /// 再加两条"打农民更快"和三条弱势修正，避免某些组合变成免费送。
        /// 数值都不大（0.8~1.8），是"让对局有取舍"，不是"猜拳定输赢"。
        /// </summary>
        public static float Counter(UnitType attacker, UnitType target)
        {
            if (attacker == UnitType.Spearman && target == UnitType.Cavalry) return SpearVsCavalry;
            if (attacker == UnitType.Cavalry && target == UnitType.Archer) return 1.6f;
            if (attacker == UnitType.Archer && target == UnitType.Soldier) return 1.35f;
            if (attacker == UnitType.Soldier && target == UnitType.Spearman) return 1.25f;

            // 打农民更快：不然骚扰没有收益
            if (upperTier(attacker) && target == UnitType.Peasant) return 1.5f;

            // 逆克制：用错兵种要付代价
            if (attacker == UnitType.Spearman && target == UnitType.Soldier) return 0.8f;
            if (attacker == UnitType.Archer && target == UnitType.Cavalry) return 0.85f;
            if (attacker == UnitType.Cavalry && target == UnitType.Spearman) return 0.85f;

            return 1f;
        }

        /// <summary>作战单位（能拿"打农民加成"的那几个）。</summary>
        private static bool upperTier(UnitType t)
        {
            return t == UnitType.Soldier || t == UnitType.Archer
                || t == UnitType.Spearman || t == UnitType.Cavalry;
        }

        public static readonly UnitDef[] Units = new UnitDef[]
        {
            // 名字      金   木   食   HP    速度  半径  攻   甲   射程  冷却  人口 训练  视野  身高
            // 2026-12-01：农民改成**吃食物**（50 食，不吃金）、弓兵改成**木头 + 食物**（25 木 35 食）。
            // 目的：让食物成为真正的瓶颈资源，农场（可以派农民去打工）才有存在的意义。
            // 注意：之前试过"农民吃食物"但当时农场是纯被动产出、采集也慢，结果 900 秒僵局；
            // 现在农场能派人干活、采集速度也提了 30~55%，才敢这么改。
            // 2026-12-18：默认移速整体放慢 20%。AoE2:DE 的村民/步兵/弓箭手/斥候约为 0.8/0.9-1.0/0.96/1.55 格/秒，
            // 本作 2m 格、原来的 2.7~4.2m/s 约 1.35~2.1 格/秒，玩家反馈“跑得太快”。调完仍可用自定义参数覆盖。
            new UnitDef { Name = "农民",   CostGold = 0,  CostWood = 0,  CostFood = 40, Hp = 40f,  Speed = 2.40f, Radius = 0.35f, Attack = 3f,  Armor = 0f, Range = 0.9f, Cooldown = 1.2f, Pop = 1, BuildTime = 10f, Vision = 7f,  Height = 1.3f },
            new UnitDef { Name = "步兵",   CostGold = 40, CostWood = 0,  CostFood = 15, Hp = 110f, Speed = 2.25f, Radius = 0.40f, Attack = 12f, Armor = 2f, Range = 1.1f, Cooldown = 1.0f, Pop = 1, BuildTime = 14f, Vision = 7f,  Height = 1.7f },
            // 2026-12-04：试过让弓兵吃 10 金（"金没有出口"这个说法听起来很有道理），
            // **实测不成立，已回退**：`grow` 600 秒军队 40 → 36，`stances` 里均衡性格连塔都造不出来了
            // （AI 为了补金把农民从木头上挪走，木头一紧，箭塔的 100 木就排在永远轮不到的位置）。
            // 数据也打脸：600 秒时 AI 手里的金只有 50，根本不存在"金堆成山"。
            // 结论：食物+木头双瓶颈是**设计意图**（农民和弓兵抢食物、木材是所有人的瓶颈），保持原样。
            new UnitDef { Name = "弓兵",   CostGold = 0,  CostWood = 25, CostFood = 35, Hp = 70f,  Speed = 2.30f, Radius = 0.38f, Attack = 9f,  Armor = 0f, Range = 6.0f, Cooldown = 1.4f, Pop = 1, BuildTime = 15f, Vision = 9f,  Height = 1.7f },
            new UnitDef { Name = "长枪兵", CostGold = 35, CostWood = 20, CostFood = 15, Hp = 95f,  Speed = 2.15f, Radius = 0.40f, Attack = 10f, Armor = 1f, Range = 1.3f, Cooldown = 1.1f, Pop = 1, BuildTime = 14f, Vision = 7f,  Height = 1.8f },
            // 2026-12-04：骑兵 **人口 2 → 1**，价格 60 金 → 70 金、30 食 → 35 食，血量 140 → 155。
            //
            // 原来的账算不过来：2 人口 = 220 血 / 24 攻（两个步兵，只要 110 资源），
            // 而骑兵 140 血 / 14 攻要 90 资源 —— **正面永远亏**，只剩"追弓兵"一个用途，
            // 结果 AI 一整局造 0 个（`grow` 实测），长枪兵的 1.8 倍克制也跟着空转。
            // 人口 1 之后它变成"贵但占一个格子的精锐"，和步兵是取舍而不是替代。
            new UnitDef { Name = "骑兵",   CostGold = 70, CostWood = 0,  CostFood = 35, Hp = 155f, Speed = 3.35f, Radius = 0.46f, Attack = 14f, Armor = 3f, Range = 1.1f, Cooldown = 1.2f, Pop = 1, BuildTime = 20f, Vision = 8f,  Height = 1.6f },
        };

        public static readonly BuildingDef[] Buildings = new BuildingDef[]
        {
            // 名字     木    石   HP     占地 建造  人口  食物/秒 射程 攻击 冷却 视野
            // 主城：食物 0.2/秒（原来是 0.1）。农民改吃食物之后，开局全靠这点底粮撑到第一个农场。
            // 2026-12-18：主城 900 → 2400。对比同类 RTS：AoE2 Town Center 2400 HP，
            // WC3 Town Hall 1500（可升到 2500），SC2 Command Center 1500；本作 900 且
            // 单位攻击/攻速远高于 AoE2，主城被一小队兵几秒拆掉。保留 +50%/级。
            new BuildingDef { Name = "主城", CostWood = 0,   CostStone = 0,  Hp = 2400f, Size = 3, Footprint = 3, BuildTime = 0f,  PopCap = 15, FoodRate = 0f, Range = 0f, Attack = 0f, Cooldown = 1f, Vision = 11f },
            new BuildingDef { Name = "兵营", CostWood = 150, CostStone = 0,  Hp = 500f,  Size = 2, Footprint = 2, BuildTime = 20f, PopCap = 0,  FoodRate = 0f,   Range = 0f, Attack = 0f, Cooldown = 1f, Vision = 8f },
            new BuildingDef { Name = "房屋", CostWood = 50,  CostStone = 0,  Hp = 240f,  Size = 1, Footprint = 2, BuildTime = 12f, PopCap = 10, FoodRate = 0f,   Range = 0f, Attack = 0f, Cooldown = 1f, Vision = 7f },
            // 农场：0.5 食/秒（原来是 0.7）。
            // 0.7 时两块农场就够养活整支军队，食物永远是溢出资源；0.35 又太慢（实测打成僵局）。
            // 0.5 大约是"一个半农民的口粮"，食物仍然宽裕但不再免费。
            new BuildingDef { Name = "农场", CostWood = 60,  CostStone = 0,  Hp = 300f,  Size = 2, Footprint = 2, BuildTime = 15f, PopCap = 0,  FoodRate = 0f, Range = 0f, Attack = 0f, Cooldown = 1f, Vision = 7f },
            // 2026-12-22 再次按 AoE2 参考调高：Watch Tower 约 1020 血、Guard Tower 约 1500 血；
            // 本作士兵攻速/攻击远高于 AoE2，600 血会被 2~3 个兵秒掉，因此采用 1500 血、
            // 12 攻 / 1.2 秒，配合弓/农 ×1.25、骑兵 ×1.10 的箭塔克制。
            new BuildingDef { Name = "箭塔", CostWood = 100, CostStone = 60, Hp = 1500f,  Size = 1, Footprint = 2, BuildTime = 18f, PopCap = 0,  FoodRate = 0f,   Range = 7f, Attack = 12f, Cooldown = 1.2f, Vision = 10f },
            // 城墙：一格一段，很便宜、很快，作用是**挡路**而不是输出。
            //
            // 2026-12-04 第一版：15 木 / 600 血 → **10 木 / 500 血 / 2 秒**。
            // 原来的问题不是"墙不够硬"，而是"围一圈买不起"：一段 15 木，围自家三面要 20 段 = 300 木，
            // 而木头的收入是 47/分 —— 相当于攒 6 分钟，谁都不会这么干。
            // 血从 600 降到 500 是配合 DamageVsBuilding：步兵打建筑 ×1.25，一段墙从 50 秒变 33 秒，
            // 而弓兵（×0.55）要 111 秒 —— "拆墙"这才变成一件要带对人才能做的事。
            //
            // 2026-12-04 第二版（玩家提的）：**木 → 石，5 石一段**。
            // 为什么是 5 而不是 10：判据不是"石头和木头一样贵"，而是**围一圈要攒多久**。
            // 木 47/分、石 25/分（`grow` 实测），20 段墙 = 200 木 ≈ 4.3 分钟，而 100 石 ≈ 4.0 分钟 ——
            // 5 石才和 10 木等价；10 石会变成"攒 8 分钟"，等于把墙改废。
            // 好处：石头原来只有两个出口（箭塔 60、建筑升级 40/级），城墙给它一个有战术意义的长期出口；
            // 木头本来是全场的瓶颈（兵营/房屋/农场/弓兵都抢它）。代价：石头采集最慢（0.45 vs 木 0.70），
            // 所以"围墙"从此是一次认真的投资，而不是顺手。
            new BuildingDef { Name = "城墙", CostWood = 0,   CostStone = 5,  Hp = 500f,  Size = 1, Footprint = 1, BuildTime = 2f,  PopCap = 0,  FoodRate = 0f,   Range = 0f, Attack = 0f, Cooldown = 1f, Vision = 3f },
            // 仓库：既是**投放点**（农民就近交货，少跑路），也是**采集光环**（附近 12 米内 +25% 速度）。
            // 只做投放点的话在这张图上几乎没用 —— 矿离主城只有 3~9 米，路上本来就没几秒。
            new BuildingDef { Name = "仓库", CostWood = 60,  CostStone = 0,  Hp = 300f,  Size = 1, Footprint = 2, BuildTime = 12f, PopCap = 0,  FoodRate = 0f,   Range = 0f, Attack = 0f, Cooldown = 1f, Vision = 6f },
            // 2026-12-22 玩家提议新增"瞭望塔"：不攻击，便宜，专门买视野。
            // 1×1 占地、350 血；Lv1 视野 18，每级 +3（升级只加血和视野，不提供人口）。
            new BuildingDef { Name = "瞭望塔", CostWood = 60, CostStone = 20, Hp = 350f, Size = 1, Footprint = 1, BuildTime = 10f, PopCap = 0, FoodRate = 0f, Range = 0f, Attack = 0f, Cooldown = 1f, Vision = 18f },
        };

        /// <summary>瞭望塔每级额外视野（米）。</summary>
        public const float WatchtowerVisionPerLevel = 3f;

        /// <summary>建筑的当前有效视野（含瞭望塔等级加成）。</summary>
        public static float VisionOf(Building b)
        {
            if (b == null) return 0f;
            float v = b.Def.Vision;
            if (b.Type == BuildingType.Watchtower)
                v += Math.Max(0, b.Level - 1) * WatchtowerVisionPerLevel;
            return v;
        }

        /// <summary>
        /// 取某种兵的定义。生命/攻击/移速会被参数面板的覆盖值替换，
        /// 其余字段（价格、射程、半径…）仍然来自原始数值表。
        /// </summary>
        public static UnitDef Unit(UnitType t)
        {
            var d = Units[(int)t];
            d.Hp = SimTuning.UnitHp[(int)t];
            d.Attack = SimTuning.UnitAttack[(int)t];
            d.Speed = SimTuning.UnitSpeed[(int)t];
            d.Armor = SimTuning.UnitArmor[(int)t];
            d.Range = SimTuning.UnitRange[(int)t];
            d.CostGold = SimTuning.UnitCostGold[(int)t];
            d.CostWood = SimTuning.UnitCostWood[(int)t];
            d.CostFood = SimTuning.UnitCostFood[(int)t];
            d.Pop = SimTuning.UnitPop[(int)t];
            d.BuildTime = SimTuning.UnitBuildTime[(int)t];
            d.Cooldown = SimTuning.UnitCooldown[(int)t];
            return d;
        }
        /// <summary>
        /// 取某种建筑的定义；造价/生命/建造时间/人口/视野（以及箭塔的攻击/射程/冷却）
        /// 会被 F4 建筑页的覆盖值替换。Size/Footprint/FoodRate 仍来自原始数值表。
        /// </summary>
        public static BuildingDef Building(BuildingType t)
        {
            var d = Buildings[(int)t];
            int i = (int)t;
            d.CostWood = SimTuning.BuildingCostWood[i];
            d.CostStone = SimTuning.BuildingCostStone[i];
            d.Hp = SimTuning.BuildingHp[i];
            d.BuildTime = SimTuning.BuildingBuildTime[i];
            d.PopCap = SimTuning.BuildingPopCap[i];
            d.Vision = SimTuning.BuildingVision[i];
            if (t == BuildingType.Tower)
            {
                d.Attack = SimTuning.TowerAttack;
                d.Range = SimTuning.TowerRange;
                d.Cooldown = SimTuning.TowerCooldown;
            }
            return d;
        }

        // ---------------- 升级（没有科技树，纯花钱） ----------------

        /// <summary>单位等级：0/1/2，显示成 Lv1/Lv2/Lv3。</summary>
        public const int MaxUnitLevel = 2;
        public const int MaxBuildingLevel = 3;


        /// <summary>
        /// 兵种升级只花**黄金**（2026-12-03 从"金 + 食"改的）。
        ///
        /// 食物是军队和农民共同的瓶颈，而金是后期最容易堆起来的资源 ——
        /// 让升级吃金，等于给金找了一个出口，也不会和"造兵"抢同一口粮。
        /// 价格按等级递增：Lv1→2 = 100 金，Lv2→3 = 250 金（2026-12-12 从 100/200 上调）。
        /// </summary>
        public static int UnitUpgradeGold(int level)
        {
            return SimTuning.UnitUpgradeGoldBase + level * SimTuning.UnitUpgradeGoldStep;
        }

        /// <summary>保留这个函数是为了兼容旧调用；现在返回 0，兵种升级不再吃食物。</summary>
        public static int UnitUpgradeFood(int level) { return 0; }

        public static int BuildingUpgradeWood(int level)
        {
            return SimTuning.BuildingUpgradeWoodBase + level * SimTuning.BuildingUpgradeWoodStep;
        }
        public static int BuildingUpgradeStone(int level)
        {
            return SimTuning.BuildingUpgradeStoneBase + level * SimTuning.BuildingUpgradeStoneStep;
        }

        public static bool CanTrain(BuildingType b, UnitType u)
        {
            if (b == BuildingType.Castle) return u == UnitType.Peasant;
            if (b == BuildingType.Barracks) return u != UnitType.Peasant;
            return false;
        }

        public static float DamageAgainst(UnitDef attacker, UnitDef target)
        {
            float dmg = attacker.Attack - target.Armor;
            if (dmg < 1f) dmg = 1f;
            return dmg;
        }
    }
}
