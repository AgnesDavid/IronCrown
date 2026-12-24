# 开源 RTS AI 可借鉴点（2026-12-22）

目标：记录对本项目 AI 有参考价值的公开实现，作为后续 A–H 优化的依据，不直接照搬代码。

## 0 A.D. / Petra

- 官方 AI 目录：`0ad/0ad` 的 `binaries/data/mods/public/simulation/ai/petra/`
  - https://github.com/0ad/0ad/tree/master/binaries/data/mods/public/simulation/ai/petra
- 结构参考：`attackManager.js`、`attackPlan.js`、`baseManager.js`、`basesManager.js`、`defenseArmy.js`、`diplomacyManager.js`、`queueManager.js` 等。
- 可借鉴：
  1. AI 按经济、队列、基地、攻击、防守、外交拆分模块，而不是单一流程。
  2. 战斗目标评分不是只看最近/最便宜：反制目标、支援/危险单位、距离惩罚、已分配攻击者上限（反堆叠），并从高分候选中选目标。
  3. 攻击是计划/管理器，不只是“攒够兵冲主城”；可有多个目标、阶段、增援和撤退。
  4. 基地/扩张是长期管理（base managers），不只在家矿快空时才开分矿。
  5. 防守军队与主力分开，有独立的防守分配和集结。
  6. 战略层需要判断对手是快攻/爆经济/龟缩，以及敌方军队方向。
- 注意：Petra 很强、工程完整，但脚本化、反应式；其战略深度仍可继续改进（例如社区 Strategos/Arch-AI 尝试增加战略层）。不能把“用了 Petra 思路”等同于“无限智能”；IronCrown 必须用自己的 SimBench 验证。

## OpenRA

- 源码：https://github.com/OpenRA/OpenRA
- AI 通常作为 player 上的 trait；不同 bot 有经济、生产、攻击、单位组合和侦察逻辑。
- 可借鉴：
  - 用行为/ trait 组合，而不是把所有逻辑写死在一个 Step 里；
  - 经济、生产、攻击、单位组合、侦察、防御分别管理；
  - 有明确的难度/性格差异（虽然官方 bot 行为仍有限）。
- 相关讨论：https://github.com/OpenRA/OpenRA/issues/14693

## Spring RTS / 其他研究项目

- Spring RTS AI 开发文档：https://springrts.com/wiki/AI:Development
- 部分开源策略 AI 研究平台（如 DeepRTS/microRTS-Py）适合参考环境建模和评测接口，但和 IronCrown 的 RTS 具体规则不同，优先用于测试思想而非直接移植逻辑。

## 对 IronCrown 的落地优先级（A–H）

- A 已完成：SimpleAi partial class 拆分为 Economy/Production/Military/Defense/Scouting。
- B 已有：按侦察建筑记忆判断敌方快攻/龟缩，切换开局表（注意只用新鲜侦察记忆，不扫描全图）。
- C 继续：侦察记忆扩展（建筑数量/类型、主力位置、经济节点、长时间未侦察主动派骑兵）。
- D 继续：主攻队/骚扰队/守家队；前线血量决定增援；2v2/3v3 分敌规划。
- E 继续：近战/远程分层、目标评分与反堆叠、塔覆盖条件分支、不利战局有序撤离。
- F 继续：资源过剩追加兵营/农场/瞭望塔、动态采金/采木、提前补兵营、劣势切换保命经济/全力出兵。
- G 继续：瞭望塔固定哨、关键路口/矿区/分矿防御、敌方瞭望塔/农场/仓库收益评分、主动开分矿。
- H 收尾：AI 相关 backlog（全局 UI 设计系统、2v2/3v3 last-known/队友情报等另列）、完整回归、文档、构建。

## 结论

Petra/OpenRA 值得借鉴的是“模块化 + 评分 + 反堆叠 + 多计划 + 独立防守/基地管理”的架构，不是照搬某个数值。0 A.D. 的 Petra 足够强，可作为工程参考；但要继续提升 IronCrown，必须通过自己的 SimBench、tourney、micro、team match 等回归验证。