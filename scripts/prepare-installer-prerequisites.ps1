param(
    [Parameter(Mandatory = $true)][string]$RuntimeConfig,
    [Parameter(Mandatory = $true)][string]$Output,
    [string]$ReleaseMetadataFile = ''
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$config = Get-Content -LiteralPath $RuntimeConfig -Raw | ConvertFrom-Json
$frameworks = @($config.runtimeOptions.framework) + @($config.runtimeOptions.frameworks) | Where-Object { $null -ne $_ }
if ($frameworks.Count -eq 0 -or @($frameworks | Where-Object { $_.name -notin @('Microsoft.NETCore.App','Microsoft.WindowsDesktop.App') }).Count -gt 0) {
    throw 'Unsupported client runtime configuration. Installer dependency selection must be reviewed.'
}
$desktop = @($frameworks | Where-Object name -eq 'Microsoft.WindowsDesktop.App').Count -gt 0
$required = $frameworks | Sort-Object { [Version]$_.version } -Descending | Select-Object -First 1
$major = ([Version]$required.version).Major
if ($major -ne 8) { throw 'The native installer currently supports the approved .NET 8 client only.' }
if ($ReleaseMetadataFile) { $metadata = Get-Content -LiteralPath $ReleaseMetadataFile -Raw | ConvertFrom-Json }
else { $metadata = Invoke-RestMethod -Uri "https://builds.dotnet.microsoft.com/dotnet/release-metadata/$major.0/releases.json" -TimeoutSec 30 }
$release = $metadata.releases | Where-Object { $_.'release-version' -eq $metadata.'latest-release' } | Select-Object -First 1
$product = if ($desktop) { $release.windowsdesktop } else { $release.runtime }
$package = @($product.files | Where-Object { $_.rid -eq 'win-x64' -and $_.name -match '\.exe$' })
if ($package.Count -ne 1 -or $package[0].hash -notmatch '^[a-fA-F0-9]{128}$' -or
    ([Version]$product.version -lt [Version]$required.version)) { throw 'Official .NET release metadata did not contain a compatible x64 installer and SHA-512.' }
$uri = [Uri]$package[0].url
if ($uri.Scheme -ne 'https' -or $uri.Host -notin @('builds.dotnet.microsoft.com','download.visualstudio.microsoft.com')) { throw 'Untrusted .NET installer URL.' }
$name = if ($desktop) { '.NET 8 Desktop Runtime (x64)' } else { '.NET 8 Runtime (x64)' }
$content = @"
[dotnet]
name=$name
version=$($product.version)
url=$($package[0].url)
sha512=$($package[0].hash)
filename=dotnet-runtime-x64.exe

[webview]
name=Microsoft Edge WebView2 Runtime (x64)
url=https://go.microsoft.com/fwlink/p/?LinkId=2124701
sha512=-
filename=webview2-runtime-x64.exe
"@
$parent = Split-Path -Parent ([IO.Path]::GetFullPath($Output))
New-Item -ItemType Directory -Path $parent -Force | Out-Null
[IO.File]::WriteAllText([IO.Path]::GetFullPath($Output), $content, [Text.Encoding]::Unicode)
Write-Output "Installer prerequisites locked: $name $($product.version); WebView2 x64 official installer."
