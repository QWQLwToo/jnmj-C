# User-reduced verification: one current launcher route and one 30s before/after pair. No retries.
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$taskIndex = Join-Path $taskRoot 'artifacts/ui-step4-round8-runs.json'
if (Test-Path -LiteralPath $taskIndex) { throw 'Fresh evidence required.' }
$taskRuns = @()
function Invoke-Recorded([string]$label,[string[]]$arguments) {
    if (@(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'" | Where-Object {$_.ExecutablePath -like ($taskRoot+'*')}).Count) { throw 'Task client remains; no overlap or unrelated-client termination.' }
    $taskStarted = [DateTimeOffset]::Now.ToString('o')
    & powershell @arguments
    $script:taskRuns += [ordered]@{label=$label;started=$taskStarted;ended=[DateTimeOffset]::Now.ToString('o');exitCode=$LASTEXITCODE;arguments=$arguments}
    ConvertTo-Json -InputObject @($script:taskRuns) -Depth 5 | Set-Content -LiteralPath $taskIndex -Encoding UTF8
}
Push-Location $taskRoot
try {
    foreach ($taskPackage in @('artifacts/ui-step3-r8-fixture','artifacts/ui-step3-step2-r7-standard')) {
        $taskIdentity = Get-Content -LiteralPath (Join-Path $taskPackage 'build-identity.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        if ((Get-FileHash -LiteralPath (Join-Path $taskPackage 'Jinnangdai.Client.dll') -Algorithm SHA256).Hash -ne $taskIdentity.clientSha256) { throw 'Changed package.' }
        foreach ($taskSource in $taskIdentity.sources) {
            if ((Get-FileHash -LiteralPath $taskSource.path -Algorithm SHA256).Hash -ne $taskSource.sha256) { throw ('Changed source: '+$taskSource.path) }
        }
    }
    $taskBefore = 'artifacts/ui-step2-before-package'
    $taskBaseline = (Get-Content -LiteralPath docs/ui-update-workflow/evidence/step2/build-fingerprints.json -Raw -Encoding UTF8 | ConvertFrom-Json).beforeRelease
    foreach ($taskProperty in $taskBaseline.PSObject.Properties) {
        if ((Get-FileHash -LiteralPath (Join-Path $taskBefore $taskProperty.Name) -Algorithm SHA256).Hash -ne $taskProperty.Value) { throw ('Changed baseline: '+$taskProperty.Name) }
    }
    Invoke-Recorded 'launcher-coordinated-exit' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','-Name','ui-step3-step4-r8-launcher-exit','-BinaryDirectory','artifacts/ui-step3-r8-fixture','-UseLauncher','-SettingsEntry','-MainEntry','-CoordinatedExit')
    foreach ($taskPair in @(@{label='before';package=$taskBefore},@{label='after';package='artifacts/ui-step3-step2-r7-standard'})) {
        Invoke-Recorded ('performance-'+$taskPair.label) @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Measure-Baseline.ps1','-PackageDirectory',$taskPair.package,'-OutputRoot',('artifacts/ui-step4-round8-performance/'+$taskPair.label),'-Rounds','1','-Seconds','30','-IncludeMembers','-Classification','Round8 user-reduced reference pair. Exact bf493f3 vs intent-only current standard, same sampler/window/runtime/GPU/tab/fresh data/heartbeat. 47.38GiB NOT16GB. Memory risk follow-up, not full idle/latency/performance approval.')
    }
    if (@($taskRuns | Where-Object {$_.exitCode -ne 0}).Count) { throw 'A bounded path did not pass; retain all evidence. No automatic retry.' }
} finally { Pop-Location }
