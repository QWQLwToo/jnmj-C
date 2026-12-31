using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Threading;
using System.Text.Json;
using System.Net;

namespace Jinnangdai.Core.Caching;

public sealed record SharedAssetResponse(Stream Content, string ContentType, string? AccessControlAllowOrigin = null);

public class SharedAssetCache
{
    private static readonly Regex AssetHosts = new(@"((^|\.)(sanguosha\.com|yokaverse\.com|4399ytzg2\.com|4399iw\d*\.com|iwan4399\.com))$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AssetExt = new(@"\.(?:css|json|png|jpe?g|webp|gif|svg|atlas|sgs|bin|wasm|mp3|ogg|wav|m4a|ttf|otf|woff2?|fnt|ani|sk|skel|plist|txt|lh|ls|lmat|lm|lani|lav|ltc|lsani|ktx|pvr|astc|mp4)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly string _cacheDir;
    private readonly HttpClient _client;
    private readonly SemaphoreSlim _downloadGate = new(4, 4);
    private readonly ConcurrentDictionary<string, Lazy<Task<bool>>> _inflight = new();
    private readonly ConcurrentDictionary<string, string> _verified = new();
    private readonly ConcurrentDictionary<string, byte> _observing = new();
    private readonly long _maximumDiskBytes;
    private readonly bool _enableBackgroundPruning;
    private readonly SemaphoreSlim _pruneGate = new(1, 1);
    private readonly object _commitGate = new();
    private long _nextPrune;
    private sealed record AssetMetadata(long Bytes, string Sha256, DateTimeOffset Expires, string ContentType, string? AccessControlAllowOrigin = null);

    public SharedAssetCache(string? cacheDir = null, HttpClient? client = null, long maximumDiskBytes = 512L * 1024 * 1024)
        : this(cacheDir, client, maximumDiskBytes, enableBackgroundPruning: true)
    {
    }

    private SharedAssetCache(string? cacheDir, HttpClient? client, long maximumDiskBytes, bool enableBackgroundPruning)
    {
        _maximumDiskBytes = Math.Max(0, maximumDiskBytes);
        _enableBackgroundPruning = enableBackgroundPruning;
        if (string.IsNullOrEmpty(cacheDir))
        {
            string dataRoot = Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot;
            string temporaryRoot = Path.Combine(dataRoot, ".tmp");
            string legacy = Path.Combine(dataRoot, "shared-assets");
            _cacheDir = Path.Combine(temporaryRoot, "shared-assets");
            if (Directory.Exists(legacy) && !Directory.Exists(_cacheDir))
            {
                try
                {
                    Directory.CreateDirectory(temporaryRoot);
                    Directory.Move(legacy, _cacheDir);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (!Directory.Exists(_cacheDir) && Directory.Exists(legacy)) _cacheDir = legacy;
                }
            }
        }
        else
        {
            _cacheDir = cacheDir;
        }

        _client = client ?? new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(10)
        }) { Timeout = TimeSpan.FromSeconds(20) };
        try { Directory.CreateDirectory(_cacheDir); }
        catch { /* A cache failure must not prevent the WebView from starting. */ }
        QueuePrune();
    }

    public static bool IsSharedAsset(Uri uri)
    {
        if (uri.Scheme != Uri.UriSchemeHttps) return false;
        if (!AssetHosts.IsMatch(uri.Host) || uri.UserInfo.Length != 0) return false;
        if (Regex.IsMatch(uri.AbsolutePath, @"(?:^|/)(?:pay|payment|recharge|order|checkout|billing|purchase|trade)(?:[./_-]|$)", RegexOptions.IgnoreCase))
            return false;
        // These names may describe changing game flows, levels or feature switches.
        // Their HTTP caching and validation belong to the browser.
        if (Regex.IsMatch(uri.AbsolutePath, @"\.(?:json|txt|mp3|ogg|wav|m4a|mp4)$|(?:^|/)(?:config|manifest|version|levels?|pve)(?:[./_-]|$)", RegexOptions.IgnoreCase)) return false;
        if (Regex.IsMatch(uri.Query, @"(?:^\?|&)(?:token|access_token|accessToken|authorization|session|sessionId|cookie|password|userId|account|uid|orderId|ticket|sign|signature|nonce|code|auth|key)=", RegexOptions.IgnoreCase)) return false;
        if (uri.AbsolutePath.EndsWith(".php", StringComparison.OrdinalIgnoreCase) ||
            uri.AbsolutePath.Contains("/login/", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Contains("api", StringComparison.OrdinalIgnoreCase))
            return false;

        return AssetExt.IsMatch(uri.AbsolutePath);
    }

    public string GetCachePath(Uri uri)
    {
        using var sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(uri.AbsoluteUri));
        string hex = Convert.ToHexString(hash).ToLowerInvariant();
        string ext = Path.GetExtension(uri.AbsolutePath);
        return Path.Combine(_cacheDir, $"{hex}{ext}");
    }

    // This path never downloads. A cache miss must not delay Chromium's own request.
    public Task<SharedAssetResponse?> OpenCachedAsync(Uri uri, CancellationToken token = default)
    {
        if (!IsSharedAsset(uri) || uri.Scheme != "https" || !File.Exists(GetCachePath(uri))) return Task.FromResult<SharedAssetResponse?>(null);
        return Task.Run<SharedAssetResponse?>(() =>
        {
            token.ThrowIfCancellationRequested();
            string path = GetCachePath(uri);
            if (!TryReadValid(path, out var meta)) return null;
            try { return new(File.OpenRead(path), meta!.ContentType, meta.AccessControlAllowOrigin); }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }, token);
    }

    public async Task<bool> ObserveResponseAsync(Uri uri, int status, IReadOnlyDictionary<string, string> headers,
        Func<Task<Stream?>> readContent, CancellationToken token = default)
    {
        string Header(string key) => headers.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value ?? "";
        if (!IsSharedAsset(uri) || uri.Scheme != "https" || status != 200 || Header("Set-Cookie").Length > 0 ||
            Header("Vary").Length > 0 || Header("Content-Encoding").Length > 0 ||
            !System.Net.Http.Headers.CacheControlHeaderValue.TryParse(Header("Cache-Control"), out var policy) ||
            !policy.Public || policy.Private || policy.NoStore || policy.NoCache || policy.MaxAge is not { } maxAge || maxAge <= TimeSpan.Zero) return false;
        string type = Header("Content-Type");
        if (type.Length == 0 || Regex.IsMatch(type, "html|json|text/plain|[\\r\\n]", RegexOptions.IgnoreCase)) return false;
        if (long.TryParse(Header("Content-Length"), out long length) && (length <= 0 || length > 8 * 1024 * 1024)) return false;
        string path = GetCachePath(uri);
        if (!_observing.TryAdd(path, 0)) return false;
        bool held = false;
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".observe";
        try
        {
            if (!await _downloadGate.WaitAsync(0, token)) return false;
            held = true;
            if (await Task.Run(() => TryReadValid(path, out _), token)) return true;
            using var input = await readContent().ConfigureAwait(false);
            if (input == null) return false;
            Directory.CreateDirectory(_cacheDir);
            long total = 0;
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            {
                byte[] buffer = new byte[65536];
                int read;
                while ((read = await input.ReadAsync(buffer, token)) > 0)
                {
                    total += read;
                    if (total > 8 * 1024 * 1024) return false;
                    await output.WriteAsync(buffer.AsMemory(0, read), token);
                }
            }
            if (total == 0 || length > 0 && total != length) return false;
            double age = double.TryParse(Header("Age"), out var seconds) ? Math.Max(0, seconds) : 0;
            if (DateTimeOffset.TryParse(Header("Date"), out var responseDate)) age = Math.Max(age, (DateTimeOffset.UtcNow - responseDate).TotalSeconds);
            var lifetime = TimeSpan.FromSeconds(Math.Min(maxAge.TotalSeconds, 86400) - age);
            if (lifetime <= TimeSpan.Zero) return false;
            string hash = await Task.Run(() => { using var stream = File.OpenRead(temporary); return Convert.ToHexString(SHA256.HashData(stream)); }, token);
            var metadata = new AssetMetadata(total, hash, DateTimeOffset.UtcNow + lifetime, type,
                Header("Access-Control-Allow-Origin") is { Length: > 0 } cors ? cors : null);
            await File.WriteAllTextAsync(temporary + ".meta", JsonSerializer.Serialize(metadata), token);
            token.ThrowIfCancellationRequested();
            lock (_commitGate)
            {
                File.Move(temporary, path, true);
                File.Move(temporary + ".meta", path + ".meta", true);
            }
            QueuePrune();
            return true;
        }
        catch { return false; }
        finally
        {
            _observing.TryRemove(path, out _);
            if (held) _downloadGate.Release();
            try { File.Delete(temporary); File.Delete(temporary + ".meta"); } catch { }
        }
    }

    public async Task<Stream?> GetOrCreateStreamAsync(Uri uri)
    {
        return (await GetOrCreateAssetAsync(uri))?.Content;
    }

    public async Task<SharedAssetResponse?> GetOrCreateAssetAsync(Uri uri, string? referrer = null, CancellationToken cancellationToken = default)
    {
        if (!IsSharedAsset(uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        if (!Directory.Exists(_cacheDir)) return await DownloadTemporaryAsync(uri, referrer, cancellationToken);
        string path = GetCachePath(uri);
        try
        {
            if (!TryReadValid(path, out _))
            {
                var pending = _inflight.GetOrAdd(path, _ => new Lazy<Task<bool>>(() => DownloadAsync(uri, referrer), LazyThreadSafetyMode.ExecutionAndPublication));
                var task = pending.Value;
                _ = task.ContinueWith(_ => _inflight.TryRemove(new KeyValuePair<string, Lazy<Task<bool>>>(path, pending)), TaskScheduler.Default);
                try
                {
                    if (!await task.WaitAsync(cancellationToken)) return null;
                }
                finally
                {
                    // A queued completion callback may run after the next cache miss.
                    // Remove completed work before returning; canceled waiters still
                    // leave an active download for the callback to clean up.
                    if (task.IsCompleted) _inflight.TryRemove(new KeyValuePair<string, Lazy<Task<bool>>>(path, pending));
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryReadValid(path, out var metadata)) return null;
            return new SharedAssetResponse(File.OpenRead(path), metadata!.ContentType, metadata.AccessControlAllowOrigin);
        }
        catch { return null; }
    }

    private async Task<bool> DownloadAsync(Uri initialUri, string? referrer, CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var token = deadline.Token;
        string path = GetCachePath(initialUri);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool held = false;
        try
        {
            await _downloadGate.WaitAsync(token);
            held = true;
            if (TryReadValid(path, out _)) return true;
            var uri = initialUri;
            for (int redirects = 0; redirects <= 5; redirects++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                if (Uri.TryCreate(referrer, UriKind.Absolute, out var refererUri) && refererUri.Scheme is "https" or "http") request.Headers.Referrer = refererUri;
                using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
                if ((int)response.StatusCode is >= 300 and < 400)
                {
                    if (response.Headers.Location == null) return false;
                    uri = new Uri(uri, response.Headers.Location);
                    if (uri.Scheme != Uri.UriSchemeHttps || !IsSharedAsset(uri)) return false;
                    continue;
                }
                response.EnsureSuccessStatusCode();
                if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentEncoding.Count > 0 || response.Headers.Vary.Count > 0) return false;
                if (response.Headers.Contains("Set-Cookie") || response.Headers.CacheControl?.Private == true ||
                    response.Headers.CacheControl?.NoStore == true || response.Headers.CacheControl?.NoCache == true ||
                    response.Headers.CacheControl?.Public != true || response.Headers.CacheControl.MaxAge is not { } maxAge || maxAge <= TimeSpan.Zero) return false;
                const int maximum = 8 * 1024 * 1024;
                if (response.Content.Headers.ContentLength is > maximum) return false;
                string mediaType = response.Content.Headers.ContentType?.ToString() ?? GuessContentType(uri);
                if (mediaType.Contains("text/html", StringComparison.OrdinalIgnoreCase) || mediaType.Contains("json", StringComparison.OrdinalIgnoreCase) || mediaType.Contains("text/plain", StringComparison.OrdinalIgnoreCase)) return false;
                await using (var source = await response.Content.ReadAsStreamAsync(token))
                await using (var destination = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(81920);
                    try
                    {
                        int read;
                        long length = 0;
                        while ((read = await source.ReadAsync(buffer.AsMemory(), token)) != 0)
                        {
                            length += read;
                            if (length > maximum) return false;
                            await destination.WriteAsync(buffer.AsMemory(0, read), token);
                        }
                        if (length == 0) return false;
                        if (response.Content.Headers.ContentLength is long expected && length != expected) return false;
                    }
                    finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
                }
                long lengthOnDisk = new FileInfo(temporary).Length;
                string hash;
                using (var stream = File.OpenRead(temporary)) hash = Convert.ToHexString(SHA256.HashData(stream));
                var age = response.Headers.Age ?? TimeSpan.Zero;
                var ttl = maxAge - age;
                if (ttl <= TimeSpan.Zero) return false;
                if (ttl > TimeSpan.FromDays(1)) ttl = TimeSpan.FromDays(1);
                string? allowOrigin = response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins) ? origins.SingleOrDefault() : null;
                var metadata = new AssetMetadata(lengthOnDisk, hash, DateTimeOffset.UtcNow + ttl, mediaType, allowOrigin);
                await File.WriteAllTextAsync(temporary + ".meta", JsonSerializer.Serialize(metadata), token);
                lock (_commitGate)
                {
                    File.Move(temporary, path, true);
                    File.Move(temporary + ".meta", path + ".meta", true);
                }
                _verified.TryRemove(path, out _);
                QueuePrune();
                return true;
            }
            return false;
        }
        catch { return false; }
        finally
        {
            if (held) _downloadGate.Release();
            try { File.Delete(temporary); } catch { }
            try { File.Delete(temporary + ".meta"); } catch { }
        }
    }

    private async Task<SharedAssetResponse?> DownloadTemporaryAsync(Uri uri, string? referrer, CancellationToken cancellationToken)
    {
        string folder;
        try { folder = Jinnangdai.Common.Runtime.TemporaryWorkspace.Create("asset-fallback"); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        string path = Path.Combine(folder, Path.GetFileName(GetCachePath(uri)));
        bool handedOff = false;
        try
        {
            Directory.CreateDirectory(folder);
            // The response owns this directory. Background pruning could open its
            // metadata while disposal deletes it, or race publication of the files.
            var temporaryCache = new SharedAssetCache(folder, _client, _maximumDiskBytes, enableBackgroundPruning: false);
            // Unlike shared downloads, this transfer has one owner. Complete its
            // cancellation before deleting the temporary directory.
            if (!await temporaryCache.DownloadAsync(uri, referrer, cancellationToken) ||
                !temporaryCache.TryReadValid(path, out var metadata)) return null;
            var stream = new TemporaryAssetStream(path);
            handedOff = true;
            return new SharedAssetResponse(stream, metadata!.ContentType, metadata.AccessControlAllowOrigin);
        }
        catch { return null; }
        finally
        {
            if (!handedOff) DeleteTemporaryAsset(path);
        }
    }

    private static void DeleteTemporaryAsset(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        try { File.Delete(path + ".meta"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        try { File.Delete(Path.Combine(Path.GetDirectoryName(path)!, ".owner")); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        // Never recursively remove files that this transfer does not own.
        try { Directory.Delete(Path.GetDirectoryName(path)!); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private sealed class TemporaryAssetStream : FileStream
    {
        private readonly string _assetPath;

        public TemporaryAssetStream(string path)
            : base(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.DeleteOnClose)
        {
            _assetPath = path;
        }

        protected override void Dispose(bool disposing)
        {
            try { base.Dispose(disposing); }
            finally { if (disposing) DeleteTemporaryAsset(_assetPath); }
        }

        public override async ValueTask DisposeAsync()
        {
            try { await base.DisposeAsync().ConfigureAwait(false); }
            finally { DeleteTemporaryAsset(_assetPath); }
        }
    }

    private bool TryReadValid(string path, out AssetMetadata? metadata)
    {
        metadata = null;
        try
        {
            var info = new FileInfo(path);
            var manifest = new FileInfo(path + ".meta");
            if (!info.Exists || !manifest.Exists || manifest.Length > 4096) return false;
            metadata = ReadMetadata(manifest.FullName);
            if (metadata == null || metadata.Expires <= DateTimeOffset.UtcNow || metadata.Bytes <= 0 || metadata.Bytes != info.Length ||
                metadata.ContentType.Contains('\r') || metadata.ContentType.Contains('\n') ||
                metadata.AccessControlAllowOrigin?.Contains('\r') == true || metadata.AccessControlAllowOrigin?.Contains('\n') == true) return false;
            string fingerprint = $"{info.Length}:{info.LastWriteTimeUtc.Ticks}:{manifest.LastWriteTimeUtc.Ticks}:{metadata.Sha256}";
            if (!_verified.TryGetValue(path, out var previous) || previous != fingerprint)
            {
                using var stream = File.OpenRead(path);
                if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(metadata.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
                lock (_verified)
                {
                    while (_verified.Count >= 512) _verified.TryRemove(_verified.Keys.First(), out _);
                    _verified[path] = fingerprint;
                }
            }
            return true;
        }
        catch { return false; }
    }

    private static AssetMetadata? ReadMetadata(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return stream.Length <= 4096 ? JsonSerializer.Deserialize<AssetMetadata>(stream) : null;
    }

    private void QueuePrune()
    {
        if (!_enableBackgroundPruning) return;
        long now = Environment.TickCount64;
        long next = Interlocked.Read(ref _nextPrune);
        if (now < next || Interlocked.CompareExchange(ref _nextPrune, now + 60_000, next) != next) return;
        _ = Task.Run(() => PruneAsync());
    }

    internal async Task PruneAsync(CancellationToken token = default)
    {
        if (!await _pruneGate.WaitAsync(0, token)) return;
        try
        {
            if (!Directory.Exists(_cacheDir)) return;
            var entries = new List<(FileInfo Asset, FileInfo Manifest, DateTimeOffset Expires)>();
            foreach (string name in Directory.EnumerateFiles(_cacheDir, "*.meta"))
            {
                token.ThrowIfCancellationRequested();
                var manifest = new FileInfo(name);
                var asset = new FileInfo(name[..^5]);
                try
                {
                    lock (_commitGate)
                    {
                        if (_inflight.ContainsKey(asset.FullName) || _observing.ContainsKey(asset.FullName)) continue;
                        var metadata = ReadMetadata(name);
                        asset.Refresh();
                        if (!asset.Exists || metadata == null || metadata.Expires <= DateTimeOffset.UtcNow || metadata.Bytes != asset.Length)
                        { DeleteEntry(asset, manifest); continue; }
                        entries.Add((asset, manifest, metadata.Expires));
                    }
                }
                catch (IOException) { }
                catch (JsonException) { lock (_commitGate) { if (!_inflight.ContainsKey(asset.FullName) && !_observing.ContainsKey(asset.FullName)) DeleteEntry(asset, manifest); } }
                catch (UnauthorizedAccessException) { }
            }
            long bytes = entries.Sum(e => e.Asset.Length);
            foreach (var entry in entries.OrderBy(e => e.Asset.LastWriteTimeUtc))
            {
                if (bytes <= _maximumDiskBytes) break;
                lock (_commitGate)
                {
                    if (_inflight.ContainsKey(entry.Asset.FullName) || _observing.ContainsKey(entry.Asset.FullName)) continue;
                    var current = new FileInfo(entry.Asset.FullName);
                    // The enumeration may precede a new response commit. Never
                    // prune the replacement using an older size/time snapshot.
                    if (!current.Exists || current.Length != entry.Asset.Length || current.LastWriteTimeUtc != entry.Asset.LastWriteTimeUtc) continue;
                    long length = current.Length;
                    if (DeleteEntry(current, entry.Manifest)) bytes -= length;
                }
            }
            foreach (string name in Directory.EnumerateFiles(_cacheDir))
            {
                token.ThrowIfCancellationRequested();
                var info = new FileInfo(name);
                if (info.LastWriteTimeUtc > DateTime.UtcNow.AddHours(-1) || name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                // Interrupted writes have no metadata; never delete a recent writer.
                if (!File.Exists(name + ".meta")) try { File.Delete(name); } catch (IOException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        finally { _pruneGate.Release(); }
    }

    private bool DeleteEntry(FileInfo asset, FileInfo manifest)
    {
        try
        {
            // An open response keeps its file alive; retry on a later prune.
            asset.Delete(); manifest.Delete(); _verified.TryRemove(asset.FullName, out _); return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static string GuessContentType(Uri uri) => Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() switch
    {
        ".css" => "text/css",
        ".json" => "application/json",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".svg" => "image/svg+xml",
        ".wasm" => "application/wasm",
        ".mp3" => "audio/mpeg",
        ".ogg" => "audio/ogg",
        ".wav" => "audio/wav",
        ".mp4" => "video/mp4",
        ".woff" => "font/woff",
        ".woff2" => "font/woff2",
        ".ttf" => "font/ttf",
        ".otf" => "font/otf",
        _ => "application/octet-stream"
    };
}
