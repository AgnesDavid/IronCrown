using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace IronCrown.Game
{
    /// <summary>
    /// 背景音乐播放器：**两套素材**按局势交叉淡化。
    ///
    ///   1. 和平：<see cref="BgmSynth"/> 合成的四条分轨（工程里没有音频资源，曲子是代码算出来的）；
    ///   2. 交战 / 主城被打：优先用玩家自己放进 `Music\` 文件夹的曲子（mp3 / ogg / wav），
    ///      没放就仍然用合成分轨（鼓和旋律抬起来）。
    ///
    /// 为什么要"外部文件"这条路：
    ///   · 玩家想用《Croatian Rhapsody》这种现成音乐，但它是有版权的商业录音，
    ///     **不能**打进仓库、也不能随安装包分发；让玩家把文件放进自己的 Music 目录就绕开了这件事，
    ///     代码只负责读、不负责带。
    ///   · 查找顺序：`%USERPROFILE%\AppData\LocalLow\<公司>\<游戏>\Music`（persistentDataPath）
    ///     和 exe 同级的 `Music\`。放哪边都能认，日志里会写明用的哪一个。
    ///
    /// 混音上的规矩（2026-12-04 玩家反馈"交战音乐太小声、被另一种盖住"）：
    ///   · 局势档不只改分轨音量，**总音量也跟着抬**（和平 0.30 → 交战 0.50 → 攻城 0.58）；
    ///   · 外部曲子一进来，合成分轨**全部让位**（淡到 0），不再出现两首曲子打架；
    ///   · 上升沿快（1.4/秒）、下降沿慢（0.5/秒），打起来立刻换情绪，打完慢慢回和平。
    /// </summary>
    public sealed class MusicPlayer : MonoBehaviour
    {
        /// <summary>局势档：0 和平 1 交战 2 主城被打。</summary>
        public const int MoodPeace = 0;
        public const int MoodCombat = 1;
        public const int MoodSiege = 2;

        /// <summary>每一档下四条分轨的相对音量（下标 = BgmSynth.Layer*）。</summary>
        private static readonly float[][] Mix =
        {
            // 和声  低音  旋律   鼓
            new[] { 0.50f, 0.42f, 0.40f, 0.00f },   // 和平：弦乐铺底 + 竖琴琶音
            new[] { 0.34f, 0.62f, 0.78f, 0.88f },   // 交战：旋律与鼓顶上来
            new[] { 0.28f, 0.66f, 0.84f, 1.00f },   // 主城被打：鼓最重
        };

        /// <summary>每一档的总音量。以前固定 0.34，交战档听起来和和平一样响，等于没换情绪。</summary>
        private static readonly float[] MoodMaster = { 0.30f, 0.50f, 0.58f };

        /// <summary>外部曲子相对总音量的额外增益（mp3 一般比合成音轨小）。</summary>
        private const float ExternalBoost = 1.25f;

        /// <summary>
        /// 换曲的交叉淡化时长（秒）。2.5 秒是听感上的折中：
        /// 太短（0.3 秒）像被人掐了一下，太长（8 秒）打仗最激烈的那几秒还听不到战斗曲。
        /// 曲线用 smoothstep（两端都平），所以进出都不是"线性推子"那种生硬感。
        /// </summary>
        private const float FadeSeconds = 2.5f;

        private readonly AudioSource[] _sources = new AudioSource[BgmSynth.LayerCount];
        private readonly float[] _gain = new float[BgmSynth.LayerCount];

        private AudioSource _extSource;
        private AudioClip _extClip;

        /// <summary>0 = 全合成曲，1 = 全外部曲子。每帧朝目标缓动，实际音量再走 smoothstep。</summary>
        private float _blend;

        private float _master;
        private int _mood = MoodPeace;
        private bool _started;
        private bool _inited;
        private bool _loading;

        /// <summary>音乐来源档位，和 <see cref="GameSettings.MusicMode"/> 一一对应。</summary>
        public const int ModeAuto = 0;
        public const int ModeSynthOnly = 1;
        public const int ModeExternalOnly = 2;
        public const int ModeBundled = 3;
        public const int ModeOff = 4;

        /// <summary>内置 CC0 曲子：0 = 和平（The Bard's Tale），1 = 交战（Battle）。</summary>
        private readonly AudioSource[] _song = new AudioSource[2];
        private bool _songsTried;
        private const float BundledGain = 1.15f;

        /// <summary>外部曲子是不是真的在用（诊断 / 自检打印用）。</summary>
        public bool UsingExternal { get { return _extClip != null; } }

        /// <summary>
        /// 只做一次。**重复调用不能再挂一组 AudioSource** —— 那会变成两套分轨同时放，
        /// 声音叠一倍、还永远关不掉（旧版只有一条轨，重开一局只是换个 clip，看不出这个坑）。
        /// </summary>
        public void Init()
        {
            if (_inited) return;
            _inited = true;
            StartCoroutine(LoadExternal());
        }

        /// <summary>局势变了（由 BattleBootstrap 轮询喂进来）。同一档重复调用没有代价。</summary>
        public void SetMood(int mood)
        {
            _mood = Mathf.Clamp(mood, MoodPeace, Mix.Length - 1);
        }

        /// <summary>
        /// 找玩家自己的曲子。**只读不写**，找不到就算了 —— 合成分轨本来就是兜底。
        /// </summary>
        private IEnumerator LoadExternal()
        {
            if (_loading) yield break;
            _loading = true;

            // 只用合成曲 / 只用内置曲这两种档位根本不需要读玩家的 mp3
            // （mp3 是解压进内存的，一首 3 分钟的歌能占几十 MB）
            if (GameSettings.MusicMode == ModeSynthOnly || GameSettings.MusicMode == ModeBundled)
            {
                _loading = false;
                yield break;
            }

            string exeDir = Path.GetDirectoryName(Application.dataPath);
            string[] roots =
            {
                Path.Combine(Application.persistentDataPath, "Music"),
                string.IsNullOrEmpty(exeDir) ? null : Path.Combine(exeDir, "Music"),
            };

            for (int r = 0; r < roots.Length && _extClip == null; r++)
            {
                string dir = roots[r];
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                string[] files;
                try { files = Directory.GetFiles(dir); }
                catch (System.Exception e) { Debug.LogWarning("[音乐] 读不了 " + dir + "：" + e.Message); continue; }
                System.Array.Sort(files, System.StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < files.Length && _extClip == null; i++)
                {
                    string path = files[i];
                    AudioType type;
                    if (!AudioTypeOf(path, out type)) continue;

                    string uri = new System.Uri(path).AbsoluteUri;
                    using (var req = UnityWebRequestMultimedia.GetAudioClip(uri, type))
                    {
                        yield return req.SendWebRequest();
                        if (req.result != UnityWebRequest.Result.Success)
                        {
                            Debug.LogWarning("[音乐] 载入失败 " + Path.GetFileName(path) + "：" + req.error);
                            continue;
                        }

                        var clip = DownloadHandlerAudioClip.GetContent(req);
                        if (clip == null) continue;

                        _extClip = clip;
                        _extSource = gameObject.AddComponent<AudioSource>();
                        _extSource.clip = clip;
                        _extSource.loop = true;
                        _extSource.playOnAwake = false;
                        _extSource.spatialBlend = 0f;
                        _extSource.volume = 0f;
                        _extSource.Play();

                        Debug.Log(string.Format("[音乐] 使用玩家曲子：{0}（{1:0.0} 秒），交战/攻城时播放",
                            Path.GetFileName(path), clip.length));
                    }
                }
            }

            if (_extClip == null)
                Debug.Log("[音乐] Music 文件夹里没有可用曲子（mp3/ogg/wav），交战仍用合成分轨。");
            _loading = false;
        }

        private static bool AudioTypeOf(string path, out AudioType type)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".mp3") { type = AudioType.MPEG; return true; }
            if (ext == ".ogg") { type = AudioType.OGGVORBIS; return true; }
            if (ext == ".wav") { type = AudioType.WAV; return true; }
            type = AudioType.UNKNOWN;
            return false;
        }

        /// <summary>
        /// 把四条分轨建出来并同时启动。**不阻塞首帧**。
        ///
        /// 以前这里是同步循环：4 条分轨 × 32 秒 × 32000 Hz 逐点算正弦，实测 1033 ms，
        /// 而它是在第一次 Update 里被触发的 —— 窗口已经弹出来了，主线程却还在算音频，
        /// 于是玩家看到的是「窗口先黑一秒，背景图和 UI 才一起出现」（2026-12-04 实测）。
        /// 注释原本写"启动页不用等它"，但 `Update` 里音量一大于 0 就会调用，等于没生效。
        ///
        /// 现在：先试磁盘缓存（第二次启动起直接读，约几十毫秒），没有就丢后台线程合成，
        /// 主线程每帧只让出一下。合成是纯数学（BgmSynth 用确定性噪声、不碰 Unity 对象），
        /// 放后台线程安全；AudioClip.Create / SetData 仍然回到主线程做。
        /// </summary>
        private void EnsureStarted()
        {
            if (_started) return;
            _started = true;
            StartCoroutine(BuildTracks());
        }

        private IEnumerator BuildTracks()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();

            string cachePath = BgmPcmCache.DefaultPath;
            float[][] data = BgmPcmCache.TryLoad(cachePath);
            bool fromCache = data != null;

            if (!fromCache)
            {
                var task = System.Threading.Tasks.Task.Run(() =>
                {
                    var d = new float[BgmSynth.LayerCount][];
                    for (int i = 0; i < d.Length; i++) d[i] = BgmSynth.Render(i);
                    return d;
                });

                while (!task.IsCompleted) yield return null;

                if (task.IsFaulted || task.IsCanceled || task.Result == null)
                {
                    Debug.LogWarning("[音乐] 合成失败，本次没有背景音乐："
                                     + (task.Exception != null ? task.Exception.Message : "unknown"));
                    yield break;
                }

                data = task.Result;
                BgmPcmCache.TrySave(cachePath, data);   // 存一份，下次启动直接读
            }

            int made = 0;
            double startAt = AudioSettings.dspTime + 0.30;   // 四条同一时刻起播，之后永远对拍

            for (int i = 0; i < data.Length && i < _sources.Length; i++)
            {
                var samples = data[i];
                if (samples == null || samples.Length == 0) continue;

                var clip = AudioClip.Create("IronCrown.Bgm." + BgmSynth.LayerNames[i],
                    samples.Length, 1, BgmSynth.Rate, false);
                if (clip == null) continue;
                clip.SetData(samples, 0);

                var src = gameObject.AddComponent<AudioSource>();
                src.clip = clip;
                src.loop = true;
                src.playOnAwake = false;
                src.spatialBlend = 0f;      // 纯 2D：不管镜头在哪都一样响
                src.volume = 0f;
                src.PlayScheduled(startAt);
                _sources[i] = src;
                made++;
            }

            Debug.Log(string.Format(
                "[IronCrown] 背景音乐就绪：{0} 条分轨，共 {1} ms（{2}；{3} Hz / {4} 秒循环）",
                made, watch.ElapsedMilliseconds, fromCache ? "来自缓存" : "现场合成",
                BgmSynth.Rate, BgmSynth.LoopSeconds));
        }

        private void Update()
        {
            int mode = Mathf.Clamp(GameSettings.MusicMode, ModeAuto, ModeOff);
            float vol = Mathf.Clamp01(GameSettings.Volume);

            if (mode == ModeOff)
            {
                // 关音乐：所有声源压到 0，但**不销毁** —— 切回别的档位要立刻能响
                for (int i = 0; i < _sources.Length; i++) if (_sources[i] != null) _sources[i].volume = 0f;
                if (_extSource != null) _extSource.volume = 0f;
                for (int i = 0; i < _song.Length; i++) if (_song[i] != null) _song[i].volume = 0f;
                _master = 0f;
                _blend = 0f;
                return;
            }

            if (mode == ModeBundled)
            {
                UpdateBundled(vol);
                return;
            }

            // 主音量在设置里可能被拖动：每帧缓动过去，避免突变
            float targetMaster = MoodMaster[_mood] * vol;
            bool useSynth = mode != ModeExternalOnly || _extClip == null;
            if (targetMaster > 0.0005f && useSynth) EnsureStarted();
            _master = Mathf.MoveTowards(_master, targetMaster, Time.unscaledDeltaTime * 0.40f);

            // 有外部曲子且（自动档只在交战 / 只用外部档任何时候）：往 1 走；否则回 0。
            // **外部曲子一直循环播放**，只是音量为 0 —— 这样打仗结束再打起来时是从曲子的原位置继续，
            // 不会每次都从第 0 秒"啪"地重新开始。
            bool wantExternal = _extClip != null
                                && (mode == ModeExternalOnly
                                    || (mode == ModeAuto && _mood != MoodPeace));
            float target = wantExternal ? 1f : 0f;
            _blend = Mathf.MoveTowards(_blend, target, Time.unscaledDeltaTime / FadeSeconds);

            // smoothstep：两端导数为 0，听感上"起"和"收"都很软
            float p = _blend * _blend * (3f - 2f * _blend);
            float synthGain = 1f - p;

            if (_extSource != null)
            {
                // 外部曲子小一点：它是成品母带，动态比合成的分轨大
                float ext = p * MoodMaster[_mood] * ExternalBoost * vol;
                _extSource.volume = Mathf.Clamp01(ext);
            }

            for (int i = 0; i < _song.Length; i++) if (_song[i] != null) _song[i].volume = 0f;

            var mix = Mix[_mood];
            for (int i = 0; i < _sources.Length; i++)
            {
                var src = _sources[i];
                if (src == null) continue;

                // 分轨内部也缓动（切档时不会"咔"一下），再乘"让位给外部曲子"的总系数
                float targetGain = mix[i] * synthGain;
                float rate = targetGain > _gain[i] ? 1.8f : 0.55f;
                _gain[i] = Mathf.MoveTowards(_gain[i], targetGain, Time.unscaledDeltaTime * rate);
                src.volume = Mathf.Clamp01(_gain[i] * _master);
            }
        }

        /// <summary>
        /// 内置曲档：和平用 The Bard's Tale、交战用 Battle（都是 CC0，见 docs/免费模型与地形资源.md）。
        /// 两首常驻不同 AudioSource，靠音量互相淡入淡出，切曲不会"咔"。
        /// </summary>
        private void UpdateBundled(float vol)
        {
            EnsureSongs();

            float target = Mathf.Clamp01(MoodMaster[_mood] * vol * BundledGain);
            int active = _mood == MoodPeace ? 0 : 1;

            for (int i = 0; i < _sources.Length; i++) if (_sources[i] != null) _sources[i].volume = 0f;
            if (_extSource != null) _extSource.volume = 0f;

            for (int i = 0; i < _song.Length; i++)
            {
                var src = _song[i];
                if (src == null) continue;
                float want = i == active ? target : 0f;
                src.volume = Mathf.MoveTowards(src.volume, want, Time.unscaledDeltaTime * 0.7f);
            }
        }

        /// <summary>加载内置曲（只做一次）。缺文件时打警告并静音，不崩。</summary>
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
    }
}
