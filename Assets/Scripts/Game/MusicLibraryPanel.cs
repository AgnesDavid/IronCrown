using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 自定义音乐库面板（0.327）：列表、试听选用、导入、删除。
    /// 从设置底部「自定义音乐」打开；关闭时由 BattleBootstrap 重新打开设置。
    /// 层级 206：设置 200 之上；点一行即设为当前自定义曲并切到「自定义音乐」模式。
    /// </summary>
    public sealed class MusicLibraryPanel : MonoBehaviour
    {
        private const int VisibleRows = 8;
        private const int MaxRows = CustomMusic.MaxTracks;
        private const float RowPitch = 56f;
        private const float RowHeight = 46f;
        private const float RowWidth = 780f;
        private const float DeleteX = 790f;
        private const float DeleteWidth = 86f;

        private GameObject _canvasGo;
        private TouchPanelView _touchView;
        private RectTransform _viewport;
        private RectTransform _content;
        private ScrollRect _scroll;
        private readonly List<CustomMusic.Entry> _entries = new List<CustomMusic.Entry>();
        private readonly Button[] _rowBtn = new Button[MaxRows];
        private readonly Image[] _rowBg = new Image[MaxRows];
        private readonly TextMeshProUGUI[] _rowText = new TextMeshProUGUI[MaxRows];
        private readonly Button[] _rowDel = new Button[MaxRows];
        private TextMeshProUGUI _empty;
        private TextMeshProUGUI _usage;
        private float _noticeUntil;
        private bool _importing;

        /// <summary>导入/选用/删除后通知设置页刷新「音乐」一行。</summary>
        public Action OnChanged;
        /// <summary>关闭时回调（从设置进来时重新打开设置）。</summary>
        public Action OnClosed;

        public bool IsOpen { get; private set; }

        public void Init(Font font)
        {
            Build();
            SetOpen(false);
        }

        public void SetOpen(bool open)
        {
            bool wasOpen = IsOpen;
            IsOpen = open;
            if (_canvasGo != null) _canvasGo.SetActive(open);
            if (open)
            {
                Refresh();
                if (_canvasGo != null) _canvasGo.transform.SetAsLastSibling();
                if (_touchView != null) _touchView.OnPanelShown();
            }
            else if (wasOpen && OnClosed != null)
            {
                OnClosed();
            }
        }

        private void Update()
        {
            if (!IsOpen) return;
            if (Input.GetKeyDown(KeyCode.Escape)) SetOpen(false);
            if (_noticeUntil > 0f && Time.unscaledTime >= _noticeUntil)
            {
                _noticeUntil = 0f;
                if (_usage != null)
                {
                    _usage.text = UsageText();
                    _usage.color = UiTheme.InkSoft;
                }
            }
        }

        public void Refresh()
        {
            _noticeUntil = 0f;
            CustomMusic.EnsureSelection();
            _entries.Clear();
            _entries.AddRange(CustomMusic.List());

            for (int i = 0; i < MaxRows; i++)
            {
                bool has = i < _entries.Count;
                if (_rowBtn[i] != null) _rowBtn[i].gameObject.SetActive(has);
                if (_rowDel[i] != null) _rowDel[i].gameObject.SetActive(has);
                if (!has) continue;

                var e = _entries[i];
                if (_rowText[i] != null)
                {
                    _rowText[i].text = (e.Selected ? "当前 · " : "") + e.Name + "    " + SizeText(e.Bytes);
                    _rowText[i].color = UiTheme.Ink;
                }
                if (_rowBg[i] != null)
                    _rowBg[i].color = e.Selected ? UiTheme.RowSelected : UiTheme.PaperLight;
            }

            if (_content != null)
            {
                float viewH = _viewport != null ? _viewport.rect.height : VisibleRows * RowPitch;
                _content.sizeDelta = new Vector2(0f, Mathf.Max(viewH, _entries.Count * RowPitch));
            }
            if (_scroll != null) _scroll.verticalNormalizedPosition = 1f;

            if (_empty != null) _empty.gameObject.SetActive(_entries.Count == 0);
            if (_usage != null)
            {
                _usage.text = UsageText();
                _usage.color = UiTheme.InkSoft;
            }
        }

        private string UsageText()
        {
            if (_entries.Count == 0)
                return "还没有自定义音乐 —— 点「导入音乐」添加 mp3 / ogg / wav（单首 ≤ 32 MB）";
            long bytes = 0;
            string current = "";
            for (int i = 0; i < _entries.Count; i++)
            {
                bytes += _entries[i].Bytes;
                if (_entries[i].Selected) current = _entries[i].Name;
            }
            return "共 " + _entries.Count + " 首 · " + SizeText(bytes)
                   + (current.Length > 0 ? " · 当前：" + current : "")
                   + "　（最多 " + CustomMusic.MaxTracks + " 首）";
        }

        private static string SizeText(long bytes)
        {
            if (bytes >= 1024L * 1024L) return (bytes / (1024f * 1024f)).ToString("0.0") + " MB";
            return (bytes / 1024f).ToString("0") + " KB";
        }

        private void ShowNotice(string msg, bool error)
        {
            if (_usage == null) return;
            _usage.text = msg;
            _usage.color = error ? UiTheme.Bad : UiTheme.Ok;
            _noticeUntil = Time.unscaledTime + 3f;
        }

        private void NotifyChanged()
        {
            if (OnChanged != null) OnChanged();
        }

        private void SelectTrack(int index)
        {
            if (index < 0 || index >= _entries.Count) return;
            string name = _entries[index].Name;
            if (!CustomMusic.Select(name))
            {
                ShowNotice("选用失败：文件不存在", true);
                Refresh();
                return;
            }
            GameSettings.MusicMode = GameSettings.MusicModeCustom;
            GameSettings.Save();
            Refresh();
            NotifyChanged();
            ShowNotice("已设为当前自定义曲：" + name, false);
            Debug.Log("[音乐] 选用自定义曲：" + name);
        }

        private void DeleteTrack(int index)
        {
            if (index < 0 || index >= _entries.Count) return;
            string name = _entries[index].Name;
            string error;
            if (!CustomMusic.Delete(name, out error))
            {
                ShowNotice("删除失败：" + error, true);
                Refresh();
                return;
            }
            bool empty = CustomMusic.Count == 0;
            if (empty && GameSettings.MusicMode == GameSettings.MusicModeCustom)
            {
                GameSettings.MusicMode = GameSettings.MusicModeBundled;
                GameSettings.Save();
                NotifyChanged();
            }
            Refresh();
            ShowNotice(empty ? "已删除：" + name + "；曲库为空，已切回内置曲" : "已删除：" + name, false);
            Debug.Log("[音乐] 删除自定义曲：" + name);
        }

        private void ImportTrack()
        {
            if (_importing) return;
            if (CustomMusic.Count >= CustomMusic.MaxTracks)
            {
                ShowNotice("曲库已满（最多 " + CustomMusic.MaxTracks + " 首），请先删除不用的曲子", true);
                return;
            }
            _importing = true;
            ShowNotice("请选择要导入的音频…", false);
            PortableFiles.OpenBinary("导入音乐", CustomMusic.Extensions, CustomMusic.MaxImportBytes,
                (fileName, bytes, error) =>
                {
                    _importing = false;
                    if (error != null) { ShowNotice("导入失败：" + error, true); return; }
                    if (bytes == null) { Refresh(); return; } // 取消
                    string savedName, importError;
                    if (!CustomMusic.ImportBytes(fileName, bytes, out savedName, out importError))
                    {
                        ShowNotice("导入失败：" + importError, true);
                        return;
                    }
                    CustomMusic.Select(savedName);
                    GameSettings.MusicMode = GameSettings.MusicModeCustom;
                    GameSettings.Save();
                    Refresh();
                    NotifyChanged();
                    ShowNotice("已导入并选用：" + savedName, false);
                    Debug.Log("[音乐] 自定义曲已导入：" + Path.Combine(CustomMusic.Dir, savedName));
                });
        }

        private void UseBundled()
        {
            GameSettings.MusicMode = GameSettings.MusicModeBundled;
            GameSettings.Save();
            NotifyChanged();
            ShowNotice("已切回内置曲（两首内置曲仍可在「设置 → 音乐」选择）", false);
        }

        // ---------------- 建界面 ----------------

        private void Build()
        {
            _canvasGo = new GameObject("MusicLibraryCanvas", typeof(RectTransform));
            _canvasGo.transform.SetParent(transform, false);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 206;

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            HudUI.ConfigureScaler(scaler);

            _canvasGo.AddComponent<GraphicRaycaster>();
            var root = _canvasGo.GetComponent<RectTransform>();

            var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            dim.transform.SetParent(root, false);
            var dimRt = dim.GetComponent<RectTransform>();
            dimRt.anchorMin = Vector2.zero;
            dimRt.anchorMax = Vector2.one;
            dimRt.offsetMin = Vector2.zero;
            dimRt.offsetMax = Vector2.zero;
            var dimImg = dim.GetComponent<Image>();
            dimImg.color = UiTheme.WindowScrim;
            dimImg.raycastTarget = true;

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(980f, 680f);
            var pimg = panel.GetComponent<Image>();
            UiTheme.Card(pimg, 0.99f);
            pimg.raycastTarget = true;
            var pshadow = panel.AddComponent<Shadow>();
            UiTheme.StylePanelShadow(pshadow, -8f);

            var title = MakeText(panel.transform, "自定义音乐", UiTheme.FontDisplay,
                new Vector2(0f, 292f), new Vector2(600f, 48f));
            title.fontStyle = FontStyles.Bold;
            title.color = UiTheme.Heading;

            MakeText(panel.transform,
                "导入自己的 mp3 / ogg / wav（单首 ≤ 32 MB），点一行设为当前自定义曲；内置两首曲仍保留。",
                UiTheme.FontBody, new Vector2(0f, 252f), new Vector2(880f, 30f)).color = UiTheme.InkSoft;

            var headRule = new GameObject("HeadRule", typeof(RectTransform), typeof(Image));
            headRule.transform.SetParent(panel.transform, false);
            var hrRt = headRule.GetComponent<RectTransform>();
            hrRt.anchorMin = new Vector2(0.5f, 0.5f);
            hrRt.anchorMax = new Vector2(0.5f, 0.5f);
            hrRt.pivot = new Vector2(0.5f, 0.5f);
            hrRt.anchoredPosition = new Vector2(0f, 226f);
            hrRt.sizeDelta = new Vector2(880f, 1f);
            var hrImg = headRule.GetComponent<Image>();
            hrImg.color = UiTheme.Divider;
            hrImg.raycastTarget = false;

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewportGo.transform.SetParent(panel.transform, false);
            _viewport = viewportGo.GetComponent<RectTransform>();
            _viewport.anchorMin = new Vector2(0.5f, 0.5f);
            _viewport.anchorMax = new Vector2(0.5f, 0.5f);
            _viewport.pivot = new Vector2(0.5f, 0.5f);
            _viewport.anchoredPosition = new Vector2(0f, -4f);
            _viewport.sizeDelta = new Vector2(880f, VisibleRows * RowPitch);
            var viewImg = viewportGo.GetComponent<Image>();
            viewImg.color = Color.clear;
            viewImg.raycastTarget = true;

            _scroll = viewportGo.AddComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 48f;

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewportGo.transform, false);
            _content = contentGo.GetComponent<RectTransform>();
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0f, 1f);
            _content.anchoredPosition = Vector2.zero;
            _content.sizeDelta = new Vector2(0f, VisibleRows * RowPitch);
            _scroll.content = _content;

            var barGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            barGo.transform.SetParent(panel.transform, false);
            var barRt = barGo.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0.5f, 0.5f);
            barRt.anchorMax = new Vector2(0.5f, 0.5f);
            barRt.pivot = new Vector2(0.5f, 0.5f);
            barRt.anchoredPosition = new Vector2(452f, -4f);
            barRt.sizeDelta = new Vector2(14f, VisibleRows * RowPitch);
            var track = barGo.GetComponent<Image>();
            track.sprite = HudUI.RoundedSprite;
            track.type = Image.Type.Sliced;
            track.color = UiTheme.ScrollTrack;
            track.raycastTarget = true;

            var slide = new GameObject("Sliding Area", typeof(RectTransform));
            slide.transform.SetParent(barGo.transform, false);
            var slideRt = slide.GetComponent<RectTransform>();
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(2f, 2f);
            slideRt.offsetMax = new Vector2(-2f, -2f);

            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(slide.transform, false);
            var handleRt = handle.GetComponent<RectTransform>();
            handleRt.anchorMin = new Vector2(0f, 0f);
            handleRt.anchorMax = new Vector2(1f, 0.25f);
            handleRt.offsetMin = Vector2.zero;
            handleRt.offsetMax = Vector2.zero;
            var handleImg = handle.GetComponent<Image>();
            handleImg.sprite = HudUI.RoundedSprite;
            handleImg.type = Image.Type.Sliced;
            handleImg.color = UiTheme.ScrollHandle;

            var bar = barGo.GetComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = handleRt;
            bar.targetGraphic = handleImg;
            bar.value = 1f;
            _scroll.verticalScrollbar = bar;
            _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            _scroll.verticalScrollbarSpacing = 8f;

            for (int i = 0; i < MaxRows; i++)
            {
                int index = i;
                float y = -i * RowPitch;
                var row = MakeButton(_content, "", new Vector2(0f, y), new Vector2(RowWidth, RowHeight),
                    UiTheme.PaperLight, UiTheme.FontBody, () => SelectTrack(index));
                row.gameObject.name = "Row" + i;
                _rowBtn[i] = row;
                _rowBg[i] = row.GetComponent<Image>();
                _rowText[i] = LabelOf(row);
                var rowRt = (RectTransform)row.transform;
                rowRt.anchorMin = rowRt.anchorMax = new Vector2(0f, 1f);
                rowRt.pivot = new Vector2(0f, 1f);
                rowRt.anchoredPosition = new Vector2(0f, y);

                var del = MakeButton(_content, "删", new Vector2(DeleteX, y), new Vector2(DeleteWidth, RowHeight),
                    UiTheme.Tinted(UiTheme.Bad, 0.30f), UiTheme.FontBody, () => DeleteTrack(index));
                del.gameObject.name = "Del" + i;
                LabelOf(del).alignment = TextAlignmentOptions.Center;
                _rowDel[i] = del;
                var delRt = (RectTransform)del.transform;
                delRt.anchorMin = delRt.anchorMax = new Vector2(0f, 1f);
                delRt.pivot = new Vector2(0f, 1f);
                delRt.anchoredPosition = new Vector2(DeleteX, y);
                row.gameObject.SetActive(false);
                del.gameObject.SetActive(false);
            }

            _empty = MakeText(panel.transform, "还没有自定义音乐 —— 点「导入音乐」添加 mp3 / ogg / wav。",
                UiTheme.FontHeading, new Vector2(0f, -4f), new Vector2(860f, 40f));
            _empty.color = UiTheme.InkFaint;

            _usage = MakeText(panel.transform, "", UiTheme.FontCaption,
                new Vector2(0f, -250f), new Vector2(860f, 24f));
            _usage.color = UiTheme.InkSoft;

            MakeButton(panel.transform, "导入音乐", new Vector2(-260f, -290f), new Vector2(220f, 54f),
                UiTheme.PaperDeep, UiTheme.FontBody, ImportTrack);
            MakeButton(panel.transform, "改用内置曲", new Vector2(-30f, -290f), new Vector2(200f, 54f),
                UiTheme.PaperDeep, UiTheme.FontBody, UseBundled);
            MakeButton(panel.transform, "关  闭", new Vector2(190f, -290f), new Vector2(160f, 54f),
                UiTheme.PaperDeep, UiTheme.FontSubheading, () => SetOpen(false));

            if (DeviceInput.IsTouch)
                _touchView = TouchPanelView.Wrap(_canvasGo.transform, (RectTransform)panel.transform,
                    TouchPanelView.ReplayZoom, () => SetOpen(false));
        }

        private static TextMeshProUGUI MakeText(Transform parent, string content, int size, Vector2 pos, Vector2 sizeDelta)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;

            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.text = content;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;

            var shadow = go.GetComponent<Shadow>();
            UiTheme.StyleSoftTextShadow(shadow);

            return t;
        }

        private static Button MakeButton(Transform parent, string label, Vector2 pos, Vector2 size,
                                         Color color, int fontSize, Action onClick)
        {
            var go = new GameObject("Btn." + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.sprite = HudUI.RoundedSprite;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(16f, 0f);
            trt.offsetMax = new Vector2(-16f, 0f);

            var t = textGo.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = fontSize;
            t.text = label;
            t.alignment = TextAlignmentOptions.Left;
            t.color = UiTheme.Ink;
            t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;

            return btn;
        }

        private static TextMeshProUGUI LabelOf(Button b)
        {
            return b == null ? null : b.GetComponentInChildren<TextMeshProUGUI>();
        }
    }
}
