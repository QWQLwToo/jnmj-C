using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Threading;

namespace Jinnangdai.Core.Caching;

public sealed record SharedAssetResponse(Stream Content, string ContentType);

public class SharedAssetCache
{
    private static readonly Regex AssetHosts = new(@"((^|\.)(sanguosha\.com|yokaverse\.com|4399ytzg2\.com|4399iw\d*\.com|iwan4399\.com))$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AssetExt = new(@"\.(?:css|json|png|jpe?g|webp|gif|svg|atlas|sgs|bin|wasm|mp3|ogg|wav|m4a|ttf|otf|woff2?|fnt|ani|sk|skel|plist|txt|lh|ls|lmat|lm|lani|lav|ltc|lsani|ktx|pvr|astc|mp4)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly string _cacheDir;
    private readonly HttpClient _client;
    private readonly SemaphoreSlim _downloadGate = new(4, 4);

    public SharedAssetCache(string? cacheDir = null, HttpClient? client = null)
    {
        if (string.IsNullOrEmpty(cacheDir))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _cacheDir = Path.Combine(appData, "jinnangdai-micro", "shared-assets");
        }
        else
        {
            _cacheDir = cacheDir;
        }

        _client = client ?? new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(10)
        }) { Timeout = TimeSpan.FromSeconds(20) };
        try { Directory.CreateDirectory(_cacheDir); }
        catch { /* A cache failure must not prevent the WebView from starting. */ }
    }

    public static bool IsSharedAsset(Uri uri)
    {
        if (!AssetHosts.IsMatch(uri.Host)) return false;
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

    public async Task<Stream?> GetOrCreateStreamAsync(Uri uri)
    {
        return (await GetOrCreateAssetAsync(uri))?.Content;
    }

    public async Task<SharedAssetResponse?> GetOrCreateAssetAsync(Uri uri, string? referrer = null)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        return await GetOrCreateAssetAsync(uri, referrer, 0, deadline.Token);
    }

    private async Task<SharedAssetResponse?> GetOrCreateAssetAsync(Uri uri, string? referrer, int redirectCount, CancellationToken cancellationToken)
    {
        if (!IsSharedAsset(uri) || !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return null;
        if (redirectCount > 5) return null;
        string filePath = GetCachePath(uri);
        if (File.Exists(filePath))
        {
            try
            {
                string contentType = ReadContentType(filePath + ".mime") ?? GuessContentType(uri);
                return new SharedAssetResponse(File.OpenRead(filePath), contentType);
            }
            catch { /* fallback to fetch */ }
        }

        await _downloadGate.WaitAsync(cancellationToken);
        bool gateHeld = true;
        try
        {
            if (File.Exists(filePath))
            {
                try
                {
                    string contentType = ReadContentType(filePath + ".mime") ?? GuessContentType(uri);
                    return new SharedAssetResponse(File.OpenRead(filePath), contentType);
                }
                catch { }
            }
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (Uri.TryCreate(referrer, UriKind.Absolute, out var referrerUri) &&
                (referrerUri.Scheme == Uri.UriSchemeHttps || referrerUri.Scheme == Uri.UriSchemeHttp))
            {
                request.Headers.Referrer = referrerUri;
            }
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                if (response.Headers.Location == null) return null;
                var redirect = new Uri(uri, response.Headers.Location);
                if (!IsSharedAsset(redirect) || !redirect.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return null;
                _downloadGate.Release();
                gateHeld = false;
                return await GetOrCreateAssetAsync(redirect, referrer, redirectCount + 1, cancellationToken);
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > 8 * 1024 * 1024) return null;
            string mediaType = response.Content.Headers.ContentType?.ToString() ?? GuessContentType(uri);
            using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            var buffer = new MemoryStream();
            byte[] chunk = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(chunk, 0, chunk.Length, cancellationToken)) > 0)
            {
                if (buffer.Length + read > 8 * 1024 * 1024) { buffer.Dispose(); return null; }
                await buffer.WriteAsync(chunk, 0, read);
            }
            if (buffer.Length == 0) { buffer.Dispose(); return null; }
            string tmp = $"{filePath}.{Guid.NewGuid():N}.tmp";
            try
            {
                buffer.Position = 0;
                await using (var destination = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan))
                    await buffer.CopyToAsync(destination, cancellationToken);
                File.Move(tmp, filePath, true);
                await File.WriteAllTextAsync(filePath + ".mime", mediaType, Encoding.ASCII, cancellationToken);
                var cachedContent = File.OpenRead(filePath);
                buffer.Dispose();
                return new SharedAssetResponse(cachedContent, mediaType);
            }
            catch
            {
                buffer.Position = 0;
                return new SharedAssetResponse(buffer, mediaType);
            }
            finally { try { File.Delete(tmp); } catch { } }
        }
        catch
        {
            return null;
        }
        finally { if (gateHeld) _downloadGate.Release(); }
    }

    private static string? ReadContentType(string path)
    {
        try
        {
            string value = File.ReadAllText(path, Encoding.ASCII).Trim();
            return value.Length > 0 && !value.Contains('\r') && !value.Contains('\n') ? value : null;
        }
        catch { return null; }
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
