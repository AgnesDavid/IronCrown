#if UNITY_EDITOR
using System.IO;
using IronCrown.Game;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 把界面的圆角九宫格图从"运行时生成"变成**真正的贴图资源**。
    ///
    /// 为什么要这么一步：`HudUI.RoundedSprite` 原来每次启动都 `new Texture2D` 画一张 48×48
    /// 的圆角图，再 `Sprite.Create(..., border 14)`。运行时用没问题，但它**没有资源可引用**，
    /// 于是：Prefab 存不了它、美术改不了它、打包也没法把它算进依赖。
    /// 先生成一张 PNG 落盘、导入成 Sprite（border 14/14/14/14），这些问题一起消失。
    ///
    /// 形状和原来逐像素一致（同样的圆角距离场、同样 1 像素软边），所以换过去界面不该有任何变化。
    ///
    /// 命令行：
    ///   Tuanjie.exe -batchmode -nographics -quit -projectPath &lt;项目&gt; \
    ///       -executeMethod IronCrown.EditorTools.UiSpriteBuilder.Build -logFile ui.log
    /// </summary>
    public static class UiSpriteBuilder
    {
        public const string Dir = "Assets/Resources/UI";
        public const string PngPath = Dir + "/rounded.png";
        public const string ResourcePath = "UI/rounded";

        private const int Size = 48;
        private const int Radius = 14;   // 与 HudUI 原来的 spriteBorder 一致

        [MenuItem("IronCrown/生成 UI 圆角图")]
        public static void Build()
        {
            if (!Directory.Exists(Dir)) Directory.CreateDirectory(Dir);

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            try
            {
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float d = RoundedDistance(x, y);
                        float a = Mathf.Clamp01(0.5f - d);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                tex.Apply();

                File.WriteAllBytes(PngPath, tex.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }

            AssetDatabase.ImportAsset(PngPath, ImportAssetOptions.ForceUpdate);

            var imp = AssetImporter.GetAtPath(PngPath) as TextureImporter;
            if (imp == null)
            {
                Debug.LogError("[UI 圆角图] 导入失败，拿不到 TextureImporter：" + PngPath);
                return;
            }

            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spriteBorder = new Vector4(Radius, Radius, Radius, Radius);   // 九宫格边距
            imp.spritePixelsPerUnit = 100f;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.alphaIsTransparency = true;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PngPath);
            Debug.Log(sprite != null
                ? "[UI 圆角图] OK  " + PngPath + "  border=" + imp.spriteBorder + "  资源路径=" + ResourcePath
                : "[UI 圆角图] 生成成功但读不出 Sprite：" + PngPath);

            AssetDatabase.Refresh();
        }

        /// <summary>到圆角矩形边界的近似有符号距离（内侧为负），和 HudUI 的运行时版本同一套公式。</summary>
        private static float RoundedDistance(int x, int y)
        {
            float fx = x + 0.5f;
            float fy = y + 0.5f;
            float cx = Mathf.Clamp(fx, Radius, Size - Radius);
            float cy = Mathf.Clamp(fy, Radius, Size - Radius);
            float dx = fx - cx;
            float dy = fy - cy;
            return Mathf.Sqrt(dx * dx + dy * dy) - Radius;
        }

        /// <summary>
        /// 诊断：这个 Sprite 到底能不能被三种方式拿到（AssetDatabase / Resources / HudUI）。
        /// Prefab 里存的是"资源引用"，一旦这里拿到 null，Prefab 存进去的就是空引用 ——
        /// 界面会静默变成没圆角的白方块，而且不报错。所以这条诊断必须能跑。
        /// </summary>
        [MenuItem("IronCrown/诊断 UI 圆角图")]
        public static void Diagnose()
        {
            var byPath = AssetDatabase.LoadAssetAtPath<Sprite>(PngPath);
            var byRes = Resources.Load<Sprite>(ResourcePath);
            var byHud = HudUI.RoundedSprite;

            Debug.Log("[圆角图诊断] GUID=" + AssetDatabase.AssetPathToGUID(PngPath)
                      + " | AssetDatabase=" + Describe(byPath)
                      + " | Resources=" + Describe(byRes)
                      + " | HudUI=" + Describe(byHud));
        }

        private static string Describe(Sprite s)
        {
            if (s == null) return "<null>";
            return s.name + "(border=" + s.border + ",tex=" + (s.texture != null ? s.texture.name : "<null>") + ")";
        }
    }
}
#endif
