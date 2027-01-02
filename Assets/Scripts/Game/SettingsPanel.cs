using System;
using System.Collections.Generic;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 设置面板。
    ///
    /// 两类设置用两种交互，不再"点一下切下一档"：
    ///   - **多档选项**：点一行 → 弹出列表 → 点一项（`UiDropdown`），档位一眼全看见，不用记顺序；
    ///   - **键位**：点一下进入捕获，再按任意键绑定。
    ///
    /// 面板自带 Canvas（sortingOrder **200**：压住 HUD(10) 和启动页(100)，
    /// 这样启动页上的「设置」按钮点开也能看到；下拉弹层在 400，永远在它上面）。
    /// </summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        /// <summary>设置页的分页数。改布局时自检和界面共用这个数字。</summary>
        public const int TabCount = 4;
        public static readonly string[] TabTitles = { "显示与系统", "对局", "按键", "性能" };
        private static readonly string[] TabSubtitles =
        {
            "画面、声音、界面与系统｜点一行展开选项 · Esc 关闭",
            "开局条件、地图与对局规则｜点一行展开选项 · Esc 关闭",
            "点击键位格重新绑定；Shift / Ctrl 组合与 F 键固定｜Esc 关闭",
            "性能档、自动化与界面性能上限｜数值框可直接输入 · Esc 关闭",
        };

        private Font _font;
        private UnitLabels _labels;
        private Minimap _minimap;
        private Action<float> _onSpeedChanged;

        private GameObject _canvasGo;
        private TouchPanelView _touchView;

        private readonly Dictionary<GameAction, TextMeshProUGUI> _keyTexts = new Dictionary<GameAction, TextMeshProUGUI>();

        /// <summary>一行设置：标签、候选名、当前下标、改完的副作用。</summary>
        private sealed class Row
        {
            public string Name;
            public GameObject Go;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Value;
            public Func<string[]> Names;
            public Func<int> Get;
            public Func<string> Hint;
            /// <summary>这一行什么时候该显示（null = 永远显示）。1v1 时的「队友 AI 难度」就靠它藏起来。</summary>
            public Func<bool> Visible;
        }

        private readonly List<Row> _rows = new List<Row>(16);
        private Slider _volumeSlider;
        private TMP_InputField _volumeInput;
        private TextMeshProUGUI _volumePercent;
        private bool _volumeSync;
        private TextMeshProUGUI _profileSummary;
        private TextMeshProUGUI _subtitleText;
        private static readonly int[] CapTunableIds =
        {
            Tunables.IdBarracksListCap,
            Tunables.IdSelectionRingCap,
        };
        private readonly TMP_InputField[] _capInputs = new TMP_InputField[2];
        private readonly TextMeshProUGUI[] _capTexts = new TextMeshProUGUI[2];

        // ---- 对局设置：方数 / 每方人数 / 每方 AI 难度 ----
        private const float ModeLabelW = 100f;
        private const float ModeButtonW = 118f;
        private const float ModeGap = 24f;
        private RectTransform _modeCountBand;
        private RectTransform _modeDiffBand;
        private readonly Button[] _modeCountButtons = new Button[3];
        private readonly Button[] _modeDiffButtons = new Button[3];
        private readonly TextMeshProUGUI[] _modeCountTexts = new TextMeshProUGUI[3];
        private readonly TextMeshProUGUI[] _modeDiffTexts = new TextMeshProUGUI[3];
        private readonly GameObject[] _modeCountV = new GameObject[2];
        private readonly GameObject[] _modeDiffV = new GameObject[2];

        /// <summary>所有展开箭头：一次只允许一个朝上，点开新的一行时要把别的转回去。</summary>
        private readonly List<RectTransform> _chevrons = new List<RectTransform>(24);
        private readonly List<GameObject> _pages = new List<GameObject>(TabCount);
        private readonly List<Image> _tabImages = new List<Image>(TabCount);
        private readonly List<TextMeshProUGUI> _tabTexts = new List<TextMeshProUGUI>(TabCount);

        /// <summary>当前显示的分页（打开设置时保留上一次的选择）。</summary>
        public int CurrentTab { get; private set; }

        private GameAction? _capturing;

        /// <summary>点"自定义参数"时回调，由 BattleBootstrap 注入。</summary>
        public Action OnOpenTuning;

        /// <summary>点"地图编辑器"时回调（按 E 是同一个入口）。</summary>
        public Action OnOpenEditor;

        /// <summary>点「自定义音乐」时打开 MusicLibraryPanel（0.327）。</summary>
        public Action OnOpenMusic;

        /// <summary>
        /// 画面风格变了：由 BattleBootstrap 注入，重建实例化批次（不用重开一局）。
        /// </summary>
        public Action OnRenderStyleChanged;

        public bool IsOpen { get; private set; }

        // ---- 候选名（只建一次）----
        private static readonly string[] VolNames = { "0%", "20%", "40%", "60%", "80%", "100%" };
        private static readonly string[] OnOff = { "开", "关" };
        private static readonly string[] ShowHide = { "显示", "隐藏" };
        // 枚举值 0 = 仅受伤/选中（Smart），1 = 全部（All），2 = 关闭，3 = 仅选中/悬停（血条常驻）。
        // 下拉按“常用程度”排，所以名称数组和枚举值用 LabelModes 映射，不能按下标硬套。
            // 2026-12-11 修：以前这里写成 {"全部","仅受伤/选中","关闭"}，和枚举**反着**——
            // 玩家选「全部」其实设成了 Smart，所以只有受伤/选中的兵才有血条文字。
        private static readonly string[] LabelNames = { "仅受伤 / 选中", "全部", "仅选中 / 悬停", "关闭" };
        private static readonly LabelMode[] LabelModes =
        {
            LabelMode.Smart, LabelMode.All, LabelMode.SelectedOnly, LabelMode.Off,
        };
        private static readonly string[] ClearFontNames = { "楷体", "无衬线" };
        private static readonly string[] MinimapNames = { "显示·旋转", "显示·固定", "隐藏" };
        private static readonly string[] ReportNames = { "浅色", "深色" };
        private static readonly string[] DiffNames = { "简单", "普通", "困难" };
        private static readonly string[] ResNames = { "×0.5", "×1", "×2" };
        private static readonly string[] MapSizeNames =
        { "64 × 64", "96 × 96", "128 × 128", "160 × 160", "192 × 192", "224 × 224", "256 × 256" };

        private static string[] SpeedNames()
        {
            var v = GameSettings.SpeedValues;
            var names = new string[v.Length];
            for (int i = 0; i < v.Length; i++) names[i] = "×" + v[i].ToString("0.##");
            return names;
        }

        /// <summary>对战地图列表：内置图 + 玩家在地图编辑器里存过的图（排在内置图后面）。</summary>
        public static string[] MapChoiceNames()
        {
            var slots = CustomMaps.ExistingSlots();
            var names = new string[MapLibrary.Count + slots.Count];
            for (int i = 0; i < MapLibrary.Count; i++) names[i] = MapLibrary.Presets[i].Name;
            for (int i = 0; i < slots.Count; i++) names[MapLibrary.Count + i] = CustomMaps.Label(slots[i]);
            return names;
        }

        /// <summary>
        /// 非标准人数/三方模式的地图选择：自动平衡图 + 编辑器存档。
        /// 标准模式仍用 MapChoiceNames（内置图 + 存档），两套选择不混用，避免切换模式时下标串味。
        /// </summary>
        public static string[] MultiMapChoiceNames()
        {
            var slots = MultiMapChoiceSlots();
            var names = new string[slots.Count + 1];
            names[0] = "自动平衡图";
            for (int i = 0; i < slots.Count; i++) names[i + 1] = CustomMaps.Label(slots[i]);
            return names;
        }

        /// <summary>
        /// 非标准模式的可选自定义图：只列出当前方数/每方人数都够主城的图。
        /// 不这么做的话，玩家选了一张 3v3 的图再改成 6v6，开局会静默退回平衡图，看起来像“地图不生效”。
        /// </summary>
        private static List<int> MultiMapChoiceSlots()
        {
            var all = CustomMaps.ExistingSlots();
            var usable = new List<int>(all.Count);
            for (int i = 0; i < all.Count; i++)
            {
                var data = CustomMaps.Load(all[i]);
                if (data != null && MatchSetup.MapCovers(data, GameSettings.Sides, GameSettings.SideCounts))
                    usable.Add(all[i]);
            }
            return usable;
        }

        public static bool CurrentMultiMapAvailable()
        {
            return GameSettings.MultiMapSlot > 0
                   && MultiMapChoiceSlots().Contains(GameSettings.MultiMapSlot);
        }

        public static string CurrentMultiMapName()
        {
            return CurrentMultiMapAvailable()
                ? CustomMaps.Label(GameSettings.MultiMapSlot)
                : "自动平衡图";
        }

        private static int MultiMapChoiceIndex()
        {
            if (GameSettings.MultiMapSlot <= 0) return 0;
            var slots = MultiMapChoiceSlots();
            for (int i = 0; i < slots.Count; i++)
                if (slots[i] == GameSettings.MultiMapSlot) return i + 1;
            return 0;
        }

        private static void SetMultiMapChoice(int choice)
        {
            var slots = MultiMapChoiceSlots();
            GameSettings.MultiMapSlot = choice > 0 && choice <= slots.Count ? slots[choice - 1] : 0;
        }

        /// <summary>当前选中的地图名字（启动页摘要用）。</summary>
        public static string CurrentMapName()
        {
            var names = MapChoiceNames();
            int i = Mathf.Clamp(GameSettings.MapPreset, 0, Mathf.Max(0, names.Length - 1));
            return names.Length > 0 ? names[i] : "随机";
        }

        private static string[] MapPresetNames()
        {
            return MapChoiceNames();
        }

        public void Init(Font font, UnitLabels labels, Minimap minimap, Action<float> onSpeedChanged)
        {
            _font = font;
            _labels = labels;
            _minimap = minimap;
            _onSpeedChanged = onSpeedChanged;

            Build();
            gameObject.SetActive(true);
            SetOpen(false);
        }

        public void SetOpen(bool open)
        {
            IsOpen = open;
            _canvasGo.SetActive(open);
            _capturing = null;
            UiDropdown.Close();          // 关面板时把还开着的下拉一起收掉
            if (open)
            {
                ShowTab(CurrentTab);
                RefreshAll();
                if (_touchView != null) _touchView.OnPanelShown();
            }
        }

        /// <summary>切到某一页（也供无窗口自检逐页检查布局）。</summary>
        public void ShowTab(int index)
        {
            if (_pages.Count == 0) return;
            CurrentTab = Mathf.Clamp(index, 0, _pages.Count - 1);
            for (int i = 0; i < _pages.Count; i++)
                if (_pages[i] != null) _pages[i].SetActive(i == CurrentTab);

            for (int i = 0; i < _tabImages.Count; i++)
            {
                if (_tabImages[i] != null)
                {
                    _tabImages[i].color = i == CurrentTab
                        ? UiTheme.TabActiveFill
                        : UiTheme.PaperDeep;
                }
                if (_tabTexts[i] != null)
                    _tabTexts[i].fontStyle = i == CurrentTab ? FontStyles.Bold : FontStyles.Normal;
            }
            if (_subtitleText != null)
            {
                int t = Mathf.Clamp(CurrentTab, 0, TabSubtitles.Length - 1);
                if (_subtitleText.text != TabSubtitles[t]) _subtitleText.text = TabSubtitles[t];
            }
        }

        private void Update()
        {
            if (!IsOpen) return;

            if (_capturing.HasValue)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    _capturing = null;
                    RefreshKeys();
                    return;
                }

                if (Input.anyKeyDown)
                {
                    var key = FirstPressedKey();
                    if (key.HasValue && key.Value != KeyCode.None)
                    {
                        KeyBindings.Set(_capturing.Value, key.Value);
                        _capturing = null;
                        RefreshKeys();
                    }
                }
                return;
            }

            if (Input.GetKeyDown(KeyBindings.Get(GameAction.Cancel)))
            {
                if (UiDropdown.IsOpen) UiDropdown.Close();
                else SetOpen(false);
            }
        }

        private static KeyCode? FirstPressedKey()
        {
            foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
            {
                if (k == KeyCode.None) continue;
                if (Input.GetKeyDown(k)) return k;
            }
            return null;
        }

        // ---------------- 构建 ----------------

        private void Build()
        {
            _canvasGo = new GameObject("SettingsCanvas", typeof(RectTransform));
            _canvasGo.transform.SetParent(transform, false);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;   // 压住 HUD(10) 与启动页(100)；下拉在 400

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            HudUI.ConfigureScaler(scaler);   // 和 HUD 同一套自适应规则（4:3 屏按宽度匹配）

            _canvasGo.AddComponent<GraphicRaycaster>();

            var root = _canvasGo.GetComponent<RectTransform>();

            // 全屏遮罩：既压暗背景，也吃掉所有世界点击
            var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            dim.transform.SetParent(root, false);
            var dimRt = dim.GetComponent<RectTransform>();
            dimRt.anchorMin = Vector2.zero;
            dimRt.anchorMax = Vector2.one;
            dimRt.offsetMin = Vector2.zero;
            dimRt.offsetMax = Vector2.zero;
            var dimImg = dim.GetComponent<Image>();
            dimImg.color = UiTheme.WindowScrim;
            dimImg.raycastTarget = true;

            // 面板：分页 + 两列/三列配平（2026-12-15 玩家要求重排）。
            //
            // 旧版是三栏把 24 行和 18 个键位硬塞进 900 高：按键只有 120 宽，
            // RightBracket 这样的键名直接挤出按钮，三栏的行数也配不平。
            // 现在改成四页（显示与系统 / 对局 / 按键 / 性能），每页最多 12 行加上性能页说明文字，
            // 按键页给每格 380 宽，长键名和长动作名都不会再溢出。
            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(1320f, 660f);
            var pimg = panel.GetComponent<Image>();
            UiTheme.Card(pimg, 0.99f);
            pimg.raycastTarget = true;

            // 窗体投影：深色底上不加投影，面板和背景糊成一片
            var pshadow = panel.AddComponent<Shadow>();
            UiTheme.StylePanelShadow(pshadow, -8f);

            var title = MakeText(panel.transform, "设  置", UiTheme.FontDisplay, new Vector2(0f, 292f), new Vector2(600f, 44f));
            title.fontStyle = FontStyles.Bold;
            title.color = UiTheme.Heading;

        _subtitleText = MakeText(panel.transform, TabSubtitles[0],
            UiTheme.FontCaption, new Vector2(0f, 260f), new Vector2(900f, 28f));
        _subtitleText.color = UiTheme.Subheading;

            // 标题下的分隔线（金色，短，只做视觉分界）
            var headRule = new GameObject("HeadRule", typeof(RectTransform), typeof(Image));
            headRule.transform.SetParent(panel.transform, false);
            var hrRt = headRule.GetComponent<RectTransform>();
            hrRt.anchorMin = new Vector2(0.5f, 0.5f);
            hrRt.anchorMax = new Vector2(0.5f, 0.5f);
            hrRt.pivot = new Vector2(0.5f, 0.5f);
            hrRt.anchoredPosition = new Vector2(0f, 242f);
            hrRt.sizeDelta = new Vector2(1250f, 1f);
            headRule.GetComponent<Image>().color = UiTheme.Divider;
            headRule.GetComponent<Image>().raycastTarget = false;

            // 分页按钮（点一下切换整页；不再把所有内容挤在一张纸上）。
            for (int i = 0; i < TabCount; i++)
            {
                int index = i;
                var tabText = MakeButton(panel.transform, TabTitles[i],
                    new Vector2((i - (TabCount - 1) * 0.5f) * 214f, 210f), new Vector2(200f, 42f),
                    UiTheme.PaperDeep, UiTheme.FontBody, () => ShowTab(index));
                var tabGo = tabText.transform.parent.gameObject;
                tabGo.name = "Tab." + TabTitles[i];
                tabText.alignment = TextAlignmentOptions.Center;
                _tabImages.Add(tabGo.GetComponent<Image>());
                _tabTexts.Add(tabText);
            }

            // 各页共用同一块位置，只显示当前页。行仍然用面板中心坐标系（锚点居中），
            // 这样 SectionHeader / AddRow 不用改成另一套坐标约定。
            for (int i = 0; i < TabCount; i++)
            {
                var page = new GameObject("Page." + i, typeof(RectTransform));
                page.transform.SetParent(panel.transform, false);
                var pageRt = page.GetComponent<RectTransform>();
                pageRt.anchorMin = Vector2.zero;
                pageRt.anchorMax = Vector2.one;
                pageRt.offsetMin = Vector2.zero;
                pageRt.offsetMax = Vector2.zero;
                _pages.Add(page);
            }

            const float col = 320f;
            const float w = 580f;
            const float y0 = 120f;
            // 2026-12-29：显示页加“标签避让 / 正文字体”第 8 行，性能页加“显示调试信息”第 5 行；
            // 行高 42 + 4px 缝 = 46（间距层级用 4 的倍数），底部按钮整体下移留出余量。
            const float step = 46f;

            // ---- 第 1 页：显示与系统（左 7 行 / 右 7 行；全屏并入“窗口大小”）----
            SectionHeader(_pages[0].transform, -col, 162f, w, "音频 / 显示");
            SectionHeader(_pages[0].transform, col, 162f, w, "外观 / 系统");
            float ay = y0;
            BuildVolumeRow(_pages[0].transform, -col, ay, w); ay -= step;
            AddRow(_pages[0].transform, "音乐", -col, ay, w, () => GameSettings.MusicModeNames,
                () => Mathf.Clamp(GameSettings.MusicMode, 0, GameSettings.MusicModeNames.Length - 1),
                i => GameSettings.MusicMode = i); ay -= step;
            AddRow(_pages[0].transform, "阴影", -col, ay, w, () => GameSettings.ShadowQualityNames,
                () => Mathf.Clamp(GameSettings.ShadowQualityIndex, 0, GameSettings.ShadowQualityNames.Length - 1),
                i => GameSettings.ShadowQualityIndex = i); ay -= step;
            // 2026-12-29：原来“小地图 + 小地图旋转”两行合并成一行三选，
            // 给新增的“结算战报”腾出一行；三个状态仍写回原来的两个持久字段。
            AddRow(_pages[0].transform, "小地图", -col, ay, w, () => MinimapNames,
                () => !GameSettings.Minimap ? 2 : (GameSettings.MinimapRotate ? 0 : 1),
                i =>
                {
                    GameSettings.Minimap = i != 2;
                    GameSettings.MinimapRotate = i == 0;
                }); ay -= step;
            AddRow(_pages[0].transform, "血条文字", -col, ay, w, () => LabelNames,
                () => Mathf.Max(0, Array.IndexOf(LabelModes, (LabelMode)GameSettings.LabelMode)),
                i => GameSettings.LabelMode = (int)LabelModes[Mathf.Clamp(i, 0, LabelModes.Length - 1)]); ay -= step;
            AddRow(_pages[0].transform, "界面大小", -col, ay, w, () => GameSettings.UiScaleNames,
                () => Mathf.Clamp(GameSettings.UiScaleIndex, 0, GameSettings.UiScales.Length - 1),
                i => GameSettings.UiScaleIndex = i); ay -= step;
            AddRow(_pages[0].transform, "标签避让", -col, ay, w, () => OnOff,
                () => GameSettings.LabelAvoid ? 0 : 1,
                i => GameSettings.LabelAvoid = i == 0); ay -= step;
            AddRow(_pages[0].transform, "结算战报", -col, ay, w, () => ReportNames,
                () => GameSettings.LightReport ? 0 : 1,
                i => GameSettings.LightReport = i == 0);

            ay = y0;
            AddRow(_pages[0].transform, "小兵外观", col, ay, w, () => RenderStyle.Names,
                () => RenderStyle.Clamp(GameSettings.RenderStyle),
                i => GameSettings.RenderStyle = i); ay -= step;
            AddRow(_pages[0].transform, "建筑外观", col, ay, w, () => GameSettings.BuildStyleNames,
                () => Mathf.Clamp(GameSettings.BuildStyle, 0, GameSettings.BuildStyleNames.Length - 1),
                i => GameSettings.BuildStyle = i); ay -= step;
            AddRow(_pages[0].transform, "地形外观", col, ay, w, () => GameSettings.TerrainLookNames,
                () => Mathf.Clamp(GameSettings.TerrainLook, 0, GameSettings.TerrainLookNames.Length - 1),
                i => GameSettings.TerrainLook = i); ay -= step;
            AddRow(_pages[0].transform, "窗口大小", col, ay, w, () => GameSettings.WindowModeNames,
                () => GameSettings.Fullscreen
                    ? 0
                    : Mathf.Clamp(GameSettings.WindowSizeIndex, 0, GameSettings.WindowSizeNames.Length - 1) + 1,
                i =>
                {
                    if (i == 0) GameSettings.Fullscreen = true;
                    else
                    {
                        GameSettings.Fullscreen = false;
                        GameSettings.WindowSizeIndex = Mathf.Clamp(i - 1, 0, GameSettings.WindowSizeNames.Length - 1);
                    }
                }); ay -= step;
            AddRow(_pages[0].transform, "战争迷雾", col, ay, w, () => OnOff,
                () => GameSettings.Fog ? 0 : 1,
                i => GameSettings.Fog = i == 0);
            ay -= step;
            AddRow(_pages[0].transform, "高清保护", col, ay, w, () => GameSettings.HdBudgetNames,
                () => Mathf.Clamp(GameSettings.HdBudgetIndex, 0, GameSettings.HdBudgetNames.Length - 1),
                i => GameSettings.HdBudgetIndex = i);
            ay -= step;
            AddRow(_pages[0].transform, "远程风筝", col, ay, w, () => GameSettings.KiteModeNames,
                () => Mathf.Clamp(GameSettings.KiteMode, 0, GameSettings.KiteModeNames.Length - 1),
                i => GameSettings.KiteMode = i);
            ay -= step;
            AddRow(_pages[0].transform, "正文字体", col, ay, w, () => ClearFontNames,
                () => GameSettings.ClearBodyFont ? 1 : 0,
                i => GameSettings.ClearBodyFont = i == 1);
            ay -= step;

            // ---- 第 2 页：对局与恢复（左右各 6 行）----
            SectionHeader(_pages[1].transform, -col, 162f, w, "开局");
            SectionHeader(_pages[1].transform, col, 162f, w, "地图 / 恢复");
            ay = y0;
            AddRow(_pages[1].transform, "对局方数", -col, ay, w, () => new[] { "2 方对战", "3 方混战" },
                () => Mathf.Clamp(GameSettings.Sides - 2, 0, 1),
                i => { GameSettings.Sides = i + 2; GameSettings.NormalizeMode(); }); ay -= step;
            BuildMatchRows(_pages[1].transform, -col, ay, w, step);
            ay -= step * 2;
            AddRow(_pages[1].transform, "AI 性格", -col, ay, w, () => GameSettings.PersonaNames,
                () => Mathf.Clamp(GameSettings.AiPersona, 0, GameSettings.PersonaNames.Length - 1),
                i => GameSettings.AiPersona = i); ay -= step;
            AddRow(_pages[1].transform, "起始资源", -col, ay, w, () => ResNames,
                () => Mathf.Clamp(GameSettings.ResourceIndex, 0, 2),
                i => GameSettings.ResourceIndex = i); ay -= step;
            AddRow(_pages[1].transform, "地图大小", -col, ay, w, () => MapSizeNames,
                () => Mathf.Clamp(GameSettings.MapSize, 0, MapSizeNames.Length - 1),
                i => GameSettings.MapSize = i, null, () => GameSettings.IsStandardMode);

            ay = y0;
            AddRow(_pages[1].transform, "对战地图", col, ay, w, MapPresetNames,
                () => Mathf.Clamp(GameSettings.MapPreset, 0, Mathf.Max(0, MapPresetNames().Length - 1)),
                i => GameSettings.MapPreset = i, null, () => GameSettings.IsStandardMode);
            AddRow(_pages[1].transform, "自定义地图", col, y0, w, MultiMapChoiceNames,
                () => MultiMapChoiceIndex(), i => SetMultiMapChoice(i),
                null, () => !GameSettings.IsStandardMode);
            ay -= step;
            AddRow(_pages[1].transform, "治疗方式", col, ay, w, () => GameSettings.HealModeNames,
                () => Mathf.Clamp(GameSettings.HealMode, 0, 2),
                i => GameSettings.HealMode = i); ay -= step;
            AddRow(_pages[1].transform, "资源再生", col, ay, w, () => GameSettings.RecoveryModeNames,
                () => Mathf.Clamp(GameSettings.RegenMode, 0, GameSettings.RecoveryScales.Length - 1),
                i => GameSettings.RegenMode = i); ay -= step;
            AddRow(_pages[1].transform, "自动列阵", col, ay, w, () => GameSettings.AutoFormationNames,
                () => GameSettings.AutoFormation ? 0 : 1,
                i => GameSettings.AutoFormation = i == 0); ay -= step;
            AddRow(_pages[1].transform, "建筑自修", col, ay, w, () => GameSettings.RecoveryModeNames,
                () => Mathf.Clamp(GameSettings.RepairMode, 0, GameSettings.RecoveryScales.Length - 1),
                i => GameSettings.RepairMode = i); ay -= step;
            AddRow(_pages[1].transform, "保存回放", col, ay, w, () => OnOff,
                () => GameSettings.RecordReplays ? 0 : 1,
                i => GameSettings.RecordReplays = i == 0);

        var modeHint = MakeText(_pages[1].transform,
            "1v1 / 2v2 / 3v3 用所选内置/自定义地图；其他人数 / 三方可用自动平衡图，或选编辑器存的自定义地图",
            15, new Vector2(0f, -182f), new Vector2(1160f, 24f));
            modeHint.alignment = TextAlignmentOptions.Center;
            modeHint.color = UiTheme.SubtleText;

            // ---- 第 3 页：按键重绑定（三列 × 6 行，每格 380 宽）----
            const float keyW = 380f;
            float[] keyX = { -430f, 0f, 430f };
            SectionHeader(_pages[2].transform, keyX[0], 162f, keyW, "镜头 / 旋转");
            SectionHeader(_pages[2].transform, keyX[1], 162f, keyW, "缩放 / 暂停");
            SectionHeader(_pages[2].transform, keyX[2], 162f, keyW, "选择 / 指挥");

            var actions = KeyBindings.AllActions();
            int keyPerCol = (actions.Length + 2) / 3;
            for (int i = 0; i < actions.Length; i++)
            {
                var a = (GameAction)actions.GetValue(i);
                int colIndex = Mathf.Min(2, i / keyPerCol);
                int rowIndex = i % keyPerCol;
                float ky = y0 - rowIndex * step;

                var btn = MakeButton(_pages[2].transform, KeyBindings.LabelOf(a) + "  -",
                    new Vector2(keyX[colIndex], ky), new Vector2(keyW, 42f),
                    UiTheme.PaperDeep, UiTheme.FontBody,
                    () =>
                    {
                        _capturing = a;
                        RefreshKeys();
                        if (_keyTexts.ContainsKey(a)) _keyTexts[a].text = KeyBindings.LabelOf(a) + "  按键中…";
                    });
                btn.transform.parent.gameObject.name = "Key." + a;
                _keyTexts[a] = btn;
            }

            // 可改键位只是全部操作的一部分：Shift 组合、Ctrl+数字、F 键和鼠标都是固定键。
            // 以前它们只在「规则与数据」里写，玩家在设置→按键看不到；这里给两行速查，
            // 底部仍保留「规则与数据」按钮看完整版。
            var fixedKeys = MakeText(_pages[2].transform,
                "固定组合：Shift+左键 加选 / 连续放置　·　Shift+按住方向键或 WASD 加速平移　·　"
                + "Shift+点训练按钮一次排 5 个（Shift+1..9 排 5..45 个）　·　Ctrl+1-9 存编队\n"
            + "F3 AI 情报　F4 自定义参数　F9 地图编辑　F12 截图　1/2/3 倍速　鼠标中键拖动　"
            + "·　完整说明见「规则与数据」",
            15, new Vector2(0f, -171f), new Vector2(1250f, 46f));
            fixedKeys.alignment = TextAlignmentOptions.Center;
            fixedKeys.color = UiTheme.SubtleText;

            // ---- 第 4 页：性能档 / 硬件自适应 ----
            SectionHeader(_pages[3].transform, -col, 162f, w, "性能档 / 后台");
            SectionHeader(_pages[3].transform, col, 162f, w, "规则 / 自动化");
            ay = y0;
            AddRow(_pages[3].transform, "性能档", -col, ay, w, () => PerformanceProfile.Names,
                () => Mathf.Clamp(GameSettings.ProfileIndex, PerformanceProfile.Auto, PerformanceProfile.Custom),
                i =>
                {
                    GameSettings.ProfileIndex = i;
                    PerformanceProfile.ApplySelectionVisuals(i);
                });
            AddRow(_pages[3].transform, "性能模式", col, ay, w, () => PerformanceProfile.ModeNames,
                () => GameSettings.PerformanceMode ? 1 : 0,
                i => GameSettings.PerformanceMode = i == 1);
            AddRow(_pages[3].transform, "最小化/失焦继续运行", -col, ay - step, w, () => OnOff,
                () => GameSettings.RunInBackground ? 0 : 1,
                i => GameSettings.RunInBackground = i == 0);
            AddRow(_pages[3].transform, "路径复用", -col, ay - step * 2f, w, () => OnOff,
                () => GameSettings.PathReuse ? 0 : 1,
                i => GameSettings.PathReuse = i == 0);
            AddRow(_pages[3].transform, "自动画质", -col, ay - step * 3f, w, () => OnOff,
                () => GameSettings.AutoVisualQuality ? 0 : 1,
                i => GameSettings.AutoVisualQuality = i == 0);
            AddRow(_pages[3].transform, "显示调试信息", -col, ay - step * 4f, w, () => OnOff,
                () => GameSettings.ShowDebugInfo ? 0 : 1,
                i => GameSettings.ShowDebugInfo = i == 0);
            AddRow(_pages[3].transform, "自动模拟减速", col, ay - step, w, () => OnOff,
                () => GameSettings.AutoSimThrottle ? 0 : 1,
                i => GameSettings.AutoSimThrottle = i == 0);
            AddRow(_pages[3].transform, "减速下限", col, ay - step * 2f, w,
                () => GameSettings.SimThrottleMinNames,
                () => Mathf.Clamp(GameSettings.SimThrottleMinIndex, 0,
                    GameSettings.SimThrottleMinNames.Length - 1),
                i => GameSettings.SimThrottleMinIndex = i);
            AddRow(_pages[3].transform, "空闲农民自动采集", col, ay - step * 3f, w, () => OnOff,
                () => GameSettings.AutoGatherIdlePeasants ? 0 : 1,
                i => GameSettings.AutoGatherIdlePeasants = i == 0);

        _profileSummary = MakeText(_pages[3].transform, "", 15,
            new Vector2(0f, -101f), new Vector2(1160f, 26f));
            _profileSummary.alignment = TextAlignmentOptions.Center;
            _profileSummary.color = UiTheme.BodyStrong;

        var perfHint = MakeText(_pages[3].transform,
            "性能档=自动：按负载调画质/worker；性能模式改 AI 思考间隔（写入回放）；自动减速/自动画质默认开；路径复用改 AI 经济节奏；界面性能上限下一局生效。",
            15, new Vector2(0f, -126f), new Vector2(1160f, 24f));
            perfHint.alignment = TextAlignmentOptions.Center;
            perfHint.color = UiTheme.SubtleText;

            // 项目里这两项原来在 F4「基础 → 界面上限」。现在归设置→性能，但保留直接输入。
            SectionHeader(_pages[3].transform, 0f, -151f, 1160f, "界面性能上限");
            BuildCapRow(_pages[3].transform, 0, -col, -187f, w);
            BuildCapRow(_pages[3].transform, 1, col, -187f, w);

            // ---- 底部：分隔线 + 四个按钮 ----
            var footRule = new GameObject("FootRule", typeof(RectTransform), typeof(Image));
            footRule.transform.SetParent(panel.transform, false);
            var frRt = footRule.GetComponent<RectTransform>();
            frRt.anchorMin = new Vector2(0.5f, 0.5f);
            frRt.anchorMax = new Vector2(0.5f, 0.5f);
            frRt.pivot = new Vector2(0.5f, 0.5f);
            frRt.anchoredPosition = new Vector2(0f, -238f);
            frRt.sizeDelta = new Vector2(1250f, 1f);
            footRule.GetComponent<Image>().color = UiTheme.DividerSoft;
            footRule.GetComponent<Image>().raycastTarget = false;

            // 2026-12-12：新增「规则与数据」页（从 Defs/SimTuning 现算，不手抄数值）
            MakeButton(panel.transform, "规则与数据", new Vector2(-281f, -274f), new Vector2(180f, 44f),
                UiTheme.ButtonNeutral, 17, () =>
                {
                    // 父级用**设置面板的 Canvas 根**，不要挂到窗体 RectTransform 上：
                    // 挂窗体时页面会跟着窗体的缩放/锚点走，出现过"点了没反应"（其实是画到屏幕外）。
                    Debug.Log("[规则页] 按钮点击");
                    RulesPage.Show(_canvasGo.transform);
                });

            MakeButton(panel.transform, "自定义音乐", new Vector2(-515f, -274f), new Vector2(180f, 44f),
                UiTheme.ButtonNeutral, 17, () =>
                {
                    if (OnOpenMusic != null) OnOpenMusic();
                });

            MakeButton(panel.transform, "自定义参数", new Vector2(-77f, -274f), new Vector2(200f, 44f),
                UiTheme.ButtonNeutral, 17, () =>
                {
                    if (OnOpenTuning != null) OnOpenTuning();
                });

            MakeButton(panel.transform, "恢复默认", new Vector2(122f, -274f), new Vector2(170f, 44f),
                UiTheme.ButtonMuted, 17, () =>
                {
                    GameSettings.ResetToDefaults();
                    // 2026-12-13：设置里的"恢复默认"是**全局**的 —— 自定义参数（36 项）也一起回厂，
                    // 否则玩家会以为"恢复默认之后数值还是改过的"。
                    Tunables.ResetToDefaults();
                    KeyBindings.ResetAll();
                    ApplyAll();
                    RefreshAll();
                });

            // 只留「关闭」：它和「回主菜单」做的事在玩家眼里是一样的（都是退出这层面板），
            // 两个并排反而让人以为"关闭"是关设置、"回主菜单"是关游戏。
            MakeButton(panel.transform, "关  闭", new Vector2(296f, -274f), new Vector2(150f, 44f),
                UiTheme.ButtonQuiet, 17, () => SetOpen(false));

            ShowTab(0);

            // 触摸端（Android）：把整张窗体搬进全屏双向滚动区并放大，右上角常驻「返回」。
            // 桌面路径保持原来的固定窗体；规则页已挂到 Canvas 根，不跟着窗体滚走。
            if (DeviceInput.IsTouch)
                _touchView = TouchPanelView.Wrap(_canvasGo.transform, (RectTransform)panel.transform,
                    TouchPanelView.SettingsZoom, () => SetOpen(false));
        }

        /// <summary>音量专用行：滑杆 + 右侧百分比输入框（可直接打字或拖动）。</summary>
        private void BuildVolumeRow(Transform panel, float x, float y, float w)
        {
            var go = new GameObject("VolumeRow", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(panel, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, 42f);
            var bg = go.GetComponent<Image>();
            bg.sprite = HudUI.RoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = UiTheme.RowSurface;
            bg.raycastTarget = false;

            var label = MakeText(go.transform, "音量", 17, new Vector2(-w * 0.5f + 64f, 0f), new Vector2(110f, 30f));
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.color = UiTheme.BodyStrong;

            // 滑杆
            var sliderGo = new GameObject("VolumeSlider", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(go.transform, false);
            var srt = (RectTransform)sliderGo.transform;
            srt.anchorMin = new Vector2(0.5f, 0.5f);
            srt.anchorMax = new Vector2(0.5f, 0.5f);
            srt.pivot = new Vector2(0.5f, 0.5f);
            srt.anchoredPosition = new Vector2(-30f, 0f);
            srt.sizeDelta = new Vector2(250f, 28f);

            var track = new GameObject("Background", typeof(RectTransform), typeof(Image));
            track.transform.SetParent(sliderGo.transform, false);
            var trt = (RectTransform)track.transform;
            trt.anchorMin = new Vector2(0f, 0.28f);
            trt.anchorMax = new Vector2(1f, 0.72f);
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            var timg = track.GetComponent<Image>();
            timg.sprite = HudUI.RoundedSprite;
            timg.type = Image.Type.Sliced;
            timg.color = UiTheme.PaperShade;
            timg.raycastTarget = false;

            var fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(sliderGo.transform, false);
            var fart = (RectTransform)fillArea.transform;
            fart.anchorMin = new Vector2(0f, 0.28f);
            fart.anchorMax = new Vector2(1f, 0.72f);
            fart.offsetMin = new Vector2(4f, 0f);
            fart.offsetMax = new Vector2(-4f, 0f);
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(fillArea.transform, false);
            var frt = (RectTransform)fill.transform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fimg = fill.GetComponent<Image>();
            fimg.sprite = HudUI.RoundedSprite;
            fimg.type = Image.Type.Sliced;
            fimg.color = UiTheme.Accent;
            fimg.raycastTarget = false;

            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(sliderGo.transform, false);
            var hart = (RectTransform)handleArea.transform;
            hart.anchorMin = Vector2.zero;
            hart.anchorMax = Vector2.one;
            hart.offsetMin = new Vector2(8f, 0f);
            hart.offsetMax = new Vector2(-8f, 0f);
            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(handleArea.transform, false);
            var hrt = (RectTransform)handle.transform;
            // 2026-12-23：Slider 会把柄的 Y 锚点强行拉到 0~1，柄高 = 滑杆高(28) + sizeDelta.y。
            // 旧值 (22,22) 实际渲染成 22×50 的长椭圆，比轨道高出两倍多。要 16×16 的圆钮，
            // Y 必须填 16-28=-12；只改 X 不会变矮。
            hrt.sizeDelta = new Vector2(16f, -12f);
            var himg = handle.GetComponent<Image>();
            himg.sprite = HudUI.RoundedSprite;
            himg.type = Image.Type.Sliced;
            himg.color = UiTheme.PaperLight;
            himg.raycastTarget = true;

            _volumeSlider = sliderGo.GetComponent<Slider>();
            _volumeSlider.fillRect = frt;
            _volumeSlider.handleRect = hrt;
            _volumeSlider.targetGraphic = himg;
            _volumeSlider.direction = Slider.Direction.LeftToRight;
            _volumeSlider.minValue = 0f;
            _volumeSlider.maxValue = 100f;
            _volumeSlider.wholeNumbers = true;
            _volumeSlider.value = Mathf.RoundToInt(GameSettings.Volume * 100f);
            _volumeSlider.onValueChanged.AddListener(v =>
            {
                if (_volumeSync) return;
                GameSettings.Volume = Mathf.Clamp01(v / 100f);
                SyncVolumeText();
                ApplyAll();
            });

            // 右侧：百分比数字可直接输入
            _volumeInput = UiInput.Create(go.transform, _font, new Vector2(0f, 0f), new Vector2(66f, 30f),
                "0-100", Mathf.RoundToInt(GameSettings.Volume * 100f).ToString(), 3,
                v =>
                {
                    if (_volumeSync) return;
                    int n;
                    if (!int.TryParse(v, out n)) return;
                    n = Mathf.Clamp(n, 0, 100);
                    GameSettings.Volume = n / 100f;
                    _volumeSync = true;
                    _volumeSlider.value = n;
                    _volumeSync = false;
                    SyncVolumeText();
                    ApplyAll();
                });
            var irt = (RectTransform)_volumeInput.transform;
            irt.anchorMin = new Vector2(1f, 0.5f);
            irt.anchorMax = new Vector2(1f, 0.5f);
            irt.pivot = new Vector2(1f, 0.5f);
            irt.anchoredPosition = new Vector2(-34f, 0f);
            irt.sizeDelta = new Vector2(66f, 30f);
            _volumeInput.onEndEdit.AddListener(v =>
            {
                int n;
                if (!int.TryParse(v, out n)) n = Mathf.RoundToInt(GameSettings.Volume * 100f);
                n = Mathf.Clamp(n, 0, 100);
                _volumeSync = true;
                _volumeSlider.value = n;
                _volumeSync = false;
                GameSettings.Volume = n / 100f;
                SyncVolumeText();
                ApplyAll();
            });
            _volumePercent = MakeText(go.transform, "%", 17, new Vector2(w * 0.5f - 22f, 0f),
                new Vector2(24f, 30f));
            _volumePercent.alignment = TextAlignmentOptions.MidlineLeft;
            _volumePercent.color = UiTheme.ValueText;
            SyncVolumeText();
        }

        private void SyncVolumeText()
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(GameSettings.Volume * 100f), 0, 100);
            _volumeSync = true;
            if (_volumeSlider != null && Mathf.Abs(_volumeSlider.value - n) > 0.01f)
                _volumeSlider.value = n;
            if (_volumeInput != null && !_volumeInput.isFocused && _volumeInput.text != n.ToString())
                _volumeInput.text = n.ToString();
            _volumeSync = false;
        }

        /// <summary>
        /// 一行设置：整行是一块圆角底（点哪都能展开），左边名称、右边当前值 + 一个 v。
        /// 旧版是把"名称 + 值 + v"塞进一个居中文本里当按钮 —— 值不对齐、也看不出可点。
        /// </summary>
        private void AddRow(Transform panel, string name, float x, float y, float w,
                            Func<string[]> names, Func<int> get, Action<int> set, Func<string> hint = null,
                            Func<bool> visible = null)
        {
            var go = new GameObject("Btn." + name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(panel, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, 42f);

            bool band = _rows.Count % 2 == 1;
            var img = go.GetComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = band ? UiTheme.RowSurfaceAlt : UiTheme.RowSurface;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);

            // 名称（左）
            float nameW = w - 18f - 200f;
            var label = MakeText(go.transform, name, UiTheme.FontBody, new Vector2(-w * 0.5f + 18f + nameW * 0.5f, 0f),
                new Vector2(nameW, 30f));
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.color = UiTheme.BodyStrong;

            // 当前值（右对齐，留出展开标记的位置）
            var value = MakeText(go.transform, "", UiTheme.FontValue, new Vector2(w * 0.5f - 34f - 70f, 0f),
                new Vector2(140f, 28f));
            value.alignment = TextAlignmentOptions.MidlineRight;
            value.color = UiTheme.ValueText;

            // 展开标记：用 Image 画的实心三角（字体里连 ▼ 都没有，见 UiIcons 的说明）。
            // 点开下拉时转 180° 变成"收起"的 ▲，收起时转回来。
            var chevGo = new GameObject("Chevron", typeof(RectTransform), typeof(Image));
            chevGo.transform.SetParent(go.transform, false);

            var chevRt = (RectTransform)chevGo.transform;
            chevRt.anchorMin = new Vector2(1f, 0.5f);
            chevRt.anchorMax = new Vector2(1f, 0.5f);
            chevRt.pivot = new Vector2(0.5f, 0.5f);
            chevRt.anchoredPosition = new Vector2(-16f, 0f);
            chevRt.sizeDelta = new Vector2(11f, 8f);

            var chevImg = chevGo.GetComponent<Image>();
            chevImg.sprite = UiIcons.TriangleDown;
            chevImg.color = UiTheme.Chevron;
            chevImg.raycastTarget = false;
            _chevrons.Add(chevRt);

            var row = new Row
            {
                Name = name, Go = go, Label = label, Value = value,
                Names = names, Get = get, Hint = hint, Visible = visible,
            };
            _rows.Add(row);

            // 条件行当场判一次：面板刚建好、还没调 RefreshAll 的那一瞬间也不该露出来
            if (visible != null && !visible()) go.SetActive(false);

            btn.onClick.AddListener(() =>
            {
                var options = names();
                int current = Mathf.Clamp(get(), 0, Mathf.Max(0, options.Length - 1));

                // 箭头朝上表示"正在展开"；一次只允许一个朝上
                ResetChevrons();
                chevRt.localRotation = Quaternion.Euler(0f, 0f, 180f);
                UiDropdown.OnClosed = ResetChevrons;

                UiDropdown.Show((RectTransform)btn.transform, options, current, i =>
                {
                    set(i);
                    ApplyAll();
                    RefreshAll();
                });
            });
        }

        /// <summary>
        /// 直接把 Tunables 的界面上限参数做成可输入的设置行。
        /// 这两项原来在 F4 的“界面上限”组，移到设置后仍保留 −/+ 与直接输入；
        /// 保存走 Tunables（PlayerPrefs），下一局开始生效。
        /// </summary>
        private void BuildCapRow(Transform page, int index, float x, float y, float w)
        {
            int id = CapTunableIds[index];
            var go = new GameObject("Btn." + Tunables.Labels[id], typeof(RectTransform), typeof(Image));
            go.transform.SetParent(page, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, 42f);
            var bg = go.GetComponent<Image>();
            bg.sprite = HudUI.RoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = UiTheme.RowSurface;
            bg.raycastTarget = false;

            const float labelRightGap = 12f;
            float plusX = w * 0.5f - 33f;
            float boxX = w * 0.5f - 106f;
            float minusX = w * 0.5f - 179f;
            float labelW = w - 18f - (minusX - 17f) - labelRightGap;

            var label = MakeText(go.transform, Tunables.Labels[id], 17,
                new Vector2(-w * 0.5f + 18f + labelW * 0.5f, 0f), new Vector2(labelW, 30f));
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.color = UiTheme.BodyStrong;

            TuneTinyButtonLabel(MakeButton(go.transform, "−", new Vector2(minusX, 0f), new Vector2(34f, 30f),
                UiTheme.PaperDeep, 18, () => StepCap(index, -1)));

            var boxGo = new GameObject("ValueBox", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(go.transform, false);
            var brt = (RectTransform)boxGo.transform;
            brt.anchorMin = new Vector2(0.5f, 0.5f);
            brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = new Vector2(boxX, 0f);
            brt.sizeDelta = new Vector2(100f, 34f);
            var box = boxGo.GetComponent<Image>();
            box.sprite = HudUI.RoundedSprite;
            box.type = Image.Type.Sliced;
            box.color = UiTheme.Paper;
            box.raycastTarget = true;

            var text = MakeText(boxGo.transform, Tunables.Format(id), UiTheme.FontBody,
                Vector2.zero, new Vector2(84f, 28f));
            text.gameObject.name = "Value";
            // 2026-12-29：原来 MakeText 没设颜色，TMP 默认白字压浅纸根本看不清；改深墨。
            text.color = UiTheme.Ink;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = true;
            var input = text.gameObject.GetComponent<TMP_InputField>();
            if (input == null) input = text.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = text.rectTransform;
            input.textComponent = text;
            input.fontAsset = UiFont.Asset;
            input.pointSize = UiTheme.FontBody;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = 8;
            input.characterValidation = TMP_InputField.CharacterValidation.Integer;
            input.caretWidth = 2;
            input.customCaretColor = true;
            UiTheme.StyleInput(input);
            input.onSelect.AddListener(_ => box.color = UiTheme.InputFocusBg);
            input.onDeselect.AddListener(_ => box.color = UiTheme.Paper);
            input.onEndEdit.AddListener(s => CommitCap(index, s));
            input.text = Tunables.Format(id);
            _capTexts[index] = text;
            _capInputs[index] = input;

            TuneTinyButtonLabel(MakeButton(go.transform, "+", new Vector2(plusX, 0f), new Vector2(34f, 30f),
                UiTheme.PaperDeep, 18, () => StepCap(index, +1)));
        }

        /// <summary>设置页的通用按钮给长文字留了 14px 内边距；30px 的 ± 小按钮要居中铺满。</summary>
        private static void TuneTinyButtonLabel(TextMeshProUGUI label)
        {
            if (label == null) return;
            label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.offsetMin = Vector2.zero;
            label.rectTransform.offsetMax = Vector2.zero;
        }

        private void StepCap(int index, int direction)
        {
            int id = CapTunableIds[index];
            Tunables.Value[id] = Mathf.Clamp(
                Tunables.Value[id] + Tunables.Step[id] * direction,
                Tunables.Min[id], Tunables.Max[id]);
            SaveCapValue();
        }

        private void CommitCap(int index, string s)
        {
            int id = CapTunableIds[index];
            int v;
            if (int.TryParse(s, out v))
            {
                Tunables.Value[id] = Mathf.Clamp(v, Tunables.Min[id], Tunables.Max[id]);
                SaveCapValue();
            }
            else
            {
                RefreshCapRows();
            }
        }

        private void SaveCapValue()
        {
            Tunables.Save();
            Tunables.Apply();
            RefreshCapRows();
        }

        private void RefreshCapRows()
        {
            for (int i = 0; i < CapTunableIds.Length; i++)
            {
                int id = CapTunableIds[i];
                var input = _capInputs[i];
                if (input == null) continue;
                string v = Tunables.Format(id);
                if (!input.isFocused && input.text != v) input.text = v;
            }
        }

        /// <summary>把全部展开箭头转回朝下（关下拉 / 打开另一行时调用）。</summary>
        private void ResetChevrons()
        {
            for (int i = 0; i < _chevrons.Count; i++)
                if (_chevrons[i] != null) _chevrons[i].localRotation = Quaternion.identity;
        }

        // ---------------- 对局设置：2/3 方 + 每方人数行 + 每方 AI 难度 ----------------

        private void BuildMatchRows(Transform page, float x, float yCount, float w, float step)
        {
            _modeCountBand = MakeModeBand(page, "每方人数", x, yCount, w);
            _modeDiffBand = MakeModeBand(page, "AI 难度", x, yCount - step, w);

            Color[] sideBg =
            {
                UiTheme.Tinted(UiTheme.TeamPlayer, 0.22f),
                UiTheme.Tinted(UiTheme.TeamFoe, 0.22f),
                UiTheme.Tinted(UiTheme.TeamFoe2, 0.22f),
            };
            for (int i = 0; i < 3; i++)
            {
                int side = i;
                _modeCountButtons[i] = MakeModeButton(_modeCountBand, "Count." + i, sideBg[i],
                    () => OpenCountPicker(side), out _modeCountTexts[i]);
                _modeDiffButtons[i] = MakeModeButton(_modeDiffBand, "Difficulty." + i, sideBg[i],
                    () => OpenDiffPicker(side), out _modeDiffTexts[i]);
            }
            for (int g = 0; g < 2; g++)
            {
                _modeCountV[g] = MakeModeV(_modeCountBand);
                _modeDiffV[g] = MakeModeV(_modeDiffBand);
            }
            RefreshMatchRows();
        }

        private RectTransform MakeModeBand(Transform page, string name, float x, float y, float w)
        {
            var go = new GameObject("Btn." + name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(page, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, 42f);
            var img = go.GetComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = UiTheme.RowSurface;
            img.raycastTarget = false;

            var label = MakeText(go.transform, name, 17,
                new Vector2(-w * 0.5f + 18f + ModeLabelW * 0.5f, 0f), new Vector2(ModeLabelW, 30f));
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.color = UiTheme.BodyStrong;
            return rt;
        }

        private Button MakeModeButton(Transform band, string name, Color bg, Action onClick,
                                      out TextMeshProUGUI text)
        {
                text = MakeButton(band, name, Vector2.zero, new Vector2(ModeButtonW, 34f), bg, UiTheme.FontBody, onClick);
            var btn = text.transform.parent.GetComponent<Button>();
            text.alignment = TextAlignmentOptions.Center;
            text.rectTransform.offsetMin = Vector2.zero;
            text.rectTransform.offsetMax = Vector2.zero;
            text.color = UiTheme.Ink;
            return btn;
        }

        private GameObject MakeModeV(Transform band)
        {
                var t = MakeText(band, "V", UiTheme.FontBody, Vector2.zero, new Vector2(24f, 30f));
            t.alignment = TextAlignmentOptions.Center;
            t.color = UiTheme.InkSoft;
            return t.gameObject;
        }

        private void RefreshMatchRows()
        {
            if (_modeCountBand == null || _modeDiffBand == null) return;
            int n = Mathf.Clamp(GameSettings.Sides, 2, 3);
            float bandW = _modeCountBand.sizeDelta.x;
            float zoneL = -bandW * 0.5f + 18f + ModeLabelW;
            float zoneR = bandW * 0.5f - 18f;
            float totalW = n * ModeButtonW + (n - 1) * ModeGap;
            float startCenter = (zoneL + zoneR) * 0.5f - totalW * 0.5f + ModeButtonW * 0.5f;

            float[] centers = new float[3];
            for (int i = 0; i < 3; i++)
            {
                bool on = i < n;
                if (_modeCountButtons[i] != null) _modeCountButtons[i].gameObject.SetActive(on);
                if (_modeDiffButtons[i] != null) _modeDiffButtons[i].gameObject.SetActive(on);
                if (!on) continue;

                float cx = startCenter + i * (ModeButtonW + ModeGap);
                centers[i] = cx;
                ((RectTransform)_modeCountButtons[i].transform).anchoredPosition = new Vector2(cx, 0f);
                ((RectTransform)_modeDiffButtons[i].transform).anchoredPosition = new Vector2(cx, 0f);

                int count = Mathf.Clamp(GameSettings.SideCounts[i], 1, 6);
                _modeCountTexts[i].text = GameSettings.SideNames[i] + " " + count;
                bool hasAi = i != 0 || count > 1;
                _modeDiffButtons[i].interactable = hasAi;
                _modeDiffTexts[i].text = hasAi
                    ? GameSettings.DifficultyNames[Mathf.Clamp(GameSettings.SideDifficulties[i], 0, 2)]
                    : "无 AI";
                // 禁用态由不透明、略压暗的按钮底表示；InkFaint 在禁用侧按钮上只有 3.7:1，改用 Ink（6.9:1）。
                _modeDiffTexts[i].color = UiTheme.Ink;
            }

            for (int g = 0; g < 2; g++)
            {
                bool on = g < n - 1;
                if (_modeCountV[g] != null)
                {
                    _modeCountV[g].SetActive(on);
                    if (on)
                        _modeCountV[g].GetComponent<RectTransform>().anchoredPosition =
                            new Vector2((centers[g] + centers[g + 1]) * 0.5f, 0f);
                }
                if (_modeDiffV[g] != null)
                {
                    _modeDiffV[g].SetActive(on);
                    if (on)
                        _modeDiffV[g].GetComponent<RectTransform>().anchoredPosition =
                            new Vector2((centers[g] + centers[g + 1]) * 0.5f, 0f);
                }
            }
        }

        private void OpenCountPicker(int side)
        {
            if (side < 0 || side >= 3 || _modeCountButtons[side] == null) return;
            string[] options = { "1 人", "2 人", "3 人", "4 人", "5 人", "6 人" };
            int current = Mathf.Clamp(GameSettings.SideCounts[side], 1, 6) - 1;
            UiDropdown.Show((RectTransform)_modeCountButtons[side].transform, options, current, idx =>
            {
                GameSettings.SideCounts[side] = idx + 1;
                GameSettings.NormalizeMode();
                ApplyAll();
                RefreshAll();
            });
        }

        private void OpenDiffPicker(int side)
        {
            if (side < 0 || side >= 3 || _modeDiffButtons[side] == null) return;
            if (side == 0 && GameSettings.SideCounts[0] <= 1) return;
            int current = Mathf.Clamp(GameSettings.SideDifficulties[side], 0, 2);
            UiDropdown.Show((RectTransform)_modeDiffButtons[side].transform, GameSettings.DifficultyNames,
                current, idx =>
                {
                    GameSettings.SideDifficulties[side] = idx;
                    ApplyAll();
                    RefreshAll();
                });
        }

        /// <summary>分节标题：一条金色短竖条 + 标题 + 一条延伸到整栏的分隔线。</summary>
        private void SectionHeader(Transform panel, float x, float y, float w, string title)
        {
            var bar = new GameObject("SecBar." + title, typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(panel, false);
            var brt = bar.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0.5f);
            brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = new Vector2(x - w * 0.5f + 2f, y);
            brt.sizeDelta = new Vector2(3f, 15f);
            var bimg = bar.GetComponent<Image>();
            bimg.color = UiTheme.SectionMark;
            bimg.raycastTarget = false;

            var t = MakeText(panel.transform, title, UiTheme.FontBody, new Vector2(x - w * 0.5f + 16f + 60f, y),
                new Vector2(120f, 22f));
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.fontStyle = FontStyles.Bold;
            t.color = UiTheme.SectionHeading;

            var line = new GameObject("SecLine." + title, typeof(RectTransform), typeof(Image));
            line.transform.SetParent(panel, false);
            var lrt = line.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0.5f, 0.5f);
            lrt.anchorMax = new Vector2(0.5f, 0.5f);
            lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.anchoredPosition = new Vector2(x + w * 0.5f - (w - 160f) * 0.5f, y - 1f);
            lrt.sizeDelta = new Vector2(w - 160f, 1f);
            var limg = line.GetComponent<Image>();
            limg.color = UiTheme.DividerInk;
            limg.raycastTarget = false;
        }

        public void RefreshAll()
        {
            for (int r = 0; r < _rows.Count; r++)
            {
                var row = _rows[r];

                // 条件行：1v1 的时候"队友 AI 难度"没有意义，直接收起来（2026-12-11 玩家要求）
                if (row.Visible != null && row.Go != null)
                {
                    bool show = row.Visible();
                    if (row.Go.activeSelf != show) row.Go.SetActive(show);
                }

                if (row.Label == null) continue;

                var names = row.Names();
                int idx = Mathf.Clamp(row.Get(), 0, Mathf.Max(0, names.Length - 1));
                string hint = row.Hint != null ? row.Hint() : "";
                row.Label.text = row.Name;
                if (row.Value != null) row.Value.text = names[idx] + hint;
            }

            RefreshMatchRows();
            RefreshKeys();
            SyncVolumeText();
            RefreshProfileSummary();
            RefreshCapRows();
        }

        private void RefreshProfileSummary()
        {
            if (_profileSummary != null)
                _profileSummary.text = "当前：" + PerformanceProfile.DescribeCurrent();
        }

        private void RefreshKeys()
        {
            foreach (var kv in _keyTexts)
            {
                if (_capturing.HasValue && _capturing.Value == kv.Key) continue;
                kv.Value.text = KeyBindings.LabelOf(kv.Key) + "     " + KeyBindings.NameOf(KeyBindings.Get(kv.Key));
            }
        }

        // ---------------- 应用 ----------------

        public void ApplyAll()
        {
            GameSettings.Save();
            // 正文字体开关：改完立即把场景里所有 TMP 文本按字号重新分配字体。
            UiFont.SetClearBody(GameSettings.ClearBodyFont);

            AudioListener.volume = GameSettings.Volume;
            QualitySettings.shadows = VisualQualityScaler.EffectiveShadows ? ShadowQuality.All : ShadowQuality.Disable;

            // 全屏：**用桌面原生分辨率**，不要 1920×1080。
            // 之前固定切 FullScreenWindow 时，16:10 的屏幕上会上下留两条黑边（窗口按 16:9 铺）。
            if (GameSettings.Fullscreen)
            {
                int w = Display.main.systemWidth;
                int h = Display.main.systemHeight;
                if (w > 0 && h > 0 && (Screen.width != w || Screen.height != h))
                    Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
                else if (Screen.fullScreenMode != FullScreenMode.FullScreenWindow)
                    Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
            }
            else
            {
                // 窗口模式：按「窗口大小」档位给一个起始尺寸；之后玩家可以拖窗口边缘，
                // WindowFit 会把所有 CanvasScaler 按新比例重算（界面整体等比缩放）。
                int w, h;
                GameSettings.TargetWindowSize(out w, out h);
                if (Screen.fullScreenMode != FullScreenMode.Windowed || Screen.width != w || Screen.height != h)
                    Screen.SetResolution(w, h, FullScreenMode.Windowed);
            }

            if (_minimap != null) _minimap.SetVisible(GameSettings.Minimap);
            if (_labels != null) _labels.SetMode((LabelMode)GameSettings.LabelMode);
            if (_onSpeedChanged != null) _onSpeedChanged(GameSettings.Speed);

            // 对局中冻结：这些值写回 GameSettings；下一局 BuildWorld 再统一推给 Sim，
            // 否则录像头的开局 Tuning 与中途改过的全局 SimTuning 会分叉。
            if (!Tunables.FreezeSim)
            {
                SimTuning.HealMode = Mathf.Clamp(GameSettings.HealMode, 0, 2);
                SimTuning.NodeRegenScale = GameSettings.RegenScale;
                SimTuning.RepairScale = GameSettings.RepairScale;
                SimTuning.AutoFormation = GameSettings.AutoFormation;
                SimTuning.KiteMode = Mathf.Clamp(GameSettings.KiteMode, 0, 2);
            }

            // 性能档的 worker 可随时同步；AI 思考间隔在单机对局中通过 World 写成 Rule 回放事件，
            // 回放/联机锁定时只记设置、下一局 BuildWorld 再套用。
            PerformanceProfile.ApplyRuntime();
            VisualQualityScaler.Enabled = PerformanceProfile.CliVisualScaler >= 0
                ? PerformanceProfile.CliVisualScaler != 0
                : GameSettings.AutoVisualQuality;
            if (!VisualQualityScaler.Enabled) VisualQualityScaler.Reset();
            World.PathReuseEnabled = PerformanceProfile.CliPathReuse >= 0
                ? PerformanceProfile.CliPathReuse != 0
                : GameSettings.PathReuse;

            // 画面风格：重建单位/建筑的网格批次（BattleBootstrap 自己判断有没有真的变）
            if (OnRenderStyleChanged != null) OnRenderStyleChanged();

            // 界面大小改了：把所有面板画布的 CanvasScaler 重新算一遍（HUD / 设置 / 启动页 / 结算）
            var scalers = FindObjectsOfType<CanvasScaler>(true);
            for (int i = 0; i < scalers.Length; i++) HudUI.ConfigureScaler(scalers[i]);
        }

        // ---------------- 小工具 ----------------

        private TextMeshProUGUI MakeText(Transform parent, string content, int size, Vector2 pos, Vector2 sizeDelta)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;

            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.text = content;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;

            var shadow = go.GetComponent<Shadow>();
            UiTheme.StyleSoftTextShadow(shadow);

            return t;
        }

        private TextMeshProUGUI MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, Color color, int fontSize, Action onClick)
        {
            var go = new GameObject("Btn." + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);

            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(14f, 0f);
            trt.offsetMax = new Vector2(-14f, 0f);

            var t = textGo.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = fontSize;
            t.text = label;
            t.alignment = TextAlignmentOptions.Left;
            t.color = UiTheme.BodyStrong;
            t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;

            return t;
        }
    }
}
