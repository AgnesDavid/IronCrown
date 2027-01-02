using System.Collections.Generic;
using System.IO;
using System.Text;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 「规则与数据」页（2026-12-12 玩家要求；2026-12-13 改成**真表格**）。
    ///
    /// 为什么不用一个大 TMP 文本假装表格：TMP 没有表格控件，`<mspace>` 在楷体动态字体上
    /// 要么叠字（0.52em）、要么对不齐。现在单位/建筑用真正的 UI 行：每行一个 RectTransform，
    /// 列宽固定，文字左对齐——NaN 对齐问题、也不会叠字。
    /// 数字仍然全部从 `Defs` / `SimTuning` 现算，不手抄。
    /// </summary>
    public static class RulesPage
    {
        private static GameObject _root;
        private static RectTransform _content;
        private static ScrollRect _scroll;
        private const float Width = 1040f;
        // 触摸模式（0.323）：面板宽 1060（配 TouchPanelView 1.5 倍正好铺满 1600 宽）、内容 1000；
        // 字号/行高比桌面大，正文自动换行，整页由 TouchPanelView 纵向滚动 + 右上「返回」。
        private static RectTransform _panelRt;
        private static TouchPanelView _touchView;
        private static bool _touchBuilt;
        private static float _width = Width;
        private static int _proseFont = UiTheme.FontBody;
        private static int _cellFont = UiTheme.FontCaption;
        private static float _rowH = 26f;
        private static float _headerRowH = 30f;
        private static float _lineSpacing = 8f;
        private static float _tableGap = 16f;
        // 980 宽 × 1.5（120% 界面）≈ 1470 参考单位；在 2400 宽、左右各 80px 挖孔的安全区（≈1493）里也放得下。
        private const float TouchPanelW = 980f;
        private const float TouchContentW = 920f;
        private const float TouchHeaderH = 122f;
        private const float TouchRowH = 38f;
        private const float TouchHeaderRowH = 42f;
        private const int TouchCellFont = 19;
        private const int TouchProseFont = 21;

        public static bool Show(Transform parent)
        {
            if (_root == null || _touchBuilt != DeviceInput.IsTouch)
            {
                Reset();
                Build(parent);
            }
            if (_root == null)
            {
                Debug.LogError("[规则页] 建不出来（父级 " + (parent != null ? parent.name : "<null>") + "）");
                return false;
            }

            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
            Refresh();
            UiFont.RefreshAll();   // 规则页是按需新建的：按当前正文字体开关重刷一次标题/正文
            if (_touchView != null) _touchView.OnPanelShown();
            Debug.Log("[规则页] 打开（父级 " + parent.name + "）");
            return true;
        }

        public static void Hide()
        {
            if (_root != null) _root.SetActive(false);
        }

        /// <summary>自检用。</summary>
        public static GameObject Root { get { return _root; } }

        /// <summary>切回桌面/触摸模式或自检清场用：销毁当前页面并清空静态引用。</summary>
        public static void Reset()
        {
            if (_root != null)
            {
                if (Application.isPlaying) Object.Destroy(_root);
                else Object.DestroyImmediate(_root);
            }
            _root = null;
            _content = null;
            _scroll = null;
            _panelRt = null;
            _touchView = null;
            _touchBuilt = false;
        }

        private static void Build(Transform parent)
        {
            if (DeviceInput.IsTouch)
            {
                BuildTouch(parent);
                return;
            }
            _touchBuilt = false;
            _width = Width;
            _proseFont = UiTheme.FontBody;
            _cellFont = UiTheme.FontCaption;
            _rowH = 26f;
            _headerRowH = 30f;
            _lineSpacing = 8f;
            _tableGap = 16f;

            // 不建嵌套 Canvas：直接挂在设置面板的 Canvas 里，靠 SetAsLastSibling 保证在最上面
            var canvasGo = new GameObject("RulesPage", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);

            var root = canvasGo.GetComponent<RectTransform>();
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;

            var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            dim.transform.SetParent(root, false);
            var drt = dim.GetComponent<RectTransform>();
            drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one;
            drt.offsetMin = Vector2.zero; drt.offsetMax = Vector2.zero;
            var dimImg = dim.GetComponent<Image>();
            dimImg.color = UiTheme.WindowScrim;
            dimImg.raycastTarget = true;

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(1160f, 820f);

            var pimg = panel.GetComponent<Image>();
            UiTheme.Card(pimg, 0.99f);
            pimg.raycastTarget = true;
            var pshadow = panel.AddComponent<Shadow>();
            UiTheme.StylePanelShadow(pshadow, -8f);

            MakeText(panel.transform, "规则与数据", UiTheme.FontTitle, new Vector2(0f, 370f),
                new Vector2(600f, 44f), true).color = UiTheme.Heading;
            MakeText(panel.transform,
                "数值直接来自代码里的 Defs / SimTuning（参数面板改过的值也会体现在这里）。",
                UiTheme.FontSection, new Vector2(0f, 336f), new Vector2(Width, 26f), false).color = UiTheme.Subheading;

            var headRule = new GameObject("HeadRule", typeof(RectTransform), typeof(Image));
            headRule.transform.SetParent(panel.transform, false);
            var hrRt = headRule.GetComponent<RectTransform>();
            hrRt.anchorMin = new Vector2(0.5f, 0.5f);
            hrRt.anchorMax = new Vector2(0.5f, 0.5f);
            hrRt.pivot = new Vector2(0.5f, 0.5f);
            hrRt.anchoredPosition = new Vector2(0f, 314f);
            hrRt.sizeDelta = new Vector2(Width, 1f);
            var hrImg = headRule.GetComponent<Image>();
            hrImg.color = UiTheme.Divider;
            hrImg.raycastTarget = false;

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            viewport.transform.SetParent(panel.transform, false);
            var vImg = viewport.GetComponent<Image>();
            vImg.color = Color.clear;
            vImg.raycastTarget = true;

            var vrt = viewport.GetComponent<RectTransform>();
            vrt.anchorMin = new Vector2(0.5f, 0.5f);
            vrt.anchorMax = new Vector2(0.5f, 0.5f);
            vrt.pivot = new Vector2(0.5f, 0.5f);
            vrt.sizeDelta = new Vector2(1080f, 580f);
            vrt.anchoredPosition = new Vector2(0f, -6f);

            var scroll = viewport.AddComponent<ScrollRect>();
            scroll.viewport = vrt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 56f;
            _scroll = scroll;

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewport.transform, false);
            _content = contentGo.GetComponent<RectTransform>();
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0f, 1f);
            _content.offsetMin = Vector2.zero;
            _content.offsetMax = Vector2.zero;
            scroll.content = _content;

            // 玩家 2026-12-15：「在那一页右边加上一个滚轮之类的进度条一样的那种」。
            // 只在 ScrollRect 上挂内容不够 —— 右边必须有一条看得见的轨道和手柄，
            // 否则玩家不知道这页有多长、现在滚到了哪里。手柄颜色用强调色，轨道用压深的纸。
            var barGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            barGo.transform.SetParent(panel.transform, false);
            var barRt = barGo.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0.5f, 0.5f);
            barRt.anchorMax = new Vector2(0.5f, 0.5f);
            barRt.pivot = new Vector2(0.5f, 0.5f);
            barRt.anchoredPosition = new Vector2(548f, -6f);
            barRt.sizeDelta = new Vector2(14f, 580f);
            var track = barGo.GetComponent<Image>();
            track.sprite = HudUI.RoundedSprite;
            track.type = Image.Type.Sliced;
            track.color = UiTheme.ScrollTrack;
            track.raycastTarget = true;

            var slide = new GameObject("Sliding Area", typeof(RectTransform));
            slide.transform.SetParent(barGo.transform, false);
            var slideRt = slide.GetComponent<RectTransform>();
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(2f, 2f);
            slideRt.offsetMax = new Vector2(-2f, -2f);

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(slide.transform, false);
            var handleRt = handle.GetComponent<RectTransform>();
            handleRt.anchorMin = new Vector2(0f, 0f);
            handleRt.anchorMax = new Vector2(1f, 0.25f);
            handleRt.offsetMin = Vector2.zero;
            handleRt.offsetMax = Vector2.zero;
            var handleImg = handle.GetComponent<Image>();
            handleImg.sprite = HudUI.RoundedSprite;
            handleImg.type = Image.Type.Sliced;
            handleImg.color = UiTheme.ScrollHandle;

            var bar = barGo.GetComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = handleRt;
            bar.targetGraphic = handleImg;
            bar.value = 1f;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            scroll.verticalScrollbarSpacing = 8f;

            MakeButton(panel.transform, "关  闭", new Vector2(0f, -372f), new Vector2(200f, 46f), Hide);

            _root = canvasGo;
            canvasGo.SetActive(false);
        }

        /// <summary>
        /// 0.323 手机规则页：面板 1060 宽（1.5 倍后≈铺满 1600 参考宽），内容直接排在面板里；
        /// 外层用 TouchPanelView 提供纵向滚动、安全区、右上「返回」。桌面路径保持不变。
        /// </summary>
        private static void BuildTouch(Transform parent)
        {
            _touchBuilt = true;
            _width = TouchContentW;
            _proseFont = TouchProseFont;
            _cellFont = TouchCellFont;
            _rowH = TouchRowH;
            _headerRowH = TouchHeaderRowH;
            _lineSpacing = 10f;
            _tableGap = 20f;

            var canvasGo = new GameObject("RulesPage", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);
            var root = canvasGo.GetComponent<RectTransform>();
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;

            var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            dim.transform.SetParent(root, false);
            var drt = dim.GetComponent<RectTransform>();
            drt.anchorMin = Vector2.zero;
            drt.anchorMax = Vector2.one;
            drt.offsetMin = Vector2.zero;
            drt.offsetMax = Vector2.zero;
            var dimImg = dim.GetComponent<Image>();
            dimImg.color = UiTheme.WindowScrim;
            dimImg.raycastTarget = true;

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);
            var prt = panel.GetComponent<RectTransform>();
            _panelRt = prt;
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(TouchPanelW, 800f);

            var pimg = panel.GetComponent<Image>();
            UiTheme.Card(pimg, 0.99f);
            pimg.raycastTarget = true;
            var pshadow = panel.AddComponent<Shadow>();
            UiTheme.StylePanelShadow(pshadow, -8f);

            MakeTopText(panel.transform, "规则与数据", UiTheme.FontTitle,
                new Vector2(30f, -24f), new Vector2(900f, 46f), true).color = UiTheme.Heading;
            MakeTopText(panel.transform,
                "数值直接来自代码里的 Defs / SimTuning（参数面板改过的值也会体现在这里）。",
                UiTheme.FontSection, new Vector2(30f, -72f), new Vector2(910f, 30f), false).color = UiTheme.Subheading;

            var rule = new GameObject("HeadRule", typeof(RectTransform), typeof(Image));
            rule.transform.SetParent(panel.transform, false);
            var rrt = rule.GetComponent<RectTransform>();
            rrt.anchorMin = new Vector2(0f, 1f);
            rrt.anchorMax = new Vector2(0f, 1f);
            rrt.pivot = new Vector2(0f, 1f);
            rrt.anchoredPosition = new Vector2(30f, -108f);
            rrt.sizeDelta = new Vector2(TouchContentW, 1f);
            var rimg = rule.GetComponent<Image>();
            rimg.color = UiTheme.Divider;
            rimg.raycastTarget = false;

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(panel.transform, false);
            _content = contentGo.GetComponent<RectTransform>();
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(0f, 1f);
            _content.pivot = new Vector2(0f, 1f);
            _content.anchoredPosition = new Vector2(30f, -TouchHeaderH);
            _content.sizeDelta = new Vector2(TouchContentW, 100f);

            _root = canvasGo;
            _touchView = TouchPanelView.Wrap(root, prt, TouchPanelView.RulesZoom, Hide, "返回", true);
            canvasGo.SetActive(false);
        }

        private static TextMeshProUGUI MakeTopText(Transform parent, string content, int size, Vector2 pos,
                                                   Vector2 sizeDelta, bool bold)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.text = content;
            t.alignment = TextAlignmentOptions.TopLeft;
            t.color = UiTheme.Ink;
            t.richText = true;
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            if (bold) t.fontStyle = FontStyles.Bold;
            return t;
        }

        private static void Refresh()
        {
            if (_content == null) return;

            for (int i = _content.childCount - 1; i >= 0; i--)
                Object.Destroy(_content.GetChild(i).gameObject);

            float y = 0f;

            y = AddProse(y, ProseA());
            y = AddTable(y, "二、单位",
                new[] { "名称", "血", "攻", "甲", "射程", "速度", "人口", "价格", "秒" },
                new[] { 100, 80, 70, 70, 90, 90, 80, 260, 60 },
                UnitRows());
            y = AddTable(y, "三、建筑",
                new[] { "名称", "血", "体积", "木", "石", "秒", "功能" },
                new[] { 100, 100, 80, 80, 80, 80, 520 },
                BuildingRows());
            y = AddProse(y, ProseB());
            y = AddProse(y, ProseHotkeys());
            y = AddProse(y, ProseTouch());
            y = AddProse(y, ProseStorage());

            float contentH = Mathf.Max(_touchBuilt ? 200f : 580f, y + 24f);
            _content.sizeDelta = new Vector2(_touchBuilt ? _width : 0f, contentH);
            if (_touchBuilt)
            {
                // 面板高度 = 页头 + 内容 + 底部留白；外层 TouchPanelView 的 Content 跟着同步。
                if (_panelRt != null)
                    _panelRt.sizeDelta = new Vector2(TouchPanelW, TouchHeaderH + contentH + 28f);
                if (_touchView != null) _touchView.RefreshLayout();
                return;
            }
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;
        }

        // ---------------- 文本段 ----------------

        private static string ProseA()
        {
            var sb = new StringBuilder(1024);
            sb.Append("<b>一、资源与上限</b>\n");
            sb.Append("  初始（我方）：金 ").Append(SimTuning.StartGold).Append(" / 木 ").Append(SimTuning.StartWood)
              .Append(" / 食 ").Append(SimTuning.StartFood).Append(" / 石 ").Append(SimTuning.StartStone).Append('\n');
            sb.Append("  单种资源上限 ").Append(Defs.BaseResourceCap)
              .Append("（每座仓库 +").Append(Defs.WarehouseCapBonus).Append("）\n");
            sb.Append("  采集（每秒）：金 ").Append(SimTuning.GatherRate[0].ToString("0.0"))
              .Append("　木 ").Append(SimTuning.GatherRate[1].ToString("0.0"))
              .Append("　石 ").Append(SimTuning.GatherRate[2].ToString("0.0"))
              .Append("；一个矿点最多 ").Append(Defs.NodeGatherSlots).Append(" 个农民全额采集\n");
            sb.Append("  农场：每座 ").Append(Defs.FarmWorkerSlots).Append(" 个全额工位，每人 ")
              .Append(SimTuning.FarmFoodRate.ToString("0.0")).Append(" 食/秒；空农场不产粮\n");
            sb.Append("  仓库光环：").Append(Defs.WarehouseBonusRadius.ToString("0")).Append(" 米内采集 +")
              .Append((Defs.WarehouseGatherBonus * 100f).ToString("0")).Append("%\n");
            sb.Append("  市场：100 食或 100 木 → 40 金（桌面命令条 / 手机命令卡「卖粮」「卖木」）\n");
            sb.Append("  空闲农民自动采集（设置→性能→规则/自动化，默认开）：每 0.25 秒领走一个 Idle 农民，")
              .Append("按金/木/石=4:3:1 补到最缺人的矿点；比例在 F4→基础→自动采集比例（0=不去该类，全 0=不自动采集）。\n");
            sb.Append("  自动采集不会覆盖已有的采集/建造/移动命令；农场打工仍需手动指派。\n");
            return sb.ToString();
        }

        private static string ProseB()
        {
            var sb = new StringBuilder(1024);
            sb.Append("<b>四、兵种克制</b>（伤害倍率，>1 表示克制）\n");
            for (int a = 1; a < 5; a++)
            {
                sb.Append("  ").Append(Defs.Unit((UnitType)a).Name).Append(" 打：");
                for (int b = 1; b < 5; b++)
                {
                    float k = Defs.Counter((UnitType)a, (UnitType)b);
                    if (Mathf.Abs(k - 1f) < 0.01f) continue;
                    sb.Append(Defs.Unit((UnitType)b).Name).Append(" ×").Append(k.ToString("0.00")).Append("　");
                }
                sb.Append('\n');
            }

            sb.Append("\n<b>五、升级</b>\n");
            sb.Append("  单位（按兵种，一次性买断，全场同类型立即生效）：每级 +")
              .Append((SimTuning.UnitAttackPerLevel * 100f).ToString("0")).Append("% 攻击、+")
              .Append((SimTuning.UnitHpPerLevel * 100f).ToString("0")).Append("% 生命、+")
              .Append(SimTuning.UnitArmorPerLevel).Append(" 护甲；最多 Lv").Append(Defs.MaxUnitLevel + 1)
              .Append("；价格 ").Append(Defs.UnitUpgradeGold(0)).Append(" / ")
              .Append(Defs.UnitUpgradeGold(1)).Append(" 金\n");
            sb.Append("  建筑（按类型，统一升级）：每级 +")
              .Append((SimTuning.BuildingHpPerLevel * 100f).ToString("0"))
              .Append("% 生命，产能 +").Append((SimTuning.FarmFoodPerLevel * 100f).ToString("0"))
              .Append("%/级、训练 -").Append((SimTuning.BuildingTrainSpeedPerLevel * 100f).ToString("0"))
              .Append("%/级；主城 +").Append(SimTuning.CastlePopPerLevel)
              .Append(" 人口、房屋 +").Append(SimTuning.OtherPopPerLevel).Append("；最多 Lv")
              .Append(Defs.MaxBuildingLevel).Append('\n');
            sb.Append("  升级费只付一次，不乘同类座数；现有同类（含施工中）和以后新建同类都按已解锁等级\n");

            sb.Append("\n<b>六、对局规则</b>\n");
            sb.Append("  胜利：拆掉对方全部主城；队伍对战按联盟结算\n");
            sb.Append("  和平期：").Append(SimTuning.PeaceMinutes.ToString("0.#"))
              .Append(" 分钟（参数面板可调，期间任何单位都掉不了血）\n");
            sb.Append("  迷雾：未探索区域不可见；小地图只显示已探索地形\n");
            sb.Append("  自动列阵（设置→对局，默认开）：≥3 人编队按横队分配阵位，远程兵优先后排；关掉后集体冲向目标点\n");
            sb.Append("  治疗方式（设置→对局，默认主城光环）：关闭 / 主城光环 / 花资源\n");
            sb.Append("  资源再生（设置→对局）：关 / 慢 / 标准（默认） / 快；建筑自修（默认关）：只修己方已完工建筑\n");
            sb.Append("  保存回放（设置→对局，默认开）：关闭后打完不写 .icr；回放列表在启动页「回放」\n");
            sb.Append("  画面：小兵 极简/精细（默认）/高清；建筑 纯方块（默认）/写实模型+垛口/高清；")
              .Append("地形 贴图（默认）/贴图+青草/纯色/团结 Terrain 山体\n");
            sb.Append("  阴影、高清保护（900/1800/关闭）、自动画质、小地图旋转、血条文字、标签避让、正文字体、结算战报都在「设置」里\n");
            sb.Append("  远程风筝：").Append(GameSettings.KiteModeNames[Mathf.Clamp(GameSettings.KiteMode, 0, 2)])
              .Append("（默认仅 AI 弓兵被近战贴脸时自动后撤；设置→显示与系统）\n");
            sb.Append("  性能档：").Append(PerformanceProfile.Names[Mathf.Clamp(GameSettings.ProfileIndex, 0, PerformanceProfile.Names.Length - 1)])
              .Append("；AI 思考间隔 ").Append(SimTuning.AiThinkInterval.ToString("0.##"))
              .Append(" 秒（设置→性能；性能模式默认关，关闭时 AI 固定 0.5 秒思考）\n");
            sb.Append("  AI 难度（采集到手量倍率）：简单 ×").Append(GameSettings.AiIncomeScale[0].ToString("0.00"))
              .Append(" / 普通 ×").Append(GameSettings.AiIncomeScale[1].ToString("0.00"))
              .Append(" / 困难 ×").Append(GameSettings.AiIncomeScale[2].ToString("0.00")).Append('\n');
            return sb.ToString();
        }

        /// <summary>
        /// 所有可改键位 + 固定鼠标/系统操作都在这里。玩家要求「把所有的快捷键使用方式，
        /// 都写在规则与数据页里」—— 这里从 KeyBindings 读当前绑定，不手抄默认值；
        /// 玩家改过键之后，这一页会跟着变。
        /// </summary>
        private static string ProseHotkeys()
        {
            var sb = new StringBuilder(1400);
            sb.Append("<b>七、桌面快捷键与鼠标（手机见下一节；可在「设置 → 按键」重新绑定）</b>\n");
            sb.Append("  镜头：平移 ").Append(K(GameAction.PanLeft)).Append('/').Append(K(GameAction.PanRight))
              .Append('/').Append(K(GameAction.PanUp)).Append('/').Append(K(GameAction.PanDown))
              .Append("（方向键也可；按住 Shift 加速平移）；旋转 ").Append(K(GameAction.RotateLeft)).Append('/')
              .Append(K(GameAction.RotateRight))
              .Append("；拉近/拉远 ").Append(K(GameAction.ZoomIn)).Append('/').Append(K(GameAction.ZoomOut))
              .Append("；视角变陡/变平 ").Append(K(GameAction.TiltUp)).Append('/').Append(K(GameAction.TiltDown))
              .Append("；回正 ").Append(K(GameAction.ResetView)).Append('\n');
            sb.Append("  鼠标：滚轮缩放到光标；中键拖动平移；左键单击/拖拽框选；Shift+左键加选\n");
            sb.Append("  选择：").Append(K(GameAction.SelectArmy)).Append(" 选全军；")
              .Append(K(GameAction.SelectOnScreen)).Append(" 选屏幕内军队；1-9 选编队；")
              .Append("Ctrl+1-9 记录编队\n");
            sb.Append("  指挥：右键 = 移动/攻击/采集；").Append(K(GameAction.AllAttack))
              .Append(" 全军进攻；").Append(K(GameAction.AllRetreat)).Append(" 全军撤退；左键放置建筑\n");
            sb.Append("  放置/训练：Shift+左键连续放置；右键或 ").Append(K(GameAction.Cancel))
              .Append(" 取消放置；Shift+点击训练按钮一次排 5 个；Shift+1..9 分别排 5..45 个\n");
            sb.Append("  面板：").Append(K(GameAction.Pause)).Append(" 暂停/继续；")
              .Append(K(GameAction.ToggleLabels)).Append(" 血条文字；F3 AI 情报；F4 自定义参数；")
              .Append("F9 地图编辑器；F12 截图；").Append(K(GameAction.Cancel)).Append(" 关闭面板/取消\n");
            sb.Append("  回放：1 / 2 / 3 切换 1× / 2× / 4×；").Append(K(GameAction.Cancel)).Append(" 退出回放\n");
            return sb.ToString();
        }

        /// <summary>手机触控说明（0.324 补）：桌面键位页只写键鼠，Android 玩家需要知道手势/按钮/返回键。</summary>
        private static string ProseTouch()
        {
            var sb = new StringBuilder(1400);
            sb.Append("<b>八、手机触控（Android）</b>\n");
            sb.Append("  镜头：单指拖平移；双指捏合缩放；双指拖动平移；双指旋转改朝向；左下 2×2 按钮「左转/右转/俯视+/俯视-」")
              .Append("（每次 22.5° / 8°，俯仰 40°~66°）\n");
            sb.Append("  选择/下令：轻点自己单位或建筑=选中；已选中时点敌人=攻击、点资源/自家农田=采集、点空地=移动\n");
            sb.Append("  框选：命令卡点「框选」后，在世界单指拖动拉框；抬手选己方单位；不拖动取消；再点「框选」或下令自动解除\n");
            sb.Append("  命令卡：默认收起，右下常驻「命令 展开」；选中单位/农民/建筑或进入放置时自动展开（5×3，共 15 个按钮）\n");
            sb.Append("  倍速：点顶栏 ×N 打开输入弹层，可直填 0.25–20（回车/完成确认），也可点 ×0.5/×1/×2/×4 快捷\n");
            sb.Append("  面板：设置/F4/回放/结算/规则与数据都是全屏滚动，右上「返回」；设置里的下拉菜单随面板一起放大\n");
            sb.Append("  地图编辑器：启动页点「地图编辑」；单指绘制/放置/选择/移动；双指平移、缩放、旋转；")
              .Append("右下「存盘/试玩/退出/看全图」；Android 返回键退出编辑器\n");
            sb.Append("  Android 返回键：地图编辑器退出；放置中取消放置；战斗中暂停/继续；面板关闭；回放回主菜单\n");
            return sb.ToString();
        }

        /// <summary>2026-12-23：玩家反馈要能在设置里看到数据与存档位置。</summary>
        private static string ProseStorage()
        {
            string app = Application.persistentDataPath;
            var sb = new StringBuilder(1200);
            sb.Append("<b>九、存档与数据位置（电脑↔手机互传）</b>\n");
            sb.Append("  应用数据目录（本机）：").Append(app).Append('\n');
            sb.Append("  自定义地图：").Append(Path.Combine(app, "custom_maps")).Append("\\mapN.txt（槽位 ")
              .Append(CustomMaps.Slots).Append(" 个，F4→其它可调）\n");
            sb.Append("  回放：").Append(Path.Combine(app, "replays")).Append("\\*.icr（最多 ")
              .Append(Replays.MaxFiles).Append(" 份，F4→其它可调）\n");
            sb.Append("  自定义音乐：").Append(Path.Combine(app, "Music")).Append("\\（mp3/ogg/wav，设置→自定义音乐 导入/选用/删除；单首≤32MB）\n");
            sb.Append("  内置曲：Resources/Music 两首 CC0 曲；0.327 起不再自合成音乐，也不再自动扫描 exe 同级 Music\\。\n");
            sb.Append("  截图：").Append(Path.Combine(app, "Screenshots")).Append("\\\n");
            sb.Append("  日志：").Append(Path.Combine(app, "Player.log")).Append(" / Player-prev.log\n");
            sb.Append(DeviceInput.IsAndroid
                ? "  设置/参数/键位：PlayerPrefs（Android 应用私有存储；卸载会清掉）\n"
                : "  设置/参数/键位：PlayerPrefs（Windows 注册表 HKCU\\Software\\DefaultCompany\\IronCrown）\n");
            sb.Append("  字体资产：Resources/TMP/Kaiti SDF 与 Noto Sans SC SDF（正文字体开关）\n");
            sb.Append("  release 不带玩家自定义地图、回放、自定义音乐和个人设置。\n");
            sb.Append("\n<b>电脑与手机互传</b>\n");
            sb.Append("  电脑：%USERPROFILE%\\AppData\\LocalLow\\DefaultCompany\\IronCrown\\replays 与 custom_maps\n");
            sb.Append("  手机：/storage/emulated/0/Android/data/com.DefaultCompany.IronCrown/files/replays 与 custom_maps\n");
            sb.Append("  回放文件是 *.icr，自定义地图是 mapN.txt（N=槽位 1..100）；names.txt 可带槽位名字\n");
            sb.Append("  游戏内也支持互传：回放面板「导入回放」+ 每行「导出」；地图编辑器「导 入」「导 出」。\n");
            sb.Append("  手机用系统文件选择器（无需存储权限），电脑用打开/保存对话框；导出的文件可选保存位置。\n");
            sb.Append("  自定义音乐用设置里的「自定义音乐」导入，文件在应用数据目录 Music\\；只播当前选用的一首，可随时切回内置曲。\n");
            sb.Append("  Android 11+ 的文件管理可能看不到 Android/data，建议用 adb：\n");
            sb.Append("    adb push 文件名.icr /sdcard/Android/data/com.DefaultCompany.IronCrown/files/replays/\n");
            sb.Append("    adb push map1.txt /sdcard/Android/data/com.DefaultCompany.IronCrown/files/custom_maps/\n");
            sb.Append("    adb pull /sdcard/Android/data/com.DefaultCompany.IronCrown/files/replays/ 本地目录\n");
            sb.Append("  游戏内导入后立即出现在回放列表/编辑器；用文件管理或 adb 放好后重启游戏或重新打开列表。\n");
            sb.Append("  自定义地图按当前方数/人数过滤，不匹配时先切换对局模式。\n");
            return sb.ToString();
        }

        private static string K(GameAction action)
        {
            return KeyBindings.NameOf(KeyBindings.Get(action));
        }

        // ---------------- 表格 ----------------

        private static List<string[]> UnitRows()
        {
            var rows = new List<string[]>(5);
            for (int i = 0; i < 5; i++)
            {
                var d = Defs.Unit((UnitType)i);
                rows.Add(new[]
                {
                    d.Name, d.Hp.ToString("0"), d.Attack.ToString("0"), d.Armor.ToString("0"),
                    d.Range.ToString("0.0"), d.Speed.ToString("0.0"), d.Pop.ToString(),
                    UnitPrice(d), d.BuildTime.ToString("0"),
                });
            }
            return rows;
        }

        private static List<string[]> BuildingRows()
        {
            var rows = new List<string[]>(Defs.Buildings.Length);
            for (int i = 0; i < Defs.Buildings.Length; i++)
            {
                var d = Defs.Building((BuildingType)i);
                string fn;
                if (d.FoodRate > 0f) fn = "产粮 " + d.FoodRate.ToString("0.0") + "/秒";
                else if (d.Attack > 0f) fn = "攻击 " + d.Attack.ToString("0") + " · 射程 " + d.Range.ToString("0.0");
                else if ((BuildingType)i == BuildingType.Watchtower) fn = "视野 " + d.Vision.ToString("0") + "（+3/级）";
                else if (d.PopCap > 0) fn = "人口 +" + d.PopCap;
                else fn = "—";
                rows.Add(new[]
                {
                    d.Name, d.Hp.ToString("0"), d.Size.ToString(), d.CostWood.ToString(),
                    d.CostStone.ToString(), d.BuildTime.ToString("0"), fn,
                });
            }
            return rows;
        }

        private static float AddProse(float y, string text)
        {
            var t = MakeText(_content, text, _proseFont, Vector2.zero, new Vector2(_width, 10f), false);
            t.alignment = TextAlignmentOptions.TopLeft;
            t.enableWordWrapping = true;
            t.lineSpacing = _lineSpacing;
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(0f, -y);
            float h = t.GetPreferredValues(text, _width, 0f).y;
            rt.sizeDelta = new Vector2(_width, h);
            return y + h + 14f;
        }

        /// <summary>表头 + 数据行：每行一个 RectTransform，列宽固定、文字左对齐。</summary>
        private static float AddTable(float y, string title, string[] head, int[] widths, List<string[]> rows)
        {
            y = AddProse(y, "<b>" + title + "</b>");

            // 触摸时把列宽按内容宽度等比铺满（单位表 900→1000、建筑表 1040→1000），避免窄屏右边空/被切。
            int[] cols = widths;
            if (_touchBuilt)
            {
                float total = 0f;
                for (int i = 0; i < widths.Length; i++) total += widths[i];
                if (total > 0f)
                {
                    cols = new int[widths.Length];
                    for (int i = 0; i < widths.Length; i++)
                        cols[i] = Mathf.Max(24, Mathf.RoundToInt(widths[i] * _width / total));
                }
            }

            AddRow(y, head, cols, true);
            y += _headerRowH;
            for (int i = 0; i < rows.Count; i++)
            {
                AddRow(y, rows[i], cols, false, i % 2 == 1);
                y += _rowH;
            }
            return y + _tableGap;
        }

        private static void AddRow(float y, string[] cells, int[] widths, bool header, bool band = false)
        {
            var rowGo = new GameObject("RuleRow", typeof(RectTransform));
            rowGo.transform.SetParent(_content, false);
            var rt = rowGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(0f, -y);
            rt.sizeDelta = new Vector2(_width, header ? _headerRowH : _rowH);

            if (header || band)
            {
                var bg = rowGo.AddComponent<Image>();
                bg.color = header ? UiTheme.A(UiTheme.Edge, 0.12f) : UiTheme.RowTint;
                bg.raycastTarget = false;
            }

            float x = 0f;
            for (int c = 0; c < cells.Length && c < widths.Length; c++)
            {
                var cell = new GameObject("C" + c, typeof(RectTransform), typeof(TextMeshProUGUI));
                cell.transform.SetParent(rowGo.transform, false);
                var crt = cell.GetComponent<RectTransform>();
                crt.anchorMin = new Vector2(0f, 0f);
                crt.anchorMax = new Vector2(0f, 1f);
                crt.pivot = new Vector2(0f, 0.5f);
                crt.anchoredPosition = new Vector2(x, 0f);
                crt.sizeDelta = new Vector2(widths[c] - 8f, 0f);

                var t = cell.GetComponent<TextMeshProUGUI>();
                t.font = UiFont.Asset;
                t.fontSize = _cellFont;
                t.text = cells[c] ?? "";
                t.alignment = TextAlignmentOptions.Left;
                t.color = UiTheme.Ink;
                t.fontStyle = header ? FontStyles.Bold : FontStyles.Normal;
                t.raycastTarget = false;
                t.enableWordWrapping = false;
                t.overflowMode = TextOverflowModes.Overflow;
                x += widths[c];
            }
        }

        private static string UnitPrice(UnitDef d)
        {
            var sb = new StringBuilder(16);
            if (d.CostGold > 0) sb.Append(d.CostGold).Append("金 ");
            if (d.CostWood > 0) sb.Append(d.CostWood).Append("木 ");
            if (d.CostFood > 0) sb.Append(d.CostFood).Append("食");
            var s = sb.ToString().Trim();
            return s.Length > 0 ? s : "免费";
        }

        // ---------------- 小工具 ----------------

        private static TextMeshProUGUI MakeText(Transform parent, string content, int size, Vector2 pos,
                                                Vector2 sizeDelta, bool bold)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI));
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
            t.color = UiTheme.Ink;
            t.richText = true;
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            if (bold) t.fontStyle = FontStyles.Bold;
            return t;
        }

        private static void MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, System.Action onClick)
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
            img.color = UiTheme.PaperDeep;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);
            btn.onClick.AddListener(() => onClick());

            var text = MakeText(go.transform, label, UiTheme.FontBody, Vector2.zero, Vector2.zero, false);
            var trt = text.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
        }
    }
}
