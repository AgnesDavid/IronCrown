#if UNITY_EDITOR
using System.IO;
using IronCrown.Game;
using UnityEditor;
using TMPro;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 把顶栏存成 Prefab：`Assets/Resources/UI/TopBar.prefab`。
    /// 和参数面板/选中面板一样，调的是运行时那份 `TopBar.BuildHierarchy`，资源和代码不会走样。
    ///
    /// 命令行：
    ///   Tuanjie.exe -batchmode -nographics -quit -projectPath &lt;项目&gt; \
    ///       -executeMethod IronCrown.EditorTools.TopBarPrefabBuilder.Build -logFile top.log
    /// </summary>
    public static class TopBarPrefabBuilder
    {
        public const string Dir = "Assets/Resources/UI";
        public const string PrefabPath = Dir + "/TopBar.prefab";

        [MenuItem("IronCrown/生成顶栏 Prefab")]
        public static void Build()
        {
            if (!Directory.Exists(Dir)) Directory.CreateDirectory(Dir);

            var root = new GameObject(TopBar.RootName, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            try
            {
                TopBar.BuildHierarchy(root.transform, null);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (asset == null)
            {
                Debug.LogError("[顶栏 Prefab] 生成失败：" + PrefabPath);
                return;
            }

            var rects = asset.GetComponentsInChildren<RectTransform>(true).Length;
            var texts = asset.GetComponentsInChildren<TMP_Text>(true).Length;
            var buttons = asset.GetComponentsInChildren<UnityEngine.UI.Button>(true).Length;
            Debug.Log("[顶栏 Prefab] OK  " + PrefabPath
                      + "  RectTransform=" + rects + "  Text=" + texts + "  Button=" + buttons);
        }
    }
}
#endif
