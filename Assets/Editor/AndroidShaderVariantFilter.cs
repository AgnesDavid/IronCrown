#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// Android 构建时裁掉 Standard 着色器里用不到的"材质特性"关键字组合。
    ///
    /// 为什么必须裁：Standard 有 12 组以上的 shader_feature（法线贴图、金属度贴图、视差、细节、自发光…），
    /// 乘以光照/雾/阴影/实例化后，完整变体空间是 1,359,872；即使 Instancing Variants 设成
    /// Strip Unused，非实例化部分仍有 49,152 个变体，8080 核机器上也要十几分钟、APK 还会背着这些废变体。
    ///
    /// 项目里所有模型材质（2026-12-30 探针，Resources 里 64 个材质）关键字都是空：
    ///   - 低模兵/建筑/资源点：Standard，无关键字；
    ///   - 青草、木头资源点：运行时 MakeCutout → Standard + _ALPHATEST_ON；
    ///   - HD 建筑：glTF/PbrMetallicRoughness，无关键字；
    ///   - 高清兵：IronCrown/VatUnit，无关键字。
    /// 所以 Android 的 Standard 只需要保留"默认"和"_ALPHATEST_ON"两种材质关键字组合；
    /// 其余组合（法线/金属度/视差/细节/自发光/透明混合/自发光通道等）全部丢掉。
    /// 光照/阴影/雾/实例化/Lightmap 等关键字不动，由渲染器和 Instancing 设置决定。
    /// </summary>
    public sealed class AndroidShaderVariantFilter : IPreprocessShaders
    {
        private static readonly HashSet<string> Disallowed = new HashSet<string>
        {
            "_NORMALMAP",
            "_METALLICGLOSSMAP", "_METALLICSPECGLOSSMAP", "_SPECGLOSSMAP",
            "_PARALLAXMAP",
            "_DETAIL_MULX2", "_DETAIL_MUL", "_DETAIL_SCALE",
            "_EMISSION",
            "_OCCLUSIONMAP",
            "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A",
            "_ALPHABLEND_ON", "_ALPHAPREMULTIPLY_ON", "_ALPHAMODULATE_ON",
            "_SPECULARHIGHLIGHTS_OFF", "_GLOSSYREFLECTIONS_OFF",
            "_TERRAIN_NORMAL_MAP",
        };

        public int callbackOrder { get { return 0; } }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (shader == null) return;
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) return;
            if (shader.name != "Standard") return;

            int before = data.Count;
            for (int i = data.Count - 1; i >= 0; i--)
            {
                var keywords = data[i].shaderKeywordSet.GetShaderKeywords();
                bool drop = false;
                for (int k = 0; k < keywords.Length; k++)
                {
                    string name = keywords[k].name;
                    if (Disallowed.Contains(name)) { drop = true; break; }
                }
                if (drop) data.RemoveAt(i);
            }
            if (before != data.Count)
            {
                Debug.Log("[IronCrown] Android Standard 变体裁剪："
                          + snippet.passType + " " + before + " → " + data.Count);
            }
        }
    }
}
#endif
