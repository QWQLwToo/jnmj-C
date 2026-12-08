param([string]$Name = 'ui-step4-performance')
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($Name -notmatch '^ui-step4-[a-zA-Z0-9_-]+$') { throw 'Dedicated step4 output required.' }
$taskOutput = Join-Path $taskRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $taskOutput) { throw 'Use fresh evidence; never overwrite a run.' }
New-Item -ItemType Directory -Path $taskOutput | Out-Null
Push-Location $taskRoot
try {
    $taskBefore = 'artifacts/ui-step2-before-package'
    $taskAfter = 'artifacts/ui-step3-step4-standard-package'
    $taskExpected = (Get-Content docs/ui-update-workflow/evidence/step2/build-fingerprints.json -Encoding UTF8 -Raw | ConvertFrom-Json).beforeRelease
    foreach ($taskProperty in $taskExpected.PSObject.Properties) {
        $taskHash = (Get-FileHash -LiteralPath (Join-Path $taskBefore $taskProperty.Name) -Algorithm SHA256).Hash
        if ($taskHash -ne $taskProperty.Value) { throw ('Baseline fingerprint changed: ' + $taskProperty.Name) }
    }
    $taskIdentity = [ordered]@{
        capturedAt = (Get-Date).ToString('o')
        sourceCommit = (& git rev-parse HEAD)
        sourceStatus = @(& git status --short)
        beforeCommit = 'bf493f3'
        before = $taskBefore
        after = $taskAfter
        conditions = 'Same pinned WebView2, single diagnostic tab, no scripts, GPU on, fresh data, zero popup/frame/window cycles. No parallel build/browser/native test while sampling. Fixture has 250ms heartbeat; not real game idle, not 16GB hardware.'
        afterBuildLog = 'artifacts/ui-step3-step4-standard-package-build.log'
        power = @(& powercfg /getactivescheme)
        packages = @(
            foreach ($taskPackage in @($taskBefore, $taskAfter)) {
                [ordered]@{path=$taskPackage;files=@(
                    foreach ($taskFile in @('Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll')) {
                        if (Test-Path -LiteralPath (Join-Path $taskPackage $taskFile)) {
                            [ordered]@{file=$taskFile;sha256=(Get-FileHash -LiteralPath (Join-Path $taskPackage $taskFile) -Algorithm SHA256).Hash}
                        }
                    }
                )}
            }
        )
    }
    $taskIdentity | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $taskOutput 'identity.json') -Encoding UTF8
    $taskAttempts = @()
    foreach ($taskRun in @(
        @{label='before';package=$taskBefore;rounds=3;seconds=30},
        @{label='after';package=$taskAfter;rounds=3;seconds=30},
        @{label='before-idle';package=$taskBefore;rounds=1;seconds=300},
        @{label='after-idle';package=$taskAfter;rounds=1;seconds=300}
    )) {
        $taskStarted = (Get-Date).ToString('o')
        $taskPath = Join-Path $taskOutput $taskRun.label
        & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Measure-Baseline.ps1 -PackageDirectory $taskRun.package -OutputRoot $taskPath -Rounds $taskRun.rounds -Seconds $taskRun.seconds -Classification 'Step4 paired rerun: exact imported bf493f3 vs clean current f4a35e8 standard Release; 47.38GiB comparison, not 16GB; 250ms diagnostic heartbeat, not real-game idle.'
        $taskCode = $LASTEXITCODE
        $taskAttempts += [ordered]@{label=$taskRun.label;startedAt=$taskStarted;endedAt=(Get-Date).ToString('o');scriptExitCode=$taskCode;output=$taskPath}
        ConvertTo-Json -InputObject $taskAttempts -Depth 5 | Set-Content -LiteralPath (Join-Path $taskOutput 'attempts.json') -Encoding UTF8
        # A failing run stays failed. Continue the other planned conditions for diagnosis;
        # the collector rejects incomplete/nonzero runs as comparable performance evidence.
        if ($taskCode -ne 0) { Write-Warning ('Failed measurement retained: ' + $taskRun.label) }
    }
    if (@($taskAttempts | Where-Object {$_.scriptExitCode -ne 0}).Count) { throw 'One or more performance conditions failed; see attempts.json.' }
} finally { Pop-Location }
