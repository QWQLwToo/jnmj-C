param(
    [Parameter(Mandatory)][string]$PackageDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_-]+$')][string]$Name,
    [ValidateRange(600,3600)][int]$Seconds = 600,
    [ValidateRange(5,60)][int]$IntervalSeconds = 10,
    [switch]$RequestNormalClose,
    [string]$OutputRoot = ''
)

$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$package = [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $PackageDirectory).ProviderPath)
$manifest = Join-Path $package 'release-manifest.json'
$launcherPath = Join-Path $package 'Jinnangdai.exe'
$clientPath = Join-Path $package 'Jinnangdai.Client.exe'
if (!(Test-Path -LiteralPath $manifest -PathType Leaf) -or
    !(Test-Path -LiteralPath $launcherPath -PathType Leaf) -or
    !(Test-Path -LiteralPath $clientPath -PathType Leaf)) {
    throw 'A complete isolated Release package is required.'
}
$formalOutput = [IO.Path]::GetFullPath((Join-Path $repo 'dist-win-x64')).TrimEnd('\')
if ($package.TrimEnd('\').Equals($formalOutput, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use an isolated Release package directory, never the formal output.'
}
$packager = Join-Path $repo 'src-csharp/Jinnangdai.Packager/bin/x64/Release/net8.0-windows10.0.19041.0/Jinnangdai.Packager.exe'
if (!(Test-Path -LiteralPath $packager -PathType Leaf)) { throw 'Release package validator is missing.' }
& $packager --validate-release $package
if ($LASTEXITCODE -ne 0) { throw 'Isolated Release package validation failed.' }

if (!$OutputRoot) { $OutputRoot = Join-Path $repo ('artifacts/startup-runtime-step2-release-20261212/' + $Name) }
$output = [IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $output) { throw "Evidence already exists; choose a fresh path: $output" }
$dataRoot = Join-Path $output 'data'
New-Item -ItemType Directory -Path $dataRoot -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $dataRoot '.diagnostic-sandbox'), 'Isolated release soak; no account data.')

$binary = [ordered]@{}
foreach ($path in @($launcherPath, $clientPath)) {
    $info = Get-Item -LiteralPath $path
    $hash = Get-FileHash -LiteralPath $path -Algorithm SHA256
    $binary[$info.Name] = [ordered]@{ bytes=$info.Length; sha256=$hash.Hash }
}
$version = (Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).Version
$start = [Diagnostics.ProcessStartInfo]::new($launcherPath)
$start.UseShellExecute = $false
$start.CreateNoWindow = $false
$start.WorkingDirectory = $package
$environment = $start.EnvironmentVariables
$environment['JND_DATA_ROOT'] = $dataRoot
$environment['JND_INSTALL_DIRECTORY'] = $package
$launcher = [Diagnostics.Process]::Start($start)
$launchClock = [Diagnostics.Stopwatch]::StartNew()
$clientPid = 0
# The launcher publishes launcher-child.json only in diagnostic mode. Discover
# its ordinary child without turning on response fixtures or automatic shutdown.
while (!$clientPid -and !$launcher.HasExited -and $launchClock.Elapsed.TotalSeconds -lt 45) {
    $children = @(Get-CimInstance -ClassName Win32_Process -Filter ("ParentProcessId={0} AND Name='Jinnangdai.Client.exe'" -f $launcher.Id))
    foreach ($child in $children) {
        if (!$child.ExecutablePath -or $child.CommandLine -match '--migrate-install-assets') { continue }
        if ($child.CreationDate.ToUniversalTime() -lt $launcher.StartTime.ToUniversalTime()) { continue }
        if ((Get-FileHash -LiteralPath $child.ExecutablePath -Algorithm SHA256).Hash -ne $binary['Jinnangdai.Client.exe'].sha256) {
            throw 'Launcher child binary differs from the validated Release package.'
        }
        $clientPid = [int]$child.ProcessId
        break
    }
    Start-Sleep -Milliseconds 100
}
if (!$clientPid) {
    throw "Release launcher child was not discovered; PID=$($launcher.Id), output=$output"
}
$clientProcess = Get-Process -Id $clientPid -ErrorAction Stop
$clientStartedUtc = $clientProcess.StartTime.ToUniversalTime()
$clock = [Diagnostics.Stopwatch]::StartNew()

function Get-ProcessSnapshot([int]$LauncherPid, [int]$ClientPid, [long]$ElapsedMilliseconds) {
    $rows = @(Get-CimInstance -ClassName Win32_Process -Property ProcessId,ParentProcessId,Name,CommandLine)
    $ids = [Collections.Generic.HashSet[int]]::new()
    [void]$ids.Add($LauncherPid)
    [void]$ids.Add($ClientPid)
    do {
        $changed = $false
        foreach ($row in $rows) {
            if ($ids.Contains([int]$row.ParentProcessId) -and $ids.Add([int]$row.ProcessId)) { $changed = $true }
        }
    } while ($changed)
    $processes = [Collections.Generic.List[object]]::new()
    $private = [long]0; $working = [long]0; $handles = 0; $threads = 0; $cpu = [double]0
    foreach ($row in $rows) {
        if (!$ids.Contains([int]$row.ProcessId)) { continue }
        try {
            $process = Get-Process -Id ([int]$row.ProcessId) -ErrorAction Stop
            $role = 'native-child'
            if ($process.Id -eq $LauncherPid) { $role = 'launcher' }
            elseif ($process.Id -eq $ClientPid) { $role = 'client' }
            elseif ($row.Name -ieq 'msedgewebview2.exe') {
                if ($row.CommandLine -match '--type=renderer') { $role = 'renderer' }
                elseif ($row.CommandLine -match '--type=gpu-process') { $role = 'gpu' }
                elseif ($row.CommandLine -match '--type=utility') { $role = 'utility' }
                else { $role = 'browser' }
            }
            $private += $process.PrivateMemorySize64
            $working += $process.WorkingSet64
            $handles += $process.HandleCount
            $threads += $process.Threads.Count
            $cpu += $process.TotalProcessorTime.TotalMilliseconds
            $processes.Add([ordered]@{ pid=$process.Id; role=$role; privateBytes=$process.PrivateMemorySize64;
                startedUtcTicks=$process.StartTime.ToUniversalTime().Ticks; cpuMs=[Math]::Round($process.TotalProcessorTime.TotalMilliseconds,3);
                workingSetBytes=$process.WorkingSet64; handles=$process.HandleCount; threads=$process.Threads.Count })
        } catch { }
    }
    [ordered]@{ elapsedMilliseconds=$ElapsedMilliseconds; processCount=$processes.Count; privateBytes=$private;
        workingSetBytes=$working; handles=$handles; threads=$threads; cpuMs=[Math]::Round($cpu, 3); processes=@($processes) }
}

$samples = [Collections.Generic.List[object]]::new()
$firstSample = Get-ProcessSnapshot $launcher.Id $clientPid $clock.ElapsedMilliseconds
$samples.Add($firstSample)
$minimumDuration = [TimeSpan]::FromSeconds($Seconds)
$maximumDuration = [TimeSpan]::FromSeconds($Seconds + 900)
$clientExitedAt = $null
$minimumReachedAnnounced = $false
$emptyTreeSamples = 0
$normalCloseRequested = $false
$normalCloseAccepted = $null
Write-Host ("Release soak started: version={0}, pid={1}, interval={2}s, minimum={3}s" -f $version,$clientPid,$IntervalSeconds,$Seconds)
while ($clock.Elapsed -lt $maximumDuration) {
    $client = Get-Process -Id $clientPid -ErrorAction SilentlyContinue
    if ((!$client -or $client.StartTime.ToUniversalTime() -ne $clientStartedUtc) -and $null -eq $clientExitedAt) { $clientExitedAt = $clock.Elapsed }
    $sample = Get-ProcessSnapshot $launcher.Id $clientPid $clock.ElapsedMilliseconds
    $samples.Add($sample)
    if ($null -ne $clientExitedAt) {
        if ($sample.processCount -eq 0) { $emptyTreeSamples++ } else { $emptyTreeSamples = 0 }
        if ($emptyTreeSamples -ge 2) { break }
    }
    $snapshot = [ordered]@{ classification='Release portable package; native process tree; not an input-to-frame measurement';
        version=$version; launcherPid=$launcher.Id; clientPid=$clientPid; elapsedSeconds=[Math]::Round($clock.Elapsed.TotalSeconds,3);
        intervalSeconds=$IntervalSeconds; samples=@($samples) }
    [IO.File]::WriteAllText((Join-Path $output 'resource-samples.json'), ($snapshot | ConvertTo-Json -Depth 6))
    if ($clock.Elapsed.TotalSeconds -ge $Seconds -and !$clientExitedAt -and !$minimumReachedAnnounced) {
        Write-Host ("Minimum elapsed reached ({0}s); close the app normally after the final keyboard/window checks." -f [Math]::Floor($clock.Elapsed.TotalSeconds))
        $minimumReachedAnnounced = $true
    }
    if ($RequestNormalClose -and $clock.Elapsed -ge $minimumDuration -and $null -eq $clientExitedAt -and !$normalCloseRequested) {
        $normalCloseRequested = $true
        if ($client.StartTime.ToUniversalTime() -ne $clientStartedUtc) { throw 'Client identity changed before normal shutdown request.' }
        # WM_CLOSE to the validated process, never TerminateProcess. A dialog or
        # rejected close remains observable and cannot be counted as cleanup.
        $normalCloseAccepted = $clientProcess.CloseMainWindow()
        Write-Host ("Normal close requested: accepted={0}; waiting for actual process-tree exit." -f $normalCloseAccepted)
    }
    if ($clock.Elapsed.TotalSeconds -gt 0 -and ([int]$clock.Elapsed.TotalSeconds % 30) -lt $IntervalSeconds) {
        Write-Host ("elapsed={0}s processes={1} privateMiB={2} handles={3} threads={4}" -f
            [Math]::Floor($clock.Elapsed.TotalSeconds),$sample.processCount,[Math]::Round($sample.privateBytes/1MB,1),$sample.handles,$sample.threads)
    }
    Start-Sleep -Seconds $IntervalSeconds
}
$activeSamples = @($samples | Where-Object { @($_.processes | Where-Object { $_.role -eq 'client' }).Count -eq 1 })
$lastActiveSample = @($activeSamples | Select-Object -Last 1)[0]
$firstSteadySample = @($activeSamples | Where-Object { $_.elapsedMilliseconds -ge 60000 } | Select-Object -First 1)[0]
$afterShutdownSample = Get-ProcessSnapshot $launcher.Id $clientPid $clock.ElapsedMilliseconds
$samples.Add($afterShutdownSample)
$snapshot = [ordered]@{ classification='Release portable package; native process tree; not an input-to-frame measurement';
    version=$version; launcherPid=$launcher.Id; clientPid=$clientPid; elapsedSeconds=[Math]::Round($clock.Elapsed.TotalSeconds,3);
    intervalSeconds=$IntervalSeconds; samples=@($samples) }
[IO.File]::WriteAllText((Join-Path $output 'resource-samples.json'), ($snapshot | ConvertTo-Json -Depth 6))
$client = Get-Process -Id $clientPid -ErrorAction SilentlyContinue
$clientExitCode = if ($clientProcess.HasExited) { $clientProcess.ExitCode } else { $null }
$launcherExitCode = if ($launcher.WaitForExit(5000)) { $launcher.ExitCode } else { $null }
$outcome = if ($clientExitedAt -and $clientExitedAt -ge $minimumDuration -and $afterShutdownSample.processCount -eq 0) { 'closed-after-minimum' }
    elseif ($client) { 'still-open-at-watchdog' } else { 'closed-too-early' }

$logRoot = Join-Path $dataRoot 'local/logs'
$moduleMarkers = [Collections.Generic.List[object]]::new()
if (Test-Path -LiteralPath $logRoot) {
    foreach ($file in Get-ChildItem -LiteralPath $logRoot -Filter 'client.log*' -File) {
        foreach ($line in [IO.File]::ReadLines($file.FullName)) {
            if ($line -match '\[(startup-module-ready|startup-handoff|startup-surface-interactive)\]') {
                $category = $Matches[1]
                if ($line -match 'module=([A-Za-z0-9_.-]+)') { $value = $Matches[1] }
                elseif ($line -match 'elapsedMs=(\d+)') { $value = $Matches[1] }
                else { $value = 'observed' }
                $moduleMarkers.Add([ordered]@{ category=$category; value=$value; line=$line })
            }
        }
    }
}
$tmpRoot = Join-Path $package '.tmp'
$leftoverCache = if (Test-Path -LiteralPath $tmpRoot) { @(Get-ChildItem -LiteralPath $tmpRoot -Force -Recurse -ErrorAction SilentlyContinue | ForEach-Object {
    [ordered]@{ relativePath=$_.FullName.Substring($package.Length).TrimStart('\'); bytes=$(if ($_.PSIsContainer) { 0 } else { $_.Length }) }
}) } else { @() }
$clientProcess.Refresh()
if (!$clientProcess.HasExited) {
    # The process tree can disappear between CIM snapshots and Process state
    # refresh. Wait on the original process handle before reading its exit code.
    [void]$clientProcess.WaitForExit(10000)
    $clientProcess.Refresh()
}
$clientProcessExited = $clientProcess.HasExited
$clientExitCode = if ($clientProcessExited) { $clientProcess.ExitCode } else { $null }
$clientExitStatus = if ($null -eq $clientExitCode) { 'unknown' }
    elseif ($clientExitCode -eq 0) { 'zero' }
    else { 'non-zero' }
$closeMethod = if ($normalCloseRequested) { 'script-requested-main-window-WM_CLOSE' }
    elseif ($null -ne $clientExitedAt -and $clientExitedAt -lt $minimumDuration) { 'early-exit-before-manual-close-prompt' }
    elseif ($null -ne $clientExitedAt -and $minimumReachedAnnounced) { 'window-closed-after-minimum-prompt; actor-not-instrumented' }
    elseif ($null -ne $clientExitedAt) { 'window-closed-before-minimum-prompt' }
    else { 'still-running-at-watchdog' }
$payloadLock = Get-Content -LiteralPath (Join-Path $repo 'csharp-components.lock.json') -Raw | ConvertFrom-Json
$payloadCheck = foreach ($component in $payloadLock.components) {
    $path = Join-Path $repo $component.file
    $actual = Get-Item -LiteralPath $path
    [ordered]@{ component=$component.component; expectedBytes=$component.bytes; actualBytes=$actual.Length;
        expectedSha256=$component.sha256; actualSha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
}
$record = [ordered]@{ name=$Name; startedUtc=$clientStartedUtc.ToString('o');
    endedUtc=[DateTimeOffset]::UtcNow.ToString('o'); elapsedSeconds=[Math]::Round($clock.Elapsed.TotalSeconds,3);
    package=$package; version=$version; binaries=$binary; launcherPid=$launcher.Id; clientPid=$clientPid;
    outcome=$outcome; clientExitCode=$clientExitCode; clientExitStatus=$clientExitStatus; launcherExitCode=$launcherExitCode;
    clientProcessHandleSignaled=$clientProcessExited;
    closeMethod=$closeMethod;
    normalCloseRequested=$normalCloseRequested; normalCloseAccepted=$normalCloseAccepted;
    first=$firstSample; firstSteady=$firstSteadySample; finalActive=$lastActiveSample; afterShutdown=$afterShutdownSample; sampleCount=$samples.Count;
    moduleMarkers=@($moduleMarkers); installTmpRemaining=@($leftoverCache); installTmpRootExists=(Test-Path -LiteralPath $tmpRoot);
    installTmpClean=(!(Test-Path -LiteralPath $tmpRoot));
    payloadLockChecks=@($payloadCheck); classification='Unmodified Release portable package, fresh user data root, normal startup, no --diagnostic-startup.' }
[IO.File]::WriteAllText((Join-Path $output 'launch-result.json'), ($record | ConvertTo-Json -Depth 8))
if ($outcome -ne 'closed-after-minimum') { throw "Release soak outcome=$outcome; evidence=$output" }
if ($null -ne $clientExitCode -and $clientExitCode -ne 0) { throw "Release client exited with code $clientExitCode; evidence=$output" }
if ($null -eq $launcherExitCode -or $launcherExitCode -ne 0) { throw "Release launcher exit was not successful; evidence=$output" }
if (!$record.installTmpClean) { throw "Session cache directory remains after normal shutdown; evidence=$output" }
$resultLabel = if ($clientExitStatus -eq 'unknown') { 'RELEASE_SOAK_COMPLETED' } else { 'RELEASE_SOAK_PASSED' }
Write-Output ("{0} elapsed={1}s samples={2} steadyPrivateMiB={3}->{4} handles={5}->{6} threads={7}->{8} clientExitStatus={9} launcherExitCode={10} installTmpClean={11} evidence={12}" -f
    $resultLabel,$record.elapsedSeconds,$record.sampleCount,[Math]::Round($firstSteadySample.privateBytes/1MB,1),[Math]::Round($lastActiveSample.privateBytes/1MB,1),
    $firstSteadySample.handles,$lastActiveSample.handles,$firstSteadySample.threads,$lastActiveSample.threads,$clientExitStatus,$launcherExitCode,$record.installTmpClean,$output)
