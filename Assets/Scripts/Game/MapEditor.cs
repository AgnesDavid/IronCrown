using System;
using System.Collections.Generic;
using IronCrown.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// UnityEngine 也有一个 Terrain（地形组件），会和 IronCrown.Sim.Terrain 重名
using Terrain = IronCrown.Sim.Terrain;

namespace IronCrown.Game
{
    /// <summary>
    /// 地图编辑器：直接在运行中的地图上刷地形、摆资源点、挪主城，然后一键试玩。
    ///
    /// 为什么"直接刷运行中的地图"而不是先编辑一份数据：
    ///   - 改动立刻看得见（重建地形网格），不用等试玩；
    ///   - 复用现成的 SpawnNode / SetTerrain，不用为编辑器再写一套渲染；
    ///   - 试玩时把当前世界导出成 MapData，再 CreateCustom 重建，数据流只有一条。
    ///
    /// 界面职责边界：这个类**只负责画和改**。"打开/关闭编辑器、试玩、读盘之后谁恢复 HUD 和迷雾"
    /// 全部交给 BattleBootstrap —— 以前 SetOpen(false) 在这里自己调，结果关掉编辑器之后
    /// HUD 还是隐藏的、从主菜单进来也回不了主菜单（试玩和退出看起来是同一个死画面）。
    /// </summary>
    public sealed class MapEditor : MonoBehaviour
    {
        public enum Brush
        {
            Grass = 0, Forest, Mountain, Water, Marsh, Road,
            Gold, Wood, Stone, Erase, BaseA, BaseB,
        }

        /// <summary>
        /// 第一行：地表。**森林地形已停用**（2026-12-14 玩家要求删掉），
        /// 所以这里不再生成「森林」刷子；枚举值保留给旧地图/录像里的字节。
        /// </summary>
        private static readonly Brush[] TerrainBrushes =
        {
            Brush.Grass, Brush.Mountain, Brush.Water, Brush.Marsh, Brush.Road,
        };
        private static readonly string[] TerrainBrushNames =
        {
            "草地", "山", "水", "沼泽", "道路",
        };

        /// <summary>第二行：内容。</summary>
        private static readonly Brush[] ContentBrushes =
        {
            Brush.Gold, Brush.Wood, Brush.Stone, Brush.Erase, Brush.BaseA, Brush.BaseB,
        };
        private static readonly string[] ContentBrushNames =
        {
            "金矿", "树林", "石矿", "删资源", "我方主城", "敌方主城",
        };

        /// <summary>可选刷子边长。只影响地表和资源绘制/擦除，主城笔刷永远只挪一座城。</summary>
        private static readonly int[] BrushSizes = { 1, 3, 5 };
        public int BrushSize = 1;

        private World _world;
        private Camera _cam;
        private Font _font;

        private GameObject _canvasGo;
        private readonly List<TextMeshProUGUI> _brushTexts = new List<TextMeshProUGUI>(12);
        private readonly List<Image> _brushImages = new List<Image>(12);
        private readonly List<Brush> _brushOrder = new List<Brush>(12);
        private readonly List<TextMeshProUGUI> _brushSizeTexts = new List<TextMeshProUGUI>(3);
        private readonly List<Image> _brushSizeImages = new List<Image>(3);
        private TextMeshProUGUI _toast;
        private TextMeshProUGUI _slotText;
        private TextMeshProUGUI _sizeText;
        private TextMeshProUGUI _baseText;
        private TMP_InputField _nameField;
        private bool _syncingName;
        private float _toastTimer;

        /// <summary>当前编辑的槽位（1..CustomMaps.Slots）。存盘/读盘都作用在这个槽位上。</summary>
        public int Slot = 1;

        /// <summary>
        /// 主城笔刷作用于"同侧第几个玩家"（1..PerSide）。
        ///
        /// 2v2/3v3 里同一边有好几座城，只有一个"我方主城"笔刷的话，只能挪其中一座。
        /// 这里不改笔刷数量（一行放不下 6 个主城笔刷），而是加一个"第几座"的档位，
        /// 两个笔刷（我方/敌方）都跟着这个档位走。
        /// </summary>
        public int BaseIndex = 1;

        /// <summary>本局每边几个玩家（世界里有几座城就按几算）。</summary>
        public int PerSide
        {
            get
            {
                int n = _world != null ? _world.PlayerCount / 2 : 1;
                return n < 1 ? 1 : n;
            }
        }

        private Action _onTerrainChanged;

        private bool _dirty;
        private float _rebuildTimer;

        public bool IsOpen { get; private set; }
        public Brush Current = Brush.Grass;

        // 行为由 BattleBootstrap 注入（见文件头的说明）
        public Action<MapData> OnPlay;
        public Action<MapData> OnLoad;
        public Action OnExit;
        public Action OnFit;

        public void Init(World world, Camera cam, Font font, Action onTerrainChanged)
        {
            _world = world;
            _cam = cam;
            _font = font;
            _onTerrainChanged = onTerrainChanged;

            BuildUi();
            _canvasGo.SetActive(false);
        }

        public void Bind(World world)
        {
            _world = world;
            BaseIndex = 1;
            RefreshSlotText();
        }

        public void SetOpen(bool open)
        {
            IsOpen = open;
            if (_canvasGo != null) _canvasGo.SetActive(open);
            HighlightBrush();
        }

        private void Update()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                if (_toast != null)
                {
                    var c = _toast.color;
                    c.a = Mathf.Clamp01(_toastTimer);
                    _toast.color = c;
                }
            }

            if (!IsOpen || _world == null) return;

            if (_dirty)
            {
                _rebuildTimer -= Time.unscaledDeltaTime;
                if (_rebuildTimer <= 0f)
                {
                    _dirty = false;
                    _rebuildTimer = 0.15f;
                    if (_onTerrainChanged != null) _onTerrainChanged();
                }
            }

            if (Input.GetMouseButton(0)) Paint(Input.mousePosition);
        }

        private void Paint(Vector2 screen)
        {
            // 点在调色板上不算画
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            Ray ray = _cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, Vector3.zero);
            float enter;
            if (!plane.Raycast(ray, out enter)) return;

            Vector3 p = ray.GetPoint(enter);
            int cx, cy;
            _world.Map.WorldToCell(p.x, p.z, out cx, out cy);
            if (!_world.Map.InBounds(cx, cy)) return;

            Apply(cx, cy);
        }

        private void Apply(int cx, int cy)
        {
            // 主城笔刷只是挪一座城，不能一次挪 5 座；其余笔刷按边长铺开。
            if (Current == Brush.BaseA || Current == Brush.BaseB)
            {
                ApplyOne(cx, cy);
                return;
            }

            int half = Mathf.Clamp(BrushSize, 1, 5) / 2;
            for (int dz = -half; dz <= half; dz++)
                for (int dx = -half; dx <= half; dx++)
                    ApplyOne(cx + dx, cy + dz);
        }

        private void ApplyOne(int cx, int cy)
        {
            if (!_world.Map.InBounds(cx, cy)) return;
            switch (Current)
            {
                case Brush.Gold:
                    PlaceNode(ResType.Gold, cx, cy, 3000f);
                    break;
                case Brush.Wood:
                    PlaceNode(ResType.Wood, cx, cy, 600f);
                    break;
                case Brush.Stone:
                    PlaceNode(ResType.Stone, cx, cy, 500f);
                    break;
                case Brush.Erase:
                    EraseNodeAt(cx, cy);
                    break;
                case Brush.BaseA:
                    MoveBaseSlot(0, cx, cy);
                    break;
                case Brush.BaseB:
                    MoveBaseSlot(1, cx, cy);
                    break;
                default:
                    _world.Map.SetTerrain(cx, cy, ToTerrain(Current));
                    _dirty = true;
                    break;
            }
        }

        /// <summary>自检用：把刷子当作在某个格子上点了一下。</summary>
        public void DebugPaint(int cx, int cy)
        {
            Apply(cx, cy);
        }

        /// <summary>
        /// 摆一个资源点。同一格已经有资源点就跳过 —— 鼠标按着不放时每帧都会 Apply，
        /// 以前在同一个格子里能叠出几百个资源点（画面上是一个、数据里一串）。
        /// </summary>
        private void PlaceNode(ResType kind, int cx, int cy, float amount)
        {
            if (NodeAt(cx, cy) != null) return;
            _world.SpawnNode(kind, cx, cy, amount);
        }

        private ResNode NodeAt(int cx, int cy)
        {
            for (int i = 0; i < _world.Nodes.Count; i++)
            {
                var n = _world.Nodes[i];
                if (!n.Alive) continue;

                int nx, ny;
                _world.Map.WorldToCell(n.X, n.Z, out nx, out ny);
                if (nx == cx && ny == cy) return n;
            }
            return null;
        }

        private void EraseNodeAt(int cx, int cy)
        {
            var n = NodeAt(cx, cy);
            if (n != null) n.Alive = false;
        }

        /// <summary>挪"第 BaseIndex 座"主城。side：0 = 我方（蓝方），1 = 敌方（红方）。</summary>
        public bool MoveBaseSlot(int side, int cx, int cy)
        {
            int per = PerSide;
            int index = Mathf.Clamp(BaseIndex, 1, per);
            var team = (Team)World.SlotOf(side, index - 1, per);

            if (_world.MoveCastle(team, cx, cy))
            {
                SetToast((side == 0 ? "我方" : "敌方") + "第 " + index + " 座主城已移动");
                return true;
            }

            SetToast("这里放不下主城（太靠边、被建筑占用或地形不行）");
            return false;
        }

        private static Terrain ToTerrain(Brush b)
        {
            switch (b)
            {
                case Brush.Forest: return Terrain.Forest;
                case Brush.Mountain: return Terrain.Mountain;
                case Brush.Water: return Terrain.Water;
                case Brush.Marsh: return Terrain.Marsh;
                case Brush.Road: return Terrain.Road;
                default: return Terrain.Grass;
            }
        }

        // ---------------- 界面 ----------------

        private void BuildUi()
        {
            _canvasGo = new GameObject("MapEditorCanvas", typeof(RectTransform));
            _canvasGo.transform.SetParent(transform, false);

            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            HudUI.ConfigureScaler(scaler);   // 和 HUD 同一套缩放，否则窄/宽屏上按钮会被挤出屏幕

            _canvasGo.AddComponent<GraphicRaycaster>();
            var root = _canvasGo.GetComponent<RectTransform>();

            var bar = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(root, false);
            var barRt = bar.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0f, 1f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(0.5f, 1f);
            barRt.offsetMin = new Vector2(0f, -216f);
            barRt.offsetMax = Vector2.zero;
            var barImg = bar.GetComponent<Image>();
            barImg.color = UiTheme.PaperA(0.95f);   // 2026-12-12：编辑器顶栏改成羊皮纸，彻底去深色
            barImg.raycastTarget = true;

            MakeLabel(bar.transform, "地图编辑器 · 左键拖动绘制 · 改完点「试玩」", 18,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -8f), new Vector2(700f, 26f),
                UiTheme.Ink).fontStyle = FontStyles.Bold;

            // 两行调色板：地表 / 内容。一行塞 12 个在 4:3 屏上会顶到右边按钮
            BuildBrushRow(bar.transform, TerrainBrushNames, TerrainBrushes, -38f);
            BuildBrushRow(bar.transform, ContentBrushNames, ContentBrushes, -86f);

            // 刷子尺寸：1×1 / 3×3 / 5×5 都只影响地表和资源；主城笔刷仍然只挪一座。
            MakeLabel(bar.transform, "尺寸", 13,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(448f, -38f), new Vector2(48f, 42f),
                UiTheme.InkSoft);
            for (int i = 0; i < BrushSizes.Length; i++)
            {
                int size = BrushSizes[i];
                var t = MakeButton(bar.transform, size + "×" + size, new Vector2(500f + i * 84f, -38f),
                    new Vector2(80f, 42f), () =>
                    {
                        BrushSize = size;
                        HighlightBrush();
                    }, 16);
                _brushSizeTexts.Add(t);
                _brushSizeImages.Add(t.transform.parent.GetComponent<Image>());
            }

            // 主城"第几座"：第二行右侧，和内容刷子同排但留足间距；
            // 2v2/3v3 时同一边有好几座城，两个主城笔刷都跟着这个档位走。
            MakeLabel(bar.transform, "主城位", 13,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(532f, -86f), new Vector2(48f, 42f),
                UiTheme.InkSoft);

            MakeBaseButton(bar.transform, "<", 580f, () => StepBase(-1));
            _baseText = MakeLabel(bar.transform, "1/1", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(616f, -86f), new Vector2(64f, 42f),
                UiTheme.Ink);
            _baseText.alignment = TextAlignmentOptions.Center;
            MakeBaseButton(bar.transform, ">", 684f, () => StepBase(+1));

            MakeLabel(bar.transform,
                "刷子 1/3/5 作用于地表和资源　·　槽位 < > 换图　主城位 < > 选第几座", 12,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -184f), new Vector2(680f, 22f),
                UiTheme.InkSoft);

            // 右侧按钮**贴右边缘锚定**：写死 x 坐标在窄屏上会被挤出画布（用户实测看不见「退出」）
            MakeRightButton(bar.transform, "看全图", -480f, 100f, () =>
            {
                if (OnFit != null) OnFit();
            });
            MakeRightButton(bar.transform, "存 盘", -380f, 90f, SaveMap);
            MakeRightButton(bar.transform, "读 盘", -280f, 90f, LoadMap);

            // 地图尺寸（2026-12-11 玩家要求）：在编辑器里直接换尺寸，换 = 新建一张空白图（会清空当前内容）
            MakeRightButtonAt(bar.transform, "尺寸 -", -480f, 90f, -96f, () => ResizeMap(-1));
            MakeRightButtonAt(bar.transform, "尺寸 +", -380f, 90f, -96f, () => ResizeMap(+1));

            MakeRightButton(bar.transform, "试 玩", -140f, 130f, () =>
            {
                var data = MapData.FromWorld(_world);
                if (OnPlay != null) OnPlay(data);
                else SetOpen(false);
            });

            MakeRightButton(bar.transform, "退 出", -20f, 110f, () =>
            {
                if (OnExit != null) OnExit();
                else SetOpen(false);
            });

            // 槽位选择：< 槽位 1 > 。用 ASCII 的 < > 而不是 ◀ ▶ —— 楷体没有这两个字形，会显示成方框
            MakeLabel(bar.transform, "槽位", 13,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -134f), new Vector2(40f, 42f),
                UiTheme.InkSoft);
            MakeSlotButton(bar.transform, "<", 64f, () => StepSlot(-1));
            _slotText = MakeLabel(bar.transform, "槽位 1", 14,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(100f, -140f), new Vector2(140f, 22f),
                UiTheme.Ink);
            MakeSlotButton(bar.transform, ">", 244f, () => StepSlot(+1));

            // 地图尺寸 + 自定义名字
            _sizeText = MakeLabel(bar.transform, "地图 96×96", 14,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(292f, -136f), new Vector2(130f, 22f),
                UiTheme.Ink);

            MakeLabel(bar.transform, "名称", 13,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(430f, -136f), new Vector2(36f, 22f),
                UiTheme.InkSoft);

            _nameField = UiInput.Create(bar.transform, _font, new Vector2(470f, -138f), new Vector2(250f, 26f),
                "给这张图起个名字", "", 16, null);
            _nameField.onEndEdit.AddListener(v =>
            {
                if (_syncingName) return;
                CustomMaps.SetName(Slot, v);
                RefreshSlotText();
            });

            _toast = MakeLabel(bar.transform, "", 15,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-20f, -184f), new Vector2(620f, 24f),
                UiTheme.Ok);
            ((RectTransform)_toast.transform).pivot = new Vector2(1f, 1f);
            _toast.alignment = TextAlignmentOptions.Right;
            _toast.raycastTarget = false;

            RefreshSlotText();
        }

        private void MakeSlotButton(Transform bar, string label, float x, Action onClick)
        {
            var t = MakeButton(bar, label, new Vector2(x, -134f), new Vector2(32f, 42f), onClick);
            var rt = (RectTransform)t.transform.parent;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -134f);
        }

        /// <summary>主城位档位的 &lt; &gt; 按钮（在调色板第一行的右端）。</summary>
        private void MakeBaseButton(Transform bar, string label, float x, Action onClick)
        {
            var t = MakeButton(bar, label, new Vector2(x, -86f), new Vector2(34f, 42f), onClick);
            t.transform.parent.gameObject.name = "B.位" + label;   // 别和"槽位"的 < > 重名
            var rt = (RectTransform)t.transform.parent;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -86f);
        }

        private void StepBase(int delta)
        {
            int per = PerSide;
            int v = BaseIndex + delta;
            if (v < 1) v = per;
            if (v > per) v = 1;
            BaseIndex = v;
            RefreshSlotText();
        }

        private void StepSlot(int delta)
        {
            int s = Slot + delta;
            if (s < 1) s = CustomMaps.Slots;
            if (s > CustomMaps.Slots) s = 1;
            Slot = s;
            RefreshSlotText();
        }

        private void RefreshSlotText()
        {
            if (_slotText != null)
            {
                _slotText.text = "槽位 " + Slot + (CustomMaps.Exists(Slot) ? " · 有存档" : " · 空");
                _slotText.color = CustomMaps.Exists(Slot) ? UiTheme.Ok : UiTheme.InkFaint;
            }

            // 同步名字输入框（会触发 onValueChanged，所以用 _syncingName 挡住回写）
            if (_nameField != null)
            {
                _syncingName = true;
                _nameField.text = CustomMaps.Exists(Slot) ? CustomMaps.GetName(Slot) : "";
                _syncingName = false;
            }

            if (_sizeText != null && _world != null)
                _sizeText.text = "地图 " + _world.Map.Size + "×" + _world.Map.Size;

            // 主城位：1v1 时固定 1/1（灰），2v2/3v3 时可以翻（绿）
            if (_baseText != null)
            {
                int per = PerSide;
                BaseIndex = Mathf.Clamp(BaseIndex, 1, per);
                _baseText.text = BaseIndex + "/" + per;
                _baseText.color = per > 1 ? UiTheme.Ok : UiTheme.InkFaint;
            }
        }

        private void BuildBrushRow(Transform bar, string[] names, Brush[] brushes, float y)
        {
            float x = 24f;
            for (int i = 0; i < names.Length; i++)
            {
                var b = brushes[i];
                var t = MakeButton(bar, names[i], new Vector2(x, y), new Vector2(80f, 42f), () =>
                {
                    Current = b;
                    HighlightBrush();
                }, 16);
                _brushTexts.Add(t);
                _brushImages.Add(t.transform.parent.GetComponent<Image>());
                _brushOrder.Add(b);
                x += 84f;
            }
        }

        /// <summary>贴在条右侧的按钮：offset 是离右边缘的距离。</summary>
        private void MakeRightButton(Transform bar, string label, float offset, float width, Action onClick)
        {
            MakeRightButtonAt(bar, label, offset, width, -34f, onClick);
        }

        /// <summary>同上，但可以指定 y（第二排用 -96）。</summary>
        private void MakeRightButtonAt(Transform bar, string label, float offset, float width, float y, Action onClick)
        {
            var t = MakeButton(bar, label, Vector2.zero, new Vector2(width, 46f), onClick);
            var rt = (RectTransform)t.transform.parent;
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(offset, y);
        }

        /// <summary>
        /// 换地图尺寸：直接新建一张该尺寸的空白图（两座主城），交给 OnLoad 重建。
        /// 会清空当前编辑内容 —— 所以按钮上写"尺寸"，toast 里明确说"原内容已清空"。
        /// </summary>
        private void ResizeMap(int dir)
        {
            if (_world == null) return;

            var sizes = GameSettings.MapSizes;
            int cur = _world.Map.Size;
            int idx = 0;
            for (int i = 0; i < sizes.Length; i++) if (sizes[i] <= cur) idx = i;
            idx = Mathf.Clamp(idx + dir, 0, sizes.Length - 1);
            int size = sizes[idx];

            if (size == cur)
            {
                SetToast("已经是" + (dir < 0 ? "最小" : "最大") + "尺寸（" + cur + "）");
                return;
            }

            var md = new MapData(size);
            int b = size / 5;
            md.AddBase(b, b, 0);
            md.AddBase(size - 1 - b, size - 1 - b, 1);

            if (OnLoad != null) OnLoad(md);
            SetToast("新地图 " + size + "×" + size + "（原内容已清空）");
            Debug.Log("[地图编辑器] 换尺寸 → " + size + "×" + size);
        }

        private void SaveMap()
        {
            if (CustomMaps.Save(Slot, MapData.FromWorld(_world)))
            {
                if (_nameField != null) CustomMaps.SetName(Slot, _nameField.text);
                SetToast("已存到槽位 " + Slot + (CustomMaps.Exists(Slot) ? "（" + CustomMaps.GetName(Slot) + "）" : ""));
                RefreshSlotText();
                Debug.Log("[IronCrown] 地图已保存（槽位 " + Slot + "）：" + CustomMaps.PathFor(Slot));
            }
            else
            {
                SetToast("存盘失败，看日志");
            }
        }

        private void LoadMap()
        {
            var data = CustomMaps.Load(Slot);
            if (data == null)
            {
                SetToast(CustomMaps.Exists(Slot) ? "读盘失败：文件格式不对" : "槽位 " + Slot + " 还没有存档");
                return;
            }

            if (OnLoad != null)
            {
                OnLoad(data);
                SetToast("已读入槽位 " + Slot + "，可以接着改");
                Debug.Log("[IronCrown] 地图已读入编辑器（槽位 " + Slot + "）：" + CustomMaps.PathFor(Slot));
            }
        }

        private void SetToast(string msg)
        {
            if (_toast == null) return;
            _toast.text = msg;
            var c = _toast.color;
            c.a = 1f;
            _toast.color = c;
            _toastTimer = 3f;
        }

        private void HighlightBrush()
        {
            for (int i = 0; i < _brushTexts.Count; i++)
            {
                // 不能再拿 i 直接当 Brush 枚举：森林删掉后枚举编号和按钮顺序不再一一对应。
                bool on = i < _brushOrder.Count && _brushOrder[i] == Current;
                if (_brushTexts[i] != null)
                {
                    _brushTexts[i].color = on ? UiTheme.Ink : UiTheme.InkSoft;
                    _brushTexts[i].fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
                }
                if (i < _brushImages.Count && _brushImages[i] != null)
                {
                    // 选中 = 染过强调色的纸（不是深色块），未选 = 普通深一档的纸
                    _brushImages[i].color = on
                        ? UiTheme.Tinted(UiTheme.Accent, 0.42f)
                        : UiTheme.PaperDeep;
                }
            }

            for (int i = 0; i < _brushSizeTexts.Count; i++)
            {
                bool on = i < BrushSizes.Length && BrushSizes[i] == BrushSize;
                if (_brushSizeTexts[i] != null)
                {
                    _brushSizeTexts[i].color = on ? UiTheme.Ink : UiTheme.InkSoft;
                    _brushSizeTexts[i].fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
                }
                if (i < _brushSizeImages.Count && _brushSizeImages[i] != null)
                {
                    _brushSizeImages[i].color = on
                        ? UiTheme.Tinted(UiTheme.Accent, 0.42f)
                        : UiTheme.PaperDeep;
                }
            }
        }

        private TextMeshProUGUI MakeLabel(Transform parent, string text, int size, Vector2 aMin, Vector2 aMax,
                               Vector2 pos, Vector2 sizeDelta, Color color)
        {
            var go = new GameObject("L", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;

            var t = go.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = size;
            t.text = text;
            t.color = color;
            t.alignment = TextAlignmentOptions.Left;
            t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        private TextMeshProUGUI MakeButton(Transform parent, string label, Vector2 pos, Vector2 size, Action onClick,
                                          int fontSize = 17)
        {
            var go = new GameObject("B." + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.color = UiTheme.PaperDeep;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            UiTheme.StyleButton(btn);
            btn.onClick.AddListener(() => onClick());

            var textGo = new GameObject("T", typeof(RectTransform), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            var trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            var t = textGo.GetComponent<TextMeshProUGUI>();
            t.font = UiFont.Asset;
            t.fontSize = fontSize;
            t.text = label;
            t.alignment = TextAlignmentOptions.Center;
            t.color = UiTheme.Ink;
            t.raycastTarget = false;
            t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }
    }
}
