param(
    [Parameter(Mandatory = $true)][string]$Name,
    [Parameter(Mandatory = $true)][string]$Arguments,
    [int]$TimeoutSeconds = 900,
    [int]$SampleSeconds = 2,
    [switch]$KeepForeground,
    [switch]$PreventSleep
)

# Launch one real Player test, restore the user's foreground window, and
# record external CPU/GPU/window-visibility evidence to a sidecar CSV.
# The game process is expected to quit by itself at the end of the test.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'Build\IronCrown.exe'
$low = Join-Path $env:USERPROFILE 'AppData\LocalLow\DefaultCompany\IronCrown'
$gameLog = Join-Path $low 'Player.log'
# Do not use the Unity project `temp` directory here: opening the project in
# the Editor (including headless checks) wipes it. Keep test evidence separate.
$results = Join-Path $root 'Tools\TestResults'
$outLog = Join-Path $results ($Name + '.log')
$outCsv = Join-Path $results ($Name + '.external.csv')
$outMeta = Join-Path $results ($Name + '.meta.txt')

if (-not (Test-Path -LiteralPath $exe)) { throw "Missing player build: $exe" }
if ($Name -notmatch '^[A-Za-z0-9._-]+$')
{
    throw "Invalid -Name '$Name'; use only letters, digits, dot, underscore, and hyphen."
}
if (Get-Process IronCrown -ErrorAction SilentlyContinue)
{
    throw 'IronCrown is already running; refusing to launch another instance.'
}
New-Item -ItemType Directory -Force -Path $results | Out-Null

Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class RealTestWin32
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr hWnd, bool altTab);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint esFlags);

    public static uint GetForegroundPid()
    {
        uint pid = 0;
        IntPtr h = GetForegroundWindow();
        if (h != IntPtr.Zero) GetWindowThreadProcessId(h, out pid);
        return pid;
    }

    public static bool RestoreForeground(IntPtr target)
    {
        if (target == IntPtr.Zero) return false;
        IntPtr current = GetForegroundWindow();
        uint fgPid = 0;
        uint fgThread = 0;
        if (current != IntPtr.Zero) fgThread = GetWindowThreadProcessId(current, out fgPid);
        uint curThread = GetCurrentThreadId();
        if (fgThread != 0) AttachThreadInput(curThread, fgThread, true);
        bool shown = ShowWindowAsync(target, 9);
        bool ok = SetForegroundWindow(target);
        BringWindowToTop(target);
        SwitchToThisWindow(target, true);
        if (fgThread != 0) AttachThreadInput(curThread, fgThread, false);
        return ok || shown;
    }

    public static double OcclusionPercent(IntPtr hwnd, int gamePid, int grid)
    {
        if (hwnd == IntPtr.Zero) return -1.0;
        if (IsIconic(hwnd) || !IsWindowVisible(hwnd)) return -1.0;
        RECT rc;
        if (!GetClientRect(hwnd, out rc)) return -1.0;
        int w = rc.Right - rc.Left;
        int h = rc.Bottom - rc.Top;
        if (w <= 0 || h <= 0) return -1.0;
        int total = 0;
        int visible = 0;
        for (int y = 0; y < grid; y++)
        {
            for (int x = 0; x < grid; x++)
            {
                POINT p;
                p.X = (int)((x + 0.5) * w / grid);
                p.Y = (int)((y + 0.5) * h / grid);
                if (!ClientToScreen(hwnd, ref p)) continue;
                total++;
                IntPtr top = WindowFromPoint(p);
                if (top == IntPtr.Zero) continue;
                uint ownerPid = 0;
                GetWindowThreadProcessId(top, out ownerPid);
                if ((int)ownerPid == gamePid) visible++;
            }
        }
        if (total == 0) return -1.0;
        return 100.0 * visible / total;
    }
}
'@

$started = Get-Date
$sleepGuard = $false
if ($PreventSleep)
{
    try
    {
        # ES_CONTINUOUS | ES_SYSTEM_REQUIRED: keep the machine awake while a timed
        # automated test is running; restored in finally.
        [RealTestWin32]::SetThreadExecutionState([uint32]0x80000001) | Out-Null
        $sleepGuard = $true
    }
    catch { $sleepGuard = $false }
}
$previousForeground = [RealTestWin32]::GetForegroundWindow()
$proc = Start-Process -FilePath $exe -ArgumentList $Arguments -PassThru
$gamePid = $proc.Id
Write-Output ("[{0}] started PID {1} at {2:HH:mm:ss}" -f $Name, $gamePid, $started)

# Wait for the game window, then give the foreground back to the user.
$windowDeadline = (Get-Date).AddSeconds(60)
while (-not $proc.HasExited -and (Get-Date) -lt $windowDeadline)
{
    $proc.Refresh()
    if ($proc.MainWindowHandle -ne [IntPtr]::Zero) { break }
    # Catch a foreground steal as soon as the player window exists; do not wait
    # a full second, otherwise the new window visibly flashes in front.
    if (-not $KeepForeground -and $previousForeground -ne [IntPtr]::Zero -and
        [RealTestWin32]::GetForegroundPid() -eq [uint32]$gamePid)
    {
        [RealTestWin32]::RestoreForeground($previousForeground) | Out-Null
    }
    Start-Sleep -Milliseconds 100
}
$restoreOk = $false
if (-not $KeepForeground -and $previousForeground -ne [IntPtr]::Zero -and -not $proc.HasExited)
{
    try { $restoreOk = [RealTestWin32]::RestoreForeground($previousForeground) } catch { $restoreOk = $false }
}
Write-Output ("[{0}] focus-restore={1}" -f $Name, $restoreOk)

$lastUserForeground = $previousForeground
$monitor = [System.Diagnostics.Stopwatch]::StartNew()
$nextSampleAt = 0.0
$lastSampleElapsed = 0.0
$lastGameCpu = $null
$sampleCount = 0
$guardRestores = 0
$nextGuardAt = 0.0
$zeroActivitySeconds = 0.0
$hangStopped = $false
$timedOut = $false

$cpuCounter = $null
$gpuCategory = $null
$gpuCounters = @{}
try
{
    $cpuCounter = New-Object System.Diagnostics.PerformanceCounter('Processor', '% Processor Time', '_Total')
    $cpuCounter.NextValue() | Out-Null
}
catch { $cpuCounter = $null }
try { $gpuCategory = New-Object System.Diagnostics.PerformanceCounterCategory('GPU Engine') }
catch { $gpuCategory = $null }

$header = 'timestamp,elapsedS,gamePid,gameAlive,gameForeground,minimized,visible,occlusionPct,sysCpuPct,gameCpuPct,gpuGameAllPct,gpuGame3DPct,gameWorkingSetMB,threads,foregroundPid,foregroundName'
Set-Content -LiteralPath $outCsv -Value $header -Encoding ASCII

$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
try
{
    while (-not $proc.HasExited -and (Get-Date) -lt $deadline)
    {
        $elapsed = $monitor.Elapsed.TotalSeconds

        # Protect the user's foreground. Only restore when the game took it.
        $fgPid = [RealTestWin32]::GetForegroundPid()
        if (-not $KeepForeground -and $fgPid -eq [uint32]$gamePid)
        {
            if ($elapsed -ge $nextGuardAt -and $lastUserForeground -ne [IntPtr]::Zero)
            {
                $nextGuardAt = $elapsed + 0.25
                try
                {
                    if ([RealTestWin32]::RestoreForeground($lastUserForeground)) { $guardRestores++ }
                }
                catch { }
            }
        }
        elseif ($fgPid -ne 0)
        {
            $fgHwnd = [RealTestWin32]::GetForegroundWindow()
            if ($fgHwnd -ne [IntPtr]::Zero) { $lastUserForeground = $fgHwnd }
        }

        if ($elapsed -ge $nextSampleAt)
        {
            $proc.Refresh()
            $alive = if ($proc.HasExited) { 0 } else { 1 }
            $hwnd = $proc.MainWindowHandle
            $gameForeground = if ($fgPid -eq [uint32]$gamePid) { 1 } else { 0 }
            $minimized = 0
            $visible = 0
            $occlusion = -1.0
            if ($alive -eq 1 -and $hwnd -ne [IntPtr]::Zero)
            {
                $minimized = if ([RealTestWin32]::IsIconic($hwnd)) { 1 } else { 0 }
                $visible = if ([RealTestWin32]::IsWindowVisible($hwnd)) { 1 } else { 0 }
                $occlusion = [RealTestWin32]::OcclusionPercent($hwnd, $gamePid, 5)
            }

            $sysCpu = -1.0
            if ($null -ne $cpuCounter)
            {
                try { $sysCpu = [double]$cpuCounter.NextValue() } catch { $sysCpu = -1.0 }
            }

            $gameCpu = -1.0
            $interval = $elapsed - $lastSampleElapsed
            if ($alive -eq 1 -and $interval -gt 0.05)
            {
                try
                {
                    $nowCpu = $proc.TotalProcessorTime
                    if ($null -ne $lastGameCpu)
                    {
                        $cores = [Environment]::ProcessorCount
                        $gameCpu = 100.0 * ($nowCpu - $lastGameCpu).TotalSeconds / $interval / $cores
                    }
                    $lastGameCpu = $nowCpu
                }
                catch { $gameCpu = -1.0 }
            }

            $gpuAll = -1.0
            $gpu3d = -1.0
            if ($alive -eq 1 -and $null -ne $gpuCategory)
            {
                try
                {
                    $names = $gpuCategory.GetInstanceNames()
                    foreach ($instance in $names)
                    {
                        if ($instance -notmatch ('^pid_' + $gamePid + '_')) { continue }
                        if (-not $gpuCounters.ContainsKey($instance))
                        {
                            $gpuCounters[$instance] = New-Object System.Diagnostics.PerformanceCounter('GPU Engine', 'Utilization Percentage', $instance)
                        }
                    }
                    $sumAll = 0.0
                    $sum3d = 0.0
                    foreach ($key in @($gpuCounters.Keys))
                    {
                        try
                        {
                            $value = [double]$gpuCounters[$key].NextValue()
                            # The first sample of a newly created GPU Engine counter can be a
                            # bogus huge value on this machine; one engine never exceeds 100%.
                            if ($value -lt 0 -or $value -gt 150) { continue }
                            $sumAll += $value
                            if ($key -match 'engtype_3d') { $sum3d += $value }
                        }
                        catch { }
                    }
                    $gpuAll = $sumAll
                    $gpu3d = $sum3d
                }
                catch { $gpuAll = -1.0; $gpu3d = -1.0 }
            }

            $workingSet = -1.0
            $threads = -1
            if ($alive -eq 1)
            {
                try { $workingSet = $proc.WorkingSet64 / 1MB } catch { }
                try { $threads = $proc.Threads.Count } catch { }
            }

            # A Player that has a window but makes no CPU/GPU progress for 20s
            # after startup is treated as a graphics-driver hang and stopped.
            if ($alive -eq 1 -and $elapsed -gt 60.0 -and $gameCpu -ge 0.0 -and $gameCpu -lt 0.2 -and $gpuAll -ge 0.0 -and $gpuAll -lt 1.0)
            {
                $zeroActivitySeconds += [Math]::Max(0.0, ($elapsed - $lastSampleElapsed))
            }
            else
            {
                $zeroActivitySeconds = 0.0
            }

            $fgName = ''
            if ($fgPid -ne 0)
            {
                $fgProcess = Get-Process -Id $fgPid -ErrorAction SilentlyContinue
                if ($null -ne $fgProcess) { $fgName = $fgProcess.ProcessName }
            }
            $inv = [System.Globalization.CultureInfo]::InvariantCulture
            $fields = @(
                [DateTimeOffset]::Now.ToString('o', $inv),
                [string]::Format($inv, '{0:0.###}', $elapsed),
                [string]$gamePid,
                [string]$alive,
                [string]$gameForeground,
                [string]$minimized,
                [string]$visible,
                [string]::Format($inv, '{0:0.#}', $occlusion),
                [string]::Format($inv, '{0:0.#}', $sysCpu),
                [string]::Format($inv, '{0:0.#}', $gameCpu),
                [string]::Format($inv, '{0:0.#}', $gpuAll),
                [string]::Format($inv, '{0:0.#}', $gpu3d),
                [string]::Format($inv, '{0:0.#}', $workingSet),
                [string]$threads,
                [string]$fgPid,
                $fgName
            )
            Add-Content -LiteralPath $outCsv -Value ([string]::Join(',', $fields)) -Encoding ASCII
            $sampleCount++
            $lastSampleElapsed = $elapsed
            if ($zeroActivitySeconds -ge 20.0)
            {
                Write-Warning ("[{0}] no CPU/GPU progress for {1:0}s after startup; stopping PID {2}" -f $Name, $zeroActivitySeconds, $gamePid)
                $hangStopped = $true
                Stop-Process -Id $gamePid -Force -ErrorAction SilentlyContinue
                try { $proc.WaitForExit(15000) | Out-Null } catch { }
                break
            }
            if ($sampleCount -le 3 -or ($sampleCount % 10) -eq 0)
            {
                Write-Output ("[{0}] external sample={1} fg={2} min={3} occ={4:0} cpu={5:0.0} gameCpu={6:0.0} gpu={7:0.0} gpu3d={8:0.0}" -f $Name, $sampleCount, $gameForeground, $minimized, $occlusion, $sysCpu, $gameCpu, $gpuAll, $gpu3d)
            }
            $nextSampleAt = $elapsed + [Math]::Max(0.5, [double]$SampleSeconds)
        }
        Start-Sleep -Milliseconds 200
    }

    if (-not $proc.HasExited)
    {
        Write-Warning ("[{0}] timeout after {1}s; stopping PID {2}" -f $Name, $TimeoutSeconds, $gamePid)
        $timedOut = $true
        Stop-Process -Id $gamePid -Force -ErrorAction SilentlyContinue
        try { $proc.WaitForExit(15000) | Out-Null } catch { }
    }
}
finally
{
    $monitor.Stop()
    if ($sleepGuard)
    {
        try { [RealTestWin32]::SetThreadExecutionState([uint32]0x80000000) | Out-Null } catch { }
    }
    try { if ($null -ne $cpuCounter) { $cpuCounter.Dispose() } } catch { }
    foreach ($counter in $gpuCounters.Values) { try { $counter.Dispose() } catch { } }
    if (Test-Path -LiteralPath $gameLog) { Copy-Item -LiteralPath $gameLog -Destination $outLog -Force }
    $mine = @(Get-Process -Id $gamePid -ErrorAction SilentlyContinue)
    if ($mine.Count -gt 0)
    {
        # Give the Player a grace period to release its graphics device naturally
        # before any forced kill; rapid force-kill/restart cycles can wedge D3D.
        for ($attempt = 0; $attempt -lt 20; $attempt++)
        {
            Start-Sleep -Milliseconds 500
            $mine = @(Get-Process -Id $gamePid -ErrorAction SilentlyContinue)
            if ($mine.Count -eq 0) { break }
        }
    }
    if ($mine.Count -gt 0)
    {
        $mine | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
        Write-Warning ("[{0}] own PID {1} was still alive; killed" -f $Name, $gamePid)
    }
    $others = @(Get-Process IronCrown -ErrorAction SilentlyContinue | Where-Object { $_.Id -ne $gamePid })
    if ($others.Count -gt 0)
    {
        Write-Warning ("[{0}] other IronCrown instance(s) left untouched: {1}" -f $Name, (($others | ForEach-Object { $_.Id }) -join ','))
    }
}
$elapsedTotal = (Get-Date) - $started
$meta = @(
    ('name=' + $Name),
    ('arguments=' + $Arguments),
    ('started=' + $started.ToString('o')),
    ('elapsedSeconds=' + [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:0.0}', $elapsedTotal.TotalSeconds)),
    ('exitCode=' + $proc.ExitCode),
    ('focusRestore=' + $restoreOk),
    ('guardRestores=' + $guardRestores),
    ('keepForeground=' + $KeepForeground),
    ('preventSleep=' + $sleepGuard),
    ('externalSamples=' + $sampleCount),
    ('log=' + $outLog),
    ('csv=' + $outCsv)
)
Set-Content -LiteralPath $outMeta -Value $meta -Encoding ASCII
Write-Output ("[{0}] exit={1} elapsed={2:n1}s samples={3} log={4} csv={5}" -f $Name, $proc.ExitCode, $elapsedTotal.TotalSeconds, $sampleCount, $outLog, $outCsv)
if ($hangStopped -or $timedOut -or $proc.ExitCode -ne 0) { exit 3 }
exit 0
