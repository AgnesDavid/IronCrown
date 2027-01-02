using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace IronCrown.Game
{
    /// <summary>
    /// 背景音乐（0.327 重构）：
    ///   - 内置曲：<c>Resources/Music</c> 两首 CC0 曲（和平 / 交战+攻城），按局势交叉淡化；
    ///   - 自定义音乐：设置里的自定义曲库选中一首，循环播放；导入/删除在 CustomMusic + MusicLibraryPanel。
    ///
    /// 0.327 移除了 BgmSynth / BgmPcmCache 合成音乐、旧 <c>Music\</c> 目录自动扫描和 5 档来源；
    /// 音乐只来自两首内置曲或玩家自己导入的曲库。自定义曲按固定音量循环，不跟随交战档抬音量。
    /// </summary>
    public sealed class MusicPlayer : MonoBehaviour
    {
        /// <summary>局势档：0 和平 1 交战 2 主城被打。</summary>
        public const int MoodPeace = 0;
        public const int MoodCombat = 1;
        public const int MoodSiege = 2;

        /// <summary>内置曲的局势总音量；和平低、交战高、攻城最高。</summary>
        private static readonly float[] MoodMaster = { 0.30f, 0.50f, 0.58f };
        private const float BundledGain = 1.15f;
        private const float CustomGain = 0.55f;
        private const float FadeRate = 0.7f;

        /// <summary>内置曲：0 = 和平（The Bard's Tale），1 = 交战（Battle）。</summary>
        private readonly AudioSource[] _song = new AudioSource[2];
        private bool _songsTried;

        private AudioSource _customSource;
        private AudioClip _customClip;
        private string _customLoadedName = "";
        private string _customLoadingName = "";
        private bool _customLoading;
        private string _customFailedName = "";
        private string _customLastRequested = "";
        private bool _fallbackLogged;
        private int _mood = MoodPeace;
        private bool _inited;

        /// <summary>自定义曲是否已载入（诊断 / 自检用）。</summary>
        public bool UsingCustom { get { return _customClip != null; } }

        public void Init()
        {
            if (_inited) return;
            _inited = true;
        }

        /// <summary>局势变了（由 BattleBootstrap 轮询喂进来）。同一档重复调用没有代价。</summary>
        public void SetMood(int mood)
        {
            _mood = Mathf.Clamp(mood, MoodPeace, MoodSiege);
        }

        private void Update()
        {
            int mode = Mathf.Clamp(GameSettings.MusicMode, GameSettings.MusicModeBundled, GameSettings.MusicModeOff);
            float vol = Mathf.Clamp01(GameSettings.Volume);

            if (mode == GameSettings.MusicModeOff)
            {
                FadeAllToZero();
                return;
            }

            if (mode == GameSettings.MusicModeCustom)
            {
                _fallbackLogged = false;
                if (UpdateCustom(vol)) return;
                // 自定义曲库为空 / 还在加载 / 载入失败时，暂用内置曲，不静音。
            }
            else
            {
                _fallbackLogged = false;
                _customFailedName = "";
            }

            UpdateBundled(vol);
        }

        /// <summary>返回 true 表示本帧由自定义曲接管；返回 false 时外层会播内置曲。</summary>
        private bool UpdateCustom(float vol)
        {
            string path = CustomMusic.ResolveSelectedPath();
            if (string.IsNullOrEmpty(path))
            {
                FadeCustom(0f);
                if (!_fallbackLogged)
                {
                    _fallbackLogged = true;
                    Debug.Log("[音乐] 自定义曲库为空，暂用内置曲；在 设置→自定义音乐 导入");
                }
                return false;
            }

            string name = Path.GetFileName(path);
            if (!string.Equals(_customLastRequested, name, System.StringComparison.OrdinalIgnoreCase))
            {
                // 换了选中曲：允许之前载入失败的曲目重新尝试一次。
                _customLastRequested = name;
                _customFailedName = "";
            }
            if (!string.IsNullOrEmpty(_customFailedName) &&
                string.Equals(_customFailedName, name, System.StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(_customLoadedName, name, System.StringComparison.OrdinalIgnoreCase))
            {
                FadeCustom(0f);
                if (!_fallbackLogged)
                {
                    _fallbackLogged = true;
                    Debug.LogWarning("[音乐] 自定义曲载入失败，暂用内置曲：" + name);
                }
                return false;
            }

            if (_customLoading)
            {
                FadeCustom(0f);
                return false;
            }

            if (!string.Equals(_customLoadedName, name, System.StringComparison.OrdinalIgnoreCase))
            {
                StartCoroutine(LoadCustom(name, path));
                FadeCustom(0f);
                return false;
            }

            FadeSongsToZero();
            if (_customSource != null)
            {
                if (!_customSource.isPlaying) _customSource.Play();
                float target = Mathf.Clamp01(CustomGain * vol);
                _customSource.volume = Mathf.MoveTowards(_customSource.volume, target,
                    Time.unscaledDeltaTime * FadeRate);
            }
            return true;
        }

        private IEnumerator LoadCustom(string name, string path)
        {
            _customLoading = true;
            _customLoadingName = name;
            AudioType type;
            if (!CustomMusic.TryAudioType(path, out type))
            {
                _customLoading = false;
                _customFailedName = name;
                yield break;
            }

            string uri = new System.Uri(path).AbsoluteUri;
            using (var req = UnityWebRequestMultimedia.GetAudioClip(uri, type))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning("[音乐] 自定义曲载入失败 " + name + "：" + req.error);
                    _customFailedName = name;
                    _customLoading = false;
                    yield break;
                }

                var clip = DownloadHandlerAudioClip.GetContent(req);
                if (clip == null)
                {
                    Debug.LogWarning("[音乐] 自定义曲解码失败：" + name);
                    _customFailedName = name;
                    _customLoading = false;
                    yield break;
                }

                AudioClip oldClip = _customClip;
                _customClip = clip;
                if (_customSource == null)
                {
                    _customSource = gameObject.AddComponent<AudioSource>();
                    _customSource.playOnAwake = false;
                    _customSource.loop = true;
                    _customSource.spatialBlend = 0f;
                }
                _customSource.clip = clip;
                _customSource.volume = 0f;
                _customSource.Play();
                if (oldClip != null) Destroy(oldClip);
                _customLoadedName = name;
                _customFailedName = "";
                _customLoading = false;
                Debug.Log(string.Format("[音乐] 使用自定义曲：{0}（{1:0.0} 秒），循环播放",
                    name, clip.length));
            }
        }

        /// <summary>内置曲档：和平用 The Bard's Tale、交战/攻城用 Battle（都是 CC0，见 docs/免费模型与地形资源.md）。</summary>
        private void UpdateBundled(float vol)
        {
            EnsureSongs();
            FadeCustom(0f);

            float target = Mathf.Clamp01(MoodMaster[_mood] * vol * BundledGain);
            int active = _mood == MoodPeace ? 0 : 1;

            for (int i = 0; i < _song.Length; i++)
            {
                var src = _song[i];
                if (src == null) continue;
                float want = i == active ? target : 0f;
                src.volume = Mathf.MoveTowards(src.volume, want, Time.unscaledDeltaTime * FadeRate);
            }
        }

        private void EnsureSongs()
        {
            if (_songsTried) return;
            _songsTried = true;

            string[] names = { "Music/peace-bards-tale", "Music/battle-medieval" };
            for (int i = 0; i < names.Length; i++)
            {
                var clip = Resources.Load<AudioClip>(names[i]);
                if (clip == null)
                {
                    Debug.LogWarning("[音乐] 缺内置曲 Resources/" + names[i] + "（这一档会静音）");
                    continue;
                }

                var src = gameObject.AddComponent<AudioSource>();
                src.clip = clip;
                src.loop = true;
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.volume = 0f;
                src.Play();
                _song[i] = src;
            }
        }

        private void FadeCustom(float target)
        {
            if (_customSource == null) return;
            _customSource.volume = Mathf.MoveTowards(_customSource.volume, target,
                Time.unscaledDeltaTime * FadeRate);
        }

        private void FadeSongsToZero()
        {
            for (int i = 0; i < _song.Length; i++)
            {
                var src = _song[i];
                if (src == null) continue;
                src.volume = Mathf.MoveTowards(src.volume, 0f, Time.unscaledDeltaTime * FadeRate);
            }
        }

        private void FadeAllToZero()
        {
            FadeSongsToZero();
            FadeCustom(0f);
        }

        private void OnDestroy()
        {
            if (_customClip != null)
            {
                Destroy(_customClip);
                _customClip = null;
            }
        }
    }
}
