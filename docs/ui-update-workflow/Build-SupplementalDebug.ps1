param([string]$Name='ui-step4-supplement-debug')
$ErrorActionPreference='Stop'
$taskRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Push-Location $taskRoot
try {
    if($Name -notmatch '^ui-step4-supplement-[a-zA-Z0-9_-]+$'){throw 'Dedicated package name required.'}
    $taskOutput='artifacts/'+$Name
    if(Test-Path -LiteralPath $taskOutput){throw 'Fresh output required.'}
    & 'F:/VisualStudio/Enterprise/MSBuild/Current/Bin/amd64/MSBuild.exe' src-csharp/Jinnangdai.Shell/Jinnangdai.Shell.csproj -restore -target:Rebuild -p:Configuration=Debug -p:Platform=x64 -verbosity:minimal -fileLogger ('-fileLoggerParameters:LogFile=artifacts/'+$Name+'-build.log;Verbosity=normal')
    if($LASTEXITCODE -ne 0){throw 'Diagnostic build failed.'}
    New-Item -ItemType Directory -Path $taskOutput | Out-Null
    Copy-Item -Path 'src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0/*' -Destination $taskOutput -Recurse
    @{at=(Get-Date).ToString('o');configuration='Debug';sources=@(
        'src-ui/src/IconButton.tsx',
        'src-ui/src/Settings.tsx',
        'src-ui/src/style.css',
        'src-ui/src/Tabs.tsx',
        'src-ui/src/WindowDock.tsx',
        'src-ui/src/Splash.tsx',
        'src-ui/src/bridge.ts',
        'src-ui/src/main.tsx',
        'src-csharp/Jinnangdai.Shell/App.xaml.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/HeroWebSurface.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/HeroPreloadSmoke.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/StartupCoordinator.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/HeroOverlayWindow.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/HeroSettingsSmoke.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/SupplementalAcceptanceSmoke.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/SystemMenuSmoke.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/WindowDockController.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/ClientUpdateWindows.cs',
        'src-csharp/Jinnangdai.Shell/Views/ClientUpdateWindow.cs',
        'src-csharp/Jinnangdai.Shell/Views/MainWindow.xaml.cs',
        'src-csharp/Jinnangdai.Shell/Views/MainWindow.HeroUI.cs',
        'src-csharp/Jinnangdai.Shell/Views/SettingsTerminalDock.cs',
        'src-csharp/Jinnangdai.Shell/Views/StartupSplash.cs',
        'src-csharp/Jinnangdai.Shell/Views/SettingsWindow.HeroUI.cs',
        'src-csharp/Jinnangdai.Shell/Views/SettingsWindow.Search.cs',
        'src-csharp/Jinnangdai.Shell/Views/SettingsWindow.xaml.cs',
        'src-csharp/Jinnangdai.Shell/Helpers/TrustedUpdateWindowSmoke.cs'
    ) | ForEach-Object {@{path=$_;sha256=(Get-FileHash -LiteralPath $_).Hash}};dllSha256=(Get-FileHash -LiteralPath (Join-Path $taskOutput 'Jinnangdai.Client.dll')).Hash} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $taskOutput 'build-identity.json') -Encoding UTF8
    Write-Output 'Supplemental Debug diagnostic only; no installer or release.'
} finally {Pop-Location}
