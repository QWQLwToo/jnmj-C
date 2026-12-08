param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][string]$BinaryDirectory, [string]$Scenario = '--hero-settings-smoke', [switch]$WatchAllocation, [switch]$CapacityOnly)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$taskData = Join-Path $taskRoot ('artifacts/' + $Name)
$taskBinary = if ([IO.Path]::IsPathRooted($BinaryDirectory)) { [IO.Path]::GetFullPath($BinaryDirectory) } else { [IO.Path]::GetFullPath((Join-Path $taskRoot $BinaryDirectory)) }
if ($Name -notmatch '^ui-step2-[a-zA-Z0-9_-]+$' -or (Test-Path -LiteralPath $taskData)) { throw 'Fresh dedicated name required.' }
if (-not $taskBinary.StartsWith($taskRoot + '\', [StringComparison]::OrdinalIgnoreCase) -and $taskBinary -ne 'C:\JND-Diag\r2pkg') { throw 'Workspace or explicitly isolated short-path control only.' }
New-Item -ItemType Directory -Path $taskData | Out-Null
New-Item -ItemType File -Path (Join-Path $taskData '.diagnostic-sandbox') | Out-Null
$env:JND_DATA_ROOT = $taskData
$env:JND_WEBVIEW_RUNTIME = 'C:\Program Files (x86)\Microsoft\EdgeWebView\Application\159.0.4402.43'
try {
    $taskArguments = @(('"' + (Join-Path $taskBinary 'Jinnangdai.Client.exe') + '" ' + $Scenario + ' --diagnostic-startup'), (Join-Path $taskData 'native.dmp'))
    if ($CapacityOnly) { $taskArguments += 'capacity' }
    elseif ($WatchAllocation) { $taskArguments += 'watch' }
    & (Join-Path $taskRoot 'artifacts/dbgeng/content/amd64/NativeCrashProbe.exe') @taskArguments 2>&1 | Tee-Object -FilePath (Join-Path $taskData 'debugger.txt')
    if ($LASTEXITCODE -ne 0) { throw ('Probe failed: ' + $LASTEXITCODE) }
} finally { Remove-Item Env:JND_DATA_ROOT; Remove-Item Env:JND_WEBVIEW_RUNTIME }
