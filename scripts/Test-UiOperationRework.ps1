param([Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Name)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskSandbox = Join-Path $taskRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $taskSandbox) { throw 'Use a fresh name to preserve earlier evidence.' }
New-Item -ItemType Directory -Path $taskSandbox | Out-Null
New-Item -ItemType File -Path (Join-Path $taskSandbox '.diagnostic-sandbox') | Out-Null
$taskStart = New-Object System.Diagnostics.ProcessStartInfo
$taskStart.FileName = Join-Path $taskRoot 'src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0/Jinnangdai.Client.exe'
$taskStart.Arguments = '--hero-settings-smoke --diagnostic-startup'
$taskStart.UseShellExecute = $false
$taskStart.CreateNoWindow = $true
$taskStart.EnvironmentVariables['JND_DATA_ROOT'] = $taskSandbox
$taskStart.EnvironmentVariables['JND_HERO_OPERATIONS_ONLY'] = '1'
$taskProcess = [System.Diagnostics.Process]::Start($taskStart)
if (-not $taskProcess.WaitForExit(240000)) { throw ('Smoke still running; inspect PID ' + $taskProcess.Id + ' and ' + $taskSandbox) }
$taskResult = Join-Path $taskSandbox 'report/result.txt'
if (-not (Test-Path -LiteralPath $taskResult)) { throw ('No report. Exit code ' + $taskProcess.ExitCode) }
$taskText = Get-Content -Raw -Encoding UTF8 -LiteralPath $taskResult
Write-Output $taskText
if ($taskProcess.ExitCode -ne 0 -or $taskText -notmatch 'UI_OPERATIONS_PASSED' -or $taskText -match 'FAILED') { throw ('Native event verification failed: ' + $taskResult) }
