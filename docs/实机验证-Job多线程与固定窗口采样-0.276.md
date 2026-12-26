# 实机验证：固定墙钟窗口采样 + 高清兵 VAT Job 多线程（0.9.0.276）

日期：2026-12-26  
构建：**0.9.0.276**（本地，未推 GitHub；最新发布仍是 0.9.0.257）

## 先看结论

- **测量工具已重做，运行态在真实 Player 中实际跑通**：`[Measure]` 改用 `Time.realtimeSinceStartupAsDouble` 的固定墙钟窗口，记录实际 UTC 时间戳、帧数、avg/p50/p95/p99/min/max、暂停/运行状态、模拟速率、画质/窗口状态；外部 runner 另写 CSV 记录前台窗口、最小化、遮挡比例、系统 CPU、游戏 CPU、游戏 GPU 利用率和内存，并带 20 秒无 CPU/GPU 进展的启动挂死看门狗。
- **VAT 渲染的 Job 多线程首块已实现并实际跑在 worker 线程上**：高清兵 VAT 的每帧状态机/矩阵/动画行计算改为 5 个兵种各自的 `IJobParallelFor`，Main Thread 只做筛选、输入数据准备、Job 完成后的绘制和尸体。成功实测里 `jobWorkers=16`、`vatThreads=3–7`、`vatSerial=0`，且 `JobFrames` 的窗口增量与采样帧数一致（见下）。**模拟、AI、寻路仍是单线程**，没有把这部分说成 Job 化。
- **本轮没有完成“暂停态标签固定窗口”与全部多回放 A/B**。0.276 的批量中 `R2` 的 Job-on 和随后标签测试两次卡在 Player 启动 `kGfxCmd_SyncAsyncResourceUpload 10245`（应用日志之前无 CPU/GPU 进展），停止 GUI 测试。晚些时候 GPU 空闲（nvidia-smi 0%/0MiB、无进程）后重试一次，`R2 Job-on` 成功跑完并产出固定窗口；但紧接着的 `R2 Job-off` 下一次启动又在同一点挂死，看门狗自动停止、批处理立即退出。**清理进程后空闲并不能稳定恢复自动测试。** 之后 17:00 有一次从 Explorer 直接启动的前台实例成功进入游戏（无测试参数），说明机器并非必须重启才能正常打开游戏；但我的 runner 连续启动仍不可靠，若要完成整套自动化测试，重启或改用更安全的启动节奏/方式仍是必要的下一步。
- **不宣称 Job 或 worker 数带来性能收益**：运行态 A/B 的宿主 CPU/GPU 活动差异很大，且发现引擎 `Time.deltaTime` 与墙钟严重不一致（见 3.2），这轮样本不能把帧时间差异归因于 Job。已成立的是：worker 线程确实执行了 VAT Job，采样工具确实记录了墙钟帧时间和外部条件；性能归因仍未成立。

## 1. 采样工具

### 1.1 游戏内 `[Measure]`

`BattleBootstrap.MeasureWindow`（`-measuresec` / `-measurewindows` / `-labelrounds`）：

```text
[Measure] tag=ReplayPerf_run state=running mode=关闭 win=0
  start=2026-12-26T08:21:07.3059961Z end=2026-12-26T08:21:12.3143887Z
  realMs=5007.807 wantS=5 frames=496 avg=10.096 p50=8.534 p95=20.446 p99=47.556
  min=4.158 max=54.784 simT=32.35 units=1609 buildings=3851 labels=0
  focusedGame=True background=True fullscreen=False
  vatJobs=7770 vatSerial=0 vatEligible=255 vatThreads=3 fpsAvg=99
  screen=1920x1080 vSync=1 targetFps=120 jobWorkers=16
  simDelta=2.05 simRate=0.41 dtAvg=4.163 unscaledAvg=4.163 timeScale=1
```

- 帧间隔是相邻两次 `Update`/协程恢复之间的真实墙钟差，不是 `1/Time.smoothDeltaTime`；每窗记录起止 UTC、实际墙钟毫秒、`wantS` 目标窗长、采样帧数、avg/p50/p95/p99/min/max。若窗口内出现一次长停顿，实际窗长会超过目标值，日志保留实际值和长帧。
- 百分位按升序样本取 nearest-rank：p50/p95/p99 分别取第 `ceil(p*N)-1` 个样本。
- `state=paused`（标签测试）与 `state=running`（worker/Job/性能模式测试）分开；标签测试每个模式跑固定窗口并循环两轮（Smart→All→Off→Smart→All→Off）。
- 追加的上下文：`simDelta`/`simRate`（模拟推进倍数）、`dtAvg`/`unscaledAvg`（引擎报告的平均帧间隔）、`timeScale`、`vetJobs/vatSerial/vatEligible/vatThreads`、`jobWorkers`、屏幕/垂直同步/目标帧率。`Application.isFocused` 仍可能不可靠，只作辅助；外部 CSV 才是焦点/遮挡证据。
- 默认 `-measuresec 5 -measurewindows 3 -labelrounds 2`；标签测试可用 `-measuresec/-measurewindows/-labelrounds` 覆盖。`-replayperf`/`-liveperf` 不再等 3 条 `[渲染统计]`，推进到目标后直接跑固定窗口并退出。

### 1.2 外部 runner

`Tools/RealPlayerTestRunner.ps1` 每次测试同时写：

- `Tools/TestResults/<Name>.log`：Player.log 副本；
- `<Name>.external.csv`：每 `-SampleSeconds`（默认 2 秒）一行，列为 `timestamp,elapsedS,gamePid,gameAlive,gameForeground,minimized,visible,occlusionPct,sysCpuPct,gameCpuPct,gpuGameAllPct,gpuGame3DPct,gameWorkingSetMB,threads,foregroundPid,foregroundName`；
- `<Name>.meta.txt`：参数、退出码、焦点恢复/guard 次数、样本数和文件路径。

实现要点：

- 窗口状态用 Win32 `GetForegroundWindow`、`IsIconic`、`IsWindowVisible`、`ClientToScreen` + 5×5 网格 `WindowFromPoint` + `GetWindowThreadProcessId`；`occlusionPct` 是游戏窗口客户区中仍被游戏进程窗口覆盖的采样点比例，最小化/不可见时为 `-1`。
- GPU 用 `System.Diagnostics.PerformanceCounterCategory('GPU Engine')` 的 `Utilization Percentage` 按 `pid_<gamePid>_` 实例求和；单个 Engine 利用率超过 150% 的异常首样本会被丢弃（实测过一次 8.9e13 的首样本毛刺）。
- 系统 CPU 用 `\Processor(_Total)\% Processor Time`；游戏 CPU 用进程 `TotalProcessorTime` 差 / 墙钟 / 逻辑核数。
- 启动后还原用户原前景窗口，并每秒检查/还原被游戏抢走的前景；只清本次 PID。超过 60 秒后若连续 20 秒游戏 CPU <0.2% 且 GPU <1%，判为启动/图形挂死并停止该次测试；进程退出时先给 10 秒自然释放图形设备的时间，再强制结束。
- **结果目录从 `temp\realtests` 移到 `Tools\TestResults`**。原因：Unity/Tuanjie 打开工程做 headless 自检会清空项目的 `temp`（Temp）目录，本轮批量日志因此丢失（见 4.3）。

## 2. 0.276 真实 Player 实测

### 2.1 运行态与 Job 使用证据（R1 回放，t=30s）

回放 `20261226-102641-3v3-win.icr`，命令固定为 `--run-in-background on --perf-profile high --perf-mode off --job-workers N --time-dilation off --visual-scaler off --label-mode off -vatjobthreads on -replay R1 -replayperf 30 -measuresec 5 -measurewindows 3`。每次窗口结束后 1 秒内外部 CSV 仍显示游戏在被其它前台应用完全遮挡（`gameForeground=0`、`minimized=0`、`occlusionPct=0`）时继续渲染。

| 运行 | 到 t=30 等待 | 窗口 p50 / p95 / p99 (ms) | 采样帧 | vatThreads | Job/Serial 计数 | simRate | 外部主机 CPU 平均 / 游戏 GPU 平均 |
|---|---:|---|---:|---|---|---|---|
| Job on，worker 16 | 30.1s | 8.534/8.556/10.769 · 20.446/17.733/59.531 · 47.556/46.721/152.802 | 496/500/257 | 3/7/5 | `vatJobs` 7770→8270→8527，`vatSerial=0` | 0.41/0.42/0.72 | 7.3% / 83.6% |
| Job off，worker 16 | 59.9s | 31.103/28.748/29.311 · 94.601/115.812/110.827 · 299.573/378.239/293.644 | 124/112/123 | 0 | `vatJobs=0`，`vatSerial` 2174→2286→2409 | 0.10/0.14/0.10 | 20.2% / 28.7% |
| Job on，worker 4 | 61.9s | 34.865/48.680/55.086 · 487.579/438.755/428.256 · 596.828/454.826/458.998 | 40/30/27 | 3/3/4 | `vatJobs` 1039→1069→1096，`vatSerial=0` | 0.45/0.49/0.49 | 17.6% / 21.1% |
| R2 Job on，worker 16（挂死恢复后的重试） | 58.1s | 8.499/8.431/8.707 · 19.378/17.935/28.637 · 45.699/43.797/135.251 | 503/520/371 | 3/3/3 | `vatJobs` 7731→8251→8622，`vatSerial=0` | 0.42/0.43/0.47 | 6.1% / 89.9% |

同一批还完成了 Job on worker 8、Job on worker 32、R2 的 Job off（到 t30 分别等 79.9s / 65.0s / 92.2s；主机 CPU 平均 12.2% / 11.9% / 14.8%，游戏 GPU 平均 52.2% / 55.6% / 51.7%）；这三次的逐窗 p50/p95 等终端输出未在丢失前抄进文档，不能据主机均值和等待时间比较。上面的 R2 on 重试与 R1 数据来自不同时间，不能直接相减当 A/B。

**Job 确实在执行的证据**：

- Job on 16 运行里 `jobWorkers=16`、`vatThreads=3/7/5`，`vatSerial=0`；Job 计数窗口增量 `8270-7770=500`、`8527-8270=257` 与采样帧数 **500、257 完全一致**。Job off 对照 `2286-2174=112`、`2409-2286=123` 与帧数 **112、123** 一致。
- worker 4 运行 `jobWorkers=4`、`vatThreads=3/3/4`，Job 计数增量与 30、27 帧一致。线程 ID 是 Job 内部 `Thread.CurrentThread.ManagedThreadId` 写入后由主线程去重统计的，不是只看 JobWorkerCount 配置。
- 五个兵种各一个 `IJobParallelFor`，状态/输出/线程 ID 数组按兵种隔离；Job 调度只发生在通过筛选的存活单位上。`UseJobs` 门槛为通过筛选 ≥64 且 `JobWorkerCount>1`，否则退回主线程顺序路径。

**为什么不能拿上表给 Job 判收益**：

- Job on 16 的主机 CPU 平均 7.3%、GPU 83.6%，Job off 16 是 CPU 20.2%、GPU 28.7%；到目标等待 30.1s vs 59.9s。两组并非同一宿主状态。
- worker 4 的 40/30/27 帧/5s 以及 p99 400–600ms 说明当时还有明显的宿主机/调度停顿；它的帧时间不能和空闲时的 on16 或 off16 比较。
- 本轮全部是**后台且被其它应用遮挡**的条件。外部 CSV 证明游戏还在渲染（GPU 利用率可到 80–95%），但这不是前台/空闲黄金基线。

### 2.2 引擎时钟与 `[渲染统计]` 的问题已直接观测到

在 Job on 16 的两个平稳窗口：

- 墙钟 5.008s / 496 帧 → 实际约 99.0 fps，墙钟帧 avg 10.096ms、p50 8.534ms；
- 同一批帧的 `Time.deltaTime` 平均 **4.163ms**，`Time.unscaledDeltaTime` 也平均 **4.163ms**，`Time.timeScale=1`；
- 同一时间 `simRate=0.41`：模拟时钟 5 秒只推进约 2.05 秒。

所以旧 `[渲染统计]` 通过 `1/Time.smoothDeltaTime` 打出来的 “FPS 240 / 帧 4.16ms” 在这类运行中并不代表真实墙钟帧率；而游戏模拟本身也会因为引擎时间被压低而变慢，即使 `--time-dilation off`。这不是用“宿主 CPU 负载”能解释或掩盖的：本轮新日志逐窗同时记录墙钟、引擎 delta、timeScale 和实际模拟推进，**以后 A/B 以墙钟 p50/p95/p99 和外部条件表为准，不再用 `[渲染统计]` 的 FPS/帧字段**。具体引擎为什么把 delta 压到 4.163ms 未定，不在本轮结论里猜因。

另：窗口内 `Application.isFocused` 多次回报 `True`，而外部 CSV 的前台 PID 与游戏前台标志均为 0、遮挡比例 0%；焦点证据以外部 CSV 为准。

### 2.3 暂停态标签与多回放：没有完成

- 计划中的暂停态标签测试：R1 推进到 180s、`-labelcam 10`，每个标签模式 3 个 5 秒窗口、两轮。它**没有跑到应用启动**（见 4.1），因此本轮没有新的 Smart/All/Off 固定窗口标签数据，也没有给旧标签性能结论背书。
- 计划中的多回放 Job A/B：第一轮批量中 R1 的 on/off 与 worker 4/8/16/32 进程完成，R2 的 off16 完成，R2 的 on16 启动挂死；空闲后的单次重试 R2 on16 成功（写入上表）；紧接着 R2 off16 重试又在启动挂死。R4（`20261225-221443-3v3-win.icr`）未跑。因此“多回放”只完成了 R1 的完整组和 R2 的 Job-on 一个点，不能把 R1 的差异推广到多回放统计。
- 暂停态标签、R2/R4 完整组、balanced 性能模式 live A/B 均未完成。自动化 runner 的下一次启动需先处理 D3D 启动挂死；可以重启机器，或先验证更安全的单次/前台启动节奏（17:00 的 Explorer 前台启动成功，不是该 runner 路径）。

## 3. Job 实现

### 3.1 范围与代码

- `Packages/manifest.json` 新增 `com.unity.collections: 1.2.4`（解析到本机 `Library/PackageCache/com.unity.collections@1.2.4`；Burst 仍由原有 1.8.30-t1 提供，不加 Burst 编译标记）。
- `Assets/Scripts/Game/HdVatRenderer.cs`：
  - 原 `Dictionary<int,VatUnit>` 状态改为按兵种的原生状态槽（`_slotById` 映射 unit.Id→slot），每个兵种独立的 `NativeArray<VatUnitInput/State/Matrix4x4/Vector4/ThreadIds>`；
  - 主线程仍负责单位筛选、类型检查、Tint 和输入准备、Job 完成、尸体追加与 `DrawMeshInstanced`；
  - `VatTypeJob : IJobParallelFor` 完成每个已筛选单位的状态时间、攻击保持、行走/采集/待机目标行、插值、朝向平滑、矩阵/动画/Tint 输出；
  - 每帧 5 个兵种 Job 并行（目前最多 5 个 IJobParallelFor，并行度跨兵种/批内）；Job 数达到门槛才调度，否则顺序执行同一逻辑。
  - 测试开关：`-vatjob off` 走顺序路径；`-vatjobthreads on` 收集执行 Job 的线程 ID；`JobFrames`/`SerialFrames`/`LastEligible`/`LastJobThreads` 供 `[Measure]` 采样。**默认走 Job 路径**（worker 数 >1 且筛选单位 ≥64）。
- 未改 `Assets/Scripts/Sim/**`；SimBench 的规则、回放确定性路径未变，模拟/AI/路径没有使用这些 Job。

### 3.2 范围边界

- 只把高模 VAT 兵的每帧渲染准备搬进 Job；主线程筛选、批次渲染、HD 建筑、标签、UI、资源点等未 Job 化。
- 模拟的确定性由“固定 20Hz 单线程”保证；若下一步把模拟放进 Job，需要单独设计顺序无关/可复现的合并方式，不能直接套这层渲染经验。
- 未使用 Burst 编译（使用 UnityEngine 数值类型）；这轮证明的是“真正调度并执行 worker 线程”，不是“Burst 性能已达到目标”。

### 3.3 为什么模拟/AI/寻路本轮没有 Job 化，以及多线程是否有用

- **纯 C# 与测试架构**：`Assets/Scripts/Sim/**` 被刻意设计为不引用 UnityEngine，`Tools/SimBench` 在引擎外编译同一份源码做确定性回归。Unity Jobs/NativeArray/Collections 在 SimBench 里不存在；若在 Sim 里直接用，要么切成 `#if UNITY_...` 两套路径（验证链分裂），要么把 SimBench 也迁到等价的原生容器/JIT 约束下。当前 Unity/Collections 依赖只加在 Game 层。
- **确定性与顺序依赖**：回放和 SimBench 依赖固定 20Hz、固定请求顺序、固定 A* 展开预算/共享缓存、单位分离的浮点累加顺序、AI 命令写入世界后的效果顺序。把 AI/单位/寻路直接并行会改变舍入、预算消耗和谁先写世界，可能让同一录像在不同 worker 数下分叉。需要相位拆分、双缓冲、固定顺序合并和“worker 数无关”的重放哈希/探针，这是一次模拟架构改造，不是把循环换成 `IJobParallelFor`。
- **外部样本没有确定画面瓶颈，也不能否定 A***：这一轮后台测试的外部样本里，游戏 GPU 最高到90–100%，主机 CPU 约5–10%，游戏进程 CPU 约4–6%逻辑核占用；模拟变慢的直接观测原因是引擎 `Time.deltaTime≈4.16ms` 而墙钟帧约10ms。但**总 CPU 低不能排除单条主线程被 A*/模拟占满**，0.276 也没有逐帧测出 A*/sim 的墙钟耗时。此前 SimBench 里 A* 是模拟内部最大 CPU 项，这与“画面瓶颈是否在模拟”是两个层级的问题；下一步需要在前台/安静环境加主线程 sim/A*/渲染的墙钟分段，才能判断。
- **窗口阶段限制**：0.276 成功保存的 Player 窗口都在回放约30–40s（R1/R2 的早期）；之前 A* 请求/预算饱和的压力数据来自300s 等中后期 SimBench。早期窗口不能代表后期，因此不能由这些数据判断“A* 已经不是瓶颈”。暂停标签本应推进到180s，但被启动挂死挡住；后期真实 Player 的分段测量仍是下一步重点。
- **前台高负载反例**：17:00 用户从 Explorer 手动启动的一局（前台，5762 单位）最近一条 `[渲染统计]` 的 `末tick 56.1ms（单 51.3、分 2.3、路 15.9、AI 2.0、前 2.7、后 2.1）`；这条不是固定窗口/A-B 数据（其 FPS 字段仍不可信），但说明后期单位阶段与 A* 路段的 CPU 时间可以很大，进一步支持不能仅凭早期后台样本或总 CPU 低而否定模拟瓶颈。
- **Burst**：Burst 要求非托管、值类型为主的受限代码（通常是 NativeArray/Unity.Mathematics 数据导向写法），不能直接包住现有 `List<Unit>`、对象方法、`World` 命令和 AI 状态。给 VAT Job 加 Burst 也要先把 UnityEngine.Quaternion/Matrix4x4 等步骤改写成可 Burst 的数据路径；本轮优先验证“多线程真实使用”，没有假称 Burst 已落地。
- **哪部分值得先试**：若目标转为大规模单位吞吐，优先考虑可按固定预算拆分的批量 A* 请求、AI 读取快照→写命令缓冲→主线程固定顺序应用、单位局部避让的“分块计算→按单位固定顺序合并”。每步都配 SimBench/回放哈希与 worker 数不变性测试，再测固定窗口；不要一次把整个 World/AI 并行化。
- **结论**：多线程/Burst在 CPU 密集的可拆模拟上可能带来收益，但当前项目没有证据表明那是解决眼前帧率问题的最优下一步；在拿到稳定的真实 Player A/B并确认 sim tick CPU 占比之前，不建议把 AI/寻路直接改成 Job。

## 4. 中断、事故与数据保存

### 4.1 Player 启动挂死的三次记录与空闲重试

1. 批量第 7 个进程 `j276_on16_r2_t30`（16:30:54 启动）在窗口出现后游戏 CPU/GPU 长时间为 0；Player.log 停在 `kGfxCmd_SyncAsyncResourceUpload 10245`，没有进入应用日志。批量被停止，进程被杀。
2. 之后的标签测试 `label_r1_t180_276`（16:36:53 启动）同样卡在 `kGfxCmd_SyncAsyncResourceUpload 10245`。新看门狗在超过 60s 后判定连续 21s 无 CPU/GPU 进展，自动结束并记录；runner 返回时无游戏进程。
3. 16:49 检查：nvidia-smi 显示 GPU 0% / 0MiB、无运行进程、系统日志无显示驱动错误；16:50 启动 `j276_on16_r2_t30_retry` 成功并正常退出（见 2.1）。16:53 启动 `j276_off16_r2_t30_b`，再次卡在 `kGfxCmd_SyncAsyncResourceUpload 10245`，看门狗无 CPU/GPU 进展 21s 后停止，批处理收到 runner 非零退出码后没有继续。

三次都发生在应用脚本/日志之前，不像本轮 C# 逻辑或 Job 执行触发；但反复启动/退出 Player 后的显卡初始化状态无法排除。按 2026-12-01 事故教训，连续挂死后停止一切 GUI 启动；未重启、未关机。结束复查无本测试残留的 IronCrown/Tuanjie。之后 17:00 用户从 Explorer 直接启动的、无测试参数的前台 IronCrown 成功进入游戏；它不属于本轮测试，我也没有触碰它。这支持“并非只能靠重启才能开游戏”，但 runner 的自动启动仍待隔离。

另：16:52 一次 runner 调用误把测试名写带 `?`，脚本在写 CSV 前报错退出，留下本次孤儿 Player 进程；已手工确认并结束，未形成测量数据。runner 现在在启动 exe 之前校验 `-Name` 只含字母/数字/点/下划线/连字符。

### 4.2 Runner 的安全补丁

- 结果目录改到 `Tools/TestResults`，避免再被 Unity 的 Temp 清理。
- 启动/图形挂死看门狗：60s 后连续 20s 无 CPU/GPU 进展即结束。
- 看门狗/超时/非零退出时 runner 返回非零；自动批处理遇到非零立即停止，避免连续挂死后继续启动。
- `-Name` 启动前校验，防止非法路径导致启动后无法监控。
- 退出 grace：若进程已调用 Quit 但短时间仍在退出，先等待最多 10 秒让图形设备自然释放，再强制结束；只处理本次 PID。
- 外部 GPU 利用率单实例异常值 >150% 丢弃；此前遇到过一次 8.9e13 的首样本，污染了单行均值。
- 焦点 guard 仍保留，外部 CSV 记录前台应用名；测试期间前台为 WINWORD/DeepSeek Harness 等用户窗口，游戏全程被遮挡。
- 最近几次启动时新窗口会在前面闪一下后回到后台：本轮 runner 在窗口出现后固定等1s才还焦点，新窗口有时先绘出。当前脚本改为窗口句柄一出现就立即归还焦点、启动等待改为100ms轮询、焦点守护间隔改为0.25s；这是未能在本轮重新启动验证的改动，下一次真实测试会确认效果。

### 4.3 原始日志丢失的教训

0.276 批量测试完成后，为验证最终脚本又运行了 `StartupCheck`/`RenderCheck`/`UiLayoutCheck`（Tuanjie batchmode）。Unity 打开工程时清空了项目 `temp` 目录，原先的 `temp\realtests\j276_*.log` 和 CSV 因此全部丢失；目前只剩终端里已抄出的关键行/表、以及后来生成的 `Tools/TestResults/label_r1_t180_276.*` 与 `Player.hang-0.276.log`。这是本轮流程错误；runner 已改到 `Tools/TestResults`。报告里未保留原始逐帧样本的数值只能作线索，不能作二次验证。

## 5. 验证与构建

- `Build.ps1`：**0.9.0.276**，build exit 0（28s），写 exe 版本成功，`SHA256SUMS` **186 files match**。
- 引擎编译成功；`StartupCheck`、`RenderCheck`、`UiLayoutCheck` 各 exit 0（PASS）。这些 headless 自检发生在0.276，也是清空 temp 的那次操作。
- `Assets/Scripts/Sim/**` 未修改；SimBench 只做了 selected probes：`startup`、`pathcache`、`workerblock`、`ruleevent`、`maps`、`economy` 均 PASS（`dotnet build` 0 errors）。**本轮没有重跑42项全套**，不能把上一轮0.272的42项结果当作本轮结果。
- Player 运行：第一轮批量中 R1 的 Job on worker 4/8/16/32、Job off worker16 和 R2 off16 正常跑完并退出（原始日志后来被 temp 清理）；之后 R2 on16 与标签测试启动挂死（第一轮）。16:50 的 R2 on16 重试正常跑完并写入 Tools/TestResults；16:53 的 R2 off16 重试启动挂死。挂死进程均未运行到游戏逻辑。
- 本轮本地构建递增：0.273（固定窗口采样 + VAT Job 第一版）、0.274（Job 线程统计）、0.275（jobWorkers/线程开关清理）、0.276（simRate/dt/unscaled 诊断）；最终交付以 **0.276** 为准，未推 GitHub。

## 6. 下一步（按优先级）

1. 先处理自动启动挂死：可重启机器，或先在用户关闭手动对局后做一次不抢焦点的前台/单次启动验证；无论如何，一次只跑一个 Player，并在两次测试之间留足冷却，watchdog/非零退出即停止。
2. 用 `Tools/TestResults` 重跑暂停态标签：`-replay R1 -labeltest 180 -labelcam 10 -measuresec 5 -measurewindows 3 -labelrounds 2`，确认 `[Measure] state=paused` 的 `simRate≈0`、标签模式/活跃数，以及外部 CSV。
3. 补 R2 off / R4 的 Job on/off 多回放 A/B；必要时用更干净的前台/空闲条件，或做同进程内交替 Job on/off 的 A/B，避免跨进程宿主漂移。
4. 若仍要验证性能模式：用两次 live 对局和同一新固定窗口工具；回放不能切性能模式（ReplayRunner 会还原 Tuning 并锁规则）。
5. Job 范围下一步再考虑模拟/寻路内核（需确定性/合并设计）或渲染的更多层（RenderBatches、标签、资源点），不要用“worker 数设置成功”代替真正的任务迁移。

## 相关文件

- [BattleBootstrap.cs](<D:/unity/UnityProjects/IronCrown/Assets/Scripts/Game/BattleBootstrap.cs>)：`MeasureWindow`、`[Measure]`、标签/Perf 协程与固定窗口。
- [HdVatRenderer.cs](<D:/unity/UnityProjects/IronCrown/Assets/Scripts/Game/HdVatRenderer.cs>)：VAT Job、状态槽、线程统计与顺序回退。
- [RealPlayerTestRunner.ps1](<D:/unity/UnityProjects/IronCrown/Tools/RealPlayerTestRunner.ps1>)：外部 CSV、焦点/遮挡、看门狗、结果路径。
- [Tools/TestResults](<D:/unity/UnityProjects/IronCrown/Tools/TestResults>)：本轮保留下来的失败测试证据。
