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

        public const int Count = 36;

        public static readonly string[] Labels =
        {
            "起始金", "起始木", "起始食", "起始石",
            "农民载重", "金 采集/秒", "木 采集/秒", "石 采集/秒",
            "资源再生/秒", "农场产粮/秒", "队列上限",
            "农民生命", "步兵生命", "弓兵生命", "长枪兵生命", "骑兵生命",
            "步兵攻击", "弓兵攻击", "骑兵移速", "骑兵攻击",
            "我方农民", "AI 起始金", "AI 起始木", "AI 起始食", "AI 起始石", "AI 农民",
            "AI 进攻兵力", "AI 优势倍数", "AI 农民上限", "AI 箭塔数", "AI 侦察间隔",
            "农民移速", "步兵移速", "弓兵移速", "长枪兵移速",
            "和平期(分)",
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
        };

        public static readonly bool[] IsInt =
        {
            true, true, true, true,
            false, false, false, false,
            false, false, true,
            false, false, false, false, false,
            false, false, false, false,
            true, true, true, true, true, true,
            true, false, true, true, true,
            false, false, false, false,
            true,
        };

        public static readonly float[] Value = new float[Count];
        public static readonly float[] Default = new float[Count];

        /// <summary>PlayerPrefs 的键前缀。自检工具要在跑完后把玩家的值原样写回去，所以是 public。</summary>
        public const string Prefix = "IronCrown.Tune.";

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
                Setters[i](Value[i]);
            }
        }

        /// <summary>恢复出厂值（从 Sim 的数值表来，不另写一套数字）。</summary>
        public static void ResetToDefaults()
        {
            ResetSimDefaultsKeepingSettings();
            for (int i = 0; i < Count; i++) Value[i] = Getters[i]();
            Save();
            Apply();
        }

        private static void CaptureDefaults()
        {
            ResetSimDefaultsKeepingSettings();
            for (int i = 0; i < Count; i++)
            {
                Default[i] = Getters[i]();
                Value[i] = Default[i];
            }
        }

        /// <summary>
        /// 自动列阵属于「设置」页，不属于这里的 36 项参数。SimTuning.ResetDefaults() 会把它一并
        /// 设回 true；参数面板恢复默认时不应该顺手把玩家的设置改掉，所以这里保留原值。
        /// </summary>
        private static void ResetSimDefaultsKeepingSettings()
        {
            bool autoFormation = SimTuning.AutoFormation;
            SimTuning.ResetDefaults();
            SimTuning.AutoFormation = autoFormation;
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
