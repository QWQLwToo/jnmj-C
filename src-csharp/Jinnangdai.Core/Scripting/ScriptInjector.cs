using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Jinnangdai.Common;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Navigation;
using Jinnangdai.Core.Services;

namespace Jinnangdai.Core.Scripting;

public class ScriptInjector
{
    private readonly string _runtimeCode;
    private readonly string _unifiedLoginCode;
    private readonly string _daxiaochaoCode;
    private readonly RuntimePayloadStore _runtimeStore;
    private readonly BuiltInPluginPayloadStore _builtInPluginStore;
    private readonly string _runtimeVersion = "1.7.1";
    private string _daxiaochaoVersion = "1.19.5";

    internal JsonElement? ReadRuntimeCache() => _runtimeStore.Load();
    internal void CommitRuntimeCache(JsonElement record) => _runtimeStore.Commit(record);

    private (string Code, string Version) SelectRuntime()
    {
        var cached = _runtimeStore.Load();
        if (cached is { } record && RuntimePayloadStore.IsNewer(record.GetProperty("version").GetString()!, _runtimeVersion))
            return (record.GetProperty("code").GetString()!, record.GetProperty("version").GetString()!);
        return (_runtimeCode, _runtimeVersion);
    }

    private (string Code, string Version) SelectDaxiaochao()
    {
        var staged = _builtInPluginStore.LoadNewest("daxiaochao");
        if (staged != null && RuntimePayloadStore.IsNewer(staged.Version, _daxiaochaoVersion))
            return (staged.Code, staged.Version);
        return (_daxiaochaoCode, _daxiaochaoVersion);
    }

    public ScriptInjector(string baseDirectory) : this(baseDirectory, null, null) { }

    internal ScriptInjector(string baseDirectory, string? runtimeCacheDirectory, string? builtInPluginDirectory)
    {
        _runtimeStore = new RuntimePayloadStore(runtimeCacheDirectory);
        _builtInPluginStore = new BuiltInPluginPayloadStore(builtInPluginDirectory);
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
                string candidate = Path.Combine(probeDir, "jinnangdai", "payload");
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
            _unifiedLoginCode = File.Exists(unifiedLoginPath) ? File.ReadAllText(unifiedLoginPath) : "";

            string daxiaochaoPath = payloadDir != null ? Path.Combine(payloadDir, "daxiaochao.user.js") : "";
            _daxiaochaoCode = File.Exists(daxiaochaoPath) ? File.ReadAllText(daxiaochaoPath) : "";
        }

        // 解析并注册核心组件初始基准版本
        if (!string.IsNullOrEmpty(_daxiaochaoCode))
        {
            var matchDxc = System.Text.RegularExpressions.Regex.Match(_daxiaochaoCode, @"@version\s+([^\r\n]+)");
            if (matchDxc.Success)
            {
                _daxiaochaoVersion = matchDxc.Groups[1].Value.Trim();
                SettingsService.Instance.UpdateComponentVersion("daxiaochao", _daxiaochaoVersion);
            }
        }

        if (!string.IsNullOrEmpty(_runtimeCode))
        {
            var matchJnd = System.Text.RegularExpressions.Regex.Match(_runtimeCode, @"jinnangdai-runtime-version:\s*([^\r\n]+)");
            if (matchJnd.Success)
            {
                _runtimeVersion = matchJnd.Groups[1].Value.Trim();
                SettingsService.Instance.UpdateComponentVersion("jinnangdai", matchJnd.Groups[1].Value.Trim());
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
        string hostChannel = EntriesManager.GetEntryById(currentEntryId)?.HostChannel ?? currentEntryId;
        var runtime = SelectRuntime();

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
    let lastUpdateState = { phase: 'idle', currentVersion: " + JsonSerializer.Serialize(runtime.Version) + @" };
    let automaticUpdatesEnabled = " + JsonSerializer.Serialize(SettingsService.Instance.Current.AutoUpdateBuiltInPlugins) + @";
    let manualUpdateRequest = false;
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
                try { resolve(binary ? new Uint8Array(response.response) : JSON.parse(response.responseText)); }
                catch (error) { reject(error); }
            },
            onerror: error => reject(new Error(error.error || '更新网络请求失败')),
            onabort: () => reject(new Error('更新请求超时或已取消'))
        }));
    }
    function getUpdateClient() {
        if (updateClient) return updateClient;
        const core = window.__JND_UPDATE_CORE;
        if (!core?.createUpdateClient) throw new Error('锦囊袋尚未就绪，请稍后重试');
        updateClient = core.createUpdateClient({
            metadataUrl: 'https://sh-sgs.net/script/jinnangdai.version.json', channel: 'stable',
            currentVersion: " + JsonSerializer.Serialize(runtime.Version) + @",
            adapter: {
                fetchMetadata: url => fetchUpdate(url, false),
                fetchRuntime: url => fetchUpdate(url, true),
                sha256: bytes => {
                    let raw = '';
                    for (let i = 0; i < bytes.length; i += 32768) raw += String.fromCharCode(...bytes.subarray(i, i + 32768));
                    return updateRpc('sha256', btoa(raw));
                },
                getCachedRuntime: () => updateRpc('read', null),
                commitRuntime: record => updateRpc('commit', record),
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
        currentRuntimeVersion: " + JsonSerializer.Serialize(runtime.Version) + @",
        currentRuntimeSource: 'cache',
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
    const gmStore = " + initialStoreJson + @";
    const gmCallbacks = new Map();
    let gmReqId = 1;
    const gmDocumentId = crypto.randomUUID();
    let activeLoginRequestId = 0;
    let activeLoginRequestProvider = '';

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
            }
            } finally { gmCallbacks.delete(msg.reqId); }
        } else if (msg.type === 'jnd-login-start') {
            window.__JND_LAST_QR_DATA_URL = '';
            activeLoginRequestId = Number(msg.requestId) || 0;
            activeLoginRequestProvider = String(msg.provider || '');
            if (typeof window.__JND_START_LOGIN_REQUEST === 'function') {
                window.__JND_START_LOGIN_REQUEST({ provider: activeLoginRequestProvider, requestId: activeLoginRequestId });
            } else {
                window.__JND_PENDING_LOGIN_REQUEST = { provider: activeLoginRequestProvider, requestId: activeLoginRequestId };
                window.__JND_PENDING_LOGIN_PROVIDER = activeLoginRequestProvider;
            }
        } else if (msg.type === 'jnd-login-cancel') {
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
            if (window.__JND_UNIFIED_LOGIN && typeof window.__JND_UNIFIED_LOGIN.webURL === 'function') {
                Promise.resolve().then(() => window.__JND_UNIFIED_LOGIN.webURL(provider))
                    .then(url => {
                        window.chrome.webview.postMessage({
                            type: 'jnd-login-web-url-result',
                            slot: " + slot + @",
                            reqId: reqId,
                            provider: provider,
                            url: String(url || ''),
                            error: null
                        });
                    }, err => {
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
            activeLoginRequestId = Number(msg.requestId) || activeLoginRequestId;
            activeLoginRequestProvider = String(provider || activeLoginRequestProvider || '');
            if (typeof window.__JND_SET_LOGIN_REQUEST === 'function') {
                window.__JND_SET_LOGIN_REQUEST({ provider: activeLoginRequestProvider, requestId: activeLoginRequestId });
            }
            if (window.__JND_UNIFIED_LOGIN && typeof window.__JND_UNIFIED_LOGIN.webFinish === 'function') {
                try { window.__JND_UNIFIED_LOGIN.webFinish(provider, result); } catch (_) {}
            }
        } else if (msg.type === 'jnd-landing-game-started') {
            window.__JND_STOP_LANDING_FIT?.();
        } else if (msg.type === 'credential-fill') {
            try {
                const userInp = document.querySelector('input[type=""text""], input[name*=""user""], input[name*=""account""]');
                const passInp = document.querySelector('input[type=""password""]');
                if (userInp && msg.account) {
                    userInp.value = msg.account;
                    userInp.dispatchEvent(new Event('input', { bubbles: true }));
                    userInp.dispatchEvent(new Event('change', { bubbles: true }));
                }
                if (passInp && msg.password) {
                    passInp.value = msg.password;
                    passInp.dispatchEvent(new Event('input', { bubbles: true }));
                    passInp.dispatchEvent(new Event('change', { bubbles: true }));
                }
            } catch (_) {}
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

        // 监听登录态与昵称变化
        function checkLandingState() {
            const logoutBtn = document.getElementById('logoutBtn');
            const nickElem = document.getElementById('nickName');
            const loggedIn = Boolean(logoutBtn);
            const nickname = loggedIn ? String(nickElem ? nickElem.textContent : '').trim() : '';
            if (loggedIn && nickname) {
                try {
                    window.chrome.webview.postMessage({
                        type: 'landing-state',
                        slot: " + slot + @",
                        loggedIn: true,
                        nickname: nickname
                    });
                } catch (_) {}
            }
        }
        setInterval(checkLandingState, 1000);

        // 监听表单登录提交与智能密码捕获
        function captureCredentials() {
            try {
                const userInp = document.querySelector('input[type=""text""]:not([readonly]), input[name*=""user""], input[name*=""account""]');
                const passInp = document.querySelector('input[type=""password""]');
                if (userInp && passInp && userInp.value && userInp.value.trim() && passInp.value) {
                    window.chrome.webview.postMessage({
                        type: 'credential-submit',
                        slot: " + slot + @",
                        account: userInp.value.trim(),
                        password: passInp.value
                    });
                }
            } catch (_) {}
        }

        document.addEventListener('submit', captureCredentials, true);

        document.addEventListener('click', function(e) {
            const btn = e.target instanceof Element ? e.target.closest('button, input[type=""submit""], input[type=""button""], a, [role=""button""]') : null;
            if (!btn) return;
            const text = (btn.textContent || btn.value || btn.id || btn.className || '').toLowerCase();
            if (text.includes('登') || text.includes('log') || text.includes('sign') || text.includes('login') || btn.id.includes('login')) {
                captureCredentials();
            }
        }, true);

        document.addEventListener('keydown', function(e) {
            if (e.key === 'Enter') {
                const active = document.activeElement;
                if (active && active.tagName === 'INPUT') {
                    captureCredentials();
                }
            }
        }, true);

        // 页面就绪后向 C# 查询是否已有保存的凭据，用于自动填入
        setTimeout(function() {
            try {
                window.chrome.webview.postMessage({
                    type: 'credential-query',
                    slot: " + slot + @"
                });
            } catch (_) {}
        }, 600);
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
                        while (bridge.get && bridge.get().busy && ownRevision === revision) {
                            await new Promise(resolve => setTimeout(resolve, 100));
                        }
                        if (ownRevision !== revision) continue;

                        currentRequest = request;
                        activeLoginRequestId = request.requestId;
                        activeLoginRequestProvider = request.provider;
                        accepting = true;
                        try {
                            const started = bridge.start(request.provider);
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
                accepting = false;
                try { window.__JND_UNIFIED_LOGIN?.cancel?.(); } catch (_) {}
            };
            window.__JND_SET_LOGIN_REQUEST = function(request) {
                revision++;
                pendingRequest = null;
                currentRequest = request;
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
                        bridge.subscribe(function(state) {
                            postState(state);
                        });
                    } catch (_) {}
                }

                if (typeof bridge.get === 'function') {
                    setInterval(function() {
                        try {
                            const s = bridge.get();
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

    // 7. 针对游戏主文档的执行流：首屏极速轻量化，建立空数组契约并向宿主通知按需挂载
    if (isGameDocument()) {
        window.SGSMODULE = window.SGSMODULE || [];
        try {
            window.chrome.webview.postMessage({
                type: 'request-game-enhancements',
                slot: " + slot + @"
            });
        } catch (_) {}
    }
})();");

        return sb.ToString();
    }

    /// <summary>
    /// 构建游戏主页面专属的高级扩展脚本 (打小抄 + 锦囊袋运行时 + 用户自定义插件)。
    /// 仅在真正导航至游戏主文档时通过 ExecuteScriptAsync 单次注入顶级 Frame，
    /// 彻底消除 7.36MB 巨型脚本在首屏及所有嵌套 iframe 中被反复全量编译导致的严重卡顿。
    /// </summary>
    public string BuildGameEnhancementsScript(int slot, string currentEntryId, IEnumerable<PluginMeta> activePlugins, GameViewportMode viewportMode = GameViewportMode.Disabled, double viewportScale = 1.0)
    {
        var sb = new StringBuilder();
        sb.AppendLine(GameAdBlockPolicy.BuildDocumentScript());
        string hostChannel = EntriesManager.GetEntryById(currentEntryId)?.HostChannel ?? currentEntryId;
        var runtime = SelectRuntime();
        var daxiaochao = SelectDaxiaochao();
        bool enableDaxiaochao = !SettingsService.Instance.Current.DisabledPlugins.Contains("daxiaochao");

        sb.AppendLine(@"
(function() {
    if (!window.__JND_BOOTSTRAP_INITIALIZED) return { ok: false, error: 'BOOTSTRAP_NOT_READY' };
    if (window.__JND_ENHANCEMENTS_APPLIED) return { ok: true };
    if (window.__JND_ENHANCEMENTS_IN_PROGRESS) return { ok: false, error: 'IN_PROGRESS' };
    window.__JND_ENHANCEMENTS_IN_PROGRESS = true;
    let __jndEnhancementOk = true;
    const errors = [];
    const components = window.__JND_INJECTED_COMPONENTS ||= {};
    function runComponent(id, execute) {
        if (components[id]) return;
        try {
            execute();
            components[id] = true;
        } catch (error) {
            __jndEnhancementOk = false;
            errors.push(id + ': ' + String(error?.message || error));
            console.error('[JND-MICRO] ' + id, error);
        }
    }
    try {
    window.SGSMODULE = window.SGSMODULE || [];
");

        // 注入打小抄一将成名 (必须排在 jinnangdai 之前以初始化 SGSMODULE)
        if (enableDaxiaochao && !string.IsNullOrEmpty(daxiaochao.Code))
        {
            sb.AppendLine("runComponent('daxiaochao', function() {\n" + daxiaochao.Code + "\n});");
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
            source: 'cache',
            version: " + JsonSerializer.Serialize(runtime.Version) + @",
            startedAt: Date.now()
        };
        runComponent('runtime', function() {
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

        // 注入第三方自定义插件 (通过 match 正则匹配)
        foreach (var plugin in activePlugins)
        {
            if (string.IsNullOrEmpty(plugin.Code)) continue;
            string matchJson = JsonSerializer.Serialize(plugin.Match);
            sb.AppendLine($@"
    (function() {{
        const patterns = {matchJson};
        let matched = false;
        for (const p of patterns) {{
            const reg = new RegExp('^' + p.replace(/[.+?^${{}}()|[\]\\]/g, '\\$&').replace(/\*/g, '.*') + '$', 'i');
            if (reg.test(location.href)) {{ matched = true; break; }}
        }}
        if (matched) {{
            try {{
                runComponent({JsonSerializer.Serialize("plugin:" + plugin.Id)}, function() {{
                    {plugin.Code}
                }});
            }} catch (err) {{
                console.error('[JND-PLUGIN] 插件运行失败: ', err);
            }}
        }}
    }})();
");
        }

        // 昵称与身份状态监听桥接
        sb.AppendLine("    const __jndViewportMode = " + JsonSerializer.Serialize(Enum.IsDefined(viewportMode) ? viewportMode.ToString() : "Disabled") + ";");
        sb.AppendLine("    const __jndViewportScale = " + JsonSerializer.Serialize(GameViewportFit.NormalizeScale(viewportScale)) + ";");
        sb.AppendLine(GameViewportScript.Install);
        sb.AppendLine(@"
    (function installIdentityBridge() {
        if (window.__JND_IDENTITY_BRIDGE_INSTALLED) return;
        window.__JND_IDENTITY_BRIDGE_INSTALLED = true;
        let last = null;
        const push = snapshot => {
            const v = snapshot?.domains?.identity?.value || snapshot?.identity?.value || (snapshot && 'selfNickname' in snapshot ? snapshot : null);
            if (!v) return;
            const nickname = String(v.selfNickname || ''), userId = String(v.selfUserId || '');
            const key = `${userId}:${nickname}`;
            if (key === last || (last === null && !nickname && !userId)) return;
            last = key;
            try {
                window.chrome.webview.postMessage({
                    type: 'account-identity',
                    slot: " + slot + @",
                    nickname: nickname,
                    userId: userId
                });
            } catch (_) {}
        };
        let tries = 0;
        const timer = setInterval(() => {
            tries += 1;
            const G = window.__JND;
            if (G && (typeof G.onPlayerState === 'function' || typeof G.onAccountStatus === 'function')) {
                clearInterval(timer);
                try {
                    push(G.getAccountStatus?.());
                    push(G.getPlayerState?.());
                    if (typeof G.onAccountStatus === 'function') G.onAccountStatus(status => push(status));
                    if (typeof G.onPlayerState === 'function') G.onPlayerState(snapshot => push(snapshot));
                } catch (_) {}
            } else if (tries > 240) clearInterval(timer);
        }, 500);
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
    public string BuildGameViewportModeScript(GameViewportMode mode, double viewportScale = 1.0)
    {
        string value = JsonSerializer.Serialize(Enum.IsDefined(mode) ? mode.ToString() : "Disabled");
        string scale = JsonSerializer.Serialize(GameViewportFit.NormalizeScale(viewportScale));
        return $@"(function() {{
    const mode = {value};
    const scale = {scale};
    const controller = window.__JND_GAME_VIEWPORT_FIT_CONTROLLER;
    if (controller && typeof controller.setMode === 'function') {{
        controller.setMode(mode);
        if (typeof controller.setScale === 'function') controller.setScale(scale);
    }} else {{
        window.__JND_GAME_VIEWPORT_FIT_PENDING_MODE = mode;
        window.__JND_GAME_VIEWPORT_FIT_PENDING_SCALE = scale;
    }}
    return mode;
}})();";
    }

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
