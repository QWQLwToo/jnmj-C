param(
    [string]$PackageDirectory = 'dist-win7-x64',
    [string]$OutputRoot = 'installer_output\win7',
    [string]$Compiler = 'F:\Inno Setup 7\ISCC.exe',
    [System.Security.Cryptography.X509Certificates.X509Certificate2]$Certificate
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'client-version.ps1')
. (Join-Path $PSScriptRoot 'csharp-build-diagnostics.ps1')
$clientVersion = Get-CSharpClientVersion
$version = $clientVersion.Raw
$payload = [IO.Path]::GetFullPath([IO.Path]::Combine($repo, $PackageDirectory))
$output = [IO.Path]::GetFullPath([IO.Path]::Combine($repo, $OutputRoot))
$manifestPath = Join-Path $payload 'win7-package.json'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw "Win7 package manifest is missing: $manifestPath. Run build-win7-payload.ps1 first." }
if (Test-Path -LiteralPath $output) { throw "Use a fresh Win7 installer output directory: $output" }
if (-not (Test-Path -LiteralPath $Compiler -PathType Leaf)) { throw "Inno Setup compiler missing: $Compiler" }
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($manifest.Schema -ne 1 -or $manifest.Version -ne $version -or $manifest.OS -ne 'Windows 7 SP1 x64' -or
    $manifest.Framework -ne '.NET Framework 4.8' -or $manifest.WebViewRuntimeVersion -notmatch '^109\.' -or
    $manifest.EntryPoint -ne 'Jinnangdai.Win7.exe' -or $manifest.WebViewRuntimeDirectory -ne 'WebView2-109' -or $manifest.Files.Count -eq 0) {
    throw 'Invalid Win7 payload manifest for the .NET Framework 4.8 client and fixed WebView2 109 runtime.'
}
$entry = ([string]$manifest.EntryPoint).Replace('\', '/')
$runtimeDirectory = ([string]$manifest.WebViewRuntimeDirectory).Replace('\', '/')
$listed = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$resolvedPayload = [IO.Path]::GetFullPath($payload).TrimEnd('\') + '\'
$rootItem = Get-Item -LiteralPath $payload -Force
if ($rootItem.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Win7 payload root cannot be a link.' }
$files = [Collections.Generic.List[object]]::new()
foreach ($file in $manifest.Files) {
    $relative = ([string]$file.Path).Replace('\', '/')
    if ($relative -match '[\x00-\x1f<>:"|?*{}]' -or @($relative.Split('/') | Where-Object { $_ -eq '' -or $_ -match '[. ]$' }).Count -gt 0 -or
        -not $listed.Add($relative)) { throw "Unsafe or duplicate Win7 package path: $relative" }
    $path = [IO.Path]::GetFullPath((Join-Path $payload $relative))
    if (-not $path.StartsWith($resolvedPayload, [StringComparison]::OrdinalIgnoreCase) -or -not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Win7 package file is missing or escaped payload root: $relative" }
    $item = Get-Item -LiteralPath $path -Force
    $part = $item
    while ($part.FullName.StartsWith($resolvedPayload, [StringComparison]::OrdinalIgnoreCase)) {
        if ($part.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Win7 package cannot contain links: $relative" }
        $part = if ($part -is [IO.FileInfo]) { $part.Directory } else { $part.Parent }
    }
    if ($item.Length -ne [long]$file.Bytes -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne [string]$file.Sha256) { throw "Win7 package hash or size mismatch: $relative" }
    if ($relative -match '(^|/)Jinnangdai\.Client\.runtimeconfig\.json$|Microsoft\.WindowsAppRuntime|Microsoft\.Windows\.AppRuntime') { throw "Win7 package contains an unsupported modern runtime file: $relative" }
    $files.Add([pscustomobject]@{ Path = $relative; FullPath = $path })
}
foreach ($required in @($entry, "$entry.config", 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll', "$runtimeDirectory/msedge.dll")) {
    if (-not $listed.Contains($required)) { throw "Win7 payload is missing $required" }
}
$entryInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $payload $entry))
if ($entryInfo.ProductVersion -ne $version -or $entryInfo.FileVersion -ne $clientVersion.Assembly) { throw 'Win7 client version mismatch.' }
$runtimeExecutable = "$runtimeDirectory/msedgewebview2.exe"
if (-not $listed.Contains($runtimeExecutable)) { throw 'The fixed WebView2 109 runtime executable is not listed in the Win7 package.' }
$runtimeInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $payload $runtimeExecutable))
if ($runtimeInfo.FileVersion -ne $manifest.WebViewRuntimeVersion) { throw 'The packaged WebView2 executable version does not match the Win7 manifest.' }
if (-not $listed.Contains('win7-package.json')) { $files.Add([pscustomobject]@{ Path = 'win7-package.json'; FullPath = $manifestPath }) }
$actualFiles = @(Get-ChildItem -LiteralPath $payload -File -Recurse -Force | ForEach-Object { $_.FullName.Substring($resolvedPayload.Length).Replace('\', '/') })
foreach ($actual in $actualFiles) { if ($actual -ne 'win7-package.json' -and -not $listed.Contains($actual)) { throw "Unmanifested file in Win7 payload: $actual" } }
New-Item -ItemType Directory -Path $output | Out-Null
$build = Join-Path $output 'build'
New-Item -ItemType Directory -Path $build | Out-Null
$include = Join-Path $build 'win7-files.iss'
$lines = foreach ($file in $files) {
    $destination = [IO.Path]::GetDirectoryName($file.Path.Replace('/', '\'))
    if ([string]::IsNullOrEmpty($destination)) { $destination = '{app}' } else { $destination = '{app}\' + $destination }
    'Source: "' + $file.FullPath.Replace('/', '\') + '"; DestDir: "' + $destination + '"; Flags: ignoreversion'
}
[IO.File]::WriteAllLines($include, $lines, [Text.UTF8Encoding]::new($false))
$arguments = @("--define=MyAppVersion=$version", "--define=MyAppNumericVersion=$($clientVersion.Assembly)", "--define=MyAppBuildDir=$build", "--define=MyAppEntryPoint=$($entry.Replace('/', '\'))", "/O$output")
Invoke-InnoSetupChecked -Compiler $Compiler -Script (Join-Path $repo 'installer\setup-win7.iss') -CompilerArguments $arguments
$installer = Join-Path $output "Jinnangdai_Win7_Setup_v$version.exe"
if (-not (Test-Path -LiteralPath $installer -PathType Leaf)) { throw 'Win7-specific installer output is missing.' }
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($installer)
if ($info.ProductVersion.Trim() -ne $version) { throw 'Win7 installer product version mismatch.' }
if ($Certificate) {
    Set-AuthenticodeSignature -FilePath $installer -Certificate $Certificate -HashAlgorithm SHA256 -ErrorAction Stop | Out-Null
}
[pscustomobject]@{ Version = $version; Installer = $installer; Bytes = (Get-Item -LiteralPath $installer).Length; Sha256 = (Get-FileHash -LiteralPath $installer).Hash; PayloadDirectory = $payload; WebViewRuntimeVersion = $manifest.WebViewRuntimeVersion } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'win7-installer-package.json') -Encoding utf8
Write-Output "WIN7_INSTALLER_READY $installer"
