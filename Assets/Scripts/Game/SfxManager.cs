using IronCrown.Sim;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 音效：UI/建造/训练仍用代码合成；战斗碰撞与马嘶用 CC0 录音（0.327）。
    /// 消费 Sim 层抛出的 GameEvent，和逻辑完全解耦。
    /// </summary>
    public sealed class SfxManager : MonoBehaviour
    {
        private AudioSource[] _pool;
        private int _cursor;

        private AudioClip _hit;
        private AudioClip _death;
        private AudioClip _build;
        private AudioClip _train;
        private AudioClip _alert;
        private AudioClip[] _sword;
        private AudioClip[] _horse;
        private AudioClip _arrow;

        /// <summary>警报走独立的 2D 音源：出事的建筑在屏幕哪个角落都要一样响。</summary>
        private AudioSource _ui;

        private float _hitCooldown;
        private float _horseCooldown;
        private float _arrowCooldown;
        private int _swordIndex;
        private int _horseIndex;
        private int _arrowIndex;

        public void Init()
        {
            var root = new GameObject("Audio");
            root.transform.SetParent(transform, false);

            _pool = new AudioSource[8];
            for (int i = 0; i < _pool.Length; i++)
            {
                var go = new GameObject("Src" + i);
                go.transform.SetParent(root.transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 10f;
                src.maxDistance = 70f;
                _pool[i] = src;
            }

            var uiGo = new GameObject("UiSfx");
            uiGo.transform.SetParent(root.transform, false);
            _ui = uiGo.AddComponent<AudioSource>();
            _ui.playOnAwake = false;
            _ui.spatialBlend = 0f;

            _hit = MakeTone("sfx_hit", 220f, 0.10f, 30f, 0.85f);
            _death = MakeTone("sfx_death", 130f, 0.32f, 9f, 0.30f);
            _build = MakeChime("sfx_build", 520f);
            _train = MakeTone("sfx_train", 700f, 0.08f, 24f, 0.05f);
            _alert = MakeAlarm("sfx_alert");

            // 0.327：CC0 录音战斗音效（来源见 Assets/Resources/Audio/Sfx/CREDITS.md）
            _sword = new AudioClip[5];
            int swordOk = 0;
            for (int i = 0; i < _sword.Length; i++)
            {
                _sword[i] = Resources.Load<AudioClip>("Audio/Sfx/sword_clash_" + (i + 1));
                if (_sword[i] != null) swordOk++;
            }
            _horse = new AudioClip[2];
            int horseOk = 0;
            for (int i = 0; i < _horse.Length; i++)
            {
                _horse[i] = Resources.Load<AudioClip>("Audio/Sfx/horse_neigh_" + (i + 1));
                if (_horse[i] != null) horseOk++;
            }
            _arrow = Resources.Load<AudioClip>("Audio/Sfx/arrow_whoosh");
            if (swordOk < _sword.Length || horseOk < _horse.Length || _arrow == null)
                Debug.LogWarning("[音效] 战斗音效素材不齐：剑击 " + swordOk + "/5、马嘶 " + horseOk + "/2、箭矢 "
                                 + (_arrow != null ? "有" : "缺") + "；缺的会退回合成音或静音");
        }

        /// <summary>基地/建筑挨打时的告警音。和空间音效分开，避免远处听不见。</summary>
        public void PlayAlert()
        {
            if (_ui == null || _alert == null) return;
            _ui.PlayOneShot(_alert, 0.45f);
        }

        public void Consume(World world)
        {
            if (_pool == null) return;
            _hitCooldown -= Time.unscaledDeltaTime;
            _horseCooldown -= Time.unscaledDeltaTime;
            _arrowCooldown -= Time.unscaledDeltaTime;

            for (int i = 0; i < world.Events.Count; i++)
            {
                var e = world.Events[i];
                var pos = new Vector3(e.X, 1.2f, e.Z);
                switch (e.Type)
                {
                    case GameEventType.Attack:
                        // 0.327：Kind = 攻方 UnitType（Sim 的 GameEvent 元数据，不影响伤害/回放）。
                        // 弓手只由 ArrowShot 出声；近战用 CC0 剑击；骑兵另有马嘶（独立冷却）。
                        int atk = e.Kind;
                        if (atk == (int)UnitType.Archer) break;
                        if (_hitCooldown <= 0f)
                        {
                            if (atk == (int)UnitType.Soldier || atk == (int)UnitType.Spearman
                                || atk == (int)UnitType.Cavalry)
                            {
                                _hitCooldown = 0.07f;
                                PlaySword(pos);
                                if (atk == (int)UnitType.Cavalry && _horseCooldown <= 0f)
                                {
                                    _horseCooldown = 2.2f;
                                    PlayHorse(pos, 0.28f, 0.96f);
                                }
                            }
                            else
                            {
                                // 农民 / 未知攻方：保留原来的轻打击音，不误播刀剑。
                                _hitCooldown = 0.08f;
                                Play(_hit, pos, 0.12f);
                            }
                        }
                        break;
                    case GameEventType.ArrowShot:
                        // 箭矢离弦位置在 FromX/FromZ；塔和弓手都走这个事件。
                        if (_arrowCooldown <= 0f && _arrow != null)
                        {
                            _arrowCooldown = 0.08f;
                            Play(_arrow, new Vector3(e.FromX, 1.3f, e.FromZ), 0.20f,
                                0.95f + 0.04f * (_arrowIndex++ % 2));
                        }
                        break;
                    case GameEventType.UnitDied:
                        Play(_death, pos, 0.30f);
                        if (e.Kind == (int)UnitType.Cavalry && _horseCooldown <= 0f)
                        {
                            _horseCooldown = 1.4f;
                            PlayHorse(pos, 0.32f, 0.93f);
                        }
                        break;
                    case GameEventType.BuildingDone:
                        Play(_build, pos, 0.42f);
                        break;
                    case GameEventType.UnitTrained:
                        if (e.Kind == (int)UnitType.Cavalry && _horseCooldown <= 0f)
                        {
                            _horseCooldown = 1.5f;
                            PlayHorse(pos, 0.26f, 1.02f);
                        }
                        else
                        {
                            Play(_train, pos, 0.14f);
                        }
                        break;
                }
            }
        }

        private void PlaySword(Vector3 pos)
        {
            if (_sword == null || _sword.Length == 0)
            {
                Play(_hit, pos, 0.14f);
                return;
            }
            int n = _swordIndex++;
            AudioClip clip = _sword[Mathf.Abs(n) % _sword.Length];
            if (clip == null)
            {
                Play(_hit, pos, 0.14f);
                return;
            }
            Play(clip, pos, 0.24f, 0.94f + 0.03f * (n % 4));
        }

        private void PlayHorse(Vector3 pos, float volume, float pitch)
        {
            if (_horse == null || _horse.Length == 0) return;
            int n = _horseIndex++;
            AudioClip clip = _horse[Mathf.Abs(n) % _horse.Length];
            if (clip == null) return;
            Play(clip, pos, volume, pitch + 0.02f * (n % 3));
        }

        private void Play(AudioClip clip, Vector3 pos, float volume, float pitch = 1f)
        {
            if (clip == null) return;
            var src = _pool[_cursor % _pool.Length];
            _cursor++;
            src.transform.position = pos;
            src.volume = volume;
            src.pitch = pitch;
            src.clip = clip;
            src.Play();
        }

        // ---------- 程序化音色 ----------

        private static AudioClip MakeTone(string name, float freq, float duration, float decay, float noiseMix)
        {
            const int rate = 44100;
            int n = Mathf.Max(32, (int)(rate * duration));
            var data = new float[n];
            float phase = 0f;
            uint seed = 2463534242u;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float env = Mathf.Exp(-decay * t);
                phase += 6.2831853f * freq / rate;

                seed = seed * 1664525u + 1013904223u;
                float noise = ((seed >> 8) & 0xFFFF) / 32768f - 1f;

                data[i] = (Mathf.Sin(phase) * (1f - noiseMix) + noise * noiseMix) * env * 0.45f;
            }

            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>两声短促的"嘀—嘀"：第二声低一点，听起来才像告警而不是提示音。</summary>
        private static AudioClip MakeAlarm(string name)
        {
            const int rate = 44100;
            const float duration = 0.55f;
            int n = (int)(rate * duration);
            var data = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float f = t < 0.22f ? 880f : 660f;
                float local = t < 0.22f ? t : t - 0.30f;
                float env = local < 0f ? 0f : Mathf.Exp(-7f * local) * Mathf.Clamp01(local * 40f);
                float v = Mathf.Sin(6.2831853f * f * t) + 0.35f * Mathf.Sin(12.566371f * f * t);
                data[i] = v * env * 0.32f;
            }

            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeChime(string name, float baseFreq)        {
            const int rate = 44100;
            const float duration = 0.45f;
            int n = (int)(rate * duration);
            var data = new float[n];

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float env = Mathf.Exp(-6f * t);
                float a = Mathf.Sin(6.2831853f * baseFreq * t);
                float b = Mathf.Sin(6.2831853f * baseFreq * 1.5f * t) * Mathf.Clamp01((t - 0.08f) * 8f);
                data[i] = (a * 0.6f + b * 0.4f) * env * 0.4f;
            }

            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
