using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 正交斜俯视相机（RTS 默认视角）。
    ///
    /// 关键点：相机的状态是**地面上的注视点**，不是相机坐标。
    /// 每帧由注视点 + 俯角 + 高度反推出相机位置，所以放大缩小平移时
    /// 画面中心永远落在你想看的地方，不会像直接挪相机那样越放越歪。
    ///
    /// 操作：WASD/方向键 平移，滚轮 缩放，中键拖动 抓地平移，Home 回正。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraRig : MonoBehaviour
    {
        [Header("视角")]
        [Tooltip("俯角。45 太平（看得远但看不出高低），65 太正（像看地图）。55~60 是 RTS 的常用区间。")]
        public float pitch = 58f;
        public float height = 62f;

        [Header("缩放")]
        public float minZoom = 9f;
        public float maxZoom = 44f;
        public float defaultZoom = 16f;
        public float zoomSpeed = 16f;

        [Header("平移")]
        [Tooltip("缩放为 defaultZoom 时的平移速度（世界单位/秒）。")]
        public float panSpeed = 58f;
        public float mapHalfExtent = 48f;

        private Camera _cam;
        private Vector3 _focus;
        private float _zoom;
        private bool _ready;

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            _cam.orthographic = true;
            _cam.nearClipPlane = -200f;   // 正交投影允许负近裁面：视野边缘的单位不会被切掉
            _cam.farClipPlane = 400f;
            _zoom = defaultZoom;
        }

        private void LateUpdate()
        {
            if (_cam == null) return;
            if (!_ready) { SyncTransform(); _ready = true; }

            float h = 0f, v = 0f;
            if (KeyBindings.IsHeld(GameAction.PanLeft) || Input.GetKey(KeyCode.LeftArrow)) h -= 1f;
            if (KeyBindings.IsHeld(GameAction.PanRight) || Input.GetKey(KeyCode.RightArrow)) h += 1f;
            if (KeyBindings.IsHeld(GameAction.PanDown) || Input.GetKey(KeyCode.DownArrow)) v -= 1f;
            if (KeyBindings.IsHeld(GameAction.PanUp) || Input.GetKey(KeyCode.UpArrow)) v += 1f;

            if (h != 0f || v != 0f)
            {
                // 视野越小走得越慢，近距离看兵的时候不会一按就飞出屏幕
                float scale = _zoom / defaultZoom;
                Vector3 move = new Vector3(h, 0f, v).normalized * panSpeed * scale * Time.unscaledDeltaTime;
                MoveFocus(move.x, move.z);
            }

            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                _zoom = Mathf.Clamp(_zoom - scroll * zoomSpeed, minZoom, maxZoom);
            }

            // 中键拖动 = 抓住地面拖动（专业 RTS 都有，比只靠 WASD 舒服）
            if (Input.GetMouseButton(2))
            {
                float k = _zoom * 2f / Mathf.Max(1f, Screen.height);
                MoveFocus(-Input.GetAxisRaw("Mouse X") * k * 12f, -Input.GetAxisRaw("Mouse Y") * k * 12f);
            }

            if (Input.GetKeyDown(KeyCode.Home)) { _focus = Vector3.zero; _zoom = defaultZoom; }

            SyncTransform();
        }

        private void MoveFocus(float dx, float dz)
        {
            _focus.x += dx;
            _focus.z += dz;
            ClampFocus();
        }

        /// <summary>
        /// 把注视点夹在地图内（允许露出视野的边界外）。
        /// 不做这个的话，镜头往角落一走就是半个屏幕的虚空，看着像游戏坏了。
        ///
        /// 纵向允许走得更远（0.45，横向仍是 0.7）：底部命令条会盖住画面下方 ~19%，
        /// 玩家要把地图最下面一条推到命令条上方才看得见 —— 夹得太紧就会"怎么拖都看不到"。
        /// </summary>
        private void ClampFocus()
        {
            float rad = pitch * Mathf.Deg2Rad;
            float viewHalfX = _zoom * Mathf.Max(1f, _cam.aspect);
            float viewHalfZ = _zoom / Mathf.Max(0.2f, Mathf.Sin(rad));

            float lx = Mathf.Max(0f, mapHalfExtent - viewHalfX * 0.70f);
            float lz = Mathf.Max(0f, mapHalfExtent - viewHalfZ * 0.45f);

            _focus.x = Mathf.Clamp(_focus.x, -lx, lx);
            _focus.z = Mathf.Clamp(_focus.z, -lz, lz);
        }

        private void SyncTransform()
        {
            ClampFocus();

            float rad = pitch * Mathf.Deg2Rad;
            float back = height / Mathf.Tan(rad);
            transform.rotation = Quaternion.Euler(pitch, 0f, 0f);
            transform.position = new Vector3(_focus.x, height, _focus.z - back);
            _cam.orthographicSize = _zoom;
        }

        /// <summary>对准某个世界坐标，并给定正交视野大小。</summary>
        public void FrameAt(float cx, float cz, float size)
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            _cam.orthographic = true;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            // 背景取接近地表的暗绿，地图边缘之外看起来像"世界尽头"而不是黑洞
            _cam.backgroundColor = new Color(0.10f, 0.12f, 0.10f);

            _focus = new Vector3(cx, 0f, cz);
            _zoom = Mathf.Clamp(size, minZoom, maxZoom);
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
            _ready = true;
            SyncTransform();
        }

        public float FocusX { get { return _focus.x; } }
        public float FocusZ { get { return _focus.z; } }
        public float Zoom { get { return _zoom; } }
    }
}
