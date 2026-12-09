param(
    [Parameter(Mandatory)][ValidateSet('Loading','Motion','Prepared')][string]$Mode,
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Name
)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskSandbox = Join-Path $taskRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $taskSandbox) { throw 'Use a fresh evidence name.' }
New-Item -ItemType Directory -Path $taskSandbox | Out-Null
New-Item -ItemType File -Path (Join-Path $taskSandbox '.diagnostic-sandbox') | Out-Null
$taskStart = New-Object System.Diagnostics.ProcessStartInfo
$taskStart.FileName = Join-Path $taskRoot 'src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0/Jinnangdai.Client.exe'
$taskStart.Arguments = '--hero-settings-smoke --diagnostic-startup'
$taskStart.UseShellExecute = $false
$taskStart.CreateNoWindow = $true
$taskStart.EnvironmentVariables['JND_DATA_ROOT'] = $taskSandbox
$taskStart.EnvironmentVariables[('JND_HERO_' + $Mode.ToUpperInvariant() + '_ONLY')] = '1'
$taskDll = Join-Path (Split-Path -Parent $taskStart.FileName) 'Jinnangdai.Client.dll'
$taskHash = (Get-FileHash -LiteralPath $taskDll -Algorithm SHA256).Hash
$taskProcess = [Diagnostics.Process]::Start($taskStart)
if (-not $taskProcess.WaitForExit(180000)) { throw ('Inspect diagnostic PID ' + $taskProcess.Id + '; ' + $taskSandbox) }
$taskResult = Join-Path $taskSandbox 'report/result.txt'
if (-not (Test-Path -LiteralPath $taskResult)) { throw ('No result; exit ' + $taskProcess.ExitCode) }
$taskText = Get-Content -Raw -Encoding UTF8 -LiteralPath $taskResult
Write-Output $taskText
[ordered]@{mode=$Mode;pid=$taskProcess.Id;exitCode=$taskProcess.ExitCode;clientDllSha256=$taskHash;
    timestamp=[DateTimeOffset]::UtcNow.ToString('o');physicalInput=$false;multiDpi=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskSandbox 'launch.json') -Encoding UTF8
if ($taskProcess.ExitCode -ne 0 -or $taskText -notmatch '_PASSED' -or $taskText -match 'FAILED') { throw ('Native visual regression failed: ' + $taskResult) }
