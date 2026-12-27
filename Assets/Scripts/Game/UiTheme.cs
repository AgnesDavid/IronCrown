using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 全局界面色板（羊皮纸主题）。
    ///
    /// 为什么要集中到一处：这套 UI 的颜色原来散在十几个文件里、每个文件自己写一遍
    /// `new Color(0.30f, 0.27f, 0.22f)`，改一次主题要翻十几处，还必然漏掉两处
    /// （2026-12 从深色改成羊皮纸就吃了这个亏：设置/参数面板改了，HUD/地图编辑器/回放还是黑的）。
    /// 现在只有这一个文件定义"纸、墨、边、强调色"，其余文件全部引用这里。
    ///
    /// 三条规则（改配色时别破坏）：
    ///   1. **纸只用暖色**（R ≥ G > B），墨只用暖黑。任何 R≈G>B 的灰都会让画面变"电子感"；
    ///   2. 文字**只用 Ink 系列**（深墨），不要在纸上写亮色 —— 亮色字只有落在 3D 场景/深色底上才用；
    ///   3. 语义色（OK/Warn/Bad）压暗过，保证在纸底上的对比度 ≥ 4.5:1。
    ///
    /// 参考：AoE2 DE 的羊皮纸面板 + 常见"纸与墨"配色（#f5f0e0 / #e0ce9a / #2f270e）。
    /// </summary>
    public static class UiTheme
    {
        // ---------------- 纸 ----------------

        /// <summary>最亮的一层：输入框、悬停态、卡片内页。</summary>
        public static readonly Color PaperLight = new Color(0.953f, 0.918f, 0.827f, 1f);

        /// <summary>主纸色，和参数面板/设置面板一直是同一个值（0.885, 0.835, 0.695）。</summary>
        public static readonly Color Paper = new Color(0.885f, 0.835f, 0.695f, 1f);

        /// <summary>压深一档：按钮常态、条带、进度槽底。</summary>
        public static readonly Color PaperDeep = new Color(0.812f, 0.753f, 0.604f, 1f);

        /// <summary>再深一档：按钮按下、分隔、血条槽。</summary>
        public static readonly Color PaperShade = new Color(0.725f, 0.659f, 0.498f, 1f);

        /// <summary>描边/分隔线的深褐。</summary>
        public static readonly Color Edge = new Color(0.478f, 0.361f, 0.180f, 1f);

        /// <summary>同上的半透明版，用在极细的分隔线上。</summary>
        public static readonly Color EdgeSoft = new Color(0.478f, 0.361f, 0.180f, 0.42f);

        // ---------------- 墨 ----------------

        /// <summary>正文墨色。纸底上的一切文字默认都是它。</summary>
        public static readonly Color Ink = new Color(0.169f, 0.129f, 0.078f, 1f);

        /// <summary>次要文字：单位说明、时间、收入。</summary>
        public static readonly Color InkSoft = new Color(0.353f, 0.271f, 0.149f, 1f);

        /// <summary>更淡：禁用、占位、提示。</summary>
        public static readonly Color InkFaint = new Color(0.494f, 0.416f, 0.282f, 1f);

        /// <summary>**只**用在 3D 场景里的文字（单位头顶、世界空间标注）：那里底色是地形，必须亮字 + 深描边。</summary>
        public static readonly Color InkOnDark = new Color(0.960f, 0.940f, 0.880f, 1f);

        // ---------------- 语义 ----------------

        /// <summary>标题、强调线、当前选中。</summary>
        public static readonly Color Accent = new Color(0.545f, 0.353f, 0.118f, 1f);

        /// <summary>金币/高亮。</summary>
        public static readonly Color Gold = new Color(0.690f, 0.486f, 0.118f, 1f);

        /// <summary>成功/满血/可造。</summary>
        public static readonly Color Ok = new Color(0.235f, 0.396f, 0.165f, 1f);

        /// <summary>警告/将满/中等血量。</summary>
        public static readonly Color Warn = new Color(0.510f, 0.320f, 0.042f, 1f);

        /// <summary>危险/残血/不可造。</summary>
        public static readonly Color Bad = new Color(0.592f, 0.196f, 0.122f, 1f);

        /// <summary>信息/我方。</summary>
        public static readonly Color Info = new Color(0.184f, 0.361f, 0.525f, 1f);

        // ---------------- 队伍 ----------------

        public static readonly Color TeamPlayer = new Color(0.184f, 0.361f, 0.561f, 1f);
        public static readonly Color TeamAlly = new Color(0.180f, 0.435f, 0.400f, 1f);
        public static readonly Color TeamFoe = new Color(0.592f, 0.216f, 0.161f, 1f);
        /// <summary>第三方（紫方）。用于设置面板和后续的渲染/小地图配色。</summary>
        public static readonly Color TeamFoe2 = new Color(0.430f, 0.285f, 0.620f, 1f);

        /// <summary>模态遮罩：整个界面唯一允许的纯黑（不透明度 0.55）。</summary>
        public static readonly Color Scrim = new Color(0f, 0f, 0f, 0.55f);

        /// <summary>直接叠在战场上的状态/标题底板：深色半透明，亮色字在上面保持可读。</summary>
        public static readonly Color HudPlate = new Color(0.035f, 0.045f, 0.06f, 0.62f);

        /// <summary>设置/规则这类高信息密度模态窗的遮罩，比普通模态再压暗一档。</summary>
        public static readonly Color WindowScrim = new Color(0f, 0f, 0f, 0.62f);

        // ---------------- 表面 / 行 ----------------

        /// <summary>模态窗主体：接近不透明的纸色。</summary>
        public static readonly Color PanelFill = A(Paper, 0.99f);

        /// <summary>设置行 / 模式条的普通底色。比主纸略暗，避免整块面板像一张白纸。</summary>
        public static readonly Color RowSurface = new Color(0.875f, 0.820f, 0.675f, 0.95f);

        /// <summary>隔行/强调行的底色。</summary>
        public static readonly Color RowSurfaceAlt = new Color(0.845f, 0.785f, 0.640f, 0.95f);

        /// <summary>下拉列表、卡片内页等浮起表面。</summary>
        public static readonly Color SurfaceRaised = new Color(0.905f, 0.860f, 0.725f, 0.99f);

        /// <summary>下拉行未选中底色：极淡的暖墨。</summary>
        public static readonly Color RowTint = new Color(0.10f, 0.07f, 0.03f, 0.05f);

        /// <summary>下拉当前项底色。</summary>
        public static readonly Color RowSelected = new Color(0.62f, 0.44f, 0.20f, 0.95f);

        /// <summary>滚动条槽 / 滑块。</summary>
        public static readonly Color ScrollTrack = new Color(0.72f, 0.66f, 0.50f, 0.85f);
        public static readonly Color ScrollHandle = new Color(0.55f, 0.39f, 0.16f, 1f);

        // ---------------- 组件 ----------------

        /// <summary>设置底部“规则与数据 / 自定义参数”按钮的暖纸色。</summary>
        public static readonly Color ButtonNeutral = new Color(0.800f, 0.720f, 0.560f, 1f);
        /// <summary>“恢复默认”这类次级按钮。</summary>
        public static readonly Color ButtonMuted = new Color(0.760f, 0.690f, 0.540f, 1f);
        /// <summary>“关闭”这类最弱按钮。</summary>
        public static readonly Color ButtonQuiet = new Color(0.720f, 0.620f, 0.420f, 1f);

        /// <summary>输入框聚焦时的纸色。</summary>
        public static readonly Color InputFocusBg = new Color(0.995f, 0.965f, 0.870f, 1f);
        /// <summary>输入框光标 / 选区。</summary>
        public static readonly Color Caret = new Color(0.45f, 0.26f, 0.06f, 1f);
        public static readonly Color Selection = new Color(0.72f, 0.55f, 0.26f, 0.35f);

        /// <summary>标题、副标题、正文强标签、数值和箭头。</summary>
        public static readonly Color Heading = new Color(0.34f, 0.19f, 0.05f, 1f);
        public static readonly Color Subheading = new Color(0.45f, 0.35f, 0.20f, 1f);
        public static readonly Color SectionHeading = new Color(0.42f, 0.27f, 0.10f, 1f);
        public static readonly Color BodyStrong = new Color(0.20f, 0.14f, 0.07f, 1f);
        public static readonly Color ValueText = new Color(0.40f, 0.22f, 0.04f, 1f);
        public static readonly Color SubtleText = new Color(0.45f, 0.35f, 0.20f, 0.95f);
        public static readonly Color Chevron = new Color(0.45f, 0.35f, 0.22f, 1f);
        public static readonly Color DirtyValue = new Color(0.72f, 0.36f, 0.04f, 1f);

        /// <summary>面板投影 / 文字投影 / 分隔线。</summary>
        public static readonly Color ShadowPanel = new Color(0f, 0f, 0f, 0.65f);
        public static readonly Color ShadowDeep = new Color(0f, 0f, 0f, 0.80f);
        public static readonly Color ShadowSoft = new Color(0.42f, 0.33f, 0.18f, 0.30f);
        public static readonly Color Divider = new Color(0.50f, 0.33f, 0.12f, 0.45f);
        public static readonly Color DividerSoft = new Color(0.50f, 0.33f, 0.12f, 0.35f);
        public static readonly Color DividerInk = new Color(0.42f, 0.36f, 0.26f, 0.45f);
        public static readonly Color SectionMark = new Color(0.50f, 0.33f, 0.12f, 0.95f);

        // ---------------- 战报（结算页专用深色视觉） ----------------

        public static readonly Color ResultBg = new Color(0.055f, 0.066f, 0.085f, 0.985f);
        public static readonly Color ResultCard = new Color(0.105f, 0.125f, 0.160f, 0.98f);
        public static readonly Color ResultLine = new Color(1f, 1f, 1f, 0.10f);
        public static readonly Color ResultText = new Color(0.95f, 0.93f, 0.86f, 1f);
        public static readonly Color ResultMuted = new Color(0.65f, 0.69f, 0.75f, 1f);
        public static readonly Color ResultGold = new Color(0.95f, 0.77f, 0.38f, 1f);
        public static readonly Color ResultWin = new Color(0.96f, 0.79f, 0.40f, 1f);
        public static readonly Color ResultLose = new Color(0.84f, 0.37f, 0.31f, 1f);
        public static readonly Color ResultDraw = new Color(0.66f, 0.69f, 0.73f, 1f);
        public static readonly Color ResultHeadBand = new Color(1f, 1f, 1f, 0.06f);
        public static readonly Color ResultRowEven = new Color(1f, 1f, 1f, 0.055f);
        public static readonly Color ResultRowOdd = new Color(1f, 1f, 1f, 0.018f);
        public static readonly Color ResultQuit = new Color(0.23f, 0.11f, 0.13f, 1f);
        public static readonly Color ResultInk = new Color(0.07f, 0.075f, 0.09f, 1f);
        public static readonly Color ResultShadow = new Color(0f, 0f, 0f, 0.55f);

        // ---------------- 启动页美术专用 ----------------

        public static readonly Color SplashGreen = new Color(0.52f, 0.90f, 0.35f, 1f);
        public static readonly Color SplashGreenEdge = new Color(0.06f, 0.16f, 0.08f, 0.92f);
        public static readonly Color SplashGoldEdge = new Color(0.98f, 0.90f, 0.45f, 0.55f);
        public static readonly Color SplashRose = new Color(0.56f, 0.18f, 0.32f, 1f);
        public static readonly Color SplashRule = new Color(0.95f, 0.82f, 0.48f, 0.50f);
        public static readonly Color SplashFallback = new Color(0.10f, 0.12f, 0.16f, 1f);
        public static readonly Color SplashButtonStart = new Color(0.34f, 0.54f, 0.33f, 0.97f);
        public static readonly Color SplashButton = new Color(0.90f, 0.85f, 0.72f, 0.96f);
        public static readonly Color SplashButtonQuiet = new Color(0.86f, 0.80f, 0.66f, 0.96f);
        public static readonly Color SplashButtonHint = new Color(0.93f, 0.89f, 0.78f, 0.96f);
        /// <summary>启动页出现前的遮底与“载入中”文字，避免白闪。</summary>
        public static readonly Color LoadingBg = new Color(0.10f, 0.12f, 0.10f, 1f);
        public static readonly Color LoadingText = new Color(0.85f, 0.78f, 0.60f, 1f);

        // ---------------- 世界内覆盖层 ----------------

        /// <summary>地图编辑器的选中环和多选框，亮绿是为了在草地/雪地上都可见。</summary>
        public static readonly Color OverlaySelect = new Color(0.48f, 1f, 0.62f, 0.96f);
        public static readonly Color WorldSelectFill = new Color(0.35f, 1f, 0.55f, 0.15f);
        public static readonly Color WorldSelectLine = new Color(0.35f, 1f, 0.55f, 0.80f);
        public static readonly Color PlacementValid = new Color(0.35f, 1f, 0.55f, 0.32f);
        public static readonly Color PlacementInvalid = new Color(1f, 0.35f, 0.30f, 0.32f);
        public static readonly Color OverlayTeamPlayer = new Color(0.25f, 0.48f, 0.88f, 0.96f);
        public static readonly Color OverlayTeamFoe = new Color(0.82f, 0.28f, 0.22f, 0.96f);
        public static readonly Color OverlayTeamFoe2 = new Color(0.55f, 0.30f, 0.78f, 0.96f);

        // ---------------- 小地图地形（地图表现，不属于纸/墨界面） ----------------

        public static readonly Color MapGrass = new Color(0.42f, 0.50f, 0.32f);
        public static readonly Color MapMountain = new Color(0.45f, 0.42f, 0.36f);
        public static readonly Color MapWater = new Color(0.30f, 0.42f, 0.52f);
        public static readonly Color MapForest = new Color(0.28f, 0.40f, 0.26f);
        public static readonly Color MapMarsh = new Color(0.48f, 0.44f, 0.32f);
        public static readonly Color MapRoad = new Color(0.62f, 0.57f, 0.44f);

        // ---------------- 世界空间血条/名字（3D 地形底，必须亮字 + 深投影） ----------------

        public static readonly Color WorldNamePlayer = new Color(0.78f, 0.90f, 1.00f, 0.95f);
        public static readonly Color WorldNameEnemy = new Color(1.00f, 0.74f, 0.70f, 0.95f);
        public static readonly Color WorldNameEnemy2 = new Color(0.86f, 0.76f, 1.00f, 0.95f);
        public static readonly Color WorldBarBack = new Color(0.04f, 0.05f, 0.07f, 0.80f);
        public static readonly Color WorldHpInk = new Color(1f, 1f, 1f, 0.95f);
        public static readonly Color WorldHpOk = new Color(0.35f, 0.82f, 0.40f, 0.95f);
        public static readonly Color WorldHpWarn = new Color(0.92f, 0.72f, 0.28f, 0.95f);
        public static readonly Color WorldHpBad = new Color(0.90f, 0.32f, 0.28f, 0.95f);
        public static readonly Color WorldResGold = new Color(1.00f, 0.86f, 0.35f, 1f);
        public static readonly Color WorldResWood = new Color(0.55f, 0.90f, 0.50f, 1f);
        public static readonly Color WorldResOther = new Color(0.80f, 0.83f, 0.88f, 1f);
        public static readonly Color WorldTextShadow = new Color(0f, 0f, 0f, 0.90f);

        // ---------------- 字号（只做语义档位，不强制每个面板都用整数档） ----------------

        public const int FontTitle = 30;
        public const int FontSection = 15;
        public const int FontBody = 17;
        public const int FontValue = 16;
        public const int FontCaption = 14;
        public const int FontTiny = 12;

        /// <summary>
        /// 资源图标色（富文本用）。纸底上必须压暗，否则亮金/亮绿在米色纸上糊成一片。
        /// 顺序：金 / 木 / 食 / 石 / 人，和 `TopBar.Glyphs` 一致。
        /// </summary>
        public static readonly string[] ResourceHex = { "#72550D", "#355D23", "#844515", "#4F5460", "#2F5580" };

        // ---------------- 工具 ----------------

        /// <summary>换透明度，保留 RGB。</summary>
        public static Color A(Color c, float a)
        {
            c.a = a;
            return c;
        }

        /// <summary>纸色 + 指定不透明度（HUD 面板常用 0.94~0.97，透出一点地形才有"摆在战场上"的感觉）。</summary>
        public static Color PaperA(float a = 0.96f)
        {
            return A(Paper, a);
        }

        /// <summary>按 k 压暗（k=1 不变，k&lt;1 更深）。</summary>
        public static Color Darken(Color c, float k)
        {
            return new Color(c.r * k, c.g * k, c.b * k, c.a);
        }

        /// <summary>
        /// 把纸"染"上一档语义色：底色仍是纸（保住可读性），只是偏向红/绿/蓝。
        ///
        /// 为什么需要：羊皮纸底上不能直接铺纯红/纯绿的色块再写深墨字（对比度不够），
        /// 但"进攻=红、撤退=蓝、可造=绿"这套语义又不能丢 —— 用纸色混 25~35% 的语义色，
        /// 结果是"玫瑰纸/薄荷纸/雾蓝纸"，深墨字照样清楚，语义也还在。
        /// </summary>
        public static Color Tinted(Color c, float k = 0.30f)
        {
            var m = Color.Lerp(Paper, c, k);
            m.a = 1f;
            return m;
        }

        /// <summary>
        /// 把一张 `Image` 变成纸卡片：九宫格圆角 + 纸色 + 深褐描边。
        ///
        /// 描边用 uGUI 的 `Outline` 复制四个偏移顶点实现（1~2 px 就够），
        /// 比另外叠一个更大的深色 Image 省一层节点，也不会打乱现有布局。
        /// </summary>
        public static void Card(Image img, float alpha = 0.96f, bool outline = true)
        {
            if (img == null) return;
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = PaperA(alpha);
            img.raycastTarget = false;

            if (!outline) return;
            var edge = img.GetComponent<Outline>();
            if (edge == null) edge = img.gameObject.AddComponent<Outline>();
            edge.effectColor = A(Edge, 0.55f);
            edge.effectDistance = new Vector2(1f, -1f);
        }

        /// <summary>
        /// 按钮的统一过渡：常态白（不改变底图颜色）、悬停微亮、按下压深。
        ///
        /// 为什么不用原来那套 1.35/1.9 的放大：那是在**深色底**上用来提亮的，
        /// 放到米色纸上会直接烧成白块，按下去反而变亮，手感是反的。
        /// </summary>
        public static void StyleButton(Button btn)
        {
            if (btn == null) return;
            var c = btn.colors;
            c.normalColor = Color.white;
            c.highlightedColor = new Color(1.06f, 1.04f, 0.98f, 1f);
            c.pressedColor = new Color(0.86f, 0.82f, 0.74f, 1f);
            c.selectedColor = Color.white;
            c.disabledColor = new Color(0.78f, 0.76f, 0.72f, 0.55f);
            c.fadeDuration = 0.06f;
            btn.colors = c;
        }

        /// <summary>
        /// 深色 / 美术底上的按钮过渡：那里需要用提亮来判断悬停与按下；
        /// 纸底按钮不要用它，否则会亮成一块白斑（见 StyleButton 的说明）。
        /// </summary>
        public static void StyleButtonOnDark(Button btn)
        {
            if (btn == null) return;
            var c = btn.colors;
            c.normalColor = Color.white;
            c.highlightedColor = new Color(1.35f, 1.35f, 1.40f, 1f);
            c.pressedColor = new Color(1.60f, 1.60f, 1.70f, 1f);
            c.selectedColor = Color.white;
            c.disabledColor = new Color(0.68f, 0.68f, 0.68f, 0.50f);
            c.fadeDuration = 0.06f;
            btn.colors = c;
        }

        /// <summary>统一的输入框交互色：光标、选区、占位提示。</summary>
        public static void StyleInput(TMP_InputField input)
        {
            if (input == null) return;
            input.customCaretColor = true;
            input.caretColor = Caret;
            input.selectionColor = Selection;
            if (input.placeholder != null) input.placeholder.color = InkFaint;
        }

        /// <summary>统一的滚动条槽 / 滑块颜色。</summary>
        public static void StyleScrollbar(Image track, Image handle)
        {
            if (track != null) track.color = ScrollTrack;
            if (handle != null) handle.color = ScrollHandle;
        }

        /// <summary>纸底上的暖色软投影：替代纯黑硬影，避免字在纸面上像沾了脏点。</summary>
        public static void StyleSoftTextShadow(Shadow shadow)
        {
            if (shadow == null) return;
            shadow.effectColor = ShadowSoft;
            shadow.effectDistance = new Vector2(0.6f, -0.8f);
        }

        /// <summary>深色战报 / 美术底上的干净投影。</summary>
        public static void StyleDeepTextShadow(Shadow shadow, float x = 1f, float y = -1f)
        {
            if (shadow == null) return;
            shadow.effectColor = ShadowDeep;
            shadow.effectDistance = new Vector2(x, y);
        }

        /// <summary>模态窗体的投影：统一方向与浓度。</summary>
        public static void StylePanelShadow(Shadow shadow, float y = -6f)
        {
            if (shadow == null) return;
            shadow.effectColor = ShadowPanel;
            shadow.effectDistance = new Vector2(0f, y);
        }

        /// <summary>纸底上的深墨文字：顺手把 TMP 的白色描边/阴影关掉（白字影在纸上像脏点）。</summary>
        public static void Inkify(TextMeshProUGUI t, Color color, bool bold = false)
        {
            if (t == null) return;
            t.color = color;
            if (bold) t.fontStyle = FontStyles.Bold;
            t.outlineWidth = 0f;
            t.outlineColor = Color.clear;
            var sh = t.GetComponent<Shadow>();
            if (sh != null && sh.effectColor.a > 0.5f)
            {
                // 纸底不需要重阴影；留一点点暖色投影增加层次，但不能是纯黑
                sh.effectColor = new Color(0.42f, 0.33f, 0.18f, 0.28f);
                sh.effectDistance = new Vector2(0.6f, -0.8f);
            }
        }

        /// <summary>Color → `#RRGGBB`，给富文本标签用。</summary>
        public static string Hex(Color c)
        {
            return "#" + ColorUtility.ToHtmlStringRGB(c);
        }
    }
}
