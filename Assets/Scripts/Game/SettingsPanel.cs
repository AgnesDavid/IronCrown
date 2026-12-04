using System;
using System.Collections.Generic;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>
    /// 设置面板。
    ///
    /// 两类设置用两种交互，不再"点一下切下一档"：
    ///   - **多档选项**：点一行 → 弹出列表 → 点一项（`UiDropdown`），档位一眼全看见，不用记顺序；
    ///   - **键位**：点一下进入捕获，再按任意键绑定。
    ///
    /// 面板自带 Canvas（sortingOrder **200**：压住 HUD(10) 和启动页(100)，
    /// 这样启动页上的「设置」按钮点开也能看到；下拉弹层在 400，永远在它上面）。
    /// </summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        private Font _font;
        private UnitLabels _labels;
        private Minimap _minimap;
        private Action<float> _onSpeedChanged;

        private GameObject _canvasGo;

        private readonly Dictionary<GameAction, TextMeshProUGUI> _keyTexts = new Dictionary<GameAction, TextMeshProUGUI>();

        /// <summary>一行设置：标签、候选名、当前下标、改完的副作用。</summary>
        private sealed class Row
        {
            public string Name;
            public TextMeshProUGUI Label;
            public Func<string[]> Names;
            public Func<int> Get;
            public Func<string> Hint;
        }

        private readonly List<Row> _rows = new List<Row>(16);

        private GameAction? _capturing;

        /// <summary>点"自定义参数"时回调，由 BattleBootstrap 注入。</summary>
        public Action OnOpenTuning;

        /// <summary>点"地图编辑器"时回调（按 E 是同一个入口）。</summary>
        public Action OnOpenEditor;

        /// <summary>
        /// 画面风格变了：由 BattleBootstrap 注入，重建实例化批次（不用重开一局）。
        /// </summary>
        public Action OnRenderStyleChanged;

        /// <summary>点"回主菜单"时回调。</summary>
        public Action OnMainMenu;

        public bool IsOpen { get; private set; }

        // ---- 候选名（只建一次）----
        private static readonly string[] VolNames = { "0%", "20%", "40%", "60%", "80%", "100%" };
        private static readonly string[] OnOff = { "开", "关" };
        private static readonly string[] ShowHide = { "显示", "隐藏" };
        private static readonly string[] LabelNames = { "全部", "仅受伤 / 选中", "关闭" };
        private static readonly string[] DiffNames = { "简单", "普通", "困难" };
        private static readonly string[] ResNames = { "×0.5", "×1", "×2" };
        private static readonly string[] MapSizeNames = { "64 × 64", "96 × 96", "128 × 128" };

        private static string[] SpeedNames()
        {
            var v = GameSettings.SpeedValues;
            var names = new string[v.Length];
            for (int i = 0; i < v.Length; i++) names[i] = "×" + v[i].ToString("0.##");
            return names;
        }

        /// <summary>对战地图列表：内置图 + 玩家在地图编辑器里存过的图（排在内置图后面）。</summary>
        public static string[] MapChoiceNames()
        {
            var slots = CustomMaps.ExistingSlots();
            var names = new string[MapLibrary.Count + slots.Count];
            for (int i = 0; i < MapLibrary.Count; i++) names[i] = MapLibrary.Presets[i].Name;
            for (int i = 0; i < slots.Count; i++) names[MapLibrary.Count + i] = CustomMaps.Label(slots[i]);
            return names;
        }

        /// <summary>当前选中的地图名字（启动页摘要用）。</summary>
        public static string CurrentMapName()
        {
            var names = MapChoiceNames();
            int i = Mathf.Clamp(GameSettings.MapPreset, 0, Mathf.Max(0, names.Length - 1));
            return names.Length > 0 ? names[i] : "随机";
        }

        private static string[] MapPresetNames()
        {
            return MapChoiceNames();
        }

        public void Init(Font font, UnitLabels labels, Minimap minimap, Action<float> onSpeedChanged)
        {
            _font = font;
            _labels = labels;
            _minimap = minimap;
            _onSpeedChanged = onSpeedChanged;

            Build();
            gameObject.SetActive(true);
            SetOpen(false);
        }

        public void SetOpen(bool open)
        {
            IsOpen = open;
            _canvasGo.SetActive(open);
            _capturing = null;
            UiDropdown.Close();          // 关面板时把还开着的下拉一起收掉
            if (open) RefreshAll();
        }

        private void Update()
        {
            if (!IsOpen) return;

            if (_capturing.HasValue)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    _capturing = null;
                    RefreshKeys();
                    return;
                }

                if (Input.anyKeyDown)
                {
                    var key = FirstPressedKey();
                    if (key.HasValue && key.Value != KeyCode.None)
                    {
                        KeyBindings.Set(_capturing.Value, key.Value);
                        _capturing = null;
                        RefreshKeys();
                    }
                }
                return;
            }

            if (Input.GetKeyDown(KeyBindings.Get(GameAction.Cancel)))
            {
                if (UiDropdown.IsOpen) UiDropdown.Close();
                else SetOpen(false);
            }
        }

        private static KeyCode? FirstPressedKey()
        {
            foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
            {
                if (k == KeyCode.None) continue;
                if (Input.GetKeyDown(k)) return k;
            }
            return null;
        }

        // ---------------- 构建 ----------------

        private void Build()
        {
            _canvasGo = new GameObject("SettingsCanvas", typeof(RectTransform));
            _canvasGo.transform.SetParent(transform, false);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;   // 压住 HUD(10) 与启动页(100)；下拉在 400

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            HudUI.ConfigureScaler(scaler);   // 和 HUD 同一套自适应规则（4:3 屏按宽度匹配）

            _canvasGo.AddComponent<GraphicRaycaster>();

            var root = _canvasGo.GetComponent<RectTransform>();

            // 全屏遮罩：既压暗背景，也吃掉所有世界点击
            var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            dim.transform.SetParent(root, false);
            var dimRt = dim.GetComponent<RectTransform>();
            dimRt.anchorMin = Vector2.zero;
            dimRt.anchorMax = Vector2.one;
            dimRt.offsetMin = Vector2.zero;
            dimRt.offsetMax = Vector2.zero;
            var dimImg = dim.GetComponent<Image>();
            dimImg.color = new Color(0f, 0f, 0f, 0.62f);
            dimImg.raycastTarget = true;

            // 面板
            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root, false);
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(1180f, 900f);
            var pimg = panel.GetComponent<Image>();
            pimg.sprite = HudUI.RoundedSprite;
            pimg.type = Image.Type.Sliced;
            pimg.color = new Color(0.08f, 0.10f, 0.13f, 1f);
            pimg.raycastTarget = true;

            var title = MakeText(panel.transform, "设  置", 34, new Vector2(0f, 352f), new Vector2(600f, 48f));
            title.fontStyle = FontStyles.Bold;
            title.color = new Color(0.95f, 0.93f, 0.86f);

            MakeText(panel.transform, "游戏设置（点一行展开选项）", 18, new Vector2(-280f, 294f), new Vector2(360f, 30f))
                .color = new Color(0.62f, 0.70f, 0.82f);
            MakeText(panel.transform, "按键设置（点一下，再按新键）", 18, new Vector2(240f, 294f), new Vector2(460f, 30f))
                .color = new Color(0.62f, 0.70f, 0.82f);

            // ---- 左侧：18 行下拉 ----
            // 每行 32 高、步长 34：18 行从 242 占到 -336，底部按钮顶在 -361，
            // 中间还留 25 像素 —— 加行之前先算一遍，不然最后一行会被按钮压住
            //（2026-12-03 加「AI 性格」时就压住了「界面大小」）。
            float y = 242f;
            const float rowStep = 34f;

            AddRow(panel.transform, "音量", y, () => VolNames,
                () => Mathf.Clamp(Mathf.RoundToInt(GameSettings.Volume * 5f), 0, 5),
                i => GameSettings.Volume = i / 5f); y -= rowStep;

            AddRow(panel.transform, "阴影", y, () => OnOff,
                () => GameSettings.Shadows ? 0 : 1,
                i => GameSettings.Shadows = i == 0); y -= rowStep;

            AddRow(panel.transform, "小地图", y, () => ShowHide,
                () => GameSettings.Minimap ? 0 : 1,
                i => GameSettings.Minimap = i == 0); y -= rowStep;

            AddRow(panel.transform, "血条文字", y, () => LabelNames,
                () => Mathf.Clamp(GameSettings.LabelMode, 0, 2),
                i => GameSettings.LabelMode = i); y -= rowStep;

            AddRow(panel.transform, "游戏速度", y, SpeedNames,
                () => Mathf.Clamp(GameSettings.SpeedIndex, 0, GameSettings.SpeedValues.Length - 1),
                i => GameSettings.SpeedIndex = i); y -= rowStep;

            AddRow(panel.transform, "全屏", y, () => OnOff,
                () => GameSettings.Fullscreen ? 0 : 1,
                i => GameSettings.Fullscreen = i == 0); y -= rowStep;

            AddRow(panel.transform, "地图大小", y, () => MapSizeNames,
                () => Mathf.Clamp(GameSettings.MapSize, 0, 2),
                i => GameSettings.MapSize = i); y -= rowStep;

            AddRow(panel.transform, "对战地图", y, MapPresetNames,
                () => Mathf.Clamp(GameSettings.MapPreset, 0, Mathf.Max(0, MapPresetNames().Length - 1)),
                i => GameSettings.MapPreset = i,
                // 自定义图现在也能打 2v2/3v3：主城按地图里摆的来，缺的才自动补
                () => (GameSettings.MapPreset >= MapLibrary.Count && GameSettings.PlayersPerSide > 1)
                        ? "  （主城按地图摆位）" : ""); y -= rowStep;

            AddRow(panel.transform, "对局规模", y, () => GameSettings.ModeNames,
                () => Mathf.Clamp(GameSettings.MatchMode, 0, GameSettings.ModeNames.Length - 1),
                i => GameSettings.MatchMode = i); y -= rowStep;

            AddRow(panel.transform, "队友 AI 难度", y, () => DiffNames,
                () => Mathf.Clamp(GameSettings.AllyDifficulty, 0, 2),
                i => GameSettings.AllyDifficulty = i,
                () => GameSettings.MatchMode > 0 ? "" : "（仅队伍对战）"); y -= rowStep;

            AddRow(panel.transform, "起始资源", y, () => ResNames,
                () => Mathf.Clamp(GameSettings.ResourceIndex, 0, 2),
                i => GameSettings.ResourceIndex = i); y -= rowStep;

            AddRow(panel.transform, "敌方 AI 难度", y, () => DiffNames,
                () => Mathf.Clamp(GameSettings.AiDifficulty, 0, 2),
                i => GameSettings.AiDifficulty = i); y -= rowStep;

            // 性格：整局不变（和难度不同，难度只改收入倍率）。随机 = 按主城坐标抽签。
            AddRow(panel.transform, "AI 性格", y, () => GameSettings.PersonaNames,
                () => Mathf.Clamp(GameSettings.AiPersona, 0, GameSettings.PersonaNames.Length - 1),
                i => GameSettings.AiPersona = i,
                () => GameSettings.AiPersona == 0 ? "（每局按主城抽签）" : "（敌我通用）"); y -= rowStep;

            AddRow(panel.transform, "战争迷雾", y, () => OnOff,
                () => GameSettings.Fog ? 0 : 1,
                i => GameSettings.Fog = i == 0); y -= rowStep;

            AddRow(panel.transform, "界面大小", y, () => GameSettings.UiScaleNames,
                () => Mathf.Clamp(GameSettings.UiScaleIndex, 0, GameSettings.UiScales.Length - 1),
                i => GameSettings.UiScaleIndex = i); y -= rowStep;

            // 回放录制开关：关掉就一个字节都不写盘。放在最后一行的原因很实际 ——
            // 加行只能加在末尾，玩家调过的参数按行名找回，插在中间会串。
            AddRow(panel.transform, "保存回放", y, () => OnOff,
                () => GameSettings.RecordReplays ? 0 : 1,
                i => GameSettings.RecordReplays = i == 0,
                () => GameSettings.RecordReplays ? "（打完存一份，约 15–35 KB）" : "（不写盘）"); y -= rowStep;

            // 治疗方式：关 / 免费光环 / 花资源换血。AI 的残血撤退会跟着变。
            AddRow(panel.transform, "治疗方式", y, () => GameSettings.HealModeNames,
                () => Mathf.Clamp(GameSettings.HealMode, 0, 2),
                i => GameSettings.HealMode = i,
                () => GameSettings.HealMode == 0 ? "（打坏了就是打坏了）"
                     : GameSettings.HealMode == 2 ? "（按失去血量付金木食）" : "（主城附近慢慢回）"); y -= rowStep;

            // 画面风格：极简（每兵一个几何体）/ 精细（多部件剪影）。切了立刻重建批次，不用重开。
            AddRow(panel.transform, "画面风格", y, () => RenderStyle.Names,
                () => RenderStyle.Clamp(GameSettings.RenderStyle),
                i => GameSettings.RenderStyle = i,
                () => RenderStyle.Hints[RenderStyle.Clamp(GameSettings.RenderStyle)]);

            // ---- 右侧：按键表 ----
            float ky = 232f;
            var actions = KeyBindings.AllActions();
            float step = Mathf.Min(54f, 490f / Mathf.Max(1, actions.Length));

            foreach (GameAction action in actions)
            {
                var a = action;
                var btn = MakeButton(panel.transform, KeyBindings.LabelOf(a) + "     -",
                    new Vector2(240f, ky), new Vector2(460f, 46f),
                    new Color(0.13f, 0.16f, 0.21f), 17,
                    () =>
                    {
                        _capturing = a;
                        RefreshKeys();
                        if (_keyTexts.ContainsKey(a)) _keyTexts[a].text = KeyBindings.LabelOf(a) + "     按键中…";
                    });
                _keyTexts[a] = btn;
                ky -= step;
            }

            // ---- 底部按钮 ----
            MakeButton(panel.transform, "自定义参数", new Vector2(-360f, -388f), new Vector2(220f, 54f),
                new Color(0.20f, 0.28f, 0.40f), 19, () =>
                {
                    if (OnOpenTuning != null) OnOpenTuning();
                });

            MakeButton(panel.transform, "恢复默认", new Vector2(-120f, -388f), new Vector2(200f, 54f),
                new Color(0.16f, 0.18f, 0.24f), 19, () =>
                {
                    GameSettings.ResetToDefaults();
                    KeyBindings.ResetAll();
                    ApplyAll();
                    RefreshAll();
                });

            MakeButton(panel.transform, "关  闭", new Vector2(120f, -388f), new Vector2(180f, 54f),
                new Color(0.18f, 0.34f, 0.26f), 19, () => SetOpen(false));

            MakeButton(panel.transform, "回主菜单", new Vector2(340f, -388f), new Vector2(180f, 54f),
                new Color(0.16f, 0.18f, 0.24f), 19, () =>
                {
                    SetOpen(false);
                    if (OnMainMenu != null) OnMainMenu();
                });
        }

        /// <summary>
        /// 一行下拉：左侧标签常驻显示「名称   当前值 v」，点开是完整候选列表。
        /// 这样面板上永远能看到当前值，而选项在弹层里（不再靠"点一下切一档"猜顺序）。
        /// </summary>
        private void AddRow(Transform panel, string name, float y,
                            Func<string[]> names, Func<int> get, Action<int> set, Func<string> hint = null)
        {
            var label = MakeButton(panel, name, new Vector2(-300f, y), new Vector2(420f, 32f),
                new Color(0.13f, 0.16f, 0.21f), 16, null);

            var row = new Row { Name = name, Label = label, Names = names, Get = get, Hint = hint };
            _rows.Add(row);

            var btn = label.GetComponentInParent<Button>();
            if (btn == null) return;

            btn.onClick.AddListener(() =>
            {
                var options = names();
                int current = Mathf.Clamp(get(), 0, Mathf.Max(0, options.Length - 1));
                UiDropdown.Show((RectTransform)btn.transform, options, current, i =>
                {
                    set(i);
                    ApplyAll();
                    RefreshAll();
                });
            });
        }

        private void RefreshAll()
        {
            for (int r = 0; r < _rows.Count; r++)
            {
                var row = _rows[r];
                if (row.Label == null) continue;

                var names = row.Names();
                int idx = Mathf.Clamp(row.Get(), 0, Mathf.Max(0, names.Length - 1));
                string hint = row.Hint != null ? row.Hint() : "";
                row.Label.text = row.Name + "    " + names[idx] + hint + "   v";
            }

            RefreshKeys();
        }

        private void RefreshKeys()
        {
            foreach (var kv in _keyTexts)
            {
                if (_capturing.HasValue && _capturing.Value == kv.Key) continue;
                kv.Value.text = KeyBindings.LabelOf(kv.Key) + "     " + KeyCodeName(KeyBindings.Get(kv.Key));
            }
        }

        private static string KeyCodeName(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.Escape: return "Esc";
                case KeyCode.LeftShift: return "左Shift";
                case KeyCode.RightShift: return "右Shift";
                case KeyCode.Space: return "空格";
                case KeyCode.LeftArrow: return "←";
                case KeyCode.RightArrow: return "→";
                case KeyCode.UpArrow: return "↑";
                case KeyCode.DownArrow: return "↓";
                default: return k.ToString();
            }
        }

        // ---------------- 应用 ----------------

        public void ApplyAll()
        {
            GameSettings.Save();

            AudioListener.volume = GameSettings.Volume;
            QualitySettings.shadows = GameSettings.Shadows ? ShadowQuality.All : ShadowQuality.Disable;

            // 全屏：**用桌面原生分辨率**，不要 1920×1080。
            // 之前固定切 FullScreenWindow 时，16:10 的屏幕上会上下留两条黑边（窗口按 16:9 铺）。
            if (GameSettings.Fullscreen)
            {
                int w = Display.main.systemWidth;
                int h = Display.main.systemHeight;
                if (w > 0 && h > 0 && (Screen.width != w || Screen.height != h))
                    Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow);
                else if (Screen.fullScreenMode != FullScreenMode.FullScreenWindow)
                    Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
            }
            else if (Screen.fullScreenMode != FullScreenMode.Windowed)
            {
                Screen.fullScreenMode = FullScreenMode.Windowed;
            }

            if (_minimap != null) _minimap.SetVisible(GameSettings.Minimap);
            if (_labels != null) _labels.SetMode((LabelMode)GameSettings.LabelMode);
            if (_onSpeedChanged != null) _onSpeedChanged(GameSettings.Speed);

            // 治疗方式直接写进 Sim 的参数层：改完下一 tick 就生效，不用重开一局
            SimTuning.HealMode = Mathf.Clamp(GameSettings.HealMode, 0, 2);

            // 画面风格：重建单位/建筑的网格批次（BattleBootstrap 自己判断有没有真的变）
            if (OnRenderStyleChanged != null) OnRenderStyleChanged();

            // 界面大小改了：把所有面板画布的 CanvasScaler 重新算一遍（HUD / 设置 / 启动页 / 结算）
            var scalers = FindObjectsOfType<CanvasScaler>(true);
            for (int i = 0; i < scalers.Length; i++) HudUI.ConfigureScaler(scalers[i]);
        }

        // ---------------- 小工具 ----------------

        private TextMeshProUGUI MakeText(Transform parent, string content, int size, Vector2 pos, Vector2 sizeDelta)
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
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(1f, -1f);

            return t;
        }

        private TextMeshProUGUI MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, Color color, int fontSize, Action onClick)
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

            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.5f, 1.5f, 1.6f, 1f);
            colors.pressedColor = new Color(1.9f, 1.9f, 2.0f, 1f);
            colors.fadeDuration = 0.06f;
            btn.colors = colors;

            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(14f, 0f);
            trt.offsetMax = new Vector2(-14f, 0f);

            var t = textGo.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = fontSize;
            t.text = label;
            t.alignment = TextAlignmentOptions.Left;
            t.color = new Color(0.90f, 0.93f, 0.98f);
            t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;

            return t;
        }
    }
}
