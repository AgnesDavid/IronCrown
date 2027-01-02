using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 回放列表：启动页点「回放」打开，列出最近几局录像，点一行就重看。
    ///
    /// 为什么单独一个面板而不是塞进设置里：录像会一直增加，属于"内容"不属于"配置"。
    /// 层级 205：压住启动页(100)，比设置(200)高一点，关掉才回得到启动页。
    /// </summary>
    public sealed class ReplayPanel : MonoBehaviour
    {
        /// <summary>一屏显示 8 行、可以滚完全部录像（2026-12-15 玩家要求支持滚动）。</summary>
        private const int VisibleRows = 8;
        /// <summary>预分配上限；面板只按当前 Replays.MaxFiles 创建/显示行，槽位设置可在 F4 改。</summary>
        private const int MaxRows = Replays.MaxAllowedFiles;
        private const float RowPitch = 56f;
        private const float RowHeight = 46f;
        private const float RowWidth = 700f;
        private const float ExportX = 708f;
        private const float ExportWidth = 82f;
        private const float DeleteX = 798f;

        private GameObject _canvasGo;
        private TouchPanelView _touchView;
        private RectTransform _viewport;
        private RectTransform _content;
        private ScrollRect _scroll;
        private readonly List<Replays.Entry> _entries = new List<Replays.Entry>();
        private readonly Button[] _rowBtn = new Button[MaxRows];
        private readonly Button[] _rowExp = new Button[MaxRows];
        private readonly Button[] _rowDel = new Button[MaxRows];
        private readonly TextMeshProUGUI[] _rowText = new TextMeshProUGUI[MaxRows];
        private int _builtRows;
        private TextMeshProUGUI _empty;
        private TextMeshProUGUI _usage;
        private float _noticeUntil;

        /// <summary>点某一行：参数是录像文件路径。由 BattleBootstrap 注入。</summary>
        public Action<string> OnPlay;

        public bool IsOpen { get; private set; }

        public void Init(Font font)
        {
            Build();
            SetOpen(false);
        }

        public void SetOpen(bool open)
        {
            IsOpen = open;
            if (_canvasGo != null) _canvasGo.SetActive(open);
            if (open)
            {
                Refresh();
                if (_canvasGo != null) _canvasGo.transform.SetAsLastSibling();
                if (_touchView != null) _touchView.OnPanelShown();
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
            int rows = Mathf.Clamp(Replays.MaxFiles, 1, MaxRows);
            _entries.Clear();
            _entries.AddRange(Replays.List(rows));
            EnsureRows(rows);

            for (int i = 0; i < _builtRows; i++)
            {
                bool has = i < rows && i < _entries.Count;
                if (_rowBtn[i] != null) _rowBtn[i].gameObject.SetActive(has);
                if (_rowExp[i] != null) _rowExp[i].gameObject.SetActive(has);
                if (_rowDel[i] != null) _rowDel[i].gameObject.SetActive(has);
                if (!has) continue;

                var e = _entries[i];
                if (_rowText[i] != null)
                {
                    _rowText[i].text = e.When.ToString("MM-dd HH:mm") + "   ·   " + e.Title;
                }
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
            int n;
            long bytes = Replays.Usage(out n);
            return n == 0
                ? "还没有录像 —— 打完一局就会出现在这里（可以在设置里关掉录制）"
                : "共 " + n + " 份 · " + (bytes < 1024 * 1024
                    ? (bytes / 1024f).ToString("0.0") + " KB"
                    : (bytes / (1024f * 1024f)).ToString("0.00") + " MB")
                  + "　（最多留 " + Replays.MaxFiles + " 份，超了自动删最旧的）";
        }

        /// <summary>临时状态覆盖 _usage 行，3 秒后恢复；避免在 680 高面板里再挤一行。</summary>
        private void ShowNotice(string msg, bool error)
        {
            if (_usage == null) return;
            _usage.text = msg;
            _usage.color = error ? UiTheme.Bad : UiTheme.Ok;
            _noticeUntil = Time.unscaledTime + 3f;
        }

        private void Play(int index)
        {
            if (index < 0 || index >= _entries.Count) return;
            string path = _entries[index].Path;
            SetOpen(false);
            if (OnPlay != null) OnPlay(path);
        }

        private void Delete(int index)
        {
            if (index < 0 || index >= _entries.Count) return;
            Replays.Delete(_entries[index].Path);
            Refresh();
        }

        /// <summary>0.325：把该行回放另存到用户选的位置（原样导出 .icr 文本）。</summary>
        private void Export(int index)
        {
            if (index < 0 || index >= _entries.Count) return;
            var e = _entries[index];
            string text;
            try
            {
                if (!File.Exists(e.Path)) { ShowNotice("导出失败：文件已不存在", true); return; }
                text = File.ReadAllText(e.Path, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                ShowNotice("导出失败：" + ex.Message, true);
                return;
            }
            PortableFiles.SaveText("导出回放", e.FileName, ReplayTransfer.Ext, text, (ok, err) =>
            {
                if (ok) ShowNotice("已导出：" + e.FileName, false);
                else if (err != null) ShowNotice("导出失败：" + err, true);
            });
        }

        /// <summary>0.325：从外部 .icr 文件导入回放；先校验再落盘，不覆盖同名文件。</summary>
        private void Import()
        {
            PortableFiles.OpenText("导入回放", ReplayTransfer.Ext, (fileName, text, error) =>
            {
                if (error != null) { ShowNotice("导入失败：" + error, true); return; }
                if (text == null) return;
                string savedPath, importError;
                if (!ReplayTransfer.ImportText(fileName, text, out savedPath, out importError))
                {
                    ShowNotice("导入失败：" + importError, true);
                    return;
                }
                Refresh();
                ShowNotice("已导入：" + Path.GetFileName(savedPath), false);
                Debug.Log("[IronCrown] 回放已导入：" + savedPath);
            });
        }

        // ---------------- 建界面 ----------------

        private void Build()
        {
            _canvasGo = new GameObject("ReplayCanvas", typeof(RectTransform));
            _canvasGo.transform.SetParent(transform, false);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 205;

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            HudUI.ConfigureScaler(scaler);

            _canvasGo.AddComponent<GraphicRaycaster>();
            var root = _canvasGo.GetComponent<RectTransform>();

            // 全屏遮罩：吃掉世界点击，也把启动页压暗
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

            var title = MakeText(panel.transform, "回  放", UiTheme.FontDisplay, new Vector2(0f, 292f), new Vector2(600f, 48f));
            title.fontStyle = FontStyles.Bold;
            title.color = UiTheme.Heading;

            MakeText(panel.transform, "每局打完自动存一份（设置里可关）。点一行重看；右侧可导出/删除，下方可导入 .icr。", UiTheme.FontBody,
                new Vector2(0f, 252f), new Vector2(860f, 30f))
                .color = UiTheme.InkSoft;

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

            // 滚动列表：一屏 8 行，最多 60 份。行对象一次性建好（避免每次刷新
            // Destroy/Instantiate），刷新时只切显隐和高度。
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

            EnsureRows(Replays.MaxFiles);

            _empty = MakeText(panel.transform, "还没有录像 —— 打完一局就会出现在这里。", UiTheme.FontHeading,
                              new Vector2(0f, -4f), new Vector2(860f, 40f));
            _empty.color = UiTheme.InkFaint;

            // 占用统计：玩家问过"回放会占多少空间"，那就直接把数字摆在脸上
            _usage = MakeText(panel.transform, "", UiTheme.FontCaption, new Vector2(0f, -250f), new Vector2(860f, 24f));
            _usage.color = UiTheme.InkSoft;

            MakeButton(panel.transform, "清空", new Vector2(-110f, -290f), new Vector2(160f, 54f),
                UiTheme.Tinted(UiTheme.Bad, 0.34f), UiTheme.FontBody, () =>
                {
                    Replays.DeleteAll();
                    Refresh();
                });

            MakeButton(panel.transform, "导入回放", new Vector2(-330f, -290f), new Vector2(200f, 54f),
                UiTheme.PaperDeep, UiTheme.FontBody, Import);

            MakeButton(panel.transform, "关  闭", new Vector2(90f, -290f), new Vector2(180f, 54f),
                UiTheme.PaperDeep, UiTheme.FontSubheading, () => SetOpen(false));

            // 触摸端：回放行高 46 单位（≈20 dp）放大到 ≈46 dp，并允许拖动窗体查看被手机裁掉的部分。
            // 列表内部还有一个自己的 ScrollRect：在列表上拖动仍然滚列表，拖标题/边距才会滚外层。
            if (DeviceInput.IsTouch)
                _touchView = TouchPanelView.Wrap(_canvasGo.transform, (RectTransform)panel.transform,
                    TouchPanelView.ReplayZoom, () => SetOpen(false));
        }

        /// <summary>
        /// 2026-12-29：槽位上限可在 F4「其它」页修改。行按钮按需创建，不把 500 行一次性塞进内存；
        /// 减少槽位时多出来的行只隐藏，下次调大直接复用。
        /// </summary>
        private void EnsureRows(int count)
        {
            count = Mathf.Clamp(count, 1, MaxRows);
            for (int i = _builtRows; i < count; i++)
            {
                int index = i;
                float y = -i * RowPitch;

                var row = MakeButton(_content, "", new Vector2(0f, y), new Vector2(RowWidth, RowHeight),
                    UiTheme.PaperLight, UiTheme.FontBody, () => Play(index));
                _rowBtn[i] = row;
                _rowText[i] = LabelOf(row);
                // MakeButton 返回的是 Button 本身（不是文本）；按钮的 RectTransform 就是 row.transform。
                // 之前写成 row.transform.parent，等于每建一行就把 Content 的锚点/位置改一次，
                // 结果整个列表被推到右半边（玩家截图 2026-12-15）。
                var rowRt = (RectTransform)row.transform;
                rowRt.anchorMin = rowRt.anchorMax = new Vector2(0f, 1f);
                rowRt.pivot = new Vector2(0f, 1f);
                rowRt.anchoredPosition = new Vector2(0f, y);

                var exp = MakeButton(_content, "导出", new Vector2(ExportX, y), new Vector2(ExportWidth, RowHeight),
                    UiTheme.PaperDeep, UiTheme.FontBody, () => Export(index));
                LabelOf(exp).alignment = TextAlignmentOptions.Center;
                _rowExp[i] = exp;
                var expRt = (RectTransform)exp.transform;
                expRt.anchorMin = expRt.anchorMax = new Vector2(0f, 1f);
                expRt.pivot = new Vector2(0f, 1f);
                expRt.anchoredPosition = new Vector2(ExportX, y);

                var del = MakeButton(_content, "删", new Vector2(DeleteX, y), new Vector2(70f, RowHeight),
                    UiTheme.Tinted(UiTheme.Bad, 0.30f), UiTheme.FontBody, () => Delete(index));
                LabelOf(del).alignment = TextAlignmentOptions.Center;
                _rowDel[i] = del;
                var delRt = (RectTransform)del.transform;
                delRt.anchorMin = delRt.anchorMax = new Vector2(0f, 1f);
                delRt.pivot = new Vector2(0f, 1f);
                delRt.anchoredPosition = new Vector2(DeleteX, y);
            }
            if (count > _builtRows) _builtRows = count;
        }

        // ---------------- 小工具 ----------------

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

        /// <summary>按钮里的那行字（改文案/对齐方式用）。</summary>
        private static TextMeshProUGUI LabelOf(Button b)
        {
            return b == null ? null : b.GetComponentInChildren<TextMeshProUGUI>();
        }
    }
}
