using System;
using System.Globalization;

namespace IronCrown.Sim
{
    /// <summary>
    /// 可调参数层。原来的数值全是 `const`，改一次要重编译；现在集中到这里，
    /// 界面上的"自定义参数"面板直接改这些字段，下一局生效。
    ///
    /// 设计约束：
    ///   - **Sim 不知道界面存在**：这里只有字段和 Reset，读写全由 Game 层驱动；
    ///   - **默认值单一来源**：`Defs.Units` 里的数值就是默认值，Reset 从那里抄回来，
    ///     不会出现"面板里写 110、Defs 里写 120"两套数字；
    ///   - **改动只影响新建的 World**：已经刷出来的单位持有的是生成时拷贝的 `Def`，
    ///     所以中途改参数不会让场上的兵突然变强（那是另一套机制：升级）。
    /// </summary>
    public static class SimTuning
    {
        // ---- 开局条件：我方（蓝方，含队友）----
        public static int StartGold = 200;
        public static int StartWood = 200;
        public static int StartFood = 320;
        public static int StartStone = 0;

        /// <summary>开局白送几个农民。0 = 一个都不给（全靠主城自己练）。</summary>
        public static int StartPeasants = 3;

        // ---- 开局条件：AI（红方）----
        // 和"我方"分成两套，是因为经常想"我 3 个农民、AI 5 个"这样试平衡：
        // 只用一个全局数的话，想给 AI 加农民就必然把自己也加上。
        public static int AiStartGold = 200;
        public static int AiStartWood = 200;
        public static int AiStartFood = 320;
        public static int AiStartStone = 0;
        public static int AiStartPeasants = 3;

        // ---- AI 策略（参数面板可调）----
        // 这些是"均衡"性格的基准值；激进/龟缩在此基础上按系数缩放（见 SimpleAi.ApplyStance），
        // 所以把门槛调高调低对三种性格都生效，而不是被写死的性格表覆盖掉。
        /// <summary>低于这个兵力不主动进攻，先在家里集结。</summary>
        public static int AiMinArmyToPush = 8;

        /// <summary>要多少火力优势才出门（1.25 = 多 25%）。</summary>
        public static float AiPushAdvantage = 1.25f;

        /// <summary>农民目标上限（收入上限就是它撑起来的）。</summary>
        public static int AiPeasantTargetCap = 22;

        /// <summary>AI 想立几座箭塔。</summary>
        public static int AiTowerTarget = 1;

        /// <summary>侦察间隔（秒）。</summary>
        public static float AiScoutInterval = 45f;

        /// <summary>
        /// AI 两次完整思考之间的秒数。默认 0.5（20Hz 下 10 tick）。
        /// 性能模式可以显式把它放慢（0.75/1.0）；AI 按思考拍计时的计时器都按这个步长走，
        /// 所以模式切换不是简单"少跑几次"而是整拍变慢。该值随快照进回放。
        /// </summary>
        public static float AiThinkInterval = 0.5f;

        // ---- 治疗 ----
        /// <summary>
        /// 治疗方式：0 = 关闭，1 = 主城光环（免费，按秒回），2 = 花资源换血。
        ///
        /// 三种都在**自己主城周围**生效，只是代价不同：
        ///   1 是"慢慢耗"，2 是"一次付清立刻回满"，0 是"打坏了就是打坏了"。
        /// AI 的残血撤退会跟着这个选择变（见 SimpleAi.PullWoundedHome）。
        /// </summary>
        public static int HealMode = 1;

        /// <summary>
        /// 花资源换血时的花费倍率。1 = 严格按"失去血量比例 × 该兵种生产成本"。
        /// 花费按金/木/食三项分别算，各自四舍五入取整。
        /// </summary>
        public static float HealCostScale = 1f;

        /// <summary>主城附近每秒回多少血（只在 <see cref="HealMode"/> = 1 时生效）。</summary>
        public static float CastleHealRate = 2.5f;

        /// <summary>治疗半径（米）。三种模式共用。</summary>
        public static float CastleHealRadius = 9f;

        // ---- 恢复（2026-12-11 玩家要求：「资源/建筑的恢复在玩家侧没有选项」）----
        // 设置面板里各给三档（关/慢/标准/快），这里存的是**倍率**，
        // 基准值仍然是 NodeRegen / BuildingRepairRate —— 参数面板里改基准值不会被设置覆盖。

        /// <summary>资源再生倍率（0 / 0.5 / 1 / 2），乘在 <see cref="NodeRegen"/> 上。</summary>
        public static float NodeRegenScale = 1f;

        /// <summary>建筑自修倍率（0 / 0.5 / 1 / 2），乘在 <see cref="BuildingRepairRate"/> 上。
        /// 默认 0（关）：开着自修时整局回归里出现过 2272 秒的僵持，攻城白打。</summary>
        public static float RepairScale = 0f;

        /// <summary>建筑自修的基准速度（HP/秒）。只修己方**已完工**的建筑，塌了的不会复活。</summary>
        public static float BuildingRepairRate = 1.5f;

        /// <summary>
        /// 和平期（分钟）。2026-12-11 玩家要求："前 N 分钟不能交战，这样才会出现千军万马的局面"。
        /// 0 = 关闭。和平期内**任何伤害都不结算**（不是不能出兵），双方可以放心扩经济、攒大军。
        /// </summary>
        public static float PeaceMinutes = 0f;

        // ---- 采集 ----
        /// <summary>农民一趟能背多少。</summary>
        public static float CarryCapacity = 20f;

        /// <summary>金/木/石 每秒采集速率（名义值，实际到手还要扣掉走路）。</summary>
        public static readonly float[] GatherRate = { 0.65f, 0.70f, 0.45f };

        /// <summary>
        /// 采空的资源点每秒回多少。
        /// 0.35 → 0.15（2026-12-03）：0.35 时 12 个点合计每秒回 4.2，和采集速度同量级，
        /// 矿永远采不完，抢矿没意义。0.15 让"见底"这件事真的会发生。
        /// </summary>
        public static float NodeRegen = 0.15f;

        /// <summary>农场自身产粮（每级再 +40%），不含打工农民。</summary>
        public static float FarmFoodRate = 0.45f;

        // ---- 规则 ----
        /// <summary>
        /// 一座建筑最多排多少个训练单。
        ///
        /// 8 → 20（2026-12-03）：玩家希望能"一口气排一队"。真正的上限是**人口**，
        /// 队列再长也排不满 —— `World.CommandTrain` 会按"现有 + 队列 + 这一个"检查人口，
        /// 所以队列放宽不会让人口超卖，只是让手不用一直点。
        /// </summary>
        public static int QueueCapacity = 20;

        /// <summary>
        /// 集团移动换算法的门槛（2026-12-12）：
        ///   · ≥ <see cref="GroupCorridorUnits"/>：共享走廊（1 次 A*，全队沿同一条路）；
        ///   · ≥ <see cref="FlowFieldUnits"/>：流场（一个目的地只算一次 Dijkstra，单位查表）。
        /// 为什么不是魔法数字：A* 长路径约 0.6 ms/条，走廊/流场把 k 次搜成 1 次；
        /// 8 人以下各自 A* 仍然最准，64 人以上流场的固定成本（约 37k 格 Dijkstra）才摊得平。
        /// </summary>
        public static int GroupCorridorUnits = 8;

        /// <summary>同目的地人数达到这个值就走流场（带缓存，地图版本变了才重算）。
        /// 2026-12-12 按玩家意见从 64 降到 32：32 → 10000 跨得太远，32 人已经是
        /// "32 次 A* ≈ 19 ms"的水平，流场固定成本（约 37k 格）这时已经摊得平。</summary>
        public static int FlowFieldUnits = 32;

        /// <summary>集团移动是否自动列阵（2026-12-13 玩家要求做成选项）。
        /// true = 按阵位排成横队；false = 所有人直接冲向目标点，靠分离自然散开。</summary>
        public static bool AutoFormation = true;

        /// <summary>
        /// 远程风筝：0 = 关闭，1 = 仅 AI（默认），2 = 全部。
        ///
        /// 0 号槽是玩家；默认只让有 AI 的槽位在被近战贴脸时自动后撤。玩家自己的弓兵
        /// 不再因为"全军进攻"被系统拉着来回跑。这个值会进 SimTuning 快照，录像按录制值回放。
        /// </summary>
        public static int KiteMode = 1;

        /// <summary>
        /// 玩家空闲农民自动去采集。新局的设置默认开，但这里默认 false：
        /// 旧录像的 Tune 行没有这个字段，必须保持原来的“不自动采集”，否则老录像会分叉；
        /// 新开局由 GameSettings / BuildWorld 在开局前同步成玩家的设置值。
        /// </summary>
        public static bool AutoGatherIdlePeasants = false;

        /// <summary>
        /// 空闲农民自动采集的金/木/石比例（权重，默认 4:3:1）。按“该类当前采集人数 / 权重”
        /// 补最缺的一类；0 = 不自动去该类，全部为 0 等同不自动采集。自定义参数面板可改，
        /// 进 SimTuning 快照；旧录像缺这个字段时用默认 4:3:1，和 0.307 的旧行为一致。
        /// </summary>
        public static int[] AutoGatherWeight = { 4, 3, 1 };

        /// <summary>界面显示用：兵营训练面板最多列多少座兵营（自定义参数可调）。</summary>
        public static int UiBarracksListCap = 64;

        /// <summary>界面显示用：战斗/地图编辑器一次最多画多少个选择光圈（自定义参数可调）。</summary>
        public static int UiSelectionRingCap = 512;

        // ---- 升级（2026-12-18 玩家要求“自定义参数把升级参数也加进来”）----
        /// <summary>每级单位攻击倍率（0.20 = +20%）、生命倍率、护甲绝对值。</summary>
        public static float UnitAttackPerLevel = 0.2f;
        public static float UnitHpPerLevel = 0.15f;
        public static int UnitArmorPerLevel = 2;

        /// <summary>升到下一级花费 = Base + 当前等级 × Step。</summary>
        public static int UnitUpgradeGoldBase = 100;
        public static int UnitUpgradeGoldStep = 150;

        /// <summary>建筑每级生命倍率（0.5 = +50%）。</summary>
        public static float BuildingHpPerLevel = 0.5f;
        public static int BuildingUpgradeWoodBase = 80;
        public static int BuildingUpgradeWoodStep = 70;
        public static int BuildingUpgradeStoneBase = 40;
        public static int BuildingUpgradeStoneStep = 40;

        public static float FarmFoodPerLevel = 0.4f;
        public static float BuildingTrainSpeedPerLevel = 0.15f;
        public static float TowerAttackPerLevel = 4f;
        public static float TowerRangePerLevel = 1f;
        public static int CastlePopPerLevel = 10;
        public static int OtherPopPerLevel = 4;

        // ---- 单位：生命 / 攻击 / 移速（5 种兵，下标 = (int)UnitType）----
        public static readonly float[] UnitHp = new float[5];
        public static readonly float[] UnitAttack = new float[5];
        public static readonly float[] UnitSpeed = new float[5];
        public static readonly float[] UnitArmor = new float[5];
        public static readonly float[] UnitRange = new float[5];
        public static readonly int[] UnitCostGold = new int[5];
        public static readonly int[] UnitCostWood = new int[5];
        public static readonly int[] UnitCostFood = new int[5];
        public static readonly int[] UnitPop = new int[5];
        public static readonly float[] UnitBuildTime = new float[5];
        public static readonly float[] UnitCooldown = new float[5];

        // ---- 建筑基础参数（8 种建筑，下标 = (int)BuildingType）----
        // 2026-12-28 追加：Defs.Buildings 仍是唯一默认值来源；对应 Tunables 的结尾 51 项。
        // Size/Footprint/FoodRate 是结构性或当前未独立结算的字段，不开放给 F4。
        public static readonly int[] BuildingCostWood = new int[8];
        public static readonly int[] BuildingCostStone = new int[8];
        public static readonly float[] BuildingHp = new float[8];
        public static readonly float[] BuildingBuildTime = new float[8];
        public static readonly int[] BuildingPopCap = new int[8];
        public static readonly float[] BuildingVision = new float[8];
        public static float TowerAttack = 12f;
        public static float TowerRange = 7f;
        public static float TowerCooldown = 1.2f;

        static SimTuning()
        {
            ResetDefaults();
        }

        /// <summary>从 Defs 的原始数值表抄回默认值。</summary>
        public static void ResetDefaults()
        {
            StartGold = 200;
            StartWood = 200;
            StartFood = 320;
            StartStone = 0;
            StartPeasants = 3;

            AiStartGold = 200;
            AiStartWood = 200;
            AiStartFood = 320;
            AiStartStone = 0;
            AiStartPeasants = 3;

            AiMinArmyToPush = 8;
            AiPushAdvantage = 1.25f;
            AiPeasantTargetCap = 22;
            AiTowerTarget = 1;
            AiScoutInterval = 45f;
            AiThinkInterval = 0.5f;

            UnitAttackPerLevel = 0.2f;
            UnitHpPerLevel = 0.15f;
            UnitArmorPerLevel = 2;
            UnitUpgradeGoldBase = 100;
            UnitUpgradeGoldStep = 150;
            BuildingHpPerLevel = 0.5f;
            BuildingUpgradeWoodBase = 80;
            BuildingUpgradeWoodStep = 70;
            BuildingUpgradeStoneBase = 40;
            BuildingUpgradeStoneStep = 40;
            FarmFoodPerLevel = 0.4f;
            BuildingTrainSpeedPerLevel = 0.15f;
            TowerAttackPerLevel = 4f;
            TowerRangePerLevel = 1f;
            CastlePopPerLevel = 10;
            OtherPopPerLevel = 4;
            KiteMode = 1;
            AutoGatherIdlePeasants = false;
            AutoGatherWeight[0] = 4;
            AutoGatherWeight[1] = 3;
            AutoGatherWeight[2] = 1;
            UiBarracksListCap = 64;
            UiSelectionRingCap = 512;

            CastleHealRate = 2.5f;
            CastleHealRadius = 9f;
            HealMode = 1;
            HealCostScale = 1f;
            NodeRegenScale = 1f;
            RepairScale = 0f;
            BuildingRepairRate = 1.5f;
            PeaceMinutes = 0f;

            CarryCapacity = 20f;
            GatherRate[0] = 0.65f;
            GatherRate[1] = 0.70f;
            GatherRate[2] = 0.45f;
            NodeRegen = 0.15f;
            FarmFoodRate = 0.45f;
            QueueCapacity = 20;

            for (int i = 0; i < 5; i++)
            {
                var d = Defs.Units[i];
                UnitHp[i] = d.Hp;
                UnitAttack[i] = d.Attack;
                UnitSpeed[i] = d.Speed;
                UnitArmor[i] = d.Armor;
                UnitRange[i] = d.Range;
                UnitCostGold[i] = d.CostGold;
                UnitCostWood[i] = d.CostWood;
                UnitCostFood[i] = d.CostFood;
                UnitPop[i] = d.Pop;
                UnitBuildTime[i] = d.BuildTime;
                UnitCooldown[i] = d.Cooldown;
            }

            for (int i = 0; i < 8; i++)
            {
                var b = Defs.Buildings[i];
                BuildingCostWood[i] = b.CostWood;
                BuildingCostStone[i] = b.CostStone;
                BuildingHp[i] = b.Hp;
                BuildingBuildTime[i] = b.BuildTime;
                BuildingPopCap[i] = b.PopCap;
                BuildingVision[i] = b.Vision;
            }
            var tower = Defs.Buildings[(int)BuildingType.Tower];
            TowerAttack = tower.Attack;
            TowerRange = tower.Range;
            TowerCooldown = tower.Cooldown;
        }

        // ---------------- 快照（录像用） ----------------

        /// <summary>
        /// 把所有可调参数导成一行文本。录像回放必须用**录制时的那套参数**，
        /// 否则"同一份指令"在回放里会算出不同的经济和兵力，看着像录像坏了。
        ///
        /// 用反射而不是手写清单：以后加参数忘了改这里，也不会静默丢参数
        /// （新字段自动进快照；读到老录像时缺失的项就保持默认值）。
        /// 排序按字段名，保证同一份参数永远导出同一个字符串。
        /// </summary>
        public static string Snapshot()
        {
            var fields = TuningFields();
            var sb = new System.Text.StringBuilder(512);
            for (int i = 0; i < fields.Length; i++)
            {
                var f = fields[i];
                if (f.FieldType == typeof(int))
                {
                    sb.Append(f.Name).Append('=').Append((int)f.GetValue(null)).Append(';');
                }
                else if (f.FieldType == typeof(float))
                {
                    sb.Append(f.Name).Append('=')
                      .Append(((float)f.GetValue(null)).ToString("R", CultureInfo.InvariantCulture))
                      .Append(';');
                }
                else if (f.FieldType == typeof(bool))
                {
                    // AutoFormation 是 bool，以前 Snapshot 直接跳过它：
                    // 录像是关着自动列阵录的，回放时却按当前设置（默认开）跑，阵位不同就会分叉。
                    sb.Append(f.Name).Append('=').Append((bool)f.GetValue(null) ? 1 : 0).Append(';');
                }
                else if (f.FieldType == typeof(int[]))
                {
                    var a = (int[])f.GetValue(null);
                    for (int k = 0; k < a.Length; k++)
                        sb.Append(f.Name).Append('#').Append(k).Append('=').Append(a[k]).Append(';');
                }
                else if (f.FieldType == typeof(float[]))
                {
                    var a = (float[])f.GetValue(null);
                    for (int k = 0; k < a.Length; k++)
                        sb.Append(f.Name).Append('#').Append(k).Append('=')
                          .Append(a[k].ToString("R", CultureInfo.InvariantCulture)).Append(';');
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// 按快照还原。先回默认值再覆盖 —— 这样参数表变过之后，老录像里没有的项
        /// 会落到当前默认值，而不是继承上一个回放留下的脏值。
        /// </summary>
        public static void Restore(string snapshot)
        {
            ResetDefaults();
            if (string.IsNullOrEmpty(snapshot)) return;

            var fields = TuningFields();
            string[] parts = snapshot.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                string tok = parts[i];
                if (tok.Length < 3) continue;
                int eq = tok.IndexOf('=');
                if (eq <= 0) continue;

                string key = tok.Substring(0, eq);
                string val = tok.Substring(eq + 1);

                int hash = key.IndexOf('#');
                int index = -1;
                string name = key;
                if (hash > 0)
                {
                    name = key.Substring(0, hash);
                    if (!int.TryParse(key.Substring(hash + 1), out index)) continue;
                }

                var f = FindField(fields, name);
                if (f == null) continue;

                if (f.FieldType == typeof(int))
                {
                    int v;
                    if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                        f.SetValue(null, v);
                }
                else if (f.FieldType == typeof(float))
                {
                    float v;
                    if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                        f.SetValue(null, v);
                }
                else if (f.FieldType == typeof(bool))
                {
                    int v;
                    if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                        f.SetValue(null, v != 0);
                }
                else if (f.FieldType == typeof(int[]))
                {
                    var a = (int[])f.GetValue(null);
                    int v;
                    if (index >= 0 && index < a.Length
                        && int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                        a[index] = v;
                }
                else if (f.FieldType == typeof(float[]))
                {
                    var a = (float[])f.GetValue(null);
                    float v;
                    if (index >= 0 && index < a.Length
                        && float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                        a[index] = v;
                }
            }
        }

        private static System.Reflection.FieldInfo[] _fieldCache;

        private static System.Reflection.FieldInfo[] TuningFields()
        {
            if (_fieldCache != null) return _fieldCache;
            var all = typeof(SimTuning).GetFields(System.Reflection.BindingFlags.Public
                                                   | System.Reflection.BindingFlags.Static);
            Array.Sort(all, delegate (System.Reflection.FieldInfo a, System.Reflection.FieldInfo b)
            {
                return string.CompareOrdinal(a.Name, b.Name);
            });
            _fieldCache = all;
            return all;
        }

        private static System.Reflection.FieldInfo FindField(System.Reflection.FieldInfo[] fields, string name)
        {
            for (int i = 0; i < fields.Length; i++)
                if (fields[i].Name == name) return fields[i];
            return null;
        }
    }
}
