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

        /// <summary>
        /// 更淡：禁用、占位、提示。
        /// 2026-12-28：旧值 0.494/0.416/0.282 在纸底只有 3.55:1，禁用字也看不清；
        /// 压深后 Paper 5.81:1 / RowSurface 5.60:1 / PaperDeep 4.71:1。
        /// 配套规则：用它标禁用态时不要再用半透明（会再掉到 4.2:1 以下）。
        /// </summary>
        public static readonly Color InkFaint = new Color(0.36f, 0.29f, 0.19f, 1f);

        /// <summary>
        /// 浅色字：深色按钮、启动页美术、以及压在地形上但带深描边的文字。
        /// 不再用来给世界标签配深色底板（2026-12-29 玩家要求去掉所有头顶底板）。
        /// </summary>
        public static readonly Color InkOnDark = new Color(0.960f, 0.940f, 0.880f, 1f);

        // ---------------- 语义 ----------------

        /// <summary>标题、强调线、当前选中。</summary>
        public static readonly Color Accent = new Color(0.545f, 0.353f, 0.118f, 1f);

        /// <summary>金币/高亮。仅作图形标记（小地图/教程圈/底线），不要当文字色。</summary>
        public static readonly Color Gold = new Color(0.690f, 0.486f, 0.118f, 1f);

        /// <summary>成功/满血/可造。</summary>
        // 2026-12-28：原值在 RowSurface 上只有 4.49:1；压深到 Paper 4.95 / RowSurface 4.78。
        public static readonly Color Ok = new Color(0.22f, 0.38f, 0.15f, 1f);

        /// <summary>警告/将满/中等血量。</summary>
        // 2026-12-28：原值在 RowSurface 上只有 4.40:1；压深到 Paper 5.04 / RowSurface 4.87。
        public static readonly Color Warn = new Color(0.48f, 0.295f, 0.03f, 1f);

        /// <summary>危险/残血/不可造。</summary>
        public static readonly Color Bad = new Color(0.592f, 0.196f, 0.122f, 1f);

        /// <summary>信息/我方。</summary>
        // 2026-12-28：原值在 AI 情报摘要带（Accent@7% 叠 Paper）只有 4.42:1，压深到整页 ≥5.1。
        public static readonly Color Info = new Color(0.16f, 0.32f, 0.47f, 1f);

        // ---------------- 队伍 ----------------

        public static readonly Color TeamPlayer = new Color(0.184f, 0.361f, 0.561f, 1f);
        public static readonly Color TeamAlly = new Color(0.180f, 0.435f, 0.400f, 1f);
        public static readonly Color TeamFoe = new Color(0.592f, 0.216f, 0.161f, 1f);
        /// <summary>第三方（紫方）。用于设置面板和后续的渲染/小地图配色。</summary>
        public static readonly Color TeamFoe2 = new Color(0.430f, 0.285f, 0.620f, 1f);

        /// <summary>模态遮罩：整个界面唯一允许的纯黑（不透明度 0.55）。</summary>
        public static readonly Color Scrim = new Color(0f, 0f, 0f, 0.55f);

        /// <summary>
        /// 2026-12-29：叠在战场上的 HUD 卡片改用浅纸色（不再是深色底板）。
        /// 透明度 0.96；配套深墨字，最坏情况（叠黑地形）对比度仍 ≥4.6。形状/描边用 OverlayCard。
        /// </summary>
        public static readonly Color HudPlate = A(Paper, 0.96f);

        /// <summary>设置/规则这类高信息密度模态窗的遮罩，比普通模态再压暗一档。</summary>
        public static readonly Color WindowScrim = new Color(0f, 0f, 0f, 0.62f);

        // ---------------- 表面 / 行 ----------------

        /// <summary>模态窗主体：接近不透明的纸色。</summary>
        public static readonly Color PanelFill = A(Paper, 0.99f);

        /// <summary>顶栏/地图编辑器顶条这类“文字压在地形上”的纸条不透明度（2026-12-28：0.95→0.97，Ok 收入更稳）。</summary>
        public const float BarPaperAlpha = 0.97f;

        /// <summary>设置行 / 模式条的普通底色。比主纸略暗，避免整块面板像一张白纸。</summary>
        public static readonly Color RowSurface = new Color(0.875f, 0.820f, 0.675f, 0.95f);

        /// <summary>隔行/强调行的底色。</summary>
        public static readonly Color RowSurfaceAlt = new Color(0.845f, 0.785f, 0.640f, 0.95f);

        /// <summary>下拉列表、卡片内页等浮起表面。</summary>
        public static readonly Color SurfaceRaised = new Color(0.905f, 0.860f, 0.725f, 0.99f);

        /// <summary>下拉行未选中底色：极淡的暖墨。</summary>
        public static readonly Color RowTint = new Color(0.10f, 0.07f, 0.03f, 0.05f);

        /// <summary>
        /// 当前页签 / 设置左页签的浅色底。未选中页签仍是 PaperDeep，靠明度差和粗体区分。
        /// 2026-12-29：F4 表头不再跟当前页签同色（玩家要“比其它行深一点”），改看 TableHeaderFill。
        /// </summary>
        public static readonly Color TabActiveFill = PaperLight;

        /// <summary>
        /// F4 表头：只比数据行（RowSurface）深一档，能和行区分开，又不会像深色横条一样跳出来。
        /// 2026-12-29 玩家明确说不要最亮纸色，也不要比行浅。
        /// </summary>
        public static readonly Color TableHeaderFill = RowSurfaceAlt;

        /// <summary>
        /// F4 数值格：比所在行（RowSurface）浅一档，但不能亮回 PaperLight。
        /// 2026-12-29 玩家要求“数字格子颜色稍微比所在行浅一点”。
        /// </summary>
        public static readonly Color TableValueFill = SurfaceRaised;

        /// <summary>下拉当前项底色：2026-12-29 改用浅色强调底配深墨字，不再使用深色选中块。</summary>
        public static readonly Color RowSelected = Tinted(Accent, 0.32f);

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
        /// <summary>
        /// 按钮禁用时叠在目标 Graphic 上的乘色（2026-12-28：旧 0.78/0.76/0.72 + 0.55 alpha 会透出地形）。
        /// 现在改为不透明、只轻微压暗：HUD 禁用标签用 Ink，对比仍 ≥5.5。
        /// </summary>
        public static readonly Color ButtonDisabledTint = new Color(0.86f, 0.86f, 0.84f, 1f);

        /// <summary>输入框聚焦时的纸色。</summary>
        public static readonly Color InputFocusBg = new Color(0.995f, 0.965f, 0.870f, 1f);
        /// <summary>输入框光标 / 选区。</summary>
        public static readonly Color Caret = new Color(0.45f, 0.26f, 0.06f, 1f);
        public static readonly Color Selection = new Color(0.72f, 0.55f, 0.26f, 0.35f);

        /// <summary>标题、副标题、正文强标签、数值和箭头。</summary>
        public static readonly Color Heading = new Color(0.34f, 0.19f, 0.05f, 1f);
        // 2026-12-28：旧 0.45/0.35/0.20 在 Paper 只有 4.48:1，压深到 5.43:1 / RowSurface 5.24:1。
        public static readonly Color Subheading = new Color(0.40f, 0.30f, 0.16f, 1f);
        public static readonly Color SectionHeading = new Color(0.42f, 0.27f, 0.10f, 1f);
        public static readonly Color BodyStrong = new Color(0.20f, 0.14f, 0.07f, 1f);
        public static readonly Color ValueText = new Color(0.40f, 0.22f, 0.04f, 1f);
        public static readonly Color SubtleText = new Color(0.40f, 0.30f, 0.16f, 1f);
        // 下拉三角是承载状态的图形；旧值 4.46:1，压深后 Paper 5.81 / PaperDeep 4.71。
        public static readonly Color Chevron = new Color(0.36f, 0.29f, 0.19f, 1f);
        /// <summary>纸底上的金色文字。Gold 只有 2.50:1，不能直接当文字色；这个值 Paper 5.17 / RowSurface 4.99。</summary>
        public static readonly Color GoldText = new Color(0.45f, 0.30f, 0.05f, 1f);
        // 2026-12-28：0.72/0.36/0.04 在 PaperLight 上只有 3.85:1，正文小字读不清。
        // 保持“改过的值”这个暖色含义，但压到深橙，Paper 5.4:1 / PaperLight 5.9:1。
        public static readonly Color DirtyValue = new Color(0.55f, 0.27f, 0.02f, 1f);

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
        // 2026-12-28：0.84/0.37/0.31 压在 ResultCard/行带上只有 4.36/3.73；提亮到行带也 ≥4.5。
        public static readonly Color ResultLose = new Color(0.92f, 0.46f, 0.40f, 1f);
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
        // 2026-12-28：旧值上 InkOnDark 只有 3.57:1。压深后 5.45:1；该按钮用 StyleButton（轻微高亮），悬停仍 ≥4.99。
        public static readonly Color SplashButtonStart = new Color(0.24f, 0.42f, 0.24f, 0.97f);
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

        // ---------------- 世界标签（2026-12-29 去掉全部底板：亮字 + 深描边，不再用纸签） ----------------

        /// <summary>标签文字和血条的深色描边。亮字/亮血条压在任何地形上都靠这圈描边保持可读。</summary>
        public static readonly Color WorldLabelOutline = A(Ink, 0.95f);
        public static readonly Color WorldNamePlayer = new Color(0.78f, 0.90f, 1.00f, 1f);
        public static readonly Color WorldNameEnemy = new Color(1.00f, 0.74f, 0.70f, 1f);
        public static readonly Color WorldNameEnemy2 = new Color(0.86f, 0.74f, 1.00f, 1f);
        /// <summary>血条槽：暖褐半透明细轨，外圈另加描边，不是标签底板。</summary>
        public static readonly Color WorldBarBack = A(Edge, 0.55f);
        public static readonly Color WorldHpInk = InkOnDark;
        public static readonly Color WorldHpOk = new Color(0.35f, 0.82f, 0.40f, 0.95f);
        public static readonly Color WorldHpWarn = new Color(0.92f, 0.72f, 0.28f, 0.95f);
        public static readonly Color WorldHpBad = new Color(0.90f, 0.32f, 0.28f, 0.95f);
        public static readonly Color WorldResGold = new Color(1.00f, 0.86f, 0.35f, 1f);
        public static readonly Color WorldResWood = new Color(0.55f, 0.90f, 0.50f, 1f);
        public static readonly Color WorldResOther = new Color(0.80f, 0.83f, 0.88f, 1f);
        public static readonly Color WorldTextShadow = new Color(0f, 0f, 0f, 0.90f);

        // ---------------- 字号 / 间距（2026-12-29 统一层级） ----------------
        // 只用 5 档字号：15 / 17 / 20 / 24 / 30；间距用 4 的倍数：4 / 8 / 12 / 16 / 24 / 32。
        // 标题（>=20）在使用“正文字体=无衬线”时仍保留楷体，见 UiFont。

        public const int FontDisplay = 30;      // 模态标题 / 屏幕大标题
        public const int FontHeading = 24;      // 页面标题
        public const int FontSubheading = 20;   // 分区标题 / 大字数值
        public const int FontBody = 17;         // 正文、按钮、设置行
        public const int FontCaption = 15;      // 说明、状态、最小文字

        // 旧名保留给已有调用方，含义映射到上面 5 档。
        public const int FontTitle = FontDisplay;
        public const int FontSection = FontSubheading;
        public const int FontValue = FontBody;
        public const int FontTiny = FontCaption;

        public const float Space1 = 4f;
        public const float Space2 = 8f;
        public const float Space3 = 12f;
        public const float Space4 = 16f;
        public const float Space6 = 24f;
        public const float Space8 = 32f;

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
    /// 战场上的浮层卡片（状态条/升级标题/提示/单位标签）：浅纸色 + 圆角九宫格 + 细褐描边。
    /// 2026-12-29 用户明确不要深色底板；这类东西改用纸色，和主界面保持同一套语言。
    /// </summary>
    public static void OverlayCard(Image img, bool outline = true)
    {
        if (img == null) return;
        img.sprite = HudUI.RoundedSprite;
        img.type = Image.Type.Sliced;
        img.color = HudPlate;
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
            // 2026-12-28：旧值 (0.78,0.76,0.72,0.55) 会让禁用按钮透出地形、InkFaint 最低只有 1.1:1。
            // 改成不透明、轻微压暗的底；禁用标签走 Ink（见 HudUI / 设置页），不再用半透明字。
        c.disabledColor = ButtonDisabledTint;
        c.fadeDuration = 0.10f;
        btn.colors = c;
        if (btn.GetComponent<UiButtonMotion>() == null) btn.gameObject.AddComponent<UiButtonMotion>();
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
        c.fadeDuration = 0.10f;
        btn.colors = c;
        if (btn.GetComponent<UiButtonMotion>() == null) btn.gameObject.AddComponent<UiButtonMotion>();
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

        /// <summary>
        /// 给压在美术/地形上的文字加一圈四向深色描边（两个相反方向的 Outline）。
        /// SplashScreen 的两行英文和启动页标题用的是同一套做法。
        /// </summary>
        public static void AddTextOutline(GameObject go, Color color, float distance)
        {
            if (go == null) return;
            var a = go.AddComponent<Outline>();
            a.effectColor = color;
            a.effectDistance = new Vector2(distance, -distance);
            var b = go.AddComponent<Outline>();
            b.effectColor = color;
            b.effectDistance = new Vector2(-distance, distance);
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
