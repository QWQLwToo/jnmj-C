$ErrorActionPreference='Stop'
$taskOutput=Join-Path $PSScriptRoot 'evidence/step4-supplement/syntax.json'
$taskPowerErrors=@();$taskNodeErrors=@();$taskFiles=@()
foreach($taskName in @('Build-SupplementalDebug.ps1','Run-SupplementalNative.ps1','Run-SupplementalMatrix.ps1','Run-SupplementalFollowup.ps1','Probe-DesktopFeedback.ps1','Test-SupplementalSyntax.ps1')){
    $taskPath=Join-Path $PSScriptRoot $taskName;$taskTokens=$null;$taskErrors=$null
    [void][Management.Automation.Language.Parser]::ParseFile($taskPath,[ref]$taskTokens,[ref]$taskErrors)
    foreach($taskError in $taskErrors){$taskPowerErrors+=@{file=$taskName;message=$taskError.Message;line=$taskError.Extent.StartLineNumber}}
    $taskFiles+=@{file=$taskName;sha256=(Get-FileHash -LiteralPath $taskPath).Hash}
}
foreach($taskName in @('drive-native-feedback.cjs','collect-step4-supplement.cjs','build-step4-supplement-checklists.cjs','verify-step4-supplement.cjs')){
    $taskPath=Join-Path $PSScriptRoot $taskName
    & node --check $taskPath
    if($LASTEXITCODE -ne 0){$taskNodeErrors+=@{file=$taskName;exitCode=$LASTEXITCODE}}
    $taskFiles+=@{file=$taskName;sha256=(Get-FileHash -LiteralPath $taskPath).Hash}
}
New-Item -ItemType Directory -Path (Split-Path $taskOutput) -Force | Out-Null
@{at=(Get-Date).ToString('o');powershellErrors=@($taskPowerErrors);nodeErrors=@($taskNodeErrors);files=$taskFiles} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $taskOutput -Encoding UTF8
if($taskPowerErrors.Count -or $taskNodeErrors.Count){throw 'Supplemental tool syntax errors.'}
Write-Output '6 PowerShell and 4 Node scripts parsed successfully.'
