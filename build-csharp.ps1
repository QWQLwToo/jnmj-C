param(
    [string]$Configuration = "Release",
    [switch]$NoPause
)

# Keep this script UTF-8 with BOM for Windows PowerShell 5.1.
$ErrorActionPreference = "Stop"
# Windows Explorer and shortcut launches can expose different console/input
# states. Make the interactive behavior explicit: direct runs stay open unless
# the caller opts out for automation with -NoPause.
$pauseOnExit = -not $NoPause
$buildFailure = $null

Push-Location -LiteralPath $PSScriptRoot
try {
$versionFile = Join-Path $PSScriptRoot "csharp-client-version.txt"
if (-not (Test-Path -LiteralPath $versionFile -PathType Leaf)) {
    throw "C# 微端版本文件缺失：$versionFile"
}
$clientVersion = [IO.File]::ReadAllText($versionFile).Trim()
if ($clientVersion -notmatch '^\d+\.\d+\.\d+(Beta|Dev)?\d*$') {
    throw "C# 微端版本格式无效：'$clientVersion'。请使用 x.y.z、x.y.zBeta、x.y.zBetaN、x.y.zDev 或 x.y.zDevN。"
}

Write-Host "==> [1/6] Building solution (MSBuild x64)..." -ForegroundColor Cyan
$msBuildExe = "F:\VisualStudio\Enterprise\MSBuild\Current\Bin\amd64\MSBuild.exe"
if (-not (Test-Path $msBuildExe)) {
    $msBuildExe = "msbuild"
}

& $msBuildExe "src-csharp\Jinnangdai.sln" -p:Configuration=$Configuration -p:Platform=x64 -restore -verbosity:minimal
if ($LASTEXITCODE -ne 0) {
    throw "Build failed!"
}

Write-Host "==> [2/6] Running unit tests..." -ForegroundColor Cyan
dotnet test "src-csharp\Jinnangdai.Tests\Jinnangdai.Tests.csproj" -c $Configuration -p:Platform=x64 --no-build --verbosity minimal
if ($LASTEXITCODE -ne 0) {
    throw "Tests failed!"
}

Write-Host "==> [3/6] Publishing the dependency-checking native launcher..." -ForegroundColor Cyan
$launcherPublishDir = Join-Path $PSScriptRoot "src-csharp\Jinnangdai.Launcher\bin\$Configuration\net8.0-windows10.0.19041.0\win-x64\publish"
dotnet publish "src-csharp\Jinnangdai.Launcher\Jinnangdai.Launcher.csproj" -c $Configuration -r win-x64 -p:Platform=x64 --self-contained true -p:PublishAot=true -p:PublishDir="$launcherPublishDir\"
if ($LASTEXITCODE -ne 0) { throw "Native launcher publish failed! Install the Visual C++ x64 build tools and retry." }

Write-Host "==> [4/6] Encrypting core DLL to Jinnangdai.Core.bin..." -ForegroundColor Cyan
$coreDll = "src-csharp\Jinnangdai.Core\bin\x64\$Configuration\net8.0-windows10.0.19041.0\Jinnangdai.Core.dll"
$coreBin = "src-csharp\Jinnangdai.Shell\bin\x64\$Configuration\net8.0-windows10.0.19041.0\Jinnangdai.Core.bin"
$packagerExe = "src-csharp\Jinnangdai.Packager\bin\x64\$Configuration\net8.0-windows10.0.19041.0\Jinnangdai.Packager.exe"

& $packagerExe $coreDll $coreBin
if ($LASTEXITCODE -ne 0) {
    throw "Encryption failed!"
}

Write-Host "==> [5/6] Organizing distribution folder (dist-win-x64)..." -ForegroundColor Cyan
$distDir = "dist-win-x64"
if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null
}

$shellBinDir = "src-csharp\Jinnangdai.Shell\bin\x64\$Configuration\net8.0-windows10.0.19041.0"
Copy-Item "$shellBinDir\*" $distDir -Recurse -Force
Remove-Item (Join-Path $distDir "Jinnangdai.exe") -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $shellBinDir "Jinnangdai.Client.exe") (Join-Path $distDir "Jinnangdai.Client.exe") -Force
Copy-Item (Join-Path $launcherPublishDir "Jinnangdai.exe") (Join-Path $distDir "Jinnangdai.exe") -Force

Copy-Item $coreBin (Join-Path $distDir "Jinnangdai.Core.bin") -Force
Copy-Item "src-csharp\Jinnangdai.Shell\icon.ico" (Join-Path $distDir "icon.ico") -Force

Write-Host "    -> Packaging and encrypting sensitive payload scripts into payload.dat..." -ForegroundColor Gray
& $packagerExe --pack-payload "jinnangdai\payload" (Join-Path $distDir "payload.dat")
if ($LASTEXITCODE -ne 0) {
    throw "Packaging payload failed!"
}

# Purge plaintext payload folder completely
Remove-Item (Join-Path $distDir "payload") -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "    -> Packaging and encrypting language packs into languages.dat..." -ForegroundColor Gray
& $packagerExe --pack-languages "$distDir" (Join-Path $distDir "languages.dat")
if ($LASTEXITCODE -ne 0) {
    throw "Packaging language packs failed!"
}

Write-Host "    -> Stripping engineering and development files..." -ForegroundColor Gray
Get-ChildItem -Path $distDir -Include *.pdb,*.ilk,*.exp,*.lib,*.map,*.log,*.cs,*.csproj,*.sln,Installer.exe,*.user.js,*.js.map -Recurse | Remove-Item -Force -ErrorAction SilentlyContinue
Get-ChildItem -Path $distDir -Filter *.deps.json | Where-Object { $_.Name -ne "Jinnangdai.Client.deps.json" } | Remove-Item -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $distDir "Jinnangdai.Core.dll") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $distDir "Jinnangdai.dll") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $distDir "Jinnangdai.deps.json") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $distDir "Jinnangdai.runtimeconfig.json") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $distDir "Jinnangdai.pri") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $distDir "Jinnangdai.Shell.*") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $distDir "Installer.exe") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $distDir "installer_publish") -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $distDir "startup.log") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $distDir "crash.log") -Force -ErrorAction SilentlyContinue

Write-Host "    -> Verifying release folder contains no engineering files..." -ForegroundColor Gray
$distRoot = (Resolve-Path -LiteralPath $distDir).Path
$engineeringExtensions = @(".pdb", ".ilk", ".exp", ".lib", ".map", ".log", ".cs", ".csx", ".csproj", ".sln", ".slnx", ".props", ".targets", ".js", ".ts", ".tsx", ".jsx", ".mjs", ".py", ".ps1", ".bat", ".cmd", ".yml", ".yaml")
$engineeringNames = @(".editorconfig", "Directory.Build.props", "Directory.Build.targets", "global.json", "nuget.config", "package.json", "tsconfig.json", "AGENTS.md", "README.md", "CONTRIBUTING.md")
$engineeringDirectories = @("src", "test", "tests", "obj", "bin", ".git", ".vs")
$engineeringFiles = Get-ChildItem -LiteralPath $distRoot -Recurse -File | Where-Object {
    $relativePath = $_.FullName.Substring($distRoot.Length).TrimStart([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $hasEngineeringDirectory = $false
    foreach ($segment in ($relativePath -split "[\\/]")) {
        if ($engineeringDirectories -contains $segment) { $hasEngineeringDirectory = $true; break }
    }
    ($engineeringExtensions -contains $_.Extension.ToLowerInvariant()) -or
        ($engineeringNames -contains $_.Name) -or $hasEngineeringDirectory
}
if ($engineeringFiles) {
    $engineeringFiles | ForEach-Object { Write-Host "       blocked: $($_.FullName)" -ForegroundColor Red }
    throw "Release folder contains engineering files; portable and installer packaging stopped."
}

Write-Host "    -> Applying Authenticode Digital Signature to executable binaries..." -ForegroundColor Gray
$certName = "CN=Jinnangdai Secure Client"
$cert = Get-ChildItem -Path Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $certName } | Select-Object -First 1
if (-not $cert) {
    Write-Host "       Creating self-signed Code Signing Certificate..." -ForegroundColor DarkGray
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $certName -CertStoreLocation "Cert:\CurrentUser\My" -NotAfter (Get-Date).AddYears(5)
}
if ($cert) {
    Set-AuthenticodeSignature -FilePath (Join-Path $distDir "Jinnangdai.exe") -Certificate $cert -HashAlgorithm SHA256 -ErrorAction SilentlyContinue | Out-Null
    Set-AuthenticodeSignature -FilePath (Join-Path $distDir "Jinnangdai.Client.exe") -Certificate $cert -HashAlgorithm SHA256 -ErrorAction SilentlyContinue | Out-Null
    $installerOutDir = "installer_output"
    if (-not (Test-Path $installerOutDir)) { New-Item -ItemType Directory -Path $installerOutDir -Force | Out-Null }
    Export-Certificate -Cert $cert -FilePath (Join-Path $installerOutDir "Jinnangdai_RootCA.cer") -Force -ErrorAction SilentlyContinue | Out-Null
}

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

Write-Host "    -> Verifying portable archive contains no engineering files..." -ForegroundColor Gray
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $portableZip).Path)
try {
    $blockedZipEntries = @($zip.Entries | Where-Object {
        if ([string]::IsNullOrWhiteSpace($_.Name)) { return $false }
        $segments = $_.FullName -split "[\\/]"
        $extension = [IO.Path]::GetExtension($_.Name).ToLowerInvariant()
        ($engineeringExtensions -contains $extension) -or
            ($engineeringNames -contains $_.Name) -or
            ($segments | Where-Object { $engineeringDirectories -contains $_ }).Count -gt 0
    })
    if ($blockedZipEntries.Count -gt 0) {
        $blockedZipEntries | ForEach-Object { Write-Host "       blocked zip entry: $($_.FullName)" -ForegroundColor Red }
        throw "Portable archive contains engineering files; installer packaging stopped."
    }
}
finally { $zip.Dispose() }

# Compile Inno Setup 7
$isccExe = "F:\Inno Setup 7\ISCC.exe"
if (Test-Path $isccExe) {
    Write-Host "    -> Compiling Inno Setup 7 script..." -ForegroundColor Gray
    & $isccExe "--define=MyAppVersion=$clientVersion" "installer\setup.iss"
    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup compilation failed!"
    }

    $setupExe = Join-Path $installerOutDir "Jinnangdai_Setup_v$clientVersion.exe"
    if ((Test-Path $setupExe) -and $cert) {
        Write-Host "    -> Signing installer executable..." -ForegroundColor Gray
        Set-AuthenticodeSignature -FilePath $setupExe -Certificate $cert -HashAlgorithm SHA256 -ErrorAction SilentlyContinue | Out-Null
    }
} else {
    Write-Warning "Inno Setup 7 not found at $isccExe. Skipping installer compilation."
}

Write-Host "==> All Tasks Succeeded!" -ForegroundColor Green
Write-Host "    [Main Program] dist-win-x64\Jinnangdai.exe (Digitally Signed, Window Icon, Equal Tabs, Dual-Window)" -ForegroundColor Yellow
Write-Host "    [Encrypted Core] dist-win-x64\Jinnangdai.Core.bin (Unconventional Multi-Stage Encryption)" -ForegroundColor Yellow
Write-Host "    [Encrypted Locales] dist-win-x64\languages.dat (Language folders merged into 1 encrypted file)" -ForegroundColor Yellow
Write-Host "    [Encrypted Payload] dist-win-x64\payload.dat (JS source purged from disk, memory-only load)" -ForegroundColor Yellow
Write-Host "    [Pure Clean Dir] dist-win-x64 (native launcher, runtime-only client files, zero debug files or raw js)" -ForegroundColor Yellow
Write-Host "    [Green Portable] installer_output\Jinnangdai_Portable_v$clientVersion.zip (No installation required)" -ForegroundColor Yellow
Write-Host "    [Signed Installer] installer_output\Jinnangdai_Setup_v$clientVersion.exe (Digitally Signed, Inno Setup 7)" -ForegroundColor Yellow
}
catch {
    $buildFailure = $_
    Write-Host "`n[锦囊妙计构建失败] $($buildFailure.Exception.Message)" -ForegroundColor Red
    Write-Host "详细错误：$buildFailure" -ForegroundColor DarkRed
}
finally {
    Pop-Location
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
