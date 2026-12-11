#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// `Assets/Resources/Models/` 下的模型统一按"纯网格"导入（2026-12-10）。
    ///
    /// 为什么必须可读：建筑模型是**运行时拼**的（`BuildingModels` 用 `Mesh.CombineMeshes`
    /// 把墙段/屋顶合成一个网格）。Unity 默认 `Read/Write = Off`，网格数据不在内存里，
    /// 合并时会抛 "mesh is not readable"。这个坑不写在这里，下一个人 100% 会踩。
    ///
    /// 其余几项都是为了这套低多边形资源：不导材质（我们统一用调色板贴图）、
    /// 不导动画/相机/灯光、关网格压缩（低模压缩后转角会塌）、切线不要（用不到法线贴图）。
    /// </summary>
    public sealed class ModelImportSettings : AssetPostprocessor
    {
        private const string Folder = "Assets/Resources/Models/";

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;

            var mi = (ModelImporter)assetImporter;
            mi.isReadable = true;
            mi.importAnimation = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.importTangents = ModelImporterTangents.None;
            mi.globalScale = 1f;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;

            var ti = (TextureImporter)assetImporter;
            // 调色板是硬边色块，必须最近邻；线性过滤会把色块边缘糊成一圈脏色
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = true;
        }

        /// <summary>
        /// 内置曲（CC0）按流式加载：三分钟的歌解压进内存要几十 MB，
        /// 两首就是 70 MB 常驻，纯属浪费。流式只在播放时读一小段。
        /// </summary>
        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Resources/Music/")) return;

            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            s.loadType = AudioClipLoadType.Streaming;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            ai.defaultSampleSettings = s;
            ai.forceToMono = false;
        }
    }
}
#endif