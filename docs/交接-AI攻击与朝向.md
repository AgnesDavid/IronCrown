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
  - UpdateAttacking（3343+）：目标丢失转 Moving 回 Resume；远程风筝等分支；TargetId、ResumeX/Z 语义要严格保持。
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
