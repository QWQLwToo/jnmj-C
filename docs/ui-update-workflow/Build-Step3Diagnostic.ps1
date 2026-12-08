param([string]$Name = 'ui-step3-final-package', [switch]$WindowFixture)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($Name -notmatch '^ui-step3-[a-zA-Z0-9_-]+$') { throw 'Dedicated step3 diagnostic name required.' }
$taskOutput = Join-Path $taskRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $taskOutput) { throw 'Use a fresh output; do not overwrite evidence.' }
Push-Location $taskRoot
try {
    # No certificate, signing, installer packaging, publishing, or production update.
    $taskDiagnostic = '-p:UpdateWindowDiagnostics=' + ([bool]$WindowFixture).ToString().ToLowerInvariant()
    & 'F:/VisualStudio/Enterprise/MSBuild/Current/Bin/amd64/MSBuild.exe' src-csharp/Jinnangdai.Shell/Jinnangdai.Shell.csproj -restore -target:Rebuild -p:Configuration=Release -p:Platform=x64 $taskDiagnostic -verbosity:minimal -fileLogger ('-fileLoggerParameters:LogFile=artifacts/' + $Name + '-build.log;Verbosity=normal')
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    New-Item -ItemType Directory -Path $taskOutput | Out-Null
    Copy-Item -Path 'src-csharp/Jinnangdai.Shell/bin/x64/Release/net8.0-windows10.0.19041.0/*' -Destination $taskOutput -Recurse
    Copy-Item -LiteralPath 'artifacts/ui-step2-launcher/Jinnangdai.exe' -Destination $taskOutput
    Write-Output ('Unpacked local diagnostic layout; not a release or installer: ' + $taskOutput)
} finally { Pop-Location }
