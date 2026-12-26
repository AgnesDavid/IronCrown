# 真实 Player A/B 测试清单（当前 0.9.0.276）

日期：2026-12-26  
状态：**固定墙钟采样工具已重做并在运行态跑通；VAT Job 首块已真实使用 worker 线程；暂停态标签固定窗口与完整多回放 A/B 因多次 Player 启动 D3D 挂死未完成（空闲重试 R2 Job-on 成功一次，下一次启动又挂死；随后用户手动从 Explorer 前台启动成功）。自动 runner 仍不稳定，继续自动测试需重启或改用更安全的启动节奏。** 详见 [实机验证-Job多线程与固定窗口采样-0.276.md](实机验证-Job多线程与固定窗口采样-0.276.md)。

## 0. 先知道这版怎么测

- 只用固定墙钟窗口 `[Measure]` 做 A/B；**不再用 `[渲染统计]` 的 FPS/帧字段**。0.276 已实测：墙钟 496帧/5.008s≈99fps 时，引擎可以报 `Time.deltaTime≈4.163ms`（FPS 显示240），且 `timeScale=1`；不能把引擎 delta 当真实帧率。
- 结果与外部条件：
  - Runner：`Tools\RealPlayerTestRunner.ps1`，结果写 `Tools\TestResults`（不要写 `temp`；Unity/Tuanjie 打开工程会清空 `temp`）。
  - 每次产生 `<Name>.log`、`<Name>.external.csv`（每2秒：前台/最小化/可见/5×5遮挡/系统CPU/游戏CPU/游戏GPU/内存/线程）、`<Name>.meta.txt`。
  - 游戏内 `[Measure]` 每窗输出起止 UTC、真实墙钟、frames、avg/p50/p95/p99/min/max、state、模式、simDelta/simRate、Time.deltaTime/unscaledDeltaTime/timeScale、屏幕/vsync、VAT Job计数/线程。
  - 焦点判断以外部 CSV 为准：`Application.isFocused` 在后台实际被遮挡时会回报 True。
- 暂停态与运行态**分开测**：
  - 标签：暂停（`state=paused`、simDelta≈0）；同单位数、同相机、同标签模式固定窗口。
  - worker/Job/性能模式：运行（`state=running`）；日志包含 simRate，宿主/引擎时间异常时不能把帧时间差当 Job 收益。
- 测试前确认机器图形状态正常；0.276 多次卡在自动runner的 Player 启动 `kGfxCmd_SyncAsyncResourceUpload 10245`（空闲重试成功一次后下一次又挂死；手动Explorer前台启动曾成功）。连续挂死后应停止；重启或改用更安全的单次/前台启动节奏后再测，不要快速强制结束/重启循环。
- 一次只跑一个 IronCrown；不要点/操作正在测试的用户窗口；Runner 会尽量还焦点，外部 CSV 记录真实遮挡。

## 1. 自动固定窗口标签测试（暂停态，优先）

```powershell
$args = '--run-in-background on --perf-profile high --perf-mode off --job-workers 16 --time-dilation off --visual-scaler off --label-mode smart -vatjobthreads on -replay "C:\Users\tianl\AppData\LocalLow\DefaultCompany\IronCrown\Replays\20261226-102641-3v3-win.icr" -labeltest 180 -labelcam 10 -measuresec 5 -measurewindows 3 -labelrounds 2'
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\RealPlayerTestRunner.ps1 -Name label_r1_t180_276 -Arguments $args -TimeoutSeconds 900 -SampleSeconds 2
```

- 4×推进到 180 模拟秒（最多等 300s 实时），暂停；自动选“友军密、建筑/资源标签少”的相机（`-labelcam 10`）。随后按 **Smart→All→Off** 循环2轮，每模式3个5秒墙钟窗口。
- 每个模式先等0.65s静止再测，不把切换帧算入；修改 `-measuresec`/`-measurewindows`/`-labelrounds` 可调。
- 先检查：
  - 每个窗口 `state=paused`、simDelta≈0、单位/建筑数不变；
  - `labels` 活跃数（Smart/All不能都顶满160；0.272曾为 Smart30/All160/Off0，新版本需重测）；
  - 同一模式两轮窗口是否稳定；
  - external CSV 的前台/最小化/遮挡、系统CPU、游戏GPU；遮挡不是0时不能宣称“前台干净环境”。
- **旧数据仍作废**：0.272 的3条 `[渲染统计]` 标签采样不能作为性能证据；见本文件旧版本或 [实机验证-后台运行与性能A-B-0.272.md](实机验证-后台运行与性能A-B-0.272.md)。

### 手动标签补充（可选，用于验证按键）

- 不要用命令行 `--label-mode` 与游戏内切换混用；手动时用 `L` 循环标签、`P` 暂停，确认 HUD 状态；测试的是实际按键，不等同于自动协程直接调用 `TogglePause`/`CycleLabels`。
- 暂停后至少记录完整固定窗口；不要再用“每条 `[渲染统计]` 间隔10秒”当窗口；如需看 `[渲染统计]` 只作诊断。
- 若某模式标签预算饱和（Smart和All都顶上限），继续移动相机/降低建筑标签数量，否则比较无意义。

## 2. worker 数 A/B（运行态，VAT Job）

固定同一个回放、同一目标模拟时间、`--perf-profile high --perf-mode off --time-dilation off --visual-scaler off --label-mode off`。Job 已真实使用 worker；但只 Job 化了 VAT 渲染。

```powershell
$base = '--run-in-background on --perf-profile high --perf-mode off --time-dilation off --visual-scaler off --label-mode off -vatjobthreads on -replay "C:\Users\tianl\AppData\LocalLow\DefaultCompany\IronCrown\Replays\20261226-102641-3v3-win.icr" -replayperf 60 -measuresec 5 -measurewindows 3'
foreach ($w in 4,8,16,32) {
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools\RealPlayerTestRunner.ps1 -Name ("worker${w}_r1_t60_276") -Arguments ("$base --job-workers $w") -TimeoutSeconds 1200 -SampleSeconds 2
    Start-Sleep -Seconds 15   # 让 GPU 设备释放，避免快速重启
}
```

- `--job-workers 32` 会被硬件上限夹成31/31；看启动日志 `[性能档] workers X/31`。
- 核对每个窗口 `jobWorkers`、`vatThreads`、`vatJobs`/`vatSerial`；若 `vatSerial>0` 说明该帧未走Job，不能当Job-on数据。
- 比较必须同时看 external CSV 的 host CPU/GPU/遮挡；跨进程宿主活动差异大时不下结论。固定窗 p50/p95/p99 只在宿主条件近似时可比。

## 3. Job on/off A/B（VAT 渲染）

同一回放、同一 worker 数（建议16），仅差 `-vatjob off`（强制顺序路径，输出同一套 VAT 数据）。

```powershell
# 先 on，再 off；进程之间隔 15 秒
$on  = '--run-in-background on --perf-profile high --perf-mode off --job-workers 16 --time-dilation off --visual-scaler off --label-mode off -vatjobthreads on -replay "C:\Users\tianl\AppData\LocalLow\DefaultCompany\IronCrown\Replays\20261226-102641-3v3-win.icr" -replayperf 60 -measuresec 5 -measurewindows 3'
$off = $on + ' -vatjob off'
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\RealPlayerTestRunner.ps1 -Name 'job_on16_r1_t60_276' -Arguments $on -TimeoutSeconds 1200 -SampleSeconds 2
Start-Sleep -Seconds 15
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\RealPlayerTestRunner.ps1 -Name 'job_off16_r1_t60_276' -Arguments $off -TimeoutSeconds 1200 -SampleSeconds 2
```

- 判据：Job-on 必须出现 `vatJobs` 增长、`vatThreads>0`；Job-off 必须 `vatJobs` 不增长、`vatSerial` 增长。Job线程ID由被测 Job 写入；不能只看 worker数配置。
- 候选判据（样本不足时不要据此宣称收益）：同一回放、worker16、宿主 CPU/GPU 近似、遮挡/最小化一致时，比较各窗 p50/p95/p99；结果不稳定就如实写“未得到干净 A/B”。
- 至少用2–3份回放重复；0.276 只有 R1 完整组，R2 on16 在空闲重试后跑出固定窗口，R2 off16 的下一轮启动挂死，R4未跑。

## 4. 性能模式 A/B（运行，live）

**不能用同一回放**：`ReplayRunner` 恢复录像头 SimTuning 并锁规则，CLI 性能模式改不了回放里的 AI 思考间隔。用两次独立 live 对局，balanced 档才会改变 AI 思考间隔（开0.75s/关0.50s；high档开关相同测不出）。

```powershell
$liveBase = '--run-in-background on --perf-profile balanced --job-workers 16 --time-dilation off --visual-scaler off --label-mode off -vatjobthreads on -autostart -liveperf 60 -measuresec 5 -measurewindows 3'
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\RealPlayerTestRunner.ps1 -Name 'perfmode_on_live_276'  -Arguments ($liveBase + ' --perf-mode on')  -TimeoutSeconds 1200 -SampleSeconds 2
Start-Sleep -Seconds 15
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\RealPlayerTestRunner.ps1 -Name 'perfmode_off_live_276' -Arguments ($liveBase + ' --perf-mode off') -TimeoutSeconds 1200 -SampleSeconds 2
```

- 检查启动日志 `[性能档]`（balanced 开/关 AI 思考间隔）；记录每窗单位/建筑、simRate、宿主条件。不能只看FPS。
- 0.276 本轮没有跑性能模式 live A/B；需要图形状态恢复后补。

## 5. 结果回收与判断

- 每次收 `<Name>.log`、`<Name>.external.csv`、`<Name>.meta.txt`（在 `Tools\TestResults`）；记录实际回放路径/命令行/目标秒数。
- 合格数据应能说明：实际 UTC/墙钟、窗长、帧数、分位数、暂停/运行、simRate、标签/单位数、Job计数/线程、前台/最小化/遮挡、系统与游戏 CPU/GPU。
- 不得把以下当有效 A/B：`[渲染统计]` 的瞬时 FPS/帧；只按“等3条记录”的采样；没有宿主/窗口证据的跨进程比较；Job-on里出现 `vatSerial` 增长的窗口；标签活跃数饱和（Smart/All都160）的对比。
- 0.276 的批量原始日志在随后 headless 自检清空 `temp` 时丢失；保留下来的失败标签证据在 `Tools\TestResults`。以后的原始文件不要换回 `temp`。

## 6. 安全与清理

- 一次只跑一个实例；先检查无 `IronCrown`/`Tuanjie`，结果路径不在 Unity 的 `Temp`。
- 连续启动卡在 `kGfxCmd_SyncAsyncResourceUpload 10245` 这类“应用日志之前无 CPU/GPU 进展”的状态时：停止 GUI 测试、清理本次 PID、告知用户；优先建议重启或改用更安全的单次/前台启动；不要快速循环重启。0.276 已多次出现。
- Runner 看门狗：60秒后连续20秒无 CPU/GPU 进展会停止；退出先等10秒释放图形设备；只清本次 PID，不杀用户其它实例。
- 测试结束确认没有残留 `IronCrown`/`Tuanjie`/`dotnet` 测试进程；不要重启/关机，除非用户明确要求。

## 历史备注

- 0.257 首次真实 Player：`workers 16/31（高）`、RTX5060 Laptop独显7810MB、performance-profile schema1 等已确认。
- 0.269/0.272 的标签活跃数与功能路径已确认，但性能A/B因旧采样不合格作废；0.270–0.272 的“失焦继续运行”设置/CLI/持久化仍有效，详见 [实机验证-后台运行与性能A-B-0.272.md](实机验证-后台运行与性能A-B-0.272.md)。
- 0.273–0.276 的本轮详情、Job实现限制、两次挂死与数据丢失见 [实机验证-Job多线程与固定窗口采样-0.276.md](实机验证-Job多线程与固定窗口采样-0.276.md)。
