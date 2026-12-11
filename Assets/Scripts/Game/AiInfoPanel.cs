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

        private const float PanelW = 520f;
        private const float PanelH = 362f;
        private const float Pad = 16f;

        private static readonly Color PanelBg = new Color(0.055f, 0.070f, 0.095f, 0.94f);
        private static readonly Color Ink = new Color(0.92f, 0.95f, 0.99f, 1f);
        private static readonly Color Dim = new Color(0.55f, 0.61f, 0.71f, 1f);
        private static readonly Color Rule = new Color(0.45f, 0.55f, 0.70f, 0.18f);
        private static readonly Color BarBg = new Color(1f, 1f, 1f, 0.09f);

        private World _world;
        private GameObject _root;
        private bool _open;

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

        // ---- 多对手（2v2/3v3）：贴一排名次按钮，点谁看谁 ----
        // 以前只显示"找到的第一个敌方 AI"，3v3 里另外两个对手完全看不到（玩家实测）。
        private readonly System.Collections.Generic.List<SimpleAi> _foes =
            new System.Collections.Generic.List<SimpleAi>(3);
        private int _foeIndex;
        private readonly Image[] _foeChip = new Image[3];
        private readonly TextMeshProUGUI[] _foeChipText = new TextMeshProUGUI[3];
        private TextMeshProUGUI _f3Hint;

        // 颜色板：资源和顶部资源栏保持一致，减少学习成本
        private static readonly string[] ResHex = { "F5D65A", "7FD0A0", "E8A05C", "C6CBD6" };
        private static readonly string[] ResName = { "金", "木", "食", "石" };
        private static readonly Color[] DecColors =
        {
            new Color(0.92f, 0.42f, 0.36f),   // 防守
            new Color(0.95f, 0.78f, 0.35f),   // 经济
            new Color(0.45f, 0.75f, 0.95f),   // 生产
            new Color(0.55f, 0.85f, 0.55f),   // 军事
        };
        private static readonly string[] DecName = { "防守", "经济", "生产", "军事" };

        public bool IsOpen { get { return _open; } }

        /// <summary>名字必须是 AiPanel：无窗口 UI 自检按名字找它。</summary>
        public void Build(Transform canvas, Font font)
        {
            var go = new GameObject(RootName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvas, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(14f, -146f);   // 顶边贴住警报横幅下方
            rt.sizeDelta = new Vector2(PanelW, PanelH);

            var bg = go.GetComponent<Image>();
            bg.sprite = HudUI.RoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = PanelBg;
            bg.raycastTarget = false;

            // ---- 1. 标题行 ----
            _titleText = MakeLabel(go.transform, font, "敌方 AI", 17, FontStyles.Bold, Ink,
                Pad, -12f, 80f, 24f);
            _stancePill = MakePill(go.transform, out _stanceText, Pad + 80f, -11f, "均衡",
                new Color(0.30f, 0.42f, 0.55f, 0.85f));
            _phasePill = MakePill(go.transform, out _phaseText, Pad + 152f, -11f, "发展",
                new Color(0.28f, 0.38f, 0.34f, 0.85f));

            // AI 等级：难度名 + 这一局的收入倍率（收入倍率是难度真正生效的地方）
            _diffText = MakeLabel(go.transform, font, "", 11, FontStyles.Normal, Dim,
                Pad + 230f, -14f, 160f, 18f);

            _f3Hint = MakeLabel(go.transform, font, "F3 隐藏", 11, FontStyles.Normal, Dim,
                PanelW - Pad - 70f, -14f, 70f, 18f, TextAnchor.MiddleRight);

            // 对手切换：只在多 AI 的局里出现（1v1 时三个 chip 全部隐藏）
            for (int i = 0; i < _foeChip.Length; i++)
            {
                var chipGo = new GameObject("Foe" + i, typeof(RectTransform), typeof(Image));
                chipGo.transform.SetParent(go.transform, false);

                var crt = chipGo.GetComponent<RectTransform>();
                crt.anchorMin = new Vector2(0f, 1f);
                crt.anchorMax = new Vector2(0f, 1f);
                crt.pivot = new Vector2(0f, 1f);
                crt.anchoredPosition = new Vector2(PanelW - Pad - 96f + i * 32f, -11f);
                crt.sizeDelta = new Vector2(28f, 22f);

                var img = chipGo.GetComponent<Image>();
                img.sprite = HudRounded;
                img.type = Image.Type.Sliced;
                img.color = new Color(0.20f, 0.26f, 0.34f, 0.90f);
                img.raycastTarget = true;

                var btn = chipGo.AddComponent<Button>();
                btn.targetGraphic = img;
                int index = i;
                btn.onClick.AddListener(() => SelectFoe(index));

                _foeChip[i] = img;
                _foeChipText[i] = MakeLabel(chipGo.transform, font, (i + 1).ToString(), 12,
                    FontStyles.Bold, Ink, 0f, 0f, 28f, 22f, TextAnchor.MiddleCenter, true);

                chipGo.SetActive(false);
            }

            MakeRule(go.transform, -44f);

            // ---- 结论先行：一句话回答"它现在想干什么" ----
            // 2026-12-11 玩家反馈"看不清楚"：原来是 15 行小字，得自己拼出结论。
            // 现在最上面给一句人话（进攻中 / 攒兵 / 集结待命），细节仍然留在下面。
            _summaryText = MakeLabel(go.transform, font, "", 14, FontStyles.Bold, Ink,
                Pad, -50f, PanelW - Pad * 2f, 20f);

            // ---- 2. 兵力行：进度条 + 农民/出兵比例 ----
            MakeLabel(go.transform, font, "军队", 12, FontStyles.Normal, Dim, Pad, -76f, 40f, 18f);
            MakeBar(go.transform, Pad + 44f, -77f, 214f, 11f, out _armyFill,
                new Color(0.55f, 0.78f, 0.98f, 0.95f));
            _armyText = MakeLabel(go.transform, font, "0 / 0", 15, FontStyles.Bold, Ink,
                Pad + 266f, -75f, 100f, 20f);

            // 差几个才能推：把"12 / 14"翻译成玩家真正关心的那句话
            _armyHint = MakeLabel(go.transform, font, "", 12, FontStyles.Normal, Dim,
                Pad + 366f, -76f, 122f, 18f, TextAnchor.MiddleRight);

            _peasantText = MakeLabel(go.transform, font, "农民 0", 12, FontStyles.Normal, Dim,
                Pad, -98f, 120f, 18f);
            _planText = MakeLabel(go.transform, font, "", 12, FontStyles.Normal, Dim,
                Pad + 130f, -98f, 330f, 18f);

            MakeRule(go.transform, -120f);

            // ---- 3. 经济：四项分栏 + 收入 ----
            float colW = 110f;
            for (int i = 0; i < 4; i++)
            {
                float x = Pad + i * colW;
                var head = MakeLabel(go.transform, font, ResName[i], 12, FontStyles.Normal, Ink, x, -128f, 26f, 16f);
                head.color = HexColor(ResHex[i]);
                _resValue[i] = MakeLabel(go.transform, font, "0", 18, FontStyles.Bold, Ink,
                    x + 22f, -125f, 84f, 24f);
                _resIncome[i] = MakeLabel(go.transform, font, "", 11, FontStyles.Normal, Dim,
                    x + 22f, -148f, 84f, 16f);
            }

            MakeRule(go.transform, -172f);

            // ---- 4. 建筑 / 军队 / 升级 / 性格 / 决策 / 动向 ----
            // 12 号字（原来是 11）：玩家反馈"看着费劲"。行距也跟着放宽 2px。
            _buildingText = MakeLabel(go.transform, font, "", 12, FontStyles.Normal, Dim,
                Pad, -178f, PanelW - Pad * 2f, 18f);

            _armyCompText = MakeLabel(go.transform, font, "", 12, FontStyles.Normal, Dim,
                Pad, -198f, PanelW - Pad * 2f, 18f);

            _levelsText = MakeLabel(go.transform, font, "", 12, FontStyles.Normal, Dim,
                Pad, -218f, PanelW - Pad * 2f, 18f);

            // 性格：一句话人设 + 具体数字。玩家要"看出这三种到底差在哪"，
            // 只显示"激进/均衡/龟缩"三个字是不够的。
            _mottoText = MakeLabel(go.transform, font, "", 13, FontStyles.Bold, Ink,
                Pad, -240f, PanelW - Pad * 2f, 19f);

            _stanceDetailText = MakeLabel(go.transform, font, "", 12, FontStyles.Normal, Dim,
                Pad, -258f, PanelW - Pad * 2f, 18f);

            MakeLabel(go.transform, font, "决策", 12, FontStyles.Normal, Dim, Pad, -284f, 40f, 16f);
            for (int i = 0; i < 4; i++)
            {
                var seg = new GameObject("Dec" + i, typeof(RectTransform), typeof(Image));
                seg.transform.SetParent(go.transform, false);
                var srt = seg.GetComponent<RectTransform>();
                srt.anchorMin = new Vector2(0f, 1f);
                srt.anchorMax = new Vector2(0f, 1f);
                srt.pivot = new Vector2(0f, 1f);
                srt.anchoredPosition = new Vector2(Pad + 44f, -283f);
                srt.sizeDelta = new Vector2(0f, 10f);

                var img = seg.GetComponent<Image>();
                img.sprite = HudRounded;
                img.type = Image.Type.Sliced;
                img.color = DecColors[i];
                img.raycastTarget = false;
                _decFill[i] = img;

                _decValue[i] = MakeLabel(go.transform, font, "", 11, FontStyles.Normal, Dim,
                    Pad + 44f + i * 104f, -298f, 100f, 16f);
            }

            _trendText = MakeLabel(go.transform, font, "", 13, FontStyles.Normal, Ink,
                Pad, -320f, PanelW - Pad * 2f, 19f);

            _scoutText = MakeLabel(go.transform, font, "", 12, FontStyles.Normal, Dim,
                Pad, -340f, PanelW - Pad * 2f, 18f);

            go.SetActive(false);
            _root = go;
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
            if (_root != null && _root.activeSelf != open) _root.SetActive(open);
            if (open) Refresh();
        }

        private void Update()
        {
            if (_open) Refresh();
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
            _armyFill.color = ratio >= 0.99f
                ? new Color(0.55f, 0.90f, 0.60f, 0.95f)
                : new Color(0.55f, 0.78f, 0.98f, 0.95f);
            _armyText.text = s.Army + " / " + s.ArmyTarget;

            // 一句话结论（"现在在干什么"）：进攻 / 攒兵 / 集结待命
            string summary;
            Color sumInk;
            if (s.Pushing || s.AllIn)
            {
                summary = (s.AllIn ? "全军压上" : "正在进攻") + "：前线 " + s.Attackers + " 兵";
                if (s.DistToEnemy >= 0f) summary += "，距你主城 " + Mathf.RoundToInt(s.DistToEnemy) + " m";
                sumInk = new Color(0.96f, 0.58f, 0.46f);
            }
            else if (s.Army < s.ArmyTarget)
            {
                summary = "攒兵中：还差 " + (s.ArmyTarget - s.Army) + " 个就能推（" + s.Army + "/" + s.ArmyTarget + "）";
                sumInk = new Color(0.78f, 0.85f, 0.96f);
            }
            else
            {
                summary = "已集结完毕，正在等时机";
                if (s.WaitToPush > 0.5f) summary += "（已等 " + Mathf.RoundToInt(s.WaitToPush) + " 秒）";
                sumInk = new Color(0.96f, 0.84f, 0.46f);
            }
            _summaryText.text = summary;
            _summaryText.color = sumInk;

            bool enough = s.ArmyTarget > 0 && s.Army >= s.ArmyTarget;
            _armyHint.text = enough ? "已够" : "还差 " + Mathf.Max(0, s.ArmyTarget - s.Army);
            _armyHint.color = enough ? new Color(0.55f, 0.90f, 0.60f) : Dim;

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
            _stanceDetailText.text = s.StanceDetail;

            // 多对手：标题带上"第几个/共几个"，右边三名次按钮点谁看谁
            if (_titleText != null)
            {
                _titleText.text = _foes.Count > 1
                    ? "敌方 AI " + (_foeIndex + 1) + "/" + _foes.Count
                    : "敌方 AI";
            }
            UpdateFoeChips();

            // 决策占比条：四段横向铺开，谁多谁长
            int t = s.TicksDefend + s.TicksEconomy + s.TicksProduction + s.TicksMilitary;
            int[] ticks = { s.TicksDefend, s.TicksEconomy, s.TicksProduction, s.TicksMilitary };
            float cursor = 0f;
            const float barW = 300f;
            for (int i = 0; i < 4; i++)
            {
                float frac = t > 0 ? (float)ticks[i] / t : 0f;
                var rt = _decFill[i].rectTransform;
                rt.anchoredPosition = new Vector2(Pad + 44f + cursor, -283f);
                rt.sizeDelta = new Vector2(Mathf.Max(0f, barW * frac - 1f), 10f);
                cursor += barW * frac;

                _decValue[i].text = DecName[i] + " " + (t > 0 ? Mathf.RoundToInt(frac * 100f) : 0) + "%";
            }

            // 动向：说清楚"在不在路上、几个人",而不是只写"正在进攻"
            string trend;
            if (s.Pushing)
            {
                trend = "<color=#F08A6A>进攻中</color>：前线 " + s.Attackers + " 兵"
                        + (s.AtHome > 0 ? "，家里留 " + s.AtHome : "");
            }
            else if (s.AllIn)
            {
                trend = "<color=#F08A6A>全军压上</color>：" + s.Attackers + " 兵在外";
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
                scout = "侦察：<color=#F0C86A>侦察兵在路上</color>"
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

            _scoutText.text = scout;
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
                _decValue[i].text = "";
                _decFill[i].rectTransform.sizeDelta = new Vector2(0f, 10f);
            }
            _buildingText.text = "";
            _armyCompText.text = "";
            _levelsText.text = "";
            _mottoText.text = "";
            _stanceDetailText.text = "";
            _trendText.text = "";
            _scoutText.text = "";
        }

        /// <summary>
        /// 敌方建筑清单："主城 ×1 Lv2　兵营 ×2 Lv1　房屋 ×5 Lv1　农场 ×4 Lv1"。
        /// 等级**一律显示**（Lv1 也显示）：这个面板的用途之一就是让玩家看清
        /// "对方到底升级了没有"，只在 &gt;1 时标出来等于让玩家自己猜。
        /// </summary>
        private string BuildingBreakdown()
        {
            if (_world == null) return "无";

            int kinds = (int)BuildingType.Warehouse + 1;
            var count = new int[kinds];
            var maxLv = new int[kinds];

            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive) continue;
                if (_world.IsAlly(Team.Player, b.Team)) continue;   // 只看敌方（含 2v2 的敌方联盟）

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
        private const string Hi = "<color=#8FD0FF>";
        private const string HiEnd = "</color>";

        /// <summary>敌方部队构成："步兵 ×12 Lv2　弓兵 ×6 Lv2　长枪兵 ×4 Lv1　骑兵 ×3 Lv1"。</summary>
        private string ArmyBreakdown()
        {
            if (_world == null) return "无";

            var count = new int[5];
            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;
                if (_world.IsAlly(Team.Player, u.Team)) continue;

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

        /// <summary>敌方某一兵种的升级等级（多人时取最高那个）。</summary>
        private int UnitLevelOf(int type)
        {
            int lv = 1;
            for (int t = 0; t < _world.PlayerCount; t++)
            {
                if (_world.IsAlly(Team.Player, (Team)t)) continue;
                int v = _world.Players[t].UnitLevel[type];
                if (v > lv) lv = v;
            }
            return lv;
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
            int d = Mathf.Clamp(GameSettings.AiDifficulty, 0, DiffNames.Length - 1);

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
            if (_world == null) return;

            for (int i = 0; i < _world.Ais.Count; i++)
            {
                var ai = _world.Ais[i];
                if (ai != null && _world.IsFoe(Team.Player, ai.Team)) _foes.Add(ai);
            }

            // 没有敌对 AI（编辑器试玩之类）：退回"任何非玩家 AI"，至少面板不空
            if (_foes.Count == 0)
            {
                for (int i = 0; i < _world.Ais.Count; i++)
                {
                    var ai = _world.Ais[i];
                    if (ai != null && ai.Team != Team.Player) _foes.Add(ai);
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

        /// <summary>名次按钮：选中金色、其余灰；只有一个对手时全藏起来，把位置还给 F3 提示。</summary>
        private void UpdateFoeChips()
        {
            bool multi = _foes.Count > 1;
            if (_f3Hint != null) _f3Hint.gameObject.SetActive(!multi);

            for (int i = 0; i < _foeChip.Length; i++)
            {
                bool use = multi && i < _foes.Count;
                if (_foeChip[i] != null && _foeChip[i].gameObject.activeSelf != use)
                    _foeChip[i].gameObject.SetActive(use);
                if (!use) continue;

                bool on = i == _foeIndex;
                _foeChip[i].color = on
                    ? new Color(0.78f, 0.61f, 0.33f, 0.95f)
                    : new Color(0.20f, 0.26f, 0.34f, 0.90f);
                if (_foeChipText[i] != null)
                    _foeChipText[i].color = on ? new Color(0.10f, 0.09f, 0.06f, 1f) : Dim;
            }
        }

        private static Color HexColor(string hex)
        {
            return ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : Color.white;
        }

        private static Color StanceColor(string stance)
        {
            if (stance == "激进") return new Color(0.55f, 0.26f, 0.24f, 0.90f);
            if (stance == "龟缩") return new Color(0.26f, 0.38f, 0.50f, 0.90f);
            return new Color(0.30f, 0.40f, 0.28f, 0.90f);
        }

        /// <summary>性格那一行的文字颜色：和姿态徽章同一个色系，但亮到能读。</summary>
        private static Color StanceInk(string stance)
        {
            if (stance == "激进") return new Color(0.99f, 0.66f, 0.58f);
            if (stance == "龟缩") return new Color(0.62f, 0.80f, 0.99f);
            return new Color(0.88f, 0.94f, 0.74f);
        }

        private static Color PhaseColor(string phase)
        {
            if (phase == "进攻") return new Color(0.58f, 0.28f, 0.20f, 0.90f);
            if (phase == "生产") return new Color(0.26f, 0.34f, 0.46f, 0.90f);
            return new Color(0.30f, 0.40f, 0.30f, 0.90f);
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
            rt.sizeDelta = new Vector2(64f, 22f);

            var img = go.GetComponent<Image>();
            img.sprite = HudRounded;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;

            label = MakeLabel(go.transform, null, text, 12, FontStyles.Bold, Ink,
                0f, 0f, 64f, 22f, TextAnchor.MiddleCenter, true);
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
            bg.color = BarBg;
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
            img.color = Rule;
            img.raycastTarget = false;
        }

        /// <summary>左对齐的小文本块。font 传 null 时用父级已设置的字体。</summary>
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
