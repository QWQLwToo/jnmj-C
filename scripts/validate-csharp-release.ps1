param([string]$Version = '', [string]$PreviousVersion = '1.0.3', [string]$PreviousDirectory = '')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$releaseRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. (Join-Path $PSScriptRoot 'client-version.ps1')
if (-not $Version) { $Version = (Get-CSharpClientVersion).Raw }
$artifactRoot = Join-Path $releaseRoot 'release-output\release-validation'
$validationRoot = Join-Path $artifactRoot ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $validationRoot -Force | Out-Null
$dist = Join-Path $releaseRoot 'dist-win-x64'
$packager = Join-Path $releaseRoot 'src-csharp\Jinnangdai.Packager\bin\x64\Release\net8.0-windows10.0.19041.0\Jinnangdai.Packager.exe'
if (-not (Test-Path -LiteralPath $packager -PathType Leaf)) { throw 'Build the Release x64 packager before validation.' }
& $packager --validate-release $dist
if ($LASTEXITCODE) { throw 'Distribution validation failed.' }
$zip = Join-Path $releaseRoot "installer_output\Jinnangdai_Portable_v$Version.zip"
$fresh = Join-Path $validationRoot 'fresh'
[IO.Compression.ZipFile]::ExtractToDirectory($zip, $fresh)
& $packager --validate-release $fresh
if ($LASTEXITCODE) { throw 'Portable archive validation failed.' }
$unknown = Join-Path $fresh 'accidental.cs'
[IO.File]::WriteAllText($unknown, '// release validation fixture')
$blocked = $false
$validationErrorAction = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    & $packager --preflight-update $fresh $dist 2>$null
    $blocked = $LASTEXITCODE -ne 0
}
finally { $ErrorActionPreference = $validationErrorAction }
if (-not $blocked) { throw 'An unknown source file did not block the update.' }
[IO.File]::Delete($unknown)
$previousZip = Join-Path $releaseRoot "installer_output\Jinnangdai_Portable_v$PreviousVersion.zip"
if (-not (Test-Path -LiteralPath $previousZip -PathType Leaf)) {
    $previousZip = Join-Path $releaseRoot "installer_output\锦囊妙计_免安装_v$PreviousVersion.zip"
}
$upgraded = $false
if ($PreviousDirectory -or (Test-Path -LiteralPath $previousZip -PathType Leaf)) {
    $target = Join-Path $validationRoot 'overlay'
    if ($PreviousDirectory) {
        $source = (Resolve-Path -LiteralPath $PreviousDirectory).ProviderPath
        & $packager --validate-release $source
        if ($LASTEXITCODE) { throw 'Previous package validation failed.' }
        New-Item -ItemType Directory -Path $target | Out-Null
        Get-ChildItem -LiteralPath $source -Force | Copy-Item -Destination $target -Recurse
    }
    else { [IO.Compression.ZipFile]::ExtractToDirectory($previousZip, $target) }
    & $packager --preflight-update $target $dist
    if ($LASTEXITCODE) { throw 'Overlay preflight failed.' }
    $manifest = Get-Content -LiteralPath (Join-Path $dist 'release-manifest.json') -Raw | ConvertFrom-Json
    foreach ($file in $manifest.Files) {
        $destination = Join-Path $target $file.Path
        New-Item -ItemType Directory -Path (Split-Path $destination) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $dist $file.Path) -Destination $destination -Force
    }
    Copy-Item -LiteralPath (Join-Path $dist 'release-manifest.json') -Destination $target -Force
    & $packager --retire-legacy $target
    if ($LASTEXITCODE) { throw 'Legacy asset retirement failed.' }
    & $packager --validate-release $target
    if ($LASTEXITCODE) { throw 'Overlay result validation failed.' }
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
