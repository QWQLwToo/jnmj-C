param(
    [string]$Configuration = "Release",
    [string]$Win7RuntimeDirectory = '',
    [switch]$SkipWin7,
    [switch]$NoPause
)

# Keep this script UTF-8 with BOM for Windows PowerShell 5.1.
$ErrorActionPreference = "Stop"
# Native .NET tools emit UTF-8 when redirected. PowerShell 5.1 otherwise
# decodes them using the system code page, corrupting Chinese build output.
$previousConsoleEncoding = [Console]::OutputEncoding
$previousPipelineEncoding = $OutputEncoding
$OutputEncoding = [Text.UTF8Encoding]::new($false)
[Console]::OutputEncoding = $OutputEncoding
# Windows Explorer and shortcut launches can expose different console/input
# states. Make the interactive behavior explicit: direct runs stay open unless
# the caller opts out for automation with -NoPause.
$pauseOnExit = -not $NoPause
$buildFailure = $null
$buildLock = $null

Push-Location -LiteralPath $PSScriptRoot
try {
. (Join-Path $PSScriptRoot 'scripts\csharp-build-diagnostics.ps1')
. (Join-Path $PSScriptRoot 'scripts\csharp-release-output.ps1')
$buildLock = Enter-CSharpBuildLock -Workspace $PSScriptRoot
Assert-ReleaseDirectoryUnlocked -Directory (Join-Path $PSScriptRoot 'dist-win-x64')
# Stable line-oriented output also works in narrow terminals and saved logs;
# the animated terminal logger otherwise redraws progress hundreds of times.
$strictBuildArguments = @('-warnAsError', '-p:TreatWarningsAsErrors=true', '-tl:off')
$isccExe = "F:\Inno Setup 7\ISCC.exe"
if (-not (Test-Path -LiteralPath $isccExe -PathType Leaf)) {
    throw "Inno Setup 7 not found at $isccExe. A complete release requires the installer compiler."
}
. (Join-Path $PSScriptRoot 'scripts\client-version.ps1')
$clientVersion = (Get-CSharpClientVersion).Raw
if (-not $SkipWin7 -and -not $Win7RuntimeDirectory) { $Win7RuntimeDirectory = Join-Path $PSScriptRoot 'artifacts\WebView2-109-x64' }
if (-not $SkipWin7 -and -not (Test-Path -LiteralPath (Join-Path $Win7RuntimeDirectory 'msedgewebview2.exe') -PathType Leaf)) {
    throw 'The complete release requires an extracted WebView2 109 x64 fixed runtime. Set -Win7RuntimeDirectory to its directory.'
}

Write-Host "==> [1/6] Building solution (MSBuild x64)..." -ForegroundColor Cyan
$componentLock = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'csharp-components.lock.json') -Raw | ConvertFrom-Json
if ($componentLock.schema -ne 1 -or $componentLock.components.Count -ne 2) { throw 'Invalid component release lock.' }
foreach ($component in $componentLock.components) {
    $payloadPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot $component.file))
    $payloadRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'src-csharp\Jinnangdai.Resources\Payload')) + [IO.Path]::DirectorySeparatorChar
    if (-not $payloadPath.StartsWith($payloadRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Component lock path escaped payload directory.' }
    if ((Get-Item -LiteralPath $payloadPath).Length -ne $component.bytes -or
        (Get-FileHash -LiteralPath $payloadPath -Algorithm SHA256).Hash -ne $component.sha256) {
        throw "Component release lock mismatch: $($component.component). Re-verify upstream components before packaging."
    }
}
$msBuildExe = "F:\VisualStudio\Enterprise\MSBuild\Current\Bin\amd64\MSBuild.exe"
if (-not (Test-Path $msBuildExe)) {
    $msBuildExe = "msbuild"
}

& $msBuildExe "src-csharp\Jinnangdai.sln" -p:Configuration=$Configuration -p:Platform=x64 -restore -verbosity:minimal @strictBuildArguments
if ($LASTEXITCODE -ne 0) {
    throw "Build failed!"
}

Write-Host "    -> Building the standalone WebView2 verification host (not included in release files)..." -ForegroundColor Gray
dotnet build "src-csharp\Jinnangdai.WebViewSmoke\Jinnangdai.WebViewSmoke.csproj" -c $Configuration -p:Platform=x64 --verbosity minimal @strictBuildArguments
if ($LASTEXITCODE -ne 0) { throw "WebView2 verification host build failed!" }

Write-Host "==> [2/6] Running unit tests..." -ForegroundColor Cyan
dotnet test "src-csharp\Jinnangdai.Tests\Jinnangdai.Tests.csproj" -c $Configuration -p:Platform=x64 --no-build --verbosity minimal @strictBuildArguments
if ($LASTEXITCODE -ne 0) {
    throw "Tests failed!"
}
& (Join-Path $PSScriptRoot 'scripts\test-installer-prerequisites.ps1')
& (Join-Path $PSScriptRoot 'scripts\test-client-version.ps1')
& (Join-Path $PSScriptRoot 'scripts\test-csharp-build-output.ps1')
& (Join-Path $PSScriptRoot 'scripts\test-csharp-release-output.ps1')

Write-Host "==> [3/6] Publishing the dependency-checking native launcher..." -ForegroundColor Cyan
$launcherPublishDir = Join-Path $PSScriptRoot "src-csharp\Jinnangdai.Launcher\bin\$Configuration\net8.0-windows10.0.19041.0\win-x64\publish"
dotnet publish "src-csharp\Jinnangdai.Launcher\Jinnangdai.Launcher.csproj" -c $Configuration -r win-x64 -p:Platform=x64 --self-contained true -p:PublishAot=true -p:PublishDir="$launcherPublishDir\" @strictBuildArguments
if ($LASTEXITCODE -ne 0) { throw "Native launcher publish failed! Install the Visual C++ x64 build tools and retry." }

Write-Host "    -> Publishing the runtime-independent installer maintenance host..." -ForegroundColor Gray
$setupHostPublishDir = Join-Path $PSScriptRoot "artifacts\setup-host\$Configuration"
dotnet publish "src-csharp\Jinnangdai.SetupHost\Jinnangdai.SetupHost.csproj" -c $Configuration -r win-x64 -p:Platform=x64 --self-contained true -p:PublishAot=true -p:PublishDir="$setupHostPublishDir\" @strictBuildArguments
if ($LASTEXITCODE -ne 0) { throw "Native installer maintenance host publish failed!" }
New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot 'installer\obj') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $setupHostPublishDir 'Jinnangdai.SetupHost.exe') -Destination (Join-Path $PSScriptRoot 'installer\obj\Jinnangdai.SetupHost.exe') -Force

Write-Host "==> [4/6] Publishing only SDK runtime items to a clean staging directory..." -ForegroundColor Cyan
$stagingBase = Join-Path $PSScriptRoot "artifacts\release-staging"
$stagingDir = Join-Path $stagingBase ([Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null
& $msBuildExe "src-csharp\Jinnangdai.Shell\Jinnangdai.Shell.csproj" -t:Publish -p:Configuration=$Configuration -p:Platform=x64 -p:PublishDir="$stagingDir\" -p:DebugType=None -p:DebugSymbols=false -verbosity:minimal @strictBuildArguments
if ($LASTEXITCODE -ne 0) { throw "Runtime publish failed!" }
if (-not (Test-Path -LiteralPath (Join-Path $stagingDir 'Jinnangdai.Assets.dll') -PathType Leaf)) { throw 'Static assets DLL missing from runtime publish.' }
$packagerExe = Join-Path $PSScriptRoot "src-csharp\Jinnangdai.Packager\bin\x64\$Configuration\net8.0-windows10.0.19041.0\Jinnangdai.Packager.exe"
Copy-Item (Join-Path $launcherPublishDir "Jinnangdai.exe") (Join-Path $stagingDir "Jinnangdai.exe") -Force
# WinUI's unpackaged Publish target omits these generated runtime resources.
$shellOutput = Join-Path $PSScriptRoot "src-csharp\Jinnangdai.Shell\bin\x64\$Configuration\net8.0-windows10.0.19041.0"
foreach ($relative in @("App.xbf", "Views\MainWindow.xbf", "Views\SettingsWindow.xbf", "Views\BrowserPopupSurface.xbf", "Jinnangdai.Client.pri")) {
    $source = Join-Path $shellOutput $relative
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing WinUI runtime resource: $relative" }
    $destination = Join-Path $stagingDir $relative
    New-Item -ItemType Directory -Path (Split-Path $destination) -Force | Out-Null
    Copy-Item -LiteralPath $source -Destination $destination -Force
}
# This SDK template is only used by MapControl, which this client does not use.
$unusedMapTemplate = Join-Path $stagingDir "Microsoft.UI.Xaml\Assets\map.html"
if (Test-Path -LiteralPath $unusedMapTemplate) { Remove-Item -LiteralPath $unusedMapTemplate -Force }
# These files are compiled into encrypted resource entries instead of being distributed separately.
foreach ($file in @("Jinnangdai.Core.dll", "Jinnangdai.Core.bin", "payload.dat")) {
    $candidate = Join-Path $stagingDir $file
    if (Test-Path -LiteralPath $candidate) { Remove-Item -LiteralPath $candidate -Force }
}
# Keep native MUI resources in the SDK layout: startup must also work from read-only Program Files.
$nativeArchive = $stagingDir + ".resources.bin"
& $packagerExe --pack-native-resources $stagingDir $nativeArchive
if ($LASTEXITCODE -ne 0) { throw "Native resource encryption failed!" }
& $msBuildExe "src-csharp\Jinnangdai.Resources\Jinnangdai.Resources.csproj" -t:Build -p:Configuration=$Configuration -p:Platform=x64 -p:BuildProjectReferences=false -p:NativeResourceArchivePath="$nativeArchive" -verbosity:minimal @strictBuildArguments
if ($LASTEXITCODE -ne 0) { throw "Resource assembly build failed!" }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "src-csharp\Jinnangdai.Resources\bin\x64\$Configuration\net8.0-windows10.0.19041.0\Jinnangdai.Resources.dll") -Destination (Join-Path $stagingDir "Jinnangdai.Resources.dll") -Force
# Only these compiled resources were packed above; no extension-based target cleanup.
Get-ChildItem -LiteralPath $stagingDir -Recurse -File | Where-Object { $_.Extension -in @('.pri', '.xbf', '.winmd', '.mui') } | Remove-Item -Force
Remove-Item -LiteralPath $nativeArchive -Force
Write-Host "==> [5/6] Validating clean runtime distribution..." -ForegroundColor Cyan

Write-Host "    -> Signing and validating the candidate before replacing dist-win-x64..." -ForegroundColor Gray
$certName = "CN=Jinnangdai Secure Client"
$cert = Get-ChildItem -Path Cert:\CurrentUser\My -CodeSigningCert | Where-Object { $_.Subject -eq $certName -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) } | Sort-Object NotAfter -Descending | Select-Object -First 1
if (-not $cert) {
    throw "An existing, valid code-signing certificate is required: $certName. No certificate or trust setting was created. Existing dist-win-x64 was preserved."
}
if ($cert) {
    Set-AuthenticodeSignature -FilePath (Join-Path $stagingDir "Jinnangdai.exe") -Certificate $cert -HashAlgorithm SHA256 -ErrorAction Stop | Out-Null
    Set-AuthenticodeSignature -FilePath (Join-Path $stagingDir "Jinnangdai.Client.exe") -Certificate $cert -HashAlgorithm SHA256 -ErrorAction Stop | Out-Null
    Set-AuthenticodeSignature -FilePath (Join-Path $stagingDir "Jinnangdai.Resources.dll") -Certificate $cert -HashAlgorithm SHA256 -ErrorAction Stop | Out-Null
    Set-AuthenticodeSignature -FilePath (Join-Path $PSScriptRoot 'installer\obj\Jinnangdai.SetupHost.exe') -Certificate $cert -HashAlgorithm SHA256 -ErrorAction Stop | Out-Null
    $installerOutDir = "installer_output"
    if (-not (Test-Path $installerOutDir)) { New-Item -ItemType Directory -Path $installerOutDir -Force | Out-Null }
    Export-Certificate -Cert $cert -FilePath (Join-Path $installerOutDir "Jinnangdai_RootCA.cer") -Force -ErrorAction Stop | Out-Null
}

# A failed manifest/native-resource check must leave the previous output intact.
foreach ($required in @('Jinnangdai.Client.dll', 'Jinnangdai.Assets.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $stagingDir $required) -PathType Leaf)) { throw "Candidate runtime assembly missing: $required" }
}
& $packagerExe --write-manifest $stagingDir
if ($LASTEXITCODE -ne 0) { throw "Candidate release manifest validation failed! Existing dist-win-x64 was preserved." }
$promotion = Publish-CSharpReleaseDirectory -Workspace $PSScriptRoot -Candidate $stagingDir -Validate {
    param($directory)
    & $packagerExe --validate-release $directory
    if ($LASTEXITCODE -ne 0) { throw 'Candidate release validation failed. Existing output was preserved.' }
}
$distDir = $promotion.Directory
if ($promotion.Backup) { Write-Host "    -> Previous output preserved at: $($promotion.Backup)" -ForegroundColor Gray }

Write-Host "==> [6/6] Compiling Inno Setup 7 Installer & Portable Archive..." -ForegroundColor Cyan
$installerOutDir = "installer_output"
if (-not (Test-Path $installerOutDir)) {
    New-Item -ItemType Directory -Path $installerOutDir -Force | Out-Null
}

# Generate green portable edition
Write-Host "    -> Packing green portable edition (Jinnangdai_Portable_v$clientVersion.zip)..." -ForegroundColor Gray
$portableZip = Join-Path $installerOutDir "Jinnangdai_Portable_v$clientVersion.zip"
if (Test-Path $portableZip) { Remove-Item $portableZip -Force }
Compress-Archive -Path "$distDir\*" -DestinationPath $portableZip -CompressionLevel Optimal

Write-Host "    -> Verifying portable archive against the shared release manifest..." -ForegroundColor Gray
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipCheckDir = Join-Path $stagingBase ([Guid]::NewGuid().ToString("N"))
[IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path -LiteralPath $portableZip).Path, $zipCheckDir)
& $packagerExe --validate-release $zipCheckDir
if ($LASTEXITCODE -ne 0) { throw "Portable release verification failed!" }
# The path is a generated child of the dedicated staging base.
if (-not ([IO.Path]::GetFullPath($zipCheckDir).StartsWith([IO.Path]::GetFullPath($stagingBase) + [IO.Path]::DirectorySeparatorChar))) { throw "Unexpected verification path" }
Remove-Item -LiteralPath $zipCheckDir -Recurse -Force
& $packagerExe --installer-include $distDir (Join-Path $PSScriptRoot "installer\obj\release-files.iss")
if ($LASTEXITCODE -ne 0) { throw "Installer file list generation failed!" }
& (Join-Path $PSScriptRoot 'scripts\prepare-installer-prerequisites.ps1') -RuntimeConfig (Join-Path $distDir 'Jinnangdai.Client.runtimeconfig.json') -Output (Join-Path $PSScriptRoot 'installer\obj\prerequisites.ini')
& (Join-Path $PSScriptRoot 'scripts\test-installer-host.ps1') -Helper (Join-Path $PSScriptRoot 'installer\obj\Jinnangdai.SetupHost.exe') -PayloadDirectory $distDir

# Compile Inno Setup 7, including warnings that otherwise return exit code zero.
Write-Host "    -> Compiling Inno Setup 7 script..." -ForegroundColor Gray
Invoke-InnoSetupChecked -Compiler $isccExe -Script (Join-Path $PSScriptRoot 'installer\setup.iss') -CompilerArguments @("--define=MyAppVersion=$clientVersion")
$setupExe = Join-Path $installerOutDir "Jinnangdai_Setup_v$clientVersion.exe"
if (-not (Test-Path -LiteralPath $setupExe -PathType Leaf)) { throw "Installer output missing: $setupExe" }
if ($cert) {
    Write-Host "    -> Signing installer executable..." -ForegroundColor Gray
    Set-AuthenticodeSignature -FilePath $setupExe -Certificate $cert -HashAlgorithm SHA256 -ErrorAction Stop | Out-Null
}

if (-not $SkipWin7) {
Write-Host "    -> Building the separate Windows 7 SP1 x64 client and installer..." -ForegroundColor Gray
$win7Payload = Join-Path $PSScriptRoot ('artifacts\release-staging\win7-' + [Guid]::NewGuid().ToString('N'))
$win7Output = Join-Path $PSScriptRoot ('installer_output\win7-v' + $clientVersion + '-' + [Guid]::NewGuid().ToString('N'))
& (Join-Path $PSScriptRoot 'scripts\build-win7-payload.ps1') -RuntimeDirectory $Win7RuntimeDirectory -PackageDirectory $win7Payload -Configuration $Configuration
& (Join-Path $PSScriptRoot 'scripts\build-win7-installer.ps1') -PackageDirectory $win7Payload -OutputRoot $win7Output -Compiler $isccExe -Certificate $cert
}

# The English primary names are also recognized by previously shipped clients.

Write-Host "==> Build and packaging complete." -ForegroundColor Green
Write-Host "    [Main Program] dist-win-x64\Jinnangdai.exe (Digitally Signed, Window Icon, Equal Tabs, Dual-Window)" -ForegroundColor Yellow
Write-Host "    [Encrypted Resources] dist-win-x64\Jinnangdai.Resources.dll (Core assembly and scripts, memory-only decryption)" -ForegroundColor Yellow
Write-Host "    [Encrypted UI/Locales] Native resources and all language folders embedded in Jinnangdai.Resources.dll" -ForegroundColor Yellow
Write-Host "    [Release Manifest] dist-win-x64\release-manifest.json (runtime allowlist and SHA-256)" -ForegroundColor Yellow
Write-Host "    [Pure Clean Dir] dist-win-x64 (native launcher, runtime-only client files, zero debug files or raw js)" -ForegroundColor Yellow
Write-Host "    [Green Portable] installer_output\Jinnangdai_Portable_v$clientVersion.zip (No installation required)" -ForegroundColor Yellow
Write-Host "    [Signed Installer] installer_output\Jinnangdai_Setup_v$clientVersion.exe (Digitally Signed, Inno Setup 7)" -ForegroundColor Yellow
if (-not $SkipWin7) { Write-Host "    [Windows 7 SP1 x64 candidate] $win7Output\Jinnangdai_Win7_Setup_v$clientVersion.exe (target-system validation pending)" -ForegroundColor Yellow }
}
catch {
    $buildFailure = $_
    Write-Host "`n[锦囊妙计构建失败] $($buildFailure.Exception.Message)" -ForegroundColor Red
    Write-Host $buildFailure.InvocationInfo.PositionMessage -ForegroundColor DarkRed
    Write-Host $buildFailure.ScriptStackTrace -ForegroundColor DarkGray
}
finally {
    if ($null -ne $buildLock) { $buildLock.Dispose() }
    Pop-Location
    [Console]::OutputEncoding = $previousConsoleEncoding
    $OutputEncoding = $previousPipelineEncoding
}

if ($pauseOnExit) {
    if ($buildFailure) {
        [void](Read-Host "构建失败。检查上方错误后按 Enter 关闭窗口")
    }
    else {
        [void](Read-Host "构建完成。按 Enter 关闭窗口")
    }
}

if ($buildFailure) {
    exit 1
}
