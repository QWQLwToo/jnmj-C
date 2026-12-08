param([switch]$AllowIncomplete)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$root = Join-Path $repo 'artifacts/native-stability'
function Read-Json([string]$path) { Get-Content -LiteralPath $path -Raw | ConvertFrom-Json }
function Get-Run([string]$name, [int]$seconds) {
    $directory = Join-Path $root $name
    $events = @(Get-Content -LiteralPath (Join-Path $directory 'events.jsonl') | ForEach-Object { $_ | ConvertFrom-Json })
    $result = if (Test-Path -LiteralPath (Join-Path $directory 'result.json')) { Read-Json (Join-Path $directory 'result.json') }
    $monitor = if (Test-Path -LiteralPath (Join-Path $directory 'monitor.json')) { Read-Json (Join-Path $directory 'monitor.json') }
    $passed = $null -ne $result -and $result.passed -and $null -ne $monitor -and $monitor.ExitCode -eq 0 -and $monitor.NativeCrashEvents.Count -eq 0 -and $result.duration -ge $seconds
    if (-not $passed -and -not $AllowIncomplete) { throw "Long run is incomplete or failed: $name" }
    $samples = @($events | Where-Object stage -eq 'sample' | ForEach-Object { $_.detail })
    $warm = @($samples | Where-Object ElapsedMilliseconds -ge 120000)
    if ($warm.Count -eq 0) { $warm = $samples }
    $head = @($warm | Select-Object -First 6)
    $tail = @($warm | Select-Object -Last 6)
    $first = ($head | Measure-Object PrivateBytes -Average).Average
    $last = ($tail | Measure-Object PrivateBytes -Average).Average
    [pscustomobject]@{
        Name=$name; Passed=$passed; RequiredSeconds=$seconds; Runtime=$result.runtime;
        ElapsedSeconds=[Math]::Round($events[-1].elapsedMs / 1000.0, 2);
        Reopenings=@($events | Where-Object stage -eq 'reopened').Count;
        HeartbeatChecks=@($events | Where-Object stage -eq 'heartbeat').Count;
        ProcessFailures=@($events | Where-Object stage -eq 'process-failed').Count;
        HostExitCode=$monitor.ExitCode; NativeCrashEvents=$monitor.NativeCrashEvents.Count;
        StartupMilliseconds=$result.startupMs;
        PrivateBytesMin=($samples | Measure-Object PrivateBytes -Minimum).Minimum;
        PrivateBytesMax=($samples | Measure-Object PrivateBytes -Maximum).Maximum;
        PrivateBytesLast=$samples[-1].PrivateBytes;
        WorkingSetLast=$samples[-1].WorkingSet;
        WarmFirstMean=$first; WarmLastMean=$last;
        WarmChangePercent=if ($first -gt 0) { [Math]::Round(100 * ($last - $first) / $first, 2) } else { $null };
        Samples=$samples
    }
}
function Get-Benchmark([string]$name) {
    $log = Join-Path $root ($name + '.log')
    $ok = Get-Content -LiteralPath $log | Where-Object { $_ -like 'MULTITAB_OK *' } | Select-Object -Last 1
    if (-not $ok) { throw "Synthetic benchmark is incomplete: $name" }
    $saved = Join-Path $root ($name + '.json')
    if (-not (Test-Path -LiteralPath $saved)) { Copy-Item -LiteralPath $ok.Substring('MULTITAB_OK '.Length) -Destination $saved }
    $data = Read-Json $saved
    if ($data.failures.Count -gt 0) { throw "Synthetic benchmark failed: $name" }
    $tail = @($data.samples | Select-Object -Last 10)
    $ready = Get-Content -LiteralPath $log | Where-Object { $_ -like 'MULTITAB_READY *' } | Select-Object -Last 1
    $runtime = ($ready.Substring('MULTITAB_READY '.Length) | ConvertFrom-Json).runtime
    [pscustomobject]@{Name=$name; Runtime=$runtime; StartupMilliseconds=$data.startupMs; PrivateBytesMean=($tail | Measure-Object PrivateBytes -Average).Average; Processes=$tail[-1].ProcessCount; Samples=$data.samples}
}
$long = @(Get-Run 'final-4-gpu-off-20min' 1200; Get-Run 'final-8-gpu-on-30min' 1800)
$benchmarks = @(Get-Benchmark 'baseline-8-legacy'; Get-Benchmark 'baseline-8-shared-concurrent'; Get-Benchmark 'baseline-8-shared-staggered')
$matrix = Read-Json (Join-Path $root 'verified-cycle-matrix.json')
$scripts = @(Get-Content -LiteralPath (Join-Path $root 'final-8-gpu-on-30min/events.jsonl') -TotalCount 2 | ForEach-Object { ($_ | ConvertFrom-Json).detail })
$artifacts = @(Get-Item -LiteralPath (Join-Path $repo 'installer_output/锦囊妙计_Setup_v1.0.3.exe'),(Join-Path $repo 'installer_output/锦囊妙计_免安装_v1.0.3.zip') | ForEach-Object { [pscustomobject]@{Name=$_.Name;Bytes=$_.Length;Sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash} })
[xml]$trx = Get-Content -LiteralPath (Join-Path $root 'test-results/release-tests.trx')
$testCounts = [ordered]@{}
foreach ($attribute in $trx.TestRun.ResultSummary.Counters.Attributes) { $testCounts[$attribute.Name] = [int]$attribute.Value }
$summary = [ordered]@{
    Generated=(Get-Date).ToString('o'); Completed=(@($long | Where-Object { -not $_.Passed }).Count -eq 0);
    Tests=$testCounts; LongRuns=$long; CycleMatrix=$matrix; Scripts=$scripts; SyntheticBenchmarks=$benchmarks;
    SnapshotClientSha256=(Get-FileHash -LiteralPath (Join-Path $root 'verified-final-host/Jinnangdai.Client.dll')).Hash;
    Artifacts=$artifacts;
    Limits=@('Temporary profiles and local fixtures; no authenticated game session or actual third-party authorization was exercised.','UI was verified at actual 150% DPI. Other requested DPI settings remain unverified.','2560 DIP uses an explicit layout width because this monitor limits native window tracking width.','Synthetic benchmark results are not a production game performance baseline.','Interrupted earlier long runs are excluded from completed results.')
}
$summary | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $root 'verification-summary.json') -Encoding utf8
[pscustomobject]$summary | Select-Object Generated,Completed,SnapshotClientSha256 | ConvertTo-Json
