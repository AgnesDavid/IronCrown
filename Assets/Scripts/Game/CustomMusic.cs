using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace IronCrown.Game
{
    /// <summary>
    /// 自定义音乐库（0.327）。玩家导入的 mp3 / ogg / wav 放在
    /// <c>Application.persistentDataPath/Music</c>，由设置里的「自定义音乐」面板管理。
    ///
    /// 只负责文件库（列表/导入/删除/选中）；播放交给 <see cref="MusicPlayer"/>。
    /// 两首内置 CC0 曲仍在 <c>Resources/Music</c>，不经过这里。
    /// </summary>
    public static class CustomMusic
    {
        public const int MaxTracks = 32;
        public const long MaxImportBytes = 32L * 1024L * 1024L;

        public static readonly string[] Extensions = { ".mp3", ".ogg", ".wav" };

        private const string SelectedKey = "IronCrown.Music.CustomSelected";
        private static string _dirOverride;

        /// <summary>自检用：把目录指到临时目录，避免碰到玩家真正的 Music 文件夹。</summary>
        public static string DirOverride
        {
            get { return _dirOverride; }
            set { _dirOverride = value; }
        }

        public static string Dir
        {
            get
            {
                if (!string.IsNullOrEmpty(_dirOverride)) return _dirOverride;
                return Path.Combine(Application.persistentDataPath, "Music");
            }
        }

        public sealed class Entry
        {
            public string Name;
            public string Path;
            public long Bytes;
            public bool Selected;
        }

        public static bool IsSupported(string nameOrPath)
        {
            if (string.IsNullOrEmpty(nameOrPath)) return false;
            string ext = Path.GetExtension(nameOrPath).ToLowerInvariant();
            for (int i = 0; i < Extensions.Length; i++)
                if (ext == Extensions[i]) return true;
            return false;
        }

        public static bool TryAudioType(string nameOrPath, out AudioType type)
        {
            type = AudioType.UNKNOWN;
            if (string.IsNullOrEmpty(nameOrPath)) return false;
            switch (Path.GetExtension(nameOrPath).ToLowerInvariant())
            {
                case ".mp3": type = AudioType.MPEG; return true;
                case ".ogg": type = AudioType.OGGVORBIS; return true;
                case ".wav": type = AudioType.WAV; return true;
                default: return false;
            }
        }

        public static string SelectedName
        {
            get { return PlayerPrefs.GetString(SelectedKey, string.Empty) ?? string.Empty; }
            set { SetSelected(value); }
        }

        private static void SetSelected(string name)
        {
            PlayerPrefs.SetString(SelectedKey, name ?? string.Empty);
            PlayerPrefs.Save();
        }

        /// <summary>面板点选一首时调用；名字必须是库里的文件（不存在则忽略）。</summary>
        public static bool Select(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (!IsSupported(name)) return false;
            string fileName = Path.GetFileName(name);
            if (!string.Equals(fileName, name, StringComparison.Ordinal)) return false;
            if (!File.Exists(Path.Combine(Dir, fileName))) return false;
            SetSelected(fileName);
            return true;
        }

        public static int Count
        {
            get
            {
                try
                {
                    if (!Directory.Exists(Dir)) return 0;
                    int n = 0;
                    string[] files = Directory.GetFiles(Dir);
                    for (int i = 0; i < files.Length; i++)
                        if (IsSupported(files[i])) n++;
                    return n;
                }
                catch { return 0; }
            }
        }

        /// <summary>支持的音频文件；按文件名排序，最多列出 MaxTracks 个。</summary>
        public static List<Entry> List()
        {
            var list = new List<Entry>();
            try
            {
                if (!Directory.Exists(Dir)) return list;
                string[] files = Directory.GetFiles(Dir);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                string selected = SelectedName;
                for (int i = 0; i < files.Length; i++)
                {
                    string path = files[i];
                    if (!IsSupported(path)) continue;
                    FileInfo fi;
                    try { fi = new FileInfo(path); } catch { continue; }
                    list.Add(new Entry
                    {
                        Name = fi.Name,
                        Path = path,
                        Bytes = fi.Length,
                        Selected = string.Equals(fi.Name, selected, StringComparison.OrdinalIgnoreCase),
                    });
                    if (list.Count >= MaxTracks) break;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[音乐] 列自定义曲库失败：" + e.Message);
            }
            return list;
        }

        /// <summary>选中项无效（文件被删/从没选过）时自动落到第一首；空库返回 null。</summary>
        public static string EnsureSelection()
        {
            var list = List();
            if (list.Count == 0)
            {
                if (SelectedName.Length > 0) SetSelected(string.Empty);
                return null;
            }
            string selected = SelectedName;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Name, selected, StringComparison.OrdinalIgnoreCase))
                    return list[i].Path;
            SetSelected(list[0].Name);
            return list[0].Path;
        }

        public static string ResolveSelectedPath()
        {
            string name = EnsureSelection();
            if (string.IsNullOrEmpty(name)) return null;
            // EnsureSelection 返回的是路径；再确认一次文件存在。
            return File.Exists(name) ? name : null;
        }

        /// <summary>
        /// 把字节写入 Music 文件夹。不覆盖同名文件：自动加 -2 / -3…
        /// 扩展名只允许 mp3 / ogg / wav；单首上限 32 MB；最多 MaxTracks 首。
        /// </summary>
        public static bool ImportBytes(string originalName, byte[] bytes, out string savedName, out string error)
        {
            savedName = null;
            error = null;
            if (bytes == null || bytes.Length == 0) { error = "文件是空的"; return false; }
            if (bytes.Length > MaxImportBytes)
            {
                error = "文件太大（上限 " + (MaxImportBytes / (1024 * 1024)) + " MB）";
                return false;
            }
            string safe = SanitizeName(originalName);
            if (safe == null) { error = "只支持 mp3 / ogg / wav 音频"; return false; }
            if (Count >= MaxTracks)
            {
                error = "自定义曲库已满（最多 " + MaxTracks + " 首），请先删除不用的曲子";
                return false;
            }

            try
            {
                Directory.CreateDirectory(Dir);
                string ext = Path.GetExtension(safe);
                string stem = Path.GetFileNameWithoutExtension(safe);
                string finalName = safe;
                string finalPath = Path.Combine(Dir, finalName);
                int suffix = 2;
                while (File.Exists(finalPath))
                {
                    finalName = stem + "-" + suffix + ext;
                    finalPath = Path.Combine(Dir, finalName);
                    suffix++;
                    if (suffix > 999) { error = "同名文件太多"; return false; }
                }

                string tmp = finalPath + ".tmp";
                File.WriteAllBytes(tmp, bytes);
                if (File.Exists(finalPath)) File.Delete(finalPath);
                File.Move(tmp, finalPath);
                savedName = finalName;
                return true;
            }
            catch (Exception e)
            {
                error = "保存失败：" + e.Message;
                return false;
            }
        }

        public static bool Delete(string name, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(name)) { error = "文件名为空"; return false; }
            string fileName = Path.GetFileName(name);
            if (!string.Equals(fileName, name, StringComparison.Ordinal) || !IsSupported(fileName))
            {
                error = "无效的音乐文件";
                return false;
            }
            try
            {
                string path = Path.Combine(Dir, fileName);
                if (!File.Exists(path)) { error = "文件已不存在"; return false; }
                File.Delete(path);
                if (string.Equals(SelectedName, fileName, StringComparison.OrdinalIgnoreCase))
                {
                    SetSelected(string.Empty);
                    EnsureSelection();
                }
                return true;
            }
            catch (Exception e)
            {
                error = "删除失败：" + e.Message;
                return false;
            }
        }

        /// <summary>清洗导入文件名：去路径、非法字符替换为 _、截短、保留支持的扩展名；不合法返回 null。</summary>
        public static string SanitizeName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string name = raw.Trim();
            try { name = Path.GetFileName(name); }
            catch { return null; }
            if (string.IsNullOrEmpty(name)) return null;
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < bad.Length; i++) name = name.Replace(bad[i], '_');
            name = name.Trim().TrimEnd('.');
            if (name.Length == 0) return null;
            if (!IsSupported(name)) return null;

            string ext = Path.GetExtension(name).ToLowerInvariant();
            string stem = Path.GetFileNameWithoutExtension(name);
            if (string.IsNullOrEmpty(stem)) stem = "music";
            if (stem.Length > 80) stem = stem.Substring(0, 80);
            return stem + ext;
        }
    }
}
