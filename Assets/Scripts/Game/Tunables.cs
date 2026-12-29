using System;
using System.Collections.Generic;
using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 玩家可编辑的数值参数：读写 PlayerPrefs，并把值推给 <see cref="SimTuning"/>。
    ///
    /// 三件事分开做，避免"两套默认值"这种经典错误：
    ///   1. **默认值只有一份**：`CaptureDefaults()` 先让 Sim 恢复默认，再把 Sim 的值抄回来；
    ///   2. **改值不等于生效**：面板改的是 Value[]，`Apply()` 才写进 Sim，
    ///      而 Sim 的改动只影响**下一次新建的世界**（场上的兵已经拷走了自己的 Def）；
    ///   3. **存取是同构的**：Getters/Setters 两张表一一对应，读和写不会走偏。
    /// </summary>
    public static class Tunables
    {
        // ---- 参数下标（顺序就是面板里的顺序）----
        public const int IdStartGold = 0;
        public const int IdStartWood = 1;
        public const int IdStartFood = 2;
        public const int IdStartStone = 3;
        public const int IdCarry = 4;
        public const int IdRateGold = 5;
        public const int IdRateWood = 6;
        public const int IdRateStone = 7;
        public const int IdRegen = 8;
        public const int IdFarmFood = 9;
        public const int IdQueueCap = 10;
        public const int IdHpPeasant = 11;
        public const int IdHpSoldier = 12;
        public const int IdHpArcher = 13;
        public const int IdHpSpear = 14;
        public const int IdHpCavalry = 15;
        public const int IdAtkSoldier = 16;
        public const int IdAtkArcher = 17;
        public const int IdSpeedCavalry = 18;
        public const int IdAtkCavalry = 19;

        // ---- 开局条件（2026-12-03 追加）----
        // 追加在**末尾**而不是插在前面：PlayerPrefs 的键就是下标（IronCrown.Tune.<id>），
        // 插在中间会让老玩家存过的值错位到别的参数上。
        public const int IdStartPeasants = 20;
        public const int IdAiStartGold = 21;
        public const int IdAiStartWood = 22;
        public const int IdAiStartFood = 23;
        public const int IdAiStartStone = 24;
        public const int IdAiStartPeasants = 25;

        // ---- AI 策略（2026-12-03 追加）----
        public const int IdAiPushArmy = 26;
        public const int IdAiPushAdvantage = 27;
        public const int IdAiPeasantCap = 28;
        public const int IdAiTowerTarget = 29;
        public const int IdAiScoutInterval = 30;

        // ---- 单位速度（2026-12-11 玩家问"农民/长枪兵的速度呢"）----
        // 以前只有"骑兵移速"一条：因为骑兵的速度最能体现兵种差异，其余四个是照抄 Defs 的。
        // 追加在末尾，PlayerPrefs 的下标键不会错位。
        public const int IdSpeedPeasant = 31;
        public const int IdSpeedSoldier = 32;
        public const int IdSpeedArcher = 33;
        public const int IdSpeedSpear = 34;

        /// <summary>和平期（分钟）：0 = 关闭，和平期内不掉血、AI 也不出击。</summary>
        public const int IdPeace = 35;

        // ---- 2026-12-17：补齐缺的两个兵种攻击，以及主城治疗的三项数值 ----
        public const int IdAtkPeasant = 36;
        public const int IdAtkSpear = 37;
        public const int IdHealCostScale = 38;
        public const int IdCastleHealRate = 39;
        public const int IdCastleHealRadius = 40;
        public const int IdArmorPeasant = 41;
        public const int IdArmorSoldier = 42;
        public const int IdArmorArcher = 43;
        public const int IdArmorSpear = 44;
        public const int IdArmorCavalry = 45;
        public const int IdRangePeasant = 46;
        public const int IdRangeSoldier = 47;
        public const int IdRangeArcher = 48;
        public const int IdRangeSpear = 49;
        public const int IdRangeCavalry = 50;

        // ---- 2026-12-17：自定义参数第二页。兵种造价、训练时间、人口占用、攻击间隔 ----
        public const int IdCostGoldPeasant = 51;
        public const int IdCostGoldSoldier = 52;
        public const int IdCostGoldArcher = 53;
        public const int IdCostGoldSpear = 54;
        public const int IdCostGoldCavalry = 55;
        public const int IdCostWoodPeasant = 56;
        public const int IdCostWoodSoldier = 57;
        public const int IdCostWoodArcher = 58;
        public const int IdCostWoodSpear = 59;
        public const int IdCostWoodCavalry = 60;
        public const int IdCostFoodPeasant = 61;
        public const int IdCostFoodSoldier = 62;
        public const int IdCostFoodArcher = 63;
        public const int IdCostFoodSpear = 64;
        public const int IdCostFoodCavalry = 65;
        public const int IdBuildTimePeasant = 66;
        public const int IdBuildTimeSoldier = 67;
        public const int IdBuildTimeArcher = 68;
        public const int IdBuildTimeSpear = 69;
        public const int IdBuildTimeCavalry = 70;
        public const int IdPopPeasant = 71;
        public const int IdPopSoldier = 72;
        public const int IdPopArcher = 73;
        public const int IdPopSpear = 74;
        public const int IdPopCavalry = 75;
        public const int IdCooldownPeasant = 76;
        public const int IdCooldownSoldier = 77;
        public const int IdCooldownArcher = 78;
        public const int IdCooldownSpear = 79;
        public const int IdCooldownCavalry = 80;

        // ---- 2026-12-18：升级参数（第三页）。全部追加在末尾，旧键不下标错位 ----
        public const int IdUpgradeUnitAttack = 81;
        public const int IdUpgradeUnitHp = 82;
        public const int IdUpgradeUnitArmor = 83;
        public const int IdUpgradeUnitGoldBase = 84;
        public const int IdUpgradeUnitGoldStep = 85;
        public const int IdUpgradeBuildingHp = 86;
        public const int IdUpgradeBuildingWoodBase = 87;
        public const int IdUpgradeBuildingWoodStep = 88;
        public const int IdUpgradeBuildingStoneBase = 89;
        public const int IdUpgradeBuildingStoneStep = 90;
        public const int IdUpgradeFarmFood = 91;
        public const int IdUpgradeTrainSpeed = 92;
        public const int IdUpgradeTowerAttack = 93;
        public const int IdUpgradeTowerRange = 94;
        public const int IdUpgradeCastlePop = 95;
        public const int IdUpgradeOtherPop = 96;

        // ---- 2026-12-22：界面显示上限（兵营面板列表 / 选择光圈）----
        public const int IdBarracksListCap = 97;
        public const int IdSelectionRingCap = 98;

        // ---- 2026-12-27：空闲农民自动采集的金/木/石比例（0 = 不自动去该类）----
        public const int IdAutoGatherGold = 99;
        public const int IdAutoGatherWood = 100;
        public const int IdAutoGatherStone = 101;

        // ---- 2026-12-28：建筑基础参数（8 种建筑，每块 8 个连续下标；最后 3 项是箭塔战斗）----
        // 追加在末尾，老玩家的 PlayerPrefs 下标不会错位。UI 里的建筑行按建筑下标拼这些块。
        public const int IdBldWood = 102;
        public const int IdBldStone = 110;
        public const int IdBldHp = 118;
        public const int IdBldTime = 126;
        public const int IdBldPop = 134;
        public const int IdBldVision = 142;
        public const int IdTowerAttack = 150;
        public const int IdTowerRange = 151;
        public const int IdTowerCooldown = 152;

        // ---- 2026-12-29：存档/列表槽位（F4「其它」页；属于界面设置，不是 Sim 参数）----
        public const int IdReplaySlots = 153;
        public const int IdCustomMapSlots = 154;

        public const int Count = 155;

        public static readonly string[] Labels =
        {
            "起始金", "起始木", "起始食", "起始石",
            "农民载重", "金 采集/秒", "木 采集/秒", "石 采集/秒",
            "资源再生/秒", "农场产粮/秒", "训练队列上限",
            "农民生命", "步兵生命", "弓兵生命", "长枪兵生命", "骑兵生命",
            "步兵攻击", "弓兵攻击", "骑兵移速", "骑兵攻击",
            "我方农民", "AI 起始金", "AI 起始木", "AI 起始食", "AI 起始石", "AI 农民",
            "AI 推兵门槛", "AI 优势要求", "AI 农民上限", "AI 箭塔数", "AI 侦察间隔(秒)",
            "农民移速", "步兵移速", "弓兵移速", "长枪兵移速",
            "和平期(分)",
            "农民攻击", "长枪兵攻击", "治疗花费倍数", "主城回血/秒", "治疗半径(米)",
            "农民护甲", "步兵护甲", "弓兵护甲", "长枪兵护甲", "骑兵护甲",
            "农民射程", "步兵射程", "弓兵射程", "长枪兵射程", "骑兵射程",
            "农民金价", "步兵金价", "弓兵金价", "长枪兵金价", "骑兵金价",
            "农民木价", "步兵木价", "弓兵木价", "长枪兵木价", "骑兵木价",
            "农民食价", "步兵食价", "弓兵食价", "长枪兵食价", "骑兵食价",
            "农民训练", "步兵训练", "弓兵训练", "长枪兵训练", "骑兵训练",
            "农民人口", "步兵人口", "弓兵人口", "长枪兵人口", "骑兵人口",
            "农民攻速", "步兵攻速", "弓兵攻速", "长枪兵攻速", "骑兵攻速",
            "单位攻击/级", "单位生命/级", "单位护甲/级",
            "升级金基础", "升级金递增",
            "建筑生命/级", "升级木基础", "升级木递增", "升级石基础", "升级石递增",
            "农场产粮/级", "训练加速/级", "箭塔攻击/级", "箭塔射程/级",
            "主城人口/级", "其他人口/级",
            "兵营面板上限", "选择光圈上限",
            "金比例", "木比例", "石比例",
            // 建筑通用字段：木价 / 石价 / 生命 / 建造秒 / 人口 / 视野
            "主城木价", "兵营木价", "房屋木价", "农场木价", "箭塔木价", "城墙木价", "仓库木价", "瞭望塔木价",
            "主城石价", "兵营石价", "房屋石价", "农场石价", "箭塔石价", "城墙石价", "仓库石价", "瞭望塔石价",
            "主城生命", "兵营生命", "房屋生命", "农场生命", "箭塔生命", "城墙生命", "仓库生命", "瞭望塔生命",
            "主城建造秒", "兵营建造秒", "房屋建造秒", "农场建造秒", "箭塔建造秒", "城墙建造秒", "仓库建造秒", "瞭望塔建造秒",
            "主城人口", "兵营人口", "房屋人口", "农场人口", "箭塔人口", "城墙人口", "仓库人口", "瞭望塔人口",
            "主城视野", "兵营视野", "房屋视野", "农场视野", "箭塔视野", "城墙视野", "仓库视野", "瞭望塔视野",
            "箭塔攻击", "箭塔射程", "箭塔冷却",
            "回放槽位", "自定义地图槽位",
        };

        public static readonly float[] Min =
        {
            0, 0, 0, 0,
            1, 0.1f, 0.1f, 0.1f,
            0, 0, 1,
            10, 20, 20, 20, 20,
            1, 1, 1, 1,
            0, 0, 0, 0, 0, 0,
            1, 0.5f, 4, 0, 20,
            1f, 1f, 1f, 1f,
            0,
            1, 1, 0, 0, 0,
            0, 0, 0, 0, 0,
            0.1f, 0.1f, 0.1f, 0.1f, 0.1f,
            0, 0, 0, 0, 0,
            0, 0, 0, 0, 0,
            0, 0, 0, 0, 0,
            0.5f, 0.5f, 0.5f, 0.5f, 0.5f,
            1, 1, 1, 1, 1,
            0.05f, 0.05f, 0.05f, 0.05f, 0.05f,
            0, 0, 0, 0, 0,
            0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0,
            4, 64,
            0, 0, 0,
            // 建筑：木价 / 石价 / 生命 / 建造秒 / 人口 / 视野，最后 3 项是箭塔攻/射/冷却
            0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0,
            1, 1, 1, 1, 1, 1, 1, 1,
            0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0,
            1, 1, 1, 1, 1, 1, 1, 1,
            0, 0, 0.05f,
            10, 10,
        };

        public static readonly float[] Max =
        {
            // 2026-12-11 玩家要求"上限都要很大的提高"：以前上限只是"稍微多一点"，
            // 想试极端局（比如 5000 起始木）根本填不进去。现在只留"别打成 NaN/溢出"的边界。
            500000, 500000, 500000, 200000,
            2000, 50f, 50f, 50f,
            50f, 50f, 200,
            100000, 200000, 100000, 100000, 200000,
            10000, 10000, 50f, 5000,
            // 起始农民：上限 100（再多会开局就超人口，练兵会被"人口已满"挡住，但那是玩家自己的选择）
            100, 500000, 500000, 500000, 200000, 100,
            200, 10f, 200, 50, 600,
            50f, 50f, 50f, 50f,
            60,
            10000, 10000, 10f, 100f, 50f,
            1000, 1000, 1000, 1000, 1000,
            100f, 100f, 100f, 100f, 100f,
            100000, 100000, 100000, 100000, 100000,
            100000, 100000, 100000, 100000, 100000,
            100000, 100000, 100000, 100000, 100000,
            1000, 1000, 1000, 1000, 1000,
            100, 100, 100, 100, 100,
            100f, 100f, 100f, 100f, 100f,
            5, 5, 100, 100000, 100000,
            5, 100000, 100000, 100000, 100000,
            5, 0.5f, 1000, 50, 1000, 1000,
            128, 2048,
            100, 100, 100,
            100000, 100000, 100000, 100000, 100000, 100000, 100000, 100000,
            100000, 100000, 100000, 100000, 100000, 100000, 100000, 100000,
            100000, 100000, 100000, 100000, 100000, 100000, 100000, 100000,
            600f, 600f, 600f, 600f, 600f, 600f, 600f, 600f,
            100, 100, 100, 100, 100, 100, 100, 100,
            60, 60, 60, 60, 60, 60, 60, 60,
            1000, 50, 10,
            Replays.MaxAllowedFiles, CustomMaps.MaxAllowedSlots,
        };

        public static readonly float[] Step =
        {
            50, 50, 50, 50,
            1, 0.05f, 0.05f, 0.05f,
            0.05f, 0.05f, 1,
            5, 10, 10, 10, 10,
            1, 1, 0.2f, 1,
            1, 50, 50, 50, 50, 1,
            1, 0.05f, 1, 1, 5,
            0.2f, 0.2f, 0.2f, 0.2f,
            1,
            1, 1, 0.05f, 0.25f, 0.5f,
            1, 1, 1, 1, 1,
            0.1f, 0.1f, 0.1f, 0.1f, 0.1f,
            10, 10, 10, 10, 10,
            10, 10, 10, 10, 10,
            10, 10, 10, 10, 10,
            0.5f, 0.5f, 0.5f, 0.5f, 0.5f,
            1, 1, 1, 1, 1,
            0.05f, 0.05f, 0.05f, 0.05f, 0.05f,
            0.01f, 0.01f, 1, 50, 50,
            0.01f, 10, 10, 10, 10,
            0.05f, 0.05f, 0.5f, 0.5f, 1, 1,
            4, 64,
            1, 1, 1,
            10, 10, 10, 10, 10, 10, 10, 10,
            5, 5, 5, 5, 5, 5, 5, 5,
            10, 10, 10, 10, 10, 10, 10, 10,
            0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f,
            1, 1, 1, 1, 1, 1, 1, 1,
            1, 1, 1, 1, 1, 1, 1, 1,
            1, 0.5f, 0.05f,
            10, 10,
        };

        public static readonly bool[] IsInt =
        {
            true, true, true, true, false, false, false, false, false, false,
            true, false, false, false, false, false, false, false, false, false,
            false, false, false, false, false, false, false, false, false, false,
            true, true, true, true, true, true, true, false, true, true,
            true, false, false, false, false, true, false, false, false, false,
            false, true, true, true, true, true, true, true, true, true,
            true, true, true, true, true, true, false, false, false, false,
            false, true, true, true, true, true, false, false, false, false,
            false, false, false, true, true, true, false, true, true, true,
            true, false, false, false, false, true, true,
            true, true,
            true, true, true,
            true, true, true, true, true, true, true, true,
            true, true, true, true, true, true, true, true,
            true, true, true, true, true, true, true, true,
            false, false, false, false, false, false, false, false,
            true, true, true, true, true, true, true, true,
            true, true, true, true, true, true, true, true,
            false, false, false,
            true, true,
        };

        public static readonly float[] Value = new float[Count];
        public static readonly float[] Default = new float[Count];

        /// <summary>PlayerPrefs 的键前缀。自检工具要在跑完后把玩家的值原样写回去，所以是 public。</summary>
        public const string Prefix = "IronCrown.Tune.";
        /// <summary>比赛进行中为 true：Apply/Reset 只暂存参数，不再改本局 SimTuning。
        /// 下一局 BuildWorld 前由 BattleBootstrap 临时解冻统一应用，保证回放与本局一致。
        /// 例外：性能档的 AI 思考间隔走 World.RequestAiThinkInterval，作为 Rule 回放事件中途生效。</summary>
        public static bool FreezeSim;

        private static readonly Func<float>[] Getters =
        {
            () => SimTuning.StartGold,
            () => SimTuning.StartWood,
            () => SimTuning.StartFood,
            () => SimTuning.StartStone,
            () => SimTuning.CarryCapacity,
            () => SimTuning.GatherRate[0],
            () => SimTuning.GatherRate[1],
            () => SimTuning.GatherRate[2],
            () => SimTuning.NodeRegen,
            () => SimTuning.FarmFoodRate,
            () => SimTuning.QueueCapacity,
            () => SimTuning.UnitHp[0],
            () => SimTuning.UnitHp[1],
            () => SimTuning.UnitHp[2],
            () => SimTuning.UnitHp[3],
            () => SimTuning.UnitHp[4],
            () => SimTuning.UnitAttack[1],
            () => SimTuning.UnitAttack[2],
            () => SimTuning.UnitSpeed[4],
            () => SimTuning.UnitAttack[4],
            () => SimTuning.StartPeasants,
            () => SimTuning.AiStartGold,
            () => SimTuning.AiStartWood,
            () => SimTuning.AiStartFood,
            () => SimTuning.AiStartStone,
            () => SimTuning.AiStartPeasants,
            () => SimTuning.AiMinArmyToPush,
            () => SimTuning.AiPushAdvantage,
            () => SimTuning.AiPeasantTargetCap,
            () => SimTuning.AiTowerTarget,
            () => SimTuning.AiScoutInterval,
            () => SimTuning.UnitSpeed[0],
            () => SimTuning.UnitSpeed[1],
            () => SimTuning.UnitSpeed[2],
            () => SimTuning.UnitSpeed[3],
            () => SimTuning.PeaceMinutes,
            () => SimTuning.UnitAttack[0],
            () => SimTuning.UnitAttack[3],
            () => SimTuning.HealCostScale,
            () => SimTuning.CastleHealRate,
            () => SimTuning.CastleHealRadius,
            () => SimTuning.UnitArmor[0],
            () => SimTuning.UnitArmor[1],
            () => SimTuning.UnitArmor[2],
            () => SimTuning.UnitArmor[3],
            () => SimTuning.UnitArmor[4],
            () => SimTuning.UnitRange[0],
            () => SimTuning.UnitRange[1],
            () => SimTuning.UnitRange[2],
            () => SimTuning.UnitRange[3],
            () => SimTuning.UnitRange[4],
            () => SimTuning.UnitCostGold[0],
            () => SimTuning.UnitCostGold[1],
            () => SimTuning.UnitCostGold[2],
            () => SimTuning.UnitCostGold[3],
            () => SimTuning.UnitCostGold[4],
            () => SimTuning.UnitCostWood[0],
            () => SimTuning.UnitCostWood[1],
            () => SimTuning.UnitCostWood[2],
            () => SimTuning.UnitCostWood[3],
            () => SimTuning.UnitCostWood[4],
            () => SimTuning.UnitCostFood[0],
            () => SimTuning.UnitCostFood[1],
            () => SimTuning.UnitCostFood[2],
            () => SimTuning.UnitCostFood[3],
            () => SimTuning.UnitCostFood[4],
            () => SimTuning.UnitBuildTime[0],
            () => SimTuning.UnitBuildTime[1],
            () => SimTuning.UnitBuildTime[2],
            () => SimTuning.UnitBuildTime[3],
            () => SimTuning.UnitBuildTime[4],
            () => SimTuning.UnitPop[0],
            () => SimTuning.UnitPop[1],
            () => SimTuning.UnitPop[2],
            () => SimTuning.UnitPop[3],
            () => SimTuning.UnitPop[4],
            () => SimTuning.UnitCooldown[0],
            () => SimTuning.UnitCooldown[1],
            () => SimTuning.UnitCooldown[2],
            () => SimTuning.UnitCooldown[3],
            () => SimTuning.UnitCooldown[4],
            () => SimTuning.UnitAttackPerLevel,
            () => SimTuning.UnitHpPerLevel,
            () => SimTuning.UnitArmorPerLevel,
            () => SimTuning.UnitUpgradeGoldBase,
            () => SimTuning.UnitUpgradeGoldStep,
            () => SimTuning.BuildingHpPerLevel,
            () => SimTuning.BuildingUpgradeWoodBase,
            () => SimTuning.BuildingUpgradeWoodStep,
            () => SimTuning.BuildingUpgradeStoneBase,
            () => SimTuning.BuildingUpgradeStoneStep,
            () => SimTuning.FarmFoodPerLevel,
            () => SimTuning.BuildingTrainSpeedPerLevel,
            () => SimTuning.TowerAttackPerLevel,
            () => SimTuning.TowerRangePerLevel,
            () => SimTuning.CastlePopPerLevel,
            () => SimTuning.OtherPopPerLevel,
            () => SimTuning.UiBarracksListCap,
            () => SimTuning.UiSelectionRingCap,
            () => SimTuning.AutoGatherWeight[0],
            () => SimTuning.AutoGatherWeight[1],
            () => SimTuning.AutoGatherWeight[2],
            () => SimTuning.BuildingCostWood[0],
            () => SimTuning.BuildingCostWood[1],
            () => SimTuning.BuildingCostWood[2],
            () => SimTuning.BuildingCostWood[3],
            () => SimTuning.BuildingCostWood[4],
            () => SimTuning.BuildingCostWood[5],
            () => SimTuning.BuildingCostWood[6],
            () => SimTuning.BuildingCostWood[7],
            () => SimTuning.BuildingCostStone[0],
            () => SimTuning.BuildingCostStone[1],
            () => SimTuning.BuildingCostStone[2],
            () => SimTuning.BuildingCostStone[3],
            () => SimTuning.BuildingCostStone[4],
            () => SimTuning.BuildingCostStone[5],
            () => SimTuning.BuildingCostStone[6],
            () => SimTuning.BuildingCostStone[7],
            () => SimTuning.BuildingHp[0],
            () => SimTuning.BuildingHp[1],
            () => SimTuning.BuildingHp[2],
            () => SimTuning.BuildingHp[3],
            () => SimTuning.BuildingHp[4],
            () => SimTuning.BuildingHp[5],
            () => SimTuning.BuildingHp[6],
            () => SimTuning.BuildingHp[7],
            () => SimTuning.BuildingBuildTime[0],
            () => SimTuning.BuildingBuildTime[1],
            () => SimTuning.BuildingBuildTime[2],
            () => SimTuning.BuildingBuildTime[3],
            () => SimTuning.BuildingBuildTime[4],
            () => SimTuning.BuildingBuildTime[5],
            () => SimTuning.BuildingBuildTime[6],
            () => SimTuning.BuildingBuildTime[7],
            () => SimTuning.BuildingPopCap[0],
            () => SimTuning.BuildingPopCap[1],
            () => SimTuning.BuildingPopCap[2],
            () => SimTuning.BuildingPopCap[3],
            () => SimTuning.BuildingPopCap[4],
            () => SimTuning.BuildingPopCap[5],
            () => SimTuning.BuildingPopCap[6],
            () => SimTuning.BuildingPopCap[7],
            () => SimTuning.BuildingVision[0],
            () => SimTuning.BuildingVision[1],
            () => SimTuning.BuildingVision[2],
            () => SimTuning.BuildingVision[3],
            () => SimTuning.BuildingVision[4],
            () => SimTuning.BuildingVision[5],
            () => SimTuning.BuildingVision[6],
            () => SimTuning.BuildingVision[7],
            () => SimTuning.TowerAttack,
            () => SimTuning.TowerRange,
            () => SimTuning.TowerCooldown,
            () => Replays.MaxFiles,
            () => CustomMaps.Slots,
        };

        private static readonly Action<float>[] Setters =
        {
            v => SimTuning.StartGold = Mathf.RoundToInt(v),
            v => SimTuning.StartWood = Mathf.RoundToInt(v),
            v => SimTuning.StartFood = Mathf.RoundToInt(v),
            v => SimTuning.StartStone = Mathf.RoundToInt(v),
            v => SimTuning.CarryCapacity = v,
            v => SimTuning.GatherRate[0] = v,
            v => SimTuning.GatherRate[1] = v,
            v => SimTuning.GatherRate[2] = v,
            v => SimTuning.NodeRegen = v,
            v => SimTuning.FarmFoodRate = v,
            v => SimTuning.QueueCapacity = Mathf.RoundToInt(v),
            v => SimTuning.UnitHp[0] = v,
            v => SimTuning.UnitHp[1] = v,
            v => SimTuning.UnitHp[2] = v,
            v => SimTuning.UnitHp[3] = v,
            v => SimTuning.UnitHp[4] = v,
            v => SimTuning.UnitAttack[1] = v,
            v => SimTuning.UnitAttack[2] = v,
            v => SimTuning.UnitSpeed[4] = v,
            v => SimTuning.UnitAttack[4] = v,
            v => SimTuning.StartPeasants = Mathf.RoundToInt(v),
            v => SimTuning.AiStartGold = Mathf.RoundToInt(v),
            v => SimTuning.AiStartWood = Mathf.RoundToInt(v),
            v => SimTuning.AiStartFood = Mathf.RoundToInt(v),
            v => SimTuning.AiStartStone = Mathf.RoundToInt(v),
            v => SimTuning.AiStartPeasants = Mathf.RoundToInt(v),
            v => SimTuning.AiMinArmyToPush = Mathf.RoundToInt(v),
            v => SimTuning.AiPushAdvantage = v,
            v => SimTuning.AiPeasantTargetCap = Mathf.RoundToInt(v),
            v => SimTuning.AiTowerTarget = Mathf.RoundToInt(v),
            v => SimTuning.AiScoutInterval = v,
            v => SimTuning.UnitSpeed[0] = v,
            v => SimTuning.UnitSpeed[1] = v,
            v => SimTuning.UnitSpeed[2] = v,
            v => SimTuning.UnitSpeed[3] = v,
            v => SimTuning.PeaceMinutes = v,
            v => SimTuning.UnitAttack[0] = v,
            v => SimTuning.UnitAttack[3] = v,
            v => SimTuning.HealCostScale = v,
            v => SimTuning.CastleHealRate = v,
            v => SimTuning.CastleHealRadius = v,
            v => SimTuning.UnitArmor[0] = v,
            v => SimTuning.UnitArmor[1] = v,
            v => SimTuning.UnitArmor[2] = v,
            v => SimTuning.UnitArmor[3] = v,
            v => SimTuning.UnitArmor[4] = v,
            v => SimTuning.UnitRange[0] = v,
            v => SimTuning.UnitRange[1] = v,
            v => SimTuning.UnitRange[2] = v,
            v => SimTuning.UnitRange[3] = v,
            v => SimTuning.UnitRange[4] = v,
            v => SimTuning.UnitCostGold[0] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostGold[1] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostGold[2] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostGold[3] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostGold[4] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostWood[0] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostWood[1] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostWood[2] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostWood[3] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostWood[4] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostFood[0] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostFood[1] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostFood[2] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostFood[3] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCostFood[4] = Mathf.RoundToInt(v),
            v => SimTuning.UnitBuildTime[0] = v,
            v => SimTuning.UnitBuildTime[1] = v,
            v => SimTuning.UnitBuildTime[2] = v,
            v => SimTuning.UnitBuildTime[3] = v,
            v => SimTuning.UnitBuildTime[4] = v,
            v => SimTuning.UnitPop[0] = Mathf.RoundToInt(v),
            v => SimTuning.UnitPop[1] = Mathf.RoundToInt(v),
            v => SimTuning.UnitPop[2] = Mathf.RoundToInt(v),
            v => SimTuning.UnitPop[3] = Mathf.RoundToInt(v),
            v => SimTuning.UnitPop[4] = Mathf.RoundToInt(v),
            v => SimTuning.UnitCooldown[0] = v,
            v => SimTuning.UnitCooldown[1] = v,
            v => SimTuning.UnitCooldown[2] = v,
            v => SimTuning.UnitCooldown[3] = v,
            v => SimTuning.UnitCooldown[4] = v,
            v => SimTuning.UnitAttackPerLevel = v,
            v => SimTuning.UnitHpPerLevel = v,
            v => SimTuning.UnitArmorPerLevel = Mathf.RoundToInt(v),
            v => SimTuning.UnitUpgradeGoldBase = Mathf.RoundToInt(v),
            v => SimTuning.UnitUpgradeGoldStep = Mathf.RoundToInt(v),
            v => SimTuning.BuildingHpPerLevel = v,
            v => SimTuning.BuildingUpgradeWoodBase = Mathf.RoundToInt(v),
            v => SimTuning.BuildingUpgradeWoodStep = Mathf.RoundToInt(v),
            v => SimTuning.BuildingUpgradeStoneBase = Mathf.RoundToInt(v),
            v => SimTuning.BuildingUpgradeStoneStep = Mathf.RoundToInt(v),
            v => SimTuning.FarmFoodPerLevel = v,
            v => SimTuning.BuildingTrainSpeedPerLevel = v,
            v => SimTuning.TowerAttackPerLevel = v,
            v => SimTuning.TowerRangePerLevel = v,
            v => SimTuning.CastlePopPerLevel = Mathf.RoundToInt(v),
            v => SimTuning.OtherPopPerLevel = Mathf.RoundToInt(v),
            v => SimTuning.UiBarracksListCap = Mathf.RoundToInt(v),
            v => SimTuning.UiSelectionRingCap = Mathf.RoundToInt(v),
            v => SimTuning.AutoGatherWeight[0] = Mathf.RoundToInt(v),
            v => SimTuning.AutoGatherWeight[1] = Mathf.RoundToInt(v),
            v => SimTuning.AutoGatherWeight[2] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostWood[0] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostWood[1] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostWood[2] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostWood[3] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostWood[4] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostWood[5] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostWood[6] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostWood[7] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostStone[0] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostStone[1] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostStone[2] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostStone[3] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostStone[4] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostStone[5] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostStone[6] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingCostStone[7] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingHp[0] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingHp[1] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingHp[2] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingHp[3] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingHp[4] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingHp[5] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingHp[6] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingHp[7] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingBuildTime[0] = v,
            v => SimTuning.BuildingBuildTime[1] = v,
            v => SimTuning.BuildingBuildTime[2] = v,
            v => SimTuning.BuildingBuildTime[3] = v,
            v => SimTuning.BuildingBuildTime[4] = v,
            v => SimTuning.BuildingBuildTime[5] = v,
            v => SimTuning.BuildingBuildTime[6] = v,
            v => SimTuning.BuildingBuildTime[7] = v,
            v => SimTuning.BuildingPopCap[0] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingPopCap[1] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingPopCap[2] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingPopCap[3] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingPopCap[4] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingPopCap[5] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingPopCap[6] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingPopCap[7] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingVision[0] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingVision[1] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingVision[2] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingVision[3] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingVision[4] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingVision[5] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingVision[6] = Mathf.RoundToInt(v),
            v => SimTuning.BuildingVision[7] = Mathf.RoundToInt(v),
            v => SimTuning.TowerAttack = v,
            v => SimTuning.TowerRange = v,
            v => SimTuning.TowerCooldown = v,
            v => Replays.MaxFiles = Mathf.RoundToInt(v),
            v => CustomMaps.Slots = Mathf.RoundToInt(v),
        };

        public static void Load()
        {
            // 先拿一份"出厂值"，再覆盖玩家存过的
            CaptureDefaults();
            for (int i = 0; i < Count; i++)
                Value[i] = PlayerPrefs.GetFloat(Prefix + i, Default[i]);
            Apply();
        }

        public static void Save()
        {
            for (int i = 0; i < Count; i++) PlayerPrefs.SetFloat(Prefix + i, Value[i]);
            PlayerPrefs.Save();
        }

        /// <summary>把 Value[] 推给 Sim。下一局生效。</summary>
        public static void Apply()
        {
            for (int i = 0; i < Count; i++)
            {
                Value[i] = Mathf.Clamp(Value[i], Min[i], Max[i]);
                // 槽位上限只影响列表/存盘 UI，不属于 Sim；比赛中也立即生效。
                if (!FreezeSim || i == IdReplaySlots || i == IdCustomMapSlots) Setters[i](Value[i]);
            }
        }

        /// <summary>恢复出厂值（从 Sim 的数值表来，不另写一套数字）。</summary>
        public static void ResetToDefaults()
        {
            if (!FreezeSim) ResetSimDefaultsKeepingSettings();
            for (int i = 0; i < Count; i++) Value[i] = Default[i];
            Save();
            Apply();
        }

        private static void CaptureDefaults()
        {
            ResetSimDefaultsKeepingSettings();
            // 这两项是 Game 层设置：CaptureDefaults 不能把当前值当默认值，
            // 否则玩家改一次后「恢复默认」会把它当成新默认。先回出厂值再抄。
            Replays.MaxFiles = Replays.DefaultMaxFiles;
            CustomMaps.Slots = CustomMaps.DefaultSlots;
            for (int i = 0; i < Count; i++)
            {
                Default[i] = Getters[i]();
                Value[i] = Default[i];
            }
        }

        /// <summary>
        /// 自动列阵 / 远程风筝属于「设置」页，不属于这里的参数表。SimTuning.ResetDefaults()
        /// 会把它们一并设回默认；参数面板恢复默认时不应该顺手把玩家的设置改掉，所以这里保留原值。
        /// </summary>
        private static void ResetSimDefaultsKeepingSettings()
        {
            bool autoFormation = SimTuning.AutoFormation;
            int kiteMode = SimTuning.KiteMode;
            bool autoGatherIdle = SimTuning.AutoGatherIdlePeasants;
            SimTuning.ResetDefaults();
            SimTuning.AutoFormation = autoFormation;
            SimTuning.KiteMode = kiteMode;
            SimTuning.AutoGatherIdlePeasants = autoGatherIdle;
        }

        public static string Format(int id)
        {
            return IsInt[id]
                ? Mathf.RoundToInt(Value[id]).ToString()
                : Value[id].ToString("0.00");
        }

        public static void Add(int id, int direction)
        {
            Value[id] = Mathf.Clamp(Value[id] + Step[id] * direction, Min[id], Max[id]);
        }
    }
}
