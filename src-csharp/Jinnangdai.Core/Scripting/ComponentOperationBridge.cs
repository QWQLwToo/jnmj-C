namespace Jinnangdai.Core.Scripting;

internal static class ComponentOperationBridge
{
    internal const string Install = """
    (function installComponentOperations() {
        const token = window.__JND_REPORT_TOKEN;
        if (!token || window.__JND_COMPONENT_OPERATIONS_TOKEN === token) return;
        window.__JND_COMPONENT_OPERATIONS_TOKEN = token;
        const controls = 'button, [role="button"], [role="switch"], [role="tab"], [role="menuitem"], a, input, select, textarea, [onclick]';
        const pouch = '#jnd-dot, #jnd-panel, [id^="jnd-"][role="dialog"], .jnd-modal';
        const cheatSheet = '#bgDiv, #createIframe, #seatUI, #rogueUI, #cusBGDiv, #dxc-streak-overlay, .ac-tooltip, #competitor-enemy-player-info';
        let sequence = 0;
        const report = (source, action) => window.chrome?.webview?.postMessage({type:'jnd-component-operation', documentToken:token, operationId:token+':'+(++sequence), source, action});
        const onAction = event => {
            if (!event.isTrusted || window.__JND_COMPONENT_OPERATIONS_TOKEN !== token) return;
            const path = event.composedPath().filter(node => node instanceof Element);
            if (path.some(node => node.id === 'layaCanvas')) return;
            const source = path.some(node => node.matches(pouch)) ? 'jinnangdai'
                : path.some(node => node.matches(cheatSheet)) ? 'daxiaochao' : null;
            if (source === 'jinnangdai' && !window.__JND_INJECTED_COMPONENTS?.runtime ||
                source === 'daxiaochao' && !window.__JND_INJECTED_COMPONENTS?.daxiaochao) return;
            if (!source || !path.some(node => node.matches(controls + ', #jnd-dot, .ac-tooltip') ||
                typeof node.onclick === 'function' || typeof node.onmousedown === 'function')) return;
            const input = path.find(node => node.matches('input, select, textarea'));
            if (input?.matches('input[type="password"]') || (input && event.type === 'click')) return;
            const action = event.type === 'change' ? 'configure' :
                path.some(node => node.matches('#jnd-dot, .jnd-panel-collapse')) ? 'toggle-panel' : 'activate-control';
            report(source, action);
        };
        const onShortcut = event => {
            if (!event.isTrusted || event.repeat || event.code !== 'Space' || event.defaultPrevented ||
                window.__JND_COMPONENT_OPERATIONS_TOKEN !== token || !window.__JND_INJECTED_COMPONENTS?.daxiaochao ||
                event.target?.closest?.('input, textarea, [contenteditable=true]') || !document.querySelector('#createIframe #mizhu, #bgDiv #mizhu')) return;
            report('daxiaochao', 'shortcut');
        };
        document.addEventListener('click', onAction, true);
        document.addEventListener('change', onAction, true);
        document.addEventListener('keydown', onShortcut, true);
        addEventListener('pagehide', event => {
            if (event.persisted) return;
            document.removeEventListener('click', onAction, true);
            document.removeEventListener('change', onAction, true);
            document.removeEventListener('keydown', onShortcut, true);
        });
    })();
    """;
}
