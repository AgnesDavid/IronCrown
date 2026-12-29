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
    /// 2026-12-20 玩家要求：超过 10 项（无关卡/设置地图列表）不要分页，改成**可滚动列表 + 右侧滚动条**。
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
        private const int MaxVisibleRows = 10;

        private static Font _font;
        private static GameObject _canvasGo;
        private static RectTransform _canvasRt;
        private static RectTransform _list;
        private static RectTransform _viewport;
        private static RectTransform _content;
        private static ScrollRect _scroll;
        private static Scrollbar _scrollbar;
        private static int _builtFor = -1;
        private static int _current;

        /// <summary>上一次打开的选项，用来估算弹层需要多宽（见 LongestOptionWidth）。</summary>
        private static IList<string> _options;

        public static bool IsOpen { get { return _canvasGo != null && _canvasGo.activeSelf; } }
        public static RectTransform CanvasRoot { get { return _canvasRt; } }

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

            var img = blocker.GetComponent<Image>();
            img.color = Color.clear;
            img.raycastTarget = true;

            var btn = blocker.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = img;
            btn.onClick.AddListener(Close);

            var list = new GameObject("List", typeof(RectTransform), typeof(Image));
            list.transform.SetParent(_canvasGo.transform, false);
            _list = (RectTransform)list.transform;
            // 锚在**正中间**：这样 anchoredPosition 和 rect 坐标是同一套（中心为原点），
            // 下面 Place() 算出来的坐标可以直接用。
            _list.anchorMin = new Vector2(0.5f, 0.5f);
            _list.anchorMax = new Vector2(0.5f, 0.5f);
            _list.pivot = new Vector2(0f, 1f);

            var listImg = list.GetComponent<Image>();
            listImg.sprite = HudUI.RoundedSprite;
            listImg.type = Image.Type.Sliced;
            listImg.color = UiTheme.SurfaceRaised;
            listImg.raycastTarget = true;

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            viewport.transform.SetParent(_list, false);
            _viewport = (RectTransform)viewport.transform;
            _viewport.anchorMin = Vector2.zero;
            _viewport.anchorMax = Vector2.one;
            _viewport.offsetMin = new Vector2(6f, PadY);
            _viewport.offsetMax = new Vector2(-22f, -PadY);
            var vImg = viewport.GetComponent<Image>();
            vImg.color = Color.clear;
            vImg.raycastTarget = true;

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(_viewport, false);
            _content = (RectTransform)content.transform;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0f, 1f);
            _content.anchoredPosition = Vector2.zero;

            _scroll = _list.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 48f;
            _scroll.inertia = false;

            // 右侧滚动条：只在内容超过一屏时由 ScrollRect 自动显示
            var barGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            barGo.transform.SetParent(_list, false);
            var barRt = (RectTransform)barGo.transform;
            barRt.anchorMin = new Vector2(1f, 0f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(1f, 0.5f);
            barRt.anchoredPosition = new Vector2(-4f, 0f);
            barRt.sizeDelta = new Vector2(12f, -PadY * 2f);
            var track = barGo.GetComponent<Image>();
            track.sprite = HudUI.RoundedSprite;
            track.type = Image.Type.Sliced;
            track.color = UiTheme.ScrollTrack;
            track.raycastTarget = true;

            var slide = new GameObject("Sliding Area", typeof(RectTransform));
            slide.transform.SetParent(barGo.transform, false);
            var slideRt = (RectTransform)slide.transform;
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(2f, 2f);
            slideRt.offsetMax = new Vector2(-2f, -2f);

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(slide.transform, false);
            var handleRt = (RectTransform)handle.transform;
            handleRt.anchorMin = Vector2.zero;
            handleRt.anchorMax = new Vector2(1f, 0.25f);
            handleRt.offsetMin = Vector2.zero;
            handleRt.offsetMax = Vector2.zero;
            var handleImg = handle.GetComponent<Image>();
            handleImg.sprite = HudUI.RoundedSprite;
            handleImg.type = Image.Type.Sliced;
            handleImg.color = UiTheme.ScrollHandle;

            _scrollbar = barGo.GetComponent<Scrollbar>();
            _scrollbar.direction = Scrollbar.Direction.BottomToTop;
            _scrollbar.handleRect = handleRt;
            _scrollbar.targetGraphic = handleImg;
            _scrollbar.value = 1f;

            _scroll.verticalScrollbar = _scrollbar;
            _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            _scroll.verticalScrollbarSpacing = 0f;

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
            // HUD 隐藏（地图编辑器打开时）时下拉不能跟着整棵画布一起消失。
            // 不能升成根 Canvas：根 Canvas 没有 HUD 的 CanvasScaler，会按屏幕像素显示、巨大跑偏。
            // 移到触发器所在的活动根 Canvas，继承同一套缩放。
            if (_canvasGo.transform.parent == null ||
                !_canvasGo.transform.parent.gameObject.activeInHierarchy)
            {
                var triggerCanvas = trigger.GetComponentInParent<Canvas>();
                Canvas target = triggerCanvas != null ? triggerCanvas.rootCanvas : null;
                if (target != null && target.gameObject.activeInHierarchy &&
                    target.gameObject != _canvasGo)
                {
                    _canvasGo.transform.SetParent(target.transform, false);
                    Stretch(_canvasRt);
                    _canvasRt.localScale = Vector3.one;
                    _canvasRt.anchoredPosition = Vector2.zero;
                }
            }

            _options = options;
            _current = current;
            BuildItems(options, current, onPick);
            Place(trigger, options.Count);
            _canvasGo.SetActive(true);
            _list.SetAsLastSibling();
            Canvas.ForceUpdateCanvases();
            ScrollToCurrent(options.Count, current);
        }

        /// <summary>
        /// 下拉收起时的回调（只调一次）。设置面板用它把展开箭头转回朝下。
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
            for (int i = _content.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_content.GetChild(i).gameObject);

            _builtFor = options.Count;
            for (int i = 0; i < options.Count; i++)
            {
                int idx = i;
                var row = new GameObject("Item" + idx, typeof(RectTransform), typeof(Image));
                row.transform.SetParent(_content, false);

                var rt = (RectTransform)row.transform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);   // 横向跟着内容拉伸
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(-12f, RowH - 2f);   // 左右各留 6
                rt.anchoredPosition = new Vector2(0f, -i * RowH);

                var img = row.GetComponent<Image>();
                img.sprite = HudUI.RoundedSprite;
                img.type = Image.Type.Sliced;
                img.color = idx == current ? UiTheme.RowSelected : UiTheme.RowTint;
                img.raycastTarget = true;

                var btn = row.AddComponent<Button>();
                btn.targetGraphic = img;
                UiTheme.StyleButton(btn);
                btn.onClick.AddListener(() =>
                {
                    var pick = onPick;
                    int picked = idx;
                    Close();
                    if (pick != null) pick(picked);
                });

                // 2026-12-29：选中行改浅色强调底（不再是深色块），文字和右侧标记都用深墨。
                // 选中行的文字框给标记留出 24px，避免长选项压到箭头。
                bool selected = idx == current;
                MakeLabel(row.transform, options[idx], UiTheme.FontBody,
                    UiTheme.Ink, TextAnchor.MiddleLeft,
                    new Vector2(12f, 0f), new Vector2(selected ? -36f : -12f, 0f));

                if (!selected) continue;

                // 字体没有 ✓/✔（U+2713/2714），也别拿 √ 赌动态字体；用字体里一定有的 ASCII > 表示当前项。
                var mark = MakeLabel(row.transform, ">", UiTheme.FontCaption, UiTheme.Ink, TextAnchor.MiddleRight,
                    new Vector2(12f, 0f), new Vector2(-18f, 0f));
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
                    if (c == '<')
                    {
                        int close = s.IndexOf('>', k);
                        if (close > k) { k = close; continue; }
                    }
                w += c < 128 ? UiTheme.FontBody * 0.52f : UiTheme.FontBody;
                }
                if (w > best) best = w;
            }
            return best;
        }

        /// <summary>把列表放到触发器下方；下方放不下就翻到上方；左右也夹在画布内。</summary>
        private static void Place(RectTransform trigger, int count)
        {
            int visible = Mathf.Min(count, MaxVisibleRows);
            float height = visible * RowH + PadY * 2f - 2f;

            var corners = new Vector3[4];
            trigger.GetWorldCorners(corners);

            Vector3 localBl = _canvasRt.InverseTransformPoint(corners[0]);
            Vector3 localTr = _canvasRt.InverseTransformPoint(corners[2]);

            float width = Mathf.Max(MinWidth, localTr.x - localBl.x);
            // 标签实际可用宽度 = 列表宽 - 64（List→Viewport 28 + Row 12 + Label 24）。
            // 选中行还要为右侧 24px 的 ">" 标记让位；旧值 15f/40f 在 16 号选项下必定裁字。
            width = Mathf.Max(width, LongestOptionWidth() + 88f);
            float x = localBl.x;
            float y = localBl.y - 4f;

            Rect area = _canvasRt.rect;
            if (y - height < area.yMin + 8f) y = localTr.y + 4f + height;
            if (x + width > area.xMax - 8f) x = area.xMax - 8f - width;
            if (x < area.xMin + 8f) x = area.xMin + 8f;
            if (y > area.yMax - 8f) y = area.yMax - 8f;

            _list.sizeDelta = new Vector2(width, height);
            _list.anchoredPosition = new Vector2(x, y);
            _content.sizeDelta = new Vector2(0f, count * RowH);
            _content.anchoredPosition = Vector2.zero;
            _builtFor = count;
        }

        private static void ScrollToCurrent(int count, int current)
        {
            if (_scroll == null) return;
            if (count <= MaxVisibleRows)
            {
                _scroll.verticalNormalizedPosition = 1f;
                return;
            }
            float t = Mathf.Clamp01((current - (MaxVisibleRows - 1) * 0.5f) /
                                    (count - MaxVisibleRows));
            _scroll.verticalNormalizedPosition = 1f - t;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        /// <summary>自检用：当前建了多少项（含被滚动裁掉的）。</summary>
        public static int LastItemCount { get { return _builtFor; } }
    }
}
