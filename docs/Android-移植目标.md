# Android 移植：可能的目标（2026-12-11；2026-12-30 已开工，0.320–0.327 已出 debug APK）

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
>
> **2026-12-31 0.322**：按 0.321 实机反馈修触摸 HUD 状态行/FPS、倍速直接输入、面板放大 1.5/1.6/1.5/1.35 并按界面大小补偿、
> 常驻「命令 展开」、小地图 80% 物理尺寸补偿、启动页恢复地图编辑并补单指绘制/双指镜头与 4 个快捷大按钮；
> 仍**没有真机**；规则与数据页仍桌面行高；地图编辑器工具栏本体仍紧凑；已发布 Release v0.9.0.322。
>
> **2026-12-31 0.323**：设置下拉随面板放大（`UiDropdown`）；手机镜头 2×2 按钮（左转/右转/俯视+/俯视-）+ 双指旋转；
> 规则与数据页改为全屏 980 宽 + `TouchPanelView` 1.5 倍/返回/纵向滚动；仍**没有真机**；已发布 Release v0.9.0.323。
>
> **2026-12-31 0.324**：地图上树/金矿/石矿在 Android 不可见 → 资源点改用专用 `IronCrown/Resource` 表面着色器
> （不依赖 Standard 实例化变体）+ 逐对象 `Graphics.DrawMesh`，Windows 保持原路径；规则与数据页补自动采集/画面档/手机触控/
> 电脑↔手机互传说明；新增 [回放与地图-电脑手机互传.md](回放与地图-电脑手机互传.md)；仍**没有真机**；已发布 Release v0.9.0.324。
>
> **2027-01-02 0.325**：Android 高清城墙/农场（仅有的两个 FBX 内嵌 Standard 材质）在 HdBuildings 运行时转 glTF/PbrMetallicRoughness
> 并保留实例化；手机面板/小地图取消 UiScale 反向补偿、小地图 260、顶栏恢复 AI 情报按钮并改独立全屏页；
> 游戏内导入导出（Windows 原生对话框 / Android SAF 次级 Activity + AAR）接入回放面板和地图编辑器；
> `Packages/manifest.json` 加回 `com.unity.modules.androidjni`；战斗音乐裁掉尾部静音。仍**没有真机**；已发布 Release v0.9.0.325。
>
> **2027-01-02 0.326**：高清资源按当前外观按需初始化（默认非高清不再加载 HdUnits/HdBuildings；切高清补建）；训练栏文本缓存；
> 新增 `[性能档]` 画质预算日志。实查 0.326 APK 的 QualitySettings 当前档为 **Medium**（Windows 为 Ultra），
> 修正了“Android 仍按 Ultra 跑”的误读；仍**没有真机**；已发布 Release v0.9.0.326。
>
> **2027-01-02 0.327**：移除自合成音乐与 exe 旁 `Music\` 扫描，保留两首 CC0 内置曲；新增自定义音乐库（设置→自定义音乐，
> SAF/文件对话框导入 mp3/ogg/wav，单首 ≤32 MB、最多 32 首，存 `persistentDataPath/Music`）；新增 5 剑击/2 马嘶/1 箭矢 CC0 战斗音效；
> 和平曲裁掉头尾静音（158.59→151.48 s）。AAR 复制上限改读 `maxBytes`（音乐导入 32 MB；默认 16 MB、硬上限 64 MB）。
> **仍没有真机**：SAF 32 MB 实际导入、音频延迟/并发/发热、听感均未验证；0.327 已构建并发布 Release v0.9.0.327。

---

## 0. 一句话结论

| 层 | 能不能直接用 | 说明 |
|---|---|---|
| Sim（世界/寻路/AI/录像） | ✅ 几乎不动 | 纯 C#，不碰 UnityEngine（除了 Vector3 之类的数学类型），SimBench 已经证明它能在引擎外跑 |
| 渲染（`DrawMeshInstanced` 批次） | ⚠️ 要真机验证 | GLES3 支持实例化，但部分 Mali/Adreno 老驱动 `SystemInfo.supportsInstancing = false`，代码里有逐次绘制的回退，但 200 单位会掉帧 |
| 输入 | ⚠️ 0.320–0.327 已有触摸层 | 桌面键鼠路径保留；Android 触摸走 `TouchController` + `SelectionSystem.TouchTap/TouchPlace/TouchBox*`，地图编辑器另走 `MapEditor.UpdateTouch`；0.323 双指旋转 + 左下镜头按钮；0.325 文件导入导出走系统 SAF；0.327 自定义音乐导入走同一 SAF 通道；未实机 |
| 界面 | ⚠️ 手机 HUD 与主要面板已重排 | 手机默认 120%（1600×900）：大顶栏、状态行（空闲农民/FPS）、5×3 命令卡 + 「命令 展开」、倍速输入、镜头按钮、触摸启动页含地图编辑；设置/F4/回放/结算/规则页全屏滚动/返回、设置下拉随面板放大；F4 小输入格与地图编辑器工具栏仍偏小 |
| 打包 | ✅ 0.320–0.327 已出 debug APK | 已装 AndroidPlayer + SDK/NDK/OpenJDK（6,903 MB），IL2CPP + ARM64；0.325 起带 `Assets/Plugins/Android/IronCrownFilePicker.aar`（仅 `INTERNET` 权限）；未真机、未发布签名 |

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
| `MapEditor.cs` | 桌面 `Input.GetMouseButton` 画笔 | 0.322：启动页入口恢复；单指绘制/放置/删对象框选/移对象；双指镜头走 `TouchController.EditorMode`；执行序 60；返回键退出；右下 160×96 快捷大按钮、选中条 600×96；工具栏本体仍紧凑 | 已实现，`[地图编辑器-触摸]` 自检；未真机 |
| `HudUI.cs` | `sizeDelta` 全写死像素 | 0.320/0.321：`TouchCommandCard` 5×3 + 112 高顶栏；0.322：状态行/FPS、倍速输入、命令展开、选中面板下移、SafeArea；0.323：镜头按钮 2×2（100×92）接 `ApplyTouchYaw/Tilt` | 已实现，编辑器自检；未实机 |
| `SettingsPanel` / `TuningPanel` | 当前 1320×660 / 1200×871 窗体 | 0.322：`TouchPanelView` 基准 1.5/1.6 倍（按 120%），`×1.2/UiScale` 自适应（80% → 2.25/2.4）+ 右上返回；设置行 ≈36dp、F4 小格 ≈22dp | 已实现，自检通过；未真机 |
| `ReplayPanel` / `EndPanel` | 980×680 / 1320×800 窗体 | 0.322：同样包进 `TouchPanelView`（1.5 / 1.35 倍，按界面大小补偿）；回放 1470×1020 放进 1600 视口只纵向滚动；回放有返回，结算靠底部按钮 | 已实现，自检通过；未真机 |
| `RulesPage.cs` | 1160×820 固定窗体 + 内部滚动条 | 0.323：触摸模式全屏 980 宽 + `TouchPanelView` 1.5 倍（正文 21、表行 38、单元格 19、列宽铺满 920、纵向滚动、右上返回）；桌面原样 | 已实现，自检通过；未真机 |
| `UiDropdown.cs` | 桌面 32 高/17 号字 | 0.323：`TouchPanelView` 内按面板倍率放大行高/字号/边距/滚动条；无面板触摸下拉按 120% 基准补偿；桌面倍率 1 | 已实现，120%/80% 自检；未真机 |
| `BattleBootstrap.cs` / `Resources/Shaders/IronCrownResource.shader` | 0.323 资源点用 FBX 克隆的 `Standard` + 运行时实例化 | 0.324：Android 资源点改用专用非实例化表面着色器（alpha test），Gold/Wood/Stone 批次强制逐对象 `Graphics.DrawMesh`；Windows 不变；新增 `[资源]` 诊断日志 | 已实现并打进 APK；**待真机** |
| `Assets/Scripts/Game/SafeAreaFitter.cs` | 0.321 新增；0.322 防呆 | 按 `Screen.safeArea` 收锚点；安全区不足屏幕一半回退全屏；输出 `[安全区]` 日志；HUD/标签/小地图/警报/触摸面板滚动区/返回键使用；桌面上等大 | 模拟安全区 + 防呆自检通过；未真机 |
| `RulesPage.cs` | 自带 ScrollRect 的 1160×820 规则页 | 0.323：触摸模式全屏 980 宽 + `TouchPanelView` 1.5 倍、正文 21/表行 38/单元格 19、右上有返回；桌面保持不变 | 已实现，自检通过；未真机 |
| `WindowFit.cs` + 「窗口大小」设置 | 桌面窗口概念 | 手机上这行仍显示，但 Android 是横屏全屏，窗口大小无意义 | 低（未隐藏） |
| `MusicPlayer` / `BgmSynth` | 现场合成 4 分轨 | 手机 CPU 吃不住，默认改成"只用内置曲"（`BgmPcmCache` 缓存仍可用） | 低 |
| `FogOfWar` | 每 0.2 s 上传一张 size² 纹理 | 手机上改成 0.3~0.5 s；地图默认降到 64~96 | 低 |
| `UiLayoutCheck` / `StartupCheck` / `RenderCheck` | 桌面编辑器自检 | 0.321 `[触摸]`/`[触摸面板]`；0.322 状态行/FPS、倍速、展开、小地图、安全区、`[地图编辑器-触摸]`、`[警报]`；0.323 设置下拉 120%/80%、镜头按钮/YawTarget/pitch、规则页手机视图；0.324 规则页手机触控/互传/自动采集说明校验，`RenderCheck` 检查资源专用 shader 存在且 supported；真机日志仍缺 | 部分完成 |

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
| 单指拖动 | 平移镜头 / 框选 / 地图编辑 | 0.321：命令卡「框选」置位后拖动拉框；0.322 地图编辑器里单指改为绘制，双指平移/缩放 |
| 双指捏合 | 缩放 | 缩放到两指中心点（和桌面的"缩放到光标"同一个数学） |
| 双指旋转 | 转 45° | 0.323 已实现：两指连线角度差 → 偏航（0.25°/帧阈值） |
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

设置/F4/回放/结算在 0.321 已通过 `TouchPanelView` 改成**全屏可滚动浏览**；0.322 把放大倍率降到 1.5/1.6/1.5/1.35 并按界面大小自适应；
0.323 规则与数据页也改成全屏 980 宽 + `TouchPanelView`，设置下拉随面板放大；地图编辑器工具栏的大按钮化仍建议后续照做。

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
