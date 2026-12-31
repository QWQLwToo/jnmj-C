$ErrorActionPreference = 'Stop'
$auditRoot = Join-Path (Get-Location).Path ('artifacts/v102-release-audit-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $auditRoot | Out-Null
$auditRoot | Set-Content artifacts/v102-release-audit-path.txt
$upgradeDir = Join-Path $auditRoot 'upgrade'
Expand-Archive -LiteralPath installer_output/Jinnangdai_Portable_v1.0.1.zip -DestinationPath $upgradeDir
Copy-Item -Path 'dist-win-x64/*' -Destination $upgradeDir -Recurse -Force
$migrate = Start-Process -FilePath (Join-Path $upgradeDir 'Jinnangdai.Client.exe') -ArgumentList '--migrate-install-assets' -WindowStyle Hidden -PassThru
if (-not $migrate.WaitForExit(15000) -or $migrate.ExitCode -ne 0) { throw 'Upgrade migration failed.' }
$packager = 'src-csharp/Jinnangdai.Packager/bin/x64/Release/net8.0-windows10.0.19041.0/Jinnangdai.Packager.exe'
& $packager --validate-release $upgradeDir
if ($LASTEXITCODE -ne 0) { throw 'Upgraded directory failed manifest verification.' }
if (Test-Path (Join-Path $upgradeDir 'languages.dat')) { throw 'Old language archive remained.' }
$sourceFile = Join-Path $upgradeDir 'unknown-project.cs'
'user source - preserve' | Set-Content $sourceFile
$migrate = Start-Process -FilePath (Join-Path $upgradeDir 'Jinnangdai.Client.exe') -ArgumentList '--migrate-install-assets' -WindowStyle Hidden -PassThru
if (-not $migrate.WaitForExit(15000) -or $migrate.ExitCode -eq 0) { throw 'Engineering file did not block migration.' }
if (-not (Test-Path $sourceFile)) { throw 'Unknown source was deleted.' }
Remove-Item -LiteralPath $sourceFile
$unknownResource = Join-Path $upgradeDir 'Jinnangdai.Client.pri'
'unknown binary resource - preserve' | Set-Content $unknownResource
$migrate = Start-Process -FilePath (Join-Path $upgradeDir 'Jinnangdai.Client.exe') -ArgumentList '--migrate-install-assets' -WindowStyle Hidden -PassThru
if (-not $migrate.WaitForExit(15000) -or $migrate.ExitCode -eq 0) { throw 'Unknown native resource did not block migration.' }
if (-not (Test-Path $unknownResource)) { throw 'Unknown native resource was deleted.' }
Remove-Item -LiteralPath $unknownResource
$forbidden = Join-Path $upgradeDir 'injected.cs'
'packaging must reject' | Set-Content $forbidden
& $packager --write-manifest $upgradeDir
if ($LASTEXITCODE -eq 0) { throw 'Packager accepted engineering file.' }
Remove-Item -LiteralPath $forbidden
Write-Output "UPGRADE_AUDIT_OK $auditRoot"
