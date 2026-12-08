param([switch]$Once)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$artifact = Join-Path $repo 'artifacts\v104'
$metadata = Get-Content -LiteralPath (Join-Path $artifact 'bridge-soak-process.json') -Raw | ConvertFrom-Json
$report = Join-Path $repo 'winui-docs\VALIDATION_v1.0.4.md'
do {
    $lines = @(Get-Content -LiteralPath (Join-Path $artifact 'bridge-soak-8h.log'))
    $sample = $null
    for ($i = $lines.Count - 1; $i -ge 0; $i--) {
        if ($lines[$i] -match '^BRIDGE_SOAK_(SAMPLE|PASSED) (.+)$') {
            try { $sample = $Matches[2] | ConvertFrom-Json; break } catch { }
        }
    }
    $process = Get-Process -Id $metadata.pid -ErrorAction SilentlyContinue
    $startedUtc = if ($metadata.startedUtc -is [DateTime]) { $metadata.startedUtc.ToUniversalTime() } else { [DateTimeOffset]::Parse($metadata.startedUtc).UtcDateTime }
    $running = $null -ne $process -and [Math]::Abs(($process.StartTime.ToUniversalTime() - $startedUtc).TotalSeconds) -lt 5
    $passed = $lines.Where({ $_ -like 'BRIDGE_SOAK_PASSED *' }).Count -gt 0 -and $sample.elapsedSeconds -ge $metadata.durationSeconds
    $state = if ($passed) { 'Passed' } elseif ($running) { 'Running' } else { 'Incomplete' }
    $callbacks = if ($null -ne $sample.state) { $sample.state } else { $sample.result }
    [pscustomobject]@{State=$state;ObservedUtc=[DateTimeOffset]::UtcNow.ToString('o');DurationSeconds=$metadata.durationSeconds;Pid=$metadata.pid;Sample=$sample;Callbacks=$callbacks} |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $artifact 'bridge-soak-status.json') -Encoding utf8
    $label = switch ($state) { 'Passed' { '通过：已完成 8 小时' } 'Running' { '进行中：尚未完成 8 小时' } default { '未完成：进程已结束，但没有完整通过结果' } }
    $elapsed = if ($sample) { [TimeSpan]::FromSeconds($sample.elapsedSeconds).ToString('hh\:mm\:ss') } else { '等待首次采样' }
    $text = "状态：**$label**。采样持续时间：$elapsed；已完成请求：$($sample.completed)；积压：$($sample.outstanding)；宿主错误：$($sample.failures)。"
    if ($callbacks) { $text += "`n`n回调计数：成功 $($callbacks.load)、超时 $($callbacks.timeout)、主动取消 $($callbacks.abort)、错误 $($callbacks.error)。" }
    if ($sample.privateBytes) { $text += " 宿主私有内存：$([Math]::Round($sample.privateBytes / 1MB, 2)) MiB。" }
    if (Test-Path -LiteralPath $report) {
        $content = [IO.File]::ReadAllText($report)
        $replacement = "<!-- BRIDGE_SOAK_START -->`n$text`n<!-- BRIDGE_SOAK_END -->"
        $updated = [Text.RegularExpressions.Regex]::Replace($content, '(?s)<!-- BRIDGE_SOAK_START -->.*?<!-- BRIDGE_SOAK_END -->', [Text.RegularExpressions.MatchEvaluator]{ param($match) $replacement })
        if ($updated -ne $content) {
            [IO.File]::WriteAllText($report + '.tmp', $updated, [Text.UTF8Encoding]::new($false))
            Move-Item -LiteralPath ($report + '.tmp') -Destination $report -Force
        }
    }
    Write-Output "$state elapsed=$elapsed completed=$($sample.completed) outstanding=$($sample.outstanding) failures=$($sample.failures)"
    if ($Once -or $state -ne 'Running') { break }
    Start-Sleep -Seconds 30
} while ($true)
