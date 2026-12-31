// Runs inside the enhancement closure. Each document has one in-flight batch.
// Only preference fields cross the bridge, never the complete localStorage object.
const __jndPrefs = (() => {
    const token = window.__JND_REPORT_TOKEN;
    const webview = window.chrome?.webview;
    const state = { uid: "", claim: false, applying: false, onState: null };
    if (!webview || !token) return state;
    const settings = "jnd:settings", market = "jnd:plugins:v1";
    const preference = (key, value) => /^[a-zA-Z][a-zA-Z0-9_-]{0,79}$/.test(key) &&
        !/account|token|session|cookie|credential|pass|login|auth|identity|user|secret|owner|uid|record|history|progress/i.test(key) &&
        (typeof value === "boolean" || Number.isFinite(value) ||
            typeof value === "string" && /^[a-zA-Z0-9_#.-]{0,48}$/.test(value));
    const load = key => {
        try { return JSON.parse(localStorage.getItem(key)) ?? {}; }
        catch { return {}; }
    };
    const read = () => {
        const values = {};
        for (const [key, value] of Object.entries(load(settings))) {
            if (preference(key, value)) values["jnd/" + key] = value;
        }
        for (const [id, pinned] of Object.entries(load(market).pinned ?? {})) {
            if (typeof pinned === "boolean") values["pin/" + (id === "background-ol" ? "background" : id)] = pinned;
        }
        return values;
    };
    const legacy = read();
    const storedUid = load("DXC_selfUserID");
    const initialUid = typeof storedUid === "string" || typeof storedUid === "number" ? String(storedUid) : "";
    let revision = -1, sequence = 0, pending = {}, flight = null, retry = 0;
    let baseline = {}, running = false;

    function send(operation, values) {
        flight = { type: "jnd-preferences", documentToken: token, uid: state.uid,
            operation, values, revision, requestId: ++sequence };
        webview.postMessage(flight);
    }
    function flush() {
        if (flight || revision < 0 || !Object.keys(pending).length) return;
        const delta = pending;
        pending = {};
        send("change", delta);
    }
    function changed(key, value) {
        if (!state.uid || state.applying || Object.is(baseline[key], value)) return;
        baseline[key] = value;
        pending[key] = value;
        queueMicrotask(flush);
    }
    state.changed = changed;
    state.claimed = key => {
        if (state.claim) webview.postMessage({ type: "jnd-preferences", documentToken: token, uid: state.uid,
            operation: "claimed", key });
    };
    state.capture = (key, value) => { legacy["dxc/" + key] = value; };
    state.start = () => {
        if (running) return;
        running = true;
        const runtime = window.__JND;
        if (typeof runtime?.saveSettings === "function" && Object.getOwnPropertyDescriptor(runtime, "saveSettings")?.writable) {
            const save = runtime.saveSettings;
            runtime.saveSettings = function (values) {
                const result = save.apply(this, arguments);
                if (result && values && !state.applying) {
                    for (const [key, value] of Object.entries(values)) {
                        if (preference(key, value)) changed("jnd/" + key, value);
                    }
                }
                return result;
            };
        }
        const plugins = runtime?.plugins;
        const pinned = new Map();
        function observePins() {
            for (const entry of plugins.list()) {
                if (pinned.has(entry.id) && pinned.get(entry.id) !== entry.pinned)
                    changed("pin/" + (entry.id === "background-ol" ? "background" : entry.id), entry.pinned);
                pinned.set(entry.id, entry.pinned);
            }
        }
        if (plugins?.subscribe && plugins?.list) {
            observePins();
            const unsubscribe = plugins.subscribe(observePins);
            window.addEventListener("pagehide", () => unsubscribe?.(), { once: true });
        }
    };

    const setters = {
        voicePhrases: "setIngameSkinPhrasesEnabled", voicePhraseChatBubble: "setSkinPhraseChatBubbleEnabled",
        voicePhraseBullet: "setSkinPhraseBulletEnabled", voicePhraseHearOthers: "setSkinPhraseHearOthersEnabled",
        backgroundClickPhrase: "setSkinBackgroundClickPhraseEnabled", voicePick: "setDdzRevealVoiceEnabled",
        hideLegend: "setHideLegendShowEnabled", windowPickedBorder: "setWindowPickedBorderEnabled",
        happy2v2QualityBadgeHidden: "setHappy2v2QualityBadgeHiddenEnabled", biaozhu: "setBiaozhuEnabled",
        tz: "setTzCorrection"
    };
    function apply(values) {
        const runtime = window.__JND, plugins = runtime?.plugins;
        const current = load(settings);
        let dirty = false;
        if (state.reset) {
            for (const [key, value] of Object.entries(current)) {
                if (preference(key, value) && !Object.hasOwn(values, "jnd/" + key)) {
                    delete current[key];
                    dirty = true;
                }
            }
        }
        for (const [key, value] of Object.entries(values)) {
            if (key.startsWith("jnd/")) {
                const name = key.slice(4);
                if (Object.is(current[name], value)) continue;
                current[name] = value;
                dirty = true;
                const setter = setters[name];
                if (setter) {
                    try { runtime?.[setter]?.(value); } catch {}
                }
            } else if (key.startsWith("pin/") && plugins?.pin) {
                const id = key.slice(4);
                const entry = plugins.get(id) ?? (id === "background" ? plugins.get("background-ol") : null);
                if (entry?.installed && entry.pinned !== value) plugins.pin(entry.id, value);
            }
        }
        if (dirty) {
            localStorage.setItem(settings, JSON.stringify(current));
            runtime?.syncPanelControls?.();
        }
        state.onState?.(values);
    }
    function stop() {
        const bound = !!state.uid;
        clearTimeout(retry);
        state.claim = false;
        state.uid = "";
        pending = {};
        flight = null;
        revision = -1;
        if (bound) state.onState?.(null);
    }
    function receive({ data: message }) {
        if (message?.documentToken !== token || !message.type?.startsWith("jnd-preferences-")) return;
        if (message.type === "jnd-preferences-stop") { stop(); return; }
        if (message.type === "jnd-preferences-bind") {
            stop();
            state.uid = message.uid;
            const canImport = message.import && (!initialUid || initialUid === state.uid);
            state.reset = !canImport;
            baseline = { ...legacy, ...read() };
            send("import", canImport ? legacy : {});
            return;
        }
        if (!state.uid || message.uid !== state.uid) return;
        if (message.type === "jnd-preferences-retry") {
            clearTimeout(retry);
            retry = setTimeout(() => { if (flight) webview.postMessage(flight); }, 3000);
            return;
        }
        if (message.type !== "jnd-preferences-state" || message.revision < revision) return;
        if (flight?.requestId === message.requestId) {
            clearTimeout(retry);
            flight = null;
        }
        revision = message.revision;
        state.claim = message.claim;
        state.claims = new Set(message.claims ?? []);
        const values = { ...message.values, ...flight?.values, ...pending };
        state.applying = true;
        try {
            apply(values);
            state.reset = false;
            baseline = { ...baseline, ...values };
        } catch {
            // A storage exception must not leave an active reward timer using the old account.
            state.claim = false;
            state.onState?.(null);
        } finally {
            state.applying = false;
            flush();
        }
    }
    webview.addEventListener("message", receive);
    window.addEventListener("pagehide", event => {
        if (event.persisted) return;
        if (state.uid) webview.postMessage({ type: "jnd-preferences", documentToken: token, uid: state.uid, operation: "leave" });
        stop();
        webview.removeEventListener("message", receive);
    });
    return state;
})();
