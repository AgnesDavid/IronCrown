using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 顶栏（结构在 `Assets/Resources/UI/TopBar.prefab`，由 `TopBarPrefabBuilder` 生成）。
    ///
    /// 里面只有**结构**：一条半透明底条 + 一条 1px 亮边 + 五个资源格 + 时钟 + 右上角五个按钮。
    /// 数字、颜色、按钮回调全部由 `HudUI` 在运行时填 —— 和参数面板/选中面板同一套分工。
    ///
    /// 为什么先搬它：这是这几轮改得最多的一块（加倍速下拉、加全军进攻、改资源文字格式），
    /// 每次都要改 `HudUI.cs` 再等一次批处理编译。搬成 Prefab 后，间距和配色在编辑器里拖就行。
    /// 名字必须保持：`TopBar` / `Chip.金` / `Top.暂停` …（`UiLayoutCheck` 按名字量布局）。
    /// </summary>
    public static class TopBar
    {
        public const string PrefabPath = "UI/TopBar";
        public const string RootName = "TopBar";

        public const float BarHeight = 62f;
        /// <summary>触摸模式顶栏高度：按钮 124×96（在 1080p/420dpi 手机约 56×44 dp），资源字 26。</summary>
        public const float TouchBarHeight = 112f;
        private const float TouchChipW = 150f;
        private const float TouchChipPitch = 154f;
        private const float ChipW = 108f;
        private const float ChipPitch = 112f;
        private const float ButtonH = 44f;
        private const float ButtonW = 104f;

        // 资源格：字、颜色、是否显示收入
        // 颜色来自 UiTheme.ResourceHex（纸底上必须压暗，否则亮金/亮绿糊在米色纸上）
        private static readonly string[] Glyphs = { "金", "木", "食", "石", "人" };
        private static readonly string[] Hex =
        {
            UiTheme.ResourceHex[0].Substring(1), UiTheme.ResourceHex[1].Substring(1),
            UiTheme.ResourceHex[2].Substring(1), UiTheme.ResourceHex[3].Substring(1),
            UiTheme.ResourceHex[4].Substring(1),
        };
        private static readonly bool[] ShowIncome = { true, true, true, true, false };

        // 右上角按钮：名字、显示字、距右边距（从右往左排）
        private static readonly string[] ButtonNames = { "暂停", "速度", "退出", "设置", "AI情报", "主菜单" };
        private static readonly string[] ButtonLabels = { "暂停", "×1", "退出", "设置", "AI 情报", "主菜单" };
        private static readonly float[] ButtonX = { -26f, -140f, -254f, -368f, -482f, -596f };

        private static readonly Color Ink = UiTheme.Ink;
        private static readonly Color InkDim = UiTheme.InkSoft;

        public sealed class View
        {
            public GameObject Root;
            public readonly TextMeshProUGUI[] Amount = new TextMeshProUGUI[5];
            public readonly TextMeshProUGUI[] Income = new TextMeshProUGUI[5];
            public readonly string[] LabelHtml = new string[5];
            public TextMeshProUGUI Clock;
            public TextMeshProUGUI Peace;
            public TextMeshProUGUI Pause;
            public TextMeshProUGUI Speed;
            public RectTransform SpeedButton;
            public Button PauseButton, QuitButton, SettingsButton, AiButton, MenuButton;
        }

        public static View Create(Transform canvas, Font font)
        {
            var prefab = Resources.Load<GameObject>(PrefabPath);
            GameObject root;

            if (prefab != null)
            {
                root = Object.Instantiate(prefab, canvas, false);
                root.name = RootName;
                LoadedFromPrefab = true;
            }
            else
            {
                root = new GameObject(RootName, typeof(RectTransform));
                root.transform.SetParent(canvas, false);
                BuildHierarchy(root.transform, font);
                LoadedFromPrefab = false;
            }

            ApplyFont(root.transform, font);
            return Bind(root);
        }

        public static bool LoadedFromPrefab { get; private set; }

        /// <summary>只搭结构（编辑器生成 Prefab 也调这里）。font 传 null 时字体由运行时补。</summary>
        public static void BuildHierarchy(Transform root, Font font)
        {
            var rt = (RectTransform)root;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(0f, -BarHeight);
            rt.offsetMax = Vector2.zero;

            var bg = root.gameObject.GetComponent<Image>();
            if (bg == null) bg = root.gameObject.AddComponent<Image>();
            // 2026-12-12 羊皮纸：整条顶栏是一张纸，不再是 0.30 的深褐板
        // 0.95 透明时，黑地形上的 Ok 收入字只有 4.46:1；0.97 后 ≥4.64。
        bg.color = UiTheme.PaperA(UiTheme.BarPaperAlpha);
            bg.raycastTarget = false;   // 顶条不能挡住下面的点击

            // 底边 1px 深褐线：纸和亮草地之间需要一道"装订线"
            var edge = MakeNode(root, "TopEdge");
            var ert = (RectTransform)edge.transform;
            ert.anchorMin = new Vector2(0f, 0f);
            ert.anchorMax = new Vector2(1f, 0f);
            ert.pivot = new Vector2(0.5f, 0f);
            ert.offsetMin = Vector2.zero;
            ert.offsetMax = new Vector2(0f, 2f);
            var eimg = edge.AddComponent<Image>();
            eimg.color = UiTheme.A(UiTheme.Edge, 0.55f);
            eimg.raycastTarget = false;

            // 资源格
            float x = 12f;
            for (int i = 0; i < Glyphs.Length; i++) x = BuildChip(root, i, x, font);

            // 时钟（2026-12-12 玩家："最上面那一行，那两个时间，字体太小" → 15 号提到 17 号）
            var clock = MakeText(root, "Clock", "", 17, TextAnchor.UpperLeft, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x + 14f, -16f), new Vector2(160f, 26f));
            clock.color = InkDim;

            // 和平期倒计时（2026-12-12）：开局的免战时段，玩家得知道还剩多久才能打
            var peace = MakeText(root, "Peace", "", 17, TextAnchor.UpperLeft, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x + 158f, -16f), new Vector2(220f, 26f));
            peace.color = UiTheme.Warn;
            peace.fontStyle = FontStyles.Bold;
            peace.gameObject.SetActive(false);

            // 右上角按钮
            for (int i = 0; i < ButtonNames.Length; i++)
            {
                BuildTopButton(root, "Top." + ButtonNames[i], ButtonLabels[i],
                    new Vector2(ButtonX[i], -10f), font, i == 1);
            }
        }

        private static float BuildChip(Transform root, int index, float x, Font font)
        {
            var go = MakeNode(root, "Chip." + Glyphs[index]);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -6f);
        rt.sizeDelta = new Vector2(ChipW, 50f);

            var amount = MakeText(go.transform, "Amount", HtmlLabel(index), 20, TextAnchor.UpperLeft, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -1f), new Vector2(ChipW, 26f));
            amount.fontStyle = FontStyles.Bold;
            amount.color = Ink;

            if (ShowIncome[index])
            {
            // 2026-12-28：收入原来是 11 号，实际窗口缩放下只有 8–9 像素高。统一最小 15。
            var inc = MakeText(go.transform, "Income", "", 15, TextAnchor.UpperLeft, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -28f), new Vector2(ChipW, 20f));
                inc.color = InkDim;
            }

            return x + ChipPitch;
        }

        private static void BuildTopButton(Transform root, string name, string label, Vector2 pos, Font font,
                                           bool withArrow)
        {
            var go = MakeNode(root, name);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(ButtonW, ButtonH);

            var img = go.AddComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = UiTheme.PaperDeep;
            img.raycastTarget = true;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);

            var t = MakeText(go.transform, "Label", withArrow ? label + "  v" : label, 17,
                TextAnchor.MiddleCenter, font, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            t.color = Ink;
            Stretch(t.rectTransform);
        }

        private static View Bind(GameObject root)
        {
            var v = new View { Root = root };
            var tr = root.transform;

            for (int i = 0; i < Glyphs.Length; i++)
            {
                v.LabelHtml[i] = HtmlLabel(i);
                var chip = FindDeep(tr, "Chip." + Glyphs[i]);
                if (chip == null) continue;
                v.Amount[i] = FindText(chip, "Amount");
                v.Income[i] = FindText(chip, "Income");
            }

            v.Clock = FindText(tr, "Clock");
            v.Peace = FindText(tr, "Peace");

            // 按钮上的文字是**按钮的子物体 "Label"**，不是按钮本身（按钮身上是 Image + Button）
            var pauseT = FindDeep(tr, "Top.暂停");
            v.Pause = pauseT != null ? FindText(pauseT, "Label") : null;
            v.PauseButton = pauseT != null ? pauseT.GetComponent<Button>() : null;

            var speedT = FindDeep(tr, "Top.速度");
            v.Speed = speedT != null ? FindText(speedT, "Label") : null;
            v.SpeedButton = speedT as RectTransform;

            v.QuitButton = ButtonOf(tr, "Top.退出");
            v.SettingsButton = ButtonOf(tr, "Top.设置");
            v.AiButton = ButtonOf(tr, "Top.AI情报");
            v.MenuButton = ButtonOf(tr, "Top.主菜单");
            return v;
        }

        public static void ApplyFont(Transform root, Font font)
        {
            if (font == null) return;
            var texts = root.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++) texts[i].font = UiFont.Asset;
        }

        /// <summary>
        /// 触摸模式布局（Android）：顶栏加高到 112，资源格更宽、字 26/17；
        /// 右上保留 暂停/速度/AI 情报/设置/主菜单 五个 112×96 按钮（退出塞进主菜单）。
        /// 0.325：手机上 AI 情报按钮不再隐藏，点开走全屏滚动页（见 AiInfoPanel 的触摸覆盖层）。
        /// </summary>
        public static void ApplyTouchLayout(View v)
        {
            if (v == null || v.Root == null) return;
            var root = (RectTransform)v.Root.transform;
            root.offsetMin = new Vector2(0f, -TouchBarHeight);
            root.offsetMax = Vector2.zero;

            // 顶栏整条要吃掉触摸：否则点在资源字之间的空白会穿透到战场，变成移动/攻击指令。
            var bg = v.Root.GetComponent<Image>();
            if (bg != null) bg.raycastTarget = true;

            for (int i = 0; i < Glyphs.Length; i++)
            {
                var chip = FindDeep(v.Root.transform, "Chip." + Glyphs[i]);
                if (chip == null) continue;
                var rt = (RectTransform)chip;
                rt.anchoredPosition = new Vector2(10f + i * TouchChipPitch, -6f);
                rt.sizeDelta = new Vector2(TouchChipW, 100f);
                var amount = FindText(chip, "Amount");
                if (amount != null)
                {
                    amount.fontSize = 26f;
                    amount.rectTransform.anchoredPosition = new Vector2(0f, -2f);
                    amount.rectTransform.sizeDelta = new Vector2(TouchChipW, 36f);
                }
                var inc = FindText(chip, "Income");
                if (inc != null)
                {
                    inc.fontSize = 17f;
                    inc.rectTransform.anchoredPosition = new Vector2(0f, -50f);
                    inc.rectTransform.sizeDelta = new Vector2(TouchChipW, 24f);
                }
            }

            if (v.Clock != null)
            {
                v.Clock.fontSize = 24f;
                v.Clock.rectTransform.anchoredPosition = new Vector2(782f, -16f);
                v.Clock.rectTransform.sizeDelta = new Vector2(150f, 32f);
            }
            if (v.Peace != null)
            {
                v.Peace.fontSize = 20f;
                v.Peace.rectTransform.anchoredPosition = new Vector2(782f, -58f);
                v.Peace.rectTransform.sizeDelta = new Vector2(150f, 28f);
            }

            // 五个按钮：暂停 / 速度 / AI 情报 / 设置 / 主菜单；退出隐藏。
            // 每个 104 宽、间距 4：1500 最窄参考宽下最左按钮左缘 946，时钟右缘 932，仍留 14 单位。
            RectTransform pause = v.PauseButton != null ? (RectTransform)v.PauseButton.transform : null;
            RectTransform speed = v.SpeedButton;
            RectTransform ai = v.AiButton != null ? (RectTransform)v.AiButton.transform : null;
            RectTransform settings = v.SettingsButton != null ? (RectTransform)v.SettingsButton.transform : null;
            RectTransform menu = v.MenuButton != null ? (RectTransform)v.MenuButton.transform : null;
            if (pause != null) LayoutTopButton(pause, -18f, v.Pause, 104f);
            if (speed != null) LayoutTopButton(speed, -126f, v.Speed, 104f);
            if (ai != null)
            {
                v.AiButton.gameObject.SetActive(true);
                LayoutTopButton(ai, -234f, null, 104f);
                SetLabelFont(ai, 20f);
            }
            if (settings != null) LayoutTopButton(settings, -342f, null, 104f);
            if (menu != null) LayoutTopButton(menu, -450f, null, 104f);
            if (v.QuitButton != null) v.QuitButton.gameObject.SetActive(false);

            // 设置/主菜单的文字在子物体 Label 上
            if (settings != null) SetLabelFont(settings, 22f);
            if (menu != null) SetLabelFont(menu, 22f);
        }

        private static void LayoutTopButton(RectTransform rt, float rightX, TextMeshProUGUI label,
            float width = 124f)
        {
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(rightX, -8f);
            rt.sizeDelta = new Vector2(width, 96f);
            if (label != null) label.fontSize = 22f;
        }

        private static void SetLabelFont(RectTransform button, float size)
        {
            var t = FindText(button, "Label");
            if (t != null) t.fontSize = size;
        }

        // ---------------- 小工具 ----------------

        private static string HtmlLabel(int index)
        {
            return "<color=#" + Hex[index] + ">" + Glyphs[index] + "</color> ";
        }

        private static Button ButtonOf(Transform root, string name)
        {
            var t = FindDeep(root, name);
            return t != null ? t.GetComponent<Button>() : null;
        }

        private static TextMeshProUGUI FindText(Transform root, string name)
        {
            var t = FindDeep(root, name);
            return t != null ? t.GetComponent<TextMeshProUGUI>() : null;
        }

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

        private static TextMeshProUGUI MakeText(Transform parent, string name, string content, int size, TextAnchor anchor,
                                     Font font, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 sizeDelta)
        {
            var go = MakeNode(parent, name);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(anchorMin.x, anchorMax.y);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;

            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.text = content;
            t.alignment = UiFont.Align(anchor);
            t.richText = true;
            t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }
    }
}
