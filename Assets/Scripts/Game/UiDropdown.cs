using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 下拉选择器（像视频播放器的倍速菜单）：点触发器 → 下面弹出选项列表 → 点一项就选中并收起。
    ///
    /// 为什么不再用"点一下切下一档"：设置里有 13 行选项、每行 2~7 档，
    /// 玩家想从 ×2 回到 ×1 得点两下还得记住顺序。列表能把所有档位一次摆出来，一眼选。
    ///
    /// 实现要点（都是踩过坑之后的写法）：
    ///   1. **独立 Canvas**（overrideSorting=400）：弹层要压过设置面板(200)和启动页(100)；
    ///   2. **全屏透明遮罩**：点空白处收起，同时防止点穿到下面的按钮；
    ///   3. 只建一次壳子，每次 Show 只重建列表项 —— 开菜单不该产生垃圾；
    ///   4. 位置用触发器的**世界角点**换算，超出屏幕就翻到上方（底部按钮的菜单不能掉出屏幕）。
    /// </summary>
    public static class UiDropdown
    {
        private const float RowH = 32f;
        private const float PadY = 6f;
        private const float MinWidth = 180f;

        // 羊皮纸配色（2026-12-11 玩家要求）：下拉是设置面板的一部分，不能还是原来那套深蓝。
        private static readonly Color ListBg = new Color(0.905f, 0.860f, 0.725f, 0.99f);
        private static readonly Color RowBg = new Color(0.10f, 0.07f, 0.03f, 0.05f);
        private static readonly Color RowCur = new Color(0.62f, 0.44f, 0.20f, 0.95f);
        private static readonly Color Ink = new Color(0.20f, 0.14f, 0.07f, 1f);
        private static readonly Color Mark = new Color(0.20f, 0.42f, 0.22f, 1f);

        private static Font _font;
        private static GameObject _canvasGo;
        private static RectTransform _canvasRt;
        private static RectTransform _list;
        private static int _builtFor = -1;

        /// <summary>上一次打开的选项，用来估算弹层需要多宽（见 LongestOptionWidth）。</summary>
        private static IList<string> _options;

        public static bool IsOpen { get { return _canvasGo != null && _canvasGo.activeSelf; } }

        public static void Init(Transform parent, Font font)
        {
            _font = font;
            if (_canvasGo != null) return;
            Build(parent);
        }

        private static void Build(Transform parent)
        {
            _canvasGo = new GameObject("UiDropdown", typeof(RectTransform));
            _canvasGo.transform.SetParent(parent, false);
            _canvasRt = (RectTransform)_canvasGo.transform;
            Stretch(_canvasRt);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 400;      // 设置面板 200 / 启动页 100，弹层永远最上
            _canvasGo.AddComponent<GraphicRaycaster>();

            // 遮罩：透明但仍然吃点击（uGUI 的射线只看 raycastTarget，不看 alpha）
            var blocker = new GameObject("Blocker", typeof(RectTransform), typeof(Image));
            blocker.transform.SetParent(_canvasGo.transform, false);
            Stretch((RectTransform)blocker.transform);

            var img = blocker.GetComponent<Image>();   // 建的时候已经带 Image，再 AddComponent 会返回 null
            img.color = new Color(0f, 0f, 0f, 0.001f);
            img.raycastTarget = true;

            var btn = blocker.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = img;
            btn.onClick.AddListener(Close);

            var list = new GameObject("List", typeof(RectTransform), typeof(Image));
            list.transform.SetParent(_canvasGo.transform, false);
            _list = (RectTransform)list.transform;
            // 锚在**正中间**：这样 anchoredPosition 和 rect 坐标是同一套（中心为原点），
            // 下面 Place() 算出来的坐标可以直接用。锚在左边会让所有 x 少一个半宽。
            _list.anchorMin = new Vector2(0.5f, 0.5f);
            _list.anchorMax = new Vector2(0.5f, 0.5f);
            _list.pivot = new Vector2(0f, 1f);

            var listImg = list.GetComponent<Image>();
            listImg.sprite = HudUI.RoundedSprite;
            listImg.type = Image.Type.Sliced;
            listImg.color = ListBg;
            listImg.raycastTarget = true;

            _canvasGo.SetActive(false);
        }

        /// <summary>在触发器下方（放不下就上方）弹出选项。<paramref name="current"/> 只用于打勾。</summary>
        public static void Show(RectTransform trigger, IList<string> options, int current, Action<int> onPick)
        {
            if (trigger == null || options == null || options.Count == 0)
            {
                Close();
                return;
            }

            if (_canvasGo == null) return;   // 没 Init（比如自检没建 HUD）就别崩

            BuildItems(options, current, onPick);
            _options = options;
            Place(trigger, options.Count);
            _canvasGo.SetActive(true);
            _list.SetAsLastSibling();
        }

        /// <summary>
        /// 下拉收起时的回调（只调一次）。设置面板用它把展开箭头转回朝下 ——
        /// 没有这个回调，玩家点空白处收起后箭头会一直朝上。
        /// </summary>
        public static Action OnClosed;

        public static void Close()
        {
            if (_canvasGo == null || !_canvasGo.activeSelf) return;
            _canvasGo.SetActive(false);

            var cb = OnClosed;
            OnClosed = null;
            if (cb != null) cb();
        }

        public static void Toggle(RectTransform trigger, IList<string> options, int current, Action<int> onPick)
        {
            if (IsOpen) Close();
            else Show(trigger, options, current, onPick);
        }

        // ---------------- 内部 ----------------

        private static void BuildItems(IList<string> options, int current, Action<int> onPick)
        {
            for (int i = _list.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_list.GetChild(i).gameObject);

            for (int i = 0; i < options.Count; i++)
            {
                int idx = i;
                var row = new GameObject("Item" + i, typeof(RectTransform), typeof(Image));
                row.transform.SetParent(_list, false);

                var rt = (RectTransform)row.transform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);   // 横向跟着列表拉伸
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(-12f, RowH - 2f);   // 左右各留 6
                rt.anchoredPosition = new Vector2(0f, -PadY - i * RowH);

                var img = row.GetComponent<Image>();
                img.sprite = HudUI.RoundedSprite;
                img.type = Image.Type.Sliced;
                img.color = idx == current ? RowCur : RowBg;
                img.raycastTarget = true;

                var btn = row.AddComponent<Button>();
                btn.targetGraphic = img;
                var colors = btn.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color(1.25f, 1.25f, 1.30f, 1f);
                colors.pressedColor = new Color(1.45f, 1.45f, 1.50f, 1f);
                colors.fadeDuration = 0.04f;
                btn.colors = colors;
                btn.onClick.AddListener(() =>
                {
                    Close();
                    if (onPick != null) onPick(idx);
                });

                MakeLabel(row.transform, options[idx], 15, Ink, TextAnchor.MiddleLeft,
                    new Vector2(12f, 0f), new Vector2(-12f, 0f));

                if (idx != current) continue;

                var mark = MakeLabel(row.transform, "", 14, Mark, TextAnchor.MiddleRight,
                    new Vector2(12f, 0f), new Vector2(-10f, 0f));
                mark.raycastTarget = false;
            }
        }

        private static TextMeshProUGUI MakeLabel(Transform parent, string text, int size, Color color, TextAnchor anchor,
                                      Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;

            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.text = text;
            t.color = color;
            t.alignment = UiFont.Align(anchor);
            t.richText = true;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>
        /// 估算最长选项的宽度（不建 TMP 实例，按"中文 = 1 个字宽、ASCII = 0.52 个字宽"折算）。
        /// 只用来决定弹层要多宽，宁可宽一点也不要文字溢出圆角背景。
        /// </summary>
        private static float LongestOptionWidth()
        {
            if (_options == null) return 0f;

            float best = 0f;
            for (int i = 0; i < _options.Count; i++)
            {
                string s = _options[i];
                if (string.IsNullOrEmpty(s)) continue;

                float w = 0f;
                for (int k = 0; k < s.Length; k++)
                {
                    char c = s[k];
                    // 富文本标签（<color=...>）不该算进去
                    if (c == '<')
                    {
                        int close = s.IndexOf('>', k);
                        if (close > k) { k = close; continue; }
                    }
                    w += c < 128 ? 15f * 0.52f : 15f;
                }
                if (w > best) best = w;
            }
            return best;
        }

        /// <summary>把列表放到触发器下方；下方放不下就翻到上方；左右也夹在画布内。</summary>
        private static void Place(RectTransform trigger, int count)
        {
            float height = count * RowH + PadY * 2f - 2f;

            var corners = new Vector3[4];
            trigger.GetWorldCorners(corners);   // 0=左下 2=右上

            // 用世界坐标换算到弹层画布的本地坐标：触发器和弹层可能挂在**不同的 Canvas** 上
            // （设置面板 200 / HUD 10），各自缩放不同，走屏幕坐标会在缩放不一致时算偏。
            Vector3 localBl = _canvasRt.InverseTransformPoint(corners[0]);
            Vector3 localTr = _canvasRt.InverseTransformPoint(corners[2]);

            float width = Mathf.Max(MinWidth, localTr.x - localBl.x);
            // 选项文字比触发器宽时（例如"自定义 1 · 96×96 · 12 资源"）把弹层撑开，
            // 否则名字会溢出圆角背景，看起来像排版坏了。
            width = Mathf.Max(width, LongestOptionWidth() + 40f);
            float x = localBl.x;
            float y = localBl.y - 4f;          // 贴住触发器底边

            Rect area = _canvasRt.rect;
            if (y - height < area.yMin + 8f) y = localTr.y + 4f + height;   // 翻到上方
            if (x + width > area.xMax - 8f) x = area.xMax - 8f - width;
            if (x < area.xMin + 8f) x = area.xMin + 8f;
            if (y > area.yMax - 8f) y = area.yMax - 8f;

            _list.sizeDelta = new Vector2(width, height);
            _list.anchoredPosition = new Vector2(x, y);
            _builtFor = count;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        /// <summary>自检用：当前是否建了列表（-1 表示没建）。</summary>
        public static int LastItemCount { get { return _builtFor; } }
    }
}
