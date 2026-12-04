using TMPro;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 全局唯一的中文字体资产（TMP SDF）。
    ///
    /// 为什么要有这一层：
    ///   1. uGUI 的 `Text` 是**位图字形**，画布缩放不是整数时必然糊（1600p 屏上 scaleFactor≈1.48）；
    ///      TMP 用 SDF（距离场），任意缩放都是锐的 —— 这是这次迁移的唯一目的；
    ///   2. 字体资产由 `IronCrown.EditorTools.TmpSetup` 用**系统楷体**生成
    ///      （`Assets/Resources/TMP/Kaiti SDF.asset`，动态图集，汉字按需光栅化，不预烘）；
    ///   3. 所有 UI 都从这里取字体，换字体只改一处。
    /// </summary>
    public static class UiFont
    {
        public const string ResourcePath = "TMP/Kaiti SDF";

        private static TMP_FontAsset _asset;
        private static bool _tried;

        public static TMP_FontAsset Asset
        {
            get
            {
                if (_asset != null || _tried) return _asset;
                _tried = true;

                _asset = Resources.Load<TMP_FontAsset>(ResourcePath);
                if (_asset == null)
                {
                    // 资产不在（没跑过 TmpSetup）：退回 TMP 内置的默认字体，至少不崩
                    _asset = TMP_Settings.defaultFontAsset;
                    Debug.LogWarning("[IronCrown] 找不到 Resources/" + ResourcePath + "，UI 退回 TMP 默认字体");
                }

                return _asset;
            }
        }

        /// <summary>
        /// 这个字符在字体资产里有没有字形。
        ///
        /// 为什么需要：字体是**子集化/动态**的楷体 SDF，楷体并不覆盖所有装饰符号 ——
        /// 之前用 `▾`（U+25BE）当展开标记，玩家看到的是一个方框。UI 里凡是"不是汉字也不是 ASCII"
        /// 的字符，都应该先问一句，再决定用不用。
        /// </summary>
        public static bool Has(char c)
        {
            var font = Asset;
            if (font == null) return false;

            TMP_Character ch;
            return font.characterLookupTable != null && font.characterLookupTable.TryGetValue(c, out ch);
        }

        /// <summary>
        /// uGUI 的 `TextAnchor` → TMP 的 `TextAlignmentOptions`。
        /// 保留自己的锚点枚举做参数，是为了让布局组（`childAlignment`）继续用 `TextAnchor`，两边不混。
        /// </summary>
        public static TextAlignmentOptions Align(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
                case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.Left;
            }
        }
    }
}
