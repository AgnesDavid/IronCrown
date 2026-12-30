using System.Collections.Generic;
using IronCrown.Sim;
using UnityEngine;
using UnityEngine.EventSystems;

namespace IronCrown.Game
{
    /// <summary>
    /// 框选与指令。
    /// 左键拖拽 = 框选农民/军队；左键单击 = 选最近单位；Shift = 加选。
    /// 右键 = 对目标下命令：敌人 → 攻击，矿/树 → 采集，空地 → 移动。
    /// 放置模式（HUD 点"兵营/房屋"进入）下，左键点地 = 放建筑，右键 = 取消。
    /// </summary>
    public sealed class SelectionSystem : MonoBehaviour
    {
        public Camera Cam;
        public World World;

        /// <summary>
        /// 锁定指令输入。回放时置 true：地还是那张地、兵还是那些兵，但右键/放置都不生效。
        /// 选择、框选、点建筑看信息仍然照旧 —— 看录像时想点开一个兵看看是合理的。
        /// </summary>
        public bool Locked;

        private readonly List<int> _selected = new List<int>(256);
        private readonly HashSet<int> _selSet = new HashSet<int>();

        private Vector3 _dragStart;
        private bool _dragging;

        private BuildingType _placeType;
        private bool _placing;

        /// <summary>触摸指针（Android）：放置预览跟着这根手指走，没有手指时停在屏幕中间。</summary>
        private Vector3 _touchPointer;
        private bool _hasTouchPointer;

        /// <summary>触摸框选：命令卡上的「框选」按钮先置位，下一次在世界拖动手指拉框选兵。</summary>
        public bool BoxSelectArmed { get; private set; }
        public bool TouchBoxActive { get; private set; }
        private Vector3 _touchBoxStart;
        private Vector3 _touchBoxCurrent;

        /// <summary>
        /// 2026-12-29：鼠标当前悬停的世界对象（单位/建筑/资源点）。
        /// 用于「仅选中/悬停时显示名字」的标签模式，也方便以后做悬停提示。
        /// </summary>
        public Entity HoverEntity { get; private set; }
        private float _hoverNext;

        /// <summary>自检用：模拟鼠标悬停对象（正常运行时由 UpdateHover 每 0.08 秒更新）。</summary>
        public void DebugSetHover(Entity entity)
        {
            HoverEntity = entity;
        }

        private Texture2D _white;
        private Plane _ground = new Plane(Vector3.up, Vector3.zero);

        public int SelectedCount { get { return _selected.Count; } }
        public bool IsSelected(int id) { return _selSet.Contains(id); }
        public bool IsPlacing { get { return _placing; } }
        public BuildingType PlacingType { get { return _placeType; } }

        /// <summary>进入地图编辑器等模态界面时清掉未完成的放置，避免退出后还接着放。</summary>
        public void CancelPlacement()
        {
            _placing = false;
        }

        /// <summary>当前选中的己方建筑（用于升级面板），-1 表示没有。</summary>
        public int SelectedBuildingId = -1;

        /// <summary>
        /// 代码选中一座建筑（训练面板上点"其他生产"那条用时）。
        /// 只清单位选择、留建筑 id —— 和鼠标点建筑的结果一致。
        /// </summary>
        public void SelectBuilding(int id)
        {
            _selected.Clear();
            _selSet.Clear();
            SelectedBuildingId = id;
        }

        public void Init(Camera cam, World world)
        {
            Cam = cam;
            World = world;
            _selected.Clear();
            _selSet.Clear();
            // 换世界（重开/读录像/编辑器试玩）后旧单位 id 会从 1 重新开始；
            // 不清空编队的话，数字键会把新世界里同 id 的另一批兵当成旧编队，
            // 兵种/骑兵数量自然对不上。建筑 id 和放置状态也会串局。
            for (int i = 0; i < _groups.Length; i++)
                if (_groups[i] != null) _groups[i].Clear();
            SelectedBuildingId = -1;
            _placing = false;
            HoverEntity = null;
            _hoverNext = 0f;
            _hasTouchPointer = false;
            BoxSelectArmed = false;
            TouchBoxActive = false;
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
        }

        public void BeginPlace(BuildingType type)
        {
            _placeType = type;
            _placing = true;
            BoxSelectArmed = false;
            if (TouchBoxActive) TouchBoxActive = false;
            if (DeviceInput.IsTouch)
            {
                // 手机没有"悬停"，进入放置时先把预览放在屏幕中央（手指按下去再跟着走）
                _touchPointer = new Vector3(Screen.width * 0.5f, Screen.height * 0.55f, 0f);
                _hasTouchPointer = true;
            }
        }

        /// <summary>触摸指针位置（放置预览用）。由 TouchController 在按下/移动时更新。</summary>
        public void SetTouchPointer(Vector3 screen)
        {
            _touchPointer = screen;
            _hasTouchPointer = true;
        }

        // ---------------- 触摸框选 ----------------

        public void ToggleTouchBoxSelect()
        {
            if (_placing) return;
            BoxSelectArmed = !BoxSelectArmed;
        }

        public void DisarmTouchBoxSelect()
        {
            BoxSelectArmed = false;
            TouchBoxActive = false;
        }

        public void TouchBoxBegin(Vector3 screen)
        {
            if (_placing) return;
            TouchBoxActive = true;
            _touchBoxStart = screen;
            _touchBoxCurrent = screen;
        }

        public void TouchBoxUpdate(Vector3 screen)
        {
            if (!TouchBoxActive) return;
            _touchBoxCurrent = screen;
        }

        public void TouchBoxEnd(Vector3 screen, bool cancel)
        {
            if (!TouchBoxActive)
            {
                BoxSelectArmed = false;
                return;
            }
            TouchBoxActive = false;
            Vector3 from = _touchBoxStart;
            Vector3 to = cancel ? _touchBoxStart : screen;
            _touchBoxCurrent = to;
            BoxSelectArmed = false;
            if (cancel) return;
            float w = Mathf.Abs(to.x - from.x);
            float h = Mathf.Abs(to.y - from.y);
            if (w < 6f && h < 6f) return;
            ApplyDrag(from, to);
        }

        /// <summary>清空当前选择（触摸命令卡"取消选择" / 点空地）。</summary>
        public void ClearSelection()
        {
            _selected.Clear();
            _selSet.Clear();
            SelectedBuildingId = -1;
        }

        /// <summary>选中所有己方农民；idleOnly 只选待命的（手机上来不及一个个点）。</summary>
        public void SelectPeasants(bool idleOnly)
        {
            if (World == null) return;
            _selected.Clear();
            _selSet.Clear();
            SelectedBuildingId = -1;
            for (int i = 0; i < World.Units.Count; i++)
            {
                var u = World.Units[i];
                if (!u.Alive || u.Team != Team.Player || u.Type != UnitType.Peasant) continue;
                if (idleOnly && u.State != UnitState.Idle) continue;
                Add(u.Id);
            }
        }

        // ---------------- 触摸点选/下令（Android） ----------------

        /// <summary>
        /// 单指点地图：自己的单位/建筑 = 选中；已有选中时点敌人/资源/空地 = 下令。
        /// 手机没有右键，所以"点自己单位"和"点心"的优先级必须分清：
        ///   农民已选中 + 点自家农田/未完工建筑 = 采集/继续施工（和桌面右键一致）。
        /// </summary>
        public void TouchTap(Vector3 screen)
        {
            if (Cam == null || World == null) return;
            Vector3 p;
            if (!TryGroundPoint(screen, out p)) return;

            Entity target = PickEntity(p, true);
            var b = target as Building;
            if (b != null && b.Team == Team.Player)
            {
                bool peasantTask = !Locked && CountSelectedPeasants() > 0
                                   && (!b.Complete || b.Type == BuildingType.Farm);
                if (peasantTask)
                {
                    if (!b.Complete) World.CommandResumeBuild(_selected, b.Id);
                    else World.CommandGather(_selected, b.Id);
                    return;
                }
                SelectedBuildingId = b.Id;
                _selected.Clear();
                _selSet.Clear();
                return;
            }

            var u = target as Unit;
            if (u != null && u.Team == Team.Player)
            {
                SelectedBuildingId = -1;
                _selected.Clear();
                _selSet.Clear();
                Add(u.Id);
                return;
            }

            if (_selected.Count == 0)
            {
                SelectedBuildingId = -1;
                return;
            }
            if (Locked) return;

            var node = target as ResNode;
            if (node != null)
            {
                World.CommandGather(_selected, node.Id);
                return;
            }
            if (target != null && target.Team != Team.Player)
            {
                World.CommandAttack(_selected, target.Id);
                return;
            }
            World.CommandMove(_selected, p.x, p.z);
        }

        private int CountSelectedPeasants()
        {
            int n = 0;
            for (int i = 0; i < _selected.Count; i++)
            {
                var u = World.GetEntity(_selected[i]) as Unit;
                if (u != null && u.Alive && u.Type == UnitType.Peasant) n++;
            }
            return n;
        }

        /// <summary>放置模式下抬手：在手指位置放建筑（不按 Shift 连放，手机一次一个）。</summary>
        public void TouchPlace(Vector3 screen)
        {
            if (Locked) { _placing = false; return; }
            if (!_placing) return;
            TryPlace(screen);
        }

        // ---------------- 快捷选中 ----------------

        /// <summary>选中所有己方作战单位（不含农民）。</summary>
        public void SelectAllMilitary()
        {
            SelectMilitary(false);
        }

        /// <summary>选中当前屏幕内能看到的己方作战单位。</summary>
        public void SelectMilitaryOnScreen()
        {
            SelectMilitary(true);
        }

        private void SelectMilitary(bool onScreenOnly)
        {
            if (World == null) return;

            _selected.Clear();
            _selSet.Clear();
            SelectedBuildingId = -1;

            for (int i = 0; i < World.Units.Count; i++)
            {
                var u = World.Units[i];
                if (!u.Alive || u.Team != Team.Player || !u.IsMilitary) continue;
                if (onScreenOnly && !IsOnScreen(u.X, u.Z)) continue;
                _selected.Add(u.Id);
                _selSet.Add(u.Id);
            }
        }

        private bool IsOnScreen(float x, float z)
        {
            if (Cam == null) return false;
            Vector3 sp = Cam.WorldToScreenPoint(new Vector3(x, 0f, z));
            return sp.z > 0f
                   && sp.x >= 0f && sp.x <= Screen.width
                   && sp.y >= 0f && sp.y <= Screen.height;
        }

        private void Update()
        {
            if (Cam == null || World == null) return;
            if (DeviceInput.IsTouch)
            {
                // 触摸模式：点选/下令由 TouchController 调 TouchTap/TouchPlace；
                // 这里只保留 Esc（Android 返回键）取消放置，绝不走鼠标/键盘路径。
                HoverEntity = null;
                _dragging = false;
                if (BattleBootstrap.InputLocked)
                {
                    if (TouchBoxActive) { TouchBoxActive = false; BoxSelectArmed = false; }
                    return;
                }
                if (Input.GetKeyDown(KeyBindings.Get(GameAction.Cancel)))
                {
                    _placing = false;
                    if (TouchBoxActive || BoxSelectArmed) { TouchBoxActive = false; BoxSelectArmed = false; }
                }
                return;
            }

            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            UpdateHover(overUi);
            if (BattleBootstrap.InputLocked)
            {
                _dragging = false;
                return;
            }

            if (Input.GetKeyDown(KeyBindings.Get(GameAction.Cancel))) { _placing = false; }

            for (int i = 0; i < 9; i++)
            {
                if (!Input.GetKeyDown(KeyCode.Alpha1 + i)) continue;
                bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if (ctrl) SaveGroup(i);
                else RecallGroup(i);
            }

            if (Input.GetMouseButtonDown(0) && !overUi)
            {
                _dragStart = Input.mousePosition;
                _dragging = true;
            }

            if (Input.GetMouseButtonUp(0) && _dragging)
            {
                _dragging = false;
                if (_placing) { TryPlace(Input.mousePosition); }
                else ApplyDrag(_dragStart, Input.mousePosition);
            }

            if (Input.GetMouseButtonDown(1) && !overUi)
            {
                if (_placing) { _placing = false; return; }
                IssueCommand();
            }
        }

        // ---------------- 选择 ----------------

        /// <summary>以约 12 Hz 更新悬停对象；UI 上不探测，避免标签从按钮缝里透出来。</summary>
        private void UpdateHover(bool overUi)
        {
            if (overUi)
            {
                HoverEntity = null;
                return;
            }
            if (Time.unscaledTime < _hoverNext) return;
            _hoverNext = Time.unscaledTime + 0.08f;
            Vector3 p;
            if (!TryGroundPoint(Input.mousePosition, out p))
            {
                HoverEntity = null;
                return;
            }
            HoverEntity = PickEntity(p, true);
        }

        private void ApplyDrag(Vector3 from, Vector3 to)
        {
            SelectedBuildingId = -1;
            bool additive = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!additive) { _selected.Clear(); _selSet.Clear(); }

            float w = Mathf.Abs(to.x - from.x);
            float h = Mathf.Abs(to.y - from.y);

            if (w < 6f && h < 6f)
            {
                Vector3 p;
                if (!TryGroundPoint(to, out p)) return;

                // 先看是不是点了自己的建筑 → 进入建筑面板
                var hit = PickEntity(p);
                var b = hit as Building;
                if (b != null && b.Team == Team.Player)
                {
                    SelectedBuildingId = b.Id;
                    _selected.Clear();
                    _selSet.Clear();
                    return;
                }

                SelectedBuildingId = -1;

                int bestId = -1;
                float bestDist = 1.5f;
                for (int i = 0; i < World.Units.Count; i++)
                {
                    var u = World.Units[i];
                    if (!u.Alive || u.Team != Team.Player) continue;
                    float d = Vector2.Distance(new Vector2(u.X, u.Z), new Vector2(p.x, p.z));
                    if (d < bestDist) { bestDist = d; bestId = u.Id; }
                }
                if (bestId >= 0) Add(bestId);
                return;
            }

            Rect rect = Rect.MinMaxRect(
                Mathf.Min(from.x, to.x), Mathf.Min(from.y, to.y),
                Mathf.Max(from.x, to.x), Mathf.Max(from.y, to.y));

            for (int i = 0; i < World.Units.Count; i++)
            {
                var u = World.Units[i];
                if (!u.Alive || u.Team != Team.Player) continue;
                Vector3 sp = Cam.WorldToScreenPoint(new Vector3(u.X, 0.9f, u.Z));
                if (sp.z < 0f) continue;
                if (rect.Contains(new Vector2(sp.x, sp.y))) Add(u.Id);
            }
        }

        private void Add(int id)
        {
            if (_selSet.Add(id)) _selected.Add(id);
        }

        // ---------------- 指令 ----------------

        private void IssueCommand()
        {
            if (Locked) return;   // 回放时不接受指令（世界还在动，但那是录像在动）
            if (_selected.Count == 0) return;
            Vector3 p;
            if (!TryGroundPoint(Input.mousePosition, out p)) return;

            Entity target = PickEntity(p);

            var node = target as ResNode;
            if (node != null)
            {
                World.CommandGather(_selected, node.Id);
                return;
            }

            // 点自己的农场 = 派农民去打工（以前农场只能被动产粮，派人也去不了）
            var farm = target as Building;
            if (farm != null && farm.Team == Team.Player && farm.Type == BuildingType.Farm)
            {
                World.CommandGather(_selected, farm.Id);
                return;
            }

            // 点自己没盖完的建筑 = 派农民继续施工（否则右键只会变成"走过去"）
            var ownBuilding = target as Building;
            if (ownBuilding != null && ownBuilding.Team == Team.Player && !ownBuilding.Complete)
            {
                if (World.CommandResumeBuild(_selected, ownBuilding.Id)) return;
            }

            if (target != null && target.Team != Team.Player)
            {
                World.CommandAttack(_selected, target.Id);
                return;
            }

            World.CommandMove(_selected, p.x, p.z);
        }

        // ---------------- 编队（Ctrl+数字 记录，数字 调出） ----------------

        private readonly List<int>[] _groups = new List<int>[9];

        private void SaveGroup(int index)
        {
            if (_groups[index] == null) _groups[index] = new List<int>(64);
            _groups[index].Clear();
            for (int i = 0; i < _selected.Count; i++) _groups[index].Add(_selected[i]);
        }

        private void RecallGroup(int index)
        {
            var g = _groups[index];
            if (g == null || g.Count == 0) return;

            _selected.Clear();
            _selSet.Clear();

            for (int i = 0; i < g.Count; i++)
            {
                var u = World.GetEntity(g[i]) as Unit;
                if (u == null || !u.Alive || u.Team != Team.Player) continue;
                Add(u.Id);
            }
        }

        private Entity PickEntity(Vector3 world, bool includeAllUnits = false)
        {
            Entity best = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < World.Nodes.Count; i++)
            {
                var n = World.Nodes[i];
                if (!n.Alive) continue;
                float d = Vector2.Distance(new Vector2(n.X, n.Z), new Vector2(world.x, world.z)) - n.Radius;
                if (d < 0.8f && d < bestScore) { bestScore = d; best = n; }
            }

            for (int i = 0; i < World.Buildings.Count; i++)
            {
                var b = World.Buildings[i];
                if (!b.Alive) continue;
                float d = Vector2.Distance(new Vector2(b.X, b.Z), new Vector2(world.x, world.z)) - b.Radius;
                if (d < 0.8f && d < bestScore) { bestScore = d; best = b; }
            }

            for (int i = 0; i < World.Units.Count; i++)
            {
                var u = World.Units[i];
                // 队友也不能当成攻击目标（2v2/3v3）
                if (!u.Alive || (!includeAllUnits && World.IsAlly(Team.Player, u.Team))) continue;
                float d = Vector2.Distance(new Vector2(u.X, u.Z), new Vector2(world.x, world.z)) - u.Radius;
                if (d < 0.6f && d < bestScore) { bestScore = d; best = u; }
            }

            return best;
        }

        /// <summary>
        /// 放置模式下，鼠标当前指向的格子和"能不能放"。
        /// 预览高亮用这个，和真正落地用的是同一个 CanPlaceBuilding，不会出现"显示绿但点不动"。
        /// </summary>
        public bool TryGetPlacePreview(out BuildingType type, out int gx, out int gy, out bool valid)
        {
            type = _placeType;
            gx = 0;
            gy = 0;
            valid = false;

            if (!_placing || World == null || Cam == null) return false;

            Vector3 p;
            Vector3 pointer = DeviceInput.IsTouch
                ? (_hasTouchPointer ? _touchPointer : new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f))
                : Input.mousePosition;
            if (!TryGroundPoint(pointer, out p)) return false;

            World.Map.WorldToCell(p.x, p.z, out gx, out gy);
            valid = CanPlacePlayer(_placeType, gx, gy);
            return true;
        }

        /// <summary>玩家的放置合法性：在原有地图/花费判断外，不允许把建筑压在资源点上（AI 自己的选址逻辑不经过这里）。</summary>
        private bool CanPlacePlayer(BuildingType type, int gx, int gy)
        {
            if (World == null) return false;
            if (!World.CanPlaceBuilding(Team.Player, type, gx, gy)) return false;
            return !World.FootprintHasAliveNode(gx, gy, BuildingFootprint.Cells(type));
        }

        /// <summary>把当前选中的 id 拷出去（小地图右键下令用）。</summary>
        public void CopySelected(List<int> into)
        {
            if (into == null) return;
            into.Clear();
            for (int i = 0; i < _selected.Count; i++) into.Add(_selected[i]);
        }

        /// <summary>统计当前选中的各类单位数量（下标 = (int)UnitType）。</summary>
        public void CountSelectedUnits(int[] counts)
        {
            if (counts == null) return;
            for (int i = 0; i < counts.Length; i++) counts[i] = 0;

            for (int i = 0; i < _selected.Count; i++)
            {
                var u = World.GetEntity(_selected[i]) as Unit;
                if (u == null || !u.Alive) continue;
                int k = (int)u.Type;
                if (k >= 0 && k < counts.Length) counts[k]++;
            }
        }

        private void TryPlace(Vector3 screen)
        {
            if (Locked) { _placing = false; return; }
            Vector3 p;
            if (!TryGroundPoint(screen, out p)) { _placing = false; return; }

            int gx, gy;
            World.Map.WorldToCell(p.x, p.z, out gx, out gy);
            if (!CanPlacePlayer(_placeType, gx, gy)) return;

            int peasantId = -1;
            {
                // 2026-12-12 玩家反馈："没有空闲农民的时候，也应该找一个最近的农民吧？"
                // 老实现是"先看选中列表里的第一个农民，否则拿全场列表里第一个" ——
                // 后者按 id 顺序，等于随机，经常派一个地图对面的人跑过来。
                //
                // 现在的优先级（同档内比到工地的直线距离）：
                //   0 选中的农民         —— 玩家明确的意图最优先
                //   1 闲置农民           —— "自动过来修"就该找闲着的人
                //   2 其他农民           —— 都在干活时，抽离工地最近的那个
                float best = float.MaxValue;
                for (int i = 0; i < World.Units.Count; i++)
                {
                    var u = World.Units[i];
                    if (u == null || !u.Alive || u.Team != Team.Player || u.Type != UnitType.Peasant) continue;

                    int tier;
                    if (_selected.Contains(u.Id)) tier = 0;
                    else if (u.State == UnitState.Idle) tier = 1;
                    else tier = 2;

                    float dx = u.X - p.x;
                    float dz = u.Z - p.z;
                    float score = tier * 10000f + dx * dx + dz * dz;
                    if (score >= best) continue;
                    best = score;
                    peasantId = u.Id;
                }
            }

            if (peasantId >= 0) World.CommandBuild(peasantId, _placeType, gx, gy);

            // 2026-12-14 玩家："希望可以连续建造"。
            // 和 AoE4 一样：按住 Shift 再点地面 = 继续留在放置模式（可以连着排一片）；
            // 2026-12-20 玩家反馈：不按 Shift 也能连放是错的；所有建筑（包括城墙）
            // 不按 Shift 都只放一个，连放必须按住 Shift。
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!shift) _placing = false;
        }

        private bool TryGroundPoint(Vector3 screenPos, out Vector3 world)
        {
            world = Vector3.zero;
            Ray ray = Cam.ScreenPointToRay(screenPos);
            float enter;
            if (!_ground.Raycast(ray, out enter)) return false;
            world = ray.GetPoint(enter);
            return true;
        }

        private void OnGUI()
        {
            if (TouchBoxActive)
            {
                DrawSelectBox(_touchBoxStart, _touchBoxCurrent);
            }
            else if (_dragging)
            {
                DrawSelectBox(_dragStart, Input.mousePosition);
            }

            // 放置模式的提示文字由 HudUI 用 UGUI 画，这里只留框选矩形

        }

        private void DrawSelectBox(Vector3 from, Vector3 to)
        {
            if (Mathf.Abs(to.x - from.x) < 6f && Mathf.Abs(to.y - from.y) < 6f) return;
            float x = Mathf.Min(from.x, to.x);
            float y = Screen.height - Mathf.Max(from.y, to.y);
            float w = Mathf.Abs(to.x - from.x);
            float h = Mathf.Abs(to.y - from.y);

            var old = GUI.color;
            GUI.color = UiTheme.WorldSelectFill;
            GUI.DrawTexture(new Rect(x, y, w, h), _white);
            GUI.color = UiTheme.WorldSelectLine;
            GUI.DrawTexture(new Rect(x, y, w, 1f), _white);
            GUI.DrawTexture(new Rect(x, y + h - 1f, w, 1f), _white);
            GUI.DrawTexture(new Rect(x, y, 1f, h), _white);
            GUI.DrawTexture(new Rect(x + w - 1f, y, 1f, h), _white);
            GUI.color = old;
        }
    }
}
