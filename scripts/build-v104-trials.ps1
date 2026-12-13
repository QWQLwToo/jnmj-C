param([ValidateSet('Release')][string]$Configuration = 'Release', [ValidateSet('A','B')][string[]]$TrialFlavors = @('B'), [ValidateSet('Official','Trial')][string]$ReleaseKind = 'Official', [string]$OutputRoot = '')
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'client-version.ps1')
$releaseVersion = Get-CSharpClientVersion
$version = $releaseVersion.Raw
if ($ReleaseKind -eq 'Official' -and $version -ne $releaseVersion.Numeric) { throw 'Official packages require a stable version in version.props.' }
if ($ReleaseKind -eq 'Official' -and ($TrialFlavors.Count -ne 1 -or $TrialFlavors[0] -ne 'B')) { throw 'Official stable releases use the B shell.' }
$msbuild = 'F:\VisualStudio\Enterprise\MSBuild\Current\Bin\amd64\MSBuild.exe'
if (-not (Test-Path -LiteralPath $msbuild)) { $msbuild = 'msbuild' }
$strict = @('-warnAsError', '-p:TreatWarningsAsErrors=true')
$versionFolder = 'v' + $version.Replace('.', '')
$run = if ($OutputRoot) { [IO.Path]::GetFullPath($OutputRoot) } else { Join-Path $repo ('release-output\' + $versionFolder + '\build-' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
if (Test-Path -LiteralPath $run) { throw 'Use a fresh build output directory.' }
New-Item -ItemType Directory -Path $run -Force | Out-Null
$stage = Join-Path $run 'common'
$launcher = Join-Path $run 'launcher'
Push-Location -LiteralPath $repo
try {
    $lock = Get-Content -LiteralPath 'csharp-components.lock.json' -Raw | ConvertFrom-Json
    if ($lock.schema -ne 1 -or $lock.components.Count -ne 2) { throw 'Invalid component lock.' }
    foreach ($component in $lock.components) {
        $payload = [IO.Path]::GetFullPath((Join-Path $repo $component.file))
        $payloadRoot = [IO.Path]::GetFullPath((Join-Path $repo 'src-csharp\Jinnangdai.Resources\Payload')) + [IO.Path]::DirectorySeparatorChar
        if (-not $payload.StartsWith($payloadRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Component path escaped payload directory.' }
        if ((Get-Item -LiteralPath $payload).Length -ne $component.bytes -or (Get-FileHash -LiteralPath $payload).Hash -ne $component.sha256) { throw "Component mismatch: $($component.component)" }
    }
    & $msbuild 'src-csharp\Jinnangdai.sln' -p:Configuration=$Configuration -p:Platform=x64 -restore -verbosity:minimal @strict
    if ($LASTEXITCODE) { throw 'Solution build failed.' }
    dotnet test 'src-csharp\Jinnangdai.Tests\Jinnangdai.Tests.csproj' -c $Configuration -p:Platform=x64 --no-build --logger "trx;LogFileName=regression.trx" --results-directory (Join-Path $run 'tests') --verbosity minimal @strict
    if ($LASTEXITCODE) { throw 'Regression tests failed.' }
    & (Join-Path $PSScriptRoot 'test-client-version.ps1')
    dotnet publish 'src-csharp\Jinnangdai.Launcher\Jinnangdai.Launcher.csproj' -c $Configuration -r win-x64 -p:Platform=x64 --self-contained true -p:PublishAot=true -p:PublishDir="$launcher\" @strict
    if ($LASTEXITCODE) { throw 'Native launcher publish failed.' }
    & $msbuild 'src-csharp\Jinnangdai.Shell\Jinnangdai.Shell.csproj' -t:Publish -p:Configuration=$Configuration -p:Platform=x64 -p:PublishDir="$stage\" -p:DebugType=None -p:DebugSymbols=false -verbosity:minimal @strict
    if ($LASTEXITCODE) { throw 'Shell publish failed.' }
    if (-not (Test-Path -LiteralPath (Join-Path $stage 'Jinnangdai.Assets.dll') -PathType Leaf)) { throw 'Static assets DLL missing from runtime publish.' }
    $packager = Join-Path $repo "src-csharp\Jinnangdai.Packager\bin\x64\$Configuration\net8.0-windows10.0.19041.0\Jinnangdai.Packager.exe"
    $shell = Join-Path $repo "src-csharp\Jinnangdai.Shell\bin\x64\$Configuration\net8.0-windows10.0.19041.0"
    Copy-Item -LiteralPath (Join-Path $launcher 'Jinnangdai.exe') -Destination $stage -Force
    foreach ($relative in @('App.xbf','Views\MainWindow.xbf','Views\SettingsWindow.xbf','Views\BrowserPopupSurface.xbf','Jinnangdai.Client.pri')) {
        $source = Join-Path $shell $relative
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing XAML resource: $relative" }
        $destination = Join-Path $stage $relative
        New-Item -ItemType Directory -Path (Split-Path $destination) -Force | Out-Null
        Copy-Item -LiteralPath $source -Destination $destination -Force
    }
    foreach ($relative in @('Microsoft.UI.Xaml\Assets\map.html','Jinnangdai.Core.dll','Jinnangdai.Core.bin','payload.dat')) {
        $path = Join-Path $stage $relative
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
    $nativeArchive = Join-Path $run 'native-resources.bin'
    & $packager --pack-native-resources $stage $nativeArchive
    if ($LASTEXITCODE) { throw 'Native resources packing failed.' }
    & $msbuild 'src-csharp\Jinnangdai.Resources\Jinnangdai.Resources.csproj' -t:Build -p:Configuration=$Configuration -p:Platform=x64 -p:BuildProjectReferences=false -p:NativeResourceArchivePath="$nativeArchive" -verbosity:minimal @strict
    if ($LASTEXITCODE) { throw 'Resource assembly build failed.' }
    Copy-Item -LiteralPath (Join-Path $repo "src-csharp\Jinnangdai.Resources\bin\x64\$Configuration\net8.0-windows10.0.19041.0\Jinnangdai.Resources.dll") -Destination $stage -Force
    Get-ChildItem -LiteralPath $stage -Recurse -File | Where-Object { $_.Extension -in @('.pri','.xbf','.winmd','.mui') } | Remove-Item -Force
    Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination (Join-Path $stage 'LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $repo 'winui-docs\ThirdPartyNotices.txt') -Destination $stage
    # No installer, certificate creation, release upload, or production dist overwrite.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $packages = @()
    foreach ($flavor in $TrialFlavors) {
        $name = if ($ReleaseKind -eq 'Official') { "Jinnangdai_v${version}" } else { "Jinnangdai_v${version}_$flavor" }
        $dir = Join-Path $run $name
        New-Item -ItemType Directory -Path $dir | Out-Null
        Get-ChildItem -LiteralPath $stage -Force | Copy-Item -Destination $dir -Recurse -Force
        if ($ReleaseKind -eq 'Trial') { [IO.File]::WriteAllText((Join-Path $dir 'trial-flavor.txt'), $flavor) }
        & $packager --write-manifest $dir
        if ($LASTEXITCODE) { throw "Manifest failed: $flavor" }
        $zip = Join-Path $run $(if ($ReleaseKind -eq 'Official') { "Jinnangdai_Portable_v${version}.zip" } else { "Jinnangdai_Portable_v${version}_Trial${flavor}.zip" })
        [IO.Compression.ZipFile]::CreateFromDirectory($dir, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
        $check = Join-Path $run "check-$flavor"
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, $check)
        & $packager --validate-release $check
        if ($LASTEXITCODE) { throw "Extracted package validation failed: $flavor" }
        $packages += [pscustomobject]@{ Flavor=$flavor;ReleaseKind=$ReleaseKind;Version=$version;Zip=$zip;Directory=$dir;Extracted=$check;Sha256=(Get-FileHash -LiteralPath $zip).Hash;Bytes=(Get-Item -LiteralPath $zip).Length }
    }
    $packages | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'packages.json') -Encoding utf8
    $index = if ($ReleaseKind -eq 'Official') { 'release-packages.json' } else { 'trial-packages.json' }
    Copy-Item -LiteralPath (Join-Path $run 'packages.json') -Destination (Join-Path (Split-Path -Parent $run) $index) -Force
    Write-Host "PACKAGES_READY kind=$ReleaseKind $run"
}
finally { Pop-Location }
