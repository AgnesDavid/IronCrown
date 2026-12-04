#if UNITY_EDITOR
using System.IO;
using IronCrown.Game;
using UnityEditor;
using TMPro;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 把参数面板存成 **Prefab 资源**：`Assets/Resources/UI/TuningPanel.prefab`。
    ///
    /// 关键点：这里调的是运行时那份 `TuningPanel.BuildHierarchy`，**不是另写一套布局**。
    /// 所以 Prefab 和"代码现搭"永远同一个样子；改了代码，重跑一次这个生成器即可同步资源。
    /// 反过来，在编辑器里手调 Prefab 的间距/配色也会直接生效（运行时有 Prefab 就用 Prefab）。
    ///
    /// 存进去的是**结构**：RectTransform、LayoutGroup、LayoutElement、ContentSizeFitter、
    /// Image、Text、Button。存不进去的是**行为**：Button 的 onClick（lambda 不可序列化）
    /// 和字体（`Font.CreateDynamicFontFromOSFont` 是运行时对象）。这两样由
    /// `TuningPanel.Bind()` / `ApplyFont()` 在运行时补 —— 这也是 Prefab 做 UI 的标准分工。
    ///
    /// 命令行：
    ///   Tuanjie.exe -batchmode -nographics -quit -projectPath &lt;项目&gt; \
    ///       -executeMethod IronCrown.EditorTools.TuningPrefabBuilder.Build -logFile prefab.log
    /// </summary>
    public static class TuningPrefabBuilder
    {
        public const string Dir = "Assets/Resources/UI";
        public const string PrefabPath = Dir + "/TuningPanel.prefab";

        [MenuItem("IronCrown/生成参数面板 Prefab")]
        public static void Build()
        {
            if (!Directory.Exists(Dir)) Directory.CreateDirectory(Dir);

            var root = new GameObject(TuningPanel.RootName, typeof(RectTransform));
            try
            {
                // font 传 null：动态字体不能进资源，运行时 ApplyFont 补
                TuningPanel.BuildHierarchy(root.transform, null);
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
                Debug.LogError("[参数面板 Prefab] 生成失败：" + PrefabPath);
                return;
            }

            var rects = asset.GetComponentsInChildren<RectTransform>(true).Length;
            var texts = asset.GetComponentsInChildren<TMP_Text>(true).Length;
            var buttons = asset.GetComponentsInChildren<UnityEngine.UI.Button>(true).Length;
            Debug.Log("[参数面板 Prefab] OK  " + PrefabPath
                      + "  RectTransform=" + rects + "  Text=" + texts + "  Button=" + buttons);
        }
    }
}
#endif
