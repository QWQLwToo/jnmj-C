param([string]$Packages = '', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'client-version.ps1')
$releaseVersion = Get-CSharpClientVersion
$versionFolder = 'v' + $releaseVersion.Raw.Replace('.', '')
if (-not $Packages) {
    $officialIndex = Join-Path $repo ('release-output\' + $versionFolder + '\release-packages.json')
    $Packages = if (Test-Path -LiteralPath $officialIndex) { $officialIndex } else { Join-Path $repo ('release-output\' + $versionFolder + '\trial-packages.json') }
}
$packagesList = @(Get-Content -LiteralPath $Packages -Raw | ConvertFrom-Json)
if ($packagesList.Count -lt 1 -or $packagesList.Count -gt 2 -or @($packagesList | Where-Object { $_.Flavor -notin @('A','B') }).Count -gt 0) { throw 'Expected B or historical A/B packages.' }
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $repo ('release-output\' + $versionFolder + '\package-startup\' + (Get-Date -Format 'yyyyMMdd-HHmmss')) }
New-Item -ItemType Directory -Path $output -Force | Out-Null
$running = @()
foreach ($package in $packagesList) {
    if ($package.ReleaseKind -eq 'Official') {
        if ($package.Version -ne $releaseVersion.Raw -or $releaseVersion.Raw -ne $releaseVersion.Numeric -or (Test-Path -LiteralPath (Join-Path $package.Extracted 'trial-flavor.txt'))) { throw 'Official package version or trial marker mismatch.' }
        foreach ($assembly in @('Jinnangdai.Common.dll','Jinnangdai.Client.dll','Jinnangdai.Resources.dll','Jinnangdai.Assets.dll','Jinnangdai.exe')) {
            $versionInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $package.Extracted $assembly))
            if ($versionInfo.ProductVersion -ne $releaseVersion.Raw -or $versionInfo.FileVersion -ne $releaseVersion.Assembly) { throw "Official assembly version mismatch: $assembly" }
        }
    }
    $sandbox = Join-Path $output $package.Flavor
    New-Item -ItemType Directory -Path $sandbox | Out-Null
    [IO.File]::WriteAllText((Join-Path $sandbox '.diagnostic-sandbox'), 'Isolated v104 package validation')
    [IO.File]::WriteAllText((Join-Path $sandbox 'shell-settings.json'), '{"Restore":true,"Manager":false,"AutoUpdateBuiltInPlugins":false,"HardwareAccelerationEnabled":true,"LastEntry":"guanfu"}')
    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $package.Extracted 'Jinnangdai.exe'))
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true; $start.WorkingDirectory = $package.Extracted
    $start.Arguments = '--diagnostic-startup'
    $start.EnvironmentVariables['JND_DATA_ROOT'] = $sandbox
    $start.EnvironmentVariables['JND_INJECTION'] = 'builtin'
    $start.EnvironmentVariables['JND_TABS'] = '4'; $start.EnvironmentVariables['JND_SECONDS'] = '12'
    $start.EnvironmentVariables['JND_FRAME_CYCLES'] = '4'; $start.EnvironmentVariables['JND_WINDOW_CYCLES'] = '2'; $start.EnvironmentVariables['JND_POPUP_CYCLES'] = '3'
    $process = [Diagnostics.Process]::Start($start)
    $running += [pscustomobject]@{Flavor=$package.Flavor;Sandbox=$sandbox;Process=$process;Start=$start;Child=$null}
}
$watch = [Diagnostics.Stopwatch]::StartNew()
foreach ($entry in $running) {
    $identity = Join-Path $entry.Sandbox 'launcher-child.json'
    while (-not (Test-Path -LiteralPath $identity)) {
        if ($entry.Process.HasExited -or $watch.Elapsed.TotalSeconds -gt 40) { throw "Package did not start: $($entry.Flavor)" }
        Start-Sleep -Milliseconds 100
    }
    $entry.Child = Get-Content -LiteralPath $identity -Raw | ConvertFrom-Json
}
if ($running.Count -eq 2 -and $running[0].Child.pid -eq $running[1].Child.pid) { throw 'A and B did not run independently.' }
Start-Sleep -Seconds 2
$duplicate = [Diagnostics.Process]::Start($running[0].Start)
while (-not $duplicate.HasExited -and $watch.Elapsed.TotalSeconds -lt 60) { Start-Sleep -Milliseconds 100 }
if (-not $duplicate.HasExited -or $duplicate.ExitCode -ne 0) { throw 'Second launch failed to activate the existing instance.' }
$results = @()
foreach ($entry in $running) {
    while (-not $entry.Process.HasExited -and $watch.Elapsed.TotalSeconds -lt 150) { Start-Sleep -Milliseconds 100 }
    if (-not $entry.Process.HasExited -or $entry.Process.ExitCode -ne 0) { throw "Package lifecycle failed: $($entry.Flavor)" }
    $result = Get-Content -LiteralPath (Join-Path $entry.Sandbox 'diagnostic-result.json') -Raw | ConvertFrom-Json
    if (-not $result.passed -or $result.pid -ne $entry.Child.pid) { throw 'Original package host did not complete.' }
    $settings = Get-Content -LiteralPath (Join-Path $entry.Sandbox 'shell-settings.json') -Raw | ConvertFrom-Json
    if (@($settings.ClosedTabs).Count -ne 0) { throw 'Unlogged fixture tabs entered closed-account history.' }
    $results += [pscustomobject]@{Flavor=$entry.Flavor;Sandbox=$entry.Sandbox;ExitCode=$entry.Process.ExitCode;Result=$result;EmptyHistory=$true}
}
$results | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
Copy-Item -LiteralPath (Join-Path $output 'result.json') -Destination (Join-Path (Split-Path -Parent $output) 'package-startup.json') -Force
Write-Output "PACKAGED_STARTUP_PASSED selected package isolation; repeated activation; 4 tabs each; frames/windows/popups; empty recovery history. $output"
