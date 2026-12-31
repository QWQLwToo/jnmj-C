(function installLobbyBackground() {
    'use strict';
    if (window.__JND_LOBBY_BACKGROUND) return;
    const token = window.__JND_REPORT_TOKEN, bridge = window.chrome?.webview;
    if (!token || !bridge) return;
    let configuration = null, active = null, pending = null, generation = 0, disposed = false, cached = false;
    let poll = null, timer = null, renderHook = null, lastReport = '', failedKey = '';
    const leases = new Map();
    const visible = () => configuration?.visible === true && !document.hidden && !cached;
    const report = (state, detail = '') => {
        if (disposed || !configuration) return;
        const assetId = active?.asset.id || null;
        const key = [configuration.revision, state, detail, assetId].join('|');
        if (key === lastReport) return;
        lastReport = key;
        try { bridge.postMessage({type:'jnd-lobby-background-state',documentToken:token,revision:configuration.revision,assetId,state,detail}); } catch (_) {}
    };
    const live = node => node && !node.destroyed && !node._destroyed;
    const shown = node => {
        let slow = node, fast = node;
        for (let parent = node; parent; parent = parent.parent) {
            if (!live(parent) || parent.visible === false || parent.alpha === 0) return false;
            slow = slow?.parent;
            fast = fast?.parent?.parent;
            if (slow && slow === fast) return false;
        }
        return true;
    };
    function probe() {
        const stage = window.Laya?.stage;
        if (!stage || !window.Laya?.Image || !window.Laya?.Sprite) return null;
        // Verified game SceneBase.SceneName and ModeScene/YJModeScene background
        // member. Do not infer a lobby from URL, a login token, or screen pixels.
        const nodeLimit = 600, queue = [{node:stage,depth:0}], visited = new Set([stage]);
        for (let index = 0; index < queue.length; index++) {
            const {node,depth} = queue[index];
            if (!live(node) || !shown(node) || node.name === 'jnd-host-lobby-background') continue;
            const name = node.SceneName || node.sceneName;
            // Enter/exit animation flags do not make a visible lobby cease being a lobby.
            if (['ModeScene','YJModeScene','HallScene'].includes(name) && node.initialized === true && live(node.topBar)) {
                const background = live(node.modeSceneAnimateView) ? node.modeSceneAnimateView : null;
                if (background && background.parent !== node) continue;
                const width = Number(node.width), height = Number(node.height);
                if (!(width > 0 && height > 0) || typeof node.addChildAt !== 'function') return null;
                return {scene:node,background,width,height,name};
            }
            if (depth < 6 && queue.length < nodeLimit) {
                const children = node._children || [];
                for (let childIndex = 0; childIndex < children.length && queue.length < nodeLimit; childIndex++) {
                    const child = children[childIndex];
                    if (!child || visited.has(child)) continue;
                    visited.add(child);
                    queue.push({node:child,depth:depth+1});
                }
            }
        }
        return null;
    }
    function restoreLeases() {
        for (const [node,original] of leases) if (live(node) && node.visible === false) node.visible = original;
        leases.clear();
    }
    function syncLease(anchor) {
        for (const [node,original] of leases) if (node !== anchor.background) {
            if (live(node) && node.visible === false) node.visible = original;
            leases.delete(node);
        }
        if (anchor.background) {
            if (!leases.has(anchor.background)) leases.set(anchor.background,anchor.background.visible);
            anchor.background.visible = false;
        }
    }
    function clearImageResource(url) {
        if (active?.imageUrl !== url) try { window.Laya?.loader?.clearRes?.(url); } catch (_) {}
    }
    function destroy(view) {
        if (!view || view.closed) return;
        view.closed = true; stopVideo(view);
        try { view.root.destroy(true); } catch (_) {}
        try { view.template.destroy(true); } catch (_) {}
        clearImageResource(view.imageUrl);
    }
    function release() {
        generation++; pending?.cancel(); pending = null;
        restoreLeases(); const old = active; active = null; destroy(old);
        removeRenderHook();
    }
    function buildRoot(view) {
        const root = new window.Laya.Sprite(), image = new window.Laya.Image();
        root.name = 'jnd-host-lobby-background'; root.mouseEnabled = false; root.mouseThrough = true;
        image.mouseEnabled = false; image.mouseThrough = true; image.source = view.template.source;
        root.addChild(image); view.root = root; view.image = image; view.scene = null; view.layoutKey = '';
    }
    function syncScene() {
        if (disposed || !configuration?.enabled || !active || !visible()) return;
        const view = active, anchor = probe();
        if (!anchor) {
            if (view.scene) {
                restoreLeases(); view.root.removeSelf?.(); view.scene = null; syncVideo();
                report('等待主大厅','已保留解码素材，返回大厅时直接应用');
            }
            return;
        }
        // The game may destroy a whole lobby while a different page is open.
        // An unattached decoded image owns the texture, so rebuilding needs no I/O.
        if (!live(view.root)) { stopVideo(view); buildRoot(view); }
        const changed = view.scene !== anchor.scene || view.root.parent !== anchor.scene;
        if (changed) {
            restoreLeases();
            view.root.removeSelf?.();
            const index = anchor.background ? anchor.scene.getChildIndex(anchor.background) : 0;
            view.root.zOrder = anchor.background?.zOrder || 0;
            anchor.scene.addChildAt(view.root,Math.max(0,index)); view.scene = anchor.scene;
        }
        syncLease(anchor);
        const layoutKey = anchor.width + ':' + anchor.height;
        if (changed || view.layoutKey !== layoutKey) { layout(view,anchor); view.layoutKey = layoutKey; }
        if (changed) { report(view.asset.kind === 'video' ? '大厅静态封面' : '大厅图片背景'); syncVideo(); }
    }
    function removeRenderHook() {
        const hook = renderHook; renderHook = null;
        if (!hook || !live(hook.stage) || hook.stage.customRender !== hook.callback) return;
        if (hook.owned) hook.stage.customRender = hook.original; else delete hook.stage.customRender;
        if (!hook.hadCustom) {
            hook.stage._renderType &= ~hook.bit;
            hook.stage._setRenderType?.(hook.stage._renderType);
        }
    }
    function ensureRenderHook() {
        const stage = window.Laya?.stage, bit = window.Laya?.SpriteConst?.CUSTOM;
        if (renderHook && renderHook.stage === stage && stage.customRender === renderHook.callback) return;
        removeRenderHook();
        if (!live(stage) || !bit || typeof stage.customRender !== 'function' || typeof stage._renderType !== 'number') return;
        const original = stage.customRender, owned = Object.prototype.hasOwnProperty.call(stage,'customRender'), hadCustom = !!(stage._renderType & bit);
        // Laya runs callLater before Sprite.customRender, then draws the children.
        // This catches visibility/background resets and new scenes in the SAME frame.
        const callback = function(...args) {
            const result = original.apply(this,args);
            if (!disposed && configuration?.enabled && renderHook?.callback === callback) try { syncScene(); } catch (_) { schedule(); }
            return result;
        };
        renderHook = {stage,bit,original,owned,hadCustom,callback};
        stage.customRender = callback; stage.customRenderEnable = true;
    }
    function layout(view, anchor) {
        view.root.size(anchor.width,anchor.height);
        if (window.Laya.Rectangle) view.root.scrollRect = new window.Laya.Rectangle(0,0,anchor.width,anchor.height);
        const scale = Math.max(anchor.width/view.asset.width,anchor.height/view.asset.height);
        for (const node of [view.image,view.video]) if (live(node)) {
            node.size(view.asset.width*scale,view.asset.height*scale);
            node.pos((anchor.width-node.width)/2,(anchor.height-node.height)/2);
        }
    }
    function loadImage(url) {
        const image = new window.Laya.Image(); let done = false, finish, timeout;
        image.mouseEnabled = false; image.mouseThrough = true;
        const promise = new Promise((resolve,reject) => {
            const loaded = () => finish(), error = () => finish(new Error('image-load'));
            finish = reason => {
                if (done) return; done = true; clearTimeout(timeout);
                try { image.off?.('loaded',image,loaded); } catch (_) {}
                try { image.off?.('error',image,error); } catch (_) {}
                if (reason) {
                    if (active?.imageUrl !== url) try { window.Laya.loader?.cancelLoadByUrl?.(url); } catch (_) {}
                    try { image.destroy(true); } catch (_) {}
                    clearImageResource(url);
                    reject(reason);
                } else resolve(image);
            };
            try {
                image.on('loaded',image,loaded); image.on('error',image,error);
                timeout = setTimeout(() => finish(new Error('image-timeout')),15000);
                image.skin = url;
                if (image.source) finish();
            } catch (error) { finish(error); }
        });
        return {imageUrl:url,promise,cancel:()=>finish(new Error('cancelled'))};
    }
    function stopVideo(view) {
        view.videoEpoch++;
        if (view.releaseTimer != null) clearTimeout(view.releaseTimer);
        view.releaseTimer = null;
        try { view.cancelVideo?.(); } catch (_) {}
        view.cancelVideo = null;
        try { view.video?.destroy(true); } catch (_) {}
        view.video = null; view.playing = false; view.videoReady = false; view.videoPresented = false; view.playPending = false;
        if (live(view.image)) view.image.visible = true;
    }
    function createVideo(asset, onFrame, onFailure) {
        const engine = window.Laya;
        if (!engine.Texture2D || !engine.Texture || !document.createElement) throw new Error('video-capability');
        const element = document.createElement('video'), sprite = new engine.Sprite();
        let bitmap = null, texture = null, frame = null, playing = false, closed = false, lastTime = 0, w = 0, h = 0, sourceWidth = 0, sourceHeight = 0;
        sprite.visible = false;
        const clearTexture = () => {
            const oldTexture = texture, oldBitmap = bitmap;
            texture = bitmap = null; w = h = 0;
            try { sprite.graphics.clear(); } finally {
                try { oldTexture?.destroy?.(); } finally {
                    if (oldBitmap && !oldBitmap.destroyed) oldBitmap.destroy();
                }
            }
        };
        const stopFrame = () => {
            const outstanding = frame;
            frame = null;
            if (outstanding != null) {
                if (element.cancelVideoFrameCallback) element.cancelVideoFrameCallback(outstanding);
                else window.cancelAnimationFrame?.(outstanding);
            }
        };
        const draw = () => {
            frame = null;
            if (closed || !playing) return;
            try {
                if (element.readyState >= 2 && element.videoWidth > 0 && element.videoHeight > 0 && Date.now()-lastTime >= 32) {
                    const width = element.videoWidth, height = element.videoHeight;
                    if (sourceWidth !== width || sourceHeight !== height) { clearTexture(); sourceWidth = width; sourceHeight = height; }
                    // Laya loadImageSource reads HTMLVideoElement.width/height, not
                    // videoWidth/videoHeight. Zero dimensions leave a WebGL1 texture
                    // incomplete, especially for non-power-of-two MP4 frames.
                    element.width = width; element.height = height;
                    if (!bitmap) {
                        bitmap = new engine.Texture2D(width,height,engine.TextureFormat.R8G8B8A8,false,false);
                        bitmap.wrapModeU = bitmap.wrapModeV = engine.WarpMode?.Clamp ?? 1;
                        texture = new engine.Texture(bitmap,null,width,height);
                    }
                    bitmap.loadImageSource(element);
                    if (bitmap.width !== width || bitmap.height !== height || !bitmap._getSource()) throw new Error('video-texture');
                    if (w !== sprite.width || h !== sprite.height) {
                        sprite.graphics.clear(); sprite.graphics.drawTexture(texture,0,0,sprite.width,sprite.height);
                        w = sprite.width; h = sprite.height;
                    }
                    sprite.repaint?.(); lastTime = Date.now(); onFrame();
                }
                frame = element.requestVideoFrameCallback ? element.requestVideoFrameCallback(draw) : window.requestAnimationFrame(draw);
            } catch (_) { playing = false; onFailure(); }
        };
        sprite.videoElement = element;
        sprite.play = () => {
            playing = true; const result = element.play(); stopFrame();
            // loadeddata/play may precede a hardware-decoded frame being usable
            // as a WebGL texture. Keep the poster until the decoder's frame callback.
            frame = element.requestVideoFrameCallback ? element.requestVideoFrameCallback(draw) : window.requestAnimationFrame(draw);
            return result;
        };
        sprite.pause = () => { playing = false; stopFrame(); element.pause(); };
        const original = sprite.destroy.bind(sprite);
        sprite.destroy = deep => {
            if (closed) return; closed = true; playing = false;
            try { stopFrame(); } catch (_) {}
            try { element.pause(); } catch (_) {}
            try { element.removeAttribute('src'); } catch (_) {}
            try { element.load(); } catch (_) {}
            try { clearTexture(); } finally { original(deep); }
        };
        return sprite;
    }
    function syncVideo() {
        const view = active;
        if (!view || view.asset.kind !== 'video') return;
        if (!visible() || !view.scene || !shown(view.scene)) {
            if (view.video && configuration?.releaseHiddenVideo === true) stopVideo(view);
            try { view.video?.pause(); } catch (_) {}
            view.playing = false;
            if (view.video && view.releaseTimer == null) view.releaseTimer = setTimeout(() => {
                view.releaseTimer = null; if (active === view && (!visible() || !view.scene || !shown(view.scene))) stopVideo(view);
            },30000);
            report('大厅视频已暂停','后台保持游戏在线'); return;
        }
        if (view.releaseTimer != null) clearTimeout(view.releaseTimer);
        view.releaseTimer = null;
        if (view.videoFailed) return;
        if (!view.video) {
            const epoch = ++view.videoEpoch;
            const current = () => !disposed && active === view && !view.closed && view.videoEpoch === epoch;
            const failed = () => { if (current()) { view.videoFailed = true; stopVideo(view); report('大厅静态封面','视频无法播放，已保留封面'); } };
            try {
                let deadline;
                const presented = () => {
                    if (!current() || !visible() || !view.scene || !shown(view.scene)) return;
                    clearTimeout(deadline); view.video.visible = true; view.image.visible = false;
                    if (!view.videoPresented) { view.videoPresented = true; report('大厅动态背景'); }
                };
                const video = view.video = createVideo(view.asset,presented,failed), element = video.videoElement;
                if (!element?.canPlayType(view.asset.contentType)) throw new Error('codec');
                video.mouseEnabled = false; video.mouseThrough = true;
                element.muted = true; element.defaultMuted = true; element.loop = true; element.playsInline = true; element.crossOrigin = 'anonymous';
                const play = element.play.bind(element);
                element.play = () => {
                    let result;
                    try { result = play(); } catch (error) { result = Promise.reject(error); }
                    return Promise.resolve(result).then(() => {
                        if (!current()) return;
                        view.playPending = false;
                        if (!visible() || !view.scene || !shown(view.scene)) { video.pause(); return; }
                        view.playing = true;
                    }, failed);
                };
                const loaded = () => { if (!current()) return; view.videoReady = true; syncVideo(); };
                deadline = setTimeout(failed,15000);
                element.addEventListener('loadeddata',loaded); element.addEventListener('error',failed);
                view.cancelVideo = () => { clearTimeout(deadline); element.removeEventListener('loadeddata',loaded); element.removeEventListener('error',failed); };
                view.root.addChild(video); layout(view,{width:view.root.width,height:view.root.height});
                element.src = view.asset.url; element.load();
            } catch (_) { failed(); }
        }
        if (view.video && view.videoReady && !view.playing && !view.playPending) {
            const epoch = view.videoEpoch, video = view.video;
            const current = () => !disposed && active === view && !view.closed && view.videoEpoch === epoch && view.video === video;
            view.playPending = true;
            Promise.resolve().then(() => {
                if (current() && visible() && view.scene && shown(view.scene)) return video.play();
                if (current()) view.playPending = false;
                return null;
            }).catch(() => {
                if (current()) { view.videoFailed = true; stopVideo(view); report('大厅静态封面','视频播放失败'); }
            });
        }
    }
    async function reconcile() {
        if (disposed || !configuration) return;
        if (!configuration.enabled) { release(); report('大厅背景已关闭'); return; }
        if (!configuration.asset) { release(); report('大厅资源不可用','请重新选择素材'); return; }
        ensureRenderHook(); syncScene();
        if (active?.asset.id === configuration.asset.id) { syncVideo(); return; }
        if (!window.Laya?.Image || !window.Laya?.Sprite) return;
        if (!visible()) { syncVideo(); return; }
        const key = configuration.revision + ':' + configuration.asset.id;
        if (pending || key === failedKey) return;
        const epoch = ++generation, asset = configuration.asset;
        const imageUrl = asset.kind === 'video' ? asset.poster : asset.url;
        const loading = pending = loadImage(imageUrl);
        report('大厅背景准备中','完成后替换，失败时保留当前背景');
        let next = null;
        try {
            const image = await loading.promise;
            if (disposed || epoch !== generation) {
                try { image.destroy(true); } catch (_) {}
                if (pending?.imageUrl !== imageUrl) clearImageResource(imageUrl);
                return;
            }
            next = {template:image,imageUrl,asset,scene:null,video:null,videoEpoch:0,closed:false,releaseTimer:null};
            buildRoot(next);
            const old = active;
            restoreLeases(); active = next; next = null; destroy(old);
            syncScene();
            if (!active.scene) report('等待主大厅','素材已准备，进入大厅时直接应用');
            syncVideo();
        } catch (_) {
            destroy(next);
            if (!disposed && epoch === generation) { failedKey = key; report('大厅背景准备失败','已保留原背景，可在设置中重新保存'); }
        } finally { if (pending === loading) pending = null; }
    }
    const schedule = () => {
        if (disposed || timer != null) return;
        timer = setTimeout(() => { timer = null; reconcile().catch(() => { release(); report('大厅背景暂不可用','已恢复原画面'); }); },50);
    };
    const receive = event => {
        const message = event.data;
        if (disposed || message?.type !== 'jnd-lobby-background-config' || message.documentToken !== token ||
            !Number.isSafeInteger(message.revision) || message.revision < (configuration?.revision ?? 0)) return;
        if (!configuration || configuration.revision !== message.revision) { generation++; pending?.cancel(); pending = null; failedKey = ''; }
        configuration = message;
        if (!message.enabled) release();
        if (poll == null && message.enabled) poll = setInterval(schedule,500);
        if (poll != null && !message.enabled) { clearInterval(poll); poll = null; }
        syncVideo(); schedule();
    };
    const hidden = () => { syncVideo(); schedule(); };
    const shownAgain = () => { cached = false; hidden(); };
    function dispose(event) {
        if (event?.persisted) { cached = true; hidden(); return; }
        if (disposed) return;
        disposed = true; release();
        if (timer != null) clearTimeout(timer);
        if (poll != null) clearInterval(poll);
        timer = poll = null;
        bridge.removeEventListener?.('message',receive);
        document.removeEventListener('visibilitychange',hidden);
        removeEventListener('resize',schedule); removeEventListener('pagehide',dispose); removeEventListener('pageshow',shownAgain);
    }
    bridge.addEventListener('message',receive);
    document.addEventListener('visibilitychange',hidden);
    addEventListener('resize',schedule); addEventListener('pagehide',dispose); addEventListener('pageshow',shownAgain);
    window.__JND_LOBBY_BACKGROUND = Object.freeze({dispose,getDiagnostics:()=>({enabled:configuration?.enabled === true,scene:probe()?.name || null,asset:active?.asset.id || null})});
})();
