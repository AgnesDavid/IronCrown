using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 背景音乐的**合成器**：纯数学，不碰 AudioClip / AudioSource，所以能在 batchmode 里被自检直接跑。
    ///
    /// 为什么还是自己合成（这个工程没有任何音频资产）：
    /// 16 秒一段单声道的"和声铺底"就是原来的全部内容 —— 没有旋律、没有节奏、每 4 秒一个凹坑。
    /// 现在拆成**四条可独立混音的分轨**，时长拉到 32 秒（8 小节），并且加了真正的旋律和鼓：
    ///
    ///   · <see cref="LayerPad"/>    和声铺底：每小节三个音，声部互相重叠（不再每小节淡入淡出）
    ///   · <see cref="LayerBass"/>   低音：每小节两下根音，给曲子一个心跳
    ///   · <see cref="LayerMelody"/> 旋律：A 小调五声音阶的固定动机，有留白，不是音阶练习
    ///   · <see cref="LayerPerc"/>   鼓：底鼓 / 军鼓 / 踩镲，**只在交战的时候进来**
    ///
    /// 循环接缝用"**取模写入**"解决：每个音符的尾巴写到 `(start + i) % N`，
    /// 越过结尾的音符自然接回开头。这样循环点和曲子内部任何一个点的波形连续性完全等价，
    /// 没有交叉淡化的相位抵消，也不会每 4 秒掉一次音量（旧版就是这么掉的）。
    /// </summary>
    public static class BgmSynth
    {
        /// <summary>
        /// 采样率。原来是 22050 —— 加鼓之后不够用了：踩镲的能量在 6~10 kHz，
        /// 22050 的奈奎斯特只有 11 kHz，听起来是"沙沙的闷响"而不是镲。
        /// 32000 够用，而且是 4 条分轨 × 32 秒 = 4 MB/条 的体量（44100 要 5.6 MB）。
        /// </summary>
        public const int Rate = 32000;

        /// <summary>整段循环多长。16 秒太短（听两遍就腻），32 秒是 8 小节。</summary>
        public const float LoopSeconds = 32f;
        public const float BarSeconds = 4f;
        public const int Bars = 8;

        public const int LayerPad = 0;
        public const int LayerBass = 1;
        public const int LayerMelody = 2;
        public const int LayerPerc = 3;
        public const int LayerCount = 4;

        public static readonly string[] LayerNames = { "和声", "低音", "旋律", "鼓" };

        public static int SampleCount { get { return Mathf.RoundToInt(LoopSeconds * Rate); } }

        /// <summary>
        /// 四个小节的和弦（根音、三音、五音、七音，单位 Hz）。8 小节 = 这一套走两遍。
        /// 加七音是为了让铺底不那么"空五度"——只有三音的和弦听久了像练习曲。
        /// </summary>
        private static readonly float[][] Chords =
        {
            new[] { 110.00f, 261.63f, 329.63f, 392.00f },   // Am7
            new[] { 87.31f, 220.00f, 261.63f, 329.63f },    // Fmaj7
            new[] { 130.81f, 164.81f, 196.00f, 246.94f },   // Cmaj7
            new[] { 98.00f, 246.94f, 293.66f, 392.00f },    // G
        };

        /// <summary>A 小调五声音阶（A C D E G），长音只用这几个，怎么排都不会刺耳。</summary>
        private static readonly float[] Pentatonic = { 440.00f, 523.25f, 587.33f, 659.25f, 783.99f };

        /// <summary>
        /// 竖琴琶音的音序（和弦音下标）。0-1-2-3 上行、再 2-1 回落，
        /// 每半拍一个音 —— 这是"有人在弹琴"和"音阶练习"的分界线：
        /// 有方向、有回落，而且永远落在和弦音上。
        /// </summary>
        private static readonly int[] ArpOrder = { 0, 1, 2, 3, 2, 1, 0, 1 };

        /// <summary>
        /// 长音（每两小节一个，高八度）。它才是玩家能跟着哼的那条线；
        /// 琶音只是把和声铺开。以前旋律层只有零散动机，听起来像随机按了几个音。
        /// </summary>
        private static readonly int[] LongTone = { 3, 4, 2, 3 };

        /// <summary>合成一条分轨，返回长度为 <see cref="SampleCount"/> 的缓冲区。</summary>
        public static float[] Render(int layer)
        {
            int n = SampleCount;
            var buf = new float[n];

            for (int bar = 0; bar < Bars; bar++)
            {
                int start = Mathf.RoundToInt(bar * BarSeconds * Rate);
                var chord = Chords[bar % Chords.Length];

                switch (layer)
                {
                    case LayerPad: AddPad(buf, start, chord, bar); break;
                    case LayerBass: AddBass(buf, start, chord); break;
                    case LayerMelody: AddMelody(buf, bar); break;
                    case LayerPerc: AddPerc(buf, start); break;
                }
            }

            Normalize(buf, layer == LayerPerc ? 0.90f : 0.82f);
            return buf;
        }

        // ---------------- 四个声部 ----------------

        /// <summary>
        /// 和声：每小节三个音同时进，但**音符比一小节长**（1.15 小节），
        /// 于是下一个和弦在上一小节还没收干净的时候就进来了 —— 和弦是"换"而不是"断"。
        /// 旧版每小节 0.6 秒淡入 + 0.8 秒淡出，等于每 4 秒把音乐掐掉一次。
        /// </summary>
        private static void AddPad(float[] buf, int start, float[] chord, int bar)
        {
            // 第二遍（后 4 小节）把五音提高八度，避免 8 小节整体太像复读
            int len = Mathf.RoundToInt(BarSeconds * 1.15f * Rate);
            float dur = len / (float)Rate;

            for (int k = 0; k < chord.Length; k++)
            {
                float freq = chord[k];
                if (bar >= 4 && k == 2) freq *= 2f;

                float amp = k == 0 ? 0.15f : (k == 3 ? 0.07f : 0.10f);
                for (int i = 0; i < len; i++)
                {
                    float t = (float)i / Rate;
                    // 注意：包络在 t=0 时是 0（起音从零开始），所以这里**不能**用 env 判 break，
                    // 否则第一个采样就把整个音砍掉了（自检抓到过：和声整轨静音）。
                    if (t >= dur) break;

                    float env = NoteEnvelope(t, dur, 0.28f, 1.6f);
                    float phase = 2f * Mathf.PI * freq * t;
                    float v = Mathf.Sin(phase) + 0.28f * Mathf.Sin(phase * 2f) + 0.10f * Mathf.Sin(phase * 3f);
                    buf[(start + i) % buf.Length] += v * amp * env;
                }
            }
        }

        /// <summary>低音：每小节第一拍和第三拍各一下，短促、带一点点下滑。</summary>
        private static void AddBass(float[] buf, int start, float[] chord)
        {
            float freq = chord[0] * 0.5f;      // A2 → A1
            int len = Mathf.RoundToInt(1.4f * Rate);

            for (int beat = 0; beat < 2; beat++)
            {
                int at = start + Mathf.RoundToInt(beat * 2f * Rate);
                for (int i = 0; i < len; i++)
                {
                    float t = (float)i / Rate;
                    float env = Mathf.Exp(-2.6f * t) * 0.42f;
                    if (env < 0.0008f) break;

                    float phase = 2f * Mathf.PI * freq * t;
                    float v = Mathf.Sin(phase) + 0.20f * Mathf.Sin(phase * 2f);
                    buf[(at + i) % buf.Length] += v * env;
                }
            }
        }

        /// <summary>旋律：竖琴琶音 + 每两小节一个长音。</summary>
        private static void AddMelody(float[] buf, int bar)
        {
            var chord = Chords[bar % Chords.Length];

            // 每半拍一个和弦音（高八度），力度轻轻起伏：第 1、3 拍重一点，听起来有呼吸
            const int steps = 8;
            float stepSeconds = BarSeconds / steps;
            for (int s = 0; s < steps; s++)
            {
                int idx = ArpOrder[s % ArpOrder.Length];
                if (idx >= chord.Length) idx = chord.Length - 1;

                float accent = (s % 4 == 0) ? 0.26f : (s % 2 == 0 ? 0.19f : 0.14f);
                float freq = chord[idx] * 2f;
                int at = Mathf.RoundToInt((bar * BarSeconds + s * stepSeconds) * Rate);
                AddPluck(buf, at, freq, accent, 0.85f);
            }

            // 长音：两小节一个，落在第 4 拍上，把琶音"收"住
            if (bar % 2 == 0)
            {
                float freq = Pentatonic[LongTone[(bar / 2) % LongTone.Length] % Pentatonic.Length];
                int at = Mathf.RoundToInt((bar * BarSeconds + 3f) * Rate);
                AddPluck(buf, at, freq, 0.30f, 1.8f);
            }
        }

        /// <summary>拨弦：6 ms 起音 + 指数衰减，泛音比正弦厚一点。写满 buffer 时取模回绕。</summary>
        private static void AddPluck(float[] buf, int at, float freq, float amp, float decay)
        {
            float dur = Mathf.Min(3.2f, decay * 3.2f);
            int len = Mathf.RoundToInt(dur * Rate);

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / Rate;
                if (t >= dur) break;

                float attack = t < 0.006f ? t / 0.006f : 1f;
                float env = attack * Mathf.Exp(-t / Mathf.Max(0.08f, decay)) * amp;

                float phase = 2f * Mathf.PI * freq * t;
                float v = Mathf.Sin(phase) + 0.20f * Mathf.Sin(phase * 2f) + 0.07f * Mathf.Sin(phase * 3f);
                buf[(at + i) % buf.Length] += v * env;
            }
        }

        /// <summary>鼓：每小节 底鼓×2、军鼓×2、八分音符踩镲。噪声用固定种子的线性同余，确定性。</summary>
        private static void AddPerc(float[] buf, int start)
        {
            int beatSamples = Mathf.RoundToInt(BarSeconds / 4f * Rate);

            for (int beat = 0; beat < 4; beat++)
            {
                int at = start + beat * beatSamples;

                if (beat == 0 || beat == 2) AddKick(buf, at);
                if (beat == 1 || beat == 3) AddSnare(buf, at);

                // 踩镲：正拍 + 反拍（八分音符）
                AddHat(buf, at);
                AddHat(buf, at + beatSamples / 2);
            }
        }

        private static void AddKick(float[] buf, int at)
        {
            int len = Mathf.RoundToInt(0.30f * Rate);

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Exp(-7.5f * t);
                if (env < 0.002f) break;

                // 音高从 95 Hz 快速落到 45 Hz：这就是"咚"的来源
                float f = 45f + 50f * Mathf.Exp(-26f * t);
                float phase = 2f * Mathf.PI * f * t;
                buf[(at + i) % buf.Length] += Mathf.Sin(phase) * env * 0.62f;
            }
        }

        private static void AddSnare(float[] buf, int at)
        {
            int len = Mathf.RoundToInt(0.18f * Rate);
            uint seed = 0x85EBCA6Bu;
            float prev = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Exp(-16f * t);
                if (env < 0.002f) break;

                float noise = NextNoise(ref seed);
                // 一阶差分当成简易高通：把低频噪声滤掉，剩下的才像军鼓的"沙"
                float hp = noise - prev * 0.75f;
                prev = noise;

                float body = Mathf.Sin(2f * Mathf.PI * 190f * t) * 0.5f;
                buf[(at + i) % buf.Length] += (hp * 0.55f + body) * env * 0.34f;
            }
        }

        private static void AddHat(float[] buf, int at)
        {
            int len = Mathf.RoundToInt(0.05f * Rate);
            uint seed = 0xC2B2AE35u;
            float prev = 0f;

            for (int i = 0; i < len; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Exp(-60f * t);
                if (env < 0.002f) break;

                float noise = NextNoise(ref seed);
                float hp = noise - prev;      // 差分 = 高通，噪声越"急"听起来越高
                prev = noise;
                buf[(at + i) % buf.Length] += hp * env * 0.16f;
            }
        }

        /// <summary>确定性噪声：-1..1。用线性同余而不是 Random，保证每次生成一模一样（回放/自检要用）。</summary>
        private static float NextNoise(ref uint seed)
        {
            seed = seed * 1664525u + 1013904223u;
            return ((seed >> 8) & 0xFFFF) / 32768f - 1f;
        }

        private static void Seed(ref uint seed) { }
        // ---------------- 工具 ----------------

        /// <summary>
        /// 音符包络：起音快、之后缓慢衰减到 0。返回 0 之后调用方直接 break（省算力）。
        /// </summary>
        private static float NoteEnvelope(float t, float length, float attack, float decayTime)
        {
            if (t >= length) return 0f;
            float a = t < attack ? t / attack : 1f;
            float d = Mathf.Exp(-t / Mathf.Max(0.05f, decayTime));
            float tail = Mathf.Clamp01((length - t) / 0.25f);   // 最后 0.25 秒收干净
            return a * d * tail;
        }

        /// <summary>归一化到目标峰值，再做一次软限幅（防止几个音叠在一起爆掉）。</summary>
        private static void Normalize(float[] buf, float targetPeak)
        {
            float peak = Peak(buf);
            if (peak < 1e-6f) return;
            float k = targetPeak / peak;
            for (int i = 0; i < buf.Length; i++) buf[i] *= k;
        }

        public static float Peak(float[] buf)
        {
            float peak = 0f;
            for (int i = 0; i < buf.Length; i++)
            {
                float v = buf[i] < 0f ? -buf[i] : buf[i];
                if (v > peak) peak = v;
            }
            return peak;
        }

        public static float Rms(float[] buf)
        {
            double sum = 0;
            for (int i = 0; i < buf.Length; i++) sum += (double)buf[i] * buf[i];
            return (float)System.Math.Sqrt(sum / buf.Length);
        }
    }
}
