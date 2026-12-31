param(
    [Parameter(Mandatory = $true)][string]$RuntimeDirectory,
    [Parameter(Mandatory = $true)][string]$PackageDirectory,
    [string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'client-version.ps1')
$runtime = (Resolve-Path -LiteralPath $RuntimeDirectory).ProviderPath
$browser = Join-Path $runtime 'msedgewebview2.exe'
if (-not (Test-Path -LiteralPath $browser -PathType Leaf)) { throw 'Supply the extracted Microsoft WebView2 109 x64 fixed runtime directory.' }
$browserInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo($browser)
if ($browserInfo.FileMajorPart -ne 109 -or $browserInfo.FileVersion -notmatch '^109\.\d+\.\d+\.\d+$') { throw 'Win7 requires WebView2 major version 109.' }
$signature = Get-AuthenticodeSignature -LiteralPath $browser
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.GetNameInfo('SimpleName', $false) -ne 'Microsoft Corporation') {
    throw 'The fixed runtime executable must have a valid Microsoft signature.'
}
foreach ($file in @('msedge.dll', 'EBWebView/x64/EmbeddedBrowserWebView.dll', 'icudtl.dat', 'resources.pak', 'v8_context_snapshot.bin', 'Locales/en-US.pak')) {
    $path = Join-Path $runtime $file
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "The WebView2 runtime directory is missing $file." }
    if ($file.EndsWith('.dll')) {
        $signature = Get-AuthenticodeSignature -LiteralPath $path
        if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.GetNameInfo('SimpleName', $false) -ne 'Microsoft Corporation' -or
            [Diagnostics.FileVersionInfo]::GetVersionInfo($path).FileVersion -ne $browserInfo.FileVersion) {
            throw "Invalid Microsoft signature or runtime version: $file"
        }
    }
}
$stream = [IO.File]::OpenRead($browser)
try {
    $pe = [IO.BinaryReader]::new($stream)
    $stream.Position = 60
    $stream.Position = $pe.ReadInt32()
    if ($pe.ReadUInt32() -ne 0x4550 -or $pe.ReadUInt16() -ne 0x8664) { throw 'The WebView2 runtime executable must be x64.' }
}
finally { $stream.Dispose() }

$output = [IO.Path]::GetFullPath([IO.Path]::Combine($repo, $PackageDirectory))
if (Test-Path -LiteralPath $output) { throw "Use a fresh Win7 payload directory: $output" }
$sourceRoot = Join-Path $repo 'src-csharp\Jinnangdai.Win7'
dotnet build (Join-Path $sourceRoot 'Jinnangdai.Win7.csproj') -c $Configuration -p:Platform=x64 -warnAsError -p:TreatWarningsAsErrors=true -tl:off --verbosity minimal
if ($LASTEXITCODE) { throw 'The Win7 client build failed.' }
$bin = Join-Path $sourceRoot "bin\x64\$Configuration\net48"
$files = @('Jinnangdai.Win7.exe', 'Jinnangdai.Win7.exe.config', 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll',
    'Microsoft.Bcl.AsyncInterfaces.dll', 'System.Buffers.dll', 'System.Memory.dll', 'System.Numerics.Vectors.dll',
    'System.Runtime.CompilerServices.Unsafe.dll', 'System.Text.Encodings.Web.dll', 'System.Text.Json.dll', 'System.Threading.Tasks.Extensions.dll', 'System.ValueTuple.dll')
foreach ($file in $files) {
    if (-not (Test-Path -LiteralPath (Join-Path $bin $file) -PathType Leaf)) { throw "Missing Win7 output: $file" }
}
$runtimeItems = @(Get-ChildItem -LiteralPath $runtime -Recurse -Force)
if (((Get-Item -LiteralPath $runtime -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    ($runtimeItems | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint } | Select-Object -First 1)) {
    throw 'The fixed runtime directory cannot contain links.'
}
New-Item -ItemType Directory -Path $output | Out-Null
foreach ($file in $files) { Copy-Item -LiteralPath (Join-Path $bin $file) -Destination $output }
$runtimeName = 'WebView2-109'
Copy-Item -LiteralPath $runtime -Destination (Join-Path $output $runtimeName) -Recurse -Force
$version = (Get-CSharpClientVersion).Raw
$manifestFiles = @(Get-ChildItem -LiteralPath $output -File -Recurse -Force | Sort-Object FullName | ForEach-Object {
    @{ Path = $_.FullName.Substring($output.TrimEnd('\').Length + 1).Replace('\', '/'); Bytes = $_.Length; Sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
})
@{
    Schema = 1; Version = $version; OS = 'Windows 7 SP1 x64'; Framework = '.NET Framework 4.8'
    EntryPoint = 'Jinnangdai.Win7.exe'; WebViewRuntimeDirectory = $runtimeName; WebViewRuntimeVersion = $browserInfo.FileVersion
    Files = $manifestFiles
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'win7-package.json') -Encoding UTF8
