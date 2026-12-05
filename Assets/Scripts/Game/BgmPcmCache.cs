using System;
using System.IO;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 背景音乐的 PCM 缓存：把 <see cref="BgmSynth"/> 算出来的四条分轨存到磁盘，
    /// 下次启动直接读，省掉一次约 1 秒的合成（2026-12-04 实测 1033 ms，正好卡在第一帧之前）。
    ///
    /// 为什么存 16 位而不是 32 位浮点：四条轨 × 32 秒 × 32000 Hz，float32 要 16 MB，
    /// 砍成 16 位只要 8 MB，而分轨本来就只当作垫底音乐听，16 位的量化噪声听不出来。
    ///
    /// 格式（小端）：
    ///   magic "ICBGMPC1" | version:int | rate:int | loopSeconds:float | layers:int
    ///   然后每层：sampleCount:int + short[sampleCount]
    ///
    /// 失效判据写进文件头：改了采样率 / 循环长度 / 分轨数，或者手工把 <see cref="Version"/> 加一，
    /// 旧缓存就自动作废、重新合成。**不要**指望文件大小去猜，格式一变就会读出垃圾声音。
    /// 任何一步失败都只是"回到现场合成"，不让缓存把启动搞崩。
    /// </summary>
    public static class BgmPcmCache
    {
        /// <summary>合成算法一改就要 +1，否则玩家会一直听到旧曲子。</summary>
        public const int Version = 1;

        private static readonly byte[] Magic =
        {
            (byte)'I', (byte)'C', (byte)'B', (byte)'G',
            (byte)'M', (byte)'P', (byte)'C', (byte)'1',
        };

        /// <summary>缓存文件位置：和 Music\ 同一个目录（persistentDataPath），玩家能自己删。</summary>
        public static string DefaultPath
        {
            get { return Path.Combine(Application.persistentDataPath, "bgm_v" + Version + ".pcm"); }
        }

        /// <summary>读缓存；格式不对、版本不对、文件缺一块都返回 null（调用方转去现场合成）。</summary>
        public static float[][] TryLoad(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;

                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var r = new BinaryReader(fs))
                {
                    var magic = r.ReadBytes(Magic.Length);
                    if (magic.Length != Magic.Length) return null;
                    for (int i = 0; i < Magic.Length; i++) if (magic[i] != Magic[i]) return null;

                    if (r.ReadInt32() != Version) return null;
                    if (r.ReadInt32() != BgmSynth.Rate) return null;
                    if (Math.Abs(r.ReadSingle() - BgmSynth.LoopSeconds) > 0.001f) return null;

                    int layers = r.ReadInt32();
                    if (layers <= 0 || layers > BgmSynth.LayerCount) return null;

                    var data = new float[layers][];
                    for (int i = 0; i < layers; i++)
                    {
                        int n = r.ReadInt32();
                        // 长度上限按"两层那么多"给，防的是坏文件让 new float[] 直接把内存吃光
                        if (n <= 0 || n > BgmSynth.SampleCount * 2) return null;
                        if (fs.Position + (long)n * 2 > fs.Length) return null;

                        var buf = new float[n];
                        for (int k = 0; k < n; k++) buf[k] = r.ReadInt16() / 32768f;
                        data[i] = buf;
                    }

                    return data;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[音乐] 缓存读取失败（改回现场合成）：" + e.Message);
                return null;
            }
        }

        /// <summary>写缓存。先写 .tmp 再改名，避免上次写到一半的文件被下次当成好文件读。</summary>
        public static bool TrySave(string path, float[][] data)
        {
            if (data == null || data.Length == 0) return false;

            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string tmp = path + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var w = new BinaryWriter(fs))
                {
                    w.Write(Magic);
                    w.Write(Version);
                    w.Write(BgmSynth.Rate);
                    w.Write(BgmSynth.LoopSeconds);
                    w.Write(data.Length);

                    for (int i = 0; i < data.Length; i++)
                    {
                        var buf = data[i] ?? new float[0];
                        w.Write(buf.Length);
                        for (int k = 0; k < buf.Length; k++)
                        {
                            float v = buf[k];
                            if (v > 1f) v = 1f;
                            else if (v < -1f) v = -1f;
                            w.Write((short)Math.Round(v * 32767f));
                        }
                    }
                }

                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[音乐] 缓存写入失败（不影响本次播放）：" + e.Message);
                return false;
            }
        }
    }
}