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
    [DefaultExecutionOrder(60)]   // 必须晚于 EventSystem/TouchController：先看清这一指是不是落在 UI 上
    public sealed class MapEditor : MonoBehaviour
    {
        public enum Brush
        {
            Grass = 0, Forest, Mountain, Water, Marsh, Road,
            Gold, Wood, Stone, Erase, BaseA, BaseB, BaseC,
            UnitPlace, BuildingPlace, RemoveObject, MoveObject,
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
        private static readonly Brush[] ResourceBrushes = { Brush.Gold, Brush.Wood, Brush.Stone };
        private static readonly string[] ResourceBrushNames = { "金矿", "树林", "石矿" };

        /// <summary>第二行：内容。</summary>
        private static readonly Brush[] ContentBrushes =
        {
            Brush.Gold, Brush.Wood, Brush.Stone, Brush.Erase, Brush.BaseA, Brush.BaseB, Brush.BaseC,
        };
        private static readonly string[] ContentBrushNames =
        {
            "金矿", "树林", "石矿", "删资源", "蓝方主城", "红方主城", "紫方主城",
        };

        /// <summary>第三行：场景对象（预置单位/建筑）；试玩/存盘时随地图导出。</summary>
        private static readonly Brush[] ObjectBrushes =
        {
            Brush.UnitPlace, Brush.BuildingPlace, Brush.RemoveObject, Brush.MoveObject,
        };
        private static readonly string[] ObjectBrushNames =
        {
            "放单位", "放建筑", "删对象", "移对象",
        };

        /// <summary>刷子边长范围（任意整数，含偶数）。只影响地表和资源绘制/擦除，
        /// 主城笔刷永远只挪一座城。</summary>
        public const int MinBrushSize = 1;
        public const int MaxBrushSize = 9;
        public const int DefaultBrushSize = 1;
        public int BrushSize = 1;

        private World _world;
        private Camera _cam;
        private Font _font;

        private GameObject _canvasGo;
        private readonly List<TextMeshProUGUI> _brushTexts = new List<TextMeshProUGUI>(12);
        private readonly List<Image> _brushImages = new List<Image>(12);
        private readonly List<Brush> _brushOrder = new List<Brush>(12);
        private readonly List<Image> _unitImages = new List<Image>(5);
        private readonly List<TextMeshProUGUI> _unitTexts = new List<TextMeshProUGUI>(5);
        private readonly List<Image> _buildingImages = new List<Image>(8);
        private readonly List<TextMeshProUGUI> _buildingTexts = new List<TextMeshProUGUI>(8);
        private readonly List<Image> _sideImages = new List<Image>(3);
        private readonly List<GameObject> _sideGos = new List<GameObject>(3);
        private readonly List<GameObject> _baseLabelGos = new List<GameObject>(18);
        private readonly List<TextMeshProUGUI> _baseLabelTexts = new List<TextMeshProUGUI>(18);
        private Image _removeToolImage, _moveToolImage;
        private TextMeshProUGUI _removeToolText, _moveToolText;
        private TextMeshProUGUI _brushSizeValue;
        private TextMeshProUGUI _toast;
        private TextMeshProUGUI _slotText;
        private RectTransform _slotPickRt;
        private TextMeshProUGUI _sizeText;
        private TextMeshProUGUI _baseText;
        private TextMeshProUGUI _hintText;
        private TextMeshProUGUI _placeTypeText;
        private readonly List<GameObject> _placeControls = new List<GameObject>(10);
        private GameObject _placeCountGo;
        private TMP_InputField _placeCountField;
        private bool _syncingPlaceCount;
        public int PlaceCount = 1;
        private RectTransform _rootRt;
        private GameObject _moveMarkerGo;
        private RectTransform _moveMarkerRt;
        private bool _dragActive;
        private int _dragLastX, _dragLastY;
        private bool _movePressActive, _movePressWasPick;
        private int _movePressX, _movePressY;
        private readonly HashSet<int> _selectedIds = new HashSet<int>();
        private readonly List<Image> _selectMarkers = new List<Image>(512);
        private GameObject _selectBoxGo;
        private RectTransform _selectBoxRt;
        private bool _selectDragging, _selectMoved;
        private Vector2 _selectStartScreen;
        // 触摸编辑（Android，0.322）：单指绘制/选择，双指平移缩放由 TouchController 负责。
        private int _touchFinger = -1;
        private bool _touchActive;
        private Vector2 _touchLast;
        private GameObject _selBarGo;
        private TextMeshProUGUI _selCountText;
        private GameObject _deleteSelectedGo;
        public int UnitPlaceIndex;
        /// <summary>0 是主城（由主城位负责），建筑笔刷只循环 1..7。</summary>
        public int BuildingPlaceIndex = 1;
        private GameObject _baseCButtonGo;
        private TMP_InputField _nameField;
        private bool _syncingName;
        private float _toastTimer;
        private int _moveId = -1;
        private bool _moveIsBuilding;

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

        /// <summary>主城位 &lt; &gt; 当前跟着哪个方（0/1/2）。点蓝/红/紫主城刷子时切过去。</summary>
        public int BaseSide = 0;

        /// <summary>本局单方最多几个玩家。旧测试/README 仍读这个数；按某一方取人用 BaseSideCount。</summary>
        public int PerSide
        {
            get
            {
                int n = 1;
                if (_world != null)
                {
                    int sides = _world.SideTotal();
                    for (int s = 0; s < sides; s++)
                    {
                        int c = _world.SideCount(s);
                        if (c > n) n = c;
                    }
                }
                return n;
            }
        }

        /// <summary>任意一方（蓝/红/紫）的玩家数；不足 1 按 1 保护。</summary>
        public int BaseSideCount(int side)
        {
            if (_world == null) return 1;
            int n = _world.SideCount(side);
            return n < 1 ? 1 : n;
        }

        private Action _onTerrainChanged;

        private bool _dirty;
        /// <summary>有未存盘改动（地形/资源/主城/名称）。换槽位/读盘/换尺寸前要确认。</summary>
        private bool _unsaved;
        /// <summary>当前世界最近一次保存/读取的槽位；0 = 还没归属槽位。</summary>
        private int _savedSlot;
        private string _confirmKey;
        private float _confirmUntil;
        private float _rebuildTimer;

        public bool IsOpen { get; private set; }
        public bool HasUnsaved { get { return _unsaved; } }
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
            RefreshBrushAvailability();
            _canvasGo.SetActive(false);
        }

        public void Bind(World world)
        {
            _world = world;
            BaseIndex = 1;
            BaseSide = 0;
            _unsaved = false;
            _savedSlot = 0;
            _confirmKey = null;
            _moveId = -1;
            _selectedIds.Clear();
            RefreshBrushAvailability();
            RefreshSlotText();
            RefreshSelectionUi();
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
                if (_toastTimer <= 0f && _hintText != null && !_hintText.gameObject.activeSelf)
                {
                    // toast 与操作提示同一行：toast 结束后恢复当前笔刷的提示文案。
                    _hintText.gameObject.SetActive(true);
                    RefreshObjectHint();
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

            if (DeviceInput.IsTouch)
            {
                UpdateTouch();
                UpdateMoveMarker();
                UpdateSelectionMarkers();
                UpdateBaseLabels();
                return;
            }

            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (Current == Brush.MoveObject)
            {
                if (Input.GetMouseButtonDown(1))
                {
                    _moveId = -1;
                    _movePressActive = false;
                    SetToast("已取消移动");
                }
                if (Input.GetMouseButtonDown(0))
                {
                    int px, py;
                    if (!overUi && TryScreenCell(Input.mousePosition, out px, out py))
                    {
                        _movePressActive = true;
                        _movePressWasPick = _moveId < 0;
                        _movePressX = px;
                        _movePressY = py;
                        if (_movePressWasPick) MoveObjectAt(px, py);
                    }
                    else _movePressActive = false;
                }
                if (Input.GetMouseButtonUp(0) && _movePressActive)
                {
                    _movePressActive = false;
                    int ux, uy;
                    if (!overUi && TryScreenCell(Input.mousePosition, out ux, out uy) && _moveId >= 0)
                    {
                        var e = _world.GetEntity(_moveId);
                        if (e != null && e.Alive)
                        {
                            int sx, sy;
                            _world.Map.WorldToCell(e.X, e.Z, out sx, out sy);
                            bool targetChanged = ux != sx || uy != sy;
                            bool dragged = ux != _movePressX || uy != _movePressY;
                            if (targetChanged || dragged) MoveObjectAt(ux, uy);
                        }
                    }
                }
            }
            else if (Current == Brush.RemoveObject)
            {
                HandleSelectionInput(overUi);
            }
            else if (Current == Brush.UnitPlace || Current == Brush.BuildingPlace)
            {
                // 放单位/建筑和删对象都支持按住拖动：每进入一个新格子触发一次，
                // 同一格长按不会狂刷（之前长按放单位会冒出一堆）。
                if (Input.GetMouseButtonDown(0))
                {
                    int px, py;
                    if (!overUi && TryScreenCell(Input.mousePosition, out px, out py))
                    {
                        Apply(px, py);
                        _dragActive = true;
                        _dragLastX = px;
                        _dragLastY = py;
                    }
                    else _dragActive = false;
                }
                else if (Input.GetMouseButton(0) && _dragActive)
                {
                    int px, py;
                    if (!overUi && TryScreenCell(Input.mousePosition, out px, out py))
                    {
                        if (px != _dragLastX || py != _dragLastY)
                        {
                            Apply(px, py);
                            _dragLastX = px;
                            _dragLastY = py;
                        }
                    }
                    else _dragActive = false;
                }
                if (Input.GetMouseButtonUp(0)) _dragActive = false;
            }
            else if (Input.GetMouseButton(0)) Paint(Input.mousePosition);
            UpdateMoveMarker();
            UpdateSelectionMarkers();
            UpdateBaseLabels();
        }

        private bool TryScreenCell(Vector2 screen, out int cx, out int cy)
        {
            cx = 0;
            cy = 0;
            if (_cam == null || _world == null) return false;
            Ray ray = _cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, Vector3.zero);
            float enter;
            if (!plane.Raycast(ray, out enter)) return false;
            Vector3 p = ray.GetPoint(enter);
            _world.Map.WorldToCell(p.x, p.z, out cx, out cy);
            return _world.Map.InBounds(cx, cy);
        }

        // ---------------- 触摸编辑（Android，0.322） ----------------

        private static bool TouchOverUi(int fingerId)
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(fingerId);
        }

        /// <summary>
        /// 单指：按当前笔刷绘制/选择；双指：本帧不绘制，交给 <see cref="TouchController"/> 做平移/捏合。
        /// 触摸坐标本质是屏幕坐标，继续复用 TryScreenCell/Paint/BoxSelect 这些鼠标路径的函数。
        /// </summary>
        private void UpdateTouch()
        {
            int worldTouches = 0;
            bool found = false;
            Touch primary = default(Touch);
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                if (TouchOverUi(t.fingerId)) continue;
                worldTouches++;
                if (t.fingerId == _touchFinger) { primary = t; found = true; }
            }

            // 第二根手指落下：当前单指动作立刻作废，避免边捏合边在地图上画一串。
            if (worldTouches >= 2)
            {
                CancelTouchGesture();
                return;
            }

            if (!found)
            {
                if (_touchActive) CancelTouchGesture();
                for (int i = 0; i < Input.touchCount; i++)
                {
                    Touch t = Input.GetTouch(i);
                    if (t.phase != TouchPhase.Began || TouchOverUi(t.fingerId)) continue;
                    _touchFinger = t.fingerId;
                    _touchActive = true;
                    _touchLast = t.position;
                    BeginTouch(t.position);
                    return;
                }
                return;
            }

            if (primary.phase == TouchPhase.Moved || primary.phase == TouchPhase.Stationary)
            {
                _touchLast = primary.position;
                MoveTouch(primary.position);
            }
            else if (primary.phase == TouchPhase.Ended || primary.phase == TouchPhase.Canceled)
            {
                Vector2 pos = primary.position;
                bool ended = primary.phase == TouchPhase.Ended;
                _touchFinger = -1;
                _touchActive = false;
                if (ended) EndTouch(pos);
                else CancelTouchGesture();
            }
        }

        private void CancelTouchGesture()
        {
            _touchFinger = -1;
            _touchActive = false;
            _dragActive = false;
            _movePressActive = false;
            if (_selectDragging)
            {
                _selectDragging = false;
                _selectMoved = false;
                if (_selectBoxGo != null) _selectBoxGo.SetActive(false);
            }
        }

        private void BeginTouch(Vector2 pos)
        {
            if (Current == Brush.MoveObject)
            {
                int px, py;
                if (TryScreenCell(pos, out px, out py))
                {
                    _movePressActive = true;
                    _movePressWasPick = _moveId < 0;
                    _movePressX = px;
                    _movePressY = py;
                    if (_movePressWasPick) MoveObjectAt(px, py);
                }
                else _movePressActive = false;
            }
            else if (Current == Brush.RemoveObject)
            {
                _selectDragging = true;
                _selectMoved = false;
                _selectStartScreen = pos;
                if (_selectBoxGo != null) _selectBoxGo.SetActive(false);
            }
            else if (Current == Brush.UnitPlace || Current == Brush.BuildingPlace)
            {
                int px, py;
                if (TryScreenCell(pos, out px, out py))
                {
                    Apply(px, py);
                    _dragActive = true;
                    _dragLastX = px;
                    _dragLastY = py;
                }
                else _dragActive = false;
            }
            else
            {
                Paint(pos);
            }
        }

        private void MoveTouch(Vector2 pos)
        {
            if (Current == Brush.MoveObject)
            {
                // 移动对象在抬手时落位；拖动期间由手指本身标记位置，不改世界。
                return;
            }
            if (Current == Brush.RemoveObject)
            {
                if (!_selectDragging) return;
                float ddx = pos.x - _selectStartScreen.x, ddy = pos.y - _selectStartScreen.y;
                if (ddx * ddx + ddy * ddy > 36f) _selectMoved = true;
                if (_selectMoved) UpdateSelectionBox(_selectStartScreen, pos);
                return;
            }
            if (Current == Brush.UnitPlace || Current == Brush.BuildingPlace)
            {
                if (!_dragActive) return;
                int px, py;
                if (TryScreenCell(pos, out px, out py))
                {
                    if (px != _dragLastX || py != _dragLastY)
                    {
                        Apply(px, py);
                        _dragLastX = px;
                        _dragLastY = py;
                    }
                }
                else _dragActive = false;
                return;
            }
            Paint(pos);
        }

        private void EndTouch(Vector2 pos)
        {
            if (Current == Brush.MoveObject)
            {
                if (!_movePressActive) return;
                _movePressActive = false;
                int ux, uy;
                if (TryScreenCell(pos, out ux, out uy) && _moveId >= 0)
                {
                    var e = _world.GetEntity(_moveId);
                    if (e != null && e.Alive)
                    {
                        int sx, sy;
                        _world.Map.WorldToCell(e.X, e.Z, out sx, out sy);
                        bool targetChanged = ux != sx || uy != sy;
                        bool dragged = ux != _movePressX || uy != _movePressY;
                        if (targetChanged || dragged) MoveObjectAt(ux, uy);
                    }
                }
            }
            else if (Current == Brush.RemoveObject)
            {
                if (!_selectDragging) return;
                _selectDragging = false;
                if (_selectBoxGo != null) _selectBoxGo.SetActive(false);
                if (_selectMoved)
                {
                    BoxSelect(_selectStartScreen, pos, false);
                }
                else
                {
                    int cx, cy;
                    if (TryScreenCell(pos, out cx, out cy)) SelectAtCell(cx, cy, false);
                }
                _selectMoved = false;
                RefreshSelectionUi();
            }
            else if (Current == Brush.UnitPlace || Current == Brush.BuildingPlace)
            {
                _dragActive = false;
            }
        }

        /// <summary>自检用：模拟一次不经过 Input.touches 的单指触摸（0.322 手机编辑器）。</summary>
        public void DebugTouchTap(Vector2 screen)
        {
            _touchFinger = -2;
            _touchActive = true;
            BeginTouch(screen);
            EndTouch(screen);
            _touchFinger = -1;
            _touchActive = false;
            _movePressActive = false;
            _dragActive = false;
            if (_selectDragging)
            {
                _selectDragging = false;
                _selectMoved = false;
                if (_selectBoxGo != null) _selectBoxGo.SetActive(false);
            }
        }

        /// <summary>自检用：模拟单指按住拖动（Begin → Move → End）。</summary>
        public void DebugTouchDrag(Vector2 from, Vector2 to)
        {
            _touchFinger = -2;
            _touchActive = true;
            BeginTouch(from);
            MoveTouch(to);
            EndTouch(to);
            _touchFinger = -1;
            _touchActive = false;
            _movePressActive = false;
            _dragActive = false;
            if (_selectDragging)
            {
                _selectDragging = false;
                _selectMoved = false;
                if (_selectBoxGo != null) _selectBoxGo.SetActive(false);
            }
        }

        // ---------------- 选择 / 删除选中（类似对战界面） ----------------

        private void HandleSelectionInput(bool overUi)
        {
            if (Input.GetMouseButtonDown(1))
            {
                ClearSelection();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace))
            {
                DeleteSelectedObjects();
                return;
            }

            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (Input.GetMouseButtonDown(0))
            {
                if (overUi) return;
                _selectDragging = true;
                _selectMoved = false;
                _selectStartScreen = Input.mousePosition;
                if (_selectBoxGo != null) _selectBoxGo.SetActive(false);
            }
            if (_selectDragging && Input.GetMouseButton(0))
            {
                Vector2 cur = Input.mousePosition;
                float ddx = cur.x - _selectStartScreen.x, ddy = cur.y - _selectStartScreen.y;
                if (ddx * ddx + ddy * ddy > 36f) _selectMoved = true;
                if (_selectMoved) UpdateSelectionBox(_selectStartScreen, cur);
            }
            if (Input.GetMouseButtonUp(0) && _selectDragging)
            {
                _selectDragging = false;
                Vector2 cur = Input.mousePosition;
                if (_selectBoxGo != null) _selectBoxGo.SetActive(false);
                if (_selectMoved)
                {
                    BoxSelect(_selectStartScreen, cur, shift);
                }
                else if (!overUi)
                {
                    int cx, cy;
                    if (TryScreenCell(cur, out cx, out cy)) SelectAtCell(cx, cy, shift);
                }
                _selectMoved = false;
                RefreshSelectionUi();
            }
        }

        private void UpdateSelectionBox(Vector2 a, Vector2 b)
        {
            if (_selectBoxGo == null || _rootRt == null) return;
            Vector2 la, lb;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rootRt, a, null, out la)) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rootRt, b, null, out lb)) return;
            _selectBoxRt.anchoredPosition = (la + lb) * 0.5f;
            _selectBoxRt.sizeDelta = new Vector2(Mathf.Abs(la.x - lb.x), Mathf.Abs(la.y - lb.y));
            _selectBoxGo.SetActive(true);
        }

        private int PickSelectableAt(int cx, int cy)
        {
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive || b.Type == BuildingType.Castle) continue;
                if (BuildingFootprint.Contains(b.Type, b.CellX, b.CellZ, cx, cy)) return b.Id;
            }
            var u = UnitAtCell(cx, cy);
            if (u != null) return u.Id;
            var n = NodeAt(cx, cy);
            if (n != null) return n.Id;
            return -1;
        }

        private void SelectAtCell(int cx, int cy, bool add)
        {
            int id = PickSelectableAt(cx, cy);
            if (id < 0)
            {
                if (CastleAt(cx, cy) != null) SetToast("主城不能删除或选中删除，请用主城笔刷移动");
                else if (!add) _selectedIds.Clear();
                RefreshSelectionUi();
                return;
            }
            if (!add) _selectedIds.Clear();
            if (add && _selectedIds.Contains(id)) _selectedIds.Remove(id);
            else _selectedIds.Add(id);
            RefreshSelectionUi();
        }

        private void BoxSelect(Vector2 a, Vector2 b, bool add)
        {
            if (_cam == null) return;
            if (!add) _selectedIds.Clear();
            float minX = Mathf.Min(a.x, b.x), maxX = Mathf.Max(a.x, b.x);
            float minY = Mathf.Min(a.y, b.y), maxY = Mathf.Max(a.y, b.y);
            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;
                Vector3 sp = _cam.WorldToScreenPoint(new Vector3(u.X, 1f, u.Z));
                if (sp.z > 0f && sp.x >= minX && sp.x <= maxX && sp.y >= minY && sp.y <= maxY)
                    _selectedIds.Add(u.Id);
            }
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var bld = _world.Buildings[i];
                if (!bld.Alive || bld.Type == BuildingType.Castle) continue;
                Vector3 sp = _cam.WorldToScreenPoint(new Vector3(bld.X, 1.6f, bld.Z));
                if (sp.z > 0f && sp.x >= minX && sp.x <= maxX && sp.y >= minY && sp.y <= maxY)
                    _selectedIds.Add(bld.Id);
            }
            for (int i = 0; i < _world.Nodes.Count; i++)
            {
                var n = _world.Nodes[i];
                if (!n.Alive) continue;
                Vector3 sp = _cam.WorldToScreenPoint(new Vector3(n.X, 1f, n.Z));
                if (sp.z > 0f && sp.x >= minX && sp.x <= maxX && sp.y >= minY && sp.y <= maxY)
                    _selectedIds.Add(n.Id);
            }
            RefreshSelectionUi();
        }

        /// <summary>删除当前选择；地图编辑器的删除是干净移除，不走战死/尸体流程。</summary>
        public void DeleteSelectedObjects()
        {
            if (_selectedIds.Count == 0) return;
            bool promote = false;
            foreach (int id in _selectedIds)
            {
                var u = _world.GetEntity(id) as Unit;
                if (u != null && u.Alive && !_world.ScenarioUnitIds.Contains(u.Id)) { promote = true; break; }
            }
            if (promote) PromoteStartingUnits();

            bool changed = false;
            foreach (int id in new List<int>(_selectedIds))
            {
                var e = _world.GetEntity(id);
                if (e == null) continue;
                var node = e as ResNode;
                if (node != null)
                {
                    node.Alive = false;
                    node.Amount = 0f;
                    _world.Nodes.Remove(node);
                    changed = true;
                    continue;
                }
                var u = e as Unit;
                if (u != null && u.Alive)
                {
                    if (!_world.ScenarioUnitIds.Contains(u.Id)) PromoteStartingUnits();
                    if (_world.RemoveScenarioUnit(u)) changed = true;
                    continue;
                }
                var b = e as Building;
                if (b != null && b.Alive && b.Type != BuildingType.Castle)
                {
                    _world.ScenarioBuildingIds.Add(b.Id);
                    if (_world.RemoveScenarioBuilding(b)) changed = true;
                }
            }
            _selectedIds.Clear();
            if (changed) _unsaved = true;
            RefreshSelectionUi();
        }

        public int SelectedObjectCount { get { return _selectedIds.Count; } }

        private void ClearSelection()
        {
            if (_selectedIds.Count == 0 && (_selectBoxGo == null || !_selectBoxGo.activeSelf)) return;
            _selectedIds.Clear();
            _selectDragging = false;
            _selectMoved = false;
            if (_selectBoxGo != null) _selectBoxGo.SetActive(false);
            RefreshSelectionUi();
        }

        private void RefreshSelectionUi()
        {
            int n = _selectedIds.Count;
            if (_selBarGo != null) _selBarGo.SetActive(Current == Brush.RemoveObject && n > 0);
            if (_selCountText != null) _selCountText.text = "已选 " + n + " 个对象";
            UpdateSelectionMarkers();
        }

        private void UpdateSelectionMarkers()
        {
            for (int i = 0; i < _selectMarkers.Count; i++)
                if (_selectMarkers[i] != null && _selectMarkers[i].gameObject.activeSelf)
                    _selectMarkers[i].gameObject.SetActive(false);
            if (Current != Brush.RemoveObject || _selectedIds.Count == 0 || _cam == null || _rootRt == null)
                return;
            int m = 0;
            foreach (int id in _selectedIds)
            {
                if (m >= _selectMarkers.Count) break;
                var e = _world.GetEntity(id);
                if (e == null) continue;
                float h = e is Building ? 1.6f : (e is ResNode ? 0.7f : 1.1f);
                Vector3 sp = _cam.WorldToScreenPoint(new Vector3(e.X, h, e.Z));
                if (sp.z <= 0f) continue;
                Vector2 local;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rootRt, sp, null, out local)) continue;
                var img = _selectMarkers[m++];
                img.rectTransform.anchoredPosition = local;
                img.rectTransform.sizeDelta = e is Building ? new Vector2(96f, 96f)
                    : (e is ResNode ? new Vector2(44f, 44f) : new Vector2(56f, 56f));
                img.gameObject.SetActive(true);
            }
        }

        private void UpdateBaseLabels()
        {
            for (int i = 0; i < _baseLabelGos.Count; i++)
                if (_baseLabelGos[i] != null && _baseLabelGos[i].activeSelf)
                    _baseLabelGos[i].SetActive(false);
            if (!IsOpen || _world == null || _cam == null || _rootRt == null) return;

            int sides = _world.SideTotal();
            int m = 0;
            Color[] colors =
            {
                UiTheme.OverlayTeamPlayer,
                UiTheme.OverlayTeamFoe,
                UiTheme.OverlayTeamFoe2,
            };
            for (int s = 0; s < sides && m < _baseLabelGos.Count; s++)
            {
                int per = BaseSideCount(s);
                for (int i = 0; i < per && m < _baseLabelGos.Count; i++)
                {
                    var team = _world.TeamAtSide(s, i);
                    Building castle = null;
                    for (int b = 0; b < _world.Buildings.Count; b++)
                    {
                        var cand = _world.Buildings[b];
                        if (cand.Alive && cand.Type == BuildingType.Castle && cand.Team == team)
                        {
                            castle = cand;
                            break;
                        }
                    }
                    if (castle == null) continue;
                    Vector3 sp = _cam.WorldToScreenPoint(new Vector3(castle.X, 2.7f, castle.Z));
                    if (sp.z <= 0f) continue;
                    Vector2 local;
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rootRt, sp, null, out local))
                        continue;
                    var bg = _baseLabelGos[m];
                    var rt = (RectTransform)bg.transform;
                    rt.anchoredPosition = local;
                    // 2026-12-29：主城标签不再是深色队牌；改成浅色队色纸签 + 深墨字。
                    // 世界上的光圈/选框仍保留原 OverlayTeam* 颜色。
                    bg.GetComponent<Image>().color = UiTheme.Tinted(colors[Mathf.Clamp(s, 0, 2)], 0.28f);
                    _baseLabelTexts[m].text = (s == 0 ? "蓝" : (s == 1 ? "红" : "紫")) + (i + 1);
                    _baseLabelTexts[m].color = UiTheme.Ink;
                    bg.SetActive(true);
                    m++;
                }
            }
        }

        private void Paint(Vector2 screen)
        {
            // 点在调色板上不算画
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            int cx, cy;
            if (!TryScreenCell(screen, out cx, out cy)) return;
            Apply(cx, cy);
        }

        private void UpdateMoveMarker()
        {
            if (_moveMarkerGo == null) return;
            if (!IsOpen || Current != Brush.MoveObject || _moveId < 0 || _cam == null || _rootRt == null)
            {
                if (_moveMarkerGo.activeSelf) _moveMarkerGo.SetActive(false);
                return;
            }
            var e = _world.GetEntity(_moveId);
            if (e == null || !e.Alive)
            {
                if (_moveMarkerGo.activeSelf) _moveMarkerGo.SetActive(false);
                return;
            }
            float h = e is Building ? 1.6f : 1.1f;
            Vector3 sp = _cam.WorldToScreenPoint(new Vector3(e.X, h, e.Z));
            if (sp.z <= 0f)
            {
                if (_moveMarkerGo.activeSelf) _moveMarkerGo.SetActive(false);
                return;
            }
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rootRt, sp, null, out local))
            {
                if (_moveMarkerGo.activeSelf) _moveMarkerGo.SetActive(false);
                return;
            }
            _moveMarkerRt.anchoredPosition = local;
            _moveMarkerRt.sizeDelta = e is Building ? new Vector2(96f, 96f) : new Vector2(56f, 56f);
            if (!_moveMarkerGo.activeSelf) _moveMarkerGo.SetActive(true);
        }

        private void Apply(int cx, int cy)
        {
            // 主城笔刷只是挪一座城，不能一次挪 5 座；其余笔刷按边长铺开。
            if (Current == Brush.BaseA || Current == Brush.BaseB || Current == Brush.BaseC
                || Current == Brush.UnitPlace || Current == Brush.BuildingPlace
                || Current == Brush.RemoveObject || Current == Brush.MoveObject)
            {
                ApplyOne(cx, cy);
                return;
            }

            int n = Mathf.Clamp(BrushSize, MinBrushSize, MaxBrushSize);
            BuildingFootprint.Bounds(n, cx, cy, out int x0, out int y0, out int x1, out int y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    ApplyOne(x, y);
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
                case Brush.BaseC:
                    MoveBaseSlot(2, cx, cy);
                    break;
                case Brush.UnitPlace:
                    {
                        var team = _world.TeamAtSide(BaseSide,
                            Mathf.Clamp(BaseIndex, 1, BaseSideCount(BaseSide)) - 1);
                        if (_world.Map.IsPassable(cx, cy))
                        {
                            float wx, wz;
                            _world.Map.CellToWorld(cx, cy, out wx, out wz);
                            var type = (UnitType)Mathf.Clamp(UnitPlaceIndex, 0, 4);
                            int count = Mathf.Clamp(PlaceCount, 1, 100);
                            for (int i = 0; i < count; i++)
                                _world.SpawnScenarioUnit(type, team, wx, wz);
                            _unsaved = true;
                        }
                    }
                    break;
                case Brush.BuildingPlace:
                    {
                        var team = _world.TeamAtSide(BaseSide,
                            Mathf.Clamp(BaseIndex, 1, BaseSideCount(BaseSide)) - 1);
                        var type = (BuildingType)Mathf.Clamp(BuildingPlaceIndex, 1, 7);
                        if (_world.PlaceScenarioBuilding(team, type, cx, cy) != null) _unsaved = true;
                    }
                    break;
                case Brush.RemoveObject:
                    SelectAtCell(cx, cy, false);
                    break;
                case Brush.MoveObject:
                    MoveObjectAt(cx, cy);
                    break;
                default:
                    {
                        Terrain t = ToTerrain(Current);
                        if (_world.Map.GetTerrain(cx, cy) != t)
                        {
                            _world.Map.SetTerrain(cx, cy, t);
                            _dirty = true;
                            _unsaved = true;
                        }
                    }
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
            _unsaved = true;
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

        /// <summary>同一格已经有单位就不重复放（按住鼠标拖动时每帧都会 Apply）。</summary>
        private Unit UnitAtCell(int cx, int cy)
        {
            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;
                int ux, uy;
                _world.Map.WorldToCell(u.X, u.Z, out ux, out uy);
                if (ux == cx && uy == cy) return u;
            }
            return null;
        }

        private Building CastleAt(int cx, int cy)
        {
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive || b.Type != BuildingType.Castle) continue;
                if (BuildingFootprint.Contains(b.Type, b.CellX, b.CellZ, cx, cy)) return b;
            }
            return null;
        }

        /// <summary>把当前开局农民收编成场景单位，避免编辑器里删/移后读档又自动冒出来。</summary>
        private void PromoteStartingUnits()
        {
            bool changed = false;
            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive || _world.ScenarioUnitIds.Contains(u.Id)) continue;
                _world.ScenarioUnitIds.Add(u.Id);
                changed = true;
            }
            if (changed)
            {
                _world.SuppressStartingPeasants = true;
                _unsaved = true;
            }
        }

        /// <summary>只删场景预置对象：优先找占到该格的预置建筑，再找该格的预置单位。</summary>
        private void RemoveObjectAt(int cx, int cy)
        {
            // “删对象”也覆盖资源点，避免玩家把树/矿当成对象时点半天没反应；
            // 专用的“删资源”笔刷仍然保留，拖拽范围更直观。
            if (NodeAt(cx, cy) != null)
            {
                EraseNodeAt(cx, cy);
                return;
            }
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive || b.Type == BuildingType.Castle) continue;
                if (!BuildingFootprint.Contains(b.Type, b.CellX, b.CellZ, cx, cy)) continue;
                _world.ScenarioBuildingIds.Add(b.Id);
                _world.RemoveScenarioBuilding(b);
                _unsaved = true;
                return;
            }
            var u = UnitAtCell(cx, cy);
            if (u != null)
            {
                if (!_world.ScenarioUnitIds.Contains(u.Id)) PromoteStartingUnits();
                if (_world.RemoveScenarioUnit(u)) _unsaved = true;
                return;
            }
            if (CastleAt(cx, cy) != null)
                SetToast("主城不能用删对象，请用蓝/红/紫主城笔刷");
        }

        private bool TryPickScenarioObject(int cx, int cy, out int id, out bool building)
        {
            id = -1;
            building = false;
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive) continue;
                if (!BuildingFootprint.Contains(b.Type, b.CellX, b.CellZ, cx, cy)) continue;
                id = b.Id;
                building = true;
                return true;
            }
            var u = UnitAtCell(cx, cy);
            if (u != null)
            {
                id = u.Id;
                return true;
            }
            return false;
        }

        /// <summary>两步移动：第一下选中预置对象，第二下点目标格；右键取消。</summary>
        private void MoveObjectAt(int cx, int cy)
        {
            if (_moveId < 0)
            {
                if (TryPickScenarioObject(cx, cy, out int id, out bool building))
                {
                    _moveId = id;
                    _moveIsBuilding = building;
                    SetToast("已选中" + (building ? "建筑" : "单位") + "，再点目标格（右键取消）");
                }
                else if (CastleAt(cx, cy) != null)
                    SetToast("主城请用蓝/红/紫主城笔刷移动");
                else
                    SetToast("点一个单位或非主城建筑");
                return;
            }

            var e = _world.GetEntity(_moveId);
            if (e == null || !e.Alive)
            {
                _moveId = -1;
                SetToast("选中的对象已经不在了");
                return;
            }
            bool ok;
            if (_moveIsBuilding)
            {
                var b = (Building)e;
                if (b.Type == BuildingType.Castle)
                {
                    ok = _world.MoveCastle(b.Team, cx, cy);
                }
                else
                {
                    _world.ScenarioBuildingIds.Add(e.Id);
                    ok = _world.MoveScenarioBuilding(b, cx, cy);
                }
            }
            else
            {
                if (!_world.ScenarioUnitIds.Contains(e.Id)) PromoteStartingUnits();
                ok = _world.MoveScenarioUnit((Unit)e, cx, cy);
            }
            if (ok)
            {
                _unsaved = true;
                _moveId = -1;
                SetToast("已移动" + (_moveIsBuilding ? "建筑" : "单位"));
            }
            else SetToast("这里放不下");
        }

        private void EraseNodeAt(int cx, int cy)
        {
            var n = NodeAt(cx, cy);
            if (n != null)
            {
                n.Alive = false;
                n.Amount = 0f;
                // 地图编辑器里没有“采空过渡”，直接移出列表，否则渲染层仍会把死节点画出来，
                // 玩家看到的就是“删资源按钮没反应”。
                _world.Nodes.Remove(n);
                _unsaved = true;
            }
        }

        /// <summary>挪"第 BaseIndex 座"主城。side：0 蓝方、1 红方、2 紫方。</summary>
        public bool MoveBaseSlot(int side, int cx, int cy)
        {
            int per = BaseSideCount(side);
            int index = Mathf.Clamp(BaseIndex, 1, per);
            var team = _world.TeamAtSide(side, index - 1);

            if (_world.MoveCastle(team, cx, cy))
            {
                SetToast(SideName(side) + "第 " + index + " 座主城已移动");
                _unsaved = true;
                return true;
            }

            SetToast("这里放不下主城（太靠边、被建筑占用或地形不行）");
            return false;
        }

        private static string SideName(int side)
        {
            return side == 0 ? "蓝方" : (side == 1 ? "红方" : "紫方");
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
            _rootRt = root;

            var bar = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(root, false);
            var barRt = bar.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0f, 1f);
            barRt.anchorMax = new Vector2(1f, 1f);
            barRt.pivot = new Vector2(0.5f, 1f);
            barRt.offsetMin = new Vector2(0f, -320f);
            barRt.offsetMax = Vector2.zero;
            var barImg = bar.GetComponent<Image>();
            barImg.color = UiTheme.PaperA(UiTheme.BarPaperAlpha);   // 2026-12-12：编辑器顶栏改成羊皮纸，彻底去深色
            barImg.raycastTarget = true;

            MakeLabel(bar.transform, "地图编辑器", 20,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -8f), new Vector2(170f, 26f),
                UiTheme.Ink).fontStyle = FontStyles.Bold;
            // 2026-12-29：每行补一个组名。原来五行工具只有按钮，没有分组标题，玩家分不清
            // “金矿/树林/石矿”和下面单位行是谁的地盘，也看不出这是四种笔刷类别。
            // 组名占左侧 44px，下面的行按钮统一从 x=68 开始；右侧按钮仍贴右缘。
            MakeLabel(bar.transform, "地表", 15, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -38f), new Vector2(40f, 42f), UiTheme.InkSoft);
            MakeLabel(bar.transform, "资源", 15, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -86f), new Vector2(40f, 42f), UiTheme.InkSoft);
            MakeLabel(bar.transform, "单位", 15, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -134f), new Vector2(40f, 42f), UiTheme.InkSoft);
            MakeLabel(bar.transform, "建筑", 15, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -182f), new Vector2(40f, 42f), UiTheme.InkSoft);
            // 全部平铺，不再用页签隐藏：
            // 地表 / 资源 / 单位（逐个）/ 建筑（逐个，含主城）。
            BuildBrushRow(bar.transform, TerrainBrushNames, TerrainBrushes, -38f);
            BuildBrushRow(bar.transform, ResourceBrushNames, ResourceBrushes, -86f);

            // 删除/移动对象放在标题行，始终可见。
            var removeTool = MakeButton(bar.transform, "删对象", new Vector2(210f, -4f),
                new Vector2(82f, 30f), () => SelectBrush(Brush.RemoveObject), 17);
            _removeToolText = removeTool;
            _removeToolImage = removeTool.transform.parent.GetComponent<Image>();
            var moveTool = MakeButton(bar.transform, "移对象", new Vector2(300f, -4f),
                new Vector2(82f, 30f), () => SelectBrush(Brush.MoveObject), 17);
            _moveToolText = moveTool;
            _moveToolImage = moveTool.transform.parent.GetComponent<Image>();
            var unitNames = new string[5];
            for (int i = 0; i < 5; i++) unitNames[i] = Defs.Unit((UnitType)i).Name;
            BuildOptionRow(bar.transform, unitNames, -134f, i =>
            {
                UnitPlaceIndex = Mathf.Clamp(i, 0, 4);
                SelectBrush(Brush.UnitPlace);
            }, _unitImages, _unitTexts, 80f, 84f);

            var buildingNames = new string[8];
            for (int i = 0; i < 8; i++) buildingNames[i] = Defs.Building((BuildingType)i).Name;
            BuildOptionRow(bar.transform, buildingNames, -182f, t =>
            {
                if (t == 0) SelectMainCity();
                else
                {
                    BuildingPlaceIndex = Mathf.Clamp(t, 1, 7);
                    SelectBrush(Brush.BuildingPlace);
                }
            }, _buildingImages, _buildingTexts, 72f, 76f);

            string[] sideNames = { "蓝", "红", "紫" };
            for (int s = 0; s < 3; s++)
            {
                int side = s;
                var sb = MakeButton(bar.transform, sideNames[s], new Vector2(494f + s * 46f, -134f),
                    new Vector2(42f, 42f), () => SelectPlaceSide(side), 17);
                _sideImages.Add(sb.transform.parent.GetComponent<Image>());
                _sideGos.Add(sb.transform.parent.gameObject);
            }
            MakeLabel(bar.transform, "数量", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(636f, -134f), new Vector2(40f, 42f),
                UiTheme.InkSoft);
            _placeCountField = UiInput.Create(bar.transform, _font, new Vector2(678f, -134f),
                new Vector2(64f, 42f), "1-100", PlaceCount.ToString(), 3, OnPlaceCountChanged);
            _placeCountField.contentType = TMP_InputField.ContentType.IntegerNumber;
            _placeCountField.onEndEdit.AddListener(OnPlaceCountEndEdit);
            _placeCountGo = _placeCountField.gameObject;

            // 刷子尺寸：范围 1~9 任意整数；只影响地表和资源，主城笔刷仍然只挪一座。
            MakeLabel(bar.transform, "尺寸", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(488f, -38f), new Vector2(44f, 42f),
                UiTheme.InkSoft);
            var sizeMinus = MakeButton(bar.transform, "−", new Vector2(536f, -38f), new Vector2(40f, 42f),
                () => StepBrushSize(-1), 20);
            sizeMinus.transform.parent.gameObject.name = "B.尺寸-";
            _brushSizeValue = MakeLabel(bar.transform, "1×1", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(580f, -38f), new Vector2(64f, 42f),
                UiTheme.Ink);
            _brushSizeValue.alignment = TextAlignmentOptions.Center;
            var sizePlus = MakeButton(bar.transform, "+", new Vector2(648f, -38f), new Vector2(40f, 42f),
                () => StepBrushSize(+1), 20);
            sizePlus.transform.parent.gameObject.name = "B.尺寸+";

            // 主城"第几座"：第二行右侧，和内容刷子同排但留足间距；
            // 2v2/3v3 时同一边有好几座城，两个主城笔刷都跟着这个档位走。
            MakeLabel(bar.transform, "主城位", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(360f, -86f), new Vector2(48f, 42f),
                UiTheme.InkSoft);

            MakeBaseButton(bar.transform, "<", 412f, () => StepBase(-1));
            _baseText = MakeLabel(bar.transform, "1/1", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(450f, -86f), new Vector2(64f, 42f),
                UiTheme.Ink);
            _baseText.alignment = TextAlignmentOptions.Center;
            MakeBaseButton(bar.transform, ">", 518f, () => StepBase(+1));

            _hintText = MakeLabel(bar.transform,
                "单位/建筑逐个选 · 蓝/红/紫 队伍 · 数量只影响单位 · 主城位 < > 选同名城 · 对象随图存盘", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -286f), new Vector2(900f, 24f),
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
            MakeLabel(bar.transform, "槽位", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -232f), new Vector2(40f, 42f),
                UiTheme.InkSoft);
            MakeSlotButton(bar.transform, "<", 64f, () => StepSlot(-1));
            _slotText = MakeLabel(bar.transform, "槽位 1", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(100f, -238f), new Vector2(140f, 24f),
                UiTheme.Ink);
            MakeSlotButton(bar.transform, ">", 244f, () => StepSlot(+1));
            var pickSlot = MakeButton(bar.transform, "选 图", new Vector2(760f, -232f),
                new Vector2(100f, 42f), ShowSlotPicker, 17);
            _slotPickRt = (RectTransform)pickSlot.transform.parent;
            // 0.325：游戏内导入/导出（Windows 原生对话框 / Android 系统文件选择器）。
            MakeButton(bar.transform, "导 入", new Vector2(880f, -232f), new Vector2(100f, 42f), ImportMap, 17);
            MakeButton(bar.transform, "导 出", new Vector2(990f, -232f), new Vector2(100f, 42f), ExportMap, 17);

            // 地图尺寸 + 自定义名字
            _sizeText = MakeLabel(bar.transform, "地图 96×96", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(292f, -234f), new Vector2(130f, 24f),
                UiTheme.Ink);

            MakeLabel(bar.transform, "名称", 15,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(430f, -234f), new Vector2(36f, 22f),
                UiTheme.InkSoft);

            _nameField = UiInput.Create(bar.transform, _font, new Vector2(470f, -236f), new Vector2(250f, 26f),
                "给这张图起个名字", "", 16, null);
            _nameField.onEndEdit.AddListener(v =>
            {
                if (_syncingName) return;
                CustomMaps.SetName(Slot, v);
                _unsaved = true;
                RefreshSlotText();
            });

            _toast = MakeLabel(bar.transform, "", 15,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-20f, -286f), new Vector2(620f, 24f),
                UiTheme.Ok);
            ((RectTransform)_toast.transform).pivot = new Vector2(1f, 1f);
            _toast.alignment = TextAlignmentOptions.Right;
            _toast.raycastTarget = false;

            var marker = new GameObject("MoveMarker", typeof(RectTransform), typeof(Image));
            marker.transform.SetParent(root, false);
            marker.transform.SetAsFirstSibling();
            _moveMarkerRt = (RectTransform)marker.transform;
            _moveMarkerRt.anchorMin = new Vector2(0.5f, 0.5f);
            _moveMarkerRt.anchorMax = new Vector2(0.5f, 0.5f);
            _moveMarkerRt.pivot = new Vector2(0.5f, 0.5f);
            _moveMarkerRt.sizeDelta = new Vector2(56f, 56f);
            var mimg = marker.GetComponent<Image>();
            mimg.sprite = UiIcons.Disc;
            mimg.color = UiTheme.A(UiTheme.Ok, 0.28f);
            mimg.raycastTarget = false;
            _moveMarkerGo = marker;
            _moveMarkerGo.SetActive(false);

            // 和 WorldOverlay 同容量：框选几百个单位时也要全部有光圈，不再只画前 64 个
            int ringCap = Mathf.Clamp(SimTuning.UiSelectionRingCap, 64, 2048);
            for (int i = 0; i < ringCap; i++)
            {
                var sm = new GameObject("SelectMarker" + i, typeof(RectTransform), typeof(Image));
                sm.transform.SetParent(root, false);
                sm.transform.SetAsFirstSibling();
                var srt = (RectTransform)sm.transform;
                srt.anchorMin = new Vector2(0.5f, 0.5f);
                srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.pivot = new Vector2(0.5f, 0.5f);
                srt.sizeDelta = new Vector2(56f, 56f);
                var simg = sm.GetComponent<Image>();
                simg.sprite = UiIcons.Ring;
                simg.color = UiTheme.OverlaySelect;
                simg.raycastTarget = false;
                sm.SetActive(false);
                _selectMarkers.Add(simg);
            }

            for (int i = 0; i < 18; i++)
            {
                var bg = new GameObject("BaseLabel" + i, typeof(RectTransform), typeof(Image));
                bg.transform.SetParent(root, false);
                bg.transform.SetAsFirstSibling();
                var brt = (RectTransform)bg.transform;
                brt.anchorMin = new Vector2(0.5f, 0.5f);
                brt.anchorMax = new Vector2(0.5f, 0.5f);
                brt.pivot = new Vector2(0.5f, 0.5f);
                brt.sizeDelta = new Vector2(58f, 24f);
                var labelImg = bg.GetComponent<Image>();
                labelImg.sprite = HudUI.RoundedSprite;
                labelImg.type = Image.Type.Sliced;
                labelImg.raycastTarget = false;
                var t = MakeLabel(bg.transform, "", 15, Vector2.zero, Vector2.one,
                    Vector2.zero, Vector2.zero, UiTheme.Ink);
                t.alignment = TextAlignmentOptions.Center;
                t.fontStyle = FontStyles.Bold;
                _baseLabelGos.Add(bg);
                _baseLabelTexts.Add(t);
                bg.SetActive(false);
            }

            var box = new GameObject("SelectBox", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(root, false);
            box.transform.SetAsFirstSibling();
            _selectBoxRt = (RectTransform)box.transform;
            _selectBoxRt.anchorMin = new Vector2(0.5f, 0.5f);
            _selectBoxRt.anchorMax = new Vector2(0.5f, 0.5f);
            _selectBoxRt.pivot = new Vector2(0.5f, 0.5f);
            var bimg = box.GetComponent<Image>();
            bimg.color = UiTheme.A(UiTheme.Ok, 0.18f);
            bimg.raycastTarget = false;
            _selectBoxGo = box;
            _selectBoxGo.SetActive(false);

            var selBar = new GameObject("SelectionBar", typeof(RectTransform), typeof(Image));
            selBar.transform.SetParent(root, false);
            var sbrt = (RectTransform)selBar.transform;
            sbrt.anchorMin = new Vector2(0f, 0f);
            sbrt.anchorMax = new Vector2(0f, 0f);
            sbrt.pivot = new Vector2(0f, 0f);
            sbrt.anchoredPosition = new Vector2(20f, 20f);
            sbrt.sizeDelta = new Vector2(410f, 56f);
            var sbimg = selBar.GetComponent<Image>();
            sbimg.sprite = HudUI.RoundedSprite;
            sbimg.type = Image.Type.Sliced;
            sbimg.color = UiTheme.PaperA(0.96f);
            sbimg.raycastTarget = true;
            _selBarGo = selBar;
            _selCountText = MakeLabel(selBar.transform, "已选 0", 17,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -8f), new Vector2(220f, 40f),
                UiTheme.Ink);
            _selCountText.alignment = TextAlignmentOptions.MidlineLeft;
            var del = MakeButton(selBar.transform, "删除选中", new Vector2(246f, -7f), new Vector2(150f, 42f),
                DeleteSelectedObjects, 17);
            _deleteSelectedGo = del.transform.parent.gameObject;
            if (DeviceInput.IsTouch)
            {
                // 手机：删除选中是常用操作，选中条和按钮一起放大到约 55dp 高。
                sbrt.sizeDelta = new Vector2(600f, 96f);
                _selCountText.fontSize = 24f;
                _selCountText.rectTransform.anchoredPosition = new Vector2(18f, -14f);
                _selCountText.rectTransform.sizeDelta = new Vector2(320f, 64f);
                var delRt = (RectTransform)del.transform.parent;
                delRt.anchoredPosition = new Vector2(350f, -8f);
                delRt.sizeDelta = new Vector2(220f, 80f);
                del.fontSize = 24f;
            }
            _selBarGo.SetActive(false);

            RefreshSlotText();
            RefreshPlaceType();
            RefreshSelectionUi();
            // 手机编辑器：工具栏按钮沿用桌面的紧凑尺寸（约 24dp），所以把最常用的
            // 存盘/试玩/退出/看全图 再放一组 160×96（约 55dp 高）的大按钮在右下角。
            if (DeviceInput.IsTouch) BuildTouchQuickActions(root);
        }

        private void BuildTouchQuickActions(RectTransform root)
        {
            string[] names = { "存盘", "试玩", "退出", "看全图", "导入", "导出" };
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                var t = MakeButton(root, names[i], Vector2.zero, new Vector2(160f, 96f), () =>
                {
                    if (idx == 0) SaveMap();
                    else if (idx == 1)
                    {
                        var data = MapData.FromWorld(_world);
                        if (OnPlay != null) OnPlay(data);
                        else SetOpen(false);
                    }
                    else if (idx == 2)
                    {
                        if (OnExit != null) OnExit();
                        else SetOpen(false);
                    }
                    else if (idx == 3)
                    {
                        if (OnFit != null) OnFit();
                    }
                    else if (idx == 4) ImportMap();
                    else ExportMap();
                }, 24);
                var rt = (RectTransform)t.transform.parent;
                rt.name = "Touch." + names[i];
                rt.anchorMin = new Vector2(1f, 0f);
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(1f, 0f);
                rt.anchoredPosition = new Vector2(-18f - (i % 2) * 168f, 18f + (i / 2) * 104f);
                rt.sizeDelta = new Vector2(160f, 96f);
                t.enableAutoSizing = true;
                t.fontSizeMin = 18f;
                t.fontSizeMax = 24f;
            }
        }

        private void MakeSlotButton(Transform bar, string label, float x, Action onClick)
        {
            var t = MakeButton(bar, label, new Vector2(x, -232f), new Vector2(32f, 42f), onClick, 17);
            var rt = (RectTransform)t.transform.parent;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -232f);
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
            int per = BaseSideCount(BaseSide);
            int v = BaseIndex + delta;
            if (v < 1) v = per;
            if (v > per) v = 1;
            BaseIndex = v;
            RefreshSlotText();
        }

        private void StepBrushSize(int delta)
        {
            BrushSize = Mathf.Clamp(BrushSize + delta, MinBrushSize, MaxBrushSize);
            if (_brushSizeValue != null) _brushSizeValue.text = BrushSize + "×" + BrushSize;
        }

        private void StepSlot(int delta)
        {
            int s = Slot + delta;
            if (s < 1) s = CustomMaps.Slots;
            if (s > CustomMaps.Slots) s = 1;
            Slot = s;
            _confirmKey = null;
            RefreshSlotText();
        }

        private void ShowSlotPicker()
        {
            if (_slotPickRt == null) return;
            var options = new List<string>(CustomMaps.Slots);
            for (int i = 1; i <= CustomMaps.Slots; i++)
            {
                string label = CustomMaps.Exists(i) ? CustomMaps.Label(i) : "空槽";
                options.Add(i + " · " + label);
            }
            UiDropdown.Show(_slotPickRt, options, Slot - 1, idx =>
            {
                Slot = Mathf.Clamp(idx + 1, 1, CustomMaps.Slots);
                _confirmKey = null;
                RefreshSlotText();
                if (CustomMaps.Exists(Slot))
                {
                    LoadMap();
                }
                else
                {
                    SetToast("槽位 " + Slot + " 还是空的；当前地图还在，按「存盘」会写到这里");
                }
            });
        }

        private void RefreshSlotText()
        {
            // F4「其它」页可以把地图槽位调小；编辑器当前槽位不能留在范围外。
            Slot = Mathf.Clamp(Slot, 1, CustomMaps.Slots);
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
                int per = BaseSideCount(BaseSide);
                BaseIndex = Mathf.Clamp(BaseIndex, 1, per);
                _baseText.text = BaseIndex + "/" + per;
                _baseText.color = per > 1 ? UiTheme.Ok : UiTheme.InkFaint;
            }
            RefreshObjectHint();
        }

        private void RefreshObjectHint()
        {
            if (_hintText == null) return;
            if (Current == Brush.UnitPlace || Current == Brush.BuildingPlace)
            {
                _hintText.text = "对象归属：" + SideName(BaseSide) + "第" + BaseIndex + "座主城"
                                 + " · < > 类型 · 蓝/红/紫 队伍 · ×N 每次数量（仅单位）";
            }
            else if (Current == Brush.RemoveObject)
            {
                _hintText.text = DeviceInput.IsTouch
                    ? "选择：点按或拖动框选对象，再点「删除选中」；点空白清空选择"
                    : "选择：点击或框选对象，按 Delete 或「删除选中」删除；右键清空选择";
            }
            else if (Current == Brush.MoveObject)
            {
                _hintText.text = DeviceInput.IsTouch
                    ? "移动：点选对象后拖到目标格松手，也可先点选再点目标格"
                    : "移动：点选对象后拖到目标格松手，也可先点选再点目标格；右键取消";
            }
            else
            {
                _hintText.text = "对象随图存盘 · 主城位 < > 选同一方的第几座主城";
            }
        }

        private void SelectBrush(Brush b)
        {
            _moveId = -1;
            ClearSelection();
            Current = b;
            if (b == Brush.BaseA) BaseSide = 0;
            else if (b == Brush.BaseB) BaseSide = 1;
            else if (b == Brush.BaseC) BaseSide = 2;
            if (b == Brush.BaseA || b == Brush.BaseB || b == Brush.BaseC)
                BaseIndex = Mathf.Clamp(BaseIndex, 1, BaseSideCount(BaseSide));
            HighlightBrush();
            RefreshSlotText();
            RefreshPlaceType();
        }

        private void RefreshPlaceType()
        {
            // 单位/建筑已经逐个按钮列出；类型、队伍、数量、主城位全部常驻显示。
        }

        private void StepPlaceType(int dir)
        {
            if (Current == Brush.UnitPlace)
                UnitPlaceIndex = (UnitPlaceIndex + dir + 5) % 5;
            else if (Current == Brush.BuildingPlace)
                BuildingPlaceIndex = 1 + ((BuildingPlaceIndex - 1 + dir + 6) % 6);
            RefreshPlaceType();
        }

        private void OnPlaceCountChanged(string v)
        {
            if (_syncingPlaceCount) return;
            if (int.TryParse(v, out int n)) PlaceCount = Mathf.Clamp(n, 1, 100);
        }

        private void OnPlaceCountEndEdit(string v)
        {
            if (!int.TryParse(v, out int n)) n = 1;
            PlaceCount = Mathf.Clamp(n, 1, 100);
            if (_placeCountField != null)
            {
                _syncingPlaceCount = true;
                _placeCountField.text = PlaceCount.ToString();
                _syncingPlaceCount = false;
            }
        }

        private void SelectPlaceSide(int side)
        {
            if (_world == null || side < 0 || side >= _world.SideTotal()) return;
            BaseSide = side;
            BaseIndex = Mathf.Clamp(BaseIndex, 1, BaseSideCount(BaseSide));
            if (Current == Brush.BaseA || Current == Brush.BaseB || Current == Brush.BaseC)
            {
                var target = side == 0 ? Brush.BaseA : (side == 1 ? Brush.BaseB : Brush.BaseC);
                if (Current != target) Current = target;
            }
            HighlightBrush();
            RefreshSlotText();
            RefreshPlaceType();
        }

        private void SelectMainCity()
        {
            if (_world == null) return;
            int sides = _world.SideTotal();
            BaseSide = Mathf.Clamp(BaseSide, 0, sides - 1);
            BaseIndex = Mathf.Clamp(BaseIndex, 1, BaseSideCount(BaseSide));
            SelectBrush(BaseSide == 0 ? Brush.BaseA
                : (BaseSide == 1 ? Brush.BaseB : Brush.BaseC));
        }

        /// <summary>
        /// 蓝/红/紫主城刷子随世界方数显隐。标准两方局不露出"紫方主城"，
        /// 避免玩家点到一座不存在的城；读盘/换世界后也要重新同步。
        /// </summary>
        private void RefreshBrushAvailability()
        {
            int sides = _world != null ? _world.SideTotal() : 2;
            bool showC = sides >= 3;
            if (_baseCButtonGo != null && _baseCButtonGo.activeSelf != showC)
                _baseCButtonGo.SetActive(showC);
            if (_sideGos.Count >= 3 && _sideGos[2] != null && _sideGos[2].activeSelf != showC)
                _sideGos[2].SetActive(showC);
            if (BaseSide >= sides) BaseSide = 0;
            if (!showC && Current == Brush.BaseC) SelectBrush(Brush.Grass);
        }

        private List<GameObject> BuildBrushRow(Transform bar, string[] names, Brush[] brushes, float y,
                                               float width = 80f, float step = 84f)
        {
            var group = new List<GameObject>(names.Length);
            float x = 68f;
            for (int i = 0; i < names.Length; i++)
            {
                var b = brushes[i];
                var t = MakeButton(bar, names[i], new Vector2(x, y), new Vector2(width, 42f), () =>
                {
                    SelectBrush(b);
                }, 17);
                _brushTexts.Add(t);
                _brushImages.Add(t.transform.parent.GetComponent<Image>());
                _brushOrder.Add(b);
                if (b == Brush.BaseC) _baseCButtonGo = t.transform.parent.gameObject;
                group.Add(t.transform.parent.gameObject);
                x += step;
            }
            return group;
        }

        private void BuildOptionRow(Transform bar, string[] names, float y, Action<int> onPick,
                                    List<Image> images, List<TextMeshProUGUI> texts,
                                    float width, float step)
        {
            float x = 68f;
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var t = MakeButton(bar, names[i], new Vector2(x, y), new Vector2(width, 42f),
                    () => onPick(index), 17);
                texts.Add(t);
                images.Add(t.transform.parent.GetComponent<Image>());
                x += step;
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

            if (!Confirm("resize:" + size, "换成 " + size + "×" + size
                        + " 会按比例缩放当前地形/资源/主城；再点一次确认"))
                return;

            var md = MapData.FromWorld(_world).Scaled(size);

            if (OnLoad != null) OnLoad(md);
            _unsaved = false;
            _savedSlot = 0;
            SetToast("新地图 " + size + "×" + size + "（地形/资源/主城按比例保留，存盘前不覆盖旧档）");
            Debug.Log("[地图编辑器] 换尺寸 → " + size + "×" + size);
        }

        private void SaveMap()
        {
            if (_world == null) return;
            // 换到有存档的另一个槽位时不能静默覆盖：同一个按钮 3 秒内再点一次才执行。
            if (_savedSlot != Slot && CustomMaps.Exists(Slot))
            {
                if (!Confirm("save:" + Slot, "槽位 " + Slot + " 已有存档，再点一次覆盖存盘"))
                    return;
            }
            if (CustomMaps.Save(Slot, MapData.FromWorld(_world)))
            {
                if (_nameField != null) CustomMaps.SetName(Slot, _nameField.text);
                _savedSlot = Slot;
                _unsaved = false;
                _confirmKey = null;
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
            if (_unsaved)
            {
                if (!Confirm("load:" + Slot, "有未保存修改，再点一次丢弃并读取槽位 " + Slot))
                    return;
            }
            var data = CustomMaps.Load(Slot);
            if (data == null)
            {
                SetToast(CustomMaps.Exists(Slot) ? "读盘失败：文件格式不对" : "槽位 " + Slot + " 还没有存档");
                return;
            }

            if (OnLoad != null)
            {
                OnLoad(data);
                _savedSlot = Slot;
                _unsaved = false;
                _confirmKey = null;
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                SetToast("已读入槽位 " + Slot + "，可以接着改");
                Debug.Log("[IronCrown] 地图已读入编辑器（槽位 " + Slot + "）：" + CustomMaps.PathFor(Slot));
            }
        }

        /// <summary>
        /// 0.325：从外部文件导入地图。先校验，再存到第一个空槽位；兼容当前模式才切过去，
        /// 否则只保存不切世界（避免 LoadIntoEditor 失败却被提示成成功）。
        /// </summary>
        private void ImportMap()
        {
            if (_world == null) return;
            if (_unsaved && !Confirm("import", "有未保存修改，再点一次导入并替换当前地图")) return;
            PortableFiles.OpenText("导入地图", MapTransfer.Ext, OnImportMapText);
        }

        private void OnImportMapText(string fileName, string text, string error)
        {
            if (error != null) { SetToast("导入失败：" + error, true); return; }
            if (text == null) return;   // 取消

            MapData data;
            string parseError;
            if (!MapTransfer.TryParse(text, out data, out parseError))
            {
                SetToast("导入失败：" + parseError, true);
                return;
            }

            int oldSelected = MapTransfer.CaptureSelectedCustomSlot();
            int target = MapTransfer.NextEmptySlot(Slot);
            if (target <= 0)
            {
                SetToast("导入失败：地图槽位已满，去 F4 调大上限", true);
                return;
            }
            if (!CustomMaps.Save(target, data))
            {
                SetToast("导入失败：写盘失败（看日志）", true);
                return;
            }
            string mapName = MapTransfer.NameFromFile(fileName, "导入");
            CustomMaps.SetName(target, mapName);
            MapTransfer.RestoreSelectedCustomSlot(oldSelected);
            Slot = target;
            _savedSlot = Slot;
            _unsaved = false;
            _confirmKey = null;

            bool compatible = MapTransfer.CompatibleWithCurrentMode(data);
            if (!compatible)
            {
                RefreshSlotText();
                SetToast("已存到槽位 " + Slot + "；当前模式不兼容，切换后可读", true);
                Debug.Log("[IronCrown] 地图导入（未切世界，模式不兼容）：槽位 " + Slot + "，文件 " + fileName);
                return;
            }

            if (OnLoad != null)
            {
                World before = _world;
                OnLoad(data);
                if (_world == before)
                {
                    RefreshSlotText();
                    SetToast("已存到槽位 " + Slot + "；当前模式读不了这张图", true);
                    Debug.LogWarning("[IronCrown] 地图导入：已保存到槽位 " + Slot + "，但当前模式无法读取");
                    return;
                }
            }
            _savedSlot = Slot;
            _unsaved = false;
            _confirmKey = null;
            RefreshSlotText();
            SetToast("已导入到槽位 " + Slot + "（" + mapName + "）");
            Debug.Log("[IronCrown] 地图已导入编辑器（槽位 " + Slot + "）：" + CustomMaps.PathFor(Slot));
        }

        /// <summary>导出当前编辑器世界（含未存盘修改），不改槽位与未存盘状态。</summary>
        private void ExportMap()
        {
            if (_world == null) return;
            string suggested = MapTransfer.SuggestedExportName(Slot);
            string text = MapData.FromWorld(_world).Serialize();
            PortableFiles.SaveText("导出地图", suggested, MapTransfer.Ext, text, (ok, err) =>
            {
                if (ok)
                {
                    SetToast("已导出：" + suggested + MapTransfer.Ext);
                    Debug.Log("[IronCrown] 地图已导出：" + suggested + MapTransfer.Ext);
                }
                else if (err != null)
                {
                    SetToast("导出失败：" + err, true);
                }
            });
        }

        private bool Confirm(string key, string message)
        {
            float now = Time.unscaledTime;
            if (_confirmKey == key && now < _confirmUntil)
            {
                _confirmKey = null;
                _confirmUntil = 0f;
                return true;
            }
            _confirmKey = key;
            _confirmUntil = now + 3f;
            SetToast(message + "（3 秒内再点一次）");
            return false;
        }

        public void ShowMessage(string message)
        {
            SetToast(message);
        }

        private void SetToast(string msg, bool error = false)
        {
            if (_toast == null) return;
            _toast.text = msg;
            var c = error ? UiTheme.Bad : UiTheme.Ok;
            c.a = 1f;
            _toast.color = c;
            _toastTimer = 3f;
            // toast 在右侧同一行显示；先隐藏操作提示，避免两段文字在 1350 宽画布里重叠。
            if (_hintText != null) _hintText.gameObject.SetActive(false);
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

            for (int i = 0; i < _unitImages.Count; i++)
            {
                bool on = Current == Brush.UnitPlace && UnitPlaceIndex == i;
                StyleOption(_unitImages[i], _unitTexts[i], on);
            }
            for (int i = 0; i < _buildingImages.Count; i++)
            {
                bool on = i == 0
                    ? (Current == Brush.BaseA || Current == Brush.BaseB || Current == Brush.BaseC)
                    : (Current == Brush.BuildingPlace && BuildingPlaceIndex == i);
                StyleOption(_buildingImages[i], _buildingTexts[i], on);
            }
            for (int i = 0; i < _sideImages.Count; i++)
                StyleOption(_sideImages[i], null, i == BaseSide);
            StyleOption(_removeToolImage, _removeToolText, Current == Brush.RemoveObject);
            StyleOption(_moveToolImage, _moveToolText, Current == Brush.MoveObject);

        }

        private static void StyleOption(Image img, TextMeshProUGUI txt, bool on)
        {
            if (img != null)
                img.color = on ? UiTheme.Tinted(UiTheme.Accent, 0.42f) : UiTheme.PaperDeep;
            if (txt != null)
            {
                txt.color = on ? UiTheme.Ink : UiTheme.InkSoft;
                txt.fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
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
