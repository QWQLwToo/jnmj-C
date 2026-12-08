param([Parameter(Mandatory)][string]$Name, [string]$BinaryDirectory = 'src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0', [switch]$UseLauncher, [switch]$SettingsEntry, [switch]$SettingsEntryOnly, [switch]$MainEntry, [switch]$CoordinatedExit, [switch]$SignedPackage, [switch]$LegacyReport, [switch]$SettingsLifetime, [switch]$ActiveMenu)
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
if ($SettingsEntryOnly) {
    if (-not $SettingsEntry -or $MainEntry -or $CoordinatedExit -or $SettingsLifetime) { throw 'SettingsEntryOnly requires SettingsEntry without main-window or lifetime scopes.' }
    $taskStart.Arguments += ' --update-window-settings-entry-only-smoke'
}
if ($ActiveMenu) { $taskStart.Arguments += ' --update-window-active-menu-smoke' }
if ($MainEntry -or $CoordinatedExit) { $taskStart.Arguments += ' --update-window-main-entry-smoke' }
if ($CoordinatedExit) { $taskStart.Arguments += ' --update-window-coordinated-exit-smoke' }
if ($SettingsLifetime) {
    if (-not $MainEntry -or $SignedPackage) { throw 'Settings lifetime probe requires a main-window fixture, not a signed-package fixture.' }
    $taskStart.Arguments += ' --update-window-settings-lifetime-smoke'
}
if ($LegacyReport) {
    if (-not ($MainEntry -or $CoordinatedExit) -or $SignedPackage) { throw 'Legacy reporter control requires a main-window close fixture.' }
    $taskStart.Arguments += ' --update-window-legacy-report-smoke'
}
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
[ordered]@{pid=$taskProcess.Id;exitCode=$taskProcess.ExitCode;binary=$taskStart.FileName;arguments=$taskStart.Arguments;clientSha256=(Get-FileHash -LiteralPath (Join-Path $taskBinary 'Jinnangdai.Client.dll') -Algorithm SHA256).Hash} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskData 'launch-result.json') -Encoding UTF8
$taskReport = Join-Path $taskData 'report/result.txt'
$taskTerminalRequired = ($MainEntry -or $CoordinatedExit) -and -not $SignedPackage
if ($taskTerminalRequired) {
    $taskTerminalFile = Join-Path $taskData 'report/terminal-state.json'
    $taskObserved = [ordered]@{source='external-after-WaitForExit';launcherExited=$taskProcess.HasExited;exitCode=$taskProcess.ExitCode;terminalPresent=(Test-Path -LiteralPath $taskTerminalFile)}
    if ($taskObserved.terminalPresent) {
        $taskTerminal = Get-Content -LiteralPath $taskTerminalFile -Raw -Encoding UTF8 | ConvertFrom-Json
        Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class UpdateExitObserver { [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool IsWindow(IntPtr handle); [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId); }'
        $taskClientRunning = $false
        try { $taskClient = [Diagnostics.Process]::GetProcessById($taskTerminal.processId); $taskClientRunning = -not $taskClient.HasExited; $taskClient.Dispose() } catch [ArgumentException] { }
        [uint32]$taskOwner = 0
        [void][UpdateExitObserver]::GetWindowThreadProcessId([IntPtr]$taskTerminal.updateHwnd, [ref]$taskOwner)
        $taskObserved.clientPid = $taskTerminal.processId
        $taskObserved.clientExited = -not $taskClientRunning
        $taskObserved.updateHwnd = $taskTerminal.updateHwnd
        $taskObserved.updateHwndExists = [UpdateExitObserver]::IsWindow([IntPtr]$taskTerminal.updateHwnd)
        $taskObserved.updateHwndOwnerPid = $taskOwner
        $taskObserved.postCdpContinuationResumed = Test-Path -LiteralPath (Join-Path $taskData 'report/close-command-resumed.txt')
        $taskObserved.terminalValid = $taskTerminal.source -eq 'last-main.Closed' -and $taskTerminal.liveMainWindows -eq 0 -and $taskTerminal.phase -eq 'stopped' -and -not $taskTerminal.busy -and $taskTerminal.workCompleted -and $taskTerminal.activeDownloads -eq 0 -and $taskTerminal.downloads -eq $taskTerminal.retiredDownloads -and $taskTerminal.updateOwnerReleased -and $taskTerminal.updateClosed -and -not $taskTerminal.updateHwndExists
    }
    $taskObserved | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $taskData 'exit-observation.json') -Encoding UTF8
    if (-not $taskObserved.terminalPresent -or -not $taskObserved.terminalValid -or -not $taskObserved.clientExited -or $taskObserved.updateHwndExists -or $taskObserved.updateHwndOwnerPid -ne 0) { throw 'Missing or invalid real Closed/external exit evidence; not a pass.' }
}
if (-not (Test-Path -LiteralPath $taskReport)) { throw ('No report; exit=' + $taskProcess.ExitCode) }
Get-Content -LiteralPath $taskReport -Encoding UTF8
if ($taskProcess.ExitCode -ne 0 -or (Get-Content -LiteralPath $taskReport -Raw) -notmatch 'UPDATE_WINDOW_PASSED') { throw 'Native test failed; evidence preserved.' }
