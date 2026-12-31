param(
    [string]$NativeName = 'ui-operation-return-final',
    [string]$TrxName = 'ui-rework-full-return.trx'
)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $taskRoot
if ($NativeName -notmatch '^[a-zA-Z0-9_-]+$' -or $TrxName -notmatch '^[a-zA-Z0-9_.-]+$') { throw 'Invalid evidence name' }
$taskOutput = Join-Path $taskRoot 'docs/experience-ui-settings/evidence/rework'
New-Item -ItemType Directory -Force -Path $taskOutput | Out-Null
$taskNative = Join-Path $taskRoot ('artifacts/' + $NativeName + '/report')
$taskResult = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $taskNative 'result.txt')
if ($taskResult -notmatch 'UI_OPERATIONS_PASSED' -or $taskResult -match 'FAILED') { throw 'Native evidence is not passing' }
# PS 5.1 emits a top-level JSON array as one pipeline object; do not wrap
# that pipeline in @(), which would create a nested array with count one.
$taskEvents = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $taskNative 'operation-events.json') | ConvertFrom-Json
$taskPairs = @($taskEvents | Where-Object { $_.events })
if ($taskPairs.Count -ne 12) { throw 'Expected twelve operation pairs' }
foreach ($pair in $taskPairs) {
    if ($pair.events.Count -ne 2 -or $pair.events[0].Result -ne 'accepted' -or
        $pair.events[1].Result -ne $pair.expected -or $pair.events[0].OperationId -ne $pair.events[1].OperationId) { throw 'Invalid operation pair' }
}
$taskEscape = @($taskEvents | Where-Object action -eq 'select.escape')
if (@($taskEscape | Where-Object { $_.motion -eq $true }).Count -ne 5 -or
    @($taskEscape | Where-Object { $_.motion -eq $false }).Count -ne 5) { throw 'Missing Escape cycles' }
$taskTrx = Join-Path $taskRoot ('artifacts/ui-rework-events/tests/' + $TrxName)
[xml]$taskTests = Get-Content -Raw -Encoding UTF8 -LiteralPath $taskTrx
if ([int]$taskTests.TestRun.ResultSummary.Counters.failed -ne 0) { throw 'Regression evidence is not passing' }
$taskBaseline = Get-Content -Raw -Encoding UTF8 -LiteralPath 'docs/experience-foundation-plan/MAIN-WORKSPACE-BASELINE.json' | ConvertFrom-Json
$taskMainDifferences = @(foreach ($file in $taskBaseline.files) {
    $target = Join-Path $taskBaseline.workspace $file.path
    if (-not (Test-Path -LiteralPath $target) -or (Get-Item -LiteralPath $target).Length -ne $file.bytes -or
        (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $file.sha256) { $file.path }
})
$taskMainHead = & git -C $taskBaseline.workspace rev-parse HEAD
if ($taskMainDifferences.Count -or $taskMainHead -ne $taskBaseline.head) { throw 'Main workspace baseline changed' }
$taskLock = Get-Content -Raw -Encoding UTF8 -LiteralPath 'csharp-components.lock.json' | ConvertFrom-Json
$taskPayload = @(foreach ($component in $taskLock.components) {
    $file = Get-Item -LiteralPath $component.file
    $hash = (Get-FileHash -LiteralPath $component.file -Algorithm SHA256).Hash
    if ($file.Length -ne $component.bytes -or $hash -ne $component.sha256) { throw ('Payload mismatch: ' + $component.file) }
    [ordered]@{path=$component.file;bytes=$file.Length;sha256=$hash;matchesLock=$true}
})
$taskSources = @(foreach ($relative in ((& git ls-files --cached --others --exclude-standard) | Sort-Object -Unique)) {
    if ($relative -notmatch '^(src-csharp/|src-ui/(src/|dev/)|scripts/)' -and
        $relative -notmatch '\.(props|csproj)$|(^|/)(package(-lock)?|csharp-components.lock)\.json$|src-ui/vite.config.ts') { continue }
    $file = Get-Item -LiteralPath $relative
    [ordered]@{path=$relative;bytes=$file.Length;sha256=(Get-FileHash -LiteralPath $relative -Algorithm SHA256).Hash}
})
foreach ($name in @('result.txt','operation-events.json','settings-events.png')) {
    Copy-Item -LiteralPath (Join-Path $taskNative $name) -Destination (Join-Path $taskOutput $name) -Force
}
$taskBinaries = @(foreach ($configuration in @('Debug','Release')) {
    $relative = 'src-csharp/Jinnangdai.Shell/bin/x64/' + $configuration + '/net8.0-windows10.0.19041.0/Jinnangdai.Client.dll'
    if (Test-Path -LiteralPath $relative) {
        [ordered]@{path=$relative;bytes=(Get-Item -LiteralPath $relative).Length;sha256=(Get-FileHash -LiteralPath $relative -Algorithm SHA256).Hash}
    }
})
$taskBuilds = @(foreach ($name in @('shell-debug-return-utf8.log','shell-release-return-utf8.log')) {
    $path = 'artifacts/ui-rework-events/' + $name
    $content = Get-Content -Raw -Encoding UTF8 -LiteralPath $path
    if ($content -notmatch '\u5df2\u6210\u529f\u751f\u6210' -or $content -notmatch '0 \u4e2a\u8b66\u544a' -or $content -notmatch '0 \u4e2a\u9519\u8bef') { throw ('Build not clean: ' + $path) }
    [ordered]@{path=$path;sha256=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash;warnings=0;errors=0}
})
[ordered]@{
    capturedAtUtc=[DateTimeOffset]::UtcNow.ToString('o');baseHead=(& git rev-parse HEAD);workingTreeCandidate=$true;
    sources=$taskSources;payload=$taskPayload;binaries=$taskBinaries;builds=$taskBuilds;
    tests=[ordered]@{path=$taskTrx;sha256=(Get-FileHash -LiteralPath $taskTrx -Algorithm SHA256).Hash;counters=$taskTests.TestRun.ResultSummary.Counters.OuterXml;
        skipped=@($taskTests.TestRun.Results.UnitTestResult | Where-Object outcome -eq 'NotExecuted' | ForEach-Object testName)};
    native=[ordered]@{path=$taskNative;pairedOperations=$taskPairs.Count;escapeCycles=$taskEscape.Count;physicalInput=$false;multiDpi=$false};
    mainWorkspace=[ordered]@{head=$taskMainHead;checkedFiles=$taskBaseline.files.Count;differences=$taskMainDifferences};
    limitations='Callback/returned-Promise and settings persistence lifecycle checks, not real-game business outcomes, physical input, multi-DPI, accounts, acceleration, Release performance/cache or final acceptance'
} | ConvertTo-Json -Depth 9 | Set-Content -Encoding UTF8 -LiteralPath (Join-Path $taskOutput 'identity.json')
Write-Output ('Captured ' + $taskPairs.Count + ' operation pairs, ' + $taskEscape.Count + ' Escape cycles, main baseline ' + $taskBaseline.files.Count + '/' + $taskBaseline.files.Count)
