using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Jinnangdai.Common;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Caching;
using Jinnangdai.Core.Navigation;
using Jinnangdai.Core.Services;

namespace Jinnangdai.Core.Scripting;

public class ScriptInjector
{
    private readonly string _runtimeCode;
    private readonly Lazy<(string Code, string Hash)>? _bundledRuntime;
    private const string RuntimeEntry = "jinnangdai.runtime.js";
    private readonly string _unifiedLoginCode;
    private readonly string _daxiaochaoCode;
    private readonly RuntimePayloadStore _runtimeStore;
    private readonly Func<JsonElement, bool> _runtimeCacheValidator;
    private readonly object _selectionGate = new();
    private readonly ScriptBundleCache _bundles = new();
    private string? _bundleGeneration;
    private string? _preparedFingerprint;
    private string? _preparedCode;
    private string PrepareRuntime(string source, string fingerprint)
    {
        lock (_selectionGate)
        {
            if (string.Equals(fingerprint, _preparedFingerprint, StringComparison.Ordinal)) return _preparedCode!;
            string prepared = RuntimeCompatibilityPolicy.Prepare(source);
            _preparedFingerprint = fingerprint;
            return _preparedCode = prepared;
        }
    }
    private readonly BuiltInPluginPayloadStore _builtInPluginStore;
    private readonly string _runtimeVersion = "1.8.4";
    private string _daxiaochaoVersion = "1.21.0";
    private ComponentSnapshot? _lastSnapshot;
    public string BundledRuntimeVersion => _runtimeVersion;
    public string BundledDaxiaochaoVersion => _daxiaochaoVersion;
    public sealed record ComponentSnapshot(string RuntimeCode, string RuntimeVersion, string RuntimeSource, string RuntimeHash,
        string DaxiaochaoCode, string DaxiaochaoVersion, string DaxiaochaoSource, string DaxiaochaoHash, string RuntimeExecutionHash);

    public ComponentSnapshot CaptureComponents()
    {
        var runtime = SelectRuntime();
        var small = SelectDaxiaochao();
        lock (_selectionGate)
        {
            if (_lastSnapshot is { } previous && ReferenceEquals(runtime.Code, previous.RuntimeCode) &&
                previous.RuntimeVersion == runtime.Version && ReferenceEquals(small.Code, previous.DaxiaochaoCode) &&
                previous.DaxiaochaoVersion == small.Version) return previous;
            static string Hash(string code) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant();
            return _lastSnapshot = new(runtime.Code, runtime.Version, runtime.Version == _runtimeVersion ? "bundled" : "cache", runtime.Hash,
                small.Code, small.Version, small.Version == _daxiaochaoVersion ? "bundled" : "cache", Hash(small.Code), Hash(runtime.Code));
        }
    }

    internal JsonElement? ReadRuntimeCache() => _runtimeStore.Load();
    internal void CommitRuntimeCache(JsonElement record)
    {
        _runtimeStore.Commit(record, stage: true);
        InvalidateBundles();
    }

    internal void InvalidateBundles()
    {
        lock (_selectionGate) { _bundles.Clear(); _bundleGeneration = null; }
    }

    internal void ConfigureSessionCache(Jinnangdai.Common.Runtime.SessionCacheManager? sessionCache)
        => _bundles.ConfigureSessionCache(sessionCache);

    public bool RecordComponentResult(ComponentSnapshot snapshot, string id, bool initialized)
    {
        bool changed = id switch
        {
            "runtime" when snapshot.RuntimeSource == "cache" => _runtimeStore.Confirm(snapshot.RuntimeHash, snapshot.RuntimeVersion, initialized),
            "daxiaochao" when snapshot.DaxiaochaoSource == "cache" => _builtInPluginStore.Confirm(snapshot.DaxiaochaoHash, snapshot.DaxiaochaoVersion, initialized),
            _ => false
        };
        if (changed && !initialized) InvalidateBundles();
        return changed;
    }

    private string? _bundledRuntimeHash;
    private (string Code, string Version, string Hash) SelectRuntime()
    {
        var cached = _runtimeStore.Load(_runtimeCacheValidator);
        if (cached is { } record && RuntimePayloadStore.IsNewer(record.GetProperty("version").GetString()!, _runtimeVersion))
        {
            string fingerprint = record.GetProperty("sha256").GetString()!;
            lock (_selectionGate)
            {
                if (!string.Equals(_preparedFingerprint, fingerprint, StringComparison.Ordinal))
                    PrepareRuntime(record.GetProperty("code").GetString()!, fingerprint);
                return (_preparedCode!, record.GetProperty("version").GetString()!, fingerprint);
            }
        }
        if (_bundledRuntime is { } bundled)
        {
            var (code, hash) = bundled.Value;
            return (code, _runtimeVersion, hash);
        }
        string bundledFingerprint = _bundledRuntimeHash ??= Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(_runtimeCode))).ToLowerInvariant();
        return (PrepareRuntime(_runtimeCode, bundledFingerprint), _runtimeVersion, bundledFingerprint);
    }

    private (string Code, string Version) SelectDaxiaochao()
    {
        var staged = _builtInPluginStore.LoadNewest("daxiaochao");
        if (staged != null && RuntimePayloadStore.IsNewer(staged.Version, _daxiaochaoVersion))
            return (staged.Code, staged.Version);
        return (_daxiaochaoCode, _daxiaochaoVersion);
    }

    public ScriptInjector(string baseDirectory) : this(baseDirectory, null, null, false) { }

    internal ScriptInjector(string baseDirectory, string? runtimeCacheDirectory, string? builtInPluginDirectory,
        bool allowDevelopmentPayload = true, Func<JsonElement, bool>? runtimeCacheValidator = null)
    {
        _runtimeStore = new RuntimePayloadStore(runtimeCacheDirectory);
        _runtimeCacheValidator = runtimeCacheValidator ?? (_ => true);
        _builtInPluginStore = new BuiltInPluginPayloadStore(builtInPluginDirectory);
        if (File.Exists(Path.Combine(baseDirectory, "Jinnangdai.Resources.dll")))
        {
            var payloadMap = Jinnangdai.Common.Security.PayloadArchiveHelper.ReadPayload(
                Jinnangdai.Common.Security.ResourceAssemblyLoader.ReadEncrypted(baseDirectory, "Payload"), headerOnlyEntry: RuntimeEntry);
            _runtimeCode = payloadMap.GetValueOrDefault(RuntimeEntry, "");
            _unifiedLoginCode = payloadMap.GetValueOrDefault("unified-login.user.js", "");
            _daxiaochaoCode = payloadMap.GetValueOrDefault("daxiaochao.user.js", "");
            if (string.IsNullOrEmpty(_runtimeCode) || string.IsNullOrEmpty(_unifiedLoginCode) || string.IsNullOrEmpty(_daxiaochaoCode))
                throw new InvalidDataException("资源组件缺少必需脚本，请修复安装。");
            _bundledRuntime = new(() =>
            {
                var runtime = Jinnangdai.Common.Security.PayloadArchiveHelper.ReadPayload(
                    Jinnangdai.Common.Security.ResourceAssemblyLoader.ReadEncrypted(baseDirectory, "Payload"), entry: RuntimeEntry);
                string source = runtime[RuntimeEntry];
                string digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(source))).ToLowerInvariant();
                return (RuntimeCompatibilityPolicy.Prepare(source), digest);
            });
        }
        else
        {
            if (!allowDevelopmentPayload) throw new InvalidDataException("资源组件 Jinnangdai.Resources.dll 缺失，请修复安装。");
        // 1. 智能多级向上穿透探测 payload.dat（适配生产打包、开发调试与各级单元测试目录）
        string? datPath = null;
        bool hasLocalSourcePayload = !string.IsNullOrWhiteSpace(baseDirectory) &&
            Directory.Exists(Path.Combine(baseDirectory, "payload")) &&
            File.Exists(Path.Combine(baseDirectory, "payload", "jinnangdai.runtime.js"));
        string? probeDir = string.IsNullOrWhiteSpace(baseDirectory)
            ? AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            : baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        for (int i = 0; !hasLocalSourcePayload && i < 15 && !string.IsNullOrEmpty(probeDir); i++)
        {
            string candidate = Path.Combine(probeDir, "payload.dat");
            if (File.Exists(candidate)) { datPath = candidate; break; }
            string distCandidate = Path.Combine(probeDir, "dist-win-x64", "payload.dat");
            if (File.Exists(distCandidate)) { datPath = distCandidate; break; }
            var parent = Directory.GetParent(probeDir);
            if (parent == null || parent.FullName == probeDir) break;
            probeDir = parent.FullName;
        }

        Dictionary<string, string>? payloadMap = null;
        if (!string.IsNullOrEmpty(datPath) && File.Exists(datPath))
        {
            try
            {
                payloadMap = Jinnangdai.Common.Security.PayloadArchiveHelper.DecryptAndLoadPayload(datPath);
            }
            catch { }
        }

        if (payloadMap != null && payloadMap.Count > 0)
        {
            _runtimeCode = payloadMap.GetValueOrDefault("jinnangdai.runtime.js", "");
            _unifiedLoginCode = payloadMap.GetValueOrDefault("unified-login.user.js", "");
            _daxiaochaoCode = payloadMap.GetValueOrDefault("daxiaochao.user.js", "");
        }
        else
        {
            // 2. 开发源码回退：向上穿透探测散落的 jinnangdai/payload 目录
            string? payloadDir = null;
            probeDir = string.IsNullOrWhiteSpace(baseDirectory)
                ? AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                : baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            for (int i = 0; i < 15 && !string.IsNullOrEmpty(probeDir); i++)
            {
                string candidate = Path.Combine(probeDir, "src-csharp", "Jinnangdai.Resources", "Payload");
                if (Directory.Exists(candidate)) { payloadDir = candidate; break; }
                candidate = Path.Combine(probeDir, "payload");
                if (Directory.Exists(candidate)) { payloadDir = candidate; break; }
                var parent = Directory.GetParent(probeDir);
                if (parent == null || parent.FullName == probeDir) break;
                probeDir = parent.FullName;
            }

            string runtimePath = payloadDir != null ? Path.Combine(payloadDir, "jinnangdai.runtime.js") : "";
            _runtimeCode = File.Exists(runtimePath) ? File.ReadAllText(runtimePath) : "";

            string unifiedLoginPath = payloadDir != null ? Path.Combine(payloadDir, "unified-login.user.js") : "";
            string? bridgeModules = payloadDir == null ? null : Path.Combine(Directory.GetParent(payloadDir)!.FullName, "LoginBridge");
            _unifiedLoginCode = bridgeModules != null && File.Exists(Path.Combine(bridgeModules, "bundle.json"))
                ? Jinnangdai.Common.Runtime.LoginBridgeBundle.Assemble(bridgeModules)
                : File.Exists(unifiedLoginPath) ? File.ReadAllText(unifiedLoginPath) : "";

            string daxiaochaoPath = payloadDir != null ? Path.Combine(payloadDir, "daxiaochao.user.js") : "";
            _daxiaochaoCode = File.Exists(daxiaochaoPath) ? File.ReadAllText(daxiaochaoPath) : "";
        }

        }

        // 解析并注册核心组件初始基准版本
        if (!string.IsNullOrEmpty(_daxiaochaoCode))
        {
            var matchDxc = System.Text.RegularExpressions.Regex.Match(_daxiaochaoCode, @"@version\s+([^\r\n]+)");
            if (matchDxc.Success)
            {
                _daxiaochaoVersion = matchDxc.Groups[1].Value.Trim();
            }
        }

        if (!string.IsNullOrEmpty(_runtimeCode))
        {
            var matchJnd = System.Text.RegularExpressions.Regex.Match(_runtimeCode, @"jinnangdai-runtime-version:\s*([^\r\n]+)");
            if (matchJnd.Success)
            {
                _runtimeVersion = matchJnd.Groups[1].Value.Trim();
            }
        }
    }

    /// <summary>
    /// 生成每个新页面装载前在顶层与所有 iframe 中执行的完整引导与垫片脚本。
    /// 确保严格按照原版生命周期顺序注入：
    /// 1. Host 事实与 Greasemonkey/Tampermonkey 兼容层；
    /// 2. 针对登录页注入统一登录器、落地页缩放适配及网络超时拦截守卫；
    /// 3. 针对游戏页按标准顺序注入：小抄 (建立 SGSMODULE) -> 锦囊袋运行时 (__JND_UPDATE_CORE) -> 自定义插件 -> 身份与昵称桥接。
    /// </summary>
    public string BuildBootstrapScript(int slot, string currentEntryId, IEnumerable<PluginMeta>? activePlugins = null, string? providerId = null) =>
        BrowserBootstrapScript.Build(slot, currentEntryId, providerId, "WinUI3", _runtimeVersion, _unifiedLoginCode,
            CoreApp.Current?.GmStorage.GetAll(slot, "unified-login"), SettingsService.Instance.Current.AutoUpdateBuiltInPlugins);

    /// <summary>
    /// 构建游戏主页面专属的高级扩展脚本 (打小抄 + 锦囊袋运行时 + 用户自定义插件)。
    /// 仅在真正导航至游戏主文档时通过 ExecuteScriptAsync 单次注入顶级 Frame，
    /// 彻底消除 7.36MB 巨型脚本在首屏及所有嵌套 iframe 中被反复全量编译导致的严重卡顿。
    /// </summary>
    public string BuildGameEnhancementsScript(int slot, string currentEntryId, IEnumerable<PluginMeta> activePlugins, GameViewportMode viewportMode = GameViewportMode.Disabled, double viewportScale = 1.0, ComponentSnapshot? snapshot = null)
    {
        snapshot ??= CaptureComponents();
        string generation = snapshot.RuntimeExecutionHash + ":" + snapshot.DaxiaochaoHash;
        lock (_selectionGate)
        {
            if (_bundleGeneration != generation) { _bundles.Clear(); _bundleGeneration = generation; }
        }
        bool enableSmall = !SettingsService.Instance.Current.DisabledPlugins.Contains("daxiaochao");
        string key = JsonSerializer.Serialize(new { generation, snapshot.RuntimeVersion, snapshot.RuntimeSource, snapshot.RuntimeHash,
            snapshot.DaxiaochaoVersion, snapshot.DaxiaochaoSource, currentEntryId, viewportMode, scale = GameViewportFit.NormalizeScale(viewportScale), enableSmall,
            plugins = activePlugins.Select(p => p.Id + ":" + p.Version + ":" + p.UpdatedAt + ":" + p.Enabled).Order().ToArray() });
        return _bundles.GetOrAdd(key, () => BuildGameEnhancementBundle(currentEntryId, viewportMode, viewportScale, snapshot, enableSmall));
    }

    private string BuildGameEnhancementBundle(string currentEntryId, GameViewportMode viewportMode, double viewportScale, ComponentSnapshot snapshot, bool enableDaxiaochao)
    {
        string hostChannel = EntriesManager.GetEntryById(currentEntryId)?.HostChannel ?? currentEntryId;
        var runtime = (Code: snapshot.RuntimeCode, Version: snapshot.RuntimeVersion);
        var daxiaochao = (Code: snapshot.DaxiaochaoCode, Version: snapshot.DaxiaochaoVersion);
        // The bundled runtime is large. Allocate the final script builder once
        // to avoid transient 2x growth buffers during every cold-page injection.
        var sb = new StringBuilder(checked(1024 * 1024 + runtime.Code.Length +
            (enableDaxiaochao ? daxiaochao.Code.Length : 0)));
        sb.AppendLine(GameAdBlockPolicy.BuildDocumentScript());
        sb.AppendLine("window.__JND_COMPONENT_SNAPSHOT = " + JsonSerializer.Serialize(new {
            runtimeVersion = snapshot.RuntimeVersion, runtimeSource = snapshot.RuntimeSource, runtimeHash = snapshot.RuntimeHash, runtimeExecutionHash = snapshot.RuntimeExecutionHash,
            daxiaochaoVersion = snapshot.DaxiaochaoVersion, daxiaochaoSource = snapshot.DaxiaochaoSource, daxiaochaoHash = snapshot.DaxiaochaoHash
        }) + ";");

        sb.AppendLine(ComponentOperationBridge.Install);

        sb.AppendLine(@"
(function() {
    if (!window.__JND_BOOTSTRAP_INITIALIZED) return { ok: false, error: 'BOOTSTRAP_NOT_READY' };
    if (window.__JND_ENHANCEMENTS_APPLIED) return { ok: true };
    if (window.__JND_ENHANCEMENTS_IN_PROGRESS) return { ok: false, error: 'IN_PROGRESS' };
    window.__JND_ENHANCEMENTS_IN_PROGRESS = true;
    let __jndEnhancementOk = true;
    const errors = [], failedComponents = [];
    const components = window.__JND_INJECTED_COMPONENTS ||= {};
" + ScriptDiagnostics.ConsoleFactory + @"
    function componentConsole(source) {
        return scriptConsole((level, text) => window.chrome?.webview?.postMessage({ type: 'jnd-script-diagnostic',
            documentToken: window.__JND_REPORT_TOKEN, source, level, text }));
    }
    function reportComponent(id, result, operationId) {
        if (!window.__JND_REPORT_TOKEN) return;
        try {
            window.chrome?.webview?.postMessage({ type: 'jnd-component-operation', documentToken: window.__JND_REPORT_TOKEN,
                schemaVersion: 1, operationId, phase: result === 'accepted' ? 'accepted' : 'completed',
                source: id === 'runtime' ? 'jinnangdai' : id, action: 'initialize', result });
        } catch (_) {}
    }
    function runComponent(id, execute) {
        if (components[id]) return;
        const operationId = window.__JND_REPORT_TOKEN + ':init:' + id + ':' + (window.__JND_COMPONENT_INIT_SEQUENCE = (window.__JND_COMPONENT_INIT_SEQUENCE || 0) + 1);
        reportComponent(id, 'accepted', operationId);
        try {
            execute(componentConsole(id === 'runtime' ? 'jinnangdai' : id));
            components[id] = true;
            reportComponent(id, 'success', operationId);
        } catch (error) {
            __jndEnhancementOk = false;
            failedComponents.push(id);
            errors.push(id + ': ' + String(error?.message || error));
            reportComponent(id, 'failure', operationId);
            console.error('[JND-MICRO] ' + id, error);
        }
    }
    try {
    window.SGSMODULE = window.SGSMODULE || [];
");

        // 注入打小抄一将成名 (必须排在 jinnangdai 之前以初始化 SGSMODULE)
        sb.AppendLine(AccountPreferenceScript.Install);
        if (enableDaxiaochao && !string.IsNullOrEmpty(daxiaochao.Code))
        {
            sb.AppendLine("runComponent('daxiaochao', function(console) {");
            sb.AppendLine(AccountPreferenceScript.AdaptSmall(daxiaochao.Code, daxiaochao.Version, snapshot.DaxiaochaoHash));
            sb.AppendLine("});");
        }
        else if (enableDaxiaochao) sb.AppendLine("runComponent('daxiaochao', function() { throw new Error('小抄组件缺失'); });");

        // 注入锦囊袋核心运行时 (__JND_UPDATE_CORE，挂载悬浮球与控制面板)
        if (!string.IsNullOrEmpty(runtime.Code))
        {
            sb.AppendLine(@"
    if (!components.runtime) {
        // The runtime reads its owner during startup, as in Electron preload.
        window.__JND_RUNTIME_STARTED = true;
        window.__JND_RUNTIME_OWNER = {
            channel: " + JsonSerializer.Serialize(hostChannel) + @",
            source: window.__JND_COMPONENT_SNAPSHOT.runtimeSource,
            version: " + JsonSerializer.Serialize(runtime.Version) + @",
            startedAt: Date.now()
        };
        runComponent('runtime', function(console) {");
            sb.AppendLine(BackgroundBridgeScript.CaptureHostArchitecture);
            sb.AppendLine(runtime.Code);
            sb.AppendLine(@"
        });
        if (!components.runtime) {
            window.__JND_RUNTIME_STARTED = false;
            delete window.__JND_RUNTIME_OWNER;
        }
    }
");
        }
        else sb.AppendLine("runComponent('runtime', function() { throw new Error('锦囊袋组件缺失'); });");

        sb.AppendLine(MarketplaceBridgeScript.Install);
        sb.AppendLine("__jndPrefs.start?.();");
        sb.AppendLine(BackgroundBridgeScript.Install);
        sb.AppendLine(LobbyBackgroundBridgeScript.Install);
        sb.AppendLine(GameDiagnosticsScript.Install);

        // 昵称与身份状态监听桥接
        sb.AppendLine("    const __jndViewportMode = " + JsonSerializer.Serialize(Enum.IsDefined(viewportMode) ? viewportMode.ToString() : "Disabled") + ";");
        sb.AppendLine("    const __jndViewportScale = " + JsonSerializer.Serialize(GameViewportFit.NormalizeScale(viewportScale)) + ";");
        sb.AppendLine(BuildGameViewportHandlesScript(SettingsService.Instance.Current.GameViewportHandlesVisible));
        sb.AppendLine(GameViewportScript.Install);
        sb.AppendLine(GameInputAlignmentScript.Install);
        sb.AppendLine(@"
" );
        sb.AppendLine(GameIdentityScript.Install);
        sb.AppendLine(@"
    // 实时上报打小抄与锦囊袋激活的运行版本，支持重载后即时同步
    (function reportRuntimeVersions() {
        try {
            const documentToken = window.__JND_REPORT_TOKEN;
            const runningDxc = " + JsonSerializer.Serialize(daxiaochao.Version) + @";
            function report(component, version) {
                if (version && documentToken) window.chrome.webview.postMessage({
                    type: 'runtime-version-report', documentToken, component, version: String(version)
                });
            }
            function reportActualRuntime() {
                if (components.runtime) report('jinnangdai', window.__JND_RUNTIME_OWNER?.version
                    || window.__JND_BOOTSTRAP?.currentRuntimeVersion);
            }
            if (components.daxiaochao) report('daxiaochao', runningDxc);
            reportActualRuntime();

            if (!window.__JND_VERSION_SUBSCRIBED && window.__JND_BOOTSTRAP && typeof window.__JND_BOOTSTRAP.subscribeUpdateState === 'function') {
                window.__JND_VERSION_SUBSCRIBED = true;
                window.__JND_BOOTSTRAP.subscribeUpdateState(function(st) {
                    // ready only means downloaded; never promote nextVersion to running.
                    if (st && st.phase === 'applied') reportActualRuntime();
                });
            }
        } catch (_) {}
    })();
    if (__jndEnhancementOk) window.__JND_ENHANCEMENTS_APPLIED = true;
    return { ok: __jndEnhancementOk, errors, failedComponents, initialized: Object.keys(components).filter(id => components[id] === true) };
    } finally {
        window.__JND_ENHANCEMENTS_IN_PROGRESS = false;
    }
})();");

        return sb.ToString();
    }

    /// <summary>生成无需重载页面即可切换游戏画布适配状态的脚本。</summary>
    public string BuildGameViewportModeScript(GameViewportMode mode, double viewportScale = 1.0, bool? handlesVisible = null, long revision = 0)
    {
        string value = JsonSerializer.Serialize(Enum.IsDefined(mode) ? mode.ToString() : "Disabled");
        string scale = JsonSerializer.Serialize(GameViewportFit.NormalizeScale(viewportScale));
        return $@"(function() {{
    const mode = {value};
    const scale = {scale};
    const revision = {JsonSerializer.Serialize(revision)};
    const visible = {JsonSerializer.Serialize(handlesVisible ?? SettingsService.Instance.Current.GameViewportHandlesVisible)};
    if (revision < (window.__JND_GAME_VIEWPORT_REVISION ?? -1)) return mode;
    window.__JND_GAME_VIEWPORT_REVISION = revision;
    window.__JND_GAME_VIEWPORT_HANDLES_VISIBLE = visible;
    const controller = window.__JND_GAME_VIEWPORT_FIT_CONTROLLER;
    if (controller && typeof controller.setMode === 'function') {{
        if (typeof controller.setScale === 'function') controller.setScale(scale);
        controller.setHandlesVisible?.(visible);
        controller.setMode(mode);
    }} else {{
        window.__JND_GAME_VIEWPORT_FIT_PENDING_MODE = mode;
        window.__JND_GAME_VIEWPORT_FIT_PENDING_SCALE = scale;
    }}
    return mode;
}})();";
    }

    public string BuildGameViewportRefreshScript() =>
        "window.__JND_GAME_VIEWPORT_FIT_CONTROLLER?.refresh?.();";

    public string BuildGameViewportHandlesScript(bool visible) =>
        "(function(){const visible=" + JsonSerializer.Serialize(visible) +
        ";if(window.__JND_GAME_VIEWPORT_REVISION===undefined){window.__JND_GAME_VIEWPORT_HANDLES_VISIBLE=visible;window.__JND_GAME_VIEWPORT_FIT_CONTROLLER?.setHandlesVisible?.(visible);}})();";

    public string BuildGameViewportFitScaleScript(double viewportScale)
    {
        string scale = JsonSerializer.Serialize(GameViewportFit.NormalizeScale(viewportScale));
        return $@"(function() {{
    const scale = {scale};
    const controller = window.__JND_GAME_VIEWPORT_FIT_CONTROLLER;
    if (controller && typeof controller.setScale === 'function') controller.setScale(scale);
    else window.__JND_GAME_VIEWPORT_FIT_PENDING_SCALE = scale;
    return scale;
}})();";
    }
}
