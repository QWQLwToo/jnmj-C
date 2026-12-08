namespace Jinnangdai.Core.Scripting;

public static class GameDocumentScript
{
    // Entry URLs also match channel shells. Only a document owning the engine
    // and its canvas may start components with floating launchers.
    public const string Ready = "Boolean(window.Laya?.stage && (document.getElementById?.('layaCanvas') || document.querySelector?.('canvas')))";
    internal const string Request = """
    (function requestWhenGameReady() {
        if (!isGameDocument()) return;
        window.SGSMODULE ||= [];
        let stopped = false, attempts = 0, timer = null;
        const stop = event => {
            if (event?.persisted) return;
            stopped = true;
            if (timer !== null) clearTimeout(timer);
            removeEventListener('pagehide', stop);
        };
        const check = () => {
            if (stopped) return;
            if (window.Laya?.stage && (document.getElementById?.('layaCanvas') || document.querySelector?.('canvas'))) {
                stop();
                try { window.chrome.webview.postMessage({type:'request-game-enhancements',slot:window.__JND_HOST?.slot||0}); } catch (_) {}
            } else {
                // Slow login/asset loading may take minutes. Back off rather
                // than permanently missing the engine after a fixed timeout.
                attempts++;
                timer = setTimeout(check, attempts < 120 ? 250 : attempts < 600 ? 1000 : 5000);
            }
        };
        addEventListener('pagehide', stop);
        check();
    })();
    """;
}
