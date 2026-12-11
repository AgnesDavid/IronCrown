using System.Collections.Generic;
using IronCrown.Sim;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 把 Sim.World 接进 Unity：搭地图、跑 20 Hz 逻辑、实例化渲染、画 HUD。
    /// 打开任意场景按 Play 就自动出现（RuntimeInitializeOnLoadMethod）。
    /// </summary>
    public sealed class BattleBootstrap : MonoBehaviour
    {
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
        private ReplayBanner _replayBanner;
        private Tutorial _tutorial;

        /// <summary>这一局的开局参数，打完存录像时用（存的是"怎么开的局"，不是结束时才补）。</summary>
        private ReplayHeader _matchHeader;

        /// <summary>这一局已经存过录像了（结算面板只弹一次，这里也只要存一次）。</summary>
        private bool _replaySaved;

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
            if (SideOf(team) == 0) return (int)team == 0 ? 0 : 1;
            return 2;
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
        private int[] _batchCount;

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
            GameSettings.Load();
            CustomMaps.ImportLegacy();   // 老版本的单文件地图搬进 1 号槽位，别让玩家的图丢了
            Tunables.Load();             // 参数面板的值也是"下一局生效"，所以必须在造世界之前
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
            img.color = new Color(0.10f, 0.12f, 0.10f);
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
            t.color = new Color(0.85f, 0.78f, 0.60f);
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

            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "-autostart") autostart = true;
                else if (i + 1 < args.Length && args[i] == "-shot") path = args[i + 1];
                else if (i + 1 < args.Length && args[i] == "-shotdelay") float.TryParse(args[i + 1], out delay);
            }

            if (autostart)
            {
                // 按钮回调里是 `OnStart(); Close();`，这里照抄同样的顺序
                _splash.Close();
                BeginGame();
            }

            if (string.IsNullOrEmpty(path)) return;
            _shotPath = path;
            StartCoroutine(ShotRoutine(path, delay));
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

        private System.Collections.IEnumerator ShotRoutine(string path, float delay)
        {
            yield return new WaitForSecondsRealtime(delay * 0.45f);
            RunUiClickTest();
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
            // 开局把镜头放在自己的基地附近（基地在左下角），别一上来就怼着地图中心
            rig.FrameAt(-mapSize * 0.36f, -mapSize * 0.33f, 16f);

            if (FindObjectOfType<Light>() == null)
            {
                var lightGo = new GameObject("Directional Light");
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.15f;
                light.color = new Color(1f, 0.96f, 0.88f);
                light.shadows = LightShadows.Soft;
                light.shadowStrength = 0.85f;
                lightGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);

                // 补一盏冷色反向光，避免阴影面全黑（比调 ambient 更有体积感）
                var fillGo = new GameObject("Fill Light");
                var fill = fillGo.AddComponent<Light>();
                fill.type = LightType.Directional;
                fill.intensity = 0.32f;
                fill.color = new Color(0.55f, 0.68f, 1f);
                fill.shadows = LightShadows.None;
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

            QualitySettings.antiAliasing = 4;
            QualitySettings.shadows = ShadowQuality.All;
            Application.targetFrameRate = 120;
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

            _overlay = GetComponent<WorldOverlay>();
            if (_overlay == null) _overlay = gameObject.AddComponent<WorldOverlay>();
            _overlay.Init(_cam);
        }

        /// <summary>第 2 段：HUD 画布（最贵的一段：几百个 UI 物体）+ 下拉弹层 + 头顶血条。</summary>
        private void BuildHudSystems()
        {
            _hud = GetComponent<HudUI>();
            if (_hud == null) _hud = gameObject.AddComponent<HudUI>();
            _hud.Init(_world, _selection, TrainUnit, BeginPlace, Restart, UpgradeUnit, UpgradeSelectedBuilding);
            _hud.OnTogglePause = TogglePause;
            _hud.OnSpeed = SetSpeed;
            _hud.OnQuit = QuitGame;
            _hud.OnMainMenu = ReturnToMenu;
            _hud.OnSelectArmy = SelectAllArmy;
            _hud.OnSelectOnScreen = SelectArmyOnScreen;
            _hud.OnCycleLabels = CycleLabels;
            _hud.OnAllAttack = AllArmyAttack;
            _hud.OnAllRetreat = AllArmyRetreat;
            _hud.OnOpenEditor = ToggleMapEditor;
            _hud.OnSellFood = () => SellResource(true);
            _hud.OnSellWood = () => SellResource(false);

            // 下拉弹层（倍速、设置里的选项）都挂在 HUD 画布下，独立 Canvas 排到 400
            UiDropdown.Init(_hud.CanvasRoot, _hud.Font);

            _labels = GetComponent<UnitLabels>();
            if (_labels == null) _labels = gameObject.AddComponent<UnitLabels>();
            _labels.Init(_hud.CanvasRoot, _cam, _hud.Font);
            _labels.SetSelection(_selection);
            _labels.Bind(_world);
        }

        /// <summary>第 3 段：跟世界绑定的系统（小地图 / 迷雾 / 音效 / 音乐 / 粒子 / 箭矢 / 警报）。</summary>
        private void BuildGameSystems()
        {
            _minimap = GetComponent<Minimap>();
            if (_minimap == null) _minimap = gameObject.AddComponent<Minimap>();
            _minimap.Init(_world, _rig, _selection, (RectTransform)_hud.CanvasRoot, new Vector2(-20f, 26f), 210f);

            _fog = GetComponent<FogOfWar>();
            if (_fog == null) _fog = gameObject.AddComponent<FogOfWar>();
            _fog.Init(_world);

            _sfx = GetComponent<SfxManager>();
            if (_sfx == null) _sfx = gameObject.AddComponent<SfxManager>();
            _sfx.Init();

            // 背景音乐：和平用合成分轨，交战优先用玩家自己放进 Music\ 的曲子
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
            _alert.Init(_world, _rig, _sfx, _hud.CanvasRoot, _hud.Font);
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
        }

        private void OpenSettings()
        {
            if (_settings == null) return;
            _settings.SetOpen(!_settings.IsOpen);
        }

        /// <summary>
        /// 画面风格变了：只重建"用哪块网格 + 材质"，世界和模拟一概不动。
        /// 设置项本身已经写进 <see cref="GameSettings.RenderStyle"/>，这里只处理渲染。
        /// </summary>
        /// <summary>
        /// 建筑外观实际档位：0 = 跟随画面风格，1 = 极简方块，2 = 精细剪影，3 = 低多边形模型，
        /// 4 = 加固石砌（模型 + 垛口/角柱）。
        /// 分开是为了"小兵用极简、建筑用模型"这种组合也能选。
        /// </summary>
        private static int EffectiveBuildingStyle()
        {
            int b = Mathf.Clamp(GameSettings.BuildStyle, 0, 4);
            if (b == 0) return RenderStyle.Clamp(GameSettings.RenderStyle);
            if (b == 4) return BuildingStyle.Fortified;
            if (b == 3) return BuildingStyle.Model;
            return b - 1;
        }

        private void ApplyRenderStyle()
        {
            int unit = RenderStyle.Clamp(GameSettings.RenderStyle);
            int build = EffectiveBuildingStyle();
            if (_shapes != null && _shapes.Style == unit && _shapes.BuildStyle == build) return;
            BuildAssets();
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

            Color teamBlue = new Color(0.34f, 0.58f, 0.98f);
            Color teamAlly = new Color(0.30f, 0.86f, 0.80f);   // 队友：青色，一眼看出"这不是我的兵"
            Color teamRed = new Color(0.90f, 0.34f, 0.30f);

            Color selBlue = new Color(0.72f, 0.95f, 1.00f);
            Color selAlly = new Color(0.62f, 1.00f, 0.94f);
            Color selRed = new Color(1.00f, 0.74f, 0.42f);

            Color[] teamColors = { teamBlue, teamAlly, teamRed };
            Color[] selColors = { selBlue, selAlly, selRed };

            // ---- 单位：身体 + 部件（部件共用身体的材质，所以只多几个 draw call，不多材质） ----
            for (int side = 0; side < 3; side++)
            {
                for (int sel = 0; sel < 2; sel++)
                {
                    for (int k = 0; k < 5; k++)
                    {
                        int slot = UnitSlot(side, sel == 1, (UnitType)k);
                        Color c = sel == 1 ? selColors[side] : teamColors[side];

                        int body = UnitBodyBatch(slot);
                        if (_shapes.Style == RenderStyle.Model)
                        {
                            // 人物自带贴图，队伍色只能"染"进去（40%，选中 55%）：
                            // 照搬原来那种纯色 tint 会把人物压成一坨单色塑料。
                            var tint = Color.Lerp(Color.white, c, sel == 1 ? 0.55f : 0.40f);
                            var um = UnitModels.CreateMaterial(shader, (UnitType)k, tint);
                            _owned.Add(um);
                            _materials[body] = um;
                        }
                        else
                        {
                            _materials[body] = NewMaterial(shader, Brighten(c, TypeBrightness[k]));
                        }
                        _batchMeshes[body] = MeshOr(_shapes.UnitBody[k], _cubeMesh);

                        if (_shapes.UnitPart[k] != null)
                        {
                            int part = UnitPartBatch(slot);
                            _materials[part] = _materials[body];   // 同一块材质，不额外建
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
            Color[] buildColors = { buildP, buildE };
            // 模型档的队伍色：调色板本身已经有木头/石头的颜色，tint 太重会压成塑料蓝/塑料红
            Color[] modelTints = { new Color(0.82f, 0.90f, 1.05f), new Color(1.05f, 0.86f, 0.80f) };
            for (int side = 0; side < 2; side++)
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
            _batchMeshes[BatchGold] = MeshOr(_shapes.Res[0], _cubeMesh);
            _batchMeshes[BatchWood] = MeshOr(_shapes.Res[1], _cubeMesh);
            _batchMeshes[BatchStone] = MeshOr(_shapes.Res[2], _cubeMesh);

            for (int i = 0; i < BatchCount; i++)
            {
                if (_materials[i] == null) _materials[i] = NewMaterial(shader, Color.magenta);
                if (_batchMeshes[i] == null) _batchMeshes[i] = _cubeMesh;
                _batches[i] = new Matrix4x4[BatchCapacity];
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
            if (_world == null) return;
            // 启动分帧还没跑完：读世界/批次会读到 null（见 StartupRoutine）
            if (!_startupDone) return;

            UpdateMusicMood();

            float dt = 1f / Mathf.Max(1f, tickHz);

            // 设置面板 / 参数面板打开时，游戏快捷键一律不响应（否则改键时会误触发动作）
            bool modal = (_settings != null && _settings.IsOpen) || (_tuning != null && _tuning.IsOpen);

            // 暂停有两个来源：玩家自己按的（_pauseManual）和"面板开着"（ModalOpen）。
            // 以前只有一个 _paused 布尔，打开设置再关掉会把玩家手动暂停的状态一起吃掉，
            // 而且暂停按钮不会变成"继续"——按钮在说谎。现在统一由 Paused 派生。
            if (Paused != _pauseShown)
            {
                _pauseShown = Paused;
                if (_hud != null) _hud.SetPaused(Paused);
            }

            // 每帧按设置刷新迷雾可见性 —— 但**地图编辑器打开时必须关掉**，
            // 否则这一行会把编辑器里刚关掉的迷雾又打开（表现就是"编辑器一片黑"）。
            if (_fog != null) _fog.SetVisible(!(_editor != null && _editor.IsOpen) && GameSettings.Fog);

            // 地图编辑器：F9（原来用 E，2026-12-11 把 Q/E 让给"镜头左右转"了；
// 编辑器还有启动页和设置面板两个入口，不靠这个快捷键也能进）
            if (!_waitingForStart && !modal && Input.GetKeyDown(KeyCode.F9))
            {
                ToggleMapEditor();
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
                if (Input.GetKeyDown(KeyCode.F4)) ToggleTuning();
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

            if (!Paused && !_waitingForStart)
            {
                _acc += Time.deltaTime * _speed;
                int guard = 0;
                int maxSteps = _speed > 1.5f ? 8 : 4;

                UnityEngine.Profiling.Profiler.BeginSample("IronCrown.Sim.Tick");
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
                if (guard >= maxSteps) _acc = 0f;

                // 事件交给音效/粒子，然后清空
                if (_world.Events.Count > 0)
                {
                    if (_sfx != null) _sfx.Consume(_world);
                    if (_fx != null) _fx.Consume(_world);
                    if (_arrows != null) _arrows.Consume(_world);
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

            UnityEngine.Profiling.Profiler.BeginSample("IronCrown.Render");
            RenderStats.BeginFrame();
            RenderBatches(alpha);
            if (_overlay != null) _overlay.Draw(_world, _selection);
            DrawPlacementGhost();
            UnityEngine.Profiling.Profiler.EndSample();

            if (_shotPath != null && _diagFrames++ == 120) LogRenderDiagnostics();

            LogRenderStatsSample();
        }

        // ---------------- 渲染开销采样 ----------------
        //
        // 这台机器上不能随便起 exe 看 Frame Debugger（有过把桌面卡死的先例），所以把
        // 每帧的绘制调用数写进日志：玩家正常玩一局，把 exe 目录的 Player.log 发回来就能分析。
        // 只采前 6 次（开局 1 分钟），避免长时间游玩被日志淹没。

        private float _statTimer;
        private int _statSamples;

        private void LogRenderStatsSample()
        {
            if (_statSamples >= 6) return;

            _statTimer += Time.unscaledDeltaTime;
            if (_statTimer < 10f) return;

            _statTimer = 0f;
            _statSamples++;

            Debug.Log(string.Format(
                "[渲染统计] {0:0.0}s  FPS {1:0}  帧 {2:0.00} ms  批次数 {3}（实例 {4}）  单次绘制 {5}  合计 {6}  draw  单位 {7}  建筑 {8}",
                _world.Time,
                1f / Mathf.Max(0.0001f, Time.smoothDeltaTime),
                Time.smoothDeltaTime * 1000f,
                RenderStats.LastInstancedCalls, RenderStats.LastInstances, RenderStats.LastMeshCalls,
                RenderStats.LastInstancedCalls + RenderStats.LastMeshCalls,
                _world.Units.Count, _world.Buildings.Count));
        }

        // ---------------- 渲染 ----------------

        private void RenderBatches(float alpha = 0f)
        {
            for (int i = 0; i < BatchCount; i++) _batchCount[i] = 0;

            // 地图编辑器里必须看见**整张图**。迷雾只是"不画"，但逻辑上的可见/已探索格子
            // 开局时只覆盖自家基地周围，所以下面几处按迷雾裁剪的判断在编辑器里要全部跳过 ——
            // 否则表现就是"资源点没有、对方主城没有，只有自己家门口那一圈"（用户实测）。
            bool editorView = _editor != null && _editor.IsOpen;

            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;

                // 战争迷雾：看不见的敌人不渲染（迷雾**关掉**时要全都能看见）
                if (!editorView && !FogOff && u.Team != Team.Player && !_world.IsVisible(u.X, u.Z)) continue;
                int k = (int)u.Type;
                bool selected = _selection != null && _selection.IsSelected(u.Id);
                int slot = UnitSlot(SideGroup(u.Team), selected, u.Type);

                float x = Mathf.Lerp(u.PrevX, u.X, alpha);
                float z = Mathf.Lerp(u.PrevZ, u.Z, alpha);
                float h = u.Def.Height * TypeHeight[k];
                float w = u.Radius * 2f * TypeWidth[k];
                // 程序化动画：移动时上下颠一下（没有骨骼资源时的替代方案）
                float bob = 0f;
                if (u.State == UnitState.Moving)
                {
                    float phase = (u.Id % 16) * 0.4f;
                    bob = Mathf.Abs(Mathf.Sin(Time.time * 9f + phase)) * 0.1f;
                }

                Vector3 bodyScale = _shapes != null ? _shapes.UnitBodyScale[k] : Vector3.one;
                Add(UnitBodyBatch(slot),
                    new Vector3(x, h * 0.5f + bob, z),
                    new Vector3(w * bodyScale.x, h * bodyScale.y, w * bodyScale.z));

                // 标志物部件（盾 / 箭袋 / 骑手）。极简档没有部件，对应批次永远是空的。
                if (_shapes != null && _shapes.UnitPart[k] != null)
                {
                    Vector3 partScale;
                    if (ShapeLayout.UnitPartScale(k, h, w, out partScale))
                    {
                        Add(UnitPartBatch(slot),
                            ShapeLayout.UnitPartPos(u.Type, x, z, h, w, bob),
                            partScale);
                    }
                }

                // 手上的东西：草帽 / 剑 / 弓 / 长枪。远看是一小撮颜色，近看能分清兵种。
                AddEquipment(u, x, z, h, w, bob);
            }

            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive) continue;
                if (!editorView && !FogOff && b.Team != Team.Player && !_world.IsVisible(b.X, b.Z)) continue;

                int side = SideOf(b.Team) == 0 ? 0 : 1;
                float size = b.Def.Size;
                float full = BuildingVisualHeight(b.Type);
                float h = Mathf.Lerp(0.35f, full, Mathf.Clamp01(b.Progress));

                var center = new Vector3(b.X, h * 0.5f, b.Z);
                Vector3 bodyScale = _shapes != null ? _shapes.BuildBodyScale[(int)b.Type] : Vector3.one;
                Add(BuildingBodyBatch(side, b.Type), center,
                    new Vector3(size * bodyScale.x, h * bodyScale.y, size * bodyScale.z));

                // 附加件（塔楼 / 屋顶 / 垛口 / 圆顶）：**建好了才出现**，
                // 这样"半成品是个矮方块、完工时长出屋顶"本身就是一个进度提示。
                if (_shapes != null && _shapes.BuildPart[(int)b.Type] != null && b.Progress >= 1f)
                {
                    Vector3 ppos, pscale;
                    Quaternion prot;
                    if (ShapeLayout.BuildingPart(b.Type, center, h, size, out ppos, out pscale, out prot))
                        Add(BuildingPartBatch(side, b.Type), ppos, pscale, prot);
                }
            }

            for (int i = 0; i < _world.Nodes.Count; i++)
            {
                var n = _world.Nodes[i];
                if (!n.Alive) continue;
                // 资源点也要服从"迷雾关掉"：以前漏了这一处，关掉迷雾后兵和建筑都看得见、
                // 只有地图上的金矿/树/石料还是不出现（玩家实测）。
                if (!editorView && !FogOff && !_world.IsExplored(n.X, n.Z)) continue;

                int batch = n.Kind == ResType.Gold ? BatchGold
                          : (n.Kind == ResType.Wood ? BatchWood : BatchStone);
                float scale = n.Kind == ResType.Gold ? 1.0f : (n.Kind == ResType.Wood ? 1.4f : 1.15f);
                int ri = n.Kind == ResType.Gold ? 0 : (n.Kind == ResType.Wood ? 1 : 2);
                Vector3 rs = _shapes != null ? _shapes.ResScale[ri] : Vector3.one;
                Add(batch, new Vector3(n.X, 0.5f, n.Z),
                    new Vector3(scale * rs.x, 1.0f * rs.y, scale * rs.z));
            }

            for (int i = 0; i < BatchCount; i++)
            {
                int count = _batchCount[i];
                if (count == 0) continue;
                if (useInstancing && SystemInfo.supportsInstancing)
                {
                    RenderStats.AddInstanced(count);
                    Graphics.DrawMeshInstanced(_batchMeshes[i], 0, _materials[i], _batches[i], count);
                }
                else
                {
                    RenderStats.AddMesh(count);
                    for (int k = 0; k < count; k++)
                        Graphics.DrawMesh(_batchMeshes[i], _batches[i][k], _materials[i], 0);
                }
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
                case BuildingType.Wall: return 1.2f;
                default: return 1.5f;
            }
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
            _world.Map.CellToWorld(gx, gy, out wx, out wz);

            _ghostBlock.SetVector("_Color",
                valid ? new Color(0.35f, 1f, 0.55f, 0.32f) : new Color(1f, 0.35f, 0.30f, 0.32f));

            var m = Matrix4x4.TRS(new Vector3(wx, h * 0.5f, wz), Quaternion.identity,
                new Vector3(def.Size, h, def.Size));
            RenderStats.AddMesh();
            Graphics.DrawMesh(_cubeMesh, m, _ghostMat, 0, _cam, 0, _ghostBlock);
        }

        private void Add(int batch, Vector3 pos, Vector3 scale)
        {
            Add(batch, pos, scale, Quaternion.identity);
        }

        private void Add(int batch, Vector3 pos, Vector3 scale, Quaternion rot)
        {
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

            var verts = new System.Collections.Generic.List<Vector3>(cellCount * 4);
            var normals = new System.Collections.Generic.List<Vector3>(cellCount * 4);
            var uvs = new System.Collections.Generic.List<Vector2>(cellCount * 4);

            // 每种地形 3 个色阶（深/中/浅），格子和格子之间就有明暗差，不再是一整块纯色。
            // 6 种 × 3 档 = 18 个 submesh；地形本来就只有 1 个物体，多 12 个 draw call 可以忽略。
            const int Tones = 3;
            var tris = new System.Collections.Generic.List<int>[6 * Tones];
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

                    // 法线轻微扰动（±3°）：平行光打上去，格子之间就有了像低多边形地形那样的细微明暗
                    float tiltX = ((h & 0xFF) / 255f - 0.5f) * 0.10f;
                    float tiltZ = (((h >> 8) & 0xFF) / 255f - 0.5f) * 0.10f;
                    Vector3 n = new Vector3(tiltX, 1f, tiltZ).normalized;

                    IronCrown.Sim.Terrain t = map.GetTerrain(x, y);
                    int ti = (int)t;
                    if (ti < 0 || ti > 5) ti = 0;

                    // 地形起伏（2026-12-11）：山和树林抬起来、水面略微下沉。
                    // 以前整张图是一块平板，只有颜色差别 —— 俯视角下"山"看起来就是一块灰地板。
                    // 抬起来之后，山脊/河岸有了厚度，配合侧面的暗色就有了体积感。
                    float y0 = TerrainHeight(t);

                    int baseIndex = verts.Count;
                    verts.Add(new Vector3(x0, y0, z0));
                    verts.Add(new Vector3(x0, y0, z1));
                    verts.Add(new Vector3(x1, y0, z1));
                    verts.Add(new Vector3(x1, y0, z0));
                    for (int k = 0; k < 4; k++) { normals.Add(n); uvs.Add(Vector2.zero); }

                    // 色阶按 2×2 格成块（不是逐格随机）：逐格随机会像噪点，成块才像草地/土地的深浅斑
                    int tone = (int)((Hash(x >> 1, y >> 1) >> 16) & 0xFF) % Tones;
                    var list = tris[ti * Tones + tone];
                    list.Add(baseIndex);
                    list.Add(baseIndex + 1);
                    list.Add(baseIndex + 2);
                    list.Add(baseIndex);
                    list.Add(baseIndex + 2);
                    list.Add(baseIndex + 3);

                    // 侧面：只有比邻居高才画（矮的一侧是别人的顶面，画了反而叠出双层）。
                    // 侧面放进**同一种地形的最暗色阶**，不用额外材质，draw call 不变。
                    AddTerrainSides(map, tris, Tones, verts, normals, uvs, ti, x, y, x0, x1, z0, z1, y0);
                }
            }

            var mesh = new Mesh();
            mesh.name = "Terrain";
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);

            Color[] baseColors = new Color[6]
            {
                new Color(0.30f, 0.42f, 0.24f),
                new Color(0.32f, 0.31f, 0.30f),
                new Color(0.16f, 0.30f, 0.45f),
                new Color(0.15f, 0.28f, 0.15f),
                new Color(0.35f, 0.32f, 0.21f),
                new Color(0.50f, 0.46f, 0.36f),
            };

            // 三个色阶的亮度系数：中档就是原来的颜色，深 0.88、浅 1.10
            float[] toneK = { 0.88f, 1.00f, 1.10f };

            var shader = FindLitShader();

            var materials = new Material[6 * Tones];
            mesh.subMeshCount = 6 * Tones;
            for (int i = 0; i < 6; i++)
            {
                for (int k = 0; k < Tones; k++)
                {
                    int m = i * Tones + k;
                    mesh.SetTriangles(tris[m], m);

                    Color c = baseColors[i] * toneK[k];
                    c.a = 1f;
                    materials[m] = new Material(shader);
                    materials[m].color = c;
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
            Debug.Log(string.Format("[地形] {0}×{0}：顶点 {1}，三角形 {2}，高度 {3:0.00}..{4:0.00}",
                size, verts.Count, triCount, minY, maxY));

            var go = new GameObject("Terrain");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = materials;
            _terrainGo = go;
        }

        /// <summary>
        /// 每种地形抬多高。只有"看着像有体积"的才抬：山最高，树林次之，水面压下去一点。
        /// 草地/土路仍然是 0 —— 单位、建筑、资源点全都按 y=0 摆，动它们就是全工程连锁改动。
        /// </summary>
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

        /// <summary>
        /// 给一格地形补侧面墙：邻居比自己矮才补，否则会叠出双层面。
        /// 侧面用**同一种地形的最暗色阶**，所以 submesh 数量不变、draw call 不增加。
        ///
        /// 绕序按 cross(b-a, c-a) 推出来的（朝向必须朝外，否则会被背面剔除，看起来像山壁缺了一块）。
        /// </summary>
        private static void AddTerrainSides(GridMap map, List<int>[] tris, int tones,
                                            List<Vector3> verts, List<Vector3> normals, List<Vector2> uvs,
                                            int ti, int x, int y, float x0, float x1, float z0, float z1, float top)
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
                    bottom = TerrainHeight(map.GetTerrain(nx, ny));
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
                for (int k = 0; k < 4; k++) { normals.Add(nrm); uvs.Add(Vector2.zero); }

                list.Add(i0);
                list.Add(i0 + 1);
                list.Add(i0 + 2);
                list.Add(i0 + 2);
                list.Add(i0 + 1);
                list.Add(i0 + 3);
            }
        }

        /// <summary>地形被编辑器改过之后重建网格（先销毁旧的，避免叠一层）。</summary>
        public void RebuildTerrain()
        {
            if (_terrainGo != null) Destroy(_terrainGo);
            _terrainGo = null;
            BuildTerrainMesh();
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
        private Building PickBarracks()
        {
            Building best = null;
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive || b.Team != Team.Player) continue;
                if (b.Type != BuildingType.Barracks || !b.Complete) continue;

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
                : PickBarracks();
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
            _world.CommandUpgradeBuilding(Team.Player, _selection.SelectedBuildingId);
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

            // 编辑器里左键是画笔：必须停掉框选，否则每拖一下都会拉出一个选择框
            if (_selection != null) _selection.enabled = false;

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
            var world = BuildWorld(data, GameSettings.PlayersPerSide);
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

            var world = World.CreateCustom(data);
            if (world == null)
            {
                Debug.LogWarning("[IronCrown] 读盘失败：地图数据构造不出世界（尺寸/主城位置不合法）");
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

            int n = _world.CommandAllAttack(Team.Player);
            if (n == 0 && _hud != null) _hud.FlashMessage("没有可出击的部队");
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
            // 自定义对局参数在这里生效：对局规模（1v1 / 2v2 / 3v3）、地图、地图大小、起始资源、AI 难度
            int perSide = GameSettings.PlayersPerSide;

            // 选的是编辑器里存过的图？（下拉列表排在内置图之后）
            int customSlot = GameSettings.MapPreset >= MapLibrary.Count
                ? CustomMaps.SlotAt(GameSettings.MapPreset - MapLibrary.Count)
                : 0;
            MapData data = customSlot > 0 ? CustomMaps.Load(customSlot) : null;

            if (data != null)
            {
                Debug.Log("[IronCrown] 对局使用自定义地图：槽位 " + customSlot
                          + "（" + (data.CountBases(0) + data.CountBases(1)) + " 个主城、"
                          + perSide + "v" + perSide + "）");
            }
            else
            {
                if (customSlot > 0)
                    Debug.LogWarning("[IronCrown] 自定义地图不可用（槽位 " + customSlot + "），退回程序生成");
                data = MapLibrary.Build(GameSettings.MapPreset, GameSettings.MapSizeValue, perSide);
            }

            var w = BuildWorld(data, perSide);
            if (w == null) return;

            LoadWorld(w);
            FocusOnPlayerCastle();   // 开局镜头对准自己的主城，不用玩家自己拖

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
                Debug.LogWarning("[IronCrown] 录像造世界失败（地图数据不全？）：" + path);
                return;
            }

            _waitingForStart = false;
            _pauseManual = false;
            _acc = 0f;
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

            // 恢复三项：跟着设置走（参数面板「恢复默认」会把 Sim 的默认值写回来，这里再对齐一次）
            SimTuning.HealMode = Mathf.Clamp(GameSettings.HealMode, 0, 2);
            SimTuning.NodeRegenScale = GameSettings.RegenScale;
            SimTuning.RepairScale = GameSettings.RepairScale;

            var w = setup.Build();
            if (w == null) return null;

            // 录像头：地图用**实际造出来的世界**导出（程序生成的图、自动补的队友基地都能存下来）
            _matchHeader = new ReplayHeader
            {
                Map = MapData.FromWorld(w),
                PerSide = perSide,
                MapSize = GameSettings.MapSizeValue,
                ResourceScale = GameSettings.ResourceScale,
                AiScale = GameSettings.AiScale,
                AllyScale = GameSettings.AllyScale,
                Persona = GameSettings.AiPersona,
                Tuning = SimTuning.Snapshot(),
                Version = VersionInfo.Text,
            };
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

            _world = world;

            // 镜头可平移范围跟着**实际**地图走。CameraRig.mapHalfExtent 默认写死 48（96 图的一半），
            // 而全项目没有一处给它赋值 —— 128×128 的图上最外圈 16 米永远拖不到（2026-12-07 玩家报告）。
            if (_rig != null) _rig.mapHalfExtent = world.Map.Size * 0.5f;

            // 实战才录；回放的世界不录（否则 Execute 会把自己再记一遍，还以为是玩家下的令）
            _world.Recorder = record ? new CommandRecorder() : null;

            if (_world.Ais.Count == 0) _world.Ais.Add(new SimpleAi(Team.Enemy, GameSettings.AiPersona));

            // 新的一局：结算面板收起来，允许再次弹
            _endShown = false;
            if (_end != null) _end.Hide();

            _selection.Init(_cam, _world);
            _hud.Init(_world, _selection, TrainUnit, BeginPlace, Restart, UpgradeUnit, UpgradeSelectedBuilding);
            if (_fog != null) _fog.Rebind(_world);
            if (_labels != null) _labels.SetSelection(_selection);
            if (_labels != null) _labels.Bind(_world);
            if (_minimap != null) _minimap.Bind(_world);
            if (_alert != null) _alert.Bind(_world);
            if (_editor != null) _editor.Bind(_world);

            if (_terrainGo != null) Destroy(_terrainGo);
            _terrainGo = null;
            BuildTerrainMesh();
        }

        /// <summary>编辑器里点"试玩"：把当前编辑的地图数据变成真正的一局。</summary>
        public void PlayCustomMap(MapData data)
        {
            PlayFromEditor(data);
        }
    }
}
