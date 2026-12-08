$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Push-Location $taskRoot
try {
    foreach ($taskRun in @(
        @{Package='ui-step2-after-package';Output='ui-step2-after';Rounds=3;Seconds=30},
        @{Package='ui-step2-before-package';Output='ui-step2-before-idle';Rounds=1;Seconds=300},
        @{Package='ui-step2-after-package';Output='ui-step2-after-idle';Rounds=1;Seconds=300}
    )) {
        & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Measure-Baseline.ps1 -PackageDirectory ('artifacts/' + $taskRun.Package) -OutputRoot ('artifacts/' + $taskRun.Output) -Rounds $taskRun.Rounds -Seconds $taskRun.Seconds -Classification 'Exact imported source comparison; Release unpacked diagnostic fixture with 250ms heartbeat; 47.38 GiB comparison computer, not 16 GB hardware or real-game idle.'
        if ($LASTEXITCODE -ne 0) { throw ('Measurement failed: ' + $taskRun.Output) }
    }
} finally { Pop-Location }
