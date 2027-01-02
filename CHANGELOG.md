# IronCrown Changelog

版本号规则：`0.x.y.<build>`。`ProjectSettings.asset` 的 `bundleVersion` 是唯一版本源；
每次 `Tools\Build.ps1` 增加最后一段，写入 exe 版本资源，并重建 `SHA256SUMS.txt`。
发布 tag 用 `v<版本号>`；每次发布同时记录在这里和 `README.md` / `docs/交接-新会话必读.md`。
不要另外维护一份手写 VERSION 文件（两份必然漂移）。

## AI 调研（2026-12-22）

- 记录 0 A.D. Petra、OpenRA、Spring RTS 的 AI 可借鉴点，见 docs/AI-开源参考与借鉴.md。

## 0.9.0.327 (2027-01-02, 移除合成音乐/自定义音乐库/CC0 战斗音效/和平曲裁剪/文档瘦身，本地构建/已推 GitHub/已发布 Release v0.9.0.327)

- **移除合成音乐**：删除 `BgmSynth.cs`/`BgmPcmCache.cs`、PCM 缓存自检与 `StartupCheck.FillCache`；`MusicPlayer` 改为两首内置 CC0 曲（`Resources/Music/peace-bards-tale`、`battle-medieval`）按和平/交战/攻城切换并交叉淡化；不再扫描 exe 同级 `Music\`，不再生成 `bgm_v1.pcm`。本机 `Music\Croatian Rhapsody.mp3` 与 `bgm_v1.pcm` 已删除。
- **自定义音乐**：`CustomMusic` + `MusicLibraryPanel`（层级 206）；库目录 `persistentDataPath/Music`，mp3/ogg/wav，最多 32 首、单首 ≤32 MB，重名 `-2`；设置底部「自定义音乐」入口；点行选用、导入、删除、改用内置曲；`MusicMode` 3 档（内置曲/自定义音乐/关闭音乐），`Schema` 4，旧 5 档用 `MapLegacyMusicMode` 迁移。导入走 `PortableFiles.OpenBinary`（Windows 对话框/Android SAF；批处理不弹框）；AAR 复制上限读 `maxBytes`（音乐 32 MB；默认 16 MB/硬上限 64 MB）。
- **战斗音效**：`Resources/Audio/Sfx` 新增 8 个 CC0 单声道 WAV（5 剑击/2 马嘶/1 箭矢；来源见 `CREDITS.md`）；`SfxManager` 按 Sim 事件播，剑击 0.07 s / 箭矢 0.08 s / 马嘶 2.2、1.4、1.5 s 冷却，UI/建造/训练/警报仍合成；Sim 事件 `Kind` 只作表现元数据，SimBench 默认 PASS。
- **和平曲裁剪**：`peace-bards-tale.mp3` 取 2.20–153.60 s，0.02 s 淡入 + 0.5 s 余弦淡出，192 kbps CBR + 原 ID3，3,810,344→3,635,759 bytes，SHA-256 `927B23C2F80262210656E136796DDA31EC6F4D201D99E0026BEE5D0282069022`；原文件备份 `backups/Music/`（不推送）。首可闻 22.5 ms / 尾 150.98 s / 接缝 0 / 峰值 0.711（文件层；未人工试听）。
- **调研**：`docs/音频设计调研-2027-01-02.md`（0 A.D. SoundGroup 多变体/3D/状态化音乐；其音频 CC BY-SA 3.0、代码 GPL，未复用）。
- **文档瘦身**：`AGENTS.md` 8,104→4,569 bytes；`tuanjie-engine/SKILL.md` 63,856→14,956 bytes（旧全文归档）；交接 348,010→20,380 bytes（旧全文归档 `docs/archive/交接-至0.326-原文.md`）；新增 `docs/上下文与文档瘦身方案-2027-01-02.md`。
- **自检**：compile / `AudioCheck` / `StartupCheck` / `UiLayoutCheck` / `RenderCheck` / `HdBuildingCheck` / `HdUnitCheck` / `HdLazyCheck` 全 PASS；SimBench 默认 PASS。
- **构建**：Android batch **102 s**（Gradle 35.5 s）；APK **68,130,162 bytes**，SHA-256 `2BCB2CAB0ECFF9822D4502CCA3B88ACDE8FE6B3230069A7D5AD29AD369BD6A04`（0.9.0.327/327；仅 INTERNET、`FilePickerActivity` exported=false、v1/v2 debug 签名）；Windows `Build.ps1` **57 s**；zip **79,449,972 bytes** / 89 纯文件，SHA-256 `5B8CFD84AB6681FB2FFE5D5DA9ADE94366EF598607C9EE9A14B90C9D08011FD4`；`Verify.ps1` **91 files match**；旧 0.326 zip 与 Android Burst 调试目录已删。
- **未验证**：Android 真机（SAF 32 MB 音乐导入、音频延迟/并发/发热、触控、SafeArea、资源 shader）、Windows 原生对话框实际点击、和平曲试听/循环接缝；无 AAB/发布签名。详见 [音频设计调研](docs/音频设计调研-2027-01-02.md)、[上下文瘦身方案](docs/上下文与文档瘦身方案-2027-01-02.md)、[Android 可验证范围](docs/Android-可验证范围.md)。

## 0.9.0.326 (2027-01-02, 高清资源按需初始化/训练栏文本缓存/纠正 Android 实际画质档，本地构建/已推 GitHub/已发布 Release v0.9.0.326)

- **画质档实证纠正**：0.325 建议文档误把 Android 当成 Ultra；0.326 构建后直接查 APK/`globalgamemanagers`：**Android `m_CurrentQuality=2` = Medium（1 级联/20m/Low 阴影分辨率/无 MSAA），Windows=5 Ultra（4 级联/150m/High/2× MSAA）**。新增 `PerformanceProfile.QualityBudgetDescription()`，`[性能档] 启动` 日志打印实际画质档与预算；本轮不盲降 Android 画质，先补真机基线。`docs/性能优化建议-2027-01-02.md` 的 P1 依据已更正。
- **高清资源按需初始化**：`LoadWorld` 不再无条件创建 HdUnits/HdBuildings；新增 `EnsureHdRenderersForCurrentStyle()`，只在当前外观用到高清时创建，运行中切高清由 `ApplyRenderStyle()` 补建，切回非高清保留组件并 `SetWorld` 复位。HdBuildings 探测对象在编辑器批处理里用 `DestroyImmediate`。新增 `HdLazyCheck`：非高清不建组件（0–4 ms）；HdUnits 初始化约 0.34–0.39 s；HdBuildings 约 0.02–0.07 s（编辑器批处理实测，不是真机）；默认/低配玩家进局、重开、回放、编辑器读盘少加载 5 个高清兵种（含 VAT）与 21 个高清建筑 Prefab。**不是 FPS 提升**。
- **训练栏文本缓存**：`HudUI` 训练面板/主城面板/其他兵营小按钮的标题、时间、队列按缓存键重建；稳定帧不再每帧拼字符串。`UiLayoutCheck`：稳定帧 5 次更新重建 0 次，加队列+推进计时当帧重建 2 次，标题/队列/时间即时刷新；保留 `TrainingTextBuilds` 诊断计数。TMP 赋值与建筑扫描仍在每帧，未测 GC/FPS。
- **未改**：Android 资源点仍专用 shader + 逐对象 `DrawMesh`；Auto 画质仍 2 档全关阴影、未加中间档；A*/AI/20Hz tick/Sim 未动，SimBench 未重跑。
- **自检**：compile / `UiLayoutCheck` / `StartupCheck` / `RenderCheck` / `AudioCheck` / `HdBuildingCheck` / `HdUnitCheck` / 新增 `HdLazyCheck` 全 PASS；Android APK `apksigner` v1/v2；仅 `INTERNET` 权限、`FilePickerActivity` exported=false。
- **构建**：Android batch **79 s**（Gradle 24.3 s）；Windows `Build.ps1` **40 s**；APK **68,078,133 bytes**，SHA-256 `8FC5BA453E09A7C88717EDA496D6EA2274C2C397FC16A832E22512C3CB4B5069`；Windows zip **79,434,927 bytes** / 89 条目，SHA-256 `C2320A00AF8D782568CA8683067CC26146B2FB2511F31569149E80DFC72B4A33`；`Verify.ps1` **91 files match**；旧 0.325 zip 与 Android Burst 调试目录已删。
- **发布/未验证**：代码+文档同一提交后打 tag/Release [v0.9.0.326](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.326)。**未验证**：Android 真机（内存/进局耗时/帧率/画质）、Windows 原生文件对话框、Android SAF；无 AAB/发布签名；Sim 未改、SimBench 未重跑。

## 0.9.0.325 (2027-01-02, Android 高清城墙/农场材质兼容/手机 UI 缩放与 AI 情报/游戏内导入导出/战斗音乐去尾部静默，本地构建/已推 GitHub/已发布 Release v0.9.0.325)

- Android 城墙/农场：`HdBuildingCheck` 确认高清建筑只有 Farm(6 个材质) 与 Wall(1 个) 是 FBX 内嵌 `Standard`；Android 上 `HdBuildings` 在构建 Variant 时把它们转成 `glTF/PbrMetallicRoughness`（贴图/颜色/金属/粗糙度/Cull 全搬、`enableInstancing=true`），继续走 `DrawMeshInstanced`，不改逐对象；转换失败自检 FAIL。Windows 保持 Standard。仅「建筑外观=高清」档生效。
- 手机 UI：`TouchPanelView` 取消 UiScale 反向补偿，倍率 1.35/1.45/1.35/1.22/1.35 + AI 1.4；`Minimap.TouchBaseSize` 200→260 且取消补偿；顶栏恢复 AI 情报按钮（5 个 104×96，AI 情报在手机上改为独立 Canvas 全屏滚动页 + 返回）；修改“界面大小”现在会真实改变面板/小地图/顶栏物理尺寸。`UiLayoutCheck` 更新并新增 AI 全屏页与导入导出检查。
- 游戏内导入导出：新增 `PortableFiles`（Windows `comdlg32` 原生对话框；Android AAR 透明次级 Activity + SAF，复制到 app 私有目录 + 状态轮询，无需存储权限、不替换主 Activity）、`MapTransfer`、`ReplayTransfer`。地图编辑器加「导 入」「导 出」（桌面第三行 + 手机 3×2 快捷按钮），回放面板每行加「导出」、底部加「导入回放」。校验含 2 MiB/16 MiB 上限、BOM、魔数、尺寸白名单、内嵌地图与开局规模覆盖；地图进第一个空槽并保持 `MapPreset` 下标，回放重名自动 `-2`；不静默覆盖旧图。AAR 源码 `Tools/AndroidPlugin/`，产物 `Assets/Plugins/Android/IronCrownFilePicker.aar`；`Packages/manifest.json` 加回 `com.unity.modules.androidjni`。APK 仅 `INTERNET` 权限，`FilePickerActivity` exported=false，dex 含该类。
- 音乐：`battle-medieval.mp3` 尾部 7.20 秒低于 -50 dBFS；Blender WAV 中转裁到 72.0 秒 + 0.5 秒余弦淡出（3,158,907→2,882,916 bytes）；构建后 `resources.resource` 5,669,796→5,476,660 bytes；`AudioCheck` 新增内置曲时长检查（battle 72.07 秒、peace 158.59 秒）。和平曲开头/结尾静音未改。
- 自检：compile / `UiLayoutCheck`（含 `[导入导出]` PASS）/ `StartupCheck` / `RenderCheck` / `AudioCheck` / `HdBuildingCheck` 全 PASS；APK `apksigner verify` v1/v2 退出 0。
- 构建：Android batch **63s**（Gradle 18.7s；首次带 AAR 140s）；Windows `Build.ps1` **74s**；APK **68,066,657 bytes**，SHA-256 `74921D9787696A63F5159E5DDC12F2F4CBF7C85F27EF33363B4BA57A6FE464F4`（0.9.0.325/325）；Windows zip **79,433,330 bytes** / 89 条目，SHA-256 `F86B38B253EC3AB21171AB5F95422695584AD2249CC3B7D46E839EEC8C8A9CAD`；`Verify.ps1` **91 files match**；旧 0.324 zip 与 Android Burst 调试目录已删；本地原音乐备份在 `backups/Music/battle-medieval.orig.mp3`。
- 发布：代码+文档同一提交，随后打 tag/Release [v0.9.0.325](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.325)。**未验证**：Android 真机、Windows 原生文件对话框、Android SAF 真实流程；高清城墙/农场需真机 HD 档确认；F4 小输入格、地图编辑器工具栏仍偏小；无 AAB/发布签名；Sim 未改，SimBench 未重跑。性能建议见 `docs/性能优化建议-2027-01-02.md`。

## 0.9.0.324 (2026-12-31, Android 资源点可见性修复/规则与数据页更新/回放与地图电脑手机互传，本地构建/已推 GitHub/已发布 Release v0.9.0.324)

- Android 资源点：资源点材质从 FBX 克隆 Standard + 运行时实例化，PC 正常但 Android 树/金矿/石矿不可见。新增 `Resources/Shaders/IronCrownResource.shader`（alpha test 表面着色器，不依赖实例化）；Android 上资源材质改用该 shader、关实例化，Gold/Wood/Stone 批次强制逐对象 `Graphics.DrawMesh`；兜底资源材质也关实例化。Windows 保持 Standard + `DrawMeshInstanced`。
- 诊断：`[资源] gold/wood/stone 材质 shader=… tex=… instancing=…`；`[资源] Android 资源批次 金/树/石/节点总数/模型/专用shader/useInstancing/supportsInstancing/gfx/render` 每局首帧一次。
- 规则与数据页：补自动采集/市场/自动列阵/治疗/资源再生/建筑自修/保存回放/画面档；新增「八、手机触控」；存档页改为「九、存档与数据位置（电脑↔手机互传）」并补 Android 路径与 `adb push/pull`。`SettingsPass` 校验四类说明。
- 互传：新增 `docs/回放与地图-电脑手机互传.md`；PC/Android 的 `replays/*.icr`、`custom_maps/mapN.txt`、`names.txt` 路径与 USB/adb 步骤；当前无游戏内导入/导出按钮。
- 自检：compile PASS；`UiLayoutCheck` PASS；`StartupCheck` PASS；`RenderCheck` PASS（`IronCrown/Resource` 存在且 supported）；APK `apksigner verify` 退出 0。
- 构建：Android batch 109s（Gradle 33.1s），APK 68,233,509 bytes，SHA-256 `E6B53E794F0BD3A159AD78A40EB29C1221E1204540E40EA2157D86EC4293C56E`（0.9.0.324/324）；Windows zip 79,609,163 bytes / 89 条目，SHA-256 `EEE8F6EF9DC75B5C400D032A308616E1FD2ADCAB3E77F152F40E99B421D502BB`；Verify **91 files match**；旧 0.323 zip 与 Android Burst 已删；exe 版本 0.9.0.324。
- 发布：代码+文档同一提交，随后打 tag/Release [v0.9.0.324](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.324)。**Android 未真机**；资源修复/规则页内容需真机确认；F4 小输入格、地图编辑器工具栏仍偏小；无 AAB/发布签名；Sim 未改，SimBench 未重跑。

## 0.9.0.323 (2026-12-31, 手机下拉缩放/镜头旋转与俯仰/规则页手机浏览/构建耗时与占用调研，本地构建/已推 GitHub/已发布 Release v0.9.0.323)

- 下拉菜单：`UiDropdown` 在 `TouchPanelView` 内按面板倍率放大（行容器 42×倍率、字号 17×倍率，内边距/滚动条/最小宽同步）；120% 设置下拉 Item 60/字号 26，80% Item 90/字号 38；无面板的触摸下拉按 120% 基准放大、80% 反向补偿；桌面倍率 1 不变。编辑器模式下清旧选项用 `DestroyImmediate`，避免自检量到旧 Item。
- 手机镜头：`HudUI` 左下小地图上方新增 2×2 按钮 左转/右转/俯视+/俯视-（100×92；随小地图 UiScale 补偿自动下移）；`CameraRig.ApplyTouchYaw/ApplyTouchTilt`；`BattleBootstrap` 接 ±22.5° 与 ±8°；`TouchController` 双指旋转按角度差累计偏航（0.25°/帧阈值）。桌面 Q/E/PageUp/PageDown 不变。
- 规则与数据页：触摸模式全屏 980 宽 + `TouchPanelView` 1.5 倍（正文 21、表行 38、表头 42、单元格 19、列宽按 920 等比铺满、整页纵向滚动、右上返回）；桌面仍 1160×820 + 固定滚动条。
- 调研：AndroidPlayer 6,903 MB（Variations 3,291 / NDK 2,474 / SDK 740 / OpenJDK 223 / Tools 161 / 其它 14）；加 Gradle 缓存 361 MB 与 `Library/Bee/Android` 1,273 MB 约 8.5 GB；Tuanjie 全局缓存 2.8 GB 为 2026-06 既有。0.322 的 470s 源于当时将 Tuanjie 限到 8/32 核 + BelowNormal 及主机争用，不是 PowerShell/打包入口；0.323 放开后 Android 139s（Gradle 40.6s，daemon 27s；任务集合同为 73/28/45），Windows 108s。详见 `docs/Android-构建耗时与占用-2026-12-31.md`。
- Windows 隔离：Android 着色器过滤/保变体只对 Android；`EnsureRuntimeShaders(false)` 恢复 `m_InstancingStripping=2`；触摸路径全由 `DeviceInput.IsTouch` 分支；0.323 Windows 重建且四项检查 PASS。
- 自检：compile PASS；`UiLayoutCheck` PASS（设置下拉 120%/80%、镜头按钮与 YawTarget/pitch、80% 按钮跟随、规则页手机视图、桌面规则页）；`StartupCheck` PASS；`RenderCheck` PASS；APK `apksigner verify` 退出 0。
- 构建：APK `Build\Android\IronCrown.apk` 68,031,375 bytes，SHA-256 `F9E520A8410B759B8944CBC3AEE4E79C777A045F6690A3E92C883DF10EDBB785`（0.9.0.323/323）；Windows zip 79,484,402 bytes/89 条目，SHA-256 `E0D36AA6C854DC589395A7068D99F842F9F06779901D07452786031CC04BE561`；Verify **91 files match**；旧 0.322 zip 与 Android Burst 调试目录已删；exe 版本 0.9.0.323。
- 发布：代码+文档同一提交，随后打 tag/Release [v0.9.0.323](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.323)。**Android 未实机**；地图编辑器工具栏仍紧凑；F4 小输入格约 22dp；无 AAB/发布签名；Sim 未改，SimBench 未重跑。

## 0.9.0.322 (2026-12-31, 修 0.321 反馈：触摸状态行/FPS/倍速输入/面板缩放/展开按钮/小地图/地图编辑触控 + Windows 警报避让，本地构建/已推 GitHub/已发布 Release v0.9.0.322)

- 触摸 HUD 状态行：0.321 在触摸布局里整块隐藏了 `StatusInfo`/`StatusPerf`/`StatusBackdrop`，且 `RefreshDebugInfo` 写了 `ShowDebugInfo && !_touchHud`，导致手机看不到空闲农民行和 FPS 行；现在两行都显示（信息 20 号、调试 15 号、自动缩字），选中面板下移到状态行以下，状态条右侧不再为升级列留 190。顶栏 5 个资源格在安全区内且数字非空有自检。
- 安全区：`TryComputeAnchors` 对不足屏幕一半的 `Screen.safeArea`（横屏被报成竖屏等异常）回退全屏；`Apply` 输出 `[安全区] 屏幕…安全区…锚点…` 真机日志；模拟 2400×1080/左右 80px 挖孔下验证资源左缘/主菜单右缘都在安全区内。
- Windows 警报：横幅从固定 `-94` 改为 `HudUI.AlertBannerTopY`（调试行开 `-121`、关 `-100`，高 46→44），不再压 FPS 行；AI 情报面板 `-146`→`-168`，底边仍离左下选中面板 2px。自检分别在调试行开/关时验证不重叠。
- 倍速输入：手机顶栏速度按钮改为 640×270 弹层（40 号输入框 0.25–20 + 0.5/1/2/4 快捷 + 确定/关闭），回车/完成/点空白可提交；桌面输入框保留。自检直接输入 7.5、点 ×2 均走 `OnSpeed`。
- 手机面板缩放：`TouchPanelView` 基准 2.2/2.4/2.2/2.0 → **1.5/1.6/1.5/1.35**（按 120% 界面），`EffectiveZoom = 基准 × 1.2 / UiScale`（80% → 2.25/2.4/2.25/2.025）；物理大小约 36/27/39/40dp，默认 120% 即可正常浏览；回放 1470×1020 放进 1600 视口只纵向滚动。
- 命令卡：默认收起，右下常驻 168×96「命令 展开」；点开显示无选中 13 个常用按钮；选中/放置自动展开；手动收起后不被刷新弹回；新局复位；卡片移到 `-18,124`。
- 小地图：触摸按 `200 × 1.2 / UiScale` 反向补偿（120% 外框 212、80% 外框 312，物理大小与 0.320 一致），桌面不变。0.321 变小是界面大小 80% 导致单位变小，不是小地图代码改过。
- 地图编辑器：启动页恢复入口（设置/回放/地图编辑三枚 164×96）；新增单指绘制/放置/选择/移动触摸路径，双指平移缩放走 `TouchController.EditorMode`；`MapEditor` 执行序 60；Android 返回键退出；右下 160×96 存盘/试玩/退出/看全图、选中条 600×96；触摸提示去掉右键/Delete；工具栏本体仍紧凑。
- 自检：compile PASS；`UiLayoutCheck` PASS（新增 `[触摸]` 状态行/FPS/资源/倍速/展开/小地图/安全区内容、`[地图编辑器-触摸]`、`[警报]` 开/关断言）；`StartupCheck` PASS；`RenderCheck` PASS；APK `apksigner verify` 退出 0（v1/v2）。
- 构建：APK `Build\Android\IronCrown.apk` 68,025,685 bytes，SHA-256 `B6902485613F774661D14CC52CED1DFFA33FAC452AEC07768E3C9558B6EEC366`（0.9.0.322 / 322；Android batch 470s，Gradle 276.6s）；Windows zip 79,483,070 bytes / 89 条目，SHA-256 `7C902F57F4E929FEE839C5A102B6E476977DBF0AE04678CB4A6CAB4135AEE05B`（Build.ps1 211s）；Verify **91 files match**；旧 0.321 zip 与 Android Burst 调试目录已删；exe 版本 0.9.0.322。
- 发布：代码与文档同一提交 `621591e479f317ecceac9334794f8a8abc9d85ab`；产物挂 [Release v0.9.0.322](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.322)（该提交打 tag）。**Android 未实机**；地图编辑器工具栏仍紧凑；规则与数据页仍桌面行高；F4 小输入格约 22dp；无 AAB/发布签名；Sim 未改，SimBench 未重跑。

## 0.9.0.321 (2026-12-30, 触控框选/手机面板浏览/安全区容器，本地构建/已推 GitHub/已发布 Release v0.9.0.321)

- 触控框选：`SelectionSystem` 新增 `BoxSelectArmed` 与 `TouchBoxBegin/Update/End`；命令卡「框选」按钮置位后世界单指拖框，抬手选中己方单位（不拖动取消），`BeginPlace` 自动解除；`MobileInput` 记录 `IsBox`、框选时忽略多指/相机手势；`TouchCommandCard` 扩成 **5×3**（15 个 108×96 按钮、卡片 592×362，≈49×44dp@2400×1080/420dpi）。自检真拖框选中 4 个己方单位。
- 手机面板：新增 `TouchPanelView`，把设置/F4/回放/结算窗体包进全屏双向 ScrollRect 并放大（2.2/2.4/2.2/2.0）；右上角 180×96「返回」（结算不加，靠底部按钮）；每次打开回到左上；设置行 ≈42dp、回放行 ≈46dp、结算按钮 ≈47dp、F4 小输入格 ≈33dp；规则页改挂 Canvas 根。
- 安全区：新增 `SafeAreaFitter`；`HudUI` 把全部 HUD 元素搬进 `SafeArea` 子节点；BattleBootstrap 的小地图/标签/警报挂 `SafeAreaRoot`；触摸面板滚动区/返回按钮也收进安全区。自检以 2400×1080、左右各 80px 挖孔验证锚点 0.0333…0.9667。
- 自检：`UiLayoutCheck` 新增 `[触摸面板]` 段（四面板尺寸/滚动/返回/重开复位/SafeAreaFitter），`[触摸]` 增加框选、安全区和 5×3 命令卡断言；`StartupCheck`/`RenderCheck` PASS。参数面板测试先 `Tunables.Load()` 并备份/恢复 PlayerPrefs，避免污染后续回放/地图断言；编辑器侧测试键已清空，构建版偏好未动。
- 构建：APK `Build\Android\IronCrown.apk` 68,015,418 bytes，SHA-256 `69F5719C351D439DA302D53265A43B2C76E0D9024C9B313C813AB0B3A3C36E33`（versionName 0.9.0.321 / versionCode 321）；Windows `Build\IronCrown-0.9.0.321-win64.zip` 79,473,227 bytes、89 条目、SHA-256 `8EB9E0713144795BCC4FAB9496DB42E26787A1301A2C608FC246D02A3CF39AB1`；`Build\SHA256SUMS.txt` Verify **91 files match**；旧 0.320 zip 与 Android Burst 调试目录已删。
- 发布：源码功能提交 `8cca8076e2f3466c5d103a6f56351ba6b61c558a`（随后文档提交）；产物挂 [Release v0.9.0.321](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.321)。**Android 未实机**；规则页仍桌面行高；无 AAB/发布签名；Sim 未改，SimBench 未重跑。

## 0.9.0.320 (2026-12-30, Android 首个可装包/触摸层/手机 HUD/返回键/Standard 变体裁剪，本地构建/已推 GitHub/已发布 Release v0.9.0.320)

- 工具链：实测缺 AndroidPlayer 时 Android BuildPlayer 报 unsupported；安装官方 Tuanjie Android Build Support（AndroidPlayer 630 MB）+ SDK（platform-tools 32.0.0、build-tools 34.0.0、platforms 33/34/35、cmdline-tools 6.0）+ NDK r23b + OpenJDK 11.0.14.1 到 `Editor\Data\PlaybackEngines\AndroidPlayer`。下载缓存已删。
- 触控：新增 `MobileInput.cs`（`DeviceInput`/`TouchController`，执行序 50）；`simulateMouseWithTouches=false`；单指点选/下令、单指拖平移、双指捏合缩放、双指拖平移、放置模式按住拖动/抬手放置、小地图触摸导航、UI 触摸按 fingerId 屏蔽；返回键取消放置/切换暂停/面板关闭/回放回主菜单。无长按/框选/震动。
- 手机 HUD：触摸默认 120%（参考 1600×900）；`TouchCommandCard` 4×3 情境命令卡（108×96≈49×44dp@2400×1080/420dpi）、顶栏 112 高与 124×96 按钮（≈57×44dp）；桌面命令条/升级栏/训练面板/键位提示隐藏；选中面板左上×1.15；小地图左下 200；触摸启动页（开始/退出 520×96、设置/回放 184×96；隐藏地图编辑与键鼠教程）。`TuningPanel` 增 Esc。
- Android 构建修复：`Standard` 完整变体 1,359,872，Keep All 98,304，Strip Unused 仍 49,152；新增 `AndroidShaderVariantFilter`（`IPreprocessShaders`）裁剪材质特性关键字，实测 ForwardBase 49,152→96、ForwardAdd 19,968→156、ShadowCaster 384→24、Deferred 12,288→48；Android 用 Strip Unused + `Resources/ShaderKeepers/` 4 个保变体材质（Standard/StandardCutout/glTF PBR/VatUnit），Windows 继续 Keep All。构建时 32 个 `TuanjieShaderCompiler` 打满 32 核，运行器限制为 8/32 核 + BelowNormal。
- 构建：Android APK `Build\Android\IronCrown.apk` = 68,000,717 bytes，SHA-256 `9DFCB60A7828FDEAD118D0644F5B7C324864D6232FF26A1A09305CE3D306353F`；包名 com.DefaultCompany.IronCrown，versionName 0.9.0.320 / versionCode 320，minSdk 22 / targetSdk 34，arm64-v8a，IL2CPP，横屏，Android Debug 签名（apksigner v1/v2 通过）；APK metadata 含 TouchController/TouchCommandCard/DeviceInput/TouchTap/TouchPlace。Windows zip `Build\IronCrown-0.9.0.320-win64.zip` = 79,465,317 bytes、89 条目、SHA-256 `976DB2271AC6F6A6B03454E9FF0C010FBFEEE5E7D47E188F2A40ED97D9ED6E0E`；`Build\SHA256SUMS.txt` Verify 91 files match（89 payload+zip+APK）；旧 0.319 zip 已删；`Build\Android\SHA256SUMS.txt` 单独记录 APK 哈希。
- 验证：compile PASS；`UiLayoutCheck` PASS（新增 `[触摸]` 段：顶栏/命令卡 44dp、四种情境点击、启动页、小地图/选中面板/命令卡不重叠）；`StartupCheck` PASS；`RenderCheck` PASS；Android 构建 exit 0（299 秒，Gradle 83 秒）；Android **未实机**，未启动真实 Player；Sim 源码未改，SimBench 本轮未重跑。编辑器自检后注册表设置保持/恢复：血条文字=关闭(2)、显示调试信息=关、正文字体=楷体、标签避让=开、结算战报=浅色、界面大小索引=1。
- 边界：真机启动/帧率/GPU/安全区/触控手感未验证；设置/F4/规则/结算/回放仍是桌面行高（42/30 单位≈19/14dp），触摸命中偏小；无自定义 SafeArea 容器（依赖 androidRenderOutsideSafeArea=0）；地图编辑器入口在手机隐藏；APK 是 debug 签名，无 AAB/发布签名。详见 docs/Android-可验证范围.md。
- 发布：源码已推 GitHub main（功能提交 `c495f19da4d0e5d96a60fab9ac10d0329d6c28e5`，随后为文档提交）；构建产物挂 [Release v0.9.0.320](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.320)：`IronCrown-0.9.0.320-win64.zip` + `IronCrown-0.9.0.320-android-arm64.apk`；APK 为 Android Debug 签名、Android 未实机；构建过程与代码见 `docs/Android-构建经验-2026-12-30.md`，技能已更新 `~/.dsh/skills/tuanjie-engine/SKILL.md`。

## 0.9.0.319 (2026-12-29, F4 色阶/标签新模式/槽位与其它页/地图编辑器/响应式与 Android 准备/AI 旧基地修复/HTML 预览，本地构建/未发布)

- F4：当前页签保持 `TabActiveFill=PaperLight`；表头改 `TableHeaderFill=RowSurfaceAlt`（略深于数据行 RowSurface）；数值格改 `TableValueFill=SurfaceRaised`（略浅于行）；表格数值格宽 150→138。Prefab 重建，主题对比度与固定布局通过。
- 结算战报：失败时“兵败如山倒”移到底部之外的“失 败”标题右侧，198×46 徽章突出（DarkCard 底 + LoseColor 条/字，按标题实际宽度定位）；失败时底部 ResultHint 隐藏。
- 设置性能上限：兵营面板上限/选择光圈上限的输入数字改 `UiTheme.Ink`（原来 TMP 默认白字）。
- 血条文字：`LabelMode` 新增 SelectedOnly=3“仅选中 / 悬停”（血条、满血和资源量条常驻，名字只给选中/悬停；L 循环加入该档；SelectionSystem 12Hz HoverEntity）；设置下拉四项映射旧 0/1/2 不变；SettingsPanel/GameSettings/PerformanceProfile clamp 与 CLI 同步。
- 槽位/回放：回放默认上限 60→100，地图槽位默认 100；二者均可调（10..500、步进 10）。F4 新第五页“其它”放回放槽位/自定义地图槽位，输入立即生效；Tunables 追加 153/154，共 155 项（F4 153 + 设置性能 2）。ReplayPanel 行按需创建（最多 500）；规则页“最多 60 份”改动态；地图编辑器槽位 clamp。
- 地图编辑器：顶栏加“地表/资源/单位/建筑”组名，行按钮左移起点，主城位控件收紧，尺寸步进改“− 值 +”，标题 20/按钮 17；UiLayoutCheck 增 1280×720 档，1920/1600/1350/1280 通过。
- 响应式：`HudUI.ReferenceResolution` 在小窗口有效比例低于 0.75 时收紧参考分辨率，受布局下限 1700×960 约束；UiLayoutCheck 新增 [响应式] 四档验证。
- Android 准备：ProjectSettings 只允许横屏、androidRenderOutsideSafeArea=0、androidMaxAspectRatio=2.4、Android 包名、ARM64、IL2CPP、Android 裁剪 Medium；BuildPlayer 新增 BuildAndroid/BuildAndroidBatch（无 AndroidPlayer 时明确失败）。本机仍缺 AndroidPlayer 与 SDK/NDK/OpenJDK；触控/SafeArea UI 容器/48dp 命中/APK 未做。
- AI：`SimpleAi.PickAttackTarget` 跳过已无主城队伍的建筑（只要敌方还有主城），旧目标在当前队伍失城后不保留锁定；附 `deadbase` 探针（红方失城主城+农场、紫方主城 → 选紫方主城）。
- 预览：新增 docs/preview/RTS-upgrade-command-preview.html（现状/升级 A/升级 B/5×3 分类/情境卡/组合；无科技树，无外链；本轮不改游戏内升级区与命令条）。
- 调研：RTS 界面交互文档移除科技树/研究树建议（本作只有升级），命令条“科技”分类改“升级”，补充 AoE/SC2 心智模型说明；用户已表示情境命令卡不错。
- 验证：compile/UiLayoutCheck/StartupCheck/RenderCheck PASS；SimBench dotnet build + 31 次运行 exit 0（含 default/teams/teammatch/multimode/attacktarget/deadbase/.../multimatch；3v3 860s、1v1v1 528s、3v3v3 646s）；Android 构建守卫按预期 exit 1；未启动真实 Player。
- 构建：Build\IronCrown-0.9.0.319-win64.zip = 79,457,787 bytes、89 条目、SHA-256 `8F8575E4AB53F0328CC22AD74B6BAFF7F514D502FB19AE0B8B0E732D17BF2EDD`；SHA256SUMS Verify 90 files match；无 PDB/preview；旧 0.318 zip 已删；未发布。
- 已推 GitHub main：功能提交 `b2b4499acc9b3e1a9666ff66b36a6cb3d006a148`；未发布 Release（最新仍是 v0.9.0.307）。

## 0.9.0.318 (2026-12-29, 统一按钮悬停/按下/选中缩放动效，本地构建/未发布)

- 新增 `UiButtonMotion`：悬停 1.015、按下 0.985、键盘/手柄选中 1.020 的缩放，约 100–160ms 指数过渡；鼠标点击产生的选中不进入焦点态，避免最后点过的按钮一直放大。
- `UiTheme.StyleButton` / `StyleButtonOnDark` 自动挂组件；启动末尾 `UiButtonMotion.AttachToAllButtons()` 补预制体按钮（TopBar/SelPanel/F4）；颜色过渡 0.06→0.10s。
- 仍未做：跨按钮的键盘/方向键焦点导航（方向键仍用于相机）。
- 验证：compile PASS；`UiLayoutCheck` PASS（41 个 UI 源码文件 0 裸色、主题 56 项叠底、标签/字体/两套战报）；`StartupCheck` PASS；`RenderCheck` PASS；SimBench 默认场景 PASS。0.318 未再次启动 Player（静态画面同 0.317）。
- 构建：`Build\IronCrown-0.9.0.318-win64.zip` = 79,452,692 bytes、89 条目、SHA-256 `B1FF27483E2BA12BAACA590417132FF48517921B38EB1A534D2DA5C42262B25C`；`SHA256SUMS` Verify 90 files match；无 PDB/preview；旧 0.317 zip 已删，本地只留 0.318；未推 GitHub、未发布。

## 0.9.0.317 (2026-12-29, 可读性/标签/字体/战报四个开关、去底板标签、浅色战报 A/B，本地构建/未发布/随后被 0.318 取代)

- 来源：用户要求设置→性能增加“显示调试信息”；F4 表头再减淡；单位/建筑/资源头顶标签彻底去底板并调研同类游戏；升级标题像按钮、升级竖栏奇怪，调研更好交互；标签避让做成可开关设置；正文字体做设置开关；命令条减压倒调研布局；统一字号/间距；结算战报浅色 A/B、可读性设置、动效与焦点继续推进。
- 设置：显示与系统新增 标签避让（默认开）、正文字体（楷体/无衬线，默认楷体）、结算战报（浅色/深色，默认浅色）；小地图+小地图旋转合并为一行三选；性能页新增 显示调试信息（默认关）。设置行高 42+4=46，底部按钮下移，仍 4 页 40 行/40 按钮/余量 34。
- HUD：调试行关闭时不生成 FPS/tick/寻路字符串，状态条自动 56→30px；第一行玩家统计保留；性能页开关即时生效。
- 标签：彻底移除根 Image 底板；亮色字+双层四向 Outline；血条槽 1px 深色外框；选中单位优先占位，其余按建筑>资源>单位；矩形 AABB 避让并躲开 HUD 面板；可关闭。自检 87 标签无底板、双层描边，避让开 27/关 87。
- 升级标题：删除圆角 UpgradeHeaderBg，改为无底板分节标题（20号浅字+深描边+金色短线）；非按钮；四个升级按钮不变。
- F4：TabActiveFill 改为 PaperLight（最亮纸色）；表头与当前页签仍同色；Prefab 重建。
- 字体：新增 Noto Sans SC（SIL OFL）源字体与 TMP SDF 资产；UiFont.SetClearBody/RefreshAll；<20号正文用无衬线、>=20号标题楷体；设置隐藏页/InputField/按需规则页均刷新；自检 135 小字切换/标题保留。
- 类型/间距：UiTheme 新增 15/17/20/24/30 与 4/8/12/16/24/32；设置/F4/AI/教程/回放/规则/结算/下拉主要层级收敛。
- 结算战报：支持浅色羊皮纸与深色两套 palette；Show 检测设置变化自动 Rebuild；自检两套背景；Player 两套截图。ThemePass 叠底 56 项。
- 调研：新增 docs/RTS界面交互调研-2026-12-29.md（AoE4 血条更新、SC2/WC3 血条与命令卡网格、Total War 去边框旗帜、WoW 名牌堆叠、Warzone 2100 研究树、AoE4 铁匠铺图标布局）；升级区 A/B/C、命令条两套布局待实现。动效与焦点环未做。
- 验证：compile/UI/Startup/Render/SimBench 默认场景 PASS；Sim 源码未改，未跑 42 项/maps/bigmap；Player 16 次 exit 0、无残留；用户“血条文字”最终恢复关闭，新开关恢复默认。
- 0.317 构建：Build\IronCrown-0.9.0.317-win64.zip 79,451,913 bytes、89 条目、SHA-256 47E41E1222A15316CC537442DF80DA2635D2B8909966E0ED5A8392B96FEE5E79；Verify 90 files match；无 PDB/preview；旧 0.315 zip 已删；未推 GitHub、未发布。

## 0.9.0.316 (2026-12-29, 显示/标签/字体/战报设置与去底板标签的首版中间构建，本地构建/未打包/已被 0.317 取代)

- 同轮中间构建：已完成设置页三新行（显示调试信息后来移到性能页、标签避让、正文字体）、F4 PaperLight 表头、头顶标签去底板与矩形避让、升级标题去卡片、Noto Sans SC 字体、类型/间距层级首批收敛；随后补入结算战报浅色/深色 A/B、小地图设置合并与最终测试。0.316 未打包，最终包是 0.317。

## 0.9.0.315 (2026-12-29, 去深色底板/浅纸浮层/启动页金色描边/UI 调研，本地构建/未发布)

- 来源：用户要求 F4 表头与「基础」页签同色；启动页 TitlePlate/SummaryPlate 等深色底板全部去掉，中心标题和本局配置恢复直接压美术并加金色描边；其余深色底板改浅色或更好看的样式；联网调研 UI 优化方案。
- F4：HeaderBg=TabActiveFill、HeaderInk=Ink，表头与当前页签同一浅色强调底；表身 RowSurface、数值框 PaperLight；Prefab 重建。
- 启动页：删除 TitlePlate/SummaryPlate 与摘要底板宽度逻辑；Title/Summary 直接压美术，加深墨绿+暖金双层描边；左上两行装饰英文保留。
- 浅纸浮层：新增 UiTheme.OverlayCard（九宫格纸色+细褐描边）；HudPlate 改 Paper@0.96；顶部状态条、升级标题、放置提示、浮动提示、胜负大字全部改浅纸+深墨/语义色并移除黑色硬投影；新增 TabActiveFill；RowSelected 改浅强调底；下拉选中行改深墨字。
- 世界标签/地图编辑器：UnitLabels 改 PaperLight 浅纸签+深队色/深墨字，移除非选中 0.82 alpha，资源名用 GoldText/Ok/InkSoft；主城徽章改浅色队色纸签+深墨字；空闲农民用 Warn。
- 自检：ThemePass 叠底配对 35→48（HudPlate 叠黑白、WorldLabelPaper 叠黑、浅表头、RowSelected、地图徽章等）；状态/训练标题校验改为浅纸+最坏背景 ≥4.5；Splash 禁止标题底板并要求描边；ColorField 改 5 位小数，修复综合色误报。
- 调研文档 docs/UI设计调研-2026-12-29.md：来源为 W3C WCAG 1.4.3、Xbox Accessibility Guideline 102、Microsoft Clear Text、Unity Visual Design for Game UI；后续建议为无衬线正文、隐藏调试行、标签避让、命令条减法、统一字号间距、结算浅色 A/B 等。
- 未改：模态遮罩与结算页深色战报；未换字体；Sim 源码未改，未跑 42 项全套/maps/bigmap。
- 验证：compile、UiLayoutCheck、StartupCheck、RenderCheck、SimBench 默认场景 PASS；真实 Player 6 次截图（splash/f4/settings/ai/hud/labels）exit 0、无残留；labels 截图临时把血条文字设为全部并已恢复关闭。
- 构建：Build\IronCrown-0.9.0.315-win64.zip 71,836,550 bytes、89 条目、SHA256 383ABE97901CDC741AA7F8AB82B439E317D70172141BDDE814AD8DAF8D200221；Verify 90 files match；无 PDB/preview；0.314 zip 已删；未推 GitHub、未发布。

## 0.9.0.314 (2026-12-28, 全游戏文字字号/对比度审计与 F4 深色表头配色，本地构建/未发布)

- 来源：用户要求重做 F4 表头/行底色层次，检查“这个游戏所有的文字”的字号与对比度，并在安装 Profile Analyzer 1.2.3 后进行前台验证；贴图压缩明确“算了”，本轮未做任何贴图压缩。
- Profile Analyzer：`Packages/manifest.json` 增加 `com.unity.performance.profile-analyzer` 1.2.3，解析并编译通过；纯编辑器、不进 Player。
- F4 配色：去掉逐行深浅交替；表头改 Edge 深褐底 + InkOnDark 米白字（5.41:1），表身统一 RowSurface，数值框 PaperLight，保留表标题色条；改过的值改深橙 DirtyValue（PaperLight 5.90:1），应用按钮 Ok 底 + InkOnDark（6.33:1）。F4 页标题 18/表标题与表头 16/行标签与数值 17/说明页脚 15–16；Prefab 重建，窗体 1200×871，四页仍 151 项。
- 全界面字号下限：设置副标题 16、对局/性能说明 15、固定组合键 15、按键 16、分节标题 16；HUD 资源收入 15、资源数字自适应下限 15、状态第二行 15、升级副标题 15、训练队列/小按钮 15；选中面板血条/说明/升级/拆除 15；结算 MVP/KPI/曲线 15；AI 情报面板 12–14 → 15–16 并加宽到 700 重排；地图编辑器标签 15；警报“点击跳转”15；启动页配置 16；教程 17/22 并加宽到 1000；Prefab 最小字号由自检守卫。
- 对比度：InkFaint/Ok/Warn/Info 压深；新增 GoldText；RowSelected 改深底 + InkOnDark（5.95:1）；SplashButtonStart 压深（5.45:1）；禁用按钮底改不透明且标签用 Ink；HudPlate α 0.62→0.70；TopBar/地图编辑器顶栏 PaperA 0.97；结算 ResultLose 压到各底 5.6:1；曲线图例双 # 修复；教程/AI 重复文案与下拉宽估算修正。
- 地形文字底板：HUD 放置提示/浮动提示/胜负大字加局部底板；UnitLabels 名字/血量 15 号并加 80% 深底牌，标签间距 48；地图编辑器主城标签底牌压深；Splash IronCrown/本局配置加局部深色底板（不整屏压暗），两行装饰英文加强描边。
- 自检：UiLayoutCheck 新增全局字号守卫（fontSize/fontSizeMin 与富文本 `<size>` ≥15，隐藏页也查）；CheckTextWidth 扩到教程 13 步、结算、回放、下拉、选中面板；ThemePass 扩到 16 文字色×2 面 + 6 战报色×2 底 + 资源色 + 35 项实际叠底配对；Prefab 颜色与最小字号守卫保留。compile、UiLayoutCheck、StartupCheck、RenderCheck、SimBench 默认场景 PASS；Sim 源码未改，未重跑 42 项全套与 maps/bigmap（0.312 全套记录仍有效）。
- 前景验证：真实 Player 单实例 4 次（0.313 的启动页/F4/设置/HUD，0.314 的启动页），均 exit 0、无残留进程；测试 CLI 新增 `-shotpanel f4|settings|ai`（仅带 `-shot` 生效）。截图：`Tools\TestResults\final313_splash.png`、`final313_f4.png`、`final313_settings.png`、`final313_hud.png`、`final314_splash.png`。用户“血条文字”设置为关闭，世界标签没有出现在前景截图里。
- 0.314 构建：`Build\IronCrown-0.9.0.314-win64.zip` 71,836,733 bytes、89 条目、SHA256 `C82825D1D4082A128AD69DC81FA15CAFD667A68D7583E685417849BE06E3C452`；无 PDB/preview；Verify 90 files match。0.313 是同轮中间构建，已删除 zip。未推 GitHub、未发布，最新 Release 仍 v0.9.0.307。

## 0.9.0.313 (2026-12-28, 全游戏文字字号/对比度审计与 F4 深色表头配色首版，本地构建/未发布/已被 0.314 取代)

- 同轮中间构建：完成 F4 配色、字号/对比度改造及自检，并完成启动页/F4/设置/HUD 的前台截图验证；随后发现 AI 情报面板“下一步”重复与启动页两行装饰英文描边偏弱，在 0.314 修正。0.313 zip 未保留。

## 0.9.0.312 (2026-12-28, F4 四页定稿/建筑页/开局对比/固定窗体、设置页性能上限，本地构建/未发布)

- 用户确认后的清理：`Build\preview` 52 张历史预览图（66MB，不在发布 zip 内）删除；按“没用的依赖包可删”恢复移除 17 个无代码/依赖使用的内置模块（`ai`、`androidjni`、`assetbundle`、`cloth`、`director`、`infinity`、`physics2d`、`tilemap`、`unityanalytics`、`unitywebrequestassetbundle`、`unitywebrequesttexture`、`unitywebrequestwww`、`vehicles`、`video`、`vr`、`wind`、`xr`）；保留全部 4 个直接包（glTFast/Collections/uGUI/TMP；Collections/Burst 被 HdVatRenderer 使用，glTFast 被 1,174 个 glb/gltf 资产与 SampleCheck 使用，test-framework/NUnit 被 Editor 自检使用），manifest 现为 4 包 + 14 模块。
- 本机只读盘点：Profile Analyzer 1.2.3 在本地缓存（3.31MB、无依赖、纯编辑器，不进 Player）；未安装。Timeline/Visual Scripting/URP/HDRP/ShaderGraph/VFX/Streamer/Animation Graph/2D 与当前需求不匹配；本轮不安装。
- 保真度结论：上一轮删重复贴图与 PDB 都是无损改动；zip 只是无损压缩，没有新增贴图压缩。建模贴图目前仍是项目既定的 Uncompressed 策略；若改用 DXT1/BC7，会有画质取舍，需要再次确认。
- 建筑参数数据层：追加 51 项（建筑 8 种 × 木/石/生命/建造秒/人口/视野 + 箭塔攻击/射程/攻击间隔），ID 102–152；`SimTuning` 新增对应数组/标量，`Defs.Building()` 覆盖，`ResetDefaults()` 从 `Defs.Buildings` 抄默认；回放快照由反射自动包含，旧录像缺字段仍落默认。`Tunables` 共 153 项（F4 151 + 设置 2）。
- F4 定稿：页签为 基础/单位/建筑/升级；基础 29 项（开局合并为同一表头下我方/AI 两行，去掉界面上限）；单位 55 项（战斗表 + 训练表）；建筑 51 项（建筑基础表 + 箭塔战斗表，瞭望塔只提供视野）；升级 16 项。窗体和正文固定高度，四页均 1200×869，切页不跳；表格单元格加大为 150×34、行高 42、字体 16，带隔行底色、表标题；默认打开基础页。Prefab 重建（RectTransform 520）。
- 设置页精修：每页顶部改为该页的一句话说明；性能页压缩为一段说明 + 新增“界面性能上限”直接输入区（兵营面板上限 / 选择光圈上限，回写 Tunables，下一局生效）；不再显示自定义配置的内部路径；设置页底部按钮与页内条目仍无重叠（性能页 18 个可点项）。
- 验证：compile、StartupCheck、UiLayoutCheck、RenderCheck PASS；UiLayoutCheck 断言：F4 四页统一 1200×869、内容不越界、基础/单位/建筑/升级 29/55/51/16 格共 151 项、设置页 4 页 37 行、两项性能上限为可输入数值框。SimBench 标准 42 项、maps 64/96/128、bigmap 160/192/224/256 全部 PASS；旧 6v6 回放 `perfmap6` 关键计数与 0.311 逐项一致。
- 0.312 构建：zip `Build\IronCrown-0.9.0.312-win64.zip` 71,793,733 bytes（SHA256 `E6F1D798D2490FDCD570F6802968A993B4A9D9494EC69A31F322C979AFC3CDD1`），89 条目；无 PDB、无 Build\preview；SHA256SUMS Verify 90。与 0.311 基本持平（+29,622 bytes），新增建筑与界面参数抵消了删模块的缩减。未启动 Player/GUI，未推 GitHub，未发布，最新 Release 仍是 v0.9.0.307。

## 0.9.0.311 (2026-12-28, 恢复引擎模块、包体瘦身、资源点实例化核对与 F4 页签重排，本地构建/未发布)

- 纠正 0.310 的越界清理：按用户澄清，把 17 个误删的团结引擎内置模块全部恢复到 `Packages/manifest.json`，重新生成 `packages-lock.json` 并编译通过；以后不自行裁引擎依赖。
- 本机包盘点（只读未安装）：编辑器自带 70 个内置包、本地缓存 28 个包版本；推荐候选是已下载的编辑器工具 `com.unity.performance.profile-analyzer@1.2.3` 和 IDE 集成；Timeline/Visual Scripting/2D/URP/HDRP/ShaderGraph/VFX/Streamer/Animation Graph 等与当前需求或渲染管线不匹配。
- 包体瘦身：删除 `Res/{gold,stone}.fbm/*_albedo.png` 重复副本（SHA 相同、无 GUID 引用，FBX 依赖根目录贴图）；`Tools/Build.ps1` 构建后清理 45 个 `.pdb`（1.83MB）再由 `Version.ps1` 重建清单。0.311 zip 71,764,111 bytes / 90 条目，比 0.310 减少 5,276,397 bytes（6.85%）；`resources.assets.resS` 45.31→37.31MB。未改强制不压缩的模型贴图策略；进一步压缩贴图/音乐需画质取舍，等待确认。
- 资源点实例化核对：树/金/石已经是三个 `RenderBatchLayout` 批次，`Graphics.DrawMeshInstanced` 每 1023 分块，材质启用 instancing，树用 alpha cutout + 摇树/倒树实例矩阵，已有视野距离和迷雾裁剪；地形自身 `drawInstanced=true`，没有每棵树 GameObject。
- F4：页签改为独立一行（与设置面板一致）；游戏速度只留在基础页顶部；攻击间隔列从生产页移到单位页（30/25 项，总数 102）；AI 开局紧贴我方开局。重建 `TuningPanel.prefab`，`UiLayoutCheck` PASS（窗体 1200×863，31/30/25/16 格）。
- 建筑页/性能页/设置面板重构尚未实施：建议 F4 最终为 基础/单位/建筑/升级，生产并入单位/建筑，UI 上限移到设置→性能；建筑页需要追加大量 Tunables 与 SimTuning 字段，需确认范围。
- 地图尺寸覆盖：64/96/128（`maps`，6 图）与 160/192/224/256（`bigmap`）全部生成成功、能出兵；`FlowField` 按 `Map.Size` 守卫换尺寸时重建。寻路回归在 64×64，性能回放在 256×256。
- 验证：compile、StartupCheck、UiLayoutCheck、RenderCheck PASS；SimBench 标准 42 项（含 pathcache 流场回归）PASS，另跑 maps / bigmap 七档尺寸 PASS；0.311 构建 Verify 143，无 PDB 残留；本地仅保留 `Build\IronCrown-0.9.0.311-win64.zip`。未启动 Player/GUI，未推 GitHub，未发布，最新 Release 仍是 v0.9.0.307。

## 0.9.0.310 (2026-12-28, 流场复用回归、自定义参数整理与未用包清理，本地构建/未发布)

- 流场复用回归：SimBench `pathcache` 新增 fresh-vs-rebuilt 逐格对比，覆盖换目标、换回目标、地图版本 +1，并检查每个可达格子的末航点落点；5 组 × 4096 格全 OK、末航点错 0。确认不存在“共享路线漏补终点”类错误。
- 自定义参数审计：102 项全部有非 Tunables 引用、无重复映射、上下限合法，无可删的 dead 参数。`AI 农民` 移入 AI 开局；组名改为我方开局/采集与产出/自动采集比例/AI 开局/AI 策略/对局规则/治疗/界面上限；标签改为训练队列上限、AI 推兵门槛、AI 优势要求、AI 侦察间隔(秒)、治疗花费倍数、治疗半径(米)；重建 Prefab，UiLayoutCheck PASS。
- 覆盖缺口：建筑基础属性与单位视野/半径未进入 F4；SimTuning 有 7 项不在面板（性能/设置/内部阈值）。是否新增建筑页待确认。
- 移除 17 个无代码/依赖使用的 Unity 内置模块（ai、androidjni、assetbundle、cloth、director、infinity、physics2d、tilemap、unityanalytics、unitywebrequestassetbundle、unitywebrequesttexture、unitywebrequestwww、vehicles、video、vr、wind、xr）；保留 glTFast 等实际使用的包。compile/构建通过；Player 文件 187→185，zip 条目 135→133。
- 性能继续：slowtick 增加寻路来源/状态/MapΔ 拆分；410.57s 的慢 tick 为 127 次单位寻路请求（Moving 75/Gathering 44/Building 7），MapΔ=0，属单位层 A* 批量重算。调研引用 Pathfinding Architecture Optimizations、Game AI Pro flow fields、HPA*、Unity GC 文档；下一步试每 tick A* 预算 + FIFO 分摊（需接受行为/回放差异）。A* 坐标预计算实验无收益，已回退。
- 验证：SimBench 标准 42 项（含 pathcache 新回归）、StartupCheck/UiLayoutCheck/RenderCheck PASS；0.310 构建 Verify 188（含旧 zip），清理后 SHA256SUMS Verify 186；本地仅保留 `Build\IronCrown-0.9.0.310-win64.zip`（77,040,508 bytes，SHA256 `9889F1FEE413A503D4C778D3D76F4FC332453925CE1659CE1781C82F0B1DFD99`）。未启动 Player、未推 GitHub、未发布，最新 Release 仍是 v0.9.0.307。

## 0.9.0.309 (2026-12-28, SimBench slowtick 探针 + 流场数组复用，本地构建/未发布)

- 新增 `Tools/SimBench` 的 `slowtick` 模式：逐 tick 输出 Step/World.Tick 分位数、分段耗时、path 的 A*/LOS/流场细分、GC 分配/回收计数、慢 tick 阈值计数、按分钟趋势和 Top N 慢 tick（含寻路与单位/建筑数）；默认跳过开场 5 秒。
- 0.308 基线（6v6v6 回放 1200s）：Step 平均 0.85ms、p95 2.44、p99 6.54、峰 32.62；寻路累计 9,383.5ms（A* 5,999.1、流场 1,672.6/289 次）；PathBuilds 1,110,778（零长度 681,169）。慢 tick 主因是 A* 批量搜索（单 tick 100 次 A*/111,939 展开/15.15ms），另有流场 29.06ms 级尖峰。
- `FlowField` 增加 `Rebuild` 复用 `_next/_cost/_heap/_heapKey` 数组，`World.GetFlow` 换目标/地图版本时不再每次 new；behavior counts 与改动前逐项一致。
- GC 对照：本线程分配 516.1→84.0MB，Gen2 回收 +48→+1；耗时受宿主/GC 波动影响，不能当作严格帧率 A/B。标准 42 项 + crowd/bigmove PASS；compile/StartupCheck/UiLayoutCheck/RenderCheck PASS；0.309 构建 Verify 189（当时 Build 内有两个旧 zip）；未启动 Player。
- 本地包 `Build\IronCrown-0.9.0.309-win64.zip`（77,048,350 bytes，SHA256 `BC9CF050F0EF96ED9E5CD97DE39B8B30306FC33C344787F49E3CF4AB56CB0ADD`）；保留 0.307/0.308 旧包。未推 GitHub、未发布，最新 Release 仍是 v0.9.0.307。

## 0.9.0.308 (2026-12-27, 自动采集金/木/石比例进自定义参数，本地构建/未发布)

- 设置页「空闲农民自动采集」仍只有开/关（默认开、下一局生效）；金/木/石比例移到 F4「自定义参数 → 基础 → 自动采集比例」：金比例/木比例/石比例，范围 0–100、步长 1、默认 4:3:1；0 = 不自动去该类，三项全 0 = 不自动采集；按 Tunables 持久化、恢复默认回 4:3:1。
- 模拟恢复 0.307 的加权平衡（按当前采集人数/权重补最缺的一类，再选最近且不拥堵的可达矿点），权重从 SimTuning 读取；权重进回放快照，0.307 旧录像缺字段时默认 4:3:1。
- 自定义参数 99 → 102 项；TuningPanel 基础表新增「自动采集比例」行并重建 Prefab；UiLayoutCheck 基础表期望 28 → 31 格。StartupCheck 增加 AutoGatherWeight 快照/往返/旧录像默认检查。
- SimBench 标准 42 项 PASS（[自动采集]：默认 6/6 = 金3/木2/石1；自定义仅石 6/6；全 0 保持空闲）；StartupCheck/UiLayoutCheck/RenderCheck PASS；0.308 构建 Verify 188；Player 0.308 加载 6v6v6 回放截图 exit 0；测试后无残留进程。
- 本地包 `Build\IronCrown-0.9.0.308-win64.zip`（77,048,275 bytes，SHA256 `B9754D2580265C435A89B95ADAB833E6F0AA073610967267B85B025285FE9B9D`）；保留 0.307 发布包。本轮未推 GitHub、未发布，最新 Release 仍是 v0.9.0.307。

## 0.9.0.307 (2026-12-27, 空闲农民自动采集/回放命名/HUD 可读性/FPS 1 秒均值，已发布 GitHub Release)

- 设置→性能→规则/自动化新增「空闲农民自动采集」，默认开、持久化、恢复默认开，下一局生效；只处理玩家槽位的 Idle 农民，只派往金/木/石矿点，不覆盖已有命令、不派农场；开关进入 SimTuning 快照与回放参数，旧录像缺字段默认关。
- 回放保存文件名与列表标题按各联盟人数显示：6v6v6、3v6v6、3v6；旧两方保持 3v3；已有磁盘文件不改名。StartupCheck 新增回放命名回归。
- HUD 顶栏下两行状态字加深色底板；「部队升级」标题/副标题改为亮字 + 深色底板；训练面板展开按钮移到升级列下方 (-16,-400)，不再压标题。UiLayoutCheck 增加对应检查。
- HUD FPS 改为最近 1 秒均值，标签 FPS(1s)；原始帧峰值仍写 [渲染统计]。0.305 日志显示周期跳变来自偶发慢 tick/路径尖峰与瞬时 FPS 显示；真实慢 tick 尚未修复，0.307 未做 FPS A/B。
- SimBench 标准 42 项（含 [共享去矿]、[自动采集]）、StartupCheck、UiLayoutCheck、RenderCheck PASS；0.307 构建 Verify 188；Player 0.307 加载 6v6v6 回放截图退出 0；测试后无残留进程。
- **发布**：发布源提交 `e1a13b0eeee1400406167524fa8987f252c915db`；[Release v0.9.0.307](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.307)，附件 `IronCrown-0.9.0.307-win64.zip`（77,046,041 bytes，SHA256 `3345D9E04DC816BB2F0B0ED51FF02F512E07BA8B86BD248CFAA70E66BB32A8BD`）。删除本地旧 0.305 zip，保留 0.307 zip。

## 0.9.0.306 (2026-12-27, 工人去矿路线/自动画质/高清农场影子，本地构建；内容并入 0.9.0.307 发布)

- 修复共享工人路线“去矿方向”末点错误：资源点→仓库只保存拐点、不含起点，倒序后第一段直线远端被当成终点，农民会在仓库边打转、到不了矿。仅在末点超出采集距离时把资源点补成终点；已有正常短路线不变。
- 新增 `SimBench workerblock` 的 `[共享去矿]` 几何回归：未修复末点距矿 56.59m（FAIL），修复后 0.00m（PASS）。
- 回放 `20261227-200008-6v6-win.icr`：30 个存活农民里 11 个 Idle（10 个从未有采集令，1 个早期派过木材后变空闲）；新农民不会自动采集，属当前设计。修复后 1000–1160s 不再有“采不动/矿边不产出”。标准42项全PASS、`growrich` PASS；`grow` 判据按新时点改为兵≥30/兵营≥1（原24/≥2）。
- 设置→性能新增“自动画质”，默认开、持久化、恢复默认开；关闭后停止动态关阴影/收紧标签。启动自检、UiLayoutCheck通过。
- 高清建筑档的农场阴影代理由圆柱（圆田）改为方形场地；低模档仍保留圆田。RenderCheck新增方形断言。
- 0.306构建成功、Verify188；SimBench42/StartupCheck/UiLayoutCheck/RenderCheck PASS；未启动 GUI/Player、未推 GitHub/未发布。

## 0.9.0.305 (2026-12-27, 性能页路径复用开关，已发布 GitHub Release)

- 设置→性能新增“路径复用”，默认开并持久化；恢复默认回开；`--path-reuse`仍可覆盖；BattleBootstrap/SettingsPanel 运行时同步 World.PathReuseEnabled。
- 页面说明注明会改变 AI 经济节奏；0.304 干净 Player A/B：OFF运行116.4FPS，ON110.0FPS（ON累计A*少约30%但单位更多）；由玩家选择。
- StartupCheck/UiLayoutCheck/SimBench42 PASS；0.305构建Verify188。未推GitHub/未发布。
- **发布**：发布源提交 `f01b88870fceb3ccc530ac312cf1687cb4c20e28`；[Release v0.9.0.305](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.305)，附件 `IronCrown-0.9.0.305-win64.zip`（77,036,828 bytes，SHA256 `7E6644FB620C062B2E3CA1E35ADE8464B191A4031C897B5606D7729C416808E4`）。删除本地旧0.299 zip，保留0.305 zip。

## 0.9.0.304 (2026-12-27, 路径复用可复现 Player A/B，本地未发布)

- 新增 `--path-reuse on|off` 测试开关（同一二进制 A/B）。外部CPU 4.2–5.8%、t210等待54.2/54.4s的干净条件下：OFF暂停149.7/运行116.4/关减速108.9 FPS；ON暂停151.5/运行110.0/关减速103.7 FPS。
- ON 的A*累计调用约降30%（57,293→40,288），但行为漂移导致同sim时间单位多约100个、运行sim/帧更高；因此这不是纯代码成本A/B，且在该录像中ON的FPS更低。0.304默认仍开；是否默认关待定。
- 构建Verify188，两个Player A/B均exit0；未推GitHub/未发布；HPA*/流场/并行A*/Burst A*仍未实现。

## 0.9.0.303 (2026-12-27, 预算一致的全员工人路径复用，本地未发布)

- 找到全局路径复用失败的根因：跳过 A* 后请求预算被重新分配。新增预算一致的 Gathering/Building 复用（DirectOk=false且预算可用才复用，照旧扣 _pathBudget）；删除人类专属旧 helper。新增仅开路变化的 Moving/Returning 窄复用（收益可忽略）。
- 干净 perfmap6 t60：A* 733.3→479.0ms、22,940→9,593次、展开3.898M→2.257M，Step2.18→1.92ms（相对0.300）；标准42项全 PASS，行为有轻微漂移。
- 0.303构建成功Verify188，Player启动/截图正常；Player t210复测受宿主负载污染（暂停46FPS）未采信。IL2CPP暂不安装；HPA*/流场/并行A*/Burst A*未实现。未推GitHub。

## 0.9.0.302 (2026-12-27, 人类队伍路径复用 + Burst VAT，本地未发布)

- 0.301 首次打包失败：Burst BC1016（VatTypeJob 里 `Thread.CurrentThread` 不支持）；删除 VAT 线程号诊断后 0.302 构建成功，Verify **188 files match**（新增 Unity.Burst.dll/.pdb、lib_burst_generated.dll）。
- 人类操作队伍（非 AI 控制）在 Gathering/Building、旧路仍通、目标格一致且未超32地图版本时可复用旧路；AI 队伍保持原清路行为。SimBench 标准42项全 PASS；perfmap6 t60 A* 733.3→675.6ms、A* 调用22,940→22,121、path 0.86→0.80ms、Step 2.18→2.06ms（单位构成轻微变化，非纯环境 A/B）。
- VatTypeJob 加 BurstCompile，asmdef 引用 Unity.Burst；vatThreads 诊断移除。Player 0.302 启动/截图正常。
- IL2CPP 模块存在但缺 MSVC 工具链；需安装 VS Build Tools。尚未试预算一致全局复用、仅开路复用、HPA*/流场/并行 A*/Burst A*。未推 GitHub/未发布。

## 0.9.0.300 (2026-12-27, 工地直走，本地未发布)

- UpdateBuilding：建造者先试“工地外缘朝自己一侧”的直线落点（40m内且 LineClear），直达则不走 A*；否则回退旧中心 A*。建筑 A* 9,204→7,009，总 A* 调用 -5.1%、A* 时间 -5.2%；标准42项全 PASS。
- 失败回退：带寿命的农民路径复用、跨版本平滑期缓存、A* 启发值缓存、路径缓存 Dictionary 索引、无直线回退的“始终外缘 A*”。均已撤回。
- build0.300、Verify186、Player截图正常；未推 GitHub/未发布；最新 Release 仍 v0.9.0.299。无干净 Player FPS A/B。

## 0.9.0.299 (2026-12-26, 寻路/AI/雾保守优化，已发布 GitHub Release)

- 尝试工人路径版本复用（全部/仅Building/最近交货点接共享路线）均被 grow/expand/pathfix/opening 回归否决，全部回退并记录。
- 保留：PathService同格快路；AI Capture/Snapshot/仓库查询改索引与本地缓存；A*已闭合格提前跳过；雾建筑视野基图缓存。
- SimBench42、StartupCheck、UiLayoutCheck PASS；0.299发布Verify186；Player启动/截图正常。性能测量因系统占用噪声大，未取得干净A/B；0.295干净基线仍在。
- **发布**：发布源提交 `9f084de97ff9c9f2baf3f3e5a966dabda3778ead`；[Release v0.9.0.299](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.299)，附件 `IronCrown-0.9.0.299-win64.zip`（76,997,556 bytes，SHA256 `574A295163A2DCDE8FF2B682A318A457B77D6C8920E467B08EEFE221B750C7BB`）。远端 1,282 blobs，商业字体不在树中、无乱码路径；删除本地旧 `Build\IronCrown-0.9.0.126-win64.zip`。

## 0.9.0.298 (2026-12-26, 真实影子调研与阴影设置合并，仅本地)

- 调研确认真实高模兵影子已经通过 DrawMeshInstanced + VAT shader 的 instancing/addshadow 走 GPU instancing；实测高模影子相对低模代理只多约0.4ms GPU、5 draw calls，FPS 基本相同。记录 Unity shadow cascades/distance/resolution 与 per-cascade caster culling 的后续方向。
- 设置合并：移除性能页“单位阴影”；显示→外观/系统→阴影改为 关/真实高模/混合200/低模代理 四档，映射原 Shadows+UnitShadow 键；默认真实高模。StartupCheck映射断言、UiLayoutCheck PASS；0.298 Verify186。
- 其它未优化点清单写入 README（AI Situation.Capture 全扫、TMP字符串、HUD小地图已小、Burst/IL2CPP 受工具链限制）。

## 0.9.0.295–0.297 (2026-12-26, 建筑空间网格/HUD索引/索敌削峰，仅本地)

- **0.295（诊断）**：8m建筑中心粗网格随建筑索引增量维护，NearestEnemy建筑查询只扫附近格；单位索敌先测距剪枝再视线；HUD训练面板改用 BuildingsOf 索引列表、BuildingShortName按兵营列表编号、队列计数复用数组。干净A/B：真实高模暂停138.8/142.9FPS、运行101.9/102.0FPS、主线程6.98/6.84ms、模拟3.06/2.93ms；低模代理暂停138/145.5、运行100.4/100.5，GPU只差约0.4ms；低模不值得，默认真实。SimBench42、UI/Startup PASS。
- **0.296（诊断）**：HdVatRenderer镜头预筛、Id相位打散目标重试；SimBench42 PASS；真实高模下的复测被系统负载污染，数据作废，未使用为结论。
- **0.297（发布）**：同0.296代码，FrameTimingStats关；编译+Verify186。未推GitHub。

## 0.9.0.293–0.294 (2026-12-26, 单位阴影模式，仅本地)

- **0.293（诊断）**：新增 `GameSettings.UnitShadowIndex`（真实高模/混合200/低模代理），默认真实高模；HdVatRenderer 按模式决定 VAT 自身是否投高模阴影、RenderBatches 决定低模代理；设置→性能→单位阴影；`--unit-shadow` 测试覆盖；修复显示页第8行重叠（挪到性能页+缩短选项名）。StartupCheck/UiLayoutCheck PASS；0.293 build Verify186。
- **0.294（发布）**：同0.293设置，FrameTimingStats关；0.294启动/真实高模截图正常。0.291/0.292 的FPS为低模代理模式；真实高模的干净FPS对比本轮因系统进程占用未取得。未推GitHub。

## 0.9.0.291–0.292 (2026-12-26, 细粒度性能优化，仅本地)

- **0.291（诊断）**：单位/建筑/资源点相机包围圆预筛；草扫描限制在视野方形区域；小地图地形+迷雾底色缓存与暂停跳过重画；训练队列 StringBuilder 复用；高模预算统计降频；AI Situation/数组复用。t210 干净实测：暂停FPS131.9/141.3、主线程4.83/4.28ms、GPU4.64ms；运行自动减速72.6/68.8FPS、主线程11.52/12.05ms、模拟6.81/7.64ms；关自动减速32.6/25.7FPS；顶点3.23M（旧4.93M）；Draw Calls228/SetPass193。SimBench 42项 PASS。
- **0.292（发布）**：同0.291优化，FrameTimingStats关；SimBench42项与 HdBuildingCheck/RenderCheck/StartupCheck/UiLayoutCheck 全 PASS；编译+Verify186；Player启动/截图（batch292_shot.png）正常。未推GitHub。

## 0.9.0.286–0.288 (2026-12-26, 自建高清建筑批渲染，仅本地)

- **0.289 更正**：0.286–0.288 漏乘部件 prefab root-local 矩阵，建筑按原始 GLB 尺寸绘制，城堡/箭塔/兵营异常大；该版截图和性能数据不作为最终验收。
- **0.286（诊断）**：`HdBuildings` 全量重写为启动期部件描述表 + 每帧矩阵收集 + `Graphics.DrawMeshInstanced`；21 个等级模型、146 个材质子网格（队伍色21）；保留施工高度、队伍色、倒塌幽灵、迷雾与视锥裁剪；不再每栋建 Renderer。加发行版 ProfilerRecorder 的 Draw Calls/SetPass/顶点计数与 `[BatchAudit]`/`[渲染统计]` 输出。
- **0.287（诊断）**：远景低模兵按真实相机视锥裁剪；HD 建筑阴影代理按 HdLod 可见半径裁剪。0.287 t210 测量（建筑尺寸错误版本）：活动 Renderer 从 15,843 → 2；总绘制 228、SetPass 193、顶点 5.45M；HD 楼 50 次调用覆盖 158 栋/1344 部件实例；暂停 FPS 79.8/80.5、主线程6.9/6.2ms、GPU11.1ms；运行自动减速35.4/34.9FPS。截图暴露建筑过大，数据不作视觉验收。
- **0.288（发布）**：加 VAT 高模阴影预算（200单位，超过改低模代理）、可见高模兵上限（复用「高清保护」900/1800/关闭，HdLod 每0.1s按可见候选收紧半径；未触发时不降级）；HdBuildingCheck/RenderCheck/StartupCheck/UiLayoutCheck PASS；build 0.288/Verify186。未推GitHub。

## 0.9.0.289–0.290 (2026-12-26, 修复高清建筑尺寸，仅本地)

- **0.289（诊断）**：`HdBuildings.DrawInstanced` 补乘 `part.Local`（prefab 归一化缩放/偏移/旋转），修复城堡/箭塔/兵营巨大；截图复核恢复正常。t210 干净聚焦实测（修复后）：暂停 FPS 104.3/108.2、主线程6.51/6.35ms、GPU5.18/5.20ms；运行自动减速47.8/42.3FPS、模拟11.39/13.00ms；关自动减速23.0/21.3FPS；Renderer2、Draw Calls228、SetPass193、顶点4.93M；HD楼50次调用覆盖118栋/1064部件。
- **0.290（发布）**：同0.289修复代码，FrameTimingStats 关；编译+Verify186；Player 启动/截图复测正常。未推GitHub。

## 0.9.0.283–0.285 (2026-12-26, 主线程定位与修复，仅本地)

- **0.283（诊断）**：加 FrameTimingStats 与 `PerfAudit` 主线程分段计时。t210 暂停时主线程 20.9–22.6ms、GPU 约9.6ms；最大分段为 `HdBuildings.Update` 11.8–12.4ms，其次 renderBatches 3.3–3.8ms、minimap 2.2–2.5ms、hud 0.6–0.7ms（训练栏0.4–0.5）、hdUnits/VAT 0.6ms；运行段主线程47–53ms，其余主要是模拟。
- **0.284（诊断）**：`HdBuildings` 池对象加变换缓存，跳过 Id/等级/位置/进度未变时的每帧 Transform 写入；小地图用 `SimpleAi` 轻量情报属性替代每敌方 AI 的 `Capture`；加模拟/SFX 分段计时。训练栏10Hz刷新被 UiLayoutCheck 判定排队后不即时显示，已回退。0.284 t210 Player 复测因窗口被最小化、420s 未到目标而超时，无有效数据。
- **0.285（发布）**：含0.284的主线程修复；标准 SimBench 42项、StartupCheck/RenderCheck/UiLayoutCheck、compile 全 PASS；build 0.285/Verify186。后续需一次后台但不最小化的干净 Player 测试确认收益。未推GitHub。

## 0.9.0.282 (2026-12-26, 发布候选/本地构建，未推 GitHub)

- **渲染优化**：补光 `LightRenderMode.ForceVertex` 去掉 ForwardAdd；`Camera.allowHDR=false`；MSAA 不再强制 4×，跟随 QualitySettings 并封顶 2×；高清建筑 glTF/队伍色材质开 `enableInstancing`，Renderer 关无用光/反射探针与运动矢量。期望自动 GPU instancing 合批，保留原模型/队伍色。
- **A* 优化**：农民版清诊断 `PathStillClear` 默认关闭（仅探针开）；`GridMap.PathBlockVersion` 只在新堵路/地形变化时递增，开路不递增；军事路径建路时记录 `Unit.PathBlockVersion`，只开路变化时直接保留旧路径，不再重扫。固定请求/节点预算与 FIFO 已存在，保留。
- **证据**：标准 SimBench 42 项 PASS；高负载 perfmap6 215s/4300 tick 平均6.01ms/tick、p99 21.65ms、path均1.67ms；军队路径版本复用134,359次。0.281诊断构建加 FrameTimingStats；0.282关闭。
- **失败测试**：0.281 t210 Player 首窗口遭遇约17分钟系统挂起，窗口数据作废；runner超时后停止，无残留、无运行时异常。随后 runner 加 `-PreventSleep`，0.282 干净复测成功（后台、未最小化，t210 在131.5s到达）：暂停模拟约49.4/49.2 FPS，运行+自动减速约21.3/21.1 FPS，关自动减速12.9/14.6 FPS；外部GPU约20–65%，说明后期瓶颈转到主线程/Game层渲染准备，详见README第202轮。

## 0.9.0.281 (2026-12-26, 诊断构建，仅本地)

- 在0.280基础上加渲染优化和A*路径版本/探针开关；启用 FrameTimingStats；标准 SimBench 42项、compile、StartupCheck、RenderCheck、UiLayoutCheck PASS；build 0.281、Verify186。未推GitHub。

## 0.9.0.280 (2026-12-26, 仅本地构建，未推 GitHub)

- **性能页**：原“失焦继续运行”改为“最小化/失焦继续运行”（Unity 只有一个 `Application.runInBackground`，最小化与失焦共用）；新增“自动模拟减速”开关与“减速下限”12.5%/25%/50%/75%。默认开/25%，即时生效并持久化；命令行 `--time-dilation on|off` 仍优先。关闭自动减速后高负载下帧循环更容易积压 tick，界面提示已写明。
- **界面/行为接线**：`GameSettings` 新增 `AutoSimThrottle`、`SimThrottleMinIndex`；`SimulationPacing.MinDilation` 改为可配置；`PerformanceProfile.ApplyRuntime` 统一应用自动减速开关/下限与后台运行；`BattleBootstrap.LoadSettingsForStartup` 不再只按 CLI 决定自动减速。
- **校验/构建**：compile、StartupCheck（含新字段往返、默认值、自动减速设置生效）、UiLayoutCheck（性能页新行/布局）PASS；build **0.9.0.280**，Verify **186 files match**；FrameTimingStats 已在0.280关闭（仅 `IRONCROWN_FRAME_TIMING=1` 的诊断构建启用）。

## 0.9.0.279 / 0.278 / 0.277 (2026-12-26, 诊断/修复构建，仅本地)

- **0.277**：`World.NearestEnemy` 建筑循环先测距、再检查可见性与 `HasAttackSight`/LineClear，避免塔和空转兵对全图几千建筑做昂贵视线检查；选择顺序/同距取舍不变。SimBench 6 项相关回归 PASS，全套未重跑。
- **0.278/0.279**：新增 `-diagperf/-diagperf2` 同进程暂停/运行/关自动减速固定窗口、`[Measure]` FrameTiming 字段（需 `IRONCROWN_FRAME_TIMING=1`）、runner `-KeepForeground`。实测 t20 高负载回放运行约99–101 FPS、暂停112–113 FPS；t210 窗口大量最小化时暂停约76 FPS、运行自动减速60→27 FPS、关自动减速1.9–8.4 FPS；主线程晚期尖峰（路101.9ms/AI114.4ms/单位100.5ms）。详细数据与限制见 README 第二百零一轮。
- **注意**：测量期间我的后台 SimBench 曾与用户手动试玩重叠，相关7 FPS读数已作废；后期测试窗口也大量被最小化，仍需干净复测。

## 0.9.0.276 (2026-12-26, 仅本地构建，未推 GitHub)

- **固定墙钟采样**: `[Measure]` 输出每窗真实 UTC 起止、墙钟 avg/p50/p95/p99/min/max、采样帧数、暂停/运行、simDelta/simRate、Time.deltaTime/unscaledDeltaTime/timeScale、标签/单位/建筑、屏幕/vsync/targetFps、VAT Job/线程计数；标签测试改为每模式固定窗口、两轮 Smart→All→Off；`-measuresec/-measurewindows/-labelrounds`；`-replayperf/-liveperf` 直接跑固定窗口。
- **外部 runner**: `Tools/RealPlayerTestRunner.ps1` 写 `Tools/TestResults`（不再写会被编辑器清空的 `temp`），每2s记录前台/最小化/可见/5×5遮挡/系统CPU/游戏CPU/游戏GPU/内存/线程；单GPU counter >150% 毛刺丢弃；60s后连续20s无CPU/GPU进展判挂死并停止；退出先等10s图形释放。`-vatjobthreads on`、`-vatjob off` 为测试开关。
- **VAT Job 首块**: 加 `com.unity.collections 1.2.4`；`HdVatRenderer` 用5个兵种各自的 `IJobParallelFor` 做每帧状态机/动画行/矩阵/Tint，主线程筛选/输入/绘制，原生状态槽按 unit.Id 保留；`worker>1` 且筛选≥64默认走 Job，否则顺序回退。**仅渲染；Sim/AI/寻路仍单线程**，未用 Burst。
- **实测**: R1 回放 t30：Job on16 墙钟496帧/5.008s≈99fps、avg10.096/p508.534ms，`jobWorkers=16`、`vatThreads=3/7/5`、`vatSerial=0`、Job计数增量与帧数一致；Job off16 为 `vatJobs=0`、线程0。但两组外部CPU 7.3% vs 20.2%、GPU 83.6% vs 28.7%，不可作A/B。R2 on16和标签测试先后卡在 D3D `kGfxCmd_SyncAsyncResourceUpload 10245`；GPU空闲后单次重试 R2 on16 成功（p50 8.499/8.431/8.707ms，主机CPU6.1%/GPU89.9%），紧接着 R2 off16 再挂死，批处理按runner非零退出停止。无测试用残留进程；之后17:00用户从Explorer手动启动的无参数前台实例成功进入游戏，普通使用不一定要重启，但自动runner仍不稳定，继续自动测试需重启或改用更安全的启动节奏。
- **发现**: 同一平稳窗口引擎 `Time.deltaTime≈4.163ms` 而墙钟 avg≈10.1ms（`timeScale=1`），旧 `[渲染统计]` 的FPS240/帧4.16ms不是墙钟帧率；模拟在该条件下只跑约0.4×，因此暂停/运行与性能 A/B 必须用新墙钟窗口，不能再用 `[渲染统计]`。A/B 仍无收益结论。
- **校验/构建**: build 0.9.0.276，Verify 186；StartupCheck/RenderCheck/UiLayoutCheck PASS；Sim 源未改，6个SimBench selected PASS；原始批量日志被随后 headless 自检清空 `temp` 丢失（教训/改结果路径）。详见 [docs/实机验证-Job多线程与固定窗口采样-0.276.md](docs/实机验证-Job多线程与固定窗口采样-0.276.md)。

## 0.9.0.275 (2026-12-26, 中间构建，仅本地)

- `[Measure]`/测试日志补 jobWorkers；`-vatjobthreads` 收集受开关保护，关闭时不写线程 ID；为0.276之前的中间构建。

## 0.9.0.274 (2026-12-26, 中间构建，仅本地)

- VAT Job 增加执行线程 ID 统计与 `vatThreads` 输出；真实 Player 实测（worker16）3 个 worker 线程；中间构建。

## 0.9.0.273 (2026-12-26, 中间构建，仅本地)

- 固定墙钟 `[Measure]`、`com.unity.collections 1.2.4` 与 VAT Job 第一版；`-vatjob off` 顺序回退；中间构建。

## 0.9.0.272 (2026-12-26, 仅本地构建，未推 GitHub)

- **复核更正（用户质疑后）**：CPU<15%，撤回“宿主CPU负载主导”；`[渲染统计]`采样间隔不定、FPS为瞬时`smoothDeltaTime`值，性能A/B数据作废；项目无IJob/Unity.Jobs调度，worker数只设置全局JobWorkerCount，游戏主工作未使用worker，worker A/B无效。240FPS由本机Ultra档vsync+240Hz显示器解释。
- 真实Player测试完善. `[渲染统计]`末尾加`聚焦/后台`字段（0.272实测`Application.isFocused`在后台仍回报True，不可作为焦点证据）；标签测试改为等待每个模式3条统计；新增`-replayperf <模拟秒>`（worker A/B）与`-liveperf <模拟秒>`（性能模式live A/B）；新增测试脚本`Tools\RealPlayerTestRunner.ps1`（还原焦点、只清理本测试PID）。
- 实测. 标签：0.272回放180s暂停，3074单位/3850建筑，自动相机后Smart=30/All=160/Off=0，每模式3样本；worker4/8/16/31(32被夹)到60s各3样本；性能模式改成两次live（balanced开AI0.75s/关0.50s，到60s waited83.5/126.8s）。用户同时使用Edge，FPS在14–240间跳动，性能A/B无干净结论。
- 构建/验证. compile14.0s / StartupCheck16.7s / UiLayoutCheck19.0s / RenderCheck14.0s PASS；42 SimBench exit0；build **0.9.0.272**，Verify **186 files match**；未推GitHub。测试后无IronCrown/Tuanjie残留。详见 [docs/实机验证-后台运行与性能A-B-0.272.md](docs/实机验证-后台运行与性能A-B-0.272.md)。

## 0.9.0.271 (2026-12-26, 中间构建，仅本地)

- 测试用`-labelcam <zoom>`：暂停后把镜头放到友军密、建筑/资源标签较少的位置，一次自动标签测试选出zoom10视野，Smart=30/All=160。

## 0.9.0.270 (2026-12-26, 中间构建，仅本地)

- 失焦继续运行设置. 新增`GameSettings.RunInBackground`（默认开，保存`IronCrown.Settings.RunInBackground`）；设置→性能新增「失焦继续运行」开/关；`Application.runInBackground`在启动/应用设置时生效。
- 命令行/自检. 新增`--run-in-background on|off`覆盖；StartupCheck覆盖全部设置往返、缺省默认开、CLI；UiLayoutCheck覆盖新行；关闭后恢复旧版失焦暂停。

## 0.9.0.269 (2026-12-26, 仅本地构建，未推 GitHub)

- 测试CLI. `-replay <path>` 启动后自动载入录像；`-labeltest <秒>` 4×推进到目标模拟时间（最多等300s实时）后暂停，Smart→All→Off各采样约35s并正常退出；仅测试用，正常启动不受影响。
- 真实Player标签验证（用户授权一次GUI）. PID29784，13:48:25启动、13:55:31前正常退出。录像8445tick/1347条玩家命令，启动workers16/31（高）、RTX5060 Laptop独显7810MB；自动推进到265.66s后暂停（目标340未到），3276单位/3678建筑保持不变，Smart→All→Off切换成功，`A*实际92542/原始格10237/超长跳过0`输出；日志无运行时异常。测试直接调用TogglePause/CycleLabels，未按P/L实体键，也未点启动页/回放列表。
- A/B限制. Smart活跃标签52→160、All160→134、Off0；Smart后段/All都顶到160上限；帧耗时样本重叠（Smart28–67、All6–60、Off5–77 FPS），无干净标签性能结论。worker数/性能模式A/B未跑。
- 文档. 新增[实机验证-标签A-B-0.269.md](docs/实机验证-标签A-B-0.269.md)；README更正标签键为L、模式为仅受伤/全部/关闭；验收对照与测试清单同步。
- 验证/构建. compile13.8s / StartupCheck10.6s / UiLayoutCheck11.9s / RenderCheck10.3s PASS；build **0.9.0.269**（Build.ps1 28s，总31.5s）；Verify **186 files match**；未推GitHub。
- 清理. 游戏进程已退出并复查无IronCrown/Tuanjie/UnityCrashHandler残留；未启动第二个GUI。

## 0.9.0.268 (2026-12-26, 仅本地构建，未推 GitHub)

- 原始格缓存对照. 4路×512组哈希2048槽命中6,818/A*95,705；1024槽顺序扫描命中11,398/A*91,125；均不如512槽顺序扫描11,106/A*91,417，已回退；300s超长跳过0，不扩容量。
- 真实日志可观测. `[渲染统计]`末尾新增`A*实际/原始格/超长跳过`累计字段；PathService新增RawCacheSkipsLong；真实Player测试清单改用暂停态L循环标签并采集该字段。
- 验证/构建. 42个SimBench exit0；compile15.1s / StartupCheck10.3s / UiLayoutCheck12.8s / RenderCheck9.9s PASS；build **0.9.0.268**（Build.ps1 26s，总29s）；Verify **186 files match**；未推GitHub。
- 范围. 相对0.267无新性能收益；真实Player A/B、HPA*、完整Maneuver、Android实机未做。

## 0.9.0.267 (2026-12-26, 仅本地构建，未推 GitHub)

- A*原始格缓存. PathService新增512槽×256格原始格序列缓存（key=起终点格+地图版本）；命中后按当前起点重新Smooth，并用首次A*展开数扣节点预算（LastChargedExpanded）；与128槽拉直航点缓存分开。失败路径/超长路径不缓存。
- 行为等价. 同300s录像A/B：FindPath355,298、PathBuilds348,555、预算挡住26,907、节点挡住1,691、终局4,226单位/3,380建筑一致；实际A*102,523→91,417（命中11,106），实际展开98,469,672→96,682,569。Step11.12→10.03ms、路径3.07→2.82ms、A*16,543.6→15,253.1ms；host pre2.06→1.95，时间差不能全归缓存。
- 探针. 新增 `pathcache`（命中后路径逐点同全新A*、预算扣减相同、A*次数不变）；42个SimBench exit0；teammatch仍913/988s。
- 验证/构建. compile37.5s / StartupCheck10.4s / UiLayoutCheck11.8s / RenderCheck9.9s PASS；build **0.9.0.267**（Build.ps1 26s，总29.3s）；Verify **186 files match**；未推GitHub。
- 范围. 不减少请求条数/预算消费；HPA*未做；真实Player A/B与Android实机仍未做。

## 0.9.0.266 (2026-12-26, 仅本地构建，未推 GitHub)

- 玩家输入覆盖风筝. 新增 `ClearPlayerKiting`；非AI阶段的IssueGroupMove/CommandAttack/CommandStop清掉Kiting/KiteHold/KiteReenter/KiteGroup意图；AI Tick内自主命令不受影响。
- 探针. 新增 `kiteinput`：弓兵进入风筝后下Move/Attack/Stop，风筝状态均立即清除且Move→Moving、Stop→Idle，PASS；40个SimBench exit0；teammatch仍913/988s，default计数不变。
- ALT地标实验（已回退）. 地形-only Dijkstra地标+max(octile,ALT)探针全过，但300s A*102,523→105,895、展开98.47M→90.18M（每搜索−11%）而path2.43→2.69ms、Step8.79→8.90ms；teammatch 2v2 913→757s、3v3 988→839s；无净收益且行为漂移，全部恢复。
- 验证/构建. compile13.0s / StartupCheck10.6s / UiLayoutCheck12.0s / RenderCheck13.4s PASS；build **0.9.0.266**（Build.ps1 25s，总28.3s）；Verify **186 files match**；未推GitHub。
- 范围. 完整Maneuver、kitewall、P4/HPA*、真实Player A/B、Android实机未做。

## 0.9.0.265 (2026-12-26, 仅本地构建，未推 GitHub)

- ThreatScore(viewer,enemy). 基权×克制系数×正在攻击己方系数−距离；打viewer×1.25、友军单位×1.12、友方建筑×1.06；敌方克制viewer最多×1.28，被viewer克制最多×0.97。风筝选点(BestKiteThreat)/群体方向/临时射击/AI集火共用。
- AI 集火. PickFocusTarget取本队第一个在役远程兵作viewer，在原有价值/血量/反堆叠/8秒锁定/迟滞及兵种倍率上乘入克制/攻击己方系数；无远程兵退回旧行为；全局自动索敌未改。
- 探针/回归. 新增 `threatscore` 探针三项全过；39个SimBench exit0。行为变化：teammatch 2v2仍913s、3v3 806→988s；300s A*100,962→102,523、展开93.05M→98.47M、无威胁退出3,290→3,830、终局4,163→4,226。
- 验证/构建. compile15.7s / StartupCheck10.3s / UiLayoutCheck11.9s / RenderCheck9.9s PASS；build **0.9.0.265**（Build.ps1 26s，总28.8s）；Verify **186 files match**；未推GitHub。
- 范围. AI viewer为第一个远程兵近似（当前仅有弓兵）；kitewall/kiteinput、完整Maneuver、P4 HPA*、真实Player A/B、Android实机未做。

## 0.9.0.264 (2026-12-26, 仅本地构建，未推 GitHub)

- SimRuleGuard. 新增 `SimRuleGuard`、`CommandType.Rule=19`、`World.RequestAiThinkInterval`、`RulesLocked/RuleEvents`；单机对局中显式改性能档的 AI 思考间隔时立即生效并录制 Rule 事件，无录制器/回放/锁定/GameOver/AI阶段拒绝。
- 接线. PerformanceProfile.ApplyRuntimeRules 与 BattleBootstrap MidMatchRuleChanger；回放世界和record=false世界锁规则；SettingsPanel 原有 ApplyAll 即可在局中切换性能档；其他 Sim 参数仍冻结。
- 回放验证. 新增 `ruleevent` 探针：改规则、锁定拒绝、无录制器拒绝、序列化、回放锁定、回放生效六项全 True；38 个 SimBench exit0，旧 replay/default/teammatch 保持 PASS。
- 引擎/构建. 新文件首轮编译 CS0103，重跑编译0 errors并生成.meta；StartupCheck10.3s（规则守卫OK）/UiLayoutCheck12.8s/RenderCheck10.0s PASS；build **0.9.0.264**（Build.ps1 27s，总29.8s）；Verify **186 files match**；未推GitHub。
- 范围. 项目无联机模式，RulesLocked仅为未来联机锁；局中可变规则仅AI思考间隔；无新性能测量。

## 0.9.0.263 (2026-12-26, 仅本地构建，未推 GitHub)

- 残血撤退止血. 新增 `SimpleAi.IsRetreating`；AI 的 AttackMoveArmy/ReinforceFront/MoveArmy/首次进攻选集跳过残血撤退单位，回血后清除旧 id 重新加入，不再刚撤回家就被 25 秒重发的攻击移动拉走。
- 探针. 新增 `kiteretreat`：残血弓兵退回主城后被攻击移动/集团后撤排除，健康兵正常入选，回血后重新加入，PASS。37个 SimBench exit0。
- 无性能回归. 300s回放 A*100,962 / 展开93,050,564 / 终局4,163单位，与0.262完全一致；teammatch仍913/806s。
- Android 盘点. 新增 `docs/Android-可验证范围.md`：本机无 AndroidPlayer 模块、无触控输入；仅列可验证范围与缺口，未构建、未实机。
- 验证/构建. compile15.2s / StartupCheck10.7s / UiLayoutCheck12.6s / RenderCheck10.2s PASS；build **0.9.0.263**（Build.ps1 37s，总39.9s）；Verify **186 files match**；未推GitHub。
- 范围. 未做完整 Maneuver 状态机；kitewall/kiteinput、HPA*、真实Player A/B、SimRuleGuard仍缺。

## 0.9.0.262 (2026-12-26, 仅本地构建，未推 GitHub)

- 真实日志农民路径计数. `[渲染统计]` 末尾增加 `农民X 军队Y 农民路径 版清A / 可复用B`；单位构成每10s统计一次，版清/可复用来自Player/AI农民的地图版本路径失效分支。`perfmap6` 增加存活构成与路径失效计数；不改变游戏行为。
- 路径保留实验否决. 全团队保留农民通畅路径导致 expand 失败、2v2 1500s TIMEOUT、3v3 806→1118s；只让非AI接管的玩家农民保留则300s A* 100,962→105,274、区域拒绝977→31,431、终局4,163→4,306单位（仅保留258次）；两者均回退，pathfix D项恢复旧断言。
- 基线观察. 农民1,442/军队2,721；A*总100,962，农民58,086（57.5%）；地图版本清农民路径71,836次，其中65,377次旧路仍通；资源走廊命中311,340、接不上56,131；流场构建98/命中3。
- 验证/构建. 36个SimBench exit0；compile16.2s / StartupCheck10.3s / UiLayoutCheck12.3s / RenderCheck10.1s PASS；build **0.9.0.262**（Build.ps1 30s，总32.6s）；Verify **186 files match**；仅本地，未推GitHub。
- 范围. 农民路径失效/版本失效未解决；P4 HPA*、P3剩余、暂停态标签A/B、真实Player worker/性能模式A/B、SimRuleGuard、Android未做。

## 0.9.0.261 (2026-12-26, 仅本地构建，未推 GitHub)

- 威胁权重共用. `KiteThreatWeight` 提升为公共 `World.ThreatWeight`；风筝逃向、临时射击、AI PickFocusTarget 共用。AI 原来硬编码的骑兵×1.12/弓兵×1.08 改为 `0.8+0.1×weight`（骑兵1.2/弓兵1.1/长枪1.05/步兵1.0/农民0.85）；价值/血量/反堆叠/锁定/迟滞保留，自动索敌未改。
- 探针. 新增 `threat`：长枪基础分比步兵低1%但威胁权重更高，AI仍选长枪，PASS；`focustarget`保持PASS；36个SimBench exit0。
- 行为. teammatch 2v2 1087→913s、3v3 874→806s；300s同录像计数与0.260完全相同（FindPath355,014/A*100,962/终局4,163单位），host慢约2倍，不能比耗时。
- P4否决. 索引堆reduce-key使A*+10.7%、展开+12.1%；邻居循环内联无可靠收益；均回退，GridPathFinder保留原实现。
- 验证/构建. compile19.8s / StartupCheck10.7s / UiLayoutCheck12.0s / RenderCheck10.6s PASS；build **0.9.0.261**（Build.ps1 27s，总29.8s）；Verify **186 files match**；仅本地，未推GitHub。
- 范围. 完整ThreatScore、RetreatHome/Maneuver、kitewall/kiteinput/kiteretreat、Hold提前恢复、P4 HPA*、暂停态标签A/B、真实Player worker/性能模式A/B、SimRuleGuard、Android未做。

## 0.9.0.260 (2026-12-26, 仅本地构建，未推 GitHub)

- 风筝无威胁退出. Kiting 中连续0.4s没有近战威胁（或同组威胁）即退出，不再跑到旧退点；退出仍进入1.2s Hold/0.5s再进入迟滞；新增 `KiteNoThreatSince`/`KiteNoThreatExits`，`perfmap6`输出退出次数。
- 探针. 新增 `kite`：退出延迟0.45s、距旧退点3.0m、Hold内不动/Hold后前进，PASS；`kitehold`/`kitethreat`/`kiteformation`/`allattackkite` 保持PASS。
- 300s. host本轮更慢；FindPath367,814→355,014、A*109,784→100,962（−8.0%）、A*展开101,011,277→93,050,564、Kiting A*7,377→2,576、无威胁退出3,290；终局4,383→4,163单位、3,359→3,390建筑，行为变化明显。
- 验证/构建. 35个 SimBench exit0；compile14.3s / StartupCheck10.7s / UiLayoutCheck12.2s / RenderCheck9.9s PASS；build **0.9.0.260**（Build.ps1 26s，总28.8s）；Verify **186 files match**；仅本地，未推GitHub。
- 范围. Hold期间威胁稳定消失提前恢复未做；RetreatHome/Maneuver、威胁分复用、kitewall/kiteinput/kiteretreat、P4 HPA*、暂停态标签A/B、真实Player worker/性能模式A/B、SimRuleGuard、Android未做。

## 0.9.0.259 (2026-12-26, 仅本地构建，未推 GitHub)

- 农民被建筑挡住修复. 新增 `workerblock` 探针：先复现“房屋压在农民脚下不挪人；最近仓库被围死后仍卡 Returning；目标矿被围死后仍 Gathering”；修复后全部 PASS。
- 建筑压人. 建筑落地时把站在足迹里的非 AI 接管玩家单位挪到最近可通行格；AI 单位暂保持不变，避免 opening/economy A/B 漂移。
- 目标不可达. `PathFailed` 现在在 `TryBuildPath` 返回 -1 时立刻置位（旧失败分支被 FollowPath 清零吞掉）；Gathering 改去最近的同类可达矿，Returning 记住并换可达交货点，运回途中地图版本变化时重验。
- 玩家放置 UI. 预览与落点拒绝压到活资源点；只影响玩家放置，不影响 AI 选址。
- 否决. 全局/AI 禁压资源点：关闭回退时 300s 区域拒绝从约1,002升到287,027，且 opening/expand 回退；AI 选址避开单位也会让 opening 均衡 FAIL；均回退。
- 实测/构建. 34个 SimBench exit0；最终代码复跑 compile18.1s / StartupCheck25.4s / UiLayoutCheck25.1s / RenderCheck20.0s PASS；build **0.9.0.259**（Build.ps1 25s，总28.1s）；Verify **186 files match**。300s：Step8.82ms、A*109,784、区域拒绝946、农民换矿0/换交货点0、移出单位8；A*比0.258高7.8%，行为/终局有漂移，功能修复不是净性能收益。

## 0.9.0.258 (2026-12-26, 仅本地构建，未推 GitHub)

- 0.257 干净标签实机. 用户以 `profile=高 mode=关 timeDilation=关 visualScaler=关` 运行，103条渲染统计；标签 Smart52/All38/Off13。3.3–3.5k单位时三种模式都 FPS3–6、帧220–290ms、模拟300–470ms、渲染约4ms，标签差异被模拟噪声盖住；未暂停，仍缺受控标签开销。关闭 time dilation 后原始性能很差。
- 农民 A* 目标分类. `World` 新增 Gathering A* 目标计数（矿点/农场/其他），300s：Gather A* 40,637 全部为资源矿，农场/其他为0；资源走廊命中269,060、接不上56,784。农场共享路线当前无收益。
- 请求侧实验否决. 短距离直线可达时跳过共享走廊：A* 105,308（+3.4%）、区域拒绝16,749、失败16,714、无法接入10,725、行为漂移；回退。未来只能降低单次 A* 成本/HPA* 或改采集移动模型。
- 日志扫描降频. `[渲染统计]` 每10s的 `FindObjectsOfType<Renderer>()` 改为约每60s一次，中间用缓存；仍保留诊断日志、内存日志和HUD性能行。未做真实Player复测，不宣称帧率提升。
- 验证/构建. 31个 SimBench 模式/组合 exit0；compile44.5s / StartupCheck10.0s / UiLayoutCheck11.8s / RenderCheck9.9s PASS；build **0.9.0.258**（Build.ps1 26s，总28.6s）；Verify **186 files match**；0.258 仅在本地，未推 GitHub。

## 0.9.0.257 (2026-12-26, 已发布 GitHub Release)

- 寻路末段修复. `PathService.Smooth` 改为先校验上一航点→真目标再替换/追加末航点，避免最后一段切墙；新增 `SimBench pathclear` 固定 fuzz。修复前 41/2873 条末段非直线，修复后 0/2873；31个 SimBench 模式/组合 exit 0。300s 同录像 FindPath 362,400→355,872、A*106,510→101,815；该轮宿主负载更高，不能当纯性能收益。
- 0.256 实机验证. 用户 0.256 会话（性能模式开、Auto→高、worker16/31、RTX5060 Laptop 独显7810MB）69条渲染统计；标签 Smart61/All5/Off3。time dilation 实测在4.3–4.5k单位附近把实速降到0.45–1.00×，FPS23–69（0.251同量级FPS3–5），代价是模拟变慢；视觉 scaler 在L0/L1/L2间切换12次，L2把标签上限压到80；标签A/B被混淆，仍缺干净对照。
- 无干扰开关. `--time-dilation on|off`、`--visual-scaler on|off` 加进 CLI 解析并在启动同步 Enabled。建议干净标签测试：`--perf-profile high --perf-mode off --time-dilation off --visual-scaler off`。
- 否决. WorkerLaneJoinRadius 12→20m 使无法接入51,546→36,544，但A*106,510→112,484并行为漂移；回退12m。
- 验证/构建. compile 14.7s / StartupCheck 10.1s / UiLayoutCheck 11.6s / RenderCheck 10.1s PASS；build **0.9.0.257**（Build.ps1 93s，总95.6s）；Verify **186 files match**。
- 发布. 发布源提交 `93576136eeabf59b28de309cc89bc5af5ce85194`；[Release v0.9.0.257](https://github.com/AgnesDavid/IronCrown/releases/tag/v0.9.0.257)，附件 `IronCrown-0.9.0.257-win64.zip`（76,918,419 bytes，SHA256 `B460782C43F4034A260DB28B9A5BC7D01A8E6C147228D5FE27E0CFFE27391EDF`）。
- 范围. 干净标签A/B、真实Player worker/性能模式A/B、P4请求治理/HPA*、P3剩余、SimRuleGuard回放规则事件、Android未做；`D:\finger-empire\Build` 空。

## 0.9.0.256 (2026-12-26, 本地构建，暂不推 GitHub)

- 动态视觉 scaler. 新增 `VisualQualityScaler`：Auto 档每 2s 采样，平均帧>20ms 且“帧时间−模拟时间”>4ms 连续 2 窗降级、连续 4 窗恢复；L0 用户原设置，L1 关阴影+标签上限120，L2 关阴影+标签上限80。只通过 `EffectiveShadows`/`LabelBudget` 影响渲染与标签显示，不改 GameSettings/LabelMode/模拟/回放。HUD Level>0 时显示 `画质Lx`；`[渲染统计]` 末尾增加 `画质L{Level}`；升降级写 `[视觉自适应]` 日志。
- 接入. BattleBootstrap 每帧累计帧时间与 tick 循环耗时，2s 窗计算并只在 Auto 档调用；BeginGame/ReturnToMenu/进回放时 Reset。PerformanceProfile 选档时也 Reset。
- 验证/构建. 新文件首遍导入后 compile 干净；StartupCheck 新增标签预算160/120/80、压力边界与升降级断言 PASS；UiLayoutCheck、RenderCheck PASS；build **0.9.0.256**（Build.ps1 145s，总196.2s，宿主高负载）；Verify **186 files match**；未推 GitHub；无 GUI/Player。Sim 未改，0.254 的30个 SimBench 模式仍通过。
- 范围/风险. 只降阴影+标签，不含分辨率/风格/特效/视觉LOD；无手动开关；真实0.251渲染≈1ms、模拟主导，此 scaler 大概率不触发，不能解决低帧；0.255/0.256 实机未验证；标签 A/B、worker/性能模式 A/B、SimRuleGuard、Android、P4/P3 剩余未做；`D:\finger-empire\Build` 空。

## 0.9.0.255 (2026-12-25, 本地构建，暂不推 GitHub)

- time dilation. 新增 `SimulationPacing`：tick 成本超过 1000×0.85/(请求倍速×20)ms 后自动收窄模拟 wall-clock 速度，下限0.25×，降速快/恢复慢；主循环改为 `_speed × Dilation`，不改每 tick 规则、输入或回放 tick 序列。BeginGame/ReturnToMenu/进回放时重置。算例：70ms@1×→0.607×、10ms@1×→1×、100ms@2×→0.25×；StartupCheck 已断言。
- 显示. `[渲染统计]` 末尾新增实速/设；HUD 第二行减速时开头显示“模拟 ×实际（设定 ×请求）”，未减速时保持原样。
- 验证/构建. 干净 compile、StartupCheck（含时间膨胀计算）、UiLayoutCheck、RenderCheck PASS；build **0.9.0.255**（Build.ps1 32s，总 35.6s）；Verify **186 files match**；未推 GitHub；本轮未启动 GUI/Player。Sim 逻辑未改，0.254 的 30 个 SimBench 模式/组合仍通过。
- 范围/风险. 0.255 尚未在真实 Player 验证；time dilation 不会让单 tick 变快，若 tick>42.5ms 可能只换来“画面较顺但游戏慢放”，需要实机决定默认/开关；标签 Off/Smart/All A/B、真实 Player worker/性能模式 A/B、动态视觉 scaler、SimRuleGuard 回放规则事件、Android、P4 请求治理/HPA*、P3 剩余仍未做；`D:\finger-empire\Build` 当前为空。

## 0.9.0.254 (2026-12-25, 本地构建，暂不推 GitHub)

- 性能档 CLI 覆盖. `PerformanceProfile` 支持 `--perf-profile auto|low|balanced|high|custom`、`--perf-mode on|off`、`--job-workers N`、`--label-mode smart|all|off`（支持 `--key=value`；不写回设置）；`LoadSettingsForStartup` 读取。`[性能档] 启动` 日志多打印 GPU 和命令行覆盖摘要。
- GPU 诊断. `ClassifyGpu` 按设备名把集显/独显/未知分类并记日志（Intel/Iris/UHD、Radeon(TM) Graphics、Apple/Mali/Adreno vs NVIDIA/RTX/GTX/Quadro、Radeon RX/Pro、FirePro、Intel Arc）；只诊断，不参与自动分档。StartupCheck 增加命令行覆盖、标签覆盖与 GPU 分类断言，PASS。
- 性能模式 A/B. SimBench `perfmap6` 增加 `forceAiThinkInterval` 第 5 参数。同录像 15 槽 300s、forceKiteMode=2，AI 0.5→1.0s：Step 9.67→8.12ms、AI 0.77→0.56ms、units 6.69→5.54、path 2.83→2.36ms、终局 4,423→4,131 单位、推兵 AI 11→13/14。改规则导致的差异，不是 worker/画面优化。
- 回归/构建. 30 个 SimBench exit 0；compile 95.3s / Startup 66.9s / UiLayout 75.3s / Render 13.3s PASS（主机高负载）；build **0.9.0.254**（Build.ps1 20s，总 22.9s；0.253 为同改动中间构建）；Verify **186 files match**；未推 GitHub；无 GUI/Player。
- 范围. 真实 Player worker/性能模式 A/B、标签 Off/Smart/All 数据仍无；动态视觉 scaler、time dilation 与 HUD 倍率、SimRuleGuard 回放规则事件、Android、P4 请求治理/HPA*、P3 剩余未做；`D:\finger-empire\Build` 当前为空目录（22:33 观察到，本会话未动）。

## 0.9.0.252 (2026-12-25, 本地构建，暂不推 GitHub)

- P3 群体槽位. `IssueGroupMove` 分配 `OrderId`；`World.UpdateKiteGroups` 每 0.6s 跑一次：同队+同 OrderId+18m 连通（空间桶+并查集）聚簇，按近战威胁重心取后撤方向（40° 迟滞），中心后方 4m、1.3m 间距排槽，`KiteSlot` 跨 pass 保留。任一成员被贴脸整组触发；只有整簇所有槽位都通过可通行/直线/不跨水/远程与敌塔危险区检查才整组退，否则整簇回落单兵风筝。managed 单位跳过逐单位近战扫描，到槽后威胁仍在时不回 AttackMove 前压。
- 探针/验证. 新增 `kiteformation`（8 弓同 OrderId、只贴脸前排；整组进入、8 人全部进过风筝、槽位唯一且稳定）；30 个 SimBench 模式/组合 exit 0；compile 19.9s / Startup 14.0s / UiLayout 15.2s / Render 12.7s PASS；build **0.9.0.252**（Build.ps1 37s，总 40.6s）；Verify **186 files match**；未推 GitHub。
- 0.252 300s. group pass 500 次、簇 101,638、整组触发 932 簇（4,670 人次）、槽位回落 8,151 簇；Step 13.84ms / p50 9.22 / p95 39.93 / p99 118.32；FindPath 362,400 / A* 106,510；终局 4,423 单位/3,374 建筑。该轮 pre 2.43/AI 1.05 高于 0.251 轮，不能当纯性能 A/B；高回落率说明槽位可达性仍需改进。
- 真实 Player 观测. `[渲染统计]` 末尾新增末 tick 分段（总/单/分/路/AI/余/前/后），用于下一局真实慢帧定位。用户 0.251 实机（3v6v6、性能模式关、Smart）：59 条；267–343s（本地测试已停）仍 FPS3–5、帧 185–310ms、每帧模拟 236–320ms、4.4–4.8k 单位。真实 Player 性能仍未达标，标签 Off/Smart/All A/B 仍无数据。自定义 JSON 文件实读为 schema 1，字段完整，但不能证明 Auto 档采用。
- 范围. 本轮无 GUI/Player；暂未做槽位横向排序/连续共享走廊/RetreatHome/0.4s 无威胁退出/威胁分复用到 AI 集火；P4 请求治理/HPA*、P2 深路径 AI 扫描、P0 标签 A/B、性能档 v1 余项仍未做；`D:\finger-empire\Build` 仍 0.246。

## 0.9.0.251 (2026-12-25, 本地构建，暂不推 GitHub)

- P3 行为第一批. `Unit` 新增 `KiteHoldUntil`/`KiteReenterAt`；风筝到达退点或无路可退时进入 1.2s Hold 与 0.5s 再进入迟滞；`AttackMove` 弓兵 Hold 期间原目标不在射程且目标未换时不前压（原目标进射程仍打，Hold 结束恢复）。`ClearKiting` 清理计时。风筝/保持期间原目标在射程外时，用 UnitGrid 选射程内可见敌军，按 `KiteThreatScore`（骑兵4/弓3/枪2.5/步2/农0.5 ×10 − 距离）临时射击，只改朝向与当次伤害，不改 `TargetId`/`Resume`/`AssaultTargetId`。原目标在射程内仍优先。
- 探针/验证. 新增 `kitethreat`（临时开火且长线目标不变；近战110→72、弓兵70→58）与 `kitehold`（t=1.50s 风筝结束，holdUntil=2.70s，Hold 内不动，t=3.00 恢复前进）；29 个 SimBench 模式/组合 exit 0；compile 17.9s / Startup 11.5s / UiLayout 13.3s / Render 11.4s PASS；build **0.9.0.251**（Build.ps1 32s，总 35.7s）；Verify **186 files match**；未推 GitHub。
- 行为/性能. 300s（forceKiteMode=2）：Step 10.79ms，p50 8.31，p95 25.37，p99 53.71；path 3.28ms；FindPath 366,048 / A* 110,479；终局 4,477 单位（弓兵 1,384、kiting 295）/3,290 建筑/推兵 AI 12/14。相对 0.250（Step 9.39、path 2.692、kiting 140、终局 4,330），kiting 单位约翻倍、终局规模变化，是 Hold/临时开火的行为结果，不是纯性能 A/B；主机 pre 也略慢（1.86 vs 1.70）。
- 范围. 无 GUI/Player；P3 群体槽位/整组触发/方向迟滞、威胁分复用到 AI 集火、RetreatHome 统一状态机、kiteformation/kitewall 等探针未做；P4 请求治理/HPA*、P2 深路径 AI 扫描、P0 标签 A/B、性能档 v1 的 worker/性能模式实测、动态视觉 scaler/time dilation/CLI/回放规则事件/GPU 探测/Android 未做；`D:\finger-empire\Build` 仍 0.246。

## 0.9.0.250 (2026-12-25, 本地构建，暂不推 GitHub)

- P4 第一批/A*. `GridMap.GetPathCosts()` 按地图版本缓存扁平寻路代价数组；`GridPathFinder`/`FlowField` 内层按下标读取代价与可通行性，遍历顺序/公式/禁切角/堆 tie 不变。`PathService` 增加仅探针打开的 A*/LOS 分段；World/`perfmap6` 增加寻路来源、结果、按兵种/状态/AttackMove/Kiting 的寻路与 A* 计数、worker lane 统计。
- 数据. 同录像 15 槽 300s、forceKiteMode=2，两轮都开 A* 分段：Step 10.23→9.39ms，units 7.28→6.60（path 3.434→2.692），A* 累计 18,726.6→14,543.3ms，LOS 496.6→439.4，流场 737.0→525.9；FindPath 362,453 / A* 108,396 / A* 展开 98,331,647 / 终局 4,330 单位（弓兵 1,313、kiting 140）/3,298 建筑逐项相同。现有流场 300s 95 次构建、4 次缓存命中，不是主瓶颈。
- 否决记录. 跳过 170,891 次零长度单位请求会让请求预算释放给真实 A*（108,396→120,534）、行为漂移；128→512 缓存也会让 A* 增到 161,049；农民 worker lane 每次接入/线段接入只有 309 次线段命中且行为漂移；四槽流场 LRU 无命中提升。全部回退，0.250 不包含这些改动。
- 真实日志. 用户 0.249（性能模式关）Player.log 确认 `workers 16/31（自动）`、自动→高、AI 0.5s、标签 Smart/160；424–448s 的 FPS3/帧内模拟405–420ms 样本与本会话并发 300s 测试重叠，不能当干净性能基线。
- 验证. 27 个 SimBench 模式/组合 exit 0；compile 18.9s / Startup 12.1s / UiLayout 14.2s / Render 11.8s PASS；build **0.9.0.250**（Build.ps1 30s，总 33.7s）；Verify **186 files match**；未推 GitHub。
- 范围. 无 GUI/Player；P4 请求治理/HPA*、P3 群体槽位/Hold-Reengage/临时开火/探针、P2 深路径 AI 扫描、P0 标签 A/B、性能档 v1 的 worker/性能模式实测、动态视觉 scaler/time dilation/CLI/回放规则事件/GPU 探测/Android 仍未做；`D:\finger-empire\Build` 仍 0.246。

## 0.9.0.249 (2026-12-25, 本地构建，暂不推 GitHub)

- P3 风筝查询. `IsMeleeThreatNear` 从扫全 `Units` 改为 `UnitGrid` 邻居查询；`PickKiteDestination` 的最近贴脸近战、候选落点敌方远程同样走网格（同距按下标确定性兜底）；敌方箭塔/瞭望塔从扫全 Buildings 改为 `BuildingsOf(team,type)` 索引，只遍历参战敌对队伍。查询圈按最大移速×0.1s + 0.5m 加余量，距离公式不变。中途修复第一版把 `Teams.MaxSides`(3) 当槽位数导致漏塔的 bug，改 `Teams.MaxSlots`。
- 数据. 同录像 15 槽 300s、forceKiteMode=2：0.248→0.249 Step 平均 12.63→9.98ms，p50 10.90→7.95，p95 30.65→25.62，p99 47.24→40.89，峰值 242.29→255.32；pre 1.81→1.77 / units 9.55→6.98（sep 0.41→0.40，path 3.53→3.46）/ other 0.31→0.27 / AI 0.92→0.90 / post 0.95→0.94。FindPath 362,453、A* 108,396、PathBuilds 355,128、终局 4,330 单位（弓兵 1,313、kiting 140）/3,298 建筑、推兵 AI 11/14 全部逐项一致，行为保持。
- 验证. 26 个 SimBench 模式/组合 exit 0（含 `allattackkite`/`counter`/`replay`/`teammatch`/`aitimers` 等）；compile 13.7s / Startup 9.9s / UiLayoutCheck 11.8s / RenderCheck 9.9s PASS；build **0.9.0.249**（Build.ps1 35s，总 38.9s）；Verify **186 files match**；未推 GitHub。
- 日志/耗时. 用户 0.247 `Player.log` 有 37 条 `[渲染统计]`（Smart，最高 160 活跃），实机确认日志输出；标签启动/稳态 A/B 未做。0.249 空载构建为秒级，0.248 的 185s 与同期 perf 未改阶段同时慢约 6 倍，属主机争用，不是代码回归。
- 范围. 无 GUI；P3 群体槽位/整组触发/Hold-Reengage/射程内临时开火和 `kite`/`kiteformation` 探针未做；P4/P5 未动；`D:\finger-empire\Build` 仍 0.246。

## 0.9.0.248 (2026-12-25, 本地构建，暂不推 GitHub)

- P2 余项. `SimpleAi` 的 `BuildPlan`(30s)/`RebalanceGatherers`(3s) 首次调用保持旧拍，之后首次重置按槽位加 `slot-1`×0.2s/×0.1s 相位；0/1 号槽不偏移。新增 `PlanCount`/`RebalanceCount` 诊断字段。`RebalanceGatherers` 先一次性收集本方农民到 `_ownPeasants`，三个遍历和 `FindGatherer`（新增可选列表参数）复用；原最多 9 次全图单位扫描降到每 3 秒 1 次全图扫描 + 本地列表。其他 `FindGatherer` 调用仍走全表。
- SimBench. 新增 `aitimers`（Team 1..10，660 tick）：首次计划/补人均 tick 0；第二次计划 tick 601/605/.../637，第二次补人 61/63/.../79；旧统一定时器会全部同 tick。`aitimers` 进入常用回归。
- 行为与数据. 0.248 300s（15 槽 `20261224-174818`，forceKiteMode=2，空载）：Step 平均 12.63ms，p50 10.90，p95 30.65，p99 47.24，峰值 242.29；pre 1.81 / units 9.55（sep 0.41，path 3.53）/ other 0.31（fog 0.31）/ AI 0.92 / post 0.95。FindPath 362,453 / A* 108,396 / 缓存 81,985 / PathBuilds 355,128 / 预算挡住 27,972 / 节点挡住 1,578 / 展开 98,331,647；终局 4,330 单位（弓兵 1,313、kiting 140）、3,298 建筑、推兵 AI 11/14。相对 0.247，FindPath 382,810→362,453、终局单位 4,651→4,330、kiting 371→140，为定时器相位造成的真实行为漂移；Step/AI 的差值不是纯优化 A/B。一次高负载（各阶段同比例慢约6倍）的 300s 测量丢弃。
- 验证. 16 个 SimBench 模式/组合 exit 0（`aitimers`/`aistagger`/`aiinterval`/`replay`/`default`/`teammatch`/`opening`/`grow`/`expand`/`stances`/`economy`/`persona`/`smart`/`rush`/`assaultretarget`/`pathfix`）；compile / UiLayoutCheck / StartupCheck / RenderCheck PASS；build **0.9.0.248**；Verify **186 files match**；未推 GitHub。
- 范围. 无 GUI/Player；无 UI 改动。行为漂移可能影响旧录像/跨版本录制结果；P2 深路径全表扫描（`PickAttackTarget`/`EnemyIntel` 等）和受控胜率 A/B 未做。`D:\finger-empire\Build` 仍是 0.246。

## 0.9.0.247 (2026-12-25, 本地构建，暂不推 GitHub)

- P0 收尾/HUD. `HudUI` 顶部调试区拆成两行：第一行 15pt 保留玩家资源/人口/兵种/建筑，第二行 12pt（`UiTheme` 既有色 + `DarkShadow`）显示 FPS/tick、pre/单(分/路)/余/AI、每 tick 寻路请求/挡/节点挡/A*/展开、绘制、全图单位/弓兵/kiting/建筑；玩家统计从 5 次 `CountUnits` + 空闲扫描 + 4 次 `CountBuildings` 合并为一次单位/一次建筑遍历。样式同步进 `docs/UI设计系统.md` §4.9。
- 寻路/AI 观测. `World` 增加每 tick 的 `PathBuildsTick`/`PathBudgetBlockedTick`/`PathNodeBlockedTick`/`PathSearchesTick`/`PathExpandedTick`；`PathService.ExpandedTotal`；`SimpleAi.CallsIsHomeGuard/CallsPickFocusTarget`；`UnitLabels.ActiveCount`；`[渲染统计]` 追加标签模式和活跃数；`perfmap6` 追加 IsHomeGuard/PickFocusTarget 调用/tick 与 A* 展开总数。
- 0.247 300s（15 槽 `20261224-174818`，forceKiteMode=2）：Step 平均 15.09ms，p50 11.41，p95 40.72，p99 64.46，峰值 262.70；pre 1.93 / units 11.85（sep 0.47，path 3.93）/ other 0.31（fog 0.31）/ AI 0.95 / post 0.99；FindPath 382,810 / A* 121,262 / 缓存 86,201 / 预算挡住 36,776 / 节点挡住 1,812 / 展开 101,608,496；IsHomeGuard 108.31、PickFocusTarget 0.13 次/tick；终局 4,651 单位（弓兵 1,430、kiting 371）、3,199 建筑、推兵中 AI 12/14。计数与 0.246 逐项一致；绝对耗时差不能单次归因为噪声或微开销。
- 验证. focused 16 个 SimBench 模式/组合 + `perfmap6` 20s/300s 全部 exit 0（含 `replay` 3,889 tick、`teammatch` 3v3 1014s、`assaultretarget`、`allattack`/`sustainedattack`/`attackmove`/`attacktarget`/`focustarget`/`facing`/`teams`/`aistagger`/`aiinterval`/`opening`/`pathfix`/`buildcmd`）；compile / UiLayoutCheck / StartupCheck / RenderCheck PASS；build **0.9.0.247**；Verify **186 files match**；未推 GitHub。
- 范围. 无 GUI/Player 启动；UnitLabels 启动/稳态 A/B、`[渲染统计]` 的 Player.log 输出未实机验证。`D:\finger-empire\Build` 当前是 0.246。开发中用户启动过项目 Build 的 0.246，收尾时运行其 finger-empire 0.246 副本，本会话没有结束用户进程。

## 0.9.0.246 (2026-12-25, 本地构建，暂不推 GitHub)

- P0 测量. `PathService` 增加 `TotalMs`/`Calls`（`FindPath` 外层计时）；`World` 增加 `MsPath`（tick 内寻路子项）、`PathMsTotal`/`PathFlowMsTotal`（含 tick 外指令/流场）、`MsFog`；不参与模拟逻辑。查询累计计数：GatherBonus/NearestDropoff/NearestCastle/NearestAlliedCastle/NearestBuilding/CountUnits/CountBuildings/HealNearCastles。`SimpleAi.IsPushing` 供探针读取。
- SimBench. 新增 `perfmap6 [录像] [秒数=300，0=完整] [forceKiteMode]`；`replaystuck` 分段补 path/fog。该探针不扫描卡住 episode，输出 p50/p95/p99、阶段占比、寻路/队列、查询调用/tick、终局单位/建筑/kiting/推兵 AI。
- 渲染统计. `BattleBootstrap` 去掉每局 6 条上限；`LoadWorld` 每局重置，每 10 秒输出一条 `[渲染统计]`，`tick > 30ms` 时在当前采样窗内立即补一条（同慢段不刷屏）。
- 0.246 数据（15 槽 `20261224-174818` 300s、空闲机器、forceKiteMode=2）：Step/tick 平均 14.24ms，p50 11.54，p95 33.31，p99 66.48，峰值 354.86；阶段 pre 1.98 / units 10.87（sep 0.45，path 3.84）/ other 0.33（fog 0.33）/ AI 1.00 / post 1.03ms；path 峰值 205.24ms，占 step 平均约 27%；FindPath 382,810 / A* 121,262 / 缓存命中 86,201 / 路径预算挡住 36,776 / 节点挡住 1,812；终局 4,651 单位（弓兵 1,430、kiting 371）、3,199 建筑、推兵中 AI 12/14。
- 回归. focused 16 个 SimBench 模式/组合 exit 0（含 `replay` 3,889 tick、`teammatch` 3v3 1014s、`assaultretarget`、`allattack`/`sustainedattack`/`attackmove`/`attacktarget`/`focustarget`/`facing`/`teams`/`aistagger`/`aiinterval`/`opening`/`pathfix`/`buildcmd`）；旧 0.245 vs 新 0.246 同录像 120s episode 均 82，step 平均 7.20→6.32ms（第二次更像缓存变热，不作优化收益）。compile / UiLayoutCheck / StartupCheck / RenderCheck PASS；build **0.9.0.246**；Verify **186 files match**；未启动 GUI/Player、未推 GitHub。
- 范围. P0 仍缺 HUD 第二行分段、UnitLabels Mode/active 与启动/稳态 A/B、IsHomeGuard/PickFocusTarget 调用计数；`perfmap6` 当前读 map6 回放而非另造固定图；渲染统计采样未经实机验证。`D:\finger-empire\Build` 当前 0.244，未同步 0.245/0.246。

## 0.9.0.245 (2026-12-25, 本地构建，暂不推 GitHub)

- 玩家攻击移动. `World.UpdateAttacking` 局部目标死亡分支：玩家队（非 AI 控制）且正在 `AttackMove`、有存活 `AssaultTargetId` 时，清掉旧 Kiting/路径/卡住计数并直接 `TryStartAssault`，保持 Attacking、目标锁定集团建筑；不再把 `Goal` 设为 `Resume` 回阵位。旧流程每次杀局部目标就后退，`UpdateMoving` 又在归途自动索敌，形成“击杀→后退→再索敌”的循环。AI 队保留 0.244 行为。
- 朝向. `StepTowards` 仅当单 tick 实际位移 > 0.01m 才更新 `Face`，过滤人群微挤动造成的朝向翻转（所有队伍，仅表现层）。
- 回归. SimBench 新增 `assaultretarget`：单兵攻击移动中打死近处敌屋（2.2s）后，下个可检查 tick 直接以主城为 TargetId 且保持 Attacking（旧代码是 TargetId=-1 / Moving），8.8s 内主城掉第一段血；`allattack`/`sustainedattack`/`attackmove` 仍 PASS。
- 回放对比. 0.244 录像 `20261225-144423` 20–60s（玩家 400 兵，`KiteMode=0`）：基线 0.244 → 0.245，Face>90° 1897→264、Face>45° 5093→914、TargetId 变化 9472→1661、State 变化 9607→1192；同一盘目标 #6 仍在 +45~+60s 之间被拆（没改攻击力）。0.242 大军队录像 `20261225-135055` 574s 窗口：0.245 源码在 +10s 拆掉当前目标、+20s 全军 0 Idle；+30s 后的 Idle 来自录像里玩家在 596.4s 对 598 人下 Move，按既定规则取消持续进攻。
- 行为边界. 移动途中仍会在 12m 内自动索敌一次；打死一个局部目标后直接去主城，不会反复回阵位。若希望完全忽略路上敌人、只拆主城，需要另改规则。AI 队不改；默认 G 仍是单目标；任何新玩家指令仍立即取消持续进攻。旧录像的玩家攻击移动段在 0.245 回放会与录制时不同（SimBench 自录自回仍逐点一致，3889 tick）。
- 验证. 50 个 SimBench 模式/组合 exit 0（含 `assaultretarget`、`teammatch` 3v3 1014s、`replay`、`allattack`、`sustainedattack`、`attackmove`、`attacktarget`、`focustarget`、`facing`、`teams` 等）；compile / UiLayoutCheck / StartupCheck / RenderCheck PASS；build **0.9.0.245**；Verify **186 files match**；未启动 GUI / Player、未推 GitHub。`D:\finger-empire\Build` 当前是 0.244，本轮未同步。

## 0.9.0.244 (2026-12-25, 本地构建，暂不推 GitHub)

- 性能档. 新增 `Assets/Scripts/Game/PerformanceProfile.cs`：内置自动/低/均衡/高/自定义，按逻辑线程+内存解析低/均衡/高；worker 预算按档封顶低 4 / 均衡 8 / 高 16（给主线程留至少 2 线程，最终受引擎最大值限制）；自定义 JSON 支持 `visual` / `execution.maxWorkers` / `rules.aiThinkInterval`，带 schema、缺项回退、clamp，损坏时保留原文件。
- 性能模式. `SimTuning.AiThinkInterval`（默认 0.5s）和 `SimpleAi.ThinkStep()`：低 1.0s / 均衡 0.75s / 高 0.5s / 自定义 JSON；所有按思考拍计时的 AI 计时器和错峰相位统一迁移，值自动进 SimTuning 快照。性能模式默认关，Auto 不自动改规则；对局中修改下一局生效。
- UI/持久化. 设置页新增第 4 页「性能」：性能档、性能模式、实时解析摘要、行为说明、JSON 路径；`GameSettings.ProfileIndex` / `PerformanceMode` 持久化；RulesPage 显示当前档和 AI 思考间隔；启动、BuildWorld、离开回放都接 profile 规则/worker。
- 自定义路径. `Application.persistentDataPath/performance-profile.json`；首次运行时生成模板；当前规则区只接入 AI 思考间隔。
- 构建清理. `Tools/Build.ps1` 构建成功后自动删除 `Build/IronCrown_BurstDebugInformation_DoNotShip`、`Build/build.log`、`Build/tmp`，再重建清单。0.243 的 3,638 项含 3,452 项 Build/tmp；0.244 为 186 项。
- 验证. SimBench 26 个模式/组合 exit 0（新增 `aiinterval`，另含 `aistagger`/`teammatch`/`replay`/`opening`/`focustarget`/`attacktarget` 等）；StartupCheck PASS（含硬件分档、worker 上限、规则解析、JSON clamp/缺项回退、画面预设、离开回放恢复、全字段往返）；UiLayoutCheck PASS（4 页 / 29 行 / 18 键 / 4 底部按钮）；compile/UiLayoutCheck/StartupCheck/RenderCheck PASS；build **0.9.0.244**；Verify **186 files match**；未推 GitHub。
- 范围. 没启动 GUI/Player，worker 仅验证解析和上限，未做实际 1/2/4/8/16/32 worker 性能/hash A/B；time dilation、动态视觉 scaler、GPU 探测、CLI 强制档、Android、LOD/聚合、路径预算/单位上限规则未做。`D:\finger-empire\Build` 仍 0.239。详见 `docs/方案-远程风筝与性能优化.md` §15。

## 0.9.0.243 (2026-12-25, 本地构建，暂不推 GitHub)

- AI. `SimpleAi` 增加思考相位错峰：0/1 号槽不延迟（1v1 行为不变），2 号槽起按 `(slot-1)%10` 分到 0.5 秒内的 10 个 tick 相位，初始值取区间中点；思考间隔仍 0.5 秒。新增 `ThinkCount` 和 `aistagger` 探针（10 个 AI、20 tick，每 tick 恰 1 个思考）。
- AI. `PickFocusTarget` 的集火计数从“候选敌人 × 全单位”O(N²) 改为一次扫描建立 `_focusAssigned` 字典（O(N)），过滤条件不变。
- AI/性能. `World` 暴露只读 `BuildingsOf(team, type)` / `Castles`；`Situation.Capture`、`NearestFoeCastle`、`TowerCovering`/`EnemyTowersAt`/`TowerContested`、`SimpleAi.Production` 的选兵营/五类升级、`s_Houses`、`CountOwn` 排队、`CountDepots`/`DepotNear`/`AssignFarmWorkers`/`NearestOwnFarm`/`ShortestBarracks`、分矿瞭望塔/战略箭塔重复检查改用索引，不再反复扫全部建筑。
- 测量. `World.MsAi` 记录 AI 阶段耗时；`replaystuck` 输出 AI 平均耗时。15 槽 `20261224-174818` 300s、`forceKiteMode=2` 对照：`World.Tick` 平均 22.64→20.13ms，p95 61.63→49.46ms，AI 阶段 1.78→1.46ms（当时用户 0.239 游戏进程在跑，绝对值有波动）。
- 行为. 同局 ≥2s path episode 334→468；临时关掉 AI 错峰（保留索引/集火）后回到 334，确认行为漂移来自思考相位，索引/集火改动行为等价。多 AI 对局的 AI 轨迹会改变，旧录像轨迹也会不同；本轮跑的 25 个探针全部通过。
- 验证. `aistagger` PASS；本轮 25 个 SimBench 模式/组合 exit 0，含 `teammatch` 3v3 1014s、`replay` 3,849 tick 逐点一致、`focustarget`/`attacktarget`/`allattackkite`/`attackmove`/`opening`/`grow`/`expand`/`farm`/`warehouse`/`intel`/`scout`/`persona`/`teams`/`target`/`default`/`buildingindex`/`buildcmd`/`trainup`/`sceneobj`/`raid`/`scale`；compile/UiLayoutCheck/StartupCheck/RenderCheck PASS；build **0.9.0.243**；Verify **3,638 files match**；未推 GitHub。
- 范围. P2 部分完成（错峰、集火预计算、AI 建筑索引查询）；每 think 兵种数量缓存、`RebalanceGatherers`/`BuildPlan` 相位、`EnemyIntel.Observe`/`PickAttackTarget` 等剩余全表循环未做。第 11 节 `SimulationProfile`/worker/性能档仍未实现。详见 `docs/方案-远程风筝与性能优化.md` §14。

## 0.9.0.242 (2026-12-25, 本地构建，暂不推 GitHub)

- 模拟. 新增 `SimTuning.KiteMode`（0 关 / 1 仅 AI / 2 全部，默认 1）。`World` 每 tick 按 `Ais` 刷新 AI 槽位表；`KiteMode=1` 时只允许有 AI 的槽位在 `AttackMove` 中被近战贴脸时自动风筝，玩家 0 号槽不再被系统自动后撤。不允许时清掉残留 `Kiting` 与风筝路径；模式切换时 `ApplyKiteModeChange` 清理已不允许的 `Kiting`。`KiteMode` 自动进入 `SimTuning` 快照/录像。
- 设置/UI. `GameSettings.KiteMode`（`IronCrown.Settings.KiteMode`）持久化并接入 `BuildWorld`、离开回放同步、参数面板重置保护；设置页「显示与系统」新增「远程风筝」（关闭/仅 AI/全部），「规则与数据」页显示当前模式；`StartupCheck` 设置往返由 32 增至 33 个字段，并验证 `KiteMode` 入快照、旧录像缺字段默认值、离开回放同步；`UiLayoutCheck` 设置页新增行并保持 0 重叠/余量 74px。
- SimBench. 新增 `allattackkite`：玩家/AI × 三种模式 + 风筝中切换清理。`replaystuck` 增加可选第三参数 `forceKiteMode`（例如 `replaystuck <record> 300 2`）以复现 0.241 的旧“全部自动风筝”行为，便于性能 A/B。
- 回放. 0.242 新录像记录 `KiteMode`；更早的录像没有该字段，回放到默认 1（仅 AI），所以旧录像里玩家弓兵不再自动风筝、结果可能与录制时不同。这是规则修复的预期后果。
- 验证. `allattackkite` PASS；本轮 19 个 SimBench 模式/组合全部 exit 0，含 `teammatch` 3v3 972s、`replay` 3,849 tick 逐点一致、`allattack`/`sustainedattack`/`attackmove`/`pathfix`/`facing`/`counter`/`teams`/`farm`/`warehouse`/`grow`/`expand`/`opening`/`startup`/`buildingindex`；compile/UiLayoutCheck/StartupCheck/RenderCheck PASS；build 0.9.0.242；Verify 3,638 files match；未推 GitHub。
- 范围. 只做性能方案第 5 节步骤 0.5；群体槽位、Hold/Reengage、射程内开火、风筝连续 A*、AI 错峰/FocusFire、寻路架构和 10k/硬件档实现仍未做。第 11 节默认产品口径按用户授权记入 `docs/方案-远程风筝与性能优化.md` §11.10。

## 0.9.0.241 (2026-12-25, 本地构建，暂不推 GitHub)

- 模拟. `World` 新增建筑索引：类型 × 槽位列表、按槽位的交货点（主城+仓库）列表、全量主城列表。`GatherBonus` / `NearestDropoff` / `NearestCastle` / `NearestAlliedCastle` / `NearestBuilding` / `CountBuildings` / `CapFor` / `FoodCap` / `HealNearCastles` / `EstimateFoodRate` 改查索引，不再扫全部 3,495 座建筑；`RefreshGathererCounts` 只清农场。列表保持 `Buildings` 插入顺序，平局选择不变；索引在 `PlaceBuilding` / `RemoveScenarioBuilding` / `Cleanup` 维护，`MoveSide` 过户后重建。新增 `World.ValidateBuildingIndex`。
- AI. `SimpleAi.IsHomeGuard` 在推兵期先判断 `_homeGuardIds`，未登记守家的兵直接 false；已登记兵仍查主城距离。语义与原先一致。
- 测量. SimBench 新增 `buildingindex`（初始 1v1、8 种建筑、场景删除、拆除 Cleanup、3v3 过户、20 秒运行）；`replaystuck` 增加 tick p50/p95/p99、World 分段平均和建筑索引校验。
- 数据. 15 槽 `20261224-174818` 前 300s（同机同探针）：`World.Tick` 平均 **21.40→17.41ms**（另一次 20.97→14.72ms），p50 **16.17→10.68ms**，p95 **52.83→46.16ms**；分段 pre 3.22→2.43 / units 15.34→13.28 / other 0.40→0.35 / post 2.39→1.32ms。p99/峰值受机器负载波动，不单独作验收。同局 path 统计逐项不变（episode 334、PathBuilds 363,987、请求挡住 27,514、节点挡住 1,339、A* 101,159、缓存 88,553），说明本批未改变这局的行为。
- 验证. `buildingindex` PASS；共跑 46 个 SimBench 模式/组合，`teammatch` 3v3 972s、`replay` 3,871 tick 逐点一致；`bigmove 10000 120` 在长套件尾部因负载 FAIL（25.27ms），单独复跑两次 PASS（一次 4.31ms、86% 到达），0.240 已有同类环境波动记录。compile / UiLayoutCheck / Startup / Render PASS；build 0.9.0.241；Verify 3,638 files match；未推 GitHub。
- 范围. 只做性能方案第 5 节步骤 1；`SimulationProfile`/worker/性能档 UI、完整 P0 仪表化、KiteMode、AI 错峰、寻路架构和 10k 基准均未动。详见 `docs/方案-远程风筝与性能优化.md` §12。

## 0.9.0.240 (2026-12-25, 本地构建，暂不推 GitHub)

- 路径. 新增农民共享路线：按“资源点↔交货点”缓存正反两向路线；Gathering / Returning 的农民在本该重新寻路时，从 12m 内且当前 LineClear 的航点接入共享后缀，接不上回退原 A*。单位记录 `LastDropoffId`；地图版本变化时先验证旧路线的航点/航段，最多 32 个 `Map.Version` 增量强制重建一次。
- AI 扩张. 家门金总量 <1200 且远矿无人时，主动派一名可用农民去远矿；没有分矿时第一座仓库木材门槛按仓库成本 60（此前 120）。这是在农民路径优化改变时序后，保住 `expand` 420s 和 `grow` 的关键修正。
- 数据. 最新 15 槽 `20261224-174818` 前 300s：PathService A* 165,037→101,159；请求上限挡住 252,468→27,514；节点上限挡住 3,068→1,339；共享路线应用 437,174、重建 5,996、接不上 52,299、缓存路线 330 条。`replaystuck` 的 ≥2s episode 218→334、最长 17.2→14.1s；累计 episode 上升来自 AI 扩张/军队规模变化的轨迹分叉，是已知 tradeoff。
- SimBench. `replaystuck` 增加 PathService A* / 缓存及农民共享路线统计行。
- 验证. compile/UiLayoutCheck/Startup/Render PASS；43 个模式全部 exit 0（含 `replayallattack` PASS）；另跑 `farm`、`warehouse`、`raid`、`scale`、`sustainedattack` PASS；build 0.9.0.240；清日志/Burst 后 3636 files match；未推 GitHub。
- 弃用. PathService 分块跨版本缓存（P1）实验未合入：A* 只降约 3%，且每条 FindPath 增加校验开销、改变 AI 时序；详见 docs/交接-路径卡住清零.md §11。

## 0.9.0.239 (2026-12-24, 本地构建，暂不推 GitHub)

- 全军进攻. `CommandAllAttack` 目标选择从地图原点 `DistTo(0,0)` 改为己方全军当前重心：优先最近的敌主城，没有主城再退到最近敌建筑；修复三方/自定义图上把队伍送向意外主城。新增 `World.DebugAllAttackTarget` 供探针复用。
- 持续进攻. 新增显式底栏按钮（默认关闭）；开启后锁定当前目标，目标被拆后按全军重心自动换下一座；目标存活期间不重选（沿用 0.9.0.235 的目标锁定语义，且不做周期评分重选）。兵打光/敌方目标全拆自动结束。
- 取消. 玩家 Move / AttackMove / Attack / Stop / Gather / Build / ResumeBuild / 全军撤退 / 默认 G 立即取消；训练、升级、卖资源与 AI 阶段指令不取消。默认 G 仍只打一座；新增 `CommandType.AllAttackSustained=17`、`AllAttackSustainedStop=18`，并在 `Execute` 中支持。
- 界面. 新按钮用 `UiTheme.Ok` tint，HUD 运行时生成，无新 Prefab；激活时文字“停止续攻”、底色加深；UiLayoutCheck 25 个可点按钮 0 死。未新增可重绑热键（键位仍 18 动作）。
- SimBench. 新增 `sustainedattack`，覆盖目标选择、默认 G、锁定、真实拆城 4.7s 自动换城、自动结束、7 类新指令取消和停止按钮。
- 验证. compile/UiLayoutCheck/Startup/Render PASS；36 项核心 + attackmove/attacktarget/focustarget/facing/pathfix/teams/sustainedattack 共 43 个模式/参数组合 exit 0（另跑 farm/warehouse/raid/scale 等通过；micro/replayai 未计入）；build 0.9.0.239；清日志/Burst 后 3636 files match；未推 GitHub。

## 0.9.0.238 (2026-12-24, 本地构建，暂不推 GitHub)

- 路径. 新增 FIFO 路径请求队列：Moving 单位拿不到每 tick 寻路预算时进入 `_pathWaiters`，下一 tick 开头按到达顺序优先处理；队列中的单位不再按 Units 列表顺序每 0.25s 重试。`TryBuildPath` 返回是否真正尝试；`Unit.PathQueued/PathQueuedAt` 记录排队；World 增加 `PathQueueMax/Served/WaitTicks` 诊断。
- 路径. 6 槽旧回放 71→45 episodes / 最长 11.7→6.0s（队列等待平均 0.1s、最长 0.2s）；15 槽前 600s 693→510，但 World.Tick 平均 18.58→31.62ms、节点上限挡住 382→9,724。
- 路径. 完整 15 槽 14,929→1,344 episodes / 最长 331.5→30.6s；该局在 2071s 已 GameOver（上一版跑到 2287s），不是同时长对比；按模拟秒归一 0.65 vs 6.53 episodes/s。寻路调用 4,256,684、请求上限挡住 2,240,002、节点上限挡住 10,771。
- SimBench. `replaystuck` 输出路径队列最大/已服务/平均等待/最长等待；队列回归由 6 槽/15 槽回放和 43 模式验证覆盖。
- 验证：43 个模式全部 exit 0（41 个有 PASS 行；`tower` 无 PASS 行；`replayallattack` exit 0 无 PASS/FAIL，因对局 2071s 已结束、2095s 后的分析窗口没有实际执行的全军进攻）；crowd 45/48、最长 0.00s；bigmove 平均 4.70ms、≤8m 86%；compile/UiLayoutCheck/Startup/Render PASS；build PASS；清日志/Burst 后 3636 files match；未推 GitHub。
- 调研依据（Game AI Pro 17/23、0 A.D. 论坛、Godot 论坛）与第一步队列设计的取舍见 docs/交接-路径卡住清零.md §9。

## 0.9.0.237 (2026-12-24, 本地构建，暂不推 GitHub)

- 路径. 寻路请求上限按槽位缩放：`World.PathBudgetLimit = max(48, PlayerCount * 8)`。2~6 槽保持 48（旧基准不变），15 槽为 120（最新回放 `sideCounts 3 6 6`）；节点上限 `262144` 暂不缩放。
- 路径. 同一 15 槽回放前 600s、单独运行的 A/B：48→120 时 episodes 11,267→693；请求上限挡住 14,151,968→663,564；节点上限 0→382；World.Tick 平均 24.85→18.58ms、峰值 660.11→509.69ms。
- 路径. 完整 15 槽（120）：14,929 episodes / 最长 331.5s（0.9.0.236 为 31,983 / 179.8s）；总数降约 53%，但最长饥饿个案变差，且都在槽 0；轨迹已分叉，不是纯 A/B。
- SimBench. `replaystuck` 增加可选 `maxSeconds` 参数与 World.Tick 平均/峰值输出；预算标签改用 `PathBudgetLimit`。
- 验证：43 个 SimBench 模式全部 exit 0；旧 6 槽回放 71 episodes / 11.7s 不变；crowd 45/48、最长 0.00s；bigmove 平均 4.01ms、≤8m 86%；compile/UiLayoutCheck/Startup/Render PASS；build PASS；清日志/Burst 后 3636 files match；未推 GitHub。
- 注：请求上限在 15 槽仍整局饱和（14,616,341 次被挡）、节点上限开始出现 26,921 次；下一步应做公平/轮转寻路调度或 backoff。详见 docs/交接-路径卡住清零.md §8。

## 0.9.0.236 (2026-12-24, 本地构建，暂不推 GitHub)

- 路径. 确认并记录并行会话已并入 0.9.0.235 的三项路径修复：重复集团命令保留 Moving 作战单位的 Goal/Resume/航点；地图版本变化时只给作战单位保留仍通的旧航点（`PathStillClear`）；撞墙滑动必须真的换格。农民继续按旧逻辑清路径。
- 路径. 新增每 tick 寻路诊断计数 `PathBuilds / PathBudgetBlocked / PathNodeBlocked`，`replaystuck` 输出；`PathBudgetPerTick` 公开给探针。本次不改变移动/寻路行为（只增加诊断与探针回归）。
- SimBench. `pathfix` 覆盖 A–D（地图版本变化保留作战单位航点、障碍压线重算、撞墙滑步计数、安全农民仍清路径）；保留 `attackmove` 沿航点场景和 `stucktrace`；`replaystuck` 槽数改按 `PlayerCount`，输出单位 id / AttackMove / 相邻敌我人数。
- 范围 A/B（合并 AI 后）：只作战单位 71 episodes（旧 6 槽）/11.7s，43 模式全过；所有单位 47 但 `expand` FAIL；受威胁农民 59/6.1s（最新 15 槽 34,993/133.7s）但 `teammatch` 3v3 2400s 超时；寻路预算 48→96 让旧 6 槽 71→85（bigmove 3.95ms），均未采纳。
- 验证：0.9.0.236 compile/UiLayoutCheck/Startup/Render PASS；43 个 SimBench 模式全部 exit 0；旧 6 槽 `replaystuck` 71/11.7s（寻路 45,744 成功、请求上限挡 2,639、节点 91）；最新 15 槽 31,983/179.8s（寻路 2,182,955 成功、请求上限挡 41,720,643、节点 0）；crowd 45/48、最长 0.00s；bigmove 平均 4.15ms、≤8m 86%；build PASS；清日志/Burst 后 3636 files match；未推 GitHub。
- 注：0.9.0.235 已包含路径行为改动与 AI 改动；本构建补齐诊断、回归与路径交接。详情见 docs/交接-路径卡住清零.md §7。

## 0.9.0.235 (2026-12-24, 本地构建，暂不推 GitHub)

- AI. 全军进攻/集团攻击移动的目标点落在一座敌建筑上时，单位到达阵位后会继续攻击该建筑（`AssaultTargetId`），不再因外圈阵位在 12m 索敌圈外而待命；目标被拆/丢失后清标记。
- AI. 重复同目标集团命令只给新/空闲单位补阵位；正在移动/交战的单位保留 Goal/Resume/航点/朝向（`HasGroupOrder` + `LastGroup*`；`CommandStop/Gather/ResumeBuild/Build` 清标记）。
- AI. `PickAttackTarget` 加 25% 迟滞 + 30 秒目标锁定，`ReinforceFront` 改用 `_raidTargetId`；`PickFocusTarget` 加 25% 迟滞 + 8 秒锁定；目标死亡/丢失立即换。新增 `attacktarget` / `focustarget` 探针。
- SimBench. 新增 `replayallattack`；`allattack` 扩展 200 人大阵型回归（30 秒后 200/200 攻击主城、0 个 AttackMove+Idle）；`attackmove` 扩展“中途加新兵后重下同目标”的朝向/航点回归。
- 回放 20261223-160404 的最后一次全军进攻（2230.4s）：修复后的模拟中目标主城（HP 2161）在 5 秒内被摧毁；目标消失后的待命按探针规则不计停滞。当前模拟与 0.9.0.216 录制时已不一致，不能当作纯 A/B。
- 0.9.0.235 compile/UiLayoutCheck/Startup/Render PASS；36 项核心 + attackmove/attacktarget/focustarget/facing 共 40 模式 PASS；build PASS；3636 files match；未推 GitHub。
- 注：本构建同时包含并行会话工作区里的寻路/路径改动（由该会话另行记录）。

## 0.9.0.233 (2026-12-23, 本地构建，暂不推 GitHub)

- UI. 启动占位遮底/“载入中”文字、放置预览合法/非法色收入 UiTheme（LoadingBg/LoadingText/PlacementValid/PlacementInvalid），不再裸写。
- UI. `UiLayoutCheck` 增加 Prefab 颜色同步检查：TopBar 资源色、TuningPanel/SelPanel 的 Ok 颜色必须与当前 token 一致，否则失败。

## 0.9.0.232 (2026-12-23, 本地构建，暂不推 GitHub)

- UI. `ResourceHex` 金/木/食三色压暗到纸底对比度 ≥4.5（#72550D / #355D23 / #844515）；主题自检增加到“纸底 9 + 战报 6 + 资源色 5”共 20 项对比度。
- UI. 重建 TopBar Prefab（资源格富文本颜色随 token 更新）；最终构建验证通过。

## 0.9.0.231 (2026-12-23, 本地构建，暂不推 GitHub)

- UI. 回放面板补标题分隔线，滚动条统一 ScrollTrack/ScrollHandle；主题自检增加战报深色背景 6 项对比度检查（纸底 9 + 战报 6）。
- UI. `StyleButtonOnDark` 补 disabledColor；本构建同时包含工作区里并行会话对 SettingsPanel Slider 手柄尺寸的修正（未覆盖该改动）。

## 0.9.0.230 (2026-12-23, 本地构建，暂不推 GitHub)

- UI. 规则页增加标题分隔线与表格交替行底；回放/参数面板标题改用统一 Heading，参数面板段落标题改用 SectionHeading。
- UI. 参数面板 Prefab 重新生成；最终构建验证通过。

## 0.9.0.229 (2026-12-23, 本地构建，暂不推 GitHub)

- UI. 模态窗统一：设置/规则/回放/参数面板使用同款纸卡片描边与投影；高密度面板遮罩统一 WindowScrim。
- UI. 最终验证通过；这一版是 0.9.0.228 的收尾构建。

## 0.9.0.228 (2026-12-23, 本地构建，暂不推 GitHub)

- UI. 全局 UI 设计系统第一轮：UiTheme 语义 token 扩展、按钮/输入框/滚动条/阴影统一、所有纸面 UI 文件去裸色。
- UI. `UiLayoutCheck` 增加主题段：9 项纸底对比度检查 + UI 源码裸色守卫；重建 TopBar / SelPanel / TuningPanel 三个 Prefab。

## 0.9.0.227 (2026-12-23, 本地构建，暂不推 GitHub)

- G. 战略箭塔 16m 内已有己方塔时跳过。

## 0.9.0.226 (2026-12-23, 本地构建，暂不推 GitHub)

- H. TowerTarget=0 时禁止箭塔/瞭望塔分支误建。

## 0.9.0.225 (2026-12-23, 本地构建，暂不推 GitHub)

- H. 2v2/3v3 队友情报回归（盟友基地 vs 敌方基地归属）。

## 0.9.0.224 (2026-12-23, 本地构建，暂不推 GitHub)

- H. 增加战略塔位评分回归；补齐敌方建筑 last-known 情报验证。

## 0.9.0.223 (2026-12-23, 本地构建，暂不推 GitHub)

- E. 风筝落点改为可选 A* 航点（最多 16 段），补充沿航点移动。

## 0.9.0.222 (2026-12-23, 本地构建，暂不推 GitHub)

- E. 远程风筝多步/交替侧移/敌方远程、塔与瞭望塔危险区过滤；增加 leash 守卫。

## 0.9.0.221 (2026-12-23, 本地构建，暂不推 GitHub)

- E. 风筝落点增加多威胁/侧移/危险区过滤。

## 0.9.0.220 (2026-12-23, 本地构建，暂不推 GitHub)

- G/H. 战略箭塔位、敌方建筑 last-known 小地图标记、队友基地强度协防、intel 情报坐标回归。

## 0.9.0.219 (2026-12-23, 本地构建，暂不推 GitHub)

- E. 风筝落点寻路/侧移/障碍校验；限制 AttackMove 远程触发，修复 counter 回归。

## 0.9.0.218 (2026-12-23, 本地构建，暂不推 GitHub)

- G. 队友基地支援按兵力/距离自动扩容；资源过剩允许更多分矿与瞭望塔；记录敌方农场/仓库/瞭望塔最后坐标。

## 0.9.0.217 (2026-12-23, 本地构建，暂不推 GitHub)

- E. 远程弓兵被近战贴脸时保留目标，边退边打（3m 风筝）。

## 0.9.0.216 (2026-12-23, 本地构建，暂不推 GitHub)

- 设置「规则与数据」页增加存档/数据位置说明（动态 persistentDataPath）。

## 0.9.0.215 (2026-12-23, 本地构建，暂不推 GitHub)

- G. 2v2/3v3 队友基地受袭时派附近守军支援；EnemyIntel 记录瞭望塔侦察数量。

## 0.9.0.214 (2026-12-23, 本地构建，暂不推 GitHub)

- G. 分矿附近瞭望塔、资源过剩提前分矿、仓库/农场目标收益加权。

## 0.9.0.213 (2026-12-23, 本地构建，暂不推 GitHub)

- E. 自动阵型远程兵后排；F. 敌方显著领先时紧急补军。

## 0.9.0.212 (2026-12-23, 本地构建，暂不推 GitHub)

- E. 集火避塔覆盖；F. 兵力落后时提高军队目标紧急补军。

## 0.9.0.211 (2026-12-23, 本地构建，暂不推 GitHub)

- E. 集火目标反堆叠与兵种威胁权重；F. 资源过剩扩兵营、按性格/过剩动态采金采木偏向。

## 0.9.0.210 (2026-12-22, 本地构建，暂不推 GitHub)

- D. 前线主力不足时停止增援；骚扰队 35 秒后人数 <2 主动撤回。

## 0.9.0.209 (2026-12-22, 本地构建，暂不推 GitHub)

- D. 骚扰队与守家队互斥，DebugClearIntel 清理编组状态。

## 0.9.0.208 (2026-12-22, 本地构建，暂不推 GitHub)

- D. 主攻/骚扰/守家编组分离，主攻中回防只拉主城附近部队，多敌队塔覆盖按所属阵营查询。

## 0.9.0.207 (2026-12-22, 本地构建，暂不推 GitHub)

- D. 主攻时保留最低守家队；补齐 EnemyIntel 方向记忆重置。

## 0.9.0.206 (2026-12-22, 本地构建，暂不推 GitHub)

- C. EnemyIntel 记录敌方主力中心变化、移动方向和最后一次移动时间。

## 0.9.0.205 (2026-12-22, 本地构建，暂不推 GitHub)

- C. 长期情报过期时主动派最快军事单位（优先骑兵）侦察，不等常规周期。

## 0.9.0.204 (2026-12-22, 本地构建，暂不推 GitHub)

- 开局战略分支改用侦察建筑记忆而非全图建筑扫描；新增敌方建筑/城堡侦察记忆。

## 0.9.0.203 (2026-12-22, 本地构建，暂不推 GitHub)

- B. AI 开局按侦察到的敌方快攻/龟缩切换开局表分支。

## 0.9.0.202 (2026-12-22, 本地构建，暂不推 GitHub)

- A. SimpleAi 改为 partial class 并拆出 Economy/Production/Military/Defense/Scouting 模块。

## 0.9.0.201 (2026-12-22, 本地构建，暂不推 GitHub)

- 新增侦察情报转场刷新回归测试。

## 0.9.0.200 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 侦察发现敌方转场后刷新 LastBase 情报坐标，不再永远追旧位置。

## 0.9.0.199 (2026-12-22, 本地构建，暂不推 GitHub)

- 资源过剩时 AI 可补第二座瞭望塔，覆盖另一方向视野。

## 0.9.0.198 (2026-12-22, 本地构建，暂不推 GitHub)

- 农民躲避改用主城最近可通行格，避免指向建筑中心后反复寻路。

## 0.9.0.197 (2026-12-22, 本地构建，暂不推 GitHub)

- 重建 0.9.0.197，确保 exe 与当前 AI 源码一致。

## 0.9.0.196 (2026-12-22, 本地构建，暂不推 GitHub)

- 农民躲进主城时只对新增躲藏农民下一次移动命令，避免路径/朝向每拍重置。

## 0.9.0.195 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 阶段判断纳入真实进攻状态和场上兵数，修复 UI 阶段与行为不一致。

## 0.9.0.194 (2026-12-22, 本地构建，暂不推 GitHub)

- 修复 AI 升级攒钱超时仍继续停产的问题：超时退出并 45 秒后重试。

## 0.9.0.193 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 统一升级瞭望塔，每级 +3 视野。

## 0.9.0.192 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 在箭塔完成后补建瞭望塔扩大视野。

## 0.9.0.191 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 兵种升级到 Lv3 的金库门槛从 700 提前到 450（资源过剩直接放开）。

## 0.9.0.190 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 农场之后统一升级箭塔（每级 +4 攻 +1 射程）。

## 0.9.0.189 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 新增农场统一升级（每级 +40% 产粮），放在主城/兵营/房屋之后。

## 0.9.0.188 (2026-12-22, 本地构建，暂不推 GitHub)

- 扩大重复 attack-move 守卫，手动攻击接管后的部队也不会被下一轮命令改回 Moving。

## 0.9.0.187 (2026-12-22, 本地构建，暂不推 GitHub)

- 新增 SimBench attackmove 回归，验证攻击中同目标 attack-move 不重置状态/目标。

## 0.9.0.186 (2026-12-22, 本地构建，暂不推 GitHub)

- 进攻中重复 attack-move 不再打断正在攻击单位的目标和路径。

## 0.9.0.185 (2026-12-22, 本地构建，暂不推 GitHub)

- 阻止 AttackMove 部队被旁击反复改写目标，避免混战朝向来回翻。

## 0.9.0.184 (2026-12-22, 本地构建，暂不推 GitHub)

- 完善重复攻击/移动命令的去重条件，避免全军进攻与混战时朝向和路径重置。

## 0.9.0.183 (2026-12-22, 本地构建，暂不推 GitHub)

- 修复重复攻击/移动命令导致全军进攻时士兵朝向翻转和路径重置。

## 0.9.0.182 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 进攻补线每 5 秒才对新兵下一次命令，减少路径重复重置。

## 0.9.0.181 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 建筑升级改用同类统一升级，避免只升一座却按统一价扣费。

## 0.9.0.180 (2026-12-22, 本地构建，暂不推 GitHub)

- 修正 BuildPlan 的家门口入侵者克制配比（直接统计防守半径内敌军兵种）。

## 0.9.0.179 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 按家门口入侵者兵种调整本波生产配比。

## 0.9.0.178 (2026-12-22, 本地构建，暂不推 GitHub)

- 修复 AI 敌矿记忆有效期用错时间基准的问题，并避免回防时刷新矿点。

## 0.9.0.177 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 主城/兵营满级后升级房屋，继续把资源变成人口上限。

## 0.9.0.176 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 降低城墙/瞭望塔攻击优先级，优先拆兵营/农场/主城。

## 0.9.0.175 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 清场后把躲藏且闲置的农民重新派回采集。

## 0.9.0.174 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 防守时让附近农民躲进主城，清场后恢复采集。

## 0.9.0.173 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 主攻期间不再同时分兵骚扰。

## 0.9.0.172 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 进攻中主城附近的新兵自动补到前线，避免集结点看戏。

## 0.9.0.171 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 敌矿点记忆增加 240 秒有效期，过期回退到最近敌主城金矿。

## 0.9.0.170 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 侦察记住敌方矿点，骚扰优先去已侦察到的经济节点。

## 0.9.0.169 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 满粮后把多余农场工人推去金/木/石。

## 0.9.0.168 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 侦察兵看完敌方基地或被攻击后立刻回防。

## 0.9.0.167 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 区分塔阵压制与可拆目标：我方军队贴近覆盖塔时不再一律按塔阵扣分。

## 0.9.0.166 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 进攻目标按敌方箭塔覆盖数量线性扣分，避免硬冲塔阵。

## 0.9.0.165 (2026-12-22, 本地构建，暂不推 GitHub)

- 两个生产面板贴屏幕最右边。

## 0.9.0.164 (2026-12-22, 本地构建，暂不推 GitHub)

- 启动页金色分隔线下移；Veni 绿色标题加清晰深色描边。

## 0.9.0.163 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 房屋目标按人口上限 85% 预留余量，更早补房，避免后期被人口卡死。

## 0.9.0.162 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 常规房屋上限 5→10，人口上限更高，后期可多造兵。

## 0.9.0.161 (2026-12-22, 本地构建，暂不推 GitHub)

- 升级收益的训练加速百分比动态读取参数；AI 满仓判定按实际仓库上限。

## 0.9.0.160 (2026-12-22, 本地构建，暂不推 GitHub)

- 兵营/主城升级后训练加速文案显示；AI 资源过剩阈值降到 900，主动扩房/扩兵营/升级/卖资源。

## 0.9.0.158 (2026-12-22, 本地构建，暂不推 GitHub)

- 部队升级列上移；兵营/主城训练面板贴右并缩窄为 2 列；鼠标在 UI 上滚轮不再缩放地图。

## 0.9.0.157 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 面板“下一步”按防守半径内入侵者数量显示回防；撤回按入侵兵种覆盖生产配比的实验。

## 0.9.0.156 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 在 >=2 个敌人入侵时优先补对入侵兵种有克制的兵。

## 0.9.0.155 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 防守期间继续补兵，不再整拍停产。

## 0.9.0.154 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 骚扰分队要求更多总兵力，保证家里有守军。

## 0.9.0.153 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 长期没新情报时自动缩短侦察间隔；进攻门槛随侦察到的敌方兵力修正。

## 0.9.0.152 (2026-12-22, 本地构建，暂不推 GitHub)

- AI 记录最后见到的敌主力位置（面板显示，并用于未知主城时的侦察搜索）。
- AI 防守按入侵者到主城距离调整守军有效战力。

## 0.9.0.151 (2026-12-22, 本地构建，暂不推 GitHub)

- 设置音量改为滑杆 + 百分比输入；箭塔 1500 血/12 攻/1.2 秒并修复近身索敌。
- 资源采空永久消失；地形材质 18→7 并新增地形着色器；纯色草地更浅。
- 兵营面板默认 128，Shift+1..9 批量 5..45；AI 情报记忆延长；盟友 AI 不再占用玩家主城队列。

## 0.9.0.150 (2026-12-22, 本地构建，暂不推 GitHub)

- 兵营训练面板：3 列滚动列表、动态高度、隐藏/恢复；多兵营不再只显示 32 个。
- 自定义参数新增「兵营面板上限」「选择光圈上限」，共 99 项。
- AI 建筑放置保留 8 方向走廊，避免主城被围死；草地密度与裁剪优化。

## 0.9.0.149 (2026-12-22, 本地构建，暂不推 GitHub)

- 新增瞭望塔：60木/20石、350血、1×1、10秒、无攻击、视野18（每级+3）。
- 建造/地图编辑器/规则/情报/选中/升级 UI 全接入；复用箭塔渲染批次。
- SimBench watchtower 验证视野与放置；Build.ps1 按路径判断占用。

## 0.9.0.148 (2026-12-21, 本地构建，暂不推 GitHub)

- 启动页参考图两行英文下移、IronCrown 恢复居中、摘要上移、教程按钮恢复原文。
- 主城农民训练与兵营训练分成两块面板；兵营列表 4×32 槽全部可见。
- 箭塔 10 攻/1.25 秒、等级攻击 +4；弓/农 ×1.25、骑兵 ×1.10。
- AI 修复 HouseTargetFor 人口满死锁；侦察到弱敌时更早进攻；AI 情报面板重构。
- 自动列阵保留理想阵位；AI/模拟 31 项全部 PASS。

## 0.9.0.146 (2026-12-21, 本地构建，暂不推 GitHub)

- 启动页左上角放参考图英文；参数表表头除首列外居中。

## 0.9.0.145 (2026-12-21, 本地构建，暂不推 GitHub)

- 参数表行底统一浅色；输入框颜色跟随行底。

## 0.9.0.144 (2026-12-21, 本地构建，暂不推 GitHub)

- 参数表行底/输入框配色、升级页三块合并、启动页布局与教程按钮调整。

## 0.9.0.143 (2026-12-21, 本地构建，暂不推 GitHub)

- IronCrownWater 增加顶点波浪（_WaveHeight=0.055）；水面几何不再纯平；仍无真实反射。

## 0.9.0.142 (2026-12-21, 本地构建，暂不推 GitHub)

- Moving 假卡恢复：4秒净位移<0.5m 退出 Idle；旧录像 episodes 34→20、最长5.4→4.7s；
  bigmove 4.89ms/85% PASS；完整 SimBench 23模式 PASS。

## 0.9.0.141 (2026-12-21, 本地构建，已推 GitHub)

- 建筑升级按钮文案改“升级同类型建筑”；失败页只留“兵败如山倒”；规则页同步。

## 0.9.0.140 (2026-12-21, 本地构建，已推 GitHub)

- 同类建筑升级改为单次文明科技价，不乘座数；现有含施工中与后续新建都继承。
- 失败页提示改为“兵败如山倒。换个打法再来一局？”。

## 0.9.0.139 (2026-12-20, 本地构建，已推 GitHub)

- 选图/设置下拉改滚动列表+滚动条；框选光圈64→512；基础表按组合并、
  输入框底色与面板同色；城墙不再无条件连放，进编辑器清除遗留放置状态。

## 0.9.0.138 (2026-12-20, 本地构建，未推 GitHub)

- 自定义参数撤掉旧列表页，只保留基础/单位/生产/升级四张表（97项）；默认单位表。

## 0.9.0.137 (2026-12-20, 本地构建，未推 GitHub)

- 选图下拉移到触发器活跃根 Canvas，修复缩放；参数表覆盖全部97项（基础表/单位表/升级表）。

## 0.9.0.136 (2026-12-20, 本地构建，未推 GitHub)

- 选图下拉移到触发器所在活跃 Canvas，修复根 Canvas 丢缩放导致巨大跑偏。
- 自定义参数新增生产表/升级表两页可编辑表格。

## 0.9.0.135 (2026-12-20, 本地构建，未推 GitHub)

- 主城编号图层压到顶部 UI 下；选图下拉父画布隐藏时升根；Terrain 山草两层渐变；
  自定义参数生产页按单位分组。

## 0.9.0.134 (2026-12-20, 本地构建，未推 GitHub)

- 水岸 IronCrownShore 着色器：草/泥/水色顶点渐变。
- UiDropdown 分页行名绝对下标；分页自检；100槽/选图自检。

## 0.9.0.133 (2026-12-20, 本地构建，未推 GitHub)

- 自定义地图 6→100 槽；编辑器“选图”分页列表；UiDropdown 分页。
- 草/水之间加泥岸缓坡（第19个地形 submesh）。
- Terrain 着色器加入 Always Included；Terrain 强制开启绘制。

## 0.9.0.132 (2026-12-20, 本地构建，未推 GitHub)

- 地图编辑器去掉页签，地表/资源/单位/建筑四行平铺；主城标签、绿色选择光圈。
- TerrainDefault 材质资源化并赋给运行时 Terrain；水面换材质/提亮。
- 两边随机图增加河+桥变体。

## 0.9.0.130 (2026-12-20, 本地构建，未推 GitHub)

- 地图编辑器地表/资源/对象页签；只显示当前页画笔。

## 0.9.0.129 (2026-12-20, 本地构建，未推 GitHub)

- Terrain 模式补 alphamap、山体兜底与诊断日志，避免黑洞。
- 水面提亮（deep/shallow/emission）。

## 0.9.0.127 (2026-12-19, 本地构建，未推 GitHub)

- 箭塔视线修复（中心 blocked 导致 LineClear 起点失败），新增 SimBench tower。
- 地图编辑器选择/框选删除、干净移除对象、默认单位/主城移动、归属提示。
- 新水面着色器；观感待确认。

## 0.9.0.126 (2026-12-19, 本地构建，未推 GitHub)

- 寻路节点预算 65536→262144；不可达状态退出 Moving→Idle。旧录像episode 36→34，最长41.7s→5.4s。

## 0.9.0.125 (2026-12-19, 本地构建，未推 GitHub)

- A*不可达时Moving→Idle兜底。

## 0.9.0.124 (2026-12-19, 本地构建，未推 GitHub)

- 地形外观新增第4项“团结 Terrain 山体（实验）”：仅山体使用引擎Terrain；水仍原网格/独立水面，默认关闭。

## 0.9.0.123 (2026-12-19, 本地构建，未推 GitHub)

- 山体回退到最初平顶台地（移除连续高度场）。
- 结算页新增真实累计击杀曲线、图例和网格；UI自检59文字。

## 0.9.0.122 (2026-12-19, 本地构建，未推 GitHub)

- 读盘后地图编辑器相机锁死修复（InputLocked + 焦点）。
- 山体连续高度场/4×4细分曲面；山脚收坡。
- 编辑器拖动连续放置/删除、拖拽移动、资源对象删除。
- 结算页深色战报视觉+胜负徽章。
- 生成图两方中央山脊+隘口、三方对称岩丘。

## 0.9.0.121 (2026-12-19, 本地构建，未推 GitHub)

- 放单位数量改为文本框直输1~100（不再循环按钮）。
- 骑兵VAT对齐改为直接平移骑手烘焙顶点；需实机确认。
- 寻路预算/tick 4→48；同队推挤保持15%；旧录像卡住episode 2423→36，全套SimBench通过。

## 0.9.0.120 (2026-12-19, 本地构建，未推 GitHub)

- “随机”标准对局从内置战术图随机抽图；新模式平衡图中央加可通行湿地。

## 0.9.0.119 (2026-12-19, 本地构建，未推 GitHub)

- 结算页重做：MVP卡、我方KPI、重构表、按钮层级。
- 地形外观三选项（默认无草），删除独立青草设置；schema迁移。
- 地图编辑器：单击放置/数量选择/默认单位可删移/选中高亮/界面精简。
- 同队推挤2%→15%回退（拒绝重叠）；路径卡住未解决。

## 0.9.0.118 (2026-12-19, 本地构建，未推 GitHub)

- 删资源修复（节点直接从列表移除）；青草开关；地图编辑器对象类型/队伍控件按需显示。
- 同队 Moving 推挤15%→2%；replay卡住2423→2150、bigmove>16m 286→130。
- 3633 files match。

## 0.9.0.117 (2026-12-19, 本地构建，未推 GitHub)

- 地图编辑器对象移动（两步点选，右键取消）；单位/建筑都能移动，建筑带阻挡回滚。
- 自检移动农民/兵营成功；3633 files match；对象旋转未做。

## 0.9.0.116 (2026-12-19, 本地构建，未推 GitHub)

- 地图编辑器“删对象”笔刷；World 删除预置单位/建筑并退人口、解阻挡。
- 自检通过存盘/读盘 1/1 场景对象；3633 files match；对象移动/旋转未做。

## 0.9.0.115 (2026-12-19, 本地构建，未推 GitHub)

- 地图编辑器可放预置单位和建筑（类型/方/主城位），MapData 存盘/读盘/缩放/试玩/回放重建保留。
- World 场景对象追踪；FromWorld 只导预置对象，不固化临时兵。
- SimBench sceneobj、UiLayoutCheck 实际放置+往返通过；3633 files match。

## 0.9.0.114 (2026-12-19, 本地构建，未推 GitHub)

- 水回退原平面；草地密度自适应+镜头裁剪+不接收阴影，容量12000，修 FPS6。
- VAT 死亡：批次层不再画；VAT 用最后一帧姿态倒地下沉，修死亡冒出几何体。
- 小地图回方形，旋转时缩放保四角；“北”字换北向箭头图标。
- 编译/UI/Startup/Render/HdUnit/HdBuilding 通过；3633 files match。

## 0.9.0.113 (2026-12-19, 本地构建，未推 GitHub)

- 结算页顶部结果色条、获胜方副标题、隔行底色、每行最优值高亮。
- compile/UI/Startup、关键SimBench通过；3633 files match。
- 路径2秒净位移侧移实验更差（2423→2712），已撤回，未解决。

## 0.9.0.112 (2026-12-19, 本地构建，未推 GitHub)

- 设置新增“小地图旋转”开关（默认开）；关闭后固定北向，地图/北牌/视野框/点击
  不再旋转。StartupCheck 往返和 UiLayoutCheck 设置页20项通过。

## 0.9.0.111 (2026-12-19, 本地构建，未推 GitHub)

- 小地图随镜头 yaw 旋转，北牌“北”沿北方向绕边缘移动；视野框/点击坐标同步旋转，
  圆盘外四角不响应点击；外框/内底+遮罩都改圆形。
- compile/UI PASS，3633 files match；暂无跟随/固定北向开关。

## 0.9.0.109 (2026-12-19, 本地构建，未推 GitHub)

- 新样式山/水改为每格中心峰/盆 + 四角渐变补片，边界角回0，不再整格方台；
  旧地形外观保留方块样式。法线径向平滑；单位仍只站平地格。
- RenderCheck 加青草容量断言；验证全部通过，3633 files match。

## 0.9.0.108 (2026-12-19, 本地构建，未推 GitHub)

- 自定义参数新增“升级”第三页、97项；16项升级参数接入 SimTuning/World/HudUI/RulesPage。
- 青草容量4096→40000，DrawMeshInstanced按1023分块；修复大图只有下面1/4有草。
- Tunables/TuningPanel/Prefab/UI/Startup 和 SimBench 全套通过。

## 0.9.0.107 (2026-12-18, 本地构建，未推 GitHub)

- 地图编辑器刷子尺寸可调 1~9（含偶数），尺寸 -/+ 按钮和当前 N×N 标签；
  绘制/擦除按 BuildingFootprint 精确算格。
- 保留三方/每方多主城与主城位 UI；UiLayoutCheck 全 PASS。
- 设置自定义参数表格/升级参数、小地图旋转、路径卡拐角仍未做。

## 0.9.0.106 (2026-12-18, 本地构建，未推 GitHub)

- 建筑占地统一：新增 BuildingFootprint；主城3、兵营/房屋/农场/箭塔/仓库2、城墙1。
- 预览/放置/阻挡/拆除/AI/出兵偏移/选中半径同源；偶数尺寸对齐格子边界。
- HdBuildings/批量建筑视觉底面改为 footprint；高度保留旧观感（会变窄/高）。
- SimBench 新增 2×2 建筑部分重叠、房屋中心出兵在屋外断言；验证全部通过。
- 路径卡拐角仍未解决；地图编辑器/小地图/自定义参数/升级参数未做。

## 0.9.0.105 (2026-12-18, 本地构建，未推 GitHub)

- 设置：“全屏”并入“窗口大小”下拉（第一项全屏），删除独立全屏行；UI 自检更新。
- 结算：行标签+数值列按可见列整体居中，修两列时整表偏左。
- 路径：新增“阵位连通域”检查；replaystuck 仍 2408 episode/最长175.3s，未解决。
- 记录建筑视觉2×/占地旧Size不一致、偶数尺寸3×3问题；统一 footprint 待做。
- 小地图/地图编辑器/自定义参数表格/升级参数还未改。

## 0.9.0.104 (2026-12-18, 本地构建，未推 GitHub)

- 阴影形状反馈：方向光 80→64°（64° 玩家认可），保留 Hard/0.5；
- 单位阴影改由 VAT 高模自身投影（shader addshadow、ShadowCastingMode.On），
  近景兵不再加低模胶囊代理；影子带头/肩/武器/马匹轮廓。
- VAT 第一版和真实阴影仍需实机验证。

## 0.9.0.103 (2026-12-18, 本地构建，未推 GitHub)

- GPU 蒙皮/VAT 第一版：动画 clip 烘焙成顶点位置纹理 + VAT surface shader +
  DrawMeshInstanced；HdUnits 不再每兵创建 GameObject（失败自动回退旧路径）。
- 尸体由批次层画；HdUnitCheck 新增 VAT 自检；构建约 0.07s，5 兵种全部通过。
- 仍需实机验证画面；第一版光照为简单 Lambert，法线绑定姿态，原 PBR/法线贴图未接。

## 0.9.0.102 (2026-12-18, 本地构建，未推 GitHub)

- 玩家截图：视野内远处单位被降成批次几何体不可接受 → `HdLod.Radius` 改为
  `max(24, zoom×2.2+20)`，屏幕内全部高清；zoom16 半径 55.2m。
- 单位阴影仍太长太宽 → 方向光 64→80°、强度 0.65→0.5、软阴影改硬阴影。
- VAT 渲染器/着色器仍未实现（仅资产测量和设计文档）。

## 0.9.0.101 (2026-12-18, 本地构建，未推 GitHub)

- 效果：移除默认无贴图粒子方块；改为柔边圆点 + 中性灰尘/火星，降低攻击/死亡/建造事件的
  数量与饱和色，保留反馈但不再出现红/黄/蓝方块。
- 自动索敌：`AggroRange` 8→12m（`LeashRange` 14→18m），解决大军队只有前排一小部分
  自动接敌的问题；14m/22m 的 3v3 会打不完，12m 是实测平衡点；对应调研见
  `docs/特效与自动索敌调研.md`。
- 版本/变更记录：新增本文件，统一版本号、发布 tag、构建清单和 changelog。
- 之前已落地尚未发布：距离 LOD（近景高清/远景批次）、方向光阴影缩小、主城 HP 2400、
  HD 池上限400、关闭档内存警告；GPU 蒙皮实例化/VAT 仍待办（流场寻路 Sim 已有）。
- VAT 前置：新增 `docs/GPU蒙皮实例化-VAT设计.md`、`HdUnitCheck` 资产诊断；实际 VAT
  渲染器/着色器仍未实现。

## 0.9.0.100 (2026-12-18, 本地构建，未推 GitHub)

- 距离 LOD：`HdLod` 半径 `max(18m, zoom×1.25)`，HdUnits 近景高清、RenderBatches 远景批次；
  近景阴影代理独立批；HdUnitCheck 新增 LOD 自检。
- 阴影太大：方向光仰角 52°→64°、强度 0.85→0.65。
- 主城 HP 900→2400（调研：AoE2 TC2400 / WC3 1500-2500 / SC2 CC1500）。
- HD 池上限 600→400；“关闭（涨内存）”选项和开局 HUD 警告。
- 贴图/模型内存审计完成：`docs/贴图与模型内存审计.md`。

## 0.9.0.99 (2026-12-18, GitHub v0.9.0.99)

- 单位/建筑/资源阴影改低模 `ShadowsOnly` 代理；地形/青草不投影；高清模型接收阴影。
- 默认移速整体 -20%；HD 池新局回收600；日志加总实例/累计取池。
- 调研文档 `docs/渲染性能与移速调研.md`。
- 首次推送 GitHub 并发布 Release `v0.9.0.99`；发布树移除遗留商业字体 `STKAITI.ttf`。

## 0.9.0.98 (2026-12-17)

- 自定义参数 51→81（第二页：单位金/木/食价、训练时间、人口占用、攻击间隔）。
- 非标准自定义地图按当前人数过滤，避免静默退回平衡图。

## 0.9.0.97 (2026-12-17)

- 地图编辑器支持三方/每方人数；非标准模式可选自定义地图。

## 0.9.0.96 (2026-12-17)

- 设置页“高清保护”三档：900/1800/关闭。

## 0.9.0.95 (2026-12-17)

- 高清回退改按真实新建实例数（不再按800总兵力）；删主菜单“对局”；
- 按键页列 Shift 等固定组合；自定义参数补齐攻击/治疗/护甲/射程（36→51）。
