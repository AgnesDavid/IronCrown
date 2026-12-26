using System.Collections.Generic;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IronCrown.Game
{
    /// <summary>头顶信息的显示模式，按 L 循环切换。</summary>
    public enum LabelMode
    {
        /// <summary>建筑全显示；单位只显示"受伤的"和"选中的"（默认，画面最干净）。</summary>
        Smart = 0,
        /// <summary>全部显示。</summary>
        All = 1,
        /// <summary>全部关闭。</summary>
        Off = 2,
    }

    /// <summary>
    /// 单位 / 建筑头顶的信息：名称 + 血条 + 数值。
    ///
    /// 为什么放屏幕空间（而不是世界空间的 Canvas 或 3D 面片）：
    ///   - 文字永远清晰，不随相机缩放糊掉；
    ///   - 血条大小恒定，不会因为拉远就看不见；
    ///   - 几十个单位只用一个 Canvas，TextMeshProUGUI 池化复用，改的只是位置和数字。
    /// </summary>
    public sealed class UnitLabels : MonoBehaviour
    {
        private const int MaxLabels = 160;
        private const float BarWidth = 68f;
        private const float BarHeight = 9f;

        private static readonly Color NamePlayer = UiTheme.WorldNamePlayer;
        private static readonly Color NameEnemy = UiTheme.WorldNameEnemy;
        private static readonly Color NameEnemy2 = UiTheme.WorldNameEnemy2;
        private static readonly Color BarBack = UiTheme.WorldBarBack;
        private static readonly Color HpInk = UiTheme.WorldHpInk;

        private World _world;

        /// <summary>这个槽位是不是"我方这边"（玩家自己 + 2v2/3v3 的队友）。</summary>
        private bool Friendly(Team t)
        {
            return _world != null && _world.IsAlly(Team.Player, t);
        }
        private Camera _cam;
        private Font _font;
        private RectTransform _root;

        private readonly List<Label> _pool = new List<Label>(32);

        /// <summary>上一次刷新实际显示着的标签数（每 3 帧更新一次）；只给渲染统计/探针看。</summary>
        public int ActiveCount { get; private set; }

        /// <summary>视觉自适应只收紧显示上限，不改 LabelMode / GameSettings；下一帧刷新生效。</summary>
        private static int LabelLimit
        {
            get { return Mathf.Min(MaxLabels, VisualQualityScaler.LabelBudget); }
        }

        /// <summary>本帧已经占用的屏幕位置，用来避免标注重叠糊成一片。</summary>
        private readonly List<Vector2> _placed = new List<Vector2>(64);
        private const float MinSpacingPixels = 26f;

        private sealed class Label
        {
            public GameObject Root;
            public RectTransform Rect;
            public TextMeshProUGUI Name;
            public Image BarFill;
            public TextMeshProUGUI Hp;
            /// <summary>上一次写进 TMP 的内容。TMP 每次 set_text 都会重建网格，</summary>
            /// <summary>每帧无脑赋值 = 每个标签每帧重建一次（2026-12-13 帧率掉到 40 的嫌疑人之一）。</summary>
            public string LastName;
            public string LastHp;
            public Color LastColor;
            public bool HasColor;
        }

        /// <summary>默认全开；按 L 循环 全部 → 仅受伤/选中 → 关闭。</summary>
        public LabelMode Mode = LabelMode.All;

        public void Init(Transform canvasRoot, Camera cam, Font font)
        {
            _cam = cam;
            _font = font;

            var go = new GameObject("UnitLabels", typeof(RectTransform));
            _root = go.GetComponent<RectTransform>();
            _root.SetParent(canvasRoot, false);
            _root.SetAsFirstSibling();     // 画在按钮下面，不挡 HUD
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = Vector2.zero;
            _root.offsetMax = Vector2.zero;
        }

        public void Bind(World world)
        {
            _world = world;
        }

        public void CycleMode()
        {
            Mode = (LabelMode)(((int)Mode + 1) % 3);
        }

        /// <summary>外部直接指定模式（设置面板用）。</summary>
        public void SetMode(LabelMode mode)
        {
            Mode = mode;
        }

        /// <summary>
        /// 标签是屏幕空间 Canvas 上的 TMP 文本：**每帧改任何一个元素的坐标或文字，
        /// 整个 Canvas 都要重建一次网格**。几十个单位 + 建筑时这是纯 CPU 开销，
        /// 而且和"绘制批次 3"完全无关（2026-12-14 帧率掉到 15 的嫌疑人）。
        /// 现在统一降到 ~20 Hz（每 3 帧刷一次），肉眼几乎看不出，CPU 直接省 2/3。
        /// </summary>
        private int _labelFrameSkip;

        private void LateUpdate()
        {
            long perf = PerfAudit.Start();
            LateUpdateBody();
            PerfAudit.Add(PerfAudit.Labels, perf);
        }

        private void LateUpdateBody()
        {
            if (_world == null || _cam == null || _root == null) return;
            if (++_labelFrameSkip % 3 != 0) return;

            int used = 0;
            _placed.Clear();
            if (Mode != LabelMode.Off)
            {
                // 顺序 = 优先级：建筑 > 资源点 > 单位
                // 建筑少、块头大，先占位；资源点是玩家最关心的"还能采多少"；单位最后
                used = DrawBuildings(used);
                used = DrawNodes(used);
                used = DrawUnits(used);
            }

            for (int i = used; i < _pool.Count; i++)
            {
                if (_pool[i].Root.activeSelf) _pool[i].Root.SetActive(false);
            }
            ActiveCount = used;
        }

        private int DrawUnits(int used)
        {
            for (int i = 0; i < _world.Units.Count && used < LabelLimit; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;
                if (GameSettings.Fog && !Friendly(u.Team) && !_world.IsVisible(u.X, u.Z)) continue;

                bool selected = false;
                if (Mode == LabelMode.Smart)
                {
                    bool hurt = u.Hp < u.MaxHp - 0.01f;
                    if (!hurt && !IsSelected(u.Id)) continue;
                    selected = IsSelected(u.Id);
                }

                if (!TryPlace(u.X, u.Def.Height + 0.9f, u.Z, used, out var label)) continue;

                Fill(label, Defs.Unit(u.Type).Name, u.Hp, u.MaxHp, u.Team, selected ? 1f : 0.82f);
                used++;
            }
            return used;
        }

        private int DrawBuildings(int used)
        {
            for (int i = 0; i < _world.Buildings.Count && used < LabelLimit; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive) continue;
                if (!Friendly(b.Team) && !_world.IsExplored(b.X, b.Z)) continue;

                float height = BuildingHeight(b.Type) + 0.6f;
                if (!TryPlace(b.X, height, b.Z, used, out var label)) continue;

                bool selected = IsSelected(b.Id);
                Fill(label, b.Def.Name + (b.Level > 1 ? " Lv" + b.Level : ""),
                     b.Hp, b.MaxHp, b.Team, selected ? 1f : 0.85f);
                used++;
            }
            return used;
        }

        /// <summary>
        /// 资源点：名字 + 剩余量进度条。
        /// 树和金矿是玩家判断"还能撑多久"的主要依据，比血条更该常驻显示。
        /// </summary>
        private int DrawNodes(int used)
        {
            for (int i = 0; i < _world.Nodes.Count && used < LabelLimit; i++)
            {
                var n = _world.Nodes[i];
                if (!n.Alive || n.Amount <= 0.5f) continue;
                // 迷雾关掉时资源点的名字/储量也要显示（和场景里的资源点渲染保持一致）
                if (GameSettings.Fog && !_world.IsExplored(n.X, n.Z)) continue;

                if (!TryPlace(n.X, 1.6f, n.Z, used, out var label)) continue;

                Color color = NodeColor(n.Kind);
                string nodeName = NodeName(n.Kind);
                label.Name.text = nodeName;
                label.Name.color = color;
                // 这两个缓存必须同步更新：DrawNodes 以前直接写 TMP、不走 Fill，
                // 标签池复用给箭塔时 Fill 看到 LastName 还是"箭塔"就跳过赋值，
                // 屏幕上留下上一帧的"金矿"（玩家 2026-12-16 实测）。
                label.LastName = nodeName;
                label.LastColor = color;
                label.HasColor = true;

                float ratio = n.MaxAmount > 0.01f ? Mathf.Clamp01(n.Amount / n.MaxAmount) : 0f;
                label.BarFill.fillAmount = ratio;
                label.BarFill.color = color;
                string amountText = Mathf.CeilToInt(n.Amount).ToString();
                label.Hp.text = amountText;
                label.LastHp = amountText;
                used++;
            }
            return used;
        }

        private static string NodeName(ResType kind)
        {
            switch (kind)
            {
                case ResType.Gold: return "金矿";
                case ResType.Wood: return "树林";
                default: return "石矿";
            }
        }

        private static Color NodeColor(ResType kind)
        {
            switch (kind)
            {
                case ResType.Gold: return UiTheme.WorldResGold;
                case ResType.Wood: return UiTheme.WorldResWood;
                default: return UiTheme.WorldResOther;
            }
        }

        /// <summary>建筑的视觉高度（和 BattleBootstrap 画出来的方块高度共用一份）。</summary>
        private static float BuildingHeight(BuildingType type)
        {
            return BattleBootstrap.BuildingVisualHeight(type);
        }

        private bool IsSelected(int id)
        {
            return _selection != null && _selection.IsSelected(id);
        }

        private SelectionSystem _selection;

        public void SetSelection(SelectionSystem selection)
        {
            _selection = selection;
        }

        /// <summary>把世界坐标投影到屏幕，转换成本地坐标后摆到对应位置。越界就跳过。</summary>
        private bool TryPlace(float wx, float height, float wz, int used, out Label label)
        {
            label = null;

            Vector3 sp = _cam.WorldToScreenPoint(new Vector3(wx, height, wz));
            if (sp.z <= 0f) return false;
            if (sp.x < -80f || sp.y < -80f) return false;
            if (sp.x > Screen.width + 80f || sp.y > Screen.height + 80f) return false;

            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _root, new Vector2(sp.x, sp.y), null, out local))
                return false;

            // 和已有标注重叠就跳过：一堆兵挤在一起时，宁可少显示几个也不要糊成一团
            for (int i = 0; i < _placed.Count; i++)
            {
                float dx = _placed[i].x - sp.x;
                float dy = _placed[i].y - sp.y;
                if (dx * dx + dy * dy < MinSpacingPixels * MinSpacingPixels) return false;
            }
            _placed.Add(new Vector2(sp.x, sp.y));

            label = Rent(used);
            label.Rect.anchoredPosition = local;
            return true;
        }

        private void Fill(Label label, string name, float hp, float maxHp, Team team, float alpha)
        {
            Color color = NameEnemy;
            if (Friendly(team)) color = NamePlayer;
            else if (_world != null && (int)team >= 0 && (int)team < Teams.MaxSlots
                     && _world.Alliance[(int)team] == 2) color = NameEnemy2;
            color.a *= alpha;
            if (label.LastName != name)
            {
                label.Name.text = name;
                label.LastName = name;
            }
            if (!label.HasColor || label.LastColor != color)
            {
                label.Name.color = color;
                label.LastColor = color;
                label.HasColor = true;
            }

            float ratio = maxHp > 0.01f ? Mathf.Clamp01(hp / maxHp) : 0f;
            label.BarFill.fillAmount = ratio;
            label.BarFill.color = ratio > 0.55f
                ? UiTheme.WorldHpOk
                : (ratio > 0.28f ? UiTheme.WorldHpWarn : UiTheme.WorldHpBad);

            // 血量文字只有受伤/治疗时才变，别每帧都重建
            string hpText = Mathf.CeilToInt(hp) + " / " + Mathf.CeilToInt(maxHp);
            if (label.LastHp != hpText)
            {
                label.Hp.text = hpText;
                label.LastHp = hpText;
            }
        }

        private Label Rent(int index)
        {
            if (index < _pool.Count)
            {
                var existing = _pool[index];
                if (!existing.Root.activeSelf) existing.Root.SetActive(true);
                return existing;
            }

            var label = new Label();

            var rootGo = new GameObject("Label", typeof(RectTransform));
            rootGo.transform.SetParent(_root, false);
            label.Root = rootGo;
            label.Rect = rootGo.GetComponent<RectTransform>();
            label.Rect.anchorMin = new Vector2(0.5f, 0.5f);
            label.Rect.anchorMax = new Vector2(0.5f, 0.5f);
            label.Rect.pivot = new Vector2(0.5f, 0f);
            label.Rect.sizeDelta = new Vector2(BarWidth, 34f);

            // 名称
            label.Name = MakeText(rootGo.transform, 13, new Vector2(0f, 18f), new Vector2(BarWidth + 40f, 18f));
            label.Name.fontStyle = FontStyles.Bold;

            // 血条底
            var bgGo = new GameObject("BarBg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(rootGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0.5f, 0f);
            bgRt.anchorMax = new Vector2(0.5f, 0f);
            bgRt.pivot = new Vector2(0.5f, 0f);
            bgRt.anchoredPosition = new Vector2(0f, 0f);
            bgRt.sizeDelta = new Vector2(BarWidth, BarHeight);
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.sprite = WhiteSprite;   // 没有 sprite 时 Image 不认 fillAmount，必须给一张
            bgImg.color = BarBack;
            bgImg.raycastTarget = false;

            // 血条填充
            var fillGo = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(bgGo.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            label.BarFill = fillGo.GetComponent<Image>();
            label.BarFill.sprite = WhiteSprite;
            label.BarFill.type = Image.Type.Filled;
            label.BarFill.fillMethod = Image.FillMethod.Horizontal;
            label.BarFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            label.BarFill.raycastTarget = false;

            // 数值：贴在血条上方，白字带描边
            label.Hp = MakeText(rootGo.transform, 10, new Vector2(0f, 10f), new Vector2(BarWidth + 40f, 12f));
            label.Hp.color = HpInk;

            _pool.Add(label);
            return label;
        }

        private static Sprite _white;

        /// <summary>1×1 白图。Image 没有 sprite 时 fillAmount 不生效，血条必须给它一张。</summary>
        private static Sprite WhiteSprite
        {
            get
            {
                if (_white != null) return _white;
                var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                _white = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 100f);
                return _white;
            }
        }

        private TextMeshProUGUI MakeText(Transform parent, int size, Vector2 pos, Vector2 sizeDelta)
        {
            var go = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(Shadow));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;

            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.alignment = TextAlignmentOptions.Center;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;

            var shadow = go.GetComponent<Shadow>();
            shadow.effectColor = UiTheme.WorldTextShadow;
            shadow.effectDistance = new Vector2(1f, -1f);

            return t;
        }
    }
}
