param(
    [string]$Runtime,
    [string]$Label = 'current',
    [string[]]$Channels = @('guanfu', '4399', 'qqgame', 'baidu', '360'),
    [switch]$IncludeTopLevel
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$output = Join-Path $repo 'release-output\background-validation'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$hostDll = Join-Path $repo 'src-csharp\Jinnangdai.WebViewSmoke\bin\x64\Release\net8.0-windows10.0.19041.0\Jinnangdai.WebViewSmoke.dll'
if (-not (Test-Path -LiteralPath $hostDll -PathType Leaf)) { throw 'Build the Release x64 WebViewSmoke host first.' }
if ($Label -notmatch '^[a-z0-9-]+$') { throw 'Invalid evidence label.' }
$results = [Collections.Generic.List[object]]::new()
foreach ($channel in $Channels) {
    if ($channel -notin @('guanfu', '4399', 'qqgame', 'baidu', '360')) { throw "Unsupported channel: $channel" }
    $kinds = @('component', 'media')
    foreach ($kind in $kinds) {
        $cases = @('nested')
        if ($IncludeTopLevel) { $cases += 'top' }
        foreach ($case in $cases) {
            $log = Join-Path $output "channel-$channel-$kind-$case-$Label.log"
            $arguments = @($hostDll, $repo, "--channel=$channel")
            if ($case -eq 'nested') { $arguments += '--nested' }
            if ($kind -eq 'component') { $arguments += '--component-lifecycle' }
            else { $arguments += '--background-media' }
            if ($Runtime) { $arguments += "--runtime=$([IO.Path]::GetFullPath($Runtime))" }
            $watch = [Diagnostics.Stopwatch]::StartNew()
            & dotnet @arguments *> $log
            $code = $LASTEXITCODE
            $lines = Get-Content -LiteralPath $log
            $prefix = if ($kind -eq 'component') { 'COMPONENT_RESULT ' } else { 'BACKGROUND_RESULT ' }
            $line = $lines | Where-Object { $_.StartsWith($prefix) } | Select-Object -Last 1
            $ok = $false
            $detail = $null
            if ($line) { $detail = $line.Substring($prefix.Length) | ConvertFrom-Json; $ok = $detail.ok -eq $true }
            $runtimeLine = $lines | Where-Object { $_.StartsWith('BACKGROUND_RUNTIME ') } | Select-Object -Last 1
            $actualRuntime = if ($kind -eq 'component' -and $detail) { $detail.runtime }
                elseif ($runtimeLine) { $runtimeLine.Substring('BACKGROUND_RUNTIME '.Length) } else { $null }
            $result = [ordered]@{ channel=$channel; kind=$kind; context=$case; runtime=$actualRuntime;
                exitCode=$code; passed=($code -eq 0 -and $ok); elapsedMs=$watch.ElapsedMilliseconds;
                log=$log; result=$detail }
            $results.Add($result)
            $results | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $output "all-channels-$Label.json") -Encoding utf8
            Write-Output "$channel $kind $case $Label passed=$($result.passed) elapsedMs=$($result.elapsedMs)"
            if (-not $result.passed) { Get-Content -LiteralPath $log -Tail 12; throw "Hidden channel regression failed: $channel $kind $case" }
        }
    }
}
Write-Output "All $($results.Count) hidden channel cases passed. No desktop window or production account was used."
