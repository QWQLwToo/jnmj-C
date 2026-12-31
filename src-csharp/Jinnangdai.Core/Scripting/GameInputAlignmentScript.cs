namespace Jinnangdai.Core.Scripting;

internal static class GameInputAlignmentScript
{
    internal const string Install = """
    runComponent('game-input-alignment', function installGameInputAlignment() {
        if (window.__JND_GAME_INPUT_ALIGNMENT) return;
        const controller = { binding: null, styles: null, timer: null, paused: false, corrections: 0 };
        window.__JND_GAME_INPUT_ALIGNMENT = controller;
        const names = ['left', 'top', 'transform', '-webkit-transform', 'transform-origin'];
        const restoreStyles = () => {
            const state = controller.styles;
            controller.styles = null;
            if (!state) return;
            for (const name of names) {
                if (state.node.style.getPropertyValue(name) !== state.applied[name]) continue;
                const original = state.original[name];
                if (original.value) state.node.style.setProperty(name, original.value, original.priority);
                else state.node.style.removeProperty(name);
            }
        };
        const replaceFocusedLoop = (binding, field, from, to) => {
            const laya = binding.laya, timer = laya?.systemTimer;
            if (!field?.focus || field.destroyed || !laya?.Browser?.onPC ||
                typeof timer?.clear !== 'function' || typeof timer?.frameLoop !== 'function') return;
            // Laya keys timers by caller AND method identity. A field focused before
            // binding (or across BFCache restore) still holds the previous method.
            // Migrate it so blur clears the correct callback without leaking a loop.
            timer.clear(field, from);
            timer.frameLoop(1, field, to);
        };
        const align = field => {
            const laya = window.Laya, stage = laya?.stage, input = laya?.Input;
            const native = field.nativeInput, container = input?.inputContainer;
            const canvas = document.querySelector('canvas#layaCanvas');
            // Only the engine's own focused editor is ours. Login/plugin HTML inputs,
            // text contents, selection, IME composition and focus stay with their owners.
            if (!field.focus || field.destroyed || !native?.isConnected || native.target !== field ||
                native.parentElement !== container || !container?.style || !canvas || !stage ||
                typeof field.localToGlobal !== 'function' || !(canvas.width > 0 && canvas.height > 0)) return;
            const rect = canvas.getBoundingClientRect();
            if (!(rect.width > 0 && rect.height > 0)) return;
            // The runtime owns MouseManager correction. DOM editing must not depend
            // on its stale _canvasTransform, nor modify that shared mouse matrix.
            let a = rect.width / canvas.width, b = 0, c = 0, d = rect.height / canvas.height;
            let left = rect.left, top = rect.top;
            const css = getComputedStyle(canvas);
            if (css.transform && css.transform !== 'none' && window.DOMMatrixReadOnly) {
                const m = new DOMMatrixReadOnly(css.transform);
                if (!m.is2D) return;
                const width = Number.parseFloat(css.width), height = Number.parseFloat(css.height);
                const xs = [0, m.a * width, m.c * height, m.a * width + m.c * height];
                const ys = [0, m.b * width, m.d * height, m.b * width + m.d * height];
                const minX = Math.min(...xs), minY = Math.min(...ys);
                const sx = rect.width / (Math.max(...xs) - minX), sy = rect.height / (Math.max(...ys) - minY);
                a = m.a * width / canvas.width * sx; c = m.c * height / canvas.height * sx;
                b = m.b * width / canvas.width * sy; d = m.d * height / canvas.height * sy;
                left -= minX * sx; top -= minY * sy;
            }
            const padding = field.padding || [0, 0, 0, 0];
            const project = (x, y) => {
                const point = field.localToGlobal(new laya.Point(x, y), true);
                // localToGlobal stops before the stage's rendering transform.
                const m = stage._transform;
                const px = point.x, py = point.y;
                if (m) { point.x = m.a * px + m.c * py + m.tx; point.y = m.b * px + m.d * py + m.ty; }
                return { x: left + a * point.x + c * point.y, y: top + b * point.x + d * point.y };
            };
            const x = Number(padding[3]) || 0, y = Number(padding[0]) || 0;
            const origin = project(x, y), right = project(x + 1, y), bottom = project(x, y + 1);
            const parent = container.offsetParent, parentRect = parent?.getBoundingClientRect();
            const sx = parent?.offsetWidth > 0 ? parentRect.width / parent.offsetWidth : 1;
            const sy = parent?.offsetHeight > 0 ? parentRect.height / parent.offsetHeight : 1;
            const parentLeft = parent ? parentRect.left + ((parent.clientLeft || 0) - (parent.scrollLeft || 0)) * sx : -(window.scrollX || 0);
            const parentTop = parent ? parentRect.top + ((parent.clientTop || 0) - (parent.scrollTop || 0)) * sy : -(window.scrollY || 0);
            const values = [(origin.x - parentLeft) / sx, (origin.y - parentTop) / sy,
                (right.x - origin.x) / sx, (right.y - origin.y) / sy, (bottom.x - origin.x) / sx, (bottom.y - origin.y) / sy];
            if (!values.every(Number.isFinite) || sx <= 0 || sy <= 0) return;
            const [tx, ty, ma, mb, mc, md] = values;
            const transform = `matrix(${ma},${mb},${mc},${md},0,0)`;
            const styles = { left: tx + 'px', top: ty + 'px', transform, '-webkit-transform': transform, 'transform-origin': '0px 0px' };
            if (controller.styles?.node !== container) {
                restoreStyles();
                controller.styles = { node: container, original: Object.fromEntries(names.map(name => [name, {
                    value: container.style.getPropertyValue(name), priority: container.style.getPropertyPriority(name)
                }])), applied: {} };
            }
            for (const [name, value] of Object.entries(styles)) {
                if (container.style.getPropertyValue(name) !== value) container.style.setProperty(name, value);
                controller.styles.applied[name] = container.style.getPropertyValue(name);
            }
            controller.corrections++;
        };
        const release = () => {
            const binding = controller.binding;
            controller.binding = null;
            if (!binding) return;
            binding.active = false;
            if (binding.prototype._syncInputTransform === binding.wrapper) binding.prototype._syncInputTransform = binding.original;
            restoreStyles();
            const field = binding.input.inputElement?.target;
            if (field?.focus && !field.destroyed) {
                const current = binding.prototype._syncInputTransform;
                replaceFocusedLoop(binding, field, binding.wrapper, current);
                current.call(field);
            }
        };
        const bind = () => {
            if (controller.paused) return;
            const input = window.Laya?.Input, prototype = input?.prototype;
            if (controller.binding && controller.binding.prototype === prototype && prototype?._syncInputTransform === controller.binding.wrapper) return;
            release();
            if (typeof prototype?._syncInputTransform !== 'function' || !window.Laya?.Point) return;
            const binding = { laya: window.Laya, input, prototype, original: prototype._syncInputTransform, active: true };
            binding.wrapper = function(...args) {
                const result = binding.original.apply(this, args);
                if (binding.active && !controller.paused) {
                    // An optional compatibility correction must not abort the engine
                    // focus handler or its frame loop when the host API changes.
                    try { align(this); } catch (_) { controller.failures = (controller.failures || 0) + 1; }
                }
                return result;
            };
            controller.binding = binding;
            prototype._syncInputTransform = binding.wrapper;
            const field = input.inputElement?.target;
            if (field?.focus) {
                replaceFocusedLoop(binding, field, binding.original, binding.wrapper);
                binding.wrapper.call(field);
            }
        };
        controller.refresh = bind;
        const inputEvents = ['mousedown', 'touchstart', 'focusin'];
        const listen = () => inputEvents.forEach(name => addEventListener(name, bind, { capture: true, passive: true }));
        const unlisten = () => inputEvents.forEach(name => window.removeEventListener?.(name, bind, true));
        bind();
        // Discover a newly loaded engine before its very first focus/click, even
        // when it was replaced between the inexpensive one-second probes.
        listen();
        // Geometry is updated by Laya's existing focused-editor loop, not a second
        // observer/frame loop. This cheap probe only discovers late/replaced engines.
        controller.timer = setInterval(bind, 1000);
        addEventListener('pagehide', () => { controller.paused = true; clearInterval(controller.timer); controller.timer = null; unlisten(); release(); });
        addEventListener('pageshow', () => { if (!controller.paused) return; controller.paused = false; bind(); listen(); controller.timer = setInterval(bind, 1000); });
    });
    """;
}
