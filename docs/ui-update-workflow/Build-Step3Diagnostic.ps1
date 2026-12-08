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
    & 'F:/VisualStudio/Enterprise/MSBuild/Current/Bin/amd64/MSBuild.exe' src-csharp/Jinnangdai.Launcher/Jinnangdai.Launcher.csproj -restore -target:Rebuild -p:Configuration=Release -p:Platform=x64 -verbosity:minimal -fileLogger ('-fileLoggerParameters:LogFile=artifacts/' + $Name + '-build.log;Append;Verbosity=normal')
    if ($LASTEXITCODE -ne 0) { throw 'Launcher build failed.' }
    New-Item -ItemType Directory -Path $taskOutput | Out-Null
    Copy-Item -Path 'src-csharp/Jinnangdai.Shell/bin/x64/Release/net8.0-windows10.0.19041.0/*' -Destination $taskOutput -Recurse
    Copy-Item -Path 'src-csharp/Jinnangdai.Launcher/bin/x64/Release/net8.0-windows10.0.19041.0/*' -Destination $taskOutput -Recurse -Force
    if (-not $WindowFixture) {
        $taskDllText = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes((Join-Path $taskOutput 'Jinnangdai.Client.dll')))
        foreach ($taskType in @('SupplementalAcceptanceSmoke','SystemMenuSmoke','TrustedUpdateWindowSmoke','UpdateWindowSmoke')) {
            if ($taskDllText.Contains($taskType)) { throw ('Diagnostic type entered standard Release: '+$taskType) }
        }
    }
    [ordered]@{at=(Get-Date).ToString('o');head=(& git rev-parse HEAD);configuration='Release';windowFixture=[bool]$WindowFixture;clientSha256=(Get-FileHash -LiteralPath (Join-Path $taskOutput 'Jinnangdai.Client.dll')).Hash;launcherSha256=(Get-FileHash -LiteralPath (Join-Path $taskOutput 'Jinnangdai.exe')).Hash;sources=@(
        'src-csharp/Jinnangdai.Shell/App.xaml.cs',
        'src-csharp/Jinnangdai.Shell/Views/MainWindow.Diagnostics.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/UpdateActivationTrace.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/SystemMenuSmoke.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/WindowDockController.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/HeroOverlayWindow.cs',
        'src-csharp/Jinnangdai.Shell/Views/ClientUpdateWindow.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/ClientUpdateWindows.cs',
        'src-csharp/Jinnangdai.Shell/Views/MainWindow.HeroUI.cs',
        'src-csharp/Jinnangdai.Shell/Views/MainWindow.xaml.cs',
        'src-csharp/Jinnangdai.Shell/Views/SettingsWindow.HeroUI.cs',
        'src-csharp/Jinnangdai.Shell/Views/SettingsWindow.xaml.cs',
        'src-ui/src/Update.tsx',
        'src-ui/src/Settings.tsx',
        'src-ui/src/Overlay.tsx',
        'src-ui/src/bridge.ts',
        'src-ui/src/style.css',
        'src-ui/src/WindowDock.tsx',
        'src-ui/src/IconButton.tsx',
        'src-ui/src/Tabs.tsx',
        'docs/ui-update-workflow/Build-Step3Diagnostic.ps1'
    ) | ForEach-Object {@{path=$_;sha256=(Get-FileHash -LiteralPath $_).Hash}}} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $taskOutput 'build-identity.json') -Encoding UTF8
    Write-Output ('Unpacked local diagnostic layout; not a release or installer: ' + $taskOutput)
} finally { Pop-Location }
