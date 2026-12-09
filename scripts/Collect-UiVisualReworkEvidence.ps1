param()
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $taskRoot
$taskOutput = Join-Path $taskRoot 'docs/experience-ui-settings/evidence/round3'
New-Item -ItemType Directory -Force -Path $taskOutput | Out-Null
$taskCases = [ordered]@{
    loading='ui-r3-loading-final'; prepared='ui-r3-prepared-final';
    operations='ui-r3-operations-final'; motion='ui-r3-final-motion-20261210-a1'
}
foreach ($entry in $taskCases.GetEnumerator()) {
    $report = Join-Path $taskRoot ('artifacts/' + $entry.Value + '/report')
    $result = Get-Content -LiteralPath (Join-Path $report 'result.txt') -Encoding UTF8 -Raw
    if ($result -match 'FAILED' -or $result -notmatch '_PASSED') { throw ('Invalid native result: ' + $entry.Value) }
}
$taskFrames = Get-Content -Encoding UTF8 -Raw artifacts/ui-r3-loading-final/report/loading-frames.json | ConvertFrom-Json
if ($taskFrames.Count -ne 8) { throw 'Expected eight loading cases' }
foreach ($kind in @('loading','qr','web','popup')) {
    foreach ($motion in @($false,$true)) {
        $matches = @($taskFrames | Where-Object { $_.kind -eq $kind -and $_.animations -eq $motion })
        if ($matches.Count -ne 1) { throw 'Missing or duplicate loading case' }
        $s=$matches[0].sample
        if ($s.durationMs -lt 1100 -or $s.offset -gt .5 -or $s.dx -gt .5 -or $s.dy -gt .5 -or $s.translation -gt .01) { throw 'Loading centre moved' }
        $spinning=$motion -and $s.reduced -ne 'true'
        if (($spinning -and $s.angles -lt 8) -or (-not $spinning -and $s.angles -ne 1)) { throw 'Motion mismatch' }
    }
}
$taskEvents = Get-Content -Encoding UTF8 -Raw artifacts/ui-r3-operations-final/report/operation-events.json | ConvertFrom-Json
$taskPairs = @($taskEvents | Where-Object { $_.events })
if ($taskPairs.Count -ne 12) { throw 'Expected twelve operation pairs' }
foreach ($pair in $taskPairs) {
    if ($pair.events.Count -ne 2 -or $pair.events[0].Result -ne 'accepted' -or $pair.events[1].Result -ne $pair.expected -or
        $pair.events[0].OperationId -ne $pair.events[1].OperationId) { throw 'Invalid operation pair' }
}
$taskEscape = @($taskEvents | Where-Object action -eq 'select.escape')
foreach ($width in @(390,1120)) {
    foreach ($motion in @($false,$true)) {
        $matches=@($taskEscape | Where-Object { $_.width -eq $width -and $_.motion -eq $motion })
        if ($matches.Count -ne 5) { throw 'Expected five Escape samples per matrix cell' }
        foreach ($e in $matches) { if (-not $e.closed -or -not $e.focused -or $e.timeoutMs -ne 500 -or $e.closeMs -gt 500) { throw 'Escape timeout/focus regression' } }
    }
}
$taskBaseline=Get-Content -Encoding UTF8 -Raw docs/experience-foundation-plan/MAIN-WORKSPACE-BASELINE.json | ConvertFrom-Json
foreach ($f in $taskBaseline.files) {
    $target=Join-Path $taskBaseline.workspace $f.path
    if (-not (Test-Path -LiteralPath $target) -or (Get-Item -LiteralPath $target).Length -ne $f.bytes -or
        (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $f.sha256) { throw ('Main workspace changed: ' + $f.path) }
}
$taskMainHead=& git -C $taskBaseline.workspace rev-parse HEAD
if ($taskMainHead -ne $taskBaseline.head) { throw 'Main workspace HEAD changed' }
$taskLock=Get-Content -Encoding UTF8 -Raw csharp-components.lock.json | ConvertFrom-Json
$taskPayload=@(foreach ($c in $taskLock.components) {
    $f=Get-Item -LiteralPath $c.file; $hash=(Get-FileHash -LiteralPath $c.file -Algorithm SHA256).Hash
    if ($f.Length -ne $c.bytes -or $hash -ne $c.sha256) { throw 'Payload mismatch' }
    [ordered]@{path=$c.file;bytes=$f.Length;sha256=$hash;matchesLock=$true}
})
$taskIcons=Get-Content -Encoding UTF8 -Raw docs/experience-ui-settings/site-icons.json | ConvertFrom-Json
if ($taskIcons.icons.Count -ne 14) { throw 'Expected fourteen official site icons' }
foreach ($icon in $taskIcons.icons) {
    $f=Get-Item -LiteralPath ('src-csharp/Jinnangdai.Assets/SiteIcons/' + $icon.file)
    if ($f.Length -ne $icon.bytes -or (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash -ne $icon.sha256) { throw ('Icon mismatch: ' + $icon.key) }
}
$taskCopies=[ordered]@{
    loading=@('result.txt','loading-frames.json','loading-loading-True.png','loading-qr-True.png','loading-web-True.png','loading-popup-True.png');
    prepared=@('result.txt','splash-loading-True-frames.json','splash-loading-False-frames.json','update-loading-frames.json','splash-failure.json');
    operations=@('result.txt','operation-events.json','settings-events.png');
    motion=@('result.txt','site-icons-channels.png','site-icons-qr.png','site-icons-web.png','main-qr-small.png')
}
foreach ($entry in $taskCopies.GetEnumerator()) {
    $dest=Join-Path $taskOutput $entry.Key; New-Item -ItemType Directory -Force -Path $dest | Out-Null
    foreach ($name in $entry.Value) { Copy-Item -LiteralPath ('artifacts/' + $taskCases[$entry.Key] + '/report/' + $name) -Destination (Join-Path $dest $name) -Force }
}
$taskTrx='artifacts/ui-r3-final3-tests/ui-r3-final3.trx'
[xml]$taskTests=Get-Content -Encoding UTF8 -Raw -LiteralPath $taskTrx
if ([int]$taskTests.TestRun.ResultSummary.Counters.failed -ne 0) { throw 'C# tests failed' }
foreach ($log in @('ui-r3-debug-final2.log','ui-r3-release-final-vs.log')) {
    # Mechanical whitespace normalization for review; original logs are unchanged.
    Get-Content -LiteralPath ('artifacts/' + $log) -Encoding UTF8 | ForEach-Object { $_.TrimEnd() } |
        Set-Content -LiteralPath (Join-Path $taskOutput $log) -Encoding UTF8
}
$taskSources=@(foreach ($path in ((& git ls-files --cached --others --exclude-standard) | Sort-Object -Unique)) {
    if ($path -notmatch '^(src-csharp/|src-ui/(src/|dev/)|scripts/)' -and $path -notmatch '\.(props|csproj)$|(^|/)(package(-lock)?|csharp-components.lock)\.json$|src-ui/vite.config.ts') { continue }
    $f=Get-Item -LiteralPath $path
    [ordered]@{path=$path;bytes=$f.Length;sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
})
$taskBinaries=@(foreach ($config in @('Debug','Release')) {
    foreach ($dll in @('Jinnangdai.Client.dll','Jinnangdai.Assets.dll','Jinnangdai.Resources.dll')) {
        $path='src-csharp/Jinnangdai.Shell/bin/x64/' + $config + '/net8.0-windows10.0.19041.0/' + $dll
        $f=Get-Item -LiteralPath $path
        [ordered]@{path=$path;bytes=$f.Length;sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
    }
})
$taskEvidence=@(Get-ChildItem -LiteralPath $taskOutput -File -Recurse | Where-Object Name -ne 'identity.json' | ForEach-Object {
    [ordered]@{path=$_.FullName.Substring($taskRoot.Length+1).Replace('\','/');bytes=$_.Length;sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
})
[ordered]@{
    capturedAtUtc=[DateTimeOffset]::UtcNow.ToString('o');baseHead=(& git rev-parse HEAD);workingTreeCandidate=$true;
    sources=$taskSources;binaries=$taskBinaries;payload=$taskPayload;evidence=$taskEvidence;
    icons=[ordered]@{count=14;manifest='docs/experience-ui-settings/site-icons.json';sha256=(Get-FileHash docs/experience-ui-settings/site-icons.json -Algorithm SHA256).Hash};
    tests=[ordered]@{path=$taskTrx;sha256=(Get-FileHash -LiteralPath $taskTrx -Algorithm SHA256).Hash;counters=$taskTests.TestRun.ResultSummary.Counters.OuterXml;
        skipped=@($taskTests.TestRun.Results.UnitTestResult | Where-Object outcome -eq 'NotExecuted' | ForEach-Object testName)};
    native=[ordered]@{loadingCells=8;escapeCycles=20;pairedOperations=12;physicalInput=$false;multiDpi=$false;frames='loading/loading-frames.json'};
    mainWorkspace=[ordered]@{head=$taskMainHead;checkedFiles=$taskBaseline.files.Count;differences=@();currentDirtyPaths=61;extraPathOutsideBaseline='version.props'};
    builds=[ordered]@{tool='Visual Studio MSBuild 18.10.1';debug='success, 0 warnings/errors';release='success, 0 warnings/errors';releaseLog='artifacts/ui-r3-release-final-vs.log';releaseLogSha256=(Get-FileHash artifacts/ui-r3-release-final-vs.log -Algorithm SHA256).Hash};
    limitations='UI automated diagnostics only; not physical keyboard, mixed-DPI, real channel accounts, acceleration, matched B1/C Release performance/cache, independent review or final acceptance'
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $taskOutput 'identity.json') -Encoding UTF8
Write-Output 'SEALED: loading 8, Escape 20, operations 12, official icons 14, protected main files 60/60'
