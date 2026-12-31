using System.Collections.Generic;
using IronCrown.Sim;
using UnityEngine;
using UnityEngine.UI;

// UnityEngine 里也有一个 Terrain（地形组件），会和 IronCrown.Sim.Terrain（地表类型）重名
using Terrain = IronCrown.Sim.Terrain;

namespace IronCrown.Game
{
    /// <summary>
    /// 小地图：一张和地图同分辨率的纹理，0.1 秒重画一次；上面再叠一个"当前视野框"。
    ///
    /// 交互：
    ///   左键点/拖动  → 移动镜头
    ///   右键点       → 给当前选中的单位下达移动命令
    /// 两种操作都被小地图的 RaycastTarget 挡住，不会漏到世界里去。
    /// </summary>
    public sealed class Minimap : MonoBehaviour
    {
        private const float RefreshInterval = 0.1f;
        /// <summary>触摸小地图基准边长（0.320/0.321 的 200 单位）；按界面大小补偿后物理尺寸不变。</summary>
        public const float TouchBaseSize = 200f;

        /// <summary>触摸小地图外框（含 12 单位边）在当前界面大小下的尺寸；HUD 镜头按钮按它往下让。</summary>
        public static float TouchFrameSizeForUiScale(float uiScale)
        {
            return TouchBaseSize * 1.2f / Mathf.Max(0.8f, uiScale) + 12f;
        }

        private World _world;
        private CameraRig _rig;
        private SelectionSystem _selection;

        /// <summary>回放时锁住"右键派兵"，小地图只当导航用。</summary>
        public bool Locked;

        private GameObject _frameGo;
        /// <summary>标签避让用：小地图外框会盖住右下角的头顶标签。</summary>
        public RectTransform FrameRect { get { return _frameGo != null ? _frameGo.GetComponent<RectTransform>() : null; } }
        private Image _frameImg;
        private RawImage _view;
        private RectTransform _rect;
        private RectTransform _frameRt;
        private float _baseSize;
        private float _appliedFrameSize = -1f;
        private RectTransform _northGo;
        private Texture2D _tex;
        private Color32[] _pixels;
        private Color32[] _terrainBase;
        private World _terrainBaseWorld;
        private bool _terrainBaseFog;
        private float _terrainNextAt;
        private float _timer;
        /// <summary>模拟暂停时小地图的兵力/建筑点不会变化，跳过全图重画；警报闪烁仍照常。</summary>
        public bool WorldPaused;

        // 视野框的四条边
        private readonly Image[] _border = new Image[4];

        private readonly List<int> _cmdIds = new List<int>(64);
        private int _navFinger = -1;

        // 2026-12-12 羊皮纸：框 = 深褐描边，警报时红；地图本体调成"旧地图"的暖色，不再是黑底彩点
        private static readonly Color FrameIdle = UiTheme.A(UiTheme.Edge, 0.95f);
        private static readonly Color FrameAlert = UiTheme.Bad;
        private static readonly Color PulseDark = UiTheme.Bad;
        private static readonly Color PulseLight = UiTheme.PaperLight;

        /// <summary>警报脉冲的相位，让红框一闪一闪而不是死板地一直红。</summary>
        private float _alertPulse;

        private static readonly Color Grass = UiTheme.MapGrass;
        private static readonly Color Mountain = UiTheme.MapMountain;
        private static readonly Color Water = UiTheme.MapWater;
        private static readonly Color Forest = UiTheme.MapForest;
        private static readonly Color Marsh = UiTheme.MapMarsh;
        private static readonly Color Road = UiTheme.MapRoad;

        // 队伍色往纸色方向提亮一档：小地图是"旧地图上的兵棋"，太饱和会跳出来
        private static readonly Color UnitPlayer = Color.Lerp(UiTheme.TeamPlayer, Color.white, 0.35f);
        private static readonly Color UnitAlly = Color.Lerp(UiTheme.TeamAlly, Color.white, 0.40f);
        private static readonly Color UnitEnemy = Color.Lerp(UiTheme.TeamFoe, Color.white, 0.30f);
        private static readonly Color UnitEnemy2 = Color.Lerp(UiTheme.TeamFoe2, Color.white, 0.30f);
        private static readonly Color BuildingPlayer = UiTheme.TeamPlayer;
        private static readonly Color BuildingAlly = UiTheme.TeamAlly;
        private static readonly Color BuildingEnemy = UiTheme.TeamFoe;
        private static readonly Color BuildingEnemy2 = UiTheme.TeamFoe2;

        /// <summary>小地图颜色：自己 / 队友（2v2、3v3）/ 敌人，三档要能一眼分开。</summary>
        private Color SideColor(Team t, bool building)
        {
            if ((int)t == 0) return building ? BuildingPlayer : UnitPlayer;
            if (Friendly(t)) return building ? BuildingAlly : UnitAlly;
            if (_world != null && (int)t >= 0 && (int)t < Teams.MaxSlots
                && _world.Alliance[(int)t] == 2)
                return building ? BuildingEnemy2 : UnitEnemy2;
            return building ? BuildingEnemy : UnitEnemy;
        }

        public void Init(World world, CameraRig rig, SelectionSystem selection,
                         RectTransform parent, Vector2 anchoredPos, float size)
        {
            _world = world;
            _rig = rig;
            _selection = selection;

            var frame = new GameObject("MinimapFrame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(parent, false);
            _frameGo = frame;

            var frameRt = frame.GetComponent<RectTransform>();
            _frameRt = frameRt;
            _baseSize = size;
            // 触摸模式放左下角（右下角让给 5×3 命令卡）；桌面仍在右下角。
            frameRt.anchorMin = DeviceInput.IsTouch ? new Vector2(0f, 0f) : new Vector2(1f, 0f);
            frameRt.anchorMax = DeviceInput.IsTouch ? new Vector2(0f, 0f) : new Vector2(1f, 0f);
            frameRt.pivot = DeviceInput.IsTouch ? new Vector2(0f, 0f) : new Vector2(1f, 0f);
            frameRt.anchoredPosition = anchoredPos;
            frameRt.sizeDelta = new Vector2(size + 12f, size + 12f);

            // 最外层是一圈亮色描边，让小地图在草地上也能一眼看出边界
            var frameImg = frame.GetComponent<Image>();
            frameImg.color = FrameIdle;
            frameImg.raycastTarget = false;
            _frameImg = frameImg;

            var inner = new GameObject("MinimapInner", typeof(RectTransform), typeof(Image));
            inner.transform.SetParent(frame.transform, false);
            var innerRt = inner.GetComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(2f, 2f);
            innerRt.offsetMax = new Vector2(-2f, -2f);
            var innerImg = inner.GetComponent<Image>();
            innerImg.color = UiTheme.Darken(UiTheme.PaperDeep, 0.52f);   // 未探明的地方是"旧纸的暗褐"，不是黑洞
            innerImg.raycastTarget = false;

            var go = new GameObject("Minimap", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(inner.transform, false);
            _rect = go.GetComponent<RectTransform>();
            _rect.anchorMin = Vector2.zero;
            _rect.anchorMax = Vector2.one;
            _rect.offsetMin = new Vector2(4f, 4f);
            _rect.offsetMax = new Vector2(-4f, -4f);
            var inputImg = go.GetComponent<Image>();
            inputImg.color = Color.clear;
            inputImg.raycastTarget = true;   // 透明输入层，挡住世界点击

            var viewGo = new GameObject("MinimapTexture", typeof(RectTransform), typeof(RawImage));
            viewGo.transform.SetParent(go.transform, false);
            var viewRt = viewGo.GetComponent<RectTransform>();
            viewRt.anchorMin = Vector2.zero;
            viewRt.anchorMax = Vector2.one;
            viewRt.offsetMin = Vector2.zero;
            viewRt.offsetMax = Vector2.zero;
            _view = viewGo.GetComponent<RawImage>();
            _view.raycastTarget = false;
            _view.color = Color.white;

            BuildNorthArrow(inner.transform);

            BuildBorder();

            RebuildTexture();
        }

        /// <summary>世界北的指针：地图随镜头旋转时，指针沿北方向绕边缘转，不再用“北”字。</summary>
        private void BuildNorthArrow(Transform parent)
        {
            var go = new GameObject("MinimapNorth", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            _northGo = go.GetComponent<RectTransform>();
            _northGo.anchorMin = new Vector2(0.5f, 0.5f);
            _northGo.anchorMax = new Vector2(0.5f, 0.5f);
            _northGo.pivot = new Vector2(0.5f, 0.5f);
            _northGo.sizeDelta = new Vector2(18f, 24f);
            var img = go.GetComponent<Image>();
            img.sprite = UiIcons.NorthArrow;
            img.color = UiTheme.PaperLight;
            img.raycastTarget = false;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = UiTheme.A(UiTheme.Ink, 0.85f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);
        }

        public void Bind(World world)
        {
            if (_world == world) return;
            _world = world;
            RebuildTexture();
        }

        public void SetVisible(bool visible)
        {
            if (_frameGo != null && _frameGo.activeSelf != visible) _frameGo.SetActive(visible);
        }

        private void BuildBorder()
        {
            for (int i = 0; i < _border.Length; i++)
            {
                var go = new GameObject("ViewEdge" + i, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(_rect, false);

                var rt = go.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.zero;
                rt.pivot = Vector2.zero;

                var img = go.GetComponent<Image>();
                img.color = UiTheme.A(UiTheme.PaperLight, 0.82f);
                img.raycastTarget = false;
                _border[i] = img;
            }
        }

        private void RebuildTexture()
        {
            if (_world == null) return;

            int size = _world.Map.Size;
            if (_tex != null && _tex.width == size) return;

            _tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _tex.filterMode = FilterMode.Bilinear;
            _tex.wrapMode = TextureWrapMode.Clamp;
            _tex.name = "IronCrown.Minimap";
            _pixels = new Color32[size * size];
            _terrainBase = new Color32[size * size];
            _terrainBaseWorld = null;
            _terrainNextAt = 0f;
            _view.texture = _tex;

            Redraw();
        }

        private void Update()
        {
            long perf = PerfAudit.Start();
            UpdateBody();
            PerfAudit.Add(PerfAudit.Minimap, perf);
        }

        private void UpdateBody()
        {
            if (_world == null || _tex == null) return;

            // 0.322：触摸小地图按界面大小反向补偿（120% 时保持 0.320 的 200 单位）。
            // 玩家把界面大小调到 80% 时，单位和字会整体变小；小地图若固定 200 会只剩 2/3 物理大小，
            // 正好对应"0.321 小地图太小"的反馈。这里让它的物理尺寸不随界面大小变化。
            if (DeviceInput.IsTouch && _frameRt != null)
            {
                float want = _baseSize * 1.2f / Mathf.Max(0.8f, GameSettings.UiScale);
                if (!Mathf.Approximately(want, _appliedFrameSize))
                {
                    _appliedFrameSize = want;
                    _frameRt.sizeDelta = new Vector2(want + 12f, want + 12f);
                }
            }

            long perfAlert = PerfAudit.Start();
            bool alerting = UpdateAlertGlow();
            PerfAudit.Add(PerfAudit.MinimapAlert, perfAlert);

            _timer -= Time.unscaledDeltaTime;
            if (_timer <= 0f)
            {
                // 有警报时提高重画频率，红圈才会真的"闪"起来
                _timer = alerting ? 0.05f : RefreshInterval;
                if (!WorldPaused || alerting)
                {
                    long perfRedraw = PerfAudit.Start();
                    Redraw();
                    PerfAudit.Add(PerfAudit.MinimapRedraw, perfRedraw);
                }
            }

            if (_view != null)
            {
                // 方形地图要跟着镜头 yaw 转，还要保住四个角：旋转时按包围盒缩放，
                // 让旋转后的整张方图始终塞进方框（0°时原尺寸，45°时约0.707）。
                // 玩家可在设置里关掉，回到固定北向的方图。
                float yaw = MapYawRadians();
                float fit = 1f / Mathf.Max(0.01f, Mathf.Abs(Mathf.Cos(yaw)) + Mathf.Abs(Mathf.Sin(yaw)));
                _view.rectTransform.localRotation = Quaternion.Euler(0f, 0f, yaw * Mathf.Rad2Deg);
                _view.rectTransform.localScale = new Vector3(fit, fit, 1f);
            }

            long perfView = PerfAudit.Start();
            UpdateViewFrame();
            PerfAudit.Add(PerfAudit.MinimapView, perfView);
            HandleMouse();
        }

        /// <summary>
        /// 小地图外框：平时是冷灰色，有己方建筑挨打时红灰呼吸闪烁。
        /// 小地图是玩家余光停留最多的地方，警报放这里最不容易漏。
        /// </summary>
        /// <summary>这个槽位是不是"我方这边"（玩家自己 + 2v2/3v3 的队友）。</summary>
        private bool Friendly(Team t)
        {
            return _world != null && _world.IsAlly(Team.Player, t);
        }

        private bool UpdateAlertGlow()
        {
            _alertPulse += Time.unscaledDeltaTime;

            bool alerting = false;
            float now = _world.Time;
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive || !Friendly(b.Team)) continue;
                if (now - b.LastHurtAt < AlertSystem.AlertWindow) { alerting = true; break; }
            }

            if (_frameImg != null)
            {
                float k = alerting ? 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(_alertPulse * 7f)) : 0f;
                var c = Color.Lerp(FrameIdle, FrameAlert, k);
                if (_frameImg.color != c) _frameImg.color = c;
            }

            return alerting;
        }

        /// <summary>
        /// 视野框：地图跟着镜头 yaw 转之后，视野矩形在屏幕坐标里仍然是轴对齐的；
        /// 只需要把焦点按 yaw 转到小地图坐标里，再按相机的半宽/半高画框。</summary>
        private void UpdateViewFrame()
        {
            if (_rig == null || _border[0] == null) return;

            var cam = _rig.GetComponent<Camera>();
            if (cam == null) return;

            float extent = _world.Map.Size * 0.5f;
            float halfW = _rig.Zoom * Mathf.Max(0.1f, cam.aspect);
            float halfZ = _rig.Zoom / Mathf.Max(0.2f, Mathf.Sin(_rig.pitch * Mathf.Deg2Rad));

            float fx = (_rig.FocusX + extent) / (extent * 2f) - 0.5f;
            float fz = (_rig.FocusZ + extent) / (extent * 2f) - 0.5f;
            float yaw = MapYawRadians();
            float cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw);
            float fit = 1f / Mathf.Max(0.01f, Mathf.Abs(cs) + Mathf.Abs(sn));
            float ux = (fx * cs - fz * sn) * fit + 0.5f;
            float uz = (fx * sn + fz * cs) * fit + 0.5f;
            float hx = halfW / (extent * 2f) * fit;
            float hz = halfZ / (extent * 2f) * fit;
            float x0 = ux - hx;
            float x1 = ux + hx;
            float z0 = uz - hz;
            float z1 = uz + hz;

            x0 = Mathf.Clamp01(x0); x1 = Mathf.Clamp01(x1);
            z0 = Mathf.Clamp01(z0); z1 = Mathf.Clamp01(z1);

            Rect r = _rect.rect;
            float w = r.width;
            float h = r.height;
            float px0 = x0 * w, px1 = x1 * w;
            float pz0 = z0 * h, pz1 = z1 * h;
            const float t = 1.6f;

            SetEdge(0, px0, pz0, Mathf.Max(t, px1 - px0), t);   // 下
            SetEdge(1, px0, pz1 - t, Mathf.Max(t, px1 - px0), t); // 上
            SetEdge(2, px0, pz0, t, Mathf.Max(t, pz1 - pz0));   // 左
            SetEdge(3, px1 - t, pz0, t, Mathf.Max(t, pz1 - pz0)); // 右

            if (_northGo != null)
            {
                float radius = Mathf.Max(6f, _rect.rect.width * 0.5f - 16f);
                _northGo.anchoredPosition = new Vector2(-sn, cs) * radius;
                _northGo.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-sn, cs) * Mathf.Rad2Deg);
            }
        }

        private void SetEdge(int index, float x, float y, float w, float h)
        {
            var rt = _border[index].rectTransform;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private float MapYawRadians()
        {
            if (!GameSettings.MinimapRotate || _rig == null) return 0f;
            return _rig.Yaw * Mathf.Deg2Rad;
        }

        private void HandleMouse()
        {
            if (DeviceInput.IsTouch)
            {
                HandleTouch();
                return;
            }

            if (!Input.GetMouseButton(0) && !Input.GetMouseButtonDown(1)) return;

            Vector2 screen = Input.mousePosition;
            if (!RectTransformUtility.RectangleContainsScreenPoint(_rect, screen, null)) return;

            if (Input.GetMouseButton(0))
            {
                NavigateFromScreen(screen);
                return;
            }

            // 右键：把选中的兵派过去
            if (_selection == null || _world == null) return;
            if (Locked) return;   // 回放时只许看、不许下令
            Vector2 world;
            if (!TryScreenToWorld(screen, out world)) return;
            _cmdIds.Clear();
            _selection.CopySelected(_cmdIds);
            if (_cmdIds.Count > 0) _world.CommandMove(_cmdIds, world.x, world.y);
        }

        /// <summary>Android：手指在小地图上按下/拖动 = 移动镜头（相当于桌面左键拖小地图）。</summary>
        private void HandleTouch()
        {
            if (_rect == null || _world == null) return;
            int n = Input.touchCount;
            for (int i = 0; i < n; i++)
            {
                Touch t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Began)
                {
                    if (_navFinger >= 0) continue;
                    if (!RectTransformUtility.RectangleContainsScreenPoint(_rect, t.position, null)) continue;
                    _navFinger = t.fingerId;
                }
                if (t.fingerId != _navFinger) continue;
                if (t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary)
                    NavigateFromScreen(t.position);
                else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                    _navFinger = -1;
            }
        }

        private void NavigateFromScreen(Vector2 screen)
        {
            Vector2 world;
            if (!TryScreenToWorld(screen, out world)) return;
            if (_rig != null) _rig.FrameAt(world.x, world.y, _rig.Zoom);
        }

        private bool TryScreenToWorld(Vector2 screen, out Vector2 world)
        {
            world = Vector2.zero;
            if (_world == null || _rect == null) return false;
            if (!RectTransformUtility.RectangleContainsScreenPoint(_rect, screen, null)) return false;

            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, screen, null, out local)) return false;

            Rect r = _rect.rect;
            float nx = Mathf.Clamp01((local.x - r.xMin) / Mathf.Max(1f, r.width));
            float ny = Mathf.Clamp01((local.y - r.yMin) / Mathf.Max(1f, r.height));

            float extent = _world.Map.Size * 0.5f;
            float yaw = MapYawRadians();
            float cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw);
            float fit = 1f / Mathf.Max(0.01f, Mathf.Abs(cs) + Mathf.Abs(sn));
            // 先反算旋转时的缩放，再逆旋转回世界 X/Z。
            float ddx = (nx - 0.5f) / fit, ddy = (ny - 0.5f) / fit;
            float wnx = ddx * cs + ddy * sn;
            float wnz = -ddx * sn + ddy * cs;
            if (Mathf.Abs(wnx) > 0.5f || Mathf.Abs(wnz) > 0.5f) return false;
            float wx = wnx * extent * 2f;
            float wz = wnz * extent * 2f;
            world = new Vector2(wx, wz);
            return true;
        }

        private void Redraw()
        {
            var map = _world.Map;
            int size = map.Size;
            int cells = size * size;
            if (_terrainBase == null || _terrainBase.Length != cells)
                _terrainBase = new Color32[cells];

            // 地形+迷雾底色是整个小地图最贵的部分（256 图 65k 格，10Hz 重算 = 每秒65万次），
            // 但地形/探索在短时间里变化很慢。这里按 0.5~1s 刷新底色，其余每次只做一次
            // 65k 的 Array.Copy，再叠建筑/单位/AI 点，外观几乎不变。
            bool refreshBase = _terrainBaseWorld != _world
                               || _terrainBaseFog != GameSettings.Fog
                               || Time.unscaledTime >= _terrainNextAt;
            if (refreshBase)
            {
                _terrainBaseWorld = _world;
                _terrainBaseFog = GameSettings.Fog;
                _terrainNextAt = Time.unscaledTime + (GameSettings.Fog ? 0.5f : 1f);
                for (int y = 0; y < size; y++)
                {
                    int row = y * size;
                    for (int x = 0; x < size; x++)
                    {
                        Color c = TerrainColor(map.GetTerrain(x, y));

                        // 迷雾关掉时小地图也要整张亮起来（以前只放开了单位，地形还是一片黑）
                        if (GameSettings.Fog)
                        {
                            if (!_world.ExploredCells[row + x]) c *= 0.12f;
                            else if (!_world.VisibleCells[row + x]) c *= 0.55f;
                        }

                        _terrainBase[row + x] = c;
                    }
                }
            }
            System.Array.Copy(_terrainBase, 0, _pixels, 0, cells);

            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive) continue;
                if (GameSettings.Fog && !Friendly(b.Team) && !_world.IsExplored(b.X, b.Z)) continue;
                StampBuilding(b, SideColor(b.Team, true));
            }

            // 挨打的己方建筑再套一圈闪红：横幅说"哪里出事"，小地图说"到底在哪"
            float now = _world.Time;
            Color alert = Color.Lerp(PulseDark, PulseLight, 0.5f + 0.5f * Mathf.Sin(_alertPulse * 6f));
            for (int i = 0; i < _world.Buildings.Count; i++)
            {
                var b = _world.Buildings[i];
                if (!b.Alive || !Friendly(b.Team)) continue;
                if (now - b.LastHurtAt >= AlertSystem.AlertWindow) continue;
                StampAlertRing(b, alert);
            }

            for (int i = 0; i < _world.Units.Count; i++)
            {
                var u = _world.Units[i];
                if (!u.Alive) continue;
                if (GameSettings.Fog && !Friendly(u.Team) && !_world.IsVisible(u.X, u.Z)) continue;

                int cx, cy;
                map.WorldToCell(u.X, u.Z, out cx, out cy);
                if (!InRange(cx, cy)) continue;
                // 迷雾关掉时"已探索"这道门槛也要放开，否则只显示走过的地方
                if (GameSettings.Fog && !_world.ExploredCells[cy * size + cx]) continue;

                _pixels[cy * size + cx] = SideColor(u.Team, false);
            }

            // 2026-12-23 G-3：小地图画出敌方关键建筑的最后已知位置（不依赖当前是否可见）。
            long perfIntel = PerfAudit.Start();
            for (int i = 0; i < _world.Ais.Count; i++)
            {
                var intel = _world.Ais[i];
                if (intel == null || intel.Team == Team.Player || Friendly(intel.Team)) continue;
                if (intel.IntelHasEnemyFarm)
                {
                    int cx, cy;
                    map.WorldToCell(intel.IntelEnemyFarmX, intel.IntelEnemyFarmZ, out cx, out cy);
                    Plot(cx, cy, UiTheme.TeamFoe2);
                }
                if (intel.IntelHasEnemyWarehouse)
                {
                    int cx, cy;
                    map.WorldToCell(intel.IntelEnemyWarehouseX, intel.IntelEnemyWarehouseZ, out cx, out cy);
                    Fill(cx, cy, 1, UiTheme.TeamFoe);
                }
                if (intel.IntelHasEnemyWatchtower)
                {
                    int cx, cy;
                    map.WorldToCell(intel.IntelEnemyWatchtowerX, intel.IntelEnemyWatchtowerZ, out cx, out cy);
                    Plot(cx - 1, cy, UiTheme.Gold);
                    Plot(cx + 1, cy, UiTheme.Gold);
                    Plot(cx, cy - 1, UiTheme.Gold);
                    Plot(cx, cy + 1, UiTheme.Gold);
                }
            }
            PerfAudit.Add(PerfAudit.MinimapIntel, perfIntel);

            _tex.SetPixels32(_pixels);
            _tex.Apply(false);
        }

        /// <summary>
        /// 建筑在极小地图上靠"形状"区分，而不是靠颜色深浅：
        /// 主城是实心方块、兵营是十字、房屋是点、农场是横杠、箭塔是空心框。
        /// </summary>
        private void StampBuilding(Building b, Color color)
        {
            int cx = b.CellX;
            int cy = b.CellZ;

            switch (b.Type)
            {
                case BuildingType.Castle:
                    Fill(cx, cy, 1, color);
                    break;
                case BuildingType.Barracks:
                    Plot(cx, cy, color);
                    Plot(cx - 1, cy, color); Plot(cx + 1, cy, color);
                    Plot(cx, cy - 1, color); Plot(cx, cy + 1, color);
                    break;
                case BuildingType.House:
                    Plot(cx, cy, color);
                    break;
                case BuildingType.Farm:
                    Plot(cx - 1, cy, color); Plot(cx, cy, color); Plot(cx + 1, cy, color);
                    break;
                case BuildingType.Tower:
                    Plot(cx - 1, cy - 1, color); Plot(cx + 1, cy - 1, color);
                    Plot(cx - 1, cy + 1, color); Plot(cx + 1, cy + 1, color);
                    break;
                default:
                    Plot(cx, cy, color);
                    break;
            }
        }

        /// <summary>在建筑外面画一圈空心框，比整块变色更能"跳"出来，也不会盖住建筑本身。</summary>
        private void StampAlertRing(Building b, Color color)
        {
            int r = Mathf.Clamp(b.Def.Size + 1, 2, 4);
            for (int i = -r; i <= r; i++)
            {
                Plot(b.CellX + i, b.CellZ - r, color);
                Plot(b.CellX + i, b.CellZ + r, color);
                Plot(b.CellX - r, b.CellZ + i, color);
                Plot(b.CellX + r, b.CellZ + i, color);
            }
        }

        private void Plot(int x, int y, Color color)        {
            if (!InRange(x, y)) return;
            _pixels[y * _world.Map.Size + x] = color;
        }

        private void Fill(int cx, int cy, int radius, Color color)
        {
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                    Plot(cx + dx, cy + dy, color);
        }

        private bool InRange(int x, int y)
        {
            int s = _world.Map.Size;
            return x >= 0 && y >= 0 && x < s && y < s;
        }

        private static Color TerrainColor(Terrain t)
        {
            switch (t)
            {
                case Terrain.Mountain: return Mountain;
                case Terrain.Water: return Water;
                case Terrain.Forest: return Forest;
                case Terrain.Marsh: return Marsh;
                case Terrain.Road: return Road;
                default: return Grass;
            }
        }
    }
}
