param([string]$BinaryDirectory = 'artifacts/ui-step3-r5-fixture', [string]$Prefix = 'ui-step3-r5-closeout', [switch]$Basic)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($Prefix -notmatch '^ui-step3-[a-zA-Z0-9_-]+$') { throw 'Dedicated step3 prefix required.' }
$taskMatrix = Join-Path $taskRoot ('artifacts/' + $Prefix + '-matrix.json')
if (Test-Path -LiteralPath $taskMatrix) { throw 'Use fresh evidence names.' }
$taskCases = @(
    @{suffix='launcher'; extra=@('-SettingsEntry','-MainEntry','-SettingsLifetime','-UseLauncher')},
    @{suffix='direct'; extra=@('-SettingsEntry','-MainEntry','-SettingsLifetime')},
    @{suffix='exit'; extra=@('-SettingsEntry','-CoordinatedExit','-UseLauncher')},
    @{suffix='signed'; extra=@('-SignedPackage')}
)
$taskRows = @()
if ($Basic) {
    # After a presentation-only change, cover the native entries and exit path
    # without repeating the optional OS-menu/lifetime sweep. Retain old failures.
    foreach ($taskCase in $taskCases) { $taskCase.extra = @($taskCase.extra | Where-Object { $_ -ne '-SettingsLifetime' }) }
}
Push-Location $taskRoot
try {
    foreach ($taskCase in $taskCases) {
        # Serialize foreground input. Never kill another client or overwrite a failure.
        $taskClients = @(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'" | Where-Object {$_.ExecutablePath -like ($taskRoot + '*')})
        if ($taskClients.Count) { throw 'Task client remains; inspect before continuing.' }
        $taskArguments = @('-NoProfile','-ExecutionPolicy','Bypass','-File',(Join-Path $PSScriptRoot 'Run-UpdateWindowNative.ps1'),'-Name',($Prefix+'-'+$taskCase.suffix),'-BinaryDirectory',$BinaryDirectory) + $taskCase.extra
        $taskStarted = [DateTimeOffset]::Now
        & powershell @taskArguments
        $taskRows += [ordered]@{name=$Prefix+'-'+$taskCase.suffix;started=$taskStarted.ToString('o');finished=[DateTimeOffset]::Now.ToString('o');arguments=$taskArguments;scriptExitCode=$LASTEXITCODE}
        ConvertTo-Json -InputObject $taskRows -Depth 5 | Set-Content -LiteralPath $taskMatrix -Encoding UTF8
    }
    if (@($taskRows | Where-Object {$_.scriptExitCode -ne 0}).Count) { throw 'Closeout cases failed; all attempted evidence preserved.' }
    Write-Output 'Four scoped cases passed. This is not the full nine-case or 172-control matrix.'
} finally { Pop-Location }
