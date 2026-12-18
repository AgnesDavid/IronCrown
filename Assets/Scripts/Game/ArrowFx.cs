using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 箭矢表现：弓箭手和箭塔开火时，画一根带箭头、带拖尾的箭从射击点飞到落点，命中时炸一下。
    ///
    /// 这是**纯表现**：伤害在 Sim 里早就结算完了（`World.Damage`），
    /// 这里的箭只是让"谁在打谁"变得可见，所以它可以有飞行时间，也不会影响战斗结果或确定性。
    ///
    /// 2026-12-12 玩家反馈"射箭不够明显"，这一版做了四件事：
    ///   1. 箭杆加粗到原来的近两倍，并**加了一个更亮的箭头**（尖头才看得出方向）；
    ///   2. 加了一段逐渐变淡的**拖尾**，高速移动时不再像一根突然出现的牙签；
    ///   3. 飞行速度 26 → 30 m/s，落点更干脆（"频率快一点"的观感主要来自这里）；
    ///   4. 命中点炸一个小金色火花（0.14 秒），远处交战时也能看出"打中了"。
    /// 仍然是对象池 + `Graphics.DrawMesh`，不新增任何美术资源。
    /// </summary>
    public sealed class ArrowFx : MonoBehaviour
    {
        private const int Capacity = 128;
        private const int FlashCapacity = 64;
        private const float Speed = 30f;            // 米/秒
        private const float ShaftLen = 0.62f;       // 箭杆长度
        private const float ShaftThick = 0.085f;    // 箭杆粗细（原 0.055）
        private const float HeadSize = 0.19f;       // 箭头（比杆粗，指向目标）
        private const float TrailLen = 1.15f;       // 拖尾长度
        private const float TowerSpeed = 34f;
        private const float TowerShaftLen = 0.82f;
        private const float TowerShaftThick = 0.11f;
        private const float TowerHeadSize = 0.26f;
        private const float TowerTrailLen = 1.65f;
        private const float FlashTime = 0.14f;

        private struct Arrow
        {
            public bool Active;
            public Vector3 From;
            public Vector3 To;
            public float Elapsed;
            public float Duration;
            public Color Color;
            public Color TrailColor;
            public Color HeadColor;
            public float ShaftLen;
            public float ShaftThick;
            public float HeadSize;
            public float TrailLen;
        }

        private struct Flash
        {
            public bool Active;
            public Vector3 Pos;
            public float Elapsed;
            public Color Color;
            public float Life;
            public float Size0;
            public float Size1;
        }

        private readonly Arrow[] _arrows = new Arrow[Capacity];
        private readonly Flash[] _flashes = new Flash[FlashCapacity];
        private int _cursor;
        private int _flashCursor;

        private Mesh _rod;
        private Mesh _arrowShaft;
        private Mesh _arrowHead;
        private Material _mat;
        private MaterialPropertyBlock _block;
        private Camera _cam;
        private World _world;
        private bool _ready;

        // 敌方用偏橙的红，我方用偏金的白 —— 在绿色草地上都够亮
        private static readonly Color PlayerArrow = new Color(1.00f, 0.95f, 0.74f, 1.00f);
        private static readonly Color EnemyArrow = new Color(1.00f, 0.62f, 0.42f, 1.00f);
        private static readonly Color AllyArrow = new Color(0.60f, 1.00f, 0.86f, 1.00f);
        private static readonly Color Enemy2Arrow = new Color(0.82f, 0.64f, 1.00f, 1.00f);

        public void Init(Camera cam)
        {
            _cam = cam;
            _block = new MaterialPropertyBlock();

            // "杆子"用内置 Cube：缩放成细长条就是一根箭
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _rod = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            _arrowShaft = BuildPrismMesh(6);
            _arrowHead = BuildArrowHeadMesh();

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
            _world = world;

            for (int i = 0; i < world.Events.Count; i++)
            {
                var e = world.Events[i];
                if (e.Type != GameEventType.ArrowShot) continue;
                Spawn(e.FromX, e.FromZ, e.X, e.Z, e.Team, e.Kind, e.Level);
            }
        }

        private void Spawn(float fx, float fz, float tx, float tz, Team team, int sourceKind, int sourceLevel)
        {
            // 起点在胸口（弓手放箭的高度），落点在目标身体中部：看起来才像"射过去"而不是贴地滑。
            // 高度跟着兵的身高走（0.64 / 0.53 就是 1.8 m 时的 1.15 / 0.95），单位改大以后箭不会贴地。
            float chest = HdUnits.TargetHeight * 0.64f;
            float body = HdUnits.TargetHeight * 0.53f;
            float shaftLen = ShaftLen;
            float shaftThick = ShaftThick;
            float headSize = HeadSize;
            float trailLen = TrailLen;
            float speed = Speed;
            bool tower = sourceKind == (int)BuildingType.Tower;
            if (tower)
            {
                // 箭塔从塔顶射，不是从地面/胸口射。低模档的塔高 3.8 m，高清档用 6/7/8 m。
                float towerH = BattleBootstrap.BuildingVisualHeight(BuildingType.Tower);
                if (BuildingStyle.FromMenu(GameSettings.BuildStyle) == BuildingStyle.Hd)
                    towerH = HdBuildings.TowerTargetHeight[Mathf.Clamp(sourceLevel - 1, 0, 2)];
                chest = Mathf.Max(2f, towerH * 0.82f);
                shaftLen = TowerShaftLen;
                shaftThick = TowerShaftThick;
                headSize = TowerHeadSize;
                trailLen = TowerTrailLen;
                speed = TowerSpeed;
            }
            var from = new Vector3(fx, chest, fz);
            var to = new Vector3(tx, body, tz);

            float dist = Vector3.Distance(from, to);
            if (dist < 0.2f) return;

            int slot = _cursor;
            _cursor = (_cursor + 1) % Capacity;

            var c = EnemyArrow;
            if (team == Team.Player) c = PlayerArrow;
            else if (_world != null && (int)team >= 0 && (int)team < Teams.MaxSlots)
            {
                int side = _world.Alliance[(int)team];
                c = side == 0 ? AllyArrow : (side == 1 ? EnemyArrow : Enemy2Arrow);
            }
            _arrows[slot] = new Arrow
            {
                Active = true,
                From = from,
                To = to,
                Elapsed = 0f,
                Duration = Mathf.Max(0.07f, dist / speed),
                Color = c,
                TrailColor = new Color(c.r, c.g, c.b, 0.30f),
                HeadColor = new Color(1f, 1f, 0.96f, 1f),
                ShaftLen = shaftLen,
                ShaftThick = shaftThick,
                HeadSize = headSize,
                TrailLen = trailLen,
            };
            AddFlash(from, new Color(1f, 0.93f, 0.68f, 1f),
                tower ? 0.09f : 0.06f, tower ? 0.32f : 0.14f, tower ? 0.85f : 0.34f);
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
                if (a.Elapsed >= a.Duration)
                {
                    a.Active = false;
                    _arrows[i] = a;
                    AddFlash(a.To, new Color(1f, 0.92f, 0.62f, 1f));
                    continue;
                }

                _arrows[i] = a;

                float t = a.Elapsed / a.Duration;
                Vector3 pos = Vector3.Lerp(a.From, a.To, t);
                Vector3 dir = a.To - a.From;

                // 稍微往下垂一点：飞到最后会落到目标身上，纯直线的观感太"激光"
                pos.y -= Mathf.Sin(t * Mathf.PI) * 0.25f;

                Vector3 n = dir.normalized;
                var rot = Quaternion.LookRotation(n, Vector3.up);

                // 箭杆
                Draw(_arrowShaft, Matrix4x4.TRS(pos, rot,
                    new Vector3(a.ShaftThick, a.ShaftThick, a.ShaftLen)), a.Color);

                // 箭头（尖头，让方向一眼可见）
                Draw(_arrowHead, Matrix4x4.TRS(pos + n * (a.ShaftLen * 0.5f + a.HeadSize * 0.35f), rot,
                    new Vector3(a.HeadSize, a.HeadSize, a.HeadSize * 1.55f)), a.HeadColor);

                // 拖尾：钉在箭尾、逐渐变淡变细
                Vector3 trailPos = pos - n * (a.TrailLen * 0.5f + a.ShaftLen * 0.35f);
                Draw(_arrowShaft, Matrix4x4.TRS(trailPos, rot,
                    new Vector3(a.ShaftThick * 0.55f, a.ShaftThick * 0.55f, a.TrailLen)), a.TrailColor);
            }

            UpdateFlashes(dt);
        }

        private void AddFlash(Vector3 pos, Color c)
        {
            AddFlash(pos, c, FlashTime, 0.22f, 0.62f);
        }

        private void AddFlash(Vector3 pos, Color c, float life, float size0, float size1)
        {
            int slot = _flashCursor;
            _flashCursor = (_flashCursor + 1) % FlashCapacity;
            _flashes[slot] = new Flash
            {
                Active = true,
                Pos = pos,
                Elapsed = 0f,
                Color = c,
                Life = life,
                Size0 = size0,
                Size1 = size1,
            };
        }

        private void UpdateFlashes(float dt)
        {
            for (int i = 0; i < FlashCapacity; i++)
            {
                var f = _flashes[i];
                if (!f.Active) continue;

                f.Elapsed += dt;
                if (f.Elapsed >= f.Life) { f.Active = false; _flashes[i] = f; continue; }
                _flashes[i] = f;

                float t = f.Elapsed / f.Life;
                float size = Mathf.Lerp(f.Size0, f.Size1, t);
                var c = f.Color;
                c.a = (1f - t) * 0.95f;
                var rot = Quaternion.Euler(0f, 45f * t, 0f);
                // 一个扁的金色十字：两个薄片交叉，任何角度看都有反光
                Draw(_rod, Matrix4x4.TRS(f.Pos, rot, new Vector3(size, 0.03f, size * 0.35f)), c);
                Draw(_rod, Matrix4x4.TRS(f.Pos, rot * Quaternion.Euler(0f, 90f, 0f),
                    new Vector3(size * 0.35f, 0.03f, size)), c);
            }
        }

        private void Draw(Mesh mesh, Matrix4x4 trs, Color color)
        {
            _block.SetVector("_Color", color);
            RenderStats.AddMesh();
            Graphics.DrawMesh(mesh, trs, _mat, 0, _cam, 0, _block);
        }

        /// <summary>
        /// 六边形箭杆（沿 Z 轴 1 单位长、直径 1），和现在的代码立方体相比
        /// 不会在拉长时显出一块块方块。材质是 Overlay、Cull Off，不依赖法线。
        /// </summary>
        private static Mesh BuildPrismMesh(int sides)
        {
            var verts = new Vector3[sides * 2];
            var normals = new Vector3[sides * 2];
            var tris = new int[sides * 6];
            for (int i = 0; i < sides; i++)
            {
                float a = (float)i / sides * Mathf.PI * 2f;
                float cx = Mathf.Cos(a) * 0.5f;
                float cy = Mathf.Sin(a) * 0.5f;
                verts[i] = new Vector3(cx, cy, -0.5f);
                verts[i + sides] = new Vector3(cx, cy, 0.5f);
                normals[i] = normals[i + sides] = new Vector3(cx, cy, 0f).normalized;
            }

            int t = 0;
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                tris[t++] = i;
                tris[t++] = i + sides;
                tris[t++] = j;
                tris[t++] = j;
                tris[t++] = i + sides;
                tris[t++] = j + sides;
            }

            var mesh = new Mesh { name = "ArrowPrism" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>四棱锥箭头（尖端 +Z），比立方体更像一支箭。</summary>
        private static Mesh BuildArrowHeadMesh()
        {
            const int sides = 4;
            var verts = new Vector3[sides + 1];
            var normals = new Vector3[sides + 1];
            var tris = new int[sides * 3];
            verts[sides] = new Vector3(0f, 0f, 0.5f);
            normals[sides] = Vector3.forward;
            for (int i = 0; i < sides; i++)
            {
                float a = (float)i / sides * Mathf.PI * 2f;
                float cx = Mathf.Cos(a) * 0.5f;
                float cy = Mathf.Sin(a) * 0.5f;
                verts[i] = new Vector3(cx, cy, -0.5f);
                normals[i] = new Vector3(cx, cy, 0.35f).normalized;
            }
            int t = 0;
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                tris[t++] = i;
                tris[t++] = sides;
                tris[t++] = j;
            }
            var mesh = new Mesh { name = "ArrowHead" };
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
            if (_arrowShaft != null) Destroy(_arrowShaft);
            if (_arrowHead != null) Destroy(_arrowHead);
        }
    }
}
