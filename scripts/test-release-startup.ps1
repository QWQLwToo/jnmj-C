param(
    [string]$Name = 'startup',
    [ValidateSet('none','builtin','login','chess','both')][string]$Scripts = 'both',
    [string]$Runtime = '',
    [int]$Tabs = 1,
    [int]$Seconds = 8,
    [int]$PopupCycles = 0,
    [int]$FrameCycles = 0,
    [int]$WindowCycles = 0,
    [switch]$GpuOff,
    [switch]$Compatibility,
    [switch]$NoSupervisor,
    [switch]$ReproduceFrameDestroy,
    [switch]$Reopen,
    [string]$PackageDirectory = '',
    [string]$ScriptDirectory = ''
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
if ($Runtime) { $Runtime = (Resolve-Path -LiteralPath $Runtime).ProviderPath }
if (-not $PackageDirectory) { $PackageDirectory = Join-Path $repo 'dist-win-x64' }
if (-not $ScriptDirectory) { $ScriptDirectory = Join-Path $env:APPDATA 'jinnangdai-micro/plugins' }
$monitor = Join-Path $repo 'tools/StartupSupervisor/bin/Release/net8.0-windows/StartupSupervisor.exe'
if (-not $NoSupervisor -and -not (Test-Path -LiteralPath $monitor -PathType Leaf)) {
    throw 'Build tools/StartupSupervisor first, or explicitly use -NoSupervisor before launching.'
}
$output = Join-Path $repo ('artifacts/v103-repair/startup/' + $Name)
if (Test-Path -LiteralPath $output) { throw "Use a fresh test name: $output" }
$sandbox = Join-Path $output 'data'
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
Set-Content -LiteralPath (Join-Path $sandbox '.diagnostic-sandbox') -Value 'Isolated release startup; no production accounts.' -Encoding utf8
if ($Compatibility) {
    $runState = @{ Pid=0; CreationTicks=0; SessionId='fixture'; Completed=$true; Compatibility=$true; RecoveryOnly=$false }
    [IO.File]::WriteAllText((Join-Path $sandbox 'run-state.json'), ($runState | ConvertTo-Json -Compress))
}
$files = switch ($Scripts) { 'login' { @('1-4-8.user.js') } 'chess' { @('v2-0-4-1.user.js') } 'both' { @('1-4-8.user.js','v2-0-4-1.user.js') } default { @() } }
$index = if ($files.Count -gt 0) { @(Get-Content -LiteralPath (Join-Path $ScriptDirectory 'index.json') -Raw | ConvertFrom-Json) } else { @() }
$plugins = Join-Path $sandbox 'plugins'; New-Item -ItemType Directory -Path $plugins | Out-Null
$selected = @(); $fingerprints = @()
foreach ($file in $files) {
    $original = Join-Path $ScriptDirectory $file
    $id = $file -replace '\.user\.js$', ''
    $record = @($index | Where-Object { $_.Id -eq $id })
    if ($record.Count -ne 1) { throw "Missing script metadata: $id" }
    Copy-Item -LiteralPath $original -Destination (Join-Path $plugins $file)
    $selected += $record[0]
    $fingerprints += [pscustomobject]@{File=$file;Version=$record[0].Version;Sha256=(Get-FileHash -LiteralPath $original).Hash}
}
if ($ReproduceFrameDestroy) {
    # Synthetic fixture only: original installed userscripts remain untouched.
    @'
// ==UserScript==
// @name Synthetic iframe destruction reproduction
// @version 1.0.0
// @match https://web.sanguosha.com/*
// @run-at document-end
// @noframes
// @grant none
// ==/UserScript==
setTimeout(() => { const frame = document.querySelector('iframe'); if (frame) frame.remove(); }, 1500);
'@ | Set-Content -LiteralPath (Join-Path $plugins 'diagnostic-frame-remove.user.js') -Encoding utf8
    $selected += [pscustomobject]@{Id='diagnostic-frame-remove';Name='Synthetic iframe destruction reproduction';Version='1.0.0';Enabled=$true;UpdatedAt=1;Builtin=$false}
}
ConvertTo-Json -InputObject @($selected) -Depth 20 | Set-Content -LiteralPath (Join-Path $plugins 'index.json') -Encoding utf8
@{ Restore=$false;Manager=$false;AutoUpdateBuiltInPlugins=$false;HardwareAccelerationEnabled=(-not $GpuOff);LastEntry='guanfu';UiStyle='HeroUI';ConfirmClose=$true } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $sandbox 'shell-settings.json') -Encoding utf8
$start = [Diagnostics.ProcessStartInfo]::new((Join-Path $PackageDirectory 'Jinnangdai.exe'))
$start.UseShellExecute = $false; $start.CreateNoWindow = $true; $start.WorkingDirectory = $PackageDirectory
$start.Arguments = '--diagnostic-startup'
$environment = $start.EnvironmentVariables
$environment['JND_DATA_ROOT']=$sandbox; $environment['JND_WEBVIEW_RUNTIME']=$Runtime
$environment['JND_INJECTION']=$Scripts; $environment['JND_GPU']=$(if ($GpuOff) {'0'} else {'1'})
if ($ReproduceFrameDestroy) { $environment['JND_INJECTION']='both' }
$environment['JND_TABS']=[string]$Tabs; $environment['JND_SECONDS']=[string]$Seconds; $environment['JND_POPUP_CYCLES']=[string]$PopupCycles
$environment['JND_FRAME_CYCLES']=[string]$FrameCycles; $environment['JND_WINDOW_CYCLES']=[string]$WindowCycles
if ($Reopen) { $environment['JND_REOPEN']='1' }
$started = Get-Date
$process = [Diagnostics.Process]::Start($start)
$limit = [Math]::Max(120,$Seconds+$PopupCycles*15+$FrameCycles*10+$WindowCycles*3+90)
$clientIdentity = Join-Path $sandbox 'launcher-child.json'
$deadline = [Diagnostics.Stopwatch]::StartNew()
while (-not (Test-Path -LiteralPath $clientIdentity) -and -not $process.HasExited -and $deadline.Elapsed.TotalSeconds -lt 25) { Start-Sleep -Milliseconds 50 }
$supervisor = $null
if (-not $NoSupervisor -and (Test-Path -LiteralPath $clientIdentity)) {
    $client = Get-Content -LiteralPath $clientIdentity -Raw | ConvertFrom-Json
    $supervisor = Start-Process -FilePath $monitor -ArgumentList @([string]$client.pid,('"'+$output+'"'),[string]$limit) -WindowStyle Hidden -PassThru
}
elseif (Test-Path -LiteralPath $clientIdentity) { $client = Get-Content -LiteralPath $clientIdentity -Raw | ConvertFrom-Json }
if (-not $process.WaitForExit($limit*1000)) { throw "Isolated client did not exit; PID $($process.Id), data $sandbox" }
$code = $process.ExitCode
if ($supervisor -and -not $supervisor.WaitForExit(10000)) { throw 'Diagnostic supervisor did not detach.' }
$events = @(Get-WinEvent -FilterHashtable @{LogName='Application';Id=1000;StartTime=$started} -ErrorAction SilentlyContinue | Where-Object {
    $xml = [xml]$_.ToXml(); $data = @{}; foreach ($item in $xml.Event.EventData.Data) {$data[$item.Name]=$item.'#text'}
    $data['AppName'] -eq 'Jinnangdai.Client.exe' -and $client -and [Convert]::ToInt64($data['ProcessId'],16) -eq $client.pid
} | ForEach-Object { $_.ToXml() })
$resultPath = Join-Path $sandbox 'diagnostic-result.json'
$result = if (Test-Path -LiteralPath $resultPath) {Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json} else {$null}
$record = [pscustomobject]@{Name=$Name;Started=$started.ToString('o');Ended=(Get-Date).ToString('o');LauncherPid=$process.Id;Client=$client;ExitCode=$code;Scripts=$Scripts;Fingerprints=$fingerprints;Runtime=$Runtime;Gpu=(-not $GpuOff);Result=$result;SupervisorExitCode=$(if ($supervisor) {$supervisor.ExitCode} else {$null});NativeCrashEvents=$events}
$record | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $output 'monitor.json') -Encoding utf8
if ($code -ne 0 -or -not $result.passed -or $events.Count -gt 0) { throw "Release startup failed: $Name, exit=$code, report=$output" }
$record | ConvertTo-Json -Depth 10 -Compress
if ($Compatibility) {
    $runState = Get-Content -LiteralPath (Join-Path $sandbox 'run-state.json') -Raw | ConvertFrom-Json
    if (-not $runState.Completed -or -not $runState.Compatibility -or $runState.RecoveryOnly -or $runState.SessionId -ne $result.SessionId) {
        throw "Compatibility mode was not exercised: $Name, report=$output"
    }
}
