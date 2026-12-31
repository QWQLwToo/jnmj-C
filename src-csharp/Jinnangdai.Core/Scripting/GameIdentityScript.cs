namespace Jinnangdai.Core.Scripting;

internal static class GameIdentityScript
{
    internal const string Install = """
    (function installIdentityBridge() {
        if (window.__JND_IDENTITY_BRIDGE_INSTALLED) return;
        window.__JND_IDENTITY_BRIDGE_INSTALLED = true;
        let last = null;
        let stopped = false, subscribed = false, poll = null;
        const releases = [];
        const push = snapshot => {
            if (stopped) return;
            const v = snapshot?.domains?.identity?.value || snapshot?.identity?.value || snapshot?.value ||
                (snapshot && ('selfNickname' in snapshot || 'selfUserId' in snapshot || 'authState' in snapshot) ? snapshot : null);
            if (!v) return;
            // A cached identity cannot authorize credential or preference writes.
            if (v.authState === 'cached' || v.sessionConfirmed === false && v.authState !== 'signed-out') return;
            const nickname = v.authState === 'signed-out' ? '' : String(v.selfNickname || '');
            const userId = v.authState === 'signed-out' ? '' : String(v.selfUserId || '');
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
                    try {
                        if (typeof G.getAccountStatus === 'function') { push(G.getAccountStatus()); return; }
                    } catch (_) {}
                    try { push(G.getPlayerState?.()); } catch (_) {}
                };
                for (const name of ['onAccountStatus', 'onPlayerState']) {
                    try {
                        if (typeof G[name] !== 'function') continue;
                        const release = G[name](value => {
                            if (name === 'onPlayerState' && typeof G.getAccountStatus === 'function') {
                                try { push(G.getAccountStatus()); return; } catch (_) {}
                            }
                            push(value);
                        });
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
    """;
}
