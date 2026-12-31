param([Parameter(Mandatory)][string]$Name, [switch]$TooltipOnly, [switch]$PreparedOnly, [switch]$MotionOnly, [switch]$SettingsOnly, [int]$LongIdleSeconds, [switch]$ExpectWarmMenu, [string]$BinaryDirectory, [switch]$UseLauncher, [switch]$ShortPath, [switch]$SampleResources)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($Name -notmatch '^ui-step2-[a-zA-Z0-9_-]+$') { throw 'Use a dedicated step2 diagnostic name.' }
$taskData = Join-Path $taskRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $taskData) { throw 'Use a fresh output directory.' }
New-Item -ItemType Directory -Path $taskData | Out-Null
New-Item -ItemType File -Path (Join-Path $taskData '.diagnostic-sandbox') | Out-Null
$taskStart = New-Object Diagnostics.ProcessStartInfo
$taskBinary = if ($BinaryDirectory) { [IO.Path]::GetFullPath($BinaryDirectory) } else { Join-Path $taskRoot 'src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0' }
if (-not $taskBinary.StartsWith($taskRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Binary must be in this task workspace.' }
$taskStagedBinary = $taskBinary
if ($ShortPath) {
    $taskStagedBinary = Join-Path 'C:\JND-Diag' ($Name + '-package')
    if (Test-Path -LiteralPath $taskStagedBinary) { throw 'Short-path staging directory already exists.' }
    New-Item -ItemType Directory -Path $taskStagedBinary -Force | Out-Null
    Get-ChildItem -LiteralPath $taskBinary -Force | Copy-Item -Destination $taskStagedBinary -Recurse -Force
}
$taskStart.FileName = Join-Path $taskStagedBinary $(if ($UseLauncher) { 'Jinnangdai.exe' } else { 'Jinnangdai.Client.exe' })
$taskStart.Arguments = '--hero-settings-smoke --diagnostic-startup'
$taskStart.WorkingDirectory = Split-Path -Parent $taskStart.FileName
$taskStart.UseShellExecute = $false
$taskStart.CreateNoWindow = $true
$taskStart.EnvironmentVariables['JND_DATA_ROOT'] = $taskData
$taskStart.EnvironmentVariables['JND_WEBVIEW_RUNTIME'] = 'C:\Program Files (x86)\Microsoft\EdgeWebView\Application\159.0.4402.43'
if ($TooltipOnly) { $taskStart.EnvironmentVariables['JND_HERO_TOOLTIP_ONLY'] = '1' }
if ($PreparedOnly) { $taskStart.EnvironmentVariables['JND_HERO_PREPARED_ONLY'] = '1' }
if ($MotionOnly) { $taskStart.EnvironmentVariables['JND_HERO_MOTION_ONLY'] = '1' }
if ($SettingsOnly) { $taskStart.EnvironmentVariables['JND_HERO_SETTINGS_ONLY'] = '1' }
if ($LongIdleSeconds) {
    if ($LongIdleSeconds -lt 31 -or $LongIdleSeconds -gt 900) { throw 'Long idle must be 31-900 actual seconds.' }
    $taskStart.EnvironmentVariables['JND_HERO_LONG_IDLE_SECONDS'] = [string]$LongIdleSeconds
}
if ($ExpectWarmMenu) { $taskStart.EnvironmentVariables['JND_HERO_LONG_IDLE_EXPECT_WARM'] = '1' }
$taskProcess = [Diagnostics.Process]::Start($taskStart)
Write-Output ('Isolated native test PID=' + $taskProcess.Id)
$taskTimeout = [Math]::Max(180000, ($LongIdleSeconds + 120) * 1000)
if ($SampleResources) {
    $taskClock = [Diagnostics.Stopwatch]::StartNew()
    $taskResourceSamples = [Collections.Generic.List[object]]::new()
    do {
        # Only this isolated process tree. Do not persist command lines, URLs,
        # profiles or account data. CIM is sampled every ten real seconds.
        $taskProcesses = @(Get-CimInstance Win32_Process)
        $taskObservedIds = [Collections.Generic.HashSet[int]]::new()
        [void]$taskObservedIds.Add($taskProcess.Id)
        do {
            $taskAdded = $false
            foreach ($taskEntry in $taskProcesses) {
                if ($taskObservedIds.Contains([int]$taskEntry.ParentProcessId) -and
                    $taskObservedIds.Add([int]$taskEntry.ProcessId)) { $taskAdded = $true }
            }
        } while ($taskAdded)
        $taskRows = @(foreach ($taskEntry in $taskProcesses) {
            if (-not $taskObservedIds.Contains([int]$taskEntry.ProcessId)) { continue }
            try {
                $taskCurrent = Get-Process -Id $taskEntry.ProcessId -ErrorAction Stop
                $taskRole = if ($taskEntry.ProcessId -eq $taskProcess.Id) { 'native' }
                    elseif ($taskEntry.CommandLine -match '--type=renderer') { 'renderer' }
                    elseif ($taskEntry.CommandLine -match '--type=gpu-process') { 'gpu' }
                    elseif ($taskEntry.CommandLine -match '--type=utility') { 'utility' }
                    elseif ($taskEntry.Name -eq 'msedgewebview2.exe') { 'browser' }
                    else { 'other' }
                [ordered]@{ pid=$taskCurrent.Id; role=$taskRole; privateBytes=$taskCurrent.PrivateMemorySize64;
                    workingSetBytes=$taskCurrent.WorkingSet64; handles=$taskCurrent.HandleCount;
                    threads=$taskCurrent.Threads.Count; cpuMs=$taskCurrent.TotalProcessorTime.TotalMilliseconds }
            } catch { } # A child can exit between CIM and process-counter reads.
        })
        $taskResourceSamples.Add([ordered]@{ at=(Get-Date).ToString('o'); elapsedSeconds=$taskClock.Elapsed.TotalSeconds; processes=$taskRows })
        @{ intervalSeconds=10; classification='Diagnostic Debug process tree, not a B1/C performance comparison; no forced GC or trimming'; samples=$taskResourceSamples.ToArray() } |
            ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $taskData 'resource-samples.json') -Encoding UTF8
        if ($taskProcess.HasExited) { break }
        if ($taskClock.Elapsed.TotalMilliseconds -gt $taskTimeout) { throw ('Diagnostic timeout; inspect isolated PID ' + $taskProcess.Id) }
    } while (-not $taskProcess.WaitForExit(10000))
    $taskProcess.WaitForExit()
} elseif (-not $taskProcess.WaitForExit($taskTimeout)) { throw ('Diagnostic timeout; inspect isolated PID ' + $taskProcess.Id) }
[ordered]@{pid=$taskProcess.Id;exitCode=$taskProcess.ExitCode;tooltipOnly=[bool]$TooltipOnly;preparedOnly=[bool]$PreparedOnly;motionOnly=[bool]$MotionOnly;settingsOnly=[bool]$SettingsOnly;longIdleSeconds=$LongIdleSeconds;expectWarmMenu=[bool]$ExpectWarmMenu;useLauncher=[bool]$UseLauncher;shortPath=[bool]$ShortPath;sourceBinary=$taskBinary;binary=$taskStart.FileName;clientSha256=(Get-FileHash -LiteralPath (Join-Path $taskBinary 'Jinnangdai.Client.dll') -Algorithm SHA256).Hash} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskData 'launch-result.json') -Encoding UTF8
$taskReport = Join-Path $taskData 'report/result.txt'
if (-not (Test-Path -LiteralPath $taskReport)) { throw ('No report; exit=' + $taskProcess.ExitCode) }
Get-Content -LiteralPath $taskReport -Encoding UTF8
if ($taskProcess.ExitCode -ne 0 -or (Get-Content -LiteralPath $taskReport -Raw) -notmatch '(HERO_SETTINGS_PASSED|TOOLTIP_ONLY_PASSED|PREPARED_ONLY_PASSED|HERO_MOTION_PASSED|SETTINGS_ONLY_PASSED|LONG_IDLE_PASSED)') { throw ('Native interaction failed; evidence preserved at ' + $taskReport) }
