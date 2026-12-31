using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 触摸端的面板浏览包装（Android）。
    ///
    /// 桌面面板的窗体是固定的 1320×660 / 1200×871 / 980×680，设置行高 42、参数表格行高 30，
    /// 在 2400×1080/420dpi 手机上只有 19/14 dp，手指点不准，也没有滚动。这里不改面板本身的
    /// 排版代码，而是在运行时把整张窗体搬进一个全屏双向 ScrollRect，并整体放大：
    ///
    ///   Canvas 根
    ///     Dim（原有的全屏遮罩，留在滚动区后面）
    ///     TouchScroll（全屏 ScrollRect，吃掉空白处点击，避免漏成世界/遮罩点击）
    ///       View（透明 Image + RectMask2D，raycastTarget=true 才能拖动滚动）
    ///         Content（左上锚点，尺寸 = 窗体原尺寸 × zoom）
    ///           Window（原窗体，居中锚点，localScale = zoom）
    ///     TouchPanelBack（常驻右上，滚到任何位置都能关）
    ///
    /// 只在 DeviceInput.IsTouch 时由各面板 Build 末尾调用；桌面完全不进这里。
    /// 注意：窗体里原来直接用 `transform.parent` 当“画布根”的代码，在包装后拿到的是 Content，
    /// 必须改成各自的 Canvas 根（例如 SettingsPanel 里的规则页）。
    /// </summary>
    public sealed class TouchPanelView : MonoBehaviour
    {
        /// <summary>
        /// 面板放大基准（按 120% 界面大小算）。2026-12-31 用户反馈 0.321 的 2.2/2.4 倍太大，
        /// 只有把界面大小改到 80% 才能正常浏览；现在基准改回 80% 时代看到的物理尺寸：
        /// 设置行 42×1.5、F4 行 30×1.6、回放行 46×1.5、结算按钮 52×1.35（约 36/27/39/40 dp @2400×1080/420dpi）。
        /// 实际倍率还会按当前界面大小自适应（见 EffectiveZoom），所以 80% / 100% / 120% 看起来一样大。
        /// </summary>
        public const float SettingsZoom = 1.5f;
        public const float TuningZoom = 1.6f;
        public const float ReplayZoom = 1.5f;
        public const float EndZoom = 1.35f;
        /// <summary>规则与数据页（0.323）：面板 1060 宽 × 1.5 ≈ 1590，正好放进 1600 参考宽。</summary>
        public const float RulesZoom = 1.5f;

        private const float BackW = 180f;
        private const float BackH = 96f;
        private const float BackMargin = 24f;

        private RectTransform _scrollRoot;
        private RectTransform _viewport;
        private RectTransform _content;
        private ScrollRect _scroll;
        private RectTransform _window;
        private float _baseZoom = 1f;
        private float _zoom = 1f;
        private bool _ready;
        private bool _resetScroll;
        private Vector2 _appliedWindowSize = new Vector2(-1f, -1f);

        public ScrollRect Scroll { get { return _scroll; } }
        public RectTransform Content { get { return _content; } }
        public float Zoom { get { return _zoom; } }

        /// <summary>
        /// 把"按 120% 界面大小定的放大基准"换算成当前界面大小下的倍率，让面板的物理大小不随
        /// 设置里的界面大小 80%/90%/100%/110%/120% 变化（0.321 只乘固定倍数，120% 时大得没法看）。
        /// </summary>
        public static float EffectiveZoom(float baseZoom)
        {
            float scale = Mathf.Max(0.5f, GameSettings.UiScale);
            return Mathf.Clamp(baseZoom * 1.2f / scale, 0.8f, 3.2f);
        }

        /// <summary>
        /// 把一张桌面窗体包成触摸可滚动的浏览视图。
        /// <paramref name="canvasRoot"/> 必须是面板自己的 Canvas 根（返回按钮挂在它下面）；
        /// <paramref name="window"/> 是原来的窗体 RectTransform（下面所有内容保持原样）；
        /// <paramref name="onBack"/> 用于右上角「返回」；没有关闭语义的面板（结算）传 addBack=false。
        /// </summary>
        public static TouchPanelView Wrap(Transform canvasRoot, RectTransform window, float zoom,
            Action onBack, string backLabel = "返回", bool addBack = true)
        {
            if (canvasRoot == null || window == null) return null;
            var existing = window.GetComponent<TouchPanelView>();
            if (existing != null) return existing;

            var view = window.gameObject.AddComponent<TouchPanelView>();
            view.Setup(canvasRoot, window, zoom, onBack, backLabel, addBack);
            return view;
        }

        private void Setup(Transform canvasRoot, RectTransform window, float zoom,
            Action onBack, string backLabel, bool addBack)
        {
            _window = window;
            _baseZoom = Mathf.Max(1f, zoom);
            _zoom = EffectiveZoom(_baseZoom);

            // ---- 全屏滚动区 ----
            var scrollGo = new GameObject("TouchScroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(canvasRoot, false);
            _scrollRoot = (RectTransform)scrollGo.transform;
            Stretch(_scrollRoot);
            var scrollImg = scrollGo.GetComponent<Image>();
            scrollImg.color = Color.clear;
            scrollImg.raycastTarget = true;   // 吃掉空白点击：不让它落到后面的 Dim 或世界
            scrollImg.sprite = null;

            // ---- 视口：RectMask2D 只裁显示，不裁输入；透明 Image 负责接住拖动 ----
            var viewGo = new GameObject("View", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewGo.transform.SetParent(scrollGo.transform, false);
            _viewport = (RectTransform)viewGo.transform;
            Stretch(_viewport);
            var viewImg = viewGo.GetComponent<Image>();
            viewImg.color = Color.clear;
            viewImg.raycastTarget = true;

            // ---- 内容：左上角锚点，宽高 = 窗体原尺寸 × zoom ----
            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewGo.transform, false);
            _content = (RectTransform)contentGo.transform;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(0f, 1f);
            _content.pivot = new Vector2(0f, 1f);
            _content.anchoredPosition = Vector2.zero;
            _content.sizeDelta = new Vector2(100f, 100f);

            _scroll = scrollGo.GetComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.content = _content;
            _scroll.horizontal = true;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.inertia = true;
            _scroll.decelerationRate = 0.135f;
            _scroll.scrollSensitivity = 48f;
            _scroll.horizontalScrollbar = null;
            _scroll.verticalScrollbar = null;

            // ---- 原窗体搬进 Content ----
            window.SetParent(_content, false);
            window.anchorMin = new Vector2(0.5f, 0.5f);
            window.anchorMax = new Vector2(0.5f, 0.5f);
            window.pivot = new Vector2(0.5f, 0.5f);
            window.anchoredPosition = Vector2.zero;
            window.localRotation = Quaternion.identity;
            window.localScale = new Vector3(_zoom, _zoom, 1f);

            if (addBack) BuildBack(onBack, backLabel);

            // 真机上只让滚动区/返回键进入安全区；Dim 仍留在全屏（遮住刘海区，防止点击漏到世界）。
            scrollGo.AddComponent<SafeAreaFitter>();

            _ready = true;
            _resetScroll = true;
            ApplyWindowSize(true);
            if (window.gameObject.activeInHierarchy && _resetScroll) ResetScroll();
        }

        private void BuildBack(Action onBack, string label)
        {
            var go = new GameObject("TouchPanelBack", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_scrollRoot, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-BackMargin, -BackMargin);
            rt.sizeDelta = new Vector2(BackW, BackH);

            var img = go.GetComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = UiTheme.ButtonQuiet;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);
            if (onBack != null) btn.onClick.AddListener(() => onBack());

            var shadow = go.AddComponent<Shadow>();
            UiTheme.StylePanelShadow(shadow, -6f);

            var textGo = new GameObject("Label", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var trt = (RectTransform)textGo.transform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            var t = textGo.AddComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = 32;
            t.fontStyle = FontStyles.Bold;
            t.text = label;
            t.alignment = TextAlignmentOptions.Center;
            t.color = UiTheme.PaperLight;
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;

            // 挂在安全区滚动区的最后：不管 Content 滚到哪，「返回」都压在滚动内容之上，
            // 真机安全区收紧时也跟着收进刘海以内。
            go.transform.SetAsLastSibling();
        }

        private void OnEnable()
        {
            OnPanelShown();
        }

        private void LateUpdate()
        {
            if (!_ready) return;
            // 设置面板里改界面大小时，滚动区域/画布参考分辨率会变；倍率跟着反向补偿，面板不会突然变大变小。
            RefreshZoom();
            // 参数面板（ContentSizeFitter）切页签时高度会变；每帧读一次矩形，变了就同步 Content。
            ApplyWindowSize(false);
            if (_resetScroll) ResetScroll();
        }

        private void RefreshZoom()
        {
            if (_window == null) return;
            float z = EffectiveZoom(_baseZoom);
            if (Mathf.Abs(z - _zoom) < 0.001f) return;
            _zoom = z;
            _window.localScale = new Vector3(_zoom, _zoom, 1f);
            _appliedWindowSize = new Vector2(-1f, -1f);
            if (_scroll != null) _scroll.StopMovement();
        }

        /// <summary>自检/外部强制刷新：重新按当前窗体矩形算 Content，并在尚未定位时回到左上角。</summary>
        public void RefreshLayout()
        {
            if (!_ready) return;
            RefreshZoom();
            ApplyWindowSize(true);
            if (_resetScroll) ResetScroll();
        }

        /// <summary>
        /// 面板每次打开时由 SetOpen/Show 显式调用：重新量窗体、回到左上角。
        /// 不单靠 OnEnable，因为条目/按钮的打开路径可能直接切 Canvas 的 active 状态，
        /// 而且批处理自检（编辑模式）不会自动回调 OnEnable。
        /// </summary>
        public void OnPanelShown()
        {
            if (!_ready) return;
            RefreshZoom();
            _resetScroll = true;
            _appliedWindowSize = new Vector2(-1f, -1f);
            ApplyWindowSize(true);
            if (_resetScroll) ResetScroll();
        }

        private void ApplyWindowSize(bool forceLayout)
        {
            if (_window == null || _content == null) return;
            // 只在打开/尺寸变化时强制一次布局（初始化时 ContentSizeFitter 还没跑完）；
            // 平时靠 Canvas 自己的布局更新，下一帧从这里读到新尺寸。
            if (forceLayout) LayoutRebuilder.ForceRebuildLayoutImmediate(_window);

            Vector2 size = _window.rect.size;
            if (size.x <= 0f || size.y <= 0f) return;
            if ((size - _appliedWindowSize).sqrMagnitude < 0.01f) return;

            _appliedWindowSize = size;
            _content.sizeDelta = new Vector2(size.x * _zoom, size.y * _zoom);
            _scroll.StopMovement();
            // 尺寸变化后立刻重算边界，避免下一帧出现一帧空白/跳到别处。
            Canvas.ForceUpdateCanvases();
        }

        private void ResetScroll()
        {
            _resetScroll = false;
            if (_scroll == null || _content == null) return;
            Canvas.ForceUpdateCanvases();
            _scroll.StopMovement();
            _scroll.horizontalNormalizedPosition = 0f;   // 左上角打开
            _scroll.verticalNormalizedPosition = 1f;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
