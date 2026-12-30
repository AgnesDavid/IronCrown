# Android：可验证范围与未实机声明

日期：2026-12-30  
当前版本：0.9.0.320（Windows x64 与 Android 均已本地构建并发布到 [Release v0.9.0.320](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.320)；**Android 未实机**）

## 结论

- **已能构建 Android APK**：本机团结 2022.3.62t10 已装 Android Build Support（AndroidPlayer）+ SDK/NDK/OpenJDK，
  `BuildPlayer.BuildAndroidBatch` 用 IL2CPP + ARM64 + 横屏出包。
- **触控层和手机 HUD 已实现**，并通过编辑器里的 `[触摸]` 布局/点击自检；
- **但没有真机或模拟器**：启动、触控手感、ARM 性能、GPU/Vulkan、截屏、安装、发热、安全区都**未实机验证**；
- APK 目前是 **Android Debug 证书签名的 debug 包**（v1/v2 通过 `apksigner`），不是商店发布包；
- 构建产物在 GitHub Release v0.9.0.320：`IronCrown-0.9.0.320-win64.zip` 与 `IronCrown-0.9.0.320-android-arm64.apk`；源码在 main（功能提交 `c495f19da4d0e5d96a60fab9ac10d0329d6c28e5`，随后文档提交）；
- Sim 层本轮未改，SimBench 本轮没有重跑。

## 2026-12-30 本轮产物（0.320）

| 项 | 值 |
|---|---|
| Android APK | `Build/Android/IronCrown.apk`，**68,000,717 bytes**，SHA-256 `9DFCB60A7828FDEAD118D0644F5B7C324864D6232FF26A1A09305CE3D306353F` |
| Android 清单 | `Build/Android/SHA256SUMS.txt` |
| 包名 | `com.DefaultCompany.IronCrown` |
| versionName / code | `0.9.0.320` / `320` |
| 架构 | 仅 `arm64-v8a` |
| 后端 | IL2CPP，托管裁剪 Medium |
| SDK | min 22 / target 34，compileSdk 34 |
| 屏幕 | 横屏（`screenOrientation=0xb` USER_LANDSCAPE），`resizeableActivity=false` |
| 签名 | Android Debug（v1/v2 scheme） |
| 构建 | Android Gradle 83 秒；整次 batch（含着色器/IL2CPP/Gradle）299 秒，构建时人为限制在 8/32 核 |
| Windows | `Build/IronCrown-0.9.0.320-win64.zip`，**79,465,317 bytes**，SHA-256 `976DB2271AC6F6A6B03454E9FF0C010FBFEEE5E7D47E188F2A40ED97D9ED6E0E`；`Build/SHA256SUMS.txt` Verify **91 files match** |

Android 构建日志：`Tools/TestResults/android_build_0.320_d.log`；
Check：`ui_check_0.320_final.log`、`startup_check_0.320_final.log`、`render_check_0.320_final.log`。
完整的工具链安装、着色器变体过滤代码、触控/HUD 代码摘录与踩坑：见 [Android-构建经验-2026-12-30.md](Android-构建经验-2026-12-30.md)。

## 本轮安装的工具链

安装在 `D:\unity\Editer\2022.3.62t10\Editor\Data\PlaybackEngines\AndroidPlayer\`：

- Android Build Support（AndroidPlayer 本体，官方 `TuanjieSetup-Android-Support-for-Editor-2022.3.62t10.exe`，630 MB）
- `SDK/`：`tools`（sdk-tools rev 26.1.1）、`platform-tools` 32.0.0、`build-tools/34.0.0`、
  `platforms/android-33`、`android-34`、`android-35`、`cmdline-tools/6.0`
- `NDK/`：Android NDK r23b
- `OpenJDK/`：OpenJDK 11.0.14.1+1

下载缓存留在项目的 `temp/android_modules`，本轮收尾已删除；需要重建时使用已有安装，无需再下载。

## Android 构建入口

```powershell
Tuanjie.exe -batchmode -nographics -projectPath D:\unity\UnityProjects\IronCrown `
  -executeMethod IronCrown.EditorTools.BuildPlayer.BuildAndroidBatch `
  -logFile D:\unity\UnityProjects\IronCrown\Tools\TestResults\android_build.log
```

- 成功后写出 `Build/Android/IronCrown.apk`；缺 AndroidPlayer 时明确报错并退出 1。
- `BuildPlayer.BumpVersion()` 每次构建最后一段 +1；如果同一轮还出 Windows 包，第二次用环境变量
  `IRONCROWN_KEEP_VERSION=1` 保持同一版本号。
- **Android 着色器变体裁剪（0.320）**：
  - `Standard` 完整变体空间 1,359,872；`Instancing Variants = Keep All` 下有 98,304 个变体；`Strip Unused` 仍有 49,152 个。
  - 新增 `Assets/Editor/AndroidShaderVariantFilter.cs`（`IPreprocessShaders`）：只在 Android 构建时，把 `Standard` 的
    材质特性关键字组合（法线/金属度/视差/细节/自发光/透明混合等）裁掉，保留默认与 `_ALPHATEST_ON` 两种
    （项目里所有模型材质关键字为空；青草/木头资源在运行时 `MakeCutout` 用 `_ALPHATEST_ON`）。
  - 实测裁剪：ForwardBase 49,152→96、ForwardAdd 19,968→156、ShadowCaster 384→24、Deferred 12,288→48。
  - Android 用 `Strip Unused` + `Assets/Resources/ShaderKeepers/` 的 4 个保变体材质
    （`StandardInstancing`、`StandardCutoutInstancing`、`GltfPbrInstancing`、`VatUnitInstancing`）保住运行时
    `new Material` + `enableInstancing` 的 INSTANCING_ON 变体（Spec 见 `AndroidShaderKeepers.cs`）。
  - Android 构建时从 Always Included 移除 `Standard` / `Nature/Terrain/Standard`（仍由 Resources 材质引用带入）；
    Windows 构建仍为 Keep All，并恢复这两个 Always Included——`EnsureRuntimeShaders(forAndroid)` 负责切换。
  - 这次构建在跑 `Standard` 前有 49,152 个变体，`TuanjieShaderCompiler` 32 个进程把 CPU 打到 100%；
    现在 Android 构建的着色器变体已经不爆炸。系统里仍可能出现短暂的编译进程池，建议在构建时限制亲和性/优先级。

## 手机操作（0.320 已实现）

| 手势 | 行为 |
|---|---|
| 单指轻点 | 点自己单位/建筑 = 选中；已选中时点敌人 = 攻击、点资源/自家农田 = 采集、点空地 = 移动 |
| 单指按住拖动 | 平移镜头（手机上不框选） |
| 双指捏合 | 以两指中点为缩放中心 |
| 双指拖动 | 平移镜头 |
| 放置模式单指按住/拖动 | 移动建筑预览；抬手放置（一次一个，不连放） |
| 小地图触摸按下/拖动 | 移动镜头 |
| Android 返回键 | 放置中取消放置；战斗中切换暂停；设置/参数/回放面板关闭；回放中回主菜单 |

- 未实现：长按右键模拟、拖框选、触摸震动反馈、双击全选同类、双指旋转。
- 选择替代：右下角命令卡的「全军」「屏幕内」「农民」按钮。
- 无悬停：手机上没有 hover，头顶标签的「仅选中 / 悬停」模式在触屏上只剩选中/点选后的名字。
- 输入设置：Android 下 `Input.simulateMouseWithTouches = false`（旧鼠标逻辑不响应手指），
  UI 触摸由 `StandaloneInputModule.ProcessTouchEvents()` 独立处理（源码已核对，不依赖鼠标模拟）；
  `TouchController`（执行顺序 50）按 `fingerId` 用 `EventSystem.IsPointerOverGameObject(fingerId)` 屏蔽 UI 起步的触摸。

## 手机 HUD（0.320 已实现，编辑器自检通过，未真机）

- 触摸默认界面大小 **120%**（参考分辨率 **1600×900**）；桌面保持 90%。默认值在 `GameSettings.DefaultUiScaleIndex`。
- 顶栏高 **112** 单位：资源格 5×150、时钟/和平期在左中、右侧 4 个按钮 **124×96**（暂停/速度/设置/主菜单；
  退出和 AI 情报隐藏）。速度按钮打开四档下拉（0.5/1/2/4），手机上不弹输入框。
- 右下角 **4×3 情境命令卡**（`TouchCommandCard`）：12 个按钮 **108×96**，按「无选中 / 已选农民 / 已选部队 /
  已选建筑 / 放置中」切换；卡片标题显示当前选中和训练队列摘要；按钮 3 个为一行，卡片容器 476×362。
- 在 2400×1080（20:9，420dpi）参考上：顶栏按钮 ≈ **57×44 dp**，命令卡按钮 ≈ **49×44 dp**；
  参考分辨率严格为 **1600×900**，缩放 1.20。
- 左下角小地图 200 单位（触摸锚左下）；选中面板从底部移到左上并放大 1.15 倍；桌面命令条/升级栏/键盘提示隐藏；
  桌面两块训练进度面板隐藏，队列摘要并入命令卡标题。
- 启动页触摸布局：开始 520×96、设置/回放 184×96、退出 520×96；地图编辑与键鼠教程入口隐藏。
- 返回键：`SettingsPanel`/`ReplayPanel` 原有 Esc，`TuningPanel` 0.320 新增 Esc 关闭；
  `BattleBootstrap` 触摸下 Escape = 取消放置/切换暂停（回放中仍返回主菜单）。
- **仍然做得不够**：设置/F4/规则/结算/回放面板的窗体与行高仍是桌面设计（设置行 42 单位 ≈ 19 dp，
  设置值按钮 30 单位 ≈ 14 dp），触摸命中偏小；F4（1200×871）刚好放得进 1600×900；
  没有自定义 `Screen.safeArea` 容器（依赖 `androidRenderOutsideSafeArea=0`）；
  地图编辑器未做手机界面（入口隐藏）；小地图/顶栏按钮的触控命中已验证几何，但未真机点按。

## 自检与验证（本轮实跑）

- `UiLayoutCheck` PASS（`ui_check_0.320_final.log`）：原有主题/响应式/面板/布局通过；
  新增 `[触摸]` 段：2400×1080 → 参考 1600×900 缩放 1.20；顶栏 112；按钮 124×96≈57×44dp；
  普通 / 农民 / 放置 / 选中建筑四种情境点击真的走回调；命令卡 4×3 按钮 108×96≈49×44dp；
  小地图左下、选中面板左上、命令卡右下，互不重叠；启动页按钮尺寸；桌面命令条/升级栏/训练面板隐藏。
- `StartupCheck` PASS；`RenderCheck` PASS；工程编译 PASS。
- Android 构建 exit 0；APK 包信息用 `aapt dump badging` 核对：
  `com.DefaultCompany.IronCrown`、versionCode 320、versionName 0.9.0.320、minSdk 22、targetSdk 34、arm64-v8a；
  `apksigner verify` v1/v2 通过（Android Debug 证书）。
- APK `global-metadata.dat` 中能搜到 `TouchController`、`TouchCommandCard`、`DeviceInput`、`TouchTap`、`TouchPlace`。
- **未跑**：Android 真机/模拟器、真机安装启动、帧率/热量/内存、Vulkan/GLES 渲染、触屏手感、SafeArea。
- 编辑器自检结束后注册表用户设置已恢复：血条文字=关闭(2)、显示调试信息=关、正文字体=楷体（ClearBodyFont=0）、
  标签避让=开、结算战报=浅色、界面大小索引=1（90%）；桌面运行不受触摸改动影响。

## 本机/项目事实（2026-12-30）

- 编辑器 `D:\unity\Editer\2022.3.62t10\Editor\Tuanjie.exe`（2022.3.62t10 / Tuanjie 1.9.2）。
- PlaybackEngines 现有 `AndroidPlayer`、`WebGLSupport`、`WeixinMiniGameSupport`、`windowsstandalonesupport`。
- Android APK 是 debug 签名（`CN=Android Debug`）；商店发布需要 release keystore、AAB，以及 targetSdk 达到商店要求。
- Windows zip 89 条目；`Build/SHA256SUMS.txt` 覆盖 Windows payload + zip + Android APK（`Android/SHA256SUMS.txt` 按文件名跳过）。
- Sim 层源码未改；SimBench 本轮未重跑。桌面 Windows 构建与 Android 构建共用同一份 Game/Editor 源码。

## 未验证/不能在当前环境验证

| 项目 | 状态 |
|---|---|
| APK 安装、首次启动、权限/横屏/SafeArea 实际表现 | 未实机 |
| 触控点选/平移/捏合/放置手感、UI 触摸穿透 | 未实机；逻辑与几何自检通过 |
| 运行时实例化变体（Standard / glTF / VatUnit）在 Android GPU 上是否真的画出 | 未实机；保变体资产和构建日志已验证变体存在 |
| ARM 上 Jobs/Burst/worker、20Hz 模拟 + 渲染帧率 | 未测量 |
| Vulkan/GLES3 渲染、`supportsInstancing`、GPU 分类、动态画质 | 未实机 |
| 电量、发热、内存上限、后台挂起/恢复 | 未实机 |
| 移动端日志/Player JSON 抓取 | 未实机 |
| 设置/参数/规则/结算/回放面板的触控命中与滚动 | 未改/未验证（仍是桌面尺寸） |
| 发布签名、AAB、Google Play 包体与 targetSdk 合规 | 未做 |

## 下一步

1. 真机安装 `Build/Android/IronCrown.apk`（debug 签名），检查启动、横屏、SafeArea、HUD 布局、触控操作；
   记录 `Player.log`（含 `SystemInfo`、帧率、内存）。
2. 根据真机反馈调整手机 HUD 的命中/字号/卡片位置；把设置/F4/规则/结算/回放改成手机可滚动/可点的大行。
3. 真机性能：20Hz 模拟、Instancing、Vulkan/GLES3、worker/Burst、热稳定性；再考虑 AAB/发布签名。
4. 复跑 SimBench 与桌面回归（本轮 Sim 未改，但回归基线见 README / 交接文档）。
