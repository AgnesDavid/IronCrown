using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 窗口尺寸变化的响应：拖动窗口边缘时 Unity 只改 `Screen.width/height`，
    /// CanvasScaler 的 scaleFactor 会自己重算，但 **matchWidthOrHeight 和参考分辨率不会** ——
    /// 4:3 → 21:9 这类跨度下，`HudUI.ConfigureScaler` 里那套比例规则得重跑一遍，
    /// 否则底栏会按旧的匹配方式挤出去或者留一大截空白。
    ///
    /// 只在"宽或高真的变了"的那一帧做事，平时零开销。
    /// </summary>
    public sealed class WindowFit : MonoBehaviour
    {
        private int _w = -1;
        private int _h = -1;

        private void Update()
        {
            if (Screen.width == _w && Screen.height == _h) return;
            _w = Screen.width;
            _h = Screen.height;

            var scalers = FindObjectsOfType<CanvasScaler>(true);
            for (int i = 0; i < scalers.Length; i++) HudUI.ConfigureScaler(scalers[i]);
        }
    }
}
