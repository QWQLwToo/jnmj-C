param([string]$InnoCompiler = 'F:\Inno Setup 7\ISCC.exe')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'csharp-build-diagnostics.ps1')
$fixtureRoot = Join-Path (Join-Path $PSScriptRoot '..\artifacts\warning-cleanup\diagnostic-fixtures') ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixtureRoot -Force | Out-Null
$utf8 = [Text.UTF8Encoding]::new($false)

function Assert-Rejected {
    param([scriptblock]$Action, [string]$Expected, [string]$Name)
    $reason = $null
    try { & $Action }
    catch { $reason = $_.Exception.Message }
    if ($null -eq $reason -or $reason -notmatch $Expected) {
        throw "Unexpected diagnostic result for ${Name}: $reason"
    }
    Write-Host "PASS $Name"
}

$setup = @'
[Setup]
AppName=Build diagnostic fixture
AppVersion=1.0
DefaultDirName={localappdata}\JndBuildDiagnostic
PrivilegesRequired=lowest
Output=no
OutputDir=output

[UninstallRun]
Filename: "{cmd}"; Parameters: "/c exit 0"; Flags: runhidden; RunOnceId: "DiagnosticFixture"
'@
$clean = Join-Path $fixtureRoot 'clean.iss'
$warning = Join-Path $fixtureRoot 'warning.iss'
$errorScript = Join-Path $fixtureRoot 'error.iss'
[IO.File]::WriteAllText($clean, $setup, $utf8)
[IO.File]::WriteAllText($warning, $setup.Replace('; RunOnceId: "DiagnosticFixture"', ''), $utf8)
[IO.File]::WriteAllText($errorScript, $setup.Replace('AppName=', 'UnknownSetupDirective='), $utf8)
Invoke-InnoSetupChecked -Compiler $InnoCompiler -Script $clean
Write-Host 'PASS InnoCleanCompile'
Assert-Rejected { Invoke-InnoSetupChecked -Compiler $InnoCompiler -Script $warning } 'blocked by diagnostics' 'InnoWarningWithExitZero'
Assert-Rejected { Invoke-InnoSetupChecked -Compiler $InnoCompiler -Script $errorScript } 'compilation failed \(exit' 'InnoCompilerError'
Assert-Rejected { Invoke-InnoSetupChecked -Compiler (Join-Path $fixtureRoot 'missing.exe') -Script $clean } 'compiler not found' 'InnoCompilerMissing'
Assert-Rejected { Invoke-InnoSetupChecked -Compiler $InnoCompiler -Script (Join-Path $fixtureRoot 'missing.iss') } 'script not found' 'InnoScriptMissing'

$project = Join-Path $fixtureRoot 'Warning.csproj'
[IO.File]::WriteAllText($project, '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>', $utf8)
[IO.File]::WriteAllText((Join-Path $fixtureRoot 'Warning.cs'), "#warning Build warning fixture`npublic class WarningFixture { }", $utf8)
& dotnet build $project -warnAsError -p:TreatWarningsAsErrors=true --verbosity minimal 2>&1 | Tee-Object -FilePath (Join-Path $fixtureRoot 'csharp-warning.log') | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -eq 0 -or -not (Select-String -LiteralPath (Join-Path $fixtureRoot 'csharp-warning.log') -Pattern 'CS1030' -Quiet)) {
    throw 'C# warning did not block the strict build.'
}
Write-Host 'PASS CSharpWarningBlocksBuild'

$taskProject = Join-Path $fixtureRoot 'TaskWarning.proj'
[IO.File]::WriteAllText($taskProject, '<Project><Target Name="Check"><Warning Code="JND0001" Text="Build task warning fixture" /></Target></Project>', $utf8)
& dotnet msbuild $taskProject -t:Check -warnAsError -verbosity:minimal 2>&1 | Tee-Object -FilePath (Join-Path $fixtureRoot 'task-warning.log') | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -eq 0 -or -not (Select-String -LiteralPath (Join-Path $fixtureRoot 'task-warning.log') -Pattern 'JND0001' -Quiet)) {
    throw 'MSBuild task warning did not block the strict build.'
}
Write-Host 'PASS MSBuildTaskWarningBlocksBuild'
$distribution = Join-Path $fixtureRoot 'dist'
New-Item -ItemType Directory -Path $distribution | Out-Null
$lockedPath = Join-Path $distribution 'client.exe'
[IO.File]::WriteAllText($lockedPath, 'candidate', $utf8)
$lockedHandle = [IO.File]::Open($lockedPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
try {
    Assert-Rejected { Assert-ReleaseDirectoryUnlocked -Directory $distribution } 'output is in use' 'ActiveCandidatePreserved'
    if (-not (Test-Path -LiteralPath $lockedPath)) { throw 'Locked candidate was deleted.' }
}
finally { $lockedHandle.Dispose() }
Assert-ReleaseDirectoryUnlocked -Directory $distribution
Write-Host 'PASS UnlockedCandidateAccepted'
Write-Host 'BUILD_DIAGNOSTICS_OK cases=9 (expected failure fixtures are isolated from the release build)'
exit 0
