using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 2026-12-29：给统一的纸底按钮加 100–160ms 的悬停/按下/选中缩放过渡。
    ///
    /// 只改局部缩放，不改 RectTransform 尺寸或布局；鼠标点击造成的选中不当作键盘焦点，
    /// 避免“最后点过的按钮一直放大”。键盘/手柄通过 EventSystem 选中时才会进入焦点态。
    /// 目前游戏的方向键仍由相机占用，完整的跨按钮焦点导航以后再做。
    /// </summary>
    public sealed class UiButtonMotion : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler,
        ISelectHandler, IDeselectHandler
    {
        private const float HoverScale = 1.015f;
        private const float PressScale = 0.985f;
        private const float FocusScale = 1.020f;
        private const float Speed = 22f;

        private Vector3 _baseScale = Vector3.one;
        private bool _baseCaptured;
        private bool _hover, _pressed, _focused, _pointerSelecting;

        /// <summary>
        /// 预制体里的按钮（TopBar / SelPanel / F4）不走 StyleButton，统一在启动最后补一次。
        /// 这次补完后新创建的按钮由 StyleButton 自动挂上。
        /// </summary>
        public static void AttachToAllButtons()
        {
            var buttons = Object.FindObjectsOfType<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null) continue;
                if (buttons[i].GetComponent<UiButtonMotion>() == null)
                    buttons[i].gameObject.AddComponent<UiButtonMotion>();
            }
        }

        private void OnEnable()
        {
            if (!_baseCaptured)
            {
                _baseScale = transform.localScale;
                _baseCaptured = true;
            }
            _hover = _pressed = _focused = _pointerSelecting = false;
            transform.localScale = _baseScale;
        }

        private void OnDisable()
        {
            if (_baseCaptured) transform.localScale = _baseScale;
            _hover = _pressed = _focused = _pointerSelecting = false;
        }

        private void Update()
        {
            if (!_baseCaptured)
            {
                _baseScale = transform.localScale;
                _baseCaptured = true;
            }

            float target = _pressed ? PressScale : (_hover ? HoverScale : (_focused ? FocusScale : 1f));
            float current = _baseScale.x != 0f ? transform.localScale.x / _baseScale.x : 1f;
            float next = Mathf.Lerp(current, target, 1f - Mathf.Exp(-Speed * Time.unscaledDeltaTime));
            if (Mathf.Abs(next - target) < 0.0002f) next = target;
            transform.localScale = new Vector3(_baseScale.x * next, _baseScale.y * next, _baseScale.z);
        }

        public void OnPointerEnter(PointerEventData eventData) { _hover = true; }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hover = false;
            _pressed = false;
            _pointerSelecting = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _pointerSelecting = true;
            _pressed = true;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressed = false;
            _pointerSelecting = false;
        }

        public void OnSelect(BaseEventData eventData)
        {
            // 鼠标按下也会触发 Selectable 选中；那不是焦点态。
            if (!_pointerSelecting) _focused = true;
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _focused = false;
        }
    }
}
