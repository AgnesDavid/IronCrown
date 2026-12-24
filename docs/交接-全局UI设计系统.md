# 分支交接：全局 UI 设计系统

> 分支目标：把 IronCrown 现有零散 UI 统一为一套可维护、可验证的视觉与交互系统。
> 当前基线：0.9.0.233（第一轮统一 + 可读性/对比度/Prefab 同步收尾）；详细规范见 `docs/UI设计系统.md`。未推 GitHub。

## 0. 已完成（本轮）

- `UiTheme` 扩充了完整语义 token：面板/行表面、下拉表面、按钮、输入框、滚动条、标题/正文/数值、投影/分隔、战报深色、启动页美术、小地图地形、世界空间血条与名字。
- 新增通用辅助：
  - `UiTheme.StyleButtonOnDark`（美术/深色底按钮）
  - `UiTheme.StyleInput`（光标/选区/占位）
  - `UiTheme.StyleScrollbar`
  - `UiTheme.StyleSoftTextShadow` / `StyleDeepTextShadow` / `StylePanelShadow`
- 所有纸面 UI 文件已迁移到 token：
  `HudUI`、`SettingsPanel`、`RulesPage`、`TuningPanel`、`UiDropdown`、`UiInput`、`SplashScreen`、`EndPanel`、`Tutorial`、`ReplayPanel`、`AlertSystem`、`Minimap`、`MapEditor`、`SelectionSystem`、`UnitLabels`、`UiIcons`。
- 按钮悬停/按下统一走 `UiTheme.StyleButton`（纸底不变白、按下压暗）；启动页走 `StyleButtonOnDark`。
- 纸底文字阴影改为统一的暖色软影；设置行、下拉、滚动条、输入框光标统一色值。
- `Ok` 从 4.34 → 4.66、`Warn` 从 3.95 → 4.56（Paper 底对比度），保持语义色可读。
- 重建了烘有颜色的 Prefab：`TopBar.prefab`、`SelPanel.prefab`、`TuningPanel.prefab`。
- 设置/规则/回放/参数面板统一 `UiTheme.Card` 纸卡片描边 + `StylePanelShadow`；高密度模态统一 `WindowScrim`。
- 规则页补标题分隔线与表格隔行底色；回放/参数面板标题统一 `Heading` / `SectionHeading`。
- 回放页补标题分隔线并统一滚动条；主题自检新增 6 项战报深色对比度检查。
- 资源富文本金/木/食色压暗到纸底 4.5:1；主题自检合计检查 20 项对比度；重建 TopBar Prefab。
- 启动占位与放置预览颜色收进 token；主题自检增加 Prefab 颜色同步检查（TopBar/TuningPanel/SelPanel）。
- `UiLayoutCheck` 新增“主题”段：
  - 9 个正文/语义色在 Paper 上的对比度必须 ≥4.5；
  - 扫描 `Assets/Scripts/Game/*.cs`，除渲染/特效豁免表外，出现裸 `new Color(...)` 就失败。
  当前结果：`[主题] 对比度 9 项通过；UI 源码 37 个文件 0 处裸色`。

## 1. 关键文件

- 色板与工具：`Assets/Scripts/Game/UiTheme.cs`
- 规范文档：`docs/UI设计系统.md`
- 自检：`Assets/Editor/UiLayoutCheck.cs`（`ThemePass`、`StyleButton`/布局/字形/滚动等）
- 结构资源：
  - `Assets/Resources/UI/TopBar.prefab`
  - `Assets/Resources/UI/SelPanel.prefab`
  - `Assets/Resources/UI/TuningPanel.prefab`
- Builder：
  - `Assets/Editor/TopBarPrefabBuilder.cs`
  - `Assets/Editor/SelPanelPrefabBuilder.cs`
  - `Assets/Editor/TuningPrefabBuilder.cs`

## 2. 验证命令

```powershell
$dst = 'D:\unity\UnityProjects\IronCrown'
$exe = 'D:\unity\Editer\2022.3.62t10\Editor\Tuanjie.exe'
$log = "$dst\Build\audit-compile.log"
$p = Start-Process $exe -WindowStyle Hidden -ArgumentList '-batchmode','-nographics','-quit','-projectPath',$dst,'-logFile',$log -PassThru
$p.WaitForExit()

# 界面 + 主题自检（不要加 -quit；它自己 Exit）
$p = Start-Process $exe -WindowStyle Hidden -ArgumentList '-batchmode','-nographics','-projectPath',$dst,'-logFile',"$dst\Build\audit-ui.log",'-executeMethod','IronCrown.EditorTools.UiLayoutCheck.Run' -PassThru
$p.WaitForExit()
```

只拦当前工程 `Build\IronCrown.exe` 或 `Tuanjie.exe`；`D:\finger-empire\Build\IronCrown.exe` 是玩家副本，不阻塞构建。

## 3. 当前未做 / 注意事项

- 没有启动游戏 exe 做肉眼截图验证；只做了 headless 编译、UI 自检、Prefab 重建。
- 未改模拟层、AI、地图上限或路径逻辑（本分支只做 UI）。
- 新 UI 禁止再写裸 `new Color(...)`；渲染/特效文件豁免表在 `UiLayoutCheck.ThemePass`，新增豁免要同步 `docs/UI设计系统.md`。
- 改 `UiTheme` 的具体数值后，记得重跑三个 Prefab Builder，否则运行时仍显示 prefab 里烘的旧颜色。
- 多语言不在本分支范围。
