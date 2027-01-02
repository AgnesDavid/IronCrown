# Android：可验证范围与未实机声明

日期：2027-01-02  
当前版本：**0.9.0.327**（Windows x64 与 Android 均已本地构建并发布到 [Release v0.9.0.327](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.327)；**Android 未实机**）

## 结论

- **已能构建 Android APK**：本机团结 2022.3.62t10 已装 Android Build Support（AndroidPlayer）+ SDK/NDK/OpenJDK，
  `BuildPlayer.BuildAndroidBatch` 用 IL2CPP + ARM64 + 横屏出包。
- **触控层和手机 HUD 已实现**，并通过编辑器里的 `[触摸]` 布局/点击自检；0.323 补下拉/镜头/规则页；0.324 为 Android 资源点加**专用非实例化着色器 + 逐对象 DrawMesh**（修地图上树/金矿/石矿不显示）；0.325 为 Android 高清城墙/农场加 **Standard→glTF 实例化材质兼容**，取消面板/小地图的 UiScale 反向补偿，恢复顶栏 AI 情报入口并改手机全屏页，加入游戏内导入导出（Windows 原生对话框 + Android SAF）；0.326 高清资源改为**按当前外观按需初始化**（默认非高清不再加载 5 个高清兵种/21 个高清建筑 Prefab）、训练栏文本缓存、`[性能档]` 日志补画质预算；0.327 移除自合成音乐（两首内置曲 + 自定义音乐库）、新增 8 个 CC0 战斗音效、和平曲裁掉头尾静音、AAR 复制上限改读 `maxBytes`（音乐导入 32 MB）；
- **0.326 实查 Android 构建实际是 Medium（1 级联/20m/Low 阴影分辨率/无 MSAA）**，不是 Windows/编辑器里的 Ultra；0.327 未改 QualitySettings（`QualitySettings.asset` 平台默认仍 Android:2 / Standalone:5）；
- **但没有真机或模拟器**：启动、触控手感、ARM 性能、GPU/Vulkan、截屏、安装、发热、安全区、SAF 导入、音频延迟/听感都**未实机验证**；
- APK 目前是 **Android Debug 证书签名的 debug 包**（v1/v2 通过 `apksigner`），不是商店发布包；
- 构建产物在 GitHub Release v0.9.0.327：`IronCrown-0.9.0.327-win64.zip` 与 `IronCrown-0.9.0.327-android-arm64.apk`；源码在 main（0.327 代码与文档同一提交后打 tag）；
- 0.327 Sim 仅改事件 `Kind` 为带类型的表现元数据（不改伤害/状态/回放），SimBench 默认全流程 PASS；其余 Sim 未改。

## 2027-01-02 本轮产物（0.327）

| 项 | 值 |
|---|---|
| Android APK | `Build/Android/IronCrown.apk`，**68,130,162 bytes**，SHA-256 `2BCB2CAB0ECFF9822D4502CCA3B88ACDE8FE6B3230069A7D5AD29AD369BD6A04` |
| Android 清单 | `Build/Android/SHA256SUMS.txt` |
| 包名 | `com.DefaultCompany.IronCrown` |
| versionName / code | `0.9.0.327` / `327` |
| 架构 | 仅 `arm64-v8a` |
| 后端 | IL2CPP，托管裁剪 Medium |
| SDK | min 22 / target 34，compileSdk 34 |
| 屏幕 | 横屏（`screenOrientation=0xb` USER_LANDSCAPE），`resizeableActivity=false` |
| 签名 | Android Debug（v1/v2 scheme） |
| 画质档 | 0.327 未改：`QualitySettings.asset` 平台默认 Android:2（Medium）/Standalone:5（Ultra）；0.326 APK 实查 `m_CurrentQuality=2`；`[性能档] 启动` 会打印实际档位 |
| 构建 | Android Gradle 35.5 秒；整次 batch **102 秒**，未限核/未降优先级（0.326 为 79 秒） |
| Windows | `Build/IronCrown-0.9.0.327-win64.zip`，**79,449,972 bytes**，**89 条目**（条目名统一 `/`、无目录条目），SHA-256 `5B8CFD84AB6681FB2FFE5D5DA9ADE94366EF598607C9EE9A14B90C9D08011FD4`；exe 版本资源 0.9.0.327；`Build/SHA256SUMS.txt` Verify **91 files match**（Build.ps1 57 秒） |
| 权限/组件 | 仅 `INTERNET`；`com.DefaultCompany.IronCrown.FilePickerActivity`（exported=false，透明次级 Activity，SAF）；主 Activity 仍是 `UnityPlayerActivity`；`Packages/manifest.json` 含 `com.unity.modules.androidjni`；AAR 重建为 4,322 bytes（读 `maxBytes`） |
| 音频产物 | `global-metadata.dat` 含 `CustomMusic`/`MusicLibraryPanel`/`MapLegacyMusicMode`/`OpenBinary`，`BgmSynth`/`BgmPcmCache` 为 0；资源含 8 个音效（`sword_clash_1..5`/`horse_neigh_1..2`/`arrow_whoosh`）与两首内置曲；`CREDITS.md` 只列来源、不进运行时 |
| 0.327 自检 | compile 14s、`AudioCheck` 23s、`StartupCheck` 65s、`UiLayoutCheck` 44s、`RenderCheck` 28s、`HdBuildingCheck` 13s、`HdUnitCheck` 17s、`HdLazyCheck` 14s 全部 exit 0 / PASS；SimBench 默认 PASS |

Android 构建日志：`Tools/TestResults/android_build_0.327_a.log`；
自检：`compile_0.327_final.log`、`audio_check_0.327_final.log`、`startup_check_0.327_final.log`、`ui_check_0.327_final.log`、`render_check_0.327_final.log`、`hd_building_check_0.327_final.log`、`hd_unit_check_0.327_final.log`、`hd_lazy_check_0.327_final.log`；Android 签名验证 `apksigner_0.327.txt`；Windows 打包 `build_0.327_a.txt`、校验 `verify_0.327_b.txt`；APK 元数据/资源核对 `apk_0.327_aapt.txt`、`apk_0.327_manifest.txt`、`apk_0.327_symbols.txt`、`apk_0.327_audio_scan.txt`；Windows 负载核对 `win_0.327_symbols.txt`。
完整的工具链安装、着色器变体过滤代码、触控/HUD 代码摘录与踩坑：见 [Android-构建经验-2026-12-30.md](Android-构建经验-2026-12-30.md)。

## 上一版产物（0.326，留作历史）

| 项 | 值 |
|---|---|
| Android APK | `Build/Android/IronCrown.apk`，**68,078,133 bytes**，SHA-256 `8FC5BA453E09A7C88717EDA496D6EA2274C2C397FC16A832E22512C3CB4B5069` |
| versionName / code | `0.9.0.326` / `326` |
| 构建 | Android Gradle 24.3 秒；整次 batch **79 秒** |
| Windows | `Build/IronCrown-0.9.0.326-win64.zip`，**79,434,927 bytes**，**89 条目**，SHA-256 `C2320A00AF8D782568CA8683067CC26146B2FB2511F31569149E80DFC72B4A33`；exe 版本资源 0.9.0.326；Verify **91 files match**（Build.ps1 40 秒） |

Android 构建日志：`Tools/TestResults/android_build_0.326_a.log`；Check：`ui_check_0.326_final2.log`、`startup_check_0.326_final2.log`、`render_check_0.326_final2.log`、`audio_check_0.326_final2.log`、`hd_building_check_0.326_final2.log`、`hd_unit_check_0.326_final2.log`、`hd_lazy_check_0.326_final2.log`；签名 `apksigner_0.326.txt`；Windows `build_0.326_a.txt`、`verify_0.326_b.txt`。

## 上一版产物（0.325，留作历史）

| 项 | 值 |
|---|---|
| Android APK | `Build/Android/IronCrown.apk`，**68,066,657 bytes**，SHA-256 `74921D9787696A63F5159E5DDC12F2F4CBF7C85F27EF33363B4BA57A6FE464F4` |
| Android 清单 | `Build/Android/SHA256SUMS.txt` |
| 包名 | `com.DefaultCompany.IronCrown` |
| versionName / code | `0.9.0.325` / `325` |
| 架构 | 仅 `arm64-v8a` |
| 后端 | IL2CPP，托管裁剪 Medium |
| SDK | min 22 / target 34，compileSdk 34 |
| 屏幕 | 横屏（`screenOrientation=0xb` USER_LANDSCAPE），`resizeableActivity=false` |
| 签名 | Android Debug（v1/v2 scheme） |
| 构建 | Android Gradle 18.7 秒；整次 batch **63 秒**（首次带新 AAR 的试构建 140 秒），未限核/未降优先级 |
| Windows | `Build/IronCrown-0.9.0.325-win64.zip`，**79,433,330 bytes**，**89 条目**，SHA-256 `F86B38B253EC3AB21171AB5F95422695584AD2249CC3B7D46E839EEC8C8A9CAD`；exe 版本资源 0.9.0.325；`Build/SHA256SUMS.txt` Verify **91 files match**（Build.ps1 74 秒） |
| 权限/组件 | 仅 `INTERNET`；新增 `com.DefaultCompany.IronCrown.FilePickerActivity`（exported=false，透明次级 Activity，SAF）；主 Activity 仍是 `UnityPlayerActivity`；`Packages/manifest.json` 加回 `com.unity.modules.androidjni` |

Android 构建日志：`Tools/TestResults/android_build_0.325_b.log`；
Check：`ui_check_0.325_final.log`、`startup_check_0.325_final.log`、`render_check_0.325_final.log`、`audio_check_0.325_final.log`、`hd_building_check_0.325_final.log`；Android 签名验证 `apksigner_0.325.txt`；Windows 打包 `build_0.325_a.txt`、校验 `verify_0.325_a.txt`。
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
    现在 Android 构建的着色器变体已经不爆炸。系统里仍可能出现短暂的编译进程池；**不要限核/降优先级**（0.322 限 8/32 核+BelowNormal 拖到 470 秒，0.323 放开后 139 秒；见耗时文档）。

## 手机操作（0.323 已实现）

| 手势 | 行为 |
|---|---|
| 单指轻点 | 点自己单位/建筑 = 选中；已选中时点敌人 = 攻击、点资源/自家农田 = 采集、点空地 = 移动 |
| 单指按住拖动 | 默认平移镜头；命令卡点「框选」后改为拖框选己方单位（命令卡：5×3、15 个 108×96 按钮、卡片 592×362；不拖动取消，拖完自动解除） |
| 双指捏合 | 以两指中点为缩放中心 |
| 双指拖动 | 平移镜头 |
| 双指旋转（0.323） | 两指连线角度变化 → 偏航；变化 <0.25°/帧不转，避免捏合时画面自己歪 |
| 左下镜头按钮（0.323） | 小地图上方 2×2：左转/右转（±22.5°）、俯视+/俯视-（±8°，40°~66°）；随小地图 UiScale 补偿自动下移 |
| 放置模式单指按住/拖动 | 移动建筑预览；抬手放置（一次一个，不连放） |
| 小地图触摸按下/拖动 | 移动镜头 |
| 地图编辑器单指 | 按当前画笔绘制/放置；「删对象」点按选择、拖动框选；「移对象」点选/拖到目标格 |
| 地图编辑器双指 | 平移/捏合缩放（`TouchController.EditorMode` 只保留双指镜头，单指交给 `MapEditor`） |
| Android 返回键 | 地图编辑器打开时先退出编辑器（未保存仍二次确认）；放置中取消放置；战斗中切换暂停；设置/F4/回放面板关闭（面板右上角「返回」同效）；回放中回主菜单 |

- 未实现：长按右键模拟、触摸震动反馈、双击全选同类。
- 右键替代：右下角命令卡按情境提供「全军」「屏幕内」「框选」「攻击」「持续」「撤退」「农民」等按钮；无选中时先点常驻「命令 展开」。
- 无悬停：手机上没有 hover，头顶标签的「仅选中 / 悬停」模式在触屏上只剩选中/点选后的名字。
- 输入设置：Android 下 `Input.simulateMouseWithTouches = false`（旧鼠标逻辑不响应手指），
  UI 触摸由 `StandaloneInputModule.ProcessTouchEvents()` 独立处理（源码已核对，不依赖鼠标模拟）；
  `TouchController`（执行顺序 50）按 `fingerId` 用 `EventSystem.IsPointerOverGameObject(fingerId)` 屏蔽 UI 起步的触摸。

## 手机 HUD 与面板（0.323 已实现，编辑器自检通过，未真机）

- 触摸默认界面大小 **120%**（参考分辨率 **1600×900**）；桌面保持 90%。默认值在 `GameSettings.DefaultUiScaleIndex`。
- 顶栏高 **112** 单位：资源格 5×150、时钟/和平期在左中、右侧 **5 个按钮 104×96**（暂停/速度/AI 情报/设置/主菜单；退出隐藏，0.325 起）。速度按钮打开 **640×270** 输入弹层：40 号输入框（0.25–20）+ 0.5/1/2/4 快捷 + 确定/关闭，可直接填 7.5。
- **顶栏下状态行（0.322 恢复）**：第一行空闲农民/人口/兵种统计（20 号，自动缩字），第二行 FPS/tick/寻路（15 号）；
  「设置→性能→显示调试信息」关时只隐藏第二行。0.321 的触摸布局曾把 `StatusInfo`/`StatusPerf`/`StatusBackdrop`
  整块 `SetActive(false)`，这正是"Android 看不到空闲农民和 FPS"的直接原因。选中面板下移到状态行之下。
- 右下角 **5×3 情境命令卡**（`TouchCommandCard`）：**15** 个按钮（最多显示；无选中时 13 个活跃）**108×96**，
  按「无选中 / 已选农民 / 已选部队 / 已选建筑 / 放置中」切换；卡片标题显示当前选中和训练队列摘要，
  框选待命时显示「框选中…」；卡片容器 **592×362**，展开时底边 y=124。
- **常驻「命令 展开」（0.322）**：无选中时卡片默认收起，右下角常驻 **168×96**「命令 展开」；点开显示无选中 13 个常用按钮；
  选中单位/农民/建筑或进入放置时自动展开；手动收起后不会被 0.1 秒刷新弹回；新一局复位为收起。
- **镜头按钮（0.323）**：`TouchCameraPad` 2×2，4 个 **100×92** 按钮（≈57×53dp），接 `CameraRig.ApplyTouchYaw/ApplyTouchTilt`；
  桌面 Q/E/PageUp/PageDown 保留。自检 YawTarget +22.5/-22.5、pitch 58→66→58，按钮不压小地图/选中面板。
- **下拉随面板放大（0.323，`UiDropdown`）**：在 `TouchPanelView` 内行容器 `42×面板倍率`、Item 高 `(42-2)×倍率`、字号 `17×倍率`，
  内边距/滚动条/最小宽/选项宽一起缩放；120% 设置下拉 Item 60/字号 26，80% Item 90/字号 38；无 `TouchPanelView` 的触摸下拉
  （地图编辑器的选图）按 120% 基准放大、80% 反向补偿；桌面倍率 1 不变。
- 在 2400×1080（20:9，420dpi）参考上：顶栏按钮 ≈ **57×44 dp**，命令卡按钮 ≈ **49×44 dp**；
  参考分辨率严格为 **1600×900**，缩放 1.20。
- 左下角小地图 `TouchBaseSize=260`（0.325 起，取消 UiScale 反向补偿），触摸锚左下，外框固定 **272**；镜头按钮在 y=300。选中面板从底部移到左上并放大 1.15 倍；桌面命令条/升级栏/键盘提示隐藏；桌面两块训练进度面板隐藏，队列摘要并入命令卡标题。
- 启动页触摸布局：开始 520×96、设置/回放/地图编辑各 164×96（总宽 520）、退出 520×96；键鼠教程入口仍隐藏。
  地图编辑入口 0.322 恢复，打开后右下有 160×96 的存盘/试玩/退出/看全图，选中条 600×96。
- **手机面板浏览（0.321 引入；0.325 起取消 UiScale 反向补偿）**：设置（1320×660 ×**1.35**）、F4（1200×871 ×**1.45**）、
  回放（980×680 ×**1.35**）、结算（1320×800 ×**1.22**）、规则 ×1.35、AI 情报 ×1.4（独立 Canvas 全屏页）；一律全屏双向 `ScrollRect`，遮罩吃掉空白点击；
  设置/F4/回放/AI 右上角常驻 180×96「返回」（结算无返回，靠底部按钮）；打开时回到左上。`EffectiveZoom=clamp(base,0.8,3.2)`，
  改“界面大小”会真实改变面板物理尺寸（不再反向补偿）。**0.327 新增自定义音乐面板**（层级 206，8 行可见、可滚动、关闭回设置）。
  回放列表自己的 `ScrollRect` 保留：在列表上拖动滚列表，在标题/边距拖动滚外层。
- **安全区（0.321，`SafeAreaFitter`）**：`HudUI` 把内部建出的元素整体搬进 `SafeArea` 子节点，小地图/头顶标签/警报
  改挂 `HudUI.SafeAreaRoot`；面板滚动区和返回按钮也在安全区内；桌面上该容器与画布等大。仍保留
  `androidRenderOutsideSafeArea=0` 作为第一道保险。自检用 2400×1080、左右各 80px 挖孔验证锚点 0.0333…0.9667。
- 返回键：`SettingsPanel`/`ReplayPanel` 原有 Esc，`TuningPanel` 0.320 新增 Esc 关闭；
  `BattleBootstrap` 触摸下 Escape = 退出地图编辑器/取消放置/切换暂停（回放中仍返回主菜单）。
- 安全区防呆：`SafeAreaFitter.TryComputeAnchors` 对不足屏幕一半的 `Screen.safeArea` 回退全屏（防横屏被报成竖屏尺寸）；
  `Apply` 每次变化输出 `[安全区] 屏幕…安全区…锚点…`。模拟 2400×1080/左右各 80px 挖孔时，顶栏资源左缘与主菜单右缘都在安全区内。
- **规则与数据页手机浏览（0.323；0.325 倍率改 1.35）**：`RulesPage` 触摸模式全屏 **980** 宽面板 + `TouchPanelView`（**1.35 倍**）；
  正文 21 号、表行 **38**、表头 42、单元格 19 号、列宽按 920 等比铺满；整页纵向滚动、右上常驻「返回」；桌面仍是 1160×820 + 固定滚动条。
  0.327 存档页/互传段补自定义音乐说明（约 1601 字，自检 `gameMusicDoc` 校验「自定义音乐」「32MB」）。
- **规则与数据内容（0.324）**：补自动采集/市场/自动列阵/治疗/资源再生/建筑自修/保存回放/画面档；新增「八、手机触控」；
  存档页改为「九、存档与数据位置（电脑↔手机互传）」，补 Android 路径与 `adb push/pull`。
- **Android 资源点（0.324，修地图上看不到树/金矿/石矿）**：资源材质原来从 FBX 克隆 `Standard` + 运行时 `enableInstancing`，PC 正常；
  Android 改为 `Resources/Shaders/IronCrownResource.shader`（alpha test 表面着色器，不依赖实例化）+ `enableInstancing=false`，
  Gold/Wood/Stone 批次在绘制循环里强制逐对象 `Graphics.DrawMesh`；模型缺失时的兜底资源材质也关实例化。Windows 保持原路径。
  Android 构建日志确认 `IronCrown/Resource` 已加入 Always Included、编译 FORWARD/DEFERRED/ShadowCaster 并打进 APK；
  新增 `[资源]` 材质/批次诊断日志（真机每局首帧一次）。**需要真机看日志确认**。
- **仍然做得不够**：
  F4 小输入格 ≈22dp 偏小；地图编辑器工具栏本体仍是桌面紧凑尺寸（约 24–31dp），只有 4 个快捷大按钮与选中条放大；
  SafeArea 只做了容器、防呆与锚点自检，未在真机刘海/圆角屏确认实际表现；顶栏资源格是否被用户看到仍待真机日志确认。

## 自检与验证（0.327 实跑；0.326 及以前记录保留作历史）

- 0.327 全量自检：compile（14s）、`AudioCheck`（23s）、`StartupCheck`（65s）、`UiLayoutCheck`（44s）、`RenderCheck`（28s）、`HdBuildingCheck`（13s）、`HdUnitCheck`（17s）、`HdLazyCheck`（14s）全部 exit 0 / PASS；SimBench 默认 PASS（668s 局、tick 均 0.057ms）。AudioCheck：内置曲 151.48/72.07s、8/8 音效单声道、自定义库导入/重名/坏扩展/空文件/删除/选中/清空/批处理不弹框；UiLayoutCheck：自定义音乐 12 首、点行/回内置/删除/关闭/触摸包裹、规则页 1601 字含自定义音乐/32MB；StartupCheck：音乐档迁移；HdLazy：非高清 1ms、HdUnits 499ms、HdBuildings 31ms。
- 0.327 Android 构建 exit 0（102s，Gradle 35.5s）；`aapt` 核对 `0.9.0.327 / 327`、minSdk 22 / targetSdk 34、arm64-v8a、**仅 `INTERNET` 权限**；清单含 `FilePickerActivity`（exported=false），主 Activity 仍 `UnityPlayerActivity`；`apksigner verify` v1/v2 退出 0；`global-metadata.dat` 含 `CustomMusic`/`MusicLibraryPanel`/`MapLegacyMusicMode`/`OpenBinary`，旧的 `BgmSynth`/`BgmPcmCache` 为 0；APK 资源含 8 个音效与两首内置曲。0.327 Windows `Build.ps1` 57s；zip 79,449,972 bytes / 89 纯文件（正斜杠、无目录条目）；`Verify.ps1` **91 files match**；exe 版本 0.9.0.327；旧 0.326 zip 与 Android Burst 调试目录已删。
- **0.327 未跑**：Android 真机、SAF 实际导入 32 MB 音乐、Windows 原生对话框实际点击、音频听感/和平曲循环接缝；以下 0.326 及更早为历史事实。

- 0.326 全量自检：compile（14s）、`UiLayoutCheck`（18s，含训练文本缓存断言与 `[导入导出]` PASS）、`StartupCheck`（17s）、`RenderCheck`（13s）、`AudioCheck`（15s）、`HdBuildingCheck`（13s）、`HdUnitCheck`（14s）、新增 `HdLazyCheck`（13s）全部 PASS。0.326 训练缓存：稳定帧 5 次更新重建 0 次，加队列/推进计时当帧重建 2 次；HdLazyCheck：非高清 0ms（各次 0–4ms）不建组件，HdUnits 约 0.34–0.39s，HdBuildings 约 0.02–0.07s，切回非高清 0ms 复用组件。
- 0.326 Android 构建 exit 0（79s，Gradle 24.3s）；`aapt`：`0.9.0.326 / 326`、minSdk 22 / targetSdk 34、arm64-v8a、**仅 `INTERNET` 权限**；清单含 `FilePickerActivity`（exported=false），主 Activity 仍 `UnityPlayerActivity`；`apksigner verify` v1/v2 退出 0；`global-metadata.dat` 含 `QualityBudgetDescription`/`EnsureHdRenderersForCurrentStyle`/`TrainingTextBuilds`/`BarracksOrdinal`；APK 内 `globalgamemanagers` 的 QualitySettings 当前档 = **Medium**，Windows 构建 = **Ultra**。
- 0.326 Windows `Build.ps1` 40s（编译 37s）；zip 89 条目 / 79,434,927 bytes（条目名统一 `/`、无目录条目）；`Verify.ps1` **91 files match**；exe 版本 0.9.0.326；旧 0.325 zip 与 Android Burst 调试目录已删。
- **0.326 未跑**：Android 真机、Windows 原生文件对话框、Android SAF 实际流程；HdLazyCheck 只在编辑器批处理，训练缓存只测字符串重建次数。以下 0.325/0.324 细节是历史事实。

- 0.325 全量自检：compile（13s）、`UiLayoutCheck`（17s，含 `[导入导出]` PASS、AI 全屏页、缩放不反向补偿、规则页 1550 字且游戏内导入导出说明齐）、`StartupCheck`（13s）、`RenderCheck`（16s）、`AudioCheck`（14s，内置战斗曲 72.07s / 和平曲 158.59s）、`HdBuildingCheck`（14s，Farm 6 个 + Wall 1 个 Standard 材质转 glTF 成功）全部 PASS。
- 0.325 Android 构建 exit 0（63s，Gradle 18.7s）；`aapt` 核对 `0.9.0.325 / 325`、minSdk 22 / targetSdk 34、arm64-v8a；`aapt dump badging` **只有 `INTERNET` 权限**；清单含 `FilePickerActivity`（exported=false），主 Activity 仍为 `UnityPlayerActivity`；`apksigner verify` v1/v2 退出 0；APK `classes.dex` 含 `FilePickerActivity`；`global-metadata.dat` 含 `PortableFiles`/`MapTransfer`/`ReplayTransfer`/`ProseTouch`/`IronCrownResource`；APK 数据含 `IronCrown/Resource`。
- 0.325 APK 的两个音乐 `.resource`：battle 2,340,164 bytes（0.324 为 2,533,300）、peace 3,136,496 bytes；Windows `resources.resource` 5,476,660 bytes（0.324 为 5,669,796）。
- 0.325 Windows 构建 74s；zip 89 条目 / 79,433,330 bytes；`Verify.ps1` **91 files match**；exe 版本 0.9.0.325；旧 0.324 zip 与 Android Burst 调试目录已删。
- **0.325 未跑**：Android 真机/Windows 原生文件对话框/Android SAF 实际选择与返回；高清城墙/农场需真机切「建筑外观=高清」确认。下面的 0.324 及更早自检细节是历史事实。

- `UiLayoutCheck` PASS（`ui_check_0.324_final.log`）：原有主题/响应式/面板/布局通过；
  `[触摸]`：2400×1080 → 参考 1600×900 缩放 1.20；顶栏 112；按钮 124×96≈57×44dp；普通/农民/放置/选中建筑
  四种情境点击走回调；命令卡 5×3、15 按钮、容器 592×362、108×96≈49×44dp；框选按钮置位后真实世界拖框选中
  **4 个己方单位**；取消框选不清当前选择；2400×1080/80px 挖孔安全区锚点与资源/主菜单均在内；小地图/选中面板/命令卡互不重叠；
  0.322 新增：状态行含「空闲农民」与「FPS(1s)」且都在顶栏下浅纸底板上、关调试后第二行收起；倍速弹层 640×270/输入字号 40、
  直接输入 7.5 与 ×2 快捷都走 `OnSpeed`；命令卡默认收起→点「命令 展开」出现 13 个按钮→选中建筑→收起；小地图 80% 外框 312。
  `[触摸面板]`：四张窗体以 1.5/1.6/1.5/1.35 放大，80% 时变 2.25/2.4/2.25/2.025，返回关闭、设置重开回左上、回放只纵向滚动。
  0.323 新增：设置「阴影」下拉在 120% 为 Item 60/字号 26、80% 为 Item 90/字号 38；规则页 TouchPanelView ×1.5、数据行 38/字号 19、
  正文约 807 字、可滚到底、返回可关；`[触摸]` 新增镜头按钮 4 个与 YawTarget ±22.5°、pitch 58→66→58，80% 时按钮随小地图下移到 y=340。
  新增 `[地图编辑器-触摸]`：手机编辑器可打开，单指把 (32,32) 草画成水，160×96 快捷按钮齐；
  `[警报]`：调试行开（横幅顶 519 / 状态条底 520）与关（540 / 546）都不重叠。
  0.324 规则页新增「手机触控」「电脑↔手机互传」「空闲农民自动采集」说明校验，桌面与触摸规则页均 PASS。
- `StartupCheck` PASS；`RenderCheck` PASS（新增 `IronCrown/Resource` shader 存在/supported）；工程编译 PASS。
- Android 构建 exit 0；APK 包信息用 `aapt dump badging` 核对：
  `com.DefaultCompany.IronCrown`、versionCode 324、versionName 0.9.0.324、minSdk 22、targetSdk 34、arm64-v8a；
  `apksigner verify --verbose --print-certs` 退出 0（Android Debug 证书，v1/v2）。
- APK 数据里能搜到 `IronCrown/Resource`（`globalgamemanagers` / `globalgamemanagers.assets.split2` / `tuanjie_builtin_extra`），
  `global-metadata.dat` 中能搜到 `ProseTouch`、`IronCrownResource` 等；
  证明构建最终用的是新代码（不是首遍编译失败时的旧程序集）。
- **未跑**：Android 真机/模拟器、真机安装启动、帧率/热量/内存、Vulkan/GLES 渲染、触屏手感、真机 SafeArea。
- PlayerPrefs 两条路径要分开：批处理编辑器用 `HKCU\Software\Unity\UnityEditor\DefaultCompany\IronCrown`，
  Windows 构建版用 `HKCU\Software\DefaultCompany\IronCrown`。参数面板关闭会 `Tunables.Save()`；
  `TouchPanelPass` 现在先 `Load()` 并在 finally 备份/恢复，本轮清掉了编辑器侧测试遗留的 155 个 Tunables 键；
  构建版路径的 155 个键未被批处理自检改动。

## 本机/项目事实（2026-12-31）

- 编辑器 `D:\unity\Editer\2022.3.62t10\Editor\Tuanjie.exe`（2022.3.62t10 / Tuanjie 1.9.2）。
- PlaybackEngines 现有 `AndroidPlayer`、`WebGLSupport`、`WeixinMiniGameSupport`、`windowsstandalonesupport`。
- Android APK 是 debug 签名（`CN=Android Debug`）；商店发布需要 release keystore、AAB，以及 targetSdk 达到商店要求。
- Windows zip 89 条目（纯文件、无目录条目）；`Compress-Archive` 会多出 2 个目录条目，要用 `ZipArchive` 逐文件添加才能复现旧结构。
  `Build/SHA256SUMS.txt` 覆盖 89 个 Windows payload + zip + Android APK = 91 项（`Android/SHA256SUMS.txt` 按文件名跳过）。
- 打包前先删 `Build/Android/IronCrown_BurstDebugInformation_DoNotShip`（`Build.ps1` 不管 Android 子目录），旧版 zip 也要删，否则会进清单。
- 模块与缓存占用：AndroidPlayer **6,903 MB**（约 6.7GB），加 Gradle 缓存 361MB + `Library/Bee/Android` 1,273MB 约 **8.5GB**；
  0.327 构建耗时 102 秒（Gradle 35.5 秒），Windows 57 秒；0.326 为 79/40 秒，0.325 为 63/74 秒，0.324 为 109/54 秒。详见 [Android-构建耗时与占用-2026-12-31.md](Android-构建耗时与占用-2026-12-31.md)。
- 0.327 Sim 仅改事件 `Kind`（表现元数据），SimBench 默认已重跑 PASS；0.326 当时未改、未重跑。桌面 Windows 构建与 Android 构建共用同一份 Game/Editor 源码。

## 未验证/不能在当前环境验证

| 项目 | 状态 |
|---|---|
| APK 安装、首次启动、权限/横屏/SafeArea 实际表现 | 未实机；安全区只用模拟安全区量过锚点 |
| 触控点选/平移/捏合/放置手感、UI 触摸穿透 | 未实机；逻辑与几何自检通过 |
| 运行时实例化变体（Standard / glTF / VatUnit）在 Android GPU 上是否真的画出 | 未实机；保变体资产和构建日志已验证变体存在 |
| 地图资源点（树/金矿/石矿）在 Android 上是否可见（0.324 修复） | **未实机**；已改成专用 `IronCrown/Resource` 着色器 + 逐对象 `DrawMesh`，APK 已确认包含该着色器；真机看 `[资源]` 日志判断批次/材质 |
| 高清城墙/农场（0.325 修复） | **未实机**；只有「建筑外观=高清」走 HdBuildings，Android 上把 Farm/Wall 的 FBX Standard 材质转成 glTF/PbrMetallicRoughness（保留实例化）；真机看 `[高清建筑] Android 材质兼容` 日志；其它档位不在此路径 |
| 高清资源按需初始化 / 训练栏缓存（0.326） | **未实机**；HdLazyCheck 只在编辑器批处理测初始化耗时（非高清 0–4ms；HdUnits 0.34–0.39s；HdBuildings 0.02–0.07s），训练缓存只用 UiLayoutCheck 验证“稳定帧不重建、变化当帧刷新”；真机内存/进局时间/FPS 和 GC 未测 |
| Android 实际画质档（0.326 实查） | APK 内 `m_CurrentQuality=2` = Medium；Windows 构建 = Ultra；真机实际运行仍以 `[性能档] 启动` 日志为准（该行会打印档位/平台/级联/阴影距离/阴影分辨率/MSAA） |
| 游戏内导入导出（0.325） | 逻辑/纯文本校验/重名/BOM/槽位/MapPreset 自检 PASS；Android APK 已确认 `FilePickerActivity` 类、清单条目、仅 INTERNET 权限；**Windows 原生对话框、Android SAF 实际选择/保存/返回未手动验证** |
| 0.327 音频与自定义音乐 | **未实机**；`AudioCheck`/`UiLayoutCheck`/`StartupCheck` 验证了两首内置曲、8 个 CC0 音效、32 首/32 MB 限制、重名/删除/回退/迁移；真机 SAF 导入 32 MB 音乐、AudioSource 并发/延迟/发热、马嘶/剑击/和平曲接缝听感未测；0.327 自定义音乐复用同一 SAF 通道（32 MB） |
| ARM 上 Jobs/Burst/worker、20Hz 模拟 + 渲染帧率 | 未测量 |
| Vulkan/GLES3 渲染、`supportsInstancing`、GPU 分类、动态画质 | 未实机 |
| 电量、发热、内存上限、后台挂起/恢复 | 未实机 |
| 移动端日志/Player JSON 抓取 | 未实机 |
| 设置/F4/回放/结算/规则页的触控命中与滚动、下拉放大 | 0.323 已实现并自检；0.324 规则页补内容；0.325 取消 UiScale 反向补偿、面板缩小约 10%、AI 情报独立全屏页；**未真机**；80% 时物理目标更小，F4 小输入格仍偏小 |
| 顶栏资源格/空闲农民/FPS 状态行实际可见性 | 代码与自检已确认状态行恢复、资源格在安全区内；**用户实机反馈仍待确认**；真机看 `Player.log` 的 `[安全区]` 行 |
| 地图编辑器触控与工具栏 | 入口/单指绘制/双指镜头/4 个快捷大按钮已实现并自检；工具栏本体仍紧凑，**未真机** |
| 手机镜头旋转/俯仰按钮与双指旋转 | 按钮回调、YawTarget、pitch 在自检中验证；实机手感/误触未验证 |
| 发布签名、AAB、Google Play 包体与 targetSdk 合规 | 未做 |

## 下一步

1. 真机安装 `Build/Android/IronCrown.apk`（debug 签名），检查启动、横屏、SafeArea、HUD 布局、顶栏资源/空闲农民/FPS 状态行、
   倍速输入、命令展开、面板浏览、**界面大小 120%/80% 实际缩放、小地图大小、AI 情报全屏页、规则页新内容**、小地图、地图编辑器；
   重点看**地图上的树/金矿/石矿、高清城墙/农场是否出现**，抓 `adb logcat -s Unity` 的 `[性能档] 启动`（画质=Medium/…）、`[高清] 按需初始化`、`[资源]`、`[高清建筑] Android 材质兼容`、`[安全区]`、`SystemInfo`、帧率、内存。
   同时手动验证回放面板「导入回放/导出」、地图编辑器「导 入/导 出」与设置→自定义音乐（32 MB 内 mp3/ogg/wav）的 Windows 对话框和 Android SAF 流程，听剑击/马嘶/箭矢与和平曲循环接缝。
2. 根据真机反馈调整手机 HUD/面板的命中/字号；F4 小输入格与地图编辑器工具栏再放大。
3. 真机性能：先确认 Android Medium 下的阴影开/关、自动画质开/关、非高清路径进局与内存；再评估是否加移动端画质预设、资源点恢复实例化。随后看 20Hz 模拟、Instancing、Vulkan/GLES3、worker/Burst、热稳定性；再考虑 AAB/发布签名。
4. 复跑 SimBench 与桌面回归（本轮 Sim 未改，但回归基线见 README / 交接文档）。
