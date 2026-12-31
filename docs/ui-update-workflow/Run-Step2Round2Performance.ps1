param([string]$Name = 'ui-step2-round2-performance')
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($Name -notmatch '^ui-step2-round2-[a-zA-Z0-9_-]+$') { throw 'Dedicated round2 output required.' }
$taskOutput = Join-Path $taskRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $taskOutput) { throw 'Fresh evidence directory required.' }
New-Item -ItemType Directory -Path $taskOutput | Out-Null
Push-Location $taskRoot
try {
    $taskBefore = 'artifacts/ui-step2-before-package'
    $taskAfter = 'artifacts/ui-step3-round2-standard-package'
    $taskExpected = (Get-Content docs/ui-update-workflow/evidence/step2/build-fingerprints.json -Encoding UTF8 -Raw | ConvertFrom-Json).beforeRelease
    foreach ($taskProperty in $taskExpected.PSObject.Properties) {
        if ((Get-FileHash -LiteralPath (Join-Path $taskBefore $taskProperty.Name) -Algorithm SHA256).Hash -ne $taskProperty.Value) { throw ('Baseline changed: ' + $taskProperty.Name) }
    }
    [ordered]@{
        capturedAt = (Get-Date).ToString('o'); sourceCommit = (& git rev-parse HEAD); sourceStatus = @(& git status --short)
        beforeCommit = 'bf493f3'; before = $taskBefore; after = $taskAfter
        conditions = 'Predeclared 3x30s and 1x300s per build; pinned WebView2/GPU/one tab/no scripts/fresh data/250ms fixture heartbeat; no concurrent tests or builds. Same IncludeMembers sampler on both. Not 16GB or real game idle.'
        power = @(& powercfg /getactivescheme)
        packages = @(
            foreach ($taskPackage in @($taskBefore, $taskAfter)) {
                [ordered]@{path=$taskPackage;files=@(
                    foreach ($taskFile in @('Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll','MRM.dll')) {
                        [ordered]@{file=$taskFile;sha256=(Get-FileHash -LiteralPath (Join-Path $taskPackage $taskFile) -Algorithm SHA256).Hash}
                    }
                )}
            }
        )
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $taskOutput 'identity.json') -Encoding UTF8
    $taskAttempts = @()
    foreach ($taskRun in @(
        @{label='before';package=$taskBefore;rounds=3;seconds=30},
        @{label='after';package=$taskAfter;rounds=3;seconds=30},
        @{label='before-idle';package=$taskBefore;rounds=1;seconds=300},
        @{label='after-idle';package=$taskAfter;rounds=1;seconds=300}
    )) {
        $taskStarted = (Get-Date).ToString('o')
        & powershell -NoProfile -File docs/ui-update-workflow/Measure-Baseline.ps1 -PackageDirectory $taskRun.package -OutputRoot (Join-Path $taskOutput $taskRun.label) -Rounds $taskRun.rounds -Seconds $taskRun.seconds -IncludeMembers -Classification 'Round2 independent paired rerun after MRTCore capacity repair; exact bf493f3 versus clean standard Release; 47.38GiB comparable computer, NOT 16GB; no real game idle or input-to-visible-frame evidence.'
        $taskAttempts += [ordered]@{label=$taskRun.label;startedAt=$taskStarted;endedAt=(Get-Date).ToString('o');scriptExitCode=$LASTEXITCODE}
        ConvertTo-Json -InputObject $taskAttempts -Depth 4 | Set-Content -LiteralPath (Join-Path $taskOutput 'attempts.json') -Encoding UTF8
    }
    if (@($taskAttempts | Where-Object {$_.scriptExitCode -ne 0}).Count) { throw 'A condition failed; preserve all runs and investigate.' }
} finally { Pop-Location }
