param()
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$fixtureRoot = Join-Path $repo ('artifacts\build-output-tests\' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path (Join-Path $fixtureRoot 'scripts') -Force | Out-Null
$utf8 = [Text.UTF8Encoding]::new($false)
$utf8Bom = [Text.UTF8Encoding]::new($true)
$powershell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
# Keep this test ASCII so PS 5.1 can read it without a BOM.
$chinese = -join ([char[]]@(0x6784, 0x5efa, 0x4e2d, 0x6587, 0x8f93, 0x51fa))

function Invoke-OutputFixture {
    param([string]$File, [string]$Arguments, [string]$Name, [switch]$PressEnter)
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $File
    $start.Arguments = $Arguments
    $start.WorkingDirectory = $fixtureRoot
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.RedirectStandardInput = $true
    $start.StandardOutputEncoding = $utf8
    $start.StandardErrorEncoding = $utf8
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        [void]$process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if ($PressEnter) { $process.StandardInput.WriteLine(); $process.StandardInput.Close() }
        # Leave stdin OPEN for -NoPause: an accidental pause must fail this test.
        if (-not $process.WaitForExit(10000)) { throw "Output fixture hung (unexpected pause): $Name" }
        $result = [pscustomobject]@{ ExitCode = $process.ExitCode; Output = $stdout.Result + $stderr.Result }
        [IO.File]::WriteAllText((Join-Path $fixtureRoot "$Name.log"), $result.Output, $utf8)
        return $result
    }
    finally {
        if ($process.Id -and -not $process.HasExited) { $process.Kill() }
        $process.Dispose()
    }
}

function Assert-Output {
    param($Result, [int]$ExitCode, [string[]]$Markers, [string]$Name)
    if ($Result.ExitCode -ne $ExitCode) { throw "Wrong exit code for ${Name}: $($Result.ExitCode)" }
    foreach ($marker in $Markers) {
        if (-not $Result.Output.Contains($marker)) { throw "Missing/corrupt output for ${Name}: $marker" }
    }
    if ($Result.Output.Contains([string][char]0xfffd)) { throw "Invalid UTF-8 output for $Name" }
    Write-Host "PASS $Name"
}

Copy-Item -LiteralPath (Join-Path $repo 'build-csharp.cmd') -Destination $fixtureRoot
Copy-Item -LiteralPath (Join-Path $repo 'build-csharp.ps1') -Destination $fixtureRoot
# Fail before any real build, signing, packaging, or output cleanup. Exercise
# both native streams through the REAL build script's encoding and catch path.
$native = "[Console]::OutputEncoding=[Text.UTF8Encoding]::new(`$false); [Console]::WriteLine('NATIVE_STDOUT:$chinese'); [Console]::Error.WriteLine('NATIVE_STDERR:$chinese'); exit 23"
$nativeEncoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($native))
$diagnosticFixture = @'
Write-Host 'POWERSHELL_STDOUT:__CHINESE__'
$previous = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    & '__POWERSHELL__' -NoLogo -NoProfile -EncodedCommand '__NATIVE__' 2>&1 | ForEach-Object { Write-Host $_.ToString() }
    $nativeExit = $LASTEXITCODE
}
finally { $ErrorActionPreference = $previous }
if ($nativeExit -ne 23) { throw 'Native fixture exit code lost.' }
throw 'EXPECTED_BUILD_FAILURE:__CHINESE__'
'@
$diagnosticFixture = $diagnosticFixture.Replace('__CHINESE__', $chinese).Replace('__POWERSHELL__', $powershell).Replace('__NATIVE__', $nativeEncoded)
[IO.File]::WriteAllText((Join-Path $fixtureRoot 'scripts\csharp-build-diagnostics.ps1'), $diagnosticFixture, $utf8Bom)
$markers = @("POWERSHELL_STDOUT:$chinese", "NATIVE_STDOUT:$chinese", "NATIVE_STDERR:$chinese", "EXPECTED_BUILD_FAILURE:$chinese", 'csharp-build-diagnostics.ps1')
$cmdArguments = '/d /c ""' + (Join-Path $fixtureRoot 'build-csharp.cmd') + '" -NoPause"'
$result = Invoke-OutputFixture -File $env:ComSpec -Arguments $cmdArguments -Name 'cmd-failure-utf8'
Assert-Output $result 1 ($markers + 'Build failed, exit code: 1') 'CmdFailureUtf8'

# Simulate the legacy Chinese console code page for direct .ps1 use too.
$direct = "[Console]::OutputEncoding=[Text.Encoding]::GetEncoding(936); & '$(Join-Path $fixtureRoot 'build-csharp.ps1')' -NoPause; exit `$LASTEXITCODE"
$directProbe = Join-Path $fixtureRoot 'direct-probe.ps1'
[IO.File]::WriteAllText($directProbe, $direct, $utf8Bom)
$result = Invoke-OutputFixture -File $powershell -Arguments "-NoLogo -NoProfile -ExecutionPolicy Bypass -File `"$directProbe`"" -Name 'powershell-failure-utf8'
Assert-Output $result 1 $markers 'PowerShellFailureUtf8'

# Launcher-only fixtures verify success and non-1 exit codes without a full build.
$stub = "param([switch]`$NoPause); [Console]::OutputEncoding=[Text.UTF8Encoding]::new(`$false); Write-Host 'SUCCESS:$chinese'; exit 0"
[IO.File]::WriteAllText((Join-Path $fixtureRoot 'build-csharp.ps1'), $stub, $utf8Bom)
$result = Invoke-OutputFixture -File $env:ComSpec -Arguments $cmdArguments -Name 'cmd-success'
Assert-Output $result 0 @("SUCCESS:$chinese", 'Build completed, exit code: 0') 'CmdSuccessNoPause'
[IO.File]::WriteAllText((Join-Path $fixtureRoot 'build-csharp.ps1'), $stub.Replace('exit 0', 'exit 23'), $utf8Bom)
$result = Invoke-OutputFixture -File $env:ComSpec -Arguments $cmdArguments -Name 'cmd-exit23'
Assert-Output $result 23 @("SUCCESS:$chinese", 'Build failed, exit code: 23') 'CmdExitCodePreserved'
$result = Invoke-OutputFixture -File $env:ComSpec -Arguments ($cmdArguments.Replace(' -NoPause', '')) -Name 'cmd-interactive-pause' -PressEnter
Assert-Output $result 23 @("SUCCESS:$chinese", 'Build failed, exit code: 23') 'CmdInteractivePause'
Write-Host "BUILD_OUTPUT_OK cases=5 logs=$fixtureRoot"
