# Fixed, serial handoff run. Every output must be fresh; failures are never overwritten.
$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Push-Location $taskRoot
try {
    $taskClients=@(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'" | Where-Object {$_.ExecutablePath -like ($taskRoot+'*')})
    if($taskClients.Count){throw 'Another task diagnostic is still running.'}
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-r4-settings-lifetime-final-launcher -BinaryDirectory artifacts/ui-step3-r4-fixture-final -SettingsEntry -MainEntry -SettingsLifetime -UseLauncher
    if($LASTEXITCODE -ne 0){throw 'Final launcher lifetime failed; inspect preserved evidence.'}
    $env:JND_TEST_TRUSTED_BINARY='C:/Program Files/dotnet/dotnet.exe'
    $env:JND_TEST_DIFFERENT_PUBLISHER_BINARY='C:/Program Files (x86)/Microsoft/EdgeWebView/Application/159.0.4402.43/msedgewebview2.exe'
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-Step3Round3Native.ps1 -BinaryDirectory artifacts/ui-step3-r4-fixture-final -Prefix ui-step3-r4-final
    if($LASTEXITCODE -ne 0){throw 'Final nine-case matrix failed; inspect preserved evidence.'}
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-SupplementalDebug.ps1 -Name ui-step4-supplement-step3-r4-final-debug
    if($LASTEXITCODE -ne 0){throw 'Shared-menu Debug build failed.'}
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-SupplementalNative.ps1 -Mode system-menu -Name ui-step4-supplement-step3-r4-final-menu -Package artifacts/ui-step4-supplement-step3-r4-final-debug
    if($LASTEXITCODE -ne 0){throw 'Shared-menu eighteen paths failed.'}
    & powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-Step3Diagnostic.ps1 -Name ui-step3-r4-standard
    if($LASTEXITCODE -ne 0){throw 'Standard Release build failed.'}
    & dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -c Release -p:Platform=x64 --logger 'trx;LogFileName=round4.trx' --results-directory artifacts/ui-step3-r4-tests
    if($LASTEXITCODE -ne 0){throw 'Full explicit-signature test suite failed; preserve first TRX before any rerun.'}
} finally {Pop-Location}
