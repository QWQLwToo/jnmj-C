param([string]$EvidencePrefix = 'ui-step2-verified', [string]$PackageName = 'ui-step2-verified-package')
$ErrorActionPreference = 'Stop'
if ($EvidencePrefix -notmatch '^ui-step2-verified(?:-[a-zA-Z0-9_-]+)?$') { throw 'Dedicated verified evidence prefix required.' }
if ($PackageName -notmatch '^ui-step2-[a-zA-Z0-9_-]+-package$') { throw 'Dedicated diagnostic package required.' }
foreach ($taskRun in @(
    @{Package=$PackageName;Output=$EvidencePrefix;Rounds=3;Seconds=30},
    @{Package=$PackageName;Output=($EvidencePrefix + '-idle');Rounds=1;Seconds=300}
)) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Measure-Baseline.ps1 -PackageDirectory ('artifacts/' + $taskRun.Package) -OutputRoot ('artifacts/' + $taskRun.Output) -Rounds $taskRun.Rounds -Seconds $taskRun.Seconds -Classification 'Final bounded-cache Release vs exact imported source; diagnostic fixture with 250ms heartbeat; 47.38 GiB comparison computer, not 16 GB hardware or real-game idle.'
    if ($LASTEXITCODE -ne 0) { throw ('Measurement failed: ' + $taskRun.Output) }
}
