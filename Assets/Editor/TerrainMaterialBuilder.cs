using System.IO;
using UnityEditor;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 把团结自带 Terrain 着色器固化成 Resources 里的材质。
    /// 运行时 Terrain 如果只靠默认材质，打包后着色器可能被剥离，结果山体整个不画。
    /// 这个材质被 Resources 引用后，打包一定带着 Terrain 着色器。
    /// </summary>
    public static class TerrainMaterialBuilder
    {
        private const string AssetPath = "Assets/Resources/Shaders/TerrainDefault.mat";

        public static void Run()
        {
            string[] names =
            {
                "Nature/Terrain/Standard", "Nature/Terrain/Diffuse", "Terrain/Standard",
            };
            Shader shader = null;
            for (int i = 0; i < names.Length && shader == null; i++)
                shader = Shader.Find(names[i]);
            if (shader == null)
            {
                Debug.LogError("[TerrainMaterial] 找不到团结 Terrain 着色器，无法生成材质");
                EditorApplication.Exit(1);
                return;
            }

            Directory.CreateDirectory("Assets/Resources/Shaders");
            AssetDatabase.DeleteAsset(AssetPath);
            var mat = new Material(shader) { name = "TerrainDefault" };
            AssetDatabase.CreateAsset(mat, AssetPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[TerrainMaterial] 生成 " + AssetPath + "，shader=" + shader.name);
            EditorApplication.Exit(0);
        }
    }
}
