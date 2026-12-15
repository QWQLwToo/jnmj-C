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
    private readonly string _unifiedLoginCode;
    private readonly string _daxiaochaoCode;
    private readonly RuntimePayloadStore _runtimeStore;
    private readonly Func<JsonElement, bool> _runtimeCacheValidator;
    private readonly object _selectionGate = new();
    private readonly ScriptBundleCache _bundles = new();
    private string? _bundleGeneration;
    private JsonElement? _preparedRecord;
    private string? _cachedRuntimeCode;
    private string? _preparedSource;
    private string? _preparedCode;
    private string PrepareRuntime(string source)
    {
        lock (_selectionGate)
        {
            if (ReferenceEquals(source, _preparedSource)) return _preparedCode!;
            _preparedSource = source;
            return _preparedCode = RuntimeCompatibilityPolicy.Prepare(source);
        }
    }
    private readonly BuiltInPluginPayloadStore _builtInPluginStore;
    private readonly string _runtimeVersion = "1.8.1";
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
            if (_lastSnapshot is { } previous && ReferenceEquals(runtime.Code, previous.RuntimeCode) && ReferenceEquals(small.Code, previous.DaxiaochaoCode)) return previous;
            static string Hash(string code) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant();
            return _lastSnapshot = new(runtime.Code, runtime.Version, runtime.Version == _runtimeVersion ? "bundled" : "cache", runtime.Hash,
                small.Code, small.Version, small.Version == _daxiaochaoVersion ? "bundled" : "cache", Hash(small.Code), Hash(runtime.Code));
        }
    }

    internal JsonElement? ReadRuntimeCache() => _runtimeStore.Load();
    internal void CommitRuntimeCache(JsonElement record)
    {
        _runtimeStore.Commit(record);
        InvalidateBundles();
    }

    internal void InvalidateBundles()
    {
        lock (_selectionGate) { _bundles.Clear(); _bundleGeneration = null; }
    }

    internal void ConfigureSessionCache(Jinnangdai.Common.Runtime.SessionCacheManager? sessionCache)
        => _bundles.ConfigureSessionCache(sessionCache);

    private string? _bundledRuntimeHash;
    private (string Code, string Version, string Hash) SelectRuntime()
    {
        var cached = _runtimeStore.Load(_runtimeCacheValidator);
        if (cached is { } record && RuntimePayloadStore.IsNewer(record.GetProperty("version").GetString()!, _runtimeVersion))
        {
            lock (_selectionGate)
            {
                if (_preparedRecord == null || !_preparedRecord.Value.Equals(record))
                {
                    _preparedRecord = record;
                    _cachedRuntimeCode = record.GetProperty("code").GetString()!;
                }
                return (PrepareRuntime(_cachedRuntimeCode!), record.GetProperty("version").GetString()!, record.GetProperty("sha256").GetString()!);
            }
        }
        return (PrepareRuntime(_runtimeCode), _runtimeVersion, _bundledRuntimeHash ??= Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(_runtimeCode))).ToLowerInvariant());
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
            var payloadMap = Jinnangdai.Common.Security.PayloadArchiveHelper.DecryptAndLoadPayload(
                Jinnangdai.Common.Security.ResourceAssemblyLoader.ReadEncrypted(baseDirectory, "Payload"));
            _runtimeCode = payloadMap.GetValueOrDefault("jinnangdai.runtime.js", "");
            _unifiedLoginCode = payloadMap.GetValueOrDefault("unified-login.user.js", "");
            _daxiaochaoCode = payloadMap.GetValueOrDefault("daxiaochao.user.js", "");
            if (string.IsNullOrEmpty(_runtimeCode) || string.IsNullOrEmpty(_unifiedLoginCode) || string.IsNullOrEmpty(_daxiaochaoCode))
                throw new InvalidDataException("资源组件缺少必需脚本，请修复安装。");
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
    public string BuildBootstrapScript(int slot, string currentEntryId, IEnumerable<PluginMeta>? activePlugins = null, string? providerId = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine(GameAdBlockPolicy.BuildDocumentScript());
        sb.AppendLine(CredentialFormBridge.Build(currentEntryId, slot));
        string hostChannel = EntriesManager.GetEntryById(currentEntryId)?.HostChannel ?? currentEntryId;
        var runtime = (Version: _runtimeVersion, Source: "bundled");

        // 获取当前槽位的同步本地存储初始快照
        var initialStore = CoreApp.Current?.GmStorage.GetAll(slot, "unified-login") ?? new Dictionary<string, object?>();
        string initialStoreJson = JsonSerializer.Serialize(initialStore);
        bool enableDaxiaochao = !SettingsService.Instance.Current.DisabledPlugins.Contains("daxiaochao");

        sb.AppendLine(@"
(function() {
    // 保护：同上下文中仅初始化一次基础桥接
    if (window.__JND_BOOTSTRAP_INITIALIZED) return;
    window.__JND_BOOTSTRAP_INITIALIZED = true;

    // DocumentCreated also runs before <html> exists in channel iframes.
    function mountStyle(style) {
        const mount = () => {
            const parent = document.head || document.documentElement;
            if (!parent) return false;
            parent.appendChild(style);
            return true;
        };
        if (!mount()) {
            const observer = new MutationObserver(() => {
                if (mount()) observer.disconnect();
            });
            observer.observe(document, { childList: true, subtree: true });
        }
        return style;
    }

    // 1. 注入宿主环境事实源
    window.__JND_HOST = {
        kind: 'micro',
        shell: 'WinUI3',
        shellVersion: " + JsonSerializer.Serialize(ClientVersionInfo.RawVersion) + @",
        engine: 'WebView2',
        channel: " + JsonSerializer.Serialize(hostChannel) + @",
        preferredProvider: " + JsonSerializer.Serialize(providerId) + @",
        slot: " + slot + @"
    };

    // 2. 内存级 Base64 管道：无缝拦截 Blob 图片生成并导出 Data URL，消除离屏渲染与 Canvas 截图盲区
    window.__JND_LAST_QR_DATA_URL = '';
    const _origCreateObjectURL = URL.createObjectURL;
    URL.createObjectURL = function(blob) {
        const url = _origCreateObjectURL.call(URL, blob);
        try {
            if (blob && blob.type && (blob.type.indexOf('image') >= 0 || blob.type.indexOf('svg') >= 0)) {
                const requestId = activeLoginRequestId;
                const reader = new FileReader();
                reader.onload = function() {
                    if (requestId !== activeLoginRequestId) return;
                    if (typeof reader.result === 'string' && reader.result.startsWith('data:image')) {
                        window.__JND_LAST_QR_DATA_URL = reader.result;
                        if (typeof window.__JND_FORCE_QR_NOTIFY === 'function') {
                            window.__JND_FORCE_QR_NOTIFY();
                        }
                    }
                };
                reader.readAsDataURL(blob);
            }
        } catch (_) {}
        return url;
    };

    // 落地页广告与全屏背景视频优化样式裁剪 (landingTrimCss)
    (function injectLandingTrim() {
        const host = String(window.location.hostname || '').toLowerCase();
        let trimCss = '';
        if (host.includes('4399')) {
            trimCss = '.wg-ad{display:none!important}';
        } else if (host.includes('sanguosha.com')) {
            trimCss = '.down-banner,.game12-tips{display:none!important}html:has(#sgsBgVideo){height:100%}body:has(#sgsBgVideo){min-height:100%;background-size:cover!important;background-position:center!important}';
        }
        if (trimCss) {
            const el = document.createElement('style');
            el.id = 'jnd-landing-trim';
            el.textContent = trimCss;
            mountStyle(el);
        }
    })();

    if (location.hostname === 'my.4399.com' && /^\/yxsgs\/?$/.test(location.pathname)) {
        let tries = 0;
        const timer = setInterval(() => {
            const user = document.querySelector('.my_unlogin');
            const api = window.UniLogin;
            if (user && api && typeof api.showPopupLogin === 'function') {
                clearInterval(timer);
                if (user.offsetWidth || user.offsetHeight) api.showPopupLogin('', '', true);
            } else if (++tries > 60) clearInterval(timer);
        }, 250);
    }

    // 2. 注入锦囊袋运行时 Bootstrap 契约桥接
    let lastUpdateState = { phase: 'idle', currentVersion: window.__JND_COMPONENT_SNAPSHOT?.runtimeVersion || " + JsonSerializer.Serialize(runtime.Version) + @" };
    let automaticUpdatesEnabled = " + JsonSerializer.Serialize(SettingsService.Instance.Current.AutoUpdateBuiltInPlugins) + @";
    let manualUpdateRequest = false;
    let checkedRuntimeMetadata = null;
    const stateListeners = new Set();
    const updateCallbacks = new Map();
    let updateSeq = 0, updateClient = null;
    function updateRpc(operation, payload) {
        return new Promise((resolve, reject) => {
            const requestId = ++updateSeq;
            const timer = setTimeout(() => { updateCallbacks.delete(requestId); reject(new Error('更新宿主响应超时')); }, 20000);
            updateCallbacks.set(requestId, { resolve, reject, timer });
            window.chrome.webview.postMessage({ type: 'jnd-runtime-cache', requestId, operation, payload });
        });
    }
    window.chrome.webview.addEventListener('message', event => {
        const msg = event.data;
        if (msg?.type === 'jnd-plugin-auto-update-policy') { automaticUpdatesEnabled = !!msg.enabled; return; }
        if (msg?.type !== 'jnd-runtime-cache-result') return;
        const pending = updateCallbacks.get(msg.requestId);
        if (!pending) return;
        updateCallbacks.delete(msg.requestId); clearTimeout(pending.timer);
        if (msg.error) pending.reject(new Error(msg.error)); else pending.resolve(msg.value);
    });
    function fetchUpdate(url, binary) {
        if (!automaticUpdatesEnabled && !manualUpdateRequest) return Promise.reject(new Error('自动更新已关闭'));
        return new Promise((resolve, reject) => window.GM_xmlhttpRequest({
            url, timeout: 12000, anonymous: true, responseType: binary ? 'arraybuffer' : 'text',
            onload: response => {
                if (response.status !== 200) { reject(new Error('HTTP ' + response.status)); return; }
                try {
                    if (binary) { resolve(new Uint8Array(response.response)); return; }
                    const metadata = JSON.parse(response.responseText);
                    const required = metadata.minimum?.shell;
                    const actual = window.__JND_HOST.shellVersion;
                    const versionParts = value => String(value).match(/^v?(\d+)\.(\d+)\.(\d+)(?:-([0-9A-Za-z.-]+))?$/);
                    const minimum = required ? versionParts(required) : null, current = versionParts(actual);
                    if (required && (!minimum || !current || minimum.slice(1,4).some((part,index) =>
                        Number(part) > Number(current[index+1]) && minimum.slice(1,index+1).every((prefix,prefixIndex) => Number(prefix) === Number(current[prefixIndex+1]))) ||
                        minimum.slice(1,4).every((part,index) => Number(part) === Number(current[index+1])) && !minimum[4] && !!current[4]))
                        throw new Error('此版本需要客户端 ' + required + ' 或更高版本（当前 ' + actual + '）');
                    checkedRuntimeMetadata = metadata;
                    resolve(metadata);
                }
                catch (error) { reject(error); }
            },
            onerror: error => reject(new Error(error.error || '更新网络请求失败')),
            onabort: () => reject(new Error('更新请求已取消')),
            ontimeout: () => reject(new Error('更新请求超时'))
        }));
    }
    function getUpdateClient() {
        if (updateClient) return updateClient;
        const core = window.__JND_UPDATE_CORE;
        if (!core?.createUpdateClient) throw new Error('锦囊袋尚未就绪，请稍后重试');
        updateClient = core.createUpdateClient({
            metadataUrl: 'https://sh-sgs.net/script/jinnangdai.version.json', channel: 'stable',
            currentVersion: window.__JND_COMPONENT_SNAPSHOT?.runtimeVersion || " + JsonSerializer.Serialize(runtime.Version) + @",
            adapter: {
                fetchMetadata: url => fetchUpdate(url, false),
                fetchRuntime: url => fetchUpdate(url, true),
                sha256: bytes => {
                    let raw = '';
                    for (let i = 0; i < bytes.length; i += 32768) raw += String.fromCharCode(...bytes.subarray(i, i + 32768));
                    return updateRpc('sha256', btoa(raw));
                },
                getCachedRuntime: () => updateRpc('read', null),
                commitRuntime: record => updateRpc('commit', { ...record, minimum: checkedRuntimeMetadata?.minimum }),
                reloadGame: async () => { location.reload(); return true; },
                onStateChange: state => {
                    lastUpdateState = state;
                    for (const cb of stateListeners) { try { cb(state); } catch (_) {} }
                }
            }
        });
        return updateClient;
    }
    window.__JND_BOOTSTRAP = {
        kind: 'webview2',
        metadataUrl: 'https://sh-sgs.net/script/jinnangdai.version.json',
        get currentRuntimeVersion() { return window.__JND_COMPONENT_SNAPSHOT?.runtimeVersion || " + JsonSerializer.Serialize(runtime.Version) + @"; },
        get currentRuntimeSource() { return window.__JND_COMPONENT_SNAPSHOT?.runtimeSource || 'bundled'; },
        getUpdateState: function() { return lastUpdateState; },
        subscribeUpdateState: function(cb) {
            if (typeof cb !== 'function') return function() {};
            stateListeners.add(cb);
            if (lastUpdateState) cb(lastUpdateState);
            return function() { stateListeners.delete(cb); };
        },
        checkMetadata: async function() { manualUpdateRequest = true; try { return await getUpdateClient().checkMetadata(); } finally { manualUpdateRequest = false; } },
        downloadUpdate: async function() { manualUpdateRequest = true; try { return await getUpdateClient().downloadUpdate(); } finally { manualUpdateRequest = false; } },
        reloadGame: async function() { return getUpdateClient().reloadGame(); }
    };

    // 3. 注入 Greasemonkey / Tampermonkey 完整垫片
    const gmStore = location.origin === 'https://web.sanguosha.com' ? " + initialStoreJson + @" : {};
    const gmCallbacks = new Map();
    let gmReqId = 1;
    const gmDocumentId = crypto.randomUUID();
    let activeLoginRequestId = 0;
    let activeLoginRequestProvider = '';
    let activeWebUrlRequestId = 0;

    window.chrome.webview.addEventListener('message', function(event) {
        const msg = event.data;
        if (!msg || typeof msg !== 'object') return;

        if (msg.type === 'jnd-gm-xhr-response') {
            const cb = gmCallbacks.get(msg.reqId);
            if (!cb) return;

            const res = { ...msg.payload, readyState: 4, context: cb.context };
            res.response = res.responseText;
            try {
            if (res.kind === 'load' && typeof cb.onload === 'function') {
                if (res.responseBase64) {
                    const binaryString = atob(res.responseBase64);
                    const len = binaryString.length;
                    const bytes = new Uint8Array(len);
                    for (let i = 0; i < len; i++) {
                        bytes[i] = binaryString.charCodeAt(i);
                    }
                    res.response = bytes.buffer;
                }
                cb.onload(res);
            } else if (res.kind === 'error' && typeof cb.onerror === 'function') {
                cb.onerror(res);
            } else if (res.kind === 'abort' && typeof cb.onabort === 'function') {
                cb.onabort(res);
            } else if (res.kind === 'timeout' && typeof cb.ontimeout === 'function') {
                cb.ontimeout(res);
            }
            } finally { gmCallbacks.delete(msg.reqId); }
        } else if (msg.type === 'jnd-login-start') {
            window.__JND_LAST_QR_DATA_URL = '';
            activeWebUrlRequestId = 0;
            activeLoginRequestId = Number(msg.requestId) || 0;
            activeLoginRequestProvider = String(msg.provider || '');
            if (typeof window.__JND_START_LOGIN_REQUEST === 'function') {
                window.__JND_START_LOGIN_REQUEST({ provider: activeLoginRequestProvider, requestId: activeLoginRequestId, resume: msg.resume === true });
            } else {
                window.__JND_PENDING_LOGIN_REQUEST = { provider: activeLoginRequestProvider, requestId: activeLoginRequestId, resume: msg.resume === true };
                window.__JND_PENDING_LOGIN_PROVIDER = activeLoginRequestProvider;
            }
        } else if (msg.type === 'jnd-login-cancel') {
            if (!msg.requestId || Number(msg.requestId) === activeWebUrlRequestId) {
                try { window.__JND_UNIFIED_LOGIN?.cancelWeb?.(Number(msg.requestId) || 0); } catch (_) {}
                activeWebUrlRequestId = 0;
            }
            if (!msg.requestId || Number(msg.requestId) === activeLoginRequestId) {
                activeLoginRequestId = 0;
                activeLoginRequestProvider = '';
                window.__JND_LAST_QR_DATA_URL = '';
                window.__JND_PENDING_LOGIN_REQUEST = null;
                if (typeof window.__JND_CANCEL_LOGIN_REQUEST === 'function') {
                    window.__JND_CANCEL_LOGIN_REQUEST(Number(msg.requestId) || 0);
                }
            }
            if (typeof window.__JND_CANCEL_LOGIN_REQUEST !== 'function' &&
                window.__JND_UNIFIED_LOGIN && typeof window.__JND_UNIFIED_LOGIN.cancel === 'function') {
                try { window.__JND_UNIFIED_LOGIN.cancel(); } catch (_) {}
            }
        } else if (msg.type === 'jnd-login-bridge-ping') {
            const generation = Number(msg.generation) || 0;
            if (generation > 0) window.__JND_BRIDGE_GENERATION = generation;
            if (window.__JND_UNIFIED_LOGIN_BRIDGE_ATTACHED && generation > 0) {
                try {
                    window.chrome.webview.postMessage({ type: 'jnd-login-bridge-ready', slot: " + slot + @", generation: generation });
                } catch (_) {}
            }
        } else if (msg.type === 'jnd-login-web-url' || msg.type === 'jnd-login-get-web-url') {
            const provider = msg.provider;
            const reqId = msg.reqId || msg.requestId || 0;
            activeWebUrlRequestId = Number(reqId) || 0;
            window.__JND_SET_WEB_SESSION_REQUEST?.({ provider, requestId: Number(reqId) || 0 });
            if (window.__JND_UNIFIED_LOGIN && typeof window.__JND_UNIFIED_LOGIN.webURL === 'function') {
                Promise.resolve().then(() => window.__JND_UNIFIED_LOGIN.webURL(provider, Number(reqId) || 0))
                    .then(url => {
                        window.__JND_NOTIFY_LOGIN_SESSION?.();
                        window.chrome.webview.postMessage({
                            type: 'jnd-login-web-url-result',
                            slot: " + slot + @",
                            reqId: reqId,
                            provider: provider,
                            url: String(url || ''),
                            error: null
                        });
                    }, err => {
                        window.__JND_NOTIFY_LOGIN_SESSION?.();
                        window.chrome.webview.postMessage({
                            type: 'jnd-login-web-url-result',
                            slot: " + slot + @",
                            reqId: reqId,
                            provider: provider,
                            url: null,
                            error: String(err?.message || err || 'WEB_URL_FAILED')
                        });
                    });
            } else {
                window.chrome.webview.postMessage({
                    type: 'jnd-login-web-url-result',
                    slot: " + slot + @",
                    reqId: reqId,
                    provider: provider,
                    url: null,
                    error: 'BRIDGE_NOT_READY'
                });
            }
        } else if (msg.type === 'jnd-login-web-finish') {
            const provider = msg.provider;
            const result = msg.web || msg.result || {};
            const webRequestId = activeWebUrlRequestId;
            activeWebUrlRequestId = 0;
            activeLoginRequestId = Number(msg.requestId) || activeLoginRequestId;
            activeLoginRequestProvider = String(provider || activeLoginRequestProvider || '');
            if (typeof window.__JND_SET_LOGIN_REQUEST === 'function') {
                window.__JND_SET_LOGIN_REQUEST({ provider: activeLoginRequestProvider, requestId: activeLoginRequestId });
            }
            if (window.__JND_UNIFIED_LOGIN && typeof window.__JND_UNIFIED_LOGIN.webFinish === 'function') {
                try { window.__JND_UNIFIED_LOGIN.webFinish(provider, result, webRequestId); } catch (_) {}
            }
        } else if (msg.type === 'jnd-landing-game-started') {
            window.__JND_STOP_LANDING_FIT?.();
        }
    });

    window.unsafeWindow = window;

    window.GM_xmlhttpRequest = function(details) {
        const reqId = gmDocumentId + ':req_' + (gmReqId++);
        gmCallbacks.set(reqId, details);

        window.chrome.webview.postMessage({
            type: 'gm-xhr',
            slot: " + slot + @",
            reqId: reqId,
            details: {
                method: details.method || 'GET',
                url: details.url,
                headers: { 'User-Agent': navigator.userAgent, ...(details.headers || {}) },
                data: details.data == null ? null : String(details.data),
                timeout: details.timeout || 20000,
                redirect: details.redirect,
                anonymous: Boolean(details.anonymous),
                cookie: details.cookie,
                cookieScope: details.cookieScope,
                responseType: details.responseType || 'text'
            }
        });

        return {
            abort: function() {
                window.chrome.webview.postMessage({
                    type: 'gm-xhr-abort',
                    reqId: reqId
                });
            }
        };
    };

    window.GM_getValue = function(key, defaultValue) {
        const k = String(key);
        if (k in gmStore) {
            const v = gmStore[k];
            return (v && typeof v === 'object') ? JSON.parse(JSON.stringify(v)) : v;
        }
        try {
            const s = sessionStorage.getItem('__jnd_gm_' + k);
            if (s !== null) return JSON.parse(s);
        } catch (_) {}
        return defaultValue;
    };
    window.GM_setValue = function(key, value) {
        const k = String(key);
        gmStore[k] = value;
        try {
            sessionStorage.setItem('__jnd_gm_' + k, JSON.stringify(value));
        } catch (_) {}
        window.chrome.webview.postMessage({
            type: 'gm-store-set',
            slot: " + slot + @",
            key: k,
            value: value
        });
    };
    window.GM_deleteValue = function(key) {
        const k = String(key);
        delete gmStore[k];
        try {
            sessionStorage.removeItem('__jnd_gm_' + k);
        } catch (_) {}
        window.chrome.webview.postMessage({
            type: 'gm-store-delete',
            slot: " + slot + @",
            key: k
        });
    };
    window.GM_listValues = function() {
        return Object.keys(gmStore);
    };
    window.GM_addStyle = function(css) {
        const style = document.createElement('style');
        style.textContent = css;
        return mountStyle(style);
    };
    window.GM_setClipboard = function(text) {
        if (navigator.clipboard && navigator.clipboard.writeText) {
            navigator.clipboard.writeText(text);
        }
    };

    // 4. 路由精准判断：登录页与游戏主文档
    function isGameDocument() {
        try {
            const u = new URL(location.href);
            const host = u.hostname.toLowerCase();
            const path = u.pathname.toLowerCase();
            const official = /(^|\.)sanguosha\.com$/i.test(host) && /\/(?:x|10|10th)\/pc(?:\/|$)/i.test(path);
            const game4399 = /(^|\.)(?:4399iw\d*|iwan4399)\.com$/i.test(host) && /\/yxxsgs(?:\/|$)/i.test(path);
            const qqGame = /(^|\.)qqopenapp\.com$/i.test(host) && /\/pc\/qqLobby_index\.php/i.test(path);
            const baiduGame = /(^|\.)wan\.baidu\.com$/i.test(host) && path === '/game' && /gameId=19793616/.test(u.search);
            const game360 = /(^|\.)sgsszn\.wan\.360\.cn$/i.test(host) && path === '/game_login.php';
            return official || game4399 || qqGame || baiduGame || game360;
        } catch (_) {}
        return false;
    }
    window.__JND_IS_GAME_DOCUMENT = isGameDocument;

    function isLoginPage() {
        try {
            const u = new URL(location.href);
            if (window !== window.top || u.origin !== 'https://web.sanguosha.com') return false;
            return ['/login/index.html', '/login/x/index', '/10/pc/index.php', '/10/pc/bilibiliWD_index.php'].includes(u.pathname);
        } catch (_) {}
        return false;
    }

    // 5. 拦截小抄面板的 #checkUpdate 按钮唤起原生更新窗口
    document.addEventListener('click', function(event) {
        const btn = event.target instanceof Element ? event.target.closest('#checkUpdate') : null;
        if (!btn) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        try {
            window.chrome.webview.postMessage({ type: 'open-settings-updates' });
        } catch (_) {}
    }, true);

    // 6. 针对登录页的处理
    if (isLoginPage()) {
        // 网络超时弹窗拦截与 1600x900 自适应缩放
        try {
            const nativeAlert = window.alert;
            window.alert = function(msg) {
                if (/^请求(超时|出错)，请稍后再试$/.test(String(msg || '').trim())) {
                    console.warn('[JND-GUARD] 拦截落地页网络超时弹窗: ' + msg);
                    return;
                }
                nativeAlert.call(window, msg);
            };
        } catch (_) {}

        if (['/login/x/index', '/login/index.html'].includes(location.pathname)) {
            const style = document.createElement('style');
            style.id = 'jnd-landing-fit';
            const hide = 'html,body{overflow:hidden!important}::-webkit-scrollbar{display:none!important;width:0!important;height:0!important}';
            style.textContent = hide;
            mountStyle(style);
            let stopped = false, timer = null;
            const fit = () => {
                if (stopped || !document.documentElement || !window.innerWidth || !window.innerHeight) return;
                const stage = document.querySelector('.container');
                const width = stage?.offsetWidth || 1600, height = stage?.offsetHeight || 900;
                const scale = Math.min(1, window.innerWidth / width, window.innerHeight / height);
                const stageFit = scale < 0.999
                    ? '.container,.video-bg,.bg-ani{transform:scale(' + scale + ')!important;transform-origin:center center!important}'
                    : '';
                style.textContent = hide + stageFit;
            };
            const schedule = () => { clearTimeout(timer); timer = setTimeout(fit, 80); };
            window.__JND_STOP_LANDING_FIT = () => {
                stopped = true;
                clearTimeout(timer);
                window.removeEventListener('resize', schedule);
                window.removeEventListener('load', schedule);
                document.removeEventListener('DOMContentLoaded', schedule);
                style.textContent = '';
            };
            window.addEventListener('resize', schedule);
            window.addEventListener('load', schedule);
            document.addEventListener('DOMContentLoaded', schedule);
            setTimeout(fit, 500); setTimeout(fit, 2000);
        }




");

        // 注入统一登录器脚本
        if (!string.IsNullOrEmpty(_unifiedLoginCode))
        {
            sb.AppendLine(@"
        try {
" + _unifiedLoginCode + @"
        } catch (e) {
            console.error('[JND-MICRO] 统一登录器注入失败: ', e);
        }

        // 扫码器与 C# 宿主双向桥接：订阅与轮询 __JND_UNIFIED_LOGIN 状态变更并上报给 C#
        (function connectUnifiedLoginBridge() {
            let attached = false;
            let lastStateKey = '';
            let currentRequest = null;
            let pendingRequest = null;
            let draining = false;
            let accepting = false;
            let revision = 0;
            let lastSessionKey = '';
            let sessionRequest = null;
            let sessionScope = 'login';

            function postSession(session) {
                if (!sessionRequest || !session || typeof session !== 'object') return;
                if (session.providerId && session.providerId !== sessionRequest.provider) return;
                // Construct, never spread, the ordinary UI DTO. QR and secrets
                // remain exclusively on their existing restricted channels.
                const safe = {
                    schemaVersion: 1, generation: Number.isSafeInteger(session.generation) ? session.generation : 0,
                    providerId: session.providerId || null,
                    phase: ['idle', 'working', 'ready', 'failed'].includes(session.phase) ? session.phase : 'failed',
                    stage: /^[a-z_0-9-]{0,64}$/.test(session.stage || '') ? session.stage || '' : '',
                    progress: null, canCancel: session.canCancel === true, canRetry: session.canRetry === true,
                    errorCode: /^[A-Z][A-Z_0-9-]{0,79}$/.test(session.errorCode || '') ? session.errorCode : null,
                    message: session.phase === 'failed' ? '登录未完成，请重试' : session.phase === 'ready' ? '登录成功' : ''
                };
                const key = JSON.stringify(safe);
                if (key === lastSessionKey) return;
                lastSessionKey = key;
                try { window.chrome.webview.postMessage({type: 'jnd-login-session', slot: " + slot + @",
                    requestScope: sessionScope, requestId: sessionRequest.requestId, requestProvider: sessionRequest.provider,
                    documentGeneration: Number(window.__JND_BRIDGE_GENERATION) || 0, session: safe}); } catch (_) {}
            }

            function postState(state) {
                if (!accepting || !currentRequest || !state || typeof state !== 'object') return;
                if (state.provider && state.provider !== currentRequest.provider) return;
                try {
                    const cloned = { ...state };
                    if (!cloned.qr && window.__JND_LAST_QR_DATA_URL) {
                        cloned.qr = window.__JND_LAST_QR_DATA_URL;
                    }
                    window.chrome.webview.postMessage({
                        type: 'jnd-login-state',
                        slot: " + slot + @",
                        requestId: currentRequest.requestId,
                        requestProvider: currentRequest.provider,
                        state: cloned,
                        provider: cloned.provider || null,
                        stage: cloned.stage || '',
                        qr: cloned.qr || '',
                        text: cloned.text || '',
                        error: cloned.error || null
                    });
                } catch (_) {}
            }

            window.__JND_FORCE_QR_NOTIFY = function() {
                try {
                    const bridge = window.__JND_UNIFIED_LOGIN;
                    if (bridge && typeof bridge.get === 'function') {
                        postState(bridge.get());
                    }
                } catch (_) {}
            };

            async function drainRequests() {
                const bridge = window.__JND_UNIFIED_LOGIN;
                if (draining || !bridge || typeof bridge.start !== 'function') return;
                draining = true;
                try {
                    while (pendingRequest) {
                        const request = pendingRequest;
                        pendingRequest = null;
                        const ownRevision = revision;
                        accepting = false;
                        try { bridge.cancel(); } catch (_) {}
                        const deadline = Date.now() + 2500;
                        while (bridge.get && bridge.get().busy && ownRevision === revision && Date.now() < deadline) {
                            await new Promise(resolve => setTimeout(resolve, 100));
                        }
                        if (ownRevision !== revision) continue;

                        currentRequest = request;
                        sessionRequest = request;
                        sessionScope = 'login';
                        lastSessionKey = '';
                        activeLoginRequestId = request.requestId;
                        activeLoginRequestProvider = request.provider;
                        accepting = true;
                        window.__JND_LAST_QR_DATA_URL = '';
                        if (bridge.get?.().busy) {
                            postState({ provider: request.provider, stage: 'error', error: { code: 'LOGIN_CANCEL_TIMEOUT', message: '旧登录请求未能结束，请重试或重新打开此标签页。' } });
                            continue;
                        }
                        try {
                            const started = request.resume && typeof bridge.resume === 'function' ? bridge.resume(request.provider) : bridge.start(request.provider);
                            if (started && typeof started.catch === 'function') {
                                started.catch(error => {
                                    if (currentRequest !== request) return;
                                    postState({ provider: request.provider, stage: 'error', error: { code: 'LOGIN_START_FAILED', message: String(error?.message || error) } });
                                });
                            }
                        } catch (error) {
                            postState({ provider: request.provider, stage: 'error', error: { code: 'LOGIN_START_FAILED', message: String(error?.message || error) } });
                        }
                    }
                } finally {
                    draining = false;
                    if (pendingRequest) void drainRequests();
                }
            }

            window.__JND_START_LOGIN_REQUEST = function(request) {
                revision++;
                pendingRequest = request;
                void drainRequests();
            };
            window.__JND_CANCEL_LOGIN_REQUEST = function(requestId) {
                if (requestId && currentRequest && Number(requestId) !== currentRequest.requestId) return;
                revision++;
                pendingRequest = null;
                try { window.__JND_UNIFIED_LOGIN?.cancel?.(); } catch (_) {}
                postSession(window.__JND_UNIFIED_LOGIN?.getSession?.());
                accepting = false;
                currentRequest = null;
                if (!requestId || sessionRequest?.requestId === Number(requestId)) { sessionRequest = null; sessionScope = 'login'; }
            };
            window.__JND_SET_WEB_SESSION_REQUEST = function(request) {
                if (!request || !Number.isInteger(request.requestId) || request.requestId <= 0 || typeof request.provider !== 'string') return;
                sessionRequest = request;
                sessionScope = 'web';
                lastSessionKey = '';
                postSession(window.__JND_UNIFIED_LOGIN?.getSession?.());
            };
            window.__JND_NOTIFY_LOGIN_SESSION = function() {
                postSession(window.__JND_UNIFIED_LOGIN?.getSession?.());
            };
            window.__JND_SET_LOGIN_REQUEST = function(request) {
                revision++;
                pendingRequest = null;
                currentRequest = request;
                sessionRequest = request;
                sessionScope = 'login';
                lastSessionKey = '';
                activeLoginRequestId = request.requestId;
                activeLoginRequestProvider = request.provider;
                accepting = Boolean(request.requestId && request.provider);
            };

            function attach() {
                const bridge = window.__JND_UNIFIED_LOGIN;
                if (!bridge || attached) return Boolean(bridge);
                attached = true;

                window.__JND_UNIFIED_LOGIN_BRIDGE_ATTACHED = true;
                const generation = Number(window.__JND_BRIDGE_GENERATION) || 0;
                if (generation > 0) {
                    try {
                        window.chrome.webview.postMessage({
                            type: 'jnd-login-bridge-ready',
                            slot: " + slot + @",
                            generation: generation
                        });
                    } catch (_) {}
                }

                if (typeof bridge.subscribe === 'function') {
                    try {
                        unsubscribe = bridge.subscribe(function(state) {
                            postState(state);
                        });
                    } catch (_) {}
                }
                if (typeof bridge.subscribeSession === 'function') {
                    try { unsubscribeSession = bridge.subscribeSession(postSession); } catch (_) {}
                }

                if (typeof bridge.get === 'function') {
                    stateTimer = setInterval(function() {
                        try {
                            const s = bridge.get();
                            postSession(bridge.getSession?.());
                            if (s) {
                                const qrVal = s.qr || window.__JND_LAST_QR_DATA_URL || '';
                                const key = String(s.stage || '') + '|' + qrVal + '|' + (s.error ? (s.error.code || '') : '');
                                if (key !== lastStateKey) {
                                    lastStateKey = key;
                                    postState(s);
                                }
                            }
                        } catch (_) {}
                    }, 400);
                }

                if (window.__JND_PENDING_LOGIN_REQUEST) {
                    const pending = window.__JND_PENDING_LOGIN_REQUEST;
                    window.__JND_PENDING_LOGIN_REQUEST = null;
                    window.__JND_START_LOGIN_REQUEST(pending);
                }

                return true;
            }

            let unsubscribe = null, unsubscribeSession = null, stateTimer = null;
            addEventListener('pagehide', () => {
                revision++; pendingRequest = null; accepting = false; currentRequest = null; sessionRequest = null; sessionScope = 'login';
                clearInterval(timer); clearInterval(stateTimer);
                try { if (typeof unsubscribe === 'function') unsubscribe(); if (typeof unsubscribeSession === 'function') unsubscribeSession(); bridgeCancel(); } catch (_) {}
            }, { once: true });
            function bridgeCancel() { window.__JND_UNIFIED_LOGIN?.cancel?.(); }
            let tries = 0;
            const timer = setInterval(() => {
                tries++;
                if (attach() || tries > 100) {
                    clearInterval(timer);
                }
            }, 100);
        })();
");
        }

        sb.AppendLine(@"
    }

" );
        sb.AppendLine(LandingIdentityBridge.Build(currentEntryId, slot));
        sb.AppendLine(RuntimeFrameCoordinatorScript.Install);
        sb.AppendLine(GameDocumentScript.Request);
        sb.AppendLine("})();");

        return sb.ToString();
    }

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
        var sb = new StringBuilder();
        sb.AppendLine(GameAdBlockPolicy.BuildDocumentScript());
        string hostChannel = EntriesManager.GetEntryById(currentEntryId)?.HostChannel ?? currentEntryId;
        var runtime = (Code: snapshot.RuntimeCode, Version: snapshot.RuntimeVersion);
        var daxiaochao = (Code: snapshot.DaxiaochaoCode, Version: snapshot.DaxiaochaoVersion);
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
    const errors = [];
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
            errors.push(id + ': ' + String(error?.message || error));
            reportComponent(id, 'failure', operationId);
            console.error('[JND-MICRO] ' + id, error);
        }
    }
    try {
    window.SGSMODULE = window.SGSMODULE || [];
");

        // 注入打小抄一将成名 (必须排在 jinnangdai 之前以初始化 SGSMODULE)
        if (enableDaxiaochao && !string.IsNullOrEmpty(daxiaochao.Code))
        {
            sb.AppendLine("runComponent('daxiaochao', function(console) {\n" + daxiaochao.Code + "\n});");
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
        runComponent('runtime', function(console) {
" + BackgroundBridgeScript.CaptureHostArchitecture + @"
" + runtime.Code + @"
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
    (function installIdentityBridge() {
        if (window.__JND_IDENTITY_BRIDGE_INSTALLED) return;
        window.__JND_IDENTITY_BRIDGE_INSTALLED = true;
        let last = null;
        let stopped = false, subscribed = false, poll = null;
        const releases = [];
        const push = snapshot => {
            if (stopped) return;
            const v = snapshot?.domains?.identity?.value || snapshot?.identity?.value || snapshot?.value || (snapshot && 'selfNickname' in snapshot ? snapshot : null);
            if (!v) return;
            const nickname = String(v.selfNickname || ''), userId = String(v.selfUserId || '');
            const key = `${userId}:${nickname}`;
            if (key === last || (last === null && !nickname && !userId)) return;
            last = key;
            try {
                window.chrome.webview.postMessage({
                    type: 'account-identity',
                    documentToken: window.__JND_REPORT_TOKEN,
                    slot: window.__JND_HOST?.slot || 0,
                    nickname: nickname,
                    userId: userId
                });
            } catch (_) {}
        };
        let tries = 0;
        const timer = setInterval(() => {
            if (stopped) return;
            tries += 1;
            const G = window.__JND;
            if (G && (typeof G.getAccountStatus === 'function' || typeof G.getPlayerState === 'function' ||
                typeof G.onPlayerState === 'function' || typeof G.onAccountStatus === 'function')) {
                clearInterval(timer);
                if (subscribed) return;
                subscribed = true;
                const read = () => {
                    if (stopped) return;
                    try { push(G.getAccountStatus?.()); } catch (_) {}
                    try { push(G.getPlayerState?.()); } catch (_) {}
                };
                for (const name of ['onAccountStatus', 'onPlayerState']) {
                    try {
                        if (typeof G[name] !== 'function') continue;
                        const release = G[name](push);
                        if (typeof release === 'function') releases.push(release);
                        else if (typeof release?.unsubscribe === 'function') releases.push(() => release.unsubscribe());
                        else if (typeof release?.dispose === 'function') releases.push(() => release.dispose());
                    } catch (_) {}
                }
                read();
                // Some runtime versions expose getters without notifications.
                // A small fallback also recovers from a transient getter error.
                poll = setInterval(read, 5000);
            } else if (tries > 240) clearInterval(timer);
        }, 500);
        const stop = event => {
            if (event?.persisted) return;
            stopped = true;
            clearInterval(timer);
            if (poll !== null) clearInterval(poll);
            for (const release of releases.splice(0)) { try { release(); } catch (_) {} }
            removeEventListener('pagehide', stop);
        };
        addEventListener('pagehide', stop);
    })();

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
    return { ok: __jndEnhancementOk, errors };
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
