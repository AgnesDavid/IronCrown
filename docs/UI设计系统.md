# IronCrown 全局 UI 设计系统

> 基准版本：0.9.0.233。UI 的唯一色值与组件入口是 `Assets/Scripts/Game/UiTheme.cs`。
> 自检入口：`IronCrown.EditorTools.UiLayoutCheck.Run`（包含“主题”段：对比度 + UI 裸色守卫）。

## 1. 设计原则

1. **羊皮纸与暖墨**：纸只用暖色（R ≥ G > B），墨只用暖黑；纸底写 Ink 系深字，不在纸上写亮色。
2. **一屏只让一件事最亮**：标题用 `Heading`，次要说明用 `Subheading/InkSoft`，当前选中用 `Accent` 或 `RowSelected`。
3. **状态色只做语义**：`Ok / Warn / Bad / Info` 只表达状态；不是装饰色。它们在纸底上的对比度必须 ≥ 4.5。
4. **层级靠纸的深浅，而不是粗黑边**：纸、按钮、行、下拉列表分别用 `Paper/PaperDeep/RowSurface/SurfaceRaised`。
5. **交互反馈统一**：纸底按钮走 `UiTheme.StyleButton`，深色/美术底按钮走 `StyleButtonOnDark`；输入框走 `StyleInput`；滚动条走 `ScrollbarTrack/Handle`。
6. **新增 UI 不允许再写裸 `new Color(...)`**。渲染、特效、相机、地形/世界空间着色属于例外，列在文末豁免表。

## 2. 色板 token

### 2.1 纸 / 墨 / 语义

| Token | 用途 |
|---|---|
| `PaperLight` | 输入框、悬停内页、最亮纸面 |
| `Paper` | 主纸色 |
| `PaperDeep` | 按钮常态、条带 |
| `PaperShade` | 按下、分隔、槽底 |
| `Edge / EdgeSoft` | 深褐描边 / 细分隔 |
| `Ink` | 正文墨色 |
| `InkSoft` | 次要文字、说明、时间 |
| `InkFaint` | 占位、禁用、最弱提示 |
| `InkOnDark` | 只用于 3D 场景/美术底上的亮字 |
| `Accent` | 标题强调、选中、进度填充 |
| `Gold` | 高亮、金币强调 |
| `Ok / Warn / Bad / Info` | 语义状态（已按纸底 4.5:1 调整） |

### 2.2 表面 / 组件

| Token | 用途 |
|---|---|
| `PanelFill` | 模态窗纸面（接近不透明） |
| `RowSurface / RowSurfaceAlt` | 设置行、隔行、模式条 |
| `TableHeaderFill = RowSurfaceAlt` | F4 表头：比数据行深一档；当前页签仍用 `TabActiveFill=PaperLight` |
| `TableValueFill = SurfaceRaised` | F4 数值格：比所在行浅一档，不再用最亮纸色 |
| `SurfaceRaised` | 下拉列表、浮起卡片 |
| `RowTint / RowSelected` | 下拉未选中 / 当前项 |
| `ScrollTrack / ScrollHandle` | 所有滚动条 |
| `ButtonNeutral / ButtonMuted / ButtonQuiet` | 底部主/次/弱按钮 |
| `InputFocusBg / Caret / Selection` | 输入框聚焦与选区 |
| `Heading / Subheading / SectionHeading / BodyStrong / ValueText` | 文字角色 |
| `ShadowPanel / ShadowDeep / ShadowSoft / ResultShadow` | 面板投影 / 3D 深影 / 纸底软影 / 战报影 |
| `Divider / DividerSoft / DividerInk / SectionMark` | 标题线、页脚线、行内分隔、段落标记 |

### 2.3 特殊变体

- **战报结算**：`ResultBg / ResultCard / ResultLine / ResultText / ResultMuted / ResultGold / ResultWin / ResultLose / ResultDraw / ResultHeadBand / ResultRowEven / ResultRowOdd / ResultQuit / ResultInk` 是深色保留版；默认浅色版改用 Paper/SurfaceRaised/Ink/GoldText/Ok/Bad，设置→显示与系统→“结算战报”可切。失败时“兵败如山倒”是贴“败”字右侧的 LoseColor 徽章。
- **启动页**：`SplashGreen / SplashGreenEdge / SplashGoldEdge / SplashRose / SplashRule / SplashFallback / SplashButtonStart / SplashButton / SplashButtonQuiet / SplashButtonHint`。启动页按钮叠在美术图上，按钮反馈用提亮（`StyleButtonOnDark`）。
- **启动占位/放置预览**：`LoadingBg / LoadingText`、`PlacementValid / PlacementInvalid`。
- **地图/世界**：`MapGrass/Mountain/Water/Forest/Marsh/Road`、`WorldName* / WorldBarBack / WorldHp* / WorldRes* / WorldTextShadow`、`OverlaySelect / WorldSelectFill / WorldSelectLine`。这些颜色为了可读性可以比纸面色更亮，集中放在主题里但不参与纸底对比度规则。

## 3. 字号与间距

语义档位（`UiTheme.Font*`）：

| 档位 | 值 | 场景 |
|---|---:|---|
| `FontDisplay` / `FontTitle` | 30 | 模态标题 / 屏幕大标题 |
| `FontHeading` | 24 | 页面标题 |
| `FontSection` / `FontSubheading` | 20 | 分区标题、大数值 |
| `FontBody` / `FontValue` | 17 | 设置行名、正文按钮、数值 |
| `FontCaption` / `FontTiny` | 15 | 说明、状态、最小文字 |

正文字体开关（设置→显示与系统→正文字体）开启后，`<20` 号改用 Noto Sans SC，`>=20` 仍保留楷体；
阈值在 `UiFont.TitleMinSize`。窗口自适应只在有效 Canvas 缩放低于 0.75 时收紧参考分辨率，并受
`1700×960` 的固定布局下限约束（见 `HudUI.ReferenceResolution`）。

现有面板有各自的固定高/宽约束（例如设置行 42 高、按键格 380 宽）。**改字号前先看 `UiLayoutCheck` 的文本超框结果**；不要把“统一”理解成把每个文本都改成同一格。

间距约定：

- 面板内边距 18 px（参数面板 18/20）。
- 设置行高 42，行间 6；每页最多 12 项。
- 按钮高度：底部 44，主菜单 52~74，列表行 32。
- 圆角统一由 `Assets/Resources/UI/rounded.png` 提供（border 14），不在代码里按分辨率画圆角。
- 模态窗体底部至少留 20 px 余量；设置页/参数页/规则页都要能被 `UiLayoutCheck` 量出“最低点 vs 窗体底”。

## 4. 组件规范

### 4.1 面板 / 卡片

- 纸卡片/描边：`UiTheme.Card(img, alpha)`（模态窗统一使用；设置/规则/参数/回放/结算均在用）。
- 模态：全屏 `UiTheme.Scrim` 或 `WindowScrim`（高密度面板用 0.62），窗体 `raycastTarget = true`。
- 面板投影：`UiTheme.StylePanelShadow(shadow, y)`。
- 面板标题：`MakeText(..., UiTheme.FontTitle, ...)` + `UiTheme.Heading`；副标题 `Subheading`；段落标题 `SectionHeading`。
- 规则/说明类长表格：表头用 `A(Edge, 0.12)`，数据行隔行用 `RowTint`，并保留 1px 标题分隔线，避免长文本读串行。

### 4.2 按钮

```csharp
var img = go.GetComponent<Image>();
img.color = UiTheme.ButtonNeutral; // 或 PaperDeep / RowSurface
var btn = go.GetComponent<Button>();
btn.targetGraphic = img;
UiTheme.StyleButton(btn);
```

- 纸底按钮一律 `StyleButton`：常态不变、悬停微亮、按下压深。
- 深色/美术底按钮用 `StyleButtonOnDark`：悬停、按下提亮。
- 每个可点按钮必须有 `onClick` 回调；`raycastTarget = true`。
- 不要只改颜色来假装“可点”；视觉反馈必须通过 `Button.colors`。

### 4.3 输入框

`UiInput.Create(...)` 或 `TMP_InputField` 必须调用 `UiTheme.StyleInput(field)`：

- 光标 `Caret`，选区 `Selection`，占位 `InkFaint`。
- 输入框底色 `PaperLight`，聚焦时由调用方换成 `InputFocusBg`（参数面板/倍速框已有焦点切换）。
- 不要给文字节点再挂 `Image`；一个 GameObject 只能有一个 Graphic。

### 4.4 下拉 / 行

- 列表表面 `UiTheme.SurfaceRaised`，未选中行 `RowTint`，当前行 `RowSelected`。
- 行按钮 `UiTheme.StyleButton`；当前项右侧对勾用 `Ok`。
- 新的下拉一律 `UiDropdown.Show(...)`，不要手写“点一下切下一档”。
- 列表超过 10 项时使用滚动列表；滚动条颜色由 `ScrollTrack/ScrollHandle` 控制。

### 4.5 标签页 / 行

- 设置四页（显示与系统 / 对局 / 按键 / 性能）：当前页底色 `UiTheme.Tinted(UiTheme.Accent, 0.42f)` + 粗体；其余 `PaperDeep`。
- 参数面板四页：当前页 `InputFocusBg`，其余 `PaperDeep`。
- 设置行：普通 `RowSurface`，隔行 `RowSurfaceAlt`；行名 `BodyStrong`，值 `ValueText`，展开箭头 `Chevron`。
- 行内所有可点区域必须有 `Button`；行背景和文字配色不要单独硬写。

### 4.6 滚动条

`ScrollRect.verticalScrollbar` 的 track/handle：

```csharp
track.color = UiTheme.ScrollTrack;
handle.color = UiTheme.ScrollHandle;
```

规则页右侧滚动条、HUD 训练列表、UiDropdown 共用同一套颜色。

### 4.7 战报（结算）

- 使用 `Result*` 系列；不要复用纸底 `Paper/Ink` 的对比度假设。
- 表单头带 `ResultHeadBand`，隔行 `ResultRowEven/Odd`；按钮按背景亮度算文字颜色：亮底用 `ResultInk`，暗底用 `ResultText`。
- 主操作“再来一局”用 `ResultGold`；退出用 `ResultQuit`。

### 4.8 世界空间

- 单位头顶/血条/资源名用 `World*` token；文字加 `WorldTextShadow` 深影。
- 地图编辑器选中环用 `OverlaySelect` / `WorldSelectFill/Line`。
- 小地图地形色用 `Map*` token（小地图是地图表现，不是纸面 UI）。

### 4.9 HUD 顶部调试行

- 顶栏下两行，都靠 `TopBar.BarHeight` 定位并挂 `DarkShadow`：
  - 第一行 `_infoText`：15pt `InkOnDark`，显示玩家资源/人口/兵种/建筑统计（`UiLayoutCheck` 检查文本宽度）。
  - 第二行 `_perfText`：12pt `UiTheme.A(UiTheme.InkOnDark, 0.78f)`，显示 FPS/tick/分段耗时（含 path 子项）、每 tick 寻路请求/预算挡住/节点挡住/A*/展开、绘制和全图单位/建筑/kiting 数。文本含 `FPS`，会被 `UiLayoutCheck.CheckTextWidth` 跳过；改这一行要同时看 1920 和 1350 宽度。
- 第二行动态前缀：`SimulationPacing.Dilation < 0.995` 时最前面显示 `模拟 ×实际（设定 ×请求）`（time dilation，0.255 起）；`VisualQualityScaler.Level > 0` 时再前置 `画质Lx`（Auto 档视觉降级，0.256 起）。没有减速/降级时前缀不出现，原调试行内容不变。前缀会加宽第二行，实机 1920/1350 宽度仍需人工看一眼（该行动态文本被宽度检查跳过）。
- 旧诊断行里的玩家统计已合并为一次遍历，不要恢复成多次 `CountUnits/CountBuildings` 调用。

### 4.10 触摸界面（Android，0.320–0.325）

- 触摸设备默认界面大小 **120%**（参考 **1600×900**；`GameSettings.DefaultUiScaleIndex`），桌面默认仍 90%。
- 战斗 HUD 走 `HudUI` 的触摸分支（`DeviceInput.IsTouch`）：
  - 顶栏高 **112**；资源格 5×150、字号 26/17；右侧只留暂停/速度/设置/主菜单，按钮 **124×96**（2400×1080/420dpi 下 ≈57×44dp）；退出/AI 情报隐藏。
  - 顶栏下状态行（0.322 恢复）：空闲农民/人口/兵种（20 号、自动缩字）+ 调试行 FPS/tick/寻路（15 号）；关「显示调试信息」只收起第二行。0.321 的 `ApplyTouchLayout` 曾把 `StatusInfo/StatusPerf/StatusBackdrop` 整块隐藏，`RefreshDebugInfo` 还排除了触摸，这是手机看不到空闲农民/FPS 的直接原因。
  - 右下角 `TouchCommandCard`：**5×3**（15 个按钮），按钮 **108×96**（≈49×44dp），卡片 **592×362**，展开时底边 y=124；按无选中/已选农民/已选部队/已选建筑/放置中切换；标题行带训练队列摘要，框选待命时显示「框选中…」。
- **命令卡默认收起 + 常驻 168×96「命令 展开」**（0.322）：无选中也能点开 13 个常用按钮；选中/放置自动展开；手动收起不弹回；新局复位。
- 顶栏速度按钮打开 **640×270** 输入弹层（40 号输入 + 0.5/1/2/4 + 确定/关闭），不再只有四档下拉（0.322）。
- **镜头控制（0.323）**：小地图上方 2×2 按钮 左转/右转/俯视+/俯视-（100×92；随小地图 UiScale 补偿自动下移），分别 ±22.5° / ±8°；`TouchController` 双指旋转按两指连线角度差累计偏航（0.25°/帧阈值）。桌面 Q/E/PageUp/PageDown 保留。
- **下拉随面板放大（0.323，`UiDropdown`）**：`TouchPanelView` 内按面板倍率放大行容器（42×zoom）、字号（17×zoom）、Item 高、边距、滚动条与长选项宽；120% 设置下拉 Item 60/字号 26，80% Item 90/字号 38；无面板的触摸下拉按 120% 基准、80% 反向补偿；桌面倍率 1 不变。
  - 左下小地图基准 200，按 `200×1.2/UiScale` 补偿（120% 外框 212 / 80% 外框 312，物理大小与 0.320 一致）；左上选中面板 ×1.15，排在状态行下方；桌面命令条/升级栏/训练面板/键位提示隐藏。
  - 启动页：开始/退出 520×96、设置/回放/地图编辑各 164×96；键鼠教程入口仍隐藏，地图编辑 0.322 恢复。
- **触控框选**：命令卡「框选」按钮置位（`SelectionSystem.BoxSelectArmed`）；之后在世界单指拖动拉框，抬手选己方单位；不拖动或取消不出框；再次点按钮/下令/放置自动解除；框选期间忽略多指和相机手势；框线用 `OnGUI` 按触摸坐标绘制。
- **手机面板浏览（0.321 引入，0.322 缩放调整）**：设置/F4/回放/结算的固定窗体在触摸模式下搬进全屏双向 ScrollRect；基准放大 **1.5/1.6/1.5/1.35**（按 120% 界面），`EffectiveZoom = 基准×1.2/UiScale`（80% → 2.25/2.4/2.25/2.025），保证各界面大小下物理尺寸一致。右上角 180×96「返回」（设置/F4/回放；结算没有关闭语义，靠底部按钮）；打开时回到左上。按 120% 放大后设置行 ≈36dp、回放行 ≈39dp、结算按钮 ≈40dp、F4 小输入格 ≈22dp；回放 1470×1020 已放进 1600 视口，只纵向滚动。规则与数据页从 0.323 起也走触摸全屏滚动（见下），桌面仍原布局。
- **安全区（0.321 引入，0.322 防呆+日志）**：HUD 自己建出的元素全部挂进 `SafeArea` 子节点；小地图/标签/警报挂 `HudUI.SafeAreaRoot`；触摸面板滚动区/返回按钮也收进安全区；桌面/编辑器保持全屏。`SafeAreaFitter` 对不足屏幕一半的安全区回退全屏，并输出 `[安全区]` 日志；Android 仍保留 `androidRenderOutsideSafeArea=0`。
- **地图编辑器（0.322）**：启动页入口恢复；单指绘制/选择/移动、双指平移缩放（`MapEditor.UpdateTouch` + `TouchController.EditorMode`）；右下 160×96 的存盘/试玩/退出/看全图，选中条 600×96；工具栏本体仍桌面紧凑尺寸。
- **规则与数据页（0.323 布局，0.324 内容）**：触摸模式全屏 980 宽面板 + `TouchPanelView` 1.5 倍；正文 21、表行 38、表头 42、单元格 19、列宽按 920 等比铺满；整页纵向滚动、右上「返回」；桌面仍 1160×820 + 固定滚动条。0.324 补自动采集/市场/自动列阵/治疗/资源再生/建筑自修/保存回放/画面档，新增「八、手机触控（Android）」，存档页改「九、存档与数据位置（电脑↔手机互传）」并写入 Android 路径与 `adb push/pull`。
- **缩放与小地图（0.325）**：`TouchPanelView` 取消 UiScale 反向补偿，基准倍率改为设置 1.35 / F4 1.45 / 回放 1.35 / 结算 1.22 / 规则 1.35 / AI 1.4；`Minimap.TouchBaseSize` 200→260 并取消补偿，120% 下外框 272 单位；顶栏改为 5 个 104×96 按钮（含 AI 情报），1500 宽仍不压时钟。**手机 AI 情报**从 HUD 浮层改成独立 `AiInfoCanvas`（sortingOrder 150）+ Dim + `TouchPanelView` 全屏滚动页 + 返回，避免压住左上选中面板；关闭时整个 Canvas 非激活。**游戏内导入导出**按钮：地图编辑器桌面第三行「导 入/导 出」+ 手机右下 3×2 快捷，回放面板每行「导出」+ 底部「导入回放」；手机用系统文件选择器（SAF），电脑用原生打开/保存对话框。0.325 规则页存档段补充游戏内入口。
- **Android 资源点（0.324）**：资源材质在 Android 上改用 `Resources/Shaders/IronCrownResource.shader`（不依赖实例化），Gold/Wood/Stone 批次逐对象 `Graphics.DrawMesh`；模型缺失时的纯色兜底材质也关实例化。Windows 保持 Standard + 实例化；相关 `[资源]` 日志供真机定位。
- 所有可点区域必须真正吃掉触摸（顶栏底图/命令卡底/选中面板底/小地图输入层 `raycastTarget=true`），否则点空白会变成世界指令。
- **仍未覆盖**：F4 小输入格 ≈22dp 偏小；地图编辑器工具栏本体仍是紧凑布局；真机 SafeArea/触屏手感/镜头按钮与双指旋转/顶栏资源格实际可见性未验证。改触摸布局后跑 `UiLayoutCheck` 的 `[触摸]`、`[触摸面板]`、`[地图编辑器-触摸]` 段与 `[警报]` 位置检查。
- 相关代码：`MobileInput.cs`（DeviceInput/TouchController）、`HudUI.BuildTouchCommandCard/ApplyTouchLayout/UpdateTouchCard/ToggleTouchCard/CreateSafeArea`、`SelectionSystem.TouchTap/TouchPlace/TouchBox*/SelectPeasants`、`TouchPanelView.cs`、`SafeAreaFitter.cs`、`MapEditor.UpdateTouch/DebugTouchTap`、`TopBar.ApplyTouchLayout`、`SplashScreen` 触摸分支、`Minimap.UpdateBody`（UiScale 补偿）。
- 完整过程、着色器变体裁剪代码与踩坑：[Android-构建经验-2026-12-30.md](Android-构建经验-2026-12-30.md)。

## 5. 代码规则与豁免

### 5.1 规则

- 新 UI 代码只允许引用 `UiTheme`；颜色、阴影、输入框、滚动条、按钮过渡不要再写裸 `new Color(...)`。
- 改了 `UiTheme` 的具体数值后，如果有 prefab 烘了颜色（`TopBar.prefab / SelPanel.prefab / TuningPanel.prefab`），**重跑对应 Builder**：
  - `IronCrown.EditorTools.TopBarPrefabBuilder.Build`
  - `IronCrown.EditorTools.SelPanelPrefabBuilder.Build`
  - `IronCrown.EditorTools.TuningPrefabBuilder.Build`
- 改布局/字号后必须跑 `UiLayoutCheck`；改结构后重跑对应 Builder。

### 5.2 自检

`UiLayoutCheck.Run` 的“主题”段会：

1. 检查 `Ink / InkSoft / Heading / BodyStrong / ValueText / Ok / Warn / Bad / Info` 在 `Paper` 上的对比度 ≥ 4.5，战报 `ResultText / ResultMuted / ResultGold / ResultWin / ResultLose / ResultDraw` 在 `ResultBg` 上的对比度 ≥ 4.5，以及 5 个资源富文本色在 Paper 上的对比度 ≥ 4.5（合计 20 项）；
2. 扫描 `Assets/Scripts/Game/*.cs` 中非豁免文件的源码，出现 `new Color(` 就失败并打印前 8 处行号。
3. 检查 `TopBar.prefab` 含当前 `ResourceHex`，`TuningPanel.prefab / SelPanel.prefab` 的 Ok 色与 token 一致；不一致会提示重跑 Builder。

4. `[触摸]` 段用 `DeviceInput.ForceTouch` 强制按 Android 建 HUD/启动页，在 2400×1080→1600×900/1.2 下检查顶栏/命令卡尺寸（≈44dp）、5×3（15 按钮）、四种情境按钮点击、小地图/选中面板/命令卡互不重叠；0.321 增加真实拖框选中己方单位、模拟 2400×1080/左右 80px 挖孔安全区锚点；0.322 增加状态行（空闲农民/FPS）显示与关闭调试后的收起、资源格数字非空且在安全区、倍速输入 7.5 与 ×2、命令卡默认收起→展开→收起、小地图 80% 外框 312；0.323 增加镜头按钮 4 个 + YawTarget ±22.5°/pitch 58→66→58、80% 按钮随小地图下移到 y=340。
5. `[触摸面板]` 段（0.321，0.323 更新）强制触摸打开设置/F4/回放/结算：窗体按 1.5/1.6/1.5/1.35 放大、80% 时反向补偿为 2.25/2.4/2.25/2.025、Content 尺寸、全屏双向 ScrollRect、真滚到右下、返回按钮关闭（结算无返回）、设置重开回左上、SafeAreaFitter 与返回按钮位于安全区滚动区；回放只要求至少一轴可滚；0.323 验证设置下拉 120% Item 60/字号 26、80% Item 90/字号 38，以及规则页 980 宽 + TouchPanelView 1.5 倍/数据行 38/字号 19/可滚到底/返回可关。
6. `[地图编辑器-触摸]` 段（0.322）用 `ForceTouch` 建手机地图编辑器，验证单指触摸把 (32,32) 草地画成水、160×96 存盘/试玩/退出/看全图按钮存在；`[警报]` 在调试行开/关两种状态下验证横幅顶 ≤ 状态条底。

### 5.3 豁免文件

这些文件承担渲染/特效/相机/世界空间着色，不属于纸面 UI 色板，允许局部写 `new Color(...)`：

- `UiTheme.cs`（色板定义本身）
- `ArrowFx.cs`（箭矢/特效）
- `BattleBootstrap.cs`（场景/地形/批次渲染）
- `CameraRig.cs`（相机）
- `HdBuildings.cs`、`HdUnits.cs`、`HdVatRenderer.cs`（高清渲染）
- `ParticleFx.cs`（粒子）

如果新增了“纯渲染/特效”文件，把它加入 `Assets/Editor/UiLayoutCheck.cs` 的 `ThemePass` 豁免表，并在本文件末尾登记。

## 6. 文件入口

| 文件 | 职责 |
|---|---|
| `Assets/Scripts/Game/UiTheme.cs` | 唯一色板 + 按钮/输入框/滚动条/阴影/卡片工具 |
| `Assets/Scripts/Game/HudUI.cs` | HUD、顶栏绘制、训练面板、命令条、选择反馈 |
| `Assets/Scripts/Game/SettingsPanel.cs` | 设置四页 + 引擎/窗口/地图/键位/性能档 |
| `Assets/Scripts/Game/RulesPage.cs` | 规则与数据滚动页 |
| `Assets/Scripts/Game/TuningPanel.cs` | 自定义参数四页 |
| `Assets/Scripts/Game/UiDropdown.cs` | 统一滚动下拉 |
| `Assets/Scripts/Game/SplashScreen.cs` | 启动页（美术底） |
| `Assets/Scripts/Game/EndPanel.cs` | 结算深色战报 |
| `Assets/Scripts/Game/Tutorial.cs` / `ReplayPanel.cs` / `AiInfoPanel.cs` / `MapEditor.cs` / `Minimap.cs` | 各自面板与覆盖层 |
| `Assets/Resources/UI/*.prefab` | 顶栏/选中面板/参数面板结构（见 Builder） |
| `Assets/Editor/UiLayoutCheck.cs` | 布局、交互、字形、主题审计 |
| `Assets/Scripts/Game/MobileInput.cs` | DeviceInput/TouchController（触摸手势/镜头平移缩放/放置） |
| `Assets/Editor/AndroidShaderVariantFilter.cs` | Android 构建时裁剪 Standard 材质特性变体（IPreprocessShaders） |
| `Assets/Editor/AndroidShaderKeepers.cs` | 生成 Resources/ShaderKeepers 的 4 个保变体材质 |

## 7. 验证命令

```powershell
$dst = 'D:\unity\UnityProjects\IronCrown'
$exe = 'D:\unity\Editer\2022.3.62t10\Editor\Tuanjie.exe'
# 编译
$p = Start-Process $exe -WindowStyle Hidden -ArgumentList '-batchmode','-nographics','-quit','-projectPath',$dst,'-logFile',"$dst\Build\audit-compile.log" -PassThru
$p.WaitForExit()
# UI + 主题自检（不要加 -quit）
$p = Start-Process $exe -WindowStyle Hidden -ArgumentList '-batchmode','-nographics','-projectPath',$dst,'-logFile',"$dst\Build\audit-ui.log",'-executeMethod','IronCrown.EditorTools.UiLayoutCheck.Run' -PassThru
$p.WaitForExit()
```

只拦当前工程 `Build\IronCrown.exe` 或 `Tuanjie.exe`；`D:\finger-empire\Build\IronCrown.exe` 是玩家副本，不阻塞。
