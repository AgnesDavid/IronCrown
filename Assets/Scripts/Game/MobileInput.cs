using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace IronCrown.Game
{
    /// <summary>
    /// 平台/输入模式开关。
    /// Android 上触摸是唯一输入：鼠标模拟必须关掉（否则旧的 GetMouseButton 逻辑会在手指抬起时
    /// 误触发框选/点击）；桌面（含编辑器）默认完全走原来的鼠标键盘路径。
    /// </summary>
    public static class DeviceInput
    {
        private static bool _forceTouch;

        /// <summary>编辑器自检/布局检查可以强制按触摸模式建界面（不受平台限制）。</summary>
        public static bool ForceTouch
        {
            get { return _forceTouch; }
            set { _forceTouch = value; }
        }

        public static bool IsTouch { get { return _forceTouch || Application.isMobilePlatform; } }
        public static bool IsAndroid { get { return Application.platform == RuntimePlatform.Android; } }
    }

    /// <summary>
    /// 触摸手势层（只负责"世界"上的触摸；UI 按钮仍由 EventSystem 处理）。
    ///
    /// 规则：
    ///   单指轻点          选择/下令（交给 SelectionSystem.TouchTap）
    ///   单指拖动          平移镜头（不框选，避免和拖镜头打架）
    ///   双指捏合          以两指中心缩放
    ///   双指拖动          平移镜头
    ///   放置模式          单指按住移动预览、抬手放置（不再触发镜头平移）
    ///
    /// 执行顺序 50：BattleBootstrap(-100) 先算好 InputLocked，EventSystem(0) 先处理 UI 触摸，
    /// 这样这里判断"是不是点到了 UI"时结果已经更新。
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class TouchController : MonoBehaviour
    {
        public CameraRig Rig;
        public SelectionSystem Selection;
        /// <summary>
        /// 地图编辑器打开时由 BattleBootstrap 置位：单指留给 MapEditor 绘制，
        /// 这里只保留双指平移/捏合，且不再触发点选/框选/下令。
        /// </summary>
        public bool EditorMode;

        private sealed class Tracked
        {
            public int Id;
            public Vector2 Start;
            public Vector2 Last;
            public Vector2 Prev;
            public bool Moved;
            public bool Multi;
            public bool IsPlace;
            public bool IsBox;
        }

        private readonly List<Tracked> _active = new List<Tracked>(4);
        private bool _pinchActive;
        private Vector2 _pinchCenter;
        private float _pinchDistance;
        private float _pinchAngle;
        private int _placeFinger = -1;
        private float _slopSq;

        private void OnEnable()
        {
            _active.Clear();
            _pinchActive = false;
            _placeFinger = -1;
        }

        private void Update()
        {
            if (!DeviceInput.IsTouch) return;
            if (Rig == null || Selection == null) return;

            if (_slopSq <= 0f)
            {
                float slop = Mathf.Max(12f, Screen.height * 0.018f);
                _slopSq = slop * slop;
            }

            int count = Input.touchCount;

            // ---- 新按下的手指：只收"从世界开始"且不在模态面板里的 ----
            for (int i = 0; i < count; i++)
            {
                Touch t = Input.GetTouch(i);
                if (t.phase != TouchPhase.Began) continue;
                if (BattleBootstrap.InputLocked) continue;
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(t.fingerId)) continue;

                bool placing = !EditorMode && Selection.IsPlacing;
                if (placing && _placeFinger >= 0) continue;   // 放置时只跟一根手指
                if (HasTracked(t.fingerId)) continue;
                if (!placing && (HasBoxTouch() || Selection.TouchBoxActive)) continue;

                var tr = new Tracked
                {
                    Id = t.fingerId,
                    Start = t.position,
                    Last = t.position,
                    Prev = t.position,
                };
                if (placing)
                {
                    tr.IsPlace = true;
                    _placeFinger = t.fingerId;
                    Selection.SetTouchPointer(t.position);
                }
                else if (!EditorMode && Selection.BoxSelectArmed)
                {
                    tr.IsBox = true;
                    Selection.TouchBoxBegin(t.position);
                }
                _active.Add(tr);
            }

            // ---- 移动 / 抬手 ----
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var tr = _active[i];
                Touch t;
                if (!TryGetTouch(tr.Id, out t))
                {
                    if (tr.IsPlace && _placeFinger == tr.Id) _placeFinger = -1;
                    _active.RemoveAt(i);
                    continue;
                }

                if (t.phase == TouchPhase.Began) continue;

                if (t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary)
                {
                    tr.Last = t.position;
                    if (tr.IsPlace)
                    {
                        Selection.SetTouchPointer(t.position);
                    }
                    else if (tr.IsBox)
                    {
                        if (!tr.Moved && (t.position - tr.Start).sqrMagnitude > _slopSq)
                            tr.Moved = true;
                        Selection.TouchBoxUpdate(t.position);
                    }
                    else if (!tr.Moved && (t.position - tr.Start).sqrMagnitude > _slopSq)
                    {
                        tr.Moved = true;
                    }
                    continue;
                }

                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                {
                    if (tr.IsPlace)
                    {
                        if (t.phase == TouchPhase.Ended)
                        {
                            Selection.SetTouchPointer(t.position);
                            Selection.TouchPlace(t.position);
                        }
                        if (_placeFinger == tr.Id) _placeFinger = -1;
                    }
                    else if (tr.IsBox)
                    {
                        if (t.phase == TouchPhase.Ended)
                        {
                            if (tr.Moved)
                            {
                                Selection.TouchBoxEnd(t.position, false);
                            }
                            else
                            {
                                Selection.TouchBoxEnd(t.position, true);
                                Selection.TouchTap(t.position);
                            }
                        }
                        else
                        {
                            Selection.TouchBoxEnd(t.position, true);
                        }
                    }
                    else if (!EditorMode && t.phase == TouchPhase.Ended && !tr.Multi && !tr.Moved)
                    {
                        Selection.TouchTap(t.position);
                    }
                    _active.RemoveAt(i);
                }
            }

            // ---- 镜头手势 ----
            bool placingNow = Selection.IsPlacing || _placeFinger >= 0;
            bool boxNow = Selection.TouchBoxActive || HasBoxTouch();
            int world = 0;
            for (int i = 0; i < _active.Count; i++)
                if (!_active[i].IsPlace && !_active[i].IsBox) world++;

            if (placingNow || boxNow || world == 0)
            {
                _pinchActive = false;
            }
            else if (world == 1)
            {
                _pinchActive = false;
                if (!EditorMode)
                {
                    for (int i = 0; i < _active.Count; i++)
                    {
                        var tr = _active[i];
                        if (tr.IsPlace || tr.IsBox) continue;
                        if (tr.Moved && !tr.Multi)
                        {
                            Vector2 d = tr.Last - tr.Prev;
                            if (d.sqrMagnitude > 0.0001f) Rig.ApplyTouchPan(d);
                        }
                    }
                }
            }
            else
            {
                // 双指：取前两根
                Tracked a = null, b = null;
                for (int i = 0; i < _active.Count; i++)
                {
                    var tr = _active[i];
                    if (tr.IsPlace || tr.IsBox) continue;
                    tr.Multi = true;
                    if (a == null) a = tr;
                    else if (b == null) b = tr;
                }
                if (a != null && b != null)
                {
                    Vector2 center = (a.Last + b.Last) * 0.5f;
                    float dist = Vector2.Distance(a.Last, b.Last);
                    float angle = Mathf.Atan2(b.Last.y - a.Last.y, b.Last.x - a.Last.x) * Mathf.Rad2Deg;
                    if (!_pinchActive)
                    {
                        _pinchActive = true;
                        _pinchCenter = center;
                        _pinchDistance = Mathf.Max(1f, dist);
                        _pinchAngle = angle;
                    }
                    else
                    {
                        if (dist > 1f && _pinchDistance > 1f)
                            Rig.ApplyTouchZoom(center, _pinchDistance / dist);
                        Vector2 pan = center - _pinchCenter;
                        if (pan.sqrMagnitude > 0.0001f) Rig.ApplyTouchPan(pan);
                        // 双指旋转：两指连线的角度变化 → 偏航。小抖动（<0.25°/帧）不转，避免捏合时画面自己歪。
                        float twist = Mathf.DeltaAngle(_pinchAngle, angle);
                        if (Mathf.Abs(twist) >= 0.25f)
                        {
                            Rig.ApplyTouchYaw(twist);
                            _pinchAngle = angle;
                        }
                        _pinchCenter = center;
                        _pinchDistance = Mathf.Max(1f, dist);
                    }
                }
            }

            // 记录上一帧位置（离开 UI 的手指不在这里，不会误触发镜头）
            for (int i = 0; i < _active.Count; i++) _active[i].Prev = _active[i].Last;
        }

        private bool HasTracked(int id)
        {
            for (int i = 0; i < _active.Count; i++) if (_active[i].Id == id) return true;
            return false;
        }

        private bool HasBoxTouch()
        {
            for (int i = 0; i < _active.Count; i++) if (_active[i].IsBox) return true;
            return false;
        }

        private static bool TryGetTouch(int id, out Touch touch)
        {
            int n = Input.touchCount;
            for (int i = 0; i < n; i++)
            {
                Touch t = Input.GetTouch(i);
                if (t.fingerId == id) { touch = t; return true; }
            }
            touch = default(Touch);
            return false;
        }
    }
}
