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
        public const string SansResourcePath = "TMP/Noto Sans SC SDF";
        public const float TitleMinSize = 20f;

        private static TMP_FontAsset _asset;
        private static bool _tried;
        private static TMP_FontAsset _sans;
        private static bool _sansTried;
        private static bool _clearBody;

        /// <summary>
        /// 正文字体开关（设置→显示与系统→正文字体）。true 时 20 号以下换成无衬线
        /// （对应 15 / 17 两档正文），20 号及以上的标题/大数字仍是楷体；false 时全部保持楷体。
        /// </summary>
        public static bool ClearBody { get { return _clearBody; } }
        public static bool SansAvailable { get { return Sans != null; } }

        public static TMP_FontAsset Asset
        {
            get
            {
                return ForSize(0f);
            }
        }

        /// <summary>楷体资产。标题、启动页品牌字和旧预制体默认使用它。</summary>
        public static TMP_FontAsset Display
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

        /// <summary>无衬线正文字体（Noto Sans SC，OFL）。缺失时安全退回楷体。</summary>
        public static TMP_FontAsset Sans
        {
            get
            {
                if (_sans != null || _sansTried) return _sans;
                _sansTried = true;
                _sans = Resources.Load<TMP_FontAsset>(SansResourcePath);
                if (_sans == null)
                    Debug.LogWarning("[IronCrown] 找不到 Resources/" + SansResourcePath + "，正文字体开关退回楷体");
                return _sans;
            }
        }

        /// <summary>按字号取字体：正文开关打开时 20 号以下用无衬线，其余用楷体。</summary>
        public static TMP_FontAsset ForSize(float fontSize)
        {
            if (!_clearBody || fontSize >= TitleMinSize) return Display;
            var s = Sans;
            return s != null ? s : Display;
        }

        /// <summary>设置面板切换正文开关后调用：立即重刷当前场景所有 TMP 文本的字体。</summary>
        public static void SetClearBody(bool on)
        {
            if (_clearBody == on) return;
            _clearBody = on;
            RefreshAll();
        }

        /// <summary>
        /// 全场景 TMP 重刷字体。`FindObjectsOfType(..., true)` 包含隐藏面板；
        /// 新面板建好后也应调用一次（例如设置面板切换、规则页打开）。
        /// </summary>
        public static void RefreshAll()
        {
            var texts = Object.FindObjectsOfType<TMP_Text>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                var t = texts[i];
                if (t == null) continue;
                var f = ForSize(t.fontSize);
                if (f != null && t.font != f) t.font = f;
            }

            var inputs = Object.FindObjectsOfType<TMP_InputField>(true);
            for (int i = 0; i < inputs.Length; i++)
            {
                var field = inputs[i];
                if (field == null) continue;
                var f = ForSize(field.pointSize);
                if (f == null) continue;
                if (field.fontAsset != f) field.fontAsset = f;
                if (field.textComponent != null && field.textComponent.font != f)
                    field.textComponent.font = f;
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
            if (HasIn(Display, c)) return true;
            return _clearBody && HasIn(Sans, c);
        }

        private static bool HasIn(TMP_FontAsset font, char c)
        {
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
