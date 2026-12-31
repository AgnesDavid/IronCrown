using System;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 启动页：背景图（等比铺满、多余裁掉）+ 标题 + 三个按钮（开始 / 设置 / 退出）+ 一行"本局配置"。
    ///
    /// 要点：
    ///   1. 背景用 RawImage + uvRect 做 cover 裁剪，任何屏幕比例都不拉伸；
    ///   2. 启动页打开期间整块屏幕都是可点击的 UI，EventSystem 会吃掉世界点击，不用额外禁用选择系统；
    ///   3. **设置能在这里直接打开**：设置面板的 Canvas 是 200，比启动页的 100 高，
    ///      所以不需要把启动页关掉；改完配置，下面那行"本局配置"会自己刷新。
    /// </summary>
    public sealed class SplashScreen : MonoBehaviour
    {
        private const string ArtPath = "Splash/empire";

        private CanvasGroup _group;
        private GameObject _canvasGo;
        private RawImage _art;
        private Texture2D _tex;
        private int _lastWidth;
        private int _lastHeight;
        private bool _fading;
        private float _fadeTime;
        private TextMeshProUGUI _summary;
        private float _summaryTimer;

        public bool IsOpen { get; private set; }
        public Action OnStart;
        public Action OnQuit;
        public Action OnOpenSettings;
        public Action OnOpenEditor;
        public Action OnOpenReplays;
        public Action OnStartTutorial;

        public void Init(Font font)
        {
            _tex = Resources.Load<Texture2D>(ArtPath);
            if (_tex == null)
            {
                Debug.LogWarning("[IronCrown] 找不到启动页背景 Resources/" + ArtPath + "，用纯色替代。");
            }

            var canvasGo = new GameObject("Splash", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            _canvasGo = canvasGo;

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;   // 压住 HUD(10)；设置面板(200) 与下拉(400) 还能盖在它上面

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            HudUI.ConfigureScaler(scaler);   // 和 HUD 同一套自适应规则（4:3 屏按宽度匹配）

            canvasGo.AddComponent<GraphicRaycaster>();

            var root = canvasGo.GetComponent<RectTransform>();
            _group = canvasGo.AddComponent<CanvasGroup>();

            // ---- 背景：铺满，全屏吃掉点击 ----
            var bgGo = new GameObject("Art", typeof(RectTransform), typeof(RawImage));
            bgGo.transform.SetParent(root, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            _art = bgGo.GetComponent<RawImage>();
            _art.texture = _tex;
            _art.color = _tex != null ? Color.white : UiTheme.SplashFallback;
            _art.raycastTarget = true;
            Fit();

            // ---- 不压暗 ----
            // 玩家明确要求"美术别被我压掉"：整屏遮罩和中段渐暗带都撤了。
            // 文字的可读性靠三件事撑住：字够大、颜色够亮、每个字都带 2px 黑投影（见 MakeText）。

            // ---- 左上角标题区（2026-12-21 玩家要求）----
            // 两张图文放左上角，格式/颜色照参考图；IronCrown + 配置摘要保留在下面。
            var valGo = MakeCornerText(root, "VeniTitle", "Veni, Vidi, Vici:", 46, font,
                UiTheme.SplashGreen, FontStyles.Italic);
            MoveCorner(valGo.rectTransform, new Vector2(86f, -80f), new Vector2(760f, 62f), font);
            // 亮绿字压在亮云上时，暖金外沿对比不够：给绿字单独加一圈深墨绿底边，
            // 仍保留 Shadow，避免“Vici”末端和云糊在一起。
            AddCrispEdge(valGo, UiTheme.SplashGreenEdge, 3.2f);
            AddEdge(valGo, UiTheme.SplashGoldEdge, 1.2f);

            var riseGo = MakeCornerText(root, "RiseTitle", "Rise of my Empire", 42, font,
                UiTheme.SplashRose, FontStyles.Italic);
            MoveCorner(riseGo.rectTransform, new Vector2(86f, -148f), new Vector2(820f, 58f), font);
            // 玫瑰色比亮云还暗；补一圈深墨绿底边（与上一行同法）后再加金边，避免大标题同云糊在一起。
            AddCrispEdge(riseGo, UiTheme.SplashGreenEdge, 2.4f);
            AddEdge(riseGo, UiTheme.SplashGoldEdge, 2f);
            // 分隔线原来 -212 掉进身前云海，和背景融在一起；挪到第二行正下方 6px。
            MakeCornerRule(root, "TitleEdge", new Vector2(86f, -216f), 760f,
                UiTheme.SplashRule);

            var title = MakeCornerText(root, "Title", "IronCrown", 46, font,
                UiTheme.InkOnDark, FontStyles.Bold);
            // IronCrown 回到原先的居中标题位置（玩家要求：删掉或恢复原位，保留原位）
            title.alignment = TextAlignmentOptions.Center;
            title.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            title.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            title.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            title.rectTransform.anchoredPosition = new Vector2(0f, 232f);
            title.rectTransform.sizeDelta = new Vector2(1600f, 116f);
            title.fontSize = 96f;
            // 2026-12-29：去掉深色底板，恢复原来的直接压美术；用深墨绿 + 金色双层描边保证清晰。
            AddCrispEdge(title, UiTheme.SplashGreenEdge, 3.2f);
            AddEdge(title, UiTheme.SplashGoldEdge, 2.0f);
            MakeRule(root, new Vector2(0f, 170f), 300f);

            // 本局配置放到标题下方，保持左上角信息块；不再占屏幕中央。
            bool touch = DeviceInput.IsTouch;
            var summary = MakeCornerText(root, "Summary", "", touch ? 20 : 16, font,
                UiTheme.InkOnDark, FontStyles.Bold);
            _summary = summary;
            _summary.alignment = TextAlignmentOptions.Center;
            _summary.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _summary.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _summary.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _summary.rectTransform.anchoredPosition = new Vector2(0f, 166f);
            _summary.rectTransform.sizeDelta = new Vector2(1600f, 30f);
            AddCrispEdge(_summary, UiTheme.SplashGreenEdge, 1.5f);
            AddEdge(_summary, UiTheme.SplashGoldEdge, 0.9f);

            // ---- 按钮区：三行同宽 420，左边缘对齐成一条竖线 ----
            MakeButton(root, "开 始 游 戏", touch ? new Vector2(0f, 58f) : new Vector2(0f, 62f),
                touch ? new Vector2(520f, 96f) : new Vector2(420f, 74f), font,
                UiTheme.SplashButtonStart, touch ? 34 : 30, () =>
                {
                    if (OnStart != null) OnStart();
                    Close();
                });

            if (touch)
            {
                // Android：按钮放大到约 44dp。2026-12-31 用户反馈"没有地图编辑器这一选项"：
                // 三个次级按钮并排（每格 164，三格 + 两处 14 间距 = 520），和上下两行同宽。
                // 编辑器已补触摸输入（单指绘制、双指平移/缩放），不再只当桌面工具藏起来。
                MakeButton(root, "设  置", new Vector2(-178f, -44f), new Vector2(164f, 96f), font,
                    UiTheme.SplashButton, 22, () =>
                    {
                        if (OnOpenSettings != null) OnOpenSettings();
                    }, UiTheme.Ink);

                MakeButton(root, "回  放", new Vector2(0f, -44f), new Vector2(164f, 96f), font,
                    UiTheme.SplashButton, 22, () =>
                    {
                        if (OnOpenReplays != null) OnOpenReplays();
                    }, UiTheme.Ink);

                MakeButton(root, "地图编辑", new Vector2(178f, -44f), new Vector2(164f, 96f), font,
                    UiTheme.SplashButton, 22, () =>
                    {
                        if (OnOpenEditor != null) OnOpenEditor();
                        Close();
                    }, UiTheme.Ink);

                MakeButton(root, "退  出", new Vector2(0f, -176f), new Vector2(520f, 96f), font,
                    UiTheme.SplashButtonQuiet, 26, () =>
                    {
                        if (OnQuit != null) OnQuit();
                    }, UiTheme.Ink);
            }
            else
            {
                // 一行三个：设置 / 回放 / 地图编辑。总宽 3×132 + 2×12 = 420，和上下两行对齐。
                // 对局设置已经收进「设置」页，主菜单不再重复放一个「对局」按钮（2026-12-17 玩家要求）。
                MakeButton(root, "设  置", new Vector2(-144f, -18f), new Vector2(132f, 56f), font,
                    UiTheme.SplashButton, 18, () =>
                    {
                        if (OnOpenSettings != null) OnOpenSettings();
                    }, UiTheme.Ink);

                MakeButton(root, "回  放", new Vector2(0f, -18f), new Vector2(132f, 56f), font,
                    UiTheme.SplashButton, 18, () =>
                    {
                        if (OnOpenReplays != null) OnOpenReplays();
                    }, UiTheme.Ink);

                MakeButton(root, "地图编辑", new Vector2(144f, -18f), new Vector2(132f, 56f), font,
                    UiTheme.SplashButton, 16, () =>
                    {
                        if (OnOpenEditor != null) OnOpenEditor();
                        Close();
                    }, UiTheme.Ink);

                MakeButton(root, "退  出", new Vector2(0f, -152f), new Vector2(420f, 52f), font,
                    UiTheme.SplashButtonQuiet, 22, () =>
                    {
                        if (OnQuit != null) OnQuit();
                    }, UiTheme.Ink);

                // 教程入口：做成一条"细条"，不跟上面四行抢视觉重量。
                // 第一次玩的人会去找"怎么玩"，所以它必须在主菜单看得见。
                MakeButton(root, "第一次玩？点这里走一遍教程（约 1 分钟）", new Vector2(0f, -100f), new Vector2(420f, 34f), font,
                    UiTheme.SplashButtonHint, 16, () =>
                    {
                        if (OnStartTutorial != null) OnStartTutorial();
                        Close();
                    }, UiTheme.Ink);
            }

            // 底部原来还有一行快捷键提示和版本号 —— 玩家说"压在亮背景上根本看不见，也没必要"，
            // 撤掉。快捷键在设置里能查，版本号进游戏后没有信息价值。

            // 版本号：右下角一小条。玩家之前说"压在亮背景上根本看不见"，所以垫半透明底再写。
            // 为什么又要它：没有版本号就分不清朋友跑的是哪个包（日志、回放、报错都对不上）。
            var verBg = new GameObject("VersionPill", typeof(RectTransform), typeof(Image));
            verBg.transform.SetParent(root, false);
            var vrt = verBg.GetComponent<RectTransform>();
            vrt.anchorMin = new Vector2(1f, 0f);
            vrt.anchorMax = new Vector2(1f, 0f);
            vrt.pivot = new Vector2(1f, 0f);
            vrt.anchoredPosition = new Vector2(-18f, 16f);
            vrt.sizeDelta = new Vector2(260f, 30f);

            var vimg = verBg.GetComponent<Image>();
            vimg.sprite = HudUI.RoundedSprite;
            vimg.type = Image.Type.Sliced;
            vimg.color = UiTheme.A(UiTheme.Paper, 0.94f);
            vimg.raycastTarget = false;

            var ver = MakeText(verBg.transform, VersionInfo.Text, touch ? 18 : 15, Vector2.zero, new Vector2(244f, 26f), font);
            ver.gameObject.name = "Version";
            ver.color = UiTheme.Ink;

            IsOpen = true;
            RefreshSummary();
            Fit();
        }

        private void Update()
        {
            if (_lastWidth != Screen.width || _lastHeight != Screen.height) Fit();

            if (!IsOpen || _fading) return;

            // 设置面板可能改了地图/规模/难度：每 0.25 秒刷一次摘要，够快又不浪费
            _summaryTimer -= Time.unscaledDeltaTime;
            if (_summaryTimer <= 0f)
            {
                _summaryTimer = 0.25f;
                RefreshSummary();
            }
        }

        /// <summary>把"这一局会怎么开"写清楚：地图 / 规模 / 难度 / 尺寸。</summary>
        private void RefreshSummary()
        {
            if (_summary == null) return;

            // 地图名可能来自"内置图"或"编辑器存档"，统一由 SettingsPanel 决定
            string map = SettingsPanel.CurrentMapName();
            string scale = "×" + GameSettings.ResourceScale.ToString("0.#") + " 起始资源";
            string[] diff = GameSettings.DifficultyNames;
            string mode = GameSettings.ModeLabel;

            string text;
            if (GameSettings.IsStandardMode)
            {
                // 自定义图有自己的尺寸，这一栏就别再显示地图尺寸设置，免得自相矛盾
                bool custom = GameSettings.MapPreset >= MapLibrary.Count;
                string size = custom ? "" : "   ·   " + GameSettings.MapSizeValue + "×" + GameSettings.MapSizeValue;
                text = "本局：" + map + "   ·   " + mode
                       + "   ·   敌方 AI " + diff[Mathf.Clamp(GameSettings.SideDifficulties[1], 0, 2)]
                       + size
                       + "   ·   " + scale;
            }
            else
            {
                // 新模式不沿用旧地图预设：显示真实将使用的自动尺寸，避免摘要与开局不一致。
                int autoSize = MapLibrary.MultiSideSize(GameSettings.Sides, GameSettings.SideCounts,
                    GameSettings.MapSizeValue);
                bool customMap = SettingsPanel.CurrentMultiMapAvailable();
                var sb = new System.Text.StringBuilder();
                sb.Append("本局：");
                if (customMap)
                    sb.Append(SettingsPanel.CurrentMultiMapName());
                else
                    sb.Append("自动平衡图 ").Append(autoSize).Append('×').Append(autoSize);
                sb.Append("   ·   ").Append(mode).Append("   ·   AI难度 ");
                string[] shortSide = { "蓝", "红", "紫" };
                for (int s = 0; s < Mathf.Clamp(GameSettings.Sides, 2, 3); s++)
                {
                    if (s > 0) sb.Append(" / ");
                    sb.Append(shortSide[s]);
                    if (s == 0 && GameSettings.SideCounts[0] <= 1) sb.Append("（你）");
                    else sb.Append(diff[Mathf.Clamp(GameSettings.SideDifficulties[s], 0, 2)]);
                }
                sb.Append("   ·   ").Append(scale);
                text = sb.ToString();
            }

            if (_summary.text != text) _summary.text = text;
        }

        private void LateUpdate()
        {
            if (!_fading) return;

            _fadeTime += Time.unscaledDeltaTime;
            _group.alpha = Mathf.Clamp01(1f - _fadeTime / 0.35f);
            if (_fadeTime >= 0.35f)
            {
                _fading = false;
                IsOpen = false;
                // 只关掉启动页这块 Canvas，不能关 gameObject ——
                // 这个组件和 BattleBootstrap 挂在同一个对象上，关掉它整个游戏就停了
                if (_canvasGo != null) _canvasGo.SetActive(false);
            }
        }

        public void Close()
        {
            if (!IsOpen || _fading) return;
            _fading = true;
            _fadeTime = 0f;
        }

        /// <summary>从游戏里"返回主菜单"：重新显示启动页（淡入、刷新摘要）。</summary>
        public void Open()
        {
            if (_canvasGo == null) return;

            _fading = false;
            _fadeTime = 0f;
            if (_group != null) _group.alpha = 1f;

            IsOpen = true;
            _canvasGo.SetActive(true);
            _canvasGo.transform.SetAsLastSibling();
            RefreshSummary();
            Fit();
        }

        /// <summary>
        /// 背景美术：**等比铺满整屏**（cover），裁右边、保留左边的主体。
        ///
        /// 中途试过"横幅"（不铺满，只占中间一条），结果 Init 时画布尺寸还没算出来，
        /// sizeDelta 被算成 0，整张图直接不显示 —— 玩家看到的就是一片黑。已撤回。
        ///
        /// 清晰度不从布局上解决：素材只有 1280×555，铺满 2560 宽必然要放大。
        /// 所以资源本身换成了 2048 宽（`empire.jpg`，Lanczos 放大 + 轻锐化），
        /// 这里只需要 1.25 倍放大，比原来的 2.9 倍清楚得多。
        /// </summary>
        private void Fit()
        {
            _lastWidth = Screen.width;
            _lastHeight = Screen.height;
            if (_art == null || _tex == null || _lastHeight <= 0) return;

            // 回到"铺满"：四个锚点拉伸，不依赖父级尺寸算出来的具体数值
            var rt = _art.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            float screenAspect = (float)_lastWidth / _lastHeight;
            float imageAspect = (float)_tex.width / Mathf.Max(1, _tex.height);

            if (imageAspect > screenAspect)
            {
                // 图比屏幕宽：横向裁。**裁右边、保留左边** —— 主体（骑士、旗帜、城门）在左侧。
                float w = screenAspect / imageAspect;
                _art.uvRect = new Rect(0f, 0f, w, 1f);
            }
            else
            {
                float h = imageAspect / screenAspect;
                _art.uvRect = new Rect(0f, (1f - h) * 0.5f, 1f, h);
            }
        }

        // ---------------- 小工具 ----------------

        private static void MakeRule(Transform parent, Vector2 pos, float width)
        {
            var go = new GameObject("Rule", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(width, 2f);

            var img = go.GetComponent<Image>();
            img.color = UiTheme.SplashRule;
            img.raycastTarget = false;
        }

        private static TextMeshProUGUI MakeText(Transform parent, string content, int size, Vector2 pos, Vector2 sizeDelta,
                                     Font font)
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
            UiTheme.StyleDeepTextShadow(shadow, 2f, -2f);

            return t;
        }

        private static TextMeshProUGUI MakeCornerText(Transform parent, string name, string content, int size,
                                                      Font font, Color color, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);

            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.text = content;
            t.color = color;
            t.fontStyle = style;
            t.alignment = TextAlignmentOptions.TopLeft;
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            var shadow = go.GetComponent<Shadow>();
            UiTheme.StyleDeepTextShadow(shadow, 2f, -2f);
            return t;
        }

        private static void MoveCorner(RectTransform rt, Vector2 pos, Vector2 size, Font font)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        private static void AddEdge(TextMeshProUGUI text, Color color, float distance)
        {
            if (text == null) return;
            var edge = text.gameObject.AddComponent<Outline>();
            edge.effectColor = color;
            edge.effectDistance = new Vector2(distance, -distance);
        }

        private static void AddCrispEdge(TextMeshProUGUI text, Color color, float distance)
        {
            // 单个 Outline 只会向右下偏移，这里补一个反方向的深色边，让绿色字的
            // 四边都有底线，尤其避免 "Vici" 最後的細笔画落在雲上不清。
            if (text == null) return;
            var a = text.gameObject.AddComponent<Outline>();
            a.effectColor = color;
            a.effectDistance = new Vector2(distance, -distance);
            var b = text.gameObject.AddComponent<Outline>();
            b.effectColor = color;
            b.effectDistance = new Vector2(-distance, distance);
        }

        private static void MakeCornerRule(Transform parent, string name, Vector2 pos, float width, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(width, 2f);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        private static void MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, Font font,
                                       Color color, int fontSize, Action onClick, Color? textColor = null)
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
            // 深色按钮（开始游戏）不能用 1.35× 的提亮：会把米白字的对比度从 5.45 拉低到 4.9 以下。
            if (color.grayscale < 0.5f) UiTheme.StyleButton(btn);
            else UiTheme.StyleButtonOnDark(btn);
            btn.onClick.AddListener(() => onClick());

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            var t = textGo.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = fontSize;
            t.text = label;
            t.alignment = TextAlignmentOptions.Center;
            t.color = textColor ?? UiTheme.InkOnDark;
            t.raycastTarget = false;
        }
    }
}
