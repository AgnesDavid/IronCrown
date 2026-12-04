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

        private static readonly Color PanelBg = new Color(0.07f, 0.09f, 0.12f, 0.92f);
        private static readonly Color Ink = new Color(0.90f, 0.93f, 0.98f, 1f);
        private static readonly Color InkDim = new Color(0.60f, 0.67f, 0.78f, 1f);

        /// <summary>运行时拿到的控件引用（由 `Create` 填）。</summary>
        public sealed class View
        {
            public GameObject Root;
            public TextMeshProUGUI Title;
            public Image HpFill;
            public TextMeshProUGUI HpText;
            public TextMeshProUGUI Stats;
            public TextMeshProUGUI Note;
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
            };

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
            rt.sizeDelta = new Vector2(478f, 130f);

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
            aimg.color = new Color(0.55f, 0.72f, 0.95f, 0.35f);
            aimg.raycastTarget = false;

            var title = MakeText(root, "SelTitle", "", 17, TextAnchor.UpperLeft, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(450f, 42f));
            title.color = Ink;
            title.fontStyle = FontStyles.Bold;
            // 五种兵全选中时名字很长，换行比溢出面板好看
            title.enableWordWrapping = true;
            title.overflowMode = TextOverflowModes.Truncate;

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
            bbg.color = new Color(1f, 1f, 1f, 0.10f);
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
            fill.color = new Color(0.42f, 0.84f, 0.52f, 0.95f);
            fill.raycastTarget = false;
            fill.fillAmount = 1f;

            var hpText = MakeText(root, "SelHpText", "", 13, TextAnchor.MiddleRight, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(354f, -49f), new Vector2(112f, 20f));
            hpText.color = Ink;

            var stats = MakeText(root, "SelStats", "", 13, TextAnchor.UpperLeft, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -72f), new Vector2(452f, 22f));
            stats.color = new Color(0.80f, 0.86f, 0.94f, 1f);

            var note = MakeText(root, "SelNote", "", 12, TextAnchor.UpperLeft, font,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -96f), new Vector2(452f, 20f));
            note.color = InkDim;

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
