param(
    [Parameter(Mandatory = $true)][string]$PackageDirectory,
    [Parameter(Mandatory = $true)][string]$OutputRoot,
    [string]$Compiler = 'F:\Inno Setup 7\ISCC.exe'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'client-version.ps1')
. (Join-Path $PSScriptRoot 'csharp-build-diagnostics.ps1')
$version = (Get-CSharpClientVersion).Raw
$payload = [IO.Path]::GetFullPath($PackageDirectory)
$output = [IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $output) { throw 'Use a fresh installer output directory.' }
if (-not (Test-Path -LiteralPath $Compiler -PathType Leaf)) { throw "Inno Setup compiler missing: $Compiler" }
$packager = Join-Path $repo 'src-csharp\Jinnangdai.Packager\bin\x64\Release\net8.0-windows10.0.19041.0\Jinnangdai.Packager.exe'
& $packager --validate-release $payload
if ($LASTEXITCODE) { throw 'Installer payload validation failed.' }
$manifest = Get-Content -LiteralPath (Join-Path $payload 'release-manifest.json') -Raw | ConvertFrom-Json
if ($manifest.Version -ne $version -or (Test-Path -LiteralPath (Join-Path $payload 'trial-flavor.txt'))) { throw 'Installer requires a matching official package.' }
New-Item -ItemType Directory -Path $output | Out-Null
$work = Join-Path $output 'work'
$strict = @('-warnAsError', '-p:TreatWarningsAsErrors=true')
dotnet publish (Join-Path $repo 'src-csharp\Jinnangdai.SetupHost\Jinnangdai.SetupHost.csproj') -c Release -r win-x64 -p:Platform=x64 --self-contained true -p:PublishAot=true "-p:PublishDir=$work\" @strict
if ($LASTEXITCODE) { throw 'Native installer maintenance host publish failed.' }
& $packager --installer-include $payload (Join-Path $work 'release-files.iss')
if ($LASTEXITCODE) { throw 'Installer file list generation failed.' }
& (Join-Path $PSScriptRoot 'prepare-installer-prerequisites.ps1') -RuntimeConfig (Join-Path $payload 'Jinnangdai.Client.runtimeconfig.json') -Output (Join-Path $work 'prerequisites.ini')
& (Join-Path $PSScriptRoot 'test-installer-host.ps1') -Helper (Join-Path $work 'Jinnangdai.SetupHost.exe') -PayloadDirectory $payload -OutputDirectory (Join-Path $output 'verification')
# Reuse an existing signing identity; never create a certificate or change trust.
$certificate = Get-ChildItem -Path Cert:\CurrentUser\My -CodeSigningCert | Where-Object { $_.Subject -eq 'CN=Jinnangdai Secure Client' -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) } | Select-Object -First 1
$certificateFile = Join-Path $work 'Jinnangdai_RootCA.cer'
if ($certificate) {
    Export-Certificate -Cert $certificate -FilePath $certificateFile -Force | Out-Null
    Set-AuthenticodeSignature -FilePath (Join-Path $work 'Jinnangdai.SetupHost.exe') -Certificate $certificate -HashAlgorithm SHA256 -ErrorAction Stop | Out-Null
}
else {
    Copy-Item -LiteralPath (Join-Path $repo 'installer_output\Jinnangdai_RootCA.cer') -Destination $certificateFile
}
Invoke-InnoSetupChecked -Compiler $Compiler -Script (Join-Path $repo 'installer\setup.iss') -CompilerArguments @(
    "--define=MyAppVersion=$version",
    "--define=MyAppPayloadDir=$payload",
    "--define=MyAppBuildDir=$work",
    "--define=MyAppCertificateFile=$certificateFile",
    "/O$output"
)
$installer = Join-Path $output "Jinnangdai_Setup_v$version.exe"
if (-not (Test-Path -LiteralPath $installer -PathType Leaf)) { throw 'English installer output missing.' }
if ($certificate) { Set-AuthenticodeSignature -FilePath $installer -Certificate $certificate -HashAlgorithm SHA256 -ErrorAction Stop | Out-Null }
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($installer)
# Inno Setup reserves padded version strings in its signed executable template.
if ($info.ProductVersion.Trim() -ne $version) { throw 'Installer product version mismatch.' }
[pscustomobject]@{
    Version = $version; Installer = $installer; Bytes = (Get-Item -LiteralPath $installer).Length
    Sha256 = (Get-FileHash -LiteralPath $installer).Hash
    PayloadDirectory = $payload; Signed = [bool]$certificate
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'installer-package.json') -Encoding utf8
Write-Output "INSTALLER_READY $installer"
