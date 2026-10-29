using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;

namespace Jinnangdai.Core.Services;

public sealed class BuiltInPluginUpdateService
{
    private static readonly Uri RuntimeMetadataUri = new("https://sh-sgs.net/script/jinnangdai.version.json");
    private static readonly Uri DaxiaochaoMetadataUri = new("https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js");
    private readonly HttpClient _client;
    private readonly RuntimePayloadStore _runtimeStore;
    private readonly BuiltInPluginPayloadStore _pluginStore;
    private readonly SemaphoreSlim _checkGate = new(1, 1);
    private readonly object _stateLock = new();
    private sealed record ComponentState(string Phase = "idle", string? Version = null, string? Error = null);
    private readonly Dictionary<string, ComponentState> _components = new()
    { ["jinnangdai"] = new(), ["daxiaochao"] = new() };
    private readonly Dictionary<string, Dictionary<string, string>> _documents = new(StringComparer.Ordinal);

    public event Action? StateChanged;
    public string Status
    {
        get { lock (_stateLock) return FormatStatus("jinnangdai", "锦囊袋") + "\n" + FormatStatus("daxiaochao", "小抄"); }
    }

    internal string[] GetRunningVersions(string component)
    {
        lock (_stateLock)
            return _documents.Values.Where(x => x.ContainsKey(component)).Select(x => x[component]).Distinct().ToArray();
    }

    // Tokens belong to a single host-verified tab/document generation, never a download.
    internal void RegisterDocument(string token)
    {
        lock (_stateLock) _documents.TryAdd(token, new(StringComparer.Ordinal));
    }

    internal void ForgetDocument(string token)
    {
        bool changed;
        lock (_stateLock) changed = _documents.Remove(token);
        if (changed) StateChanged?.Invoke();
    }

    internal bool ReportRuntimeVersion(string token, string component, string version)
    {
        bool changed;
        lock (_stateLock)
        {
            if (!_components.ContainsKey(component) || !_documents.TryGetValue(token, out var versions) ||
                !Regex.IsMatch(version, @"^v?\d+(?:\.\d+){1,3}(?:[-+][A-Za-z0-9.-]+)?$", RegexOptions.IgnoreCase)) return false;
            changed = !versions.TryGetValue(component, out var previous) || previous != version;
            versions[component] = version;
        }
        if (changed) StateChanged?.Invoke();
        return true;
    }

    private string FormatStatus(string component, string label)
    {
        var state = _components[component];
        string[] running = _documents.Values.Where(x => x.ContainsKey(component)).Select(x => x[component]).ToArray();
        string actual = running.Length == 0 ? "尚未收到当前页面运行版本" : "正在运行 " + string.Join(" / ", running.Distinct());
        if (state.Phase == "checking") return $"{label}：{actual}；正在检查更新";
        if (state.Phase == "error") return $"{label}：{actual}；检查失败：{state.Error}";
        if (state.Phase == "cancelled") return $"{label}：{actual}；检查已取消，可重试";
        if (state.Version != null)
        {
            int old = running.Count(v => RuntimePayloadStore.IsNewer(state.Version, v));
            if (running.Length > 0 && old == 0) return $"{label}：{actual}，已是最新";
            if (state.Phase == "staged")
                return running.Length == 0
                    ? $"{label}：{state.Version} 已下载待应用，等待下次启动或主动重载游戏"
                    : $"{label}：{actual}；{state.Version} 已下载待应用，{old} 个页面仍运行旧版本，等待主动重载这些页面";
            if (old > 0) return $"{label}：{actual}；发现版本 {state.Version}，旧页面尚未应用";
            return $"{label}：内置/已缓存版本 {state.Version}，已是最新；{actual}";
        }
        return $"{label}：{actual}；尚未检查更新";
    }

    private void SetComponent(string component, string phase, string? version = null, string? error = null)
    {
        lock (_stateLock)
        {
            var previous = _components[component];
            _components[component] = new(phase, version ?? previous.Version, error);
        }
        StateChanged?.Invoke();
    }

    public BuiltInPluginUpdateService()
        : this(CreateClient(), new RuntimePayloadStore(), new BuiltInPluginPayloadStore()) { }

    internal BuiltInPluginUpdateService(HttpClient client, RuntimePayloadStore runtimeStore,
        BuiltInPluginPayloadStore pluginStore)
        : this(client, runtimeStore, pluginStore, RuntimeMetadataUri, DaxiaochaoMetadataUri) { }

    internal BuiltInPluginUpdateService(HttpClient client, RuntimePayloadStore runtimeStore,
        BuiltInPluginPayloadStore pluginStore, Uri runtimeMetadataUri, Uri daxiaochaoMetadataUri)
    {
        _client = client;
        _runtimeStore = runtimeStore;
        _pluginStore = pluginStore;
        RuntimeMetadata = runtimeMetadataUri;
        DaxiaochaoMetadata = daxiaochaoMetadataUri;
    }

    internal Uri RuntimeMetadata { get; }
    internal Uri DaxiaochaoMetadata { get; }

    public void StartIfEnabled()
    {
        if (!SettingsService.Instance.Current.AutoUpdateBuiltInPlugins) return;
        _ = Task.Run(() => CheckAndDownloadAsync(manual: false));
    }

    public async Task CheckAndDownloadAsync(bool manual, CancellationToken cancellationToken = default)
    {
        if (!manual && !SettingsService.Instance.Current.AutoUpdateBuiltInPlugins) return;
        await _checkGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            SetComponent("jinnangdai", "checking");
            SetComponent("daxiaochao", "checking");
            try { await CheckRuntimeAsync(cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) { SetComponent("jinnangdai", "error", error: SafeMessage(ex)); }
            try { await CheckDaxiaochaoAsync(cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) { SetComponent("daxiaochao", "error", error: SafeMessage(ex)); }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetComponent("jinnangdai", "cancelled");
            SetComponent("daxiaochao", "cancelled");
        }
        finally { _checkGate.Release(); }
    }

    private async Task CheckRuntimeAsync(CancellationToken cancellationToken)
    {
        using JsonDocument metadata = JsonDocument.Parse(await FetchAsync(RuntimeMetadata, 256 * 1024, IsRuntimeUrl, cancellationToken).ConfigureAwait(false));
        JsonElement root = metadata.RootElement;
        string version = GetString(root, "version", "runtimeVersion") ?? throw new InvalidDataException("更新清单缺少版本号");
        JsonElement payload = root.TryGetProperty("runtime", out var runtimeElement) && runtimeElement.ValueKind == JsonValueKind.Object
            ? runtimeElement : root;
        string urlText = GetString(payload, "url", "downloadUrl", "downloadURL") ?? throw new InvalidDataException("更新清单缺少下载地址");
        string sha256 = GetString(payload, "sha256", "sha256sum", "hash") ?? throw new InvalidDataException("更新清单缺少 SHA-256");
        long expectedBytes = GetInt64(payload, "bytes", "length", "size") ?? throw new InvalidDataException("更新清单缺少文件长度");
        if (expectedBytes is <= 0 or > 24 * 1024 * 1024 || !Regex.IsMatch(sha256, "^[0-9a-fA-F]{64}$") ||
            !Uri.TryCreate(urlText, UriKind.Absolute, out var payloadUri) || !IsRuntimeUrl(payloadUri))
            throw new InvalidDataException("更新清单中的来源、长度或哈希信息无效");
        if (!RuntimePayloadStore.IsNewer(version, SettingsService.Instance.RunningJinnangdaiVersion))
        { SetComponent("jinnangdai", "latest", version); return; }
        var cached = _runtimeStore.Load();
        if (cached is { } record && RuntimePayloadStore.IsNewer(record.GetProperty("version").GetString()!, SettingsService.Instance.RunningJinnangdaiVersion) &&
            !RuntimePayloadStore.IsNewer(version, record.GetProperty("version").GetString()!))
        { SetComponent("jinnangdai", "staged", record.GetProperty("version").GetString()); return; }

        byte[] bytes = await FetchAsync(payloadUri, 24 * 1024 * 1024, IsRuntimeUrl, cancellationToken).ConfigureAwait(false);
        if (bytes.LongLength != expectedBytes || !Convert.ToHexString(SHA256.HashData(bytes)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("锦囊袋下载的长度或 SHA-256 校验失败");
        string code = DecodeUtf8(bytes);
        if (!Regex.IsMatch(code, @"jinnangdai-runtime-version:\s*" + Regex.Escape(version) + @"(?:\s|\r|\n|$)"))
            throw new InvalidDataException("锦囊袋脚本版本标记与更新清单不一致");
        using JsonDocument update = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            schema = 1, version, code, bytes = bytes.Length, sha256 = sha256.ToLowerInvariant()
        }));
        _runtimeStore.Commit(update.RootElement);
        SetComponent("jinnangdai", "staged", version);
    }

    private async Task CheckDaxiaochaoAsync(CancellationToken cancellationToken)
    {
        byte[] metadataBytes = await FetchAsync(DaxiaochaoMetadata, 512 * 1024, IsDaxiaochaoUrl, cancellationToken).ConfigureAwait(false);
        string metadataCode = DecodeUtf8(metadataBytes);
        var metadata = PluginStore.ParseHeader(metadataCode);
        string version = metadata.Version ?? throw new InvalidDataException("小抄更新清单缺少版本号");
        string download = Regex.Match(metadataCode, @"^\s*//\s*@downloadURL\s+(\S+)\s*$", RegexOptions.Multiline).Groups[1].Value;
        if (!string.Equals(metadata.UpdateUrl, DaxiaochaoMetadata.AbsoluteUri, StringComparison.Ordinal))
            throw new InvalidDataException("小抄更新清单地址不匹配");
        if (metadata.Name == null || !metadata.Name.Contains("小抄", StringComparison.Ordinal))
            throw new InvalidDataException("小抄更新清单名称不匹配");
        if (!RuntimePayloadStore.IsNewer(version, SettingsService.Instance.RunningDaxiaochaoVersion))
        { SetComponent("daxiaochao", "latest", version); return; }
        if (!Uri.TryCreate(download, UriKind.Absolute, out var payloadUri) || !IsDaxiaochaoUrl(payloadUri))
            throw new InvalidDataException("小抄下载来源不受信任");
        var cached = _pluginStore.LoadNewest("daxiaochao");
        if (cached != null && RuntimePayloadStore.IsNewer(cached.Version, SettingsService.Instance.RunningDaxiaochaoVersion) &&
            !RuntimePayloadStore.IsNewer(version, cached.Version))
        { SetComponent("daxiaochao", "staged", cached.Version); return; }

        byte[] bytes = await FetchAsync(payloadUri, 24 * 1024 * 1024, IsDaxiaochaoUrl, cancellationToken).ConfigureAwait(false);
        string code = DecodeUtf8(bytes);
        var payloadMeta = PluginStore.ParseHeader(code);
        if (!string.Equals(payloadMeta.Version, version, StringComparison.Ordinal) || payloadMeta.Name == null ||
            !payloadMeta.Name.Contains("小抄", StringComparison.Ordinal))
            throw new InvalidDataException("小抄脚本与更新清单版本或名称不匹配");
        _pluginStore.Commit("daxiaochao", version, payloadUri.AbsoluteUri, bytes);
        SetComponent("daxiaochao", "staged", version);
    }

    private async Task<byte[]> FetchAsync(Uri uri, int maxBytes, Func<Uri, bool> isAllowed, CancellationToken cancellationToken, int redirects = 0)
    {
        if (redirects > 4 || !isAllowed(uri)) throw new InvalidDataException("更新地址或重定向来源不受信任");
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if ((int)response.StatusCode is >= 300 and < 400)
        {
            if (response.Headers.Location == null) throw new HttpRequestException("更新服务器返回了无效重定向");
            return await FetchAsync(new Uri(uri, response.Headers.Location), maxBytes, isAllowed, cancellationToken, redirects + 1).ConfigureAwait(false);
        }
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && (length <= 0 || length > maxBytes))
            throw new InvalidDataException("更新文件超出允许长度");
        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream(response.Content.Headers.ContentLength is long capacity ? (int)Math.Min(capacity, 1024 * 1024) : 0);
        byte[] chunk = new byte[64 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > maxBytes) throw new InvalidDataException("更新文件超出允许长度");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        if (buffer.Length == 0) throw new InvalidDataException("更新文件为空");
        return buffer.ToArray();
    }

    private static bool IsRuntimeUrl(Uri uri) => uri.Scheme == Uri.UriSchemeHttps && uri.Port == 443 && string.IsNullOrEmpty(uri.UserInfo) &&
        uri.Host.Equals("sh-sgs.net", StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath.StartsWith("/script/", StringComparison.Ordinal);

    private static bool IsDaxiaochaoUrl(Uri uri) => BuiltInPluginPayloadStore.IsAllowedSource("daxiaochao", uri.AbsoluteUri);

    private static string DecodeUtf8(byte[] bytes) => new UTF8Encoding(false, true).GetString(bytes);

    private static string? GetString(JsonElement element, params string[] names)
    {
        foreach (string name in names)
            if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String) return value.GetString();
        return null;
    }

    private static long? GetInt64(JsonElement element, params string[] names)
    {
        foreach (string name in names)
            if (element.TryGetProperty(name, out var value) && value.TryGetInt64(out long number)) return number;
        return null;
    }

    private static string SafeMessage(Exception ex) => ex is HttpRequestException ? "网络请求失败" : ex is InvalidDataException ? ex.Message : "暂存失败，请稍后重试";

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) })
        { Timeout = TimeSpan.FromSeconds(30) };
        return client;
    }
}
