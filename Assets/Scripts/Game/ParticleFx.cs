using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 粒子特效：一个复用的 ParticleSystem，按 GameEvent 在世界位置爆发一簇粒子。
    /// 用代码构建，不依赖 prefab，但仍走引擎的粒子模块（重力、生命周期、着色）。
    /// </summary>
    public sealed class ParticleFx : MonoBehaviour
    {
        private ParticleSystem _ps;
        private Material _mat;
        private Texture2D _softDot;
        private bool _ready;

        public void Init()
        {
            var go = new GameObject("FX");
            go.transform.SetParent(transform, false);

            _ps = go.AddComponent<ParticleSystem>();

            var main = _ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 0.5f;
            main.startSpeed = 0.9f;
            main.startSize = 0.14f;
            main.gravityModifier = 0.05f;
            main.maxParticles = 1200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = _ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            var shape = _ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.28f;

            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            if (shader != null && renderer != null)
            {
                _softDot = MakeSoftDot();
                _mat = new Material(shader);
                if (_softDot != null) _mat.mainTexture = _softDot;
                renderer.material = _mat;
               renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _ready = true;
        }

        public void Consume(World world)
        {
            if (!_ready) return;

            for (int i = 0; i < world.Events.Count; i++)
            {
                var e = world.Events[i];
                var pos = new Vector3(e.X, 0.9f, e.Z);
                switch (e.Type)
                {
                    case GameEventType.Attack:
                        // 中性灰尘/火星，不再用高饱和红黄蓝方块；攻击频率高，只留一颗。
                        Burst(pos, new Color(0.95f, 0.90f, 0.78f, 0.55f), 1);
                        break;
                    case GameEventType.UnitDied:
                        Burst(pos, new Color(0.55f, 0.50f, 0.42f, 0.55f), 6);
                        break;
                    case GameEventType.UnitTrained:
                        Burst(pos, new Color(0.80f, 0.78f, 0.65f, 0.35f), 4);
                        break;
                    case GameEventType.BuildingDone:
                        Burst(pos, new Color(0.80f, 0.75f, 0.60f, 0.35f), 8);
                        break;
                    case GameEventType.BuildingDestroyed:
                        Burst(pos, new Color(0.45f, 0.42f, 0.38f, 0.65f), 26);
                        break;
                }
            }
        }

        private void Burst(Vector3 pos, Color color, int count)
        {
            var main = _ps.main;
            main.startColor = color;
            _ps.transform.position = pos;
            _ps.Emit(count);
        }

        /// <summary>
        /// 默认 Sprites/Default 没有贴图时，ParticleSystem 画出来就是纯白方块；
        /// 生成一张柔边圆点，所有事件共用，既没有额外资源文件也不会各自泄漏。
        /// </summary>
        private static Texture2D MakeSoftDot()
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "FxSoftDot",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f;
                    float dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a);
                    px[y * n + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
            if (_softDot != null) Destroy(_softDot);
        }
    }
}
