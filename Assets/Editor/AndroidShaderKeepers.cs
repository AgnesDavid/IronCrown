#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// Android 用 "Strip Unused" 实例化变体时，运行时用 new Material(shader) + enableInstancing
    /// 创建的材质在构建期看不到 —— 没有材质资产声明"用了实例化"，变体就会被剥掉，
    /// DrawMeshInstanced 静默不画。这里放几个极小的"保变体"材质资产在 Resources 下：
    /// 它们的内容不重要，关键是 enableInstancing = true + 对应关键字，
    /// 让构建把需要的 INSTANCING_ON 变体留下来。
    ///
    /// 覆盖范围（2026-12-30 探针：Resources 里 64 个材质的 shader 关键字全为空）：
    ///   Standard（无关键字）  —— 低模兵/建筑、资源点、调色板建筑、HD 建筑的 Standard 材质
    ///   Standard + _ALPHATEST_ON —— 青草、资源点木头（MakeCutout）
    ///   glTF/PbrMetallicRoughness（无关键字）—— HD 建筑（FingerEmpire）材质
    ///   IronCrown/VatUnit（无关键字）—— 高清兵 VAT 动画批次
    /// </summary>
    public static class AndroidShaderKeepers
    {
        public const string Folder = "Assets/Resources/ShaderKeepers";

        public static void Ensure()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
            {
                if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                    AssetDatabase.CreateFolder("Assets", "Resources");
                AssetDatabase.CreateFolder("Assets/Resources", "ShaderKeepers");
            }

            EnsureMaterial(Folder + "/StandardInstancing.mat", "Standard", null, null, 0f);
            EnsureMaterial(Folder + "/StandardCutoutInstancing.mat", "Standard", "_ALPHATEST_ON", null, 0.35f);
            EnsureMaterial(Folder + "/GltfPbrInstancing.mat", "glTF/PbrMetallicRoughness", null, null, 0f);
            EnsureMaterial(Folder + "/VatUnitInstancing.mat", "IronCrown/VatUnit", null,
                "Assets/Resources/Shaders/IronCrownVatUnit.shader", 0f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void EnsureMaterial(string path, string shaderName, string keyword,
                                           string shaderAssetPath, float cutoff)
        {
            Shader shader = null;
            if (!string.IsNullOrEmpty(shaderAssetPath))
                shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderAssetPath);
            if (shader == null) shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogWarning("[IronCrown] Android 保变体材质找不到 shader：" + shaderName);
                return;
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                mat.name = System.IO.Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(mat, path);
                Debug.Log("[IronCrown] 新建保变体材质：" + path);
            }
            if (mat.shader != shader) mat.shader = shader;
            mat.enableInstancing = true;

            if (keyword != null)
            {
                mat.EnableKeyword(keyword);
                if (keyword == "_ALPHATEST_ON")
                {
                    // 与 BattleBootstrap.MakeCutout 保持一致：让构建看到 _ALPHATEST_ON 关键字
                    mat.SetFloat("_Mode", 1f);
                    mat.SetOverrideTag("RenderType", "TransparentCutout");
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                    mat.SetInt("_ZWrite", 1);
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.renderQueue = 2450;
                    mat.SetFloat("_Cutoff", cutoff);
                }
            }
            EditorUtility.SetDirty(mat);
        }
    }
}
#endif
