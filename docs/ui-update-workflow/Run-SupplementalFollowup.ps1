$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Push-Location $taskRoot
try {
    $taskOutput='artifacts/ui-step4-supplement-followup.json'
    if(Test-Path -LiteralPath $taskOutput){throw 'Keep prior matrix; fresh scripted names required.'}
    if(-not (Test-Path -LiteralPath 'artifacts/ui-step4-supplement-feedback-before6/launch-result.json')){throw 'Before observation still running.'}
    $taskRuns=@()
    function Assert-NoTaskClient {
        if(@(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'" | Where-Object {$_.ExecutablePath -like ($taskRoot+'*')}).Count){throw 'Task client still running; measurements/build must not overlap.'}
    }
    Assert-NoTaskClient
    $taskStarted=(Get-Date).ToString('o')
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-SupplementalNative.ps1 -Mode feedback -Name ui-step4-supplement-feedback-after2 -Package artifacts/ui-step3-r3-standard -DebugPort 9189
    $taskRuns+=@{name='ui-step4-supplement-feedback-after2';startedAt=$taskStarted;endedAt=(Get-Date).ToString('o');runnerExitCode=$LASTEXITCODE}
    ConvertTo-Json -InputObject @($taskRuns) -Depth 5 | Set-Content -LiteralPath $taskOutput -Encoding UTF8
    Assert-NoTaskClient
    $taskStarted=(Get-Date).ToString('o')
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-SupplementalDebug.ps1 -Name ui-step4-supplement-debug3
    $taskBuildExit=$LASTEXITCODE
    $taskRuns+=@{name='ui-step4-supplement-debug3';startedAt=$taskStarted;endedAt=(Get-Date).ToString('o');runnerExitCode=$taskBuildExit}
    ConvertTo-Json -InputObject @($taskRuns) -Depth 5 | Set-Content -LiteralPath $taskOutput -Encoding UTF8
    if($taskBuildExit -ne 0){throw 'Clean Debug build failed; do not use old package.'}
    Assert-NoTaskClient
    $taskStarted=(Get-Date).ToString('o')
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-SupplementalNative.ps1 -Mode lifecycle -Name ui-step4-supplement-lifecycle3 -Package artifacts/ui-step4-supplement-debug3
    $taskRuns+=@{name='ui-step4-supplement-lifecycle3';startedAt=$taskStarted;endedAt=(Get-Date).ToString('o');runnerExitCode=$LASTEXITCODE}
    ConvertTo-Json -InputObject @($taskRuns) -Depth 5 | Set-Content -LiteralPath $taskOutput -Encoding UTF8
    if(@($taskRuns | Where-Object {$_.runnerExitCode -ne 0}).Count){throw 'One or more assertions failed; all original attempts preserved.'}
}finally{Pop-Location}
