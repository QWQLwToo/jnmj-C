# Focused acceptance only: no full matrix, publishing, trust changes or installation.
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$taskIndex = Join-Path $taskRoot 'artifacts/ui-step4-round5-runs.json'
if (Test-Path -LiteralPath $taskIndex) { throw 'Fresh evidence required.' }
$taskRuns = @()
function Invoke-Recorded([string]$label, [string[]]$arguments) {
    $taskClients = @(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'" | Where-Object { $_.ExecutablePath -like ($taskRoot + '*') })
    if ($taskClients.Count) { throw 'Task client remains; no overlapping build or input.' }
    $taskStarted = [DateTimeOffset]::Now.ToString('o')
    & powershell @arguments
    $script:taskRuns += [ordered]@{ label=$label; started=$taskStarted; ended=[DateTimeOffset]::Now.ToString('o'); exitCode=$LASTEXITCODE; arguments=$arguments }
    ConvertTo-Json -InputObject @($script:taskRuns) -Depth 5 | Set-Content -LiteralPath $taskIndex -Encoding UTF8
}
Push-Location $taskRoot
try {
    Invoke-Recorded 'current-debug-build' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Build-SupplementalDebug.ps1','-Name','ui-step4-supplement-round5-accept-debug')
    if ($taskRuns[-1].exitCode -ne 0) { throw 'Build failed; never substitute an old layout.' }
    Invoke-Recorded 'cache-release-retest' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-SupplementalNative.ps1','-Mode','lifecycle','-Name','ui-step4-supplement-round5-accept-lifecycle','-Package','artifacts/ui-step4-supplement-round5-accept-debug')
    Invoke-Recorded 'direct-coordinated-exit' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','-Name','ui-step3-step4-round5-accept-exit','-BinaryDirectory','artifacts/ui-step3-r5-complete-fixture','-SettingsEntry','-MainEntry','-CoordinatedExit')
    if (@($taskRuns | Where-Object { $_.exitCode -ne 0 }).Count) { throw 'Focused acceptance has failures; evidence retained.' }
} finally { Pop-Location }
