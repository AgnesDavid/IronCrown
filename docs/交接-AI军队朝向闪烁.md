# 分支交接：AI / 全军进攻的朝向闪烁（深层排查清单）

> 目标：解决“不只是 AI 左右夹击，连玩家全军进攻时也会出现单位朝向闪来闪去”的长期问题。
> 当前基线：**0.9.0.227**（本地，未推 GitHub）。本文件是给新会话/新分支的独立入口；不要只把它当作旧文档的补丁。
> 已有相关文档：`docs/交接-AI攻击与朝向.md`（这是更早的一篇，偏全军进攻停滞；本文把“朝向闪烁”单独立项并列出更多可疑源）。

## 0. 用户最新反馈

- 不只是 AI 面对 **左右夹击** 时才会来回改方向。
- **玩家点全军进攻时也会**出现朝向闪烁。
- 这个问题“之前就修过”，但显然没有彻底解决。
- 用户要求：把可能导致这个现象的问题找得更多、更细，写文档让新会话继续修。

## 1. 先看已有修复与残留风险

历史上已经做过的修复（说明不能再用“没修过”解释）：

1. `0.9.0.183/184`：`World.CommandAttack` 对同目标重复攻击跳过；`IssueGroupMove` 对相同目标的重复 attack-move 保留当前航点/路径，避免每次点击清零路径导致朝向翻。
2. `0.9.0.185`：`World.Retaliate` 中，`u.AttackMove && u.TargetId >= 0` 时不再因为旁边单位攻击而切换目标；目标是执行 `AttackMove` 且已锁定敌人时不要被旁击改目标。
3. `0.9.0.186/187/188`：`IssueGroupMove` 对状态 `Attacking`、已有目标且 `Resume` 相同的重复 attack-move 直接跳过（后续扩展到手动接管攻击）；并新增 `SimBench attackmove` 回归。
4. `0.9.0.195/196`：Defend 的农民隐藏逻辑减少重复 `CommandMove`；`SimBench facing` 检查单位对砍/采集朝向。
5. `SimBench allattack`、`attackmove`、`facing`、`crowd`、`bigmove` 等已有探针，但没有针对“回放中朝向上/下/左/右切换次数”的逐帧统计。

结论：已有保护只覆盖了“相同指令重复 / 旁击改目标 / 旁人改状态”的部分路径；**下面这些路径仍可能让朝向源每 0.5s 或 25s 翻面**。

## 2. 建议的可复现探针（修改代码前先做）

最新用户回放（本机）：

    C:\Users\tianl\AppData\LocalLow\DefaultCompany\IronCrown\replays\20261223-160404-3v3-win.icr

已知头部：3v3、mapSize 256、2286s、8905 条指令、ver v0.9.0.216。玩家 0 的全军进攻/攻击指令集中在约 tick 2105s-2230s（tick 42107、42554、42761、43045、43805、44607；中间 43905 还有一次攻击目标 2407）。先确认用户最新回放路径；如果用户又产生新回放，优先用最新。

建议新增或扩展 `SimBench` 模式（例如 `facingflicker <replay>`）：

- 用 `ReplayRunner` 跑完整局或指定 tick 区间；
- 每 tick 对每个 `Unit` 记录 `FaceX/FaceZ`（角度 `atan2(FaceZ, FaceX)`）以及 `TargetId`、`State`、`AttackMove`、`GoalX/Z`、`ResumeX/Z`、`PathLen`、`PathIdx`；
- 统计“急转”：相邻 tick 角度差 >45°、>90°的次数；连续来回（A→B→A）次数；按单位、按分钟、按 AI/玩家阵营分组；
- 分离统计“Attacking 时目标切换造成的转”与“Moving 时路径/目标每拍改变的转”；
- 输出至少 20 个最严重单位（id/type/state/goal/goal changes/target changes/facing flips）；
- 对照运行 `attackmove`/`allattack`/`facing` 三个已有探针，确保判据可比。

当前 `FacingCheck`（约 `Tools/SimBench/Program.cs:5483`）只验证“对砍单位面向彼此、农民面向资源”，`AttackMoveDedupCheck`（约 5522）只检查同目标重复 attack-move 后状态/目标不变。都不足以抓“帧间朝向闪烁”。

## 3. 逐条嫌疑清单（按优先级）

### A. 玩家全军进攻：每次点击都是新阵型/新目标，触发“重新排队”

代码路径：

- `Assets/Scripts/Sim/World/World.cs`：
  - `CommandAllAttack(Team)`（约 1808-1849）：每次都清 `_allAttackIds`，收集所有军事单位，`IssueGroupMove(ids, target.X, target.Z, true)`。
  - `IssueGroupMove`（约 1906-2120）：
    1. 计算队伍中心，方向 `fx,fz = target - center`；
    2. `BuildSlots` 按 `spacing=1.3m` 的 `sqrt(n)` 行列生成新槽位；
    3. `MatchSlotsToUnits` 按横向排序；
    4. 远程兵再被重排到 `_unitOrder` 末尾（约 1941-1957）；
    5. 目标槽位被格子占用/障碍/连通域/水修改；
    6. 对每个单位：`GoalX/Z=sx/sz`、`ResumeX/Z=sx/sz`、`TargetId=-1`、`PathLen=0`、`PathIdx=0`、`State=Moving`；
    7. 已有保护只跳过“Moving 且 `AttackMove==attackMove` 且槽位几乎相同且 `PathLen>=0 && DirectOk`”或“Attacking 且 `ResumeX/Z` 与本次槽位 <0.05m”的单位。
  - 关键问题：玩家如果多次点“全军进攻”，目标可能是同一个敌主城，但**槽位会因单位当前位置/数量变化而重排**；已有跳过条件要求新槽位和旧 `Resume` <0.05m，几乎不成立，因此所有人重新拿到 `Goal/Resume`、`TargetId=-1`、`PathLen=0`。下一次 `UpdateMoving` 重新 `NearestEnemy` 找人，造成朝向和状态反复。
  - `BuildSlots` 还按 `fx/fz = target - center`，如果不同部队的质心/目标变化，整队面向反转；每个单位 `FaceX/FaceZ` 由移动方向写（`StepTowards` 的 `u.FaceX=mvx/mlen`，约 3898），所以路径一重置就立刻转向。
  - `CommandAttackMove` 的重复保护（2037-2047）依赖精确槽位匹配；应改为“同一大军、同一目标点、同一 `AttackMove` 且在阈值时间内且状态为 Moving/Attacking”时保留稳定目标/路径，或仅补新人/掉队者，不重排全员。需要确认与 `attackmove` 回归不冲突。

建议探针：在 replay 的每次 AllAttack 后逐 tick 打印：
- 下一 tick 中 `State` 从 Moving/Attacking 跳变的数量；
- `TargetId` 改为 -1 或改向新 id 的数量；
- `Resume/Goal` 变化且与旧差 >0.05 的数量；
- `FaceX/Z` 角度变化 >90° 的数量。
这样能确认是否 100% 由重下令造成。

### B. 全军进攻目标点在敌人主城中心，阵位与追敌范围不匹配

- `CommandAllAttack` 目标优先选最近的敌方主城（`Buildings` 中 `Castle`，`DistTo(0,0)` 最小），不是敌主城外围可到达格。
- `BuildSlots` 把大量槽位排到目标点周围（含主城建筑占地），然后逐单位若不可走会 `ClaimSlotCell`/`NearestPassable` 吸到可通行格（约 2011-2031）；这些格可能在敌城一侧形成“包围圈”。
- `UpdateMoving` 的 `AttackMove` 每 `0.5s` 用 `NearestEnemy(u.Team, u.X, u.Z, Defs.AggroRange)` 索敌（3314-3331），到达阵位后如果附近没有可攻击单位/建筑，转 `Idle`；不是每 tick 自动攻击建筑。
- 如果敌主城/建筑在 `NearestEnemy` 的候选规则里未被选中（需要查 `NearestEnemy` 是否只找单位或包含建筑、以及 `Defs.AggroRange` 大小），玩家军队会停在城外阵型。此时玩家再点 AllAttack，槽位重算 + 目标方向重算，进一步加重朝向闪烁。
- 修复方向：`AllAttack` 的移动终点应是**主城附近可站立、能进入攻击范围的格**；到达时应以最近敌建筑为目标，或给 AttackMove 加“到达阵位/附近无敌单位时攻击当前目标附近建筑”的规则；不要只靠 `NearestEnemy` 的 `AggroRange`。

### C. AI 目标选择每 25 秒重新选建筑，方向性目标不稳定

- `SimpleAi.Military.cs:119-128`：`_pushElapsed += 0.5f`，超过 25 秒就重置并调用 `PickAttackTarget(w,s)`，然后 `AttackMoveArmy(w, target.X, target.Z)`。
- `PickAttackTarget`（`SimpleAi.cs:2340-2394`）重新扫描全部可见敌建筑，评分（城堡 HP、兵营 3.2、仓库 2.6、农场 2.4、距离、塔覆盖等）；左右两侧存在多个目标时，最高分可轮换，尤其是 **HP 变化、塔覆盖变化、建筑被毁/新发现** 时；每次选新目标会 `AttackMoveArmy` 全体主攻，重新阵型和朝向。
- `AttackMoveArmy`（约 2243-2255）会收集全队并 `w.CommandAttackMove`；`ReinforceFront`（2286-2337）也会调用 `CommandAttackMove` 增援；二者与 25s 轮换、玩家 AllAttack 可交叉覆盖。
- 另一个问题：`FocusFireTick`（约 2447-2510）每隔 4s 用 `_focusTimer` 重选 `PickFocusTarget`；若目标 id 变化，则对全部远程 `CommandAttack(_armyIds, newId)`。它只检查 `_focusTargetId` 是否同 id，没有迟滞；左右敌方单位交替成为最高分/可见时会每 4s 翻面。
- 多对手（6v6v6）时 `PrimaryFoe`（约 3857-3872）总按槽位顺序找第一个 `IsFoe`，并不按实际威胁/左右侧选择；`PickAttackTarget` 扫描所有敌方建筑，能选到任意一侧的敌方，最终导致左→右目标跳动。

修复建议：
1. `PickAttackTarget` 加目标锁定/迟滞：保存 `_raidTargetId` 和 `_raidLockUntil`；旧目标还活着、可见、没过期时，新目标分数需超过旧目标一定倍率（如 1.25x）且 `w.Time >= lockUntil` 才切换；新目标锁定至少 8~12s。
2. `_pushElapsed > 25` 不应无条件 `AttackMoveArmy`；只有目标变化/丢失/前沿崩了才重下，或者给同一目标只 `ReinforceFront`。
3. `FocusFireTick` 同样加目标保持期（例如至少 6~8s）、目标失效才变；避免 4s 轮询+多敌并存时左右切换。可把 `PickFocusTarget` 的半径/威胁评分加距离衰减和当前目标 bonus。

### D. 目标丢失/失效时的 `UpdateAttacking` 回退改变朝向

- `UpdateAttacking`（3343-3444）如果 `TargetId` 指向的实体死亡/丢失，立刻 `u.TargetId=-1`，若无 `AttackMove` 变 Idle；有 `AttackMove` 变回 Moving 并 `GoalX/Z=ResumeX/Z`。
- 目标死亡很频繁时，每个 tick 都可能在“面向原目标”和“转回 Resume/下一个敌人”之间摆动；尤其箭塔/单位死亡瞬间，周围所有单位几乎同 tick 换目标，随后 `UpdateMoving` 的 `NearestEnemy` 再选新目标。
- `Retaliate` 只在 `State == Attacking` 直接 return；当单位在 `Moving` 且 `AttackMove` 真、`TargetId>=0` 才有旁击防线；如果 `State=Idle`（到槽位后）且 `u.AttackMove` 仍 true，`UpdateIdle` 每 0.6s 可能用 `NearestEnemy` 选新目标（`RetargetTimer=0.6f`，约 3283-3299），并切换 `TargetId`，这也会让朝向来回。
- `UpdateIdle` 自动索敌与 `AttackMove` 的目标生命周期没显式合并：一个单位到达 `Goal` 转 Idle 后 `AttackMove` 仍 true，但目标被换/丢后可能再次 Idle；玩家再点 AllAttack 会重新 `TargetId=-1`。

### E. 移动中 `FaceX/FaceZ` 由每一步位移直接写入（没有稳定朝向迟滞）

- `StepTowards` 末尾（约 3889-3900）：`u.FaceX = mvx/mlen; u.FaceZ = mvz/mlen`，只要每 tick 的位移方向变化就改朝向。
- 阵型槽位、流场/A* 路径、单位分离（`Separate`）、侧移（`StuckTries` 侧移、`TryTrafficSideStep`）、Kiting（远程单位 `KiteSide` 交替）都会让同一单位每 tick 位移方向不同；渲染 `HdUnits.FaceRotation` 用 720°/s 平滑（HdUnits.cs 833-846），VAT 用 `HdVatRenderer.cs 507` 同样调用；高频反向目标会超过 720°/s，视觉上仍是来回闪。
- 另外 `HdUnits.FaceRotation` 初始/第一帧和 `PrevX/PrevZ` 为零时可能用 `X-PrevX`；如果 `PrevX/PrevZ` 更新晚于渲染（见 `World.Tick` 开头 2721-2723），会产生一次大角度跳变，但不一定每帧。需要专门检查渲染时序。
- 建议：模拟层给 `Unit` 加稳定的 `DesiredFaceX/Z` 与角度变化限制/死区（如目标角度差 <15° 不更新 Face，或优先朝向攻击目标，其次移动方向）；渲染层可维持 720°/s 但若 `Face` 每 tick 抖动则需要 sim 层迟滞；不要把 Kiting 的侧向交替直接变成朝向往返（`KiteSide` 改变时应保持面向原目标）。

### F. 其他“命令重下”源（容易漏）

- `SimpleAi.Harass`（约 2048-2169）：骚扰队每 35 秒撤回且 `CommandMove` 回主城；重置状态可能影响主攻队与骚扰队交叉成员。
- `PullWoundedHome`（2172-2205）：残血单位 `CommandMove` 回家，反复扣血/治疗时目标切换。
- `ReinforceFront`（2286-2337）：每次增援重置 `_armyIds`，并 `CommandAttackMove`；若每 0.5s 决策拍满足条件会反复重下到前线，导致已有单位目标/路径重置。
- `SimpleAi.Defense.cs`：`Defend` 中 `CommandMove` 回城/防守 (`~150`)、`CommandAttack` 最近入侵者 (`~146`)；2v2/3v3 的队友支援 `CommandMove` 每 5 秒一轮；`_defendOrdered`/`_farmersHiding` 若漏记会导致重复 `CommandMove`。
- `SimpleAi` 的 `CommandAttackMove` 直接调用 `World.CommandAttackMove` -> `IssueGroupMove`，没有“同目标同队伍命令时间窗”限流；`FocusFireTick` 每 4s `CommandAttack`；`Military` 每 25s `AttackMoveArmy`；玩家 AllAttack 每次点击也走 `IssueGroupMove`。多个来源可在短时间内交错。
- `World.CommandAllAttack` 记录的是 `AllAttack`，而 `IssueGroupMove` 内部不记录；回放播放时只重放玩家指令，AI 重复命令不会进录像，但运行时仍会真实改层。
- 在 3v3/6v6v6 中，AI 的 `PrimaryFoe` 是固定槽位而非按战线方向；多敌方混在一起时会从 `PickAttackTarget` 选到不同敌侧建筑。

### G. 渲染/界面侧（别只查 Sim）

- `HdUnits.FaceRotation`（`Assets/Scripts/Game/HdUnits.cs:836-846`）和 `HdVatRenderer`（`Assets/Scripts/Game/HdVatRenderer.cs:449-450, 507`）都读 `u.FaceX/FaceZ`，按 `Quaternion.RotateTowards` 720°/s 平滑。若 Sim 每 0.5s 翻转 180°，渲染会跟着左右摆动。
- `HdVatRenderer` 新建 VatUnit 时用 `FaceX/FaceZ` 初始化 `Rot`，如果 Face 从未移动的单位是默认（0,0），可能直接用 fallback/identity；需要确认新建时无跳变。
- 如果 `HdUnits` 与 `HdVatRenderer` 两套渲染同时运行/切换（近景/远景 LOD），同一单位可能由不同插值器各自追踪 `Face`，切换时出现视觉闪动。检查 `HdLod.Near` 切换边界和 `Live` 状态保留。
- 高亮/选中描边不负责朝向，不必查。

## 4. 推荐修复顺序与设计（给新会话）

### 第一步：先写 replay flipping 探针，不要凭感觉改

- 统计：每个单位 `Face` 角度每 tick 变化 >90° 的次数、`TargetId` 变化次数、`Goal`/`Resume` 变化次数；按玩家 AllAttack 后 30s 窗口和全局限统计。
- 至少保存结果作为修复前后对比。目标不是“看起来少一点”，而是明确减少急转次数/来回次数。

### 第二步：稳定命令层（最可能的主因）

1. `IssueGroupMove`：
   - 同目标/同攻击移动的重复整军命令：如果队伍中单位已经在 `Moving && AttackMove` 或 `Attacking` 且旧的目标点与新目标点距离在阈值内（例如 <目标点 8~12m 或同一城堡），**保留其当前路径/目标**，只给未下令/落伍/新兵分配槽位；
   - 不要每一次 AllAttack 都因 `BuildSlots` 的微小变化（sqrt(n) 行列/横向排序）而把所有 `TargetId` 置 -1；
   - 可为“同一批单位+同一目标点”维护 `Resume` 的稳定槽位，或在 `IssueGroupMove` 检查每个单位当前 `Resume` 与目标中心而不是新 slot（旧保护只检查 slot 精确相等，太脆）；
   - 必须保留 `AttackMoveDedupCheck` 和 `AllAttackCheck` 的现状 PASS。

2. `CommandAttack` / `FocusFireTick`：
   - 同一目标的命令保持；不同目标切换需与当前 `TargetId` 的剩余 HP/威胁比较，避免每 4s 轮换。
   - `FocusFireTick` 加目标保持时间 `focusLockUntil` 或“已目标仍在 20m 且可见则保持”。

3. `PickAttackTarget`：
   - 目标锁定/迟滞、多敌侧避免 25s 随机换目标；
   - 不要每 25s 无脑 `AttackMoveArmy` 全体；如果目标没变只增援新人；
   - `PrimaryFoe` 在多敌局应基于实际战况/最近敌方，而不是固定第一个槽位（如果保持固定，就叫明确 strategic direction，不要混入左右选择）。

### 第三步：稳定攻击目标生命周期

- `UpdateIdle` 自动索敌、`UpdateMoving` AttackMove 索敌、`Retaliate` 反应、`UpdateAttacking` 目标丢失回退，四者共用一套“目标锁定”规则：已有目标且仍在 `AggroRange/目标范围`内时不要换；目标死亡才换。
- `UpdateAttacking` 目标丢失回 `Moving` 时，如果原 `Resume` 离当前位置很远，给它短时间（如 0.5~1s）沿当前面向/最近敌重新选，而不是瞬间反方向；或者保留 `LastFace` 直到新目标选定。
- `Unit.FaceX/FaceZ` 增加朝向更新迟滞：角度差小于例如 12~15° 不更新；当 `TargetId>=0` 时优先目标方向（不再把它和移动方向每一 tick 混用）；Kiting 的 `KiteSide` 交替只改移动路径，不改 Face 朝向原目标。
- 渲染侧如果 Sim 已稳定，`FaceRotation` 的 720°/s 不变；若需要更慢可做成 `MaxTurnRate` 常量，但优先修 Sim。

### 第四步：补回归

- 新 SimBench 模式（如 `facingflicker`）：
  - 2v2/3v3 左右两个敌主城：AI 连续 120s 内 `RaidTargetId` 切换次数 ≤ N（例如 ≤2），单位 Face 急转次数低于基线；
  - 玩家组合：一次或多次 `CommandAllAttack` 同目标，检查已 Attacking 单位不被 `TargetId=-1`、不重置 `Goal/Resume/Path`；Moving 单位目标/方向稳定；
  - 验证 `AttackMoveDedupCheck`、`FacingCheck`、`AllAttackCheck`、`attackmove`、`facing`、`crowd`、`bigmove 10000 120` 全部 PASS；
  - 回放 replay 驱动的探针在 `20261223-160404` 的 42100-44650 区间输出“修复前/后”的翻面计数。

## 5. 已知不代表根因的事实

- `SimBench facing` 目前只验证对砍/采集点积 >0.99，不能证明“无闪烁”。
- `SimBench attackmove` 检查“重复 attack-move 不打断已经攻击的单位”，但它使用单个单位/单个目标，不覆盖全军重排/多槽位/多敌侧。
- `World.Retaliate` 已有“AttackMove 且已有目标不改目标”保护；仍有其他路径（`CommandAttack`、`FocusFireTick`、`AttackMoveArmy`、玩家再次 AllAttack、单位到达 Idle 后的 `UpdateIdle` 重索敌）会改 `TargetId`。
- 历史交接文档内多处写“facing PASS”是指在当时小探针下通过；并不等价于大规模回放的朝向稳定。
- 目前没有代码路径能证明“两侧敌人在同一 tick 同时成为最近目标”本身会直接改目标；需要用 replay 探针找实际触发源。
- 当前基线没有经过本轮的“朝向翻转次数”数字，本文的优先级是静态代码审查结论，不是已测根因。

## 6. 给新会话的起手动作

1. 读本文件 + `docs/交接-AI攻击与朝向.md`；
2. 读 `Tools/SimBench/Program.cs` 的 `FacingCheck`/`AttackMoveDedupCheck`/`AllAttackCheck`/`ReplayStuckCheck`；
3. 在 `SimBench` 增加只读 replay-facing 统计并跑 `20261223-160404-3v3-win.icr`（先确认用户是否还在该版本/该回放），记录修复前基线；
4. 按“命令重下/槽位重排 → 目标迟滞 → AttackMove 到城判定 → UpdateIdle 目标锁定 → Face 迟滞”的顺序做小步修复，每步跑核心 36 项 + `attackmove`/`facing`/`facingflicker`/`replay`；
5. 最后再考虑渲染平滑或 `HdVatRenderer` 行为；不要只调 `720°/s` 掩盖 Sim 层主因。

## 7. 执行记录（2026-12-24 补记）

- 已加只读探针 `SimBench facingflicker <replay> [fromSec] [toSec]`（`Tools/SimBench/Program.cs` 中 `FacingFlickerCheck`）。
- 已跑最新回放 `20261223-160404-3v3-win.icr` 的早段基线：
  - 1–2s：Face>45° 172 次、>90° 57 次、TargetId 变化 28、State 变化 28
  - 30–40s：Face>45° 4416、>90° 914、TargetId 86、Goal 4、State 278
  - 60–70s：Face>45° 4893、>90° 1014、TargetId 16、Goal 173、State 256
- 尝试加入 `IssueGroupMove` 重复 attack-move 保留目标/路径、`CommandAttackMove` 防重排、`PickAttackTarget` 目标锁定；这些改动在并发分支后续覆盖/回滚中已不在当前工作区（搜索 `samePoint`、`allAttacking`、`IsRepeatGroupAttack`、`_raidLockUntil` 为空），**不要凭本文假定它们仍在**。
- 期间一度出现 `expand` / `opening` / `grow` 测试波动，说明“全员跳过重令”会连带影响 AI 经济/开局；后续修复必须逐项跑核心 36 项 + `attackmove` / `facing` / `allattack` / `expand` / `opening` / `grow`，先隔离影响再保留。
- 当前构建仍是 **0.9.0.233**（`Build/SHA256SUMS.txt`），本轮没有新构建，未推 GitHub；本文件仍是待完成状态的交接。

## 8. 避免多个会话覆盖同一批文件（重要）

这次事故的直接原因：两个会话同时编辑同一个工程根下的 `Assets/Scripts/Sim/World/World.cs`、`Assets/Scripts/Sim/Ai/SimpleAi.cs`、`Tools/SimBench/Program.cs`，后写的工具整文件覆盖冲掉了前一位的改动；备份 `temp/World.pathfix.bak`、`temp/Program.pathfix.bak` 只能说明发生过替换，不能替代并发控制。

**规则：同一个工程根同一时间只允许一个会话改源码。** 最稳妥做法是给分支建独立工程副本，在副本里改、跑、打包，验证后再由单一“合并者”把最终 diff 抄回主工程。不要两个会话都对着同一个 `D:\unity\UnityProjects\IronCrown` 改。

### 8.1 分支开工前

1. 确认是否已有会话在改相同文件：看 `Get-Process SimBench,Tuanjie`、最近修改时间，以及 `temp/*.bak`、`temp/*-lead`；不能只看聊天记忆。
2. 在 `temp/` 下建独立副本（例：`temp/face-branch/`），只复制需要的 `Assets/Scripts/Sim`、`Tools/SimBench`、必要的 `.meta`，并让该副本的 `SimBench.csproj` 只指向副本内源码。**不要直接把根 `temp/` 当工作区**（路径可能被另一会话再次使用）。
3. 分支的**所有编辑、构建、测试**都在副本内进行；根工程只作为最后的合并目标。分支运行测试不要在同一根目录下写 `bin/obj`。
4. 如果必须改根工程（例如要开引擎编译），先确认另一会话已停止（文件时间稳定 ≥2 分钟、无 SimBench/Tuanjie 进程），并在文档里登记“当前占用者/文件/开始时间”。

### 8.2 编辑与合并约定

- 每次改之前先读回目标文件；改完立即读回关键行；不要整文件重写（`write` 整文件重写最容易抹掉别人的并行改动）。
- 只改自己的函数/块，别碰相邻不相关代码；保留已有注释、诊断字段和其他会话留下的逻辑。
- 如果看到文件在几分钟内被修改过，先停手、在文档/消息里说明，等对方结束或改为处理副本；不要用“再改一次”去覆盖。
- 合并时由单人串行执行：先对副本跑测试并生成摘要，再把副本 diff 手工合入根工程；每合一个文件就跑一次快回归。没有任何 `git` 仓库时，不要依赖“冲突提示”。
- 备份文件放 `temp/` 并带分支后缀；不要把别人的 `*.bak` 当成当前源码，也不要把两个分支的备份互相覆盖。

### 8.3 本次之后的具体做法（建议）

- 主工程只在**全局 UI / 版本打包**的单一会话里维护；朝向分支、路径卡住分支各自在 `temp/face-branch`、`temp/pathstuck-branch` 里工作。
- 朝向分支的合并顺序：先仅合 `SimBench facingflicker`（只读探针），再逐项合 World/AI 修复；每项都跑：
  `default, attackmove, facing, allattack, expand, opening, grow, teams, replay`。
- 如果 `opening`/`expand`/`grow` 任一波动，先回滚该单项，查清与既有 AI/路径改动的因果，不要靠放宽测试阈值通过。
- 合并后由唯一“构建会话”统一执行 `Tools\Build.ps1`，跑 UI/Startup/Render + 核心 SimBench，并同步 `README.md`、`docs\交接-新会话必读.md`、`CHANGELOG.md` 与本文件。
- 每轮结束列清楚：哪些改动在副本、哪些已合入根工程、当前版本号；避免出现“文档说修了、根工程其实没改”的假完成。
