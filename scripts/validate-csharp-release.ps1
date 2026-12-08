param([string]$Version = '', [string]$PreviousVersion = '1.0.3')
$ErrorActionPreference = 'Stop'
$releaseRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. (Join-Path $PSScriptRoot 'client-version.ps1')
if (-not $Version) { $Version = (Get-CSharpClientVersion).Raw }
$artifactRoot = Join-Path $releaseRoot 'release-output\release-validation'
$validationRoot = Join-Path $artifactRoot ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $validationRoot -Force | Out-Null
$dist = Join-Path $releaseRoot 'dist-win-x64'
Add-Type -Path (Join-Path $dist 'Jinnangdai.Common.dll')
[Jinnangdai.Common.Installation.ReleasePackage]::Validate($dist)
$zip = Join-Path $releaseRoot "installer_output\Jinnangdai_Portable_v$Version.zip"
$fresh = Join-Path $validationRoot 'fresh'
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $fresh)
[Jinnangdai.Common.Installation.ReleasePackage]::Validate($fresh)
$unknown = Join-Path $fresh 'accidental.cs'
[IO.File]::WriteAllText($unknown, '// release validation fixture')
$blocked = $false
try { [Jinnangdai.Common.Installation.ReleasePackage]::PreflightTarget($fresh, $dist) }
catch { $blocked = $true }
if (-not $blocked) { throw 'An unknown source file did not block the update.' }
[IO.File]::Delete($unknown)
$previousZip = Join-Path $releaseRoot "installer_output\Jinnangdai_Portable_v$PreviousVersion.zip"
if (-not (Test-Path -LiteralPath $previousZip -PathType Leaf)) {
    $previousZip = Join-Path $releaseRoot "installer_output\锦囊妙计_免安装_v$PreviousVersion.zip"
}
$upgraded = $false
if (Test-Path -LiteralPath $previousZip -PathType Leaf) {
    $target = Join-Path $validationRoot 'overlay'
    [IO.Compression.ZipFile]::ExtractToDirectory($previousZip, $target)
    [Jinnangdai.Common.Installation.ReleasePackage]::PreflightTarget($target, $dist)
    $manifest = Get-Content -LiteralPath (Join-Path $dist 'release-manifest.json') -Raw | ConvertFrom-Json
    foreach ($file in $manifest.Files) {
        $destination = Join-Path $target $file.Path
        New-Item -ItemType Directory -Path (Split-Path $destination) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $dist $file.Path) -Destination $destination -Force
    }
    Copy-Item -LiteralPath (Join-Path $dist 'release-manifest.json') -Destination $target -Force
    [Jinnangdai.Common.Installation.ReleasePackage]::RetireLegacyAssets($target)
    [Jinnangdai.Common.Installation.ReleasePackage]::Validate($target)
    $upgraded = $true
}
$installer = Join-Path $releaseRoot "installer_output\Jinnangdai_Setup_v$Version.exe"
if (-not (Test-Path -LiteralPath $installer -PathType Leaf)) { throw "English installer missing: $installer" }
$result = [ordered]@{
    version = $Version; distributionValidated = $true; zipValidated = $true; unknownSourceBlocked = $blocked;
    previousVersion = $PreviousVersion; overlaySimulationValidated = $upgraded; englishPrimaryNames = $true;
    installer = $installer; portable = $zip;
    actualInstallerExecuted = $false; workingDirectory = $validationRoot;
    launcherVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $dist 'Jinnangdai.exe')).FileVersion;
    clientVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $dist 'Jinnangdai.Client.exe')).FileVersion
}
$json = $result | ConvertTo-Json
[IO.File]::WriteAllText((Join-Path $validationRoot 'result.json'), $json)
$json
