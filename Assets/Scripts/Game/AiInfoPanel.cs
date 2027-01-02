using System.Text;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// AI 情报面板（F3 开关）。单独一个组件，不塞进 HudUI —— HudUI 已经够长了，
    /// 而且这套东西有自己的排版体系（徽章 / 进度条 / 分栏数值 / 占比条）。
    ///
    /// 设计上刻意避开"一堵文字墙"，四个信息层级从上到下：
    ///   1. 身份与性格：标题 + 姿态徽章 + 阶段徽章（一眼看出"这局它在干什么"）
    ///   2. 兵力：军队/目标进度条 + 农民/兵种计划
    ///   3. 经济：四项资源分栏（和顶部资源栏同一套配色）+ 每分钟收入
    ///   4. 行为：建筑、决策占比条、动向、侦察
    ///
    /// 数据全部来自 <see cref="SimpleAi.Capture"/> 的只读快照，面板只读不写。
    /// </summary>
    public sealed class AiInfoPanel : MonoBehaviour
    {
        public const string RootName = "AiPanel";

        // 2026-12-28：文字下限从 12/13 提到 15 后，516px 的正文宽装不下建筑/侦察长行。
        // 加宽到 700（仍能在 1350 宽画布里放下），高度不变，避免压住左下选中面板。
        private const float PanelW = 700f;
        private const float PanelH = 462f;
        private const float Pad = 16f;

        // 配色一律走 UiTheme（羊皮纸主题）：面板是纸、文字是墨、分隔线是深褐。
        // 原来那套"深底上发亮"的近白字 / 半透明白条在这里已删除（2026-12 统一主题）。

        private World _world;
        private GameObject _root;
        private bool _open;
        private float _refreshTimer;

        private TextMeshProUGUI _stanceText, _phaseText;
        private Image _stancePill, _phasePill;

        private Image _armyFill;
        private TextMeshProUGUI _armyText;
        private TextMeshProUGUI _armyHint;
        private TextMeshProUGUI _summaryText;
        private TextMeshProUGUI _peasantText, _planText;

        private readonly TextMeshProUGUI[] _resValue = new TextMeshProUGUI[4];
        private readonly TextMeshProUGUI[] _resIncome = new TextMeshProUGUI[4];

        private TextMeshProUGUI _buildingText;
        private TextMeshProUGUI _armyCompText;
        private TextMeshProUGUI _levelsText;
        private TextMeshProUGUI _mottoText;
        private TextMeshProUGUI _stanceDetailText;
        private TextMeshProUGUI _diffText;
        private TextMeshProUGUI _titleText;

        private readonly Image[] _decFill = new Image[4];
        private readonly TextMeshProUGUI[] _decValue = new TextMeshProUGUI[4];

        private TextMeshProUGUI _trendText, _scoutText;
        private Image _summaryBg;
        private TextMeshProUGUI _statusHint;
        private Image _threatBarFill;
        private TextMeshProUGUI _threatText;
        private TextMeshProUGUI _nextActionText;

        // ---- 多对手（2v2/3v3）：贴一排名次按钮，点谁看谁 ----
        // 以前只显示"找到的第一个敌方 AI"，3v3 里另外两个对手完全看不到（玩家实测）。
        private readonly System.Collections.Generic.List<SimpleAi> _foes =
            new System.Collections.Generic.List<SimpleAi>(18);
        /// <summary>和 _foes 一一对应：这一位是不是我方队友（2v2/3v3 里也会列出来）。</summary>
        private readonly System.Collections.Generic.List<bool> _foeAlly = new System.Collections.Generic.List<bool>(6);
        private int _foeIndex;
        /// <summary>
        /// 当前显示的是哪一队（= _foes[_foeIndex].Team）。建筑 / 兵种构成 / 等级三行都必须按这一队统计：
        /// 以前按"全部非盟友"算，2v2、3v3 里等于把所有对手的兵加在一起 —— 于是每个对手的
        /// 军队构成看起来一模一样，数字还比它实际的多（玩家实测反馈"数量肯定不能一样"）。
        /// </summary>
        private Team _viewTeam;
        private readonly Image[] _foeChip = new Image[6];
        private readonly TextMeshProUGUI[] _foeChipText = new TextMeshProUGUI[6];
        private GameObject _foePager;
        private TextMeshProUGUI _foePagerText;
        private TextMeshProUGUI _f3Hint;
        /// <summary>触摸模式下 AI 情报走独立全屏滚动页（0.325），桌面仍在 HUD 上直接浮出。</summary>
        private GameObject _touchOverlayGo;
        private TouchPanelView _touchView;

        // 资源色跟顶部资源栏共用一张色板（UiTheme.ResourceHex：金 / 木 / 食 / 石 / 人）
        private static readonly string[] ResName = { "金", "木", "食", "石" };
        private static readonly Color[] DecColors =
        {
            UiTheme.Bad,    // 防守
            UiTheme.Warn,   // 经济
            UiTheme.Info,   // 生产
            UiTheme.Ok,     // 军事
        };
        private static readonly string[] DecName = { "防守", "经济", "生产", "军事" };

        public bool IsOpen { get { return _open; } }
        /// <summary>标签避让用：面板根矩形（打开时挡住下方的头顶标签）。</summary>
        public RectTransform Root { get { return _root != null ? _root.GetComponent<RectTransform>() : null; } }

        /// <summary>名字必须是 AiPanel：无窗口 UI 自检按名字找它。</summary>
        public void Build(Transform canvas, Font font)
        {
            var go = new GameObject(RootName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvas, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            // 0.322：警报横幅为了避开 FPS 行下移到 -121..-165（调试行开时），AI 面板相应让到 -168；
            // 上离横幅 3px、下离左下选中面板顶（1080 高时 448）还有 2px。手机顶栏+状态行更高，AI 面板让到 -220。
            rt.anchoredPosition = new Vector2(14f, DeviceInput.IsTouch ? -220f : -168f);
            rt.sizeDelta = new Vector2(PanelW, PanelH);

            var bg = go.GetComponent<Image>();
            UiTheme.Card(bg);   // 纸卡片：九宫格圆角 + 纸色 + 深褐 1px 描边

            // 顶部标题带：视觉分层，不再让标题、徽章和摘要散在同一片白纸上。
            MakeSectionBand(go.transform, "HeaderBand", 0f, 0f, PanelW, 48f, UiTheme.A(UiTheme.PaperDeep, 0.55f));

            // ---- 1. 标题行 ----
            _titleText = MakeLabel(go.transform, font, "敌方 AI 情报", UiTheme.FontSubheading, FontStyles.Bold, UiTheme.SectionHeading,
                Pad, -10f, 150f, 28f);
            FitLine(_titleText, 15f);
            _stancePill = MakePill(go.transform, out _stanceText, Pad + 160f, -11f, "均衡",
                UiTheme.A(UiTheme.Ok, 0.95f));
            _phasePill = MakePill(go.transform, out _phaseText, Pad + 232f, -11f, "发展",
                UiTheme.A(UiTheme.Ok, 0.95f));

            // AI 等级：难度名 + 这一局的收入倍率（收入倍率是难度真正生效的地方）
            _diffText = MakeLabel(go.transform, font, "", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad + 310f, -12f, 200f, 24f);

            _f3Hint = MakeLabel(go.transform, font, "F3 隐藏", 15, FontStyles.Normal, UiTheme.InkFaint,
                PanelW - Pad - 90f, -12f, 90f, 24f, TextAnchor.MiddleRight);
            if (DeviceInput.IsTouch) _f3Hint.text = "返回 隐藏";

            // 对手切换：只在多 AI 的局里出现（1v1 时三个 chip 全部隐藏）
            for (int i = 0; i < _foeChip.Length; i++)
            {
                var chipGo = new GameObject("Foe" + i, typeof(RectTransform), typeof(Image));
                chipGo.transform.SetParent(go.transform, false);

                var crt = chipGo.GetComponent<RectTransform>();
                crt.anchorMin = new Vector2(0f, 1f);
                crt.anchorMax = new Vector2(0f, 1f);
                crt.pivot = new Vector2(0f, 1f);
                crt.anchoredPosition = new Vector2(PanelW - Pad - 6 * 31f + i * 31f, -11f);
                crt.sizeDelta = new Vector2(28f, 24f);

                var img = chipGo.GetComponent<Image>();
                img.sprite = HudRounded;
                img.type = Image.Type.Sliced;
                img.color = UiTheme.A(UiTheme.PaperDeep, 0.95f);
                img.raycastTarget = true;

                var btn = chipGo.AddComponent<Button>();
                btn.targetGraphic = img;
                UiTheme.StyleButton(btn);   // 纸底小按钮：悬停微亮、按下压深
                int index = i;
                btn.onClick.AddListener(() => SelectFoe(index));

                _foeChip[i] = img;
                _foeChipText[i] = MakeLabel(chipGo.transform, font, (i + 1).ToString(), 15,
                    FontStyles.Bold, UiTheme.InkSoft, 0f, 0f, 28f, 24f, TextAnchor.MiddleCenter, true);

                chipGo.SetActive(false);
            }

            // 超过 6 个 AI（3v3v3 有 8 个、6v6v6 有 17 个）时，名次按钮放不下：
            // 改成右上角的「< 3/17 >」翻页器，仍然能逐个看全部 AI。
            var pagerGo = new GameObject("FoePager", typeof(RectTransform));
            pagerGo.transform.SetParent(go.transform, false);
            var pagerRt = pagerGo.GetComponent<RectTransform>();
            pagerRt.anchorMin = new Vector2(1f, 1f);
            pagerRt.anchorMax = new Vector2(1f, 1f);
            pagerRt.pivot = new Vector2(1f, 1f);
            pagerRt.anchoredPosition = new Vector2(-Pad, -9f);
            pagerRt.sizeDelta = new Vector2(92f, 24f);
            _foePager = pagerGo;
            MakeFoePagerButton(pagerGo.transform, "<", 0f, -1);
            _foePagerText = MakeLabel(pagerGo.transform, font, "1/1", 15, FontStyles.Bold,
                UiTheme.InkSoft, 27f, -1f, 38f, 22f, TextAnchor.MiddleCenter);
            MakeFoePagerButton(pagerGo.transform, ">", 68f, +1);
            pagerGo.SetActive(false);

            MakeRule(go.transform, -48f);

            // ---- 结论先行：一句话回答"它现在想干什么" ----
            // 2026-12-11 玩家反馈"看不清楚"：原来是 15 行小字，得自己拼出结论。
            // 现在最上面给一句人话（进攻中 / 攒兵 / 集结待命），细节仍然留在下面。
            _summaryText = MakeLabel(go.transform, font, "", UiTheme.FontBody, FontStyles.Bold, UiTheme.Ink,
                Pad, -53f, PanelW - Pad * 2f, 24f);
            _statusHint = MakeLabel(go.transform, font, "", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad, -78f, PanelW - Pad * 2f, 22f);
            _summaryBg = MakeSectionBand(go.transform, "SummaryBand", Pad - 4f, -50f,
                PanelW - (Pad - 4f) * 2f, 52f, UiTheme.A(UiTheme.Accent, 0.07f));

            // ---- 2. 兵力行：进度条 + 农民/出兵比例 ----
            MakeLabel(go.transform, font, "军队", 15, FontStyles.Normal, UiTheme.InkSoft, Pad, -108f, 40f, 22f);
            MakeBar(go.transform, Pad + 44f, -110f, 214f, 11f, out _armyFill, UiTheme.Info);
            _armyText = MakeLabel(go.transform, font, "0 / 0", UiTheme.FontBody, FontStyles.Bold, UiTheme.Ink,
                Pad + 266f, -106f, 100f, 22f);

            // 差几个才能推：把"12 / 14"翻译成玩家真正关心的那句话
            _armyHint = MakeLabel(go.transform, font, "", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad + 382f, -108f, PanelW - Pad * 2f - 382f, 22f, TextAnchor.MiddleRight);

            _peasantText = MakeLabel(go.transform, font, "农民 0", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad, -132f, 120f, 22f);
            _planText = MakeLabel(go.transform, font, "", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad + 130f, -132f, PanelW - Pad * 2f - 130f, 22f);

            _nextActionText = MakeLabel(go.transform, font, "", 15, FontStyles.Bold, UiTheme.SectionHeading,
                Pad, -156f, PanelW - Pad * 2f, 22f);
            FitLine(_nextActionText, 15f);

            MakeRule(go.transform, -159f);

            // ---- 3. 经济：四项分栏 + 收入 ----
            float colW = 130f;
            for (int i = 0; i < 4; i++)
            {
                float x = Pad + i * colW;
                var head = MakeLabel(go.transform, font, ResName[i], 15, FontStyles.Bold, UiTheme.Ink, x, -170f, 26f, 20f);
                head.color = HexColor(UiTheme.ResourceHex[i]);
                _resValue[i] = MakeLabel(go.transform, font, "0", UiTheme.FontSubheading, FontStyles.Bold, UiTheme.Ink,
                    x + 22f, -167f, 100f, 26f);
                _resIncome[i] = MakeLabel(go.transform, font, "", 15, FontStyles.Normal, UiTheme.InkSoft,
                    x + 22f, -194f, 100f, 22f);
            }

            MakeRule(go.transform, -219f);

            // ---- 4. 建筑 / 军队 / 升级 / 性格 / 决策 / 动向 ----
            // 12 号字（原来是 11）：玩家反馈"看着费劲"。行距也跟着放宽 2px。
            _buildingText = MakeLabel(go.transform, font, "", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad, -225f, PanelW - Pad * 2f, 22f);
            FitLine(_buildingText, 15f);

            _armyCompText = MakeLabel(go.transform, font, "", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad, -248f, PanelW - Pad * 2f, 22f);
            FitLine(_armyCompText, 15f);

            _levelsText = MakeLabel(go.transform, font, "", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad, -271f, PanelW - Pad * 2f, 22f);
            FitLine(_levelsText, 15f);

            // 性格：一句话人设 + 具体数字。玩家要"看出这三种到底差在哪"，
            // 只显示"激进/均衡/龟缩"三个字是不够的。
            _mottoText = MakeLabel(go.transform, font, "", 15, FontStyles.Bold, UiTheme.Ink,
                Pad, -296f, PanelW - Pad * 2f, 22f);
            FitLine(_mottoText, 15f);

            // 2026-12-11 玩家说"还是好难懂"：砍掉两块最费解的东西 ——
            //   1. 「防守 0% 经济 8% 生产 0% 军事 92%」的决策占比条（这是 AI 内部计数，不是玩家能用的信息）；
            //   2. 性格那句话后面的长数字（"农民 10→22 进攻 8 兵 / 优势 125% …"）。
            // 留下的是"它现在在哪、有几个兵、攒到多少会来、经济怎么样"。字段保留，面板不再画它们。
            _trendText = MakeLabel(go.transform, font, "", 15, FontStyles.Normal, UiTheme.Ink,
                Pad, -322f, PanelW - Pad * 2f, 22f);
            FitLine(_trendText, 15f);

            _scoutText = MakeLabel(go.transform, font, "", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad, -348f, PanelW - Pad * 2f, 22f);
            FitLine(_scoutText, 15f);

            // 威胁条：把"打到家门口的压力"和"下一步动作"放到独立一行，避免埋在侦察/建筑文字里。
            MakeLabel(go.transform, font, "对你家的威胁", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad, -379f, 110f, 22f);
            MakeBar(go.transform, Pad + 110f, -382f, 214f, 10f, out _threatBarFill, UiTheme.Bad);
            _threatText = MakeLabel(go.transform, font, "0", 15, FontStyles.Bold, UiTheme.Ink,
                Pad + 334f, -379f, 120f, 22f);
            MakeLabel(go.transform, font, "下一步", 15, FontStyles.Normal, UiTheme.InkSoft,
                Pad, -408f, 60f, 22f);
            _nextActionText.rectTransform.anchoredPosition = new Vector2(Pad + 68f, -408f);
            _nextActionText.rectTransform.sizeDelta = new Vector2(PanelW - Pad - 68f - Pad, 22f);

            _root = go;
            if (DeviceInput.IsTouch)
            {
                BuildTouchOverlay(canvas);
                go.SetActive(false);
                if (_touchOverlayGo != null) _touchOverlayGo.SetActive(false);
            }
            else
            {
                go.SetActive(false);
            }
        }

        /// <summary>
        /// 手机上没有 F3，顶栏 AI 情报按钮打开这张 700×462 的卡片会压住左上选中面板。
        /// 这里给它一个独立的全屏滚动 Canvas（Dim + TouchPanelView + 返回），可读、可滚、不挡 HUD。
        /// 桌面路径完全不进这里。
        /// </summary>
        private void BuildTouchOverlay(Transform hudCanvas)
        {
            if (_root == null || hudCanvas == null || hudCanvas.parent == null) return;

            var canvasGo = new GameObject("AiInfoCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(hudCanvas.parent, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 150;   // HUD(10) 之上、设置(200)/规则/下拉(400) 之下
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            HudUI.ConfigureScaler(scaler);
            canvasGo.AddComponent<GraphicRaycaster>();
            _touchOverlayGo = canvasGo;

            var rootRt = canvasGo.GetComponent<RectTransform>();
            var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            dim.transform.SetParent(rootRt, false);
            var drt = dim.GetComponent<RectTransform>();
            drt.anchorMin = Vector2.zero;
            drt.anchorMax = Vector2.one;
            drt.offsetMin = Vector2.zero;
            drt.offsetMax = Vector2.zero;
            var dimImg = dim.GetComponent<Image>();
            dimImg.color = UiTheme.WindowScrim;
            dimImg.raycastTarget = true;

            _root.transform.SetParent(rootRt, false);
            _touchView = TouchPanelView.Wrap(canvasGo.transform, (RectTransform)_root.transform,
                TouchPanelView.AiZoom, () => SetOpen(false), "返回");
        }

        public void Bind(World world)
        {
            _world = world;
            if (_open) Refresh();
        }

        public void Toggle()
        {
            SetOpen(!_open);
        }

        public void SetOpen(bool open)
        {
            _open = open;
            if (_touchOverlayGo != null)
            {
                if (_touchOverlayGo.activeSelf != open) _touchOverlayGo.SetActive(open);
                if (_root != null && _root.activeSelf != open) _root.SetActive(open);
                if (open && _touchView != null) _touchView.OnPanelShown();
            }
            else if (_root != null && _root.activeSelf != open)
            {
                _root.SetActive(open);
            }
            if (open) Refresh();
        }

        private void Update()
        {
            if (!_open) return;
            // 面板打开时每帧重建整张卡（两次全图扫描 + 十几个字符串）会跟 3v3 几百兵抢帧；
            // 10 Hz 的重建速度对读数字足够，暂停时也按真实时间刷新。
            _refreshTimer -= Time.unscaledDeltaTime;
            if (_refreshTimer > 0f) return;
            _refreshTimer = 0.1f;
            Refresh();
        }

        // ---------------- 刷新 ----------------

        private void Refresh()
        {
            if (_root == null || _world == null) return;

            RebuildFoes();
            if (_foes.Count == 0)
            {
                NoAiState();
                return;
            }

            var ai = _foes[_foeIndex];
            _viewTeam = ai.Team;   // 下面「建筑 / 军队 / 等级」三行的统计口径都只看这一队
            var s = ai.Capture(_world);
            var p = _world.Players[(int)ai.Team];

            _stanceText.text = s.Stance;
            _phaseText.text = s.PhaseName;
            _stancePill.color = StanceColor(s.Stance);
            _phasePill.color = PhaseColor(s.PhaseName);
            _diffText.text = DifficultyLine(ai);

            // 军队进度：把"6 / 14"变成一眼能读的条（目标会随人口上限增长）
            float ratio = s.ArmyTarget > 0 ? Mathf.Clamp01((float)s.Army / s.ArmyTarget) : 0f;
            _armyFill.fillAmount = ratio;
            _armyFill.color = ratio >= 0.99f ? UiTheme.Ok : UiTheme.Info;
            _armyText.text = s.Army + " / " + s.ArmyTarget;

            // 一句话结论（"现在在干什么"）：进攻 / 攒兵 / 集结待命
            string summary;
            Color sumInk;
            if (s.Pushing || s.AllIn)
            {
                summary = (s.AllIn ? "全军压上" : "正在进攻") + "：前线 " + s.Attackers + " 兵";
                if (s.DistToEnemy >= 0f) summary += "，距你主城 " + Mathf.RoundToInt(s.DistToEnemy) + " m";
                sumInk = UiTheme.Bad;
            }
            else if (s.Army < s.ArmyTarget)
            {
                summary = "攒兵中：还差 " + (s.ArmyTarget - s.Army) + " 个就能推（" + s.Army + "/" + s.ArmyTarget + "）";
                sumInk = UiTheme.Info;
            }
            else
            {
                summary = "已集结完毕，正在等时机";
                if (s.WaitToPush > 0.5f) summary += "（已等 " + Mathf.RoundToInt(s.WaitToPush) + " 秒）";
                sumInk = UiTheme.Warn;
            }
            _summaryText.text = summary;
            _summaryText.color = sumInk;
            if (_statusHint != null)
                _statusHint.text = DifficultyLine(ai) + "　阶段 " + s.PhaseName
                                   + "　威胁 " + (_viewTeam == Team.Player ? "我方" : "敌方");

            bool enough = s.ArmyTarget > 0 && s.Army >= s.ArmyTarget;

            // 2026-12-12：补一个"威胁"读数 —— 光看对方有多少兵，看不出它是不是已经到你家门口。
            // 数的是"指定这一位对手"里，离我方主城 25 米内的活单位。
            int threat = 0;
            var myCastle = _world != null ? _world.NearestCastle(Team.Player, 0f, 0f) : null;
            if (myCastle != null && _world != null)
            {
                for (int i = 0; i < _world.Units.Count; i++)
                {
                    var u = _world.Units[i];
                    if (!u.Alive || (int)u.Team != (int)_viewTeam) continue;
                    if (u.Type == UnitType.Peasant) continue;
                    if (u.DistTo(myCastle) <= 25f) threat++;
                }
            }

            _armyHint.text = (enough ? "已够" : "还差 " + Mathf.Max(0, s.ArmyTarget - s.Army))
                           + (threat > 0 ? " · 逼近 " + threat : "");
            _armyHint.color = threat > 0 ? UiTheme.Bad : (enough ? UiTheme.Ok : UiTheme.InkSoft);

            _peasantText.text = "农民 " + s.Peasants;
            _planText.text = "出兵比例 " + s.Plan;

            SetRes(0, p.Gold, _world.Income[(int)ai.Team, 0]);
            SetRes(1, p.Wood, _world.Income[(int)ai.Team, 1]);
            SetRes(2, p.Food, _world.Income[(int)ai.Team, 3]);
            SetRes(3, p.Stone, _world.Income[(int)ai.Team, 2]);

            _buildingText.text = "建筑 " + BuildingBreakdown();
            _armyCompText.text = "军队 " + ArmyBreakdown();
            _levelsText.text = LevelLine();
            _mottoText.text = s.StanceMotto;
            _mottoText.color = StanceInk(s.Stance);

            // 多对手：标题带上"第几个/共几个"，右边三名次按钮点谁看谁
            if (_titleText != null)
            {
                string side = (_foeAlly.Count > _foeIndex && _foeAlly[_foeIndex]) ? "我方 AI" : "敌方 AI";
                _titleText.text = _foes.Count > 1
                    ? side + " " + (_foeIndex + 1) + "/" + _foes.Count
                    : side;
            }
            UpdateFoeChips();

            // 决策占比条：2026-12-11 撤掉了（玩家反馈看不懂）。
            // AI 内部计数对玩家没有可执行的含义 —— "军事 92%" 不会告诉你要不要出兵。

            // 动向：说清楚"在不在路上、几个人",而不是只写"正在进攻"
            string trend;
            if (s.Pushing)
            {
                trend = "<color=" + UiTheme.Hex(UiTheme.Bad) + ">进攻中</color>：前线 " + s.Attackers + " 兵"
                        + (s.AtHome > 0 ? "，家里留 " + s.AtHome : "");
            }
            else if (s.AllIn)
            {
                trend = "<color=" + UiTheme.Hex(UiTheme.Bad) + ">全军压上</color>：" + s.Attackers + " 兵在外";
            }
            else
            {
                trend = "集结：在家 " + s.AtHome + " 兵";
                if (s.WaitToPush > 0.5f) trend += "（已等 " + Mathf.RoundToInt(s.WaitToPush) + " 秒）";
            }

            if (s.Pushing && s.DistToEnemy >= 0f)
                trend += "　距我方主城 " + Mathf.RoundToInt(s.DistToEnemy) + " m";

            _trendText.text = trend;

            // 侦察：没派 / 在路上（多远）/ 阵亡了，三种状态分开写
            string scout;
            if (s.ScoutState == 1)
            {
                // Gold 在纸底只有 2.50:1；文字专用 GoldText 是 5.17:1（PaperA96 深地形 ~4.87）。
                scout = "侦察：<color=" + UiTheme.Hex(UiTheme.GoldText) + ">侦察兵在路上</color>"
                        + (s.ScoutDist >= 0f ? "（离我方主城 " + Mathf.RoundToInt(s.ScoutDist) + " m）" : "");
            }
            else if (s.ScoutState == 2)
            {
                scout = "侦察：侦察兵已阵亡，等下一轮";
            }
            else
            {
                scout = "侦察：还没派出侦察兵";
            }

            if (s.Scouted)
            {
                // 四种兵都要列出来：以前只写骑兵和弓兵，看到步兵/长枪兵也像没看见一样。
                // 用单字（步/弓/枪/骑）是为了整行塞得进 492 px —— 全名会顶到面板外面。
                string roster = "";
                if (s.KnownSoldiers > 0) roster += "步" + s.KnownSoldiers + " ";
                if (s.KnownArchers > 0) roster += "弓" + s.KnownArchers + " ";
                if (s.KnownSpears > 0) roster += "枪" + s.KnownSpears + " ";
                if (s.KnownCavalry > 0) roster += "骑" + s.KnownCavalry + " ";
                scout += "　看到 " + s.KnownTotal + " 兵：" + roster.TrimEnd();

                // 情报不会因为派了新侦察兵就清零，所以要标出它有多旧（超过 1 分钟才写）
                if (s.IntelAge >= 60f)
                    scout += "　" + Mathf.RoundToInt(s.IntelAge / 60f) + " 分钟前";
            }
            if (s.HasLastEnemyBase)
                scout += "　最后见到敌主力约 (" + Mathf.RoundToInt(s.LastEnemyBaseX)
                         + "," + Mathf.RoundToInt(s.LastEnemyBaseZ) + ")";

            _scoutText.text = scout;

            if (_threatBarFill != null)
                _threatBarFill.fillAmount = Mathf.Clamp01(threat / 8f);
            if (_threatText != null)
                _threatText.text = threat > 0 ? threat + " 兵在 25m 内" : "暂未逼近";
            if (_nextActionText != null)
            {
                string next;
                if (s.Pushing || s.AllIn) next = "继续压制／优先拆主城";
                else if (threat > 0 || s.Intruders > 0) next = "回防（先清入侵者）";
                else if (s.Army < s.ArmyTarget) next = "继续攒兵，差 " + (s.ArmyTarget - s.Army);
                else next = "保持兵力，升级或进攻";
            // 下一行左侧已有独立标签「下一步」；这里再拼一次会显示成“下一步 下一步 …”。
            _nextActionText.text = next;
            }
        }

        private void NoAiState()
        {
            if (_titleText != null) _titleText.text = "敌方 AI";
            for (int i = 0; i < _foeChip.Length; i++)
                if (_foeChip[i] != null && _foeChip[i].gameObject.activeSelf) _foeChip[i].gameObject.SetActive(false);
            if (_f3Hint != null) _f3Hint.gameObject.SetActive(true);

            _stanceText.text = "无";
            _phaseText.text = "—";
            _diffText.text = "";
            _summaryText.text = "";
            _armyHint.text = "";
            _armyFill.fillAmount = 0f;
            _armyText.text = "0 / 0";
            _peasantText.text = "";
            _planText.text = "本局没有敌方 AI";
            for (int i = 0; i < 4; i++)
            {
                _resValue[i].text = "0";
                _resIncome[i].text = "";
            }
            _buildingText.text = "";
            _armyCompText.text = "";
            _levelsText.text = "";
            _mottoText.text = "";
            _trendText.text = "";
            _scoutText.text = "";
            if (_threatText != null) _threatText.text = "";
            if (_threatBarFill != null) _threatBarFill.fillAmount = 0f;
            if (_nextActionText != null) _nextActionText.text = "";
            if (_statusHint != null) _statusHint.text = "";
        }

        /// <summary>
        /// 当前这一位 AI 的建筑清单："主城 ×1 Lv2　兵营 ×2 Lv1　房屋 ×5 Lv1　农场 ×4 Lv1"。
        /// 等级**一律显示**（Lv1 也显示）：这个面板的用途之一就是让玩家看清
        /// "对方到底升级了没有"，只在 &gt;1 时标出来等于让玩家自己猜。
        /// 只统计 <see cref="_viewTeam"/> 这一队：2v2/3v3 里把所有对手加在一起会让每个对手的房子一模一样。
        /// </summary>
        private string BuildingBreakdown()
        {
            if (_world == null) return "无";

            int kinds = (int)BuildingType.Watchtower + 1;
            var count = new int[kinds];
            var maxLv = new int[kinds];

            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive) continue;
                if (b.Team != _viewTeam) continue;   // 只看当前这一位（队友页就是队友），不合并其它对手

                int k = (int)b.Type;
                if (k < 0 || k >= kinds) continue;
                count[k]++;
                if (b.Level > maxLv[k]) maxLv[k] = b.Level;
            }

            var sb = new StringBuilder();
            for (int k = 0; k < kinds; k++)
            {
                if (count[k] == 0) continue;
                sb.Append(Defs.Building((BuildingType)k).Name).Append(" ×").Append(count[k])
                  .Append(" Lv").Append(Mathf.Max(1, maxLv[k])).Append("  ");
            }

            return sb.Length > 0 ? sb.ToString().TrimEnd(' ') : "无";
        }

        /// <summary>兵种名高亮用（富文本标签不占宽度，所以不影响排版测量）。</summary>
        private static readonly string Hi = "<color=" + UiTheme.Hex(UiTheme.Info) + ">";
        private const string HiEnd = "</color>";

        /// <summary>
        /// 当前这一位 AI 的部队构成："步兵 ×12 Lv2　弓兵 ×6 Lv2　长枪兵 ×4 Lv1　骑兵 ×3 Lv1"。
        /// 只数 <see cref="_viewTeam"/> 自己的兵 —— 2v2/3v3 里按"全部敌人"数会把三个对手加在一起。
        /// </summary>
        private string ArmyBreakdown()
        {
            if (_world == null) return "无";

            var count = new int[5];
            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;
                if (u.Team != _viewTeam) continue;   // 只看当前这一位（队友页就是队友）

                int k = (int)u.Type;
                if (k >= 0 && k < count.Length) count[k]++;
            }

            var sb = new StringBuilder();
            for (int k = 1; k < count.Length; k++)   // 跳过农民：单独一行已经有了
            {
                if (count[k] == 0) continue;

                // 这一行只说"有多少兵"，不标等级 —— 等级由下面那行「等级」统一回答，
                // 两处都标等于重复（玩家明确说了不要）。
                sb.Append(Hi).Append(Defs.Unit((UnitType)k).Name).Append(HiEnd)
                  .Append(" ×").Append(count[k]).Append("  ");
            }

            return sb.Length > 0 ? sb.ToString().TrimEnd(' ') : "无";
        }

        /// <summary>当前这一位 AI 的某一兵种升级等级（只看它自己那一队，不取全部敌人的最高值）。</summary>
        private int UnitLevelOf(int type)
        {
            if (_world == null) return 1;
            int slot = (int)_viewTeam;
            if (slot < 0 || slot >= _world.PlayerCount) return 1;

            return Mathf.Max(1, _world.Players[slot].UnitLevel[type]);
        }

        /// <summary>
        /// 四个兵种的升级等级一行看全："等级　步兵 Lv2　弓兵 Lv1　长枪兵 Lv1　骑兵 Lv1"。
        /// 军队构成那行只列"已经有的兵"，这一行回答的是"它研发到什么程度了"。
        /// </summary>
        private string LevelLine()
        {
            if (_world == null) return "";

            var sb = new StringBuilder("等级  ");
            for (int k = 1; k < 5; k++)
            {
                sb.Append(Hi).Append(Defs.Unit((UnitType)k).Name).Append(HiEnd)
                  .Append(" Lv").Append(UnitLevelOf(k)).Append("  ");
            }
            return sb.ToString().TrimEnd(' ');
        }

        private static readonly string[] DiffNames = { "简单", "普通", "困难" };

        /// <summary>AI 等级：难度名 + 这一局真正生效的收入倍率（困难 1.3、简单 0.8）。</summary>
        private string DifficultyLine(SimpleAi ai)
        {
            int side = _world != null && ai != null ? _world.Alliance[(int)ai.Team] : 0;
            int d = Mathf.Clamp(GameSettings.SideDifficulties[Mathf.Clamp(side, 0, 2)], 0, DiffNames.Length - 1);

            float scale = 1f;
            if (_world != null && ai != null)
            {
                int slot = (int)ai.Team;
                if (slot >= 0 && slot < _world.IncomeScale.Length) scale = _world.IncomeScale[slot];
            }

            return "难度 " + DiffNames[d] + "　收入 ×" + scale.ToString("0.0");
        }

        private void SetRes(int i, int value, float perSecond)
        {
            _resValue[i].text = value.ToString();
            _resIncome[i].text = "+" + Mathf.RoundToInt(perSecond * 60f) + "/分";
        }

        /// <summary>
        /// 面板盯的是**敌方** AI。必须按联盟找：2v2/3v3 里 Ais 里第一个不是玩家槽
        /// 的往往是**队友**（1 号槽），按"第一个非玩家"取会把这个队友当成敌方来显示。
        /// 3v3 有三个敌人，全部收进 _foes，用名次按钮切换。
        /// </summary>
        private void RebuildFoes()
        {
            _foes.Clear();
            _foeAlly.Clear();
            if (_world == null) return;

            // 2026-12-11：2v2/3v3 时**我方队友的 AI 也要能看**（"它到底在打什么"）。
            // 顺序是"先队友、后敌人"，标题会标出是哪一边。
            for (int i = 0; i < _world.Ais.Count; i++)
            {
                var ai = _world.Ais[i];
                if (ai == null || ai.Team == Team.Player) continue;
                if (_world.IsAlly(Team.Player, ai.Team)) { _foes.Add(ai); _foeAlly.Add(true); }
            }

            for (int i = 0; i < _world.Ais.Count; i++)
            {
                var ai = _world.Ais[i];
                if (ai == null || ai.Team == Team.Player) continue;
                if (_world.IsFoe(Team.Player, ai.Team)) { _foes.Add(ai); _foeAlly.Add(false); }
            }

            // 没有敌对 AI（编辑器试玩之类）：退回"任何非玩家 AI"，至少面板不空
            if (_foes.Count == 0)
            {
                for (int i = 0; i < _world.Ais.Count; i++)
                {
                    var ai = _world.Ais[i];
                    if (ai != null && ai.Team != Team.Player) { _foes.Add(ai); _foeAlly.Add(false); }
                }
            }

            if (_foeIndex >= _foes.Count) _foeIndex = 0;
            if (_foeIndex < 0) _foeIndex = 0;
        }

        private void SelectFoe(int index)
        {
            if (index < 0 || index >= _foes.Count || index == _foeIndex) return;
            _foeIndex = index;
            Refresh();
        }

        private void StepFoe(int delta)
        {
            if (_foes.Count <= 1) return;
            _foeIndex = ((_foeIndex + delta) % _foes.Count + _foes.Count) % _foes.Count;
            Refresh();
        }

        private void MakeFoePagerButton(Transform parent, string label, float x, int delta)
        {
            var go = new GameObject("Pager" + label, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(24f, 22f);
            var img = go.GetComponent<Image>();
            img.sprite = HudRounded;
            img.type = Image.Type.Sliced;
            img.color = UiTheme.A(UiTheme.PaperDeep, 0.95f);
            img.raycastTarget = true;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);
            btn.onClick.AddListener(() => StepFoe(delta));
            MakeLabel(go.transform, _font, label, 15, FontStyles.Bold, UiTheme.InkSoft,
                0f, 0f, 24f, 22f, TextAnchor.MiddleCenter, true);
        }

        /// <summary>名次按钮：选中态强调色、其余纸色；只有一个对手时全藏起来，把位置还给 F3 提示。</summary>
        private void UpdateFoeChips()
        {
            bool multi = _foes.Count > 1;
            bool paged = _foes.Count > _foeChip.Length;
            if (_f3Hint != null) _f3Hint.gameObject.SetActive(!multi);
            if (_foePager != null) _foePager.SetActive(paged);

            for (int i = 0; i < _foeChip.Length; i++)
            {
                bool use = multi && !paged && i < _foes.Count;
                if (_foeChip[i] != null && _foeChip[i].gameObject.activeSelf != use)
                    _foeChip[i].gameObject.SetActive(use);
                if (!use) continue;

                bool on = i == _foeIndex;
                // 选中态：强调色压深当底色、浅纸色当字（深底浅字只限这种小色块）
                _foeChip[i].color = on
                    ? UiTheme.Darken(UiTheme.Accent, 0.90f)
                    : UiTheme.A(UiTheme.PaperDeep, 0.95f);
                if (_foeChipText[i] != null)
                    _foeChipText[i].color = on ? UiTheme.PaperLight : UiTheme.InkSoft;
            }
            if (paged && _foePagerText != null)
                _foePagerText.text = (_foeIndex + 1) + "/" + _foes.Count;
        }

        /// <summary>把 `#RRGGBB` 形式的色值（UiTheme.ResourceHex 就是这个格式）转成 Color。</summary>
        private static Color HexColor(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out var c) ? c : UiTheme.Ink;
        }

        private static Color StanceColor(string stance)
        {
            if (stance == "激进") return UiTheme.A(UiTheme.Bad, 0.95f);
            if (stance == "龟缩") return UiTheme.A(UiTheme.Info, 0.95f);
            return UiTheme.A(UiTheme.Ok, 0.95f);
        }

        /// <summary>性格那一行的文字颜色：和姿态徽章同一个色系，但要能在纸底上读。</summary>
        private static Color StanceInk(string stance)
        {
            if (stance == "激进") return UiTheme.Bad;
            if (stance == "龟缩") return UiTheme.Info;
            return UiTheme.Ok;
        }

        private static Color PhaseColor(string phase)
        {
            if (phase == "进攻") return UiTheme.A(UiTheme.Bad, 0.95f);
            if (phase == "生产") return UiTheme.A(UiTheme.Info, 0.95f);
            return UiTheme.A(UiTheme.Ok, 0.95f);
        }

        // ---------------- 小工具 ----------------

        private static Sprite HudRounded { get { return HudUI.RoundedSprite; } }

        private Image MakePill(Transform parent, out TextMeshProUGUI label, float x, float y, string text, Color color)
        {
            var go = new GameObject("Pill", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(64f, 24f);

            var img = go.GetComponent<Image>();
            img.sprite = HudRounded;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;

            label = MakeLabel(go.transform, null, text, 15, FontStyles.Bold, UiTheme.PaperLight,
                0f, 0f, 64f, 24f, TextAnchor.MiddleCenter, true);
            return img;
        }

        private void MakeBar(Transform parent, float x, float y, float w, float h,
                             out Image fill, Color color)
        {
            var bgGo = new GameObject("BarBg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(parent, false);

            var brt = bgGo.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0f, 1f);
            brt.anchorMax = new Vector2(0f, 1f);
            brt.pivot = new Vector2(0f, 1f);
            brt.anchoredPosition = new Vector2(x, y);
            brt.sizeDelta = new Vector2(w, h);

            var bg = bgGo.GetComponent<Image>();
            bg.sprite = HudRounded;
            bg.type = Image.Type.Sliced;
            bg.color = UiTheme.A(UiTheme.PaperShade, 0.9f);   // 槽底：压深纸色
            bg.raycastTarget = false;

            var fillGo = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(bgGo.transform, false);

            var frt = fillGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;

            fill = fillGo.GetComponent<Image>();
            fill.sprite = HudRounded;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.color = color;
            fill.raycastTarget = false;
            fill.fillAmount = 0f;
        }

        private Image MakeSectionBand(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            var img = go.GetComponent<Image>();
            img.sprite = HudRounded;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            // 标题带放到最底层，避免盖住上面的文字/按钮。
            go.transform.SetAsFirstSibling();
            return img;
        }

        private void MakeRule(Transform parent, float y)
        {
            var go = new GameObject("Rule", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(Pad, y - 1f);
            rt.offsetMax = new Vector2(-Pad, y);

            var img = go.GetComponent<Image>();
            img.color = UiTheme.EdgeSoft;   // 分隔线：半透明深褐
            img.raycastTarget = false;
        }

        /// <summary>左对齐的小文本块。font 传 null 时用父级已设置的字体。</summary>
        /// <summary>
        /// 这些行会随着兵种/建筑数量变长。固定宽度下以前会被 TMP 直接裁掉（2026-12-17
        /// 自检里“建筑 主城×1 兵营×2 … 仓库×1”需要 489、框只有 488）。改成自适应缩字号，
        /// 只压缩到 9 号，避免把整行统计值截断。
        /// </summary>
        private static void FitLine(TextMeshProUGUI t, float min)
        {
            if (t == null) return;
            t.enableAutoSizing = true;
            t.fontSizeMin = min;
            t.fontSizeMax = t.fontSize;
            t.enableWordWrapping = false;
        }

        private TextMeshProUGUI MakeLabel(Transform parent, Font font, string text, int size, FontStyles style,
                               Color color, float x, float y, float w, float h,
                               TextAnchor anchor = TextAnchor.MiddleLeft, bool stretch = false)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            if (stretch)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            else
            {
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(x, y);
                rt.sizeDelta = new Vector2(w, h);
            }

            var t = go.GetComponent<TextMeshProUGUI>();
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

        private Font _font;

        public void SetFont(Font font) { _font = font; }
    }
}
