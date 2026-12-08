param([Parameter(Mandatory)][string]$Name, [switch]$TooltipOnly, [switch]$PreparedOnly, [string]$BinaryDirectory, [switch]$UseLauncher, [switch]$ShortPath)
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
$taskProcess = [Diagnostics.Process]::Start($taskStart)
Write-Output ('Isolated native test PID=' + $taskProcess.Id)
if (-not $taskProcess.WaitForExit(180000)) { throw ('Diagnostic timeout; inspect isolated PID ' + $taskProcess.Id) }
[ordered]@{pid=$taskProcess.Id;exitCode=$taskProcess.ExitCode;tooltipOnly=[bool]$TooltipOnly;preparedOnly=[bool]$PreparedOnly;useLauncher=[bool]$UseLauncher;shortPath=[bool]$ShortPath;sourceBinary=$taskBinary;binary=$taskStart.FileName;clientSha256=(Get-FileHash -LiteralPath (Join-Path $taskBinary 'Jinnangdai.Client.dll') -Algorithm SHA256).Hash} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskData 'launch-result.json') -Encoding UTF8
$taskReport = Join-Path $taskData 'report/result.txt'
if (-not (Test-Path -LiteralPath $taskReport)) { throw ('No report; exit=' + $taskProcess.ExitCode) }
Get-Content -LiteralPath $taskReport -Encoding UTF8
if ($taskProcess.ExitCode -ne 0 -or (Get-Content -LiteralPath $taskReport -Raw) -notmatch '(HERO_SETTINGS_PASSED|TOOLTIP_ONLY_PASSED|PREPARED_ONLY_PASSED)') { throw ('Native interaction failed; evidence preserved at ' + $taskReport) }
