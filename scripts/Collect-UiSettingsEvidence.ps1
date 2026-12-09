param([string]$Candidate = 'artifacts/ui-step4-supplement-ui-final-r6', [string]$RunSuffix = 'r6')
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$taskEvidence = Join-Path $taskRoot 'docs/experience-ui-settings/evidence'
if ($RunSuffix -notmatch '^r[0-9]+$') { throw 'Use an explicit native run suffix.' }
Push-Location -LiteralPath $taskRoot
try {
    function Read-TaskJson([string]$Path) { Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json }
    function Get-TaskFingerprint([string]$Path) {
        $taskItem = Get-Item -LiteralPath $Path
        [ordered]@{ path=$Path.Replace('\','/'); bytes=$taskItem.Length; sha256=(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant() }
    }
    function Get-TaskPercentile($Values, [double]$Percentile) {
        $taskSorted = @($Values | Sort-Object)
        if (!$taskSorted.Count) { return $null }
        if ($Percentile -eq .5 -and $taskSorted.Count % 2 -eq 0) {
            return [Math]::Round(([double]$taskSorted[$taskSorted.Count / 2 - 1] + [double]$taskSorted[$taskSorted.Count / 2]) / 2, 3)
        }
        $taskIndex = [Math]::Max(0, [Math]::Ceiling($Percentile * $taskSorted.Count) - 1)
        [Math]::Round([double]$taskSorted[$taskIndex], 3)
    }
    $taskBuild = Read-TaskJson (Join-Path $Candidate 'build-identity.json')
    foreach ($taskSource in $taskBuild.sources) {
        if ((Get-FileHash -LiteralPath $taskSource.path).Hash -ne $taskSource.sha256) { throw ('Build source changed: ' + $taskSource.path) }
    }
    if ((Get-FileHash -LiteralPath (Join-Path $Candidate 'Jinnangdai.Client.dll')).Hash -ne $taskBuild.dllSha256) { throw 'Candidate DLL changed.' }
    $taskRuns = @(foreach ($taskMode in @('prepared','motion','settings','longidle')) {
        $taskPath = 'artifacts/ui-step2-ui-' + $taskMode + '-' + $RunSuffix
        $taskLaunch = Read-TaskJson ($taskPath + '/launch-result.json')
        $taskReport = Get-Content -LiteralPath ($taskPath + '/report/result.txt') -Raw -Encoding UTF8
        if ($taskLaunch.exitCode -ne 0 -or $taskReport -notmatch '_PASSED' -or $taskLaunch.clientSha256 -ne $taskBuild.dllSha256) { throw ('Failed or mismatched native run: ' + $taskPath) }
        [ordered]@{ mode=$taskMode; directory=$taskPath; launch=$taskLaunch }
    })
    $taskLongPath = 'artifacts/ui-step2-ui-longidle-' + $RunSuffix
    $taskLong = $taskRuns | Where-Object { $_.mode -eq 'longidle' }
    if ($taskLong.launch.longIdleSeconds -lt 600 -or !$taskLong.launch.expectWarmMenu) { throw 'Actual ten-minute warm-menu observation required.' }
    $taskLongResult = Read-TaskJson ($taskLongPath + '/report/long-idle-result.json')
    if ($taskLongResult.seconds -lt 600 -or $taskLongResult.timerAccelerated -or !$taskLongResult.retained -or !$taskLongResult.suspended -or !$taskLongResult.reused) { throw 'Warm-menu lifecycle was not verified.' }
    # ConvertFrom-Json on the pipeline treats a top-level JSON array as one
    # pipeline object in Windows PowerShell 5.1. Bind the whole text through
    # -InputObject so phase grouping enumerates the 40 sample objects.
    $taskMenuJson = Get-Content -LiteralPath ($taskLongPath + '/report/long-idle-samples.json') -Raw -Encoding UTF8
    $taskMenu = ConvertFrom-Json -InputObject $taskMenuJson
    $taskMenuGroups = @($taskMenu | Group-Object phase)
    if ($taskMenuGroups.Count -ne 2 -or @($taskMenuGroups | Where-Object { $_.Name -notin @('before-idle','after-idle') -or $_.Count -ne 20 }).Count -gt 0) {
        throw 'Expected 20 before-idle and 20 after-idle menu samples.'
    }
    $taskMenuSummary = @(foreach ($taskGroup in $taskMenuGroups) {
        [ordered]@{ phase=$taskGroup.Name; count=$taskGroup.Count; firstMs=$taskGroup.Group[0].elapsedMs;
            p50Ms=(Get-TaskPercentile $taskGroup.Group.elapsedMs .5); p95Ms=(Get-TaskPercentile $taskGroup.Group.elapsedMs .95);
            maxMs=($taskGroup.Group.elapsedMs | Measure-Object -Maximum).Maximum;
            allSameSurface=(@($taskGroup.Group | Where-Object { !$_.sameSurface }).Count -eq 0);
            allSameHwnd=(@($taskGroup.Group | Where-Object { !$_.sameHwnd }).Count -eq 0) }
    })
    $taskResources = Read-TaskJson ($taskLongPath + '/resource-samples.json')
    $taskResourceTotals = @(foreach ($taskSample in $taskResources.samples) {
        [ordered]@{ elapsedSeconds=$taskSample.elapsedSeconds; processes=$taskSample.processes.Count;
            privateMiB=[Math]::Round(($taskSample.processes | Measure-Object privateBytes -Sum).Sum / 1MB, 3);
            workingSetMiB=[Math]::Round(($taskSample.processes | Measure-Object workingSetBytes -Sum).Sum / 1MB, 3);
            handles=($taskSample.processes | Measure-Object handles -Sum).Sum;
            threads=($taskSample.processes | Measure-Object threads -Sum).Sum;
            cpuMs=($taskSample.processes | Measure-Object cpuMs -Sum).Sum }
    })
    $taskTrxPath = 'artifacts/ui-final-tests-r7/ui-final-tests.trx'
    [xml]$taskTrx = Get-Content -LiteralPath $taskTrxPath -Raw -Encoding UTF8
    $taskCounters = $taskTrx.SelectSingleNode('//*[local-name()="Counters"]')
    $taskSkipped = @($taskTrx.SelectNodes('//*[local-name()="UnitTestResult" and @outcome="NotExecuted"]') | ForEach-Object testName)
    if ([int]$taskCounters.failed -ne 0 -or [int]$taskCounters.passed -ne 801 -or $taskSkipped.Count -ne 2) { throw 'Unexpected test outcome.' }
    $taskBaseline = Read-TaskJson 'docs/experience-foundation-plan/MAIN-WORKSPACE-BASELINE.json'
    foreach ($taskFile in $taskBaseline.files) {
        $taskPath = Join-Path $taskBaseline.workspace $taskFile.path
        if ((Get-Item -LiteralPath $taskPath).Length -ne $taskFile.bytes -or (Get-FileHash -LiteralPath $taskPath).Hash -ne $taskFile.sha256) { throw ('Main workspace changed: ' + $taskFile.path) }
    }
    $taskMainHead = git -C $taskBaseline.workspace rev-parse HEAD
    if ($taskMainHead -ne $taskBaseline.head) { throw 'Main workspace HEAD changed.' }
    $taskPayloads = @((Read-TaskJson 'csharp-components.lock.json').components | ForEach-Object {
        $taskFingerprint = Get-TaskFingerprint $_.file
        if ($taskFingerprint.bytes -ne $_.bytes -or $taskFingerprint.sha256 -ne $_.sha256) { throw ('Payload mismatch: ' + $_.component) }
        $taskFingerprint
    })
    New-Item -ItemType Directory -Path $taskEvidence -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $Candidate 'build-identity.json') -Destination (Join-Path $taskEvidence 'build-identity.json')
    foreach ($taskRun in $taskRuns) {
        $taskDestination = Join-Path $taskEvidence $taskRun.mode
        New-Item -ItemType Directory -Path $taskDestination -Force | Out-Null
        Copy-Item -LiteralPath ($taskRun.directory + '/launch-result.json') -Destination (Join-Path $taskDestination 'launch-result.json')
        # Only explicit diagnostic reports and synthetic images, never settings,
        # cookies, profiles, log traces, vaults, URLs or account data roots.
        $taskAllowed = switch ($taskRun.mode) {
            'prepared' { @('result.txt','splash-ready.json','splash-failure.json','splash-timeout.json','splash-small-timeout.json') }
            'motion' { @('result.txt','main-qr-error.png','main-web-small.png') }
            'settings' { @('result.txt','settings-general.png','settings-dark.png','settings-terminal.png') }
            'longidle' { @('result.txt','long-idle-phase.json','long-idle-samples.json','long-idle-result.json') }
        }
        foreach ($taskName in $taskAllowed) { Copy-Item -LiteralPath ($taskRun.directory + '/report/' + $taskName) -Destination (Join-Path $taskDestination $taskName) }
    }
    Copy-Item -LiteralPath ($taskLongPath + '/resource-samples.json') -Destination (Join-Path $taskEvidence 'longidle/resource-samples.json')
    $taskFailurePath = Join-Path $taskEvidence 'failures'
    New-Item -ItemType Directory -Path $taskFailurePath -Force | Out-Null
    foreach ($taskFailure in @('ui-step2-ui-motion-r2','ui-step2-ui-prepared-r4')) {
        Copy-Item -LiteralPath ('artifacts/' + $taskFailure + '/report/result.txt') -Destination (Join-Path $taskFailurePath ($taskFailure + '.txt'))
    }
    $taskFingerprintPaths = @(git ls-files src-ui/src src-ui/dev src-csharp/Jinnangdai.Shell/Views src-csharp/Jinnangdai.Shell/Helpers src-csharp/Jinnangdai.Common/Runtime src-csharp/Jinnangdai.Common/Diagnostics src-csharp/Jinnangdai.Core/Services/AuthSessionSnapshot.cs src-csharp/Jinnangdai.Tests/AuthSessionProjectionTests.cs src-csharp/Jinnangdai.Tests/DiagnosticFileSinkTests.cs)
    $taskSummary = [ordered]@{
        capturedAt=(Get-Date).ToString('o'); sourceCommit=(git rev-parse HEAD); branch=(git branch --show-current);
        classification='UI branch self-test only; not independent review, release or complete product acceptance';
        candidate=$Candidate; candidateDllSha256=$taskBuild.dllSha256; recordedBuildSourcesVerified=$taskBuild.sources.Count;
        identityCaveat='Legacy build-identity lists only 28 selected files and is post-build, not a pre/post immutable full-source seal. Source commit plus current full UI fingerprints supplement it; integration must create a sealed Release candidate.';
        tests=[ordered]@{ total=[int]$taskCounters.total; passed=[int]$taskCounters.passed; failed=[int]$taskCounters.failed; skipped=$taskSkipped; report=(Get-TaskFingerprint $taskTrxPath) };
        mainWorkspace=[ordered]@{ head=$taskMainHead; preservedFiles=$taskBaseline.files.Count; changedCount=@(git -C $taskBaseline.workspace status --porcelain).Count; allFingerprintsUnchanged=$true; integrated=$false };
        payloads=$taskPayloads; menu=$taskMenuSummary; longIdleResult=$taskLongResult;
        resources=[ordered]@{ classification=$taskResources.classification; sampleCount=$taskResourceTotals.Count; totals=$taskResourceTotals };
        b1cPerformanceAccepted=$false; physicalKeyboardAccepted=$false; multiDpiAccepted=$false; realLoginAccepted=$false;
        sourceFingerprints=@($taskFingerprintPaths | ForEach-Object { Get-TaskFingerprint $_ });
        evidence=@(Get-ChildItem -LiteralPath $taskEvidence -File -Recurse | Where-Object Name -ne 'summary.json' | ForEach-Object { Get-TaskFingerprint ($_.FullName.Substring($taskRoot.Length + 1)) })
    }
    $taskSummary | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $taskEvidence 'summary.json') -Encoding UTF8
    Write-Output ('UI evidence collected: ' + $taskEvidence)
} finally { Pop-Location }
