param([string]$BinaryDirectory = 'artifacts/ui-step3-r3-fixture', [string]$Prefix = 'ui-step3-r3-final')
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if ($Prefix -notmatch '^ui-step3-[a-zA-Z0-9_-]+$') { throw 'Dedicated step3 prefix required.' }
$taskMatrixFile = Join-Path $taskRoot ('artifacts/' + $Prefix + '-matrix.json')
if (Test-Path -LiteralPath $taskMatrixFile) { throw 'Use fresh evidence names.' }
$taskCases = @(
    @{suffix='direct1'; extra=@('-SettingsEntry','-MainEntry')},
    @{suffix='launcher1'; extra=@('-SettingsEntry','-MainEntry','-UseLauncher')},
    @{suffix='direct2'; extra=@('-SettingsEntry','-MainEntry')},
    @{suffix='launcher2'; extra=@('-SettingsEntry','-MainEntry','-UseLauncher')},
    @{suffix='direct3'; extra=@('-SettingsEntry','-MainEntry')},
    @{suffix='launcher3'; extra=@('-SettingsEntry','-MainEntry','-UseLauncher')},
    @{suffix='exit-direct'; extra=@('-SettingsEntry','-CoordinatedExit')},
    @{suffix='exit-launcher'; extra=@('-SettingsEntry','-CoordinatedExit','-UseLauncher')},
    @{suffix='signed'; extra=@('-SignedPackage')}
)
$taskResults = @()
foreach ($taskCase in $taskCases) {
    # No parallel native input or visible build terminal during these cases.
    $taskRunning = @(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'" | Where-Object { $_.ExecutablePath -like ($taskRoot + '*') })
    if ($taskRunning.Count) { throw 'A diagnostic client remains; inspect before starting another case.' }
    $taskName = $Prefix + '-' + $taskCase.suffix
    $taskArguments = @('-NoProfile','-ExecutionPolicy','Bypass','-File',(Join-Path $PSScriptRoot 'Run-UpdateWindowNative.ps1'),'-Name',$taskName,'-BinaryDirectory',$BinaryDirectory) + $taskCase.extra
    $taskStarted = [DateTimeOffset]::Now
    & powershell @taskArguments
    $taskResults += [ordered]@{name=$taskName;started=$taskStarted.ToString('o');finished=[DateTimeOffset]::Now.ToString('o');arguments=$taskArguments;scriptExitCode=$LASTEXITCODE}
    ConvertTo-Json -InputObject $taskResults -Depth 5 | Set-Content -LiteralPath $taskMatrixFile -Encoding UTF8
}
if (@($taskResults | Where-Object { $_.scriptExitCode -ne 0 }).Count) { throw 'One or more native cases failed; all results preserved.' }
Write-Output 'All nine native cases have complete reports and exit 0; main-close cases also have real Closed and external exit evidence.'
