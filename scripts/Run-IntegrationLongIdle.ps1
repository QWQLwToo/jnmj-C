param(
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Name,
    [ValidateRange(600,900)][int]$Seconds = 600,
    [ValidateRange(5,60)][int]$IntervalSeconds = 10
)
$ErrorActionPreference = 'Stop'
$reviewRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$reviewOutput = Join-Path $reviewRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $reviewOutput) { throw 'Use a fresh evidence name; existing evidence is preserved.' }
$reviewExe = Join-Path $reviewRoot 'src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0/Jinnangdai.Client.exe'
if (!(Test-Path -LiteralPath $reviewExe)) { throw ('Missing built Debug client: ' + $reviewExe) }
$reviewHash = (Get-FileHash -LiteralPath $reviewExe -Algorithm SHA256).Hash
New-Item -ItemType Directory -Path $reviewOutput | Out-Null
New-Item -ItemType File -Path (Join-Path $reviewOutput '.diagnostic-sandbox') | Out-Null

$reviewStart = [Diagnostics.ProcessStartInfo]::new()
$reviewStart.FileName = $reviewExe
$reviewStart.Arguments = '--hero-settings-smoke --diagnostic-startup'
$reviewStart.UseShellExecute = $false
$reviewStart.CreateNoWindow = $true
$reviewStart.EnvironmentVariables['JND_DATA_ROOT'] = $reviewOutput
$reviewStart.EnvironmentVariables['JND_HERO_LONG_IDLE_SECONDS'] = [string]$Seconds
$reviewStart.EnvironmentVariables['JND_HERO_LONG_IDLE_EXPECT_WARM'] = '1'
$reviewProcess = [Diagnostics.Process]::Start($reviewStart)
$reviewClock = [Diagnostics.Stopwatch]::StartNew()
$reviewSamples = [Collections.Generic.List[object]]::new()

function Get-ReviewProcessTree([int]$RootPid) {
    $rows = @(Get-CimInstance -ClassName Win32_Process -Property ProcessId,ParentProcessId,Name,CommandLine)
    $ids = [Collections.Generic.HashSet[int]]::new()
    [void]$ids.Add($RootPid)
    do {
        $changed = $false
        foreach ($row in $rows) {
            if ($ids.Contains([int]$row.ParentProcessId) -and $ids.Add([int]$row.ProcessId)) { $changed = $true }
        }
    } while ($changed)
    foreach ($row in $rows) {
        if (!$ids.Contains([int]$row.ProcessId)) { continue }
        $role = 'child'
        if ([int]$row.ProcessId -eq $RootPid) { $role = 'native' }
        elseif ($row.Name -ieq 'msedgewebview2.exe') {
            if ($row.CommandLine -match '--type=renderer') { $role = 'renderer' }
            elseif ($row.CommandLine -match '--type=gpu-process') { $role = 'gpu' }
            elseif ($row.CommandLine -match '--type=utility') { $role = 'utility' }
            else { $role = 'browser' }
        }
        try {
            $process = Get-Process -Id ([int]$row.ProcessId) -ErrorAction Stop
            [ordered]@{ pid=$process.Id; role=$role; privateBytes=$process.PrivateMemorySize64;
                workingSetBytes=$process.WorkingSet64; handles=$process.HandleCount;
                threads=$process.Threads.Count; cpuMs=[Math]::Round($process.TotalProcessorTime.TotalMilliseconds, 3) }
        } catch { }
    }
}

while (!$reviewProcess.HasExited) {
    $reviewSample = [ordered]@{ at=[DateTimeOffset]::Now.ToString('o'); elapsedSeconds=[Math]::Round($reviewClock.Elapsed.TotalSeconds, 3);
        processes=@(Get-ReviewProcessTree $reviewProcess.Id) }
    $reviewSamples.Add($reviewSample)
    [ordered]@{ classification='Debug diagnostic process tree; not a B1/C performance certification'; samples=@($reviewSamples); intervalSeconds=$IntervalSeconds } |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $reviewOutput 'resource-samples.json') -Encoding UTF8
    if ($reviewClock.Elapsed.TotalSeconds -gt ($Seconds + 180)) { throw 'Long-idle process exceeded its bounded observation window; inspect the sandbox before retrying.' }
    [void]$reviewProcess.WaitForExit($IntervalSeconds * 1000)
}
$reviewProcess.Refresh()
$reviewResultPath = Join-Path $reviewOutput 'report/long-idle-result.json'
$reviewTextPath = Join-Path $reviewOutput 'report/result.txt'
if (!(Test-Path -LiteralPath $reviewTextPath)) { throw ('Smoke exited ' + $reviewProcess.ExitCode + ' without a report.') }
$reviewText = Get-Content -Raw -Encoding UTF8 -LiteralPath $reviewTextPath
Write-Output $reviewText
if ($reviewProcess.ExitCode -ne 0 -or $reviewText -notmatch 'LONG_IDLE_PASSED' -or $reviewText -match 'FAILED' -or !(Test-Path -LiteralPath $reviewResultPath)) {
    throw ('Long-idle smoke failed. Review ' + $reviewOutput)
}
$reviewLong = Get-Content -Raw -Encoding UTF8 -LiteralPath $reviewResultPath | ConvertFrom-Json
if ($reviewLong.seconds -lt $Seconds -or $reviewLong.timerAccelerated -or !$reviewLong.retained -or !$reviewLong.suspended -or !$reviewLong.reused) {
    throw ('Long-idle lifecycle assertions did not pass. Review ' + $reviewOutput)
}
[ordered]@{ pid=$reviewProcess.Id; exitCode=$reviewProcess.ExitCode; longIdleSeconds=$Seconds;
    expectWarmMenu=$true; binary=$reviewExe; clientSha256=$reviewHash; sampleCount=$reviewSamples.Count;
    intervalSeconds=$IntervalSeconds; classification='Integrated Debug diagnostic smoke only; UI bridge-to-HWND readiness, not physical input latency or B1/C memory certification' } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $reviewOutput 'launch-result.json') -Encoding UTF8
Write-Output ('Long-idle evidence captured at ' + $reviewOutput)
