using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 回放时屏幕底部的一条提示：告诉玩家"你现在是在看录像，不是你打"，
    /// 以及暂停/倍速/退出分别按什么。层级 120（压住 HUD，但在启动页之下）。
    /// </summary>
    public sealed class ReplayBanner : MonoBehaviour
    {
        private GameObject _canvasGo;
        private TextMeshProUGUI _text;

        public void Init(Font font)
        {
            _canvasGo = new GameObject("ReplayBanner", typeof(RectTransform));
            _canvasGo.transform.SetParent(transform, false);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            HudUI.ConfigureScaler(scaler);

            var root = _canvasGo.GetComponent<RectTransform>();

            var pill = new GameObject("Pill", typeof(RectTransform), typeof(Image));
            pill.transform.SetParent(root, false);
            var prt = pill.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 0f);
            prt.anchorMax = new Vector2(0.5f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.anchoredPosition = new Vector2(0f, 24f);
            prt.sizeDelta = new Vector2(720f, 44f);

            var img = pill.GetComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = new Color(0.06f, 0.08f, 0.11f, 0.92f);
            img.raycastTarget = false;   // 别挡住底下的点击

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(pill.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            _text = textGo.GetComponent<TextMeshProUGUI>();
            _text.font = UiFont.Asset;
            _text.fontSize = 20;
            _text.alignment = TextAlignmentOptions.Center;
            _text.color = new Color(0.92f, 0.90f, 0.80f);
            _text.raycastTarget = false;
            _text.enableWordWrapping = false;
            _text.overflowMode = TextOverflowModes.Overflow;

            _canvasGo.SetActive(false);
        }

        public void Set(string line)
        {
            if (_canvasGo == null) return;
            if (!_canvasGo.activeSelf) _canvasGo.SetActive(true);
            if (_text != null && _text.text != line) _text.text = line;
        }

        public void Hide()
        {
            if (_canvasGo != null) _canvasGo.SetActive(false);
        }
    }
}
