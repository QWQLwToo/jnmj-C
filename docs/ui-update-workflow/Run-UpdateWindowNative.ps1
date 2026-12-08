param([Parameter(Mandatory)][string]$Name, [string]$BinaryDirectory = 'src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0', [switch]$UseLauncher, [switch]$SettingsEntry, [switch]$MainEntry, [switch]$CoordinatedExit, [switch]$SignedPackage)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($Name -notmatch '^ui-step3-[a-zA-Z0-9_-]+$') { throw 'Use a dedicated step3 evidence name.' }
$taskData = Join-Path $taskRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $taskData) { throw 'Use a fresh evidence directory.' }
New-Item -ItemType Directory -Path $taskData | Out-Null
New-Item -ItemType File -Path (Join-Path $taskData '.diagnostic-sandbox') | Out-Null
$taskBinary = [IO.Path]::GetFullPath((Join-Path $taskRoot $BinaryDirectory))
if (-not $taskBinary.StartsWith($taskRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Binary must stay inside task workspace.' }
$taskStart = New-Object Diagnostics.ProcessStartInfo
$taskStart.FileName = Join-Path $taskBinary $(if ($UseLauncher) { 'Jinnangdai.exe' } else { 'Jinnangdai.Client.exe' })
$taskStart.Arguments = '--update-window-smoke --diagnostic-startup'
if ($SettingsEntry) { $taskStart.Arguments += ' --update-window-settings-entry-smoke' }
if ($MainEntry -or $CoordinatedExit) { $taskStart.Arguments += ' --update-window-main-entry-smoke' }
if ($CoordinatedExit) { $taskStart.Arguments += ' --update-window-coordinated-exit-smoke' }
if ($SignedPackage) {
    if (-not (Test-Path -LiteralPath $env:JND_TEST_TRUSTED_BINARY -PathType Leaf)) { throw 'Set JND_TEST_TRUSTED_BINARY to an existing trusted embedded-signed fixture; no file will be executed.' }
    $taskStart.Arguments += ' --update-window-signed-package-smoke'
}
$taskStart.WorkingDirectory = $taskBinary
$taskStart.UseShellExecute = $false
$taskStart.CreateNoWindow = $true
$taskStart.EnvironmentVariables['JND_DATA_ROOT'] = $taskData
$taskStart.EnvironmentVariables['JND_WEBVIEW_RUNTIME'] = 'C:\Program Files (x86)\Microsoft\EdgeWebView\Application\159.0.4402.43'
$taskProcess = [Diagnostics.Process]::Start($taskStart)
Write-Output ('Isolated update HWND test PID=' + $taskProcess.Id)
if (-not $taskProcess.WaitForExit(120000)) { throw ('Diagnostic timeout; inspect isolated PID ' + $taskProcess.Id) }
[ordered]@{pid=$taskProcess.Id;exitCode=$taskProcess.ExitCode;binary=$taskStart.FileName} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskData 'launch-result.json') -Encoding UTF8
$taskReport = Join-Path $taskData 'report/result.txt'
if (-not (Test-Path -LiteralPath $taskReport)) { throw ('No report; exit=' + $taskProcess.ExitCode) }
Get-Content -LiteralPath $taskReport -Encoding UTF8
if ($taskProcess.ExitCode -ne 0 -or (Get-Content -LiteralPath $taskReport -Raw) -notmatch 'UPDATE_WINDOW_PASSED') { throw 'Native test failed; evidence preserved.' }
