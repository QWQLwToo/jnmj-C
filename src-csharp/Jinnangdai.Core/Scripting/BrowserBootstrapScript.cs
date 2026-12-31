using System.Text;
using System.Text.Json;
using Jinnangdai.Common;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Navigation;

namespace Jinnangdai.Core.Scripting;

internal static class BrowserBootstrapScript
{
    internal static string Build(int slot, string currentEntryId, string? providerId, string shell,
        string runtimeVersion, string unifiedLoginCode, Dictionary<string, object?>? initialStore, bool automaticUpdates,
        bool seedStorageOnce = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine(GameAdBlockPolicy.BuildDocumentScript());
        sb.AppendLine(CredentialFormBridge.Build(currentEntryId, slot));
        string hostChannel = EntriesManager.GetEntryById(currentEntryId)?.HostChannel ?? currentEntryId;
        string initialStoreJson = JsonSerializer.Serialize(initialStore ?? new Dictionary<string, object?>());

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
        shell: '" + shell + @"',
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
            if (activeLoginRequestId && window === window.top && location.origin === 'https://web.sanguosha.com' &&
                location.pathname.startsWith('/login/') && blob && blob.type && (blob.type.indexOf('image') >= 0 || blob.type.indexOf('svg') >= 0)) {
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
    let lastUpdateState = { phase: 'idle', currentVersion: window.__JND_COMPONENT_SNAPSHOT?.runtimeVersion || " + JsonSerializer.Serialize(runtimeVersion) + @" };
    let automaticUpdatesEnabled = " + JsonSerializer.Serialize(automaticUpdates) + @";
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
                    // Shell version numbers are independent of upstream's Electron shell.
                    const minimum = metadata.minimum;
                    if (minimum?.shell && typeof minimum.shell !== 'string') throw new Error('上游宿主版本字段无效');
                    checkedRuntimeMetadata = { ...metadata, minimum };
                    if (minimum?.shell) metadata.minimum = { ...minimum, shell: undefined };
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
            currentVersion: window.__JND_COMPONENT_SNAPSHOT?.runtimeVersion || " + JsonSerializer.Serialize(runtimeVersion) + @",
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
        get currentRuntimeVersion() { return window.__JND_COMPONENT_SNAPSHOT?.runtimeVersion || " + JsonSerializer.Serialize(runtimeVersion) + @"; },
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
" + (seedStorageOnce ? @"
    if (window === window.top && location.origin === 'https://web.sanguosha.com') {
        try {
            const seed = '__jnd_gm_seed_" + Guid.NewGuid().ToString("N") + @"';
            if (!sessionStorage.getItem(seed)) {
                for (const [key, value] of Object.entries(gmStore))
                    sessionStorage.setItem('__jnd_gm_' + key, JSON.stringify(value));
                sessionStorage.setItem(seed, '1');
            }
            for (const key of Object.keys(gmStore)) delete gmStore[key];
        } catch (_) {}
    }
" : "") + @"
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
        if (!string.IsNullOrEmpty(unifiedLoginCode))
        {
            sb.AppendLine(@"
        try {
" + unifiedLoginCode + @"
        } catch (e) {
            console.error('[JND-MICRO] 统一登录器注入失败: ', e);
        }

        // 扫码器与 C# 宿主双向桥接：订阅 __JND_UNIFIED_LOGIN 状态变更并上报给 C#
        (function connectUnifiedLoginBridge() {
            if (window !== window.top || location.origin !== 'https://web.sanguosha.com' ||
                !['/login/x/index', '/login/index.html'].includes(location.pathname)) return;
            let attached = false;
            let lastState = null;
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
                    if (lastState?.request === currentRequest && lastState.stage === cloned.stage && lastState.qr === cloned.qr &&
                        lastState.text === cloned.text && lastState.error === cloned.error?.code) return;
                    lastState = { request: currentRequest, stage: cloned.stage, qr: cloned.qr, text: cloned.text, error: cloned.error?.code };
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
                try { postState(bridge.get?.()); } catch (_) {}

                if (window.__JND_PENDING_LOGIN_REQUEST) {
                    const pending = window.__JND_PENDING_LOGIN_REQUEST;
                    window.__JND_PENDING_LOGIN_REQUEST = null;
                    window.__JND_START_LOGIN_REQUEST(pending);
                }

                return true;
            }

            let unsubscribe = null, unsubscribeSession = null;
            addEventListener('pagehide', () => {
                revision++; pendingRequest = null; accepting = false; currentRequest = null; sessionRequest = null; sessionScope = 'login';
                clearInterval(timer);
                try { if (typeof unsubscribe === 'function') unsubscribe(); if (typeof unsubscribeSession === 'function') unsubscribeSession(); bridgeCancel(); } catch (_) {}
            }, { once: true });
            function bridgeCancel() { window.__JND_UNIFIED_LOGIN?.cancel?.(); }
            let tries = 0;
            const timer = attach() ? null : setInterval(() => {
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
}
