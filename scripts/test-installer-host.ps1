param(
    [Parameter(Mandatory = $true)][string]$Helper,
    [Parameter(Mandatory = $true)][string]$PayloadDirectory,
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
$helperPath = [IO.Path]::GetFullPath($Helper)
$payloadPath = [IO.Path]::GetFullPath($PayloadDirectory)
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $PSScriptRoot '..\artifacts\installer-host-tests' }
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null
$script:caseNumber = 0
$results = [Collections.Generic.List[object]]::new()
function Quote-NativeArgument([string]$value) {
    $escaped=[regex]::Replace($value, '(\\*)"', '$1$1\"')
    return '"' + [regex]::Replace($escaped, '(\\+)$', '$1$1') + '"'
}
function Invoke-Helper([string]$name, [string[]]$arguments, [string]$expectedStatus) {
    $script:caseNumber++
    $report = Join-Path $outputRoot ("{0:D2}-{1}.ini" -f $script:caseNumber,$name)
    $start = [Diagnostics.ProcessStartInfo]::new($helperPath)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.Arguments = (($arguments + @($report)) | ForEach-Object { Quote-NativeArgument $_ }) -join ' '
    $timer=[Diagnostics.Stopwatch]::StartNew()
    $process=[Diagnostics.Process]::Start($start)
    try {
        if (-not $process.WaitForExit(70000)) { $process.Kill(); throw "Installer helper timed out: $name" }
        $exitCode=$process.ExitCode
    } finally { $process.Dispose() }
    $values=@{}
    foreach ($line in Get-Content -LiteralPath $report) {
        if ($line -match '^([^=]+)=(.*)$') { $values[$matches[1]]=$matches[2] }
    }
    if ($values.status -ne $expectedStatus) { throw "Unexpected $name result: $($values.status), $($values.message)" }
    if ($expectedStatus -eq 'ok' -and $exitCode -ne 0) { throw "Helper failed after writing success: $name" }
    $results.Add([ordered]@{name=$name; status=$values.status; exitCode=$exitCode; elapsedMs=$timer.ElapsedMilliseconds; report=$report})
    return $values
}
$null=Invoke-Helper 'installed-environment' @('probe',$payloadPath) 'ok'
$fixture=Join-Path $outputRoot 'payload'
New-Item -ItemType Directory -Path (Join-Path $fixture 'runtimes\win-x64\native') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $payloadPath 'Jinnangdai.Client.runtimeconfig.json') -Destination $fixture -Force
Copy-Item -LiteralPath (Join-Path $payloadPath 'runtimes\win-x64\native\WebView2Loader.dll') -Destination (Join-Path $fixture 'runtimes\win-x64\native') -Force
[IO.File]::WriteAllText((Join-Path $fixture 'release-manifest.json'), '{"Schema":1,"Files":[]}')
$values=Invoke-Helper 'loader-is-not-a-bundle' @('probe',$fixture) 'ok'
if ($values.webviewSourceKind -eq 'bundled') { throw 'SDK loader falsely identified as a bundled browser.' }
$originalConfig=[IO.File]::ReadAllText((Join-Path $fixture 'Jinnangdai.Client.runtimeconfig.json'))
[IO.File]::WriteAllText((Join-Path $fixture 'Jinnangdai.Client.runtimeconfig.json'), '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.999"}}}')
$values=Invoke-Helper 'missing-required-runtime' @('probe',$fixture) 'ok'
if ($values.dotnet -ne 'missing') { throw 'Unsatisfied framework incorrectly accepted.' }
[IO.File]::WriteAllText((Join-Path $fixture 'Jinnangdai.Client.runtimeconfig.json'), $originalConfig)
Copy-Item -LiteralPath (Join-Path $payloadPath 'runtimes\win-x86\native\WebView2Loader.dll') -Destination (Join-Path $fixture 'runtimes\win-x64\native\WebView2Loader.dll') -Force
$null=Invoke-Helper 'wrong-loader-architecture' @('probe',$fixture) 'error'
Copy-Item -LiteralPath (Join-Path $payloadPath 'runtimes\win-x64\native\WebView2Loader.dll') -Destination (Join-Path $fixture 'runtimes\win-x64\native\WebView2Loader.dll') -Force
[IO.File]::WriteAllText((Join-Path $fixture 'release-manifest.json'), '{"Schema":1,"WebView2RuntimeFolder":"browser","Files":[]}')
$null=Invoke-Helper 'broken-bundle' @('probe',$fixture) 'error'
$legacy=Join-Path $outputRoot 'legacy'
New-Item -ItemType Directory -Path (Join-Path $legacy 'Views') -Force | Out-Null
[IO.File]::WriteAllText((Join-Path $legacy 'Views\old.xbf'), 'known-resource')
[IO.File]::WriteAllText((Join-Path $legacy 'keep.bin'), 'unknown-user-file')
$hash=(Get-FileHash -LiteralPath (Join-Path $legacy 'Views\old.xbf')).Hash
$manifest=Join-Path $outputRoot 'maintenance.json'
@{Schema=1; RetiredFiles=@{'Views/old.xbf'=$hash}} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifest -Encoding UTF8
$backups=Join-Path $outputRoot 'backups'
$null=Invoke-Helper 'retire-owned-resource' @('retire',$legacy,$manifest,$backups) 'ok'
if ((Test-Path -LiteralPath (Join-Path $legacy 'Views\old.xbf')) -or -not (Test-Path -LiteralPath (Join-Path $legacy 'keep.bin'))) { throw 'Legacy retirement ownership failed.' }
$values=Invoke-Helper 'repeat-retirement' @('retire',$legacy,$manifest,$backups) 'ok'
if ($values.retired -ne '0') { throw 'Retirement was not idempotent.' }
$fake=Join-Path $outputRoot 'invalid-installer.exe'
[IO.File]::WriteAllBytes($fake, [byte[]]::new(2048))
$null=Invoke-Helper 'reject-bad-download' @('verify',$fake,('0'*128)) 'error'
$null=Invoke-Helper 'reject-unsigned-download' @('verify',$fake,'-') 'error'
$null=Invoke-Helper 'reject-install-before-launch' @('install',$fake,'-','dotnet') 'error'
$summary=[ordered]@{cases=$results.Count; passed=$results.Count; uiOpened=$false; systemRuntimeModified=$false; helperSha256=(Get-FileHash -LiteralPath $helperPath).Hash; results=$results}
$summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $outputRoot 'summary.json') -Encoding UTF8
Write-Output "Native installer helper: $($results.Count)/$($results.Count) passed; no installer UI or system runtime changes."
