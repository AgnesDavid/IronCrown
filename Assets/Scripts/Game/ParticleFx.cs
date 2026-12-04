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
            main.startSpeed = 3.2f;
            main.startSize = 0.16f;
            main.gravityModifier = 0.9f;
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
                renderer.material = new Material(shader);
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
                        Burst(pos, new Color(1f, 0.75f, 0.3f), 2);
                        break;
                    case GameEventType.UnitDied:
                        Burst(pos, new Color(0.9f, 0.25f, 0.2f), 10);
                        break;
                    case GameEventType.UnitTrained:
                        Burst(pos, new Color(0.5f, 0.85f, 1f), 6);
                        break;
                    case GameEventType.BuildingDone:
                        Burst(pos, new Color(0.45f, 1f, 0.55f), 16);
                        break;
                    case GameEventType.BuildingDestroyed:
                        Burst(pos, new Color(1f, 0.55f, 0.15f), 46);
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
    }
}
