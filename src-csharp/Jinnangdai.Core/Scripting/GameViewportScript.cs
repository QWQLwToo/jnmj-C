namespace Jinnangdai.Core.Scripting;

internal static class GameViewportScript
{
    // The overlay belongs to the document root, outside the game/plugin stacking contexts.
    internal const string Install = """
    runComponent('viewport-fit', function installGameViewportFit() {
        const normalize = value => Number.isFinite(value) ? Math.min(1.5, Math.max(0.25, value)) : 1;
        const mode = window.__JND_GAME_VIEWPORT_FIT_PENDING_MODE ?? __jndViewportMode;
        const scale = normalize(window.__JND_GAME_VIEWPORT_FIT_PENDING_SCALE ?? __jndViewportScale);
        delete window.__JND_GAME_VIEWPORT_FIT_PENDING_MODE;
        delete window.__JND_GAME_VIEWPORT_FIT_PENDING_SCALE;
        const existing = window.__JND_GAME_VIEWPORT_FIT_CONTROLLER;
        if (existing?.setMode) { existing.setScale(scale); existing.setMode(mode); return; }
        const styleNames = ['width', 'height', 'left', 'top', 'max-width', 'max-height'];
        const controller = { mode, scale, state: null, overlay: null, scheduled: false, renderScheduled: false, drag: null };
        window.__JND_GAME_VIEWPORT_FIT_CONTROLLER = controller;
        const persistScale = () => {
            try { window.chrome?.webview?.postMessage({ type: 'jnd-game-viewport-scale', scale: controller.scale }); } catch (_) {}
        };
        const finishDrag = event => {
            const drag = controller.drag;
            if (!drag || (event && event.pointerId !== drag.id)) return;
            event?.preventDefault();
            controller.drag = null;
            try { drag.handle.releasePointerCapture(drag.id); } catch (_) {}
            persistScale();
        };
        const removeOverlay = () => {
            finishDrag();
            controller.overlay?.remove();
            controller.overlay = null;
        };
        const restore = () => {
            removeOverlay();
            const state = controller.state;
            if (state) for (const name of styleNames) {
                const original = state.originalStyles[name];
                if (original.value) state.canvas.style.setProperty(name, original.value, original.priority);
                else state.canvas.style.removeProperty(name);
            }
            controller.state = null;
        };
        const capture = canvas => {
            if (controller.state?.canvas === canvas) return controller.state;
            restore();
            const width = Number(canvas.width), height = Number(canvas.height);
            const hasSourceDimensions = canvas.hasAttribute('width') && canvas.hasAttribute('height') && width > 0 && height > 0;
            return controller.state = { canvas, sourceWidth: hasSourceDimensions ? width : 1600,
                sourceHeight: hasSourceDimensions ? height : 900, hasSourceDimensions,
                originalStyles: Object.fromEntries(styleNames.map(name => [name, {
                    value: canvas.style.getPropertyValue(name), priority: canvas.style.getPropertyPriority(name)
                }])) };
        };
        const findDockLeft = canvas => {
            let dockLeft = window.innerWidth;
            const nodes = document.body ? document.body.querySelectorAll('*') : [];
            for (let i = 0; i < nodes.length && i < 2500; i++) {
                const node = nodes[i];
                if (node === canvas || controller.overlay?.contains?.(node) || node === controller.overlay ||
                    node.contains?.(canvas) || canvas.contains?.(node)) continue;
                const style = getComputedStyle(node);
                if (style.display === 'none' || style.visibility === 'hidden' || (style.position !== 'fixed' && style.position !== 'sticky')) continue;
                const rect = node.getBoundingClientRect();
                if (rect.width < 180 || rect.width > 520 || rect.height < window.innerHeight * 0.45 ||
                    rect.right < window.innerWidth - 6 || rect.left <= window.innerWidth * 0.55) continue;
                dockLeft = Math.min(dockLeft, rect.left);
            }
            return Math.max(0, dockLeft);
        };
        const createOverlay = () => {
            if (controller.overlay?.isConnected) return controller.overlay;
            const overlay = document.createElement('div');
            overlay.id = 'jnd-game-viewport-handles';
            overlay.setAttribute('aria-label', '调整游戏画面大小');
            overlay.style.cssText = 'position:fixed;box-sizing:border-box;border:1px solid #ffe284;pointer-events:none;z-index:2147483647;';
            const corners = [
                { x: -1, y: -1, css: 'left:0;top:0;', cursor: 'nwse-resize' },
                { x: 1, y: -1, css: 'right:0;top:0;', cursor: 'nesw-resize' },
                { x: -1, y: 1, css: 'left:0;bottom:0;', cursor: 'nesw-resize' },
                { x: 1, y: 1, css: 'right:0;bottom:0;', cursor: 'nwse-resize' }
            ];
            for (const corner of corners) {
                const handle = document.createElement('div');
                handle.setAttribute('role', 'slider');
                handle.setAttribute('aria-label', '拖动以等比例调整游戏画面');
                handle.setAttribute('aria-valuemin', '25');
                handle.setAttribute('aria-valuemax', '150');
                handle.tabIndex = 0;
                handle.style.cssText = `position:absolute;${corner.css}width:20px;height:20px;box-sizing:border-box;border:2px solid #fff2b3;border-radius:3px;background:#9b6a00;pointer-events:auto;touch-action:none;cursor:${corner.cursor};`;
                handle.addEventListener('pointerdown', event => {
                    if (controller.mode !== 'Manual' || (event.button != null && event.button !== 0)) return;
                    event.preventDefault(); event.stopPropagation();
                    const rect = controller.state?.canvas.getBoundingClientRect();
                    if (!rect?.width || !rect?.height) return;
                    controller.drag = { id: event.pointerId, handle, corner, x: event.clientX, y: event.clientY,
                        width: rect.width, height: rect.height, scale: controller.scale };
                    try { handle.setPointerCapture(event.pointerId); } catch (_) {}
                }, true);
                handle.addEventListener('lostpointercapture', finishDrag);
                handle.addEventListener('keydown', event => {
                    const delta = { ArrowUp: 0.025, ArrowRight: 0.025, ArrowDown: -0.025, ArrowLeft: -0.025 }[event.key];
                    if (event.key !== 'Home' && delta == null) return;
                    event.preventDefault(); event.stopPropagation();
                    controller.setScale(event.key === 'Home' ? 1 : controller.scale + delta);
                    persistScale();
                });
                overlay.appendChild(handle);
            }
            document.documentElement.appendChild(overlay);
            controller.overlay = overlay;
            return overlay;
        };
        const fit = () => {
            controller.scheduled = false;
            const canvas = document.querySelector('canvas#layaCanvas');
            if (controller.mode === 'Disabled' || !canvas) { restore(); return; }
            const state = capture(canvas);
            if (!state.hasSourceDimensions && canvas.hasAttribute('width') && canvas.hasAttribute('height') && canvas.width > 0 && canvas.height > 0) {
                state.sourceWidth = canvas.width; state.sourceHeight = canvas.height; state.hasSourceDimensions = true;
            }
            const containerRect = canvas.parentElement?.getBoundingClientRect();
            const containerLeft = containerRect?.left || 0, containerTop = containerRect?.top || 0;
            const availableWidth = Math.min(containerRect?.width || window.innerWidth, Math.max(0, findDockLeft(canvas) - containerLeft));
            const availableHeight = containerRect?.height || window.innerHeight;
            const baseScale = Math.min(availableWidth / state.sourceWidth, availableHeight / state.sourceHeight);
            const factor = baseScale * (controller.mode === 'Manual' ? controller.scale : 1);
            const width = Math.floor(state.sourceWidth * factor), height = Math.floor(state.sourceHeight * factor);
            const apply = (name, value) => {
                if (canvas.style.getPropertyValue(name) !== value || canvas.style.getPropertyPriority(name) !== 'important')
                    canvas.style.setProperty(name, value, 'important');
            };
            apply('width', width + 'px'); apply('height', height + 'px');
            apply('left', Math.max(0, Math.floor((availableWidth - width) / 2)) + 'px');
            apply('top', Math.max(0, Math.floor((availableHeight - height) / 2)) + 'px');
            apply('max-width', 'none'); apply('max-height', 'none');
            if (controller.mode !== 'Manual') { removeOverlay(); return; }
            const rect = canvas.getBoundingClientRect(), overlay = createOverlay();
            // Keep handles inside the visible area, including 100% fit at a WebView edge.
            const left = Math.max(0, rect.left), top = Math.max(0, rect.top);
            overlay.style.left = left + 'px'; overlay.style.top = top + 'px';
            overlay.style.width = Math.max(0, Math.min(rect.left + rect.width, containerLeft + availableWidth, window.innerWidth) - left) + 'px';
            overlay.style.height = Math.max(0, Math.min(rect.top + rect.height, containerTop + availableHeight, window.innerHeight) - top) + 'px';
            for (const handle of overlay.children) handle.setAttribute('aria-valuenow', String(Math.round(controller.scale * 100)));
        };
        const schedule = () => {
            if (controller.scheduled) return;
            controller.scheduled = true;
            setTimeout(() => (window.requestAnimationFrame || (cb => setTimeout(cb, 0)))(fit), 100);
        };
        const render = () => {
            if (controller.renderScheduled) return;
            controller.renderScheduled = true;
            (window.requestAnimationFrame || (cb => setTimeout(cb, 0)))(() => { controller.renderScheduled = false; fit(); });
        };
        controller.setMode = mode => {
            finishDrag();
            controller.mode = ['Disabled', 'SmartMatch', 'Manual'].includes(mode) ? mode : 'Disabled';
            render();
        };
        controller.setScale = scale => { controller.scale = normalize(Number(scale)); render(); return controller.scale; };
        controller.refresh = schedule;
        addEventListener('pointermove', event => {
            const drag = controller.drag;
            if (!drag || event.pointerId !== drag.id) return;
            event.preventDefault(); event.stopPropagation();
            // Project onto the original aspect-ratio diagonal; both directions can shrink.
            const dx = (event.clientX - drag.x) * drag.corner.x;
            const dy = (event.clientY - drag.y) * drag.corner.y;
            const delta = (dx * drag.width + dy * drag.height) / (drag.width * drag.width + drag.height * drag.height);
            controller.setScale(drag.scale * (1 + delta));
        }, { capture: true, passive: false });
        addEventListener('pointerup', finishDrag, true);
        addEventListener('pointercancel', finishDrag, true);
        addEventListener('blur', () => finishDrag());
        addEventListener('resize', schedule, { passive: true });
        addEventListener('orientationchange', schedule, { passive: true });
        new MutationObserver(records => {
            if (!records || records.some(r => r.target !== controller.overlay && !controller.overlay?.contains?.(r.target))) schedule();
        }).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['style', 'class', 'width', 'height'] });
        if (window.ResizeObserver) new ResizeObserver(schedule).observe(document.documentElement);
        schedule();
    });
    """;
}
