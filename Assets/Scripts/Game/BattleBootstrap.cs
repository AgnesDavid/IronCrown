using System.Collections.Generic;
using IronCrown.Sim;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 把 Sim.World 接进 Unity：搭地图、跑 20 Hz 逻辑、实例化渲染、画 HUD。
    /// 打开任意场景按 Play 就自动出现（RuntimeInitializeOnLoadMethod）。
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class BattleBootstrap : MonoBehaviour
    {
        /// <summary>设置/参数/倍速输入/启动页占住 UI 时，其它 MonoBehaviour 的输入要停。</summary>
        public static bool InputLocked { get; private set; }
        [Header("规则")]
        public int mapSize = 96;
        public float tickHz = 20f;

        [Header("渲染")]
        public bool useInstancing = true;

        private World _world;
        private SelectionSystem _selection;
        private WorldOverlay _overlay;
        private HudUI _hud;
        private UnitLabels _labels;
        private FogOfWar _fog;
        private SfxManager _sfx;
        private MusicPlayer _music;
        private EndPanel _end;
        private bool _endShown;
        /// <summary>地图编辑器是不是从主菜单点进来的（退出时回主菜单，而不是掉进对战）。</summary>
        private bool _editorFromMenu;
        private ParticleFx _fx;
        private Camera _cam;
        private CameraRig _rig;
        private Minimap _minimap;
        private AlertSystem _alert;
        private TouchController _touch;
        private ArrowFx _arrows;
        private SplashScreen _splash;
        private SettingsPanel _settings;
        private MapEditor _editor;
        private TuningPanel _tuning;
        private bool _waitingForStart;
        private Material _ghostMat;
        private MaterialPropertyBlock _ghostBlock;
        private float _acc;

        // ---------------- 录像 ----------------

        /// <summary>回放中（非 null）：推进的是 ReplayRunner，玩家指令一律不生效。</summary>
        private ReplayRunner _replay;
        private ReplayPanel _replays;
        private MusicLibraryPanel _musicLibrary;
        private ReplayBanner _replayBanner;
        private Tutorial _tutorial;

        /// <summary>这一局的开局参数，打完存录像时用（存的是"怎么开的局"，不是结束时才补）。</summary>
        private ReplayHeader _matchHeader;

        /// <summary>这一局已经存过录像了（结算面板只弹一次，这里也只要存一次）。</summary>
        private bool _replaySaved;
        private float _editorExitConfirmUntil;
        private float _memLogTimer = 30f;

        /// <summary>玩家自己按的暂停。面板打开造成的暂停不算在这里，否则关面板会把手动暂停一起吃掉。</summary>
        private bool _pauseManual;
        /// <summary>上一次写到暂停按钮上的状态（避免每帧改文字）。</summary>
        private bool _pauseShown;

        /// <summary>设置 / 参数 / 地图编辑器开着时，模拟必须停。</summary>
        private bool ModalOpen
        {
            get
            {
                return (_settings != null && _settings.IsOpen)
                    || (_tuning != null && _tuning.IsOpen)
                    || (_hud != null && _hud.SpeedEditorOpen)
                    || (_editor != null && _editor.IsOpen);
            }
        }

        /// <summary>真正的暂停 = 手动暂停 或 面板开着。所有判断"要不要推进模拟"的地方都用它。</summary>
        private bool Paused { get { return _pauseManual || ModalOpen; } }

        /// <summary>
        /// 迷雾关掉时，"剔除看不见的敌人"这一步必须整个停掉。
        /// 以前只把迷雾网格藏了（`FogOfWar.SetVisible(false)`），实体的可见性剔除照旧在跑 ——
        /// 于是玩家关掉迷雾之后，地形和资源看得见，敌方建筑/单位一个都不显示（2026-12-04 反馈）。
        /// </summary>
        private static bool FogOff { get { return !GameSettings.Fog; } }

        private float _speed = 1f;

        private Mesh _cubeMesh;
        private Mesh _capsuleMesh;
        private Mesh _cylinderMesh;
        private Mesh _sphereMesh;
        private MeshLibrary _meshLib;
        private ShapeSet _shapes;
        private GameObject _terrainGo;
        private GameObject _toolTerrainGo;
        private TerrainData _toolTerrainData;
        private TerrainLayer _toolTerrainLayer;
        private TerrainLayer _toolTerrainLayerGrass;
        private Material _toolTerrainMat;

        /// <summary>
        /// 地形网格与 18 个材质：**跨重建复用**。
        ///
        /// 2026-12-12 玩家报"地图编辑器画着画着内存吃到 14 GB、然后未响应"。
        /// 根因就在这里：老代码每次重建 `new Mesh()` + 18 个 `new Material()`，
        /// 只 `Destroy(_terrainGo)` 那个 GameObject —— **Mesh 和 Material 是原生对象，
        /// 不跟着 GameObject 一起释放**。编辑器每 0.15 秒重建一次，128×128 的图一次约 2.8 MB，
        /// 也就是每秒漏 ~19 MB，十几分钟就能吃到十几 GB。
        /// 现在网格只建一次，之后 `Clear()` + 重填；材质建一次后一直用；渲染器也复用。
        /// </summary>
        private Mesh _terrainMesh;
        private Material[] _terrainMats;

        /// <summary>地形重建次数：每 50 次往日志里写一行内存，用来肉眼确认"画地图不再涨内存"。</summary>
        private static int _terrainRebuilds;

        // ---------------- 批次布局 ----------------
        //
        // 布局表在 <see cref="RenderBatchLayout"/> 里（放在那边是为了让编辑器自检能验算下标）。
        // 一个批次 = 一次 DrawMeshInstanced，所以"精细档"多出来的只是十几个 draw call，
        // 不是"每个单位一个 draw call"：200 个单位时两档都是几十次绘制。
        private const int BatchCount = RenderBatchLayout.Count;
        private const int BatchCapacity = RenderBatchLayout.Capacity;

        /// <summary>
        /// 阵营组：0 = 玩家自己（蓝）、1 = 队友（青）、2 = 敌方（红）。
        /// 多人对战按**联盟**分，不按玩家分 —— 2v2 里队友不能画成敌人。
        /// </summary>
        private int SideGroup(Team team)
        {
            int side = SideOf(team);
            if (side == 0) return (int)team == 0 ? 0 : 1;
            return side == 1 ? 2 : 3;
        }

        private static int UnitSlot(int side, bool selected, UnitType type)
        {
            return RenderBatchLayout.UnitSlot(side, selected, type);
        }

        private static int UnitBodyBatch(int slot) { return RenderBatchLayout.UnitBodySlot(slot); }
        private static int UnitPartBatch(int slot) { return RenderBatchLayout.UnitPartSlot(slot); }
        private static int EquipBatch(UnitType t) { return RenderBatchLayout.EquipSlot(t); }
        private static int BuildingBodyBatch(int side, BuildingType t) { return RenderBatchLayout.BuildingBodySlot(side, t); }
        private static int BuildingPartBatch(int side, BuildingType t) { return RenderBatchLayout.BuildingPartSlot(side, t); }
        private const int BatchGold = RenderBatchLayout.Gold;
        private const int BatchWood = RenderBatchLayout.Wood;
        private const int BatchStone = RenderBatchLayout.Stone;
        private const int BatchGrass = RenderBatchLayout.Grass;
        private const int BatchGrassCapacity = RenderBatchLayout.GrassCapacity;

        /// <summary>青草丛：交叉的两片带 alpha 的四边形，一个批次画完。</summary>
        private Mesh _grassMesh;
        private Material _grassMat;

        /// <summary>
        /// 槽位属于哪一边（0 = 蓝方/玩家这边，1 = 红方）。多人对战靠联盟表分色，
        /// 没有世界（启动早期）时退回"0 号蓝、其余红"。
        /// </summary>
        private int SideOf(Team team)
        {
            if (_world == null) return (int)team == 0 ? 0 : 1;
            int i = (int)team;
            return i >= 0 && i < Teams.MaxSlots ? _world.Alliance[i] : 1;
        }

        /// <summary>兵种的明度系数：农民最亮（一眼就能在人堆里找到），骑兵最暗（体积大，不需要再抢眼）。</summary>
        private static readonly float[] TypeBrightness = { 1.45f, 1.00f, 1.18f, 0.92f, 0.78f };

        /// <summary>兵种体型系数：高、宽。</summary>
        private static readonly float[] TypeHeight = { 0.66f, 1.00f, 1.00f, 1.12f, 0.90f };
        private static readonly float[] TypeWidth = { 0.80f, 1.00f, 0.82f, 0.76f, 1.30f };

        private Material[] _materials;
        private Mesh[] _batchMeshes;
        private Matrix4x4[][] _batches;
        private Matrix4x4[] _instChunk;
        private int[] _batchCount;
        /// <summary>距离 LOD：近景高清的阴影代理单独一批，不能和远景批次混在一次 draw 里。</summary>
        private Matrix4x4[][] _nearBatches;
        private int[] _nearBatchCount;
        private bool _writeNear;

        private static bool _booted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBoot()
        {
            if (_booted) return;
            _booted = true;
            if (FindObjectOfType<BattleBootstrap>() != null) return;
            var go = new GameObject("IronCrown.Battle");
            go.AddComponent<BattleBootstrap>();
        }

        private void Start()
        {
            // Android：触摸是唯一输入。关掉鼠标模拟，否则手指抬起会被旧的 GetMouseButton 逻辑
            // 当成左键点击（框选/点选/右键下令全乱）；世界触摸统一由 TouchController 处理。
            if (DeviceInput.IsTouch)
            {
                Input.simulateMouseWithTouches = false;
                Input.multiTouchEnabled = true;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }
            _drawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _setPassRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _batchesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Total Batches Count");
            _verticesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
            if (!_drawCallsRecorder.Valid)
                Debug.LogWarning("[Profiler] Draw Calls Count 计数器不可用；BatchAudit 将没有总绘制调用数");
            // 先画一块占位画面，把重活挪到下一帧之后。
            //
            // 为什么必须这样：Unity 要等 Start 返回才 present 第一帧，而世界/批次/地形加起来
            // 是几百毫秒的同步工作 —— 玩家看到的就是"窗口出来了，但黑着不动一秒"
            // （2026-12-10 第二次复测；音乐合成早已挪走，仍然黑，因为真正的大头在这里）。
            BuildStartupPlaceholder();
            StartCoroutine(StartupRoutine());
        }

        /// <summary>
        /// 启动流程**分帧**跑：占位画面先出去，然后一段一段地建，每段之间 yield 一帧，
        /// 并把"正在做什么"写到占位画面上。
        ///
        /// 为什么（2026-12-11 第三次启动优化）：原来 BuildWorld 一口气 1183 ms，
        /// 占位画面虽然挡住了黑屏，但整帧被卡死 —— "载入中…" 一动不动，玩家以为卡死了；
        /// 日志里也只有一个总数，看不出该优化哪一块。拆开之后进度文字会走，
        /// 每一段的花费单独打出来，再优化就有数可依。
        /// </summary>
        private System.Collections.IEnumerator StartupRoutine()
        {
            yield return null;   // 让占位画面先 present 出去

            var sw = System.Diagnostics.Stopwatch.StartNew();
            long mark = sw.ElapsedMilliseconds;

            // 0. 设置与参数先读盘：后面每一步都按玩家上次选的值来，省掉"先按默认建一遍、再重建"
            SetStartupStatus("读取设置", 0.05f);
            LoadSettingsForStartup();
            PerformanceProfile.ApplyStartupVisuals();
            PerformanceProfile.LogCurrent("启动");
            CustomMaps.ImportLegacy();   // 老版本的单文件地图搬进 1 号槽位，别让玩家的图丢了
            yield return null;

            SetStartupStatus("放置相机与灯光", 0.10f);
            SetupCameraAndLight();
            long tCam = sw.ElapsedMilliseconds;
            yield return null;

            SetStartupStatus("生成地图", 0.25f);
            BuildWorldCore();
            long tWorld = sw.ElapsedMilliseconds;
            yield return null;

            SetStartupStatus("准备模型与地形", 0.45f);
            BuildAssets();
            long tArt = sw.ElapsedMilliseconds;
            BuildTerrainMesh();
            long tTerrain = sw.ElapsedMilliseconds;
            yield return null;

            SetStartupStatus("构建界面", 0.70f);
            BuildHudSystems();
            long tHud = sw.ElapsedMilliseconds;
            yield return null;

            SetStartupStatus("初始化系统", 0.85f);
            BuildGameSystems();
            long tSys = sw.ElapsedMilliseconds;
            yield return null;

            SetStartupStatus("准备菜单", 0.97f);
            BuildMenus();
            long tMenu = sw.ElapsedMilliseconds;

            DestroyStartupPlaceholder();
            _startupDone = true;

            Debug.Log(string.Format(
                "[启动] 相机 {0} ms，世界 {1} ms，模型 {2} ms，地形 {3} ms，界面 {4} ms，系统 {5} ms，菜单 {6} ms，合计 {7} ms（地图 {8}）",
                tCam - mark, tWorld - tCam, tArt - tWorld, tTerrain - tArt, tHud - tTerrain,
                tSys - tHud, tMenu - tSys, tMenu - mark,
                _world != null ? _world.Map.Size + "×" + _world.Map.Size : "无"));

            yield return null;
            MaybeStartShotCapture();
        }

        /// <summary>
        /// 启动时的读取顺序，单独抽出来让 StartupCheck 能回归：
        /// 先读可调参数（内部会 ResetDefaults），再读玩家的持久设置。
        /// 反过来会让「自动列阵」这类映射到 SimTuning 的设置每次启动都被重置。
        /// </summary>
        public static void LoadSettingsForStartup()
        {
            Tunables.Load();
            GameSettings.Load();
            // 正文字体开关是纯界面项；必须赶在建任何 UI 之前设好，后面 UiFont.Asset 才能取对字体。
            UiFont.SetClearBody(GameSettings.ClearBodyFont);
            SimTuning.AutoGatherIdlePeasants = GameSettings.AutoGatherIdlePeasants;
            PerformanceProfile.ApplyCommandLine(System.Environment.GetCommandLineArgs());
            VisualQualityScaler.Enabled = PerformanceProfile.CliVisualScaler >= 0
                ? PerformanceProfile.CliVisualScaler != 0
                : GameSettings.AutoVisualQuality;
            World.PathReuseEnabled = PerformanceProfile.CliPathReuse >= 0
                ? PerformanceProfile.CliPathReuse != 0
                : GameSettings.PathReuse;
            PerformanceProfile.ApplyRuntime();
        }

        /// <summary>
        /// 离开回放时把 Sim 参数换回玩家自己的设置。
        ///
        /// ReplayRunner.Create 会按录像头还原 SimTuning（否则回放的经济/战斗参数不对），
        /// 但全局 SimTuning 是共用的；以前退出回放不恢复，下一局会沿用录像那套参数。
        /// 这里从 PlayerPrefs 重新读 36 项，再从 GameSettings 同步不在参数面板里的
        /// AutoFormation，保证"看录像"不会改掉玩家的下一局设置。
        /// </summary>
        public static void RestorePlayerTuning()
        {
            bool frozen = Tunables.FreezeSim;
            Tunables.FreezeSim = false;
            Tunables.Load();
            SimTuning.AutoFormation = GameSettings.AutoFormation;
            SimTuning.KiteMode = Mathf.Clamp(GameSettings.KiteMode, 0, 2);
            SimTuning.AutoGatherIdlePeasants = GameSettings.AutoGatherIdlePeasants;
            PerformanceProfile.ApplyRulesToSim();
            Tunables.FreezeSim = frozen;
        }

        /// <summary>启动期间 Update 一律不跑：世界建了一半时渲染/推进都会读到空批次。</summary>
        private bool _startupDone;

        /// <summary>更新占位画面上的进度文字（占了 5 个字段，比"一直显示载入中"好判断）。</summary>
        private void SetStartupStatus(string what, float percent)
        {
            if (_startupText == null) return;
            _startupText.text = string.Format("载入中…  {0}  {1}%", what, Mathf.RoundToInt(percent * 100f));
        }

        /// <summary>启动占位：纯色底 + 一行字，几十毫秒就能建好，专门用来吃掉落黑的那一帧。</summary>
        private void BuildStartupPlaceholder()
        {
            var go = new GameObject("StartupPlaceholder", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 480;          // 压住一切，等真启动页（100）出来再销毁
            HudUI.ConfigureScaler(go.AddComponent<CanvasScaler>());
            go.AddComponent<GraphicRaycaster>();

            var bg = new GameObject("Bg", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(go.transform, false);
            var rt = bg.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = bg.GetComponent<Image>();
            img.color = UiTheme.LoadingBg;
            img.raycastTarget = true;

            var textGo = new GameObject("Loading", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0.5f, 0.5f);
            trt.anchorMax = new Vector2(0.5f, 0.5f);
            trt.anchoredPosition = new Vector2(0f, -40f);
            trt.sizeDelta = new Vector2(600f, 40f);
            var t = textGo.AddComponent<TMPro.TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = 20;
            t.alignment = TMPro.TextAlignmentOptions.Center;
            t.color = UiTheme.LoadingText;
            t.text = "载入中…";
            t.raycastTarget = false;
            _startupText = t;

            _startupPlaceholder = go;
        }

        private void DestroyStartupPlaceholder()
        {
            if (_startupPlaceholder != null) Destroy(_startupPlaceholder);
            _startupPlaceholder = null;
        }

        /// <summary>
        /// 自动化用：命令行带 `-shot 路径 [-shotdelay 秒]` 时，等几秒截一张图再退出。
        /// 带 `-autostart` 时跳过启动页直接开一局（用来验证"点开始游戏"这条路，而不是只截启动页）。
        /// 不带参数时完全不影响正常游戏。
        /// </summary>
        private void MaybeStartShotCapture()
        {
            var args = System.Environment.GetCommandLineArgs();
            string path = null;
            float delay = 6f;
            bool autostart = false;
            string replayPath = null;
            float labelTestAt = -1f;
            float labelCamZoom = -1f;
            float replayPerfAt = -1f;
            float livePerfAt = -1f;
            float diagPerfAt = -1f;
            float diagPerfAt2 = -1f;
            float measuredSeconds = -1f;
            int measuredWindows = -1;
            int labelRounds = -1;
            string shotPanel = null;
            int shotTab = -1;

            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "-autostart") autostart = true;
                else if (i + 1 < args.Length && args[i] == "-shot") path = args[i + 1];
                else if (i + 1 < args.Length && args[i] == "-shotdelay") float.TryParse(args[i + 1], out delay);
                else if (i + 1 < args.Length && args[i] == "-replay") replayPath = args[i + 1];
                else if (i + 1 < args.Length && args[i] == "-labeltest")
                    float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out labelTestAt);
                else if (i + 1 < args.Length && args[i] == "-labelcam")
                    float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out labelCamZoom);
                else if (i + 1 < args.Length && args[i] == "-replayperf")
                    float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out replayPerfAt);
                else if (i + 1 < args.Length && args[i] == "-diagperf")
                    float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out diagPerfAt);
                else if (i + 1 < args.Length && args[i] == "-diagperf2")
                    float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out diagPerfAt2);
                else if (i + 1 < args.Length && args[i] == "-liveperf")
                    float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out livePerfAt);
                else if (i + 1 < args.Length && args[i] == "-measuresec")
                    float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out measuredSeconds);
                else if (i + 1 < args.Length && args[i] == "-measurewindows")
                    int.TryParse(args[i + 1], out measuredWindows);
                else if (i + 1 < args.Length && args[i] == "-labelrounds")
                    int.TryParse(args[i + 1], out labelRounds);
                else if (i + 1 < args.Length && args[i] == "-shotpanel") shotPanel = args[i + 1];
                else if (i + 1 < args.Length && args[i] == "-shottab") int.TryParse(args[i + 1], out shotTab);
            }

            if (measuredSeconds >= 0.5f) _measureSeconds = measuredSeconds;
            if (measuredWindows > 0) _measureWindows = measuredWindows;
            if (labelRounds > 0) _labelRounds = labelRounds;

            if (!string.IsNullOrEmpty(replayPath))
            {
                PlayReplay(replayPath);
                if (diagPerfAt > 0f) StartCoroutine(DiagPerfRoutine(diagPerfAt, diagPerfAt2));
                else if (labelTestAt > 0f) StartCoroutine(LabelTestRoutine(labelTestAt, labelCamZoom));
                else if (replayPerfAt > 0f) StartCoroutine(PerfRoutine("ReplayPerf", true, replayPerfAt));
            }
            else if (autostart)
            {
                // 按钮回调里是 `OnStart(); Close();`，这里照抄同样的顺序
                _splash.Close();
                BeginGame();
                if (livePerfAt > 0f) StartCoroutine(PerfRoutine("LivePerf", false, livePerfAt));
            }

            if (string.IsNullOrEmpty(path)) return;
            _shotPath = path;
            StartCoroutine(ShotRoutine(path, delay, shotPanel, shotTab));
        }

        /// <summary>
        /// 测试用：自动加载回放、4×推进到目标模拟时间，暂停后按 Smart→All→Off 循环，
        /// 每个模式跑固定墙钟窗口（-measuresec/-measurewindows）并取帧时间分布，最后正常退出。
        /// </summary>
        private System.Collections.IEnumerator LabelTestRoutine(float pauseAt, float labelCamZoom)
        {
            float waited = 0f;
            Debug.Log(string.Format("[LabelTest] start target={0:0.0}s replay={1}",
                pauseAt, _replay != null));
            if (_replay == null)
            {
                Debug.Log("[LabelTest] replay failed to load");
                Application.Quit();
                yield break;
            }
            SetSpeed(4f);
            while (_replay != null && _world != null && _world.Time < pauseAt
                   && !_world.GameOver && waited < 300f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            if (_replay == null)
            {
                Debug.Log("[LabelTest] replay ended before pause");
                yield break;
            }
            if (!Paused) TogglePause();
            if (labelCamZoom > 0f) FrameBestLabelView(labelCamZoom);
            yield return new WaitForSecondsRealtime(1f);
            Debug.Log(string.Format("[LabelTest] paused t={0:0.00} units={1} buildings={2} label={3} activeLabels={4} paused={5} focused={6} background={7}",
                _world.Time, _world.Units.Count, _world.Buildings.Count, LabelModeName(),
                _labels != null ? _labels.ActiveCount : 0, Paused,
                Application.isFocused, Application.runInBackground));
            int rounds = _labelRounds > 0 ? _labelRounds : 2;
            for (int round = 0; round < rounds; round++)
            {
                for (int phase = 0; phase < 3; phase++)
                {
                    string mode = LabelModeName();
                    Debug.Log(string.Format("[LabelTest] measure round={0} phase={1} mode={2} t={3:0.00} units={4}",
                        round, phase, mode, _world.Time, _world.Units.Count));
                    yield return new WaitForSecondsRealtime(0.65f);
                    for (int w = 0; w < _measureWindows; w++)
                        yield return MeasureWindow("label_r" + round + "_p" + phase, "paused", mode, w);
                    CycleLabels();
                }
            }
            Debug.Log("[LabelTest] done; quitting");
            yield return new WaitForSecondsRealtime(2f);
            Application.Quit();
        }

        /// <summary>
        /// 测试用：在同一个进程、同一份录像上推进到目标时间，然后做
        /// “暂停（只留渲染）→运行（按原设置）→运行（强制关闭自动时间减速）”的固定墙钟 A/B。
        /// 第二个目标用于检查后期状态；用 -diagperf2 传入。
        /// </summary>
        private System.Collections.IEnumerator DiagPerfRoutine(float target1, float target2)
        {
            Debug.Log(string.Format("[DiagPerf] start targets={0:0.0}/{1:0.0}s replay={2} td={3}",
                target1, target2, _replay != null, SimulationPacing.Enabled));
            if (_replay == null)
            {
                Debug.Log("[DiagPerf] replay failed to load");
                Application.Quit();
                yield break;
            }
            bool initialTd = SimulationPacing.Enabled;
            float[] targets = target2 > target1 + 0.01f
                ? new[] { target1, target2 } : new[] { target1 };
            for (int ti = 0; ti < targets.Length; ti++)
            {
                float target = targets[ti];
                var waitSw = System.Diagnostics.Stopwatch.StartNew();
                // 快进只看最终状态：临时关掉自动时间减速，避免 4× 被压回 1× 而拖几分钟。
                SimulationPacing.Enabled = false;
                SimulationPacing.Reset();
                SetSpeed(4f);
                while (_world != null && _world.Time < target && !_world.GameOver
                       && waitSw.Elapsed.TotalSeconds < 600.0)
                    yield return null;
                SetSpeed(1f);
                if (!Paused) TogglePause();
                yield return new WaitForSecondsRealtime(1f);
                Debug.Log(string.Format(
                    "[DiagPerf] target{0} reached t={1:0.00}s units={2} buildings={3} gameOver={4} waited={5:0.0}s paused={6}",
                    ti, _world.Time, _world.Units.Count, _world.Buildings.Count, _world.GameOver,
                    waitSw.Elapsed.TotalSeconds, Paused));
                for (int w = 0; w < _measureWindows; w++)
                    yield return MeasureWindow("diag" + ti + "_paused", "paused", LabelModeName(), w);
                if (Paused) TogglePause();
                SimulationPacing.Enabled = initialTd;
                SimulationPacing.Reset();
                yield return new WaitForSecondsRealtime(0.8f);
                for (int w = 0; w < _measureWindows; w++)
                    yield return MeasureWindow("diag" + ti + "_running_td" + (initialTd ? "on" : "off"),
                        "running", LabelModeName(), w);
                if (initialTd)
                {
                    SimulationPacing.Enabled = false;
                    SimulationPacing.Reset();
                    yield return new WaitForSecondsRealtime(0.8f);
                    for (int w = 0; w < _measureWindows; w++)
                        yield return MeasureWindow("diag" + ti + "_running_tdoff", "running", LabelModeName(), w);
                    SimulationPacing.Enabled = true;
                    SimulationPacing.Reset();
                }
                if (Paused) TogglePause();
                yield return new WaitForSecondsRealtime(0.5f);
            }
            SimulationPacing.Enabled = initialTd;
            SimulationPacing.Reset();
            LogRenderStatsSample();
            Debug.Log("[DiagPerf] done; quitting");
            yield return new WaitForSecondsRealtime(2f);
            Application.Quit();
        }

        /// <summary>
        /// 测试用：把镜头对到友军最密、建筑/资源标签相对较少的视野，避免 Smart 与 All 都顶到160上限。
        /// 只在暂停的标签测试里调用，不影响正常游戏。
        /// </summary>
        private void FrameBestLabelView(float zoom)
        {
            if (_rig == null || _world == null || _cam == null) return;
            float halfW = zoom * Mathf.Max(1f, _cam.aspect);
            float pitch = Mathf.Max(10f, _rig.pitch) * Mathf.Deg2Rad;
            float halfD = zoom / Mathf.Max(0.2f, Mathf.Sin(pitch));
            int limit = Mathf.Min(160, VisualQualityScaler.LabelBudget);
            bool fog = GameSettings.Fog;
            float bestScore = float.NegativeInfinity;
            float bestX = 0f, bestZ = 0f;
            int bestAll = 0, bestSmart = 0, bestFriendly = 0, bestBuildings = 0, bestNodes = 0;

            for (int i = 0; i < _world.Units.Count; i++)
            {
                var anchor = _world.Units[i];
                if (!anchor.Alive || !_world.IsAlly(Team.Player, anchor.Team)) continue;
                float cx = anchor.X, cz = anchor.Z;
                int friendly = 0, visibleUnits = 0, hurtVisible = 0, buildings = 0, nodes = 0;
                for (int u = 0; u < _world.Units.Count; u++)
                {
                    var unit = _world.Units[u];
                    if (!unit.Alive || Mathf.Abs(unit.X - cx) > halfW || Mathf.Abs(unit.Z - cz) > halfD) continue;
                    bool friendlyUnit = _world.IsAlly(Team.Player, unit.Team);
                    if (!friendlyUnit && fog && !_world.IsVisible(unit.X, unit.Z)) continue;
                    visibleUnits++;
                    if (friendlyUnit) friendly++;
                    if (unit.Hp < unit.MaxHp - 0.01f) hurtVisible++;
                }
                for (int b = 0; b < _world.Buildings.Count; b++)
                {
                    var building = _world.Buildings[b];
                    if (!building.Alive || Mathf.Abs(building.X - cx) > halfW
                        || Mathf.Abs(building.Z - cz) > halfD) continue;
                    if (!_world.IsAlly(Team.Player, building.Team) && !_world.IsExplored(building.X, building.Z))
                        continue;
                    buildings++;
                }
                for (int n = 0; n < _world.Nodes.Count; n++)
                {
                    var node = _world.Nodes[n];
                    if (!node.Alive || node.Amount <= 0.5f
                        || Mathf.Abs(node.X - cx) > halfW || Mathf.Abs(node.Z - cz) > halfD) continue;
                    if (fog && !_world.IsExplored(node.X, node.Z)) continue;
                    nodes++;
                }

                int all = Mathf.Min(limit, buildings + nodes + visibleUnits);
                int smart = Mathf.Min(limit, buildings + nodes + hurtVisible);
                int gap = all - smart;
                float score = gap * 10f + all;
                if (smart >= limit) score -= 5000f;
                if (all < 60) score -= (60 - all) * 20f;
                if (score > bestScore)
                {
                    bestScore = score; bestX = cx; bestZ = cz; bestAll = all; bestSmart = smart;
                    bestFriendly = friendly; bestBuildings = buildings; bestNodes = nodes;
                }
            }
            _rig.FrameAt(bestX, bestZ, zoom);
            Debug.Log(string.Format(
                "[LabelTest] camera zoom={0:0.0} x={1:0.0} z={2:0.0} estimates all={3} smart={4} friendly={5} buildings={6} nodes={7}",
                zoom, bestX, bestZ, bestAll, bestSmart, bestFriendly, bestBuildings, bestNodes));
        }

        /// <summary>
        /// 测试用：不带暂停地推到目标模拟秒，再留35秒给[渲染统计]采样，随后正常退出。
        /// replay=true 用于 worker A/B（同一录像、同一时间点）；false 用于 live 性能模式 A/B。
        /// </summary>
        private System.Collections.IEnumerator PerfRoutine(string tag, bool replay, float target)
        {
            float waited = 0f;
            Debug.Log(string.Format("[{0}] start target={1:0.0}s replay={2} focused={3} background={4}",
                tag, target, replay, Application.isFocused, Application.runInBackground));
            if (replay && _replay == null)
            {
                Debug.Log("[" + tag + "] replay failed to load");
                Application.Quit();
                yield break;
            }
            if (!replay && _replay != null)
            {
                Debug.Log("[" + tag + "] live test started while a replay is active");
                Application.Quit();
                yield break;
            }
            SetSpeed(1f);
            while (_world != null && _world.Time < target && !_world.GameOver && waited < 1200f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Debug.Log(string.Format("[{0}] reached t={1:0.00}s waited={2:0.0}s units={3} buildings={4} focused={5} background={6}",
                tag, _world != null ? _world.Time : -1f, waited,
                _world != null ? _world.Units.Count : 0,
                _world != null ? _world.Buildings.Count : 0,
                Application.isFocused, Application.runInBackground));
            yield return new WaitForSecondsRealtime(0.65f);
            for (int w = 0; w < _measureWindows; w++)
                yield return MeasureWindow(tag + "_run", "running", LabelModeName(), w);
            Debug.Log(string.Format("[{0}] done t={1:0.00}s units={2} focused={3} background={4}; quitting",
                tag, _world != null ? _world.Time : -1f,
                _world != null ? _world.Units.Count : 0,
                Application.isFocused, Application.runInBackground));
            yield return new WaitForSecondsRealtime(2f);
            Application.Quit();
        }

        /// <summary>
        /// 固定墙钟窗口的帧时间采样：直接测相邻 Update 的真实间隔，不依赖[渲染统计]的瞬时FPS。
        /// 输出 start/end UTC、真实毫秒、帧数、avg/p50/p95/p99/min/max、局面和焦点/后台状态。
        /// </summary>
        private System.Collections.IEnumerator MeasureWindow(string tag, string state, string mode, int window)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            System.DateTime startUtc = System.DateTime.UtcNow;
            double startRt = Time.realtimeSinceStartupAsDouble;
            double prev = startRt;
            double simStart = _world != null ? _world.Time : -1.0;
            float dtSum = 0f;
            float unscaledSum = 0f;
            bool ftFeature = FrameTimingManager.IsFeatureEnabled();
            double ftMainSum = 0.0, ftRenderSum = 0.0, ftGpuSum = 0.0, ftPresentSum = 0.0;
            double ftMainMax = 0.0, ftRenderMax = 0.0, ftGpuMax = 0.0;
            int ftCount = 0, ftMainN = 0, ftRenderN = 0, ftGpuN = 0;
            long drawSum = 0, setPassSum = 0, batchSum = 0, vertexSum = 0;
            int counterFrames = 0;
            int hdDrawSum = 0, hdPartSum = 0, hdInstSum = 0;
            PerfAudit.BeginWindow();
            _measureDeltas.Clear();
            while (true)
            {
                yield return null;
                if (ftFeature)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    uint ftGot = FrameTimingManager.GetLatestTimings(1, _measureFrameTimings);
                    if (ftGot > 0)
                    {
                        var ft = _measureFrameTimings[0];
                        double ftMain = ft.cpuMainThreadFrameTime;
                        double ftRender = ft.cpuRenderThreadFrameTime;
                        double ftGpu = ft.gpuFrameTime;
                        double ftPresent = ft.cpuMainThreadPresentWaitTime;
                        ftCount++;
                        if (ftMain > 0.0)
                        {
                            ftMainSum += ftMain;
                            if (ftMain > ftMainMax) ftMainMax = ftMain;
                            ftMainN++;
                        }
                        if (ftRender > 0.0)
                        {
                            ftRenderSum += ftRender;
                            if (ftRender > ftRenderMax) ftRenderMax = ftRender;
                            ftRenderN++;
                        }
                        if (ftGpu > 0.0)
                        {
                            ftGpuSum += ftGpu;
                            if (ftGpu > ftGpuMax) ftGpuMax = ftGpu;
                            ftGpuN++;
                        }
                        ftPresentSum += ftPresent;
                    }
                }
                if (_drawCallsRecorder.Valid) drawSum += _drawCallsRecorder.LastValue;
                if (_setPassRecorder.Valid) setPassSum += _setPassRecorder.LastValue;
                if (_batchesRecorder.Valid) batchSum += _batchesRecorder.LastValue;
                if (_verticesRecorder.Valid) vertexSum += _verticesRecorder.LastValue;
                if (_hdBuildings != null)
                {
                    hdDrawSum += _hdBuildings.LastDrawCalls;
                    hdPartSum += _hdBuildings.LastPartInstances;
                    hdInstSum += _hdBuildings.LiveCount;
                }
                counterFrames++;
                double now = Time.realtimeSinceStartupAsDouble;
                _measureDeltas.Add((float)((now - prev) * 1000.0));
                dtSum += Time.deltaTime;
                unscaledSum += Time.unscaledDeltaTime;
                prev = now;
                if (now - startRt >= _measureSeconds) break;
            }
            System.DateTime endUtc = System.DateTime.UtcNow;
            float actualMs = (float)((Time.realtimeSinceStartupAsDouble - startRt) * 1000.0);
            float sum = 0f;
            for (int i = 0; i < _measureDeltas.Count; i++) sum += _measureDeltas[i];
            _measureDeltas.Sort();
            int frames = _measureDeltas.Count;
            float avg = frames > 0 ? sum / frames : 0f;
            float p50 = Percentile(_measureDeltas, frames, 0.50f);
            float p95 = Percentile(_measureDeltas, frames, 0.95f);
            float p99 = Percentile(_measureDeltas, frames, 0.99f);
            float min = frames > 0 ? _measureDeltas[0] : 0f;
            float max = frames > 0 ? _measureDeltas[frames - 1] : 0f;
            double simDelta = _world != null ? _world.Time - simStart : -1.0;
            double simRate = actualMs > 0.0 ? simDelta / (actualMs / 1000.0) : 0.0;
            int aliveUnits = 0, aliveBuildings = 0;
            if (_world != null)
            {
                for (int i = 0; i < _world.Units.Count; i++) if (_world.Units[i].Alive) aliveUnits++;
                for (int i = 0; i < _world.Buildings.Count; i++) if (_world.Buildings[i].Alive) aliveBuildings++;
            }
            string perfSeg = PerfAudit.EndWindow(tag, frames);
            Debug.Log(string.Format(inv,
                "[Measure] tag={0} state={1} mode={2} win={3} start={4:o} end={5:o} realMs={6:0.###} wantS={7:0.##} frames={8} avg={9:0.###} p50={10:0.###} p95={11:0.###} p99={12:0.###} min={13:0.###} max={14:0.###} simT={15:0.00} units={16} buildings={17} labels={18} focusedGame={19} background={20} fullscreen={21} vatJobs={22} vatSerial={23} vatEligible={24} vatThreads={25} fpsAvg={26:0.#} screen={27}x{28} vSync={29} targetFps={30} jobWorkers={31} simDelta={32:0.###} simRate={33:0.##} dtAvg={34:0.###} unscaledAvg={35:0.###} timeScale={36:0.###} ftFeature={37} ftN={38} ftMainN={39} ftMainAvg={40:0.###} ftMainMax={41:0.###} ftRenderN={42} ftRenderAvg={43:0.###} ftRenderMax={44:0.###} ftGpuN={45} ftGpuAvg={46:0.###} ftGpuMax={47:0.###} ftPresentAvg={48:0.###}",
                tag, state, mode, window, startUtc, endUtc, actualMs, _measureSeconds, frames,
                avg, p50, p95, p99, min, max,
                _world != null ? _world.Time : -1f, aliveUnits, aliveBuildings,
                _labels != null ? _labels.ActiveCount : 0,
                Application.isFocused, Application.runInBackground, Screen.fullScreen,
                HdVatRenderer.JobFrames, HdVatRenderer.SerialFrames, HdVatRenderer.LastEligible,
                HdVatRenderer.LastJobThreads,
                actualMs > 0f ? frames * 1000f / actualMs : 0f,
                Screen.width, Screen.height, QualitySettings.vSyncCount, Application.targetFrameRate,
                Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount,
                simDelta, simRate,
                frames > 0 ? dtSum * 1000f / frames : 0f,
                frames > 0 ? unscaledSum * 1000f / frames : 0f,
                Time.timeScale,
                ftFeature ? 1 : 0, ftCount, ftMainN,
                ftMainN > 0 ? ftMainSum / ftMainN : 0.0, ftMainMax,
                ftRenderN, ftRenderN > 0 ? ftRenderSum / ftRenderN : 0.0, ftRenderMax,
                ftGpuN, ftGpuN > 0 ? ftGpuSum / ftGpuN : 0.0, ftGpuMax,
                ftCount > 0 ? ftPresentSum / ftCount : 0.0));
            Debug.Log(perfSeg);
            if (counterFrames > 0)
                Debug.Log(string.Format(inv,
                    "[BatchAudit] tag={0} samples={1} drawCalls={2:0.#} setPassCalls={3:0.#} batches={4:0.#} vertices={5:0.#} hdDrawCalls={6:0.#} hdPartInstances={7:0.#} hdInstances={8:0.#}",
                    tag, counterFrames,
                    (double)drawSum / counterFrames,
                    (double)setPassSum / counterFrames,
                    (double)batchSum / counterFrames,
                    (double)vertexSum / counterFrames,
                    (double)hdDrawSum / counterFrames,
                    (double)hdPartSum / counterFrames,
                    (double)hdInstSum / counterFrames));
        }

        private static float Percentile(List<float> sorted, int frames, float p)
        {
            if (frames <= 0) return 0f;
            int idx = (int)System.Math.Ceiling(p * frames) - 1;
            if (idx < 0) idx = 0;
            if (idx >= frames) idx = frames - 1;
            return sorted[idx];
        }

        private string _shotPath;
        /// <summary>启动占位画面（见 BuildStartupPlaceholder）。</summary>
        private GameObject _startupPlaceholder;

        /// <summary>占位画面上那行"载入中… x%"，分帧启动时逐段更新。</summary>
        private TMPro.TextMeshProUGUI _startupText;
        private int _diagFrames;

        private void LogRenderDiagnostics()
        {
            int alive = 0;
            for (int i = 0; i < _world.Units.Count; i++) if (_world.Units[i].Alive) alive++;

            var sb = new System.Text.StringBuilder();
            sb.Append("[DIAG] units=").Append(_world.Units.Count).Append(" alive=").Append(alive);
            sb.Append(" buildings=").Append(_world.Buildings.Count).Append(" nodes=").Append(_world.Nodes.Count);
            sb.Append(" instancing=").Append(useInstancing).Append('/').Append(SystemInfo.supportsInstancing);
            sb.Append(" cam=").Append(_cam.transform.position).Append(" size=").Append(_cam.orthographicSize);
            sb.Append(" counts=");
            for (int i = 0; i < BatchCount; i++) sb.Append(_batchCount[i]).Append(',');
            sb.Append(" shader=").Append(_materials[0] != null && _materials[0].shader != null ? _materials[0].shader.name : "null");
            sb.Append(" inst=").Append(_materials[0] != null && _materials[0].enableInstancing);
            sb.Append(" mesh=").Append(_batchMeshes[0] != null ? _batchMeshes[0].name : "null");
            Debug.Log(sb.ToString());
        }

        private System.Collections.IEnumerator ShotRoutine(string path, float delay, string shotPanel = null,
            int shotTab = -1)
        {
            yield return new WaitForSecondsRealtime(delay * 0.45f);
            RunUiClickTest();
            // 测试专用：截图前打开某个面板，便于无键盘输入地看真实 Player 的 UI 观感。
            if (!string.IsNullOrEmpty(shotPanel))
            {
                if (shotPanel == "f4")
                {
                    OpenTuning();
                }
                else if (shotPanel == "settings")
                {
                    if (_tuning != null) _tuning.SetOpen(false);
                    if (_settings != null) _settings.SetOpen(true);
                    if (_settings != null && shotTab >= 0 && shotTab < SettingsPanel.TabCount)
                        _settings.ShowTab(shotTab);
                }
                else if (shotPanel == "ai" && _hud != null)
                {
                    _hud.SetAiPanel(true);
                }
                else if (shotPanel == "end" && _end != null)
                {
                    // 测试专用：不开到真正结束对局，直接按当前世界填一份战报，用来截图看观感。
                    _end.Show(_world);
                }
                Debug.Log("[截图] 测试面板：" + shotPanel);
            }
            yield return new WaitForSecondsRealtime(delay * 0.55f);
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(2f);
            Application.Quit();
        }

        /// <summary>
        /// 自检 UI 链路：射线命中 → 找到按钮 → 触发 onClick → 观察扣钱。
        /// 这四步任何一步断了，界面上表现出来都是"点了没反应"。
        /// </summary>
        private void RunUiClickTest()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null)
            {
                Debug.Log("[DIAG] 严重：场景里没有 EventSystem，所有按钮都不会响应");
                return;
            }

            Vector2 pos;
            if (!_hud.TryGetTrainButtonScreenPos(UnitType.Peasant, out pos))
            {
                Debug.Log("[DIAG] 找不到农民按钮");
                return;
            }

            var ped = new UnityEngine.EventSystems.PointerEventData(es) { position = pos };
            var results = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            es.RaycastAll(ped, results);

            string top = results.Count > 0 ? results[0].gameObject.name : "none";
            Debug.Log(string.Format("[DIAG] UI 命中：pos=({0:F0},{1:F0}) 命中 {2} 个，最上层 {3}", pos.x, pos.y, results.Count, top));

            int goldBefore = _world.Players[(int)Team.Player].Gold;

            if (results.Count > 0)
            {
                var btn = results[0].gameObject.GetComponentInParent<UnityEngine.UI.Button>();
                if (btn == null) Debug.Log("[DIAG] 命中的对象上没有 Button 组件");
                else if (!btn.interactable) Debug.Log("[DIAG] 按钮存在但 interactable = false（买不起时会这样）");
                else { btn.onClick.Invoke(); Debug.Log("[DIAG] 已触发 onClick"); }
            }

            int goldAfter = _world.Players[(int)Team.Player].Gold;
            Debug.Log(string.Format("[DIAG] 金币 {0} → {1}（减少说明出兵指令生效）", goldBefore, goldAfter));
        }

        private void SetupCameraAndLight()
        {
            _cam = Camera.main;
            if (_cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                _cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }

            var rig = _cam.GetComponent<CameraRig>();
            if (rig == null) rig = _cam.gameObject.AddComponent<CameraRig>();
            _rig = rig;
            // 项目没有后处理/HDR 合成；关掉可省一张高精度渲染目标及其 MSAA 带宽。
            _cam.allowHDR = false;
            // 开局把镜头放在自己的基地附近（基地在左下角），别一上来就怼着地图中心
            rig.FrameAt(-mapSize * 0.36f, -mapSize * 0.33f, 16f);

            if (FindObjectOfType<Light>() == null)
            {
                var lightGo = new GameObject("Directional Light");
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.15f;
                light.color = new Color(1f, 0.96f, 0.88f);
                // Hard：软阴影的半影会让单位影子看起来更宽；高角度+硬边影子更短更贴地。
                light.shadows = LightShadows.Hard;
                // 2026-12-18 玩家三次反馈：80° 把影子压成近圆形，反而没有单位形状；
                // 明确说 64° 的形状更好。回到 64°，保留 Hard/0.5 控制半影宽度；
                // 单位影子改由 VAT 高模自身投影（不再用低模胶囊代理），形状才像人。
                light.shadowStrength = 0.5f;
                lightGo.transform.rotation = Quaternion.Euler(64f, -35f, 0f);

                // 补一盏冷色反向光，避免阴影面全黑（比调 ambient 更有体积感）
                var fillGo = new GameObject("Fill Light");
                var fill = fillGo.AddComponent<Light>();
                fill.type = LightType.Directional;
                fill.intensity = 0.32f;
                fill.color = new Color(0.55f, 0.68f, 1f);
                fill.shadows = LightShadows.None;
                // 第二盏灯只做弱补光；如果按像素光处理，所有不透明材质都会多跑一遍 ForwardAdd，
                // 而 glTF 建筑的 ForwardAdd 通道不支持 instancing。顶点光保留补光、去掉第二遍 pass。
                fill.renderMode = LightRenderMode.ForceVertex;
                fillGo.transform.rotation = Quaternion.Euler(28f, 145f, 0f);
            }

            // 引擎层面的全局设置：环境光、雾、抗锯齿、帧率
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.36f, 0.39f, 0.46f);

            // 远景雾：地图边缘不再"一刀切"到背景色，远处的山和树会慢慢融进天色里。
            // 密度刻意压得很低（0.0035）：RTS 是俯视，雾一浓就看不清远处的兵。
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.13f, 0.16f, 0.18f);
            RenderSettings.fogDensity = 0.0035f;

            // 不再强制 4× MSAA：按 QualitySettings 档位的值（当前 Ultra 为 2×）执行。
            // 4× 是此前无条件写死的，低档和 Auto 降档也照样付全屏 MSAA 带宽。
            QualitySettings.antiAliasing = Mathf.Clamp(QualitySettings.antiAliasing, 0, 2);
            QualitySettings.shadows = VisualQualityScaler.EffectiveShadows ? ShadowQuality.All : ShadowQuality.Disable;
            // 手机锁 60（省电/发热）；桌面保持 120。
            Application.targetFrameRate = DeviceInput.IsTouch ? 60 : 120;
        }

        /// <summary>
        /// 第 1 段：造世界 + 框选 + 地面覆盖层。必须先跑 —— 后面每一段都要 <c>_world</c>。
        /// 分段的原因见 <see cref="StartupRoutine"/>。
        /// </summary>
        private void BuildWorldCore()
        {
            _world = World.CreateDefault(mapSize);
            _world.Ais.Add(new SimpleAi(Team.Enemy));

            var sel = GetComponent<SelectionSystem>();
            if (sel == null) sel = gameObject.AddComponent<SelectionSystem>();
            sel.Init(_cam, _world);
            _selection = sel;

            var touch = GetComponent<TouchController>();
            if (touch == null) touch = gameObject.AddComponent<TouchController>();
            _touch = touch;
            touch.Rig = _rig;
            touch.Selection = _selection;

            _overlay = GetComponent<WorldOverlay>();
            if (_overlay == null) _overlay = gameObject.AddComponent<WorldOverlay>();
            _overlay.Init(_cam);
        }

        /// <summary>第 2 段：HUD 画布（最贵的一段：几百个 UI 物体）+ 下拉弹层 + 头顶血条。</summary>
        private void BuildHudSystems()
        {
            _hud = GetComponent<HudUI>();
            if (_hud == null) _hud = gameObject.AddComponent<HudUI>();
            _hud.Init(_world, _selection, TrainUnit, BeginPlace, Restart, UpgradeUnit, UpgradeSelectedBuilding,
                DemolishSelectedBuilding);
            _hud.OnTogglePause = TogglePause;
            _hud.OnSpeed = SetSpeed;
            _hud.OnQuit = QuitGame;
            _hud.OnMainMenu = ReturnToMenu;
            _hud.OnSelectArmy = SelectAllArmy;
            _hud.OnSelectOnScreen = SelectArmyOnScreen;
            _hud.OnCycleLabels = CycleLabels;
            _hud.OnAllAttack = AllArmyAttack;
            _hud.OnAllAttackSustained = ToggleAllArmyAttackSustained;
            _hud.OnAllRetreat = AllArmyRetreat;
            _hud.OnOpenEditor = ToggleMapEditor;
            _hud.OnSellFood = () => SellResource(true);
            _hud.OnSellWood = () => SellResource(false);
            // 手机镜头按钮：和桌面 Q/E（rotateStep=22.5°）同一档旋转；俯仰每次 8°（40°~66°）。
            _hud.OnRotateLeft = () => { if (_rig != null) _rig.ApplyTouchYaw(-_rig.rotateStep); };
            _hud.OnRotateRight = () => { if (_rig != null) _rig.ApplyTouchYaw(_rig.rotateStep); };
            _hud.OnTiltUp = () => { if (_rig != null) _rig.ApplyTouchTilt(8f); };
            _hud.OnTiltDown = () => { if (_rig != null) _rig.ApplyTouchTilt(-8f); };

            // 下拉弹层（倍速、设置里的选项）都挂在 HUD 画布下，独立 Canvas 排到 400
            UiDropdown.Init(_hud.CanvasRoot, _hud.Font);

            _labels = GetComponent<UnitLabels>();
            if (_labels == null) _labels = gameObject.AddComponent<UnitLabels>();
            _labels.Init(_hud.SafeAreaRoot, _cam, _hud.Font);
            _labels.SetSelection(_selection);
            _labels.Bind(_world);
        }

        /// <summary>第 3 段：跟世界绑定的系统（小地图 / 迷雾 / 音效 / 音乐 / 粒子 / 箭矢 / 警报）。</summary>
        private void BuildGameSystems()
        {
            _minimap = GetComponent<Minimap>();
            if (_minimap == null) _minimap = gameObject.AddComponent<Minimap>();
            if (DeviceInput.IsTouch)
                _minimap.Init(_world, _rig, _selection, _hud.SafeAreaRoot, new Vector2(18f, 18f), Minimap.TouchBaseSize);
            else
                _minimap.Init(_world, _rig, _selection, _hud.SafeAreaRoot, new Vector2(-20f, 26f), 210f);
            if (_labels != null)
            {
                _labels.SetOccluders(_hud.LabelOccluders);
                _labels.AddOccluder(_minimap.FrameRect);
            }

            _fog = GetComponent<FogOfWar>();
            if (_fog == null) _fog = gameObject.AddComponent<FogOfWar>();
            _fog.Init(_world);

            _sfx = GetComponent<SfxManager>();
            if (_sfx == null) _sfx = gameObject.AddComponent<SfxManager>();
            _sfx.Init();

            // 背景音乐：两首内置曲按局势切换；自定义曲走设置里的自定义曲库（0.327 已移除合成音乐）
            _music = GetComponent<MusicPlayer>();
            if (_music == null) _music = gameObject.AddComponent<MusicPlayer>();
            _music.Init();

            // 窗口拉伸后重算所有画布的缩放（拖动窗口边缘时界面按比例走）
            if (GetComponent<WindowFit>() == null) gameObject.AddComponent<WindowFit>();

            _fx = GetComponent<ParticleFx>();
            if (_fx == null) _fx = gameObject.AddComponent<ParticleFx>();
            _fx.Init();

            // 箭矢：弓箭手/箭塔开火时画一根飞出去的杆子（纯表现）
            _arrows = GetComponent<ArrowFx>();
            if (_arrows == null) _arrows = gameObject.AddComponent<ArrowFx>();
            _arrows.Init(_cam);

            // 警报：建筑挨打时红屏 + 横幅。依赖 SfxManager（告警音）和 HUD（字体/圆角贴图）
            _alert = GetComponent<AlertSystem>();
            if (_alert == null) _alert = gameObject.AddComponent<AlertSystem>();
            _alert.Hud = _hud;
            _alert.Init(_world, _rig, _sfx, _hud.SafeAreaRoot, _hud.Font);
        }

        /// <summary>第 4 段：各种面板（启动页 / 设置 / 参数 / 结算 / 回放 / 教程 / 编辑器）。</summary>
        private void BuildMenus()
        {
            // 这一段实测 3194 ms（0.9.0.26 日志），占启动总时间的一半 —— 拆开计时，
            // 下次再优化时不用猜是启动页、设置面板还是参数面板贵。
            var swm = System.Diagnostics.Stopwatch.StartNew();

            // 启动页放最后：它会盖住上面所有 UI，点"开始"之后才真正开始推进模拟
            _splash = GetComponent<SplashScreen>();
            if (_splash == null) _splash = gameObject.AddComponent<SplashScreen>();
            _splash.OnStart = BeginGame;
            _splash.OnQuit = QuitGame;
            // 启动页就能进设置：设置面板 Canvas 是 200，盖得住启动页(100)，不用先点开始
            _splash.OnOpenSettings = () =>
            {
                if (_settings != null) _settings.SetOpen(true);   // 强制打开（OpenSettings 是开关）
            };

            // 启动页直接进地图编辑器：先按当前设置开局，再打开编辑器（编辑器依赖相机和暂停状态）
            _splash.OnOpenEditor = OpenEditorFromMenu;
            _splash.OnStartTutorial = BeginTutorial;
            _splash.Init(_hud.Font);
            _splash.OnOpenReplays = OpenReplays;
            _waitingForStart = true;
            long mSplash = swm.ElapsedMilliseconds;

            // 版本号进日志：玩家把 Player.log 发回来，第一行就能对上包
            Debug.Log(VersionInfo.LogLine);

            // 回放列表 + 回放时的底部提示条
            _replays = GetComponent<ReplayPanel>();
            if (_replays == null) _replays = gameObject.AddComponent<ReplayPanel>();
            _replays.Init(_hud.Font);
            _replays.OnPlay = PlayReplay;

            // 自定义音乐库（0.327）：从设置底部「自定义音乐」打开
            _musicLibrary = GetComponent<MusicLibraryPanel>();
            if (_musicLibrary == null) _musicLibrary = gameObject.AddComponent<MusicLibraryPanel>();
            _musicLibrary.Init(_hud.Font);

            _replayBanner = GetComponent<ReplayBanner>();
            if (_replayBanner == null) _replayBanner = gameObject.AddComponent<ReplayBanner>();
            _replayBanner.Init(_hud.Font);

            // 新手教程：在对局里按步提示，走完就正常玩
            _tutorial = GetComponent<Tutorial>();
            if (_tutorial == null) _tutorial = gameObject.AddComponent<Tutorial>();
            _tutorial.Init(_hud.Font);
            _tutorial.OnFinish = () =>
            {
                if (_hud != null) _hud.FlashMessage("教程完成 —— 拆掉对方主城就赢");
            };

            // 设置面板：值在 StartupRoutine 开头已经读过盘了（见那里），这里只按读到的值装配并应用。
            _settings = GetComponent<SettingsPanel>();
            if (_settings == null) _settings = gameObject.AddComponent<SettingsPanel>();
            _settings.Init(_hud.Font, _labels, _minimap, SetSpeed);
            long mSettings = swm.ElapsedMilliseconds;

            // 结算面板：主城被拆光时弹出，显示双方战绩
            _end = GetComponent<EndPanel>();
            if (_end == null) _end = gameObject.AddComponent<EndPanel>();
            _end.Init(_hud.Font);
            _end.OnRestart = Restart;
            _end.OnQuit = QuitGame;
            _end.OnMainMenu = ReturnToMenu;
            _end.OnWatchReplay = PlayReplay;
            _hud.OnOpenSettings = OpenSettings;

            // 地图编辑器现在有两个入口（启动页 / 设置面板），不用非记住 F9
            _settings.OnOpenEditor = () =>
            {
                _settings.SetOpen(false);
                // 启动页进来的（_waitingForStart）会先按当前设置开一局；对局中打开设置则直接进
                OpenEditorFromMenu();
            };
            // 设置面板里不再有「回主菜单」：它和「关闭」在玩家看来是同一件事，只留关闭。
            // 设置里切"画面风格"：重建单位/建筑的网格批次，立刻生效（不用重开一局）
            _settings.OnRenderStyleChanged = ApplyRenderStyle;
            _settings.ApplyAll();
            _musicLibrary.OnChanged = () => { if (_settings != null) _settings.RefreshAll(); };
            _musicLibrary.OnClosed = () => { if (_settings != null) _settings.SetOpen(true); };
            _settings.OnOpenMusic = OpenMusicLibrary;

            // 自定义参数面板：玩家自己填数字（起始资源、载重、采集速率、兵种血量…）
            // 参数值同样在 StartupRoutine 开头就 Load 过了（造世界之前），这里只建界面
            _tuning = GetComponent<TuningPanel>();
            if (_tuning == null) _tuning = gameObject.AddComponent<TuningPanel>();
            _tuning.Build(_hud.CanvasRoot, _hud.Font);
            _tuning.OnApplyRestart = Restart;
            // 参数面板里的游戏速度是立刻生效的（不用重开一局）
            _tuning.OnSpeedChanged = SetSpeed;
            _settings.OnOpenTuning = OpenTuning;
            long mTuning = swm.ElapsedMilliseconds;

            // 地图编辑器：F9 进出，编辑时自动暂停。打开/关闭/试玩/读盘的行为全部注入进来 ——
            // 编辑器自己不负责恢复 HUD / 迷雾 / 回主菜单（以前各管一半，关掉之后就是一片黑）
            _editor = GetComponent<MapEditor>();
            if (_editor == null) _editor = gameObject.AddComponent<MapEditor>();
            _editor.Init(_world, _cam, _hud.Font, RebuildTerrain);
            _editor.OnPlay = PlayFromEditor;
            _editor.OnLoad = LoadIntoEditor;
            _editor.OnExit = ExitMapEditor;
            _editor.OnFit = FitEditorCamera;

            Debug.Log(string.Format("[启动-菜单] 启动页 {0}，设置 {1}，参数 {2}，编辑器 {3} ms",
                mSplash, mSettings - mSplash, mTuning - mSettings, swm.ElapsedMilliseconds - mTuning));
            // 所有面板都建完后按“字号 >=20 保留楷体、其余用当前正文字体”统一刷一遍。
            UiFont.RefreshAll();
            // 统一按钮动效：预制体里的按钮也要补上（新按钮由 UiTheme.StyleButton 自动挂）。
            UiButtonMotion.AttachToAllButtons();
        }

        private void OpenSettings()
        {
            if (_settings == null) return;
            _settings.SetOpen(!_settings.IsOpen);
        }

        private void OpenMusicLibrary()
        {
            if (_settings != null) _settings.SetOpen(false);
            if (_musicLibrary != null) _musicLibrary.SetOpen(true);
        }

        /// <summary>
        /// 画面风格变了：只重建"用哪块网格 + 材质"，世界和模拟一概不动。
        /// 设置项本身已经写进 <see cref="GameSettings.RenderStyle"/>，这里只处理渲染。
        /// </summary>
        /// <summary>
        /// 建筑外观实际档位（2026-12-13 精简成三档）：菜单下标 → 纯方块 / 写实模型+垛口 / 高清。
        /// 分开是为了"小兵用极简、建筑用写实"这种组合也能选。
        /// </summary>
        private static int EffectiveBuildingStyle()
        {
            return BuildingStyle.FromMenu(GameSettings.BuildStyle);
        }

        private void ApplyRenderStyle()
        {
            int unit = RenderStyle.Clamp(GameSettings.RenderStyle);
            int build = EffectiveBuildingStyle();
            bool terrainChanged = GameSettings.TerrainLook != _terrainLookApplied;
            if (_shapes != null && _shapes.Style == unit && _shapes.BuildStyle == build)
            {
                // 只改了地形：不用重建单位/建筑的批次，重建一下地形网格就够（几毫秒）
                if (terrainChanged) RebuildTerrain();
                return;
            }
            BuildAssets();
            EnsureHdRenderersForCurrentStyle();
            if (terrainChanged) RebuildTerrain();
        }

        /// <summary>打开/关闭自定义参数面板（设置里的按钮、F4 都走这里）。</summary>
        private void OpenTuning()
        {
            if (_tuning == null) return;
            if (_settings != null) _settings.SetOpen(false);   // 一次只开一个面板
            _tuning.SetOpen(true);
        }

        private void ToggleTuning()
        {
            if (_tuning == null) return;
            _tuning.Toggle();
        }

        private void BeginGame()
        {
            _waitingForStart = false;
            _acc = 0f;
            SimulationPacing.Reset();
            VisualQualityScaler.Reset();
            ResetVisualScalerSample();

            // 关键：启动页改的设置（地图 / 3v3 / 起始资源 / AI 难度）要在这里生效。
            // 世界是在 Init 里按**当时的**设置建的，而设置在启动页之后才被玩家改 ——
            // 以前这里只是放开推进，所以"选了 3v3、换了地图"看上去什么都没变。
            Restart();
        }

        /// <summary>回主菜单：重新显示启动页，模拟停住。点"开始游戏"会按最新设置重开一局。</summary>
        private void ReturnToMenu()
        {
            _waitingForStart = true;
            _acc = 0f;
            SimulationPacing.Reset();
            VisualQualityScaler.Reset();
            ResetVisualScalerSample();
            _pauseManual = false;
            ExitReplay();
            if (_tutorial != null) _tutorial.Close();
            if (_end != null) _end.Hide();
            if (_settings != null) _settings.SetOpen(false);
            if (_tuning != null) _tuning.SetOpen(false);
            if (_splash != null) _splash.Open();
        }

        private void BuildAssets()
        {
            // 四种基础网格全来自引擎内置资源，**不引任何美术资产**（打包也不会丢）
            _cubeMesh = Builtin(PrimitiveType.Cube);
            _capsuleMesh = Builtin(PrimitiveType.Capsule);
            _cylinderMesh = Builtin(PrimitiveType.Cylinder);
            _sphereMesh = Builtin(PrimitiveType.Sphere);

            _meshLib = new MeshLibrary
            {
                Cube = _cubeMesh,
                Capsule = _capsuleMesh,
                Cylinder = _cylinderMesh,
                Sphere = _sphereMesh,
            };
            _shapes = ShapeSet.Build(GameSettings.RenderStyle, EffectiveBuildingStyle(), _meshLib);

            var shader = FindLitShader();

            // 换画面档位会整段重来。旧材质必须销毁，否则在设置里来回切几次就攒一堆。
            for (int i = 0; i < _owned.Count; i++)
                if (_owned[i] != null) Destroy(_owned[i]);
            _owned.Clear();

            _materials = new Material[BatchCount];
            _batchMeshes = new Mesh[BatchCount];
            _batches = new Matrix4x4[BatchCount][];
            _batchCount = new int[BatchCount];
            _nearBatches = new Matrix4x4[BatchCount][];
            _instChunk = new Matrix4x4[1023];
            _nearBatchCount = new int[BatchCount];

            Color teamBlue = new Color(0.34f, 0.58f, 0.98f);
            Color teamAlly = new Color(0.30f, 0.86f, 0.80f);   // 队友：青色，一眼看出"这不是我的兵"
            Color teamRed = new Color(0.90f, 0.34f, 0.30f);
            Color teamPurple = new Color(0.62f, 0.42f, 0.86f);

            Color selBlue = new Color(0.72f, 0.95f, 1.00f);
            Color selAlly = new Color(0.62f, 1.00f, 0.94f);
            Color selRed = new Color(1.00f, 0.74f, 0.42f);
            Color selPurple = new Color(0.86f, 0.70f, 1.00f);

            Color[] teamColors = { teamBlue, teamAlly, teamRed, teamPurple };
            Color[] selColors = { selBlue, selAlly, selRed, selPurple };

            // ---- 单位：身体 + 部件（部件共用身体的材质，所以只多几个 draw call，不多材质） ----
            for (int side = 0; side < 4; side++)
            {
                for (int sel = 0; sel < 2; sel++)
                {
                    for (int k = 0; k < 5; k++)
                    {
                        int slot = UnitSlot(side, sel == 1, (UnitType)k);
                        Color c = sel == 1 ? selColors[side] : teamColors[side];

                        int body = UnitBodyBatch(slot);
                        _materials[body] = NewMaterial(shader, Brighten(c, TypeBrightness[k]));
                        _batchMeshes[body] = MeshOr(_shapes.UnitBody[k], _cubeMesh);

                        if (_shapes.UnitPart[k] != null)
                        {
                            int part = UnitPartBatch(slot);
                            _materials[part] = _materials[body];
                            _batchMeshes[part] = _shapes.UnitPart[k];
                        }
                    }
                }
            }

            // ---- 手里拿的东西（草帽 / 剑 / 弓 / 枪）----
            // 草帽刻意用麦秆色而不是明黄：明黄和金矿撞色，会把农民看成资源点
            var straw = new Color(0.72f, 0.56f, 0.30f);
            var steel = new Color(0.82f, 0.85f, 0.92f);
            for (int k = 0; k < 5; k++)
            {
                int eq = EquipBatch((UnitType)k);
                _materials[eq] = NewMaterial(shader, k == (int)UnitType.Peasant ? straw : steel);
                _batchMeshes[eq] = MeshOr(_shapes.UnitEquip[k], _cubeMesh);
            }

            // ---- 建筑：按种类分开（原来所有建筑共用一个方块，主城和房屋只差大小）----
            var buildP = new Color(0.38f, 0.48f, 0.78f);
            var buildE = new Color(0.62f, 0.32f, 0.32f);
            Color buildP2 = new Color(0.47f, 0.34f, 0.64f);
            Color[] buildColors = { buildP, buildE, buildP2 };
            // 模型档的队伍色：调色板本身已经有木头/石头的颜色，tint 太重会压成塑料蓝/塑料红
            Color[] modelTints =
            {
                new Color(0.82f, 0.90f, 1.05f), new Color(1.05f, 0.86f, 0.80f),
                new Color(0.92f, 0.82f, 1.08f),
            };
            for (int side = 0; side < 3; side++)
            {
                for (int t = 0; t < 7; t++)
                {
                    int body = BuildingBodyBatch(side, (BuildingType)t);
                    if (_shapes.BuildStyle == BuildingStyle.Model)
                    {
                        // 共用同一张调色板贴图、按队伍只改 tint；加进 _owned 让它跟别的材质一起回收
                        var mm = BuildingModels.CreateMaterial(shader, modelTints[side]);
                        _owned.Add(mm);
                        _materials[body] = mm;
                    }
                    else
                    {
                        _materials[body] = NewMaterial(shader, buildColors[side]);
                    }
                    _batchMeshes[body] = MeshOr(_shapes.BuildBody[t], _cubeMesh);

                    if (_shapes.BuildPart[t] != null)
                    {
                        int part = BuildingPartBatch(side, (BuildingType)t);
                        _materials[part] = _materials[body];
                        _batchMeshes[part] = _shapes.BuildPart[t];
                    }
                }
            }

            // ---- 资源点 ----
            _materials[BatchGold] = NewMaterial(shader, new Color(0.98f, 0.82f, 0.22f));
            _materials[BatchWood] = NewMaterial(shader, new Color(0.20f, 0.58f, 0.26f));
            _materials[BatchStone] = NewMaterial(shader, new Color(0.66f, 0.67f, 0.70f));
            if (DeviceInput.IsAndroid)
            {
                // 资源模型缺失时的兜底几何体也走非实例化；Android 上资源批次在绘制循环里强制 DrawMesh。
                _materials[BatchGold].enableInstancing = false;
                _materials[BatchWood].enableInstancing = false;
                _materials[BatchStone].enableInstancing = false;
            }
            _batchMeshes[BatchGold] = MeshOr(_shapes.Res[0], _cubeMesh);
            _batchMeshes[BatchWood] = MeshOr(_shapes.Res[1], _cubeMesh);
            _batchMeshes[BatchStone] = MeshOr(_shapes.Res[2], _cubeMesh);

            // 0 A.D. 的树/石/矿模型（2026-12-14）：一张贴图一个网格，正好顶掉上面那三个几何体。
            // 找不到就保留内置几何体，不影响开局。
            LoadResourceModels();

            for (int i = 0; i < BatchCount; i++)
            {
                // 青草那一格单独处理：网格/材质只建一次，但**每次重建批次都要重新挂**，
                // 否则会掉回下面的"洋红占位方块"（2026-12-14 玩家截图里那片粉红方块就是它）。
                if (i == BatchGrass && _grassMesh != null && _grassMat != null)
                {
                    _materials[i] = _grassMat;
                    _batchMeshes[i] = _grassMesh;
                }
                else
                {
                    if (_materials[i] == null) _materials[i] = NewMaterial(shader, Color.magenta);
                    if (_batchMeshes[i] == null) _batchMeshes[i] = _cubeMesh;
                }
                // 青草是一个格子可能长一丛，实例数比单位多两个数量级，单独给大容量。
                _batches[i] = new Matrix4x4[i == BatchGrass ? BatchGrassCapacity : BatchCapacity];
                if (i < RenderBatchLayout.BuildingBase)
                    _nearBatches[i] = new Matrix4x4[_batches[i].Length];
            }

            BuildGrassAssets(shader);

            // 一行证据：批次 96 到底挂着什么。上次就是这里退回成"洋红占位方块 + cube 网格"，
            // 日志里看不出来，只能在玩家截图里看到一片粉红。现在每次建批次都打一遍。
            if (_materials[BatchGrass] != null)
            {
                var gt = _materials[BatchGrass].mainTexture;
                Debug.Log("[地形] 青草批次 " + BatchGrass + "：mesh="
                          + (_batchMeshes[BatchGrass] != null ? _batchMeshes[BatchGrass].name : "null")
                          + " mat=" + _materials[BatchGrass].name
                          + " tex=" + (gt != null ? gt.width + "×" + gt.height : "无"));
            }

            // 建筑放置预览用的半透明材质（复用覆盖层着色器的"实心"模式）
            if (_ghostMat == null)
            {
                var overlayShader = Shader.Find("IronCrown/Overlay");
                if (overlayShader != null)
                {
                    _ghostMat = new Material(overlayShader) { name = "Ghost" };
                    _ghostMat.SetFloat("_Ring", 0f);
                    _ghostMat.SetFloat("_Solid", 1f);
                }
            }
            _ghostBlock = new MaterialPropertyBlock();

            // 着色器不支持实例化时坚决不要走 DrawMeshInstanced：它会静默地什么都不画，
            // 排查起来非常费劲（地图上的兵会整个消失，而控制台一声不响）。
            useInstancing = useInstancing && SupportsInstancing(shader);
        }

        /// <summary>取引擎内置网格；取不到就临时建一个基本体拿它的网格（不依赖资源的兜底）。</summary>
        private static Mesh Builtin(PrimitiveType type)
        {
            string file;
            switch (type)
            {
                case PrimitiveType.Cube: file = "Cube.fbx"; break;
                case PrimitiveType.Capsule: file = "Capsule.fbx"; break;
                case PrimitiveType.Cylinder: file = "Cylinder.fbx"; break;
                case PrimitiveType.Sphere: file = "Sphere.fbx"; break;
                default: file = "Cube.fbx"; break;
            }

            var m = Resources.GetBuiltinResource<Mesh>(file);
            if (m != null) return m;

            var tmp = GameObject.CreatePrimitive(type);
            m = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            return m;
        }

        private static Mesh MeshOr(Mesh m, Mesh fallback) { return m != null ? m : fallback; }

        /// <summary>这张画面档位用到的材质（换档时要逐个销毁）。</summary>
        private readonly System.Collections.Generic.List<Material> _owned = new System.Collections.Generic.List<Material>(64);

        private Material NewMaterial(Shader shader, Color color)
        {
            var m = MakeMaterial(shader, color);
            _owned.Add(m);
            return m;
        }

        private static Material MakeMaterial(Shader shader, Color color)
        {
            var m = new Material(shader);
            m.color = color;
            m.enableInstancing = true;   // DrawMeshInstanced 的必要条件
            return m;
        }

        /// <summary>
        /// 挑一个能用的光照着色器。注意顺序：能实例化的必须排在前面，
        /// 因为 Sprites/Default 虽然永远存在，但它不支持实例化 —— 退到它上面就等于什么都不画。
        /// </summary>
        private static Shader FindLitShader()
        {
            var s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            if (s == null)
            {
                Debug.LogWarning("[IronCrown] 找不到 Standard 着色器（打包时请用 IronCrown/构建 Windows 版，" +
                                 "它会把着色器加进总是包含列表），退到不受光的兜底着色器。");
                s = Shader.Find("Sprites/Default");
            }
            return s;
        }

        /// <summary>Unity 没有公开 API 判断"这个着色器支持不支持 GPU 实例化"，用已知不支持的名单排除。</summary>
        private static bool SupportsInstancing(Shader s)
        {
            if (s == null) return false;
            string n = s.name;
            return n != "Sprites/Default"
                   && n != "UI/Default"
                   && n != "Unlit/Color"
                   && n != "Unlit/Texture"
                   && n != "Hidden/Internal-Colored";
        }

        /// <summary>按系数提亮/压暗，保持色相不变（队伍色不能因为兵种而跑掉）。</summary>
        private static Color Brighten(Color c, float k)
        {
            return new Color(
                Mathf.Clamp01(c.r * k),
                Mathf.Clamp01(c.g * k),
                Mathf.Clamp01(c.b * k),
                c.a);
        }

        /// <summary>
        /// 每 0.25 秒判一次"现在是什么气氛"，喂给 <see cref="MusicPlayer"/>。
        ///
        /// 只看 <see cref="Entity.LastHurtAt"/> 这个时间戳（警报系统用的是同一个数据源），
        /// 不订阅事件、不改模拟状态，所以怎么调都不会影响确定性。
        /// </summary>
        private float _moodTimer;

        /// <summary>
        /// 打完最后一下之后还保持"战斗气氛"几秒。没有这个，最后一个小兵死掉的那一拍
        /// 音乐立刻切回和平曲 —— 改完 2.5 秒淡化之后这种"刚打完就松"反而更明显。
        /// </summary>
        private float _combatHold;
        private int _lastMood = MusicPlayer.MoodPeace;

        private void UpdateMusicMood()
        {
            if (_music == null || _world == null) return;

            _moodTimer -= Time.unscaledDeltaTime;
            if (_moodTimer > 0f) return;
            _moodTimer = 0.25f;

            float now = _world.Time;
            int mood = MusicPlayer.MoodPeace;

            // 主城挨打优先级最高：这时玩家最需要"紧张"的信号
            var castle = _world.NearestCastle(Team.Player, 0f, 0f);
            if (castle != null && castle.Alive && now - castle.LastHurtAt < AlertSystem.AlertWindow)
            {
                mood = MusicPlayer.MoodSiege;
            }
            else
            {
                // 交战：最近 2 秒内有任何单位挨过打（1v1 时必然牵涉玩家自己）
                for (int i = 0; i < _world.Units.Count; i++)
                {
                    var u = _world.Units[i];
                    if (!u.Alive) continue;
                    if (now - u.LastHurtAt < 2f) { mood = MusicPlayer.MoodCombat; break; }
                }
            }

            // 战斗结束后多压 6 秒（避免两波之间音乐来回跳）
            if (mood != MusicPlayer.MoodPeace)
            {
                _combatHold = 6f;
            }
            else if (_combatHold > 0f)
            {
                _combatHold -= 0.25f;
                if (_combatHold > 0f) mood = _lastMood;
            }

            _lastMood = mood;
            _music.SetMood(mood);
        }

        private void Update()
        {
            InputLocked = false;
            if (_world == null) return;
            // 启动分帧还没跑完：读世界/批次会读到 null（见 StartupRoutine）
            if (!_startupDone) return;

            UpdateMusicMood();

            float dt = 1f / Mathf.Max(1f, tickHz);

            _memLogTimer -= Time.unscaledDeltaTime;
            if (_memLogTimer <= 0f)
            {
                _memLogTimer = 30f;
                Debug.Log(string.Format(
                    "[内存] t={0:0}s 工作集={1:0}MB 原生={2:0}MB 保留={3:0}MB 托管={4:0}MB 单位={5} 高清活实例={6} 高清池={7} 本局新实例={8} 高清总实例={9} 累计取池={10} 高清回退={11} VAT={12}",
                    _world.Time, System.Environment.WorkingSet / 1048576.0,
                    UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576.0,
                    UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / 1048576.0,
                    System.GC.GetTotalMemory(false) / 1048576.0,
                    _world.Units.Count, _hdUnits != null ? _hdUnits.LiveCount : 0,
                    _hdUnits != null ? _hdUnits.PoolCount : 0,
                    _hdUnits != null ? _hdUnits.NewInstances : 0,
                    _hdUnits != null ? _hdUnits.TotalCount : 0,
                    _hdUnits != null ? _hdUnits.CreateCalls : 0,
                    _hdUnits != null && _hdUnits.BatchFallback ? 1 : 0,
                    _hdUnits != null && _hdUnits.VatActive ? 1 : 0));
            }

            // 高清池超过预算切批次时说一声，别让玩家以为高清模型忽然丢了。
            if (_hdUnits != null)
            {
                if (_hdUnits.BatchFallback && !_hdFallbackNotified)
                {
                    _hdFallbackNotified = true;
                    if (_hud != null)
                        _hud.FlashMessage("本局新建高清实例达到保护上限 " + GameSettings.HdBudgetLimit
                                          + "：本局改用轻量渲染（设置→显示→高清保护可调）");
                }
                else if (!_hdUnits.BatchFallback) _hdFallbackNotified = false;
            }

            // 设置面板 / 参数面板打开时，游戏快捷键一律不响应（否则改键时会误触发动作）
            bool tuningOpen = _tuning != null && _tuning.IsOpen;
            bool modal = (_settings != null && _settings.IsOpen) || tuningOpen
                         || (_hud != null && _hud.SpeedEditorOpen);
            // 地图编辑器打开时允许镜头缩放/平移：读盘后 _waitingForStart 仍为 true
            // （避免退出编辑器时偷偷开局），以前会把 CameraRig 整个锁死。
            bool editorOpenNow = _editor != null && _editor.IsOpen;
            // 触摸控制器在编辑器里只保留双指平移/缩放；单指交给 MapEditor 绘制（0.322 起手机也能进编辑器）。
            if (_touch != null) _touch.EditorMode = editorOpenNow;
            InputLocked = modal || (_waitingForStart && !editorOpenNow);

            // Android 返回键：地图编辑器打开时先退出编辑器（未保存修改仍由 ExitMapEditor 二次确认）。
            if (DeviceInput.IsTouch && Input.GetKeyDown(KeyCode.Escape) && editorOpenNow)
            {
                ExitMapEditor();
                return;
            }

            // 暂停有两个来源：玩家自己按的（_pauseManual）和"面板开着"（ModalOpen）。
            // 以前只有一个 _paused 布尔，打开设置再关掉会把玩家手动暂停的状态一起吃掉，
            // 而且暂停按钮不会变成"继续"——按钮在说谎。现在统一由 Paused 派生。
            if (Paused != _pauseShown)
            {
                _pauseShown = Paused;
                if (_hud != null) _hud.SetPaused(Paused);
            }
            if (_minimap != null) _minimap.WorldPaused = Paused;

            // 每帧按设置刷新迷雾可见性 —— 但**地图编辑器打开时必须关掉**，
            // 否则这一行会把编辑器里刚关掉的迷雾又打开（表现就是"编辑器一片黑"）。
            if (_fog != null) _fog.SetVisible(!(_editor != null && _editor.IsOpen) && GameSettings.Fog);
            bool editorViewNow = _editor != null && _editor.IsOpen;
            if (_hdUnits != null) _hdUnits.SuppressFog = editorViewNow;
            if (_hdBuildings != null) _hdBuildings.SuppressFog = editorViewNow;

            // 地图编辑器：F9（原来用 E，2026-12-11 把 Q/E 让给"镜头左右转"了；
// 编辑器还有启动页和设置面板两个入口，不靠这个快捷键也能进）
            if (!_waitingForStart && !modal && Input.GetKeyDown(KeyCode.F9))
            {
                ToggleMapEditor();
            }

            // 水面缓慢流动：只改材质的 UV 偏移，没有额外 draw call，也不碰网格（不涨内存）。
            // 没有这一步的话，水面就是一块纯蓝平板 —— 玩家 2026-12-14："山水之类的也不真实"。
            // 旧地形外观不流动（"原来的地形"要原样可切回）。
            if (_terrainMats != null && GameSettings.TerrainLook != 2)
            {
                Vector2 scroll = new Vector2(Time.time * 0.017f, Time.time * 0.011f);
                var wm = _terrainMats[(int)IronCrown.Sim.Terrain.Water];
                if (wm != null) wm.mainTextureOffset = scroll;
            }

            // F4 必须能在参数面板打开时把面板关上；否则 modal 把自己锁死。
            // 设置面板/倍速输入框占着时不允许 F4 再叠一层（tuningOpen 为假时 modal 生效）。
            if (!_waitingForStart && Input.GetKeyDown(KeyCode.F4) && (tuningOpen || !modal))
            {
                ToggleTuning();
            }

            if (!modal && !_waitingForStart)
            {
                if (Input.GetKeyDown(KeyBindings.Get(GameAction.Pause))) TogglePause();
                if (Input.GetKeyDown(KeyBindings.Get(GameAction.ToggleLabels))) CycleLabels();
                if (Input.GetKeyDown(KeyBindings.Get(GameAction.SelectArmy))) SelectAllArmy();
                if (Input.GetKeyDown(KeyBindings.Get(GameAction.SelectOnScreen))) SelectArmyOnScreen();
                if (Input.GetKeyDown(KeyBindings.Get(GameAction.AllAttack))) AllArmyAttack();
                if (Input.GetKeyDown(KeyBindings.Get(GameAction.AllRetreat))) AllArmyRetreat();
                if (Input.GetKeyDown(KeyCode.F3) && _hud != null) _hud.ToggleAiPanel();
            }

            // Android 返回键 = Escape。没有面板时：先取消放置，再切换暂停；
            // 屏幕上没有键盘，返回键不能让我们误以为玩家要退出而直接关掉整局。
            if (DeviceInput.IsTouch && Input.GetKeyDown(KeyCode.Escape) && !_waitingForStart && !modal)
            {
                if (_selection != null && _selection.IsPlacing)
                {
                    _selection.CancelPlacement();
                    return;
                }
                if (_replay == null)
                {
                    TogglePause();
                    return;
                }
            }

            // 截图：F12 存到 persistentDataPath\Screenshots\（不进项目目录）。
            // 看模型/地形/UI 改动到底长什么样时，比"打包再找别人截图"快得多。
            if (Input.GetKeyDown(KeyCode.F12)) CaptureScreenshot();

            // 回放专用按键：1/2/3 换倍速，Esc 退出。平时这些键不占用。
            if (_replay != null && !modal && !_waitingForStart)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) SetSpeed(1f);
                if (Input.GetKeyDown(KeyCode.Alpha2)) SetSpeed(2f);
                if (Input.GetKeyDown(KeyCode.Alpha3)) SetSpeed(4f);
                if (Input.GetKeyDown(KeyCode.Escape)) { ReturnToMenu(); return; }
            }
            if (_replay != null) UpdateReplayBanner();

            float frameSimMs = 0f;
            if (!Paused && !_waitingForStart)
            {
                _acc += Time.deltaTime * _speed * SimulationPacing.Dilation;
                int guard = 0;
                int maxSteps = _speed > 1.5f ? 8 : 4;

                long perfSim = PerfAudit.Start();
                UnityEngine.Profiling.Profiler.BeginSample("IronCrown.Sim.Tick");
                float tSim = Time.realtimeSinceStartup;
                while (_acc >= dt && guard < maxSteps)
                {
                    if (_replay != null)
                    {
                        // 回放：由 ReplayRunner 推进（它会先执行这一 tick 的指令再 tick）。
                        // 录像长度之外再留 2 秒，等最后一波打完。
                        if (_replay.Tick >= _replay.Replay.TickCount + 40) break;
                        _replay.Step();
                    }
                    else
                    {
                        _world.Tick(dt);
                    }
                    _acc -= dt;
                    guard++;
                }
                UnityEngine.Profiling.Profiler.EndSample();
                PerfAudit.Add(PerfAudit.Sim, perfSim);
                float simElapsedMs = (Time.realtimeSinceStartup - tSim) * 1000f;
                frameSimMs = simElapsedMs;
                _statSimMs += simElapsedMs;
                if (guard > 0)
                    SimulationPacing.Update(simElapsedMs / guard, _speed, Time.unscaledDeltaTime);
                if (guard >= maxSteps) _acc = 0f;

                // 事件交给音效/粒子，然后清空
                if (_world.Events.Count > 0)
                {
                    long perfSfx = PerfAudit.Start();
                    if (_sfx != null) _sfx.Consume(_world);
                    PerfAudit.Add(PerfAudit.Sfx, perfSfx);
                    long perfFx = PerfAudit.Start();
                    if (_fx != null) _fx.Consume(_world);
                    PerfAudit.Add(PerfAudit.Particles, perfFx);
                    long perfArrows = PerfAudit.Start();
                    if (_arrows != null) _arrows.Consume(_world);
                    PerfAudit.Add(PerfAudit.Arrows, perfArrows);
                    _world.Events.Clear();
                }
            }

            // 分出胜负：先存录像（面板上才有「再看一遍」可点），再弹一次结算面板
            if (_world.GameOver && !_endShown && _end != null)
            {
                _endShown = true;
                string saved = SaveReplay();
                _end.Show(_world, saved);
            }

            float alpha = Mathf.Clamp01(_acc / dt);
            // 可见高模兵的预算：沿用「高清保护」档位（0=关闭）。只收紧可见外圈，
            // 批次层用同一个 HdLod.Near 判断，所以降级单位不会消失、也不会双画。
            HdLod.UpdateBudget(_world, _rig, _cam, editorViewNow, GameSettings.HdBudgetLimit);

            UnityEngine.Profiling.Profiler.BeginSample("IronCrown.Render");
            float tRnd = Time.realtimeSinceStartup;
            RenderStats.BeginFrame();
            long perfRender = PerfAudit.Start();
            RenderBatches(alpha);
            PerfAudit.Add(PerfAudit.RenderBatches, perfRender);
            if (_overlay != null) _overlay.Draw(_world, _selection);
            DrawPlacementGhost();
            UnityEngine.Profiling.Profiler.EndSample();
            float renderMs = (Time.realtimeSinceStartup - tRnd) * 1000f;
            _statRenderMs += renderMs;
            _statFrames++;
            if (!_waitingForStart)
            {
                float dtMs = Time.unscaledDeltaTime * 1000f;
                _visTimer += Time.unscaledDeltaTime;
                _visFrames++;
                _visFrameMsSum += dtMs;
                _visSimMsSum += frameSimMs;
                if (_visTimer >= 2f)
                {
                    int frames = Mathf.Max(1, _visFrames);
                    float avgFrameMs = _visFrameMsSum / frames;
                    float avgSimMs = _visSimMsSum / frames;
                    float avgVisualMs = Mathf.Max(0f, avgFrameMs - avgSimMs);
                    ResetVisualScalerSample();
                    if (VisualQualityScaler.Enabled
                        && PerformanceProfile.ResolveCurrent().Requested == PerformanceProfile.Auto)
                        VisualQualityScaler.Observe(avgFrameMs, avgVisualMs);
                    else
                        VisualQualityScaler.Reset();
                }
            }

            if (_shotPath != null && _diagFrames++ == 120) LogRenderDiagnostics();

            LogRenderStatsSample();
        }

        // ---------------- 渲染开销采样 ----------------
        //
        // 这台机器上不能随便起 exe 看 Frame Debugger（有过把桌面卡死的先例），所以把
        // 每帧的绘制调用数写进日志：玩家正常玩一局，把 exe 目录的 Player.log 发回来就能分析。
        // 每局每 10 秒一条；tick > 30ms 时在当前采样窗内立即补一条（同一慢段不刷屏）。

        private float _statTimer;
        private bool _statSlowArmed = true;
        /// <summary>这一段采样窗口里最长的一帧（ms）——均值好看、峰值难看，是两个问题。</summary>
        private float _statPeakMs;
        /// <summary>窗口内累计的模拟 / 渲染耗时（ms），用来判断帧时间花在哪。</summary>
        private float _statSimMs, _statRenderMs;
        private int _statFrames;
        private int _renderStatsLogCount;
        // 全场景 FindObjectsOfType<Renderer> 很贵，只约每60s刷新一次统计；否则复用上次值。
        private int _statRendererScanCountdown;
        private int _statRendererCount, _statMaterialSlotCount, _statShadowRendererCount;
        // 视觉自适应单独按 2 秒窗采样；只统计实时帧和渲染时间，用于决定是否收紧纯视觉开销。
        private float _visTimer, _visFrameMsSum, _visSimMsSum;
        private int _visFrames;
        private float _measureSeconds = 5f;
        private int _measureWindows = 2;
        private int _labelRounds = 2;
        private readonly List<float> _measureDeltas = new List<float>(8192);
        private readonly FrameTiming[] _measureFrameTimings = new FrameTiming[1];
        private readonly Plane[] _batchFrustum = new Plane[6];
        private ProfilerRecorder _drawCallsRecorder, _setPassRecorder, _batchesRecorder, _verticesRecorder;

        private void ResetVisualScalerSample()
        {
            _visTimer = 0f;
            _visFrameMsSum = 0f;
            _visSimMsSum = 0f;
            _visFrames = 0;
        }

        private void LogRenderStatsSample()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            if (ms > _statPeakMs) _statPeakMs = ms;

            _statTimer += Time.unscaledDeltaTime;
            bool slow = _world != null && _world.LastTickMs > 30f;
            bool slowTrigger = slow && _statSlowArmed;
            if (_statTimer < 10f && !slowTrigger) return;

            // 统计真实渲染器开销：高清楼每栋 7 个材质，这些都不在 DrawMeshInstanced 的计数里，
            // 只看"批次数"会以为只有 3 个 draw call（2026-12-13 那次就是这么被误导的）。
            // 这个扫描会遍历每座建筑/单位的 Renderer，不能每10s做一次：60s一次即可，
            // 中间用缓存值（诊断统计，精确到分钟不影响判断）。
            if (_statRendererScanCountdown <= 0)
            {
                int rend = 0, slots = 0, shadows = 0;
                var all = Object.FindObjectsOfType<Renderer>();
                for (int i = 0; i < all.Length; i++)
                {
                    var r = all[i];
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    rend++;
                    var mats = r.sharedMaterials;
                    slots += mats.Length;
                    if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) shadows++;
                }
                _statRendererCount = rend;
                _statMaterialSlotCount = slots;
                _statShadowRendererCount = shadows;
                _statRendererScanCountdown = 5;
            }
            else
            {
                _statRendererScanCountdown--;
            }
            int rendererCount = _statRendererCount;
            int materialSlots = _statMaterialSlotCount;
            int shadowRenderers = _statShadowRendererCount;

            _statTimer = 0f;
            // 慢 tick 触发后先撤掉“立即补报”，避免持续卡顿时每帧写日志；
            // 下一次正常 10 秒窗口会重新上膛。
            _statSlowArmed = !slow;

            int frames = Mathf.Max(1, _statFrames);
            float simAvg = _statSimMs / frames;
            float renAvg = _statRenderMs / frames;
            float totalMs = Time.smoothDeltaTime * 1000f;
            float otherAvg = Mathf.Max(0f, totalMs - simAvg - renAvg);
            int peasants = 0, army = 0;
            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;
                if (u.Type == UnitType.Peasant) peasants++;
                else army++;
            }

            Debug.Log(string.Format(
                "[渲染统计] {0:0.0}s  FPS {1:0}  帧 {2:0.00} ms  峰值 {3:0.0} ms  模拟 {4:0.00}  渲染 {5:0.00}  其余 {6:0.00}  渲染器 {7}（材质槽 {8}，投影对象 {9}）  批次 {10}（实例 {11}）  单次 {12}  单位 {13}  建筑 {14}  高清兵 {15}  高清楼 {16}  风格 {17}/{18}  投影批次 {19}（{20}）  标签 {21}（{22} 个活跃）  末tick {23:0.0}（单 {24:0.0} 分 {25:0.0} 路 {26:0.0} AI {27:0.0} 余 {28:0.0} 前 {29:0.0} 后 {30:0.0}）  实速 {31:0.00}×（设 {32:0.##}×）  画质L{33}  农民 {34}  军队 {35}  农民路径 版清 {36} / 可复用 {37}  A*实际 {38} / 原始格 {39} / 超长跳过 {40}  聚焦 {41} / 后台 {42}  高清楼批调用 {43}（部件实例 {44}）  总绘制 {45}  SetPass {46}  总批 {47}",
                _world.Time,
                1f / Mathf.Max(0.0001f, Time.smoothDeltaTime),
                totalMs,
                _statPeakMs,
                simAvg, renAvg, otherAvg,
                rendererCount, materialSlots, shadowRenderers,
                RenderStats.LastInstancedCalls, RenderStats.LastInstances, RenderStats.LastMeshCalls,
                _world.Units.Count, _world.Buildings.Count,
                _hdUnits != null ? _hdUnits.LiveCount : 0,
                _hdBuildings != null ? _hdBuildings.LiveCount : 0,
                RenderStyle.Names[RenderStyle.Clamp(GameSettings.RenderStyle)],
                GameSettings.BuildStyleNames[Mathf.Clamp(GameSettings.BuildStyle, 0,
                    GameSettings.BuildStyleNames.Length - 1)],
                RenderStats.LastShadowCalls, RenderStats.LastShadowInstances,
                _labels != null ? _labels.Mode.ToString() : "-",
                _labels != null ? _labels.ActiveCount : 0,
                _world.LastTickMs, _world.MsUnits, _world.MsSeparate, _world.MsPath,
                _world.MsAi, _world.MsOther, _world.MsPreMs, _world.MsPostMs,
                SimulationPacing.EffectiveRate(_speed), _speed, VisualQualityScaler.Level,
                peasants, army, _world.WorkerVersionClears,
                _world.WorkerVersionReusable, _world.Paths.Searches,
                _world.Paths.RawCacheHits, _world.Paths.RawCacheSkipsLong,
                Application.isFocused, Application.runInBackground,
                _hdBuildings != null ? _hdBuildings.LastDrawCalls : 0,
                _hdBuildings != null ? _hdBuildings.LastPartInstances : 0,
                _drawCallsRecorder.Valid ? _drawCallsRecorder.LastValue : -1,
                _setPassRecorder.Valid ? _setPassRecorder.LastValue : -1,
                _batchesRecorder.Valid ? _batchesRecorder.LastValue : -1));
            _renderStatsLogCount++;
            _statPeakMs = 0f;
            _statSimMs = 0f;
            _statRenderMs = 0f;
            _statFrames = 0;
        }

        // ---------------- 渲染 ----------------

        private void RenderBatches(float alpha = 0f)
        {
            for (int i = 0; i < BatchCount; i++)
            {
                _batchCount[i] = 0;
                _nearBatchCount[i] = 0;
            }
            _writeNear = false;

            // 地图编辑器里必须看见**整张图**。迷雾只是"不画"，但逻辑上的可见/已探索格子
            // 开局时只覆盖自家基地周围，所以下面几处按迷雾裁剪的判断在编辑器里要全部跳过 ——
            // 否则表现就是"资源点没有、对方主城没有，只有自己家门口那一圈"（用户实测）。
            bool editorView = _editor != null && _editor.IsOpen;
            // 高清兵超过预算时 HdUnits 会切到批次渲染；这时批次层不能再跳过单位，否则整支军队消失。
            bool hdUnitView = _hdUnits != null && _hdUnits.Ready && !_hdUnits.BatchFallback
                              && _shapes != null && _shapes.Style == RenderStyle.Hd;
            bool hdBuildView = _hdBuildings != null && _hdBuildings.Ready
                               && _shapes != null && _shapes.BuildStyle == BuildingStyle.Hd;
            // 高清模型不直接进 shadow map（SkinnedMeshRenderer 逐只投影很贵）；
            // 开阴影时继续把它们塞进批次，只以 ShadowsOnly 画低模代理阴影。
            bool shadowProxy = VisualQualityScaler.EffectiveShadows && useInstancing && SystemInfo.supportsInstancing;
            // 批次层是 DrawMeshInstanced，没有引擎逐实例视锥裁剪；远景低模兵和 HD 阴影代理
            // 如果不自己裁，会把屏幕外的军队/建筑也提交给 GPU。这里用相机真实视锥裁剪。
            bool batchCull = !editorView && _cam != null;
            if (batchCull) GeometryUtility.CalculateFrustumPlanes(_cam, _batchFrustum);
            // 距离预筛：在相机对角包围圆外再留10m，之后仍做精确视锥 AABB。
            // 这一步省掉屏幕外几千个单位/建筑的迷雾查询、LOD 判断和矩阵分配。
            bool viewCull = batchCull && _rig != null;
            float viewR2 = 0f, viewShadowR2 = 0f;
            if (viewCull)
            {
                float hw = _rig.Zoom * Mathf.Max(0.1f, _cam.aspect);
                float hz = _rig.Zoom / Mathf.Max(0.2f, Mathf.Sin(_rig.pitch * Mathf.Deg2Rad));
                float viewR = Mathf.Sqrt(hw * hw + hz * hz) + 10f;
                viewR2 = viewR * viewR;
                float shadowR = viewR + 8f;
                viewShadowR2 = shadowR * shadowR;
            }

            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;
                if (viewCull)
                {
                    float dx = u.X - _rig.FocusX;
                    float dz = u.Z - _rig.FocusZ;
                    if (dx * dx + dz * dz > viewR2) continue;
                }

                // 战争迷雾：看不见的敌人不渲染（迷雾**关掉**时要全都能看见）
                if (!editorView && !FogOff && u.Team != Team.Player && !_world.IsVisible(u.X, u.Z)) continue;

                // 距离 LOD：近景高清；远景进普通批次主画面；近景只有阴影时才进 near 代理批。
                bool nearHd = hdUnitView && HdLod.Near(_rig, _cam, u.X, u.Z, editorView);
                // VAT 的兵自己投高模影子（HdVatRenderer 用 ShadowCastingMode.On），
                // 不能再同时投一份低模胶囊代理阴影——否则既重复，又把形状糊成椭圆。
                // VAT 只有在自己还能投阴影时才独占近景单位；超过 VAT 阴影预算后，
                // 画面仍由 VAT 画，但阴影让给下面的低模 ShadowsOnly 代理。
                if (nearHd && ((_hdUnits.VatActive && _hdUnits.VatShadowsActive) || !shadowProxy)) continue;
                int k = (int)u.Type;
                bool selected = _selection != null && _selection.IsSelected(u.Id);
                if (nearHd) selected = false;   // 代理阴影不需要按选中态拆批次
                int slot = UnitSlot(SideGroup(u.Team), selected, u.Type);

                float x = Mathf.Lerp(u.PrevX, u.X, alpha);
                float z = Mathf.Lerp(u.PrevZ, u.Z, alpha);
                float h = u.Def.Height * TypeHeight[k];
                float w = u.Radius * 2f * TypeWidth[k];
                if (!nearHd && batchCull)
                {
                    var ub = new Bounds(new Vector3(x, h * 0.5f, z),
                        new Vector3(w + 2f, h + 2f, w + 2f));
                    if (!GeometryUtility.TestPlanesAABB(_batchFrustum, ub)) continue;
                }
                // 程序化动画：移动时上下颠一下（没有骨骼资源时的替代方案）
                float bob = 0f;
                if (u.State == UnitState.Moving)
                {
                    float phase = (u.Id % 16) * 0.4f;
                    bob = Mathf.Abs(Mathf.Sin(Time.time * 9f + phase)) * 0.1f;
                }

                Vector3 bodyScale = _shapes != null ? _shapes.UnitBodyScale[k] : Vector3.one;
                _writeNear = nearHd;
                Add(UnitBodyBatch(slot),
                    new Vector3(x, h * 0.5f + bob, z),
                    new Vector3(w * bodyScale.x, h * bodyScale.y, w * bodyScale.z));

                // 标志物部件（盾 / 箭袋 / 骑手）。极简档没有部件，对应批次永远是空的。
                if (_shapes != null && _shapes.UnitPart[k] != null)
                {
                    Vector3 partScale;
                    if (ShapeLayout.UnitPartScale(k, h, w, out partScale, _shapes.Style))
                    {
                        Add(UnitPartBatch(slot),
                            ShapeLayout.UnitPartPos(u.Type, x, z, h, w, bob, _shapes.Style),
                            partScale);
                    }
                }

                // 手上的东西：草帽 / 剑 / 弓 / 长枪。远看是一小撮颜色，近看能分清兵种。
                AddEquipment(u, x, z, h, w, bob);
                _writeNear = false;
            }

            // 非高清档才由批次层画倒下的兵；高清档（含 VAT）自己负责尸体，
            // 否则 VAT 模式下 0.35 秒尸体是低模几何体，正是玩家看到的“死亡冒方块”。
            if (!hdUnitView)
            {
                for (int i = 0; i < _world.Remains.Count; i++)
                {
                    var du = _world.Remains[i] as Unit;
                    if (du == null) continue;
                    if (!editorView && !FogOff && du.Team != Team.Player && !_world.IsVisible(du.X, du.Z)) continue;
                    float et = (_world.Time - du.DiedAt) / HdUnits.CorpseSeconds;
                    if (et >= 1f) continue;   // 动画走完就别再画画完的尸体，否则看起来又多停了一段
                    et = Mathf.Clamp01(et);
                    float ee = et * et * (3f - 2f * et);
                    int k = (int)du.Type;
                    int slot = UnitSlot(SideGroup(du.Team), false, du.Type);
                    float h = du.Def.Height * TypeHeight[k];
                    float w = du.Radius * 2f * TypeWidth[k];
                    Vector3 bodyScale = _shapes != null ? _shapes.UnitBodyScale[k] : Vector3.one;
                    var rot = Quaternion.AngleAxis(90f * ee, Vector3.right);
                    Add(UnitBodyBatch(slot),
                        new Vector3(du.X, h * 0.5f - 0.3f * ee, du.Z),
                        new Vector3(w * bodyScale.x, h * bodyScale.y, w * bodyScale.z), rot);
                }
            }

            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive) continue;
                if (viewCull)
                {
                    float dx = b.X - _rig.FocusX;
                    float dz = b.Z - _rig.FocusZ;
                    if (dx * dx + dz * dz > viewShadowR2) continue;
                }

                // 高清建筑档：主画面交给 HdBuildings；开阴影时仍进批次做 ShadowsOnly 阴影代理。
                if (hdBuildView && !shadowProxy) continue;
                // HD 投影代理同样按高清可见半径裁；20m 余量已足够覆盖楼高 8m 的短影子，
                // 屏幕外几千栋楼的阴影代理没必要每帧提交（旧版会把全图建筑都塞进 shadow pass）。
                if (hdBuildView && !HdLod.Near(_rig, _cam, b.X, b.Z, editorView)) continue;
                if (!editorView && !FogOff && b.Team != Team.Player && !_world.IsVisible(b.X, b.Z)) continue;

                int side = Mathf.Clamp(SideOf(b.Team), 0, 2);
                float size = b.Def.Footprint;
                float full = BuildingVisualHeight(b.Type);
                float h = Mathf.Lerp(0.35f, full, Mathf.Clamp01(b.Progress));

                var center = new Vector3(b.X, h * 0.5f, b.Z);
                int art = BuildingArtType(b.Type);
                Vector3 bodyScale = _shapes != null ? _shapes.BuildBodyScale[art] : Vector3.one;
                Add(BuildingBodyBatch(side, (BuildingType)art), center,
                    new Vector3(size * bodyScale.x, h * bodyScale.y, size * bodyScale.z));

                // 附加件（塔楼 / 屋顶 / 垛口 / 圆顶）：**建好了才出现**，
                // 这样"半成品是个矮方块、完工时长出屋顶"本身就是一个进度提示。
                if (_shapes != null && _shapes.BuildPart[art] != null && b.Progress >= 1f)
                {
                    Vector3 ppos, pscale;
                    Quaternion prot;
                    if (ShapeLayout.BuildingPart((BuildingType)art, center, h, size, out ppos, out pscale, out prot))
                        Add(BuildingPartBatch(side, (BuildingType)art), ppos, pscale, prot);
                }
            }

            // 非高清档：被打掉/拆掉的建筑压扁下沉（高清档由 HdBuildings 播）。
            if (!hdBuildView)
            {
                for (int i = 0; i < _world.Remains.Count; i++)
                {
                    var db = _world.Remains[i] as Building;
                    if (db == null) continue;
                    if (!editorView && !FogOff && db.Team != Team.Player && !_world.IsVisible(db.X, db.Z)) continue;
                    float et = (_world.Time - db.DiedAt) / HdBuildings.CollapseSeconds;
                    if (et >= 1f) continue;
                    et = Mathf.Clamp01(et);
                    float ee = et * et * (3f - 2f * et);
                    int side = SideOf(db.Team) == 0 ? 0 : 1;
                    float size = db.Def.Footprint;
                    float full = BuildingVisualHeight(db.Type);
                    float h = full * (1f - 0.85f * ee);
                    var center = new Vector3(db.X, h * 0.5f, db.Z);
                    int dart = BuildingArtType(db.Type);
                    Vector3 bodyScale = _shapes != null ? _shapes.BuildBodyScale[dart] : Vector3.one;
                    Add(BuildingBodyBatch(side, (BuildingType)dart), center,
                        new Vector3(size * (1f + 0.12f * ee) * bodyScale.x, h * bodyScale.y,
                                    size * (1f + 0.12f * ee) * bodyScale.z));
                }
            }

            for (int i = 0; i < _world.Nodes.Count; i++)
            {
                var n = _world.Nodes[i];
                if (viewCull)
                {
                    float dx = n.X - _rig.FocusX;
                    float dz = n.Z - _rig.FocusZ;
                    if (dx * dx + dz * dz > viewShadowR2) continue;
                }
                bool deadNode = !n.Alive;
                float nodeT = deadNode && n.DiedAt >= 0f
                    ? Mathf.Clamp01((_world.Time - n.DiedAt) / 0.9f) : 0f;
                if (deadNode && nodeT >= 1f) continue;
                // 资源点也要服从"迷雾关掉"：以前漏了这一处，关掉迷雾后兵和建筑都看得见、
                // 只有地图上的金矿/树/石料还是不出现（玩家实测）。
                if (!editorView && !FogOff && !_world.IsExplored(n.X, n.Z)) continue;

                int batch = n.Kind == ResType.Gold ? BatchGold
                          : (n.Kind == ResType.Wood ? BatchWood : BatchStone);
                float scale = n.Kind == ResType.Gold ? 1.0f : (n.Kind == ResType.Wood ? 1.4f : 1.15f);
                int ri = n.Kind == ResType.Gold ? 0 : (n.Kind == ResType.Wood ? 1 : 2);
                Vector3 rs = _shapes != null ? _shapes.ResScale[ri] : Vector3.one;
                // 资源模型（树/石/矿）是"底面贴地、总高 1 m、XZ 保持真实比例"，所以**等比**
                // 缩放到目标米数：只拉 Y 会把树拉成一根细杆（冠幅和高度必须一起长）。
                // 内置几何体还是老的那一套。
                bool model = _resModel[ri];
                // 采空过渡：树倒下/缩没，石矿金矿下沉缩没（玩家 2026-12-14："资源枯竭动画"）。
                float nodeShrink = deadNode ? (1f - 0.6f * nodeT) : 1f;
                float nodeSink = deadNode ? -0.35f * nodeT : 0f;
                if (model)
                {
                    float s = _resScale[ri] * nodeShrink;
                    // 同一份网格要实例化几十份。全用 0° 时相邻节点看起来就是"复制粘贴"——
                    // 中央金矿簇只隔 2 m，四块石头叠在一起时尤其明显（2026-12-14 实测预览）。
                    // 按格子坐标取一个稳定偏航角：同一局每次都一样，录像回放也不会变。
                    int hash = (Mathf.RoundToInt(n.X) * 397) ^ (Mathf.RoundToInt(n.Z) * 7919);
                    float yaw = (hash & 1023) * (360f / 1024f);
                    var q = Quaternion.Euler(0f, yaw, 0f);
                    if (deadNode && n.Kind == ResType.Wood)
                        q = q * Quaternion.AngleAxis(65f * nodeT, Vector3.right);
                    Add(batch, new Vector3(n.X, nodeSink, n.Z), new Vector3(s, s, s), q);
                }
                else
                {
                    float ns = scale * nodeShrink;
                    Add(batch, new Vector3(n.X, 0.5f * nodeShrink + nodeSink, n.Z),
                        new Vector3(ns * rs.x, 1.0f * nodeShrink * rs.y, ns * rs.z));
                }
            }

            // 青草：只在草地格子上长，每 3 格长一丛（哈希决定，同一张图每次都一样）。
            // 站在草地上没有草，是玩家 2026-12-14 直接点名的："能不能加点青草"。
            // 旧地形外观里不撒草 —— "原来的地形"要能原样切回来。
            if (GameSettings.TerrainLook == 1 && _grassMesh != null && _grassMat != null)
            {
                var map = _world.Map;
                int gsize = map.Size;
                float ghalf = gsize * 0.5f;
                // 大图降低草丛密度：256 图如果仍按一半草地撒，约 3.3 万丛，
                // 2026-12-19 实机 FPS 掉到 6。128 以下保持原密度，192 起逐级稀疏，
                // 但草仍会分布到全图（不是按扫描顺序截断）。
                // 2026-12-22 性能优化：草是透明面片，实机 256 图曾掉到 6 FPS。
                // 所有地图再稀疏一档（约减半）；草仍铺满全图，只是更疏，远处更不显眼。
                int grassMask = gsize <= 128 ? 3 : (gsize <= 192 ? 7 : 15);
                // 再按镜头视野裁掉屏幕外的草：RenderBatches 每帧重建，相机移动后草会跟上。
                // 不裁的话，即使 256 图已经降了密度，全图 8~9 千丛仍然全部提交。
                float grassCullR = float.MaxValue;
                if (_rig != null && _cam != null)
                {
                    float hw = _rig.Zoom * Mathf.Max(0.1f, _cam.aspect);
                    float hz = _rig.Zoom / Mathf.Max(0.2f, Mathf.Sin(_rig.pitch * Mathf.Deg2Rad));
                    grassCullR = Mathf.Min(48f, Mathf.Sqrt(hw * hw + hz * hz) + 6f);
                }
                // 只扫镜头焦距±半径的方形区域；旧版每帧扫整张256×256=65,536格，
                // 虽然后面有圆形裁剪，前面的网格循环与 GetTerrain 仍要全付。
                int gy0 = 0, gy1 = gsize - 1, gx0 = 0, gx1 = gsize - 1;
                if (grassCullR < 1e8f)
                {
                    int cellR = Mathf.CeilToInt(grassCullR) + 2;
                    int fgx = Mathf.FloorToInt(_rig.FocusX + ghalf);
                    int fgy = Mathf.FloorToInt(_rig.FocusZ + ghalf);
                    gx0 = Mathf.Clamp(fgx - cellR, 0, gsize - 1);
                    gx1 = Mathf.Clamp(fgx + cellR, 0, gsize - 1);
                    gy0 = Mathf.Clamp(fgy - cellR, 0, gsize - 1);
                    gy1 = Mathf.Clamp(fgy + cellR, 0, gsize - 1);
                }
                for (int gy = gy0; gy <= gy1; gy++)
                {
                    for (int gx = gx0; gx <= gx1; gx++)
                    {
                        if (map.GetTerrain(gx, gy) != IronCrown.Sim.Terrain.Grass) continue;
                        uint gh = Hash(gx, gy);
                        if (((int)gh & grassMask) != 0) continue;
                        // 抖动到格子里的随机一点，不要笔直排队
                        float jx = ((gh >> 8) & 0xFF) / 255f;
                        float jz = ((gh >> 16) & 0xFF) / 255f;
                        float wx = gx + jx - ghalf;
                        float wz = gy + jz - ghalf;
                        if (grassCullR < 1e9f)
                        {
                            float cdx = wx - _rig.FocusX, cdz = wz - _rig.FocusZ;
                            if (cdx * cdx + cdz * cdz > grassCullR * grassCullR) continue;
                        }
                        if (!editorView && !FogOff && !_world.IsExplored(wx, wz)) continue;
                        float gs2 = 0.80f + ((gh >> 24) & 0xFF) / 255f * 0.55f;
                        float gyaw = ((gh >> 4) & 0xFF) * (360f / 256f);
                        Add(BatchGrass, new Vector3(wx, 0f, wz),
                            new Vector3(gs2, gs2 * (0.85f + ((gh >> 12) & 0xFF) / 255f * 0.4f), gs2),
                            Quaternion.Euler(0f, gyaw, 0f));
                    }
                }
            }

            if (!_resDiagDone && DeviceInput.IsAndroid && _world != null && _world.Time >= 0.5f)
            {
                _resDiagDone = true;
                Debug.Log("[资源] Android 资源批次 金=" + _batchCount[BatchGold] + " 树=" + _batchCount[BatchWood]
                          + " 石=" + _batchCount[BatchStone] + " 节点总数=" + _world.Nodes.Count
                          + " 模型=" + _resModel[0] + "/" + _resModel[1] + "/" + _resModel[2]
                          + " 专用shader=" + _resAndroidShader + " useInstancing=" + useInstancing
                          + " supportsInstancing=" + SystemInfo.supportsInstancing
                          + " gfx=" + SystemInfo.graphicsDeviceType
                          + " render=" + SystemInfo.graphicsDeviceName);
            }

            for (int i = 0; i < BatchCount; i++)
            {
                int count = _batchCount[i];
                if (count == 0) continue;
                bool casts = VisualQualityScaler.EffectiveShadows && i != BatchGrass;
                if (casts) RenderStats.AddShadow(count);
                // Android 资源点强制逐对象 DrawMesh：不依赖 Standard 的 INSTANCING_ON 变体（0.324 资源不可见修复）。
                bool resourceObjectDraw = DeviceInput.IsAndroid
                                          && i >= RenderBatchLayout.Gold && i <= RenderBatchLayout.Stone;
                if (useInstancing && SystemInfo.supportsInstancing && !resourceObjectDraw)
                {
                    bool shadowsOnly = shadowProxy && hdBuildView
                                       && i >= RenderBatchLayout.BuildingBase && i < RenderBatchLayout.Gold;
                    var castMode = !casts ? UnityEngine.Rendering.ShadowCastingMode.Off
                        : (shadowsOnly ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly
                            : UnityEngine.Rendering.ShadowCastingMode.On);
                    bool receive = VisualQualityScaler.EffectiveShadows && !shadowsOnly && i != BatchGrass;
                    RenderStats.AddInstanced(count);
                    DrawInstancedBatch(_batchMeshes[i], _materials[i], _batches[i], count, castMode, receive);
                }
                else
                {
                    RenderStats.AddMesh(count);
                    for (int k = 0; k < count; k++)
                        Graphics.DrawMesh(_batchMeshes[i], _batches[i][k], _materials[i], 0);
                }
            }

            // 近景高清兵的阴影代理：它们不在普通单位批里（HdUnits 负责主画面），
            // 单独以 ShadowsOnly 提交，避免和远景批次混在一次 cast mode 里。
            if (shadowProxy)
            {
                for (int i = 0; i < RenderBatchLayout.BuildingBase; i++)
                {
                    int count = _nearBatchCount[i];
                    if (count == 0) continue;
                    RenderStats.AddShadow(count);
                    DrawInstancedBatch(_batchMeshes[i], _materials[i], _nearBatches[i], count,
                        UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly, false);
                }
            }
        }

        /// <summary>
        /// Graphics.DrawMeshInstanced 的单次上限约 1023 个实例。青草在 192×192/256×256 图上
        /// 有 1.8~3.3 万丛，旧代码一次塞 4096 个会把后半张图（或整批）截掉；这里按1023分块，
        /// 既能让草铺满全图，也不超过 API 上限。
        /// </summary>
        private void DrawInstancedBatch(Mesh mesh, Material mat, Matrix4x4[] src, int count,
            UnityEngine.Rendering.ShadowCastingMode castMode, bool receive)
        {
            if (count <= 1023)
            {
                Graphics.DrawMeshInstanced(mesh, 0, mat, src, count, null, castMode, receive, 0, null);
                return;
            }
            if (_instChunk == null || _instChunk.Length < 1023) _instChunk = new Matrix4x4[1023];
            for (int start = 0; start < count; start += 1023)
            {
                int n = Mathf.Min(1023, count - start);
                System.Array.Copy(src, start, _instChunk, 0, n);
                Graphics.DrawMeshInstanced(mesh, 0, mat, _instChunk, n, null, castMode, receive, 0, null);
            }
        }

        /// <summary>建筑的视觉高度。放置预览、血条高度都用这一份，保证"预览多高、建好就多高"。</summary>
        public static float BuildingVisualHeight(BuildingType type)
        {
            switch (type)
            {
                case BuildingType.Castle: return 3.4f;
                case BuildingType.Barracks: return 2.2f;
                case BuildingType.House: return 1.5f;
                case BuildingType.Farm: return 0.5f;
                case BuildingType.Tower: return 3.8f;
                case BuildingType.Watchtower: return 3.2f;
                case BuildingType.Wall: return 2.0f;
                default: return 1.5f;
            }
        }

        /// <summary>瞭望塔复用箭塔的批次/模型槽，但用更矮的视觉高度和 1×1 占地。</summary>
        private static int BuildingArtType(BuildingType type)
        {
            return type == BuildingType.Watchtower ? (int)BuildingType.Tower : (int)type;
        }

        /// <summary>
        /// 放置预览：鼠标指着哪一格，就在那里画一个半透明方块。
        /// 绿色 = 能放，红色 = 不能放（地形挡着或资源不够）。
        /// </summary>
        private void DrawPlacementGhost()
        {
            if (_ghostMat == null || _selection == null || _cubeMesh == null) return;

            BuildingType type;
            int gx, gy;
            bool valid;
            if (!_selection.TryGetPlacePreview(out type, out gx, out gy, out valid)) return;

            var def = Defs.Building(type);
            float h = BuildingVisualHeight(type);

            float wx, wz;
            BuildingFootprint.CenterWorld(_world.Map, type, gx, gy, out wx, out wz);

            _ghostBlock.SetVector("_Color",
                valid ? UiTheme.PlacementValid : UiTheme.PlacementInvalid);

            var m = Matrix4x4.TRS(new Vector3(wx, h * 0.5f, wz), Quaternion.identity,
                new Vector3(def.Footprint, h, def.Footprint));
            RenderStats.AddMesh();
            Graphics.DrawMesh(_cubeMesh, m, _ghostMat, 0, _cam, 0, _ghostBlock);
        }

        private void Add(int batch, Vector3 pos, Vector3 scale)
        {
            Add(batch, pos, scale, Quaternion.identity);
        }

        private void Add(int batch, Vector3 pos, Vector3 scale, Quaternion rot)
        {
            if (_writeNear)
            {
                var near = _nearBatches[batch];
                if (near == null) { _writeNear = false; return; }
                int cn = _nearBatchCount[batch];
                if (cn >= near.Length) return;
                near[cn] = Matrix4x4.TRS(pos, rot, scale);
                _nearBatchCount[batch] = cn + 1;
                return;
            }
            int c = _batchCount[batch];
            if (c >= _batches[batch].Length) return;
            _batches[batch][c] = Matrix4x4.TRS(pos, rot, scale);
            _batchCount[batch] = c + 1;
        }

        /// <summary>
        /// 兵种的"标志物"。这是没有美术资源时最省的做法：
        /// 农民一顶草帽（一群人里最先看到的就是它），步兵一把剑，弓兵一张弓，长枪兵一根长枪。
        /// </summary>
        private void AddEquipment(Unit u, float x, float z, float h, float w, float bob)
        {
            if (_shapes == null) return;

            int k = (int)u.Type;
            if (_shapes.UnitEquip[k] == null) return;   // 骑兵两手空空（骑手部件在马背上）

            Vector3 es = _shapes.UnitEquipScale[k];
            int batch = EquipBatch(u.Type);

            switch (u.Type)
            {
                case UnitType.Peasant:
                    Add(batch, new Vector3(x, h * 0.94f + bob, z),
                        new Vector3(w * 1.5f * es.x, h * 0.14f * es.y, w * 1.5f * es.z));
                    break;
                case UnitType.Soldier:
                    AddWeapon(batch, x, z, h, w, bob, es, 0.62f, 0.09f);
                    break;
                case UnitType.Archer:
                    AddWeapon(batch, x, z, h, w, bob, es, 0.58f, 0.06f);
                    break;
                case UnitType.Spearman:
                    AddWeapon(batch, x, z, h, w, bob, es, 1.50f, 0.06f);
                    break;
                case UnitType.Cavalry:
                    // 骑枪：比长枪短一点、握得更高，跟着骑手走
                    AddWeapon(batch, x, z, h, w, bob, es, 1.30f, 0.055f);
                    break;
            }
        }

        private void AddWeapon(int batch, float x, float z, float h, float w, float bob,
                               Vector3 es, float length, float thick)
        {
            Add(batch,
                new Vector3(x + w * 0.62f, h * 0.55f + bob + length * 0.18f, z),
                new Vector3(thick * es.x, length * es.y, thick * es.z));
        }

        // ---------------- 地形 ----------------

        private void BuildTerrainMesh()
        {
            var map = _world.Map;
            int size = map.Size;
            int cellCount = size * size;

            // 地形外观：0 = 扫描贴图（无草），1 = 扫描贴图 + 青草，2 = 原来的纯色 × 灰度细节。
            // 旧样式是玩家 2026-12-14 要求保留的，所以两条路都留着，只是在这里分叉。
            bool oldLook = GameSettings.TerrainLook == 2;
            _terrainLookApplied = GameSettings.TerrainLook;
            float uvPerMeter = oldLook ? (1f / 3f) : (1f / 2f);

            var verts = new System.Collections.Generic.List<Vector3>(cellCount * 4);
            var normals = new System.Collections.Generic.List<Vector3>(cellCount * 4);
            var uvs = new System.Collections.Generic.List<Vector2>(cellCount * 4);

            // 每种地形 3 个色阶（深/中/浅），格子和格子之间就有明暗差，不再是一整块纯色。
            // 6 种 × 3 档 = 18 个 submesh；地形本来就只有 1 个物体，多 12 个 draw call 可以忽略。
            const int Tones = 3;
            var tris = new System.Collections.Generic.List<int>[6 * Tones + 1];
            for (int i = 0; i < tris.Length; i++) tris[i] = new System.Collections.Generic.List<int>(cellCount * 2);

            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float x0 = x - half;
                    float x1 = x0 + 1f;
                    float z0 = y - half;
                    float z1 = z0 + 1f;

                    // 每格一个稳定的"随机"值：同一张图每次生成的颜色/法线完全一样（录像回放要稳）
                    uint h = Hash(x, y);

                    IronCrown.Sim.Terrain t = map.GetTerrain(x, y);
                    int ti = (int)t;
                    if (ti < 0 || ti > 5) ti = 0;

                    // 地形起伏（2026-12-11）：山和树林抬起来、水面略微下沉。
                    // 以前整张图是一块平板，只有颜色差别 —— 俯视角下"山"看起来就是一块灰地板。
                    // 抬起来之后，山脊/河岸有了厚度，配合侧面的暗色就有了体积感。
                    float y0 = oldLook ? TerrainHeight(t) : TerrainBaseHeight(t);
                    // 团结 Terrain 模式：底层再保留一张低处的山体兜底。
                    // Terrain 正常时它在 Terrain 下面；Terrain 失败时不至于露出黑色空洞。
                    if (GameSettings.TerrainLook == 3 && t == IronCrown.Sim.Terrain.Mountain)
                        y0 = -0.5f;

                    int baseIndex = verts.Count;
                    // UV 用**世界坐标**：新样式每 2 m 重复一次（原来 3 m），旧样式保持 3 m。
                    // 侧面另有算法（见 AddTerrainSides）。
                    verts.Add(new Vector3(x0, y0, z0));
                    verts.Add(new Vector3(x0, y0, z1));
                    verts.Add(new Vector3(x1, y0, z1));
                    verts.Add(new Vector3(x1, y0, z0));
                    uvs.Add(new Vector2(x0 * uvPerMeter, z0 * uvPerMeter));
                    uvs.Add(new Vector2(x0 * uvPerMeter, z1 * uvPerMeter));
                    uvs.Add(new Vector2(x1 * uvPerMeter, z1 * uvPerMeter));
                    uvs.Add(new Vector2(x1 * uvPerMeter, z0 * uvPerMeter));
                    if (oldLook)
                    {
                        // 旧样式：每格一个随机倾斜（±3°），保留原来那种"低多边形"的明暗块
                        float tiltX = ((h & 0xFF) / 255f - 0.5f) * 0.10f;
                        float tiltZ = (((h >> 8) & 0xFF) / 255f - 0.5f) * 0.10f;
                        Vector3 n = new Vector3(tiltX, 1f, tiltZ).normalized;
                        for (int k2 = 0; k2 < 4; k2++) normals.Add(n);
                    }
                    else
                    {
                        // 新样式：法线按**高度场**逐角取（邻居高差 + 每角微噪声），相邻四边形连续，
                        // 不再是一格一格的方块（玩家 2026-12-14："方块状的格子太大了"）。
                        normals.Add(GroundNormal(map, x, y));
                        normals.Add(GroundNormal(map, x, y + 1));
                        normals.Add(GroundNormal(map, x + 1, y + 1));
                        normals.Add(GroundNormal(map, x + 1, y));
                    }

                    // 色阶：旧样式 2×2 格成块 ±12%（大方格），新样式逐格 ±5%。
                    int tone = oldLook
                        ? (int)((Hash(x >> 1, y >> 1) >> 16) & 0xFF) % Tones
                        : (int)((h >> 16) & 0xFF) % Tones;

                    // 2026-12-14 让地形更像地形：**斜坡和山体取最暗色阶**。
                    // 注意 toneK 是 {0.88, 1.00, 1.10}，**下标 0 才是最暗**，不是 Tones-1 ——
                    // 写成 Tones-1 会把所有起伏提亮 10%，整张图像白花花一片（当天就踩了）。
                    if (t == IronCrown.Sim.Terrain.Mountain || TerrainStep(map, x, y, y0)) tone = 0;
                    var list = tris[ti * Tones + tone];
                    list.Add(baseIndex);
                    list.Add(baseIndex + 1);
                    list.Add(baseIndex + 2);
                    list.Add(baseIndex);
                    list.Add(baseIndex + 2);
                    list.Add(baseIndex + 3);

                    // 侧面：只有比邻居高才画（矮的一侧是别人的顶面，画了反而叠出双层）。
                    // 侧面放进**同一种地形的最暗色阶**，不用额外材质，draw call 不变。
                    AddTerrainSides(map, tris, Tones, verts, normals, uvs, ti, x, y, x0, x1, z0, z1, y0, oldLook);
                }
            }

            var colors = new List<Color>(verts.Count);
            for (int i = 0; i < verts.Count; i++) colors.Add(Color.white);
            AddShoreBanks(map, tris[6 * Tones], verts, normals, uvs, colors);

            // 2026-12-22：把 3 个色阶合并为 1 个 submesh/材质，明暗改由顶点色传递。
            // 贴图模式原本 18 个材质 + 18 次 draw call；玩家实测切纯色后 FPS 7→100+，
            // 材质/贴图切换是最可疑的开销。这里先降到 6 个地形材质（青草仍独立）。
            float[] toneK = oldLook ? new[] { 0.88f, 1.00f, 1.10f } : new[] { 0.95f, 1.00f, 1.05f };
            var merged = new List<int>[6];
            for (int i = 0; i < 6; i++)
            {
                merged[i] = new List<int>(cellCount * 6);
                for (int k = 0; k < Tones; k++)
                {
                    var src = tris[i * Tones + k];
                    var toneColor = new Color(toneK[k], toneK[k], toneK[k], 1f);
                    for (int n = 0; n < src.Count; n++) colors[src[n]] = toneColor;
                    merged[i].AddRange(src);
                }
            }

            var mesh = _terrainMesh;
            if (mesh == null)
            {
                mesh = new Mesh { name = "Terrain" };
                _terrainMesh = mesh;
            }
            else
            {
                mesh.Clear();   // 复用：不新建原生对象，编辑器反复重建也不会涨内存
            }
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);

            // 水没有扫描贴图，仍然用"基色 × 灰度细节图"；其余五种地形直接铺 CC0 扫描贴图
            // （Poly Haven，Tools/PolyHaven/fetch_tex.ps1 抓下来并缩到 512）。
            Color[] baseColors = new Color[6]
            {
                // 2026-12-22：纯色地形草地再浅一点，避免偏暗的墨绿。
                new Color(0.48f, 0.62f, 0.35f),
                new Color(0.32f, 0.31f, 0.30f),
                new Color(0.25f, 0.52f, 0.68f),
                new Color(0.15f, 0.28f, 0.15f),
                new Color(0.35f, 0.32f, 0.21f),
                new Color(0.50f, 0.46f, 0.36f),
            };

            string[] groundTexNames =
            {
                "ground_grass_ground", "ground_dark_rock", null,
                "ground_forest_floor", "ground_brown_mud_02", "ground_road",
            };
            // 贴图自带颜色，tint 只做明度/色温微调：山体那张扫描图偏暗，提亮 1.45；
            // 水用蓝色基色去乘灰度细节图。
            Color[] texTint =
            {
                // 贴图换成 0 A.D. 的 temperate 地形图集（grass_01 / cliff_01 / forestfloor_003 /
                // mud_01 / grass_dirt_01），它们的平均亮度都在 0.36~0.44，所以 tint 只做小幅校正。
                new Color(0.98f, 1.04f, 0.92f), new Color(1.12f, 1.10f, 1.08f),
                new Color(0.55f, 0.85f, 1.25f), new Color(1.08f, 1.05f, 1.00f),
                // 土路：0 A.D. 的 road1 贴图本身就是压实的土路面，稍微压暗一点让路在草地上读得出来
                new Color(0.92f, 0.94f, 0.90f), new Color(0.94f, 0.90f, 0.84f),
            };

            if (_groundTex == null) _groundTex = new Texture2D[6];
            for (int i = 0; i < 6; i++)
            {
                if (groundTexNames[i] == null || _groundTex[i] != null) continue;
                _groundTex[i] = Resources.Load<Texture2D>("Textures/" + groundTexNames[i]);
                if (_groundTex[i] == null)
                    Debug.LogWarning("[地形] 缺 Textures/" + groundTexNames[i] + "，该地形退回纯色");
            }

            var shader = FindLitShader();
            Shader terrainShader = Resources.Load<Shader>("Shaders/IronCrownTerrain");
            if (terrainShader == null) terrainShader = shader;
            Shader waterShader = oldLook ? null : Resources.Load<Shader>("Shaders/IronCrownWater");
            Shader shoreShader = Resources.Load<Shader>("Shaders/IronCrownShore");

            // 地面细节贴图（2026-12-14）：256×256 的灰度细节，**只加纹理不改色相** ——
            // 基色还是每类地形那一份，贴图乘上去，草地/沙地/泥地各自保留自己的颜色。
            // 以前 UV 全是 (0,0)，贴图根本显示不出来，所以这次连 UV 一起改成世界坐标（每 3 m 一次）。
            if (_groundDetail == null)
            {
                _groundDetail = Resources.Load<Texture2D>("Textures/ground_detail");
                if (_groundDetail == null) Debug.LogWarning("[地形] 缺 Resources/Textures/ground_detail.png，地面仍是纯色");
            }

            var materials = _terrainMats;
            if (materials == null || materials.Length != 7)
            {
                if (materials != null)
                    for (int i = 0; i < materials.Length; i++)
                        if (materials[i] != null) Destroy(materials[i]);
                materials = new Material[7];
                _terrainMats = materials;
            }
            mesh.subMeshCount = 7;
            for (int i = 0; i < 6; i++)
            {
                mesh.SetTriangles(merged[i], i);

                // 旧样式：所有地形都回到"基色 × 灰度细节图"；新样式才用扫描贴图。
                bool water = i == (int)IronCrown.Sim.Terrain.Water;
                Texture2D tex = oldLook ? _groundDetail : (_groundTex != null ? _groundTex[i] : null);
                if (water && tex == null && oldLook) tex = _groundDetail;
                Color c = (oldLook || water ? baseColors[i] : texTint[i]);
                c.a = 1f;
                // 材质只在第一次建；颜色/贴图是常量，重建时重复赋值不产生新对象
                Shader useShader = water && waterShader != null ? waterShader : terrainShader;
                if (materials[i] == null || materials[i].shader != useShader)
                {
                    if (materials[i] != null) Destroy(materials[i]);
                    materials[i] = new Material(useShader);
                }
                materials[i].color = c;
                if (tex != null)
                {
                    materials[i].mainTexture = tex;
                    materials[i].mainTextureScale = Vector2.one;
                }
                // 切回旧样式时把水面的滚动偏移归零，否则会接着上次的相位
                if (oldLook) materials[i].mainTextureOffset = Vector2.zero;
            }
            mesh.SetTriangles(tris[6 * Tones], 6);
            int shoreSlot = 6;
            Shader shoreMatShader = shoreShader != null ? shoreShader : shader;
            if (materials[shoreSlot] == null || materials[shoreSlot].shader != shoreMatShader)
            {
                if (materials[shoreSlot] != null) Destroy(materials[shoreSlot]);
                materials[shoreSlot] = new Material(shoreMatShader);
            }
            if (shoreShader != null)
            {
                if (_groundTex != null && _groundTex[0] != null)
                    materials[shoreSlot].SetTexture("_GrassTex", _groundTex[0]);
                if (_groundTex != null && _groundTex[4] != null)
                    materials[shoreSlot].SetTexture("_MudTex", _groundTex[4]);
                materials[shoreSlot].SetColor("_GrassColor", new Color(0.98f, 1.04f, 0.92f, 1f));
                materials[shoreSlot].SetColor("_MudColor", new Color(0.92f, 0.94f, 0.90f, 1f));
                materials[shoreSlot].SetColor("_WaterColor", new Color(0.33f, 0.63f, 0.76f, 1f));
            }
            else
            {
                materials[shoreSlot].color = new Color(0.93f, 0.87f, 0.72f, 1f);
                if (_groundTex != null && _groundTex[4] != null)
                {
                    materials[shoreSlot].mainTexture = _groundTex[4];
                    materials[shoreSlot].mainTextureScale = Vector2.one;
                }
            }

            // 地形诊断：玩家反馈"看不出地形起伏"，而这类事在无窗口环境里看不见 ——
            // 把顶点数/三角形数/高度范围打进日志，一眼就知道起伏到底有没有生效。
            float minY = 0f, maxY = 0f;
            for (int i = 0; i < verts.Count; i++)
            {
                if (verts[i].y < minY) minY = verts[i].y;
                if (verts[i].y > maxY) maxY = verts[i].y;
            }
            int triCount = 0;
            for (int i = 0; i < tris.Length; i++) triCount += tris[i].Count / 3;

            // 第 1 次是开局，之后每 50 次（编辑器里约 10 秒）打一行：数字不涨就说明没漏。
            // 玩家 2026-12-12 报"画着画着吃到 14 GB"，这一行就是给他/我自己看的证据。
            _terrainRebuilds++;
            if (_terrainRebuilds == 1 || _terrainRebuilds % 50 == 0)
            {
                float mb = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f);
                Debug.Log(string.Format("[地形] 重建 #{0}：{1}×{1}，顶点 {2}，三角形 {3}，高度 {4:0.00}..{5:0.00}，原生内存 {6:0.0} MB",
                    _terrainRebuilds, size, verts.Count, triCount, minY, maxY, mb));
            }

            var go = _terrainGo;
            if (go == null)
            {
                go = new GameObject("Terrain");
                _terrainGo = go;
            }
            var mf = go.GetComponent<MeshFilter>();
            if (mf == null) mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = materials;
            // 地面不自己投影（超大网格进 shadow map 很贵），但负责接收单位和建筑的影子。
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;

            if (GameSettings.TerrainLook == 3)
                BuildToolMountainTerrain();
            else
                ClearToolMountainTerrain();
        }

        /// <summary>
        /// 地形被编辑器改过之后重建网格。
        ///
        /// 不再"先销毁再新建"：网格/材质/GameObject 全部复用（见 `_terrainMesh` 的注释），
        /// 这样编辑器里连续涂地面只是重填顶点，不产生任何新的原生对象。
        /// </summary>
        public void RebuildTerrain()
        {
            if (_world == null) return;
            BuildTerrainMesh();
        }

        /// <summary>
        /// 实验选项：只把山交给团结 Terrain（高度图 + TerrainLayer），
        /// 其余地形/水/青草仍由现有网格负责。Terrain 没有内置水面，所以不改水。
        /// </summary>
        private void BuildToolMountainTerrain()
        {
            ClearToolMountainTerrain();
            if (_world == null) return;
            int size = _world.Map.Size;
            var field = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    field[y * size + x] = _world.Map.GetTerrain(x, y) == IronCrown.Sim.Terrain.Mountain ? 1f : 0f;
            var tmp = new float[size * size];
            for (int pass = 0; pass < 2; pass++)
            {
                BlurHorizontal(field, tmp, size);
                BlurVertical(tmp, field, size);
            }

            const int res = 257;
            var heights = new float[res, res];
            for (int j = 0; j < res; j++)
            {
                float gy = (j / (res - 1f)) * size;
                for (int i = 0; i < res; i++)
                {
                    float gx = (i / (res - 1f)) * size;
                    float h = MountainHeight(field, size, gx, gy);
                    heights[j, i] = Mathf.Clamp01(h / 0.95f);
                }
            }

            _toolTerrainData = new TerrainData
            {
                heightmapResolution = res,
                alphamapResolution = res,
                size = new Vector3(size, 1.4f, size),
                name = "IronCrown_TerrainMountain",
            };
            _toolTerrainData.SetHeights(0, 0, heights);

            Texture2D rock = Resources.Load<Texture2D>("Textures/ground_dark_rock");
            Texture2D grassGround = Resources.Load<Texture2D>("Textures/ground_grass_ground");
            _toolTerrainLayer = new TerrainLayer
            {
                name = "IronCrown_TerrainRock",
                diffuseTexture = rock,
                tileSize = new Vector2(4f, 4f),
                tileOffset = new Vector2(0f, 0f),
            };
            _toolTerrainLayerGrass = new TerrainLayer
            {
                name = "IronCrown_TerrainGrass",
                diffuseTexture = grassGround,
                tileSize = new Vector2(3f, 3f),
                tileOffset = new Vector2(0f, 0f),
            };
            _toolTerrainData.terrainLayers = new[] { _toolTerrainLayer, _toolTerrainLayerGrass };
            var alphas = new float[res, res, 2];
            for (int j = 0; j < res; j++)
                for (int i = 0; i < res; i++)
                {
                    float rockW = Mathf.SmoothStep(0.36f, 0.68f, heights[j, i]);
                    alphas[j, i, 0] = rockW;
                    alphas[j, i, 1] = 1f - rockW;
                }
            _toolTerrainData.SetAlphamaps(0, 0, alphas);

            _toolTerrainGo = UnityEngine.Terrain.CreateTerrainGameObject(_toolTerrainData);
            _toolTerrainGo.name = "TuanjieTerrainMountain";
            _toolTerrainGo.transform.position = new Vector3(-size * 0.5f, -0.5f, -size * 0.5f);
            _toolTerrainGo.transform.SetParent(_terrainGo != null ? _terrainGo.transform.parent : null, false);
            _toolTerrainGo.transform.position = new Vector3(-size * 0.5f, -0.5f, -size * 0.5f);
            var collider = _toolTerrainGo.GetComponent<TerrainCollider>();
            if (collider != null) Destroy(collider);
            var terrain = _toolTerrainGo.GetComponent<UnityEngine.Terrain>();
            terrain.enabled = true;
            terrain.drawHeightmap = true;
            terrain.drawTreesAndFoliage = true;
            // 默认 Terrain 材质在打包后可能被剥离；Resources 里这份材质把着色器钉进包。
            var defaultTerrainMat = Resources.Load<Material>("Shaders/TerrainDefault");
            if (defaultTerrainMat != null)
            {
                _toolTerrainMat = new Material(defaultTerrainMat);
                terrain.materialTemplate = _toolTerrainMat;
            }
            if (terrain != null)
            {
                terrain.heightmapPixelError = 4f;
                terrain.drawInstanced = true;
                terrain.allowAutoConnect = false;
            }
            float minH = float.MaxValue, maxH = float.MinValue;
            for (int j = 0; j < res; j++)
                for (int i = 0; i < res; i++)
                {
                    float h = heights[j, i];
                    if (h < minH) minH = h;
                    if (h > maxH) maxH = h;
                }
            Debug.Log("[团结Terrain] 山体高度 " + minH.ToString("0.00") + ".." + maxH.ToString("0.00")
                      + "，层 " + (_toolTerrainData.terrainLayers != null ? _toolTerrainData.terrainLayers.Length : 0)
                      + "，岩石贴图 " + (rock != null)
                      + "，对象激活 " + (_toolTerrainGo != null && _toolTerrainGo.activeInHierarchy)
                      + "，材质 " + (terrain.materialTemplate != null
                          ? terrain.materialTemplate.shader.name : "默认")
                      + "，位置 " + _toolTerrainGo.transform.position);
        }

        private void ClearToolMountainTerrain()
        {
            if (_toolTerrainGo != null)
            {
                Destroy(_toolTerrainGo);
                _toolTerrainGo = null;
            }
            if (_toolTerrainData != null)
            {
                Destroy(_toolTerrainData);
                _toolTerrainData = null;
            }
            if (_toolTerrainLayer != null)
            {
                Destroy(_toolTerrainLayer);
                _toolTerrainLayer = null;
            }
            if (_toolTerrainLayerGrass != null)
            {
                Destroy(_toolTerrainLayerGrass);
                _toolTerrainLayerGrass = null;
            }
            if (_toolTerrainMat != null)
            {
                Destroy(_toolTerrainMat);
                _toolTerrainMat = null;
            }
        }

        /// <summary>
        /// 每种地形抬多高。只有"看着像有体积"的才抬：山最高，树林次之，水面压下去一点。
        /// 草地/土路仍然是 0 —— 单位、建筑、资源点全都按 y=0 摆，动它们就是全工程连锁改动。
        /// </summary>
        /// <summary>这一格和四邻有没有高差（有就是台地边缘，该描深色）。</summary>
        private static bool TerrainStep(IronCrown.Sim.GridMap map, int x, int y, float y0)
        {
            for (int dx = -1; dx <= 1; dx += 2)
            {
                int nx = x + dx;
                if (nx < 0 || nx >= map.Size) continue;
                if (Mathf.Abs(TerrainHeight(map.GetTerrain(nx, y)) - y0) > 0.05f) return true;
            }
            for (int dy = -1; dy <= 1; dy += 2)
            {
                int ny = y + dy;
                if (ny < 0 || ny >= map.Size) continue;
                if (Mathf.Abs(TerrainHeight(map.GetTerrain(x, ny)) - y0) > 0.05f) return true;
            }
            return false;
        }

        private static float TerrainHeight(IronCrown.Sim.Terrain t)
        {
            switch (t)
            {
                // 2026-12-11 第二次调：第一版山只有 0.55，58° 俯角 + 远镜头下几乎看不出来。
                // 现在山 0.9（比房子还高）、水 -0.30（明显下沉）、树林 0.22（抬一层台）。
                case IronCrown.Sim.Terrain.Mountain: return 0.90f;
                case IronCrown.Sim.Terrain.Forest: return 0.22f;
                case IronCrown.Sim.Terrain.Water: return -0.30f;
                case IronCrown.Sim.Terrain.Marsh: return -0.08f;
                default: return 0f;
            }
        }

        /// <summary>基础地面高度：山也回到最初 0.9m 台地；水保持原来的平面。</summary>
        private static float TerrainBaseHeight(IronCrown.Sim.Terrain t)
        {
            return TerrainHeight(t);
        }

        /// <summary>
        /// 山/水的新样式平滑补片：每格一个中心顶点 + 四个角。
        /// 格子的四角只在“四个相邻格都是同类地形”时才抬起/下凹，边界角一律0，
        /// 所以山脚、河岸不会和草地产生台阶或缝隙。中心峰/盆高度加稳定哈希噪声。
        /// </summary>
        private static void AddSmoothTerrainCell(IronCrown.Sim.GridMap map, List<int>[] tris, int tones,
            List<Vector3> verts, List<Vector3> normals, List<Vector2> uvs,
            int ti, int x, int y, float x0, float x1, float z0, float z1,
            IronCrown.Sim.Terrain t, float uvPerMeter)
        {
            bool mountain = t == IronCrown.Sim.Terrain.Mountain;
            var list = tris[ti * tones + (mountain ? 0 : 1)];

            float n = ((Hash(x, y) >> 8) & 0xFF) / 255f;
            float centerH = mountain ? 0.88f + n * 0.20f : -0.31f - n * 0.10f;
            float cx = x0 + 0.5f, cz = z0 + 0.5f;
            int baseIndex = verts.Count;

            verts.Add(new Vector3(cx, centerH, cz));
            normals.Add(Vector3.up);
            uvs.Add(new Vector2(cx * uvPerMeter, cz * uvPerMeter));

            float[] cornerX = { x0, x0, x1, x1 };
            float[] cornerZ = { z0, z1, z1, z0 };
            int[] cornerVx = { x, x, x + 1, x + 1 };
            int[] cornerVy = { y, y + 1, y + 1, y };
            for (int k = 0; k < 4; k++)
            {
                float cornerH = SmoothTerrainCornerHeight(map, cornerVx[k], cornerVy[k], t);
                verts.Add(new Vector3(cornerX[k], cornerH, cornerZ[k]));
                // 径向法线：中心朝上、四角朝外略向上，形成圆滑的受光过渡。
                float ny = mountain ? 0.75f : 0.55f;
                normals.Add(new Vector3(cornerX[k] - cx, ny, cornerZ[k] - cz).normalized);
                uvs.Add(new Vector2(cornerX[k] * uvPerMeter, cornerZ[k] * uvPerMeter));
            }

            // 中心0，四角1..4；绕序和原来的顶面一致（朝上）。
            list.Add(baseIndex + 1); list.Add(baseIndex + 2); list.Add(baseIndex);
            list.Add(baseIndex + 2); list.Add(baseIndex + 3); list.Add(baseIndex);
            list.Add(baseIndex + 3); list.Add(baseIndex + 4); list.Add(baseIndex);
            list.Add(baseIndex + 4); list.Add(baseIndex + 1); list.Add(baseIndex);
        }

        /// <summary>四角共享顶点：只有当周围四格全是同类山/水时才用真实高度；
        /// 否则回到0，让补片边缘贴着草地，不出现悬空边。</summary>
        private static float SmoothTerrainCornerHeight(IronCrown.Sim.GridMap map, int vx, int vy,
            IronCrown.Sim.Terrain t)
        {
            for (int dy = -1; dy <= 0; dy++)
            {
                for (int dx = -1; dx <= 0; dx++)
                {
                    int x = vx + dx, y = vy + dy;
                    if (x < 0 || y < 0 || x >= map.Size || y >= map.Size) return 0f;
                    if (map.GetTerrain(x, y) != t) return 0f;
                }
            }
            float noise = (((Hash(vx, vy) & 0xFF) / 255f) - 0.5f) * (t == IronCrown.Sim.Terrain.Mountain ? 0.10f : 0.03f);
            return TerrainHeight(t) + noise;
        }

        // ---------------- 山体：连续高度场，不再一格一个尖峰 ----------------

        private const int MountainSubdiv = 4;
        private static readonly float[] MountainBlurKernel =
        {
            0.06136f, 0.24477f, 0.38774f, 0.24477f, 0.06136f,
        };

        /// <summary>
        /// 用"山格掩码 + 两次高斯模糊"做连续高度场，再在每个山格内 4×4 细分生成曲面。
        /// 这样山脚会向草地自然收坡，轮廓不再按 1 米格子逐格跳；地图逻辑格仍然是原来的
        /// Impassable 山格，只改可见网格。
        /// </summary>
        private static void AddMountainPatch(IronCrown.Sim.GridMap map, List<int>[] tris, int tones,
            List<Vector3> verts, List<Vector3> normals, List<Vector2> uvs, float uvPerMeter)
        {
            int size = map.Size;
            var field = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    field[y * size + x] = map.GetTerrain(x, y) == IronCrown.Sim.Terrain.Mountain ? 1f : 0f;
            var tmp = new float[size * size];
            for (int pass = 0; pass < 2; pass++)
            {
                BlurHorizontal(field, tmp, size);
                BlurVertical(tmp, field, size);
            }

            int ti = (int)IronCrown.Sim.Terrain.Mountain;
            var list = tris[ti * tones + 0];
            const int n = MountainSubdiv + 1;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (field[y * size + x] < 0.002f) continue;
                    float maxH = 0f;
                    var heights = new float[n * n];
                    for (int j = 0; j < n; j++)
                    {
                        for (int i = 0; i < n; i++)
                        {
                            float gx = x + i / (float)MountainSubdiv;
                            float gy = y + j / (float)MountainSubdiv;
                            float h = MountainHeight(field, size, gx, gy);
                            heights[j * n + i] = h;
                            if (h > maxH) maxH = h;
                        }
                    }
                    if (maxH < 0.012f) continue;

                    int baseIndex = verts.Count;
                    for (int j = 0; j < n; j++)
                    {
                        for (int i = 0; i < n; i++)
                        {
                            float gx = x + i / (float)MountainSubdiv;
                            float gy = y + j / (float)MountainSubdiv;
                            float wx = gx - size * 0.5f;
                            float wz = gy - size * 0.5f;
                            verts.Add(new Vector3(wx, heights[j * n + i], wz));
                            normals.Add(MountainNormal(field, size, gx, gy));
                            uvs.Add(new Vector2(wx * uvPerMeter, wz * uvPerMeter));
                        }
                    }
                    for (int j = 0; j < MountainSubdiv; j++)
                    {
                        for (int i = 0; i < MountainSubdiv; i++)
                        {
                            int a = baseIndex + j * n + i;
                            int b = a + n;
                            int c = b + 1;
                            int d = a + 1;
                            list.Add(a); list.Add(b); list.Add(c);
                            list.Add(a); list.Add(c); list.Add(d);
                        }
                    }
                }
            }
        }

        private static void BlurHorizontal(float[] src, float[] dst, int size)
        {
            const int R = 2;
            for (int y = 0; y < size; y++)
            {
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float sum = 0f;
                    for (int k = -R; k <= R; k++)
                    {
                        int xx = x + k;
                        if (xx < 0) xx = 0;
                        else if (xx >= size) xx = size - 1;
                        sum += src[row + xx] * MountainBlurKernel[k + R];
                    }
                    dst[row + x] = sum;
                }
            }
        }

        private static void BlurVertical(float[] src, float[] dst, int size)
        {
            const int R = 2;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sum = 0f;
                    for (int k = -R; k <= R; k++)
                    {
                        int yy = y + k;
                        if (yy < 0) yy = 0;
                        else if (yy >= size) yy = size - 1;
                        sum += src[yy * size + x] * MountainBlurKernel[k + R];
                    }
                    dst[y * size + x] = sum;
                }
            }
        }

        private static float SampleMountainField(float[] field, int size, float cx, float cy)
        {
            int x0 = Mathf.FloorToInt(cx), y0 = Mathf.FloorToInt(cy);
            float tx = cx - x0, ty = cy - y0;
            int x1 = Mathf.Clamp(x0 + 1, 0, size - 1);
            int y1 = Mathf.Clamp(y0 + 1, 0, size - 1);
            x0 = Mathf.Clamp(x0, 0, size - 1);
            y0 = Mathf.Clamp(y0, 0, size - 1);
            float a = Mathf.Lerp(field[y0 * size + x0], field[y0 * size + x1], tx);
            float b = Mathf.Lerp(field[y1 * size + x0], field[y1 * size + x1], tx);
            return Mathf.Lerp(a, b, ty);
        }

        private static float MountainHeight(float[] field, int size, float gx, float gy)
        {
            float f = SampleMountainField(field, size, gx - 0.5f, gy - 0.5f);
            float t = Mathf.Clamp01((f - 0.035f) / 0.72f);
            float rise = t * t * (3f - 2f * t);
            if (rise <= 0f) return 0f;
            float n1 = Mathf.PerlinNoise(gx * 0.52f + 37.1f, gy * 0.52f + 91.3f) - 0.5f;
            float n2 = Mathf.PerlinNoise(gx * 1.65f + 11.0f, gy * 1.65f + 53.0f) - 0.5f;
            float h = rise * (0.92f + n1 * 0.30f + n2 * 0.08f);
            return Mathf.Max(0f, h);
        }

        private static Vector3 MountainNormal(float[] field, int size, float gx, float gy)
        {
            const float e = 0.16f;
            float hl = MountainHeight(field, size, gx - e, gy);
            float hr = MountainHeight(field, size, gx + e, gy);
            float hd = MountainHeight(field, size, gx, gy - e);
            float hu = MountainHeight(field, size, gx, gy + e);
            return new Vector3(hl - hr, 2f * e, hd - hu).normalized;
        }

        /// <summary>
        /// 地形"高度场"：台地高度 + 每格一点微噪声（±2.5 cm）。
        ///
        /// 顶点本身**不抬**（单位、建筑、资源点都按台地高度摆），这个噪声只用来算法线，
        /// 让平行光在平坦的草地上也有极轻的起伏，同时保证相邻格子的法线是连续的。
        /// </summary>
        private static float GroundHeightAt(IronCrown.Sim.GridMap map, int x, int y)
        {
            int size = map.Size;
            if (x < 0 || y < 0 || x >= size || y >= size) return 0f;
            return TerrainBaseHeight(map.GetTerrain(x, y)) + ((Hash(x, y) & 0xFF) / 255f - 0.5f) * 0.05f;
        }

        /// <summary>由高度场取法线（中心差分）。格子四角各算一次，明暗就是连续的。</summary>
        private static Vector3 GroundNormal(IronCrown.Sim.GridMap map, int x, int y)
        {
            float hl = GroundHeightAt(map, x - 1, y);
            float hr = GroundHeightAt(map, x + 1, y);
            float hd = GroundHeightAt(map, x, y - 1);
            float hu = GroundHeightAt(map, x, y + 1);
            return new Vector3(hl - hr, 2f, hd - hu).normalized;
        }

        /// <summary>
        /// 给一格地形补侧面墙：邻居比自己矮才补，否则会叠出双层面。
        /// 侧面用**同一种地形的最暗色阶**，所以 submesh 数量不变、draw call 不增加。
        ///
        /// 绕序按 cross(b-a, c-a) 推出来的（朝向必须朝外，否则会被背面剔除，看起来像山壁缺了一块）。
        /// </summary>
        private static void AddTerrainSides(GridMap map, List<int>[] tris, int tones,
                                            List<Vector3> verts, List<Vector3> normals, List<Vector2> uvs,
                                            int ti, int x, int y, float x0, float x1, float z0, float z1, float top,
                                            bool oldLook)
        {
            int size = map.Size;
            var list = tris[ti * tones];

            for (int side = 0; side < 4; side++)
            {
                int nx = x + (side == 0 ? -1 : side == 1 ? 1 : 0);
                int ny = y + (side == 2 ? -1 : side == 3 ? 1 : 0);

                float bottom;
                if (nx < 0 || ny < 0 || nx >= size || ny >= size)
                {
                    bottom = top - 0.25f;      // 地图边缘：补一圈矮墙，别让最外圈看起来是悬空的
                }
                else
                {
                    bottom = oldLook ? TerrainHeight(map.GetTerrain(nx, ny)) : TerrainBaseHeight(map.GetTerrain(nx, ny));
                    if (bottom >= top - 0.001f) continue;
                }

                Vector3 a, b, nrm;
                switch (side)
                {
                    case 0:  a = new Vector3(x0, top, z1); b = new Vector3(x0, top, z0); nrm = Vector3.left; break;
                    case 1:  a = new Vector3(x1, top, z0); b = new Vector3(x1, top, z1); nrm = Vector3.right; break;
                    case 2:  a = new Vector3(x0, top, z0); b = new Vector3(x1, top, z0); nrm = Vector3.back; break;
                    default: a = new Vector3(x1, top, z1); b = new Vector3(x0, top, z1); nrm = Vector3.forward; break;
                }

                int i0 = verts.Count;
                verts.Add(a);
                verts.Add(b);
                verts.Add(new Vector3(a.x, bottom, a.z));
                verts.Add(new Vector3(b.x, bottom, b.z));
                // 侧面：横轴用"沿墙走的米数"，纵轴用"离顶面的高度"，这样细节图不会被拉成长条。
                const float UvPerMeter = 1f / 3f;
                float run0 = side < 2 ? a.z : a.x;
                float run1 = side < 2 ? b.z : b.x;
                float drop = top - bottom;
                uvs.Add(new Vector2(run0 * UvPerMeter, top * UvPerMeter));
                uvs.Add(new Vector2(run1 * UvPerMeter, top * UvPerMeter));
                uvs.Add(new Vector2(run0 * UvPerMeter, (top - drop) * UvPerMeter));
                uvs.Add(new Vector2(run1 * UvPerMeter, (top - drop) * UvPerMeter));
                for (int k = 0; k < 4; k++) normals.Add(nrm);

                list.Add(i0);
                list.Add(i0 + 1);
                list.Add(i0 + 2);
                list.Add(i0 + 2);
                list.Add(i0 + 1);
                list.Add(i0 + 3);
            }
        }

        /// <summary>
        /// 草/水交界处加一段泥岸缓坡，把原来的 0.3 m 垂直台阶藏起来。
        /// 岸只伸进水里 0.38 m，窄河道中间仍保留水面。
        /// </summary>
        private static void AddShoreBanks(GridMap map, List<int> bank, List<Vector3> verts,
                                          List<Vector3> normals, List<Vector2> uvs, List<Color> colors)
        {
            int size = map.Size;
            float half = size * 0.5f;
            const float width = 0.38f;
            const float waterBottom = -0.34f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var t = map.GetTerrain(x, y);
                    if (t == IronCrown.Sim.Terrain.Water || t == IronCrown.Sim.Terrain.Mountain)
                        continue;
                    float top = TerrainBaseHeight(t);
                    float x0 = x - half, x1 = x0 + 1f;
                    float z0 = y - half, z1 = z0 + 1f;
                    if (x > 0 && map.GetTerrain(x - 1, y) == IronCrown.Sim.Terrain.Water)
                        AddShoreQuad(bank, verts, normals, uvs, colors,
                            new Vector3(x0, top, z0), new Vector3(x0, top, z1),
                            new Vector3(x0 - width, waterBottom, z0), new Vector3(x0 - width, waterBottom, z1));
                    if (x + 1 < size && map.GetTerrain(x + 1, y) == IronCrown.Sim.Terrain.Water)
                        AddShoreQuad(bank, verts, normals, uvs, colors,
                            new Vector3(x1, top, z0), new Vector3(x1, top, z1),
                            new Vector3(x1 + width, waterBottom, z0), new Vector3(x1 + width, waterBottom, z1));
                    if (y > 0 && map.GetTerrain(x, y - 1) == IronCrown.Sim.Terrain.Water)
                        AddShoreQuad(bank, verts, normals, uvs, colors,
                            new Vector3(x0, top, z0), new Vector3(x1, top, z0),
                            new Vector3(x0, waterBottom, z0 - width), new Vector3(x1, waterBottom, z0 - width));
                    if (y + 1 < size && map.GetTerrain(x, y + 1) == IronCrown.Sim.Terrain.Water)
                        AddShoreQuad(bank, verts, normals, uvs, colors,
                            new Vector3(x0, top, z1), new Vector3(x1, top, z1),
                            new Vector3(x0, waterBottom, z1 + width), new Vector3(x1, waterBottom, z1 + width));
                }
            }
        }

        private static void AddShoreQuad(List<int> bank, List<Vector3> verts, List<Vector3> normals,
                                         List<Vector2> uvs, List<Color> colors,
                                         Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            for (int k = 0; k < 4; k++) normals.Add(Vector3.up);
            const float uv = 0.5f;
            uvs.Add(new Vector2(a.x * uv, a.z * uv));
            uvs.Add(new Vector2(b.x * uv, b.z * uv));
            uvs.Add(new Vector2(c.x * uv, c.z * uv));
            uvs.Add(new Vector2(d.x * uv, d.z * uv));
            colors.Add(new Color(0f, 0f, 0f, 1f));
            colors.Add(new Color(0f, 0f, 0f, 1f));
            colors.Add(new Color(1f, 1f, 1f, 1f));
            colors.Add(new Color(1f, 1f, 1f, 1f));
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.y >= 0f)
            {
                bank.Add(i); bank.Add(i + 1); bank.Add(i + 2);
                bank.Add(i); bank.Add(i + 2); bank.Add(i + 3);
            }
            else
            {
                bank.Add(i); bank.Add(i + 2); bank.Add(i + 1);
                bank.Add(i); bank.Add(i + 3); bank.Add(i + 2);
            }
        }

        /// <summary>格子的稳定哈希：地形色阶和法线扰动都用它，保证同一张图每次生成一模一样。</summary>
        private static uint Hash(int x, int y)
        {
            uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663);
            h ^= h >> 13;
            h *= 0x5bd1e995u;
            h ^= h >> 15;
            return h == 0u ? 1u : h;
        }

        // ---------------- 外部入口（HUD 调用） ----------------

        /// <summary>
        /// 选哪座兵营出兵：**队列最短的那座**，平手按 id 取小的（确定性，录像不会分叉）。
        ///
        /// 原来固定用 `NearestBuilding(..., 0, 0)`，也就是"离地图原点最近"的那座。
        /// 多兵营的时候第二座永远空转，玩家造了等于白造（2026-12-05 玩家报告）。
        /// </summary>
        private Building PickBarracks(UnitType type = UnitType.Soldier)
        {
            Building best = null;
            int selId = _selection != null ? _selection.SelectedBuildingId : -1;
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive || b.Team != Team.Player) continue;
                if (b.Type != BuildingType.Barracks || !b.Complete) continue;

                if (b.Id == selId && b.Queue.Count < Defs.QueueCapacity)
                {
                    best = b;
                    break;
                }
                if (best == null) { best = b; continue; }
                if (b.Queue.Count < best.Queue.Count) best = b;
                else if (b.Queue.Count == best.Queue.Count && b.Id < best.Id) best = b;
            }
            return best;
        }

        private void TrainUnit(UnitType type)
        {
            if (_replay != null) return;   // 回放里不能出兵

            Building b = type == UnitType.Peasant
                ? _world.NearestBuilding(Team.Player, BuildingType.Castle, 0f, 0f)
                : PickBarracks(type);
            if (b == null) return;

            // 点了没反应是最容易让人以为"游戏坏了"的，所以每种失败都给一句人话。
            var p = _world.Players[(int)Team.Player];
            var def = Defs.Unit(type);

            if (!_world.HasPopRoom(Team.Player, type))
            {
                if (_hud != null)
                {
                    int queued = _world.QueuedPop(Team.Player);
                    _hud.FlashMessage("人口已满：" + (p.Pop + queued) + " / " + p.PopCap
                                      + "（含队列），先造房屋或升级主城");
                }
                return;
            }

            if (!_world.CanAfford(Team.Player, type))
            {
                if (_hud != null)
                {
                    _hud.FlashMessage("资源不够：" + def.Name + " 需要 "
                                      + CostText(def));
                }
                return;
            }

            if (!_world.CommandTrain(b.Id, type))
            {
                if (_hud != null) _hud.FlashMessage("队列已满（" + Defs.QueueCapacity + "），等它出几个");
                return;
            }
        }

        /// <summary>"40金 15食" 这种给人看的成本串。</summary>
        private static string CostText(UnitDef def)
        {
            var sb = new System.Text.StringBuilder(24);
            if (def.CostGold > 0) sb.Append(def.CostGold).Append("金 ");
            if (def.CostWood > 0) sb.Append(def.CostWood).Append("木 ");
            if (def.CostFood > 0) sb.Append(def.CostFood).Append("食 ");
            if (sb.Length > 0) sb.Length--;
            return sb.ToString();
        }

        private void BeginPlace(BuildingType type)
        {
            _selection.BeginPlace(type);
        }

        private void UpgradeUnit(UnitType type)
        {
            if (_replay != null) return;
            _world.CommandUpgradeUnit(Team.Player, type);
        }

        private void UpgradeSelectedBuilding()
        {
            if (_replay != null) return;
            if (_selection == null || _selection.SelectedBuildingId < 0) return;
            if (!_world.CommandUpgradeBuildingAll(Team.Player, _selection.SelectedBuildingId))
            {
                if (_hud != null) _hud.FlashMessage("资源不够，或同类建筑都在升级/满级");
            }
        }

        /// <summary>选中面板的"拆除"按钮（二次确认在 HudUI 里做）：拆掉选中的己方建筑。</summary>
        private void DemolishSelectedBuilding()
        {
            if (_replay != null) return;
            if (_selection == null || _selection.SelectedBuildingId < 0) return;
            int id = _selection.SelectedBuildingId;
            if (_world.CommandDemolishBuilding(Team.Player, id))
            {
                _selection.SelectedBuildingId = -1;
                if (_hud != null) _hud.FlashMessage("已拆除，退回一半木石");
            }
        }

        // ---------------- 快捷选中 / 头顶文字 ----------------

        private void SelectAllArmy()
        {
            if (_selection != null) _selection.SelectAllMilitary();
        }

        private void SelectArmyOnScreen()
        {
            if (_selection != null) _selection.SelectMilitaryOnScreen();
        }

        /// <summary>开关地图编辑器（F9 或底部「地图编辑」按钮）。打开时模拟自动暂停（ModalOpen）。</summary>
        private void ToggleMapEditor()
        {
            if (_editor == null) return;
            if (_replay != null)
            {
                if (_hud != null) _hud.FlashMessage("回放中不能打开地图编辑器");
                return;
            }
            if (_editor.IsOpen) ExitMapEditor();
            else EnterMapEditor();
        }

        /// <summary>
        /// 从主菜单进编辑器：先按当前设置开一局（编辑器总得有一张图可改），再打开。
        /// 从启动页和从"开局的设置面板"进来都走这里；对局中打开设置再进编辑器不走这条。
        /// </summary>
        private void OpenEditorFromMenu()
        {
            if (_waitingForStart)
            {
                _editorFromMenu = true;
                BeginGame();
            }
            EnterMapEditor();
        }

        private void EnterMapEditor()
        {
            if (_editor == null || _editor.IsOpen) return;
            if (_replay != null)
            {
                if (_hud != null) _hud.FlashMessage("回放中不能打开地图编辑器");
                return;
            }

            if (_selection != null) _selection.CancelPlacement();
            if (_selection != null) _selection.DisarmTouchBoxSelect();

            // 编辑器里左键是画笔：必须停掉框选，否则每拖一下都会拉出一个选择框
            if (_selection != null) _selection.enabled = false;
            _editorExitConfirmUntil = 0f;

            _editor.SetOpen(true);              // 打开后 ModalOpen = true → 模拟冻结

            // 编辑器要看得见整张图：迷雾关掉，镜头拉到能装下整张地图
            if (_fog != null) _fog.SetVisible(false);
            // 编辑器自己的画布在 60，HUD 只有 10 —— 不藏起来，命令条/小地图/升级列会一直露在下面
            if (_hud != null) _hud.SetVisible(false);

            FitEditorCamera();
            LogEditorState();
        }

        /// <summary>
        /// 退出编辑器：把 HUD / 迷雾 / 框选都还回去。
        /// 从主菜单进来的一律回主菜单 —— 以前这里没有统一出口，MapEditor 自己 SetOpen(false)，
        /// 结果 HUD 一直隐藏、也回不了菜单，「试玩」和「退出」看起来是同一个死画面。
        /// </summary>
        private void ExitMapEditor()
        {
            if (_editor == null || !_editor.IsOpen) return;

            if (_editor.HasUnsaved)
            {
                if (Time.unscaledTime < _editorExitConfirmUntil)
                {
                    _editorExitConfirmUntil = 0f;
                }
                else
                {
                    _editorExitConfirmUntil = Time.unscaledTime + 3f;
                    _editor.ShowMessage("还有未保存修改：先点「存盘」，或再按一次退出/F9 丢弃");
                    return;
                }
            }

            _editor.SetOpen(false);
            if (_selection != null) _selection.enabled = true;

            if (_editorFromMenu)
            {
                _editorFromMenu = false;
                if (_hud != null) _hud.SetVisible(true);
                if (_fog != null) _fog.SetVisible(GameSettings.Fog);
                ReturnToMenu();
                return;
            }

            if (_hud != null) _hud.SetVisible(true);
            if (_fog != null) _fog.SetVisible(GameSettings.Fog);
            FocusOnPlayerCastle();
            LogEditorState();
        }

        /// <summary>编辑器里点「试玩」：把编辑中的数据变成真正的一局，并且**把 HUD 交还给玩家**。</summary>
        private void PlayFromEditor(MapData data)
        {
            if (data == null) return;

            // 用设置里的对局规模：编辑器里摆了几座城就摆几座，数据里不够的才自动补
            var world = BuildWorld(data, GameSettings.SideCounts[0]);
            if (world == null)
            {
                Debug.LogWarning("[IronCrown] 自定义地图构造失败（尺寸/主城位置不合法），保持当前局面");
                return;
            }

            _editorFromMenu = false;
            _waitingForStart = false;
            _pauseManual = false;

            if (_editor != null) _editor.SetOpen(false);
            if (_splash != null) _splash.Close();
            if (_selection != null) _selection.enabled = true;
            if (_hud != null) _hud.SetVisible(true);

            LoadWorld(world);

            if (_fog != null) _fog.SetVisible(GameSettings.Fog);
            FocusOnPlayerCastle();

            Debug.Log(string.Format(
                "[IronCrown] 编辑器试玩：地图 {0}×{0}  单位 {1}  建筑 {2}  资源点 {3}  HUD {4}  暂停 {5}",
                world.Map.Size, world.Units.Count, world.Buildings.Count, world.Nodes.Count,
                _hud != null && _hud.CanvasVisible ? "显示" : "隐藏", Paused));
        }

        /// <summary>编辑器里点「读盘」：把存过的地图读**回编辑器**继续改（不是直接开局）。</summary>
        private void LoadIntoEditor(MapData data)
        {
            if (data == null) return;

            // 读盘按**当前对局模式**重建：标准两方继续走旧路径；三方/不等人数按新路径，
            // 这样第三方主城和每方人数不会被 MapEditor 读盘时丢掉。
            World world = GameSettings.IsStandardMode
                ? World.CreateCustom(data, GameSettings.SideCounts[0])
                : World.CreateCustom(data, GameSettings.Sides, GameSettings.SideCounts);
            if (world == null)
            {
                string msg = "读盘失败：地图缺少当前模式需要的主城，或主城位置不合法";
                Debug.LogWarning("[IronCrown] " + msg);
                if (_editor != null && _editor.IsOpen) _editor.ShowMessage(msg);
                return;
            }

            _editorFromMenu = true;    // 读进来的图还没真正开过局：退出时回主菜单
            _waitingForStart = true;   // 也不要在编辑器背后偷偷把这一局跑起来

            LoadWorld(world);
            if (_editor != null)
            {
                _editor.Bind(world);
                _editor.SetOpen(true);
            }

            if (_hud != null) _hud.SetVisible(false);
            if (_fog != null) _fog.SetVisible(false);
            if (_selection != null) _selection.enabled = false;

            FitEditorCamera();
        }

        /// <summary>编辑器视角：整张地图装进画面。</summary>
        private void FitEditorCamera()
        {
            if (_rig == null || _world == null) return;
            _rig.FrameWhole(_world.Map.Size);
        }

        /// <summary>回到玩家主城（退出编辑器 / 试玩开局）。</summary>
        private void FocusOnPlayerCastle()
        {
            if (_rig == null || _world == null) return;

            var castle = _world.NearestCastle(Team.Player, 0f, 0f);
            if (castle != null) _rig.FrameAt(castle.X, castle.Z, _rig.defaultZoom);
            else _rig.FrameAt(0f, 0f, _rig.defaultZoom);
        }

        /// <summary>诊断：编辑器"一片黑"这类问题在无窗口环境看不见，打一行日志好定位。</summary>
        private void LogEditorState()
        {
            Debug.Log(string.Format(
                "[地图编辑器] {0}  地图 {1}×{1}  地形网格 {2}  迷雾渲染 {3}  HUD 画布 {4}  相机 ({5:0.0}, {6:0.0}, {7:0.0}) 启用 {8}  从菜单进入 {9}",
                _editor != null && _editor.IsOpen ? "打开" : "关闭",
                _world != null ? _world.Map.Size : 0,
                _terrainGo != null ? "有" : "无",
                _fog != null ? (_fog.Visible ? "开" : "关") : "无",
                _hud != null ? (_hud.CanvasVisible ? "显示" : "隐藏") : "无",
                _cam != null ? _cam.transform.position.x : 0f,
                _cam != null ? _cam.transform.position.y : 0f,
                _cam != null ? _cam.transform.position.z : 0f,
                _cam != null ? _cam.enabled.ToString() : "无",
                _editorFromMenu));
        }

        /// <summary>市场：一次换 100，按 4 折折金。World.SellFood/SellWood 本来就有，之前只有 AI 在用。</summary>
        /// <summary>资源点的目标高度（米），顺序同 `ResType`：金矿 / 树 / 石料。
        /// 2026-12-14 调整史：石料 1.8 → 2.4（"小的看不见"）→ 1.8（"有些大"）→ **1.7**；
        /// 金矿 1.6 → **1.5**。石料/金矿的网格换成 Poly Haven 的 CC0 岩石扫描件
        /// （见 Tools/PolyHaven + Tools/Blender/make_ph_res.py），原来 0 A.D. 的石/矿
        /// 玩家评价是"看不出来是石头，像木头""金色成分不高"。</summary>
        private static readonly float[] ResHeight = { 1.15f, 4.2f, 1.25f };

        /// <summary>地面细节贴图（灰度，乘在地形基色上）。</summary>
        private Texture2D _groundDetail;

        /// <summary>每种地形的扫描贴图（水为 null，改用灰度细节图 × 蓝色基色）。</summary>
        private Texture2D[] _groundTex;

        /// <summary>上一次建地形用的外观下标（0 新 / 1 旧）；变了才重建，没变就不白跑一遍。</summary>
        private int _terrainLookApplied = -1;

        /// <summary>对应资源是不是用上了 0 A.D. 的模型（没用上就还按老的"1 m 立方体居中"摆）。</summary>
        private readonly bool[] _resModel = new bool[3];
        /// <summary>Android 资源点是否走了专用非实例化着色器（0.324 修复资源不可见）。</summary>
        private bool _resAndroidShader;
        private bool _resDiagDone;

        /// <summary>模型 → 目标米数的等比缩放。用**世界尺寸**反算：FBX 里可能留着节点缩放
        /// （实测石料 0.287），只看 `mesh.bounds` 会算错。</summary>
        private readonly float[] _resScale = { 1f, 1f, 1f };

        /// <summary>
        /// 把 `Resources/Models/Res/{gold,wood,stone}.fbx` 换成资源点的网格+材质。
        ///
        /// 为什么能这么省事：资源点本来就"一个批次 = 一个网格 + 一个材质"，而树（0 A.D.）
        /// 和石/矿（Poly Haven 的岩石扫描件）都是"一个网格 + 一张贴图"。模型在 Blender 里
        /// 已经归一到"底面贴地、总高 1 m"，运行时只按 `ResHeight` 拉高度。
        /// 缺文件时保留内置几何体，不影响开局。
        /// </summary>
        private void LoadResourceModels()
        {
            string[] names = { "gold", "wood", "stone" };
            int[] batches = { BatchGold, BatchWood, BatchStone };
            // Android：资源点从 FBX 克隆的 Standard + 运行时实例化在真机上不可见（0.323 用户反馈）。
            // 改用 Resources 里的 IronCrown/Resource（不依赖实例化变体）+ 逐对象 DrawMesh；
            // Windows 保持原来的 Standard + DrawMeshInstanced，行为不变。
            Shader androidShader = DeviceInput.IsAndroid
                ? Resources.Load<Shader>("Shaders/IronCrownResource") : null;
            if (DeviceInput.IsAndroid && androidShader == null)
                Debug.LogWarning("[资源] Android 找不到 Resources/Shaders/IronCrownResource，退回 Standard 非实例化");
            int ok = 0;
            for (int i = 0; i < 3; i++)
            {
                var go = Resources.Load<GameObject>("Models/Res/" + names[i]);
                if (go == null)
                {
                    Debug.LogWarning("[资源] 缺 Models/Res/" + names[i] + ".fbx，继续用内置几何体");
                    continue;
                }
                var mf = go.GetComponentInChildren<MeshFilter>(true);
                var mr = go.GetComponentInChildren<MeshRenderer>(true);
                if (mf == null || mf.sharedMesh == null)
                {
                    Debug.LogWarning("[资源] " + names[i] + " 没有网格");
                    continue;
                }
                _batchMeshes[batches[i]] = mf.sharedMesh;
                // 世界高度 = 本地包围盒 × 节点缩放。Blender 侧已经烘成"1 m 高"，但 FBX 里
                // 可能还留着一个节点缩放（石料实测 0.287），所以按世界尺寸反算，结果才是对的。
                float worldH = mf.sharedMesh.bounds.size.y * Mathf.Abs(mf.transform.lossyScale.y);
                _resScale[i] = worldH > 0.01f ? ResHeight[i] / worldH : ResHeight[i];
                if (mr != null && mr.sharedMaterial != null)
                {
                    var old = _materials[batches[i]];
                    Material mat;
                    if (DeviceInput.IsAndroid)
                    {
                        if (androidShader != null)
                        {
                            mat = new Material(androidShader) { name = "Res." + names[i] };
                            mat.mainTexture = mr.sharedMaterial.mainTexture;
                            var srcTint = mr.sharedMaterial.color;
                            // 自定义 shader 带 alpha test：金/石贴图没有 alpha 通道，tint 的 alpha 必须固定为 1，
                            // 否则 FBX 材质里若 alpha=0 会把整块资源裁没。
                            mat.color = new Color(srcTint.r, srcTint.g, srcTint.b, 1f);
                            mat.SetFloat("_Cutoff", 0.35f);
                            mat.enableInstancing = false;
                            _resAndroidShader = true;
                        }
                        else
                        {
                            mat = new Material(mr.sharedMaterial) { name = "Res." + names[i] };
                            mat.enableInstancing = false;   // 不走实例化，避免 Android 变体缺失
                            if (i == (int)ResType.Wood) MakeCutout(mat);
                        }
                    }
                    else
                    {
                        mat = new Material(mr.sharedMaterial) { name = "Res." + names[i] };
                        mat.enableInstancing = true;    // DrawMeshInstanced 的必要条件
                        if (i == (int)ResType.Wood) MakeCutout(mat);  // 树叶是 alpha 贴图
                    }
                    _materials[batches[i]] = mat;
                    if (old != null) Destroy(old);  // 老材质是 NewMaterial 建的，不销毁就漏一个
                    Debug.Log("[资源] " + names[i] + " 材质 shader=" + (mat.shader != null ? mat.shader.name : "<null>")
                              + " tex=" + (mat.mainTexture != null ? mat.mainTexture.width + "×" + mat.mainTexture.height : "无")
                              + " instancing=" + mat.enableInstancing + " keywords=[" + string.Join(",", mat.shaderKeywords) + "]");
                }
                _resModel[i] = true;
                ok++;
            }
            Debug.Log("[资源] 资源点模型 " + ok + "/3（树 " + ResHeight[(int)ResType.Wood]
                      + " m / 石 " + ResHeight[(int)ResType.Stone] + " m / 矿 " + ResHeight[(int)ResType.Gold] + " m）");
        }

        /// <summary>
        /// 青草丛：两片交叉的带 alpha 四边形 + 一张程序生成的贴图（`Tools\MakeGrassTuft.ps1`）。
        ///
        /// 为什么用"交叉面片"而不是模型：一丛草在 RTS 镜头里只有十几个像素，三角面越少越好；
        /// 两张面片 + alpha 裁切 = 8 个三角形，一个批次能撒几千丛。
        /// 法线统一朝上（不管面片朝向），这样背面和侧面受光一致，不会一半亮一半死黑。
        /// </summary>
        private void BuildGrassAssets(Shader shader)
        {
            // 注意：`BuildAssets()` 每次都会**重建 `_materials`/`_batchMeshes` 两个数组**，并把每一格
            // 先填成"洋红色占位材质 + 方块网格"。所以这里**不能简单 return** —— 第 96 格会在第 2 次
            // 建批次后退回占位方块。玩家 2026-12-14 的截图里那片"粉红色方块"就是这个：
            // 近看是方块、斜着看还能挡住兵。已建的网格/材质只建一次，但**每次都要重新挂上去**。
            if (_grassMesh != null && _grassMat != null)
            {
                _batchMeshes[BatchGrass] = _grassMesh;
                _materials[BatchGrass] = _grassMat;
                return;
            }

            var tex = Resources.Load<Texture2D>("Textures/grass_tuft");
            if (tex == null)
            {
                Debug.LogWarning("[地形] 缺 Resources/Textures/grass_tuft.png，青草关闭");
                return;
            }

            const float w = 0.46f;
            const float hgt = 0.34f;
            var verts = new List<Vector3>(8);
            var uvs = new List<Vector2>(8);
            var normals = new List<Vector3>(8);
            var tris = new List<int>(12);
            for (int k = 0; k < 2; k++)
            {
                float a = k * Mathf.PI * 0.5f;
                Vector3 right = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (w * 0.5f);
                int b = verts.Count;
                verts.Add(-right);
                verts.Add(right);
                verts.Add(right + Vector3.up * hgt);
                verts.Add(-right + Vector3.up * hgt);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(0f, 1f));
                for (int n = 0; n < 4; n++) normals.Add(Vector3.up);
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 3);
            }
            var mesh = new Mesh { name = "GrassTuft" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            _grassMesh = mesh;

            if (shader == null) shader = FindLitShader();
            var mat = new Material(shader) { name = "Grass" };
            mat.mainTexture = tex;
            mat.color = new Color(0.86f, 0.94f, 0.74f);
            mat.enableInstancing = true;
            // 交叉面片必须双面可见，否则从一侧看过去整丛消失
            mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            MakeCutout(mat);
            _grassMat = mat;
            _batchMeshes[BatchGrass] = mesh;
            _materials[BatchGrass] = mat;
            Debug.Log("[地形] 青草：交叉面片 " + tex.width + "×" + tex.height + "，批次 " + BatchGrass
                      + "，容量 " + BatchGrassCapacity);
        }

        /// <summary>把 Standard 材质切到 Alpha Cutout（树叶用）。</summary>
        private static void MakeCutout(Material m)
        {
            m.SetFloat("_Mode", 1f);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
            m.SetInt("_ZWrite", 1);
            m.DisableKeyword("_ALPHABLEND_ON");
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = 2450;
            m.SetFloat("_Cutoff", 0.35f);
        }

        private void SellResource(bool food)
        {
            if (_world == null || _world.GameOver) return;

            bool ok = food ? _world.SellFood(Team.Player, 100) : _world.SellWood(Team.Player, 100);
            if (_hud == null) return;

            if (!ok) _hud.FlashMessage(food ? "食物不足 100" : "木头不足 100");
            else _hud.FlashMessage((food ? "卖出 100 食物" : "卖出 100 木头") + "　+40 金");
        }

        /// <summary>
        /// 全军进攻：所有作战单位一起攻击移动（attack-move）到敌方主城。
        /// 走的和右键下令是同一条路，所以路上遇到敌人会自己打，打完继续推进。
        /// </summary>
        private void AllArmyAttack()
        {
            if (_world == null || _world.GameOver || _replay != null) return;

            bool hadSustained = _world.IsAllAttackSustained(Team.Player);
            int n = _world.CommandAllAttack(Team.Player);
            if (n == 0 && _hud != null) _hud.FlashMessage("没有可出击的部队");
            else if (hadSustained && _hud != null)
                _hud.FlashMessage("持续进攻已停止：G 只打当前一座主城");
        }

        /// <summary>
        /// 持续进攻开关：只在玩家点按钮时开启；开启后由 World 在目标被拆时自动换城。
        /// 再点一次只取消“自动换城”，当前目标照常打完，不撤军。
        /// </summary>
        private void ToggleAllArmyAttackSustained()
        {
            if (_world == null || _world.GameOver || _replay != null) return;

            if (_world.IsAllAttackSustained(Team.Player))
            {
                _world.CommandAllAttackSustainedStop(Team.Player);
                if (_hud != null) _hud.FlashMessage("持续进攻：已停止自动换城");
                return;
            }

            int n = _world.CommandAllAttackSustained(Team.Player);
            if (n == 0)
            {
                if (_hud != null) _hud.FlashMessage("没有可出击的部队或目标");
                return;
            }
            if (_hud != null)
                _hud.FlashMessage("持续进攻：拆完当前目标自动打下一座；再点按钮或下新指令取消");
        }

        /// <summary>全军撤退：所有作战单位回主城集结（被偷家、推不动、想先补兵时用）。</summary>
        private void AllArmyRetreat()
        {
            if (_world == null || _world.GameOver || _replay != null) return;

            int n = _world.CommandAllRetreat(Team.Player);
            if (_hud == null) return;

            if (n == 0) _hud.FlashMessage("没有可撤退的部队");
            else _hud.FlashMessage("全军撤退：" + n + " 个兵回主城集结");
        }

        private void CycleLabels()
        {
            if (_labels == null) return;
            _labels.CycleMode();
            if (_hud != null) _hud.SetLabelMode(LabelModeName());
        }

        private string LabelModeName()
        {
            if (_labels == null) return "全部";
        switch (_labels.Mode)
        {
            case LabelMode.Smart: return "仅受伤";
            case LabelMode.SelectedOnly: return "仅选中";
            case LabelMode.Off: return "关闭";
                default: return "全部";
            }
        }

        // ---------------- 暂停 / 倍速 / 退出 ----------------

        private void TogglePause()
        {
            // 面板开着时按不到这个键（modal 拦掉了），所以这里只需翻转"手动暂停"
            _pauseManual = !Paused;
            if (_hud != null) _hud.SetPaused(Paused);
        }

        private void SetSpeed(float speed)
        {
            // 倍速现在是**一个可以自己填的数**（参数面板里那行），所以这里既改运行时、也写回设置，
            // 否则"参数面板填了 1.75、顶栏还显示 ×1、下一局又回到 ×1"。
            _speed = Mathf.Clamp(speed, GameSettings.SpeedMin, GameSettings.SpeedMax);
            GameSettings.SetSpeed(_speed);
            if (_hud != null) _hud.SetSpeed(_speed);

            // 注意：这里**不能**清 _pauseManual。设置面板每次打开都会 ApplyAll → 回调 SetSpeed，
            // 以前那行 `_pauseManual = false` 会让"先手动暂停、再开关一次设置"变成自动继续（玩家实测）。
            if (_hud != null) _hud.SetPaused(Paused);
        }

        private void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// F12 截图 → `%USERPROFILE%\AppData\LocalLow\DefaultCompany\IronCrown\Screenshots\`。
        /// 文件名带时间戳，连拍不会互相覆盖；日志里会打出完整路径，方便直接打开。
        /// </summary>
        private void CaptureScreenshot()
        {
            try
            {
                string dir = System.IO.Path.Combine(Application.persistentDataPath, "Screenshots");
                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);

                string name = "IronCrown_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png";
                string path = System.IO.Path.Combine(dir, name);
                ScreenCapture.CaptureScreenshot(path);
                Debug.Log("[截图] " + path);
                if (_hud != null) _hud.FlashMessage("已截图：" + name);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[截图] 失败：" + e.Message);
            }
        }

        private void Restart()
        {
            ExitReplay();   // 从回放里"重开" = 开一局新的，别让旧的 runner 继续推
            if (_tutorial != null) _tutorial.Close();
            // 自定义对局参数在这里生效：标准 1v1/2v2/3v3 沿用所选地图；
            // 其他人数/三方用多阵营平衡图（新模式的图在选择器里没有意义，不能悄悄用旧图）。
            int perSide = GameSettings.SideCounts[0];
            bool standard = GameSettings.IsStandardMode;

            // 标准 1v1/2v2/3v3：内置图 + 编辑器存档；其他人数/三方：自动平衡图或自定义地图槽位。
            int customSlot = 0;
            MapData data = null;
            if (standard)
            {
                // 选的是编辑器里存过的图？（标准下拉列表排在内置图之后）
                customSlot = GameSettings.MapPreset >= MapLibrary.Count
                    ? CustomMaps.SlotAt(GameSettings.MapPreset - MapLibrary.Count)
                    : 0;
                data = customSlot > 0 ? CustomMaps.Load(customSlot) : null;
                if (data == null)
                {
                    if (customSlot > 0)
                        Debug.LogWarning("[IronCrown] 自定义地图不可用（槽位 " + customSlot + "），退回程序生成");
                    data = GameSettings.MapPreset == 0 || GameSettings.MapPreset >= MapLibrary.Count
                        ? MapLibrary.BuildRandom(GameSettings.MapSizeValue, perSide)
                        : MapLibrary.Build(GameSettings.MapPreset, GameSettings.MapSizeValue, perSide);
                }
                else
                {
                    Debug.Log("[IronCrown] 对局使用自定义地图：槽位 " + customSlot
                              + "（" + (data.CountBases(0) + data.CountBases(1)) + " 个主城、"
                              + GameSettings.ModeLabel + "）");
                }
            }
            else
            {
                customSlot = GameSettings.MultiMapSlot;
                if (customSlot > 0)
                {
                    data = CustomMaps.Load(customSlot);
                    if (data == null)
                    {
                        Debug.LogWarning("[IronCrown] 新模式自定义地图不可用（槽位 " + customSlot + "），使用平衡图");
                    }
                    else
                    {
                        if (!MatchSetup.MapCovers(data, Mathf.Clamp(GameSettings.Sides, 2, Teams.MaxSides),
                                                  GameSettings.SideCounts))
                        {
                            Debug.LogWarning("[IronCrown] 新模式自定义地图（槽位 " + customSlot
                                             + "）缺少当前方数需要的主城，使用平衡图");
                            data = null;
                        }
                        else
                        {
                            Debug.Log("[IronCrown] 新模式对局使用自定义地图：槽位 " + customSlot
                                      + "（" + GameSettings.ModeLabel + "）");
                        }
                    }
                }
            }

            var w = BuildWorld(data, perSide);
            if (w == null) return;

            LoadWorld(w);
            FocusOnPlayerCastle();   // 开局镜头对准自己的主城，不用玩家自己拖
            if (GameSettings.HdBudgetIndex == 2 && _hud != null)
                _hud.FlashMessage("高清保护已关闭：大军队的高清对象可能占用大量内存");

            // 上一局存下的倍速（参数面板里可以填任意值）在这一局接着用
            SetSpeed(GameSettings.Speed);
        }

        // ---------------- 回放 ----------------

        private void OpenReplays()
        {
            if (_replays != null) _replays.SetOpen(true);
        }

        /// <summary>
        /// 开始教程：按当前设置开一局，然后在真实对局里一步步提示。
        /// 不做独立教学关 —— 那要另维护一套关卡数据和一条不进正式对局的代码路径。
        /// </summary>
        private void BeginTutorial()
        {
            BeginGame();
            if (_tutorial != null && _world != null) _tutorial.Begin(_world, _selection);
        }

        /// <summary>回放一局：读文件 → 造同样的世界 → 交给 ReplayRunner 推进。</summary>
        private void PlayReplay(string path)
        {
            var replay = Replays.Load(path);
            if (replay == null)
            {
                Debug.LogWarning("[IronCrown] 录像读不出来：" + path);
                return;
            }

            var runner = ReplayRunner.Create(replay);
            if (runner == null)
            {
                RestorePlayerTuning();
                Debug.LogWarning("[IronCrown] 录像造世界失败（地图数据不全？）：" + path);
                return;
            }

            _waitingForStart = false;
            _pauseManual = false;
            _acc = 0f;
            SimulationPacing.Reset();
            VisualQualityScaler.Reset();
            ResetVisualScalerSample();
            _speed = 1f;

            _replay = runner;
            _matchHeader = null;
            _replaySaved = true;      // 看录像不产生新录像

            if (_splash != null && _splash.IsOpen) _splash.Close();

            LoadWorld(runner.World, false);

            // 只许看、不许下令
            if (_selection != null) _selection.Locked = true;
            if (_minimap != null) _minimap.Locked = true;
            if (_hud != null) _hud.SetSpeed(1f);

            FocusOnPlayerCastle();
            UpdateReplayBanner();
            Debug.Log("[IronCrown] 回放开始：" + replay.TickCount + " tick，玩家指令 "
                      + replay.Commands.Count + " 条");
        }

        /// <summary>离开回放（回主菜单 / 重开一局）时把状态复位。</summary>
        private void ExitReplay()
        {
            if (_replay != null) RestorePlayerTuning();
            _replay = null;
            if (_selection != null) _selection.Locked = false;
            if (_minimap != null) _minimap.Locked = false;
            if (_replayBanner != null) _replayBanner.Hide();
        }

        /// <summary>打完一局存录像。开局参数来自 <see cref="BuildWorld"/> 记下的 <c>_matchHeader</c>。</summary>
        private string SaveReplay()
        {
            // 设置里关了「保存回放」就一个字节都不写（不是"存了再隐藏"）
            if (!GameSettings.RecordReplays) return null;
            if (_replaySaved || _replay != null || _matchHeader == null || _world == null) return null;
            if (_world.Recorder == null || _world.NowTick < 200) return null;   // 10 秒以内的对局不值一存

            _replaySaved = true;

            var h = _matchHeader;
            h.Duration = _world.Time;
            h.Winner = _world.Winner;
            h.GameOver = _world.GameOver;
            for (int i = 0; i < Teams.MaxSlots; i++)
            {
                h.Killed[i] = _world.UnitsKilled[i];
                h.Lost[i] = _world.UnitsLost[i];
                h.Razed[i] = _world.BuildingsRazed[i];
                h.Gathered[i] = _world.Gathered[i];
                h.FoodProduced[i] = _world.FoodProduced[i];
            }

            var replay = new Replay { Header = h };
            replay.Commands.AddRange(_world.Recorder.Commands);

            string path = Replays.Save(replay);
            if (path != null) Debug.Log("[IronCrown] 已存录像：" + path);
            return path;
        }

        private void UpdateReplayBanner()
        {
            if (_replayBanner == null || _replay == null) return;

            int now = Mathf.RoundToInt(_replay.World.Time);
            int total = Mathf.RoundToInt(_replay.Replay.Header.Duration);
            string state = Paused ? "已暂停" : "×" + _speed.ToString("0.#");

            _replayBanner.Set("回放   " + Clock(now) + " / " + Clock(total) + "   ·   " + state
                              + "      P 暂停    1 / 2 / 3 倍速    Esc 退出");
        }

        private static string Clock(int sec)
        {
            if (sec < 0) sec = 0;
            return (sec / 60) + ":" + (sec % 60).ToString("00");
        }

        /// <summary>
        /// 按"设置 + 地图数据"造一个世界：地图（自定义/内置/程序生成）→ 起始经济 → AI 难度 → 挂 AI。
        /// 开局和"编辑器试玩"共用这一段，免得两条路各漏一项（以前试玩那局就没挂 AI）。
        /// </summary>
        private World BuildWorld(MapData data, int perSide)
        {
            // 新一局：先解冻并把上一局期间暂存的参数推给 Sim，再抓录像头。
            // 对局中 Tunables.Apply() 只存 Value；本局回放时自然与开局快照一致。
            Tunables.FreezeSim = false;
            Tunables.Apply();
            // 自动采集属于“设置”而不是 F4 数值表；它影响玩家槽位的模拟与录像快照，
            // 对局中改设置只写 GameSettings，下一局在这里统一推给 Sim。
            SimTuning.AutoGatherIdlePeasants = GameSettings.AutoGatherIdlePeasants;

            bool standard = GameSettings.IsStandardMode;

            // 开局参数全部塞进 MatchSetup：回放器（Sim 里的 ReplayRunner）用的是同一个类，
            // 所以"实战"和"重看"造出来的世界是同一份代码造的，不会各差一项。
            var setup = new MatchSetup
            {
                Map = data,
                PerSide = perSide,
                MapSize = GameSettings.MapSizeValue,
                ResourceScale = GameSettings.ResourceScale,
                AiScale = GameSettings.AiScale,
                AllyScale = GameSettings.AllyScale,
                Persona = GameSettings.AiPersona,
            };
            if (!standard)
            {
                setup.Sides = GameSettings.Sides;
                for (int s = 0; s < Teams.MaxSides; s++)
                {
                    setup.SideCounts[s] = GameSettings.SideCounts[s];
                    setup.SideScales[s] = GameSettings.ScaleForSide(s);
                }
            }

            // 恢复三项：跟着设置走（参数面板「恢复默认」会把 Sim 的默认值写回来，这里再对齐一次）
            SimTuning.HealMode = Mathf.Clamp(GameSettings.HealMode, 0, 2);
            SimTuning.NodeRegenScale = GameSettings.RegenScale;
            SimTuning.RepairScale = GameSettings.RepairScale;
            SimTuning.AutoFormation = GameSettings.AutoFormation;
            SimTuning.KiteMode = Mathf.Clamp(GameSettings.KiteMode, 0, 2);
            PerformanceProfile.ApplyRulesToSim();

            var w = setup.Build();
            if (w == null) return null;

            // 录像头：地图用**实际造出来的世界**导出（程序生成的图、自动补的队友基地都能存下来）
            _matchHeader = new ReplayHeader
            {
                Map = MapData.FromWorld(w),
                PerSide = perSide,
                MapSize = w.Map.Size,
                ResourceScale = GameSettings.ResourceScale,
                AiScale = GameSettings.AiScale,
                AllyScale = GameSettings.AllyScale,
                Persona = GameSettings.AiPersona,
                Tuning = SimTuning.Snapshot(),
                Version = VersionInfo.Text,
            };
            if (!standard)
            {
                _matchHeader.Sides = setup.Sides;
                for (int s = 0; s < setup.Sides; s++)
                {
                    _matchHeader.SideCounts[s] = setup.SideCounts[s];
                    _matchHeader.SideScales[s] = setup.SideScales[s];
                }
            }
            _replaySaved = false;
            return w;
        }

        /// <summary>
        /// 换一个世界（重开 / 编辑器试玩都走这里）。
        /// 把"新建世界之后要把哪些系统重新绑一遍"收敛到一处，
        /// 否则每加一个系统就要记得改两个地方，迟早漏掉一个。
        /// </summary>
        private void LoadWorld(World world, bool record = true)
        {
            if (world == null) return;

            // 教程绑定旧 World：载入录像/编辑器试玩/换局后不关掉，提示环和 AI 宽限
            // 还会继续操作旧世界。BeginTutorial 会在 LoadWorld 之后重新 Begin。
            if (_tutorial != null) _tutorial.Close();

            // 非回放的新世界若还挂着旧回放 runner，旧世界会偷偷继续推进。
            // 回放自己的 LoadWorld(record:false) 不走这里，避免把新 runner 清掉。
            if (_replay != null && record) ExitReplay();

            _world = world;

            // 渲染统计按局重新计数；慢 tick 立即补报只在每个采样窗内触发一次。
            _statTimer = 0f;
            _statSlowArmed = true;
            _statPeakMs = 0f;
            _statSimMs = 0f;
            _statRenderMs = 0f;
            _statFrames = 0;

            // 镜头可平移范围跟着**实际**地图走。CameraRig.mapHalfExtent 默认写死 48（96 图的一半），
            // 而全项目没有一处给它赋值 —— 128×128 的图上最外圈 16 米永远拖不到（2026-12-07 玩家报告）。
            if (_rig != null) _rig.mapHalfExtent = world.Map.Size * 0.5f;

            // 实战才录；回放的世界不录（否则 Execute 会把自己再记一遍，还以为是玩家下的令）
            _world.Recorder = record ? new CommandRecorder() : null;
            _world.RulesLocked = !record;
            PerformanceProfile.MidMatchRuleChanger = ChangePerformanceRuleDuringMatch;

            if (_world.Ais.Count == 0) _world.Ais.Add(new SimpleAi(Team.Enemy, GameSettings.AiPersona));

            // 新的一局：结算面板收起来，允许再次弹
            _endShown = false;
            if (_end != null) _end.Hide();

            _selection.Init(_cam, _world);
            _hud.Init(_world, _selection, TrainUnit, BeginPlace, Restart, UpgradeUnit, UpgradeSelectedBuilding,
                DemolishSelectedBuilding);
            if (_fog != null) _fog.Rebind(_world);
            if (_labels != null) _labels.SetSelection(_selection);
            if (_labels != null) _labels.Bind(_world);
            if (_minimap != null) _minimap.Bind(_world);
            if (_alert != null) _alert.Bind(_world);
            if (_editor != null) _editor.Bind(_world);

            // 地形：网格/材质/GameObject 都复用，这里只重填顶点（2026-12-12 修内存泄漏）
            BuildTerrainMesh();

            EnsureHdRenderersForCurrentStyle();

            // 从这一刻起普通 Sim 参数冻结；性能档的 AI 思考间隔是例外，会经 Rule 回放事件中途生效。
            Tunables.FreezeSim = true;
        }

        private HdBuildings _hdBuildings;
        /// <summary>按需初始化日志只打一次，避免每次重开/回放刷屏。</summary>
        private bool _hdLazyReported;

        /// <summary>
        /// 0.326：高清渲染器按当前外观按需创建。默认/低配外观（小兵非高清、建筑非高清）下，
        /// HdUnits.Init 仍会加载 5 个高清兵种、量身高/步频并构建 VAT，HdBuildings.Init 会加载
        /// 21 个建筑 Prefab 并拆部件 —— 这些资源在非高清档完全用不上。
        /// 0.325 之前每次 LoadWorld 都无条件初始化；现在只在当前外观确实用到高清时才建，
        /// 运行中切到高清由 ApplyRenderStyle 再调本方法补建。
        /// </summary>
        private void EnsureHdRenderersForCurrentStyle()
        {
            if (_world == null) return;
            bool unitHd = RenderStyle.Clamp(GameSettings.RenderStyle) == RenderStyle.Hd;
            bool buildHd = EffectiveBuildingStyle() == BuildingStyle.Hd;
            if (unitHd) EnsureHdUnits();
            else if (_hdUnits != null) _hdUnits.SetWorld(_world);   // 旧高清场换局时仍重置，避免保留上一局计数/池
            if (buildHd) EnsureHdBuildings();
            else if (_hdBuildings != null) _hdBuildings.SetWorld(_world);
            if (!_hdLazyReported)
            {
                _hdLazyReported = true;
                Debug.Log("[高清] 按需初始化：小兵=" + (unitHd ? "高清（加载 HdUnits）" : "非高清（跳过 HdUnits）")
                          + "，建筑=" + (buildHd ? "高清（加载 HdBuildings）" : "非高清（跳过 HdBuildings）"));
            }
        }

        private void EnsureHdBuildings()
        {
            if (_hdBuildings == null)
            {
                var go = new GameObject("HdBuildingsRoot");
                go.transform.SetParent(transform, false);
                _hdBuildings = go.AddComponent<HdBuildings>();
                _hdBuildings.Init(_world, _cam);
            }
            else
            {
                _hdBuildings.SetWorld(_world);
            }
        }

        private HdUnits _hdUnits;
        private bool _hdFallbackNotified;

        /// <summary>高清单位渲染器（只在 RenderStyle.Hd 档真正工作）。</summary>
        private void EnsureHdUnits()
        {
            if (_hdUnits == null)
            {
                var go = new GameObject("HdUnitsRoot");
                go.transform.SetParent(transform, false);
                HdUnits.UseVat = true;
                _hdUnits = go.AddComponent<HdUnits>();
                _hdUnits.Init(_world, _cam);
            }
            else
            {
                _hdUnits.SetWorld(_world);
            }
        }

        /// <summary>
        /// 退出时把地形这块原生资源收掉。Unity 不会自动回收 `new Mesh()` / `new Material()`，
        /// 玩家关窗口时留着它们没有意义（编辑器里反复进 Play 还会累积）。
        /// </summary>
        private void OnDestroy()
        {
            PerformanceProfile.MidMatchRuleChanger = null;
            if (_drawCallsRecorder.Valid) _drawCallsRecorder.Dispose();
            if (_setPassRecorder.Valid) _setPassRecorder.Dispose();
            if (_batchesRecorder.Valid) _batchesRecorder.Dispose();
            if (_verticesRecorder.Valid) _verticesRecorder.Dispose();
            if (_terrainMesh != null) { Destroy(_terrainMesh); _terrainMesh = null; }
            if (_terrainMats != null)
            {
                for (int i = 0; i < _terrainMats.Length; i++)
                    if (_terrainMats[i] != null) Destroy(_terrainMats[i]);
                _terrainMats = null;
            }
        }

        private bool ChangePerformanceRuleDuringMatch(float interval)
        {
            return _world != null && _world.RequestAiThinkInterval(interval);
        }

        /// <summary>编辑器里点"试玩"：把当前编辑的地图数据变成真正的一局。</summary>
        public void PlayCustomMap(MapData data)
        {
            PlayFromEditor(data);
        }
    }
}
