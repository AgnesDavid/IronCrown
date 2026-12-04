#if UNITY_EDITOR
using System.IO;
using IronCrown.Game;
using UnityEditor;
using TMPro;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 把选中面板存成 Prefab：`Assets/Resources/UI/SelPanel.prefab`。
    ///
    /// 和参数面板同理：调的是运行时那份 `SelPanel.BuildHierarchy`，
    /// 所以资源与代码同形；改了代码重跑一次即可，反过来在编辑器里调位置/配色也直接生效。
    ///
    /// 命令行：
    ///   Tuanjie.exe -batchmode -nographics -quit -projectPath &lt;项目&gt; \
    ///       -executeMethod IronCrown.EditorTools.SelPanelPrefabBuilder.Build -logFile sel.log
    /// </summary>
    public static class SelPanelPrefabBuilder
    {
        public const string Dir = "Assets/Resources/UI";
        public const string PrefabPath = Dir + "/SelPanel.prefab";

        [MenuItem("IronCrown/生成选中面板 Prefab")]
        public static void Build()
        {
            if (!Directory.Exists(Dir)) Directory.CreateDirectory(Dir);

            var root = new GameObject(SelPanel.RootName, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            try
            {
                SelPanel.BuildHierarchy(root.transform, null);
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
                Debug.LogError("[选中面板 Prefab] 生成失败：" + PrefabPath);
                return;
            }

            var rects = asset.GetComponentsInChildren<RectTransform>(true).Length;
            var texts = asset.GetComponentsInChildren<TMP_Text>(true).Length;
            Debug.Log("[选中面板 Prefab] OK  " + PrefabPath + "  RectTransform=" + rects + "  Text=" + texts);
        }
    }
}
#endif
