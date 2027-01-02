using System;
using System.Collections.Generic;
using System.Text;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// UGUI 界面：Canvas + TextMeshProUGUI + Button，全部运行时用代码搭。
    ///
    /// 四条规则（照这四条调，就不会糊、不会歪、不会点了没反应）：
    ///   1. 场景里必须有 EventSystem，否则 uGUI 收不到任何点击；
    ///   2. 按钮建出来必须真的挂 onClick 监听 —— 只设颜色不挂监听，点下去有按下态但什么都不会发生；
    ///   3. 参考分辨率 1920×1080、按高度匹配 —— 1080p 下 scaleFactor 正好是 1，字才清晰；
    ///   4. 用系统里的中文字体（微软雅黑），内置的 Arial 没有汉字。
    /// </summary>
    public sealed class HudUI : MonoBehaviour
    {
        private const int RefWidth = 1920;
        private const int RefHeight = 1080;
        /// <summary>
        /// 2026-12-29：小窗口下 CanvasScaler 会把整张界面（含字）缩得太小。
        /// 先设一个最小有效比例 0.75（默认 90% 时 1280×720 原本只有 0.60）；
        /// 但参考分辨率不能小于当前固定布局能放下的最小设计尺寸，否则顶栏/命令条会溢出。
        /// 1700×960 来自当前最宽固定布局（顶栏约 1650、命令条约 1576、F4 高约 871）。
        /// </summary>
        private const float MinEffectiveUiScale = 0.75f;
        private const float MinDesignWidth = 1700f;
        private const float MinDesignHeight = 960f;

        // 羊皮纸主题（2026-12-12）：色值统一在 UiTheme.cs，这里只留 HUD 用的四个别名。
        // 以前是"暖深色"（0.30 的深褐底 + 米白字），玩家反馈"游戏界面也不要那么黑暗"，
        // 现在反过来：纸色底 + 深墨字，和设置/参数/选中面板是同一张纸。
        private static readonly Color Panel = UiTheme.PaperA(0.94f);
        private static readonly Color Ink = UiTheme.Ink;
        private static readonly Color InkDim = UiTheme.InkSoft;
        private static readonly Color Warn = UiTheme.Warn;

        private World _world;
        private SelectionSystem _selection;

        /// <summary>顶部资源条高度。资源格子按这个高排版，改高度不用改别处。</summary>
        private const float TopBarH = 58f;

        private TextMeshProUGUI _infoText;
        private TextMeshProUGUI _perfText;
        private TextMeshProUGUI _hintText;
        private TextMeshProUGUI _overText;
        private TextMeshProUGUI _toastText;
        private Image _overBg;
        private Image _toastBg;
        private float _toastTimer;
        private Font _font;
        private float _refresh;
        private bool _built;
        private float _fpsWindowSeconds;
        private int _fpsWindowFrames;
        private float _fpsWindowValue;

        // ---- 触摸 HUD（Android） ----
        // 桌面那套两行命令条/升级栏在手机上放不下也点不准；触摸模式改为右下角 5×3 情境命令卡，
        // 按选中对象切换（部队 / 农民 / 兵营 / 主城 / 无选中）；0.322 起默认收起，常驻「命令 展开」按钮。
        private const int TouchSlots = 15;
        private const int TouchCols = 5;
        private bool _touchHud;
        private float _topBarH = TopBar.BarHeight;
        private RectTransform _touchCard;
        private RectTransform _touchCardToggle;
        private Button _touchCardToggleBtn;
        private TextMeshProUGUI _touchCardToggleLabel;
        private RectTransform _touchCamPad;
        private bool _touchCardExpanded;
        private int _touchLastMode = -1;
        private TextMeshProUGUI _touchContextLabel;
        private readonly List<Button> _touchButtons = new List<Button>(TouchSlots);
        private readonly List<TextMeshProUGUI> _touchLabels = new List<TextMeshProUGUI>(TouchSlots);
        private readonly int[] _touchCounts = new int[5];
        private string _touchSig = "";
        private Action<UnitType> _onTrainCb;
        private Action<BuildingType> _onPlaceCb;
        private Action _onRestartCb;
        private Action<UnitType> _onUpgradeUnitCb;

        // 顶部资源栏：纯文字，每格两行（下标 0金 1木 2食 3石 4人口）
        private readonly TextMeshProUGUI[] _resAmount = new TextMeshProUGUI[5];
        private readonly TextMeshProUGUI[] _resIncome = new TextMeshProUGUI[5];
        private readonly string[] _resLabel = new string[5];
        private TextMeshProUGUI _clockText;
        /// <summary>和平期倒计时（顶栏时钟右边）。开局的免战时段，只剩 0 时自动隐藏。</summary>
        private TextMeshProUGUI _peaceText;

        private TextMeshProUGUI _attackLabel;
        private Button _attackButton;
        private TextMeshProUGUI _sustainedAttackLabel;
        private Button _sustainedAttackButton;
        private Image _sustainedAttackImg;
        private bool _sustainedAttackShown;
        private TextMeshProUGUI _retreatLabel;
        private Button _retreatButton;
        private TextMeshProUGUI _sellFoodLabel;
        private TextMeshProUGUI _sellWoodLabel;
        private Button _sellFoodBtn;
        private Button _sellWoodBtn;
        private Action _onUpgradeBuilding;
        private Action _onDemolishBuilding;

        private TextMeshProUGUI _pauseLabel;

        /// <summary>HUD 画布的缩放器（窗口拉伸/换分辨率时要重算匹配方式）。</summary>
        private CanvasScaler _scaler;

        /// <summary>底部命令区：两行各管各的收起/展开。</summary>
        private readonly List<GameObject> _cmdRow1 = new List<GameObject>(20);
        private readonly List<GameObject> _cmdRow2 = new List<GameObject>(24);
        private GameObject _cmdBar;
        /// <summary>两块底板：训练行 / 建造行各一块（跟着各自的显隐走）。</summary>
        private Image _barRow1, _barRow2;
        private bool _row1Visible = true;
        private bool _row2Visible = true;
        private TextMeshProUGUI _row1Toggle;
        private TextMeshProUGUI _row2Toggle;

        /// <summary>顶栏倍速按钮上的文字（"×1  v"）与它所在的按钮。</summary>
        private TextMeshProUGUI _speedLabel;
        private RectTransform _speedButton;
        private float _speedValue = 1f;
        private RectTransform _root;
        private RectTransform _safeRoot;
        private RectTransform _topBarRoot;
        private RectTransform _statusBackRt;
        private RectTransform _upgradeHeaderRt;
        private RectTransform _upgradeHintRt;
        private readonly List<RectTransform> _labelOccluders = new List<RectTransform>(24);

        // 训练进度面板：主城（农民）与兵营（军事单位）分成两块，互不抢占。
        private GameObject _trainPanel;
        private GameObject _castleTrainPanel;
        private TextMeshProUGUI _castleTrainTitle;
        private TextMeshProUGUI _castleTrainTime;
        private TextMeshProUGUI _castleTrainQueue;
        private Image _castleTrainBar;
        private TextMeshProUGUI _trainTitle;
        private TextMeshProUGUI _trainTimeText;
        private TextMeshProUGUI _trainQueueText;
        private Image _trainBarFill;
        private RectTransform _trainBarBgRt;
        private RectTransform _trainQueueRt;
        private RectTransform _trainPanelRt;
        private RectTransform _trainListRt;
        private RectTransform _trainListContentRt;
        private ScrollRect _trainListScroll;
        private Scrollbar _trainListBar;
        private GameObject _trainToggle;
        private bool _trainHidden;
        private int _trainListLastRows = -1;

        // "其他生产"那一行：主面板只显示一座建筑，其余有队列的建筑缩成小按钮，
        // 点一下切过去。不这样做的话，一旦主城在造农民，兵营里正在造的兵就从面板上"消失"
        // （玩家 2026-12-05 报告：训练农民时看不到士兵）。
        private GameObject _trainOthersRow;
        private readonly List<Button> _trainOtherButtons = new List<Button>(32);
        private readonly List<TextMeshProUGUI> _trainOtherLabels = new List<TextMeshProUGUI>(32);
        private readonly List<int> _trainOtherIds = new List<int>(32);

        // 选中面板（替代原来的一行"已选 3"）+ 放置提示
        private GameObject _selPanel;
        private Image _selHpFill;
        private TextMeshProUGUI _selTitle;
        private TextMeshProUGUI _selHpText;
        private TextMeshProUGUI _selStats;
        private TextMeshProUGUI _selNote;
        private Button _selUpgradeBtn;
        private TextMeshProUGUI _selUpgradeText;
        private Button _selDemolishBtn;
        private TextMeshProUGUI _selDemolishText;
        /// <summary>二次确认拆除：同一座建筑 3 秒内再点一次才真的拆。</summary>
        private int _demolishConfirmId = -1;
        private float _demolishConfirmUntil;
        private readonly int[] _selCounts = new int[5];
        private readonly List<int> _selIds = new List<int>(256);
        private readonly StringBuilder _sb = new StringBuilder(192);
        private readonly StringBuilder _trainQueueSb = new StringBuilder(96);
        private readonly int[] _trainQueueCounts = new int[5];
        // 0.326：训练栏每帧 Update 都会跑。TMP 对相同文本会早退（不重建网格），但每帧拼字符串
        // 本身仍会分配 GC。这里只缓存"上一次显示的内容"：标题/队列/十分之一秒/兵营序号变化时
        // 才重建，界面仍在变化当帧刷新（不做 10Hz 节流）。
        private string _trainTitleCache;
        private int _trainTitleId = -1;
        private int _trainTitleHead = -1;
        private int _trainTitleOrdinal = -1;
        private string _trainTimeCache;
        private int _trainTimeTenths = -1;
        private int _trainTimeTotalTenths = -1;
        private readonly List<UnitType> _trainQueueCache = new List<UnitType>(20);
        private int _trainQueueCacheId = -1;
        private int _trainQueueCapacity = -1;
        private string _castleTitleCache;
        private int _castleTitleHead = -1;
        private string _castleTimeCache;
        private int _castleTimeTenths = -1;
        private int _castleTimeTotalTenths = -1;
        private string _castleQueueCache;
        private int _castleQueueCount = -1;
        private int _castleQueueCapacity = -1;
        private readonly List<int> _trainOtherCacheId = new List<int>(32);
        private readonly List<int> _trainOtherCacheCount = new List<int>(32);
        private readonly List<int> _trainOtherCacheHead = new List<int>(32);
        private readonly List<int> _trainOtherCacheOrdinal = new List<int>(32);
        private readonly List<string> _trainOtherCacheText = new List<string>(32);
        private int _trainTextBuilds;
        /// <summary>自检/诊断用：训练栏重建字符串的次数（缓存命中时不增加）。</summary>
        public int TrainingTextBuilds { get { return _trainTextBuilds; } }

        private TextMeshProUGUI _placeHint;
        private Image _placeHintBg;

        // AI 情报面板（F3）：视觉在 AiInfoPanel.cs，这里只留开关
        private AiInfoPanel _aiInfo;
        private Button _aiToggleBtn;

        private readonly List<CommandButton> _trainButtons = new List<CommandButton>(5);
        private readonly List<CommandButton> _buildButtons = new List<CommandButton>(5);
        private readonly List<CommandButton> _upgradeButtons = new List<CommandButton>(5);

        private sealed class CommandButton
        {
            public Button Button;
            public TextMeshProUGUI Label;
            public UnitType Unit;
            public BuildingType Building;
        }

        /// <summary>
        /// 统一的 CanvasScaler 配置。**按屏幕比例自适应匹配方式**：
        ///   16:9 及以上 → 按高度匹配（1080p 下 scaleFactor = 1，字最清楚，这是大多数人的情况）；
        ///   4:3 及以下   → 按宽度匹配（底栏 12 个按钮才不会横向跑出屏幕）；
        ///   中间（16:10 等）线性过渡。
        /// 上一版是死写 matchHeight=1，结果 1280×1024 这种 5:4 屏幕右半边直接被切掉。
        /// </summary>
        public static void ConfigureScaler(CanvasScaler scaler)
        {
            if (scaler == null) return;

            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;

            // 参考分辨率 = 1080 / 界面大小：界面调大 → 参考变小 → 100 UI 单位占更多像素。
            // 换成 TMP（SDF 字形）之后缩放不再糊，所以这里可以放心让玩家自己调大小。
            float uiScale = Mathf.Clamp(GameSettings.UiScale, 0.5f, 2f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

            float referenceMatch;
            Vector2 reference = ReferenceResolution(Screen.width, Screen.height, uiScale, out referenceMatch);
            scaler.referenceResolution = reference;
            scaler.matchWidthOrHeight = referenceMatch;
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
            _lastAspect = aspect;
        }

        /// <summary>
        /// 由屏幕尺寸算出参考分辨率与 matchWidthOrHeight。
        /// 正常时和旧逻辑完全相同（1920×1080 / UiScale，按 4:3→16:9 过渡 match）；
        /// 只有小窗口的有效比例低于 0.75 时，才把参考分辨率往下收，直到 1700×960 的布局下限。
        /// 公开出来是为了让 UiLayoutCheck 在无窗口环境测各档窗口，而不是靠猜。
        /// </summary>
        public static Vector2 ReferenceResolution(float screenW, float screenH, float uiScale,
            out float match)
        {
            uiScale = Mathf.Clamp(uiScale, 0.5f, 2f);
            float refW = RefWidth / uiScale;
            float refH = RefHeight / uiScale;
            const float aspect43 = 4f / 3f;
            const float aspect169 = 16f / 9f;
            float aspect = screenH > 0f ? screenW / screenH : aspect169;
            match = Mathf.Clamp01((aspect - aspect43) / (aspect169 - aspect43));
            if (screenW <= 0f || screenH <= 0f) return new Vector2(refW, refH);

            // Unity ScaleWithScreenSize 的几何平均：scale = (screenW / refW)^(1-match) * (screenH / refH)^match
            float scale = Mathf.Pow(screenW / refW, 1f - match) * Mathf.Pow(screenH / refH, match);
            if (scale >= MinEffectiveUiScale) return new Vector2(refW, refH);

            float weighted = Mathf.Pow(screenW, 1f - match) * Mathf.Pow(screenH * aspect169, match);
            float newW = weighted / MinEffectiveUiScale;
            float newH = newW * 9f / 16f;
            if (newW < MinDesignWidth) { newW = MinDesignWidth; newH = newW * 9f / 16f; }
            if (newH < MinDesignHeight) { newH = MinDesignHeight; newW = newH * 16f / 9f; }
            return new Vector2(newW, newH);
        }

        private static float _lastAspect = -1f;

        /// <summary>HUD 的根节点，单位标注要挂进来。</summary>
        public Transform CanvasRoot { get { return _root; } }

        /// <summary>
        /// HUD 的安全区容器（刘海/挖孔内缩）；外部小地图、标签、警报应挂到这里。
        /// 桌面/编辑器里它与画布根完全等大；真机才按 Screen.safeArea 收紧。
        /// 面板（设置/参数）仍用 CanvasRoot：它们需要整屏遮罩和独立排序画布。
        /// </summary>
        public RectTransform SafeAreaRoot { get { return _safeRoot != null ? _safeRoot : _root; } }

        /// <summary>当前 HUD 是否走手机布局（自检/警报定位用）。</summary>
        public bool IsTouchHud { get { return _touchHud; } }

        /// <summary>右下角命令卡是否处于展开状态（自检用）。</summary>
        public bool TouchCardExpanded { get { return _touchCardExpanded; } }

        /// <summary>
        /// 顶栏下面状态区的高度：第一行（空闲农民/人口/兵种统计）始终显示，
        /// 打开「显示调试信息」后加一行 FPS/寻路。警报横幅、选中面板都按这个高度往下让。
        /// </summary>
        public float StatusHeight { get { return GameSettings.ShowDebugInfo ? 58f : 32f; } }

        /// <summary>
        /// 警报横幅顶边（相对画布顶）；紧跟状态行，不再压住 FPS 那一行。
        /// 调试行打开时只留 1px，给下面的 AI 情报面板留出位置（AI 面板 -172 起，横幅 44 高）。
        /// </summary>
        public float AlertBannerTopY
        {
            get { return -(_topBarH + StatusHeight + (GameSettings.ShowDebugInfo ? 1f : 6f)); }
        }

        /// <summary>会盖住头顶标签的 HUD 面板（命令条、顶栏、状态条、训练/选中/AI 面板、升级按钮）。</summary>
        public List<RectTransform> LabelOccluders { get { return _labelOccluders; } }

        public Font Font { get { return _font; } }

        /// <summary>由 BattleBootstrap 注入的控制回调。</summary>
        public Action OnTogglePause;
        public Action<float> OnSpeed;
        public Action OnQuit;
        /// <summary>回主菜单：回到启动页，模拟停住（不是退出游戏）。</summary>
        public Action OnMainMenu;
        public Action OnSelectArmy;
        public Action OnSelectOnScreen;
        public Action OnCycleLabels;
        public Action OnOpenSettings;
        public Action OnAllAttack;
        /// <summary>持续进攻开关：开启后拆完当前目标自动打下一座；再点一次或下新指令取消。</summary>
        public Action OnAllAttackSustained;
        /// <summary>全军撤退：所有作战单位回主城附近（被偷家/打不动时用）。</summary>
        public Action OnAllRetreat;
        public Action OnOpenEditor;
        public Action OnSellFood;
        public Action OnSellWood;
        /// <summary>手机镜头按钮：左转/右转/俯视+/俯视-（BattleBootstrap 接到 CameraRig）。</summary>
        public Action OnRotateLeft;
        public Action OnRotateRight;
        public Action OnTiltUp;
        public Action OnTiltDown;

        private TextMeshProUGUI _labelModeText;

        /// <summary>
        /// 整块 HUD 的显隐。地图编辑器打开时要把 HUD 藏起来 ——
        /// 编辑器的界面在它自己那块 Canvas（sortingOrder 60）上，HUD 是 10，不藏就会一直露在下面。
        /// </summary>
        public void SetVisible(bool visible)
        {
            if (_root == null) return;
            if (_root.gameObject.activeSelf != visible) _root.gameObject.SetActive(visible);
            // 手机 AI 情报在独立 Canvas 上；隐藏 HUD 时一并收起，避免切到地图编辑器/主菜单后残留。
            if (!visible && _aiInfo != null && _aiInfo.IsOpen) _aiInfo.SetOpen(false);
        }

        /// <summary>HUD 画布现在是不是可见（诊断用）。</summary>
        public bool CanvasVisible { get { return _root != null && _root.gameObject.activeSelf; } }

        /// <summary>更新"文字"按钮上的当前状态。</summary>
        public void SetLabelMode(string text)
        {
            if (_labelModeText != null) _labelModeText.text = "文字\n" + text;
        }

        public void SetPaused(bool paused)
        {
            if (_pauseLabel != null) _pauseLabel.text = paused ? "继续" : "暂停";
        }

        public void Init(World world, SelectionSystem sel,
                         Action<UnitType> onTrain, Action<BuildingType> onPlace, Action onRestart,
                         Action<UnitType> onUpgradeUnit, Action onUpgradeBuilding,
                         Action onDemolishBuilding = null)
        {
            _world = world;
            _selection = sel;
            _onUpgradeBuilding = onUpgradeBuilding;
            _onDemolishBuilding = onDemolishBuilding;
            _onTrainCb = onTrain;
            _onPlaceCb = onPlace;
            _onRestartCb = onRestart;
            _onUpgradeUnitCb = onUpgradeUnit;
            _touchHud = DeviceInput.IsTouch;
            _topBarH = _touchHud ? TopBar.TouchBarHeight : TopBar.BarHeight;
            _touchSig = "";
            ResetFpsWindow();

            // 重开一局时只换数据，不重建 Canvas，否则会叠出第二套 UI
            if (_built)
            {
                if (_overText != null) _overText.gameObject.SetActive(false);
                if (_overBg != null) _overBg.gameObject.SetActive(false);
                if (_aiInfo != null) _aiInfo.Bind(world);
                RefreshTexts();
                if (_touchHud)
                {
                    // 新一局/换图：命令卡回到"默认收起、只留展开按钮"。
                    _touchCardExpanded = false;
                    _touchLastMode = -1;
                    _touchSig = "";
                    UpdateTouchCard();
                }
                return;
            }
            _built = true;

            _font = LoadFont();
            EnsureEventSystem();

            var canvasGo = new GameObject("HUD");
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            canvas.pixelPerfect = true;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            ConfigureScaler(scaler);
            _scaler = scaler;

            canvasGo.AddComponent<GraphicRaycaster>();

            _root = canvasGo.GetComponent<RectTransform>();

            BuildCommandBar();
            BuildResourcePanel();
            BuildLeftCommands(onTrain, onPlace, onRestart);
            CollectCommandItems();
            BuildSelectionPanel();

            _aiInfo = gameObject.AddComponent<AiInfoPanel>();
            _aiInfo.SetFont(_font);
            _aiInfo.Build(_root, _font);
            _aiInfo.Bind(world);
            BuildTrainingPanel();
            BuildUpgradeColumn(onUpgradeUnit);
            BuildOverlayText();
            if (_touchHud)
            {
                BuildTouchCommandCard();
                BuildTouchCameraPad();
                ApplyTouchLayout();
            }
            CollectLabelOccluders();
            RefreshDebugInfo();
            if (_touchHud) UpdateTouchCard();
            CreateSafeArea();
        }

        /// <summary>
        /// 把 HUD 自己建出来的全部元素搬进 SafeArea 子节点，并把安全区适配器挂上去。
        /// 顺序必须保持原绘制顺序；搬完后再挂适配器，避免先内缩、再带世界坐标搬子物体
        /// 把锚点算成屏幕坐标。
        /// </summary>
        private void CreateSafeArea()
        {
            if (_safeRoot != null || _root == null) return;
            var safeGo = new GameObject("SafeArea", typeof(RectTransform));
            safeGo.transform.SetParent(_root, false);
            _safeRoot = (RectTransform)safeGo.transform;
            _safeRoot.anchorMin = Vector2.zero;
            _safeRoot.anchorMax = Vector2.one;
            _safeRoot.offsetMin = Vector2.zero;
            _safeRoot.offsetMax = Vector2.zero;

            // 先收集再搬：SetParent 会改变 _root.childCount/顺序。
            var kids = new List<Transform>(_root.childCount);
            for (int i = 0; i < _root.childCount; i++)
            {
                var c = _root.GetChild(i);
                if (c != _safeRoot) kids.Add(c);
            }
            for (int i = 0; i < kids.Count; i++) kids[i].SetParent(_safeRoot, false);
            safeGo.AddComponent<SafeAreaFitter>();
        }

        /// <summary>
        /// uGUI 的点击靠 EventSystem 派发，场景里没有它，所有 Button 都是死的
        /// （连"退出"这种纯逻辑按钮也不响应）。自己建一个，重开时不会重复建。
        /// </summary>
        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            if (FindObjectOfType<EventSystem>() != null) return;

            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }

        /// <summary>
        /// 中文字体。内置的 LegacyRuntime.ttf 是 Arial，没有汉字，只能靠系统回退，
        /// 回退出来的字形往往又糊又小；直接要系统里的雅黑，字形和字重都正常。
        /// </summary>
        private static Font LoadFont()
        {
            var f = Font.CreateDynamicFontFromOSFont(new[]
            {
                // 楷体优先：华文楷体在 Windows 上的注册名是 STKaiti，其次是 KaiTi / 楷体
                "STKaiti", "华文楷体", "KaiTi", "楷体", "KaiTi_GB2312",
                "Microsoft YaHei UI", "Microsoft YaHei", "微软雅黑",
                "PingFang SC", "Noto Sans CJK SC", "Source Han Sans SC",
                "SimHei", "Arial",
            }, 24);

            if (f != null) return f;

            f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (f == null) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
            return f;
        }

        /// <summary>GameObject 名字里不能带换行，否则日志和层级面板都会断行。</summary>
        private static string Sanitize(string label)
        {
            return label.Replace("\n", " ").Replace("\r", "");
        }

        // ---------------- 构建 ----------------

        // 顶栏（底色条 / 资源格 / 右上角按钮）已经搬到 TopBar.cs + Resources/UI/TopBar.prefab。
        // 这里不再有 BuildTopBar / BuildTopRight：结构在资源里，绑定在 BuildResourcePanel 里。

        /// <summary>
        /// 把底部命令区分成两行记下来：第一行（训练 + 升级 + 全军进攻 + 卖资源，y≈148），
        /// 第二行（建造 + 快捷操作，y≈56）。两行各自可以收起。
        /// </summary>
        private void CollectCommandItems()
        {
            _cmdRow1.Clear();
            _cmdRow2.Clear();

            for (int i = 0; i < _root.childCount; i++)
            {
                var child = _root.GetChild(i);
                var go = child.gameObject;
                string n = go.name;

                if (n == "CommandBar") { _cmdBar = go; continue; }
                if (!(n.StartsWith("Btn.") || n.StartsWith("Sm.")
                      || n.StartsWith("训练单位") || n.StartsWith("建造建筑"))) continue;

                var rt = child as RectTransform;
                float y = rt != null ? rt.anchoredPosition.y : 0f;

                if (y > 120f) _cmdRow1.Add(go);
                else _cmdRow2.Add(go);
            }

            // 两个收起按钮：分别贴在**各自那一行的最左边**，细长条（30×56），
            // 文字竖排成两行（"收\n起"），比原来那个大灰块秀气得多。
            // 它们不属于任何一行，所以永远不被收起；每行收起来之后除它以外什么都不留。
            _row1Toggle = MakeSmallButton(_root, "收\n起", new Vector2(26f, 148f), new Vector2(30f, 56f),
                () => ToggleRow(true));
            _row1Toggle.fontSize = 15;

            _row2Toggle = MakeSmallButton(_root, "收\n起", new Vector2(26f, 56f), new Vector2(30f, 56f),
                () => ToggleRow(false));
            _row2Toggle.fontSize = 15;

            TintToggle(_row1Toggle);
            TintToggle(_row2Toggle);
        }

        /// <summary>收起按钮染成"压深一档的纸"，和普通命令按钮区分开（不然看起来像第 6 个训练按钮）。</summary>
        private static void TintToggle(TextMeshProUGUI label)
        {
            if (label == null) return;
            var img = label.GetComponentInParent<Image>();
            if (img != null) img.color = UiTheme.PaperShade;
        }

        /// <summary>收起 / 展开某一行（true = 训练行，false = 建造行）。</summary>
        public void ToggleRow(bool firstRow)
        {
            if (firstRow)
            {
                _row1Visible = !_row1Visible;
                ApplyRow(_cmdRow1, _row1Visible);
                if (_row1Toggle != null) _row1Toggle.text = _row1Visible ? "收\n起" : "展\n开";
            }
            else
            {
                _row2Visible = !_row2Visible;
                ApplyRow(_cmdRow2, _row2Visible);
                if (_row2Toggle != null) _row2Toggle.text = _row2Visible ? "收\n起" : "展\n开";
            }

            // 每块底板跟着自己那行走（2026-12-11：以前是一整块，收起一行后剩一条空黑条）
            if (_barRow1 != null) _barRow1.gameObject.SetActive(_row1Visible);
            if (_barRow2 != null) _barRow2.gameObject.SetActive(_row2Visible);
            if (_cmdBar != null) _cmdBar.SetActive(_row1Visible || _row2Visible);
        }

        private static void ApplyRow(List<GameObject> row, bool visible)
        {
            for (int i = 0; i < row.Count; i++)
                if (row[i] != null) row[i].SetActive(visible);
        }

        /// <summary>两行一起收 / 一起展（自检脚本用它复位）。</summary>
        public void ToggleCommandBar()
        {
            bool show = !(_row1Visible && _row2Visible);
            if (_row1Visible != show) ToggleRow(true);
            if (_row2Visible != show) ToggleRow(false);
        }

        /// <summary>底部命令区是不是至少有一行在显示（自检靠它判断收起按钮有没有反应）。</summary>
        public bool CommandBarVisible { get { return _row1Visible || _row2Visible; } }

        /// <summary>两行的显隐状态：bit0 = 训练行，bit1 = 建造行。</summary>
        public int CommandRowsState { get { return (_row1Visible ? 1 : 0) | (_row2Visible ? 2 : 0); } }

        /// <summary>把两行都展开（自检用完复位）。</summary>
        public void ResetCommandRows()
        {
            if (!_row1Visible) ToggleRow(true);
            if (!_row2Visible) ToggleRow(false);
        }

        /// <summary>刷新时会按需求开关某些按钮；收起状态下要把它压回去。</summary>
        private void ApplyCommandVisibility()
        {
            if (!_row1Visible) ApplyRow(_cmdRow1, false);
            if (!_row2Visible) ApplyRow(_cmdRow2, false);
        }

        /// <summary>
        /// 底部条：**两块独立的底板**（训练行一块、建造行一块）。
        /// 2026-12-11 玩家指出"两行能分别收起，但底下的黑灰遮罩是一整块"——
        /// 收起一行时剩下那块会拖出一片空黑条。现在每块底板跟着自己那行走。
        /// </summary>
        private void BuildCommandBar()
        {
            var go = new GameObject("CommandBar", typeof(RectTransform));
            go.transform.SetParent(_root, false);
            go.transform.SetAsFirstSibling();   // 在所有按钮下面
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(0f, 0f);
            rt.offsetMax = new Vector2(0f, 236f);

            _barRow1 = MakeBarSlab(go.transform, "BarRow1", 118f, 236f);
            _barRow2 = MakeBarSlab(go.transform, "BarRow2", 0f, 114f);
        }

        /// <summary>一块底板：从 y0 到 y1（相对 CommandBar 底部）。中间留 4px 缝，看起来是两条。</summary>
        private static Image MakeBarSlab(Transform parent, string name, float y0, float y1)
        {
            var slab = new GameObject(name, typeof(RectTransform), typeof(Image));
            slab.transform.SetParent(parent, false);
            var srt = slab.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 0f);
            srt.anchorMax = new Vector2(1f, 0f);
            srt.pivot = new Vector2(0.5f, 0f);
            srt.offsetMin = new Vector2(0f, y0);
            srt.offsetMax = new Vector2(0f, y1);

            var img = slab.GetComponent<Image>();
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
            // 2026-12-12 羊皮纸：底板是纸，不再是深褐（0.30）。0.92 的不透明度让草地隐约透出来，
            // 既不像一块盖住战场的板子，又足够托住黑色的字。
            img.color = UiTheme.PaperA(0.92f);
            img.raycastTarget = false;
            return img;
        }

        /// <summary>
        /// 压在 3D 地形上的文字用浅纸色浮层卡片：2026-12-29 按用户意见去掉深色底板。
        /// 卡片初始隐藏，由对应文字一起开关。
        /// </summary>
        private static Image MakeOverlayPlate(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            UiTheme.OverlayCard(img);
            go.SetActive(false);
            return img;
        }

        /// <summary>
        /// 顶栏 = 底色条 + 五个资源格 + 时钟 + 右上角五个按钮。
        /// 结构来自 `Assets/Resources/UI/TopBar.prefab`（见 TopBar.cs），这里只做三件事：
        /// 取引用、接回调、放两块"跟着顶栏走"的调试文字。
        /// </summary>
        private void BuildResourcePanel()
        {
            var v = TopBar.Create(_root, _font);
            if (_touchHud) TopBar.ApplyTouchLayout(v);
            _topBarRoot = v.Root != null ? v.Root.GetComponent<RectTransform>() : null;

            // 放进 Hierarchy 的第 2 个位置：底条要在命令条之上、但要在其它面板之下
            if (v.Root != null && _root.childCount > 1) v.Root.transform.SetSiblingIndex(1);

            // 顶栏下面两行状态字以前直接压在草地上，亮地图/建筑上读不清（玩家 2026-12-27）。
            // 2026-12-29：底板改成浅纸色浮层卡片 + 深墨字，右侧留 190px 给「部队升级」标题，不互相压。
            var statusBack = new GameObject("StatusBackdrop", typeof(RectTransform), typeof(Image));
            statusBack.transform.SetParent(_root, false);
            var sbRt = (RectTransform)statusBack.transform;
            sbRt.anchorMin = new Vector2(0f, 1f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(0.5f, 1f);
            sbRt.offsetMin = new Vector2(0f, -(_topBarH + 58f));
            sbRt.offsetMax = new Vector2(-190f, -(_topBarH + 2f));
            var statusImg = statusBack.GetComponent<Image>();
            UiTheme.OverlayCard(statusImg);
            _statusBackRt = sbRt;

            for (int i = 0; i < 5; i++)
            {
                _resAmount[i] = v.Amount[i];
                _resIncome[i] = v.Income[i];
                _resLabel[i] = v.LabelHtml[i];
            }

            _clockText = v.Clock;
            _peaceText = v.Peace;
            _pauseLabel = v.Pause;
            _speedLabel = v.Speed;
            _speedButton = v.SpeedButton;
            _aiToggleBtn = v.AiButton;

            // 资源数字自动缩字（2026-12-11）：上限一直显示之后，字符串会变成
            // "金 9919/1000" 这种 14 字的长串，格子只有 108 宽，20 号字必然压到下一格。
            // 交给 TMP 自适应（15~20 号）：2026-12-28 用户要求所有文字可读，下限从 10 提到 15。
            // 正常值（金/木/食/石/人口，含 3–4 位上限）仍保持 20 号；只有极长的数字才会缩。
            for (int i = 0; i < _resAmount.Length; i++)
            {
                var t = _resAmount[i];
                if (t == null) continue;
                t.enableAutoSizing = true;
                t.fontSizeMin = _touchHud ? 16f : 15f;
                t.fontSizeMax = _touchHud ? 26f : 20f;
            }

            if (v.PauseButton != null)
                v.PauseButton.onClick.AddListener(() => { if (OnTogglePause != null) OnTogglePause(); });
            if (v.SpeedButton != null)
            {
                var speedBtn = v.SpeedButton.GetComponent<Button>();
                // 2026-12-31 用户反馈：手机上原来只能从 0.5/1/2/4 四档里选，不能像桌面一样直接输入。
                // 现在两端都打开输入弹层；触摸版在 BuildSpeedEditor 里改成大输入框 + 快捷档位。
                if (speedBtn != null) speedBtn.onClick.AddListener(OpenSpeedEditor);
            }
            if (v.QuitButton != null)
                v.QuitButton.onClick.AddListener(() => { if (OnQuit != null) OnQuit(); });
            if (v.MenuButton != null)
                v.MenuButton.onClick.AddListener(() => { if (OnMainMenu != null) OnMainMenu(); });
            if (v.SettingsButton != null)
                v.SettingsButton.onClick.AddListener(() => { if (OnOpenSettings != null) OnOpenSettings(); });
            if (v.AiButton != null)
                v.AiButton.onClick.AddListener(ToggleAiPanel);

            // 调试信息放到条下面两行：资源栏占满整条高度；第一行是玩家统计，第二行是分段/寻路诊断。
            // 字号 13 → 15；2026-12-29 起落在浅纸色浮层上，改用深墨字（不再用亮字 + 深色板）。
            _infoText = MakeText(_root, "", 15, TextAnchor.UpperLeft,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(14f, -(_topBarH + 4f)), new Vector2(1800f, 24f));
            _infoText.name = "StatusInfo";
            _infoText.color = UiTheme.Ink;
            _infoText.richText = true;

            // 第二行：分段耗时、每 tick 寻路计数、绘制和全局单位数。和第一行一样是浅纸底上的深墨字。
            _perfText = MakeText(_root, "", 15, TextAnchor.UpperLeft,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(14f, -(_topBarH + 30f)), new Vector2(1800f, 24f));
            _perfText.name = "StatusPerf";
            _perfText.color = UiTheme.InkSoft;
            _perfText.richText = true;

            _hintText = MakeText(_root,
                "左键框选 · 右键 移动/攻击/采集 · G 全军进攻 · R 全军 · T 屏幕内军队 · L 文字 · F3 AI 情报 · P 暂停 · 数字 编队 · 滚轮缩放到光标 · Q/E 转视角 · Home 回正",
                15, TextAnchor.LowerLeft,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(26f, 14f), new Vector2(1500f, 26f));
            // 半透明文字叠半透明纸时，极暗地形上只有 4.49:1；用全不透明 InkSoft（5.24–6.41）。
            _hintText.color = UiTheme.InkSoft;

            SetSpeed(GameSettings.Speed);   // 倍速按钮上的字（"×1  v"）
        }

        /// <summary>
        /// 画一个资源格子，返回下一个格子的 x。
        ///
        /// 宽度是算过的：数值在上、收入在下，一列只有 120 —— 五格加上间距一共 636，
        /// 4:3 屏幕（画布 1440 宽）也不会撞到右上角的按钮。
        /// 早期版本把"数值 + +N/分"排在**一行**，格子要 168 宽，5 格就要 890，
        /// 在 1440 宽度下正好压住"设置"按钮 —— 这个 bug 就是无窗口自检量出来的。
        /// </summary>
        private float MakeResChip(int index, float x, string glyph, string hex, bool showIncome)
        {
            const float chipW = 108f;
            const float pitch = 112f;

            var go = new GameObject("Chip." + glyph, typeof(RectTransform));
            go.transform.SetParent(_root, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -6f);
            rt.sizeDelta = new Vector2(chipW, 50f);

            // 标签直接写进文字里（富文本上色），不再画色块 —— 没有形状反而更干净
            _resLabel[index] = "<color=#" + hex + ">" + glyph + "</color> ";

            _resAmount[index] = MakeText(go.transform, _resLabel[index], 20, TextAnchor.UpperLeft,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -1f), new Vector2(chipW, 26f));
            _resAmount[index].fontStyle = FontStyles.Bold;
            _resAmount[index].color = Ink;

            if (showIncome)
            {
                _resIncome[index] = MakeText(go.transform, "", 15, TextAnchor.UpperLeft,
                    new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(0f, -28f), new Vector2(chipW, 20f));
                _resIncome[index].color = InkDim;
            }

            return x + pitch;
        }

        private void SetChip(int index, int value, float perSecond, int cap = 0)
        {
            var amount = _resAmount[index];
            if (amount == null) return;

            // 上限**一直显示**（2026-12-11 玩家要求）：以前只在接近上限时写"值/上限"，
            // 数字一多就突然变成 "9919/1000"、把下一格顶掉，看着像重叠。
            bool nearCap = cap > 0 && value >= Mathf.RoundToInt(cap * 0.85f);
            string s = _resLabel[index] + (cap > 0 ? value + "/" + cap : value.ToString());
            if (amount.text != s) amount.text = s;

            var c = nearCap ? UiTheme.Warn : Ink;
            if (amount.color != c) amount.color = c;

            var inc = _resIncome[index];
            if (inc == null) return;

            int perMin = Mathf.RoundToInt(perSecond * 60f);
            string t = "+" + perMin + "/分";
            if (inc.text != t) inc.text = t;

            var incColor = perMin > 0
                ? UiTheme.Ok
                : UiTheme.InkFaint;
            if (inc.color != incColor) inc.color = incColor;
        }

        /// <summary>
        /// "40金15食" 这种标价串，**从 Defs 生成**。
        /// 以前是手写在按钮上的，改数值表时界面不会跟着变 —— 玩家看到"标价 60 金、实际扣 70 金"。
        /// </summary>
        private static string UnitPrice(UnitType t)
        {
            var d = Defs.Unit(t);
            var sb = new System.Text.StringBuilder(16);
            if (d.CostGold > 0) sb.Append(d.CostGold).Append("金");
            if (d.CostWood > 0) sb.Append(d.CostWood).Append("木");
            if (d.CostFood > 0) sb.Append(d.CostFood).Append("食");
            return sb.Length > 0 ? sb.ToString() : "免费";
        }

        private static string BuildingPrice(BuildingType t)
        {
            var d = Defs.Building(t);
            var sb = new System.Text.StringBuilder(16);
            if (d.CostWood > 0) sb.Append(d.CostWood).Append("木");
            if (d.CostStone > 0)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(d.CostStone).Append("石");
            }
            return sb.Length > 0 ? sb.ToString() : "免费";
        }

        /// <summary>
        /// 玩家 2026-12-14："希望可以……批量生产"。按住 Shift 点兵种按钮 = 一次连排 5 个
        /// （AoE2/AoE4 的标准手势）。每次仍单独校验资源/人口/队列，排不下就停在中间并提示。
        /// </summary>
        private static void TrainWithBatch(UnitType type, Action<UnitType> onTrain)
        {
            if (onTrain == null) return;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            int n = 1;
            if (shift)
            {
                n = 5;
                // Shift+1..9：一次排 5..45 个，Shift 单独点击仍是 5 个。
                for (int k = 1; k <= 9; k++)
                {
                    if (Input.GetKey(KeyCode.Alpha0 + k) || Input.GetKey(KeyCode.Keypad0 + k))
                    {
                        n = k * 5;
                        break;
                    }
                }
            }
            for (int i = 0; i < n; i++) onTrain(type);
        }

        private void BuildLeftCommands(Action<UnitType> onTrain, Action<BuildingType> onPlace, Action onRestart)
        {
            const float w = 158f;
            const float h = 56f;
            const float gap = 9f;
            float x;

            // 左边留出 52px 给"收起"按钮（玩家要求按钮贴在该行最左侧）
            MakeSectionLabel("训练单位（Shift 点 ×5）", new Vector2(78f, 224f));

            // 价格一律从 Defs 生成，不再手写。
            // 2026-12-04 改兵种数值时才发现这些数字是**硬编码在界面里**的：
            // 数值表改了、按钮上的标价没改，玩家看到的就是"标价 60 金、实际扣 70 金"。
            var trains = new[]
            {
                UnitType.Peasant, UnitType.Soldier, UnitType.Archer,
                UnitType.Spearman, UnitType.Cavalry,
            };

            x = 78f;
            for (int i = 0; i < trains.Length; i++)
            {
                var t = trains[i];
                var text = MakeButton(_root, Defs.Unit(t).Name + "\n" + UnitPrice(t),
                    new Vector2(x, 148f), new Vector2(w, h), () => TrainWithBatch(t, onTrain));
                _trainButtons.Add(new CommandButton
                {
                    Button = text.GetComponentInParent<Button>(),
                    Label = text,
                    Unit = t,
                });
                x += w + gap;
            }

            MakeSectionLabel("建造建筑（Shift 连放）", new Vector2(78f, 132f));

            var builds = new[]
            {
                BuildingType.Barracks, BuildingType.House, BuildingType.Farm,
                BuildingType.Tower, BuildingType.Watchtower, BuildingType.Warehouse,
            };

            x = 78f;
            for (int i = 0; i < builds.Length; i++)
            {
                var b = builds[i];
                var text = MakeButton(_root, Defs.Building(b).Name + "\n" + BuildingPrice(b),
                    new Vector2(x, 56f), new Vector2(w, h), () => onPlace(b));
                _buildButtons.Add(new CommandButton
                {
                    Button = text.GetComponentInParent<Button>(),
                    Label = text,
                    Building = b,
                });
                x += w + gap;
            }

            MakeButton(_root, Defs.Building(BuildingType.Wall).Name + "\n" + BuildingPrice(BuildingType.Wall),
                new Vector2(x, 56f), new Vector2(w, h), () => onPlace(BuildingType.Wall)); x += w + gap;
            MakeButton(_root, "重开", new Vector2(x, 56f), new Vector2(w, h), () => onRestart());
            x += w + gap;

            // 快捷操作：全军 / 屏幕内军队
            const float sw = 108f;
            MakeSmallButton(_root, "全军\nR", new Vector2(x, 56f), new Vector2(sw, h), () =>
            {
                if (OnSelectArmy != null) OnSelectArmy();
            });
            x += sw + gap;

            MakeSmallButton(_root, "屏幕内军队\nT", new Vector2(x, 56f), new Vector2(sw, h), () =>
            {
                if (OnSelectOnScreen != null) OnSelectOnScreen();
            });
            x += sw + gap;

            // 「文字」按钮去掉了：它和设置里的「血条文字」是同一件事，摆两个地方只会让人困惑
            // （而且它的初始显示和实际模式容易不同步）。设置面板里那份保留。

            // 2026-12-15 玩家要求：对战界面的底部不再放地图编辑器入口。
            // 编辑器仍可从启动页进入；F9 调试快捷键保留在 BattleBootstrap 里。

            // 选中信息改到独立面板（见 BuildSelectionPanel），
            // 原来那两行文字在 1080p 下挤在一起，也放不下血条。

            // 放置模式提示（原来用 IMGUI 画，现在统一到 UGUI）
            _placeHintBg = MakeOverlayPlate(_root, "PlaceHintBackdrop", new Vector2(0f, -170f),
                new Vector2(840f, 36f));
            _placeHint = MakeText(_root, "放置模式：左键确认 · 按住 Shift 连续放置 · 右键 / Esc 取消", UiTheme.FontSubheading, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -170f), new Vector2(800f, 30f));
            _placeHint.color = UiTheme.Ink;   // 浅纸底上的深墨字
            _placeHint.gameObject.SetActive(false);

            // 2026-12-12 修重叠：训练按钮从 x=78 起、5 个宽 158+缝 9，第 5 个到 904；
            // 这里原来按 `26 + 5*(w+gap)` 算，落在 861..1011，和「骑兵」压了 43 px
            // （玩家截图里"下面两行的按钮叠在一起"就是它）。
            // 2026-12-12：「升级」按钮搬进选中面板（点开建筑就能看到），命令条这一格不再创建按钮。

            // 持续进攻：默认关闭，点一下才开启；拆完当前目标自动换下一座。
            // 放在训练行空出来的间隔里，不挤已有的进攻/撤退/市场按钮；默认 G 仍是单次进攻。
            _sustainedAttackLabel = MakeButton(_root, "持续进攻\n自动续攻", new Vector2(970f, 148f), new Vector2(118f, h), () =>
            {
                if (OnAllAttackSustained != null) OnAllAttackSustained();
            });
            _sustainedAttackButton = _sustainedAttackLabel.GetComponentInParent<Button>();
            _sustainedAttackImg = _sustainedAttackLabel.GetComponentInParent<Image>();
            if (_sustainedAttackImg != null) _sustainedAttackImg.color = UiTheme.Tinted(UiTheme.Ok, 0.26f);

            // 全军进攻：不用先框选，一键把所有作战单位派去打对方主城。
            // 和"全军(R) + 右键点主城"是同一个效果，但少两步操作，被偷家时也不用先找兵。
            _attackLabel = MakeButton(_root, "全军进攻\nG", new Vector2(1096f, 148f), new Vector2(120f, h), () =>
            {
                if (OnAllAttack != null) OnAllAttack();
            });
            _attackButton = _attackLabel.GetComponentInParent<Button>();

            var attackImg = _attackLabel.GetComponentInParent<Image>();
            if (attackImg != null) attackImg.color = UiTheme.Tinted(UiTheme.Bad, 0.32f);

            // 全军撤退：和"全军进攻"对称。点一下所有人回主城，并取消攻击移动 ——
            // 不然退到半路又被旧指令拉回去。被偷家、推不动、或者想先回家补兵时用。
            _retreatLabel = MakeButton(_root, "全军撤退\n回城", new Vector2(1222f, 148f), new Vector2(96f, h), () =>
            {
                if (OnAllRetreat != null) OnAllRetreat();
            });
            _retreatButton = _retreatLabel.GetComponentInParent<Button>();

            var retreatImg = _retreatLabel.GetComponentInParent<Image>();
            if (retreatImg != null) retreatImg.color = UiTheme.Tinted(UiTheme.Info, 0.30f);

            // 市场：把富余资源按 4 折换金。
            // World.SellFood / SellWood 一直存在，但只有 AI 在调用，玩家没有入口 —— 这是个漏洞，补上。
            const float mw = 122f;
            _sellFoodLabel = MakeSmallButton(_root, "卖粮\n100→40金", new Vector2(1326f, 148f), new Vector2(mw, h), () =>
            {
                if (OnSellFood != null) OnSellFood();
            });
            _sellFoodBtn = _sellFoodLabel.GetComponentInParent<Button>();

            _sellWoodLabel = MakeSmallButton(_root, "卖木\n100→40金", new Vector2(1454f, 148f), new Vector2(mw, h), () =>
            {
                if (OnSellWood != null) OnSellWood();
            });
            _sellWoodBtn = _sellWoodLabel.GetComponentInParent<Button>();
        }

        private void BuildUpgradeColumn(Action<UnitType> onUpgradeUnit)
        {
            // 标题 17 号、**居中对齐在按钮列上方**：原来右对齐到屏幕边缘，四个字离得太远，
            // 看着像和按钮没关系（玩家反馈"太靠右了"）。按钮本身再往右挪 8px。
            // 2026-12-12：标题下补一行小字，把"升级到底加什么"写在玩家抬手就能看到的地方
            // （数值从 Defs 的常量来，不在界面里写死）。
            // 2026-12-13：上一版这行写全 "+20% 攻 · +15% 生命 · +2 护甲"，150 宽的列放不下、
// 挤到相邻按钮上。现在只留最短的两项，护甲在规则页里查。
            // 2026-12-29 玩家：标题像按钮但其实不可点。去掉整块圆角底板，改成“分节标题”
            // —— 无卡片、无圆角、不可点，只有浅色字 + 深描边和一条金色短线。
            // 真正可点的四个升级按钮仍然保留在下面。
            var header = MakeText(_root, "部队升级", 17, TextAnchor.UpperCenter,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -68f), new Vector2(150f, 24f));
            header.name = "UpgradeHeader";
            header.fontSize = UiTheme.FontSubheading;
            header.color = UiTheme.InkOnDark;
            header.fontStyle = FontStyles.Bold;
            UiTheme.AddTextOutline(header.gameObject, UiTheme.WorldLabelOutline, 1.7f);
            _upgradeHeaderRt = header.rectTransform;

            var headerHint = MakeText(_root, "攻 +20%　血 +15%", 15, TextAnchor.UpperCenter,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -94f), new Vector2(150f, 20f));
            headerHint.name = "UpgradeHeaderHint";
            headerHint.color = UiTheme.A(UiTheme.InkOnDark, 0.94f);
            UiTheme.AddTextOutline(headerHint.gameObject, UiTheme.WorldLabelOutline, 1.25f);
            _upgradeHintRt = headerHint.rectTransform;

            // 一条短线把标题和下方四个可点按钮分开：标题是标签，按钮是按钮。
            var ruleGo = new GameObject("UpgradeRule", typeof(RectTransform), typeof(Image));
            ruleGo.transform.SetParent(_root, false);
            var ruleRt = (RectTransform)ruleGo.transform;
            ruleRt.anchorMin = new Vector2(1f, 1f);
            ruleRt.anchorMax = new Vector2(1f, 1f);
            ruleRt.pivot = new Vector2(1f, 1f);
            ruleRt.anchoredPosition = new Vector2(-20f, -114f);
            ruleRt.sizeDelta = new Vector2(142f, 2f);
            var ruleImg = ruleGo.GetComponent<Image>();
            ruleImg.color = UiTheme.A(UiTheme.Gold, 0.80f);
            ruleImg.raycastTarget = false;

            for (int i = 1; i < 5; i++)
            {
                int idx = i;
                var t = (UnitType)idx;
                // 按钮 206 → 150 宽，右边缘从 -24 挪到 -16
                var text = MakeButtonTopRight(_root,
                    Defs.Unit(t).Name + " Lv1",
                    new Vector2(-16f, -120f - (idx - 1) * 70f),
                    new Vector2(150f, 62f),
                    () => onUpgradeUnit(t));
                _upgradeButtons.Add(new CommandButton
                {
                    Button = text.GetComponentInParent<Button>(),
                    Label = text,
                    Unit = t,
                });
            }
        }

        // BuildTopRight 已经搬进 TopBar.cs（按钮结构在 Prefab 里，回调用 BuildResourcePanel 接）。

        /// <summary>倍速菜单：点开列出所有档位，点一项就切过去（F4 那种"列表"交互，和设置里一致）。</summary>
        private void OpenSpeedMenu()
        {
            if (_speedButton == null) return;

            var values = GameSettings.SpeedValues;
            var names = new string[values.Length];
            for (int i = 0; i < values.Length; i++) names[i] = "×" + values[i].ToString("0.##");

            int current = GameSettings.SpeedIndex;
            // 运行时可能被别的入口改过速度（设置里的"默认速度"），以实际速度对齐高亮
            for (int i = 0; i < values.Length; i++)
                if (Mathf.Abs(values[i] - _speedValue) < 0.001f) current = i;

            UiDropdown.Show(_speedButton, names, current, i =>
            {
                if (OnSpeed != null) OnSpeed(values[i]);
            });
        }

        /// <summary>更新顶栏上的倍速文字（BattleBootstrap.SetSpeed 调用）。</summary>
        public void SetSpeed(float speed)
        {
            _speedValue = speed;
            if (_speedLabel != null) _speedLabel.text = "×" + speed.ToString("0.##") + "  v";
        }

        // ---------------- 倍速输入（2026-12-11 玩家要求"游戏界面也改成直接输入"） ----------------

        private GameObject _speedEditPanel;
        private TMP_InputField _speedEditField;
        private float _speedEditOpenedAt;
        private bool _speedEditCommitting;

        private void OpenSpeedEditor()
        {
            if (_speedButton == null) return;
            if (_speedEditPanel == null) BuildSpeedEditor();
            if (_speedEditPanel == null) { OpenSpeedMenu(); return; }   // 建不出来就退回旧下拉

            _speedEditPanel.SetActive(true);
            _speedEditPanel.transform.SetAsLastSibling();
            _speedEditOpenedAt = Time.unscaledTime;
            _speedEditField.text = _speedValue.ToString("0.##");
            _speedEditField.ActivateInputField();
            _speedEditField.Select();
        }

        /// <summary>
        /// 倍速输入弹层：一行说明 + 一个输入框。回车或点别处提交，Esc 关掉。
        ///
        /// 为什么不是下拉：下拉只能表达"四档"，而玩家要的是"直接填 1.75 / 3.5 / 8"。
        /// 输入框和参数面板里那个是同一套（TMP_InputField + 只收数字 + 聚焦变亮）。
        /// </summary>
        private void BuildSpeedEditor()
        {
            // 注意：挂在 **HUD 根** 上，不能挂在 TopBar 下面 ——
            // 自检按"块的外接矩形"判重叠，弹层挂在 TopBar 里会把顶栏撑大，报"顶栏压住了 AI 面板"。
            // 触摸版挂在 SafeArea 根上，刘海/挖孔时输入框不会跑出安全区。
            bool touch = _touchHud;
            var parent = touch && _safeRoot != null ? (Transform)_safeRoot : (Transform)_root;
            if (parent == null) return;

            var go = new GameObject("SpeedEdit", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = touch
                ? new Vector2(-18f, -(TopBar.TouchBarHeight + 8f))
                : new Vector2(-16f, -(TopBar.BarHeight + 6f));
            rt.sizeDelta = touch ? new Vector2(640f, 270f) : new Vector2(210f, 78f);

            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = UiTheme.PaperA(0.97f);
            bg.raycastTarget = true;

            var hint = MakeText(go.transform,
                touch
                    ? "输入倍速 " + GameSettings.SpeedMin.ToString("0.##") + "–" + GameSettings.SpeedMax.ToString("0.##") + " · 回车/完成确认"
                    : "倍速 " + GameSettings.SpeedMin.ToString("0.##") + "–" + GameSettings.SpeedMax.ToString("0.##") + " · 回车确认",
                touch ? 22 : 15, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(0f, 1f),
                touch ? new Vector2(16f, -12f) : new Vector2(10f, -8f),
                touch ? new Vector2(608f, 34f) : new Vector2(190f, 22f));
            hint.color = UiTheme.InkSoft;

            var boxGo = new GameObject("Box", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(go.transform, false);
            var brt = boxGo.GetComponent<RectTransform>();
            if (touch)
            {
                brt.anchorMin = new Vector2(0f, 1f);
                brt.anchorMax = new Vector2(0f, 1f);
                brt.pivot = new Vector2(0f, 1f);
                brt.anchoredPosition = new Vector2(16f, -54f);
                brt.sizeDelta = new Vector2(608f, 88f);
            }
            else
            {
                brt.anchorMin = new Vector2(0f, 0f);
                brt.anchorMax = new Vector2(0f, 0f);
                brt.pivot = new Vector2(0f, 0f);
                brt.anchoredPosition = new Vector2(10f, 10f);
                brt.sizeDelta = new Vector2(190f, 30f);
            }

            var box = boxGo.GetComponent<Image>();
            box.sprite = RoundedSprite;
            box.type = Image.Type.Sliced;
            box.color = UiTheme.PaperLight;
            box.raycastTarget = true;

            var textGo = new GameObject("Value", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(boxGo.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(touch ? 14f : 8f, 0f);
            trt.offsetMax = new Vector2(touch ? -14f : -8f, 0f);

            var text = textGo.GetComponent<TextMeshProUGUI>();
            text.font = UiFont.Asset;
            text.fontSize = touch ? 40 : 18;
            text.fontStyle = FontStyles.Bold;
            text.color = UiTheme.Ink;
            text.alignment = UiFont.Align(TextAnchor.MiddleRight);
            text.raycastTarget = true;

            var input = textGo.AddComponent<TMP_InputField>();
            input.textViewport = trt;
            input.textComponent = text;
            input.fontAsset = UiFont.Asset;
            input.pointSize = touch ? 40 : 18;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = 6;
            input.characterValidation = TMP_InputField.CharacterValidation.Decimal;
            if (touch) input.contentType = TMP_InputField.ContentType.DecimalNumber;
            input.caretWidth = 2;
            UiTheme.StyleInput(input);
            input.text = _speedValue.ToString("0.##");
            input.onEndEdit.AddListener(CommitSpeedEdit);

            if (touch)
            {
                // 快捷档位保留 0.5/1/2/4，但主入口是上面的输入框：可以直接填 3、3.5、8 等任意值。
                string[] labels = { "×0.5", "×1", "×2", "×4", "确定", "关闭" };
                for (int i = 0; i < labels.Length; i++)
                {
                    int idx = i;
                    var btn = MakeButton(go.transform, labels[i],
                        new Vector2(18f + i * 102f, 18f), new Vector2(94f, 80f), () =>
                        {
                            if (idx < 4)
                            {
                                float[] presets = { 0.5f, 1f, 2f, 4f };
                                CommitSpeedEdit(presets[idx].ToString("0.##",
                                    System.Globalization.CultureInfo.InvariantCulture));
                            }
                            else if (idx == 4)
                            {
                                CommitSpeedEdit(_speedEditField != null ? _speedEditField.text : "");
                            }
                            else
                            {
                                CloseSpeedEditor();
                            }
                        });
                    btn.fontSize = 22f;
                    btn.enableAutoSizing = false;
                }
            }

            _speedEditPanel = go;
            _speedEditField = input;
            go.SetActive(false);
        }

        private void CommitSpeedEdit(string s)
        {
            if (_speedEditCommitting) return;
            float v;
            if (float.TryParse(s, System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                v = Mathf.Clamp(v, GameSettings.SpeedMin, GameSettings.SpeedMax);
                if (OnSpeed != null) OnSpeed(v);
            }

            _speedEditCommitting = true;
            if (_speedEditPanel != null) _speedEditPanel.SetActive(false);
            if (_speedEditField != null) _speedEditField.DeactivateInputField();
            _speedEditCommitting = false;
        }

        /// <summary>点空白处 / Esc 也要关掉输入框（不然它会一直挂在顶栏上）。</summary>
        private void UpdateSpeedEditor()
        {
            if (_speedEditPanel == null || !_speedEditPanel.activeSelf) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                _speedEditPanel.SetActive(false);
                if (_speedEditField != null) _speedEditField.DeactivateInputField();
                return;
            }

            // 触摸：点弹层外面收起（Android 上鼠标模拟是关的，不能只看 GetMouseButtonDown）。
            if (DeviceInput.IsTouch && Time.unscaledTime - _speedEditOpenedAt > 0.15f)
            {
                var prt = _speedEditPanel.transform as RectTransform;
                for (int i = 0; i < Input.touchCount; i++)
                {
                    Touch t = Input.GetTouch(i);
                    if (t.phase != TouchPhase.Began) continue;
                    if (prt != null && RectTransformUtility.RectangleContainsScreenPoint(prt, t.position, null))
                        continue;
                    CloseSpeedEditor();
                    return;
                }
            }

            if (Input.GetMouseButtonDown(0) && !IsPointerInside(_speedEditPanel, Input.mousePosition))
            {
                _speedEditPanel.SetActive(false);
                if (_speedEditField != null) _speedEditField.DeactivateInputField();
            }
        }

        private static bool IsPointerInside(GameObject panel, Vector2 screen)
        {
            var rt = panel != null ? panel.transform as RectTransform : null;
            if (rt == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint(rt, screen, null);
        }

        // ---- 自检用 ----
        /// <summary>倍速输入框是不是正开着。</summary>
        public bool SpeedEditorOpen { get { return _speedEditPanel != null && _speedEditPanel.activeSelf; } }

        /// <summary>等价于"玩家在输入框里打字回车"。</summary>
        public void SubmitSpeedEdit(string s) { CommitSpeedEdit(s); }

        /// <summary>收起输入框（不改数值）。自检点完按钮要用它收拾现场。</summary>
        public void CloseSpeedEditor()
        {
            if (_speedEditPanel == null) return;
            _speedEditCommitting = true;
            _speedEditPanel.SetActive(false);
            if (_speedEditField != null) _speedEditField.DeactivateInputField();
            _speedEditCommitting = false;
        }

        private void BuildOverlayText()
        {
            // 胜负大字/浮动提示都压在战场正中；浅纸色浮层 + 深色大字，不再用深色底板。
            _overBg = MakeOverlayPlate(_root, "VictoryBackdrop", new Vector2(0f, 96f),
                new Vector2(720f, 150f));
            _overText = MakeText(_root, "", 72, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 96f), new Vector2(1200f, 160f));
            _overText.gameObject.SetActive(false);

            _toastBg = MakeOverlayPlate(_root, "ToastBackdrop", new Vector2(0f, -215f),
                new Vector2(940f, 40f));
            _toastText = MakeText(_root, "", 20, TextAnchor.MiddleCenter,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -215f), new Vector2(900f, 30f));
            // 浮动提示在战场正中；浅纸色底板上用深墨字，不再依赖硬投影。
            _toastText.color = UiTheme.Ink;
            _toastText.fontStyle = FontStyles.Bold;
            _toastText.gameObject.SetActive(false);
        }

        /// <summary>
        /// 收集会盖住头顶标签的 HUD 面板。设置→性能的「显示调试信息」只控制 FPS/寻路那行；
        /// 第一行玩家统计仍保留，所以状态条在调试行收起时自动缩成一行高度。
        /// </summary>
        private void CollectLabelOccluders()
        {
            _labelOccluders.Clear();
            AddLabelOccluder(_topBarRoot);
            AddLabelOccluder(_statusBackRt);
            if (_cmdBar != null) AddLabelOccluder((RectTransform)_cmdBar.transform);
            if (_selPanel != null) AddLabelOccluder((RectTransform)_selPanel.transform);
            if (_trainPanel != null) AddLabelOccluder((RectTransform)_trainPanel.transform);
            if (_castleTrainPanel != null) AddLabelOccluder((RectTransform)_castleTrainPanel.transform);
            if (_touchCard != null) AddLabelOccluder(_touchCard);
            if (_touchCardToggle != null) AddLabelOccluder(_touchCardToggle);
            if (_touchCamPad != null) AddLabelOccluder(_touchCamPad);
            if (_aiInfo != null) AddLabelOccluder(_aiInfo.Root);
            for (int i = 0; i < _upgradeButtons.Count; i++)
                if (_upgradeButtons[i].Button != null)
                    AddLabelOccluder((RectTransform)_upgradeButtons[i].Button.transform);
            AddLabelOccluder(_upgradeHeaderRt);
            AddLabelOccluder(_upgradeHintRt);
        }

        private void AddLabelOccluder(RectTransform rt)
        {
            if (rt != null) _labelOccluders.Add(rt);
        }

        /// <summary>
        /// 应用设置里的调试信息开关。公开给自检和设置面板立即调用，避免等 0.1 秒的 HUD 刷新节拍。
        /// </summary>
        public void RefreshDebugInfo()
        {
            // 2026-12-31：手机上不再吞掉调试行。用户开了「显示调试信息」却看不到 FPS，
            // 现在触摸 HUD 也显示状态行，字号/宽度在 ApplyTouchLayout 里单独调大。
            bool show = GameSettings.ShowDebugInfo;
            if (_perfText != null && _perfText.gameObject.activeSelf != show)
                _perfText.gameObject.SetActive(show);
            if (_statusBackRt != null)
            {
                float top = -_topBarH - 2f;
                float bottom = -StatusHeight - _topBarH;
                _statusBackRt.offsetMin = new Vector2(0f, bottom);
                // 桌面右侧留 190 给「部队升级」列；触摸模式升级列隐藏，状态条可用到屏幕右边。
                _statusBackRt.offsetMax = new Vector2(_touchHud ? -14f : -190f, top);
            }
            // 触摸时选中面板在左上：它必须排在状态行（空闲农民/FPS）下面，而不是压住状态行。
            if (_touchHud && _selPanel != null)
            {
                var srt = (RectTransform)_selPanel.transform;
                srt.anchoredPosition = new Vector2(18f, -(StatusHeight + _topBarH + 8f));
            }
        }

        /// <summary>一闪而过的提示（2 秒）。用于"没有可出击的部队"这类一次性反馈。</summary>
        public void FlashMessage(string msg)
        {
            if (_toastText == null) return;
            _toastText.text = msg;
            _toastText.gameObject.SetActive(true);
            if (_toastBg != null) _toastBg.gameObject.SetActive(true);
            _toastTimer = 2f;
        }

        private void MakeSectionLabel(string label, Vector2 pos, TextAnchor anchor = TextAnchor.LowerLeft,
                                      bool rightAnchored = false, int size = 15, float width = 420f)
        {
            var t = MakeText(_root, label, size, anchor,
                rightAnchored ? new Vector2(1f, 1f) : new Vector2(0f, 0f),
                rightAnchored ? new Vector2(1f, 1f) : new Vector2(0f, 0f),
                pos, new Vector2(width, 26f));
            // Accent 在 Paper 上只有 4.01:1（PaperA 0.92 的底板上更低）；分区标题用深一档的 SectionHeading（5.77:1）。
            t.color = UiTheme.SectionHeading;
            t.fontStyle = FontStyles.Bold;

            // 名字必须和标题文字一致：命令区收起时按名字找对象，名字不对就收不掉标题
            // （玩家实测"收起之后训练单位/建造建筑还在"就是这个原因）。
            t.gameObject.name = label;
        }

        // ---------------- 每帧 ----------------

        private void Update()
        {
            long perf = PerfAudit.Start();
            UpdateBody();
            PerfAudit.Add(PerfAudit.Hud, perf);
        }

        private void UpdateBody()
        {
            if (_world == null || _resAmount[0] == null) return;

            // 倍速输入框：Esc / 点空白处收起（2026-12-11）
            UpdateSpeedEditor();
            // 镜头按钮贴着小地图：界面大小改变时小地图外框会变，按钮位置每帧跟上（很便宜）。
            if (_touchHud) UpdateTouchCameraPadLayout();

            // 窗口被拉成 4:3 之类的比例时，把"按高度匹配"换成"按宽度匹配"，底栏才不会被切掉
            if (_scaler != null && Screen.height > 0)
            {
                float aspect = (float)Screen.width / Screen.height;
                if (Mathf.Abs(aspect - _lastAspect) > 0.01f) ConfigureScaler(_scaler);
            }

            SampleFps(Time.unscaledDeltaTime);
            _refresh -= Time.unscaledDeltaTime;
            if (_refresh <= 0f)
            {
                _refresh = 0.1f;
                RefreshDebugInfo();
                RefreshTexts();
                ApplyCommandVisibility();
                RefreshButtonStates();
                UpdateSelectionPanel();
                if (_touchHud)
                {
                    UpdateTouchCard();
                }
            }

            long perfTrain = PerfAudit.Start();
            UpdateTrainingPanel();
            PerfAudit.Add(PerfAudit.HudTraining, perfTrain);

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toastTimer <= 0f)
                {
                    if (_toastText != null) _toastText.gameObject.SetActive(false);
                    if (_toastBg != null) _toastBg.gameObject.SetActive(false);
                }
            }

            if (_placeHint != null && _selection != null)
            {
                bool placing = _selection.IsPlacing;
                if (_placeHint.gameObject.activeSelf != placing) _placeHint.gameObject.SetActive(placing);
                if (_placeHintBg != null && _placeHintBg.gameObject.activeSelf != placing)
                    _placeHintBg.gameObject.SetActive(placing);
            }

            if (_world.GameOver && !_overText.gameObject.activeSelf)
            {
                // 胜负按**联盟**判：2v2 里赢的是队友（1 号槽）也算你赢
                bool won = _world.IsAlly(Team.Player, _world.Winner);
                _overText.gameObject.SetActive(true);
                if (_overBg != null) _overBg.gameObject.SetActive(true);
                _overText.text = won ? "胜  利" : "失  败";
                // 2026-12-29：胜负大字现在落在浅纸色浮层上，直接用语义深色，不再往白色提亮。
                _overText.color = won ? UiTheme.Ok : UiTheme.Bad;
            }
        }

        private void ResetFpsWindow()
        {
            _fpsWindowSeconds = 0f;
            _fpsWindowFrames = 0;
            _fpsWindowValue = 0f;
        }

        /// <summary>
        /// HUD 的 FPS 改成最近 1 秒墙钟均值：单次 40~50ms 的模拟慢 tick 仍可从下面的
        /// tick / 分段读出来，但不会再让 FPS 数字瞬间从 200 掉到 20（玩家反馈的“跳变”）。
        /// [渲染统计] 日志仍保留原始帧峰值，方便查真实卡顿。
        /// </summary>
        private void SampleFps(float dt)
        {
            if (dt <= 0f) return;
            if (_fpsWindowValue <= 0f) _fpsWindowValue = 1f / Mathf.Max(0.0001f, dt);
            _fpsWindowSeconds += dt;
            _fpsWindowFrames++;
            if (_fpsWindowSeconds >= 1f)
            {
                _fpsWindowValue = _fpsWindowFrames / _fpsWindowSeconds;
                _fpsWindowSeconds = 0f;
                _fpsWindowFrames = 0;
            }
        }

        /// <summary>买不起 / 没人口 / 没有出兵建筑时，按钮直接变灰 —— 比点了没反应清楚得多。</summary>
        private void RefreshButtonStates()
        {
            var p = _world.Players[(int)Team.Player];
            bool hasCastle = _world.NearestBuilding(Team.Player, BuildingType.Castle, 0f, 0f) != null;
            bool hasBarracks = _world.NearestBuilding(Team.Player, BuildingType.Barracks, 0f, 0f) != null;

            for (int i = 0; i < _trainButtons.Count; i++)
            {
                var b = _trainButtons[i];
                bool producer = b.Unit == UnitType.Peasant ? hasCastle : hasBarracks;
                bool ok = producer
                          && _world.CanAfford(Team.Player, b.Unit)
                          && _world.HasPopRoom(Team.Player, b.Unit);
                SetEnabled(b, ok);
            }

            for (int i = 0; i < _buildButtons.Count; i++)
                SetEnabled(_buildButtons[i], _world.CanAffordBuilding(Team.Player, _buildButtons[i].Building));

            for (int i = 0; i < _upgradeButtons.Count; i++)
            {
                var b = _upgradeButtons[i];
                int lvl = p.UnitLevel[(int)b.Unit];
                bool ok = lvl < Defs.MaxUnitLevel && p.Gold >= Defs.UnitUpgradeGold(lvl);
                SetEnabled(b, ok);
            }

            RefreshAttackButton();
            RefreshMarket();
        }

        /// <summary>市场按钮：资源够 100 才可点，不够就灰掉（灰掉比点了没反应清楚）。</summary>
        private void RefreshMarket()
        {
            var p = _world.Players[(int)Team.Player];
            SetMarketState(_sellFoodBtn, _sellFoodLabel, p.Food >= 100);
            SetMarketState(_sellWoodBtn, _sellWoodLabel, p.Wood >= 100);
        }

        private static void SetMarketState(Button b, TextMeshProUGUI label, bool ok)
        {
            if (b != null && b.interactable != ok) b.interactable = ok;
            if (label != null)
            {
                // 禁用态现在靠不透明、略压暗的按钮底表示；标签保持深墨，避免半透明底上的低对比。
                var c = Ink;
                if (label.color != c) label.color = c;
            }
        }

        /// <summary>没兵的时候"全军进攻 / 全军撤退"变灰 —— 点了没反应最容易被当成 bug。</summary>
        private void RefreshAttackButton()
        {
            if (_attackButton == null) return;

            int army = 0;
            for (int i = 1; i < 5; i++) army += _world.CountUnits(Team.Player, (UnitType)i);
            bool ok = army > 0;

            if (_attackButton.interactable != ok) _attackButton.interactable = ok;
            if (_attackLabel != null)
            {
                var target = Ink;
                if (_attackLabel.color != target) _attackLabel.color = target;
            }

            if (_retreatButton != null && _retreatButton.interactable != ok) _retreatButton.interactable = ok;
            if (_retreatLabel != null)
            {
                var target = Ink;
                if (_retreatLabel.color != target) _retreatLabel.color = target;
            }

            bool sustained = _world.IsAllAttackSustained(Team.Player);
            if (_sustainedAttackLabel != null && _sustainedAttackShown != sustained)
            {
                _sustainedAttackShown = sustained;
                _sustainedAttackLabel.text = sustained ? "持续进攻\n停止续攻" : "持续进攻\n自动续攻";
                if (_sustainedAttackImg != null)
                    _sustainedAttackImg.color = UiTheme.Tinted(UiTheme.Ok, sustained ? 0.42f : 0.26f);
            }
            // 自动续攻进行中即使兵暂时打光也保留可点，让玩家能手动关掉这个开关。
            bool sustainedOk = ok || sustained;
            if (_sustainedAttackButton != null && _sustainedAttackButton.interactable != sustainedOk)
                _sustainedAttackButton.interactable = sustainedOk;
            if (_sustainedAttackLabel != null)
            {
                var target = Ink;
                if (_sustainedAttackLabel.color != target) _sustainedAttackLabel.color = target;
            }
        }

        private static void SetEnabled(CommandButton b, bool enabled)
        {
            if (b.Button == null) return;
            if (b.Button.interactable != enabled) b.Button.interactable = enabled;

            // 变灰要连文字一起灰：只灰面板、文字还亮着，看着像"能点但没反应"。
            if (b.Label != null)
            {
                var target = Ink;
                if (b.Label.color != target) b.Label.color = target;
            }
        }

        /// <summary>
        /// 选中面板：名称/数量 + 血条 + 关键数值 + 升级信息。
        /// 原来只有一行"已选 3"，看不出这队兵还剩多少血、攻击多少、现在在干什么。
        /// </summary>
        private void BuildSelectionPanel()
        {
            // 结构在 Assets/Resources/UI/SelPanel.prefab（见 SelPanel.cs），这里只拿引用
            var view = SelPanel.Create(_root, _font);

            _selPanel = view.Root;
            _selTitle = view.Title;
            _selHpFill = view.HpFill;
            _selHpText = view.HpText;
            _selStats = view.Stats;
            _selNote = view.Note;
            _selUpgradeBtn = view.UpgradeButton;
            _selUpgradeText = view.UpgradeText;
            _selDemolishBtn = view.DemolishButton;
            _selDemolishText = view.DemolishText;

            // 「升级」按钮现在长在选中面板里（2026-12-12），onClick 必须在这里接
            if (_selUpgradeBtn != null)
                _selUpgradeBtn.onClick.AddListener(() =>
                {
                    if (_onUpgradeBuilding != null) _onUpgradeBuilding();
                });

            if (_selDemolishBtn != null)
                _selDemolishBtn.onClick.AddListener(OnDemolishClicked);

            if (_selPanel != null) _selPanel.SetActive(false);
        }

        /// <summary>
        /// 拆除按钮：第一次点记下 id、按钮变"再点确认"；3 秒内对同一座建筑再点才真的调用拆除。
        /// 玩家 2026-12-14："希望可以删除建筑" —— 不能拆错了没法撤销，所以加二次确认。
        /// </summary>
        private void OnDemolishClicked()
        {
            if (_selection == null) return;
            int id = _selection.SelectedBuildingId;
            if (id < 0) return;
            var b = _world.GetEntity(id) as Building;
            if (b == null || !b.Alive) return;
            float now = Time.unscaledTime;
            if (_demolishConfirmId == id && now < _demolishConfirmUntil)
            {
                _demolishConfirmId = -1;
                if (_onDemolishBuilding != null) _onDemolishBuilding();
                return;
            }
            _demolishConfirmId = id;
            _demolishConfirmUntil = now + 3f;
            FlashMessage("再点一次「确认拆除」才会拆掉（退一半资源）");
            ShowBuilding(b);
        }

        /// <summary>血条颜色本身就是信息：绿 → 橙 → 红。</summary>
        private void SetHpBar(float hp, float maxHp)
        {
            if (_selHpFill == null) return;

            float r = maxHp > 0.01f ? Mathf.Clamp01(hp / maxHp) : 0f;
            if (!Mathf.Approximately(_selHpFill.fillAmount, r)) _selHpFill.fillAmount = r;

            var c = r > 0.6f ? UiTheme.Ok
                  : r > 0.3f ? UiTheme.Warn
                             : UiTheme.Bad;
            if (_selHpFill.color != c) _selHpFill.color = c;

            if (_selHpText != null)
            {
                var t = (int)hp + " / " + (int)maxHp;
                if (_selHpText.text != t) _selHpText.text = t;
            }
        }

        private static string StateName(UnitState s)
        {
            switch (s)
            {
                case UnitState.Moving: return "移动";
                case UnitState.Attacking: return "交战";
                case UnitState.Gathering: return "采集";
                case UnitState.Returning: return "运回";
                case UnitState.Building: return "建造";
                default: return "待命";
            }
        }

        /// <summary>升级一栋建筑具体能得到什么 —— 写清楚，免得花完资源才发现升了个寂寞。</summary>
        private static string UpgradeGain(BuildingType t)
        {
            switch (t)
            {
                case BuildingType.Castle:
                    return "血量 +50%，人口上限 +10，训练 -"
                           + (SimTuning.BuildingTrainSpeedPerLevel * 100f).ToString("0") + "%";
                case BuildingType.House: return "血量 +50%，人口上限 +4";
                case BuildingType.Farm: return "血量 +50%，产粮 +40%";
                case BuildingType.Tower: return "血量 +50%，攻击 +4，射程 +1";
                case BuildingType.Watchtower: return "血量 +50%，视野 +3";
                case BuildingType.Barracks:
                    return "血量 +50%，训练 -"
                           + (SimTuning.BuildingTrainSpeedPerLevel * 100f).ToString("0") + "%";
                default: return "血量 +50%";
            }
        }

        private void SetSelUpgrade(bool show, string text, bool enabled)
        {
            if (_selUpgradeBtn == null) return;
            var go = _selUpgradeBtn.gameObject;
            if (go.activeSelf != show) go.SetActive(show);
            if (!show) return;

            if (_selUpgradeText != null && _selUpgradeText.text != text) _selUpgradeText.text = text;
            if (_selUpgradeBtn.interactable != enabled) _selUpgradeBtn.interactable = enabled;
        }

        private void SetSelDemolish(bool show, string text, bool enabled)
        {
            if (_selDemolishBtn == null) return;
            var go = _selDemolishBtn.gameObject;
            if (go.activeSelf != show) go.SetActive(show);
            if (!show) return;
            if (_selDemolishText != null && _selDemolishText.text != text) _selDemolishText.text = text;
            if (_selDemolishBtn.interactable != enabled) _selDemolishBtn.interactable = enabled;
        }

        private void UpdateSelectionPanel()
        {
            if (_selPanel == null || _world == null) return;

            // 建筑优先：点了自己的建筑就看建筑
            int bid = _selection != null ? _selection.SelectedBuildingId : -1;
            var building = bid >= 0 ? _world.GetEntity(bid) as Building : null;
            if (building != null && building.Alive) { ShowBuilding(building); return; }

            _selIds.Clear();
            if (_selection != null) _selection.CopySelected(_selIds);

            if (_selIds.Count == 0)
            {
                if (_selPanel.activeSelf) _selPanel.SetActive(false);
                SetSelUpgrade(false, null, false);
                SetSelDemolish(false, null, false);
                return;
            }

            if (!_selPanel.activeSelf) _selPanel.SetActive(true);
            SetSelUpgrade(false, null, false);
            SetSelDemolish(false, null, false);

            for (int k = 0; k < _selCounts.Length; k++) _selCounts[k] = 0;

            float hp = 0f, maxHp = 0f;
            int pop = 0, alive = 0, types = 0;
            int dominant = -1, dominantCount = 0;
            var state = UnitState.Idle;
            bool stateMixed = false;

            for (int i = 0; i < _selIds.Count; i++)
            {
                var u = _world.GetEntity(_selIds[i]) as Unit;
                if (u == null || !u.Alive) continue;

                hp += u.Hp;
                maxHp += u.MaxHp;
                pop += u.Def.Pop;
                alive++;

                int k = (int)u.Type;
                _selCounts[k]++;
                if (_selCounts[k] > dominantCount) { dominantCount = _selCounts[k]; dominant = k; }

                if (alive == 1) state = u.State;
                else if (state != u.State) stateMixed = true;
            }

            if (alive == 0 || dominant < 0)
            {
                if (_selPanel.activeSelf) _selPanel.SetActive(false);
                return;
            }

            for (int k = 0; k < _selCounts.Length; k++) if (_selCounts[k] > 0) types++;

            int lvl = _world.Players[(int)Team.Player].UnitLevel[dominant];

            // 标题：各兵种数量
            _sb.Length = 0;
            // 2026-12-17 玩家截图：选中大军时骑兵 ×210 被 450 宽的标题框截成「×2」。
            // 五类兵种同时存在时全名 + 分隔符太长；混合编队改用单字简称，单兵种仍用全名。
            // 1500 人局里 5 种都有、计数三位数时，这行能稳定放进一行。
            if (types == 1)
            {
                for (int k = 0; k < _selCounts.Length; k++)
                {
                    if (_selCounts[k] <= 0) continue;
                    _sb.Append(Defs.Unit((UnitType)k).Name).Append(" ×").Append(_selCounts[k]);
                }
            }
            else
            {
                for (int k = 0; k < _selCounts.Length; k++)
                {
                    if (_selCounts[k] <= 0) continue;
                    if (_sb.Length > 0) _sb.Append("  ");
                    _sb.Append(ShortUnitName(k)).Append('×').Append(_selCounts[k]);
                }
            }
            if (types == 1 && lvl > 0) _sb.Append("    Lv").Append(lvl + 1);
            _selTitle.text = _sb.ToString();

            SetHpBar(hp, maxHp);

            // 数值行：混合编队以数量最多的兵种为准
            var d = Defs.Unit((UnitType)dominant);
            _sb.Length = 0;
            if (types > 1) _sb.Append("（按 ").Append(d.Name).Append(" 计）");
            _sb.Append("攻击 ").Append(Mathf.RoundToInt(d.Attack * (1f + SimTuning.UnitAttackPerLevel * lvl)))
               .Append("   护甲 ").Append(Mathf.RoundToInt(d.Armor + lvl))
               .Append("   射程 ").Append(d.Range.ToString("0.0"))
               .Append("   攻速 ").Append(d.Cooldown.ToString("0.0")).Append(" 秒")
               .Append("   移速 ").Append(d.Speed.ToString("0.0"));
            _selStats.text = _sb.ToString();

            _sb.Length = 0;
            _sb.Append("人口 ").Append(pop)
               .Append("   状态 ").Append(stateMixed ? "多种" : StateName(state))
               .Append("   选中 ").Append(alive).Append(" 个单位");
            _selNote.text = _sb.ToString();
        }

        private static string ShortUnitName(int k)
        {
            switch ((UnitType)k)
            {
                case UnitType.Peasant: return "农";
                case UnitType.Soldier: return "步";
                case UnitType.Archer: return "弓";
                case UnitType.Spearman: return "枪";
                case UnitType.Cavalry: return "骑";
                default: return "兵";
            }
        }

        private void ShowBuilding(Building b)
        {
            if (b == null) return;
            if (!_selPanel.activeSelf) _selPanel.SetActive(true);

            // 拆除按钮：按建筑 id 做二次确认（3 秒内再点一次才真的拆）
            bool confirming = _demolishConfirmId == b.Id && Time.unscaledTime < _demolishConfirmUntil;
            SetSelDemolish(true, confirming ? "确认\n拆除" : "拆除", true);

            _sb.Length = 0;
            _sb.Append(b.Def.Name).Append("   Lv").Append(b.Level);
            if (!b.Complete) _sb.Append("   建造中 ").Append(Mathf.RoundToInt(b.Progress * 100f)).Append('%');
            _selTitle.text = _sb.ToString();

            SetHpBar(b.Hp, b.MaxHp);

            // 每类建筑只显示最有用的那个数值
            string stats;
            switch (b.Type)
            {
                case BuildingType.Tower:
                    stats = "攻击 " + Mathf.RoundToInt(b.Def.Attack + SimTuning.TowerAttackPerLevel * (b.Level - 1))
                          + "   射程 " + (b.Def.Range + SimTuning.TowerRangePerLevel * (b.Level - 1)).ToString("0.0")
                          + "   视野 " + Defs.VisionOf(b).ToString("0");
                    break;
                case BuildingType.Farm:
                    {
                        // 产粮 = 建筑自身 + 打工农民的加成。口径统一走 World.FarmFoodPerSecond，
// 以前这里和模拟各写一遍公式，改参数时会出现"面板写 0.9、实际产 1.1"。
                        float rate = World.FarmFoodPerSecond(b);
                        int workers = b.FarmWorkers;
                        int over = Mathf.Max(0, workers - Defs.FarmWorkerSlots);
                        stats = "产粮 +" + rate.ToString("0.00") + " / 秒"
                              + "   打工农民 " + workers + " / " + Defs.FarmWorkerSlots;
                        if (over > 0)
                            stats += "（超 " + over + " 人，每人只算一半）";
                        stats += "   视野 " + Defs.VisionOf(b).ToString("0");
                    }
                    break;
                case BuildingType.Castle:
                    stats = "人口上限 +" + b.Def.PopCap
                          + "   产粮 +" + b.Def.FoodRate.ToString("0.00")
                          + " / 秒   视野 " + Defs.VisionOf(b).ToString("0");
                    break;
                case BuildingType.Wall:
                    stats = "只挡路，不攻击   视野 " + Defs.VisionOf(b).ToString("0");
                    break;
                case BuildingType.Warehouse:
                    stats = "农民交货点   采集光环 +" + (Defs.WarehouseGatherBonus * 100f).ToString("0")
                          + "%（" + Defs.WarehouseBonusRadius.ToString("0") + " 米内）";
                    break;
                case BuildingType.Watchtower:
                    stats = "侦察视野 " + Defs.VisionOf(b).ToString("0") + "   不攻击";
                    break;
                default:
                    stats = "可训练 " + (b.Type == BuildingType.Barracks ? "步兵 弓兵 长枪兵 骑兵" : "—")
                          + "   视野 " + Defs.VisionOf(b).ToString("0");
                    break;
            }
            _selStats.text = stats;

            if (!b.Complete)
            {
                _selNote.color = Warn;
                _selNote.text = "施工中 " + Mathf.RoundToInt(b.Progress * 100f)
                                + "%　（" + (DeviceInput.IsTouch ? "选中农民后点它继续施工" : "选中农民右键点它可继续施工") + "）";
                SetSelUpgrade(false, null, false);
                return;
            }

            _selNote.color = InkDim;

            var me = _world.Players[(int)Team.Player];
            int currentLevel = Mathf.Max(b.Level, me.BuildingLevel[(int)b.Type]);
            if (currentLevel >= Defs.MaxBuildingLevel)
            {
                _selNote.text = "已满级";
                SetSelUpgrade(false, null, false);
                return;
            }

            // 2026-12-20：同类建筑升级是文明科技 —— 只付一次科技价，
            // 现有同类（含施工中）和以后新建同类都到下一级。
            int target = currentLevel + 1;
            int wood, stone, count;
            _world.UpgradeAllCost(Team.Player, b.Type, target, out wood, out stone, out count);
            if (count <= 0) { SetSelUpgrade(false, null, false); return; }

            // 452px 的说明框在 15 号字下放不下"升级同类型建筑"的整句；"同类"语义不变，省出的 30px 留给数值。
            _selNote.text = "升级同类建筑 Lv" + target + "（现有 " + count + " 座，后续同享）："
                + UpgradeGain(b.Type);

            // 按钮直接长在面板里：玩家点开建筑就能看到"升级要多少、加了什么"
            SetSelUpgrade(true,
                "升级同类型建筑\n" + wood + "木 " + stone + "石",
                me.Wood >= wood && me.Stone >= stone);
        }

        private void RefreshTexts()
        {
            var p = _world.Players[(int)Team.Player];

            // 资源栏按"金 木 食 石"排；World.Income 的下标是 0金 1木 2石 3食，别搞反
            SetChip(0, p.Gold, _world.Income[0, 0], _world.CapFor(Team.Player, ResType.Gold));
            SetChip(1, p.Wood, _world.Income[0, 1], _world.CapFor(Team.Player, ResType.Wood));
            SetChip(2, p.Food, _world.Income[0, 3], _world.FoodCap(Team.Player));
            SetChip(3, p.Stone, _world.Income[0, 2], _world.CapFor(Team.Player, ResType.Stone));

            if (_resAmount[4] != null)
            {
                string pop = _resLabel[4] + p.Pop + "/" + p.PopCap;
                if (_resAmount[4].text != pop) _resAmount[4].text = pop;
                // 人口满了就变红：这是"该盖房子了"的信号，比等生产按钮变灰更早
                var c = p.Pop >= p.PopCap ? UiTheme.Bad : Ink;
                if (_resAmount[4].color != c) _resAmount[4].color = c;
            }

            if (_clockText != null)
            {
                int total = (int)_world.Time;
                _clockText.text = string.Format("第 {0}:{1:00}", total / 60, total % 60);
            }

            // 和平期倒计时：玩家要求"总得有个倒计时显示在界面上"。
            // `PeaceMinutes` 是参数面板里的自定义项（默认 0 = 没有和平期，那就完全不显示）。
            if (_peaceText != null)
            {
                float left = SimTuning.PeaceMinutes * 60f - _world.Time;
                bool show = left > 0.01f && !_world.GameOver;
                if (_peaceText.gameObject.activeSelf != show) _peaceText.gameObject.SetActive(show);
                if (show)
                {
                    int sec = Mathf.CeilToInt(left);
                    _peaceText.text = string.Format("和平 {0}:{1:00}", sec / 60, sec % 60);
                }
            }

            // 一次遍历同时出玩家各兵种、空闲农民和全图总计；原实现 5 次 CountUnits + 1 次空闲扫描，
            // 大军队时这行 HUD 自己就是可观的调用者。
            int peasants = 0, soldiers = 0, archers = 0, spears = 0, cavalry = 0;
            int idlePeasants = 0, totalUnits = 0, totalArchers = 0, kitingUnits = 0;
            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;
                totalUnits++;
                if (u.Type == UnitType.Archer) totalArchers++;
                if (u.Kiting) kitingUnits++;
                if (u.Team != Team.Player) continue;
                switch (u.Type)
                {
                case UnitType.Peasant:
                    peasants++;
                    if (u.State == UnitState.Idle) idlePeasants++;
                    break;
                case UnitType.Soldier: soldiers++; break;
                case UnitType.Archer: archers++; break;
                case UnitType.Spearman: spears++; break;
                case UnitType.Cavalry: cavalry++; break;
                }
            }

            int barracks = 0, houses = 0, farms = 0, towers = 0, totalBuildings = 0;
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive) continue;
                totalBuildings++;
                if (b.Team != Team.Player) continue;
                switch (b.Type)
                {
                case BuildingType.Barracks: barracks++; break;
                case BuildingType.House: houses++; break;
                case BuildingType.Farm: farms++; break;
                case BuildingType.Tower: towers++; break;
                }
            }

            // 队列里的人数也算进人口：界面上的 人口 要能解释"为什么点不动农民"
            int queued = _world.QueuedPop(Team.Player);

            // 只显示**不为零**的项（玩家要求"为零的先别显示，有了再显示"）。
            // 每个兵种都列，不只是步兵/弓兵 —— 以前长枪兵和骑兵根本没统计，所以永远看不到它们。
            var sb = new System.Text.StringBuilder(160);
            sb.Append(idlePeasants > 0
                ? "<color=" + UiTheme.Hex(UiTheme.Warn) + ">空闲农民 " + idlePeasants + "</color>"
                : "空闲农民 0");
            sb.Append("   人口 ").Append(p.Pop).Append('/').Append(p.PopCap);
            if (queued > 0) sb.Append("（+").Append(queued).Append(" 在队列）");

            AppendCount(sb, "农民", peasants);
            AppendCount(sb, "步兵", soldiers);
            AppendCount(sb, "弓兵", archers);
            AppendCount(sb, "长枪兵", spears);
            AppendCount(sb, "骑兵", cavalry);
            AppendCount(sb, "兵营", barracks);
            AppendCount(sb, "房屋", houses);
            AppendCount(sb, "农场", farms);
            AppendCount(sb, "箭塔", towers);

            if (_infoText.text != sb.ToString()) _infoText.text = sb.ToString();

            // FPS/tick/寻路诊断行默认不显示（设置→性能→显示调试信息）。关闭时连字符串都不拼，
            // 避免为了看不见的字继续付 StringBuilder 和 TMP 网格重建。
            if (GameSettings.ShowDebugInfo)
            {
                var perf = new System.Text.StringBuilder(256);
                if (VisualQualityScaler.Level > 0)
                    perf.Append("画质L").Append(VisualQualityScaler.Level).Append("  ");
                if (SimulationPacing.Dilation < 0.995f)
                {
                    perf.Append("模拟 ×").Append((_speedValue * SimulationPacing.Dilation).ToString("0.00"))
                        .Append("（设定 ×").Append(_speedValue.ToString("0.##")).Append("）  ");
                }
                float hudFps = _fpsWindowValue > 0f ? _fpsWindowValue : 1f / Mathf.Max(0.0001f, Time.smoothDeltaTime);
                perf.Append("FPS(1s) ").Append(hudFps.ToString("0"))
                    .Append("  tick ").Append(_world.LastTickMs.ToString("0.00")).Append(" ms")
                    .Append("  分段 pre ").Append(_world.MsPreMs.ToString("0.0"))
                    .Append(" / 单 ").Append(_world.MsUnits.ToString("0.0"))
                    .Append("（分 ").Append(_world.MsSeparate.ToString("0.0"))
                    .Append(" 路 ").Append(_world.MsPath.ToString("0.0")).Append("）")
                    .Append(" / 余 ").Append(_world.MsOther.ToString("0.0"))
                    .Append(" / AI ").Append(_world.MsAi.ToString("0.0"))
                    .Append("   寻路 请求 ").Append(_world.PathBuildsTick)
                    .Append(" 挡 ").Append(_world.PathBudgetBlockedTick)
                    .Append(" 节点挡 ").Append(_world.PathNodeBlockedTick)
                    .Append(" A* ").Append(_world.PathSearchesTick)
                    .Append(" 展开 ").Append(_world.PathExpandedTick)
                    .Append("   绘制 ").Append(RenderStats.LastInstancedCalls)
                    .Append(" + 单次 ").Append(RenderStats.LastMeshCalls)
                    .Append("（实例 ").Append(RenderStats.LastInstances).Append("）")
                    .Append("   总单位 ").Append(totalUnits)
                    .Append(" 弓 ").Append(totalArchers)
                    .Append(" 风筝 ").Append(kitingUnits)
                    .Append(" 建筑 ").Append(totalBuildings);
                if (_perfText != null && _perfText.text != perf.ToString()) _perfText.text = perf.ToString();
            }

            for (int i = 1; i < 5; i++)
            {
                if (_upgradeButtons.Count <= i - 1) break;
                var ut = (UnitType)i;
                int lvl = p.UnitLevel[i];
                var label = _upgradeButtons[i - 1].Label;
                if (label == null) continue;

                if (lvl >= Defs.MaxUnitLevel)
            label.text = Defs.Unit(ut).Name + " Lv" + (lvl + 1) + "\n<color=" + UiTheme.Hex(UiTheme.Ink) + ">满级</color>";
                else
                    label.text = Defs.Unit(ut).Name + " Lv" + (lvl + 1) + "\n"
                                 + Defs.UnitUpgradeGold(lvl) + " 金";
            }
        }

        /// <summary>状态行的小工具：数量为 0 的项不写进去（玩家要求"为零的先别显示"）。</summary>
        private static void AppendCount(System.Text.StringBuilder sb, string name, int count)
        {
            if (count <= 0) return;
            sb.Append("   ").Append(name).Append(' ').Append(count);
        }

        /// <summary>
        /// 训练进度面板（右下角）。有单位在生产时才出现：
        /// 显示兵种、剩余秒数、进度条和队列，免得点了"农民"之后不知道造没造。
        /// </summary>
        private void BuildTrainingPanel()
        {
            var go = new GameObject("TrainPanel", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_root, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            // 原来在 (-246, 52)：那块区域正好是"重开 / 全军 / 屏幕内 / 文字"那排按钮，
            // 一出兵就把按钮盖住了（无窗口自检量出来的）。挪到小地图正上方，谁都不挡。
            // 训练面板放到右侧按钮列左边，避开长枪兵/骑兵升级按钮。
            // 玩家明确要求：兵营/主城两个生产面板都贴屏幕最右边。
            // 面板从顶部 382 往下展开，升级列从 y≈330 以下开始，不挡；角色不再需要留 180px 边距。
            rt.anchoredPosition = new Vector2(-12f, 382f);
            rt.sizeDelta = new Vector2(304f, 120f);
            _trainPanelRt = rt;

            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = Panel;
            bg.raycastTarget = false;

            _trainTitle = MakeText(go.transform, "", UiTheme.FontBody, TextAnchor.UpperLeft,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(300f, 24f));
            _trainTitle.color = Ink;

            _trainTimeText = MakeText(go.transform, "", 15, TextAnchor.UpperRight,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-44f, -12f), new Vector2(140f, 24f));
            _trainTimeText.color = InkDim;
            MakeButtonTopRight(go.transform, "×", new Vector2(-8f, -8f), new Vector2(26f, 26f),
                () => SetTrainingPanelsHidden(true));

            // 进度条：底板 + 填充（Filled 模式改 fillAmount 就行）
            var barBg = new GameObject("BarBg", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(go.transform, false);
            var brt = barBg.GetComponent<RectTransform>();
            _trainBarBgRt = brt;
            brt.anchorMin = new Vector2(0f, 1f);
            brt.anchorMax = new Vector2(0f, 1f);
            brt.pivot = new Vector2(0f, 1f);
            brt.anchoredPosition = new Vector2(16f, -44f);
            brt.sizeDelta = new Vector2(272f, 12f);
            var bbg = barBg.GetComponent<Image>();
            bbg.sprite = RoundedSprite;
            bbg.type = Image.Type.Sliced;
            bbg.color = UiTheme.A(UiTheme.Ink, 0.16f);
            bbg.raycastTarget = false;

            var fillGo = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(barBg.transform, false);
            var frt = fillGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;

            _trainBarFill = fillGo.GetComponent<Image>();
            _trainBarFill.sprite = RoundedSprite;
            _trainBarFill.type = Image.Type.Filled;
            _trainBarFill.fillMethod = Image.FillMethod.Horizontal;
            _trainBarFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _trainBarFill.color = UiTheme.Ok;
            _trainBarFill.raycastTarget = false;
            _trainBarFill.fillAmount = 0f;

            _trainQueueText = MakeText(go.transform, "", 15, TextAnchor.UpperLeft,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -62f), new Vector2(272f, 22f));
            _trainQueueText.color = InkDim;
            _trainQueueRt = (RectTransform)_trainQueueText.transform;

            // ---- 兵营列表：3 列、可滚动；上限由自定义参数「兵营面板上限」控制 ----
            var listGo = new GameObject("TrainList", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            listGo.transform.SetParent(go.transform, false);
            var listRt = listGo.GetComponent<RectTransform>();
            listRt.anchorMin = new Vector2(0f, 1f);
            listRt.anchorMax = new Vector2(0f, 1f);
            listRt.pivot = new Vector2(0f, 1f);
            listRt.anchoredPosition = new Vector2(16f, -90f);
            listRt.sizeDelta = new Vector2(264f, 25f);
            _trainListRt = listRt;
            var listImg = listGo.GetComponent<Image>();
            listImg.color = Color.clear;
            listImg.raycastTarget = true;

            var rowGo = new GameObject("TrainOthers", typeof(RectTransform));
            rowGo.transform.SetParent(listGo.transform, false);
            var rowRt = rowGo.GetComponent<RectTransform>();
            rowRt.anchorMin = new Vector2(0f, 1f);
            rowRt.anchorMax = new Vector2(0f, 1f);
            rowRt.pivot = new Vector2(0f, 1f);
            rowRt.anchoredPosition = Vector2.zero;
            rowRt.sizeDelta = new Vector2(264f, 25f);
            _trainOthersRow = rowGo;
            _trainListContentRt = rowRt;

            _trainListScroll = listGo.AddComponent<ScrollRect>();
            _trainListScroll.viewport = listRt;
            _trainListScroll.content = rowRt;
            _trainListScroll.horizontal = false;
            _trainListScroll.vertical = true;
            _trainListScroll.movementType = ScrollRect.MovementType.Clamped;
            _trainListScroll.scrollSensitivity = 36f;
            _trainListScroll.inertia = false;

            var barGo = new GameObject("TrainScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            barGo.transform.SetParent(go.transform, false);
            var barRt = (RectTransform)barGo.transform;
            barRt.anchorMin = new Vector2(1f, 1f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(1f, 1f);
            barRt.anchoredPosition = new Vector2(-6f, -90f);
            barRt.sizeDelta = new Vector2(10f, 25f);
            var track = barGo.GetComponent<Image>();
            track.sprite = RoundedSprite;
            track.type = Image.Type.Sliced;
            track.color = UiTheme.ScrollTrack;
            track.raycastTarget = true;

            var slide = new GameObject("Sliding Area", typeof(RectTransform));
            slide.transform.SetParent(barGo.transform, false);
            var slideRt = (RectTransform)slide.transform;
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(2f, 2f);
            slideRt.offsetMax = new Vector2(-2f, -2f);

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(slide.transform, false);
            var handleRt = (RectTransform)handle.transform;
            handleRt.anchorMin = Vector2.zero;
            handleRt.anchorMax = new Vector2(1f, 0.25f);
            handleRt.offsetMin = Vector2.zero;
            handleRt.offsetMax = Vector2.zero;
            var handleImg = handle.GetComponent<Image>();
            handleImg.sprite = RoundedSprite;
            handleImg.type = Image.Type.Sliced;
            handleImg.color = UiTheme.ScrollHandle;

            _trainListBar = barGo.GetComponent<Scrollbar>();
            _trainListBar.direction = Scrollbar.Direction.BottomToTop;
            _trainListBar.handleRect = handleRt;
            _trainListBar.targetGraphic = handleImg;
            _trainListBar.value = 1f;
            _trainListScroll.verticalScrollbar = _trainListBar;
            _trainListScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            _trainListScroll.verticalScrollbarSpacing = 0f;

            int cap = Mathf.Clamp(SimTuning.UiBarracksListCap, 4, 256);
            for (int i = 0; i < cap; i++)
            {
                var chip = new GameObject("Other" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                chip.transform.SetParent(rowGo.transform, false);

                var crt = chip.GetComponent<RectTransform>();
                crt.anchorMin = new Vector2(0f, 1f);
                crt.anchorMax = new Vector2(0f, 1f);
                crt.pivot = new Vector2(0f, 1f);
                crt.anchoredPosition = new Vector2((i % 2) * 132f, -(i / 2) * 25f);
                crt.sizeDelta = new Vector2(126f, 22f);

                var cimg = chip.GetComponent<Image>();
                cimg.sprite = RoundedSprite;
                cimg.type = Image.Type.Sliced;
                cimg.color = UiTheme.PaperDeep;
                cimg.raycastTarget = true;

                var btn = chip.GetComponent<Button>();
                UiTheme.StyleButton(btn);
                btn.targetGraphic = cimg;
                int slot = i;
                btn.onClick.AddListener(() => OnTrainOtherClicked(slot));

                // 一个物体只能有一个 Graphic：底板是 Image，文字必须是子物体（这个坑踩过）
                var label = MakeText(chip.transform, "", 15, TextAnchor.MiddleCenter,
                    Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                label.color = Ink;
                label.raycastTarget = false;

                _trainOtherButtons.Add(btn);
                _trainOtherLabels.Add(label);
                _trainOtherCacheId.Add(-1);
                _trainOtherCacheCount.Add(-1);
                _trainOtherCacheHead.Add(-2);
                _trainOtherCacheOrdinal.Add(-1);
                _trainOtherCacheText.Add(string.Empty);
                chip.SetActive(false);
            }

            go.SetActive(false);
            _trainPanel = go;
            // 2026-12-27：原来贴在顶部 (-20,-76)，收起后正好盖住「部队升级」标题。
            // 挪到右侧升级按钮列（最后一行底边约 -392）下面，仍贴屏幕右边，不挡标题。
            var toggleLabel = MakeButtonTopRight(_root, "训练面板", new Vector2(-16f, -400f),
                new Vector2(150f, 28f), () => SetTrainingPanelsHidden(false));
            _trainToggle = toggleLabel.transform.parent.gameObject;
            _trainToggle.name = "TrainToggle";
            _trainToggle.SetActive(false);
            BuildCastleTrainPanel();
        }

        /// <summary>
        /// 主城农民训练面板：和兵营面板分开，避免主城造农民时军事训练进度被挤走。
        /// 只显示主城队列；没有主城队列时隐藏，不占 HUD 空间。
        /// </summary>
        private void BuildCastleTrainPanel()
        {
            var go = new GameObject("CastleTrainPanel", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_root, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-12f, 262f);
            rt.sizeDelta = new Vector2(304f, 112f);

            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = Panel;
            bg.raycastTarget = false;

            var title = MakeText(go.transform, "", UiTheme.FontBody, TextAnchor.UpperLeft,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(280f, 24f));
            title.color = Ink;
            var time = MakeText(go.transform, "", 15, TextAnchor.UpperRight,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-44f, -12f), new Vector2(140f, 24f));
            time.color = InkDim;
            MakeButtonTopRight(go.transform, "×", new Vector2(-8f, -8f), new Vector2(26f, 26f),
                () => SetTrainingPanelsHidden(true));

            var barBg = new GameObject("BarBg", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(go.transform, false);
            var brt = barBg.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0f, 0f);
            brt.anchorMax = new Vector2(0f, 0f);
            brt.pivot = new Vector2(0f, 0f);
            brt.anchoredPosition = new Vector2(16f, 48f);
            brt.sizeDelta = new Vector2(272f, 14f);
            var bbg = barBg.GetComponent<Image>();
            bbg.sprite = RoundedSprite;
            bbg.type = Image.Type.Sliced;
            bbg.color = UiTheme.A(UiTheme.Ink, 0.16f);
            bbg.raycastTarget = false;
            var fillGo = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(barBg.transform, false);
            var frt = fillGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fill = fillGo.GetComponent<Image>();
            fill.sprite = RoundedSprite;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.color = UiTheme.Ok;
            fill.raycastTarget = false;
            fill.fillAmount = 0f;

            var queue = MakeText(go.transform, "", 15, TextAnchor.LowerLeft,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 14f), new Vector2(272f, 24f));
            queue.color = InkDim;

            _castleTrainPanel = go;
            _castleTrainTitle = title;
            _castleTrainTime = time;
            _castleTrainQueue = queue;
            _castleTrainBar = fill;
            go.SetActive(false);
        }

        /// <summary>找正在生产的兵营（不含主城农民队列）：优先选中的那个兵营，否则取第一个有队列的兵营。</summary>
        private Building FindProducingBuilding()
        {
            int selId = _selection != null ? _selection.SelectedBuildingId : -1;
            Building fallback = null;
            var list = _world.BuildingsOf(Team.Player, BuildingType.Barracks);
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (!b.Alive) continue;
                if (b.Queue.Count == 0) continue;
                if (b.Id == selId) return b;
                if (fallback == null) fallback = b;
            }
            return fallback;
        }

        private Building FindCastleTraining()
        {
            int selId = _selection != null ? _selection.SelectedBuildingId : -1;
            Building fallback = null;
            var list = _world.BuildingsOf(Team.Player, BuildingType.Castle);
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (!b.Alive) continue;
                if (b.Queue.Count == 0) continue;
                if (b.Id == selId) return b;
                if (fallback == null) fallback = b;
            }
            return fallback;
        }

        private void UpdateTrainingPanel()
        {
            if (_trainPanel == null) return;

            if (_trainHidden)
            {
                if (_trainPanel.activeSelf) _trainPanel.SetActive(false);
                if (_castleTrainPanel != null && _castleTrainPanel.activeSelf) _castleTrainPanel.SetActive(false);
                if (_trainToggle != null && !_trainToggle.activeSelf) _trainToggle.SetActive(true);
                return;
            }
            if (_trainToggle != null && _trainToggle.activeSelf) _trainToggle.SetActive(false);

            // 主城农民队列单独一块，不再和兵营抢同一块面板。
            var castle = FindCastleTraining();
            bool showCastle = castle != null && castle.Complete;
            if (_castleTrainPanel != null && _castleTrainPanel.activeSelf != showCastle)
                _castleTrainPanel.SetActive(showCastle);
            if (showCastle)
            {
                var ct = castle.Queue[0];
                float ctotal = World.TrainSeconds(castle);
                float cprog = World.TrainProgress(castle);
                int cHead = (int)ct;
                if (_castleTitleCache == null || _castleTitleHead != cHead)
                {
                    _castleTitleHead = cHead;
                    _castleTitleCache = "主城训练：" + Defs.Unit(ct).Name;
                    _trainTextBuilds++;
                }
                _castleTrainTitle.text = _castleTitleCache;

                int cTimer10 = Tenths(castle.QueueTimer);
                int cTotal10 = Tenths(ctotal);
                if (_castleTimeCache == null || _castleTimeTenths != cTimer10 || _castleTimeTotalTenths != cTotal10)
                {
                    _castleTimeTenths = cTimer10;
                    _castleTimeTotalTenths = cTotal10;
                    _castleTimeCache = castle.QueueTimer.ToString("0.0") + " / " + ctotal.ToString("0.0") + " 秒";
                    _trainTextBuilds++;
                }
                _castleTrainTime.text = _castleTimeCache;
                _castleTrainBar.fillAmount = cprog;

                int cCap = Defs.QueueCapacity;
                if (_castleQueueCache == null || _castleQueueCount != castle.Queue.Count || _castleQueueCapacity != cCap)
                {
                    _castleQueueCount = castle.Queue.Count;
                    _castleQueueCapacity = cCap;
                    _castleQueueCache = "主城队列 " + castle.Queue.Count + "/" + cCap;
                    _trainTextBuilds++;
                }
                _castleTrainQueue.text = _castleQueueCache;
            }

            var b = FindProducingBuilding();
            bool show = b != null && b.Complete;
            if (_trainPanel.activeSelf != show) _trainPanel.SetActive(show);
            if (!show) return;

            var type = b.Queue[0];
            float total = World.TrainSeconds(b);
            float progress = World.TrainProgress(b);

            int head = (int)type;
            int ordinal = BarracksOrdinal(b);
            if (_trainTitleCache == null || _trainTitleId != b.Id || _trainTitleHead != head
                || _trainTitleOrdinal != ordinal)
            {
                _trainTitleId = b.Id;
                _trainTitleHead = head;
                _trainTitleOrdinal = ordinal;
                _trainTitleCache = "兵营训练：" + Defs.Unit(type).Name + "（"
                                   + (ordinal > 0 ? "兵营" + ordinal : BuildingShortName(b)) + "）";
                _trainTextBuilds++;
            }
            _trainTitle.text = _trainTitleCache;

            int timer10 = Tenths(b.QueueTimer);
            int total10 = Tenths(total);
            if (_trainTimeCache == null || _trainTimeTenths != timer10 || _trainTimeTotalTenths != total10)
            {
                _trainTimeTenths = timer10;
                _trainTimeTotalTenths = total10;
                _trainTimeCache = b.QueueTimer.ToString("0.0") + " / " + total.ToString("0.0") + " 秒";
                _trainTextBuilds++;
            }
            _trainTimeText.text = _trainTimeCache;
            _trainBarFill.fillAmount = progress;

            // 队列：**始终**写总数。以前只有一个在造时走 else 分支写"队列：无"，
            // 结果点了"农民"（队列里就 1 个）反而显示无，玩家以为没排上。
            int cap = Defs.QueueCapacity;
            if (_trainQueueCapacity != cap || _trainQueueCacheId != b.Id || !QueueSameAsCache(b.Queue))
            {
                _trainQueueCapacity = cap;
                _trainQueueCacheId = b.Id;
                _trainQueueCache.Clear();
                for (int i = 0; i < b.Queue.Count; i++) _trainQueueCache.Add(b.Queue[i]);

                var q = _trainQueueSb;
                q.Clear();
                q.Append("队列 ");
                q.Append(b.Queue.Count).Append('/').Append(cap);
                if (b.Queue.Count > 1)
                {
                    var counts = _trainQueueCounts;
                    System.Array.Clear(counts, 0, counts.Length);
                    for (int i = 1; i < b.Queue.Count; i++) counts[(int)b.Queue[i]]++;

                    q.Append("（后面 ");
                    bool first = true;
                    for (int k = 0; k < counts.Length; k++)
                    {
                        if (counts[k] <= 0) continue;
                        if (!first) q.Append("   ");
                        q.Append(Defs.Unit((UnitType)k).Name).Append(" ×").Append(counts[k]);
                        first = false;
                    }
                    q.Append("）");
                }
                else
                {
                    q.Append("　后面没有排队的");
                }
                _trainQueueText.text = q.ToString();
                _trainTextBuilds++;
            }

            UpdateTrainOthers(b.Id);
        }

        /// <summary>隐藏/恢复训练面板（玩家要求：面板可以隐藏）。</summary>
        public bool TrainingPanelsHidden { get { return _trainHidden; } }

        public void SetTrainingPanelsHidden(bool hidden)
        {
            _trainHidden = hidden;
            if (hidden)
            {
                if (_trainPanel != null && _trainPanel.activeSelf) _trainPanel.SetActive(false);
                if (_castleTrainPanel != null && _castleTrainPanel.activeSelf) _castleTrainPanel.SetActive(false);
                if (_trainToggle != null && !_trainToggle.activeSelf) _trainToggle.SetActive(true);
            }
            else
            {
                if (_trainToggle != null && _trainToggle.activeSelf) _trainToggle.SetActive(false);
                UpdateTrainingPanel();
            }
        }

        /// <summary>
        /// 点"其他生产"里的某一条：切到那座建筑，主面板随之换成它。
        /// </summary>
        private void OnTrainOtherClicked(int slot)
        {
            if (slot < 0 || slot >= _trainOtherIds.Count) return;
            if (_selection != null) _selection.SelectBuilding(_trainOtherIds[slot]);
        }

        /// <summary>换局/自检时替换选择系统（正常流程由 Init 传进来）。</summary>
        public void SetSelection(SelectionSystem sel)
        {
            _selection = sel;
        }

        /// <summary>
        /// 把"除主面板以外还在造东西的建筑"铺成小按钮。
        ///
        /// 主面板一次只能显示一座建筑（谁在造、造到几秒），所以主城一开始造农民，
        /// 兵营里的士兵就从面板上消失了 —— 玩家会以为没排上。这里把其余的列出来。
        /// </summary>
        private void UpdateTrainOthers(int primaryId)
        {
            if (_trainOthersRow == null) return;

            _trainOtherIds.Clear();
            int shown = 0;

            var barracks = _world.BuildingsOf(Team.Player, BuildingType.Barracks);
            for (int i = 0; i < barracks.Count && shown < _trainOtherButtons.Count; i++)
            {
                var b = barracks[i];
                if (!b.Alive || !b.Complete) continue;
                if (b.Id == primaryId) continue;

                _trainOtherIds.Add(b.Id);

                var chip = _trainOtherButtons[shown].gameObject;
                if (!chip.activeSelf) chip.SetActive(true);

                var t = _trainOtherLabels[shown];
                int qcount = b.Queue.Count;
                int qhead = qcount > 0 ? (int)b.Queue[0] : -1;
                int qord = BarracksOrdinal(b);
                if (_trainOtherCacheId[shown] != b.Id || _trainOtherCacheCount[shown] != qcount
                    || _trainOtherCacheHead[shown] != qhead || _trainOtherCacheOrdinal[shown] != qord)
                {
                    string qname = qord > 0 ? "兵营" + qord : BuildingShortName(b);
                    _trainOtherCacheId[shown] = b.Id;
                    _trainOtherCacheCount[shown] = qcount;
                    _trainOtherCacheHead[shown] = qhead;
                    _trainOtherCacheOrdinal[shown] = qord;
                    _trainOtherCacheText[shown] = qcount > 0
                        ? qname + " " + Defs.Unit(b.Queue[0]).Name + "×" + qcount
                        : qname + " 空闲";
                    _trainTextBuilds++;
                }
                t.text = _trainOtherCacheText[shown];

                shown++;
            }

            for (int i = shown; i < _trainOtherButtons.Count; i++)
            {
                var chip = _trainOtherButtons[i].gameObject;
                if (chip.activeSelf) chip.SetActive(false);
            }

            bool any = shown > 0;
            if (_trainOthersRow.activeSelf != any) _trainOthersRow.SetActive(any);

            int rows = (shown + 1) / 2;
            if (_trainListLastRows != rows)
            {
                _trainListLastRows = rows;
                int visibleRows = any ? Mathf.Clamp(rows, 1, 6) : 0;
                float listH = visibleRows * 25f;
                if (_trainListRt != null)
                {
                    _trainListRt.sizeDelta = new Vector2(264f, Mathf.Max(1f, listH));
                    if (_trainListRt.gameObject.activeSelf != any) _trainListRt.gameObject.SetActive(any);
                }
                if (_trainListBar != null)
                    ((RectTransform)_trainListBar.transform).sizeDelta = new Vector2(10f, Mathf.Max(1f, listH));
                if (_trainListContentRt != null)
                    _trainListContentRt.sizeDelta = new Vector2(264f, Mathf.Max(1, rows) * 25f);
                if (_trainPanelRt != null)
                    _trainPanelRt.sizeDelta = new Vector2(304f, 90f + listH + 10f);
                if (_trainListScroll != null) _trainListScroll.verticalNormalizedPosition = 1f;
            }
        }

        /// <summary>面板上的建筑简称：主城 / 兵营1 / 兵营2 …（不用 ①②，字体子集里可能没这两个字形）。</summary>
        private string BuildingShortName(Building b)
        {
            if (b.Type == BuildingType.Castle) return "主城";

            if (b.Type == BuildingType.Barracks)
            {
                int n = BarracksOrdinal(b);
                return n > 0 ? "兵营" + n : "兵营";
            }

            return string.IsNullOrEmpty(b.Def.Name) ? "建筑" : b.Def.Name;
        }

        /// <summary>0.326：兵营在存活兵营列表里的 1 起始序号；标题缓存用它判断“兵营 N”有没有变。</summary>
        private int BarracksOrdinal(Building b)
        {
            if (b == null || b.Type != BuildingType.Barracks) return 0;
            var list = _world.BuildingsOf(Team.Player, BuildingType.Barracks);
            int n = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var x = list[i];
                if (!x.Alive) continue;
                n++;
                if (x.Id == b.Id) return n;
            }
            return 0;
        }

        private static int Tenths(float value)
        {
            return Mathf.RoundToInt(value * 10f);
        }

        private bool QueueSameAsCache(List<UnitType> queue)
        {
            if (_trainQueueCache.Count != queue.Count) return false;
            for (int i = 0; i < queue.Count; i++)
                if (_trainQueueCache[i] != queue[i]) return false;
            return true;
        }

        // ---------------- AI 情报面板 ----------------
        // 视觉实现搬到了 AiInfoPanel.cs（徽章 / 进度条 / 分栏 / 占比条），这里只留开关。

        public bool AiPanelOpen { get { return _aiInfo != null && _aiInfo.IsOpen; } }

        public void ToggleAiPanel()
        {
            if (_aiInfo == null) return;
            SetAiPanel(!_aiInfo.IsOpen);
        }

        public void SetAiPanel(bool open)
        {
            if (_aiInfo != null) _aiInfo.SetOpen(open);

            // 按钮跟着亮/暗，让人知道现在是不是开着的
            if (_aiToggleBtn != null)
            {
                var img = _aiToggleBtn.GetComponent<Image>();
                if (img != null)
                    img.color = open ? UiTheme.Tinted(UiTheme.Accent, 0.40f) : UiTheme.PaperDeep;
                // 字跟着底色走：纸底用墨，染过的纸也用墨（两种都是浅底）
                var t = _aiToggleBtn.GetComponentInChildren<TextMeshProUGUI>(true);
                if (t != null) t.color = UiTheme.Ink;
            }
        }

        // ---------------- 触摸命令卡（Android） ----------------

        private const int TouchActNone = 0;
        private const int TouchActTrain = 1;
        private const int TouchActUpgradeUnit = 2;
        private const int TouchActPlace = 3;
        private const int TouchActSelectArmy = 4;
        private const int TouchActSelectOnScreen = 5;
        private const int TouchActSelectPeasants = 6;
        private const int TouchActAttackAll = 7;
        private const int TouchActSustain = 8;
        private const int TouchActRetreat = 9;
        private const int TouchActSellFood = 10;
        private const int TouchActSellWood = 11;
        private const int TouchActUpgradeBuilding = 12;
        private const int TouchActDemolish = 13;
        private const int TouchActCancelSelection = 14;
        private const int TouchActCancelPlace = 15;
        private const int TouchActBoxSelect = 16;

        private static readonly UnitType[] TouchUpgradeUnits =
        {
            UnitType.Soldier, UnitType.Archer, UnitType.Spearman, UnitType.Cavalry,
        };
        private static readonly BuildingType[] TouchBuildings =
        {
            BuildingType.Barracks, BuildingType.House, BuildingType.Farm, BuildingType.Tower,
            BuildingType.Watchtower, BuildingType.Warehouse, BuildingType.Wall,
        };

        private string _touchHeader;
        private readonly int[] _touchKind = new int[TouchSlots];
        private readonly int[] _touchArg = new int[TouchSlots];

        private void BuildTouchCommandCard()
        {
            var go = new GameObject("TouchCommandCard", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_root, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            // 展开时卡片在常驻「命令」按钮上方，两者不重叠；无选中时卡片默认收起，只留按钮。
            rt.anchoredPosition = new Vector2(-18f, 124f);
            rt.sizeDelta = new Vector2(592f, 362f);
            var img = go.GetComponent<Image>();
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = UiTheme.PaperA(0.94f);
            img.raycastTarget = true;   // 卡片空白处也吃掉触摸，避免误下指令
            _touchCard = rt;

            _touchContextLabel = MakeText(go.transform, "命令", 22, TextAnchor.MiddleLeft,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -6f), new Vector2(568f, 30f));
            _touchContextLabel.color = UiTheme.SectionHeading;
            _touchContextLabel.fontStyle = FontStyles.Bold;
            _touchContextLabel.enableAutoSizing = true;
            _touchContextLabel.fontSizeMin = 14f;
            _touchContextLabel.fontSizeMax = 22f;

            for (int i = 0; i < TouchSlots; i++)
            {
                int col = i % TouchCols, row = i / TouchCols;
                var bgo = new GameObject("TouchBtn." + i, typeof(RectTransform), typeof(Image), typeof(Button));
                bgo.transform.SetParent(go.transform, false);
                var brt = (RectTransform)bgo.transform;
                brt.anchorMin = new Vector2(0f, 1f);
                brt.anchorMax = new Vector2(0f, 1f);
                brt.pivot = new Vector2(0f, 1f);
                brt.anchoredPosition = new Vector2(10f + col * 116f, -48f - row * 104f);
                brt.sizeDelta = new Vector2(108f, 96f);
                var bimg = bgo.GetComponent<Image>();
                bimg.sprite = RoundedSprite;
                bimg.type = Image.Type.Sliced;
                bimg.color = UiTheme.PaperDeep;
                bimg.raycastTarget = true;
                var btn = bgo.GetComponent<Button>();
                btn.targetGraphic = bimg;
                UiTheme.StyleButton(btn);
                var label = MakeLabel(bgo.transform, "", 20, TextAnchor.MiddleCenter);
                label.enableWordWrapping = true;
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.enableAutoSizing = true;
                label.fontSizeMin = 14f;
                label.fontSizeMax = 20f;
                label.lineSpacing = -8f;
                int idx = i;
                btn.onClick.AddListener(() => InvokeTouchSlot(idx));
                _touchButtons.Add(btn);
                _touchLabels.Add(label);
                bgo.SetActive(false);
            }

            // 常驻展开按钮：不管有没有选中单位都在右下角。0.321 及以前无选中时虽然也有 13 个按钮，
            // 但玩家反馈"不选单位右下角就没有面板"（实际是卡片太大、无选中时不容易注意到/想收起）。
            // 现在默认收起，只留这个 168×96 的「命令 展开」；点开后是无选中的常用命令卡（框选/全军进攻/撤退…）。
            var tgo = new GameObject("TouchCardToggle", typeof(RectTransform), typeof(Image), typeof(Button));
            tgo.transform.SetParent(_root, false);
            var trt = (RectTransform)tgo.transform;
            trt.anchorMin = new Vector2(1f, 0f);
            trt.anchorMax = new Vector2(1f, 0f);
            trt.pivot = new Vector2(1f, 0f);
            trt.anchoredPosition = new Vector2(-18f, 18f);
            trt.sizeDelta = new Vector2(168f, 96f);
            var timg = tgo.GetComponent<Image>();
            timg.sprite = RoundedSprite;
            timg.type = Image.Type.Sliced;
            timg.color = UiTheme.PaperDeep;
            timg.raycastTarget = true;
            var tbtn = tgo.GetComponent<Button>();
            tbtn.targetGraphic = timg;
            UiTheme.StyleButton(tbtn);
            tbtn.onClick.AddListener(ToggleTouchCard);
            _touchCardToggle = trt;
            _touchCardToggleBtn = tbtn;
            _touchCardToggleLabel = MakeLabel(tgo.transform, "命令 展开", 24, TextAnchor.MiddleCenter);
            _touchCardToggleLabel.enableAutoSizing = true;
            _touchCardToggleLabel.fontSizeMin = 18f;
            _touchCardToggleLabel.fontSizeMax = 24f;
            _touchCardToggleLabel.raycastTarget = false;
        }

        /// <summary>
        /// 手机对战镜头按钮（0.323）：左下小地图上方 2×2——左转/右转/俯视+/俯视-。
        /// 触摸没有 Q/E/PageUp/PageDown；按钮始终贴在小地图上方（UpdateTouchCameraPadLayout）。
        /// </summary>
        private void BuildTouchCameraPad()
        {
            var pad = new GameObject("TouchCameraPad", typeof(RectTransform), typeof(Image));
            pad.transform.SetParent(_root, false);
            var rt = (RectTransform)pad.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(18f, 240f);
            rt.sizeDelta = new Vector2(208f, 192f);
            var img = pad.GetComponent<Image>();
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = UiTheme.PaperA(0.90f);
            img.raycastTarget = true;
            _touchCamPad = rt;

            string[] labels = { "左转", "右转", "俯视+", "俯视-" };
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                var t = MakeButton(pad.transform, labels[i],
                    new Vector2((i % 2) * 108f, (i / 2) * 100f), new Vector2(100f, 92f), () =>
                    {
                        if (idx == 0) { if (OnRotateLeft != null) OnRotateLeft(); }
                        else if (idx == 1) { if (OnRotateRight != null) OnRotateRight(); }
                        else if (idx == 2) { if (OnTiltUp != null) OnTiltUp(); }
                        else { if (OnTiltDown != null) OnTiltDown(); }
                    });
                t.transform.parent.name = "Cam." + labels[i];
                t.fontSize = 22f;
                t.enableAutoSizing = true;
                t.fontSizeMin = 16f;
                t.fontSizeMax = 22f;
            }
            UpdateTouchCameraPadLayout();
        }

        /// <summary>小地图按界面大小补偿后外框会变高/变矮；镜头按钮始终贴在小地图上方 10 单位。</summary>
        private void UpdateTouchCameraPadLayout()
        {
            if (_touchCamPad == null) return;
            float y = 18f + Minimap.TouchFrameSizeForUiScale(GameSettings.UiScale) + 10f;
            var p = _touchCamPad.anchoredPosition;
            if (Mathf.Abs(p.y - y) > 0.01f) _touchCamPad.anchoredPosition = new Vector2(18f, y);
        }

        /// <summary>桌面命令条/升级栏/键位提示在手机上全部隐藏；选中面板挪到左上并放大。</summary>
        private void ApplyTouchLayout()
        {
            if (_cmdBar != null) _cmdBar.SetActive(false);
            for (int i = 0; i < _cmdRow1.Count; i++) if (_cmdRow1[i] != null) _cmdRow1[i].SetActive(false);
            for (int i = 0; i < _cmdRow2.Count; i++) if (_cmdRow2[i] != null) _cmdRow2[i].SetActive(false);
            HideToggleButton(_row1Toggle);
            HideToggleButton(_row2Toggle);
            if (_upgradeHeaderRt != null) _upgradeHeaderRt.gameObject.SetActive(false);
            if (_upgradeHintRt != null) _upgradeHintRt.gameObject.SetActive(false);
            for (int i = 0; i < _upgradeButtons.Count; i++)
                if (_upgradeButtons[i].Button != null) _upgradeButtons[i].Button.gameObject.SetActive(false);
            var rule = _root.Find("UpgradeRule");
            if (rule != null) rule.gameObject.SetActive(false);
            if (_hintText != null) _hintText.gameObject.SetActive(false);

            // 2026-12-31：触摸 HUD 也保留顶栏下面两行状态字（空闲农民/人口/兵种 + FPS 调试行）。
            // 以前这里把三块全 SetActive(false)，用户既看不到空闲农民，也看不到 FPS。
            if (_infoText != null)
            {
                _infoText.gameObject.SetActive(true);
                _infoText.fontSize = 20f;
                _infoText.enableAutoSizing = true;
                _infoText.fontSizeMin = 16f;
                _infoText.fontSizeMax = 20f;
                _infoText.rectTransform.anchoredPosition = new Vector2(14f, -(_topBarH + 4f));
                _infoText.rectTransform.sizeDelta = new Vector2(1568f, 28f);
            }
            if (_perfText != null)
            {
                _perfText.fontSize = 15f;
                _perfText.enableAutoSizing = true;
                _perfText.fontSizeMin = 11f;
                _perfText.fontSizeMax = 15f;
                _perfText.rectTransform.anchoredPosition = new Vector2(14f, -(_topBarH + 32f));
                _perfText.rectTransform.sizeDelta = new Vector2(1568f, 24f);
            }
            if (_statusBackRt != null) _statusBackRt.gameObject.SetActive(true);

            if (_selPanel != null)
            {
                var rt = (RectTransform)_selPanel.transform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(18f, -(StatusHeight + _topBarH + 8f));
                rt.localScale = Vector3.one * 1.15f;
                var img = _selPanel.GetComponent<Image>();
                if (img != null) img.raycastTarget = true;
            }

            // 桌面的两块训练进度面板（304×120 起、右侧上下叠放）会撞上命令卡，手机上改为隐藏，
            // 队列摘要并进命令卡标题行（见 TouchQueueSummary）。
            _trainHidden = true;
            if (_trainPanel != null) _trainPanel.SetActive(false);
            if (_castleTrainPanel != null) _castleTrainPanel.SetActive(false);
            if (_trainToggle != null) { _trainToggle.SetActive(false); _trainToggle = null; }

            if (_placeHint != null)
            {
                _placeHint.rectTransform.anchoredPosition = new Vector2(0f, 70f);
                _placeHint.rectTransform.sizeDelta = new Vector2(1000f, 36f);
                _placeHint.fontSize = 22f;
                _placeHint.text = "点地图放置 · 按住拖动调整位置 · 右下角「取消放置」退出";
            }
            if (_placeHintBg != null)
            {
                _placeHintBg.rectTransform.anchoredPosition = new Vector2(0f, 70f);
                _placeHintBg.rectTransform.sizeDelta = new Vector2(1020f, 44f);
            }

            if (_toastText != null) _toastText.rectTransform.anchoredPosition = new Vector2(0f, 160f);
            if (_toastBg != null) _toastBg.rectTransform.anchoredPosition = new Vector2(0f, 160f);
            UpdateTouchCameraPadLayout();
        }

        private static void HideToggleButton(TextMeshProUGUI label)
        {
            if (label == null) return;
            var btn = label.GetComponentInParent<Button>();
            if (btn != null) btn.gameObject.SetActive(false);
        }

        private int TouchModeNow()
        {
            if (_selection == null || _world == null) return 0;
            if (_selection.IsPlacing) return 1;
            int bid = _selection.SelectedBuildingId;
            if (bid >= 0)
            {
                var b = _world.GetEntity(bid) as Building;
                if (b != null && b.Alive) return 2;
            }
            _selection.CountSelectedUnits(_touchCounts);
            int army = _touchCounts[1] + _touchCounts[2] + _touchCounts[3] + _touchCounts[4];
            if (army > 0) return 3;
            if (_touchCounts[0] > 0) return 4;
            return 0;
        }

        private string TouchSignature(int mode)
        {
            var p = _world.Players[(int)Team.Player];
            var sb = new StringBuilder(48);
            sb.Append(mode);
            if (mode == 2 && _selection != null)
            {
                var b = _world.GetEntity(_selection.SelectedBuildingId) as Building;
                if (b != null)
                {
                    sb.Append(':').Append((int)b.Type).Append(b.Complete ? 'c' : 'i').Append(b.Level)
                      .Append('/').Append(p.BuildingLevel[(int)b.Type]);
                }
            }
            for (int i = 1; i <= 4; i++) sb.Append('|').Append(p.UnitLevel[i]);
            sb.Append('|').Append(_world.IsAllAttackSustained(Team.Player) ? 1 : 0);
            sb.Append('|').Append(_selection != null && _selection.BoxSelectArmed ? 1 : 0);
            return sb.ToString();
        }

        /// <summary>每 0.1 秒（HUD 刷新节拍）更新命令卡：构造变了重建按钮，资源变了只改可点状态。</summary>
        private void UpdateTouchCard()
        {
            if (!_touchHud || _touchCard == null || _world == null || _selection == null) return;
            int mode = TouchModeNow();
            // 0.322：默认收起，只留常驻「命令 展开」按钮。开始选中/放置（0→非0）时自动展开，
            // 保留"选中单位就出现对应命令"的旧体验；玩家手动收起后，同一选中状态不再强制弹出。
            // 放置模式必须保持展开，否则找不到「取消放置」。
            if (mode == 1) _touchCardExpanded = true;
            else if (mode != 0 && _touchLastMode == 0) _touchCardExpanded = true;
            _touchLastMode = mode;
            ApplyTouchCardVisibility();

            string sig = TouchSignature(mode);
            if (sig != _touchSig)
            {
                _touchSig = sig;
                RebuildTouchCard(mode);
            }
            _touchHeader = TouchHeader(mode);
            if (_touchContextLabel != null)
            {
                string q = TouchQueueSummary();
                string baseHeader = _selection != null && _selection.BoxSelectArmed
                    ? "框选中：在世界拖出选区（再点「框选」取消）"
                    : _touchHeader;
                string header = q.Length > 0 ? baseHeader + "   " + q : baseHeader;
                if (_touchContextLabel.text != header) _touchContextLabel.text = header;
            }
            for (int i = 0; i < TouchSlots; i++)
            {
                if (_touchKind[i] == TouchActNone) continue;
                bool on = TouchSlotEnabled(i);
                var b = _touchButtons[i];
                if (b != null && b.interactable != on) b.interactable = on;
            }
        }

        private void ToggleTouchCard()
        {
            _touchCardExpanded = !_touchCardExpanded;
            ApplyTouchCardVisibility();
            _refresh = 0f;
        }

        private void ApplyTouchCardVisibility()
        {
            bool show = _touchCardExpanded || _touchLastMode == 1;
            if (_touchCard != null && _touchCard.gameObject.activeSelf != show)
                _touchCard.gameObject.SetActive(show);
            if (_touchCardToggleLabel != null)
            {
                string want = show ? "命令 收起" : "命令 展开";
                if (_touchCardToggleLabel.text != want) _touchCardToggleLabel.text = want;
            }
        }

        private string TouchHeader(int mode)
        {
            switch (mode)
            {
                case 1: return "放置 · " + Defs.Building(_selection.PlacingType).Name;
                case 2:
                    if (_selection.SelectedBuildingId >= 0)
                    {
                        var b = _world.GetEntity(_selection.SelectedBuildingId) as Building;
                        if (b != null) return "已选建筑 · " + b.Def.Name + " Lv" + b.Level
                                             + (b.Complete ? "" : " 施工中");
                    }
                    return "已选建筑";
                case 3: return "已选部队 · " + _selection.SelectedCount + " 个";
                case 4: return "已选农民 · " + _selection.SelectedCount + " 个";
                default: return "命令 · 无选中";
            }
        }

        /// <summary>训练队列摘要（手机上替代两块训练进度面板）：主城 农民×2  兵营 步兵×1。</summary>
        private string TouchQueueSummary()
        {
            var sb = new StringBuilder(48);
            if (_world == null) return "";
            var castles = _world.BuildingsOf(Team.Player, BuildingType.Castle);
            for (int i = 0; i < castles.Count; i++)
            {
                var b = castles[i];
                if (!b.Alive || !b.Complete || b.Queue.Count == 0) continue;
                if (sb.Length > 0) sb.Append("  ");
                sb.Append("主城 ").Append(Defs.Unit(b.Queue[0]).Name).Append('×').Append(b.Queue.Count);
            }
            var barracks = _world.BuildingsOf(Team.Player, BuildingType.Barracks);
            for (int i = 0; i < barracks.Count; i++)
            {
                var b = barracks[i];
                if (!b.Alive || !b.Complete || b.Queue.Count == 0) continue;
                if (sb.Length > 0) sb.Append("  ");
                sb.Append("兵营 ").Append(Defs.Unit(b.Queue[0]).Name).Append('×').Append(b.Queue.Count);
            }
            return sb.ToString();
        }

        private void SetTouchSlot(int slot, string label, int kind, int arg)
        {
            if (slot < 0 || slot >= TouchSlots) return;
            _touchKind[slot] = kind;
            _touchArg[slot] = arg;
            var t = _touchLabels[slot];
            if (t != null && t.text != label) t.text = label;
        }

        private void RebuildTouchCard(int mode)
        {
            for (int i = 0; i < TouchSlots; i++)
            {
                _touchKind[i] = TouchActNone;
                _touchArg[i] = 0;
            }
            var p = _world.Players[(int)Team.Player];

            if (mode == 1)
            {
                SetTouchSlot(0, "取消放置", TouchActCancelPlace, 0);
            }
            else if (mode == 2)
            {
                var b = _selection.SelectedBuildingId >= 0
                    ? _world.GetEntity(_selection.SelectedBuildingId) as Building : null;
                if (b != null)
                {
                    int slot = 0;
                    if (b.Complete && b.Type == BuildingType.Barracks)
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            var ut = (UnitType)(i + 1);
                            SetTouchSlot(slot++, Defs.Unit(ut).Name + "\n" + UnitPrice(ut),
                                TouchActTrain, (int)ut);
                        }
                    }
                    else if (b.Complete && b.Type == BuildingType.Castle)
                    {
                        SetTouchSlot(slot++, Defs.Unit(UnitType.Peasant).Name + "\n" + UnitPrice(UnitType.Peasant),
                            TouchActTrain, (int)UnitType.Peasant);
                    }

                    string up = "升级建筑";
                    if (!b.Complete) up += "\n施工中";
                    else
                    {
                        int cur = Mathf.Max(b.Level, p.BuildingLevel[(int)b.Type]);
                        if (cur >= Defs.MaxBuildingLevel) up += "\n已满级";
                        else
                        {
                            int wood, stone, count;
                            _world.UpgradeAllCost(Team.Player, b.Type, cur + 1, out wood, out stone, out count);
                            up += count > 0 ? "\n" + wood + "木 " + stone + "石" : "\n已满级";
                        }
                    }
                    SetTouchSlot(slot++, up, TouchActUpgradeBuilding, 0);
                    SetTouchSlot(slot++, "拆除", TouchActDemolish, 0);
                    SetTouchSlot(slot++, "取消选择", TouchActCancelSelection, 0);
                    SetTouchSlot(slot++, BoxTouchLabel(), TouchActBoxSelect, 0);
                }
            }
            else if (mode == 3)
            {
                for (int i = 0; i < 4; i++)
                {
                    var ut = TouchUpgradeUnits[i];
                    SetTouchSlot(i, TouchUpgradeLabel(ut, p.UnitLevel[(int)ut]),
                        TouchActUpgradeUnit, (int)ut);
                }
                SetTouchSlot(4, "全军\n选作战兵", TouchActSelectArmy, 0);
                SetTouchSlot(5, "屏幕内\n选兵", TouchActSelectOnScreen, 0);
                SetTouchSlot(6, BoxTouchLabel(), TouchActBoxSelect, 0);
                SetTouchSlot(7, "全军进攻", TouchActAttackAll, 0);
                SetTouchSlot(8, _world.IsAllAttackSustained(Team.Player) ? "停止续攻" : "持续进攻",
                    TouchActSustain, 0);
                SetTouchSlot(9, "全军撤退", TouchActRetreat, 0);
                SetTouchSlot(10, "取消选择", TouchActCancelSelection, 0);
                SetTouchSlot(11, "卖粮\n100→40金", TouchActSellFood, 0);
                SetTouchSlot(12, "卖木\n100→40金", TouchActSellWood, 0);
            }
            else if (mode == 4)
            {
                for (int i = 0; i < TouchBuildings.Length; i++)
                {
                    var bt = TouchBuildings[i];
                    SetTouchSlot(i, Defs.Building(bt).Name + "\n" + BuildingPrice(bt),
                        TouchActPlace, (int)bt);
                }
                SetTouchSlot(7, BoxTouchLabel(), TouchActBoxSelect, 0);
                SetTouchSlot(8, "取消选择", TouchActCancelSelection, 0);
                SetTouchSlot(9, "卖粮\n100→40金", TouchActSellFood, 0);
                SetTouchSlot(10, "卖木\n100→40金", TouchActSellWood, 0);
                SetTouchSlot(11, "全军\n选作战兵", TouchActSelectArmy, 0);
            }
            else
            {
                SetTouchSlot(0, "全军\n选作战兵", TouchActSelectArmy, 0);
                SetTouchSlot(1, "屏幕内\n选兵", TouchActSelectOnScreen, 0);
                SetTouchSlot(2, "农民\n选所有农民", TouchActSelectPeasants, 0);
                SetTouchSlot(3, BoxTouchLabel(), TouchActBoxSelect, 0);
                SetTouchSlot(4, "全军进攻", TouchActAttackAll, 0);
                SetTouchSlot(5, _world.IsAllAttackSustained(Team.Player) ? "停止续攻" : "持续进攻",
                    TouchActSustain, 0);
                SetTouchSlot(6, "全军撤退", TouchActRetreat, 0);
                for (int i = 0; i < 4; i++)
                {
                    var ut = TouchUpgradeUnits[i];
                    SetTouchSlot(7 + i, TouchUpgradeLabel(ut, p.UnitLevel[(int)ut]),
                        TouchActUpgradeUnit, (int)ut);
                }
                SetTouchSlot(11, "卖粮\n100→40金", TouchActSellFood, 0);
                SetTouchSlot(12, "卖木\n100→40金", TouchActSellWood, 0);
            }

            for (int i = 0; i < TouchSlots; i++)
            {
                var go = _touchButtons[i] != null ? _touchButtons[i].gameObject : null;
                if (go == null) continue;
                bool show = _touchKind[i] != TouchActNone;
                if (go.activeSelf != show) go.SetActive(show);
            }
        }

        private static string TouchUpgradeLabel(UnitType t, int lvl)
        {
            if (lvl >= Defs.MaxUnitLevel) return Defs.Unit(t).Name + "\n满级";
            return Defs.Unit(t).Name + " Lv" + (lvl + 1) + "\n" + Defs.UnitUpgradeGold(lvl) + " 金";
        }

        private bool TouchSlotEnabled(int slot)
        {
            if (_world == null || _selection == null) return false;
            var p = _world.Players[(int)Team.Player];
            int kind = _touchKind[slot];
            int arg = _touchArg[slot];

            switch (kind)
            {
                case TouchActTrain:
                {
                    var ut = (UnitType)arg;
                    bool producer = ut == UnitType.Peasant
                        ? _world.NearestBuilding(Team.Player, BuildingType.Castle, 0f, 0f) != null
                        : _world.NearestBuilding(Team.Player, BuildingType.Barracks, 0f, 0f) != null;
                    return producer && _world.CanAfford(Team.Player, ut) && _world.HasPopRoom(Team.Player, ut);
                }
                case TouchActUpgradeUnit:
                {
                    int lvl = p.UnitLevel[arg];
                    return lvl < Defs.MaxUnitLevel && p.Gold >= Defs.UnitUpgradeGold(lvl);
                }
                case TouchActPlace:
                    return _world.CanAffordBuilding(Team.Player, (BuildingType)arg);
                case TouchActAttackAll:
                case TouchActRetreat:
                {
                    int army = 0;
                    for (int i = 1; i < 5; i++) army += _world.CountUnits(Team.Player, (UnitType)i);
                    return army > 0;
                }
                case TouchActSustain:
                {
                    int army = 0;
                    for (int i = 1; i < 5; i++) army += _world.CountUnits(Team.Player, (UnitType)i);
                    return army > 0 || _world.IsAllAttackSustained(Team.Player);
                }
                case TouchActSellFood: return p.Food >= 100;
                case TouchActSellWood: return p.Wood >= 100;
                case TouchActUpgradeBuilding:
                {
                    var b = _selection.SelectedBuildingId >= 0
                        ? _world.GetEntity(_selection.SelectedBuildingId) as Building : null;
                    if (b == null || !b.Complete) return false;
                    int cur = Mathf.Max(b.Level, p.BuildingLevel[(int)b.Type]);
                    if (cur >= Defs.MaxBuildingLevel) return false;
                    int wood, stone, count;
                    _world.UpgradeAllCost(Team.Player, b.Type, cur + 1, out wood, out stone, out count);
                    return count > 0 && p.Wood >= wood && p.Stone >= stone;
                }
                case TouchActDemolish:
                {
                    var b = _selection.SelectedBuildingId >= 0
                        ? _world.GetEntity(_selection.SelectedBuildingId) as Building : null;
                    return b != null && b.Alive;
                }
                default:
                    return true;
            }
        }

        private void InvokeTouchSlot(int slot)
        {
            if (slot < 0 || slot >= TouchSlots) return;
            int kind = _touchKind[slot];
            int arg = _touchArg[slot];
            if (kind != TouchActBoxSelect && _selection != null)
                _selection.DisarmTouchBoxSelect();
            switch (kind)
            {
                case TouchActTrain:
                    if (_onTrainCb != null) _onTrainCb((UnitType)arg);
                    break;
                case TouchActUpgradeUnit:
                    if (_onUpgradeUnitCb != null) _onUpgradeUnitCb((UnitType)arg);
                    break;
                case TouchActPlace:
                    if (_onPlaceCb != null) _onPlaceCb((BuildingType)arg);
                    break;
                case TouchActSelectArmy:
                    if (OnSelectArmy != null) OnSelectArmy();
                    break;
                case TouchActSelectOnScreen:
                    if (OnSelectOnScreen != null) OnSelectOnScreen();
                    break;
                case TouchActSelectPeasants:
                    if (_selection != null) _selection.SelectPeasants(false);
                    break;
                case TouchActAttackAll:
                    if (OnAllAttack != null) OnAllAttack();
                    break;
                case TouchActSustain:
                    if (OnAllAttackSustained != null) OnAllAttackSustained();
                    break;
                case TouchActRetreat:
                    if (OnAllRetreat != null) OnAllRetreat();
                    break;
                case TouchActSellFood:
                    if (OnSellFood != null) OnSellFood();
                    break;
                case TouchActSellWood:
                    if (OnSellWood != null) OnSellWood();
                    break;
                case TouchActUpgradeBuilding:
                    if (_onUpgradeBuilding != null) _onUpgradeBuilding();
                    break;
                case TouchActDemolish:
                    OnDemolishClicked();
                    break;
                case TouchActCancelSelection:
                    if (_selection != null) _selection.ClearSelection();
                    break;
                case TouchActCancelPlace:
                    if (_selection != null) _selection.CancelPlacement();
                    break;
                case TouchActBoxSelect:
                    if (_selection != null) _selection.ToggleTouchBoxSelect();
                    break;
            }

            // 下一条指令/进入放置：下一帧就刷新卡片，不等 0.1 秒节拍
            _touchSig = "";
            _refresh = 0f;
        }

        private string BoxTouchLabel()
        {
            return _selection != null && _selection.BoxSelectArmed ? "框选\n拖动中…" : "框选\n拖动手选";
        }

        // ---------------- 构建小工具 ----------------

        private TextMeshProUGUI MakeTopButton(Transform parent, string label, Vector2 pos, Vector2 size, Action onClick)
        {
            var go = new GameObject("Top." + Sanitize(label), typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            StylePanel(go.GetComponent<Image>());
            StyleButton(go.GetComponent<Button>(), go.GetComponent<Image>(), onClick);

            return MakeLabel(go.transform, label, 17, TextAnchor.MiddleCenter);
        }

        private TextMeshProUGUI MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, Action onClick)
        {
            var go = new GameObject("Btn." + Sanitize(label), typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            StylePanel(go.GetComponent<Image>());
            StyleButton(go.GetComponent<Button>(), go.GetComponent<Image>(), onClick);

            return MakeLabel(go.transform, label, 17, TextAnchor.MiddleCenter);
        }

        /// <summary>窄一些的按钮，用来放"全军 / 屏幕内 / 文字"这类快捷操作。</summary>
        private TextMeshProUGUI MakeSmallButton(Transform parent, string label, Vector2 pos, Vector2 size, Action onClick)
        {
            var go = new GameObject("Sm." + Sanitize(label), typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            StylePanel(go.GetComponent<Image>());
            StyleButton(go.GetComponent<Button>(), go.GetComponent<Image>(), onClick);

            return MakeLabel(go.transform, label, 15, TextAnchor.MiddleCenter);
        }

        private TextMeshProUGUI MakeButtonTopRight(Transform parent, string label, Vector2 pos, Vector2 size, Action onClick)
        {
            var go = new GameObject("Btn." + Sanitize(label), typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            StylePanel(go.GetComponent<Image>());
            StyleButton(go.GetComponent<Button>(), go.GetComponent<Image>(), onClick);

            return MakeLabel(go.transform, label, 17, TextAnchor.MiddleCenter);
        }

        private void StylePanel(Image img)
        {
            img.sprite = RoundedSprite;
            img.type = Image.Type.Sliced;
            // 按钮比底板深一档：同一个纸色会让按钮"融进"命令条，看不出哪里能点
            img.color = UiTheme.PaperDeep;
            img.raycastTarget = true;   // 按钮必须能被射线命中
        }

        private void StyleButton(Button btn, Image img, Action onClick)
        {
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);

            // 这里必须真的挂上回调：按钮看着正常、按下也有反馈，
            // 但监听列表是空的时候，表现就是"点了完全没反应"。
            if (onClick != null) btn.onClick.AddListener(() => onClick());
        }

        private TextMeshProUGUI MakeLabel(Transform parent, string label, int size, TextAnchor anchor)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.text = label;
            t.alignment = UiFont.Align(anchor);
            t.color = Ink;
            t.richText = true;
            t.raycastTarget = false;   // 文字不能吃掉按钮的点击

            var shadow = go.GetComponent<Shadow>();
            UiTheme.StyleSoftTextShadow(shadow);

            return t;
        }

        private TextMeshProUGUI MakeText(Transform parent, string content, int size, TextAnchor anchor,
                              Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(anchorMin.x, anchorMax.y);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;

            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = UiFont.Asset;
            text.fontSize = size;
            text.text = content;
            text.alignment = UiFont.Align(anchor);
            text.color = Ink;
            text.richText = true;
            text.enableWordWrapping = false; text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;

            var shadow = go.GetComponent<Shadow>();
            // 2026-12-29：压在地形上的状态行/提示/胜负大字也改落在浅纸浮层上，统一用淡暖影。
            UiTheme.StyleSoftTextShadow(shadow);

            return text;
        }

        // ---------------- 自动化测试用 ----------------

        /// <summary>某个"训练按钮"在屏幕上的位置，用来做点击命中测试。</summary>
        public bool TryGetTrainButtonScreenPos(UnitType type, out Vector2 screenPos)
        {
            if (_touchHud)
            {
                // 触摸模式隐藏了桌面训练行；教程在手机上整体关闭，不再给点击命中用。
                screenPos = Vector2.zero;
                return false;
            }
            for (int i = 0; i < _trainButtons.Count; i++)
            {
                if (_trainButtons[i].Unit != type) continue;
                var rt = _trainButtons[i].Button.transform as RectTransform;
                if (rt == null) break;
                screenPos = RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(rt.rect.center));
                return true;
            }
            screenPos = Vector2.zero;
            return false;
        }

        // ---------------- 圆角九宫格贴图 ----------------

        private static Sprite _rounded;

        /// <summary>
        /// 圆角九宫格贴图。警报横幅、参数面板等其它 UI 组件都复用它，保证圆角一致。
        ///
        /// 优先用**资源**：`Assets/Resources/UI/rounded.png`（九宫格 border 14，由
        /// `IronCrown.EditorTools.UiSpriteBuilder` 生成）。有资源才能被 Prefab 引用、被美术替换。
        /// 资源不在（比如刚 clone 下来还没跑生成器）时，退回原来的运行时画图，界面不变。
        /// </summary>
        public static Sprite RoundedSprite
        {
            get
            {
                if (_rounded != null) return _rounded;

                _rounded = Resources.Load<Sprite>("UI/rounded");
                if (_rounded != null) return _rounded;

                const int size = 48;
                const int radius = 14;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.name = "IronCrown.Rounded";
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;

                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float d = RoundedDistance(x, y, size, radius);
                        float a = Mathf.Clamp01(0.5f - d);   // 1 像素软边，九宫格拉伸后也不出锯齿
                        tex.SetPixel(x, y, UiTheme.A(Color.white, a));
                    }
                }
                tex.Apply();

                _rounded = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
                    100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
                _rounded.name = "IronCrown.Rounded";
                return _rounded;
            }
        }

        /// <summary>到圆角矩形边界的近似有符号距离（内侧为负）。</summary>
        private static float RoundedDistance(int x, int y, int size, int radius)
        {
            float fx = x + 0.5f;
            float fy = y + 0.5f;
            float cx = Mathf.Clamp(fx, radius, size - radius);
            float cy = Mathf.Clamp(fy, radius, size - radius);
            float dx = fx - cx;
            float dy = fy - cy;
            return Mathf.Sqrt(dx * dx + dy * dy) - radius;
        }
    }
}
