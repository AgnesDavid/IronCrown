#if UNITY_EDITOR
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 一次性把 TextMeshPro 装好：
    ///   1. 导入 TMP 的 Essential Resources（TMP Settings、默认 SDF shader、内置字体）——
    ///      没有这些，`TextMeshProUGUI` 会报 "TMP Settings not found" 并且一个字都不画；
    ///   2. 用系统**楷体**生成一个 SDF 字体资产，放进 `Assets/Resources/TMP/`，
    ///      运行时 `Resources.Load` 拿它，不用预烘几千个汉字（动态图集按需生成）。
    ///
    /// 命令行：
    ///   Tuanjie.exe -batchmode -nographics -quit -projectPath &lt;项目&gt; \
    ///       -executeMethod IronCrown.EditorTools.TmpSetup.Run -logFile tmp.log
    /// </summary>
    public static class TmpSetup
    {
        public const string FontDir = "Assets/Resources/TMP";
        public const string FontPath = FontDir + "/Kaiti SDF.asset";
        public const string SansFontPath = FontDir + "/Noto Sans SC SDF.asset";

        /// <summary>字体源文件（放进工程里，动态图集运行时还要用它按需光栅化汉字）。</summary>
        public const string SourceDir = "Assets/Art/Fonts";
        public const string SourcePath = SourceDir + "/STKAITI.ttf";
        public const string SansSourcePath = SourceDir + "/NotoSansSC-Regular.otf";

        [MenuItem("IronCrown/准备 TMP（资源 + 楷体 SDF）")]
        public static void Run()
        {
            ImportEssentials();
            CreateKaitiAsset();
        }

        /// <summary>
        /// 第二套字体：Noto Sans SC（OFL）。设置里的“正文字体=无衬线”使用它；
        /// 字号 >= 24 的标题仍保留楷体。只需生成一次，和楷体资产并存。
        /// </summary>
        [MenuItem("IronCrown/准备 TMP（无衬线正文字体）")]
        public static void RunSans()
        {
            ImportEssentials();
            CreateSansAsset();
        }

        private static void ImportEssentials()
        {
            // TMP 的资源导入器在编辑器程序集里；没有它就自己找 TMP Settings 判断
            if (File.Exists("Assets/TextMesh Pro/Resources/TMP Settings.asset"))
            {
                Debug.Log("[TMP] Essential Resources 已存在，跳过导入");
                return;
            }

            try
            {
                TMPro.TMP_PackageResourceImporter.ImportResources(true, false, false);
                AssetDatabase.Refresh();
                Debug.Log("[TMP] 已导入 Essential Resources");
            }
            catch (System.Exception e)
            {
                Debug.LogError("[TMP] 导入 Essential Resources 失败：" + e.Message);
            }
        }

        private static void CreateKaitiAsset()
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (existing != null)
            {
                // 早先版本只存了字体资产本体、没把图集贴图和材质加成子资源，
                // 存 Prefab 时会报 "m_AtlasTextures ... has not been assigned"。删掉重做。
                AssetDatabase.DeleteAsset(FontPath);
                Debug.Log("[TMP] 旧的字体资产已删除，重新生成（补上 atlas / material 子资源）");
            }

            // 关键：**不要**用 Font.CreateDynamicFontFromOSFont 去生成 SDF ——
            // 那个 Font 没有资源路径，FontEngine 在批处理里加载不了字形表，CreateFontAsset 会返回 null。
            // 正确做法：把系统字体文件拷进工程、按资源导入，再从导入出来的 Font 生成 SDF。
            var font = EnsureSourceFont();
            if (font == null)
            {
                Debug.LogError("[TMP] 拿不到字体源文件（" + SourcePath + "），字体资产没生成");
                return;
            }

            var asset = TMP_FontAsset.CreateFontAsset(
                font, 64, 8, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                1024, 1024, AtlasPopulationMode.Dynamic, true);

            if (asset == null)
            {
                Debug.LogError("[TMP] CreateFontAsset 返回 null（源字体 " + font.name + "）");
                return;
            }

            asset.name = "Kaiti SDF";
            if (!Directory.Exists(FontDir)) Directory.CreateDirectory(FontDir);
            if (!Directory.Exists(FontDir)) Directory.CreateDirectory(FontDir);

            AssetDatabase.CreateAsset(asset, FontPath);

            // 图集贴图和材质必须作为**子资源**存进同一个 .asset，
            // 否则 Prefab 引用这个字体时会报 "m_AtlasTextures has not been assigned"。
            var atlas = asset.atlasTextures != null && asset.atlasTextures.Length > 0 ? asset.atlasTextures[0] : null;
            if (atlas != null)
            {
                atlas.name = "Atlas";
                AssetDatabase.AddObjectToAsset(atlas, asset);
            }

            if (asset.material != null)
            {
                var mat = new Material(asset.material) { name = "Kaiti SDF Material" };
                AssetDatabase.AddObjectToAsset(mat, asset);
                asset.material = mat;
            }

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var saved = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            Debug.Log(saved != null
                ? "[TMP] 字体资产 OK：" + FontPath + "（动态图集，按需生成字形；源字体 " + font.name + "）"
                : "[TMP] 字体资产保存失败：" + FontPath);
        }

        private static void CreateSansAsset()
        {
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SansFontPath) != null)
                AssetDatabase.DeleteAsset(SansFontPath);

            var font = EnsureSansSourceFont();
            if (font == null)
            {
                Debug.LogError("[TMP] 拿不到无衬线源字体（" + SansSourcePath + "），字体资产没生成");
                return;
            }

            var asset = TMP_FontAsset.CreateFontAsset(
                font, 64, 8, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (asset == null)
            {
                Debug.LogError("[TMP] CreateFontAsset 返回 null（无衬线源字体 " + font.name + "）");
                return;
            }

            asset.name = "Noto Sans SC SDF";
            if (!Directory.Exists(FontDir)) Directory.CreateDirectory(FontDir);
            AssetDatabase.CreateAsset(asset, SansFontPath);

            var atlas = asset.atlasTextures != null && asset.atlasTextures.Length > 0 ? asset.atlasTextures[0] : null;
            if (atlas != null)
            {
                atlas.name = "Atlas";
                AssetDatabase.AddObjectToAsset(atlas, asset);
            }

            if (asset.material != null)
            {
                var mat = new Material(asset.material) { name = "Noto Sans SC SDF Material" };
                AssetDatabase.AddObjectToAsset(mat, asset);
                asset.material = mat;
            }

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var saved = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SansFontPath);
            Debug.Log(saved != null
                ? "[TMP] 字体资产 OK：" + SansFontPath + "（动态图集，源字体 " + font.name + "）"
                : "[TMP] 字体资产保存失败：" + SansFontPath);
        }

        /// <summary>把系统楷体拷进工程并导入成 Font 资源（已存在就直接用）。</summary>
        private static Font EnsureSourceFont()
        {
            var imported = AssetDatabase.LoadAssetAtPath<Font>(SourcePath);
            if (imported != null) return imported;

            if (!Directory.Exists(SourceDir)) Directory.CreateDirectory(SourceDir);

            string[] candidates =
            {
                @"C:\Windows\Fonts\STKAITI.TTF",   // 华文楷体
                @"C:\Windows\Fonts\simkai.ttf",    // 楷体
            };

            foreach (var src in candidates)
            {
                if (!File.Exists(src)) continue;
                File.Copy(src, SourcePath, true);
                break;
            }

            if (!File.Exists(SourcePath)) return null;

            AssetDatabase.ImportAsset(SourcePath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh();
            return AssetDatabase.LoadAssetAtPath<Font>(SourcePath);
        }

        private static Font EnsureSansSourceFont()
        {
            var imported = AssetDatabase.LoadAssetAtPath<Font>(SansSourcePath);
            if (imported != null) return imported;

            if (!Directory.Exists(SourceDir)) Directory.CreateDirectory(SourceDir);
            string[] candidates =
            {
                @"C:\Windows\Fonts\Noto Sans SC (TrueType).otf",
                @"C:\Windows\Fonts\NotoSansSC-VF.ttf",
                @"C:\Windows\Fonts\msyh.ttc",
            };
            foreach (var src in candidates)
            {
                if (!File.Exists(src)) continue;
                File.Copy(src, SansSourcePath, true);
                break;
            }

            if (!File.Exists(SansSourcePath)) return null;
            AssetDatabase.ImportAsset(SansSourcePath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh();
            return AssetDatabase.LoadAssetAtPath<Font>(SansSourcePath);
        }
    }
}
#endif
