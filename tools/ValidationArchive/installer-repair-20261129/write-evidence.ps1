$ErrorActionPreference = 'Stop'
$workspaceRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
function File-Evidence([string]$relative) {
    $path = Join-Path $workspaceRoot $relative
    [ordered]@{path=$relative.Replace('\','/'); bytes=(Get-Item -LiteralPath $path).Length;
        sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
}
function Test-Counters([string]$relative) {
    [xml]$run = Get-Content -LiteralPath (Join-Path $workspaceRoot $relative) -Raw
    $counts = $run.TestRun.ResultSummary.Counters
    if ([int]$counts.total -ne 599 -or [int]$counts.passed -ne 599 -or [int]$counts.failed -ne 0) {
        throw "Unexpected test counters: $relative"
    }
    [ordered]@{total=[int]$counts.total; passed=[int]$counts.passed; failed=[int]$counts.failed;
        notExecuted=[int]$counts.notExecuted; report=$relative}
}
$native = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'native-helper-summary.json') -Raw | ConvertFrom-Json
$download = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'official-download-verification.json') -Raw | ConvertFrom-Json
$packageValidation = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'package-validation.json') -Raw | ConvertFrom-Json
$helper = File-Evidence 'installer/obj/Jinnangdai.SetupHost.exe'
if ($native.passed -ne 10 -or $native.helperSha256 -ne $helper.sha256 -or $download.helperSha256 -ne $helper.sha256) {
    throw 'Native checks did not use the packaged maintenance host.'
}
$releaseLog = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'release-build.log') -Raw
if ($releaseLog -notmatch 'All Tasks Succeeded!' -or $releaseLog -notmatch '7/7 passed' -or $releaseLog -match '(?im)^\s*Warning:') {
    throw 'Full release build did not pass every gate.'
}
if (-not $download.sha512Matched -or -not $download.microsoftSignatureVerified) { throw 'Official runtime checks failed.' }
$sources = @(
    'build-csharp.ps1', 'installer/setup.iss', 'installer/prerequisites.iss',
    'src-csharp/Jinnangdai.SetupHost/Jinnangdai.SetupHost.csproj',
    'src-csharp/Jinnangdai.SetupHost/Program.cs', 'src-csharp/Jinnangdai.SetupHost/SetupOperations.cs',
    'src-csharp/Jinnangdai.Common/Runtime/WebViewRuntimeSelection.cs',
    'src-csharp/Jinnangdai.Common/Runtime/ClientLaunchContext.cs',
    'src-csharp/Jinnangdai.Common/Installation/InstallerMaintenance.cs',
    'src-csharp/Jinnangdai.Common/Installation/ReleasePackage.cs',
    'src-csharp/Jinnangdai.Launcher/RuntimeDiscovery.cs',
    'src-csharp/Jinnangdai.Launcher/Jinnangdai.Launcher.csproj',
    'src-csharp/Jinnangdai.Tests/InstallerStabilityTests.cs',
    'src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj', 'src-csharp/Jinnangdai.sln',
    'scripts/prepare-installer-prerequisites.ps1', 'scripts/test-installer-prerequisites.ps1',
    'scripts/test-installer-host.ps1', 'scripts/validate-csharp-release.ps1'
)
$products = @(
    'installer_output/锦囊妙计_Setup_v1.0.3.exe', 'installer_output/锦囊妙计_免安装_v1.0.3.zip',
    'dist-win-x64/Jinnangdai.exe', 'dist-win-x64/Jinnangdai.Client.exe',
    'dist-win-x64/Jinnangdai.Client.dll', 'dist-win-x64/Jinnangdai.Common.dll',
    'dist-win-x64/Jinnangdai.Resources.dll', 'dist-win-x64/release-manifest.json',
    'installer/obj/Jinnangdai.SetupHost.exe'
)
$documents = @(
    'winui-docs/RELEASE_v1.0.3.md', 'winui-docs/CHANGELOG_AUDIT_v1.0.3.md', 'winui-docs/VALIDATION_v1.0.3.md',
    'artifacts/installer-repair-20261129/installer-repair-report.md',
    'artifacts/installer-repair-20261129/debug-build.log', 'artifacts/installer-repair-20261129/debug-tests.log',
    'artifacts/installer-repair-20261129/release-build.log', 'artifacts/installer-repair-20261129/release-tests.log',
    'artifacts/installer-repair-20261129/tests/debug-tests.trx',
    'artifacts/installer-repair-20261129/tests/release-tests.trx',
    'artifacts/installer-repair-20261129/native-helper-summary.json',
    'artifacts/installer-repair-20261129/official-download-verification.json',
    'artifacts/installer-repair-20261129/official-download.ini',
    'artifacts/installer-repair-20261129/official-signature.ini',
    'artifacts/installer-repair-20261129/package-validation.json',
    'artifacts/installer-repair-20261129/prerequisites.ini',
    'artifacts/installer-repair-20261129/install-maintenance.json',
    'artifacts/installer-repair-20261129/verify-official-download.ps1'
)
$signature = Get-AuthenticodeSignature -LiteralPath (Join-Path $workspaceRoot $products[0])
if ($null -eq $signature.SignerCertificate) { throw 'Candidate installer was not signed.' }
$evidence = [ordered]@{
    schema=1; date='2026-11-29'; timezone='America/Los_Angeles'; version='1.0.3'; published=$false;
    debug=Test-Counters 'artifacts/installer-repair-20261129/tests/debug-tests.trx';
    release=Test-Counters 'artifacts/installer-repair-20261129/tests/release-tests.trx';
    strictDebugBuildExitCode=0; fullReleaseBuildExitCode=0; innoWarningCount=0;
    installerUnitCases=41; metadataCases=7; nativeHelperCases=10;
    officialDownload=$download; packageValidation=$packageValidation;
    installerSignature=[ordered]@{present=$true; status=$signature.Status.ToString();
        message=$signature.StatusMessage; subject=$signature.SignerCertificate.Subject;
        thumbprint=$signature.SignerCertificate.Thumbprint; trustStoreModified=$false};
    actualInstallerExecuted=$false; uiOpened=$false; systemRuntimeModified=$false; productionAccountsUsed=$false;
    sources=@($sources | ForEach-Object { File-Evidence $_ });
    products=@($products | ForEach-Object { File-Evidence $_ });
    evidence=@($documents | ForEach-Object { File-Evidence $_ });
    unverified=@('Clean-machine installation and missing-system-runtime UI', 'Official wizard, UAC, cancellation UI and restart',
        'Actual upgrade/uninstall and alternate-credential elevation', 'v1.0.2 overlay simulation: old ZIP absent',
        'Future complete bundled-runtime package pipeline', 'Current-candidate game/UI/DPI/native-stability/long-duration matrix')
}
$evidence | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'evidence.json') -Encoding UTF8
Write-Output 'Current candidate, source, test and report fingerprints recorded.'
