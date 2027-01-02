#if UNITY_EDITOR
using System;
using System.Text;
using IronCrown.Game;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 音乐自检。`BgmSynth` 是纯数学的（不碰 AudioClip），所以**不需要声卡**就能在 batchmode 里验：
    ///
    ///   1. **长度/采样率**：四条分轨必须一样长，否则四个 AudioSource 一起循环会越走越散；
    ///   2. **有声音**：峰值为 0 或者全是静音，播放器是"装上了但不响"，肉眼看不出来；
    ///   3. **不爆**：峰值超过 1.0 会被削顶，听感是刺耳的破音；
    ///   4. **不偏**：直流偏移会让喇叭"咚"一下（每小节结束都有个台阶）；
    ///   5. **循环接缝**：把结尾接回开头那一处的跳变，和曲子内部相邻采样的跳变比 ——
    ///      旧版每 4 秒掉一次音量就是这么发现的；
    ///   6. **确定性**：同一档连生成两次必须逐采样一致（回放和自检都靠这个）。
    ///
    /// 命令行：
    ///   Tuanjie.exe -batchmode -nographics -projectPath &lt;项目&gt; \
    ///       -executeMethod IronCrown.EditorTools.AudioCheck.Run -logFile audio.log
    /// 退出码：0 = 全过，1 = 有问题。
    /// </summary>
    public static class AudioCheck
    {
        public static void Run()
        {
            int problems = 0;
            var log = new StringBuilder();

            try
            {
                problems += Check(log);
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine("[异常] 自检本身崩了：" + e);
            }

            log.AppendLine(problems == 0
                ? "[音乐自检] PASS"
                : "[音乐自检] FAIL：" + problems + " 个问题");

            Debug.Log(log.ToString());
            EditorApplication.Exit(problems == 0 ? 0 : 1);
        }

        private static int Check(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[音乐自检]";

            int expect = Mathf.RoundToInt(BgmSynth.LoopSeconds * BgmSynth.Rate);

            log.AppendLine(string.Format("{0} 采样率 {1} Hz，循环 {2} 秒 = {3} 采样（{4} 条分轨）",
                tag, BgmSynth.Rate, BgmSynth.LoopSeconds, BgmSynth.SampleCount, BgmSynth.LayerCount));

            if (BgmSynth.SampleCount != expect)
            {
                problems++;
                log.AppendLine(tag + " 采样数不对：应为 " + expect);
            }

            var buffers = new float[BgmSynth.LayerCount][];
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < BgmSynth.LayerCount; i++)
            {
                long t0 = sw.ElapsedMilliseconds;
                var b = BgmSynth.Render(i);
                long ms = sw.ElapsedMilliseconds - t0;
                buffers[i] = b;

                if (b == null || b.Length != BgmSynth.SampleCount)
                {
                    problems++;
                    log.AppendLine(tag + " 分轨 " + BgmSynth.LayerNames[i] + " 长度不对：" + (b == null ? "null" : b.Length.ToString()));
                    continue;
                }

                float peak = BgmSynth.Peak(b);
                float rms = BgmSynth.Rms(b);
                float dc = Mean(b);

                log.AppendLine(string.Format("  {0}  峰值 {1:0.000}  有效值 {2:0.000}  直流 {3:+0.000;-0.000}  合成 {4} ms",
                    Pad(BgmSynth.LayerNames[i]), peak, rms, dc, ms));

                if (peak < 0.2f)
                {
                    problems++;
                    log.AppendLine(tag + " 分轨 " + BgmSynth.LayerNames[i] + " 几乎没声音（峰值 " + peak.ToString("0.000") + "）");
                }
                if (peak > 1.0f)
                {
                    problems++;
                    log.AppendLine(tag + " 分轨 " + BgmSynth.LayerNames[i] + " 会削顶（峰值 " + peak.ToString("0.000") + "）");
                }
                if (Mathf.Abs(dc) > 0.02f)
                {
                    problems++;
                    log.AppendLine(tag + " 分轨 " + BgmSynth.LayerNames[i] + " 直流偏移太大（" + dc.ToString("0.000") + "）");
                }

                // NaN / 无穷
                for (int k = 0; k < b.Length; k++)
                {
                    if (float.IsNaN(b[k]) || float.IsInfinity(b[k]))
                    {
                        problems++;
                        log.AppendLine(tag + " 分轨 " + BgmSynth.LayerNames[i] + " 第 " + k + " 个采样是 NaN/Inf");
                        break;
                    }
                }

                problems += CheckSeam(b, BgmSynth.LayerNames[i], tag, log);
            }

            // 确定性：同一条再生成一次，必须逐采样一致
            var again = BgmSynth.Render(BgmSynth.LayerPad);
            bool same = again.Length == buffers[0].Length;
            if (same)
            {
                for (int i = 0; i < again.Length; i++)
                {
                    if (again[i] != buffers[0][i]) { same = false; break; }
                }
            }
            if (!same)
            {
                problems++;
                log.AppendLine(tag + " 两次生成结果不一致（合成里有随机数没固定种子）");
            }
            else
            {
                log.AppendLine("  确定性：两次生成逐采样一致");
            }

            // 分轨之间必须真的不一样，否则"分层混音"是假的
            if (buffers[BgmSynth.LayerPad] != null && buffers[BgmSynth.LayerMelody] != null)
            {
                float corr = Correlation(buffers[BgmSynth.LayerPad], buffers[BgmSynth.LayerMelody]);
                log.AppendLine("  和声 vs 旋律 相关系数：" + corr.ToString("0.000"));
                if (Mathf.Abs(corr) > 0.9f)
                {
                    problems++;
                    log.AppendLine(tag + " 和声和旋律几乎是同一条（分层没有意义）");
                }
            }

            // 鼓必须在"和平档"完全不出声：混音表里鼓的和平权重是 0
            if (null != buffers[BgmSynth.LayerPerc] && BgmSynth.Peak(buffers[BgmSynth.LayerPerc]) < 0.2f)
            {
                problems++;
                log.AppendLine(tag + " 鼓轨没声音，交战档就没东西可加");
            }

            // 0.325：内置曲也检查一下时长。battle-medieval.mp3 尾部原有 7.2 秒静音，
            // 循环时会出现几秒空档；裁到 72 秒后长度应在 70~73 秒。和平曲保留原长。
            problems += CheckBundledSongs(log, tag);

            return problems;
        }

        private static int CheckBundledSongs(StringBuilder log, string tag)
        {
            int problems = 0;
            string[] names = { "Music/battle-medieval", "Music/peace-bards-tale" };
            float[] minLen = { 70f, 150f };
            float[] maxLen = { 73f, 165f };
            for (int i = 0; i < names.Length; i++)
            {
                var clip = Resources.Load<AudioClip>(names[i]);
                if (clip == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺内置曲 Resources/" + names[i]);
                    continue;
                }
                bool ok = clip.length >= minLen[i] && clip.length <= maxLen[i];
                if (!ok) problems++;
                log.AppendLine(string.Format("  内置曲 {0}：{1:0.00} 秒，{2} Hz，{3} 声道 {4}",
                    names[i], clip.length, clip.frequency, clip.channels, ok ? "OK" : "长度异常"));
            }
            return problems;
        }

        /// <summary>
        /// 循环接缝：|buf[0] - buf[N-1]| 应该和曲子内部相邻采样的跳变处于同一量级。
        /// 取内部相邻差分的 99% 分位当作"正常跳变"的尺度。
        /// </summary>
        private static int CheckSeam(float[] buf, string name, string tag, StringBuilder log)
        {
            int n = buf.Length;
            if (n < 4000) return 0;

            int sampleCount = 4000;
            var diffs = new float[sampleCount];
            int at = 0;
            for (int i = 0; i < sampleCount && at < diffs.Length; i++)
            {
                // 头尾各取一段（接缝两侧就是这两段）
                int idx = i < sampleCount / 2 ? i : (n - sampleCount / 2 + (i - sampleCount / 2));
                if (idx + 1 >= n) continue;
                diffs[at++] = Mathf.Abs(buf[idx + 1] - buf[idx]);
            }
            Array.Sort(diffs, 0, at);

            float p99 = at > 0 ? diffs[Mathf.Clamp(Mathf.RoundToInt(at * 0.99f), 0, at - 1)] : 0f;
            float seam = Mathf.Abs(buf[0] - buf[n - 1]);
            float limit = Mathf.Max(p99 * 1.5f, 1e-3f);

            log.AppendLine(string.Format("    接缝跳变 {0:0.0000}   内部 99% 跳变 {1:0.0000}   {2}",
                seam, p99, seam <= limit ? "OK" : "太大"));

            if (seam > limit)
            {
                log.AppendLine(tag + " 分轨 " + name + " 的循环接缝会咔一下（跳变 " + seam.ToString("0.0000") + "）");
                return 1;
            }
            return 0;
        }

        private static float Mean(float[] buf)
        {
            double sum = 0;
            for (int i = 0; i < buf.Length; i++) sum += buf[i];
            return (float)(sum / buf.Length);
        }

        private static float Correlation(float[] a, float[] b)
        {
            int n = Mathf.Min(a.Length, b.Length);
            double sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0;
            for (int i = 0; i < n; i++)
            {
                sa += a[i]; sb += b[i];
                saa += a[i] * a[i]; sbb += b[i] * b[i]; sab += a[i] * b[i];
            }
            double ma = sa / n, mb = sb / n;
            double va = saa / n - ma * ma, vb = sbb / n - mb * mb;
            double cov = sab / n - ma * mb;
            if (va <= 1e-12 || vb <= 1e-12) return 0f;
            return (float)(cov / Math.Sqrt(va * vb));
        }

        /// <summary>中文字符在日志里等宽对齐用的填充（日志是 UTF-8，够用就行）。</summary>
        private static string Pad(string s)
        {
            return (s + "    ").Substring(0, 4);
        }
    }
}
#endif
