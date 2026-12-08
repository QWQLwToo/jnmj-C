param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $PSScriptRoot '..\artifacts\installer-prerequisites-tests' }
$root = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $root -Force | Out-Null
$metadata = [ordered]@{
    'latest-release' = '8.0.34'
    releases = @(@{
        'release-version' = '8.0.34'
        runtime = @{ version = '8.0.34'; files = @(@{ name='dotnet-runtime-win-x64.exe'; rid='win-x64'; url='https://builds.dotnet.microsoft.com/runtime.exe'; hash=('a' * 128) }) }
        windowsdesktop = @{ version = '8.0.34'; files = @(@{ name='windowsdesktop-runtime-win-x64.exe'; rid='win-x64'; url='https://builds.dotnet.microsoft.com/desktop.exe'; hash=('b' * 128) }) }
    })
}
$metadataPath = Join-Path $root 'metadata.json'
$configPath = Join-Path $root 'client.runtimeconfig.json'
$ini = Join-Path $root 'prerequisites.ini'
$script = Join-Path $PSScriptRoot 'prepare-installer-prerequisites.ps1'
function Write-Fixture($config) {
    $config | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $configPath -Encoding UTF8
    $metadata | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $metadataPath -Encoding UTF8
}
function Assert-Blocked($config) {
    Write-Fixture $config
    $blocked=$false
    try { & $script -RuntimeConfig $configPath -Output $ini -ReleaseMetadataFile $metadataPath | Out-Null }
    catch { $blocked=$true }
    if (-not $blocked) { throw 'Invalid dependency metadata/configuration was accepted.' }
}
$core = @{runtimeOptions=@{framework=@{name='Microsoft.NETCore.App';version='8.0.0'}}}
Write-Fixture $core
& $script -RuntimeConfig $configPath -Output $ini -ReleaseMetadataFile $metadataPath | Out-Null
if ((Get-Content -LiteralPath $ini -Raw) -notmatch 'url=https://builds.dotnet.microsoft.com/runtime.exe') { throw 'Core runtime selected incorrectly.' }
$desktop = @{runtimeOptions=@{frameworks=@(@{name='Microsoft.NETCore.App';version='8.0.0'},@{name='Microsoft.WindowsDesktop.App';version='8.0.0'})}}
Write-Fixture $desktop
& $script -RuntimeConfig $configPath -Output $ini -ReleaseMetadataFile $metadataPath | Out-Null
if ((Get-Content -LiteralPath $ini -Raw) -notmatch 'url=https://builds.dotnet.microsoft.com/desktop.exe') { throw 'Desktop runtime selected incorrectly.' }
Assert-Blocked @{runtimeOptions=@{framework=@{name='Microsoft.NETCore.App';version='8.0.999'}}}
Assert-Blocked @{runtimeOptions=@{framework=@{name='Microsoft.NETCore.App';version='9.0.0'}}}
Assert-Blocked @{runtimeOptions=@{framework=@{name='Microsoft.AspNetCore.App';version='8.0.0'}}}
$metadata.releases[0].runtime.files[0].url='https://example.invalid/runtime.exe'
Assert-Blocked $core
$metadata.releases[0].runtime.files[0].url='https://builds.dotnet.microsoft.com/runtime.exe'
$metadata.releases[0].runtime.files[0].hash='bad'
Assert-Blocked $core
Write-Output 'Installer prerequisite metadata: 7/7 passed.'
