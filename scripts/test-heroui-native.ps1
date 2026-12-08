param(
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Name,
    [switch]$PreparedOnly,
    [switch]$TooltipOnly
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$sandboxRoot = Join-Path $repoRoot ('artifacts/' + $Name)
if (Test-Path -LiteralPath $sandboxRoot) { throw 'Use a fresh test name to preserve earlier evidence.' }
New-Item -ItemType Directory -Path $sandboxRoot | Out-Null
New-Item -ItemType File -Path (Join-Path $sandboxRoot '.diagnostic-sandbox') | Out-Null
$startInfo = [System.Diagnostics.ProcessStartInfo]::new()
$startInfo.FileName = Join-Path $repoRoot 'src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0/Jinnangdai.Client.exe'
$startInfo.UseShellExecute = $false
$startInfo.CreateNoWindow = $true
$startInfo.ArgumentList.Add('--hero-settings-smoke')
$startInfo.ArgumentList.Add('--diagnostic-startup')
$startInfo.Environment['JND_DATA_ROOT'] = $sandboxRoot
if ($PreparedOnly) { $startInfo.Environment['JND_HERO_PREPARED_ONLY'] = '1' }
else { $startInfo.Environment.Remove('JND_HERO_PREPARED_ONLY') | Out-Null }
if ($TooltipOnly) { $startInfo.Environment['JND_HERO_TOOLTIP_ONLY'] = '1' }
else { $startInfo.Environment.Remove('JND_HERO_TOOLTIP_ONLY') | Out-Null }
$smokeProcess = [System.Diagnostics.Process]::Start($startInfo)
$smokeProcess.WaitForExit()
$resultPath = Join-Path $sandboxRoot 'report/result.txt'
if (-not (Test-Path -LiteralPath $resultPath)) { throw ('No smoke report. Exit code: ' + $smokeProcess.ExitCode) }
$resultText = Get-Content -LiteralPath $resultPath -Raw
Write-Output $resultText
if ($smokeProcess.ExitCode -ne 0 -or $resultText -notmatch '(HERO_SETTINGS_PASSED|PREPARED_ONLY_PASSED|TOOLTIP_ONLY_PASSED)' -or $resultText -match 'FAILED') {
    throw ('Native HeroUI smoke failed. See ' + $resultPath)
}
