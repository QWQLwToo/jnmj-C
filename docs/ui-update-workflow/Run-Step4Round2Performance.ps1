param([string]$Name = 'ui-step4-round2-performance')
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($Name -notmatch '^ui-step4-round2-[a-zA-Z0-9_-]+$') { throw 'Dedicated output required.' }
$taskOutput = Join-Path $taskRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $taskOutput) { throw 'Fresh evidence directory required.' }
Push-Location $taskRoot
try {
    $taskBefore = 'artifacts/ui-step2-before-package'
    $taskAfter = 'artifacts/ui-step3-r2-standard-final'
    $taskExpected = (Get-Content docs/ui-update-workflow/evidence/step2/build-fingerprints.json -Encoding UTF8 -Raw | ConvertFrom-Json).beforeRelease
    foreach ($taskProperty in $taskExpected.PSObject.Properties) {
        if ((Get-FileHash -LiteralPath (Join-Path $taskBefore $taskProperty.Name) -Algorithm SHA256).Hash -ne $taskProperty.Value) { throw ('Baseline changed: ' + $taskProperty.Name) }
    }
    $taskRecorded = Get-Content docs/ui-update-workflow/evidence/step3-round2/build-fingerprints.json -Encoding UTF8 -Raw | ConvertFrom-Json
    foreach ($taskPackage in $taskRecorded | Where-Object {$_.name -in @('ui-step3-r2-standard-final','ui-step3-r2-fixture-v4')}) {
        foreach ($taskFile in $taskPackage.files) {
            if ((Get-FileHash -LiteralPath ('artifacts/' + $taskPackage.name + '/' + $taskFile.file) -Algorithm SHA256).Hash -ne $taskFile.sha256) { throw ('Handoff package changed: ' + $taskPackage.name + '/' + $taskFile.file) }
        }
    }
    New-Item -ItemType Directory -Path $taskOutput | Out-Null
    [ordered]@{
        capturedAt=(Get-Date).ToString('o'); sourceCommit=(& git rev-parse HEAD); sourceStatus=@(& git status --short)
        beforeCommit='bf493f3'; afterCommit='359c283'; before=$taskBefore; after=$taskAfter
        conditions='Fixed 3x30s and 1x300s each; same sampler, IncludeMembers, pinned WebView2, GPU, one tab, no scripts, fresh data, 250ms fixture heartbeat; no concurrent build/browser/native automation. 47.38GiB comparison, not 16GB or real game idle.'
        power=@(& powercfg /getactivescheme)
        packages=@(foreach ($taskPackage in @($taskBefore,$taskAfter)) {
            [ordered]@{path=$taskPackage;files=@(foreach ($taskFile in @('Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll','MRM.dll')) {
                [ordered]@{file=$taskFile;sha256=(Get-FileHash -LiteralPath (Join-Path $taskPackage $taskFile) -Algorithm SHA256).Hash}
            })}
        })
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $taskOutput 'identity.json') -Encoding UTF8
    $taskAttempts=@()
    foreach ($taskRun in @(
        @{label='before';package=$taskBefore;rounds=3;seconds=30},
        @{label='after';package=$taskAfter;rounds=3;seconds=30},
        @{label='before-idle';package=$taskBefore;rounds=1;seconds=300},
        @{label='after-idle';package=$taskAfter;rounds=1;seconds=300}
    )) {
        $taskStarted=(Get-Date).ToString('o')
        & powershell -NoProfile -File docs/ui-update-workflow/Measure-Baseline.ps1 -PackageDirectory $taskRun.package -OutputRoot (Join-Path $taskOutput $taskRun.label) -Rounds $taskRun.rounds -Seconds $taskRun.seconds -IncludeMembers -Classification 'Step4 round2 fixed paired verification: exact imported bf493f3 vs byte-pinned current standard Release 359c283; 47.38GiB NOT16GB; synthetic heartbeat not true idle; WM_NULL not control latency.'
        $taskAttempts += [ordered]@{label=$taskRun.label;startedAt=$taskStarted;endedAt=(Get-Date).ToString('o');scriptExitCode=$LASTEXITCODE}
        ConvertTo-Json -InputObject $taskAttempts -Depth 4 | Set-Content -LiteralPath (Join-Path $taskOutput 'attempts.json') -Encoding UTF8
    }
    if (@($taskAttempts | Where-Object {$_.scriptExitCode -ne 0}).Count) { throw 'A condition failed; keep all evidence.' }
} finally { Pop-Location }
