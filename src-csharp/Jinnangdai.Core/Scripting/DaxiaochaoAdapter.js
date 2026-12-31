// Inserted inside the verified 1.21.0 closure, where the original UI, packet
// handlers and window helpers are available without changing the bundled file.
let __dxcTimer = 0, __dxcSettlement = null, __dxcClaimUid = "";
const __dxcClaimed = new Set();
const __dxcSteps = ["onShowContinue", "showMvpPlayer", "showRank", "showJieSuan", "onBack"];
function __dxcCheckSettlement() {
    if (!St.skipJieSuanSwitch || !__jndPrefs.uid) return;
    let popup;
    try { popup = qe.find("WindowLayer", "NewGameOverWindow"); } catch { return; }
    if (Array.isArray(popup)) popup = popup.find(item => item?.visible !== false && !item?.destroyed);
    if (!popup || popup.destroyed || popup.visible === false || popup === __dxcSettlement) {
        if (!popup || popup.destroyed || popup.visible === false) __dxcSettlement = null;
        return;
    }
    if (!__dxcSteps.every(name => typeof popup[name] === "function")) return;
    __dxcSettlement = popup;
    try {
        for (const name of __dxcSteps) {
            if (popup.destroyed || !St.skipJieSuanSwitch || !__jndPrefs.uid) break;
            popup[name]();
        }
    } catch (error) { console.warn("[打小抄] 跳过结算未完成", error?.name); }
}
function __dxcRefresh() {
    const uid = __jndPrefs.uid;
    if (uid && String(vt.userID) !== uid) Al(uid);
    if (!uid || !__jndPrefs.claim || !St.autoReceiveSwitch || __dxcClaimUid !== uid) {
        if (De) {
            clearTimeout(De.processTimer);
            De.processTimer = 0;
            De.started = false;
        }
        Xe();
    }
    if (__dxcClaimUid !== uid) {
        if (De?.userID !== uid) De = null;
        __dxcClaimUid = uid;
        __dxcSettlement = null;
    }
    if (uid && __jndPrefs.claim && St.autoReceiveSwitch) et();
    if (uid && St.skipJieSuanSwitch) {
        __dxcCheckSettlement();
        if (!__dxcTimer) __dxcTimer = setInterval(__dxcCheckSettlement, 200);
    } else {
        clearInterval(__dxcTimer);
        __dxcTimer = 0;
        __dxcSettlement = null;
    }
}
function __dxcOnce(kind, send) {
    if (!__jndPrefs.claim || !St.autoReceiveSwitch || !De || De.userID !== __jndPrefs.uid) return false;
    const key = De.day + ":" + kind;
    if (__dxcClaimed.has(De.userID + ":" + key) || __jndPrefs.claims?.has(key)) return true;
    if (!send()) return false;
    __dxcClaimed.add(De.userID + ":" + key);
    __jndPrefs.claimed(key);
    return true;
}
for (const [, key] of wt) {
    const value = localStorage.getItem(key);
    if (value !== null) {
        try { __jndPrefs.capture(key, JSON.parse(value)); } catch {}
    }
}
__jndPrefs.onState = values => {
    if (values === null) { __dxcRefresh(); return; }
    const changes = {};
    for (const [name, key, fallback] of wt) {
        const field = "dxc/" + key;
        if (!Object.hasOwn(values, field) && !__jndPrefs.reset) continue;
        const value = values[field] ?? fallback;
        if (xt[name] !== value) changes[key] = JSON.stringify(value);
    }
    if (Object.keys(changes).length) ll(changes);
    __dxcRefresh();
};
function __dxcChanged(name, value) {
    const key = wt.find(item => item[0] === name)?.[1];
    if (key) __jndPrefs.changed("dxc/" + key, value);
    if (name === "autoReceiveSwitch" || name === "skipJieSuanSwitch") __dxcRefresh();
}
window.addEventListener("pagehide", event => {
    if (event.persisted) return;
    clearInterval(__dxcTimer);
    clearTimeout(De?.processTimer);
    Xe();
}, { once: true });
