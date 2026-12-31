$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Push-Location $taskRoot
try {
    $taskOutput='artifacts/ui-step4-supplement-matrix.json'
    if(Test-Path -LiteralPath $taskOutput){throw 'Preserve previous attempts; fresh matrix required.'}
    $taskRuns=@()
    foreach($taskCase in @(
        @{mode='update';name='ui-step4-supplement-update1';package='artifacts/ui-step4-supplement-debug2';port=9188},
        @{mode='feedback';name='ui-step4-supplement-feedback-before1';package='artifacts/ui-step2-before-package';port=9188},
        @{mode='feedback';name='ui-step4-supplement-feedback-after1';package='artifacts/ui-step3-r3-standard';port=9189}
    )){
        if(@(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'" | Where-Object {$_.ExecutablePath -like ($taskRoot+'*')}).Count){throw 'Diagnostic client still running; do not overlap.'}
        $taskStarted=(Get-Date).ToString('o')
        & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-SupplementalNative.ps1 -Mode $taskCase.mode -Name $taskCase.name -Package $taskCase.package -DebugPort $taskCase.port
        $taskRuns+=[ordered]@{name=$taskCase.name;mode=$taskCase.mode;package=$taskCase.package;startedAt=$taskStarted;endedAt=(Get-Date).ToString('o');runnerExitCode=$LASTEXITCODE}
        ConvertTo-Json -InputObject @($taskRuns) -Depth 5 | Set-Content -LiteralPath $taskOutput -Encoding UTF8
    }
    if(@($taskRuns | Where-Object {$_.runnerExitCode -ne 0}).Count){throw 'Some supplemental runs failed; preserve every attempt.'}
}finally{Pop-Location}
