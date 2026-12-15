# 0 A.D. 骑兵接入方案（2026-12-14，本轮只写方案，不动手）

> 为什么单独一轮：0 A.D. 的骑兵**不是"人 + 马两个 dae 拼一下"**。
> 马是四足骨架（`quadraped`），骑手的身体挂在马的一根骨骼上，两者各有一套动画。
> 硬拼的结果是"人悬在马旁边、马腿不动"，所以本轮不硬凑。

## 1. 现成的步兵管线能复用什么

| 已有 | 说明 |
|---|---|
| `Tools\0AD\fetch_unit.ps1` | 按 actor XML 递归抓 body + prop + mesh；骑兵要多抓**马的 actor** 和**骑手 actor** |
| `Tools\Blender\make_0ad_unit.py` | 身体 + 道具按骨骼顶点组做刚体绑定；骑兵的"人"可以直接复用，马要单独处理 |
| `Assets\Art\Units0AD\*.fbx` | 长枪兵 / 农民 / 弓兵 / 剑兵四个，都是同一个 biped 骨架，动画可共用 |

## 2. 0 A.D. 骑兵的结构（从仓库 actor 看出来的）

```
cavalry_spearman_b_m.xml            ← 单位 actor
  ├─ <mesh> 马的身体（quadraped 骨架）
  ├─ <prop actor="props/units/.../rider_...xml" attachpoint="rider"/>   ← 骑手
  └─ <variant file="quadraped/...xml"> / <variant file="biped/...xml">  ← 两套动画
```

关键点：
- 骑手的身体用**步兵那套 biped 骨架**，但它的根不在脚下，而在马的 `rider` 骨骼上；
- 马的动画在 `art/animation/quadraped/`（walk / run / idle / death）；
- 骑手自己的动画只动上身（`art/animation/biped/attack_*` 的一部分）。

## 3. 落地步骤（下一轮照做）

1. **抓资产**（token 走 API，raw 会超时）：
   ```
   powershell -File Tools\0AD\fetch_unit.ps1 -Unit cavalry `
       -Actor units/athenians/cavalry_spearman_b_m.xml -Token $env:GH_TOKEN
   ```
   需要额外确认：马的 mesh 路径、骑手 actor 路径、四足动画 dae 的文件名。
2. **在 Blender 里拼**（扩 `make_0ad_unit.py`，加 `rider` 模式）：
   - 导入马（四足骨架），量身高，缩放到 **1.8 m 肩高**；
   - 导入骑手身体（biped），把它的根骨骼对到马的 `rider` 骨上（沿用现在"顶点组 + 刚体绑定"的做法，
     只是绑到马骨头上）；
   - 两套骨架一起导出（Unity 里会变成两个 Animator，或者一个带双根的组合模型）。
3. **Unity 侧**：
   - `ZeroAdUnitBuilder` 加 `cavalry` 变体；
   - `HdUnits` 的骑兵槽位换成 0 A.D. 版本（现在还是 KayKit 的 knight 放大 1.08）。
4. **验收**：`HdUnitCheck` 加一条"骑兵：连人带马总高 ≤ 2.6 m"，`HdUnitCheck` 现在只量人高。

## 4. 风险

- 马的骨架名和骑手骨架名不同，Unity 的 Generic Rig 会把它们当两个 Avatar，Animator 要挂两套；
- 四足动画和骑手动作为分开的两套剪辑，需要**同步播放**（同一 Animator 层或两个 Animator 同帧驱动）；
- 如果 0 A.D. 的骑手 actor 只包含上身，可能还要单独处理"腿被马挡住"的穿透。

## 5. 备选（如果上面成本过高）

用现在这套 biped 资产，把骑兵做成"**骑手站在地上** + 程序生成的马模型"，
代价是马上的人没有骑乘姿势（腿是站姿）。这属于"瞎搞"，只有在预算不够时才考虑，
并且必须在设置里标成「骑兵（简化）」让玩家知道。
