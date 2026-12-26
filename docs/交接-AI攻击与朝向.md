# 分支交接：AI 攻击选择、全军进攻停滞与朝向抖动

> 状态：**已完成（0.9.0.235，2026-12-24，见第 7 节）**。
> 分支目标：把 **AI/玩家军队在进攻中反复换目标、全军进攻停下不真正交战** 做成可复现、可修复的状态。
> 分支起点基线：**0.9.0.227**（本地，未推 GitHub）。不要在本分支重做 UI 或路径卡住全案，除非为修复本问题必需。

## 0. 用户反馈（原文意思）

1. 6v6v6 后地图上限是否应该继续扩大——本轮不改地图上限，仅在本文记录待评估。
2. 最近回放中，玩家点了好几次“全军进攻”。结果只有部分军队真正攻击敌人，大部队在敌方基地不远处按某种排布方式停下来。
3. AI 面对左右夹击时频繁改变攻击方向、闪来闪去；玩家全军进攻时也有频繁切换朝向的问题，仍未解决。

## 1. 现场与证据

最新录像（优先复现）：

    C:\Users\tianl\AppData\LocalLow\DefaultCompany\IronCrown\replays\20261223-160404-3v3-win.icr

头部信息：3v3、mapSize=256、duration=2286.9s、版本 v0.9.0.216，约 8905 条指令。玩家槽位 0 的 AllAttack 指令：

    tick 42107 (~2105s)
    tick 42554 (~2128s)
    tick 42761 (~2138s)
    tick 43045 (~2152s)
    tick 43805 (~2190s)
    tick 44607 (~2230s)

其中 42107 后还有大量 Attack 指令（目标 id 多次变化，如 15650→7732→13830→7613 等），说明玩家最后阶段确实在反复下令/换目标。先用录像回放器（SimBench replayai / eplaystuck 现有框架）在 tick 42100~44650 采样：

- 每个玩家单位：state、AttackMove、TargetId、GoalX/Z、ResumeX/Z、PathLen/PathIdx、是否仍在 Moving、距离敌主城/敌建筑的距离；
- 玩家 AllAttack 后各 tick 的有效单位数、真正 Attacking 数、停在敌城外围的坐标聚类；
- AI 的 _pushTarget/目标选择/pick-attack 演变日志。

## 2. 代码地图与疑似根因

- Assets/Scripts/Sim/World/World.cs
  - CommandAllAttack(Team)（1836–1848）：把全队所有 military 收集 _allAttackIds，调用 IssueGroupMove(_allAttackIds, target.X, target.Z, true)。
  - IssueGroupMove（1906–2120）：
    - 大队伍用 BuildSlots 生成阵型（spacing = 1.3m，按 sqrt(n) 行列）；
    - 大集团 >= FlowFieldUnits 时走流场，否则共享走廊 A*；
    - 每个单位被分配一个具体 GoalX/Z 与 ResumeX/Z，并 TargetId=-1、State=Moving、AttackMove=true；
    - 重复 AttackMove 的“不重置正在攻击单位”保护只比较该单位当前 ResumeX/Z 与本次新 slot 是否 <0.05m（2037–2047）。
  - UpdateMoving（3312+）：AttackMove 中每 0.5s 用 NearestEnemy(...Defs.AggroRange) 找近敌；有敌就进入 Attacking；否则走 GoalX/Z。
  - UpdateAttacking（3343+）：目标丢失转 Moving 回 Resume；远程风筝等分支；TargetId、ResumeX/Z 语义要严格保持。0.245 起玩家队（非 AI 控制）的局部目标死亡分支例外：直接续攻 `AssaultTargetId`，见 §7.7。
  - Retaliate（~4070–4110）：AttackMove 且 TargetId >= 0 时直接 return，防止再改目标；否则若 Moving 把 Resume=Goal, AttackMove=true。注意：任何把 AttackMove 清掉、或错误把 State 变 Idle 的代码都可能破坏“全军进攻”。
- Assets/Scripts/Sim/Ai/SimpleAi*.cs
  - SimpleAi.Military.cs / SimpleAi.cs：PickAttackTarget、MoveArmy、_pushTarget 及重复决策重下令；
  - SimpleAi.Defense.cs：防守/回防会不经过度地 CommandMove，可能把主攻队拉走；
  - PickFocusTarget / FocusFireTick：原目标死亡或丢失会重选，必须避免每 tick 重新指向左右两侧的敌人。
- 相关历史记录：
  - World.cs 2033 附近（2026-12-22）已加“重复攻击目标相同不重置状态”，但只修了一部分。
  - SimBench Program.cs 中已有 AllAttackCheck、AttackMoveDedupCheck、FacingCheck、ReplayStuckCheck、ReplayStuckDetail。

## 3. 必须实现的验收方向

### A. 全军进攻停滞

先在现有回放上做成“现象→数字”探针（新增 SimBench 模式也可以，名字建议 eplayallattack <path>）：

1. 找到玩家最后一次 AllAttack 后的 5~30 秒，统计：
   - 玩家军队总数；
   - AttackMove && State==Moving；
   - AttackMove && State==Attacking；
   - State==Idle 且 AttackMove==true（异常）；
   - 位于敌方主城 30m 内但没有 TargetId 的单位数。
2. 输出现场单位示例的 Goal/Resume/Path，确认是阵型槽位停在“敌基地外围”、被流场/A*/重下令挡住、还是 IssueGroupMove 重发把 AttackMove 清掉。
3. 修正后必须保留：
   - 单位已经进入射程/正在攻击时不因重复 AllAttack 重置；
   - 敌军接近时可自主索敌；
   - 全军推进最终应进入敌基地或与敌交战，不应在 30m 外整队排开停住。

优先检查：
- IssueGroupMove 每次重发 AllAttack 都把单位 TargetId=-1 并重算阵型，若玩家在后期点了 6 次 AllAttack，前一次正在交战的单位可能被拉回阵型；
- 当目标是敌方主城（建筑中心被占）时，BuildSlots 把阵位放到敌城外围格，且 AttackMove 的 NearestEnemy 半径（Defs.AggroRange）可能覆盖不到建筑目标；UpdateMoving 只找 NearestEnemy（是否包含建筑？需看实现），若找不到敌人就停在阵位，永远不攻击主城；
- 流场目的地／阵位目标是否被 CanPlace/可通行格选了“离敌城外围最近但不在敌城上”的位置；
- AI 的 MoveArmy/ReturnHome/Defend 是否在玩家 AllAttack 期间不断对玩家军队下发 Move/AttackMove，覆盖其目标。

### B. AI 左右夹击来回切换

要加入“决策稳定/目标锁定”：
- 目标评分变化要有迟滞（hysteresis）：新目标分数超过旧目标一定比例才切换，否则保持 _pushTarget；
- 左右被夹击时不要每 0.5s 在左/右敌基地间跳转；锁定一个方向最少 N 秒或直到原目标死亡/不可达/己方主城被入侵；
- PickAttackTarget/PickFocusTarget 若每拍对同一候选重算，必须做“保持上一个目标”逻辑，记录 LockedTargetId/LockedSince（按需加到 SimpleAi）；
- 防守/回防优先级与主攻目标切换要分开，避免正面部队被每次拉扯；
- Retaliate 与 CommandAttackMove 下，单位已 Attacking 且目标仍有效时不得被重新索敌覆盖；验证 FacingCheck。

## 4. 建议测试/探针

1. SimBench allattack 扩展：在大地图/大队形上断言“AllAttack 后 N 秒至少 X% 军队进入 Attacking 或到达目标 10m 内；0 个单位长期停在敌城外围”。
2. 新增 replay 探针复现 20261223-160404 的 tick 42107~44650，输出前后统计。
3. SimBench attackmove 继续 PASS；FacingCheck 继续 PASS；核心 36 项 + ttackmove 全 PASS。
4. 确认没有通过放宽判据掩盖问题。

## 5. 本轮不做 / 不伪装完成

- 地图上限（当前 64–256，GameSettings.MapSize/GameSettings.MapSizes、MapLibrary.MultiSideSizes 也只到 256）先不改；6v6v6 自动地图 256 的基线见 MapLibrary.MultiSideSize 注释。需要时单独立项（超过 256 会影响草地/地形/相机/寻路预算，先度量再扩）。
- 不在本分支处理全局 UI 设计系统或“单位卡住清零”的全量问题；如修复本问题发现必要路径子 bug，可局部修并记录。

## 6. 当前代码量参考（0.9.0.227）

- 全项目 .cs（Assets + SimBench）：90 文件，51579 行；空行 5635，注释 5417，有效代码 40527。
- AI 目录 6 文件：4650 行；空行 312，注释 47，有效 4291。

## 7. 2026-12-24 完成记录（0.9.0.235）

### 7.1 根因与修复

- **全军进攻到阵位就停**：`IssueGroupMove` 的阵位是从目标点向后排的方阵，后排阵位会落在敌建筑 12m 索敌圈之外；`UpdateMoving/UpdateIdle` 只在 12m 内找 `NearestEnemy`，所以到点就 `Idle`。现在 `IssueGroupMove` 对攻击移动识别目标点上的敌建筑并写入 `Unit.AssaultTargetId`；单位到阵位或停在原地时 `TryStartAssault` 把它转成对该建筑的攻击，目标被拆/丢失时清除。`allattack` 的 200 人大阵型回归直接覆盖了这条路径；4 人场景保留原判据。
- **重复全军进攻重排**：同目标、同类型的集团命令重复到达时，正在 Moving/Attacking 的单位直接跳过重排，保留 Goal/Resume/PathIdx/朝向；空闲/新单位才补阵位，先占住活跃单位的格子；`CommandStop/Gather/ResumeBuild/Build` 清掉集团命令标记。这样反复点“全军进攻”只补新兵，不会把整队拉回起点。
- **AI 左右换目标**：`PickAttackTarget` 记录当前目标分数，新目标必须高 25% 且过了 30 秒锁定才换；当前目标死亡/丢失立刻换，目标 id 写回 `_raidTargetId`。`ReinforceFront` 改用主攻目标坐标，不再固定去最近主城。`PickFocusTarget` 同样加 25% 迟滞 + 8 秒锁定。新增 `attacktarget` / `focustarget` 探针。
- **保持原有约束**：`Retaliate` 的“AttackMove 已有目标时不改 TargetId”保留；`CommandAttack` 对已 Attacking 同目标的去重保留；`FacingCheck` 仍 PASS。防守仍只在主城 24m 内拉人，不改其 `_pushing` 中止逻辑——主攻方向由 `_raidTargetId` 锁定，增援跟主攻目标。
- 迟滞/稳定目标思路参照 `docs/AI-开源参考与借鉴.md` 里 0 A.D. Petra 的评分式选目标；阈值和锁定时长由本项目的 `attacktarget` / `focustarget` 探针固定。

### 7.2 验证

- `SimBench allattack` 新增 200 人大阵型场景（敌人主城血拉满）：30 秒后 **200/200 进入对主城攻击，0 个 AttackMove+Idle**；4 人“全军进攻/撤退”原判据仍 PASS。
- `SimBench attackmove` 新增“20 个已移动单位 + 5 个新兵后重下同目标”：活跃 20，Goal/Resume/航点回退/朝向翻转/状态变化均为 **0**。
- `SimBench attacktarget`：初始最近目标；10% 优势保持；40% 优势切换并锁定；锁定期内 40% 优势不换；到期后切回；目标死亡立即换。全 PASS。
- `SimBench focustarget`：同样的 25% 迟滞 + 8 秒锁定；目标死亡立即换。全 PASS。
- 额外跑 `micro`：本轮 PASS（全员集火仍输；只集火远程 7/8 赢），而 0.9.0.183 起它是已知基线 FAIL。本轮集火锁定与并行会话改动都在同一个二进制里，未单独归因。
- `SimBench replayallattack 20261223-160404 0 2095`：
  - 修复前（旧探针，不区分目标是否存活）：最后一次全军进攻 2230.4s；+45s 的 AttackMove+Idle=**2659**，+60s=**2782**。旧探针没有记录目标存活状态，无法区分这些待命里有多少是目标被拆后的自然结果。
  - 修复后（新探针）：2230.4s 时目标主城 #10 HP=**2161**；在第一次采样（+5s）之前已被摧毁；+5s 军=4360、AM=4360、攻=2483、动=1840、驻=37。因为目标已毁，+5s 之后不再按停滞判失败。当前模拟已与 0.9.0.216 录制不一致，这次回放不是干净的 A/B；阵位修复的直接证据是上面的 200 人回归。
- 最终：compile / UiLayoutCheck / Startup / Render PASS；36 项核心 + attackmove / attacktarget / focustarget / facing 共 **40 模式全 PASS**；build PASS；清日志/Burst 后 **3636 files match**；未推 GitHub。

### 7.3 尚未做 / 观察

- 地图上限（6v6v6 继续扩）按第 5 节不改。
- 最后一次全军进攻的目标主城被摧毁后，单位按现有语义回到阵位/待命，不会自动续攻下一座敌主城；玩家或 AI 需要再下一次指令/重选目标。**0.9.0.239 已通过显式“持续进攻”开关实现，默认 G 仍为单次进攻，见 §7.4。**
- 全量路径卡住清零不在本分支；本构建的工作区里同时包含并行会话的路径改动，由该会话单独记录。

### 7.4 2026-12-24 后续（0.9.0.239）：目标选择与持续进攻

- **目标选择**：`CommandAllAttack` 原来用 `DistTo(0,0)`（地图原点）选“离我最近的主城”，实际在三方/自定义图上会选到意外的城。现改为按**己方全军当前重心**选最近的敌主城，没有主城再退到最近敌建筑；新增 `World.DebugAllAttackTarget`，命令、HUD 与探针共用同一套排序。默认 G 仍只打一座。
- **持续进攻**：新增显式底栏按钮「持续进攻」（默认关闭，`OnAllAttackSustained`），激活时按钮文字变「停止续攻」。目标活着期间绝不重选——沿用 0.9.0.235 的“目标有效期内不换”锁定原则；因为只在目标被拆后才重选，不做周期性评分重选，所以 25% 迟滞/30 秒锁定在这里没有需要触发的窗口。目标被拆后按当前全军重心锁定下一座并继续 attack-move；兵打光、目标全拆时自动结束。
- **取消**：玩家新的 Move / AttackMove / Attack / Stop / Gather / Build / ResumeBuild / 全军撤退 / 默认 G 立即取消持续状态；训练、升级、卖资源不取消。`_aiPhase` 的 AI 指令不误取消；回放里玩家指令从 `Execute` 进入时同样取消。默认 G 开着持续进攻时也是先取消再单次进攻。
- **回放命令**：`AllAttackSustained=17`、`AllAttackSustainedStop=18`（只增不改），`Execute` 已支持；后续自动换城不另记指令，靠目标死亡后的确定性状态重放。
- **验证**：新增 `SimBench sustainedattack`：原点最近 30.4m / 军队最近 12.5m 时选军队附近；默认 G 不续攻；锁定；目标活着不换；真实 6 兵拆城 4.7s 后自动换城；全拆自动结束；Move/AttackMove/Attack/Stop/Gather/Retreat/G 全部取消；停止按钮生效。0.9.0.239 compile/UiLayoutCheck/Startup/Render PASS；36 项核心 + attackmove/attacktarget/focustarget/facing/pathfix/teams/sustainedattack 共 43 个模式/参数组合 exit 0（另跑 farm/warehouse/raid/scale 等通过；`micro` 与 `replayai` 未计入）；build PASS；清日志/Burst 后 3636 files match；未推 GitHub。

### 7.5 2026-12-25 后续（0.9.0.243）：AI 思考错峰与集火预计算

- **思考错峰**：`SimpleAi` 的 0/1 号槽维持原来的首拍思考（1v1 行为不变），2 号槽起按 `(slot-1)%10` 分到 0.5 秒内的 10 个 tick 相位，初始值取区间中点；每个 AI 思考后仍重置 0.5 秒。`ThinkCount` 记录实际思考次数，`aistagger` 探针用 Team 1..10 验证 20 tick 内每 tick 恰 1 个 AI 思考。
- **集火预计算**：`PickFocusTarget` 原来在每个候选敌人的内层扫全部单位统计“已有远程集火数”；现在一次扫描建立 `_focusAssigned` 字典（O(N) 代替 O(N²)），候选循环查表。过滤条件不变，`focustarget`/`attacktarget` 通过。
- **AI 建筑查询**：`World` 暴露只读 `BuildingsOf(team, type)` / `Castles`；`Situation.Capture`、`NearestFoeCastle`、塔覆盖/塔争夺、`Production` 的选兵营/升级循环、`s_Houses`、`CountOwn` 排队等改用索引，避免反复扫全部建筑。
- **行为代价**：同录像 300 秒、`forceKiteMode=2` 的 path episode 从 0.242 的 334 变成 468；临时把 AI 相位改回 0（保留索引/集火优化）则回到 334，证实漂移来自错峰而非查询优化。`aistagger`/`opening`/`teammatch`/`grow`/`expand` 等 25 个模式/组合全部通过；如果后续认为多 AI 对局的相位漂移不可接受，应把错峰做成可选或只针对大对局，不要回滚索引/集火优化。
- **测量与验证**：新增 `World.MsAi`，`replaystuck` 输出 AI 阶段平均耗时。同录像 0.242 基线→0.243：`World.Tick` 平均 22.64→20.13ms，p95 61.63→49.46ms，AI 1.78→1.46ms；测量时用户开着 `D:\finger-empire\Build\IronCrown.exe`（0.239），绝对值偏高且有波动。build 0.9.0.243；Verify 3,638 files match；未推 GitHub。

### 7.6 2026-12-25 后续（0.9.0.244）：AI 思考间隔可被性能模式显式放慢

- `SimTuning.AiThinkInterval`（默认 0.5s）是新的规则字段；`SimpleAi` 的 think 周期、错峰相位，以及原先 10 处按思考拍写死的 `0.5f` 计时器全部改为 `ThinkStep()` 读取它。默认 0.5s 时行为不变。
- 性能档的「性能模式」默认关；打开后低=1.0s、均衡=0.75s、高=0.5s、自定义按 JSON（clamp 0.5~2.0s）。Auto 不会自动改规则。设置改动只在非对局中推给 Sim；对局中修改下一局生效。
- 该值自动进入 `SimTuning.Snapshot()`；`BuildWorld`/`RestorePlayerTuning` 会从当前档重新同步；旧录像缺字段落回 0.5s。`SimBench aiinterval` 已钉住：200 tick 下 0.5s=20 次、1.0s=10 次；快照往返、旧录像默认通过。
- 默认档仍保持 0.5s，0.244 没有重新跑 0.243 的 map6 性能 A/B（性能模式不属于默认口径）。本轮 SimBench 26 模式全部通过。

### 7.7 2026-12-25 后续（0.9.0.245）：玩家 AttackMove 局部目标死亡后直接续攻

- 0.245 起，玩家队（非 AI 控制）在 `AttackMove` 中击杀 12m 内局部目标后，若 `AssaultTargetId` 还活着，`UpdateAttacking` 清掉旧 Kiting/路径/卡住计数，直接 `TryStartAssault` 并保持 Attacking；不再回到 `Resume` 阵位。AI 队保留 0.244 行为。根因、回放对照和新探针见 [README](../../README.md) 第一百七十四轮。
- 影响：旧录像的玩家攻击移动段会用新行为重放，结果可能与录制时不同；`KiteMode=0` 的局也生效，和风筝无关。`allattack`/`sustainedattack`/`attackmove` 与新增的 `assaultretarget` 均通过；`teammatch` 3v3 1014s，`replay` 3889 tick 逐点一致。

### 7.8 2026-12-25 后续（0.9.0.248）：计划/补人定时器错峰与 Rebalance 扫描合并

- **定时器**：0.243 的错峰只覆盖思考相位；`BuildPlan`（30s）和 `RebalanceGatherers`（3s）仍是全部 AI 同拍。0.248 起首次调用保持原拍（不改变开局第一判），第一次重置分别加 `(slot-1)×0.2s` / `(slot-1)×0.1s`，之后按 30s/3s 继续；0/1 号槽偏移为 0。`PlanCount`/`RebalanceCount` 仅供探针观察。`aitimers`（Team 1..10，660 tick）钉住：首次计划/补人全部 tick 0；第二次计划 601/605/.../637、第二次补人 61/63/.../79。
- **Rebalance 扫描**：`RebalanceGatherers` 原来在每个 3 秒节拍最多扫全图单位 9 次（资源计数、近敌城重派、空闲补派、`FindGatherer` 候选搜索）。现在先一次性收集本方农民到 `_ownPeasants`；三个遍历和 `FindGatherer`（新增可选 `List<Unit>` 参数）复用它，其他调用仍全表。此方法只发命令、不增删单位，状态按当前值检查，预期行为等价。
- **行为代价**：定时器相位会改变 AI 决策时点。0.247→0.248 同录像 300s：FindPath 382,810→362,453、终局 4,651→4,330 单位、kiting 371→140、建筑 3,199→3,298、推兵 AI 12→11。`replay` 自录自回仍逐点一致，但跨版本旧录像/旧录制结果可能不同；这是为削减 3s/30s 同拍峰值的取舍，没有受控胜率 A/B。
- **验证**：16 个 SimBench 模式/组合通过（含 `aitimers`、`aistagger`、`aiinterval`、`replay`、`teammatch`、`opening`、`grow`、`expand`、`stances`、`economy`、`persona`、`smart`、`rush`、`assaultretarget`、`pathfix` 等；详见方案 §18）；build 0.9.0.248，Verify 186 files。无头编译/UiLayoutCheck/StartupCheck/RenderCheck 通过，未启动 GUI/Player。
- **未做**：剩余 AI 深路径全表扫描（`PickAttackTarget`、`EnemyIntel` 等）；Rebalance 独立收益还需要在关闭相位的同行为基线上测。

### 7.9 2026-12-25 后续（0.9.0.249）：风筝威胁/落点查询走 UnitGrid + 建筑索引

- **近战威胁**：`World.IsMeleeThreatNear` 原来每远程兵每 tick 扫全 `Units`；现在用 `UnitGrid` 邻居查询。`PickKiteDestination` 找最近贴脸近战也改网格，同距按单位下标兜底，保持原 Units 顺序的确定性。
- **远程/塔危险区**：候选落点对敌方远程用 UnitGrid 邻居，对箭塔/瞭望塔用 `BuildingsOf(team,type)` 索引，并只遍历参战敌对队伍；距离判定公式未改。网格为 tick 开头快照，查询圈加最大单位移速×0.1s + 0.5m 余量。
- **中途修复**：第一版塔查询用 `Teams.MaxSides`（联盟数=3）作槽位上限，漏了槽位 3–17 的塔；300s 行为计数漂移后，改为 `Teams.MaxSlots`(18) 并恢复一致。槽位循环必须用 `MaxSlots` 而不是 `MaxSides`。
- **结果**：同录像 300s、forceKiteMode=2，0.248→0.249：Step 平均 12.63→9.98ms，p95 30.65→25.62ms，units 9.55→6.98ms；FindPath 362,453、A* 108,396、PathBuilds 355,128、终局 4,330 单位/3,298 建筑、kiting 140 全部逐项一致。峰值 242.29→255.32ms。
- **验证**：26 个 SimBench 模式/组合通过（含 `allattackkite`/`counter`/`replay`/`teammatch`）；build 0.9.0.249，Verify 186；未启动 GUI/Player。P3 的群体槽位/整组触发/Hold/临时开火/新 kite 探针仍未做，P4/P5 未动。

### 7.10 2026-12-25 后续（0.9.0.251）：风筝 Hold/Reenter 与射程内临时目标

- **Hold/Reenter**：风筝到达退点或无路可退后，1.2s 内不再立刻朝原目标前压（0.5s 内也不重新进入风筝）。仅对 `AttackMove` 且 `TargetId == KiteTargetId` 的单位生效；原目标进射程仍打，Hold 到期恢复。`ClearKiting` 清计时。
- **临时目标**：风筝/保持中原目标在射程外时，用 UnitGrid 在射程内选可见敌军，按 `KiteThreatScore`（骑兵 4 / 弓兵 3 / 长枪 2.5 / 步兵 2 / 农民 0.5 ×10 − 距离）选威胁最高者射击；不改 `TargetId`/`Resume`/`AssaultTargetId`，不触发全局自动索敌，不改 AI 集火。原目标在射程内优先原目标。
- **探针**：`kitethreat`（长线目标远、近战近，验证临时开火且 targetKept；近战 110→72、弓兵 70→58）、`kitehold`（风筝 t=1.50 结束，holdUntil=2.70，Hold 内不动，t=3.00 恢复）。29 个 SimBench 模式/组合 exit 0；build 0.9.0.251，Verify 186。
- **边界**：群体槽位/整组触发/方向迟滞、威胁分复用到 AI `PickFocusTarget`、RetreatHome 状态机、`kiteformation`/`kitewall` 等探针仍未做。0.251 300s 的 kiting 140→295、终局 4,330→4,477 是行为变化，不是纯性能 A/B。

### 7.11 2026-12-25 后续（0.9.0.252）：群体槽位

- `IssueGroupMove` 为每次非重复命令分配 `OrderId`（重复同目标命令走提前返回，不改 order/slot）。每 0.6s 一次 `World.UpdateKiteGroups`：同队+同 OrderId+18m 连通（空间桶+并查集）；方向 = 远离簇内成员最近近战威胁的加权重心，带 40° 迟滞；中心后方 4m、1.3m 间距排槽，`KiteSlot` 跨 pass 保留。
- 整组触发：任一成员被近战贴到就整簇进入。只有**所有成员槽位**都通过可通行、LineClear、不跨水、敌方远程射程、敌塔/瞭望塔危险区检查，整簇才按槽位退；任一槽位不可达则整簇回落单兵风筝。managed 单位跳过逐 tick `IsMeleeThreatNear`，已在槽位且威胁仍在时原地不回到 AttackMove 前压。
- `kiteformation`：8 弓同 OrderId、只贴脸前排，整组进入槽位、8 人全部进入过风筝、槽位编号唯一且多次 pass 稳定；30 个 SimBench 模式/组合通过。0.252 300s 群体 pass 500 次、整组触发 932 簇（4,670 人次）、槽位回落 8,151 簇；回落率约 90%，方向/槽位可达性仍需优化。
- 未做：初槽横向排序、连续多段共享走廊/流场、0.4s 无威胁退出、RetreatHome `Maneuver` 状态机、威胁分复用到 AI `PickFocusTarget`、kite/kitewall/kiteinput 探针。真实 0.251 Player 后期 4.4–4.8k 单位仍 FPS3–5，性能目标未达成。
