# Android 移植：可能的目标（2026-12-11；2026-12-30 已开工，0.320/0.321 已出 debug APK）

> 定位和"联机"一样：**不是计划内的活，是一个可能的目标**。
> 这份文件只回答两件事：真要做的话需要改什么、哪些地方一定会卡住。
> 结论先说：**能移植**，但工作量约等于"重做一遍输入层 + 界面层"；
> 模拟层（`Assets/Scripts/Sim`，纯 C#、能在引擎外跑 SimBench）和渲染层基本不用动。
>
> **2026-12-29 更新**：不是“尚未开工”了——配置与入口已准备：只允许横屏、close safe-area、
> ARM64/IL2CPP、Android 裁剪 Medium、Android 包名；`BuildPlayer.BuildAndroidBatch` 已加。
> 当时本机仍无 AndroidPlayer/SDK/NDK/OpenJDK。
>
> **2026-12-30 更新**：本机已装 Tuanjie Android Build Support + SDK/NDK/OpenJDK，0.320 已出 debug APK
> （`Build/Android/IronCrown.apk`，68 MB，ARM64/IL2CPP，versionCode 320）；触控层（单指点选/下令、
> 拖平移、双指捏合、放置拖拽）、手机 HUD（情境命令卡/大顶栏/启动页/返回键）已实现并有编辑器自检；
> **仍未真机验证**；0.320 当时设置/F4/规则/结算/回放面板仍是桌面行高、没有 SafeArea 容器（这些在 0.321 已补框选/手机面板/安全区，规则页仍桌面）。
> 构建产物已发布 [Release v0.9.0.320](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.320)（Windows zip + Android arm64 APK）；完整过程、代码摘录与踩坑见
> [Android-构建经验-2026-12-30.md](Android-构建经验-2026-12-30.md)。最新状态以 [Android-可验证范围.md](Android-可验证范围.md) 为准。
>
> **2026-12-30 同日 0.321**：补上触控框选（5×3 命令卡 + 世界拖框）、设置/F4/回放/结算的手机全屏滚动/放大/返回
> （`TouchPanelView`）、HUD 与面板安全区容器（`SafeAreaFitter` + `SafeAreaRoot`）；仍**没有真机**；
> 规则与数据页仍是桌面行高；地图编辑器仍无手机 UI；已发布 Release v0.9.0.321。

---

## 0. 一句话结论

| 层 | 能不能直接用 | 说明 |
|---|---|---|
| Sim（世界/寻路/AI/录像） | ✅ 几乎不动 | 纯 C#，不碰 UnityEngine（除了 Vector3 之类的数学类型），SimBench 已经证明它能在引擎外跑 |
| 渲染（`DrawMeshInstanced` 批次） | ⚠️ 要真机验证 | GLES3 支持实例化，但部分 Mali/Adreno 老驱动 `SystemInfo.supportsInstancing = false`，代码里有逐次绘制的回退，但 200 单位会掉帧 |
| 输入 | ⚠️ 0.320/0.321 已有触摸层 | 桌面键鼠路径保留；Android 触摸走 `TouchController` + `SelectionSystem.TouchTap/TouchPlace/TouchBox*`，未实机 |
| 界面 | ⚠️ 手机 HUD 与主要面板已重排 | 手机默认 120%（1600×900）：大顶栏、5×3 情境命令卡、触摸启动页；设置/F4/回放/结算已有全屏滚动/放大/返回；规则页仍桌面行高 |
| 打包 | ✅ 0.320/0.321 已出 debug APK | 已装 AndroidPlayer + SDK/NDK/OpenJDK，IL2CPP + ARM64；未真机、未发布签名 |

---

## 1. 三件不可回避的事

| 项 | 现状 | Android 上必须 |
|---|---|---|
| 脚本后端 | Windows 用 Mono（`MonoBleedingEdge` 8.9 MB） | **IL2CPP**（ARM64/发布必须；旧说法“Android 不支持 Mono”不准确），需要 NDK，构建从 45 秒变成 3~10 分钟；ProjectSettings 已设 Android=IL2CPP、ARM64 |
| 输入 | 鼠标 + 键盘 | 触摸手势层：点选 / 框选 / 命令卡按钮替代右键 / 双指缩放 / 双指平移（长按右键未实现） |
| 界面 | 1920×1080 固定像素 | SafeArea（刘海/挖孔）+ 横屏锁定 + 手机 DPI，按钮 ≥44 dp，HUD 要紧凑版 |

---

## 2. 逐项改动清单（按文件）

| 文件 | 现在 | 要改成什么 | 风险 |
|---|---|---|---|
| `Assets/Editor/BuildPlayer.cs` | 0.319 加 `BuildAndroid/BuildAndroidBatch` 与守卫；0.320 已用 AndroidPlayer 出 debug APK | 已验证 IL2CPP/ARM64/横屏/VersionCode 出包；发布签名、AAB、targetSdk 合规、真机仍待做 | 低 |
| `Assets/Scripts/Game/KeyBindings.cs` | 11 个动作绑键位 | 触摸层绕过键位；外部键盘仍可用（未单独做手机键位 UI） | 低 |
| `CameraRig.cs` / `TouchController` | 鼠标 + 键盘 | 0.320：单指拖平移、双指捏合缩放、双指拖平移（`MobileInput.cs`）；没有双指旋转/双击回正 | 已实现，未实机 |
| `SelectionSystem.cs` | `Input.GetMouseButton` 点选/框选 | 0.320：轻点选择/下令、放置单指拖动抬手放置；0.321：命令卡「框选」置位后世界拖框（`TouchBoxBegin/Update/End`）；长按右键仍未做 | 已实现主干，未实机 |
| `HudUI.cs` | `sizeDelta` 全写死像素 | 0.320/0.321：`TouchCommandCard` 5×3 情境命令卡 + 112 高顶栏，桌面命令条/升级栏/训练面板在触摸下隐藏；HUD 元素搬进 `SafeArea` | 已实现，编辑器自检；未实机 |
| `SettingsPanel` / `TuningPanel` | 当前 1320×660 / 1200×871 窗体 | 0.321：`TouchPanelView` 全屏双向滚动 + 2.2/2.4 倍放大 + 右上返回；设置行 ≈42dp、F4 小格 ≈33dp | 已实现，自检通过；未真机 |
| `ReplayPanel` / `EndPanel` | 980×680 / 1320×800 窗体 | 0.321：同样包进 `TouchPanelView`（2.2 / 2.0 倍放大）；回放有返回，结算靠底部按钮 | 已实现，自检通过；未真机 |
| `Assets/Scripts/Game/SafeAreaFitter.cs` | 0.321 新增 | 按 `Screen.safeArea` 收锚点；HUD/标签/小地图/警报/触摸面板滚动区/返回键使用；桌面上等大 | 模拟安全区自检通过；未真机 |
| `RulesPage.cs` | 自带 ScrollRect 的 1160×820 规则页 | 仍是桌面行高；未包 `TouchPanelView`、无返回按钮 | **未做** |
| `WindowFit.cs` + 「窗口大小」设置 | 桌面窗口概念 | 手机上这行仍显示，但 Android 是横屏全屏，窗口大小无意义 | 低（未隐藏） |
| `MusicPlayer` / `BgmSynth` | 现场合成 4 分轨 | 手机 CPU 吃不住，默认改成"只用内置曲"（`BgmPcmCache` 缓存仍可用） | 低 |
| `FogOfWar` | 每 0.2 s 上传一张 size² 纹理 | 手机上改成 0.3~0.5 s；地图默认降到 64~96 | 低 |
| `UiLayoutCheck` / `StartupCheck` | 桌面编辑器自检 | 0.320 `[触摸]`；0.321 扩充 `[触摸]`（5×3 命令卡、框选、安全区）+ 新增 `[触摸面板]`（四面板滚动/放大/返回/重开回左上）；真机日志仍缺 | 部分完成 |

---

## 3. 渲染：先验证这一条，再谈其它

`DrawMeshInstanced` 是整套渲染的地基（96 个批次一次画完）。手机上：

- `SystemInfo.supportsInstancing` 在 GLES3.0 上通常是 `true`，但 **Mali-4xx / 老 Adreno** 有 false 的实例；
- 代码里已有回退（`useInstancing=false` 时逐次 `Graphics.DrawMesh`），但 200+ 单位会从 60 fps 掉到 20~30；
- 真机第一件事：把现有的 `[DIAG]` 行扩成 `graphicsDeviceType / supportsInstancing / maxTextureSize / processorCount`，打一次日志。

省电/省性能的开关（手机上建议默认打开）：软阴影关闭或只保留建筑阴影、雾效密度减半、`teammatch` 那种 200 单位的场景别做默认。

---

## 4. 触屏 RTS 的手势方案（按主流移动 RTS 的惯例）

| 手势 | 行为 | 备注 |
|---|---|---|
| 轻点 | 选择单位 / 建筑 | 需要"点选容差"（手指比鼠标粗，判定半径要放大到 ~1.5 格） |
| 单指拖动 | 平移镜头 | 0.321 实现：命令卡「框选」置位后拖动拉框，不拖动取消，拖完自动解除（比长按更不容易误触） |
| 双指捏合 | 缩放 | 缩放到两指中心点（和桌面的"缩放到光标"同一个数学） |
| 双指旋转 | 转 45° | 可选，默认关 |
| 长按（0.35 秒） | 右键命令（移动/攻击/采集） | 必须有震动或高亮反馈 |
| 双指轻点 | 取消选择 | |

**RTS 在手机上最大的坑是命令精度**：选中单位后点地面，建议先显示落点圈、抬手才确认（"两段式下令"），
否则一局里会误操作十几次。这一条不做，P1 就不算过。

---

## 5. 界面：400 多个 UI 物体怎么办

现状是"1920×1080 参考分辨率 + 写死像素"，手机上（6 寸横屏 ≈ 2400×1080 物理像素）会有两个问题：
字太小、按钮太密。

两个方案，推荐 A：

- **A. 保持 1920×1080 参考分辨率**，把 `UiScale` 默认给 0.75~0.8，再单独做一版"紧凑命令条 / 单行资源栏 / 小地图 140 px"；
  桌面和手机共用一套布局代码，只是参数不同。
- **B. 手机单独一套 1280×720 参考 + 专用布局**：效果最好，但要维护两套界面。

设置面板/F4/回放/结算在 0.321 已通过 `TouchPanelView` 改成**全屏可滚动浏览**（放大 + 返回键，见上表）；
规则与数据页仍建议后续照做。

---

## 6. 包体：Android 的压力更大

| 平台 | 上限 | 我们的现状 |
|---|---|---|
| Google Play（AAB） | 单包 150 MB | Win64 当前 zip 约 79.5 MB（旧文 56.7 MB 已过时；Build 目录约 245 MB） |
| Google Play（APK） | 100 MB | 同上 |

Android 会额外带 IL2CPP 运行时（每架构 ~10 MB）和 NDK 产物，所以**必须先做体积优化**：
托管裁剪（第十三轮已做，Medium）、ASTC 纹理压缩、音频降码率。
中文那套 SDF 字体图集现在是 1024²，手机上要 2048² 才够清晰 —— 这一项会明显加体积，
常见做法是首包只带 3500 常用字，其余按需下载。

---

## 7. 分阶段路线

| 阶段 | 目标 | 验收标准 | 预估 |
|---|---|---|---|
| P0 | 真机能启动、能看到地图和单位 | 日志里有 `SystemInfo` + `[启动] …`；帧率 ≥25 | 1~2 天 |
| P1 | 能用手指打完一局 1v1 | 选择 / 移动 / 训练 / 建造 / 升级全链路走通，误操作可接受 | 3~5 天 |
| P2 | 手感与性能 | 200 单位 30 fps；HUD 不挡视野；发热可控 | 1~2 周 |

---

## 8. 现在就能做的准备（不改功能、不影响桌面）

1. **把输入读取收口到一个 `InputRouter`**：桌面实现照旧，先把"哪里读鼠标、哪里读键盘"集中到一处，
   将来加触摸只是多一个实现，不用满工程找 `Input.`；
2. **HUD 里的写死像素逐步换成"相对参考分辨率的常量"**（现在 `makeText` 那些 1740、26、14 都是裸数字）；
3. **DIAG 行扩成 `SystemInfo` 全量**（一行日志，零风险，真机一跑就知道行不行）；
4. **音频默认值按"手机省电"设计**（合成曲默认关，用 `BgmPcmCache` 的内置曲）。

---

## 9. 不要做的事

- 不要用 Mono 后端打 ARM64 Android/发布包（ARM64 需要 IL2CPP；旧说法“引擎完全不支持 Mono”不准确）；
- 不要指望 1920 参考分辨率原封不动搬到手机上（字会小到看不清）；
- 不要在没真机的情况下承诺"能跑" —— `supportsInstancing` 和帧率只能真机验证；
- 不要为了手机把桌面操作改差（`KeyBindings` 和鼠标逻辑保留，触摸走旁路）。
