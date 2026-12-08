param(
    [Parameter(Mandatory)][string]$PackageDirectory,
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$RuntimeDirectory = 'C:\Program Files (x86)\Microsoft\EdgeWebView\Application\159.0.4402.43',
    [int]$Rounds = 3,
    [int]$Seconds = 30,
    [string]$Classification = 'Synthetic isolated packaged baseline; not 16 GB hardware and not a build of the current dirty source tree.',
    [switch]$IncludeMembers
)
$ErrorActionPreference = 'Stop'
$package = (Resolve-Path -LiteralPath $PackageDirectory).ProviderPath
$output = [IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $output) { throw 'Use a new output directory to preserve evidence.' }
if ($Rounds -lt 1 -or $Rounds -gt 10 -or $Seconds -lt 12 -or $Seconds -gt 600) { throw 'Invalid measurement duration.' }
if (-not (Test-Path -LiteralPath (Join-Path $RuntimeDirectory 'msedgewebview2.exe'))) { throw 'Pinned WebView2 runtime is unavailable.' }
foreach ($name in @('Jinnangdai.exe', 'Jinnangdai.Client.dll', 'Jinnangdai.Resources.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $package $name))) { throw ('Missing package file: ' + $name) }
}
New-Item -ItemType Directory -Path $output | Out-Null
$os = Get-CimInstance Win32_OperatingSystem
$system = Get-CimInstance Win32_ComputerSystem
$cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
$hashes = @('Jinnangdai.exe', 'Jinnangdai.Client.dll', 'Jinnangdai.Common.dll', 'Jinnangdai.Resources.dll', 'release-manifest.json') | ForEach-Object {
    if (Test-Path -LiteralPath (Join-Path $package $_)) {
        Get-FileHash -LiteralPath (Join-Path $package $_) -Algorithm SHA256 | Select-Object @{Name='File';Expression={[IO.Path]::GetFileName($_.Path)}}, Hash
    }
}
[ordered]@{
    capturedAt = (Get-Date).ToString('o'); os = $os.Caption; osVersion = $os.Version; build = $os.BuildNumber
    physicalBytes = $system.TotalPhysicalMemory; freePhysicalKiB = $os.FreePhysicalMemory
    logicalProcessors = $system.NumberOfLogicalProcessors; cpu = $cpu.Name
    packageDirectory = $package; packageHashes = @($hashes); runtimeDirectory = $RuntimeDirectory
    rounds = $Rounds; seconds = $Seconds; tabs = 1; scripts = 'none'; gpu = $true
    classification = $Classification
    method = '1 second requested interval, actual monotonic intervals; root client plus observed descendants and live launcher. Working sets can double-count shared pages. WM_NULL is message-pump response, not control interaction latency. First CPU sample per PID is excluded. No memory trimming.'
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'environment.json') -Encoding UTF8
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class BaselineWindowProbe {
    [DllImport("user32.dll", SetLastError=true)]
    public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
}
'@
for ($round = 1; $round -le $Rounds; $round++) {
    $run = Join-Path $output ('run-' + $round)
    $data = Join-Path $run 'data'
    New-Item -ItemType Directory -Path $data | Out-Null
    'Isolated synthetic measurement; no production accounts.' | Set-Content -LiteralPath (Join-Path $data '.diagnostic-sandbox') -Encoding UTF8
    @{Restore=$false;Manager=$false;AutoUpdateBuiltInPlugins=$false;HardwareAccelerationEnabled=$true;LastEntry='guanfu';UiStyle='HeroUI';ConfirmClose=$true} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $data 'shell-settings.json') -Encoding UTF8
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = Join-Path $package 'Jinnangdai.exe'
    $start.Arguments = '--diagnostic-startup'
    $start.WorkingDirectory = $package
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.EnvironmentVariables['JND_DATA_ROOT'] = $data
    $start.EnvironmentVariables['JND_WEBVIEW_RUNTIME'] = $RuntimeDirectory
    $start.EnvironmentVariables['JND_INJECTION'] = 'none'
    $start.EnvironmentVariables['JND_GPU'] = '1'
    $start.EnvironmentVariables['JND_TABS'] = '1'
    $start.EnvironmentVariables['JND_SECONDS'] = [string]$Seconds
    $start.EnvironmentVariables['JND_POPUP_CYCLES'] = '0'
    $start.EnvironmentVariables['JND_FRAME_CYCLES'] = '0'
    $start.EnvironmentVariables['JND_WINDOW_CYCLES'] = '0'
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $launcher = [Diagnostics.Process]::Start($start)
    $identityPath = Join-Path $data 'launcher-child.json'
    while (-not (Test-Path -LiteralPath $identityPath) -and -not $launcher.HasExited -and $watch.Elapsed.TotalSeconds -lt 25) { Start-Sleep -Milliseconds 50 }
    if (-not (Test-Path -LiteralPath $identityPath)) { throw ('Launcher identity unavailable: ' + $run) }
    $identity = Get-Content -LiteralPath $identityPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $clientId = [int]$identity.pid
    $known = @{$clientId=$true}
    $previousCpu = @{}
    $previousTime = $watch.Elapsed.TotalMilliseconds
    $samples = New-Object 'System.Collections.Generic.List[object]'
    Write-Output ('Round ' + $round + ': isolated client PID ' + $clientId)
    while (-not $launcher.HasExited -and $watch.Elapsed.TotalSeconds -lt ($Seconds + 90)) {
        $tree = if ($IncludeMembers) { @(Get-CimInstance Win32_Process | Select-Object ProcessId,ParentProcessId,CommandLine) } else { @(Get-CimInstance Win32_Process | Select-Object ProcessId,ParentProcessId) }
        do {
            $added = $false
            foreach ($item in $tree) {
                $candidate = [int]$item.ProcessId
                if ($known.ContainsKey([int]$item.ParentProcessId) -and -not $known.ContainsKey($candidate)) { $known[$candidate]=$true; $added=$true }
            }
        } while ($added)
        $ids = @($tree | Where-Object {$known.ContainsKey([int]$_.ProcessId)} | ForEach-Object {[int]$_.ProcessId})
        if (-not $launcher.HasExited) { $ids += $launcher.Id }
        $working = 0L; $private = 0L; $cpuDelta = 0.0; $alive = @(); $members = @()
        foreach ($processId in ($ids | Select-Object -Unique)) {
            try {
                $process = Get-Process -Id $processId -ErrorAction Stop
                $used = $process.TotalProcessorTime.TotalMilliseconds
                $memberCpuDelta = if ($previousCpu.ContainsKey($processId)) { [Math]::Max(0, $used - $previousCpu[$processId]) } else { 0.0 }
                $cpuDelta += $memberCpuDelta
                $previousCpu[$processId] = $used
                $working += $process.WorkingSet64; $private += $process.PrivateMemorySize64; $alive += $processId
                if ($IncludeMembers) {
                    $command = ($tree | Where-Object { [int]$_.ProcessId -eq $processId } | Select-Object -First 1).CommandLine
                    $role = if ($command -match '--type=([a-zA-Z0-9_-]+)') { $Matches[1] } elseif ($process.ProcessName -eq 'msedgewebview2') { 'browser' } else { 'native' }
                    $members += [pscustomobject]@{pid=$processId;name=$process.ProcessName;role=$role;privateBytes=$process.PrivateMemorySize64;workingSetBytes=$process.WorkingSet64;cpuDeltaMs=$memberCpuDelta}
                }
            } catch [Microsoft.PowerShell.Commands.ProcessCommandException] { }
        }
        $now = $watch.Elapsed.TotalMilliseconds
        $interval = $now - $previousTime
        $previousTime = $now
        $responseMs = $null; $responsive = $null
        $clientProcess = Get-Process -Id $clientId -ErrorAction SilentlyContinue
        if ($clientProcess -and $clientProcess.MainWindowHandle -ne [IntPtr]::Zero) {
            $reply = [IntPtr]::Zero; $probe = [Diagnostics.Stopwatch]::StartNew()
            $responsive = [BaselineWindowProbe]::SendMessageTimeout($clientProcess.MainWindowHandle, 0, [IntPtr]::Zero, [IntPtr]::Zero, 3, 1000, [ref]$reply) -ne [IntPtr]::Zero
            $responseMs = $probe.Elapsed.TotalMilliseconds
        }
        $samples.Add([pscustomobject]@{elapsedMs=[Math]::Round($now,2);intervalMs=[Math]::Round($interval,2);pids=@($alive);processCount=$alive.Count;members=$members;workingSetBytes=$working;privateBytes=$private;cpuDeltaMs=$cpuDelta;cpuOneCorePercent=$(if($interval -gt 0){100*$cpuDelta/$interval}else{$null});wmNullMs=$responseMs;responsive=$responsive})
        Start-Sleep -Milliseconds 1000
    }
    $samples | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'samples.json') -Encoding UTF8
    if (-not $launcher.HasExited) { throw ('Isolated client did not exit; do not terminate unrelated processes. PID=' + $clientId) }
    $launcher.WaitForExit()
    $resultPath = Join-Path $data 'diagnostic-result.json'
    $result = if (Test-Path -LiteralPath $resultPath) {Get-Content -LiteralPath $resultPath -Encoding UTF8 -Raw | ConvertFrom-Json} else {$null}
    [ordered]@{round=$round;launcherPid=$launcher.Id;clientPid=$clientId;exitCode=$launcher.ExitCode;wallMs=$watch.ElapsedMilliseconds;result=$result} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'run.json') -Encoding UTF8
    if ($launcher.ExitCode -ne 0 -or -not $result.passed) { throw ('Diagnostic fixture failed: ' + $run) }
    Write-Output ('Round ' + $round + ': passed; ' + $samples.Count + ' external samples; startupMs=' + $result.startupMs)
}
Write-Output ('Evidence: ' + $output)
