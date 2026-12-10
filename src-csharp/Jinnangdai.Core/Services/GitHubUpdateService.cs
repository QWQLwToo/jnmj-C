using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Common;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Models;

namespace Jinnangdai.Core.Services;

public class GitHubUpdateResult
{
    public bool HasUpdate { get; set; }
    public string CurrentVersion { get; set; } = ClientVersionInfo.RawVersion;
    public string LatestVersion { get; set; } = ClientVersionInfo.RawVersion;
    public string ReleaseTitle { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string AssetName { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public bool IsInstaller { get; set; }
    public long FileSize { get; set; }
    public bool IsPreRelease { get; set; }
    public string? ErrorMessage { get; set; }
}

public class GitHubUpdateService
{
    public const string DefaultOwner = "Clarrycy";
    public const string DefaultRepo = "jinnangmiaoji";

    private readonly HttpClient _metadataClient;
    private readonly HttpClient _downloadClient;
    private readonly IDirectedTransport _transport;
    private readonly bool _allowDirectRetry;
    private readonly HttpClient? _fallbackClient;
    private readonly HttpClient? _publicMirrorClient;
    private readonly Func<bool> _publicMirrorEnabled;
    private readonly SettingsService? _publicMirrorSettings;

    public GitHubUpdateService(HttpClient? httpClient = null, IDirectedTransport? directedTransport = null,
        Func<bool>? publicGithubMirrorEnabled = null)
    {
        var transport = directedTransport ?? DirectedTransport.Shared;
        _transport = transport;
        _allowDirectRetry = httpClient == null || directedTransport != null;
        _metadataClient = httpClient ?? CreateClient(transport, DirectedRouteMode.DirectOnly);
        _downloadClient = httpClient ?? CreateClient(transport, DirectedRouteMode.PreferApprovedRelay);
        _publicMirrorSettings = httpClient == null && publicGithubMirrorEnabled == null ? SettingsService.Instance : null;
        _publicMirrorEnabled = publicGithubMirrorEnabled ?? (() => _publicMirrorSettings != null &&
            _publicMirrorSettings.Current.PublicGithubReleaseMirrorEnabled &&
            _publicMirrorSettings.Current.PublicGithubReleaseMirrorDisclaimerAccepted);
        SetUserAgent(_metadataClient);
        if (!ReferenceEquals(_metadataClient, _downloadClient)) SetUserAgent(_downloadClient);
        if (_publicMirrorClient != null) SetUserAgent(_publicMirrorClient);
    }

    internal GitHubUpdateService(HttpClient primary, HttpClient fallback) : this(primary)
    {
        _fallbackClient = fallback;
        _allowDirectRetry = true;
    }

    internal GitHubUpdateService(HttpClient primary, HttpClient fallback, HttpClient publicMirror, bool enablePublicMirror,
        Func<bool>? publicMirrorEnabled = null)
        : this(primary, directedTransport: null, publicGithubMirrorEnabled: publicMirrorEnabled ?? (() => enablePublicMirror))
    {
        _fallbackClient = fallback;
        _publicMirrorClient = publicMirror;
        _allowDirectRetry = true;
    }

    public Task<GitHubUpdateResult> CheckForUpdatesAsync(
        string currentVersionStr,
        string owner = DefaultOwner,
        string repo = DefaultRepo,
        CancellationToken cancellationToken = default)
    {
        return CheckForUpdatesAsync(currentVersionStr, ClientUpdateChannel.Stable, owner, repo, cancellationToken);
    }

    public async Task<GitHubUpdateResult> CheckForUpdatesAsync(
        string currentVersionStr,
        ClientUpdateChannel updateChannel,
        string owner = DefaultOwner,
        string repo = DefaultRepo,
        CancellationToken cancellationToken = default)
    {
        var result = new GitHubUpdateResult
        {
            CurrentVersion = currentVersionStr,
            LatestVersion = currentVersionStr
        };
        if (!AppVersion.TryParse(currentVersionStr, out var currentVer))
        {
            result.ErrorMessage = "当前客户端版本号无效，无法比较更新版本";
            return result;
        }
        result.CurrentVersion = result.LatestVersion = currentVer.ToString();
        ReleaseChannel releaseChannel = updateChannel switch
        {
            ClientUpdateChannel.Beta => ReleaseChannel.Beta,
            ClientUpdateChannel.Dev => ReleaseChannel.Dev,
            _ => ReleaseChannel.Stable
        };

        try
        {
            GitHubUpdateResult? best = null;
            AppVersion? bestVersion = null;
            bool missingPackage = false;
            bool hasNextPage;
            int page = 1;
            do
            {
                string url = $"https://api.github.com/repos/{owner}/{repo}/releases?per_page=100&page={page++}";
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Accept.ParseAdd("application/vnd.github+json");
                using var resp = await _metadataClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    result.ErrorMessage = $"GitHub API 响应失败: {resp.StatusCode}";
                    return result;
                }
                string json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    result.ErrorMessage = "GitHub API 返回数据格式不符";
                    return result;
                }
                foreach (var release in doc.RootElement.EnumerateArray())
                {
                    if (release.ValueKind != JsonValueKind.Object || IsTrue(release, "draft")) continue;
                    // 渠道只由标签决定；标题可自由填写，不能覆盖标签或把非法标签解释成稳定版。
                    if (!AppVersion.TryParse(ReadString(release, "tag_name"), out var version) ||
                        !currentVer.CanUpdateTo(version, releaseChannel)) continue;
                    if (!version.IsPreRelease && IsTrue(release, "prerelease")) continue;
                    if (!TrySelectAsset(release, version, out var asset, out bool isInstaller))
                    {
                        missingPackage = true;
                        continue;
                    }
                    if (bestVersion != null && version <= bestVersion) continue;
                    bestVersion = version;
                    best = new GitHubUpdateResult
                    {
                        HasUpdate = true,
                        CurrentVersion = currentVer.ToString(),
                        LatestVersion = version.ToString(),
                        ReleaseTitle = ReadString(release, "name"),
                        ReleaseNotes = ReadString(release, "body"),
                        IsPreRelease = version.IsPreRelease,
                        AssetName = ReadString(asset, "name"),
                        Sha256 = ReadSha256(asset),
                        DownloadUrl = ReadString(asset, "browser_download_url"),
                        FileSize = asset.GetProperty("size").GetInt64(),
                        IsInstaller = isInstaller
                    };
                }
                hasNextPage = resp.Headers.TryGetValues("Link", out var links) &&
                    links.Any(link => link.Contains("rel=\"next\"", StringComparison.OrdinalIgnoreCase));
            } while (hasNextPage);
            if (best != null) return best;
            if (missingPackage) result.ErrorMessage = "发现所选渠道的新版本，但 Release 尚未提供可用的客户端安装包或便携包";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            result.ErrorMessage = "检查更新失败：" + LoginProtocolErrorCode.Classify(ex, false);
        }

        return result;
    }

    private static bool TrySelectAsset(JsonElement release, AppVersion version, out JsonElement chosen, out bool isInstaller)
    {
        chosen = default;
        isInstaller = false;
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return false;
        // 限定本客户端、版本和 x64 发布包，避免把其他 .exe（如运行库）作为客户端更新。
        // 安装器优先；同类附件优先使用英文文件名，兼容历史中文发布包名。
        foreach (string expectedName in new[]
        {
            $"Jinnangdai_Setup_{version}.exe", $"锦囊妙计_Setup_{version}.exe",
            $"Jinnangdai_Portable_{version}.zip", $"锦囊妙计_免安装_{version}.zip"
        })
        {
            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.ValueKind != JsonValueKind.Object ||
                    !ReadString(asset, "name").Equals(expectedName, StringComparison.OrdinalIgnoreCase) ||
                    !asset.TryGetProperty("size", out var sizeProperty) || sizeProperty.ValueKind != JsonValueKind.Number || !sizeProperty.TryGetInt64(out long size) ||
                    size <= 0 || size > 1024L * 1024 * 1024 ||
                    !Uri.TryCreate(ReadString(asset, "browser_download_url"), UriKind.Absolute, out var uri) || !IsDownloadUri(uri)) continue;
                chosen = asset;
                isInstaller = expectedName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                return true;
            }
        }
        return false;
    }

    private static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() ?? "" : "";

    private static string ReadSha256(JsonElement asset)
    {
        string digest = ReadString(asset, "digest");
        return digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) && digest.Length == 71 && digest[7..].All(Uri.IsHexDigit)
            ? digest[7..].ToUpperInvariant() : "";
    }

    private static bool IsTrue(JsonElement element, string name) =>
        element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.True;

    public async Task<string> DownloadAssetAsync(
        string downloadUrl,
        string targetDirectory,
        string? fileName = null,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default,
        IProgress<UpdateDownloadProgress>? transferProgress = null,
        string? expectedSha256 = null,
        long? expectedLength = null)
    {
        string operationId = Guid.NewGuid().ToString("N");
        ChannelRuntimeEvents.DownloadStarted(operationId);
        string result = "failure", errorCode = "download_failed";
        try
        {
            if (expectedSha256 != null && (expectedSha256.Length != 64 || !expectedSha256.All(Uri.IsHexDigit)))
                throw new InvalidDataException("更新摘要格式无效");
            if (expectedLength is <= 0 or > 1024L * 1024 * 1024) throw new InvalidDataException("更新预期大小无效");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromMinutes(5));
            try
            {
                string path = await DownloadAttemptAsync(_downloadClient, downloadUrl, targetDirectory, fileName, progress,
                    deadline.Token, transferProgress, expectedSha256, expectedLength).ConfigureAwait(false);
                result = "success"; errorCode = "";
                return path;
            }
            catch (Exception ex) when (_allowDirectRetry && !deadline.IsCancellationRequested &&
                (ex is HttpRequestException { StatusCode: null } or IOException or OperationCanceledException) && ex is not InvalidDataException)
            {
                if (_publicMirrorEnabled() && expectedSha256 is { Length: 64 } &&
                    Uri.TryCreate(downloadUrl, UriKind.Absolute, out var officialUri) &&
                    PublicGithubReleaseMirror.TryCreate(officialUri, out var mirrorUri))
                {
                    ChannelRuntimeEvents.PublicMirrorAttempt(operationId, completed: false, null);
                    using var mirrorCancellation = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
                    Action<ShellSettings> onSettingsChanged = _ =>
                    {
                        if (!_publicMirrorEnabled())
                        {
                            try { mirrorCancellation.Cancel(); } catch (ObjectDisposedException) { }
                        }
                    };
                    if (_publicMirrorSettings != null) _publicMirrorSettings.SettingsChanged += onSettingsChanged;
                    try
                    {
                        using var mirrorClient = _publicMirrorClient == null ? CreateDirectClient() : null;
                        string mirrorPath = await DownloadAttemptAsync(_publicMirrorClient ?? mirrorClient!, mirrorUri.AbsoluteUri, targetDirectory,
                            fileName, progress, mirrorCancellation.Token, transferProgress, expectedSha256, expectedLength,
                            allowPublicMirror: true, continuePublicMirror: _publicMirrorEnabled).ConfigureAwait(false);
                        ChannelRuntimeEvents.PublicMirrorAttempt(operationId, completed: true, null);
                        result = "success"; errorCode = "";
                        return mirrorPath;
                    }
                    catch (OperationCanceledException) when (deadline.IsCancellationRequested)
                    {
                        ChannelRuntimeEvents.PublicMirrorAttempt(operationId, completed: true,
                            cancellationToken.IsCancellationRequested ? "request_cancelled" : "request_timeout");
                        throw;
                    }
                    catch (OperationCanceledException) when (mirrorCancellation.IsCancellationRequested || !_publicMirrorEnabled())
                    {
                        result = "cancelled"; errorCode = "acceleration_disabled";
                        ChannelRuntimeEvents.PublicMirrorAttempt(operationId, completed: true, errorCode);
                        throw;
                    }
                    catch (InvalidDataException)
                    {
                        ChannelRuntimeEvents.PublicMirrorAttempt(operationId, completed: true, "integrity_failed");
                        throw;
                    }
                    catch (HttpRequestException policyError) when (policyError.StatusCode == System.Net.HttpStatusCode.BadRequest)
                    {
                        ChannelRuntimeEvents.PublicMirrorAttempt(operationId, completed: true, "redirect_not_allowed");
                        throw;
                    }
                    catch (Exception mirrorException) when (mirrorException is not OutOfMemoryException and not StackOverflowException)
                    {
                        ChannelRuntimeEvents.PublicMirrorAttempt(operationId, completed: true,
                            LoginProtocolErrorCode.Classify(mirrorException, false));
                    }
                    finally
                    {
                        if (_publicMirrorSettings != null) _publicMirrorSettings.SettingsChanged -= onSettingsChanged;
                    }
                }

                // GET restarts from the original official URL with an independent
                // partial file. No byte ranges or proxy-provided digest are trusted.
                using var direct = _fallbackClient == null ? CreateDirectClient() : null;
                string path = await DownloadAttemptAsync(_fallbackClient ?? direct!, downloadUrl, targetDirectory, fileName, progress,
                    deadline.Token, transferProgress, expectedSha256, expectedLength).ConfigureAwait(false);
                result = "success"; errorCode = "";
                return path;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            result = "cancelled"; errorCode = "request_cancelled";
            throw;
        }
        catch (OperationCanceledException) when (result == "cancelled") { throw; }
        catch (Exception ex)
        {
            errorCode = ex is InvalidDataException ? "integrity_failed" : LoginProtocolErrorCode.Classify(ex, false);
            throw;
        }
        finally { ChannelRuntimeEvents.DownloadCompleted(operationId, result, errorCode); }
    }

    private HttpClient CreateDirectClient()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            UseProxy = false,
            UseCookies = false,
            AllowAutoRedirect = false,
            ConnectCallback = async (context, token) => await _transport.OpenConnectionAsync(context.DnsEndPoint.Host,
                context.DnsEndPoint.Port, DirectedTrafficPurpose.GitHubUpdate, DirectedRouteMode.DirectOnly, token).ConfigureAwait(false)
        }) { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Jinnangdai-Client/1.0 (Windows NT 10.0; Win64; x64)");
        return client;
    }

    private static HttpClient CreateClient(IDirectedTransport transport, DirectedRouteMode mode) => new(new SocketsHttpHandler
    {
        UseProxy = false,
        UseCookies = false,
        AllowAutoRedirect = false,
        ConnectCallback = async (context, cancellationToken) => await transport.OpenConnectionAsync(
            context.DnsEndPoint.Host,
            context.DnsEndPoint.Port,
            DirectedTrafficPurpose.GitHubUpdate,
            mode,
            cancellationToken).ConfigureAwait(false)
    }) { Timeout = TimeSpan.FromSeconds(30) };

    private static void SetUserAgent(HttpClient client)
    {
        if (!client.DefaultRequestHeaders.UserAgent.Any())
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Jinnangdai-Client/1.0 (Windows NT 10.0; Win64; x64)");
    }

    private static async Task<string> DownloadAttemptAsync(
        HttpClient client, string downloadUrl, string targetDirectory, string? fileName, IProgress<int>? progress,
        CancellationToken cancellationToken, IProgress<UpdateDownloadProgress>? transferProgress,
        string? expectedSha256, long? expectedLength, bool allowPublicMirror = false, Func<bool>? continuePublicMirror = null)
    {
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var target) ||
            !(IsDownloadUri(target) || allowPublicMirror && PublicGithubReleaseMirror.IsGatewayUri(target)))
            throw new InvalidDataException("更新下载地址必须是受支持的 GitHub HTTPS 地址");
        string name = !string.IsNullOrEmpty(fileName) ? fileName : Path.GetFileName(target.AbsolutePath);
        if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidDataException("更新文件名无效");
        string directory = Path.GetFullPath(targetDirectory);
        Directory.CreateDirectory(directory);
        string savePath = Path.Combine(directory, name);
        string temporary = savePath + "." + Guid.NewGuid().ToString("N") + ".partial";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        HttpResponseMessage? response = null;
        try
        {
            for (int hop = 0; ; hop++)
            {
                ThrowIfMirrorDisabled(continuePublicMirror);
                if (hop > 5) throw new HttpRequestException("更新下载重定向次数过多", null, System.Net.HttpStatusCode.BadRequest);
                response = await client.GetAsync(target, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
                if (response.RequestMessage?.RequestUri is { } final &&
                    !(IsDownloadUri(final) || allowPublicMirror && PublicGithubReleaseMirror.IsGatewayUri(final)))
                    throw new HttpRequestException("更新被重定向到不支持的地址", null, System.Net.HttpStatusCode.BadRequest);
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308)) break;
                var location = response.Headers.Location ?? throw new HttpRequestException("更新重定向缺少地址", null, System.Net.HttpStatusCode.BadRequest);
                target = new Uri(target, location);
                if (!(IsDownloadUri(target) || allowPublicMirror && PublicGithubReleaseMirror.IsGatewayUri(target)))
                    throw new HttpRequestException("更新被重定向到不支持的地址", null, System.Net.HttpStatusCode.BadRequest);
                response.Dispose(); response = null;
            }
            response.EnsureSuccessStatusCode();
            long expected = response.Content.Headers.ContentLength ?? -1;
            const long limit = 1024L * 1024 * 1024;
            if (expected == 0 || expected > limit) throw new InvalidDataException("更新文件大小无效");
            if (expectedLength.HasValue && expected >= 0 && expectedLength != expected) throw new InvalidDataException("更新文件大小与官方元数据不一致");
            using var source = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
            long received = 0;
            var clock = Stopwatch.StartNew();
            long lastReport = 0;
            transferProgress?.Report(new(expected > 0 ? 0 : -1, 0, expected > 0 ? expected : null));
            await using (var destination = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory(), deadline.Token).ConfigureAwait(false)) > 0)
                {
                    ThrowIfMirrorDisabled(continuePublicMirror);
                    received += read;
                    if (received > limit) throw new InvalidDataException("更新文件超过大小限制");
                    await destination.WriteAsync(buffer.AsMemory(0, read), deadline.Token).ConfigureAwait(false);
                    if (expected > 0) progress?.Report((int)Math.Min(99, received * 100 / expected));
                    if (clock.ElapsedMilliseconds - lastReport >= 100)
                    {
                        lastReport = clock.ElapsedMilliseconds;
                        transferProgress?.Report(new(expected > 0 ? (int)Math.Min(99, received * 100 / expected) : -1,
                            received, expected > 0 ? expected : null, received / Math.Max(.001, clock.Elapsed.TotalSeconds)));
                    }
                }
                if (received == 0 || (expected >= 0 && expected != received)) throw new InvalidDataException("更新文件下载不完整，请重试");
                if (expectedLength.HasValue && received != expectedLength) throw new InvalidDataException("更新文件大小与官方元数据不一致");
                await destination.FlushAsync(deadline.Token).ConfigureAwait(false);
            }
            if (expectedSha256 != null)
            {
                await using var verification = File.OpenRead(temporary);
                byte[] digest = await SHA256.HashDataAsync(verification, deadline.Token).ConfigureAwait(false);
                if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(expectedSha256)))
                    throw new InvalidDataException("更新文件 SHA-256 与官方元数据不一致");
            }
            deadline.Token.ThrowIfCancellationRequested();
            ThrowIfMirrorDisabled(continuePublicMirror);
            File.Move(temporary, savePath, true);
            progress?.Report(100);
            transferProgress?.Report(new(100, received, expected > 0 ? expected : null, received / Math.Max(.001, clock.Elapsed.TotalSeconds)));
            return savePath;
        }
        finally { response?.Dispose(); try { File.Delete(temporary); } catch { } }
    }

    private static void ThrowIfMirrorDisabled(Func<bool>? enabled)
    {
        if (enabled != null && !enabled()) throw new OperationCanceledException("公共备用下载已关闭。");
    }

    internal static bool IsDownloadUri(Uri uri)
    {
        if (uri.Scheme != Uri.UriSchemeHttps || uri.Port != 443 || !string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (uri.Host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Equals("github-releases.githubusercontent.com", StringComparison.OrdinalIgnoreCase)) return true;
        if (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)) return false;
        string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 6 && segments[2].Equals("releases", StringComparison.OrdinalIgnoreCase) &&
            segments[3].Equals("download", StringComparison.OrdinalIgnoreCase);
    }

    public static void LaunchInstallerAndExit(string installerPath, bool silent = true)
    {
        if (!File.Exists(installerPath))
        {
            throw new FileNotFoundException("更新安装程序未找到", installerPath);
        }

        string args = silent ? "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART" : "";
        var psi = new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = args,
            UseShellExecute = true
        };

        if (Process.Start(psi) == null) throw new InvalidOperationException("更新安装程序未能启动，请重试");
        _ = Jinnangdai.Common.Runtime.ClientShutdown.RequestAsync();
    }
}
