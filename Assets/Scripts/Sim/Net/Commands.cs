using System;
using System.Collections.Generic;

namespace IronCrown.Sim
{
    /// <summary>
    /// 一条玩家指令的类型。**只增不改**：录像文件里存的是数字，
    /// 改顺序会让老录像把"移动"读成"攻击"。
    /// </summary>
    public enum CommandType : byte
    {
        None = 0,
        Move = 1,
        AttackMove = 2,
        Attack = 3,
        Gather = 4,
        Build = 5,
        Train = 6,
        Stop = 7,
        ResumeBuild = 8,
        UpgradeUnit = 9,
        UpgradeBuilding = 10,
        AllAttack = 11,
        AllRetreat = 12,
        SellFood = 13,
        SellWood = 14,
        /// <summary>把某座建筑所属类型的全部同型建筑一起升到下一级（玩家 2026-12-14）。</summary>
        UpgradeBuildingAll = 15,
        /// <summary>玩家主动拆除自己的一座建筑（按已投入资源退一半）。</summary>
        DemolishBuilding = 16,
        /// <summary>持续进攻：默认全军进攻的延续版，拆完当前目标后自动打下一座（0.9.0.239）。</summary>
        AllAttackSustained = 17,
        /// <summary>停止持续进攻：不撤军，只停止后续自动换城。</summary>
        AllAttackSustainedStop = 18,
        /// <summary>规则档中途变更（A=规则 id，X=新值）；只在单机对局、且已录制进回放时允许。</summary>
        Rule = 19,
    }

    /// <summary>
    /// 一条可序列化的指令。
    ///
    /// 为什么要有这一层：`World` 上的指令方法原来只有"直接调用"一种用法，
    /// 于是"回放一局"和"两台机器打同一局"都无从下手 —— 没有东西可以存下来重放。
    /// 这里把指令压成固定字段的结构体，录像就是它的数组，以后做帧同步也是同一份数据。
    ///
    /// 字段含义按类型走（不搞泛型参数，够用且不会写错）：
    ///   Move / AttackMove        X, Z, Ids
    ///   Attack / Gather / ResumeBuild   A, Ids          A = 目标实体 id
    ///   Build                    A = 农民 id, B = 建筑类型, C/D = 格子 x/y
    ///   Train                    A = 建筑 id, B = 兵种
    ///   UpgradeUnit              A = 兵种（Side 是升级方）
    ///   UpgradeBuilding          A = 建筑 id（Side 是升级方）
    ///   AllAttack / AllAttackSustained / AllAttackSustainedStop / AllRetreat   Side
    ///   Rule                     A = 规则 id（1=AI 思考间隔），X = 新值
    ///   SellFood / SellWood      A = 数量（Side 是卖的一方）
    /// </summary>
    public struct SimCommand
    {
        /// <summary>在第几 tick 执行（1 起）。录制时是"下一 tick"，回放时按它排序。</summary>
        public int Tick;

        /// <summary>下单的槽位（0..5）。录像里靠它算每人的操作量；帧同步里靠它分输入。</summary>
        public byte Side;

        public CommandType Type;

        public int A;
        public int B;
        public int C;
        public int D;

        public float X;
        public float Z;

        /// <summary>指令作用的单位 id 列表。没有单位目标的指令为 null。</summary>
        public int[] Ids;

        public bool HasIds { get { return Ids != null && Ids.Length > 0; } }

        public override string ToString()
        {
            return "t" + Tick + " p" + Side + " " + Type
                 + (Ids == null ? "" : " ids" + Ids.Length)
                 + " a" + A + " b" + B + " (" + X.ToString("0.##") + "," + Z.ToString("0.##") + ")";
        }
    }

    /// <summary>
    /// 指令录制器。挂在 `World.Recorder` 上，之后每一条**玩家**指令都会进列表。
    ///
    /// AI 的指令不记：AI 是确定性的（没有随机数、只看世界状态），回放时它会自己再走一遍。
    /// 记了反而会把同一件事做两次（比如训练 double 扣钱），所以录制会跳过 AI 阶段。
    /// </summary>
    public sealed class CommandRecorder
    {
        public readonly List<SimCommand> Commands = new List<SimCommand>(2048);

        public int Count { get { return Commands.Count; } }

        public void Add(SimCommand c) { Commands.Add(c); }

        public void Clear() { Commands.Clear(); }
    }
}
