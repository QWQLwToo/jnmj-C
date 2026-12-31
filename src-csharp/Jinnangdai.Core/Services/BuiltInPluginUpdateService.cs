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
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core.Scripting;

namespace Jinnangdai.Core.Services;

public sealed class BuiltInPluginUpdateService
{
    public sealed record ComponentUpdateSnapshot(string Component, string BundledVersion, string AvailableVersion,
        string? LatestVersion, string Phase, string? Error, string[]? RunningVersions = null);

    internal sealed record RunningComponentSnapshot(
        string PageId,
        int Slot,
        string Scope,
        IReadOnlyDictionary<string, string> Versions,
        DateTimeOffset LastSeen);

    private static readonly Uri RuntimeMetadataUri = new("https://sh-sgs.net/script/jinnangdai.version.json");
    private static readonly Uri DaxiaochaoMetadataUri = new("https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js");
    private readonly HttpClient _client;
    private readonly RuntimePayloadStore _runtimeStore;
    private readonly BuiltInPluginPayloadStore _pluginStore;
    private readonly Func<string, bool> _runtimeCompatibilityValidator;
    private readonly SemaphoreSlim _checkGate = new(1, 1);
    private readonly object _stateLock = new();
    private readonly Dictionary<string, string> _availableVersions = new(StringComparer.Ordinal);
    private Task? _startupPreflight;
    private bool _startupPreflightAllowsDownload;
    private string BundledVersion(string component) => component == "jinnangdai"
        ? CoreApp.Current?.Injector.BundledRuntimeVersion ?? "1.8.4" : CoreApp.Current?.Injector.BundledDaxiaochaoVersion ?? "1.21.0";
    private string AvailableVersion(string component)
    {
        lock (_stateLock)
        {
            if (_availableVersions.TryGetValue(component, out string? known)) return known;
            string bundled = BundledVersion(component);
            string? cached = component == "jinnangdai" ? _runtimeStore.Load()?.GetProperty("version").GetString()
                : _pluginStore.LoadNewest("daxiaochao")?.Version;
            return _availableVersions[component] = cached != null && RuntimePayloadStore.IsNewer(cached, bundled) ? cached : bundled;
        }
    }
    private sealed record ComponentState(string Phase = "idle", string? Version = null, string? Error = null, string? OperationId = null);
    private readonly Dictionary<string, ComponentState> _components = new()
    { ["jinnangdai"] = new(), ["daxiaochao"] = new() };
    private sealed class DocumentState
    {
        internal string PageId { get; init; } = "";
        internal int Slot { get; init; }
        internal string Scope { get; init; } = "主页面";
        internal Dictionary<string, string> Versions { get; } = new(StringComparer.OrdinalIgnoreCase);
        internal DateTimeOffset LastSeen { get; set; } = DateTimeOffset.UtcNow;
    }
    private readonly Dictionary<string, DocumentState> _documents = new(StringComparer.Ordinal);

    public void ReportActivation(string id, bool success, string version)
    {
        if (id is not ("jinnangdai" or "daxiaochao")) return;
        lock (_stateLock)
        {
            _availableVersions.Remove(id);
            var active = _components[id];
            if (active.Phase is not ("checking" or "downloading"))
                _components[id] = new(success ? "applied" : "reverted", version,
                    success ? null : "初始化失败，已切回可用版本。请手动重载页面。");
        }
        NotifyStateChanged();
    }

    public event Action? StateChanged;
    internal event Action? PayloadStaged;
    public ComponentUpdateSnapshot[] ComponentSnapshots
    {
        get
        {
            lock (_stateLock)
                return _components.Select(pair => new ComponentUpdateSnapshot(pair.Key, BundledVersion(pair.Key),
                    AvailableVersion(pair.Key), pair.Value.Version, pair.Value.Phase, pair.Value.Error,
                    _documents.Values.Where(document => document.Versions.ContainsKey(pair.Key))
                        .Select(document => document.Versions[pair.Key]).Distinct().ToArray())).ToArray();
        }
    }
    public string Status
    {
        get { lock (_stateLock) return FormatStatus("jinnangdai", "锦囊袋") + "\n" + FormatStatus("daxiaochao", "小抄"); }
    }

    internal string[] GetRunningVersions(string component)
    {
        lock (_stateLock)
            return _documents.Values.Where(x => x.Versions.ContainsKey(component)).Select(x => x.Versions[component]).Distinct().ToArray();
    }

    internal RunningComponentSnapshot[] GetRunningSnapshots()
    {
        lock (_stateLock)
        {
            return _documents.Values
                .Select(x => new RunningComponentSnapshot(x.PageId, x.Slot, x.Scope,
                    new Dictionary<string, string>(x.Versions, StringComparer.OrdinalIgnoreCase), x.LastSeen))
                .ToArray();
        }
    }

    internal string DescribeRunningVersions(string clientVersion, string? pageId)
    {
        var snapshots = GetRunningSnapshots();
        var current = snapshots.Where(x => pageId != null && x.PageId == pageId).ToArray();
        string Component(IEnumerable<RunningComponentSnapshot> documents, string id, string label, bool includeSlots)
        {
            var versions = documents.Where(x => x.Versions.ContainsKey(id))
                .GroupBy(x => x.Versions[id], StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => includeSlots
                    ? $"{group.Key}（{string.Join("、", group.Select(x => x.Slot).Distinct().OrderBy(x => x).Select(slot => slot > 0 ? slot.ToString() : "页面"))}）"
                    : group.Key).ToArray();
            return label + "：" + (versions.Length == 0 ? "尚未收到运行版本回报" : string.Join(" / ", versions));
        }
        string currentText = pageId == null ? "当前标签：未选择游戏标签"
            : current.Length == 0 ? "当前标签：尚未进入游戏或未收到版本回报"
            : "当前标签：" + (current.All(x => x.Versions.Count == 0) ? "初始化中" : "") + "\n" +
                Component(current, "daxiaochao", "小抄", false) + "\n" + Component(current, "jinnangdai", "锦囊袋", false);
        int online = snapshots.Where(document => document.Versions.Count > 0 && document.Slot > 0).Select(document => document.Slot).Distinct().Count();
        string onlineText = snapshots.Length == 0 ? "全部在线卡槽：暂无版本回报"
            : $"全部在线卡槽（{online}）：\n" + Component(snapshots, "daxiaochao", "小抄", true) + "\n" + Component(snapshots, "jinnangdai", "锦囊袋", true);
        return $"客户端：{clientVersion}\n\n{currentText}\n\n{onlineText}\n\n组件下载更新后，需要重载页面才会应用。";
    }

    // Tokens belong to a single host-verified tab/document generation, never a download.
    internal void RegisterDocument(string token)
    {
        RegisterDocument(token, "", 0, "主页面");
    }

    internal void RegisterDocument(string token, string pageId, int slot, string scope)
    {
        if (string.IsNullOrWhiteSpace(token)) return;
        lock (_stateLock)
        {
            _documents[token] = new DocumentState
            {
                PageId = pageId ?? "",
                Slot = slot,
                Scope = string.IsNullOrWhiteSpace(scope) ? "主页面" : scope,
                LastSeen = DateTimeOffset.UtcNow
            };
        }
        NotifyStateChanged();
    }

    internal void ForgetDocument(string token)
    {
        bool changed;
        lock (_stateLock) changed = _documents.Remove(token);
        if (changed) NotifyStateChanged();
    }

    internal bool ReportRuntimeVersion(string token, string component, string version)
    {
        bool changed;
        lock (_stateLock)
        {
            if (!_components.ContainsKey(component) || !_documents.TryGetValue(token, out var document) ||
                !Regex.IsMatch(version, @"^v?\d+(?:\.\d+){1,3}(?:[-+][A-Za-z0-9.-]+)?$", RegexOptions.IgnoreCase)) return false;
            changed = !document.Versions.TryGetValue(component, out var previous) || previous != version;
            document.Versions[component] = version;
            document.LastSeen = DateTimeOffset.UtcNow;
        }
        if (changed) NotifyStateChanged();
        return true;
    }

    private string FormatStatus(string component, string label)
    {
        var state = _components[component];
        string[] running = _documents.Values.Where(x => x.Versions.ContainsKey(component)).Select(x => x.Versions[component]).ToArray();
        string actual = $"内置 {BundledVersion(component)}，本地可用 {AvailableVersion(component)}；" +
            (running.Length == 0 ? "尚未收到当前页面运行版本" : "正在运行 " + string.Join(" / ", running.Distinct()));
        string available = AvailableVersion(component);
        if (running.Any(v => RuntimePayloadStore.IsNewer(available, v))) actual += "；本地更新待重载（当前牌局继续运行）";
        if (state.Phase == "checking") return $"{label}：{actual}；正在检查更新";
        if (state.Phase == "error") return $"{label}：{actual}；检查失败：{state.Error}";
        if (state.Phase == "downloading") return $"{label}：正在下载并校验 {state.Version}";
        if (state.Phase == "available") return $"{label}：发现新版 {state.Version}；自动更新已关闭，当前版本保持不变";
        if (state.Phase == "cancelled") return $"{label}：{actual}；检查已取消，可重试";
        if (state.Phase == "reverted") return $"{label}：{actual}；{state.Version} 初始化失败，已自动回退";
        if (state.Phase == "applied") return $"{label}：{actual}；已验证初始化";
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
        if (phase == "checking") _ = AvailableVersion(component);
        bool transient = phase is "available" or "downloading";
        string operationId;
        lock (_stateLock)
        {
            var previous = _components[component];
            // A cancellation of the second component must not terminate the
            // first component again after it has already staged or failed.
            if (phase == "cancelled" && previous.Phase is not ("checking" or "available" or "downloading")) return;
            operationId = phase == "checking" ? Guid.NewGuid().ToString("N") :
                previous.OperationId ?? throw new InvalidOperationException("Component update was not started.");
            _components[component] = phase == "checking"
                ? new(phase, version, error, operationId)
                : new(phase, version ?? previous.Version, error, operationId);
            if (phase == "staged" && version != null) _availableVersions[component] = version;
        }
        if (transient) { NotifyStateChanged(); return; }
        DiagnosticLog.Write("component-update", $"{component} · {phase}" + (version == null ? "" : " · " + version) + (error == null ? "" : " · " + error),
            level: phase == "error" ? DiagnosticLevel.Error : phase == "cancelled" ? DiagnosticLevel.Warning : phase is "staged" or "latest" ? DiagnosticLevel.Success : DiagnosticLevel.Info);
        DiagnosticLog.RecordOperation(component == "daxiaochao" ? OperationSource.Daxiaochao : OperationSource.Jinnangdai,
            "update.check", phase switch
            {
                "staged" or "latest" => OperationResult.Success,
                "cancelled" => OperationResult.Cancelled,
                "error" => OperationResult.Failure,
                _ => OperationResult.Accepted
            }, phase switch
            {
                "checking" => "检查组件更新",
                "staged" => "组件更新已准备",
                "latest" => "组件已是最新版本",
                "cancelled" => "组件更新已取消",
                "error" => "组件更新失败",
                _ => "组件更新状态已改变"
            }, operationId: operationId, count: phase == "checking");
        NotifyStateChanged();
    }

    private void NotifyStateChanged()
    {
        Action? handlers = StateChanged;
        if (handlers == null) return;
        foreach (Action handler in handlers.GetInvocationList())
        {
            try { handler(); }
            catch (Exception error)
            {
                DiagnosticLog.Write("component-update", "状态通知回调失败 · " + error.GetType().Name, level: DiagnosticLevel.Warning);
            }
        }
    }

    private void NotifyPayloadStaged()
    {
        Action? handlers = PayloadStaged;
        if (handlers == null) return;
        foreach (Action handler in handlers.GetInvocationList())
        {
            try { handler(); }
            catch (Exception error)
            {
                DiagnosticLog.Write("component-update", "更新暂存通知回调失败 · " + error.GetType().Name, level: DiagnosticLevel.Warning);
            }
        }
    }

    public BuiltInPluginUpdateService()
        : this(CreateClient(), new RuntimePayloadStore(), new BuiltInPluginPayloadStore(), RuntimeMetadataUri, DaxiaochaoMetadataUri,
            code => BackgroundBridgeScript.SupportsHostBackgroundAdapter(code)) { }

    internal BuiltInPluginUpdateService(HttpClient client, RuntimePayloadStore runtimeStore,
        BuiltInPluginPayloadStore pluginStore)
        : this(client, runtimeStore, pluginStore, RuntimeMetadataUri, DaxiaochaoMetadataUri, _ => true) { }

    internal BuiltInPluginUpdateService(HttpClient client, RuntimePayloadStore runtimeStore,
        BuiltInPluginPayloadStore pluginStore, Func<string, bool> runtimeCompatibilityValidator)
        : this(client, runtimeStore, pluginStore, RuntimeMetadataUri, DaxiaochaoMetadataUri, runtimeCompatibilityValidator) { }

    internal BuiltInPluginUpdateService(HttpClient client, RuntimePayloadStore runtimeStore,
        BuiltInPluginPayloadStore pluginStore, Uri runtimeMetadataUri, Uri daxiaochaoMetadataUri,
        Func<string, bool> runtimeCompatibilityValidator)
    {
        _client = client;
        _runtimeStore = runtimeStore;
        _pluginStore = pluginStore;
        _runtimeCompatibilityValidator = runtimeCompatibilityValidator;
        RuntimeMetadata = runtimeMetadataUri;
        DaxiaochaoMetadata = daxiaochaoMetadataUri;
    }

    internal Uri RuntimeMetadata { get; }
    internal Uri DaxiaochaoMetadata { get; }

    public void StartIfEnabled()
    {
        if (!SettingsService.Instance.Current.AutoUpdateBuiltInPlugins) return;
        _ = Task.Run(async () =>
        {
            Task? startupCheck;
            bool preflightAllowsDownload;
            lock (_stateLock) { startupCheck = _startupPreflight; preflightAllowsDownload = _startupPreflightAllowsDownload; }
            if (startupCheck != null)
            {
                await startupCheck.ConfigureAwait(false);
                bool metadataOnlyResult;
                lock (_stateLock) metadataOnlyResult = _components.Values.Any(state => state.Phase is "available" or "error");
                if (preflightAllowsDownload || !metadataOnlyResult) return;
            }
            await CheckAndDownloadAsync(manual: false).ConfigureAwait(false);
        });
    }

    public void StartStartupPreflight()
    {
        lock (_stateLock)
        {
            if (_startupPreflight != null) return;
            _startupPreflightAllowsDownload = SettingsService.Instance.Current.AutoUpdateBuiltInPlugins;
            _startupPreflight = Task.Run(() => CheckCoreAsync(manual: false,
                allowMetadataOnly: !_startupPreflightAllowsDownload, CancellationToken.None));
        }
    }

    public Task CheckAndDownloadAsync(bool manual, CancellationToken cancellationToken = default)
        => CheckWithResultAsync(manual, cancellationToken);

    // The settings adapter needs the actual result: component failures are
    // intentionally contained below and do not fault the background task.
    internal async Task<OperationResult> CheckWithResultAsync(bool manual, CancellationToken cancellationToken = default)
        => await CheckCoreAsync(manual, allowMetadataOnly: false, cancellationToken).ConfigureAwait(false);

    internal Task<OperationResult> CheckMetadataAsync(CancellationToken cancellationToken = default)
        => CheckCoreAsync(manual: false, allowMetadataOnly: true, cancellationToken);

    private async Task<OperationResult> CheckCoreAsync(bool manual, bool allowMetadataOnly, CancellationToken cancellationToken)
    {
        if (!manual && !allowMetadataOnly && !SettingsService.Instance.Current.AutoUpdateBuiltInPlugins) return OperationResult.Cancelled;
        await _checkGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            SetComponent("jinnangdai", "checking");
            SetComponent("daxiaochao", "checking");
            bool allowDownload = !allowMetadataOnly && (manual || SettingsService.Instance.Current.AutoUpdateBuiltInPlugins);
            await Task.WhenAll(
                CheckComponentAsync("jinnangdai", () => CheckRuntimeAsync(allowDownload, cancellationToken), cancellationToken),
                CheckComponentAsync("daxiaochao", () => CheckDaxiaochaoAsync(allowDownload, cancellationToken), cancellationToken)).ConfigureAwait(false);
            // Read before releasing the gate: a later periodic check cannot
            // replace this invocation's result with a new checking/latest state.
            lock (_stateLock) return _components.Values.Any(state => state.Phase == "error") ? OperationResult.Failure : OperationResult.Success;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetComponent("jinnangdai", "cancelled");
            SetComponent("daxiaochao", "cancelled");
            return OperationResult.Cancelled;
        }
        finally { _checkGate.Release(); }
    }

    private async Task CheckComponentAsync(string component, Func<Task> check, CancellationToken cancellationToken)
    {
        try { await check().ConfigureAwait(false); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error) { SetComponent(component, "error", error: SafeMessage(error)); }
    }

    private async Task CheckRuntimeAsync(bool allowDownload, CancellationToken cancellationToken)
    {
        using JsonDocument metadata = JsonDocument.Parse(await FetchAsync(RuntimeMetadata, 256 * 1024, IsRuntimeUrl, cancellationToken).ConfigureAwait(false));
        JsonElement root = metadata.RootElement;
        string version = GetString(root, "version", "runtimeVersion") ?? throw new InvalidDataException("更新清单缺少版本号");
        if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+(?:\.\d+)?(?:-[0-9A-Za-z.-]+)?$")) throw new InvalidDataException("更新清单版本号无效");
        string channel = GetString(root, "channel") ?? "stable";
        if (channel != "stable") throw new InvalidDataException("锦囊袋更新清单不是稳定通道");
        JsonElement payload = root.TryGetProperty("runtime", out var runtimeElement) && runtimeElement.ValueKind == JsonValueKind.Object
            ? runtimeElement : root;
        string urlText = GetString(payload, "url", "downloadUrl", "downloadURL") ?? throw new InvalidDataException("更新清单缺少下载地址");
        string sha256 = GetString(payload, "sha256", "sha256sum", "hash") ?? throw new InvalidDataException("更新清单缺少 SHA-256");
        long expectedBytes = GetInt64(payload, "bytes", "length", "size") ?? throw new InvalidDataException("更新清单缺少文件长度");
        string? minimumShell = root.TryGetProperty("minimum", out JsonElement minimum) ? GetString(minimum, "shell") : null;
        if (expectedBytes is <= 0 or > 24 * 1024 * 1024 || !Regex.IsMatch(sha256, "^[0-9a-fA-F]{64}$") ||
            !Uri.TryCreate(urlText, UriKind.Absolute, out var payloadUri) || !IsRuntimeUrl(payloadUri))
            throw new InvalidDataException("更新清单中的来源、长度或哈希信息无效");
        if (_runtimeStore.IsRejected(sha256))
        {
            SetComponent("jinnangdai", "reverted", version, "该版本初始化失败，已切回可用版本。");
            return;
        }
        string availableVersion = AvailableVersion("jinnangdai");
        if (!RuntimePayloadStore.IsNewer(version, availableVersion))
        { SetComponent("jinnangdai", "latest", version); return; }
        if (minimumShell is { Length: > 0 })
            DiagnosticLog.Write("component-update", $"锦囊袋 · 官方宿主建议版本 {minimumShell}；由实际初始化结果决定是否回退");
        SetComponent("jinnangdai", "available", version);
        if (!allowDownload) return;
        SetComponent("jinnangdai", "downloading", version);

        DiagnosticLog.Write("component-update", "锦囊袋 · 开始下载 " + version);
        byte[] bytes = await FetchAsync(payloadUri, 24 * 1024 * 1024, IsRuntimeUrl, cancellationToken).ConfigureAwait(false);
        DiagnosticLog.Write("component-update", "锦囊袋 · 下载完成，正在校验长度、哈希与版本");
        if (bytes.LongLength != expectedBytes || !Convert.ToHexString(SHA256.HashData(bytes)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("锦囊袋下载的长度或 SHA-256 校验失败");
        string code = DecodeUtf8(bytes);
        if (!Regex.IsMatch(code, @"jinnangdai-runtime-version:\s*" + Regex.Escape(version) + @"(?:\s|\r|\n|$)"))
            throw new InvalidDataException("锦囊袋脚本版本标记与更新清单不一致");
        if (!_runtimeCompatibilityValidator(code))
            DiagnosticLog.Write("component-update", "已按自动更新策略暂存未识别宿主契约的锦囊袋版本", level: DiagnosticLevel.Warning);
        using JsonDocument update = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            schema = 1, version, code, bytes = bytes.Length, sha256 = sha256.ToLowerInvariant(), minimum = new { shell = minimumShell }
        }));
        _runtimeStore.Commit(update.RootElement, stage: true);
        lock (_stateLock) _availableVersions["jinnangdai"] = version;
        NotifyPayloadStaged();
        SetComponent("jinnangdai", "staged", version);
    }

    private async Task CheckDaxiaochaoAsync(bool allowDownload, CancellationToken cancellationToken)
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
        string availableVersion = AvailableVersion("daxiaochao");
        if (!RuntimePayloadStore.IsNewer(version, availableVersion))
        { SetComponent("daxiaochao", "latest", version); return; }
        if (!Uri.TryCreate(download, UriKind.Absolute, out var payloadUri) || !IsDaxiaochaoUrl(payloadUri))
            throw new InvalidDataException("小抄下载来源不受信任");
        SetComponent("daxiaochao", "available", version);
        if (!allowDownload) return;
        SetComponent("daxiaochao", "downloading", version);

        DiagnosticLog.Write("component-update", "小抄 · 开始下载 " + version);
        byte[] bytes = await FetchAsync(payloadUri, 24 * 1024 * 1024, IsDaxiaochaoUrl, cancellationToken).ConfigureAwait(false);
        if (_pluginStore.IsRejected(Convert.ToHexString(SHA256.HashData(bytes))))
        {
            SetComponent("daxiaochao", "reverted", version, "该版本初始化失败，已切回可用版本。");
            return;
        }
        DiagnosticLog.Write("component-update", "小抄 · 下载完成，正在校验内容与版本");
        string code = DecodeUtf8(bytes);
        var payloadMeta = PluginStore.ParseHeader(code);
        if (!string.Equals(payloadMeta.Version, version, StringComparison.Ordinal) || payloadMeta.Name == null ||
            !payloadMeta.Name.Contains("小抄", StringComparison.Ordinal))
            throw new InvalidDataException("小抄脚本与更新清单版本或名称不匹配");
        _pluginStore.Commit("daxiaochao", version, payloadUri.AbsoluteUri, bytes, stage: true);
        lock (_stateLock) _availableVersions["daxiaochao"] = version;
        NotifyPayloadStaged();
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
