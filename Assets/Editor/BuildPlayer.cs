#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace IronCrown.EditorTools
{
    /// <summary>
    /// 打包入口。放在 Assets/Editor 下，只参与编辑器编译。
    ///
    /// 这个工程没有场景资源（游戏靠 RuntimeInitializeOnLoadMethod 自启，进任何场景都能跑），
    /// 但 BuildPipeline 至少要一个场景，所以这里顺手把空场景补出来。
    ///
    /// 命令行：
    ///   Tuanjie.exe -batchmode -projectPath &lt;项目&gt; \
    ///       -executeMethod IronCrown.EditorTools.BuildPlayer.BuildWindowsBatch -logFile build.log
    /// </summary>
    public static class BuildPlayer
    {
        private const string SceneFolder = "Assets/Scenes";
        private const string ScenePath = "Assets/Scenes/Main.unity";
        private const string OutputPath = "Build/IronCrown.exe";
        private const string AndroidOutputPath = "Build/Android/IronCrown.apk";

        [MenuItem("IronCrown/构建 Windows 版")]
        public static void BuildWindows()
        {
            bool ok = TryBuild();
            if (!ok) Debug.LogError("[IronCrown] 构建失败");
        }

        /// <summary>批处理入口：跑完直接退出，用退出码告诉外面的脚本成功还是失败。</summary>
        public static void BuildWindowsBatch()
        {
            bool ok = TryBuild();
            EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool TryBuild()
        {
            EnsureScene();
            EnsureRuntimeShaders(false);

            // 诊断构建开关：FrameTimingManager 的 CPU/GPU 帧时间需要 Player Settings 的 Frame Timing Stats。
            // 只有显式设置 IRONCROWN_FRAME_TIMING=1 时才打包启用，避免把诊断开销带进正常版本。
            PlayerSettings.enableFrameTimingStats =
                System.Environment.GetEnvironmentVariable("IRONCROWN_FRAME_TIMING") == "1";

            // 窗口可拉伸：非全屏时玩家拖边缘就能改大小，界面按比例缩放（WindowFit 重算 CanvasScaler）。
            // 引擎默认是**不可**拉伸的 —— 不加这一行，窗口模式只能固定在打包时那个尺寸。
            PlayerSettings.resizableWindow = true;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;

            string version = BumpVersion();

            // ---- 减小包体积（2026-12-11）----
            // 引擎默认的托管裁剪档位是"关"，于是 mscorlib / System.Xml / System.Data / System.Core
            // 整份进包（实测这五个 dll 合计 14 MB）。Medium 会按引用裁剪，只留真正调用到的那部分。
            // 反射用到的程序集在 Assets/link.xml 里显式保住（IronCrown 自己 + TMP）。
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Standalone,
                UnityEditor.ManagedStrippingLevel.Medium);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = OutputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };

            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            Debug.Log(string.Format("[IronCrown] 构建 {0}：{1}，{2} 字节 → {3}",
                summary.result, summary.totalErrors, summary.totalSize, summary.outputPath));

            bool ok = summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
            if (ok)
            {
                WriteManifest();
                // 属性页的版本号要在**编辑器进程之外**补（见 Tools/Version.ps1 头部注释：
                // 编辑器进程里对刚产出的 exe 调 UpdateResource 会返回 1359）。
                Debug.Log("[IronCrown] 下一步记得跑 Tools\\Version.ps1 把版本写进 exe 属性页");
            }
            return ok;
        }

        // ---------------- Android 准备（2026-12-29） ----------------

        /// <summary>
        /// 安卓构建入口。当前机器没有 AndroidPlayer 模块时只给出明确失败信息，不假装能打。
        /// 装了与 Tuanjie 2022.3.62t10 匹配的 Android Build Support 后可直接用：
        ///   Tuanjie.exe -batchmode -nographics -projectPath &lt;项目&gt; \
        ///       -executeMethod IronCrown.EditorTools.BuildPlayer.BuildAndroidBatch -logFile android.log
        /// 这会用 IL2CPP + ARM64 + 横屏 + 安全区（ProjectSettings 里已设）出 APK。
        /// </summary>
        [MenuItem("IronCrown/构建 Android 版（需 AndroidPlayer）")]
        public static void BuildAndroid()
        {
            bool ok = TryBuildAndroid(out string reason);
            if (!ok) Debug.LogError("[IronCrown] Android 构建未完成：" + reason);
        }

        public static void BuildAndroidBatch()
        {
            bool ok = TryBuildAndroid(out string reason);
            if (!ok) Debug.LogError("[IronCrown] Android 构建未完成：" + reason);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool TryBuildAndroid(out string reason)
        {
            reason = string.Empty;
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                reason = "本机没有 AndroidPlayer 模块（PlaybackEngines 只有 WebGL/微信小游戏/Windows），"
                         + "请先安装对应版本的 Android Build Support + SDK/NDK/OpenJDK";
                return false;
            }

            EnsureScene();
            EnsureRuntimeShaders(true);
            AndroidShaderKeepers.Ensure();
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.DefaultCompany.IronCrown");
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Medium);
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)34;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)22;
            string version = BumpVersion();
            int code = 1;
            string[] parts = version.Split('.');
            if (parts.Length >= 4) int.TryParse(parts[3], out code);
            PlayerSettings.Android.bundleVersionCode = Mathf.Max(1, code);
            Debug.Log("[IronCrown] Android 构建配置：包名 com.DefaultCompany.IronCrown，"
                      + "ARM64 / IL2CPP，targetSdk 34，minSdk 22，bundleVersion "
                      + PlayerSettings.bundleVersion + "，versionCode " + PlayerSettings.Android.bundleVersionCode);
            System.IO.Directory.CreateDirectory("Build/Android");

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = AndroidOutputPath,
                target = BuildTarget.Android,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            bool ok = report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
            Debug.Log(string.Format("[IronCrown] Android 构建 {0}：{1}，{2} 字节 → {3}",
                report.summary.result, report.summary.totalErrors, report.summary.totalSize,
                report.summary.outputPath));
            if (!ok) reason = "BuildPipeline 失败（看上面的 summary / 编辑器日志）";
            return ok;
        }

        // ---------------- 版本号 ----------------

        /// <summary>
        /// 每次打包把末段（build）+1，写回**引擎自己的版本字段** `PlayerSettings.bundleVersion`。
        ///
        /// 为什么不另存一个版本文件：引擎已经有这个字段了 —— exe 属性、`Application.version`、
        /// 界面上的显示全读它，再存一份只会两边漂移（第一版就多写了个 `Tools/version.txt`，撤掉了）。
        /// 为什么自增还是得脚本做：团结/Unity 只在 **Android** 上有 `AndroidBundleVersionCode`
        /// 这种"构建号自增"的机制，Windows 平台没有对应项，`bundleVersion` 是个纯字符串。
        /// </summary>
        private static string BumpVersion()
        {
            string current = PlayerSettings.bundleVersion;
            if (string.IsNullOrEmpty(current)) current = "0.9.0.0";

            // 同一轮里先出 Android 再出 Windows 时，第二次构建用 IRONCROWN_KEEP_VERSION=1
            // 保持同一个版本号（两个产物必须同名，否则清单/回放/截图里的版本会打架）。
            if (System.Environment.GetEnvironmentVariable("IRONCROWN_KEEP_VERSION") == "1")
            {
                Debug.Log("[IronCrown] 保持版本：" + current + "（IRONCROWN_KEEP_VERSION=1）");
                return current;
            }

            string[] parts = current.Split('.');
            string semver = parts.Length >= 3
                ? parts[0] + "." + parts[1] + "." + parts[2]
                : "0.9.0";

            int build = 0;
            if (parts.Length >= 4) int.TryParse(parts[3], out build);

            build++;
            string full = semver + "." + build;
            PlayerSettings.bundleVersion = full;
            Debug.Log("[IronCrown] 本次打包版本：" + full + "（已写入 PlayerSettings.bundleVersion）");
            return full;
        }

        // ---------------- 校验清单 ----------------

        /// <summary>
        /// 打包成功后给 Build/ 下所有文件写一份 SHA-256 清单。
        /// 没有证书也能验"这个 exe 有没有被人动过" —— 签名解决的是"谁做的"，清单解决的是"还是不是那个文件"。
        /// </summary>
        private static void WriteManifest()
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(OutputPath);
                if (!System.IO.Directory.Exists(dir)) return;

                var files = System.IO.Directory.GetFiles(dir, "*", System.IO.SearchOption.AllDirectories);
                System.Array.Sort(files, System.StringComparer.OrdinalIgnoreCase);

                var sb = new System.Text.StringBuilder();
                sb.Append("# IronCrown ").Append(PlayerSettings.bundleVersion)
                  .Append("  ").Append(System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append('\n');

                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    for (int i = 0; i < files.Length; i++)
                    {
                        string name = System.IO.Path.GetFileName(files[i]);
                        if (name == "SHA256SUMS.txt") continue;

                        string hash;
                        using (var fs = System.IO.File.OpenRead(files[i]))
                            hash = System.BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();

                        string rel = files[i].Substring(dir.Length).TrimStart('\\', '/');
                        sb.Append(hash).Append("  ").Append(rel).Append('\n');
                    }
                }

                string manifest = System.IO.Path.Combine(dir, "SHA256SUMS.txt");
                System.IO.File.WriteAllText(manifest, sb.ToString());
                Debug.Log("[IronCrown] 已写校验清单：" + manifest);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[IronCrown] 写校验清单失败：" + e.Message);
            }
        }

        /// <summary>
        /// 把运行时靠 Shader.Find 拿的着色器塞进"总是包含"列表。
        ///
        /// 不这么做的话：编辑器里 Shader.Find("Standard") 找得到，打包后就返回 null，
        /// 代码退到 Sprites/Default —— 那个着色器不支持 GPU 实例化，
        /// DrawMeshInstanced 会静默地什么都不画，于是"到处都是地形就是没有兵"。
        /// </summary>
        private static void EnsureRuntimeShaders(bool forAndroid)
        {
            string[] wanted = { "Standard", "IronCrown/Overlay", "IronCrown/Fog", "IronCrown/Shore",
                                "IronCrown/Resource",
                                "Nature/Terrain/Standard" };

            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets == null || assets.Length == 0)
            {
                Debug.LogWarning("[IronCrown] 读不到 GraphicsSettings，跳过着色器包含检查");
                return;
            }

            var so = new SerializedObject(assets[0]);
            var list = so.FindProperty("m_AlwaysIncludedShaders");
            if (list == null) return;

            // 关键：Unity 打包时默认会剥掉"没被任何材质用到"的着色器变体，
            // 而我们的材质是运行时 new 出来的，打包器看不见 —— 于是 INSTANCING_ON 变体被剥掉，
            // Graphics.DrawMeshInstanced 在包里静默地什么都不画（编辑器里一切正常）。
            // 0=Strip Unused 1=Strip All 2=Keep All
            // Windows 继续 Keep All（快、旧行为已验证）。Android 上 Standard 的 Keep All 会编译
            // 98,304 个变体（1,359,872 完整变体空间，CPU 跑几十分钟），所以改成 Strip Unused，
            // 运行时真正用到的实例化变体由 Resources/ShaderKeepers 下的材质资产保住。
            var stripping = so.FindProperty("m_InstancingStripping");
            int wantStripping = forAndroid ? 0 : 2;
            if (stripping != null && stripping.intValue != wantStripping)
            {
                stripping.intValue = wantStripping;
                Debug.Log("[IronCrown] 实例化变体：" + (forAndroid
                    ? "Strip Unused（Android：用 ShaderKeepers 保住运行时实例化变体）"
                    : "Keep All（Windows）"));
            }

            for (int w = 0; w < wanted.Length; w++)
            {
                var shader = Shader.Find(wanted[w]);
                // 项目里的新资源着色器可能还没被 Shader.Find 找到；按路径兜底，确保 Android 构建包含它。
                if (shader == null && wanted[w] == "IronCrown/Resource")
                    shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Resources/Shaders/IronCrownResource.shader");
                if (shader == null)
                {
                    Debug.LogWarning("[IronCrown] 找不到着色器：" + wanted[w]);
                    continue;
                }

                int present = -1;
                for (int i = 0; i < list.arraySize; i++)
                {
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue == shader) { present = i; break; }
                }

                // Android 上 Standard 的完整变体空间是 1,359,872（Keep All 下筛选后仍有 98,304），
                // 光编译它就要几十分钟 CPU。Resources 里的模型材质（*_mat.mat）已经引用 Standard /
                // Nature/Terrain/Standard，构建会从材质带进来；这里不再强行“总是包含”，
                // 让变体空间按材质实际用到的关键字收缩。Windows 保持不变。
                bool skipOnAndroid = forAndroid
                    && (wanted[w] == "Standard" || wanted[w] == "Nature/Terrain/Standard");
                if (skipOnAndroid)
                {
                    if (present >= 0)
                    {
                        list.DeleteArrayElementAtIndex(present);
                        Debug.Log("[IronCrown] Android：移出总是包含着色器（改由材质引用带入）：" + wanted[w]);
                    }
                    continue;
                }
                if (present >= 0) continue;

                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
                Debug.Log("[IronCrown] 已加入总是包含着色器：" + wanted[w]);
            }

            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }

        private static void EnsureScene()
        {
            if (!System.IO.Directory.Exists(SceneFolder)) System.IO.Directory.CreateDirectory(SceneFolder);

            if (!System.IO.File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
                AssetDatabase.Refresh();
            }

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
#endif
