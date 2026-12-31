# Serial, fresh-name acceptance only. No publishing, production updates or installation.
$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Push-Location $taskRoot
try {
    $taskIndex='artifacts/ui-step4-round4-followup1.json'
    if(Test-Path -LiteralPath $taskIndex){throw 'Fresh run required.'}
    $taskRuns=@()
    function Assert-NoTaskClient {
        if(@(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'" | Where-Object {$_.ExecutablePath -like ($taskRoot+'*')}).Count){throw 'Task client still active. No overlapping builds or input.'}
    }
    function Invoke-Recorded([string]$label,[string[]]$arguments){
        Assert-NoTaskClient
        $taskStarted=(Get-Date).ToString('o')
        & powershell @arguments
        $script:taskRuns+=[ordered]@{label=$label;started=$taskStarted;ended=(Get-Date).ToString('o');exitCode=$LASTEXITCODE;arguments=$arguments}
        ConvertTo-Json -InputObject @($script:taskRuns) -Depth 5 | Set-Content -LiteralPath $taskIndex -Encoding UTF8
        Assert-NoTaskClient
    }
    Invoke-Recorded 'debug-build' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Build-SupplementalDebug.ps1','-Name','ui-step4-supplement-r4-retest-debug1')
    if($taskRuns[-1].exitCode -ne 0){throw 'Do not use an old Debug build.'}
    Invoke-Recorded 'shared-18-menu' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-SupplementalNative.ps1','-Mode','system-menu','-Name','ui-step4-supplement-r4-retest-menu1','-Package','artifacts/ui-step4-supplement-r4-retest-debug1')
    Invoke-Recorded '100-lifecycle' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-SupplementalNative.ps1','-Mode','lifecycle','-Name','ui-step4-supplement-r4-retest-lifecycle1','-Package','artifacts/ui-step4-supplement-r4-retest-debug1')
    Invoke-Recorded 'update-phases' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-SupplementalNative.ps1','-Mode','update','-Name','ui-step4-supplement-r4-retest-update1','-Package','artifacts/ui-step4-supplement-r4-retest-debug1')
    $env:JND_TEST_TRUSTED_BINARY='C:/Program Files/dotnet/dotnet.exe'
    Invoke-Recorded 'observed-direct' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','-Name','ui-step3-step4-r4-observed-direct1','-BinaryDirectory','artifacts/ui-step4-supplement-r4-retest-debug1','-SettingsEntry','-MainEntry')
    Invoke-Recorded 'observed-lifetime-launcher' @('-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','-Name','ui-step3-step4-r4-observed-lifetime1','-BinaryDirectory','artifacts/ui-step4-supplement-r4-retest-debug1','-SettingsEntry','-MainEntry','-SettingsLifetime')
    if(@($taskRuns | Where-Object {$_.exitCode -ne 0}).Count){throw 'One or more cases failed; inspect retained evidence.'}
} finally {Pop-Location}
