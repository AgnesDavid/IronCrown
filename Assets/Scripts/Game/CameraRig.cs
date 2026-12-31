using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 正交斜俯视相机（RTS 默认视角）。
    ///
    /// 关键点：相机的状态是**地面上的注视点**（focus）+ 偏航 + 俯角 + 缩放，
    /// 每帧由它们反推出相机位置。所以平移、缩放、旋转时画面中心永远落在你想看的地方，
    /// 不会像"直接挪相机"那样越放越歪、转一圈中心就漂走了。
    ///
    /// 操作（2026-12-11 按玩家要求做成可调视角）：
    ///   WASD / 方向键   平移（按住 Shift 两倍速）
    ///   滚轮             缩放到**鼠标光标**（滚轮上 = 拉近）
    ///   中键拖动         抓地平移
    ///   Q / E            左右转 22.5°
    ///   PageUp / PageDown 俯角 40°~66°
    ///   Home             回正（朝向 / 俯角 / 缩放一起复位）
    ///
    /// 三个坑（都是 RTS 镜头的经典错误，这里刻意避开）：
    ///   1. 旋转后平移方向必须跟着转，否则"按 W 往左上走"；
    ///   2. 缩放到光标要**先把光标下的地面点算出来，再按缩放比例缩放 focus 到它的向量**，
    ///      顺序反了会在贴边时抖动；
    ///   3. 输入框有焦点时（自定义参数面板里打字）不能响应 WASD，否则边打字边推镜头。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraRig : MonoBehaviour
    {
        [Header("视角")]
        [Tooltip("俯角。45 太平（看得远但看不出高低），65 太正（像看地图）。55~60 是 RTS 的常用区间。")]
        public float pitch = 58f;
        public float minPitch = 40f;
        public float maxPitch = 66f;
        public float height = 62f;

        [Header("旋转")]
        [Tooltip("Q / E 一次转多少度。")]
        public float rotateStep = 22.5f;
        [Tooltip("旋转的缓动时间（秒）。太小会一顿一顿的，太大像在打滑。")]
        public float rotateSmooth = 0.14f;

        [Header("缩放")]
        public float minZoom = 5f;
        [Tooltip("最远能拉到多远（正交 half-size）。会随地图尺寸放大，见 maxZoomMapFactor。")]
        public float maxZoom = 44f;
        public float defaultZoom = 16f;
        [Tooltip("最远缩放 = max(maxZoom, 地图半边长 × 这个比例)。192 的图上能拉到 ≈82，比 96 图远一倍。")]
        public float maxZoomMapFactor = 0.85f;
        [Tooltip("滚轮一格的缩放倍率。1.12 ≈ 滚 13 格走完全程（0 A.D. 是 5 格，偏快）。")]
        public float zoomStep = 1.12f;

        [Header("平移")]
        [Tooltip("缩放为 defaultZoom 时的平移速度（世界单位/秒）。")]
        public float panSpeed = 58f;
        public float mapHalfExtent = 48f;

        private Camera _cam;
        private Vector3 _focus;
        private float _zoom;
        private float _yaw;
        private float _yawTarget;
        private bool _ready;

        /// <summary>当前偏航（度）。0 = 正北朝上；旋转只动它，和平移/缩放互不干扰。</summary>
        public float Yaw { get { return _yaw; } }
        /// <summary>旋转目标（自检用）；按钮/双指旋转改的是它，LateUpdate 再缓动过去。</summary>
        public float YawTarget { get { return _yawTarget; } }

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            _cam.orthographic = true;
            _cam.nearClipPlane = -200f;   // 正交投影允许负近裁面：视野边缘的单位不会被切掉
            _cam.farClipPlane = 400f;
            _zoom = defaultZoom;
            _yawTarget = _yaw;
        }

        private void LateUpdate()
        {
            if (_cam == null) return;
            if (!_ready) { SyncTransform(); _ready = true; }

            if (BattleBootstrap.InputLocked)
            {
                SmoothRotate();
                SyncTransform();
                return;
            }

            bool typing = TypingInField();

            if (!typing)
            {
                HandleRotate();
                HandlePan();
                // 2026-12-22：鼠标在 UI 上滚动时不要缩放地图。
                // 兵营列表/回放列表/设置面板都需要滚轮；以前滚列表会连带把镜头拉远/拉近。
                if (!PointerOverUi()) HandleZoom();
                HandleTilt();
            }

            // 旋转的缓动每帧都跑（打字时也要把上一帧的旋转走完）
            SmoothRotate();

            if (KeyBindings.IsDown(GameAction.ResetView) || Input.GetKeyDown(KeyCode.Home))
            {
                _focus = Vector3.zero;
                _zoom = defaultZoom;
                _yaw = _yawTarget = 0f;
                pitch = 58f;
            }

            SyncTransform();
        }

        // ---------------- 输入 ----------------

        private void HandleRotate()
        {
            if (KeyBindings.IsDown(GameAction.RotateLeft)) _yawTarget -= rotateStep;
            if (KeyBindings.IsDown(GameAction.RotateRight)) _yawTarget += rotateStep;
        }

        private void SmoothRotate()
        {
            if (Mathf.Abs(Mathf.DeltaAngle(_yaw, _yawTarget)) < 0.01f)
            {
                _yaw = _yawTarget;
                return;
            }

            // 与帧率无关的指数缓动：1 - exp(-dt/tau)。
            // 别用 "lerp(yaw, target, 0.2f)" —— 144 Hz 下会比 60 Hz 快一倍多。
            float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(0.01f, rotateSmooth));
            _yaw = Mathf.LerpAngle(_yaw, _yawTarget, k);
        }

        private void HandlePan()
        {
            float h = 0f, v = 0f;
            if (KeyBindings.IsHeld(GameAction.PanLeft) || Input.GetKey(KeyCode.LeftArrow)) h -= 1f;
            if (KeyBindings.IsHeld(GameAction.PanRight) || Input.GetKey(KeyCode.RightArrow)) h += 1f;
            if (KeyBindings.IsHeld(GameAction.PanDown) || Input.GetKey(KeyCode.DownArrow)) v -= 1f;
            if (KeyBindings.IsHeld(GameAction.PanUp) || Input.GetKey(KeyCode.UpArrow)) v += 1f;

            if (h != 0f || v != 0f)
            {
                // 视野越小走得越慢，近距离看兵的时候不会一按就飞出屏幕
                float scale = _zoom / defaultZoom;
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) scale *= 2f;

                Vector3 dir = Quaternion.Euler(0f, _yaw, 0f) * new Vector3(h, 0f, v).normalized;
                Vector3 move = dir * panSpeed * scale * Time.unscaledDeltaTime;
                MoveFocus(move.x, move.z);
            }

            // 中键拖动 = 抓住地面拖动（专业 RTS 都有，比只靠 WASD 舒服）
            if (Input.GetMouseButton(2))
            {
                float k = _zoom * 2f / Mathf.Max(1f, Screen.height);
                Vector2 d = new Vector2(-Input.GetAxisRaw("Mouse X"), -Input.GetAxisRaw("Mouse Y")) * k * 12f;
                // 拖动方向也要跟着视角转：转了 90° 之后"往右拖"仍然应该是往右
                Vector3 dm = Quaternion.Euler(0f, _yaw, 0f) * new Vector3(d.x, 0f, d.y);
                MoveFocus(dm.x, dm.z);
            }
        }

        /// <summary>当前允许的最远缩放：大地图能拉得更远（2026-12-11 玩家要求"放大倍数再大一点"）。</summary>
        private float MaxZoom
        {
            get { return Mathf.Max(maxZoom, mapHalfExtent * maxZoomMapFactor); }
        }

        private void HandleZoom()
        {
            float scroll = Input.mouseScrollDelta.y;

            // 键盘缩放（PageUp / PageDown，可改键）：按住连续缩放
            float keyStep = 0f;
            if (KeyBindings.IsHeld(GameAction.ZoomIn)) keyStep -= 1f;
            if (KeyBindings.IsHeld(GameAction.ZoomOut)) keyStep += 1f;

            float old = _zoom;
            float next = old;

            if (Mathf.Abs(scroll) > 0.01f)
                next = Mathf.Clamp(old / Mathf.Pow(zoomStep, Mathf.Sign(scroll)), minZoom, MaxZoom);
            else if (keyStep != 0f)
                next = Mathf.Clamp(old * (1f + keyStep * 1.2f * Time.unscaledDeltaTime), minZoom, MaxZoom);

            if (Mathf.Abs(next - old) < 0.0001f) return;

            // 缩放到光标：先把光标下的地面点算出来，再按比例缩放 focus 到它的向量，
            // 这样那个点在屏幕上**一格都不动**。顺序反了（先 clamp 再缩放）贴边时会抖。
            Vector3 ground;
            if (TryGroundPoint(Input.mousePosition, out ground))
            {
                float k = next / Mathf.Max(0.0001f, old);
                _focus.x = ground.x + (_focus.x - ground.x) * k;
                _focus.z = ground.z + (_focus.z - ground.z) * k;
            }

            _zoom = next;
            ClampFocus();
        }

        private void HandleTilt()
        {
            float tilt = 0f;
            if (KeyBindings.IsHeld(GameAction.TiltUp)) tilt += 1f;
            if (KeyBindings.IsHeld(GameAction.TiltDown)) tilt -= 1f;
            if (tilt == 0f) return;

            pitch = Mathf.Clamp(pitch + tilt * 26f * Time.unscaledDeltaTime, minPitch, maxPitch);
            ClampFocus();
        }

        /// <summary>光标下的地面点（y = 0 平面）。正交相机同样适用。</summary>
        private bool TryGroundPoint(Vector3 screen, out Vector3 hit)
        {
            hit = Vector3.zero;
            var ray = _cam.ScreenPointToRay(screen);
            float denom = ray.direction.y;
            if (Mathf.Abs(denom) < 0.0001f) return false;

            float t = -ray.origin.y / denom;
            if (t <= 0f) return false;

            hit = ray.origin + ray.direction * t;
            return true;
        }

        /// <summary>参数面板里正在打字时，WASD 属于输入框，不应该推镜头。</summary>
        private static bool TypingInField()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return false;
            var go = es.currentSelectedGameObject;
            if (go == null) return false;

            var field = go.GetComponent<TMPro.TMP_InputField>();
            return field != null && field.isFocused;
        }

        private static bool PointerOverUi()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            return es != null && es.IsPointerOverGameObject();
        }

        private void MoveFocus(float dx, float dz)
        {
            _focus.x += dx;
            _focus.z += dz;
            ClampFocus();
        }

        // ---------------- 触摸（Android） ----------------

        /// <summary>
        /// 单指/双指拖动平移：屏幕像素位移 → 地面位移。
        /// 手往右拖，地图跟着往右走（焦点往左移），和桌面中键抓地平移是同一个方向；
        /// 纵向要除以 sin(俯角)：斜俯视时 1 像素屏幕位移对应的地面距离更长。
        /// </summary>
        public void ApplyTouchPan(Vector2 screenDelta)
        {
            if (_cam == null) return;
            if (BattleBootstrap.InputLocked) return;

            float wpp = _zoom * 2f / Mathf.Max(1f, Screen.height);
            float sinPitch = Mathf.Max(0.2f, Mathf.Sin(pitch * Mathf.Deg2Rad));
            Vector3 right = Quaternion.Euler(0f, _yaw, 0f) * Vector3.right;
            Vector3 fwd = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            Vector3 d = right * (-screenDelta.x * wpp) + fwd * (-screenDelta.y * wpp / sinPitch);
            MoveFocus(d.x, d.z);
        }

        /// <summary>
        /// 双指捏合缩放：factor = 上一帧两指距离 / 当前两指距离。
        /// factor &lt; 1（张开手指）= 拉近。缩放中心锁在屏幕上的两指中点，
        /// 和鼠标滚轮缩放到光标用同一套数学。
        /// </summary>
        public void ApplyTouchZoom(Vector2 screenCenter, float factor)
        {
            if (_cam == null) return;
            if (BattleBootstrap.InputLocked) return;
            if (float.IsNaN(factor) || factor <= 0f) return;

            float old = _zoom;
            float next = Mathf.Clamp(old * factor, minZoom, MaxZoom);
            if (Mathf.Abs(next - old) < 0.0001f) return;

            Vector3 ground;
            if (TryGroundPoint(screenCenter, out ground))
            {
                float k = next / Mathf.Max(0.0001f, old);
                _focus.x = ground.x + (_focus.x - ground.x) * k;
                _focus.z = ground.z + (_focus.z - ground.z) * k;
            }
            _zoom = next;
            ClampFocus();
        }

        /// <summary>
        /// 触摸旋转：按钮一次转 rotateStep，双指旋转手势按角度差连续累加。
        /// 只改目标角，LateUpdate 里的 SmoothRotate 负责缓动。
        /// </summary>
        public void ApplyTouchYaw(float deltaDegrees)
        {
            // 批处理自检/编辑模式不一定跑过 Awake，这里补一次取相机；真机 Awake 已取到。
            if (_cam == null) _cam = GetComponent<Camera>();
            if (_cam == null || BattleBootstrap.InputLocked) return;
            if (float.IsNaN(deltaDegrees) || float.IsInfinity(deltaDegrees)) return;
            _yawTarget += deltaDegrees;
        }

        /// <summary>触摸俯仰：按钮每次 8°；pitch 越大越接近正俯视（minPitch 40 ~ maxPitch 66）。</summary>
        public void ApplyTouchTilt(float deltaDegrees)
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            if (_cam == null || BattleBootstrap.InputLocked) return;
            if (float.IsNaN(deltaDegrees) || float.IsInfinity(deltaDegrees)) return;
            pitch = Mathf.Clamp(pitch + deltaDegrees, minPitch, maxPitch);
            ClampFocus();
        }

        /// <summary>
        /// 把注视点夹在地图内（允许露出视野的边界外）。
        /// 不做这个的话，镜头往角落一走就是半个屏幕的虚空，看着像游戏坏了。
        ///
        /// 纵向允许走得更远（0.45，横向仍是 0.7）：底部命令条会盖住画面下方 ~19%，
        /// 玩家要把地图最下面一条推到命令条上方才看得见 —— 夹得太紧就会"怎么拖都看不到"。
        ///
        /// 转起来之后可视区域是个**斜矩形**，所以按 yaw 把两个半轴投影到世界 X/Z 上再夹，
        /// 否则转 45° 之后四个角会出现"还能再拖一点"的空隙。
        /// </summary>
        private void ClampFocus()
        {
            float rad = Mathf.Max(10f, pitch) * Mathf.Deg2Rad;
            float halfW = _zoom * Mathf.Max(1f, _cam.aspect);
            float halfD = _zoom / Mathf.Max(0.2f, Mathf.Sin(rad));

            float c = Mathf.Abs(Mathf.Cos(_yaw * Mathf.Deg2Rad));
            float s = Mathf.Abs(Mathf.Sin(_yaw * Mathf.Deg2Rad));
            float viewHalfX = c * halfW + s * halfD;
            float viewHalfZ = s * halfW + c * halfD;

            float lx = Mathf.Max(0f, mapHalfExtent - viewHalfX * 0.70f);
            float lz = Mathf.Max(0f, mapHalfExtent - viewHalfZ * 0.45f);

            _focus.x = Mathf.Clamp(_focus.x, -lx, lx);
            _focus.z = Mathf.Clamp(_focus.z, -lz, lz);
        }

        private void SyncTransform()
        {
            ClampFocus();

            float rad = Mathf.Max(10f, pitch) * Mathf.Deg2Rad;
            float dist = height / Mathf.Max(0.2f, Mathf.Sin(rad));

            // 绕焦点做球面轨道：旋转时屏幕中心的世界点天然不动
            var rot = Quaternion.Euler(pitch, _yaw, 0f);
            transform.rotation = rot;
            transform.position = _focus + rot * Vector3.back * dist;
            _cam.orthographicSize = _zoom;
        }

        /// <summary>对准某个世界坐标，并给定正交视野大小（朝向不动，玩家自己转过去的角度要留着）。</summary>
        public void FrameAt(float cx, float cz, float size)
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            _cam.orthographic = true;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            // 背景取接近地表的暗绿，地图边缘之外看起来像"世界尽头"而不是黑洞
            _cam.backgroundColor = new Color(0.10f, 0.12f, 0.10f);

            _focus = new Vector3(cx, 0f, cz);
            _zoom = Mathf.Clamp(size, minZoom, MaxZoom);
            _ready = true;
            SyncTransform();
        }

        /// <summary>把整张地图塞进画面。</summary>
        public void Frame(float mapSize)
        {
            FrameAt(0f, 0f, mapSize * 0.30f);
        }

        /// <summary>
        /// 把**整张地图**装进画面（地图编辑器专用）。
        /// 和 Frame 的区别：不受 maxZoom 限制 —— 编辑地形/找资源点必须一眼看见全图，
        /// 而 maxZoom 是给对战用的"最远能拉到多远"。按竖向（Z 被俯角压缩）和横向各算一次，取大的那个。
        /// </summary>
        public void FrameWhole(float mapSize)
        {
            if (_cam == null) _cam = GetComponent<Camera>();

            float aspect = Mathf.Max(0.5f, _cam.aspect);
            float rad = Mathf.Max(10f, pitch) * Mathf.Deg2Rad;
            float needH = mapSize * 0.5f * Mathf.Sin(rad);   // 俯视时 Z 方向被压缩，需要的视野反而更小
            float needW = mapSize * 0.5f / aspect;

            _cam.orthographic = true;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.10f, 0.12f, 0.10f);

            _focus = Vector3.zero;
            _zoom = Mathf.Max(needH, needW) * 1.10f;
            // 编辑器里必须"上 = 北"，否则摆地图会分不清方向
            _yaw = _yawTarget = 0f;
            _ready = true;
            SyncTransform();
        }

        public float FocusX { get { return _focus.x; } }
        public float FocusZ { get { return _focus.z; } }
        public float Zoom { get { return _zoom; } }
    }
}
