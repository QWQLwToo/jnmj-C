param([string]$Helper = 'installer/obj/Jinnangdai.SetupHost.exe')
$ErrorActionPreference = 'Stop'
$repairRoot = $PSScriptRoot
$helperPath = [IO.Path]::GetFullPath($Helper)
$config = @{}
foreach ($line in Get-Content -LiteralPath 'installer/obj/prerequisites.ini') {
    if ($line -eq '[webview]') { break }
    if ($line -match '^([^=]+)=(.*)$') { $config[$matches[1]] = $matches[2] }
}
function Quote-Argument([string]$value) {
    $escaped = [regex]::Replace($value, '(\\*)"', '$1$1\"')
    return '"' + [regex]::Replace($escaped, '(\\+)$', '$1$1') + '"'
}
function Invoke-Check([string[]]$arguments, [string]$report, [int]$deadline) {
    $start = [Diagnostics.ProcessStartInfo]::new($helperPath)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.Arguments = (($arguments + @($report)) | ForEach-Object { Quote-Argument $_ }) -join ' '
    $process = [Diagnostics.Process]::Start($start)
    try {
        if (-not $process.WaitForExit($deadline)) { $process.Kill(); throw 'Background download/verification deadline exceeded.' }
        if ($process.ExitCode -ne 0) { throw "Download/verification failed: $report" }
    } finally { $process.Dispose() }
    if (-not ((Get-Content -LiteralPath $report) -contains 'status=ok')) { throw "Invalid result: $report" }
}
$installer = Join-Path $repairRoot 'official-dotnet-runtime-x64.exe'
Invoke-Check @('download', $config.url, $installer) (Join-Path $repairRoot 'official-download.ini') 940000
Invoke-Check @('verify', $installer, $config.sha512) (Join-Path $repairRoot 'official-signature.ini') 25000
$actual = (Get-FileHash -LiteralPath $installer -Algorithm SHA512).Hash
if ($actual -ne $config.sha512) { throw 'Official runtime digest mismatch.' }
[ordered]@{
    version = $config.version; url = $config.url; downloaded = $true;
    sha512Matched = $true; microsoftSignatureVerified = $true;
    bytes = (Get-Item -LiteralPath $installer).Length; sha512 = $actual;
    helperSha256 = (Get-FileHash -LiteralPath $helperPath).Hash;
    installerExecuted = $false; uiOpened = $false; systemRuntimeModified = $false
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $repairRoot 'official-download-verification.json') -Encoding UTF8
Write-Output 'Official .NET download, SHA-512 and Microsoft signature checks passed; installer was not executed.'
