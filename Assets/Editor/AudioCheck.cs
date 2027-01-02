#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using IronCrown.Game;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 音频自检（0.327 重写；旧 BgmSynth 合成音乐已移除）：
    ///   1. 两首内置 CC0 曲存在，时长在裁剪后的范围内（battle 70–73s；peace 149–153s）；
    ///   2. 新战斗音效（5 剑击 / 2 马嘶 / 1 箭矢）存在、单声道、长度合理；
    ///   3. 自定义音乐库的导入/重名/非法扩展名/路径清洗/删除/选中（临时目录，不碰真实曲库）；
    ///   4. 批处理下 PortableFiles.OpenBinary 不弹框，直接报错。
    ///
    /// 循环接缝/头尾静音的最终听感仍需人工试听；源文件裁剪用 Blender 验证，这里只守住时长与资源存在。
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
                problems += CheckBundledTracks(log);
                problems += CheckSfxClips(log);
                problems += CheckCustomMusicLibrary(log);
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine("[音频自检] 异常：" + e);
            }

            log.AppendLine(problems == 0
                ? "[音频自检] PASS"
                : "[音频自检] FAIL：" + problems + " 个问题");
            Debug.Log(log.ToString());
            EditorApplication.Exit(problems == 0 ? 0 : 1);
        }

        private static int CheckBundledTracks(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[音频自检]";
            string[] names = { "Music/peace-bards-tale", "Music/battle-medieval" };
            float[] minLen = { 149f, 70f };
            float[] maxLen = { 153f, 73f };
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
                log.AppendLine(string.Format("  {0}：{1:0.00} 秒，{2} Hz，{3} 声道，{4}",
                    names[i], clip.length, clip.frequency, clip.channels, ok ? "时长 OK" : "时长异常"));
            }
            return problems;
        }

        private static int CheckSfxClips(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[音频自检]";
            string[] names =
            {
                "Audio/Sfx/sword_clash_1", "Audio/Sfx/sword_clash_2", "Audio/Sfx/sword_clash_3",
                "Audio/Sfx/sword_clash_4", "Audio/Sfx/sword_clash_5",
                "Audio/Sfx/horse_neigh_1", "Audio/Sfx/horse_neigh_2",
                "Audio/Sfx/arrow_whoosh",
            };
            int found = 0;
            for (int i = 0; i < names.Length; i++)
            {
                var clip = Resources.Load<AudioClip>(names[i]);
                if (clip == null)
                {
                    problems++;
                    log.AppendLine(tag + " 缺战斗音效 Resources/" + names[i]);
                    continue;
                }
                found++;
                bool ok = clip.length > 0.05f && clip.length < 3.0f && clip.channels == 1;
                if (!ok) problems++;
                log.AppendLine(string.Format("  {0}：{1:0.00} 秒，{2} Hz，{3} 声道，{4}",
                    names[i], clip.length, clip.frequency, clip.channels,
                    ok ? "OK" : "需检查（应单声道、0.05–3 秒）"));
            }
            log.AppendLine("  战斗音效资源：" + found + "/" + names.Length);
            return problems;
        }

        private static int CheckCustomMusicLibrary(StringBuilder log)
        {
            int problems = 0;
            const string tag = "[音频自检]";
            string oldDir = CustomMusic.DirOverride;
            string oldSelected = CustomMusic.SelectedName;
            string dir = Path.Combine(Path.GetTempPath(), "ironcrown_music_check_" + Guid.NewGuid().ToString("N"));
            try
            {
                CustomMusic.DirOverride = dir;
                CustomMusic.SelectedName = "";
                string saved, err;
                bool imported = CustomMusic.ImportBytes("My Song.mp3", new byte[] { 1, 2, 3, 4 },
                    out saved, out err);
                bool dup = imported && CustomMusic.ImportBytes("My Song.mp3", new byte[] { 5, 6 },
                    out saved, out err);
                bool dupName = dup && saved == "My Song-2.mp3";
                bool badExt = !CustomMusic.ImportBytes("bad.txt", new byte[] { 1 }, out saved, out err);
                bool empty = !CustomMusic.ImportBytes("empty.mp3", new byte[0], out saved, out err);
                bool pathClean = CustomMusic.ImportBytes("..\\escape.mp3", new byte[] { 7 },
                    out saved, out err) && saved == "escape.mp3"
                    && File.Exists(Path.Combine(dir, "escape.mp3"))
                    && !File.Exists(Path.Combine(dir, "..", "escape.mp3"));
                int count = CustomMusic.Count;
                bool select = CustomMusic.Select("My Song-2.mp3");
                var list = CustomMusic.List();
                bool selected = false;
                for (int i = 0; i < list.Count; i++)
                    if (list[i].Name == "My Song-2.mp3" && list[i].Selected) selected = true;
                bool delete = CustomMusic.Delete("My Song-2.mp3", out err);
                bool reselect = CustomMusic.SelectedName.Length > 0
                             && CustomMusic.SelectedName != "My Song-2.mp3";
                CustomMusic.Delete("My Song.mp3", out err);
                CustomMusic.Delete("escape.mp3", out err);
                bool cleared = CustomMusic.Count == 0 && CustomMusic.EnsureSelection() == null;

                // 批处理下 OpenBinary 不能弹系统对话框，也不能吞掉回调。
                string openErr = null;
                byte[] openBytes = new byte[0];
                PortableFiles.OpenBinary("测试", CustomMusic.Extensions, CustomMusic.MaxImportBytes,
                    (name, bytes, error) => { openBytes = bytes; openErr = error; });
                bool batch = openBytes == null && openErr != null;

                bool ok = imported && dupName && badExt && empty && pathClean && count == 3
                          && select && selected && delete && reselect && cleared && batch;
                if (!ok) problems++;
                log.AppendLine(string.Format(
                    "  自定义音乐库：导入={0} 重名={1}({2}) 坏扩展={3} 空文件={4} 路径={5} 数量={6} 选中={7}/{8} 删除={9} 重选={10} 清空={11} 批处理不弹框={12}",
                    imported, dupName, saved, badExt, empty, pathClean, count, select, selected, delete,
                    reselect, cleared, batch));
                if (!ok) log.AppendLine(tag + " FAIL 自定义音乐库自检未全部通过");
            }
            catch (Exception e)
            {
                problems++;
                log.AppendLine(tag + " 自定义音乐库自检异常：" + e);
            }
            finally
            {
                CustomMusic.DirOverride = oldDir;
                if (string.IsNullOrEmpty(oldSelected)) PlayerPrefs.DeleteKey("IronCrown.Music.CustomSelected");
                else CustomMusic.SelectedName = oldSelected;
                PlayerPrefs.Save();
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
            return problems;
        }
    }
}
#endif
