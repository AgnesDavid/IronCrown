using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 代码里现搭一个 TMP 输入框。
    ///
    /// 为什么自己搭：工程里没有 TMP 的 InputField Prefab（TMP Essentials 只带默认资源），
    /// 而 `TMP_InputField` 又必须手动接上 textViewport / textComponent / placeholder，
    /// 少了任何一个都是"能点、能弹出键盘、但一个字打不进去"。
    ///
    /// 只支持单行 + 限长：这里要的是"给地图起个名字"和"直接填一个数字"，不需要多行富文本。
    /// </summary>
    public static class UiInput
    {
        public static TMP_InputField Create(Transform parent, Font font, Vector2 pos, Vector2 size,
                                            string placeholder, string initial, int maxChars,
                                            Action<string> onChanged)
        {
            var go = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var bg = go.GetComponent<Image>();
            bg.sprite = HudUI.RoundedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.10f, 0.13f, 0.18f, 0.98f);
            bg.raycastTarget = true;

            // Text Area：裁剪用的遮罩容器，TMP 的可见文本必须挂在它下面
            var areaGo = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
            areaGo.transform.SetParent(go.transform, false);
            var areaRt = areaGo.GetComponent<RectTransform>();
            areaRt.anchorMin = Vector2.zero;
            areaRt.anchorMax = Vector2.one;
            areaRt.offsetMin = new Vector2(8f, 3f);
            areaRt.offsetMax = new Vector2(-8f, -3f);

            var text = MakeText(areaGo.transform, "", font, 16, new Color(0.94f, 0.96f, 1f, 1f));
            text.alignment = TextAlignmentOptions.Left;

            var ph = MakeText(areaGo.transform, placeholder, font, 15, new Color(0.55f, 0.60f, 0.68f, 0.9f));
            ph.alignment = TextAlignmentOptions.Left;

            var field = go.GetComponent<TMP_InputField>();
            field.textViewport = areaRt;
            field.textComponent = text;
            field.placeholder = ph;
            field.fontAsset = UiFont.Asset;
            field.pointSize = 16;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.characterLimit = maxChars;
            field.caretWidth = 2;
            field.customCaretColor = true;
            field.caretColor = new Color(0.95f, 0.85f, 0.45f);
            field.selectionColor = new Color(0.30f, 0.45f, 0.60f, 0.6f);
            field.text = initial;

            if (onChanged != null) field.onValueChanged.AddListener(v => onChanged(v));
            return field;
        }

        private static TextMeshProUGUI MakeText(Transform parent, string s, Font font, int size, Color color)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.text = s;
            t.color = color;
            t.alignment = TextAlignmentOptions.Left;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            return t;
        }
    }
}
