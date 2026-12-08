# Registered bounded comparison: exact baseline, unchanged round7 control, lazy
# candidate. One 30s run each, fixed original window, no retries or trim/GC.
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$taskIndex = Join-Path $taskRoot 'artifacts/ui-step2-round7-runs.json'
if (Test-Path -LiteralPath $taskIndex) { throw 'Fresh evidence required.' }
$taskRuns = @()
Push-Location $taskRoot
try {
    $taskBaseline = (Get-Content docs/ui-update-workflow/evidence/step2/build-fingerprints.json -Raw -Encoding UTF8 | ConvertFrom-Json).beforeRelease
    foreach ($taskProperty in $taskBaseline.PSObject.Properties) {
        if ((Get-FileHash -LiteralPath (Join-Path 'artifacts/ui-step2-before-package' $taskProperty.Name)).Hash -ne $taskProperty.Value) { throw 'Changed baseline.' }
    }
    foreach ($taskPair in @(
        @{label='before';package='artifacts/ui-step2-before-package'},
        @{label='control';package='artifacts/ui-step3-r7-standard'},
        @{label='after';package='artifacts/ui-step3-step2-r7-standard'}
    )) {
        if (@(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'" | Where-Object {$_.ExecutablePath -like ($taskRoot+'*')}).Count) { throw 'Task client remains; no overlap.' }
        if ($taskPair.label -ne 'before') {
            $taskIdentity = Get-Content (Join-Path $taskPair.package 'build-identity.json') -Raw -Encoding UTF8 | ConvertFrom-Json
            if ((Get-FileHash (Join-Path $taskPair.package 'Jinnangdai.Client.dll')).Hash -ne $taskIdentity.clientSha256) { throw 'Changed package.' }
        }
        $taskStarted = [DateTimeOffset]::Now.ToString('o')
        & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Measure-Baseline.ps1 -PackageDirectory $taskPair.package -OutputRoot ('artifacts/ui-step2-round7-performance/'+$taskPair.label) -Rounds 1 -Seconds 30 -IncludeMembers -Classification 'Step2 round7 registered baseline/control/lazy candidate, 1x30s each, original >=10s to last-2s window. Pinned WebView/GPU/one tab/no injection/fresh heartbeat. 47.38GiB NOT16GB. No original full performance gate, stable-idle or visible-frame claim.'
        $taskCode = $LASTEXITCODE
        $taskRuns += [ordered]@{label=$taskPair.label;package=$taskPair.package;started=$taskStarted;ended=[DateTimeOffset]::Now.ToString('o');exitCode=$taskCode}
        ConvertTo-Json -InputObject @($taskRuns) -Depth 5 | Set-Content -LiteralPath $taskIndex -Encoding UTF8
        if ($taskCode -ne 0) { throw 'Run failed. Preserve evidence; no automatic retry.' }
    }
} finally { Pop-Location }
