namespace Jinnangdai.Core.Scripting;

internal static class ComponentOperationBridge
{
    // Installed before either payload so completion comes from actual handlers
    // (and their returned Promises), rather than from the fact of a click.
    internal const string Install = """
    (function installComponentOperations() {
        // Optional instrumentation must not prevent payload initialization in
        // reduced/non-DOM hosts; a real WebView provides all four interfaces.
        if (typeof EventTarget === 'undefined' || typeof HTMLElement === 'undefined' ||
            typeof Document === 'undefined' || typeof Window === 'undefined') return;
        const token = window.__JND_REPORT_TOKEN;
        if (!token || window.__JND_COMPONENT_OPERATIONS_TOKEN === token) return;
        window.__JND_COMPONENT_OPERATIONS_DISPOSE?.();
        window.__JND_COMPONENT_OPERATIONS_TOKEN = token;
        const controls = 'button, [role="button"], [role="switch"], [role="tab"], [role="menuitem"], a, input, select, textarea, [onclick]';
        const pouch = '#jnd-dot, #jnd-panel, [id^="jnd-"][role="dialog"], .jnd-modal';
        const cheatSheet = '#bgDiv, #createIframe, #seatUI, #rogueUI, #cusBGDiv, #dxc-streak-overlay, .ac-tooltip, #competitor-enemy-player-info';
        const tracked = new Set(['click', 'change', 'keydown', 'mousedown']);
        const operations = new WeakMap(), pending = new Set();
        // One weak listener adapter per document, including across reinjection.
        // Keeping removeEventListener mapped after disposal preserves payload
        // cleanup; restoring it while wrapped listeners still exist would not.
        let hooks = window.__JND_COMPONENT_OPERATION_HOOKS;
        if (!hooks) {
            const wrappers = new WeakMap();
            hooks = {originalAdd:EventTarget.prototype.addEventListener, originalRemove:EventTarget.prototype.removeEventListener, invoke:null};
            hooks.wrap = listener => {
                if (!listener || (typeof listener !== 'function' && typeof listener.handleEvent !== 'function')) return listener;
                if (wrappers.has(listener)) return wrappers.get(listener);
                function invoke(event) {
                    const call = () => typeof listener === 'function' ? Reflect.apply(listener, this, [event]) : listener.handleEvent(event);
                    return hooks.invoke ? hooks.invoke(event, call) : call();
                }
                wrappers.set(listener, invoke); wrappers.set(invoke, invoke);
                return invoke;
            };
            EventTarget.prototype.addEventListener = function(type, listener, options) {
                return hooks.originalAdd.call(this, type, tracked.has(type) ? hooks.wrap(listener) : listener, options);
            };
            EventTarget.prototype.removeEventListener = function(type, listener, options) {
                return hooks.originalRemove.call(this, type, tracked.has(type) ? wrappers.get(listener) || listener : listener, options);
            };
            for (const prototype of [HTMLElement.prototype, Document.prototype, Window.prototype]) {
                for (const property of ['onclick', 'onchange', 'onkeydown', 'onmousedown']) {
                    const descriptor = Object.getOwnPropertyDescriptor(prototype, property);
                    if (!descriptor?.configurable || !descriptor.set || !descriptor.get) continue;
                    const values = new WeakMap();
                    Object.defineProperty(prototype, property, {...descriptor, get() {
                        const current = descriptor.get.call(this), assigned = values.get(this);
                        return values.has(this) && current === wrappers.get(assigned) ? assigned : current;
                    }, set(value) { values.set(this, value); descriptor.set.call(this, hooks.wrap(value)); }});
                }
            }
            window.__JND_COMPONENT_OPERATION_HOOKS = hooks;
        }
        const {originalAdd, originalRemove, wrap} = hooks;
        const originalTimeout = window.setTimeout.bind(window);
        let sequence = 0, stopped = false;
        const report = (operation, result, errorCode) => {
            try { window.chrome?.webview?.postMessage({type:'jnd-component-operation', schemaVersion:1,
                documentToken:token, operationId:operation.id, source:operation.source, action:operation.action,
                phase:result === 'accepted' ? 'accepted' : 'completed', result, ...(errorCode ? {errorCode} : {})}); } catch (_) {}
        };
        function complete(operation, result, errorCode) {
            if (!pending.delete(operation)) return;
            clearTimeout(operation.timeout);
            report(operation, result, errorCode);
        }
        function settle(operation) {
            if (!operation.sealed || operation.waiting) return;
            complete(operation, operation.failed ? 'failure' : operation.handled ? 'success' : 'failure',
                operation.failed || (!operation.handled ? 'component.handler-unavailable' : undefined));
        }
        function identify(event) {
            if (stopped || !event.isTrusted || window.__JND_COMPONENT_OPERATIONS_TOKEN !== token) return null;
            if (event.type === 'keydown') {
                if (event.repeat || event.code !== 'Space' || event.defaultPrevented || !window.__JND_INJECTED_COMPONENTS?.daxiaochao ||
                    event.target?.closest?.('input, textarea, [contenteditable=true]') || !document.querySelector('#createIframe #mizhu, #bgDiv #mizhu')) return null;
                return {source:'daxiaochao', action:'shortcut'};
            }
            const path = event.composedPath().filter(node => node instanceof Element);
            if (path.some(node => node.id === 'layaCanvas')) return null;
            const source = path.some(node => node.matches(pouch)) ? 'jinnangdai'
                : path.some(node => node.matches(cheatSheet)) ? 'daxiaochao' : null;
            if (source === 'jinnangdai' && !window.__JND_INJECTED_COMPONENTS?.runtime ||
                source === 'daxiaochao' && !window.__JND_INJECTED_COMPONENTS?.daxiaochao) return null;
            if (!source || !path.some(node => node.matches(controls + ', #jnd-dot, .ac-tooltip') ||
                typeof node.onclick === 'function' || typeof node.onmousedown === 'function')) return null;
            const input = path.find(node => node.matches('input, select, textarea'));
            if (input?.matches('input[type="password"]') || (input && event.type === 'click')) return null;
            return {source, action:event.type === 'change' ? 'configure' :
                path.some(node => node.matches('#jnd-dot, .jnd-panel-collapse')) ? 'toggle-panel' : 'activate-control'};
        }
        function begin(event) {
            if (operations.has(event)) return operations.get(event);
            const identity = identify(event);
            if (!identity || pending.size >= 120) return null;
            const operation = {...identity, id:token+':'+(++sequence), waiting:0, handled:false, sealed:false, failed:null};
            operations.set(event, operation); pending.add(operation); report(operation, 'accepted');
            operation.timeout = originalTimeout(() => complete(operation, 'failure', 'component.timeout'), 30000);
            originalTimeout(() => { operation.sealed = true; settle(operation); }, 0);
            return operation;
        }
        function invoke(event, call) {
            const operation = operations.get(event) || begin(event);
            if (!operation || !pending.has(operation)) return call();
            operation.handled = true;
            try {
                const value = call();
                if (value && typeof value.then === 'function') {
                    operation.waiting++;
                    Promise.resolve(value).then(() => { operation.waiting--; settle(operation); }, () => {
                        operation.failed = 'component.handler-rejected'; operation.waiting--; settle(operation);
                    });
                }
                return value;
            } catch (error) { operation.failed = 'component.handler-threw'; throw error; }
        }
        hooks.invoke = invoke;
        const observe = event => {
            if (!identify(event)) return;
            // Inline HTML attributes are compiled without invoking the setter.
            for (const node of event.composedPath()) {
                const property = 'on' + event.type, listener = node?.[property];
                if (typeof listener === 'function') {
                    const wrapped = wrap(listener);
                    if (wrapped !== listener) node[property] = wrapped;
                }
            }
        };
        for (const type of tracked) originalAdd.call(document, type, observe, true);
        const dispose = event => {
            if (event?.persisted || stopped) return;
            stopped = true;
            for (const operation of [...pending]) complete(operation, 'cancelled');
            for (const type of tracked) originalRemove.call(document, type, observe, true);
            originalRemove.call(window, 'pagehide', dispose);
            if (hooks.invoke === invoke) hooks.invoke = null;
        };
        window.__JND_COMPONENT_OPERATIONS_DISPOSE = dispose;
        originalAdd.call(window, 'pagehide', dispose);
    })();
    """;
}
