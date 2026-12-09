param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$workspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'A fresh baseline directory is required.' }
New-Item -ItemType Directory -Path $output | Out-Null
Push-Location -LiteralPath $workspace
try {
    $source = @(git ls-files src-csharp src-ui scripts build-csharp.cmd build-csharp.ps1 csharp-components.lock.json | ForEach-Object {
        if (Test-Path -LiteralPath $_ -PathType Leaf) {
            [ordered]@{ path = $_; sha256 = (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash }
        }
    })
    [ordered]@{
        capturedAt = (Get-Date).ToString('o'); commit = (git rev-parse HEAD); status = @(git status --porcelain=v1)
        source = $source; purpose = 'Pre-change source identity; dist copy is preserved separately, not assumed identical to this source.'
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'source-identity.json') -Encoding UTF8
    Copy-Item -LiteralPath (Join-Path $workspace 'dist-win-x64') -Destination (Join-Path $output 'previous-dist') -Recurse
    Get-ChildItem -LiteralPath (Join-Path $output 'previous-dist') -Recurse -File | ForEach-Object {
        [ordered]@{ path = $_.FullName.Substring((Join-Path $output 'previous-dist').Length + 1); sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash }
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'previous-dist-hashes.json') -Encoding UTF8
    Write-Output ('Baseline preserved: ' + $output)
} finally { Pop-Location }
