param([string]$Name = 'ui-step2-after-package', [switch]$Rebuild, [ValidateSet('Release','Debug')][string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($Name -notmatch '^ui-step2-[a-zA-Z0-9_-]+$') { throw 'Dedicated diagnostic package name required.' }
$taskOutput = Join-Path $taskRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $taskOutput) { throw 'Use a fresh output; do not overwrite evidence.' }
Push-Location $taskRoot
try {
    $taskTarget = if ($Rebuild) { '-target:Rebuild' } else { '-target:Build' }
    & 'F:/VisualStudio/Enterprise/MSBuild/Current/Bin/amd64/MSBuild.exe' src-csharp/Jinnangdai.Shell/Jinnangdai.Shell.csproj -restore $taskTarget ('-p:Configuration=' + $Configuration) -p:Platform=x64 -verbosity:minimal
    if ($LASTEXITCODE -ne 0) { throw ($Configuration + ' build failed.') }
    New-Item -ItemType Directory -Path $taskOutput | Out-Null
    Copy-Item -Path ('src-csharp/Jinnangdai.Shell/bin/x64/' + $Configuration + '/net8.0-windows10.0.19041.0/*') -Destination $taskOutput -Recurse
    Copy-Item -LiteralPath 'artifacts/ui-step2-launcher/Jinnangdai.exe' -Destination $taskOutput
    Write-Output ('Unpacked diagnostic layout only (not signed, installed or released): ' + $taskOutput)
} finally { Pop-Location }
