param([string]$Suffix = '20261209-l')
$ErrorActionPreference = 'Stop'
if ($Suffix -notmatch '^[a-zA-Z0-9_-]+$') { throw 'A safe dedicated suffix is required.' }
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$taskEvidence = Join-Path $taskRoot ('artifacts/ui-verification-' + $Suffix)
if (Test-Path -LiteralPath $taskEvidence) { throw 'Fresh verification evidence is required.' }
New-Item -ItemType Directory -Path $taskEvidence | Out-Null
function Set-TaskPhase([string]$Name) {
    [ordered]@{at=(Get-Date).ToString('o');phase=$Name} | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $taskEvidence 'phase.json') -Encoding UTF8
    Write-Output ('Verification stage: ' + $Name)
}
function Assert-TaskExit([string]$Name) { if ($LASTEXITCODE -ne 0) { throw ($Name + ' failed; retain evidence.') } }
Push-Location -LiteralPath $taskRoot
try {
    # Do not overwrite shared Debug DLLs while the existing long-idle client owns them.
    Set-TaskPhase 'wait-existing-long-idle'
    $taskLongReport = Join-Path $taskRoot 'artifacts/ui-step2-long-idle-warm-20261209-j/report/result.txt'
    $taskLongLaunch = Join-Path $taskRoot 'artifacts/ui-step2-long-idle-warm-20261209-j/launch-result.json'
    $taskWait = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath $taskLongLaunch)) {
        if ($taskWait.Elapsed.TotalMinutes -gt 15) { throw 'Existing long-idle run has not retired; no Debug overwrite.' }
        Start-Sleep -Seconds 5
    }
    if ((Get-Content -LiteralPath $taskLongReport -Raw -Encoding UTF8) -notmatch 'LONG_IDLE_PASSED') { throw 'Existing long-idle run failed.' }
    Set-TaskPhase 'build-isolated-debug'
    $taskDebugName = 'ui-step4-supplement-improvements-' + $Suffix
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-SupplementalDebug.ps1 -Name $taskDebugName
    Assert-TaskExit 'Debug build'
    $taskDebug = Join-Path $taskRoot ('artifacts/' + $taskDebugName)
    foreach ($taskMode in @('PreparedOnly','MotionOnly','SettingsOnly')) {
        Set-TaskPhase ('native-' + $taskMode)
        $taskArguments = @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-NativeInteractions.ps1',
            '-Name',('ui-step2-improvements-' + $taskMode.ToLowerInvariant() + '-' + $Suffix),'-BinaryDirectory',$taskDebug,('-' + $taskMode))
        & powershell @taskArguments
        Assert-TaskExit $taskMode
    }
    Set-TaskPhase 'native-update-settings-lifetime'
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ('ui-step3-improvements-lifetime-' + $Suffix) -BinaryDirectory ('artifacts/' + $taskDebugName) -SettingsEntry -MainEntry -SettingsLifetime
    Assert-TaskExit 'Update lifetime'
    Set-TaskPhase 'native-lifecycle-100-cycles'
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-SupplementalNative.ps1 -Mode lifecycle -Name ('ui-step4-supplement-lifecycle-' + $Suffix) -Package ('artifacts/' + $taskDebugName)
    Assert-TaskExit '100-cycle lifecycle'
    # Standard Release sampling is deliberately sequential: no build or other native
    # acceptance runs in parallel. Existing user processes are never stopped.
    $taskRelease = 'artifacts/ui-step2-r4-candidate-20261209-l'
    foreach ($taskMeasure in @(@{Name='short';Rounds=3;Seconds=30},@{Name='idle';Rounds=1;Seconds=300})) {
        Set-TaskPhase ('standard-performance-' + $taskMeasure.Name)
        $taskOutput = 'artifacts/ui-improvements-20261209/candidate-l-' + $taskMeasure.Name
        & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Measure-Baseline.ps1 -PackageDirectory $taskRelease -OutputRoot $taskOutput -Rounds $taskMeasure.Rounds -Seconds $taskMeasure.Seconds -IncludeMembers -Classification 'Standard Release L; source identity sealed pre/post-build; fixed runtime/GPU; 47.38 GiB comparable NOT 16 GB. Synthetic fixture, not actual game idle. No other build/native acceptance started by this verification while sampling; user processes remain untouched.'
        Assert-TaskExit ('Measurement ' + $taskMeasure.Name)
        & node scripts/summarize-ui-performance.cjs ('artifacts/ui-improvements-20261209-baseline/' + $taskMeasure.Name) $taskOutput ('artifacts/ui-improvements-20261209/performance-l-' + $taskMeasure.Name + '.json')
        Assert-TaskExit ('Summary ' + $taskMeasure.Name)
    }
    Set-TaskPhase 'verification-recorded-not-goal-complete'
} finally { Pop-Location }
