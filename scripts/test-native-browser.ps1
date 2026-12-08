param(
    [string]$Scripts = 'both',
    [int]$Cycles = 50,
    [int]$Tabs = 1,
    [int]$Seconds = 5,
    [string]$Runtime = '',
    [string]$Name = 'native',
    [string]$HostDirectory = '',
    [switch]$GpuOff,
    [switch]$Concurrent,
    [switch]$Faults,
    [switch]$Edges,
    [switch]$Reopen
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$exe = Join-Path $repo 'src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0/Jinnangdai.Client.exe'
if ($HostDirectory) { $exe = Join-Path ([IO.Path]::GetFullPath($HostDirectory)) 'Jinnangdai.Client.exe' }
$output = Join-Path $repo ('artifacts/native-stability/' + $Name)
New-Item -ItemType Directory -Force -Path $output | Out-Null
$arguments = @('--native-browser-smoke', ('--output="' + $output + '"'), ('--scripts=' + $Scripts), ('--cycles=' + $Cycles), ('--tabs=' + $Tabs), ('--seconds=' + $Seconds))
if ($Runtime) { $arguments += '--runtime="' + [IO.Path]::GetFullPath($Runtime) + '"' }
if ($GpuOff) { $arguments += '--gpu-off' }
if ($Concurrent) { $arguments += '--concurrent' }
if ($Faults) { $arguments += '--faults' }
if ($Edges) { $arguments += '--edges' }
if ($Reopen) { $arguments += '--reopen' }
$start = Get-Date
$process = Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory $repo -WindowStyle Hidden -PassThru
$limit = [Math]::Max(120, $Seconds + $Cycles * 30 + 120)
if (-not $process.WaitForExit($limit * 1000)) {
    # Kill only the isolated host started here. Never terminate a user's client.
    $process.Kill()
    throw "Native fixture timed out: $Name"
}
$code = $process.ExitCode
$events = @(Get-WinEvent -FilterHashtable @{LogName='Application'; StartTime=$start} -ErrorAction SilentlyContinue | Where-Object { $_.ProviderName -in @('Application Error','Windows Error Reporting') -and $_.Message -match 'Jinnangdai.Client' } | Select-Object TimeCreated,Id,ProviderName,Message)
[pscustomobject]@{ Name=$Name; ProcessId=$process.Id; Started=$start.ToString('o'); Ended=(Get-Date).ToString('o'); ExitCode=$code; NativeCrashEvents=$events } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'monitor.json') -Encoding UTF8
if ($code -ne 0) { throw "Native fixture exited $code ($Name); see $output" }
$result = Get-Content -LiteralPath (Join-Path $output 'result.json') -Raw | ConvertFrom-Json
if (-not $result.passed) { throw "Native fixture failed ($Name): $($result.error)" }
$result | ConvertTo-Json -Compress
