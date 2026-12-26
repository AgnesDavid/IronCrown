# 实机验证：失焦继续运行与性能模式/worker A-B（0.9.0.272）

日期：2026-12-26  
构建：0.9.0.272（本地，未推 GitHub）  
授权：用户要求把失焦暂停做成可自定义设置，并由我启动完成剩余的真实 Player 测试

> **后续（2026-12-26，0.9.0.273–0.276）**：固定墙钟采样与外部 CSV 已在 [实机验证-Job多线程与固定窗口采样-0.276.md](实机验证-Job多线程与固定窗口采样-0.276.md) 实现；VAT 渲染首块已真实使用 Job worker。R2/标签测试在 Player D3D 启动连续两次挂死后停止 GUI 测试；暂停态标签与完整多回放 A/B 仍未完成。本页0.272的 FPS/worker 性能数字继续作废。

> **复核更正（用户质疑后，2026-12-26）**
>
> 1. **撤回“宿主CPU负载主导”的归因**：用户实测任务管理器 CPU 长期低于15%，不支持 CPU 争用结论。我此前没有记录 GPU 占用、窗口最小化/遮挡或真实前台状态，不能把FPS波动归给宿主负载。
> 2. **采样不合格**：`[渲染统计]` 正常每10秒一条，但 `_world.LastTickMs > 30` 时会立即补一条；`FPS` 字段是 `1/Time.smoothDeltaTime` 的瞬时/平滑值，不是采样窗口的平均帧率；日志没有真实的墙钟时间戳。本报告的数据是“等到3条记录”，不是“3个完整、等长的10秒窗口”，而且没有记录每条记录之间的实际时间。因此本报告里的 FPS/帧 A/B **不能作为性能证据**。例如 worker8 有两条记录都落在世界时间 t=69.0，worker16 三条记录只跨5.2秒世界时间；标签测试虽然冻结了单位数，但没有记录实际采样间隔和窗口状态，无法证明“瞬间从240掉到14”，也不能据此判定原因。
> 3. **worker 没有接到游戏工作**：全项目检索没有 `IJob`/`JobHandle`/`Unity.Jobs` 调度代码；只有 `PerformanceProfile.ApplyWorkers()` 设置全局 `JobsUtility.JobWorkerCount`，以及 `MusicPlayer` 一处 `Task.Run` 做 BGM（Task 属于线程池，不受该 worker 数控制）。模拟/AI/寻路与渲染批处理都是主线程 C#。因此 worker4/8/16/31 的对比不能算“游戏使用了这些 worker 的实测”；这个选项最多影响引擎内部可能存在的 jobs，没有证据表明对本游戏主工作有收益。若目标要求真正利用worker，必须先实现Job化；否则不应再把它列为性能优化项。
> 4. 仍成立的部分：失焦继续运行设置、默认开/持久化/CLI、标签切换和标签活跃数分离（Smart30/All160/Off0）、A*日志、进程清理。性能A/B结论撤回，需在修正采样后重测；换回放只有在修正采样和状态控制后才有意义。
> 5. **240FPS本身不是异常**：当前画质档是 Ultra、`vSyncCount=1`，显示器当前 2560×1600@240Hz，所以240是vsync上限；`Application.targetFrameRate=120` 在vsync开启时被Unity忽略。14FPS则说明实际帧时间约71ms，可能是GPU负载/窗口后台遮挡/调度等，需补GPU和窗口状态日志才能判断，不能笼统叫“宿主噪声”。

## 1. 新设置：失焦继续运行

- UI：**设置 → 性能 → 失焦继续运行**（开/关，默认 **开**）。
- 旧行为保留：关闭后窗口失焦即停帧/停模拟（此前 `ProjectSettings.runInBackground=0` 的效果）。
- 持久化键：`IronCrown.Settings.RunInBackground`；启动/设置应用时执行 `Application.runInBackground`。
- 命令行测试覆盖：`--run-in-background on|off`（不写回玩家设置）。
- 验证：
  - StartupCheck：全部字段往返 + 缺省键默认开 + 命令行覆盖通过；
  - UiLayoutCheck：性能页 11 个可点项、0 重叠、无文字溢出；
  - 42 个 SimBench、compile/Startup/UI/Render 自检通过。

真实 Player 的测试全部用 `--run-in-background on` 启动；日志启动行显示`失焦=继续`与`命令行=... background=on`。测试期间机器前台切到 Edge 使用，游戏仍继续推进到目标并完成测试。

> 注意：`Application.isFocused` 在这些运行里会回报 True（同时外部检查前台是 Edge），所以本轮日志里的 `聚焦` 字段不能作为失焦/聚焦的证据；只用外部前台检查和进程/日志推进判断。

## 2. 标签 A/B（自动相机）

`-labeltest 180 -labelcam 10`：4×推进到180s，暂停；`-labelcam` 会把镜头放到友军最密、标签较少的区域。

- 相机选择：`zoom=10 x=-54.5 z=73.1`，估计 all=151 / smart=25 / friendly=149 / buildings=0 / nodes=2。
- 暂停状态：`t=180.01s`、3074单位、3850建筑，三个阶段不变。
- 每个模式现在等待**3条** `[渲染统计]`。

| 模式 | 活跃标签 | 3个FPS样本 | 3个帧ms样本 |
|---|---:|---|---|
| 仅受伤 Smart | 30 | 240, 14, 19 | 4.16, 70.00, 53.96 |
| 全部 All | 160 | 240, 240, 14 | 4.16, 4.16, 70.00 |
| 关闭 Off | 0 | 15, 240, 240 | 65.85, 4.16, 4.16 |

- 这次 Smart 与 All 的活跃标签数终于分开（30 vs160）；功能验证通过。
- 但帧率仍在 14–240 之间大幅跳变，三种模式都同时出现“快”和“慢”样本；在用户同时使用 Edge 的环境下，不能判断标签模式之间的耗时差。

## 3. worker 数 A/B

同一回放、1×、`--perf-profile high --perf-mode off`、标签关闭，推进到60s后等3条统计；另有一次worker4在180s的补充记录。四个进程顺序启动。

| 启动 worker | 实际应用 | 到60s所用 waited | 3个FPS样本 | 3个帧ms样本 |
|---|---:|---:|---|---|
| 4 | 4/31 | 102.0s | 240, 240, 240 | 4.16, 4.16, 4.16 |
| 8 | 8/31 | 211.1s | 14, 240, 240 | 71.90, 4.16, 4.16 |
| 16 | 16/31 | 299.9s | 14, 14, 13 | 69.05, 70.00, 75.29 |
| 32 | **31/31**（被硬件上限夹住） | 125.4s | 240, 240, 14 | 4.16, 4.16, 70.00 |

- 补充：worker4 到180s用了500.4s waited；3个样本14/239/14 FPS。
- `--job-workers` 在启动日志中生效；32被 `WorkerMaximum` 夹成31。
- 结果没有单调趋势；等待到同一回放时间快慢主要由宿主并发负载决定。当前项目没有自写 IJob/JobsUtility 工作（只在性能档里设置 JobWorkerCount），本轮也没有看到 worker 数带来可分辨的帧时间收益。

## 4. 性能模式 A/B（改为 live 对局）

原清单写“同一回放开/关性能模式”，但 `ReplayRunner` 会 `SimTuning.Restore` 录像头的参数并把 `RulesLocked` 设为真；同一录像无法通过命令行改 AI 思考间隔。故改为两次独立 live 对局：同一保存设置、balanced档、worker16、1×、标签关、timeDilation/visualScaler关，推进到60s后等3条统计。

| 条件 | 启动 AI 思考 | 到60s waited | 3个FPS样本 | 3个帧ms样本 | 60s单位 |
|---|---:|---:|---|---|---:|
| 性能模式 开 | 0.75s | 83.5s | 14, 63, 14 | 70.00, 15.91, 70.00 | 1705 |
| 性能模式 关 | 0.50s | 126.8s | 240, 240, 240 | 4.16, 4.16, 4.16 | 1721 |

- 启动日志确认规则值0.75/0.50和性能模式开/关。
- 对局单位数接近（1705 vs1721），但宿主在此两轮之间的活动不同，FPS/帧时间与 waited 都不可比；不能据此说性能模式提升或降低性能。
- 性能模式设置路径本身（启动设置→AI 思考间隔）已真实验证；干净收益需要安静环境和更长时间窗重测。

## 5. 结论与限制

- “失焦继续运行”设置已做成真设置，默认开；可在设置页切回旧的失焦暂停。CLI 测试覆盖也可用。
- 标签、worker4/8/16/31、性能模式开/关这些测试都实际启动并采集了日志。测试期间有实际用户前台应用，所有进程正常自动退出或超时保护，最终无 IronCrown 残留。
- **性能 A/B 仍不是干净验收**：
  - 标签活跃数已分离，但帧时间被宿主负载主导；
  - worker 数没有出现清晰趋势；
  - 性能模式A/B在该环境下不可比；
  - 测试窗口较短（60s，标签180s），不是原计划300s；用户当时正在使用电脑是主要限制。
- 因此：本轮不宣称“性能收益已验证”；只确认设置/测试工具/路径真实工作，并记录A/B数据。
- 仍缺：设置页那一行的鼠标实点（自检已覆盖行/存储/命令行）、P/L实体按键、菜单鼠标点击的真实输入路径；干净环境的性能重测；HPA*、完整 Maneuver、Android 实机。

## 6. 复现命令

```powershell
# 默认设置就是失焦继续运行；测试时显式写 on 便于日志对照
.\Build\IronCrown.exe --run-in-background on --perf-profile high --perf-mode off --job-workers 16 `
  --time-dilation off --visual-scaler off `
  -replay "<replay>.icr" -labeltest 180 -labelcam 10

.\Build\IronCrown.exe --run-in-background on --perf-profile high --perf-mode off --job-workers 4 `
  --time-dilation off --visual-scaler off --label-mode off `
  -replay "<replay>.icr" -replayperf 60

.\Build\IronCrown.exe --run-in-background on --perf-profile balanced --perf-mode on `
  --job-workers 16 --time-dilation off --visual-scaler off --label-mode off `
  -autostart -liveperf 60
```

测试脚本：`Tools\RealPlayerTestRunner.ps1`。测试前会拒绝已有 IronCrown 实例；启动后尝试把焦点还给原窗口；超时或退出后只清理本次 PID，不会杀其它实例。当前机器在测试过程中检测到过一次非本测试持有的 IronCrown 实例（worker16那轮 finally 中旧版本脚本清理了它），现已改为不碰非本进程；若当时是玩家手动打开的，特此说明。
