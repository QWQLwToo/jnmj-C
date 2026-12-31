$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$taskPayload = Join-Path $taskRoot 'src-csharp/Jinnangdai.Resources/Payload'
$taskBaseline = Join-Path $taskRoot 'artifacts/ui-step2-before-native/src-csharp/Jinnangdai.Resources/Payload'
$taskLinkBackup = Join-Path $taskRoot 'artifacts/ui-step2-before-native/src-csharp/Jinnangdai.Resources/Payload.shared-link-not-for-build'
$taskItem = Get-Item -LiteralPath $taskBaseline -Force
if (($taskItem.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0) { throw 'Expected owned diagnostic junction; do not move real data.' }
if ([IO.Path]::GetFullPath($taskItem.Target[0]) -ne [IO.Path]::GetFullPath($taskPayload)) { throw 'Unexpected junction target.' }
foreach ($taskPath in @($taskPayload,$taskBaseline,$taskLinkBackup)) {
    if (-not ([IO.Path]::GetFullPath($taskPath)).StartsWith($taskRoot + '\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Path outside task workspace.' }
}
if (Test-Path -LiteralPath $taskLinkBackup) { throw 'Do not overwrite previous safety backup.' }
# Move the junction itself, not its contents. Retain it as a recoverable diagnostic record.
Move-Item -LiteralPath $taskBaseline -Destination $taskLinkBackup
New-Item -ItemType Directory -Path $taskBaseline | Out-Null
foreach ($taskFile in @('daxiaochao.user.js','jinnangdai.runtime.js','unified-login.user.js')) {
    Copy-Item -LiteralPath (Join-Path $taskPayload $taskFile) -Destination $taskBaseline
}
& (Join-Path $taskRoot 'src-csharp/Jinnangdai.Packager/bin/x64/Release/net8.0-windows10.0.19041.0/Jinnangdai.Packager.exe') --assemble-login (Join-Path $taskRoot 'src-csharp/Jinnangdai.Resources/LoginBridge') (Join-Path $taskPayload 'unified-login.user.js')
if ($LASTEXITCODE -ne 0) { throw 'Regenerating current payload failed.' }
& (Join-Path $taskRoot 'artifacts/ui-step2-before-native/src-csharp/Jinnangdai.Packager/bin/x64/Debug/net8.0-windows10.0.19041.0/Jinnangdai.Packager.exe') --assemble-login (Join-Path $taskRoot 'artifacts/ui-step2-before-native/src-csharp/Jinnangdai.Resources/LoginBridge') (Join-Path $taskBaseline 'unified-login.user.js')
if ($LASTEXITCODE -ne 0) { throw 'Regenerating separate baseline payload failed.' }
Write-Output 'Generated inputs isolated and regenerated from each own source; original user directory untouched.'
