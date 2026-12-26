# IronCrown Changelog

版本号规则：`0.x.y.<build>`。`ProjectSettings.asset` 的 `bundleVersion` 是唯一版本源；
每次 `Tools\Build.ps1` 增加最后一段，写入 exe 版本资源，并重建 `SHA256SUMS.txt`。
发布 tag 用 `v<版本号>`；每次发布同时记录在这里和 `README.md` / `docs/交接-新会话必读.md`。
不要另外维护一份手写 VERSION 文件（两份必然漂移）。

## AI 调研（2026-12-22）

- 记录 0 A.D. Petra、OpenRA、Spring RTS 的 AI 可借鉴点，见 docs/AI-开源参考与借鉴.md。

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
