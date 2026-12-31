param(
    [string]$PackageDirectory = 'dist-win-x64',
    [Parameter(Mandatory = $true)][string]$OutputRoot
)

# Exercise both real release executables, not a mocked launcher environment.
# The intentionally broken copy and all diagnostic data stay under a fresh
# evidence directory. Never change the runnable source or production data.
$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
$source = (Resolve-Path -LiteralPath $PackageDirectory).ProviderPath
$output = [IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $output) { throw 'Use a fresh evidence directory.' }
if (Test-Path -LiteralPath (Join-Path $source 'Jinnangdai.Client.pri')) { throw 'An encrypted release, not a loose development output, is required.' }
$packager = Join-Path $workspace 'src-csharp\Jinnangdai.Packager\bin\x64\Release\net8.0-windows10.0.19041.0\Jinnangdai.Packager.exe'
& $packager --validate-release $source
if ($LASTEXITCODE -ne 0) { throw 'The source release must validate before copying.' }
[void][IO.Directory]::CreateDirectory($output)
$broken = Join-Path $output 'incomplete-package'
Copy-Item -LiteralPath $source -Destination $broken -Recurse
Move-Item -LiteralPath (Join-Path $broken 'release-manifest.json') -Destination (Join-Path $output 'saved-release-manifest.json')
$results = @()

foreach ($entry in @('Jinnangdai.exe', 'Jinnangdai.Client.exe')) {
    $data = Join-Path $output ([IO.Path]::GetFileNameWithoutExtension($entry) + '-data')
    [void][IO.Directory]::CreateDirectory($data)
    [IO.File]::WriteAllText((Join-Path $data '.diagnostic-sandbox'), 'Isolated incomplete-release regression.')
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = Join-Path $broken $entry
    $start.Arguments = '--diagnostic-startup'
    $start.WorkingDirectory = $broken
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.EnvironmentVariables['JND_DATA_ROOT'] = $data
    $start.EnvironmentVariables.Remove('JND_INSTALL_DIRECTORY')
    $start.EnvironmentVariables['JND_INJECTION'] = 'none'
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $process = [Diagnostics.Process]::Start($start)
    if (-not $process.WaitForExit(15000)) {
        throw "Incomplete release did not fail promptly. Inspect test PID $($process.Id); no process was stopped."
    }
    $elapsed = $watch.Elapsed.TotalMilliseconds
    $errorPath = if ($entry -eq 'Jinnangdai.exe') { Join-Path $data 'launcher-error.txt' } else { Join-Path $data 'local\logs\last-failure.txt' }
    $message = if (Test-Path -LiteralPath $errorPath) { [IO.File]::ReadAllText($errorPath) } else { '' }
    if ($process.ExitCode -eq 0 -or $message -notmatch 'release-manifest\.json') {
        throw "Expected a nonzero exit and explicit incomplete-layout diagnostic from $entry. Evidence: $data"
    }
    if (Test-Path -LiteralPath (Join-Path $data 'launcher-child.json')) { throw 'The incomplete launcher unexpectedly started a child client.' }
    # Observe beyond root exit: the original defect left replacement processes.
    for ($sample = 0; $sample -lt 6; $sample++) {
        $remaining = @(Get-CimInstance Win32_Process -Filter "Name='Jinnangdai.exe' OR Name='Jinnangdai.Client.exe'" |
            Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($broken + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($remaining.Count) { throw ('Unexpected surviving test processes: ' + ($remaining.ProcessId -join ',')) }
        Start-Sleep -Milliseconds 500
    }
    $results += [ordered]@{entry=$entry;pid=$process.Id;exitCode=$process.ExitCode;elapsedMs=$elapsed;errorPath=$errorPath;noSurvivorsObservedSeconds=3;sha256=(Get-FileHash -LiteralPath $start.FileName -Algorithm SHA256).Hash}
    Write-Host "PASS $entry exit=$($process.ExitCode) elapsedMs=$([Math]::Round($elapsed)) no-relaunch-observed=true"
    $process.Dispose()
}
[IO.File]::WriteAllText((Join-Path $output 'result.json'), (ConvertTo-Json -InputObject $results -Depth 5), [Text.UTF8Encoding]::new($false))
Write-Host "INCOMPLETE_RELEASE_OK cases=2 evidence=$output"
