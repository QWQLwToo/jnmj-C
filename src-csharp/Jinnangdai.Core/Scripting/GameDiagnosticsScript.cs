namespace Jinnangdai.Core.Scripting;

internal static class GameDiagnosticsScript
{
    internal const string Install = """
    (function installGameDiagnostics() {
        if (window.__JND_GAME_DIAGNOSTICS || !window.__JND_REPORT_TOKEN) return;
        let reports = 0;
        const safe = value => String(value || '').replace(/https?:\/\/\S+/g,'[url]').slice(0,180);
        const snapshot = (kind,error) => {
            if (++reports > 80) return;
            const state = {kind, documentToken:window.__JND_REPORT_TOKEN,
                elapsedMs:Math.round(globalThis.performance?.now?.()||0),
                type:'jnd-game-diagnostics', runtime:window.__JND_COMPONENT_SNAPSHOT?.runtimeVersion,
                small:window.__JND_COMPONENT_SNAPSHOT?.daxiaochaoVersion, visible:document.visibilityState,
                canvas:!!document.querySelector('canvas#layaCanvas')};
            if (error) state.failure = {name:safe(error.name),message:safe(error.message),stack:safe(error.stack)};
            for (const [key,method] of Object.entries({input:'getOfficialCanvasInputDiagnostics',voice:'getSkinVoiceRuntimeDiagnostics',scene:'getGameViewSceneBridgeDiagnostics'})) {
                try { const value=window.__JND?.[method]?.();
                    if (value) state[key]={available:value.available===true || value.ready===true,reason:safe(value.reason),corrections:Number(value.corrections)||0};
                } catch (_) {}
            }
            const editor = window.__JND_GAME_INPUT_ALIGNMENT;
            if (editor) state.inputEditor = { available: !!editor.binding, corrections: editor.corrections || 0, failures: editor.failures || 0 };
            window.chrome.webview.postMessage(state);
        };
        window.__JND_GAME_DIAGNOSTICS = {snapshot};
        const onError = event => snapshot(event.target && event.target !== window ? 'resource-failed' : 'script-error',event.error);
        const onRejection = event => snapshot('unhandled-rejection',event.reason instanceof Error ? event.reason : null);
        const onVisibility = () => snapshot('visibility-change');
        const unsubscribeScene = window.__JND?.onGameViewSession?.(() => snapshot('scene-transition'));
        addEventListener('error',onError,true);
        addEventListener('unhandledrejection',onRejection);
        document.addEventListener('visibilitychange',onVisibility);
        addEventListener('pagehide',event=>{ if(event.persisted) return;
            removeEventListener('error',onError,true); removeEventListener('unhandledrejection',onRejection);
            if (typeof unsubscribeScene === 'function') unsubscribeScene();
            document.removeEventListener('visibilitychange',onVisibility); },{once:true});
        snapshot('document-ready');
    })();
    """;
}
