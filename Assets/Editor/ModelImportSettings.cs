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
        private const string HdFolder = "Assets/Art/UnitsHD/";
        private const string ZeroAdFolder = "Assets/Art/Units0AD/";

        private void OnPreprocessModel()
        {
            var mi = (ModelImporter)assetImporter;

            // 2026-12-14：0 A.D. 的四个兵（Blender 已经拼成一个网格，见 make_0ad_unit.py）。
            //
            // 之前这段**漏了**，四个 FBX 全吃 Unity 默认值，于是踩了两个坑：
            //   · importCameras / importLights 默认 **开** —— prop 的 dae 带进来的相机成了
            //     兵种 Prefab 里的第二台摄像机，那个兵一生成就整屏清成天空色（玩家报"变白"）；
            //   · isReadable 默认 **关** —— `HdUnits.MeasureHeight` 读 `mesh.vertices` 拿到空数组，
            //     运行时日志里一直是"长枪兵 0.00m × 1.00"，归一化等于没做。
            if (assetPath.StartsWith(ZeroAdFolder))
            {
                mi.isReadable = true;                    // MeasureHeight 要读顶点
                mi.importAnimation = true;               // Idle/Walk/Run/Attack 四段
                mi.animationType = ModelImporterAnimationType.Generic;
                // 必须有 Avatar：控制器只决定"播哪段"，把剪辑绑到骨骼上靠 Avatar。
                // 这个工程的默认是 NoAvatar（meta 里 avatarSetup: 0），所以兵一直在滑行。
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importCameras = false;                // ← 白屏的根因
                mi.importLights = false;
                mi.importBlendShapes = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
                mi.globalScale = 1f;
                return;
            }

            // 2026-12-13：高清单位在 Assets/Art/UnitsHD（**不在** Resources，否则 96 MB 进包）。
            // 这段必须在 Folder 判断之前 —— 之前放在后面，分支永远不执行，材质一直是 LegacyImport、
            // 贴图也没导进来，结果就是"白模"。
            if (assetPath.StartsWith(HdFolder))
            {
                // 2026-12-14：改成 true。`HdUnits.MeasureHeight` 要读顶点做归一化，导出包里网格
                // 不可读时 `mesh.vertices` 是空数组 → 身高量成 0 → 缩放留 1.0。实测后果：
                // 0 A.D. 的兵（烘焙时已是目标身高）没事，但 KayKit 的骑兵是原始 3.4 m —— 一个巨人。
                mi.isReadable = true;
                mi.importAnimation = true;
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importCameras = false;
                mi.importLights = false;
                mi.importBlendShapes = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
                mi.globalScale = 1f;
                return;
            }

            if (!assetPath.StartsWith(Folder)) return;

            // 资源点（树/石/矿）要**连材质和贴图一起**导入：它们走 DrawMeshInstanced，
            // 一个批次 = 一个网格 + 一个材质，材质丢了就只剩白模（下面那段默认把材质关掉）。
            if (assetPath.StartsWith(Folder + "Res/"))
            {
                mi.isReadable = true;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.importBlendShapes = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.meshCompression = ModelImporterMeshCompression.Off;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
                mi.globalScale = 1f;
                return;
            }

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
            // 资源点（石/矿）的漫反射贴图是照片扫描件，最近邻会把石面切成马赛克；
            // 调色板才是硬边色块，必须最近邻，否则色块边缘会糊一圈脏色。
            bool resAtlas = assetPath.StartsWith(Folder + "Res/");
            ti.filterMode = resAtlas ? FilterMode.Bilinear : FilterMode.Point;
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