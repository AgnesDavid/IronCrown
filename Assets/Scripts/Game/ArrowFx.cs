using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 箭矢表现：弓箭手和箭塔开火时，画一根细长直杆从射击点飞到落点。
    ///
    /// 这是**纯表现**：伤害在 Sim 里早就结算完了（`World.Damage`），
    /// 这里的箭只是让"谁在打谁"变得可见，所以它可以有飞行时间，也不会影响战斗结果或确定性。
    ///
    /// 实现刻意简单：对象池 + 每帧改矩阵，用 `Graphics.DrawMesh` 画一个压扁的方块，
    /// 和选中光环共用 `IronCrown/Overlay` 的 Solid 模式，不新增任何美术资源。
    /// </summary>
    public sealed class ArrowFx : MonoBehaviour
    {
        private const int Capacity = 128;
        private const float Speed = 26f;   // 米/秒。比真箭慢一点，不然一帧就飞完了看不见

        private struct Arrow
        {
            public bool Active;
            public Vector3 From;
            public Vector3 To;
            public float Elapsed;
            public float Duration;
            public Color Color;
        }

        private readonly Arrow[] _arrows = new Arrow[Capacity];
        private int _cursor;

        private Mesh _rod;
        private Material _mat;
        private MaterialPropertyBlock _block;
        private Camera _cam;
        private bool _ready;

        private static readonly Color PlayerArrow = new Color(0.95f, 0.90f, 0.72f, 0.98f);
        private static readonly Color EnemyArrow = new Color(1.00f, 0.78f, 0.66f, 0.98f);

        public void Init(Camera cam)
        {
            _cam = cam;
            _block = new MaterialPropertyBlock();

            // "杆子"用内置 Cube：缩放成细长条就是一根箭
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _rod = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);

            var shader = Shader.Find("IronCrown/Overlay");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogWarning("[IronCrown] 找不到 IronCrown/Overlay 着色器，箭矢效果关闭。");
                return;
            }

            _mat = new Material(shader) { name = "Overlay.Arrow" };
            _mat.SetFloat("_Solid", 1f);
            _ready = true;
        }

        /// <summary>消费本帧的射箭事件。</summary>
        public void Consume(World world)
        {
            if (!_ready || world == null) return;

            for (int i = 0; i < world.Events.Count; i++)
            {
                var e = world.Events[i];
                if (e.Type != GameEventType.ArrowShot) continue;
                Spawn(e.FromX, e.FromZ, e.X, e.Z, e.Team);
            }
        }

        private void Spawn(float fx, float fz, float tx, float tz, Team team)
        {
            // 起点在腰高（弓手胸口），落点在目标身体中部：看起来才像"射过去"而不是贴着地滑
            var from = new Vector3(fx, 1.15f, fz);
            var to = new Vector3(tx, 0.95f, tz);

            float dist = Vector3.Distance(from, to);
            if (dist < 0.2f) return;

            int slot = _cursor;
            _cursor = (_cursor + 1) % Capacity;

            _arrows[slot] = new Arrow
            {
                Active = true,
                From = from,
                To = to,
                Elapsed = 0f,
                Duration = Mathf.Max(0.08f, dist / Speed),
                Color = team == Team.Player ? PlayerArrow : EnemyArrow,
            };
        }

        private void Update()
        {
            if (!_ready || _cam == null) return;

            float dt = Time.deltaTime;

            for (int i = 0; i < Capacity; i++)
            {
                var a = _arrows[i];
                if (!a.Active) continue;

                a.Elapsed += dt;
                if (a.Elapsed >= a.Duration) { a.Active = false; _arrows[i] = a; continue; }

                _arrows[i] = a;

                float t = a.Elapsed / a.Duration;
                Vector3 pos = Vector3.Lerp(a.From, a.To, t);
                Vector3 dir = a.To - a.From;

                // 稍微往下垂一点：飞到最后会落到目标身上，纯直线的观感太"激光"
                pos.y -= Mathf.Sin(t * Mathf.PI) * 0.25f;

                var rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
                var scale = new Vector3(0.055f, 0.055f, 0.55f);

                _block.SetVector("_Color", a.Color);
                RenderStats.AddMesh();
                Graphics.DrawMesh(_rod, Matrix4x4.TRS(pos, rot, scale), _mat, 0, _cam, 0, _block);
            }
        }
    }
}
