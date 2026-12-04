using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 背景音乐播放器：把 <see cref="BgmSynth"/> 合成的**四条分轨**装进四个 AudioSource，
    /// 按局势交叉混音。工程里没有任何音频资源，所以曲子仍然是代码生成的。
    ///
    /// 和旧版的区别（2026-12-04）：
    ///   · **四条分轨**而不是一条：和声 / 低音 / 旋律 / 鼓，各自一个 AudioSource；
    ///   · **三个局势档**：和平 → 交战 → 主城被攻击，鼓和旋律的音量跟着变（同一段素材听出三种情绪）；
    ///   · **32 秒**而不是 16 秒，并且循环接缝用取模写入做到波形连续（旧版每 4 秒掉一次音量）；
    ///   · 四条分轨用 `PlayScheduled` **同时启动**，所以永远对拍，永远不会越走越散。
    ///
    /// 音量仍然跟设置里的主音量走（0.30 × 音量），并且整体淡入，避免开局"哐"一下。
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
            new[] { 0.55f, 0.50f, 0.34f, 0.00f },   // 和平：只有和声 + 低音 + 一点点旋律
            new[] { 0.50f, 0.56f, 0.55f, 0.55f },   // 交战：鼓和旋律抬起来
            new[] { 0.46f, 0.60f, 0.60f, 0.78f },   // 主城被打：鼓最重
        };

        /// <summary>整体音量上限（主音量再乘这个）。</summary>
        private const float Master = 0.34f;

        private readonly AudioSource[] _sources = new AudioSource[BgmSynth.LayerCount];
        private readonly float[] _gain = new float[BgmSynth.LayerCount];
        private float _master;
        private int _mood = MoodPeace;
        private bool _started;
        private bool _inited;

        /// <summary>
        /// 只做一次。**重复调用不能再挂一组 AudioSource** —— 那会变成两套分轨同时放，
        /// 声音叠一倍、还永远关不掉（旧版只有一条轨，重开一局只是换个 clip，看不出这个坑）。
        /// </summary>
        public void Init()
        {
            if (_inited) return;
            _inited = true;
        }

        /// <summary>
        /// 局势变了（由 BattleBootstrap 每帧喂进来）。同一档重复调用没有代价。
        /// </summary>
        public void SetMood(int mood)
        {
            _mood = Mathf.Clamp(mood, MoodPeace, Mix.Length - 1);
        }

        /// <summary>把四条分轨建出来并同时启动。第一次真正需要出声时才做（启动页不用等它）。</summary>
        private void EnsureStarted()
        {
            if (_started) return;
            _started = true;

            double startAt = AudioSettings.dspTime + 0.25;
            var watch = System.Diagnostics.Stopwatch.StartNew();

            for (int i = 0; i < _sources.Length; i++)
            {
                var data = BgmSynth.Render(i);
                if (data == null || data.Length == 0) continue;

                var clip = AudioClip.Create("IronCrown.Bgm." + BgmSynth.LayerNames[i],
                    data.Length, 1, BgmSynth.Rate, false);
                if (clip == null) continue;
                clip.SetData(data, 0);

                var src = gameObject.AddComponent<AudioSource>();
                src.clip = clip;
                src.loop = true;
                src.playOnAwake = false;
                src.spatialBlend = 0f;      // 纯 2D：不管镜头在哪都一样响
                src.volume = 0f;
                // 四条分轨同一时刻起播：之后循环长度一样，就永远对拍
                src.PlayScheduled(startAt);
                _sources[i] = src;
            }

            // 合成是同步的，会占住主线程一下（实测约 0.5 秒，在启动页那几秒里看不见）。
            // 记到日志里，以后要是觉得开局卡顿，先看这个数。
            Debug.Log(string.Format("[IronCrown] 背景音乐合成完成：{0} 条分轨，用时 {1} ms（{2} Hz / {3} 秒循环）",
                BgmSynth.LayerCount, watch.ElapsedMilliseconds, BgmSynth.Rate, BgmSynth.LoopSeconds));
        }

        private void Update()
        {
            // 主音量在设置里可能被拖动：每帧缓动过去，避免突变
            float targetMaster = Master * Mathf.Clamp01(GameSettings.Volume);
            if (targetMaster > 0.0005f) EnsureStarted();
            _master = Mathf.MoveTowards(_master, targetMaster, Time.unscaledDeltaTime * 0.35f);

            var mix = Mix[_mood];
            for (int i = 0; i < _sources.Length; i++)
            {
                var src = _sources[i];
                if (src == null) continue;

                // 分轨之间也缓动，切局势时不会"咔"地跳一下
                _gain[i] = Mathf.MoveTowards(_gain[i], mix[i], Time.unscaledDeltaTime * 0.6f);
                src.volume = _gain[i] * _master;
            }
        }
    }
}
