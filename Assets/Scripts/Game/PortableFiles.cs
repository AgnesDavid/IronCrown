using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System.Runtime.InteropServices;
#endif

namespace IronCrown.Game
{
    /// <summary>
    /// 游戏内文件导入/导出（2027-01-02，0.325）。
    ///
    /// 地图/回放是 UTF-8 纯文本，自定义音乐是二进制音频；这里统一交换“文件名 + 文本/字节”：
    ///   - Windows：comdlg32 原生打开/保存对话框（不依赖 WinForms）；
    ///   - Android：启动 IronCrownFilePicker.aar 里的透明 Activity，用系统 SAF
    ///     (ACTION_OPEN_DOCUMENT / ACTION_CREATE_DOCUMENT) 选文件，复制到应用缓存后
    ///     写状态文件；Unity 恢复后轮询状态文件并回调。无需存储权限，也不替换主 Activity。
    ///
    /// 只负责“选文件 + 读写文本”，不解析地图/回放格式；格式校验交给 MapTransfer/ReplayTransfer。
    /// </summary>
    public sealed class PortableFiles : MonoBehaviour
    {
        private static PortableFiles _instance;
        private static int _seq;
        private Pending _pending;

        private sealed class Pending
        {
            public bool Save;
            public bool Binary;
            public string StatusPath;
            public string DataPath;
            public string NamePath;
            public Action<string, string, string> OnOpen;
            public Action<string, byte[], string> OnOpenBinary;
            public Action<bool, string> OnSave;
            public float StartedAt;
            public long MaxBytes;
        }

        // 图/回放文件都是文本；.icr 和 .txt 都用 UTF-8 无 BOM 保存，读取时容忍 BOM。
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public static bool Supported
        {
            get
            {
#if UNITY_ANDROID
                return true;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// 打开一个文本文件。onDone(文件名, 文本, 错误)：取消时后两项为 null；错误时文本为 null、错误有值。
        /// 文件名是系统选择的文件名（不含路径），供导入后命名用。
        /// </summary>
        public static void OpenText(string title, string extension,
            Action<string, string, string> onDone)
        {
            if (onDone == null) return;
            // 无窗口自检/批处理绝不弹模态对话框，否则整个自检会卡住。
            if (Application.isBatchMode) { onDone(null, null, "自检模式不弹出文件对话框"); return; }
            string ext = NormalizeExt(extension);
            try
            {
#if UNITY_ANDROID
                PortableFiles inst = EnsureInstance();
                if (inst == null) { onDone(null, null, "文件选择器初始化失败"); return; }
                inst.StartAndroid(false, ext, null, null, null, onDone, null);
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                string path = WindowsOpen(title, ext);
                if (string.IsNullOrEmpty(path)) { onDone(null, null, null); return; }
                string text;
                try { text = File.ReadAllText(path, Encoding.UTF8); }
                catch (Exception e) { onDone(null, null, "读取失败：" + e.Message); return; }
                onDone(Path.GetFileName(path), text, null);
#else
                onDone(null, null, "当前平台不支持系统文件选择");
#endif
            }
            catch (Exception e)
            {
                Debug.LogWarning("[文件] 打开失败：" + e.Message);
                onDone(null, null, "打开失败：" + e.Message);
            }
        }

        /// <summary>
        /// 打开一个二进制文件（0.327 自定义音乐导入用）。onDone(文件名, 字节, 错误)：
        /// 取消时后两项为 null；错误时字节为 null、错误有值。
        /// <paramref name="extensions"/> 必须是带点的扩展名（.mp3/.ogg/.wav）；
        /// <paramref name="maxBytes"/> 上限在读取前检查，避免把超大文件读进内存。
        /// </summary>
        public static void OpenBinary(string title, string[] extensions, long maxBytes,
            Action<string, byte[], string> onDone)
        {
            if (onDone == null) return;
            if (Application.isBatchMode) { onDone(null, null, "自检模式不弹出文件对话框"); return; }
            string[] exts = NormalizeExtensions(extensions);
            if (exts.Length == 0) { onDone(null, null, "没有可导入的文件类型"); return; }
            try
            {
#if UNITY_ANDROID
                PortableFiles inst = EnsureInstance();
                if (inst == null) { onDone(null, null, "文件选择器初始化失败"); return; }
                inst.StartAndroid(false, exts[0], null, null, null, null, null, onDone, maxBytes);
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                string path = WindowsOpenBinary(title, exts);
                if (string.IsNullOrEmpty(path)) { onDone(null, null, null); return; }
                try
                {
                    var fi = new FileInfo(path);
                    if (maxBytes > 0 && fi.Length > maxBytes)
                    {
                        onDone(null, null, "文件太大（上限 " + (maxBytes / (1024 * 1024)) + " MB）");
                        return;
                    }
                    byte[] bytes = File.ReadAllBytes(path);
                    onDone(Path.GetFileName(path), bytes, null);
                }
                catch (Exception e) { onDone(null, null, "读取失败：" + e.Message); }
#else
                onDone(null, null, "当前平台不支持系统文件选择");
#endif
            }
            catch (Exception e)
            {
                Debug.LogWarning("[文件] 打开失败：" + e.Message);
                onDone(null, null, "打开失败：" + e.Message);
            }
        }

        /// <summary>保存文本文件。onDone(是否成功, 错误)：取消时成功为 false、错误为 null。</summary>
        public static void SaveText(string title, string suggestedName, string extension, string text,
            Action<bool, string> onDone)
        {
            if (onDone == null) return;
            if (Application.isBatchMode) { onDone(false, "自检模式不弹出文件对话框"); return; }
            string ext = NormalizeExt(extension);
            string safeName = SafeFileName(suggestedName, ext);
            try
            {
#if UNITY_ANDROID
                PortableFiles inst = EnsureInstance();
                if (inst == null) { onDone(false, "文件选择器初始化失败"); return; }
                inst.StartAndroid(true, ext, safeName, null, text, null, onDone);
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                string path = WindowsSave(title, safeName, ext);
                if (string.IsNullOrEmpty(path)) { onDone(false, null); return; }
                try { File.WriteAllText(path, text ?? "", Utf8NoBom); }
                catch (Exception e) { onDone(false, "写入失败：" + e.Message); return; }
                onDone(true, null);
#else
                onDone(false, "当前平台不支持系统文件选择");
#endif
            }
            catch (Exception e)
            {
                Debug.LogWarning("[文件] 保存失败：" + e.Message);
                onDone(false, "保存失败：" + e.Message);
            }
        }

        private static PortableFiles EnsureInstance()
        {
            if (_instance != null) return _instance;
            var host = new GameObject("PortableFiles");
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<PortableFiles>();
            return _instance;
        }

        private static string NormalizeExt(string extension)
        {
            if (string.IsNullOrEmpty(extension)) return ".txt";
            string e = extension.Trim().ToLowerInvariant();
            if (!e.StartsWith(".")) e = "." + e;
            return e;
        }

        private static string[] NormalizeExtensions(string[] extensions)
        {
            var list = new List<string>();
            if (extensions == null) return list.ToArray();
            for (int i = 0; i < extensions.Length; i++)
            {
                string e = NormalizeExt(extensions[i]);
                if (!list.Contains(e)) list.Add(e);
            }
            return list.ToArray();
        }

        private static string SafeFileName(string name, string ext)
        {
            string n = string.IsNullOrEmpty(name) ? "IronCrown" + ext : name.Trim();
            n = Path.GetFileName(n);
            if (string.IsNullOrEmpty(n)) n = "IronCrown" + ext;
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < bad.Length; i++) n = n.Replace(bad[i], '_');
            if (n.Length > 100) n = n.Substring(0, 100);
            if (!n.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) n += ext;
            return n;
        }

        // ---------------- Android（SAF，经 AAR 里的 FilePickerActivity） ----------------
#if UNITY_ANDROID
        private static string TempDir
        {
            get
            {
                string root = Application.temporaryCachePath;
                if (string.IsNullOrEmpty(root)) root = Application.persistentDataPath;
                return Path.Combine(root, "fileio");
            }
        }

        private static string MakeTempPath(string suffix)
        {
            string dir = TempDir;
            Directory.CreateDirectory(dir);
            _seq++;
            return Path.Combine(dir, "io_" + DateTime.UtcNow.Ticks + "_" + _seq + suffix);
        }

        private void StartAndroid(bool save, string ext, string suggestedName, string unused,
            string text, Action<string, string, string> onOpen, Action<bool, string> onSave,
            Action<string, byte[], string> onOpenBinary = null, long maxBytes = 0)
        {
            string statusPath = MakeTempPath(".status");
            string dataPath = MakeTempPath(save ? ".out" : ".in" + ext);
            string namePath = save ? null : MakeTempPath(".name");
            try
            {
                if (save)
                {
                    File.WriteAllText(dataPath, text ?? "", Utf8NoBom);
                    DeleteQuiet(statusPath);
                }
                else
                {
                    DeleteQuiet(statusPath);
                    DeleteQuiet(dataPath);
                    DeleteQuiet(namePath);
                }
                _pending = new Pending
                {
                    Save = save,
                    Binary = !save && onOpenBinary != null,
                    StatusPath = statusPath,
                    DataPath = dataPath,
                    NamePath = namePath,
                    OnOpen = onOpen,
                    OnOpenBinary = onOpenBinary,
                    OnSave = onSave,
                    StartedAt = Time.realtimeSinceStartup,
                    MaxBytes = maxBytes,
                };
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = new AndroidJavaObject("android.content.Intent"))
                {
                    intent.Call<AndroidJavaObject>("setClassName", activity,
                        "com.DefaultCompany.IronCrown.FilePickerActivity");
                    intent.Call<AndroidJavaObject>("putExtra", "mode", save ? "save" : "open");
                    intent.Call<AndroidJavaObject>("putExtra", "status", statusPath);
                    intent.Call<AndroidJavaObject>("putExtra", "path", dataPath);
                    if (save) intent.Call<AndroidJavaObject>("putExtra", "name", suggestedName);
                    else intent.Call<AndroidJavaObject>("putExtra", "namePath", namePath);
                    string mime = ext == ".txt" ? "text/plain" : "application/octet-stream";
                    intent.Call<AndroidJavaObject>("putExtra", "mime", mime);
                    if (maxBytes > 0) intent.Call<AndroidJavaObject>("putExtra", "maxBytes", maxBytes);
                    activity.Call("startActivity", intent);
                }
                Debug.Log("[文件] Android 文件选择器已打开：" + (save ? "导出 " + suggestedName : "导入") + " ext=" + ext);
            }
            catch (Exception e)
            {
                _pending = null;
                Cleanup(statusPath, dataPath, namePath);
                Debug.LogWarning("[文件] 启动 Android 文件选择器失败：" + e.Message);
                if (onOpen != null) onOpen(null, null, "启动文件选择器失败：" + e.Message);
                if (onSave != null) onSave(false, "启动文件选择器失败：" + e.Message);
            }
        }

        private void Update()
        {
            if (_pending == null) return;
            if (!File.Exists(_pending.StatusPath))
            {
                // Unity 在系统文件选择器显示期间会暂停，恢复后正常已经写好状态文件。
                // 这里只兜底“Activity 异常退出/被杀”导致永远等不到结果的情况；10 分钟足够选文件。
                if (Time.realtimeSinceStartup - _pending.StartedAt < 600f) return;
                Pending timedOut = _pending;
                _pending = null;
                Cleanup(timedOut.StatusPath, timedOut.DataPath, timedOut.NamePath);
                if (timedOut.OnOpen != null) timedOut.OnOpen(null, null, "等待文件选择器超时");
                if (timedOut.OnOpenBinary != null) timedOut.OnOpenBinary(null, null, "等待文件选择器超时");
                if (timedOut.OnSave != null) timedOut.OnSave(false, "等待文件选择器超时");
                return;
            }
            string status;
            try { status = File.ReadAllText(_pending.StatusPath, Encoding.UTF8).Trim(); }
            catch { return; }
            if (status != "OK" && status != "CANCEL" && !status.StartsWith("ERR:", StringComparison.Ordinal))
                return;

            Pending p = _pending;
            _pending = null;
            try
            {
                if (p.Save)
                {
                    if (status == "OK") { if (p.OnSave != null) p.OnSave(true, null); }
                    else if (status == "CANCEL") { if (p.OnSave != null) p.OnSave(false, null); }
                    else { if (p.OnSave != null) p.OnSave(false, status.Substring(4)); }
                }
                else
                {
                    if (status == "OK")
                    {
                        string name = "";
                        if (File.Exists(p.NamePath))
                        {
                            try { name = File.ReadAllText(p.NamePath, Encoding.UTF8).Trim(); } catch { }
                        }
                        // 防止异常文件名带路径；拿不到名字时用导入 + 扩展名。
                        if (!string.IsNullOrEmpty(name)) name = Path.GetFileName(name);
                        if (string.IsNullOrEmpty(name)) name = "导入" + Path.GetExtension(p.DataPath);

                        if (p.Binary)
                        {
                            byte[] bytes = null;
                            Exception readError = null;
                            try { bytes = File.ReadAllBytes(p.DataPath); }
                            catch (Exception e) { readError = e; }
                            if (readError != null)
                            {
                                if (p.OnOpenBinary != null)
                                    p.OnOpenBinary(null, null, "读取失败：" + readError.Message);
                            }
                            else if (p.MaxBytes > 0 && bytes.Length > p.MaxBytes)
                            {
                                if (p.OnOpenBinary != null)
                                    p.OnOpenBinary(null, null, "文件太大（上限 "
                                        + (p.MaxBytes / (1024 * 1024)) + " MB）");
                            }
                            else if (p.OnOpenBinary != null)
                            {
                                p.OnOpenBinary(name, bytes, null);
                            }
                        }
                        else
                        {
                            string text = null;
                            Exception readError = null;
                            try { text = File.ReadAllText(p.DataPath, Encoding.UTF8); }
                            catch (Exception e) { readError = e; }
                            if (readError != null)
                            {
                                if (p.OnOpen != null) p.OnOpen(null, null, "读取失败：" + readError.Message);
                            }
                            else if (p.OnOpen != null)
                            {
                                p.OnOpen(name, text, null);
                            }
                        }
                    }
                    else if (status == "CANCEL")
                    {
                        if (p.OnOpen != null) p.OnOpen(null, null, null);
                        if (p.OnOpenBinary != null) p.OnOpenBinary(null, null, null);
                    }
                    else
                    {
                        if (p.OnOpen != null) p.OnOpen(null, null, status.Substring(4));
                        if (p.OnOpenBinary != null) p.OnOpenBinary(null, null, status.Substring(4));
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[文件] 处理 Android 文件结果失败：" + e.Message);
                if (p.OnOpen != null) p.OnOpen(null, null, "处理文件失败：" + e.Message);
                if (p.OnOpenBinary != null) p.OnOpenBinary(null, null, "处理文件失败：" + e.Message);
                if (p.OnSave != null) p.OnSave(false, "处理文件失败：" + e.Message);
            }
            finally
            {
                Cleanup(p.StatusPath, p.DataPath, p.NamePath);
            }
        }

        private static void DeleteQuiet(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); }
            catch { }
        }

        private static void Cleanup(string status, string data, string name)
        {
            DeleteQuiet(status);
            DeleteQuiet(data);
            DeleteQuiet(name);
        }
#endif

        // ---------------- Windows 原生文件对话框 ----------------
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private const int OFN_EXPLORER = 0x00080000;
        private const int OFN_FILEMUSTEXIST = 0x00001000;
        private const int OFN_PATHMUSTEXIST = 0x00000800;
        private const int OFN_NOCHANGEDIR = 0x00000008;
        private const int OFN_HIDEREADONLY = 0x00000004;
        private const int OFN_OVERWRITEPROMPT = 0x00000002;
        private const int OFN_DONTADDTORECENT = 0x02000000;

        [StructLayout(LayoutKind.Sequential)]
        private struct OPENFILENAMEW
        {
            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            public IntPtr lpstrFilter;
            public IntPtr lpstrCustomFilter;
            public int nMaxCustFilter;
            public int nFilterIndex;
            public IntPtr lpstrFile;
            public int nMaxFile;
            public IntPtr lpstrFileTitle;
            public int nMaxFileTitle;
            public IntPtr lpstrInitialDir;
            public IntPtr lpstrTitle;
            public int Flags;
            public short nFileOffset;
            public short nFileExtension;
            public IntPtr lpstrDefExt;
            public IntPtr lCustData;
            public IntPtr lpfnHook;
            public IntPtr lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved;
            public int FlagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetOpenFileNameW(ref OPENFILENAMEW ofn);
        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetSaveFileNameW(ref OPENFILENAMEW ofn);
        [DllImport("comdlg32.dll")]
        private static extern int CommDlgExtendedError();
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private static IntPtr AllocUnicode(string s)
        {
            if (s == null) return IntPtr.Zero;
            byte[] bytes = Encoding.Unicode.GetBytes(s);
            IntPtr p = Marshal.AllocHGlobal(bytes.Length + 2);
            if (bytes.Length > 0) Marshal.Copy(bytes, 0, p, bytes.Length);
            Marshal.WriteInt16(p, bytes.Length, 0);
            return p;
        }

        private static string WindowsOpen(string title, string ext)
        {
            return WindowsDialog(false, title, "IronCrown" + ext, ext);
        }

        private static string WindowsOpenBinary(string title, string[] extensions)
        {
            string patterns = "";
            for (int i = 0; i < extensions.Length; i++)
            {
                if (patterns.Length > 0) patterns += ";";
                patterns += "*" + extensions[i];
            }
            string filterStr = "音频文件 (" + patterns + ")\0" + patterns + "\0所有文件 (*.*)\0*.*\0";
            string first = extensions.Length > 0 ? extensions[0] : ".mp3";
            return WindowsDialog(false, title, "IronCrown" + first, first, filterStr);
        }

        private static string WindowsSave(string title, string suggestedName, string ext)
        {
            return WindowsDialog(true, title, suggestedName, ext);
        }

        private static string WindowsDialog(bool save, string title, string suggestedName, string ext,
            string filterOverride = null)
        {
            int maxChars = 4096;
            IntPtr filter = IntPtr.Zero, titlePtr = IntPtr.Zero, dirPtr = IntPtr.Zero;
            IntPtr fileBuf = IntPtr.Zero, defExtPtr = IntPtr.Zero;
            try
            {
                string e = string.IsNullOrEmpty(ext) ? "" : ext.TrimStart('.');
                string filterStr = string.IsNullOrEmpty(filterOverride)
                    ? "IronCrown (*." + e + ")\0*." + e + "\0所有文件 (*.*)\0*.*\0"
                    : filterOverride;
                filter = AllocUnicode(filterStr);
                titlePtr = AllocUnicode(title ?? (save ? "保存文件" : "打开文件"));
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (string.IsNullOrEmpty(docs)) docs = Application.persistentDataPath;
                dirPtr = AllocUnicode(docs);
                defExtPtr = AllocUnicode(e);

                fileBuf = Marshal.AllocHGlobal(maxChars * 2);
                for (int i = 0; i < maxChars * 2; i++) Marshal.WriteByte(fileBuf, i, 0);
                if (!string.IsNullOrEmpty(suggestedName))
                {
                    byte[] sb = Encoding.Unicode.GetBytes(suggestedName);
                    int copy = Math.Min(sb.Length, (maxChars - 1) * 2);
                    Marshal.Copy(sb, 0, fileBuf, copy);
                }

                var ofn = new OPENFILENAMEW
                {
                    lStructSize = Marshal.SizeOf(typeof(OPENFILENAMEW)),
                    hwndOwner = GetForegroundWindow(),
                    lpstrFilter = filter,
                    nFilterIndex = 1,
                    lpstrFile = fileBuf,
                    nMaxFile = maxChars,
                    lpstrInitialDir = dirPtr,
                    lpstrTitle = titlePtr,
                    lpstrDefExt = defExtPtr,
                    Flags = OFN_EXPLORER | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR |
                            (save ? OFN_OVERWRITEPROMPT | OFN_HIDEREADONLY : OFN_FILEMUSTEXIST),
                };
                bool ok = save ? GetSaveFileNameW(ref ofn) : GetOpenFileNameW(ref ofn);
                if (!ok)
                {
                    int err = CommDlgExtendedError();
                    if (err != 0) Debug.LogWarning("[文件] Windows 文件对话框失败：CommDlgExtendedError=" + err);
                    return null;
                }
                string path = Marshal.PtrToStringUni(fileBuf);
                if (string.IsNullOrEmpty(path)) return null;
                if (save && string.IsNullOrEmpty(Path.GetExtension(path))) path += ext;
                return path;
            }
            finally
            {
                if (filter != IntPtr.Zero) Marshal.FreeHGlobal(filter);
                if (titlePtr != IntPtr.Zero) Marshal.FreeHGlobal(titlePtr);
                if (dirPtr != IntPtr.Zero) Marshal.FreeHGlobal(dirPtr);
                if (fileBuf != IntPtr.Zero) Marshal.FreeHGlobal(fileBuf);
                if (defExtPtr != IntPtr.Zero) Marshal.FreeHGlobal(defExtPtr);
            }
        }
#endif
    }
}
