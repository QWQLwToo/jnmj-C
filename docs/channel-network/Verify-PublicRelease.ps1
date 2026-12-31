# Read-only network evidence: never saves or executes the downloaded installer.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$networkHandler = New-Object System.Net.Http.HttpClientHandler
$networkHandler.UseProxy = $false
$networkHandler.UseCookies = $false
$networkHandler.AllowAutoRedirect = $false
$networkClient = New-Object System.Net.Http.HttpClient($networkHandler)
$networkClient.Timeout = [TimeSpan]::FromSeconds(60)
$networkClient.DefaultRequestHeaders.UserAgent.ParseAdd('Jinnangdai-Readonly-Verification/1.0')
$assetResponse = $null
$assetStream = $null
$assetHasher = $null
try {
    $metadataUrl = 'https://api.github.com/repos/Clarrycy/jinnangmiaoji/releases/tags/v1.0.4'
    $metadata = $networkClient.GetStringAsync($metadataUrl).GetAwaiter().GetResult() | ConvertFrom-Json
    $asset = @($metadata.assets | Where-Object name -eq 'Jinnangdai_Setup_v1.0.4.exe')
    if ($asset.Count -ne 1 -or $asset[0].digest -notmatch '^sha256:[a-fA-F0-9]{64}$') {
        throw 'Official metadata did not supply the expected asset SHA-256.'
    }
    $officialUrl = 'https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.4/Jinnangdai_Setup_v1.0.4.exe'
    if ($asset[0].browser_download_url -ne $officialUrl) { throw 'Unexpected official asset URL.' }
    $publicUrl = 'https://gh-proxy.org/' + $officialUrl
    $assetResponse = $networkClient.GetAsync($publicUrl, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()
    $assetResponse.EnsureSuccessStatusCode() | Out-Null
    $assetStream = $assetResponse.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
    $assetHasher = [System.Security.Cryptography.SHA256]::Create()
    $readBuffer = New-Object byte[] 81920
    [long]$receivedBytes = 0
    while (($readCount = $assetStream.Read($readBuffer, 0, $readBuffer.Length)) -gt 0) {
        $receivedBytes += $readCount
        if ($receivedBytes -gt 1073741824) { throw 'Verification asset exceeded 1 GiB limit.' }
        $assetHasher.TransformBlock($readBuffer, 0, $readCount, $null, 0) | Out-Null
    }
    $assetHasher.TransformFinalBlock([byte[]]@(), 0, 0) | Out-Null
    $actualSha256 = [BitConverter]::ToString($assetHasher.Hash).Replace('-', '').ToLowerInvariant()
    $officialSha256 = $asset[0].digest.Substring(7).ToLowerInvariant()
    $matched = $receivedBytes -eq $asset[0].size -and $actualSha256 -eq $officialSha256
    [pscustomobject]@{
        checkedAt = [DateTimeOffset]::Now.ToString('o')
        metadataUrl = $metadataUrl
        officialUrl = $officialUrl
        gatewayHost = $assetResponse.RequestMessage.RequestUri.Host
        httpStatus = [int]$assetResponse.StatusCode
        bytes = $receivedBytes
        expectedBytes = $asset[0].size
        sha256 = $actualSha256
        officialSha256 = $officialSha256
        matched = $matched
        savedOrExecutedInstaller = $false
        scope = 'Standalone public GET only; not product update, speed, signature, fallback or recovery acceptance.'
    } | ConvertTo-Json
    if (-not $matched) { throw 'Downloaded public bytes did not match official metadata.' }
}
finally {
    if ($assetHasher) { $assetHasher.Dispose() }
    if ($assetStream) { $assetStream.Dispose() }
    if ($assetResponse) { $assetResponse.Dispose() }
    $networkClient.Dispose()
}
