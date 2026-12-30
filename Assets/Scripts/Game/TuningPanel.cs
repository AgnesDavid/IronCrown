using System;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 自定义参数面板（F4，或设置面板里的「自定义参数」）。
    ///
    /// 结构和别的界面一样是"容器套容器"，但这里多了一层分工：
    ///
    ///   1. **结构（有资源就用资源）**：`Assets/Resources/UI/TuningPanel.prefab` 由
    ///      `IronCrown.EditorTools.TuningPrefabBuilder` 用同一份 `BuildHierarchy` 代码生成。
    ///      有它就直接 `Instantiate`，美术/策划可以在编辑器里改间距、配色、层级；
    ///   2. **行为（永远在代码里）**：文字内容、± 的回调、脏值变色、字体 —— 由 `Bind()` 绑上去。
    ///      这样 Prefab 才能随便改而不会把逻辑改坏（回调 lambda 本来也存不进 Prefab）。
    ///
    /// 层级：
    ///   TuningPanel               整屏根
    ///     Dim                     全屏遮罩（吃点击 → 模态）
    ///     Window                  不透明窗体（ContentSizeFitter 算高度）
    ///       Header                色条 + 标题 + ×
    ///       Subtitle / Divider
    ///       Tabs                   五个页签（和设置面板同一套排布：独立一行、选中高亮）
    ///       Page.Base / Page.Unit / Page.Building / Page.Up / Page.Other（Tab.* 切换）
    ///         Col.左/中/右 → Sec.xxx → Row.xxx（Label / Value / Minus / Plus）
    ///       Footer                Hint + 恢复默认 / 应用并重开 / 关闭
    ///
    /// 上一版的教训：行用「左上锚点」，坐标却按「窗体中心」算，整列被推到屏幕外。
    /// 现在位置全交给 LayoutGroup，手算坐标这类错误在结构上不可能再出现。
    /// </summary>
    public sealed class TuningPanel : MonoBehaviour
    {
        public const string RootName = "TuningPanel";
        public const string WindowName = "Window";
        public const string RowPrefix = "Row.";

        /// <summary>Resources 下的路径（不带扩展名）。编辑器生成 Prefab 时会写到这里。</summary>
        public const string PrefabPath = "UI/TuningPanel";

        // ---- 尺寸（画布参考分辨率 1920×1080）----
        // 2026-12-11：改成三栏。参数从 31 项涨到 35 项（补了四个兵种的移速），
        // 两栏会把窗体顶到 1100+，三栏之后只有 ~700 高，还把"每行的上下限"也塞进去了。
        private const float WindowW = 1200f;
        private const float ColumnW = 370f;
        private const float ColumnGap = 24f;
        private const float RowH = 42f;
        private const float TableHeadH = 32f;
        private const float CellH = 34f;
        /// <summary>表格里的数值格宽度。2026-12-29：150 → 138，数字不会像一排亮砖块。</summary>
        private const float TableCellW = 138f;
        private const float TableCaptionH = 26f;
        private const float BodyH = 620f;
        private const float SectionHeadH = 26f;
        private const float SectionGap = 14f;
        private const float PadX = 24f;
        private const float ValueW = 88f;
        private const float RangeW = 74f;
        private const float StepW = 36f;
        private const float StepH = 30f;
        private const float FooterH = 56f;

        // ---- 配色 ----
        // 2026-12-12 收敛到 UiTheme：这里不再自己写数值，只留"这一块用什么角色"。
        // 参数面板是第一个改成羊皮纸的界面，现在它和 HUD / 设置 / 地图编辑器 / 回放共用同一套纸与墨。
        private static readonly Color DimBg = UiTheme.WindowScrim;
        private static readonly Color Ink = UiTheme.Ink;
        private static readonly Color Muted = UiTheme.InkSoft;
        private static readonly Color SectionInk = UiTheme.SectionHeading;
        private static readonly Color ValueInk = UiTheme.Ink;
        private static readonly Color ValueDirty = UiTheme.DirtyValue;   // 改过的值用焦糖色标出来
        private static readonly Color Band = UiTheme.A(UiTheme.Ink, 0.09f);
        private static readonly Color Rule = UiTheme.A(UiTheme.Ink, 0.14f);
        private static readonly Color Accent = UiTheme.Accent;
        private static readonly Color StepBg = UiTheme.PaperDeep;
        // 2026-12-29：数值格比所在行浅一档；表头比行深一档（当前页签仍是 PaperLight）。
        private static readonly Color ValueBg = UiTheme.TableValueFill;
        private static readonly Color RowBg = UiTheme.RowSurface;
        private static readonly Color HeaderBg = UiTheme.TableHeaderFill;
        private static readonly Color HeaderInk = UiTheme.Ink;
        private static readonly Color ValueFocusBg = UiTheme.InputFocusBg;
        private static readonly Color ResetBg = UiTheme.PaperShade;
        private static readonly Color ApplyBg = UiTheme.Ok;
        private static readonly Color CloseBg = UiTheme.PaperDeep;
        private static readonly Color TabActive = UiTheme.TabActiveFill;

        /// <summary>
        /// 旧版列表页的分组（只被保留供兼容；当前可编辑界面用四张表）。
        /// 「AI 策略」那 5 项是给性格打底的基准值（性格再按系数缩放，见 SimpleAi.ApplyStance）。
        /// </summary>
        private static readonly int[][] Groups =
        {
            new[] { Tunables.IdStartGold, Tunables.IdStartWood, Tunables.IdStartFood, Tunables.IdStartStone },
            new[] { Tunables.IdStartPeasants, Tunables.IdAiStartPeasants },
            new[] { Tunables.IdCarry, Tunables.IdRateGold, Tunables.IdRateWood, Tunables.IdRateStone,
                    Tunables.IdRegen, Tunables.IdFarmFood },
            new[] { Tunables.IdAiStartGold, Tunables.IdAiStartWood, Tunables.IdAiStartFood, Tunables.IdAiStartStone },
            new[] { Tunables.IdAiPushArmy, Tunables.IdAiPushAdvantage, Tunables.IdAiPeasantCap,
                    Tunables.IdAiTowerTarget, Tunables.IdAiScoutInterval },
            new[] { Tunables.IdQueueCap, Tunables.IdHpPeasant, Tunables.IdHpSoldier, Tunables.IdHpArcher,
                    Tunables.IdHpSpear, Tunables.IdHpCavalry },
            new[] { Tunables.IdAtkPeasant, Tunables.IdAtkSoldier, Tunables.IdAtkArcher,
                    Tunables.IdAtkSpear, Tunables.IdAtkCavalry },
            new[] { Tunables.IdSpeedPeasant, Tunables.IdSpeedSoldier, Tunables.IdSpeedArcher,
                    Tunables.IdSpeedSpear, Tunables.IdSpeedCavalry },
            new[] { Tunables.IdPeace },
            new[] { Tunables.IdHealCostScale, Tunables.IdCastleHealRate, Tunables.IdCastleHealRadius },
            new[] { Tunables.IdArmorPeasant, Tunables.IdArmorSoldier, Tunables.IdArmorArcher,
                    Tunables.IdArmorSpear, Tunables.IdArmorCavalry },
            new[] { Tunables.IdRangePeasant, Tunables.IdRangeSoldier, Tunables.IdRangeArcher,
                    Tunables.IdRangeSpear, Tunables.IdRangeCavalry },
        };

        private static readonly string[] GroupNames =
        {
            "我方开局", "开局农民", "采集与产出", "AI 开局", "AI 策略", "单位体质", "战斗数值", "单位速度",
            "规则", "治疗", "单位护甲", "单位射程",
        };

        /// <summary>每栏放哪几组（三栏）。2026-12-17 加到 51 项后按“行数 + 组标题数”配平。</summary>
        private static readonly int[][] ColumnGroups =
        {
            new[] { 2, 4, 3, 1 },
            new[] { 5, 10, 7, 8 },
            new[] { 0, 6, 9, 11 },
        };

        /// <summary>第二页：兵种造价、训练时间、人口占用、攻击间隔（2026-12-17）。</summary>
        private static readonly int[][] MoreGroups =
        {
            new[] { Tunables.IdCostGoldPeasant, Tunables.IdCostWoodPeasant, Tunables.IdCostFoodPeasant,
                    Tunables.IdBuildTimePeasant, Tunables.IdPopPeasant, Tunables.IdCooldownPeasant },
            new[] { Tunables.IdCostGoldSoldier, Tunables.IdCostWoodSoldier, Tunables.IdCostFoodSoldier,
                    Tunables.IdBuildTimeSoldier, Tunables.IdPopSoldier, Tunables.IdCooldownSoldier },
            new[] { Tunables.IdCostGoldArcher, Tunables.IdCostWoodArcher, Tunables.IdCostFoodArcher,
                    Tunables.IdBuildTimeArcher, Tunables.IdPopArcher, Tunables.IdCooldownArcher },
            new[] { Tunables.IdCostGoldSpear, Tunables.IdCostWoodSpear, Tunables.IdCostFoodSpear,
                    Tunables.IdBuildTimeSpear, Tunables.IdPopSpear, Tunables.IdCooldownSpear },
            new[] { Tunables.IdCostGoldCavalry, Tunables.IdCostWoodCavalry, Tunables.IdCostFoodCavalry,
                    Tunables.IdBuildTimeCavalry, Tunables.IdPopCavalry, Tunables.IdCooldownCavalry },
        };

        private static readonly string[] MoreGroupNames =
        {
            "农民", "步兵", "弓兵", "长枪兵", "骑兵",
        };

        private static readonly int[][] MoreColumnGroups =
        {
            new[] { 0, 3 },
            new[] { 1, 4 },
            new[] { 2 },
        };

        /// <summary>
        /// 单位总表：每行一个兵种，列依次是血/攻/甲/射程/速度/攻击间隔。
        /// Tunables 的 id 不是按这个顺序连续排的（攻击/速度后补过），所以这里显式列。
        /// 攻击间隔属于单位自身的战斗属性，从「生产」页挪到这里（2026-12-28 玩家要求）。
        /// </summary>
        private static readonly int[][] UnitTableRows =
        {
            new[] { Tunables.IdHpPeasant, Tunables.IdAtkPeasant, Tunables.IdArmorPeasant,
                    Tunables.IdRangePeasant, Tunables.IdSpeedPeasant, Tunables.IdCooldownPeasant },
            new[] { Tunables.IdHpSoldier, Tunables.IdAtkSoldier, Tunables.IdArmorSoldier,
                    Tunables.IdRangeSoldier, Tunables.IdSpeedSoldier, Tunables.IdCooldownSoldier },
            new[] { Tunables.IdHpArcher, Tunables.IdAtkArcher, Tunables.IdArmorArcher,
                    Tunables.IdRangeArcher, Tunables.IdSpeedArcher, Tunables.IdCooldownArcher },
            new[] { Tunables.IdHpSpear, Tunables.IdAtkSpear, Tunables.IdArmorSpear,
                    Tunables.IdRangeSpear, Tunables.IdSpeedSpear, Tunables.IdCooldownSpear },
            new[] { Tunables.IdHpCavalry, Tunables.IdAtkCavalry, Tunables.IdArmorCavalry,
                    Tunables.IdRangeCavalry, Tunables.IdSpeedCavalry, Tunables.IdCooldownCavalry },
        };

        private static readonly int[][] ProdTableRows =
        {
            new[] { Tunables.IdPopPeasant, Tunables.IdCostGoldPeasant, Tunables.IdCostWoodPeasant,
                    Tunables.IdCostFoodPeasant, Tunables.IdBuildTimePeasant },
            new[] { Tunables.IdPopSoldier, Tunables.IdCostGoldSoldier, Tunables.IdCostWoodSoldier,
                    Tunables.IdCostFoodSoldier, Tunables.IdBuildTimeSoldier },
            new[] { Tunables.IdPopArcher, Tunables.IdCostGoldArcher, Tunables.IdCostWoodArcher,
                    Tunables.IdCostFoodArcher, Tunables.IdBuildTimeArcher },
            new[] { Tunables.IdPopSpear, Tunables.IdCostGoldSpear, Tunables.IdCostWoodSpear,
                    Tunables.IdCostFoodSpear, Tunables.IdBuildTimeSpear },
            new[] { Tunables.IdPopCavalry, Tunables.IdCostGoldCavalry, Tunables.IdCostWoodCavalry,
                    Tunables.IdCostFoodCavalry, Tunables.IdBuildTimeCavalry },
        };

        /// <summary>第三页：升级参数（2026-12-19）。单位/建筑/其他三栏。</summary>
        private static readonly int[][] UpgradeGroups =
        {
            new[] { Tunables.IdUpgradeUnitAttack, Tunables.IdUpgradeUnitHp, Tunables.IdUpgradeUnitArmor,
                    Tunables.IdUpgradeUnitGoldBase, Tunables.IdUpgradeUnitGoldStep },
            new[] { Tunables.IdUpgradeBuildingHp, Tunables.IdUpgradeBuildingWoodBase,
                    Tunables.IdUpgradeBuildingWoodStep, Tunables.IdUpgradeBuildingStoneBase,
                    Tunables.IdUpgradeBuildingStoneStep },
            new[] { Tunables.IdUpgradeFarmFood, Tunables.IdUpgradeTrainSpeed, Tunables.IdUpgradeTowerAttack,
                    Tunables.IdUpgradeTowerRange, Tunables.IdUpgradeCastlePop, Tunables.IdUpgradeOtherPop },
        };
        private static readonly string[] UpgradeGroupNames =
        {
            "兵种升级", "建筑升级", "其他升级",
        };
        private static readonly int[][] UpgradeColumnGroups =
        {
            new[] { 0 }, new[] { 1 }, new[] { 2 },
        };

        private Font _font;
        private GameObject _root;
        private TouchPanelView _touchView;
        private bool _open;
        private bool _bound;
        private readonly TextMeshProUGUI[] _valueTexts = new TextMeshProUGUI[Tunables.Count];
        private readonly TMP_InputField[] _valueInputs = new TMP_InputField[Tunables.Count];
        private readonly TextMeshProUGUI[] _tableTexts = new TextMeshProUGUI[Tunables.Count];
        private readonly TMP_InputField[] _tableInputs = new TMP_InputField[Tunables.Count];
        private readonly Image[] _cellBoxes = new Image[Tunables.Count];
        private readonly Image[] _cellRows = new Image[Tunables.Count];

        /// <summary>游戏速度那一行的控件。它不进 Tunables（那是 Sim 的参数），所以单独存三件。</summary>
        private TextMeshProUGUI _speedText;
        private TMP_InputField _speedInput;
        private Image _speedBox;
        private GameObject _pageUnitTable;
        private GameObject _pageBaseTable;
        private GameObject _pageBuildingTable;
        private GameObject _pageUpTable;
        private GameObject _pageOtherTable;
        private Image _pageUnitTableTab;
        private Image _pageBaseTableTab;
        private Image _pageBuildingTableTab;
        private Image _pageUpTableTab;
        private Image _pageOtherTableTab;

        /// <summary>点「应用并重开」时回调，由 BattleBootstrap 注入。</summary>
        public Action OnApplyRestart;

        /// <summary>倍速改了（立刻生效，不用重开）：由 BattleBootstrap 接到 SetSpeed。</summary>
        public Action<float> OnSpeedChanged;

        public bool IsOpen { get { return _open; } }

        /// <summary>这个面板是从 Prefab 装起来的，还是代码现搭的（自检会打出来）。</summary>
        public bool LoadedFromPrefab { get; private set; }

        // ==================== 装配 ====================

        public void Build(Transform canvas, Font font)
        {
            _font = font;

            var prefab = Resources.Load<GameObject>(PrefabPath);
            if (prefab != null)
            {
                _root = Instantiate(prefab, canvas, false);
                _root.name = RootName;
                LoadedFromPrefab = true;
            }
            else
            {
                // Prefab 还没生成（第一次跑、或者被人删了）：用同一份代码现搭，界面一模一样
                _root = new GameObject(RootName, typeof(RectTransform));
                _root.transform.SetParent(canvas, false);
                BuildHierarchy(_root.transform, font);
                LoadedFromPrefab = false;
            }

            ApplyFont(_root.transform, font);

            // 独立画布层：F4 可能在启动页(100)上、也可能在设置面板(200)上打开，参数面板必须都在上面
            var layer = _root.GetComponent<Canvas>();
            if (layer == null) layer = _root.AddComponent<Canvas>();
            layer.overrideSorting = true;
            layer.sortingOrder = 210;
            if (_root.GetComponent<GraphicRaycaster>() == null) _root.AddComponent<GraphicRaycaster>();

            Bind();
            _root.SetActive(false);
            RefreshAll();

            // 触摸端：参数表格行高只有 30 单位，整体放大后放进双向滚动区（行高 ≈36 dp）。
            if (DeviceInput.IsTouch)
            {
                var win = Find(_root.transform, WindowName) as RectTransform;
                if (win != null)
                    _touchView = TouchPanelView.Wrap(_root.transform, win, TouchPanelView.TuningZoom, () => SetOpen(false));
            }
        }

        /// <summary>
        /// 只搭结构、不绑行为。**编辑器生成 Prefab 也调这里**，所以 Prefab 和代码永远不会走样。
        /// font 传 null 时文字不带字体 —— Prefab 里字体是运行时补的（动态字体存不进资源）。
        /// </summary>
        public static void BuildHierarchy(Transform root, Font font)
        {
            Stretch((RectTransform)root);

            // ---- 遮罩：整屏压暗 + 吃掉所有点击 ----
            var dim = MakeNode(root, "Dim");
            var dimImg = dim.AddComponent<Image>();
            dimImg.color = DimBg;
            dimImg.raycastTarget = true;
            Stretch((RectTransform)dim.transform);

            var dimBtn = dim.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;   // 只有点击语义，不要高亮闪一下
            dimBtn.targetGraphic = dimImg;

            // ---- 窗体 ----
            var win = MakeNode(root, WindowName);
            var wrt = (RectTransform)win.transform;
            wrt.anchorMin = new Vector2(0.5f, 0.5f);
            wrt.anchorMax = new Vector2(0.5f, 0.5f);
            wrt.pivot = new Vector2(0.5f, 0.5f);
            wrt.anchoredPosition = Vector2.zero;

            var winImg = win.AddComponent<Image>();
            UiTheme.Card(winImg, 1f);
            winImg.raycastTarget = true;

            var shadow = win.AddComponent<Shadow>();
            UiTheme.StylePanelShadow(shadow, -6f);

            var v = win.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset((int)PadX, (int)PadX, 20, 18);
            v.spacing = 0f;
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            var fitter = win.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var wle = win.AddComponent<LayoutElement>();
            wle.preferredWidth = WindowW;

            // ---- 标题行 ----
            var header = MakeNode(win.transform, "Header");
            var h = header.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 10f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            Size(header, -1f, 34f);

            var accent = MakeNode(header.transform, "Accent");
            var accentImg = accent.AddComponent<Image>();
            accentImg.color = Accent;
            accentImg.raycastTarget = false;
            Size(accent, 4f, 22f);

            var title = MakeText(header.transform, "Title", "自定义参数", UiTheme.FontHeading, FontStyles.Bold, UiTheme.Heading,
                TextAnchor.MiddleLeft, font);
            var tle = title.gameObject.AddComponent<LayoutElement>();
            tle.flexibleWidth = 1f;
            tle.minWidth = 120f;

            var close = MakeButton(header.transform, "Close", "×", CloseBg, Muted, 20, font);
            Size(close, 30f, 30f);
            LiftLabel(close.transform, 2.5f);   // × 同样偏下（字形基线问题）

            MakeGap(win.transform, "Gap4", 4f);

            // ---- 说明 ----
            var sub = MakeText(win.transform, "Subtitle",
                "改动自动保存 · 除游戏速度外只对下一局生效 · 点击数值可直接输入 · F4 开关", 15, FontStyles.Normal, Muted,
                TextAnchor.MiddleLeft, font);
            Size(sub.gameObject, -1f, 20f);

            MakeGap(win.transform, "Gap12", 12f);

            var divider = MakeNode(win.transform, "Divider");
            var divImg = divider.AddComponent<Image>();
            divImg.color = Rule;
            divImg.raycastTarget = false;
            Size(divider, -1f, 1f);

            MakeGap(win.transform, "Gap12b", 12f);

            // 页签和设置面板一样独立一行，不再挤在标题旁边。
            BuildTabRow(win.transform, font);
            MakeGap(win.transform, "GapTabs", 12f);

            // 固定高度的正文容器：各页内容高度不同，但窗体轮廓不跟着跳动。
            var body = MakeNode(win.transform, "Body");
            var bodyLayout = body.AddComponent<VerticalLayoutGroup>();
            bodyLayout.spacing = 0f;
            bodyLayout.childAlignment = TextAnchor.UpperLeft;
            bodyLayout.childControlWidth = true;
            bodyLayout.childControlHeight = true;
            bodyLayout.childForceExpandWidth = true;
            bodyLayout.childForceExpandHeight = false;
            var bodyLe = body.AddComponent<LayoutElement>();
            bodyLe.preferredHeight = BodyH;
            bodyLe.minHeight = BodyH;
            bodyLe.flexibleHeight = 0f;

            // ---- 正文：四张表，同一时间只显示一张 ----
            var baseTablePage = BuildBaseTablePage(body.transform, font);
            baseTablePage.SetActive(false);
            var unitTablePage = BuildUnitTablePage(body.transform, font);
            unitTablePage.SetActive(false);
            var buildingTablePage = BuildBuildingTablePage(body.transform, font);
            buildingTablePage.SetActive(false);
            var upTablePage = BuildUpTablePage(body.transform, font);
            upTablePage.SetActive(false);
            var otherTablePage = BuildOtherTablePage(body.transform, font);
            otherTablePage.SetActive(false);

            MakeGap(win.transform, "Gap18", 18f);

            // ---- 底栏 ----
            var footer = MakeNode(win.transform, "Footer");
            var fh = footer.AddComponent<HorizontalLayoutGroup>();
            fh.spacing = 10f;
            fh.childAlignment = TextAnchor.MiddleLeft;
            fh.childControlWidth = true;
            fh.childControlHeight = true;
            fh.childForceExpandWidth = false;
            fh.childForceExpandHeight = false;
            Size(footer, -1f, FooterH);

            var hint = MakeText(footer.transform, "Hint",
                "共 " + (Tunables.Count - 2) + " 项 · 改过的值深橙 · 2 项界面上限在设置→性能", 15, FontStyles.Normal, Muted,
                TextAnchor.MiddleLeft, font);
            var hle = hint.gameObject.AddComponent<LayoutElement>();
            hle.flexibleWidth = 1f;
            hle.minWidth = 180f;

            Size(MakeButton(footer.transform, "Reset", "恢复默认", ResetBg, Ink, UiTheme.FontBody, font), 150f, 34f);
            Size(MakeButton(footer.transform, "Apply", "应用并重开", ApplyBg,
                UiTheme.InkOnDark, UiTheme.FontBody, font), 190f, 34f);
            Size(MakeButton(footer.transform, "CloseAll", "关  闭", CloseBg, Ink, UiTheme.FontBody, font), 120f, 34f);
        }

        /// <summary>一页 = 三栏；一栏 = 若干组；每组 = 小标题 + 若干行。</summary>
        private static GameObject BuildPage(Transform parent, string name, int[][] columnGroups,
                                             int[][] groups, string[] groupNames, Font font)
        {
            var page = MakeNode(parent, name);
            var h = page.AddComponent<HorizontalLayoutGroup>();
            h.spacing = ColumnGap;
            h.childAlignment = TextAnchor.UpperLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;

            BuildColumn(page.transform, "Col.左", 0, font, columnGroups, groups, groupNames);
            BuildColumn(page.transform, "Col.中", 1, font, columnGroups, groups, groupNames);
            BuildColumn(page.transform, "Col.右", 2, font, columnGroups, groups, groupNames);
            return page;
        }

        /// <summary>
        /// 标题下独立一行页签，和设置面板的页签保持一致：固定宽度、居中排列、
        /// 选中项用强调色并把文字加粗。放在标题旁边会显得像工具按钮，不像导航。
        /// </summary>
        private static void BuildTabRow(Transform parent, Font font)
        {
            var row = MakeNode(parent, "Tabs");
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 10f;
            h.childAlignment = TextAnchor.MiddleCenter;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            Size(row, -1f, 44f);

            BuildTabButton(row.transform, "Tab.BaseTable", "基础", font);
            BuildTabButton(row.transform, "Tab.UnitTable", "单位", font);
            BuildTabButton(row.transform, "Tab.BuildingTable", "建筑", font);
            BuildTabButton(row.transform, "Tab.UpTable", "升级", font);
            BuildTabButton(row.transform, "Tab.OtherTable", "其它", font);
        }

        private static void BuildTabButton(Transform parent, string name, string label, Font font)
        {
            var btn = MakeButton(parent, name, label, StepBg, Ink, UiTheme.FontBody, font);
            Size(btn, 200f, 42f);
            var text = btn.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) text.fontStyle = FontStyles.Normal;
        }

        // ---------------- 参数表格（2026-12-20 玩家要求：生产/升级要像规则页那样成表） ----------------

        private static GameObject BuildUnitTablePage(Transform parent, Font font)
        {
            var page = MakeNode(parent, "Page.UnitTable");
            var v = page.AddComponent<VerticalLayoutGroup>();
            v.spacing = 0f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            var title = MakeText(page.transform, "Title", "单位参数（点击数值可直接输入）", UiTheme.FontSubheading,
                FontStyles.Bold, Ink, TextAnchor.MiddleLeft, font);
            Size(title.gameObject, -1f, 30f);
            BuildTableCaption(page.transform, "战斗属性", font);
            BuildTableHeader(page.transform,
                new[] { "单位", "生命", "攻击", "护甲", "射程", "速度", "攻击间隔" },
                new[] { 130f, TableCellW, TableCellW, TableCellW, TableCellW, TableCellW, TableCellW }, font);
            for (int i = 0; i < UnitTableRows.Length; i++)
                BuildUnitTableRow(page.transform, MoreGroupNames[i], UnitTableRows[i], i % 2 == 1, font, 130f, TableCellW);
            MakeGap(page.transform, "GapUnitTables", 8f);
            BuildTableCaption(page.transform, "训练属性", font);
            BuildTableHeader(page.transform,
                new[] { "单位", "人口", "金", "木", "食", "训练秒" },
                new[] { 130f, TableCellW, TableCellW, TableCellW, TableCellW, TableCellW }, font);
            for (int i = 0; i < ProdTableRows.Length; i++)
                BuildUnitTableRow(page.transform, MoreGroupNames[i], ProdTableRows[i], i % 2 == 1, font, 130f, TableCellW);
            return page;
        }

        private static GameObject BuildBuildingTablePage(Transform parent, Font font)
        {
            var page = MakeNode(parent, "Page.BuildingTable");
            var v = page.AddComponent<VerticalLayoutGroup>();
            v.spacing = 0f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            var title = MakeText(page.transform, "Title", "建筑参数（点击数值可直接输入）", UiTheme.FontSubheading,
                FontStyles.Bold, Ink, TextAnchor.MiddleLeft, font);
            Size(title.gameObject, -1f, 30f);

            BuildTableCaption(page.transform, "建筑基础", font);
            BuildTableHeader(page.transform,
                new[] { "建筑", "木", "石", "生命", "建造秒", "人口", "视野" },
                new[] { 130f, TableCellW, TableCellW, TableCellW, TableCellW, TableCellW, TableCellW }, font);
            for (int i = 0; i < 8; i++)
            {
                int[] ids =
                {
                    Tunables.IdBldWood + i, Tunables.IdBldStone + i, Tunables.IdBldHp + i,
                    Tunables.IdBldTime + i, Tunables.IdBldPop + i, Tunables.IdBldVision + i,
                };
                BuildUnitTableRow(page.transform, Defs.Buildings[i].Name, ids, i % 2 == 1, font, 130f, TableCellW);
            }
            MakeGap(page.transform, "GapBuildingTables", 8f);
            BuildTableCaption(page.transform, "箭塔战斗", font);
            BuildTableHeader(page.transform,
                new[] { "建筑", "攻击", "射程", "攻击间隔" },
                new[] { 130f, TableCellW, TableCellW, TableCellW }, font);
            BuildUnitTableRow(page.transform,
                Defs.Buildings[(int)BuildingType.Tower].Name,
                new[] { Tunables.IdTowerAttack, Tunables.IdTowerRange, Tunables.IdTowerCooldown },
                false, font, 130f, TableCellW);
            MakeGap(page.transform, "GapBuildingNote", 4f);
            var note = MakeText(page.transform, "Note",
                "瞭望塔不攻击，只提供视野；视野在「建筑基础」里改。", 15, FontStyles.Normal, Muted,
                TextAnchor.MiddleLeft, font);
            Size(note.gameObject, -1f, 24f);
            return page;
        }

        private static GameObject BuildBaseTablePage(Transform parent, Font font)
        {
            var page = MakeNode(parent, "Page.BaseTable");
            var v = page.AddComponent<VerticalLayoutGroup>();
            v.spacing = 0f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            var title = MakeText(page.transform, "Title", "基础参数（点击数值可直接输入）", UiTheme.FontSubheading,
                FontStyles.Bold, Ink, TextAnchor.MiddleLeft, font);
            Size(title.gameObject, -1f, 30f);
            // 游戏速度单独占基础页顶部；它立即生效，不是下一局才生效的 Sim 参数。
            BuildSpeedBlock(page.transform, font);
            MakeGap(page.transform, "GapSpeedBase", 10f);

            // 开局对比：同一个表头下两行（我方 / AI），不用重复读两遍列名。
            BuildTableCaption(page.transform, "开局对比", font);
            BuildTableHeader(page.transform,
                new[] { "阵营", "起始金", "起始木", "起始食", "起始石", "开局农民" },
                new[] { 130f, TableCellW, TableCellW, TableCellW, TableCellW, TableCellW }, font);
            BuildBaseValueRow(page.transform, "我方", new[]
            {
                Tunables.IdStartGold, Tunables.IdStartWood, Tunables.IdStartFood,
                Tunables.IdStartStone, Tunables.IdStartPeasants,
            }, false, font, "我方");
            BuildBaseValueRow(page.transform, "AI", new[]
            {
                Tunables.IdAiStartGold, Tunables.IdAiStartWood, Tunables.IdAiStartFood,
                Tunables.IdAiStartStone, Tunables.IdAiStartPeasants,
            }, true, font, "AI");
            MakeGap(page.transform, "GapAfterOpening", 4f);

            string[] catNames = { "采集与产出", "自动采集比例", "AI 策略", "对局规则", "治疗" };
            int[][] ids =
            {
                new[] { Tunables.IdCarry, Tunables.IdRateGold, Tunables.IdRateWood, Tunables.IdRateStone,
                        Tunables.IdRegen, Tunables.IdFarmFood },
                new[] { Tunables.IdAutoGatherGold, Tunables.IdAutoGatherWood, Tunables.IdAutoGatherStone },
                new[] { Tunables.IdAiPushArmy, Tunables.IdAiPushAdvantage, Tunables.IdAiPeasantCap,
                        Tunables.IdAiTowerTarget, Tunables.IdAiScoutInterval },
                new[] { Tunables.IdQueueCap, Tunables.IdPeace },
                new[] { Tunables.IdHealCostScale, Tunables.IdCastleHealRate, Tunables.IdCastleHealRadius },
            };
            for (int g = 0; g < ids.Length; g++)
            {
                var head = new string[ids[g].Length + 1];
                var widths = new float[ids[g].Length + 1];
                head[0] = catNames[g];
                widths[0] = 130f;
                for (int k = 0; k < ids[g].Length; k++)
                {
                    head[k + 1] = Tunables.Labels[ids[g][k]];
                    widths[k + 1] = TableCellW;
                }
                BuildTableHeader(page.transform, head, widths, font);
                BuildBaseValueRow(page.transform, catNames[g], ids[g], g % 2 == 1, font);
                if (g < ids.Length - 1) MakeGap(page.transform, "GapBaseGroup", 4f);
            }
            return page;
        }

        private static void BuildBaseValueRow(Transform parent, string category, int[] ids, bool band, Font font,
            string rowLabel = "")
        {
            var row = MakeNode(parent, "BaseVal." + category);
            var img = row.AddComponent<Image>();
            img.color = RowBg;
            img.raycastTarget = false;
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 10, 0, 0);
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            Size(row, -1f, RowH);

            if (string.IsNullOrEmpty(rowLabel))
            {
                var blank = MakeNode(row.transform, "Name");
                Size(blank, 130f, 26f);
            }
            else
            {
                var label = MakeText(row.transform, "Name", rowLabel, 17, FontStyles.Bold, Ink,
                    TextAnchor.MiddleLeft, font);
                Size(label.gameObject, 130f, 26f);
            }
            for (int i = 0; i < ids.Length; i++)
                MakeTableCell(row.transform, ids[i], TableCellW, font);
        }

        private static GameObject BuildUpTablePage(Transform parent, Font font)
        {
            var page = MakeNode(parent, "Page.UpTable");
            var v = page.AddComponent<VerticalLayoutGroup>();
            v.spacing = 0f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            var title = MakeText(page.transform, "Title", "升级参数（点击数值可直接输入）", UiTheme.FontSubheading,
                FontStyles.Bold, Ink, TextAnchor.MiddleLeft, font);
            Size(title.gameObject, -1f, 30f);
            string[] catNames = { "兵种升级", "建筑升级", "其他升级" };
            float[][] groupWidths =
            {
                new[] { 130f, TableCellW, TableCellW, TableCellW, TableCellW, TableCellW },
                new[] { 130f, TableCellW, TableCellW, TableCellW, TableCellW, TableCellW },
                new[] { 130f, TableCellW, TableCellW, TableCellW, TableCellW, TableCellW, TableCellW },
            };
            for (int g = 0; g < UpgradeGroups.Length; g++)
            {
                var ids = UpgradeGroups[g];
                var head = new string[ids.Length + 1];
                head[0] = catNames[g];
                for (int k = 0; k < ids.Length; k++)
                    head[k + 1] = Tunables.Labels[ids[k]];
                BuildTableHeader(page.transform, head, groupWidths[g], font);

                var valRow = MakeNode(page.transform, "UpVal." + catNames[g]);
                var rowImg = valRow.AddComponent<Image>();
                rowImg.color = RowBg;
                rowImg.raycastTarget = false;
                var rh = valRow.AddComponent<HorizontalLayoutGroup>();
                rh.padding = new RectOffset(14, 10, 0, 0);
                rh.spacing = 6f;
                rh.childAlignment = TextAnchor.MiddleLeft;
                rh.childControlWidth = true;
                rh.childControlHeight = true;
                rh.childForceExpandWidth = false;
                rh.childForceExpandHeight = false;
                Size(valRow, -1f, RowH);

                var blank = MakeNode(valRow.transform, "Name");
                Size(blank, 130f, 26f);
                for (int k = 0; k < ids.Length; k++)
                    MakeTableCell(valRow.transform, ids[k], TableCellW, font);

                if (g < UpgradeGroups.Length - 1) MakeGap(page.transform, "GapUp", 12f);
            }
            return page;
        }

        /// <summary>
        /// 2026-12-29：第五页「其它」。这里放不属于 Sim 的存档/列表上限：
        /// 回放槽位与自定义地图槽位。改动立即生效；缩小不删除已有文件。
        /// </summary>
        private static GameObject BuildOtherTablePage(Transform parent, Font font)
        {
            var page = MakeNode(parent, "Page.OtherTable");
            var v = page.AddComponent<VerticalLayoutGroup>();
            v.spacing = 0f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            var title = MakeText(page.transform, "Title", "其它参数（点击数值可直接输入）", UiTheme.FontSubheading,
                FontStyles.Bold, Ink, TextAnchor.MiddleLeft, font);
            Size(title.gameObject, -1f, 30f);
            BuildTableCaption(page.transform, "存档与列表", font);
            BuildTableHeader(page.transform,
                new[] { "项目", "数量" },
                new[] { 130f, TableCellW }, font);
            BuildUnitTableRow(page.transform, "回放槽位",
                new[] { Tunables.IdReplaySlots }, false, font, 130f, TableCellW);
            BuildUnitTableRow(page.transform, "自定义地图槽位",
                new[] { Tunables.IdCustomMapSlots }, true, font, 130f, TableCellW);
            MakeGap(page.transform, "GapOtherNote", 10f);
            var note = MakeText(page.transform, "Note",
                "回放超过上限会自动删最旧；缩小地图槽位不会删除已有文件，只会隐藏超出的槽位。",
                15, FontStyles.Normal, Muted, TextAnchor.MiddleLeft, font);
            Size(note.gameObject, -1f, 26f);
            return page;
        }

        /// <summary>表格的小标题：左侧色条 + 一行字，用来区分一页里的多张表。</summary>
        private static void BuildTableCaption(Transform parent, string title, Font font)
        {
            var cap = MakeNode(parent, "Caption." + title);
            var h = cap.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 10, 0, 0);
            h.spacing = 8f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            Size(cap, -1f, TableCaptionH);

            var bar = MakeNode(cap.transform, "Accent");
            var barImg = bar.AddComponent<Image>();
            barImg.color = Accent;
            barImg.raycastTarget = false;
            Size(bar, 3f, 13f);

            var t = MakeText(cap.transform, "Title", title, UiTheme.FontBody, FontStyles.Bold, SectionInk,
                TextAnchor.MiddleLeft, font);
            var tle = t.gameObject.AddComponent<LayoutElement>();
            tle.flexibleWidth = 1f;
            tle.minWidth = 60f;
        }

        private static void BuildTableHeader(Transform parent, string[] names, float[] widths, Font font)
        {
            var head = MakeNode(parent, "TableHead");
            var img = head.AddComponent<Image>();
            img.color = HeaderBg;
            img.raycastTarget = false;
            var h = head.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 10, 0, 0);
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            Size(head, -1f, TableHeadH);
            for (int i = 0; i < names.Length; i++)
            {
                var t = MakeText(head.transform, "H" + i, names[i], UiTheme.FontBody, FontStyles.Bold, HeaderInk,
                    i == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, font);
                Size(t.gameObject, widths[i], 26f);
            }
        }

        private static void BuildUnitTableRow(Transform parent, string unitName, int[] ids, bool band, Font font,
            float nameWidth, float cellWidth)
        {
            var row = MakeNode(parent, "ProdRow." + unitName);
            var img = row.AddComponent<Image>();
            img.color = RowBg;
            img.raycastTarget = false;
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 10, 0, 0);
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            Size(row, -1f, RowH);

            var name = MakeText(row.transform, "Name", unitName, 17, FontStyles.Bold, Ink,
                TextAnchor.MiddleLeft, font);
            Size(name.gameObject, nameWidth, 26f);
            for (int i = 0; i < ids.Length; i++)
                MakeTableCell(row.transform, ids[i], cellWidth, font);
        }

        private static void BuildUpTableRow(Transform parent, string category, int id, bool band, Font font)
        {
            var row = MakeNode(parent, "UpRow." + Tunables.Labels[id]);
            var img = row.AddComponent<Image>();
            img.color = RowBg;
            img.raycastTarget = false;
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 10, 0, 0);
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            Size(row, -1f, 38f);

            var cat = MakeText(row.transform, "Category", category, 13, FontStyles.Normal, Muted,
                TextAnchor.MiddleLeft, font);
            Size(cat.gameObject, 130f, 24f);
            var label = MakeText(row.transform, "Name", Tunables.Labels[id], 14, FontStyles.Normal, Ink,
                TextAnchor.MiddleLeft, font);
            Size(label.gameObject, 420f, 24f);
            MakeTableCell(row.transform, id, 180f, font);
        }

        private void SetBoxBase(Image box, bool band)
        {
            if (box == null) return;
            box.color = ValueBg;
        }

        private static void MakeTableCell(Transform parent, int id, float width, Font font)
        {
            var cell = MakeNode(parent, "Cell." + id);
            var img = cell.AddComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = ValueBg;
            img.raycastTarget = true;
            Size(cell, width, CellH);
            var t = MakeText(cell.transform, "Value", "", 17, FontStyles.Normal, ValueInk,
                TextAnchor.MiddleCenter, font);
            Stretch((RectTransform)t.transform);
            var trt = (RectTransform)t.transform;
            trt.offsetMin = new Vector2(6f, 0f);
            trt.offsetMax = new Vector2(-6f, 0f);
        }

        private static void BuildColumn(Transform parent, string name, int col, Font font,
                                        int[][] columnGroups, int[][] groups, string[] groupNames)
        {
            var go = MakeNode(parent, name);

            var v = go.AddComponent<VerticalLayoutGroup>();
            v.spacing = SectionGap;
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = ColumnW;
            le.minWidth = ColumnW;

            if (col < 0 || col >= columnGroups.Length) return;

            var cols = columnGroups[col];
            for (int c = 0; c < cols.Length; c++)
            {
                int g = cols[c];
                if (g < 0 || g >= groups.Length || g >= groupNames.Length) continue;
                BuildSection(go.transform, groupNames[g], groups[g], font);
            }
        }

        /// <summary>
        /// 游戏速度：**和别的参数长得一模一样的一行**（标题 + − / 输入框 / +，也能直接打字）。
        /// 2026-12-11 玩家要求"可以像其它参数一样自己输入" —— 原来的三档按钮换成了步进器；
        /// 它不属于 SimTuning（那是模拟参数），所以不进 Tunables 表，单独画一行、单独绑行为。
        /// </summary>
        private static void BuildSpeedBlock(Transform parent, Font font)
        {
            // 单行：左边标题、右边步进器。**不要小标题那一行** ——
            // 多一层 Head 会把窗体顶到 921px，超过自检允许的 900。
            var row = MakeNode(parent, "SpeedRow");
            var rh = row.AddComponent<HorizontalLayoutGroup>();
            rh.padding = new RectOffset(14, 10, 0, 0);
            rh.spacing = 6f;
            rh.childAlignment = TextAnchor.MiddleLeft;
            rh.childControlWidth = true;
            rh.childControlHeight = true;
            rh.childForceExpandWidth = false;
            rh.childForceExpandHeight = false;
            Size(row, -1f, RowH);

            var bar = MakeNode(row.transform, "Accent");
            var barImg = bar.AddComponent<Image>();
            barImg.color = Accent;
            barImg.raycastTarget = false;
            Size(bar, 3f, 13f);

            var titleText = MakeText(row.transform, "Title", "游戏速度", 17, FontStyles.Normal, Ink,
                TextAnchor.MiddleLeft, font);
            var tle = titleText.gameObject.AddComponent<LayoutElement>();
            tle.flexibleWidth = 1f;
            tle.minWidth = 90f;

            // 范围提示：和别的行不一样 —— 它们的最小/最大值靠 ± 试出来，速度只有一个数，
            // 写清楚"能填多大"比让玩家撞墙好。上限从 GameSettings 读，改常量这里跟着变。
            var hint = MakeText(row.transform, "Range",
                GameSettings.SpeedMin.ToString("0.##") + " – " + GameSettings.SpeedMax.ToString("0.##") + " 倍",
                15, FontStyles.Normal, Muted, TextAnchor.MiddleRight, font);
            var hle = hint.gameObject.AddComponent<LayoutElement>();
            hle.minWidth = 112f;
            hle.preferredWidth = 112f;

            Size(MakeButton(row.transform, "Minus", "−", StepBg, Ink, 18, font), StepW, StepH);

            // 数值框：外框（Image）+ 里面的文字（TMP + 运行时挂 InputField），和别的行走同一条路
            var boxGo = MakeNode(row.transform, "ValueBox");
            var box = boxGo.AddComponent<Image>();
            box.sprite = HudUI.RoundedSprite;
            box.type = Image.Type.Sliced;
            box.color = ValueBg;
            box.raycastTarget = true;
            Size(boxGo, ValueW, 34f);

            var value = MakeText(boxGo.transform, "Value", "1.00", 17, FontStyles.Bold, ValueInk,
                TextAnchor.MiddleCenter, font);
            Stretch(value.rectTransform);
            value.rectTransform.offsetMin = new Vector2(7f, 0f);
            value.rectTransform.offsetMax = new Vector2(-7f, 0f);

            // 单位单独放，别塞进输入框：它是"倍的符号"，不是可编辑内容
            var unit = MakeText(row.transform, "Unit", "×", 17, FontStyles.Bold, Muted,
                TextAnchor.MiddleCenter, font);
            var ule = unit.gameObject.AddComponent<LayoutElement>();
            ule.minWidth = 18f;
            ule.preferredWidth = 18f;

            Size(MakeButton(row.transform, "Plus", "+", StepBg, Ink, 18, font), StepW, StepH);

            LiftLabel(FindDeep(row.transform, "Minus"), 3f);
            LiftLabel(FindDeep(row.transform, "Plus"), 3f);
        }

        /// <summary>把数值框里显示的字同步成当前倍速（改过的值同样变深橙，和别的行一致）。</summary>
        private void RefreshSpeed()
        {
            if (_speedText == null) return;

            string text = GameSettings.Speed.ToString("0.00");
            if (_speedInput != null)
            {
                if (!_speedInput.isFocused && _speedInput.text != text) _speedInput.text = text;
            }
            else if (_speedText.text != text)
            {
                _speedText.text = text;
            }

            bool dirty = Mathf.Abs(GameSettings.Speed - 1f) > 0.001f;
            _speedText.color = dirty ? ValueDirty : ValueInk;
        }

        private void StepSpeed(int direction)
        {
            GameSettings.SetSpeed(GameSettings.Speed + GameSettings.SpeedStep * direction);
            ApplySpeed();
        }

        /// <summary>速度是**立刻生效**的（不用重开一局），所以每次改完都要通知外面。</summary>
        private void ApplySpeed()
        {
            if (OnSpeedChanged != null) OnSpeedChanged(GameSettings.Speed);
            RefreshSpeed();
        }

        /// <summary>输入框提交：解析不了就还原显示，解析得了就夹到范围里并立刻生效。</summary>
        private void CommitSpeed(string s)
        {
            float v;
            if (!float.TryParse(s, System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                RefreshSpeed();
                return;
            }

            GameSettings.SetSpeed(v);
            ApplySpeed();
        }

        private static void BuildSection(Transform parent, string title, int[] ids, Font font)
        {
            var sec = MakeNode(parent, "Sec." + title);

            var v = sec.AddComponent<VerticalLayoutGroup>();
            v.spacing = 0f;
            v.childAlignment = TextAnchor.UpperLeft;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            // 小标题：一条竖色条 + 组名
            var head = MakeNode(sec.transform, "Head");
            var h = head.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 10, 0, 0);
            h.spacing = 8f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            Size(head, -1f, SectionHeadH);

            var bar = MakeNode(head.transform, "Accent");
            var barImg = bar.AddComponent<Image>();
            barImg.color = Accent;
            barImg.raycastTarget = false;
            Size(bar, 3f, 13f);

            var titleText = MakeText(head.transform, "Title", title, 13, FontStyles.Bold, SectionInk,
                TextAnchor.MiddleLeft, font);
            var tle = titleText.gameObject.AddComponent<LayoutElement>();
            tle.flexibleWidth = 1f;
            tle.minWidth = 60f;

            for (int i = 0; i < ids.Length; i++) BuildRow(sec.transform, ids[i], i % 2 == 1, font);
        }

        private static void BuildRow(Transform parent, int id, bool band, Font font)
        {
            var row = MakeNode(parent, RowPrefix + Tunables.Labels[id]);

            // 隔行底色：长列表里眼睛不会串行
            var bg = row.AddComponent<Image>();
            bg.color = band ? Band : Color.clear;
            bg.raycastTarget = false;

            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 10, 0, 0);
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            Size(row, -1f, RowH);

            var label = MakeText(row.transform, "Label", Tunables.Labels[id], 16, FontStyles.Normal, Ink,
                TextAnchor.MiddleLeft, font);
            var lle = label.gameObject.AddComponent<LayoutElement>();
            lle.flexibleWidth = 1f;
            lle.minWidth = 70f;

            // 上下限（2026-12-11 玩家要求"像游戏速度一样把上下限标清楚"）：
            // 11 号淡字，紧贴在名称右边。范围从 Tunables.Min/Max 生成，改数值表这里跟着变。
            var range = MakeText(row.transform, "Range", RangeText(id), 11, FontStyles.Normal, Muted,
                TextAnchor.MiddleRight, font);
            var rle = range.gameObject.AddComponent<LayoutElement>();
            rle.minWidth = RangeW;
            rle.preferredWidth = RangeW;

            // 步进器：[−] 数值框 [+]，和网上那张"number stepper"的排布一致。
            // 旧版数值是**裸文本**，点进去只有一根光标，玩家根本看不出这里能打字（截图反馈）。
            Size(MakeButton(row.transform, "Minus", "−", StepBg, Ink, 18, font), StepW, StepH);

            // 数值框：外框（Image）+ 里面的文字（TMP + 运行时挂 InputField）。
            // 不能把 Image 直接加到文字那个物体上 —— 一个物体只允许一个 Graphic，
            // AddComponent<Image> 会返回 null（第一次生成 Prefab 就是这么炸的）。
            var boxGo = MakeNode(row.transform, "ValueBox");
            var box = boxGo.AddComponent<Image>();
            box.sprite = HudUI.RoundedSprite;
            box.type = Image.Type.Sliced;
            box.color = ValueBg;
            box.raycastTarget = true;       // 要能点进来打字
            Size(boxGo, ValueW, 30f);

            var value = MakeText(boxGo.transform, "Value", "0", 16, FontStyles.Bold, ValueInk,
                TextAnchor.MiddleCenter, font);
            Stretch(value.rectTransform);
            // 左右各留 7 px：数字贴边看起来像被裁掉
            value.rectTransform.offsetMin = new Vector2(7f, 0f);
            value.rectTransform.offsetMax = new Vector2(-7f, 0f);

            Size(MakeButton(row.transform, "Plus", "+", StepBg, Ink, 18, font), StepW, StepH);

            // 字形基线偏下：+ / - 在 26 px 高的圆角块里看着往下沉，往上抬 3px 才对中
            LiftLabel(FindDeep(row.transform, "Minus"), 3f);
            LiftLabel(FindDeep(row.transform, "Plus"), 3f);
        }

        /// <summary>
        /// "0–500000" 这种范围串。整数不带小数、浮点最多两位 —— 行里只有 74 px，不能太长。
        /// </summary>
        private static string RangeText(int id)
        {
            bool isInt = Tunables.IsInt[id];
            string lo = isInt ? Mathf.RoundToInt(Tunables.Min[id]).ToString() : Tunables.Min[id].ToString("0.##");
            string hi = isInt ? Mathf.RoundToInt(Tunables.Max[id]).ToString() : Tunables.Max[id].ToString("0.##");
            return lo + "–" + hi;
        }

        /// <summary>把按钮里的文字整体上移一点（修正字体基线造成的视觉偏下）。</summary>
        private static void LiftLabel(Transform button, float dy)
        {
            if (button == null) return;
            var t = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (t == null) return;

            var rt = t.rectTransform;
            rt.offsetMin = new Vector2(rt.offsetMin.x, rt.offsetMin.y + dy);
            rt.offsetMax = new Vector2(rt.offsetMax.x, rt.offsetMax.y + dy);
        }

        // ==================== 绑行为 ====================

        /// <summary>把回调、字体、数值引用接到搭好的层级上。**唯一**该写行为的地方。</summary>
        private void Bind()
        {
            if (_bound || _root == null) return;
            _bound = true;

            // 遮罩 / 标题 × / 关闭：都是"关掉面板"
            WireButton(Find(_root.transform, "Dim"), () => SetOpen(false));
            WireButton(Find(_root.transform, WindowName, "Header", "Close"), () => SetOpen(false));
            WireButton(Find(_root.transform, WindowName, "Footer", "CloseAll"), () => SetOpen(false));
            var pageBaseTable = FindDeep(_root.transform, "Page.BaseTable");
            var pageUnitTable = FindDeep(_root.transform, "Page.UnitTable");
            var pageBuildingTable = FindDeep(_root.transform, "Page.BuildingTable");
            var pageUpTable = FindDeep(_root.transform, "Page.UpTable");
            var pageOtherTable = FindDeep(_root.transform, "Page.OtherTable");
            _pageBaseTable = pageBaseTable != null ? pageBaseTable.gameObject : null;
            _pageUnitTable = pageUnitTable != null ? pageUnitTable.gameObject : null;
            _pageBuildingTable = pageBuildingTable != null ? pageBuildingTable.gameObject : null;
            _pageUpTable = pageUpTable != null ? pageUpTable.gameObject : null;
            _pageOtherTable = pageOtherTable != null ? pageOtherTable.gameObject : null;
            var baseTableTab = FindDeep(_root.transform, "Tab.BaseTable");
            var unitTableTab = FindDeep(_root.transform, "Tab.UnitTable");
            var buildingTableTab = FindDeep(_root.transform, "Tab.BuildingTable");
            var upTableTab = FindDeep(_root.transform, "Tab.UpTable");
            var otherTableTab = FindDeep(_root.transform, "Tab.OtherTable");
            _pageBaseTableTab = baseTableTab != null ? baseTableTab.GetComponent<Image>() : null;
            _pageUnitTableTab = unitTableTab != null ? unitTableTab.GetComponent<Image>() : null;
            _pageBuildingTableTab = buildingTableTab != null ? buildingTableTab.GetComponent<Image>() : null;
            _pageUpTableTab = upTableTab != null ? upTableTab.GetComponent<Image>() : null;
            _pageOtherTableTab = otherTableTab != null ? otherTableTab.GetComponent<Image>() : null;
            WireButton(baseTableTab, () => ShowPage(0));
            WireButton(unitTableTab, () => ShowPage(1));
            WireButton(buildingTableTab, () => ShowPage(2));
            WireButton(upTableTab, () => ShowPage(3));
            WireButton(otherTableTab, () => ShowPage(4));

            WireButton(Find(_root.transform, WindowName, "Footer", "Reset"), () =>
            {
                // 界面性能上限已经归设置页管：F4 的“恢复默认”不要顺手把玩家在设置里改的上限抹掉。
                float capBarracks = Tunables.Value[Tunables.IdBarracksListCap];
                float capRings = Tunables.Value[Tunables.IdSelectionRingCap];
                Tunables.ResetToDefaults();
                Tunables.Value[Tunables.IdBarracksListCap] = capBarracks;
                Tunables.Value[Tunables.IdSelectionRingCap] = capRings;
                Tunables.Save();
                Tunables.Apply();
                // 2026-12-13：倍速不是 Tunables 的 36 项之一（它是 GameSettings.Speed），
                // 上一版点"恢复默认"不会把它拉回 ×1。这里一起重置并通知运行时。
                GameSettings.Speed = 1f;
                if (OnSpeedChanged != null) OnSpeedChanged(1f);
                RefreshAll();
                RefreshSpeed();
            });

            WireButton(Find(_root.transform, WindowName, "Footer", "Apply"), () =>
            {
                Tunables.Save();
                Tunables.Apply();
                if (OnApplyRestart != null) OnApplyRestart();
                SetOpen(false);
            });

            // 20 行：数值引用 + 两个加减按钮
            for (int i = 0; i < Tunables.Count; i++)
            {
                int id = i;   // 闭包捕获，别直接用循环变量

                // 行在 Window/Body/Col/Sec 下面，不是根的直接子物体 → 必须递归找
                var row = FindDeep(_root.transform, RowPrefix + Tunables.Labels[id]);
                if (row == null) continue;

                // 数值现在是 Row/ValueBox/Value 的第三层，必须递归找（直接找子物体只会拿到 ValueBox）
                var value = FindDeep(row, "Value");
                _valueTexts[id] = value != null ? value.GetComponent<TextMeshProUGUI>() : null;

                // 数值框可以直接输入（玩家要求的）：点一下就能打字，回车/失焦生效。
                // 用的是 TMP_InputField 直接复用现成的 Value 文本当编辑区，不再套一层子物体。
                if (value != null)
                {
                    var text = value.GetComponent<TextMeshProUGUI>();
                    var box = value.parent != null ? value.parent.GetComponent<Image>() : null;
                    var input = MakeNumberInput(text, box);
                    if (input != null)
                    {
                        input.onEndEdit.AddListener(s => CommitTyped(id, s));
                        _valueInputs[id] = input;
                        input.text = Tunables.Format(id);   // TMP_InputField 加进来会把文本清空，立刻填回去
                    }
                }

                WireButton(Find(row, "Minus"), () => Step(id, -1));
                WireButton(Find(row, "Plus"), () => Step(id, +1));
            }

            // 表格页的数值格：同样能直接输入，和左侧行共用同一个 Tunables[id]。
            for (int i = 0; i < Tunables.Count; i++)
            {
                int id = i;
                var cell = FindDeep(_root.transform, "Cell." + id);
                if (cell == null) continue;
                var value = FindDeep(cell, "Value");
                if (value == null) continue;
                var text = value.GetComponent<TextMeshProUGUI>();
                var box = cell.GetComponent<Image>();
                _cellBoxes[id] = box;
                var rowImg = cell.parent != null ? cell.parent.GetComponent<Image>() : null;
                _cellRows[id] = rowImg;
                SetBoxBase(box, _cellRows[id] != null && _cellRows[id].color.g < 0.5f);
                var input = MakeNumberInput(text, box);
                if (input == null) continue;
                _tableTexts[id] = text;
                _tableInputs[id] = input;
                input.onEndEdit.AddListener(s => CommitTyped(id, s));
                input.text = Tunables.Format(id);
            }

            // 游戏速度那一行：交互和其它参数**完全一样**，只是写的是 GameSettings 而不是 SimTuning。
            var speedRow = FindDeep(_root.transform, "SpeedRow");
            if (speedRow != null)
            {
                var value = FindDeep(speedRow, "Value");
                _speedText = value != null ? value.GetComponent<TextMeshProUGUI>() : null;
                _speedBox = value != null && value.parent != null ? value.parent.GetComponent<Image>() : null;

                _speedInput = MakeNumberInput(_speedText, _speedBox, false);
                if (_speedInput != null)
                {
                    _speedInput.onEndEdit.AddListener(CommitSpeed);
                    _speedInput.text = GameSettings.Speed.ToString("0.00");
                }

                WireButton(Find(speedRow, "Minus"), () => StepSpeed(-1));
                WireButton(Find(speedRow, "Plus"), () => StepSpeed(+1));
                RefreshSpeed();
            }

            ShowPage(0);
        }

        /// <summary>参数分页（基础 / 单位 / 建筑 / 升级 / 其它）；同一时间只激活一页，窗体轮廓固定。</summary>
        public void ShowPage(int page)
        {
            page = Mathf.Clamp(page, 0, 4);
            if (_pageBaseTable != null) _pageBaseTable.SetActive(page == 0);
            if (_pageUnitTable != null) _pageUnitTable.SetActive(page == 1);
            if (_pageBuildingTable != null) _pageBuildingTable.SetActive(page == 2);
            if (_pageUpTable != null) _pageUpTable.SetActive(page == 3);
            if (_pageOtherTable != null) _pageOtherTable.SetActive(page == 4);
            SetTabActive(_pageBaseTableTab, page == 0);
            SetTabActive(_pageUnitTableTab, page == 1);
            SetTabActive(_pageBuildingTableTab, page == 2);
            SetTabActive(_pageUpTableTab, page == 3);
            SetTabActive(_pageOtherTableTab, page == 4);
            if (_root != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)_root.transform);
                Canvas.ForceUpdateCanvases();
            }
        }

        private static void SetTabActive(Image tab, bool active)
        {
            if (tab == null) return;
            tab.color = active ? TabActive : StepBg;
            var text = tab.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) text.fontStyle = active ? FontStyles.Bold : FontStyles.Normal;
        }

        /// <summary>
        /// 把一个数值文本变成"能打字的输入框"。所有参数行和游戏速度行走的都是这一段，
        /// 体验才会一致：只收数字/小数点、聚焦时框变亮、回车或失焦提交。
        /// </summary>
        private TMP_InputField MakeNumberInput(TextMeshProUGUI text, Image box, bool usePaperBase = true)
        {
            if (text == null) return null;
            text.raycastTarget = true;

            var input = text.gameObject.GetComponent<TMP_InputField>();
            if (input == null) input = text.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = text.rectTransform;
            input.textComponent = text;
            input.fontAsset = UiFont.Asset;
            input.pointSize = 16;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = 8;
            // 只让输入数字/小数点：非法字符根本敲不进去，比"提交后再还原"体验好
            input.characterValidation = TMP_InputField.CharacterValidation.Decimal;
            input.caretWidth = 2;
            input.customCaretColor = true;
            UiTheme.StyleInput(input);

            // 聚焦时数值框亮起来：这是"现在可以打字"的唯一直观提示
            if (box != null)
            {
                Color baseColor = box.color;
                Color focusColor = Color.Lerp(baseColor, ValueFocusBg, 0.42f);
                input.onSelect.AddListener(_ => box.color = focusColor);
                input.onDeselect.AddListener(_ => box.color = baseColor);
            }

            return input;
        }

        /// <summary>输入框提交：解析不了就还原显示，解析得了就夹到范围内并立刻生效。</summary>
        private void CommitTyped(int id, string s)
        {
            float v;
            if (!float.TryParse(s, System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                RefreshOne(id);
                return;
            }

            Tunables.Value[id] = Mathf.Clamp(v, Tunables.Min[id], Tunables.Max[id]);
            Tunables.Apply();
            Tunables.Save();      // 玩家很可能直接点 × 关掉；不能只在"应用并重开"时才落盘
            RefreshOne(id);
        }

        private static void WireButton(Transform t, Action onClick)
        {
            if (t == null) return;
            var b = t.GetComponent<Button>();
            if (b == null || onClick == null) return;
            b.onClick.AddListener(() => onClick());
        }

        private static void ApplyFont(Transform root, Font font)
        {
            if (font == null) return;
            var texts = root.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++) texts[i].font = UiFont.Asset;
        }

        // ==================== 交互 ====================

        public void SetOpen(bool open)
        {
            _open = open;
            if (_root == null) return;

            if (open)
            {
                _root.transform.SetAsLastSibling();   // 压在所有 HUD 之上（小地图、警报是后来建的）
                RefreshAll();
                ShowPage(0);                          // 默认打开第一页“基础”，与页签顺序一致
            }

            if (_root.activeSelf != open) _root.SetActive(open);
            if (!open) Tunables.Save();   // 关闭即保存；步进/输入两条路径也各自保存
            else if (_touchView != null) _touchView.OnPanelShown();
        }

        public void Toggle() { SetOpen(!_open); }

        /// <summary>Android 返回键（Esc）关面板；输入框聚焦时先不收面板，交给输入框自己处理。</summary>
        private void Update()
        {
            if (!_open) return;
            if (!Input.GetKeyDown(KeyCode.Escape)) return;
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es != null)
            {
                var go = es.currentSelectedGameObject;
                var field = go != null ? go.GetComponent<TMP_InputField>() : null;
                if (field != null && field.isFocused) { field.DeactivateInputField(); return; }
            }
            SetOpen(false);
        }

        private void Step(int id, int direction)
        {
            Tunables.Add(id, direction);
            Tunables.Apply();
            Tunables.Save();
            RefreshOne(id);
        }

        private void RefreshAll()
        {
            for (int i = 0; i < _valueTexts.Length; i++) RefreshOne(i);
            RefreshSpeed();
        }

        private void RefreshOne(int id)
        {
            var rowText = _valueTexts[id];
            var tableText = _tableTexts[id];
            if (rowText == null && tableText == null) return;
            string text = Tunables.Format(id);
            RefreshText(rowText, _valueInputs[id], text);
            RefreshText(tableText, _tableInputs[id], text);
            bool dirty = Mathf.Abs(Tunables.Value[id] - Tunables.Default[id]) > 0.0005f;
            if (rowText != null) rowText.color = dirty ? ValueDirty : ValueInk;
            if (tableText != null) tableText.color = dirty ? ValueDirty : ValueInk;
        }

        private static void RefreshText(TextMeshProUGUI text, TMP_InputField input, string value)
        {
            if (text == null) return;
            // 正在输入的那一格不要覆盖，否则光标会跳
            if (input != null)
            {
                if (!input.isFocused && input.text != value) input.text = value;
            }
            else if (text.text != value)
            {
                text.text = value;
            }
        }

        // ==================== 小工具 ====================

        /// <summary>按名字逐级找**直接**子物体（路径写清楚更好读）。</summary>
        private static Transform Find(Transform root, params string[] path)
        {
            var t = root;
            for (int i = 0; i < path.Length && t != null; i++)
            {
                Transform next = null;
                for (int k = 0; k < t.childCount; k++)
                {
                    if (t.GetChild(k).name != path[i]) continue;
                    next = t.GetChild(k);
                    break;
                }
                t = next;
            }
            return t;
        }

        /// <summary>整棵树里按名字找第一个（行藏在 4 层容器下面，只能递归）。</summary>
        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var hit = FindDeep(root.GetChild(i), name);
                if (hit != null) return hit;
            }
            return null;
        }

        private static GameObject MakeNode(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        /// <summary>给容器定死尺寸（交给父级 LayoutGroup 用）。w 或 h &lt; 0 表示这一维不指定。</summary>
        private static LayoutElement Size(GameObject go, float w, float h)
        {
            var le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.preferredWidth = w;
            le.preferredHeight = h;
            le.minWidth = w;
            le.minHeight = h;
            le.flexibleWidth = 0f;
            le.flexibleHeight = 0f;
            return le;
        }

        private static void MakeGap(Transform parent, string name, float height)
        {
            var go = MakeNode(parent, name);
            Size(go, -1f, height);
        }

        private static TextMeshProUGUI MakeText(Transform parent, string name, string text, int size, FontStyles style,
                                     Color color, TextAnchor anchor, Font font)
        {
            var go = MakeNode(parent, name);

            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.fontStyle = style;
            t.text = text;
            t.color = color;
            t.alignment = UiFont.Align(anchor);
            t.richText = true;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            return t;
        }

        private static GameObject MakeButton(Transform parent, string name, string label, Color bg, Color ink,
                                             int fontSize, Font font)
        {
            var go = MakeNode(parent, name);

            var img = go.AddComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = bg;
            img.raycastTarget = true;   // 按钮必须能被射线命中

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);

            var t = MakeText(go.transform, "Label", label, fontSize, FontStyles.Bold, ink,
                TextAnchor.MiddleCenter, font);
            Stretch(t.rectTransform);
            return go;
        }
    }
}
