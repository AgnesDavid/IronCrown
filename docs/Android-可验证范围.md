# Android：可验证范围与未实机声明

日期：2026-12-26  
当前版本：0.9.0.272（桌面 Windows x64 本地构建；Android 未构建、未实机）

## 结论

IronCrown 目前没有 Android 运行环境。本机能验证的范围仅限 **平台无关的 Sim 逻辑和桌面侧诊断**；Android 构建、触控输入、ARM 性能、电池/发热、移动端渲染都**未实机验证**，不能声明 Android 性能验收通过。

## 本机事实

- 编辑器：团结 `2022.3.62t10` / Tuanjie 1.9.2。
- `D:\unity\Editer\2022.3.62t10\Editor\Data\PlaybackEngines` 下只有：
  - `WebGLSupport`
  - `WeixinMiniGameSupport`
  - `windowsstandalonesupport`
- **`AndroidPlayer` 模块不存在** → 本机无法构建 APK/AAB，也无法运行 Android 设备测试。
- 项目构建目标是 `StandaloneWindows64`（`Assets/Editor/BuildPlayer.cs`），当前版本产物为 `Build/IronCrown.exe`。

## 输入层缺口（代码事实）

- 全项目 `Assets/Scripts` 下 **没有任何 `Touch` / `Input.touchCount` / `UNITY_ANDROID` / `Application.platform` 分支**。
- `SelectionSystem` 的拖选、点击、右键指令、快捷键全部用 `Input.GetMouseButton*` / `Input.GetKey*` / `Input.mousePosition`。
- 因此即使补上 Android 构建模块，当前 UI 在手机上也没有可用触控操作；必须先设计触控选择（点选/长按/双指缩放/拖框替代）和取消/命令面板。
- 设置面板和 HUD 是 uGUI，理论可复用；但安全区、屏比例、触控命中区域需要真机验证。

## 桌面上可验证的范围

这些测试只在 Windows/SimBench 跑过，不代表 Android：

- Sim 层的确定性逻辑、寻路、经济、AI、风筝/撤退探针（`Tools/SimBench`，当前 42 个模式）。
- 规则/性能档、time dilation、视觉 scaler 的运行逻辑（`PerformanceProfile`、`SimulationPacing`、`VisualQualityScaler`），但性能数据来自桌面 GPU。
- 设置持久化、Player JSON/设置读写、worker 数日志，均为桌面进程内的验证。
- 录像录制/回放验证（桌面文件系统）。

## 未验证/不能在当前环境验证

| 项目 | 状态 |
|---|---|
| Android 安装包构建（Gradle/IL2CPP/签名） | 未验证：缺 AndroidPlayer 模块和 Android SDK/NDK |
| 触控输入、虚拟摇杆/选择面板 | 未实现、未验证 |
| ARM 上的 Jobs/Burst/worker 数 | 未验证 |
| Android GPU 分类、Vulkan/GLES、动态视觉 scaler | 未验证 |
| 电量、发热、内存上限、后台挂起/恢复 | 未验证 |
| 移动端日志/Player JSON 抓取 | 未验证 |
| Android 分辨率/安全区/刘海屏 | 未验证 |

## 未来进入 Android 的最低门槛

1. 安装对应团结版本的 Android Build Support（含 Android SDK/NDK/OpenJDK），并配置 `ANDROID_HOME`。
2. 设计并实现触控输入层；至少覆盖点选、拖选/框选替代、移动/攻击指令、建造放置、取消和法律 UI 面板操作。
3. 配置 Android 架构/IL2CPP，跑一次真机 debug build。
4. 在真机上重跑：启动自检、模拟回放、性能档/worker/time dilation、GPU 探测、日志采集。
5. 重新做帧率和热稳定性测试后，才能把“Android 可验证范围”从本文件升级为实测结论。

## 明确声明

本文件是一次**可验证范围与缺口盘点**，不是 Android 适配完成或性能验收。当前游戏仅桌面 Windows x64 得到构建与回归验证。
