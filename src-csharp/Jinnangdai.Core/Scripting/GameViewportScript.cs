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
        if (existing?.setMode) { existing.setScale(scale); existing.setHandlesVisible?.(window.__JND_GAME_VIEWPORT_HANDLES_VISIBLE === true); existing.setMode(mode); return; }
        const styleNames = ['width', 'height', 'left', 'top', 'max-width', 'max-height', 'position', 'transform', 'transform-origin', 'clip-path'];
        const matrixNames = ['a', 'b', 'c', 'd', 'tx', 'ty'];
        const handlesVisible = window.__JND_GAME_VIEWPORT_HANDLES_VISIBLE === true;
        const controller = { mode, scale, handlesVisible, quality: null, qualitySignature: null, state: null, overlay: null, scheduled: false, renderScheduled: false,
            drag: null, contentRect: null, signature: null, timer: null, input: null, fitCount: 0, viewport: null,
            paused: false, timeout: null, animation: null, dockDirty: true, dockNodes: [],
            observedCanvas: null, observedParent: null, probeSignature: null, lastDockScan: 0, dockPending: false };
        window.__JND_GAME_VIEWPORT_FIT_CONTROLLER = controller;
        const persistScale = () => {
            if (controller.mode !== 'Manual') return;
            try { window.chrome?.webview?.postMessage({ type: 'jnd-game-viewport-scale', scale: controller.scale, revision: window.__JND_GAME_VIEWPORT_REVISION ?? 0 }); } catch (_) {}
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
            const drag = controller.drag;
            controller.drag = null;
            try { drag?.handle.releasePointerCapture(drag.id); } catch (_) {}
            controller.overlay?.remove();
            controller.overlay = null;
        };
        const restore = () => {
            removeOverlay();
            restoreInput();
            const state = controller.state;
            rememberEngineStyles();
            if (state) for (const name of styleNames) {
                const original = state.originalStyles[name];
                if (original.value) state.canvas.style.setProperty(name, original.value, original.priority);
                else state.canvas.style.removeProperty(name);
            }
            controller.state = null;
            controller.contentRect = null;
            controller.signature = null;
        };
        const capture = canvas => {
            if (controller.state?.canvas === canvas) return controller.state;
            restore();
            return controller.state = { canvas, appliedStyles: {},
                originalStyles: Object.fromEntries(styleNames.map(name => [name, {
                    value: canvas.style.getPropertyValue(name), priority: canvas.style.getPropertyPriority(name)
                }])) };
        };
        // Mutation records are delivered after our writes too. Compare final
        // values, not a time flag: an engine write can occur later in that frame.
        const rememberEngineStyles = () => {
            const state = controller.state;
            if (!state) return false;
            let changed = false;
            for (const [name, applied] of Object.entries(state.appliedStyles)) {
                const value = state.canvas.style.getPropertyValue(name), priority = state.canvas.style.getPropertyPriority(name);
                if (value === applied.value && priority === applied.priority) continue;
                state.originalStyles[name] = { value, priority };
                changed = true;
            }
            return changed;
        };
        // Same 1600 x 900 content-layer selection as the built-in small-note plugin,
        // kept here so viewport fitting also works when that plugin is disabled.
        const readContent = canvas => {
            const stage = window.Laya?.stage, container = stage?._children?.[0];
            const stageWidth = Number(stage?.width), stageHeight = Number(stage?.height);
            const fallback = { left: 0, top: 0, width: 1, height: 1 };
            if (!container || !(stageWidth > 0 && stageHeight > 0) || !Number.isFinite(stageWidth + stageHeight)) return fallback;
            const number = (value, defaultValue) => Number.isFinite(Number(value)) ? Number(value) : defaultValue;
            const candidate = (node, index) => {
                if (!node || node.destroyed || node.visible === false) return null;
                let x = number(node.x, 0), y = number(node.y, 0);
                let width = 1600 * number(node.scaleX, 1), height = 900 * number(node.scaleY, 1);
                try {
                    if (typeof node.localToGlobal === 'function') {
                        const point = (x, y) => window.Laya.Point ? new window.Laya.Point(x, y) : { x, y };
                        const origin = node.localToGlobal(point(0, 0), true);
                        const right = node.localToGlobal(point(1600, 0), true);
                        const bottom = node.localToGlobal(point(0, 900), true);
                        x = origin.x; y = origin.y; width = right.x - x; height = bottom.y - y;
                        if (Math.abs(right.y - y) > 0.01 || Math.abs(bottom.x - x) > 0.01) return null;
                    } else if (node !== container) return null;
                } catch (_) { return null; }
                if (![x, y, width, height].every(Number.isFinite) || width <= 0 || height <= 0) return null;
                const score = 10 * (Math.abs(x + width / 2 - stageWidth / 2) / stageWidth +
                    Math.abs(y + height / 2 - stageHeight / 2) / stageHeight) + Math.abs(width / height - 1600 / 900) +
                    10 * (Math.max(0, -x) / stageWidth + Math.max(0, -y) / stageHeight +
                    Math.max(0, x + width - stageWidth) / stageWidth + Math.max(0, y + height - stageHeight) / stageHeight) +
                    1 / Math.min(width / 1600, height / 900) - 0.0001 * Math.max(-1, index);
                return { left: x / stageWidth, top: y / stageHeight, width: width / stageWidth, height: height / stageHeight, score };
            };
            let best = candidate(container, -1);
            Array.from(container._children || []).forEach((node, index) => {
                const next = candidate(node, index);
                if (next && (!best || next.score < best.score)) best = next;
            });
            if (!best) return fallback;
            const transform = stage.transform;
            if (transform && Number.isFinite(transform.a) && Number.isFinite(transform.d) &&
                !transform.b && !transform.c && transform.a > 0 && transform.d > 0 && canvas.width > 0 && canvas.height > 0) {
                best.left = (best.left * stageWidth * transform.a + (transform.tx || 0)) / canvas.width;
                best.top = (best.top * stageHeight * transform.d + (transform.ty || 0)) / canvas.height;
                best.width *= stageWidth * transform.a / canvas.width;
                best.height *= stageHeight * transform.d / canvas.height;
            }
            return best;
        };
        const sameMatrix = (matrix, values) => values && matrixNames.every(name => matrix[name] === values[name]);
        const writeMatrix = (matrix, values) => {
            if (typeof matrix.setTo === 'function') matrix.setTo(...matrixNames.map(name => values[name]));
            else Object.assign(matrix, values);
        };
        const restoreInput = () => {
            const input = controller.input;
            if (input && sameMatrix(input.matrix, input.applied)) writeMatrix(input.matrix, input.original);
            controller.input = null;
        };
        const syncInput = (canvas, rect) => {
            // The runtime fixes MouseManager.initEvent using the real canvas bounds.
            // Applying our matrix as well would correct the same click twice.
            try {
                if (window.__JND?.getOfficialCanvasInputDiagnostics?.()?.available === true) { restoreInput(); return; }
            } catch (_) {}
            const matrix = window.Laya?.stage?._canvasTransform;
            if (!matrix || !matrixNames.every(name => Number.isFinite(matrix[name])) || !(canvas.width > 0 && canvas.height > 0)) { restoreInput(); return; }
            if (controller.input?.matrix !== matrix) restoreInput();
            let input = controller.input;
            if (!input || !sameMatrix(matrix, input.applied)) {
                input = controller.input = { matrix, original: Object.fromEntries(matrixNames.map(name => [name, matrix[name]])) };
            }
            // Use the actual content quad when available. The bounding rectangle
            // loses rotation and skew from page zoom or transformed host layouts,
            // which makes the game draw at one location and hit-test another.
            let quad = null;
            try { quad = canvas.getBoxQuads?.({ box: 'content' })?.[0] || null; } catch (_) {}
            if (quad && [quad.p1, quad.p2, quad.p3, quad.p4].every(point =>
                point && Number.isFinite(point.x) && Number.isFinite(point.y))) {
                const expectedRightBottomX = quad.p2.x + quad.p4.x - quad.p1.x;
                const expectedRightBottomY = quad.p2.y + quad.p4.y - quad.p1.y;
                if (Math.abs(expectedRightBottomX - quad.p3.x) > 0.5 ||
                    Math.abs(expectedRightBottomY - quad.p3.y) > 0.5) { restoreInput(); return; }
                input.applied = {
                    a: (quad.p2.x - quad.p1.x) / canvas.width,
                    b: (quad.p2.y - quad.p1.y) / canvas.width,
                    c: (quad.p4.x - quad.p1.x) / canvas.height,
                    d: (quad.p4.y - quad.p1.y) / canvas.height,
                    tx: quad.p1.x + (window.scrollX || 0),
                    ty: quad.p1.y + (window.scrollY || 0)
                };
            } else {
                // Older WebView2 runtimes expose only the axis-aligned rectangle.
                input.applied = { a: rect.width / canvas.width, b: 0, c: 0, d: rect.height / canvas.height,
                    tx: rect.left + (window.scrollX || 0), ty: rect.top + (window.scrollY || 0) };
            }
            if (!sameMatrix(matrix, input.applied)) writeMatrix(matrix, input.applied);
        };
        const findDockLeft = canvas => {
            let dockLeft = document.documentElement.clientWidth || window.innerWidth;
            if (controller.dockDirty) {
                controller.dockDirty = false;
                controller.lastDockScan = Date.now();
                controller.dockNodes = Array.from(document.body ? document.body.querySelectorAll('*') : []).slice(0, 2500).filter(node => {
                    if (node === canvas || controller.overlay?.contains?.(node) || node === controller.overlay || node.contains?.(canvas) || canvas.contains?.(node)) return false;
                    const position = getComputedStyle(node).position;
                    return position === 'fixed' || position === 'sticky';
                });
            }
            const nodes = controller.dockNodes;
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
        const measure = canvas => {
            let rect = canvas.parentElement?.getBoundingClientRect();
            // Laya's positioned container has no intrinsic size: its only child is
            // an absolute canvas. Such a container uses the WebView as its viewport.
            if (canvas.parentElement?.id === 'layaContainer' && rect) {
                // The engine may leave the previous inline container size behind.
                // The WebView, rather than that stale box, owns the available area.
                rect = { left: rect.left, top: rect.top, width: Math.max(0, window.innerWidth - rect.left), height: Math.max(0, window.innerHeight - rect.top) };
            } else if (rect?.width === 0 && rect?.height === 0 && canvas.getBoundingClientRect().width > 0) rect = null;
            const left = Math.max(0, rect?.left || 0), top = Math.max(0, rect?.top || 0);
            const right = Math.min(window.innerWidth, (rect?.left || 0) + (rect?.width ?? window.innerWidth), findDockLeft(canvas));
            const bottom = Math.min(window.innerHeight, (rect?.top || 0) + (rect?.height ?? window.innerHeight));
            const width = canvas.hasAttribute('width') && canvas.width > 0 ? canvas.width : 1600;
            const height = canvas.hasAttribute('height') && canvas.height > 0 ? canvas.height : 900;
            const content = readContent(canvas);
            return { width, height, content, left, top, right, bottom };
        };
        const signature = (canvas, layout) => {
            const parent = canvas.offsetParent, rect = parent?.getBoundingClientRect();
            return JSON.stringify([layout, window.devicePixelRatio || 1, [rect?.left, rect?.top, parent?.clientLeft, parent?.clientTop, parent?.scrollLeft, parent?.scrollTop],
                styleNames.map(name => [canvas.style.getPropertyValue(name), canvas.style.getPropertyPriority(name)]),
                matrixNames.map(name => window.Laya?.stage?._canvasTransform?.[name])]);
        };
        const probeSignature = canvas => {
            const parent = canvas.parentElement, rect = parent?.getBoundingClientRect(), stage = window.Laya?.stage;
            const offsetParent = canvas.offsetParent, offsetRect = offsetParent?.getBoundingClientRect();
            return JSON.stringify([window.innerWidth, window.innerHeight, window.devicePixelRatio || 1,
                canvas.width, canvas.height, [rect?.left, rect?.top, rect?.width, rect?.height],
                [offsetRect?.left, offsetRect?.top, offsetParent?.clientLeft, offsetParent?.clientTop, offsetParent?.scrollLeft, offsetParent?.scrollTop],
                stage?.width, stage?.height, stage?.scaleMode, readContent(canvas),
                matrixNames.map(name => stage?._canvasTransform?.[name])]);
        };
        const projectContent = (canvas, content) => {
            const rect = canvas.getBoundingClientRect();
            return { left: rect.left + rect.width * content.left, top: rect.top + rect.height * content.top,
                width: rect.width * content.width, height: rect.height * content.height };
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
                    const rect = controller.contentRect;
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
        const restoreQuality = () => {
            const quality = controller.quality;
            controller.quality = null; controller.qualitySignature = null;
            if (!quality) return;
            try {
                if (quality.stage.useRetinalCanvas === true) quality.stage.useRetinalCanvas = quality.original;
                quality.stage.setScreenSize?.(window.innerWidth * (window.devicePixelRatio || 1), window.innerHeight * (window.devicePixelRatio || 1));
            } catch (_) {}
        };
        const syncQuality = () => {
            const stage = window.Laya?.stage;
            // Only the engine owns the drawing buffer. Never assign canvas.width/height:
            // doing so would reset a live WebGL context and discard its render state.
            if (!stage || !('useRetinalCanvas' in stage) || typeof stage.setScreenSize !== 'function') return;
            // NOSCALE uses design pixels as game coordinates; a viewport-sized
            // retinal buffer would crop that scene rather than sharpen it.
            if (!['showall', 'noborder'].includes(stage.scaleMode)) { restoreQuality(); return; }
            if (controller.quality?.stage !== stage) {
                restoreQuality();
                controller.quality = { stage, original: stage.useRetinalCanvas };
            }
            const cssWidth = Math.max(1, window.innerWidth), cssHeight = Math.max(1, window.innerHeight);
            const deviceRatio = Math.min(2, Math.max(0.25, Math.round((window.devicePixelRatio || 1) * 1e6) / 1e6));
            const budgetRatio = Math.sqrt(8300000 / (cssWidth * cssHeight));
            const ratio = Math.min(deviceRatio, budgetRatio);
            const quantize = budgetRatio < deviceRatio ? Math.floor : Math.round;
            const width = Math.max(1, quantize(cssWidth * ratio));
            const height = Math.max(1, quantize(cssHeight * ratio));
            const key = [width, height, stage.scaleMode].join('|');
            const canvas = controller.state?.canvas;
            if (controller.qualitySignature === key && stage.useRetinalCanvas === true && canvas?.width === width && canvas?.height === height) return;
            controller.qualitySignature = key;
            try { stage.useRetinalCanvas = true; stage.setScreenSize(width, height); }
            catch (_) { controller.qualitySignature = null; }
        };
        const fit = () => {
            controller.scheduled = false;
            if (controller.paused) return;
            const canvas = document.querySelector('canvas#layaCanvas');
            if (controller.mode === 'Disabled' || !canvas) { controller.probeSignature = null; restore(); return; }
            capture(canvas);
            syncQuality();
            const layout = measure(canvas), content = layout.content;
            controller.fitCount++; controller.viewport = { width: window.innerWidth, height: window.innerHeight };
            const availableWidth = layout.right - layout.left, availableHeight = layout.bottom - layout.top;
            if (!(availableWidth > 0 && availableHeight > 0)) {
                removeOverlay(); controller.contentRect = null; controller.signature = null;
                controller.probeSignature = probeSignature(canvas);
                return;
            }
            const baseScale = Math.min(availableWidth / (layout.width * content.width), availableHeight / (layout.height * content.height));
            const factor = baseScale * (controller.mode === 'Manual' ? controller.scale : 1);
            const width = Math.floor(layout.width * factor), height = Math.floor(layout.height * factor);
            // Offset the whole canvas so its CONTENT, including any nested-layer offset,
            // is centered. Derive every fit from source geometry, never the last CSS size.
            const left = layout.left + Math.floor((availableWidth - width * content.width) / 2) - width * content.left;
            const top = layout.top + Math.floor((availableHeight - height * content.height) / 2) - height * content.top;
            const offsetParent = canvas.offsetParent?.getBoundingClientRect();
            const parentLeft = (offsetParent?.left || 0) + (canvas.offsetParent?.clientLeft || 0) - (canvas.offsetParent?.scrollLeft || 0);
            const parentTop = (offsetParent?.top || 0) + (canvas.offsetParent?.clientTop || 0) - (canvas.offsetParent?.scrollTop || 0);
            const apply = (name, value) => {
                if (canvas.style.getPropertyValue(name) !== value || canvas.style.getPropertyPriority(name) !== 'important')
                    canvas.style.setProperty(name, value, 'important');
                // CSSOM canonicalizes sub-pixel numbers and shorthands. Keep
                // its actual value, or our own rounded write looks engine-owned.
                controller.state.appliedStyles[name] = { value: canvas.style.getPropertyValue(name), priority: canvas.style.getPropertyPriority(name) };
            };
            apply('width', width + 'px'); apply('height', height + 'px');
            apply('position', 'absolute'); apply('transform', 'none'); apply('transform-origin', '0px 0px');
            apply('left', (left - parentLeft) + 'px'); apply('top', (top - parentTop) + 'px');
            apply('max-width', 'none'); apply('max-height', 'none');
            apply('clip-path', `inset(${Math.max(0, layout.top - top)}px ${Math.max(0, left + width - layout.right)}px ${Math.max(0, top + height - layout.bottom)}px ${Math.max(0, layout.left - left)}px)`);
            syncInput(canvas, canvas.getBoundingClientRect());
            controller.contentRect = projectContent(canvas, content);
            controller.signature = signature(canvas, layout);
            controller.probeSignature = probeSignature(canvas);
            if (controller.mode !== 'Manual' || !controller.handlesVisible) { removeOverlay(); return; }
            const rect = controller.contentRect, overlay = createOverlay();
            // Keep handles inside the visible area, including 100% fit at a WebView edge.
            const overlayLeft = Math.max(layout.left, rect.left), overlayTop = Math.max(layout.top, rect.top);
            const overlayStyles = { left: overlayLeft + 'px', top: overlayTop + 'px',
                width: Math.max(0, Math.min(rect.left + rect.width, layout.right) - overlayLeft) + 'px',
                height: Math.max(0, Math.min(rect.top + rect.height, layout.bottom) - overlayTop) + 'px' };
            for (const [name, value] of Object.entries(overlayStyles)) if (overlay.style[name] !== value) overlay.style[name] = value;
            for (const handle of overlay.children) {
                const value = String(Math.round(controller.scale * 100));
                if (handle.getAttribute('aria-valuenow') !== value) handle.setAttribute('aria-valuenow', value);
            }
        };
        const schedule = () => {
            if (controller.paused || controller.mode === 'Disabled' || controller.scheduled) return;
            controller.scheduled = true;
            controller.animation = (window.requestAnimationFrame || (cb => setTimeout(cb, 0)))(() => {
                controller.animation = null;
                fit();
            });
        };
        const render = () => schedule();
        const rootObserver = new MutationObserver(records => {
            if (controller.mode !== 'Disabled' && !controller.paused && records?.length) controller.dockPending = true;
        });
        const canvasObserver = new MutationObserver(records => {
            if (records?.some(record => record.target !== controller.observedCanvas || record.attributeName !== 'style' || rememberEngineStyles())) schedule();
        });
        const resizeObserver = window.ResizeObserver ? new ResizeObserver(schedule) : null;
        const observeCanvas = canvas => {
            if (canvas === controller.observedCanvas && canvas?.parentElement === controller.observedParent) return;
            canvasObserver.disconnect();
            if (controller.observedCanvas) resizeObserver?.unobserve?.(controller.observedCanvas);
            if (controller.observedParent) resizeObserver?.unobserve?.(controller.observedParent);
            controller.observedCanvas = canvas || null;
            controller.observedParent = canvas?.parentElement || null;
            if (!canvas) return;
            canvasObserver.observe(canvas, { attributes: true, attributeFilter: ['style', 'width', 'height'] });
            if (controller.observedParent) canvasObserver.observe(controller.observedParent,
                { attributes: true, attributeFilter: ['style', 'class', 'width', 'height'] });
            resizeObserver?.observe(canvas);
            if (controller.observedParent) resizeObserver?.observe(controller.observedParent);
        };
        const updateTimer = () => {
            if (controller.timer !== null) clearInterval(controller.timer);
            rootObserver.disconnect?.(); canvasObserver.disconnect?.(); resizeObserver?.disconnect?.();
            controller.observedCanvas = controller.observedParent = null;
            const enabled = controller.mode !== 'Disabled' && !controller.paused;
            if (enabled) {
                rootObserver.observe(document.body || document.documentElement, { childList: true, subtree: true });
                observeCanvas(document.querySelector('canvas#layaCanvas'));
            }
            controller.timer = !enabled ? null : setInterval(() => {
                const canvas = document.querySelector('canvas#layaCanvas');
                if (canvas !== controller.observedCanvas || canvas?.parentElement !== controller.observedParent) {
                    observeCanvas(canvas);
                    schedule();
                }
                if (canvas) syncInput(canvas, canvas.getBoundingClientRect());
                if (controller.dockPending && Date.now() - controller.lastDockScan >= 5000) {
                    controller.dockPending = false;
                    controller.dockDirty = true;
                    schedule();
                }
                if (canvas !== controller.state?.canvas || (canvas && probeSignature(canvas) !== controller.probeSignature)) schedule();
            }, 2000);
        };
        controller.setMode = mode => {
            const next = ['Disabled', 'SmartMatch', 'Manual'].includes(mode) ? mode : 'Disabled';
            if (next === controller.mode) { schedule(); return; }
            controller.mode = next;
            if (next !== 'Manual') removeOverlay();
            controller.dockDirty = true;
            updateTimer();
            if (controller.mode === 'Disabled') { cancelScheduled(); restoreQuality(); restore(); } else render();
        };
        controller.setScale = scale => { controller.scale = normalize(Number(scale)); render(); return controller.scale; };
        controller.setHandlesVisible = visible => {
            controller.handlesVisible = visible === true;
            window.__JND_GAME_VIEWPORT_HANDLES_VISIBLE = controller.handlesVisible;
            if (!controller.handlesVisible) removeOverlay();
            render();
        };
        controller.getDiagnostics = () => ({ mode: controller.mode, scale: controller.scale,
            handlesVisible: controller.handlesVisible, contentRect: controller.contentRect,
            dpr: window.devicePixelRatio || 1, engineRetinal: controller.quality?.stage.useRetinalCanvas ?? null,
            qualityPolicy: 'automatic-dpr-max2-8.3mp', scaleMode: window.Laya?.stage?.scaleMode ?? null,
            canvasCss: (() => { const r = controller.state?.canvas.getBoundingClientRect(); return r ? { left: r.left, top: r.top, width: r.width, height: r.height } : null; })(),
            fitCount: controller.fitCount, viewport: controller.viewport,
            canvasWidth: controller.state?.canvas.width || 0, canvasHeight: controller.state?.canvas.height || 0 });
        controller.refresh = schedule;
        addEventListener('pointermove', event => {
            const drag = controller.drag;
            if (!drag || event.pointerId !== drag.id) return;
            event.preventDefault(); event.stopPropagation();
            // Project onto the original aspect-ratio diagonal; both directions can shrink.
            const dx = (event.clientX - drag.x) * drag.corner.x;
            const dy = (event.clientY - drag.y) * drag.corner.y;
            const delta = 2 * (dx * drag.width + dy * drag.height) / (drag.width * drag.width + drag.height * drag.height);
            controller.setScale(drag.scale * (1 + delta));
        }, { capture: true, passive: false });
        addEventListener('pointerup', finishDrag, true);
        addEventListener('pointercancel', finishDrag, true);
        addEventListener('blur', () => finishDrag());
        const invalidate = () => { controller.dockDirty = true; schedule(); };
        addEventListener('resize', invalidate, { passive: true });
        addEventListener('orientationchange', invalidate, { passive: true });
        addEventListener('focus', invalidate);
        document.addEventListener?.('visibilitychange', () => { if (!document.hidden) invalidate(); });
        window.visualViewport?.addEventListener('resize', invalidate, { passive: true });
        addEventListener('scroll', schedule, { passive: true, capture: true });
        addEventListener('pagehide', () => {
            finishDrag();
            controller.paused = true;
            updateTimer(); cancelScheduled(); restoreQuality(); restore();
            controller.dockNodes = [];
        });
        addEventListener('pageshow', () => { controller.paused = false; controller.dockDirty = true; updateTimer(); schedule(); });
        const cancelScheduled = () => {
            if (controller.timeout !== null) clearTimeout(controller.timeout);
            if (controller.animation !== null) (window.cancelAnimationFrame || clearTimeout)(controller.animation);
            controller.timeout = controller.animation = null; controller.scheduled = controller.renderScheduled = false;
        };
        updateTimer();
        schedule();
    });
    """;
}
