using System;
using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 玩家设置（存 PlayerPrefs，不写文件、不用 Addressables）。
    /// 纯静态：读的地方直接 GameSettings.Volume，不需要到处传引用。
    /// </summary>
    public static class GameSettings
    {
        private const string KVolume = "IronCrown.Settings.Volume";
        private const string KShadows = "IronCrown.Settings.Shadows";
        private const string KMinimap = "IronCrown.Settings.Minimap";
        private const string KMinimapRotate = "IronCrown.Settings.MinimapRotate";
        private const string KLabels = "IronCrown.Settings.Labels";
        private const string KLabelAvoid = "IronCrown.Settings.LabelAvoid";
        private const string KDebugInfo = "IronCrown.Settings.ShowDebugInfo";
        private const string KClearBodyFont = "IronCrown.Settings.ClearBodyFont";
        private const string KLightReport = "IronCrown.Settings.LightReport";
        private const string KSpeed = "IronCrown.Settings.SpeedIndex";
        private const string KSpeedValue = "IronCrown.Settings.SpeedValue";
        private const string KFullscreen = "IronCrown.Settings.Fullscreen";
        private const string KMapSize = "IronCrown.Settings.MapSize";
        private const string KResIndex = "IronCrown.Settings.ResourceIndex";
        private const string KAiDiff = "IronCrown.Settings.AiDifficulty";
        private const string KFog = "IronCrown.Settings.Fog";
        private const string KMapPreset = "IronCrown.Settings.MapPreset";
        private const string KMultiMapSlot = "IronCrown.Settings.MultiMapSlot";
        private const string KMatchMode = "IronCrown.Settings.MatchMode";
        private const string KAllyDiff = "IronCrown.Settings.AllyDifficulty";
        private const string KSides = "IronCrown.Settings.Sides";
        private const string KSideCount = "IronCrown.Settings.SideCount.";
        private const string KSideDiff = "IronCrown.Settings.SideDifficulty.";
        private const string KAiPersona = "IronCrown.Settings.AiPersona";
        private const string KRecord = "IronCrown.Settings.RecordReplays";
        private const string KHealMode = "IronCrown.Settings.HealMode";
        private const string KAutoFormation = "IronCrown.Settings.AutoFormation";
        private const string KKiteMode = "IronCrown.Settings.KiteMode";
        private const string KPerformanceProfile = "IronCrown.Settings.PerformanceProfile";
        private const string KPerformanceMode = "IronCrown.Settings.PerformanceMode";
        private const string KRunInBackground = "IronCrown.Settings.RunInBackground";
        private const string KPathReuse = "IronCrown.Settings.PathReuse";
        private const string KAutoVisualQuality = "IronCrown.Settings.AutoVisualQuality";
        private const string KAutoGatherIdle = "IronCrown.Settings.AutoGatherIdle";
        private const string KSimThrottle = "IronCrown.Settings.SimThrottle";
        private const string KSimThrottleMin = "IronCrown.Settings.SimThrottleMin";

        /// <summary>
        /// 自动列阵的**持久值**。以前直接拿 SimTuning.AutoFormation 当存档字段：
        /// 启动时 GameSettings.Load() 先把它设对，紧接着 Tunables.Load() 的
        /// CaptureDefaults() 又调用 SimTuning.ResetDefaults() 把它冲回 true ——
        /// 于是玩家关掉自动列阵，下次打开又变成开。现在设置层自己保存一份，再同步给 Sim。
        /// </summary>
        private static bool _autoFormation = true;

        /// <summary>自动列阵：改完立刻生效，同时保留独立的存档值。</summary>
        public static bool AutoFormation
        {
            get { return _autoFormation; }
            set { _autoFormation = value; SimTuning.AutoFormation = value; }
        }

        public static readonly string[] AutoFormationNames = { "开", "关" };
        private const string KRegenMode = "IronCrown.Settings.RegenMode";
        private const string KRepairMode = "IronCrown.Settings.RepairMode";
    private const string KStyle = "IronCrown.Settings.RenderStyle";
    private const string KHdBudget = "IronCrown.Settings.HdBudget";
    private const string KUnitShadow = "IronCrown.Settings.UnitShadow";
    private const string KBuildStyle = "IronCrown.Settings.BuildStyle";
    private const string KTerrain = "IronCrown.Settings.TerrainLook";
        private const string KMusicMode = "IronCrown.Settings.MusicMode";
        private const string KWindow = "IronCrown.Settings.WindowSize";
        /// <summary>
        /// 设置格式版本。2026-12-15：以前每次 Load 都调用 Migrate/MigrateMenu，
        /// 相当于把已经迁移过的新值再迁一次（高清→精细、高清→写实建筑），
        /// 玩家看到的就是"外观设置没保存"。迁移只允许做一次，做完写这个标记。
        /// </summary>
        private const string KSchema = "IronCrown.Settings.Schema";
        private const int SchemaVersion = 4;

        /// <summary>主音量 0~1，按 0.1 一档。</summary>
        public static float Volume = 0.8f;
        /// <summary>阴影开关。</summary>
        public static bool Shadows = true;
        /// <summary>小地图显示。</summary>
        public static bool Minimap = true;
        /// <summary>小地图跟随镜头 yaw 旋转（关闭则固定北向，地图仍保持圆形外框）。</summary>
        public static bool MinimapRotate = true;
        /// <summary>0 = 仅受伤/选中（Smart），1 = 全部，2 = 关闭，3 = 仅选中/悬停（血条常驻）。和枚举一一对应。</summary>
        public static int LabelMode = 0;
        /// <summary>
        /// 头顶标签同屏避让（默认开）。开：按优先级用矩形避让 + 躲开 HUD 面板；
        /// 关：允许所有符合条件的标签同时显示（“全部”模式下会重叠）。
        /// </summary>
        public static bool LabelAvoid = true;
        /// <summary>
        /// 顶栏下方第二行的 FPS / tick / 寻路诊断是否常驻。默认关闭，只保留第一行玩家统计；
        /// 开关在设置→性能（2026-12-29 玩家要求）。
        /// </summary>
        public static bool ShowDebugInfo = false;
        /// <summary>
        /// 正文字体：false = 全局楷体；true = 20 号以下（正文/数值/说明）换无衬线，20 号及以上标题仍保留楷体。
        /// 开关在设置→显示与系统（2026-12-29 玩家要求）。
        /// </summary>
        public static bool ClearBodyFont = false;
        /// <summary>结算战报是否用浅色羊皮纸版（true）；false 保留原来的深色战报。</summary>
        public static bool LightReport = true;
        /// <summary>
        /// 倍速档位下标（只用于顶栏那个 ×N 下拉的"当前是哪一档"）。
        /// 真正的数值是 <see cref="SpeedValue"/> —— 2026-12-11 玩家要求"速度能像别的参数一样自己填"，
        /// 三档按钮就装不下了，所以存一个浮点值，档位只是"它恰好等于某个常用值"。
        /// </summary>
        public static int SpeedIndex = 1;

        /// <summary>倍速的真实数值。范围见 <see cref="SpeedMin"/>/<see cref="SpeedMax"/>。</summary>
        public static float SpeedValue = 1f;
        public const float SpeedMin = 0.25f;

        /// <summary>
        /// 上限。2026-12-11 从 4 提到 20：玩家要求"自定义参数里能填更大的值，甚至别设上限"。
        /// 完全无上限会让 20 Hz 的模拟在高速下跳步（一次 tick 走太远，寻路会穿墙），
        /// 所以留一道很松的闸：20× 已经够看大图全局，也够把一局跑完。
        /// </summary>
        public const float SpeedMax = 20f;
        public const float SpeedStep = 0.25f;

        /// <summary>全屏（打包后默认全屏，按 F11 切换）。</summary>
        public static bool Fullscreen = true;

        /// <summary>
        /// 窗口大小档位（只在非全屏时生效）：0 = 1280×720，1 = 1600×900，2 = 1920×1080，3 = 屏幕的 80%。
        /// 窗口本身是**可拉伸**的（PlayerSettings.resizableWindow），拖边缘时 CanvasScaler 会按新高度重算，
        /// 所以"整个界面按比例缩放"是引擎那边的行为，这一档只是给一个合适的起始尺寸。
        /// </summary>
        public static readonly string[] WindowSizeNames = { "1280 × 720", "1600 × 900", "1920 × 1080", "屏幕 80%" };
        /// <summary>设置页合并后的“窗口大小”下拉：第一项是全屏，其余对应 WindowSizeIndex。</summary>
        public static readonly string[] WindowModeNames =
        {
            "全屏", "1280 × 720", "1600 × 900", "1920 × 1080", "屏幕 80%",
        };
        public static int WindowSizeIndex = 1;

        // ---- 自定义对局 ----

        /// <summary>地图边长（重开时生效）。</summary>
        public static int MapSize = 96;
        /// <summary>起始资源档位：0=0.5× 1=1× 2=2×。</summary>
        public static int ResourceIndex = 1;
        /// <summary>战争迷雾开关。</summary>
        public static bool Fog = true;
        /// <summary>内置地图下标：0 = 随机，其余见 Sim.MapLibrary.Presets。</summary>
        public static int MapPreset = 0;
        /// <summary>非标准模式（不等人数/三方）选的自定义地图槽位：0 = 自动平衡图。</summary>
        public static int MultiMapSlot = 0;

        /// <summary>方数：2 或 3。每方人数在 SideCounts，难度在 SideDifficulties。</summary>
        public static int Sides = 2;
        public static readonly int[] SideCounts = { 1, 1, 1 };
        public static readonly int[] SideDifficulties = { 1, 1, 1 };
        public static readonly string[] SideNames = { "蓝方", "红方", "紫方" };

        /// <summary>旧界面/旧测试用的标准模式映射；新模式不能只用一个下标表示。</summary>
        public static bool IsStandardMode
        {
            get
            {
                return Sides == 2 && SideCounts[0] == SideCounts[1]
                       && SideCounts[0] >= 1 && SideCounts[0] <= 3;
            }
        }

        /// <summary>旧设置页的 1v1/2v2/3v3 三档；新模式界面用 ModeLabel。</summary>
        public static int MatchMode
        {
            get { return IsStandardMode ? SideCounts[0] - 1 : 0; }
            set
            {
                int n = Mathf.Clamp(value, 0, 2) + 1;
                Sides = 2;
                SideCounts[0] = n; SideCounts[1] = n; SideCounts[2] = 1;
            }
        }

        public static int AiDifficulty
        {
            get { return Mathf.Clamp(SideDifficulties[1], 0, 2); }
            set { SideDifficulties[1] = Mathf.Clamp(value, 0, 2); }
        }

        public static int AllyDifficulty
        {
            get { return Mathf.Clamp(SideDifficulties[0], 0, 2); }
            set { SideDifficulties[0] = Mathf.Clamp(value, 0, 2); }
        }

        /// <summary>
        /// AI 性格：0 = 随机（按主城坐标抽签），1 = 激进，2 = 均衡，3 = 龟缩。
        /// 敌我通用 —— 玩家自己的那一边永远不挂 AI（0 号槽），所以实际影响的是所有 AI 槽位。
        /// </summary>
        public static int AiPersona = 0;

        public static readonly string[] PersonaNames = { "随机", "激进", "均衡", "龟缩" };

        /// <summary>
        /// 打完一局要不要存回放。关掉就一个字节都不写盘（不是"存了再隐藏"）。
        /// 一份 10 分钟的 1v1 约 15~35 KB，60 份上限大约 1~2 MB —— 硬盘不心疼，
        /// 但有人就是不想要这些文件，给个开关。
        /// </summary>
        public static bool RecordReplays = true;

        /// <summary>
        /// 治疗方式：0 = 关闭，1 = 主城光环（免费），2 = 花资源换血。
        /// 直接映射到 `SimTuning.HealMode`；改完立刻生效（不用重开一局）。
        /// </summary>
        public static int HealMode = 1;

        public static readonly string[] HealModeNames = { "关闭", "主城光环", "花资源" };

        /// <summary>
        /// 远程风筝：0 = 关闭，1 = 仅 AI（默认），2 = 全部。
        /// 默认只管 AI，避免玩家全军进攻时弓兵被系统自动拉着来回跑。
        /// 对局中改它和别的规则设置一样，下一局 BuildWorld 才推给 Sim。
        /// </summary>
        public static int KiteMode = 1;

        public static readonly string[] KiteModeNames = { "关闭", "仅 AI", "全部" };

        /// <summary>性能档：见 <see cref="PerformanceProfile.Names"/>。自动只调呈现/执行，不自动改规则。</summary>
        public static int ProfileIndex = PerformanceProfile.Auto;

        /// <summary>显式性能模式：允许性能档改变模拟规则（目前是 AI 思考间隔），默认关闭。</summary>
        public static bool PerformanceMode = false;

        /// <summary>
        /// 切到其他应用（窗口失去焦点或最小化）时继续运行；false = 后台停帧（旧行为）。
        /// 玩家要求做成可自定义，且默认继续运行，方便开着游戏工作或做后台测试。
        /// Unity 只有一个 Application.runInBackground 标志，最小化和失焦共用这一个开关。
        /// </summary>
        public static bool RunInBackground = true;

        /// <summary>
        /// 自动模拟减速（time dilation）：tick 成本超过预算时降低模拟 wall-clock 速度。
        /// 默认开；高负载下比关掉更不容易让帧循环积压 tick。
        /// </summary>
        public static bool AutoSimThrottle = true;

        /// <summary>工人 Gathering/Building 路径版本复用；默认开，可在性能页关闭。</summary>
        public static bool PathReuse = true;

        /// <summary>
        /// 自动画质：只在性能档=自动、帧时间高且视觉开销也高时临时降画质（关阴影/收紧标签）。
        /// 默认开；关掉后阴影始终按设置里的「阴影」档显示，不再随帧时间闪。
        /// </summary>
        public static bool AutoVisualQuality = true;

        /// <summary>
        /// 空闲农民自动采集（默认开，下一局生效）：玩家槽位里 Idle 的农民会自动去矿/树/石。
        /// 不覆盖已有采集/建造/移动命令；切换后下一局新世界才把值推给 SimTuning。
        /// </summary>
        public static bool AutoGatherIdlePeasants = true;

        /// <summary>自动模拟减速的下限，按档选择；默认 25%（与 0.255 的固定下限一致）。</summary>
        public static readonly float[] SimThrottleMins = { 0.125f, 0.25f, 0.5f, 0.75f };
        public static readonly string[] SimThrottleMinNames = { "12.5%", "25%", "50%", "75%" };
        public static int SimThrottleMinIndex = 1;

        public static float SimThrottleMin
        {
            get
            {
                return SimThrottleMins[Mathf.Clamp(SimThrottleMinIndex, 0, SimThrottleMins.Length - 1)];
            }
        }

        /// <summary>
        /// 资源再生档位：0 关 / 1 慢 / 2 标准 / 3 快。
        /// 它是**倍率**，乘在「自定义参数」里的"资源再生/秒"上 —— 两边都改也不会互相覆盖。
        /// </summary>
        public static int RegenMode = 2;

        /// <summary>
        /// 建筑自修档位：0 关 / 1 慢 / 2 标准 / 3 快。只修己方已完工的建筑，塌了的不复活。
        ///
        /// 默认**关**：整局回归里开着自修时 3v3 出现过 2272 秒的僵持（同一天另外两次是 634 / 1271 秒），
        /// 攻下来的伤害又被修回去，是玩家最讨厌的"推不动"。功能留着，按需打开。
        /// </summary>
        public static int RepairMode = 0;

        /// <summary>两档"恢复"共用一套倍率与名字。改完立刻生效（不用重开一局）。</summary>
        public static readonly float[] RecoveryScales = { 0f, 0.5f, 1f, 2f };
        public static readonly string[] RecoveryModeNames = { "关", "慢", "标准", "快" };

        public static float RegenScale
        {
            get { return RecoveryScales[Mathf.Clamp(RegenMode, 0, RecoveryScales.Length - 1)]; }
        }

        public static float RepairScale
        {
            get { return RecoveryScales[Mathf.Clamp(RepairMode, 0, RecoveryScales.Length - 1)]; }
        }

        /// <summary>
        /// 画面风格：0 = 极简（每个兵一个几何体，和以前一样）/ 1 = 精细（多部件剪影）。
        /// 两档都走实例化渲染，切换是**立刻生效**（重建批次），不用重开一局。
        /// 详见 <see cref="RenderStyle"/>。
        /// </summary>
        public static int RenderStyle = 1;

        /// <summary>
    /// 高清保护：0 = 本局新建 900 / 可见高模兵上限 900，1 = 1800，2 = 关闭。
        /// 保护计数是**本局新建高清实例**（池里跨局保留的不算），不是场上总兵力；关闭后不要再用超大高清军队长时间打。
        /// </summary>
        public static int HdBudgetIndex = 0;
    public static readonly string[] HdBudgetNames = { "900 实例", "1800 实例", "关闭（涨内存）" };
        public static int HdBudgetLimit
        {
            get { return HdBudgetIndex <= 0 ? 900 : (HdBudgetIndex == 1 ? 1800 : 0); }
        }

    /// <summary>
    /// 近景高清兵的阴影质量：0 = 真实高模投影（默认，和最早版本一致）；
    /// 1 = 混合（最多200个高清兵投真实影，超出改用批次低模代理）；2 = 全部低模代理（最省GPU）。
    /// 关卡阴影总开关关闭时，这里无论选什么都不投单位阴影。
    /// </summary>
    public static int UnitShadowIndex = 0;
    public static readonly string[] UnitShadowNames =
    {
        "真实高模", "混合 200", "低模代理",
    };

    /// <summary>设置页「阴影」一行把总开关与单位阴影质量合并，避免两个影子开关打架。</summary>
    public static readonly string[] ShadowQualityNames =
    {
        "关", "真实高模", "混合 200", "低模代理",
    };

    /// <summary>0=关；1..3 = 分别对应 UnitShadowIndex 0..2。</summary>
    public static int ShadowQualityIndex
    {
        get
        {
            if (!Shadows) return 0;
            return 1 + Mathf.Clamp(UnitShadowIndex, 0, UnitShadowNames.Length - 1);
        }
        set
        {
            if (value <= 0)
            {
                Shadows = false;
                return;
            }
            Shadows = true;
            UnitShadowIndex = Mathf.Clamp(value - 1, 0, UnitShadowNames.Length - 1);
        }
    }

        /// <summary>
        /// 建筑外观（2026-12-13 精简成三档）：0 = 纯方块，1 = 写实模型+垛口，2 = 高清。
        /// 存的是**菜单下标**，实际风格用 <see cref="BuildingStyle.FromMenu"/> 换算；
        /// 兵的外观由 <see cref="RenderStyle"/> 单独管。
        /// </summary>
        public static int BuildStyle = 0;

        public static readonly string[] BuildStyleNames =
        {
            "纯方块", "写实模型+垛口", "高清（写实建筑）",
        };

        /// <summary>
        /// 地形外观：0 = 贴图（新默认，无草），1 = 贴图 + 青草，2 = 原来的纯色 × 灰度细节。
        /// 切换后立刻重建地形网格，不用重开一局。
        /// </summary>
        public static int TerrainLook = 0;

        public static readonly string[] TerrainLookNames = { "贴图", "贴图 + 青草", "纯色", "团结 Terrain 山体（实验）" };

        /// <summary>
        /// 音乐来源（0.327 移除自合成音乐后）：0 = 两首内置 CC0 曲（和平/交战），
        /// 1 = 自定义音乐（只播选中的一首导入曲），2 = 关闭音乐。
        /// <see cref="MusicPlayer"/> 每帧读它，切换立刻生效。
        /// </summary>
        public const int MusicModeBundled = 0;
        public const int MusicModeCustom = 1;
        public const int MusicModeOff = 2;
        public static int MusicMode = MusicModeBundled;

        public static readonly string[] MusicModeNames = { "内置曲", "自定义音乐", "关闭音乐" };

        /// <summary>0.327 旧 5 档音乐来源 → 新 3 档；旧 2=只用外部曲，旧 4=关闭。</summary>
        public static int MapLegacyMusicMode(int oldMode, bool hasCustomTracks)
        {
            if (oldMode == 2) return hasCustomTracks ? MusicModeCustom : MusicModeBundled;
            if (oldMode == 4) return MusicModeOff;
            return MusicModeBundled;
        }

        public static readonly int[] ModePlayersPerSide = { 1, 2, 3 };
        public static readonly string[] ModeNames = { "1v1", "2v2", "3v3" };
        public static readonly string[] DifficultyNames = { "简单", "普通", "困难" };

        /// <summary>旧调用方用：标准局的一边人数；新模式请直接用 SideCounts。</summary>
        public static int PlayersPerSide
        {
            get { return Mathf.Clamp(SideCounts[0], 1, 6); }
        }

        public static string ModeName
        {
            get { return ModeLabel; }
        }

        /// <summary>例如 1v1、1v6、3v3v3。</summary>
        public static string ModeLabel
        {
            get
            {
                int n = Mathf.Clamp(Sides, 2, 3);
                string s = Mathf.Clamp(SideCounts[0], 1, 6) + "v" + Mathf.Clamp(SideCounts[1], 1, 6);
                if (n >= 3) s += "v" + Mathf.Clamp(SideCounts[2], 1, 6);
                return s;
            }
        }

        public static float ScaleForSide(int side)
        {
            side = Mathf.Clamp(side, 0, 2);
            return AiIncomeScale[Mathf.Clamp(SideDifficulties[side], 0, AiIncomeScale.Length - 1)];
        }

        public static void NormalizeMode()
        {
            Sides = Mathf.Clamp(Sides, 2, 3);
            for (int s = 0; s < 3; s++)
            {
                SideCounts[s] = Mathf.Clamp(SideCounts[s], 1, 6);
                SideDifficulties[s] = Mathf.Clamp(SideDifficulties[s], 0, 2);
            }
        }

        /// <summary>蓝方队友的收入倍率（和红方同一张表，只是单独一档）。</summary>
        public static float AllyScale { get { return ScaleForSide(0); } }

        public static readonly int[] MapSizes = { 64, 96, 128, 160, 192, 224, 256 };
        public static readonly float[] ResourceScales = { 0.5f, 1f, 2f };
        public static readonly float[] AiIncomeScale = { 0.8f, 1f, 1.3f };

        /// <summary>界面整体大小（0.8~1.2）。1600p 屏上默认 0.9，字不会显得又大又糊。</summary>
        public static readonly float[] UiScales = { 0.8f, 0.9f, 1.0f, 1.1f, 1.2f };
        public static readonly string[] UiScaleNames = { "80%", "90%", "100%", "110%", "120%" };
        public static int UiScaleIndex = 1;

        public static float UiScale { get { return UiScales[Mathf.Clamp(UiScaleIndex, 0, UiScales.Length - 1)]; } }

        /// <summary>没存过时的界面大小：桌面 90%，手机 120%（参考 1600×900，否则 1080p 手机上字只有几毫米）。</summary>
        public static int DefaultUiScaleIndex
        {
            get { return DeviceInput.IsTouch ? UiScales.Length - 1 : 1; }
        }

        public static int MapSizeValue { get { return MapSizes[Mathf.Clamp(MapSize, 0, MapSizes.Length - 1)]; } }

        /// <summary>非全屏时的目标窗口尺寸。屏幕 80% 那档在拿不到桌面分辨率时退回 1600×900。</summary>
        public static void TargetWindowSize(out int w, out int h)
        {
            switch (Mathf.Clamp(WindowSizeIndex, 0, 3))
            {
                case 0: w = 1280; h = 720; return;
                case 2: w = 1920; h = 1080; return;
                case 3:
                    w = Mathf.RoundToInt(Display.main.systemWidth * 0.8f);
                    h = Mathf.RoundToInt(Display.main.systemHeight * 0.8f);
                    if (w < 640 || h < 400) { w = 1600; h = 900; }
                    return;
                default: w = 1600; h = 900; return;
            }
        }        public static float ResourceScale { get { return ResourceScales[Mathf.Clamp(ResourceIndex, 0, ResourceScales.Length - 1)]; } }
        public static float AiScale { get { return ScaleForSide(1); } }

        /// <summary>顶栏下拉里的常用档位（点一下就跳到这些值，但仍然可以自己填任意值）。</summary>
        public static readonly float[] SpeedValues = { 0.5f, 1f, 2f, 4f };

        /// <summary>当前倍速。写进来会自动夹到 [SpeedMin, SpeedMax] 并同步档位下标。</summary>
        public static float Speed
        {
            get { return Mathf.Clamp(SpeedValue, SpeedMin, SpeedMax); }
            set { SetSpeed(value); }
        }

        /// <summary>
        /// 设定倍速：夹范围 → 同步档位下标 → 写 PlayerPrefs（只写这一个键，不整份 Save）。
        /// 顶栏按钮、参数面板输入框、快捷键都走这里，免得"存了一个值、显示另一个值"。
        /// </summary>
        public static void SetSpeed(float value)
        {
            SpeedValue = Mathf.Clamp(value, SpeedMin, SpeedMax);
            SpeedIndex = NearestSpeedIndex(SpeedValue);
            PlayerPrefs.SetFloat(KSpeedValue, SpeedValue);
            PlayerPrefs.SetInt(KSpeed, SpeedIndex);
            PlayerPrefs.Save();
        }

        /// <summary>这个值恰好等于第几档？都不是就返回最接近的那一档（只影响下拉里的小勾）。</summary>
        public static int NearestSpeedIndex(float value)
        {
            int best = 0;
            float bestGap = float.MaxValue;
            for (int i = 0; i < SpeedValues.Length; i++)
            {
                float gap = Mathf.Abs(SpeedValues[i] - value);
                if (gap < bestGap) { bestGap = gap; best = i; }
            }
            return best;
        }

        public static void Load()
        {
            int schema = PlayerPrefs.GetInt(KSchema, 0);

            Volume = Mathf.Clamp01(PlayerPrefs.GetFloat(KVolume, 0.8f));
            Shadows = PlayerPrefs.GetInt(KShadows, 1) == 1;
            Minimap = PlayerPrefs.GetInt(KMinimap, 1) == 1;
            MinimapRotate = PlayerPrefs.GetInt(KMinimapRotate, 1) == 1;
            LabelMode = Mathf.Clamp(PlayerPrefs.GetInt(KLabels, 0), 0, 3);
            LabelAvoid = PlayerPrefs.GetInt(KLabelAvoid, 1) != 0;
            ShowDebugInfo = PlayerPrefs.GetInt(KDebugInfo, 0) != 0;
            ClearBodyFont = PlayerPrefs.GetInt(KClearBodyFont, 0) != 0;
            LightReport = PlayerPrefs.GetInt(KLightReport, 1) != 0;
            SpeedIndex = Mathf.Clamp(PlayerPrefs.GetInt(KSpeed, 1), 0, SpeedValues.Length - 1);
            // 老版本只存了档位下标：没有浮点键时按档位回推，玩家的"默认 ×1"不会丢
            SpeedValue = Mathf.Clamp(PlayerPrefs.GetFloat(KSpeedValue,
                SpeedValues[Mathf.Clamp(SpeedIndex, 0, SpeedValues.Length - 1)]), SpeedMin, SpeedMax);
            Fullscreen = PlayerPrefs.GetInt(KFullscreen, 1) == 1;
            MapSize = Mathf.Clamp(PlayerPrefs.GetInt(KMapSize, 1), 0, MapSizes.Length - 1);
            ResourceIndex = Mathf.Clamp(PlayerPrefs.GetInt(KResIndex, 1), 0, 2);
            Fog = PlayerPrefs.GetInt(KFog, 1) == 1;
            MapPreset = PlayerPrefs.GetInt(KMapPreset, 0);
            MultiMapSlot = Mathf.Clamp(PlayerPrefs.GetInt(KMultiMapSlot, 0), 0, CustomMaps.Slots);
            if (schema < 2)
            {
                int mode = Mathf.Clamp(PlayerPrefs.GetInt(KMatchMode, 0), 0, 2);
                Sides = 2;
                SideCounts[0] = SideCounts[1] = mode + 1;
                SideCounts[2] = 1;
                SideDifficulties[0] = Mathf.Clamp(PlayerPrefs.GetInt(KAllyDiff, 1), 0, 2);
                SideDifficulties[1] = Mathf.Clamp(PlayerPrefs.GetInt(KAiDiff, 1), 0, 2);
                SideDifficulties[2] = 1;
                // 立刻把新键写回；否则玩家本次没点 Save 就退出，下次 schema=2 却读不到新键。
                PlayerPrefs.SetInt(KSides, Sides);
                for (int s = 0; s < 3; s++)
                {
                    PlayerPrefs.SetInt(KSideCount + s, SideCounts[s]);
                    PlayerPrefs.SetInt(KSideDiff + s, SideDifficulties[s]);
                }
            }
            else
            {
                Sides = Mathf.Clamp(PlayerPrefs.GetInt(KSides, 2), 2, 3);
                for (int s = 0; s < 3; s++)
                {
                    SideCounts[s] = Mathf.Clamp(PlayerPrefs.GetInt(KSideCount + s, 1), 1, 6);
                    SideDifficulties[s] = Mathf.Clamp(PlayerPrefs.GetInt(KSideDiff + s, 1), 0, 2);
                }
            }
            NormalizeMode();
            AiPersona = Mathf.Clamp(PlayerPrefs.GetInt(KAiPersona, 0), 0, PersonaNames.Length - 1);
            RecordReplays = PlayerPrefs.GetInt(KRecord, 1) == 1;
            HealMode = Mathf.Clamp(PlayerPrefs.GetInt(KHealMode, 1), 0, 2);
            AutoFormation = PlayerPrefs.GetInt(KAutoFormation, 1) != 0;
            KiteMode = Mathf.Clamp(PlayerPrefs.GetInt(KKiteMode, 1), 0, KiteModeNames.Length - 1);
            ProfileIndex = Mathf.Clamp(PlayerPrefs.GetInt(KPerformanceProfile, PerformanceProfile.Auto),
                PerformanceProfile.Auto, PerformanceProfile.Custom);
            PerformanceMode = PlayerPrefs.GetInt(KPerformanceMode, 0) != 0;
            RunInBackground = PlayerPrefs.GetInt(KRunInBackground, 1) == 1;
            PathReuse = PlayerPrefs.GetInt(KPathReuse, 1) == 1;
            AutoVisualQuality = PlayerPrefs.GetInt(KAutoVisualQuality, 1) != 0;
            AutoGatherIdlePeasants = PlayerPrefs.GetInt(KAutoGatherIdle, 1) != 0;
            AutoSimThrottle = PlayerPrefs.GetInt(KSimThrottle, 1) != 0;
            SimThrottleMinIndex = Mathf.Clamp(PlayerPrefs.GetInt(KSimThrottleMin, 1), 0,
                SimThrottleMins.Length - 1);
            RegenMode = Mathf.Clamp(PlayerPrefs.GetInt(KRegenMode, 2), 0, 3);
            RepairMode = Mathf.Clamp(PlayerPrefs.GetInt(KRepairMode, 0), 0, 3);
            // 旧存档里「模型」档是下标 2（已删），必须迁移，否则老玩家的档位会整体错一位
            int unitStyle = PlayerPrefs.GetInt(KStyle, 1);
            if (schema < 2) unitStyle = IronCrown.Game.RenderStyle.MigrateLegacy(unitStyle);
            RenderStyle = IronCrown.Game.RenderStyle.Clamp(unitStyle);
            HdBudgetIndex = Mathf.Clamp(PlayerPrefs.GetInt(KHdBudget, 0), 0, HdBudgetNames.Length - 1);
            UnitShadowIndex = Mathf.Clamp(PlayerPrefs.GetInt(KUnitShadow, 0), 0, UnitShadowNames.Length - 1);
            int terrainLook = PlayerPrefs.GetInt(KTerrain, 0);
            if (schema < 3 && PlayerPrefs.HasKey(KTerrain))
            {
                // 旧 0（贴图+草）不再默认带草；旧 1 的纯色继续保留为纯色。
                terrainLook = terrainLook == 1 ? 2 : 0;
            }
            TerrainLook = Mathf.Clamp(terrainLook, 0, 3);
            if (schema < 3 && PlayerPrefs.HasKey(KTerrain))
                PlayerPrefs.SetInt(KTerrain, TerrainLook);
            // 建筑外观以前存的是风格下标（0 自动 / 1 纯方块 / … / 5 高清），现在存菜单下标
            int buildStyle = PlayerPrefs.GetInt(KBuildStyle, 0);
            if (schema < 2) buildStyle = IronCrown.Game.BuildingStyle.MigrateLegacyMenu(buildStyle);
            BuildStyle = Mathf.Clamp(buildStyle, 0, BuildStyleNames.Length - 1);
            int musicMode = PlayerPrefs.GetInt(KMusicMode, MusicModeBundled);
            if (schema < 4)
            {
                // 0.327 之前的旧档：0 自动 / 1 只用合成曲 / 2 只用外部曲子 / 3 只用内置曲 / 4 关闭音乐。
                // 合成曲已删除：自动/合成/内置都落到内置两首；外部曲有文件才落到自定义，否则回内置；
                // 关闭保持关闭。注意旧 2 与新的「自定义」数值相同，必须靠 schema 迁移，不能只靠 clamp。
                int mapped = MapLegacyMusicMode(musicMode, CustomMusic.Count > 0);
                if (mapped != musicMode) PlayerPrefs.SetInt(KMusicMode, mapped);
                musicMode = mapped;
            }
            MusicMode = Mathf.Clamp(musicMode, 0, MusicModeNames.Length - 1);
            WindowSizeIndex = Mathf.Clamp(PlayerPrefs.GetInt(KWindow, 1), 0, WindowSizeNames.Length - 1);
            // Android 默认 120%（参考分辨率 1600×900）：手机屏幕小，原桌面 90% 的字和按钮
            // 在 1080p 手机上只有几毫米高；120% 仍能让 1320×660 的设置窗、1200×871 的 F4 完整放下。
            UiScaleIndex = Mathf.Clamp(PlayerPrefs.GetInt("IronCrown.Settings.UiScale", DefaultUiScaleIndex),
                0, UiScales.Length - 1);

            // 第一次读到旧存档时把版本标记写进内存；即使玩家这次没改设置，
            // 退出时 Unity 也会把它一起写盘，下一次就不会再把新值当旧值迁移。
            if (schema < SchemaVersion) PlayerPrefs.SetInt(KSchema, SchemaVersion);
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat(KVolume, Volume);
            PlayerPrefs.SetInt(KShadows, Shadows ? 1 : 0);
            PlayerPrefs.SetInt(KMinimap, Minimap ? 1 : 0);
            PlayerPrefs.SetInt(KMinimapRotate, MinimapRotate ? 1 : 0);
            PlayerPrefs.SetInt(KLabels, LabelMode);
            PlayerPrefs.SetInt(KLabelAvoid, LabelAvoid ? 1 : 0);
            PlayerPrefs.SetInt(KDebugInfo, ShowDebugInfo ? 1 : 0);
            PlayerPrefs.SetInt(KClearBodyFont, ClearBodyFont ? 1 : 0);
            PlayerPrefs.SetInt(KLightReport, LightReport ? 1 : 0);
            PlayerPrefs.SetInt(KSpeed, SpeedIndex);
            PlayerPrefs.SetFloat(KSpeedValue, SpeedValue);
            PlayerPrefs.SetInt(KFullscreen, Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(KMapSize, MapSize);
            PlayerPrefs.SetInt(KResIndex, ResourceIndex);
            PlayerPrefs.SetInt(KFog, Fog ? 1 : 0);
            PlayerPrefs.SetInt(KMapPreset, MapPreset);
            PlayerPrefs.SetInt(KMultiMapSlot, MultiMapSlot);
            NormalizeMode();
            PlayerPrefs.SetInt(KSides, Sides);
            for (int s = 0; s < 3; s++)
            {
                PlayerPrefs.SetInt(KSideCount + s, SideCounts[s]);
                PlayerPrefs.SetInt(KSideDiff + s, SideDifficulties[s]);
            }
            PlayerPrefs.SetInt(KAiPersona, AiPersona);
            PlayerPrefs.SetInt(KRecord, RecordReplays ? 1 : 0);
            PlayerPrefs.SetInt(KHealMode, HealMode);
            PlayerPrefs.SetInt(KAutoFormation, AutoFormation ? 1 : 0);
            PlayerPrefs.SetInt(KKiteMode, KiteMode);
            PlayerPrefs.SetInt(KPerformanceProfile, ProfileIndex);
            PlayerPrefs.SetInt(KPerformanceMode, PerformanceMode ? 1 : 0);
            PlayerPrefs.SetInt(KRunInBackground, RunInBackground ? 1 : 0);
            PlayerPrefs.SetInt(KPathReuse, PathReuse ? 1 : 0);
            PlayerPrefs.SetInt(KAutoVisualQuality, AutoVisualQuality ? 1 : 0);
            PlayerPrefs.SetInt(KAutoGatherIdle, AutoGatherIdlePeasants ? 1 : 0);
            PlayerPrefs.SetInt(KSimThrottle, AutoSimThrottle ? 1 : 0);
            PlayerPrefs.SetInt(KSimThrottleMin, SimThrottleMinIndex);
            PlayerPrefs.SetInt(KRegenMode, RegenMode);
            PlayerPrefs.SetInt(KRepairMode, RepairMode);
            PlayerPrefs.SetInt(KStyle, RenderStyle);
            PlayerPrefs.SetInt(KHdBudget, HdBudgetIndex);
            PlayerPrefs.SetInt(KUnitShadow, UnitShadowIndex);
            PlayerPrefs.SetInt(KTerrain, TerrainLook);
            PlayerPrefs.SetInt(KBuildStyle, BuildStyle);
            PlayerPrefs.SetInt(KMusicMode, MusicMode);
            PlayerPrefs.SetInt(KWindow, WindowSizeIndex);
            PlayerPrefs.SetInt("IronCrown.Settings.UiScale", UiScaleIndex);
            PlayerPrefs.SetInt(KSchema, SchemaVersion);
            PlayerPrefs.Save();
        }

        public static void ResetToDefaults()
        {
            Volume = 0.8f;
            Shadows = true;
            Minimap = true;
            MinimapRotate = true;
            LabelMode = 0;
            LabelAvoid = true;
            ShowDebugInfo = false;
            ClearBodyFont = false;
            LightReport = true;
            SpeedIndex = 1;
            SpeedValue = 1f;
            Fullscreen = true;
            MapSize = 1;
            ResourceIndex = 1;
            Fog = true;
            MapPreset = 0;
            MultiMapSlot = 0;
            Sides = 2;
            SideCounts[0] = 1; SideCounts[1] = 1; SideCounts[2] = 1;
            SideDifficulties[0] = 1; SideDifficulties[1] = 1; SideDifficulties[2] = 1;
            AiPersona = 0;
            RecordReplays = true;
            HealMode = 1;
            AutoFormation = true;
            KiteMode = 1;
            ProfileIndex = PerformanceProfile.Auto;
            PerformanceMode = false;
            RunInBackground = true;
            PathReuse = true;
            AutoVisualQuality = true;
            AutoGatherIdlePeasants = true;
            AutoSimThrottle = true;
            SimThrottleMinIndex = 1;
            Speed = 1f;          // 2026-12-13：恢复默认也要把倍速拉回 ×1（之前漏了）
            RegenMode = 2;
            RepairMode = 0;
            RenderStyle = 1;
            HdBudgetIndex = 0;
            UnitShadowIndex = 0;
            BuildStyle = 0;
            TerrainLook = 0;
            MusicMode = MusicModeBundled;
            WindowSizeIndex = 1;
            UiScaleIndex = DefaultUiScaleIndex;
            Save();
        }
    }
}
