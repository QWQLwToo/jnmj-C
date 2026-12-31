# User-reduced acceptance: fresh cache probe and two bounded update paths only.
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$taskIndex = Join-Path $taskRoot 'artifacts/ui-step4-round6-runs.json'
if (Test-Path -LiteralPath $taskIndex) { throw 'Fresh evidence required.' }
$taskRuns = @()
function Invoke-Recorded([string]$label,[string[]]$arguments) {
    if (@(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'" | Where-Object { $_.ExecutablePath -like ($taskRoot+'*') }).Count) { throw 'Task client remains; no overlapping build or input.' }
    $taskStarted = [DateTimeOffset]::Now.ToString('o')
    & powershell @arguments
    $script:taskRuns += [ordered]@{label=$label;started=$taskStarted;ended=[DateTimeOffset]::Now.ToString('o');exitCode=$LASTEXITCODE;arguments=$arguments}
    ConvertTo-Json -InputObject @($script:taskRuns) -Depth 5 | Set-Content -LiteralPath $taskIndex -Encoding UTF8
}
Push-Location $taskRoot
try {
    Invoke-Recorded 'fresh-debug' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Build-SupplementalDebug.ps1','-Name','ui-step4-supplement-round6-accept-debug')
    if ($taskRuns[-1].exitCode -ne 0) { throw 'Build failed; never substitute an older layout.' }
    Invoke-Recorded 'prewarm-expiry' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-SupplementalNative.ps1','-Mode','prewarm','-Name','ui-step4-supplement-round6-accept-prewarm','-Package','artifacts/ui-step4-supplement-round6-accept-debug')
    Invoke-Recorded 'launcher-settings-only' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','-Name','ui-step3-step4-round6-accept-settings','-BinaryDirectory','artifacts/ui-step3-r6-final-fixture','-UseLauncher','-SettingsEntry','-SettingsEntryOnly')
    Invoke-Recorded 'direct-coordinated-exit' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','-Name','ui-step3-step4-round6-accept-exit','-BinaryDirectory','artifacts/ui-step3-r6-final-fixture','-SettingsEntry','-MainEntry','-CoordinatedExit')
    if (@($taskRuns | Where-Object {$_.exitCode -ne 0}).Count) { throw 'One or more bounded paths did not pass; all evidence retained. No automatic retry.' }
} finally { Pop-Location }
