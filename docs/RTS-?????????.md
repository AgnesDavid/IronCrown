# RTS 镜头与地图设计调研（2026-12-11）

> 这份文件是 2026-12-11 那一轮"视角可调 + 地图重做"的调研底稿。两个问题分别调研：
> **镜头怎么调**、**地图怎么设计**。每条结论后面附出处，落地时选的是哪几个值也标了出来。
> 不是论文，是"下次改之前先看这里，别重新搜一遍"。

---

## 一、镜头：主流 RTS 都在用什么

| 游戏 | 键盘平移 | 边缘平移 | 中键拖拽 | 右键拖拽 | 滚轮缩放 | 缩放锚点 | 旋转 | 俯仰 |
|---|---|---|---|---|---|---|---|---|
| StarCraft II | 方向键 | 有（只有速度滑杆） | 有 | 无（右键=命令） | 对局内固定 | — | 无 | 固定 |
| AoE2 DE | 方向键 | 有，**不能单独关** | 可选 | 仅未选中单位时 | 有 | 屏幕中心 | 无 | 固定 |
| AoE4 | 方向键 / Alt+WASD | 有（可关） | 有 | 无 | 有 | 中心 | Alt+鼠标 / `[` `]` 45° | 基本固定 |
| Company of Heroes 2/3 | 方向键 | 有 | 有 | 无 | 有 | 中心 | Alt+鼠标（连续） | 可调，Backspace 复位 |
| C&C: 红色警戒 3 | 方向键 / 边缘 | 有 | **中键=旋转** | 右键快速卷屏 | 小键盘/滚轮 | 中心 | 小键盘 4/6 | 固定 |
| Northgard | WASD | 有 | — | — | 有 | 中心 | **无（固定等距）** | 固定 |
| They Are Billions | WASD | 有 | 有 | — | 有 | 中心 | **无**（官方明确拒绝） | 固定 |
| 0 A.D. | WASD | 有（触发带 3 px） | 有 | — | 有 | 中心 | `Q`/`E`、Shift+滚轮 | `Ctrl+↑↓` 28°~60° |

**共识**：键盘 + 边缘 + 滚轮是基本三件套；中键拖拽在竞技 RTS 里几乎都有；右键拖拽很少（右键要留给命令）。
旋转是"派系问题"：Blizzard 系和 AoE2 完全不转，CoH/0 A.D. 转，Northgard/TAB 明确不做。
俯仰调整极少见。

### 本项目采用的参数（`CameraRig.cs`）

| 参数 | 值 | 依据 |
|---|---|---|
| 俯角 | 58°（可调 40°~66°） | 0 A.D. 28~60 / 默认 35；现代 3D RTS 45~60 |
| 旋转 | Q/E 45°，0.14 秒指数缓动 | AoE4 用 45° 吸附；0 A.D. 用 Q/E |
| 缩放步长 | ×0.88 一格（乘性） | 0 A.D. 约 5 格走完全程偏快；乘性在远近两端手感一致 |
| 缩放锚点 | **光标**（算不出地面点时退回中心） | SupCom 式；RTS 里玩家想看的往往是光标指的那块 |
| 平移速度 | 0.9 屏高/秒，Shift ×2，按 `zoom/defaultZoom` 缩放 | 0 A.D. `scroll.speed=120`；按缩放调速度但别严格线性 |
| 输入抑制 | 输入框有焦点 / 面板开着时不响应 | TAB 与 Paradox 都在这上面出过 bug |

### 三个容易写错的点

1. **旋转后平移方向必须跟着 yaw 转**，否则"按 W 往左上走"。中键拖拽同理。
2. **缩放到光标**：先把光标下的地面点 P 算出来，再令 `F' = P + (z'/z)(F − P)`。
   顺序反了（先 clamp 再缩放）会在贴边时抖动。
3. **平滑用 `1 − exp(−dt/τ)`**，不要用固定系数的 `lerp` —— 144 Hz 下会快一倍多。

### 边缘平移（这次没做，记下来备用）

- 触发带：0 A.D. 只有 3 px，UE5 教程用视口 2%，Godot 教程用 50 px → 建议 2% 视口高、clamp 在 16~48 px；
- **必须能单独关**（AoE2 DE 只能把 Scroll Speed 调 0，结果键盘一起失灵）；
- 多屏/窗口化下很容易误触（SC2、Beyond All Reason 都有 issue）→ 只在前台有焦点时启用。

来源：Blizzard 官方控制表、[0 A.D. default.cfg](https://raw.githubusercontent.com/0ad/0ad/master/binaries/data/config/default.cfg)、
[AoE4 热键表](https://news.xbox.com/en-us/2021/10/22/age-of-empires-iv-hotkeys-revealed)、
[CoH2 手册](https://www.feralinteractive.com/en/manual/companyofheroes2/latest/linux)、
[RA3 控制表](https://strategywiki.org/wiki/Command_%26_Conquer:_Red_Alert_3/Controls)、
[SupCom 控制说明](https://supcom.fandom.com/wiki/Controls,_brief_description)、
[UE5 边缘滚动](https://rambod.net/tutorial/ue5-rts-camera-edge-scrolling)。

---

## 二、地图：竞技 RTS 的设计原则

### 基准数值（对齐用）

| 指标 | SC2 1v1 | Brood War | AoE2 1v1 | 我们 96×96 |
|---|---|---|---|---|
| 每玩家面积 | ≈9,000 格 | ≈8,000 | ≈7,200 | 4,608 |
| 接敌时间（rush distance） | 33~38 秒 | — | — | 改后 ≈33 秒 |
| 主矿 : 自然 : 三矿 | 1 : 1 : 1（等量不等风险） | 1 : 0.75 : 0.7 | — | ≈1 : 0.83 : 0.67 |

### 七条能直接用的规则

1. **对称是最省事的公平解**：1v1 用 180° 点对称 `(x,y) → (n-1-x, n-1-y)`；团队图用跨中线镜像 + 阵营互换。
2. **接敌时间用秒定义，不用格数**：33~38 秒是竞技图的标准区间；低于 25 秒就是快攻图。
3. **资源递减**：主矿紧贴主城，自然分矿 0.7~0.83，三矿 0.6~0.7，越远越少、越危险。
4. **争夺型分矿**：价值 ≈1.5~2 倍安全分矿，但必须**离双方等距**，且**不能被先到者永久封死**。
5. **隘口宽 3~6 格**：<3 会卡兵，>6 不算隘口。一张图主要隘口 4~8 个，超过就变龟缩图。
6. **每个隘口要有泄压阀**（更长的侧翼、可破坏的岩石/树林、渡口），否则双方各守一个口谁都不进攻。
7. **中央必须有意义**：中央放"高价值但暴露"的目标，或者让中央成为"最快但最暴露"的路线。

### 程序化生成（这次没做，留给"随机地图"那一档）

- 生成 1/2 或 1/4 再镜像；**所有影响玩法的东西必须在镜像之前落位**；
- 连通性用 BFS 校验：必须覆盖所有资源簇的采集邻接格、覆盖 ≥98% 可通行格；
- 抖动必须成对施加（镜像前抖动，或对对称对施加同样的偏移）；
- 噪声要先量化成整数高度层，再显式放坡，不要用 `height > 0.5` 直接决定可通行（边界会碎成一格宽台阶）。

来源：[PSMAGE（SC2 平衡地图生成）](https://www.starcraftai.com/files/PSMAGE_Balanced_Map_Generation_Starcraft.pdf)、
[Map Design for PvP](https://gamedesign.gg/articles/map-design-for-pvp)、
[SC2 Ladder Maps](https://liquipedia.net/starcraft2/Maps/Ladder_Maps/Legacy_of_the_Void)、
[Liquipedia: Choke Point](https://liquipedia.net/starcraft2/Choke_Point)、
[AoE2 Arabia 随机地图脚本](https://twharris.dev/2021/05/02/aoe2-random-map-scripting-part-2-arabia/)、
[Red Blob Games: Noisy Edges](https://www.redblobgames.com/maps/noisy-edges)。

---

## 三、这一轮实际改了什么

见 `README.md` 第十三轮第六、七节。摘要：

- 主城 `n/4` → `n/5`（接敌 33 秒）；
- 峡口会战的缺口 11 格 → 5 格 + 一条侧面远道；
- 环形要塞城门 8.8 格 → 5 格；双河渡口 9 格 → 5 格；
- 开阔平原中央加岩丘 + 两块林地；
- 每张图（中央金矿除外）加一圈中央争夺点（180° 镜像、离双方等距）。