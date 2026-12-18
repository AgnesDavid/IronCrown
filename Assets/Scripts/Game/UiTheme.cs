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
        public static readonly Color Ok = new Color(0.247f, 0.416f, 0.173f, 1f);

        /// <summary>警告/将满/中等血量。</summary>
        public static readonly Color Warn = new Color(0.561f, 0.353f, 0.047f, 1f);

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

        /// <summary>
        /// 资源图标色（富文本用）。纸底上必须压暗，否则亮金/亮绿在米色纸上糊成一片。
        /// 顺序：金 / 木 / 食 / 石 / 人，和 `TopBar.Glyphs` 一致。
        /// </summary>
        public static readonly string[] ResourceHex = { "#8A6A16", "#3F6B2B", "#96501B", "#4F5460", "#2F5580" };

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
