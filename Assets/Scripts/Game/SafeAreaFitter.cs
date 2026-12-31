using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 把一块 RectTransform 的锚点收进屏幕安全区（刘海/挖孔/圆角），只改锚点，不改内容尺寸。
    ///
    /// 只在真机移动平台生效；桌面/编辑器保持全屏拉伸。Android 的
    /// `androidRenderOutsideSafeArea=0` 本身已把渲染限制在安全区，这个组件是第二道保险：
    /// HUD 和每个面板 Canvas 各自独立，靠 Screen.safeArea 的归一化比例收紧可用区域。
    ///
    /// 自检用 ForceForTests：批处理是编辑模式，Update/OnEnable 不一定会回调，所以提供
    /// ApplyNow() 让 UiLayoutCheck 可以显式设置模拟屏幕和安全区再量锚点。
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private static bool ForceForTests;
        private static int TestScreenW;
        private static int TestScreenH;
        private static Rect TestSafeArea;

        private RectTransform _rt;
        private Rect _lastSafe;
        private int _lastW = -1;
        private int _lastH = -1;
        private bool _lastForced;

        /// <summary>自检专用：模拟一台屏幕尺寸 + 安全区的移动设备（只影响接下来 Apply 的实例）。</summary>
        public static void SetTestSafeArea(int screenW, int screenH, Rect safe)
        {
            ForceForTests = true;
            TestScreenW = screenW;
            TestScreenH = screenH;
            TestSafeArea = safe;
        }

        /// <summary>结束模拟；之后桌面上所有实例都按全屏处理。</summary>
        public static void ClearTestSafeArea()
        {
            ForceForTests = false;
        }

        /// <summary>
        /// 把屏幕像素安全区换算成锚点比例。屏幕尺寸非法或安全区退化时返回 false（调用方回退为全屏）。
        /// </summary>
        public static bool TryComputeAnchors(int screenW, int screenH, Rect safe,
            out Vector2 anchorMin, out Vector2 anchorMax)
        {
            anchorMin = Vector2.zero;
            anchorMax = Vector2.one;
            if (screenW <= 0 || screenH <= 0) return false;
            float x0 = Mathf.Clamp(safe.xMin, 0f, screenW);
            float y0 = Mathf.Clamp(safe.yMin, 0f, screenH);
            float x1 = Mathf.Clamp(safe.xMax, 0f, screenW);
            float y1 = Mathf.Clamp(safe.yMax, 0f, screenH);
            if (x1 - x0 < 1f || y1 - y0 < 1f) return false;
            // 防呆：个别设备/引擎版本在横屏时会把安全区报成竖屏尺寸（宽只有屏幕的 45%）。
            // 真刘海最多切掉一小条；安全区不足一半就退回全屏，别把 HUD 挤到左半边。
            if (x1 - x0 < screenW * 0.5f || y1 - y0 < screenH * 0.5f) return false;
            anchorMin = new Vector2(x0 / screenW, y0 / screenH);
            anchorMax = new Vector2(x1 / screenW, y1 / screenH);
            return true;
        }

        private void OnEnable()
        {
            _rt = (RectTransform)transform;
            Apply();
        }

        private void Update()
        {
            if (!ForceForTests && !Application.isMobilePlatform) return;
            if (_rt == null) _rt = (RectTransform)transform;
            int w, h;
            Rect safe;
            if (!TryReadScreen(out w, out h, out safe)) return;
            if (_lastForced == ForceForTests && _lastW == w && _lastH == h && _lastSafe == safe) return;
            Apply();
        }

        /// <summary>立刻按当前/模拟的安全区刷新锚点（自检、或旋转后需要强制刷新时用）。</summary>
        public void ApplyNow()
        {
            if (_rt == null) _rt = (RectTransform)transform;
            Apply();
        }

        private void Apply()
        {
            _lastForced = ForceForTests;
            if (_rt == null) _rt = (RectTransform)transform;
            if (_rt == null) return;

            int w, h;
            Rect safe;
            if (!TryReadScreen(out w, out h, out safe))
            {
                Stretch();
                return;
            }
            _lastW = w;
            _lastH = h;
            _lastSafe = safe;

            Vector2 min, max;
            if (!TryComputeAnchors(w, h, safe, out min, out max))
            {
                if (Application.isMobilePlatform || ForceForTests)
                {
                    Debug.LogWarning("[安全区] 安全区数值不可信/退化，回退全屏：屏幕 " + w + "×" + h
                        + " 安全区 (" + safe.xMin.ToString("0") + "," + safe.yMin.ToString("0") + ","
                        + safe.width.ToString("0") + "×" + safe.height.ToString("0") + ")");
                }
                Stretch();
                return;
            }
            _rt.anchorMin = min;
            _rt.anchorMax = max;
            _rt.offsetMin = Vector2.zero;
            _rt.offsetMax = Vector2.zero;
            // 真机日志里能直接看到 Screen.safeArea 与换算结果，方便定位"资源栏/按钮被裁掉"这类反馈。
            Debug.Log("[安全区] 屏幕 " + w + "×" + h + " 安全区 (" + safe.xMin.ToString("0") + ","
                + safe.yMin.ToString("0") + "," + safe.width.ToString("0") + "×" + safe.height.ToString("0")
                + ") → 锚点 (" + min.x.ToString("0.000") + "," + min.y.ToString("0.000") + ")…("
                + max.x.ToString("0.000") + "," + max.y.ToString("0.000") + ")");
        }

        private static bool TryReadScreen(out int w, out int h, out Rect safe)
        {
            if (ForceForTests)
            {
                w = TestScreenW;
                h = TestScreenH;
                safe = TestSafeArea;
                return true;
            }
            if (Application.isMobilePlatform)
            {
                w = Screen.width;
                h = Screen.height;
                safe = Screen.safeArea;
                return true;
            }
            w = 0;
            h = 0;
            safe = new Rect();
            return false;
        }

        private void Stretch()
        {
            _lastW = -1;
            _lastH = -1;
            if (_rt == null) return;
            _rt.anchorMin = Vector2.zero;
            _rt.anchorMax = Vector2.one;
            _rt.offsetMin = Vector2.zero;
            _rt.offsetMax = Vector2.zero;
        }
    }
}
