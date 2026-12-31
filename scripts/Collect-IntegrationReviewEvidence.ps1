param(
    [switch]$BuildRelease,
    [string]$TestResults = 'artifacts/integration-review/tests/integrated.trx'
)
$ErrorActionPreference = 'Stop'
$reviewRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $reviewRoot
$reviewOutput = Join-Path $reviewRoot 'docs/experience-integration-review/evidence'
New-Item -ItemType Directory -Path $reviewOutput -Force | Out-Null
function Get-ReviewSourceIdentity {
    @(foreach ($relative in (& git ls-files)) {
        if ($relative -notmatch '^(src-csharp/|src-ui/(src/|dev/)|scripts/)' -and
            $relative -notmatch '\.(props|csproj)$|(^|/)(package(-lock)?|csharp-components.lock)\.json$|src-ui/vite.config.ts') { continue }
        $item = Get-Item -LiteralPath $relative
        [ordered]@{path=$relative; bytes=$item.Length; sha256=(Get-FileHash -LiteralPath $relative -Algorithm SHA256).Hash}
    })
}
$reviewBefore = Get-ReviewSourceIdentity
$reviewLock = Get-Content -Raw -Encoding UTF8 -LiteralPath 'csharp-components.lock.json' | ConvertFrom-Json
$reviewPayload = @(foreach ($component in $reviewLock.components) {
    $item = Get-Item -LiteralPath $component.file
    $hash = (Get-FileHash -LiteralPath $component.file -Algorithm SHA256).Hash
    if ($item.Length -ne $component.bytes -or $hash -ne $component.sha256) { throw ('Payload mismatch: ' + $component.file) }
    [ordered]@{path=$component.file; bytes=$item.Length; sha256=$hash; matchesLock=$true}
})
if ($BuildRelease) {
    foreach ($project in @('Jinnangdai.Shell', 'Jinnangdai.Launcher')) {
        $reviewLog = Join-Path $reviewOutput ($project + '-Release.log')
        & 'F:/VisualStudio/Enterprise/MSBuild/Current/Bin/amd64/MSBuild.exe' ('src-csharp/' + $project + '/' + $project + '.csproj') -restore -t:Rebuild -p:Configuration=Release -p:Platform=x64 -v:minimal -fileLogger ('-fileLoggerParameters:LogFile=' + $reviewLog + ';Verbosity=normal;Encoding=UTF-8')
        if ($LASTEXITCODE -ne 0) { throw ('Release build failed: ' + $project) }
    }
}
$reviewAfter = Get-ReviewSourceIdentity
if (($reviewBefore | ConvertTo-Json -Depth 4 -Compress) -ne ($reviewAfter | ConvertTo-Json -Depth 4 -Compress)) { throw 'Source changed during build' }
foreach ($component in $reviewLock.components) {
    if ((Get-Item -LiteralPath $component.file).Length -ne $component.bytes -or
        (Get-FileHash -LiteralPath $component.file -Algorithm SHA256).Hash -ne $component.sha256) { throw 'Payload changed during build' }
}
$reviewBaseline = Get-Content -Raw -Encoding UTF8 -LiteralPath 'docs/experience-foundation-plan/MAIN-WORKSPACE-BASELINE.json' | ConvertFrom-Json
$reviewMainDifferences = @(foreach ($item in $reviewBaseline.files) {
    $target = Join-Path $reviewBaseline.workspace $item.path
    if (-not (Test-Path -LiteralPath $target) -or (Get-Item -LiteralPath $target).Length -ne $item.bytes -or
        (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $item.sha256) { $item.path }
})
$reviewAncestor = @(foreach ($commit in @('5ed287ba378325e1d190f68ce0b3a9b531e16788','d5692f00227b0a6cce388700188435ffc71183cf','5943c123c92d1f48d932a44e158bff68feb8402b')) {
    & git merge-base --is-ancestor $commit HEAD
    [ordered]@{commit=$commit; merged=($LASTEXITCODE -eq 0)}
})
$reviewBinaries = @(foreach ($project in @('Jinnangdai.Shell','Jinnangdai.Launcher')) {
    $folder = Join-Path $reviewRoot ('src-csharp/' + $project + '/bin/x64/Release/net8.0-windows10.0.19041.0')
    if (Test-Path -LiteralPath $folder) {
        foreach ($file in (Get-ChildItem -LiteralPath $folder -File -Recurse)) {
            [ordered]@{path=$file.FullName.Substring($reviewRoot.Length+1);bytes=$file.Length;sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash}
        }
    }
})
$reviewTrx = Join-Path $reviewRoot $TestResults
$reviewTest = $null
if (Test-Path -LiteralPath $reviewTrx) {
    [xml]$trx = Get-Content -Raw -LiteralPath $reviewTrx -Encoding UTF8
    $reviewTest = [ordered]@{path=$reviewTrx; sha256=(Get-FileHash -LiteralPath $reviewTrx -Algorithm SHA256).Hash;
        counters=$trx.TestRun.ResultSummary.Counters.OuterXml; skipped=@($trx.TestRun.Results.UnitTestResult | Where-Object outcome -eq 'NotExecuted' | ForEach-Object testName)}
}
[ordered]@{capturedAt=(Get-Date).ToString('o');head=(& git rev-parse HEAD);branches=$reviewAncestor;
    sourceBefore=$reviewBefore;sourceAfterUnchanged=$true;payload=$reviewPayload;binaries=$reviewBinaries;tests=$reviewTest;
    mainWorkspace=[ordered]@{head=(& git -C $reviewBaseline.workspace rev-parse HEAD);checkedFiles=$reviewBaseline.files.Count;differences=$reviewMainDifferences};
    classification='Integrated source build and isolated checks only; no installer, publication, real-account, physical-input or multi-DPI certification'} |
    ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $reviewOutput 'identity.json') -Encoding UTF8
Write-Output ('Review identity written: ' + $reviewOutput)
