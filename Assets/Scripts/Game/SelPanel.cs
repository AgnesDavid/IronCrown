using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 选中面板（左下角）：兵种构成 / 血条 / 攻击·护甲·射程·移速 / 状态。
    ///
    /// 和参数面板同一套做法：**结构放 Prefab，行为放代码**。
    ///   - `Assets/Resources/UI/SelPanel.prefab` 由 `IronCrown.EditorTools.SelPanelPrefabBuilder`
    ///     调这里的 `BuildHierarchy` 生成，所以资源与代码永远同形；
    ///   - 文字、血条填充、颜色由 `HudUI` 通过 `View` 里的引用逐帧写；
    ///   - 字体是运行时补的（动态字体存不进 Prefab）。
    ///
    /// 名字 `SelPanel` / `SelHpFill` 是 UI 自检认的，改名要同步改 `UiLayoutCheck`。
    /// </summary>
    public static class SelPanel
    {
        public const string RootName = "SelPanel";
        public const string PrefabPath = "UI/SelPanel";

        private static readonly Color PanelBg = UiTheme.PaperA(0.94f);
        private static readonly Color Ink = UiTheme.Ink;
        private static readonly Color InkDim = UiTheme.InkSoft;

        /// <summary>运行时拿到的控件引用（由 `Create` 填）。</summary>
        public sealed class View
        {
            public GameObject Root;
            public TextMeshProUGUI Title;
            public Image HpFill;
            public TextMeshProUGUI HpText;
            public TextMeshProUGUI Stats;
            public TextMeshProUGUI Note;
            /// <summary>「升级 Lv2 · 80木70石」按钮（2026-12-12 从右下角命令条搬进来）。</summary>
            public Button UpgradeButton;
            public TextMeshProUGUI UpgradeText;
            /// <summary>主动拆除按钮（2026-12-14 玩家要求"希望可以删除建筑"）。</summary>
            public Button DemolishButton;
            public TextMeshProUGUI DemolishText;
        }

        /// <summary>最近一次 Create 是不是从 Prefab 装的（自检会打出来，确认资源真的生效）。</summary>
        public static bool LastLoadFromPrefab { get; private set; }

        /// <summary>优先用 Prefab；没有就地搭一个一模一样的。</summary>
        public static View Create(Transform canvas, Font font)
        {
            var prefab = Resources.Load<GameObject>(PrefabPath);
            GameObject root;
            LastLoadFromPrefab = prefab != null;

            if (prefab != null)
            {
                root = Object.Instantiate(prefab, canvas, false);
                root.name = RootName;
            }
            else
            {
                root = new GameObject(RootName, typeof(RectTransform), typeof(Image));
                root.transform.SetParent(canvas, false);
                BuildHierarchy(root.transform, font);
            }

            ApplyFont(root.transform, font);

            var view = new View
            {
                Root = root,
                Title = FindText(root.transform, "SelTitle"),
                HpFill = FindImage(root.transform, "SelHpFill"),
                HpText = FindText(root.transform, "SelHpText"),
                Stats = FindText(root.transform, "SelStats"),
                Note = FindText(root.transform, "SelNote"),
                UpgradeButton = FindButton(root.transform, "SelUpgrade"),
                UpgradeText = FindText(root.transform, "SelUpgradeText"),
                DemolishButton = FindButton(root.transform, "SelDemolish"),
                DemolishText = FindText(root.transform, "SelDemolishText"),
            };
            if (view.Title != null)
            {
                // 混合选中时用单字简称，但极端数量仍可能超宽：自动缩小，绝不截断计数。
                // Prefab 是旧结构也强制这一套，避免要重生成资源才生效。
                view.Title.enableWordWrapping = false;
                view.Title.enableAutoSizing = true;
                view.Title.fontSizeMin = 15f;
                view.Title.fontSizeMax = 17f;
                view.Title.overflowMode = TextOverflowModes.Overflow;
            }

            return view;
        }

        /// <summary>只搭结构，不碰数据。编辑器生成 Prefab 也调这里（font 传 null）。</summary>
        public static void BuildHierarchy(Transform root, Font font)
        {
            var rt = (RectTransform)root;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(26f, 262f);
            // 130 → 186：底部两行「升级」按钮（2026-12-12 从命令条搬进来；文字分两行，
// 单行 450 宽也装不下"升级 Lv2（80木 70石）· 血量 +50%，人口上限 +10"）
            rt.sizeDelta = new Vector2(478f, 186f);

            var bg = root.GetComponent<Image>();
            if (bg == null) bg = root.gameObject.AddComponent<Image>();
            bg.sprite = HudUI.RoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = PanelBg;
            bg.raycastTarget = false;

            // 顶部一条细亮线，和资源栏呼应
            var accent = MakeNode(root, "Accent");
            var art = (RectTransform)accent.transform;
            art.anchorMin = new Vector2(0f, 1f);
            art.anchorMax = new Vector2(1f, 1f);
            art.pivot = new Vector2(0.5f, 1f);
            art.offsetMin = new Vector2(10f, -2f);
            art.offsetMax = new Vector2(-10f, 0f);

            var aimg = accent.AddComponent<Image>();
            aimg.color = UiTheme.A(UiTheme.Edge, 0.45f);
            aimg.raycastTarget = false;

            var title = MakeText(root, "SelTitle", "", 17, TextAnchor.UpperLeft, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(450f, 42f));
            title.color = Ink;
            title.fontStyle = FontStyles.Bold;
            // 2026-12-17：五类兵全选中时旧标题被截断，骑兵 ×210 只显示 ×2。
            // 现在混合编队只写简称（HudUI），文字框不再换行/截断；太宽就自动缩字号。
            title.enableWordWrapping = false;
            title.enableAutoSizing = true;
            title.fontSizeMin = 15f;
            title.fontSizeMax = 17f;
            title.overflowMode = TextOverflowModes.Overflow;

            var barBg = MakeNode(root, "SelHpBg");
            var brt = (RectTransform)barBg.transform;
            brt.anchorMin = new Vector2(0f, 1f);
            brt.anchorMax = new Vector2(0f, 1f);
            brt.pivot = new Vector2(0f, 1f);
            brt.anchoredPosition = new Vector2(14f, -52f);
            brt.sizeDelta = new Vector2(332f, 14f);

            var bbg = barBg.AddComponent<Image>();
            bbg.sprite = HudUI.RoundedSprite;
            bbg.type = Image.Type.Sliced;
            bbg.color = UiTheme.A(UiTheme.Ink, 0.16f);
            bbg.raycastTarget = false;

            var fillGo = MakeNode(barBg.transform, "SelHpFill");
            var frt = (RectTransform)fillGo.transform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;

            var fill = fillGo.AddComponent<Image>();
            fill.sprite = HudUI.RoundedSprite;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.color = UiTheme.Ok;
            fill.raycastTarget = false;
            fill.fillAmount = 1f;

            var hpText = MakeText(root, "SelHpText", "", 15, TextAnchor.MiddleRight, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(354f, -49f), new Vector2(112f, 22f));
            hpText.color = Ink;

            var stats = MakeText(root, "SelStats", "", 15, TextAnchor.UpperLeft, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -73f), new Vector2(452f, 24f));
            stats.color = UiTheme.InkSoft;

            var note = MakeText(root, "SelNote", "", 15, TextAnchor.UpperLeft, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -100f), new Vector2(452f, 22f));
            note.color = InkDim;

            // ---- 升级按钮（2026-12-12）----
            // 玩家："那个升级按钮，如果把它放在点开某个建筑之后的弹窗里面是不是更好？"
            // 这里只搭结构，onClick 由 HudUI 接（Prefab 存不下运行时 lambda）。
            var upGo = MakeNode(root, "SelUpgrade");
            var upRt = (RectTransform)upGo.transform;
            upRt.anchorMin = new Vector2(0f, 0f);
            upRt.anchorMax = new Vector2(0f, 0f);
            upRt.pivot = new Vector2(0f, 0f);
            upRt.anchoredPosition = new Vector2(14f, 10f);
            // 2026-12-12 玩家："字太多，左右两边都挤出去了，建议分成两行" ——
            // 改成两行：第一行等级+价格，第二行收益；高度 46、最小 15 号、超长时自动缩。
            upRt.sizeDelta = new Vector2(356f, 46f);

            var upImg = upGo.AddComponent<Image>();
            upImg.sprite = HudUI.RoundedSprite;
            upImg.type = Image.Type.Sliced;
            upImg.color = UiTheme.Tinted(UiTheme.Accent, 0.34f);
            upImg.raycastTarget = true;

            var upBtn = upGo.AddComponent<Button>();
            upBtn.targetGraphic = upImg;
            UiTheme.StyleButton(upBtn);

            var upText = MakeText(upGo.transform, "SelUpgradeText", "升级 Lv2\n+50% 生命", 15,
                TextAnchor.MiddleCenter, font, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            upText.color = Ink;
            upText.fontStyle = FontStyles.Bold;
            upText.enableAutoSizing = true;
            upText.fontSizeMin = 15f;
            upText.fontSizeMax = 16f;
            upText.lineSpacing = -6f;

            upGo.SetActive(false);

            // ---- 拆除按钮（2026-12-14）----
            // 和升级按钮同一行：升级占 356 宽，拆除占 86 宽（x=378，右边留 14）。
            // 拆除是不可逆操作，点击后要再点一次确认（见 HudUI.UpdateSelectionPanel）。
            var demGo = MakeNode(root, "SelDemolish");
            var demRt = (RectTransform)demGo.transform;
            demRt.anchorMin = new Vector2(0f, 0f);
            demRt.anchorMax = new Vector2(0f, 0f);
            demRt.pivot = new Vector2(0f, 0f);
            demRt.anchoredPosition = new Vector2(378f, 10f);
            demRt.sizeDelta = new Vector2(86f, 46f);

            var demImg = demGo.AddComponent<Image>();
            demImg.sprite = HudUI.RoundedSprite;
            demImg.type = Image.Type.Sliced;
            demImg.color = UiTheme.Tinted(UiTheme.Bad, 0.30f);
            demImg.raycastTarget = true;

            var demBtn = demGo.AddComponent<Button>();
            demBtn.targetGraphic = demImg;
            UiTheme.StyleButton(demBtn);

            var demText = MakeText(demGo.transform, "SelDemolishText", "拆除", 15,
                TextAnchor.MiddleCenter, font, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            demText.color = Ink;
            demText.fontStyle = FontStyles.Bold;
            demText.enableAutoSizing = true;
            demText.fontSizeMin = 15f;
            demText.fontSizeMax = 16f;
            demText.lineSpacing = -6f;

            demGo.SetActive(false);

            root.gameObject.SetActive(false);
        }

        public static void ApplyFont(Transform root, Font font)
        {
            if (font == null) return;
            var texts = root.GetComponentsInChildren<TextMeshProUGUI>(true);
            for (int i = 0; i < texts.Length; i++) texts[i].font = UiFont.Asset;
        }

        // ---------------- 小工具 ----------------

        private static GameObject MakeNode(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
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
            t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        private static TextMeshProUGUI FindText(Transform root, string name)
        {
            var t = FindDeep(root, name);
            return t != null ? t.GetComponent<TextMeshProUGUI>() : null;
        }

        private static Image FindImage(Transform root, string name)
        {
            var t = FindDeep(root, name);
            return t != null ? t.GetComponent<Image>() : null;
        }

        private static Button FindButton(Transform root, string name)
        {
            var t = FindDeep(root, name);
            return t != null ? t.GetComponent<Button>() : null;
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
    }
}
