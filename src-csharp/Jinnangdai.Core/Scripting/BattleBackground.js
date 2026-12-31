(function installBattleBackground() {
    'use strict';
    if (window.__JND_BATTLE_BACKGROUND) return;
    const token = window.__JND_REPORT_TOKEN;
    if (!token) return;
    const bridge = window.chrome?.webview;
    const host = window.__JND_HOST_BACKGROUND;
    let configuration = null, visible = false, cached = false, disposed = false, generation = 0, failedKey = '';
    let active = null, preparing = null, timer = null, poll = null, releaseSession = null, releaseMarket = null;
    const architecture = host?.architecture;
    const architectureRevision = architecture?.contract?.MODULE_REVISION;
    const selectorViewApi = architecture?.team?.('selectorView');
    const v30 = !!(architecture?.contract?.DESIGN_WIDTH === 876 && architecture?.contract?.DESIGN_HEIGHT === 632 && selectorViewApi && ['applyProjection','refreshVisibleChoiceState','handleSelectorItemClick','handleDynamicClick','bindCustomRendererData']
        .every(name => typeof selectorViewApi[name] === 'function'));
    const compatible = v30 || architectureRevision === '20260915-maxbig-static-v29';
    const backgroundPluginId = window.__JND?.plugins?.get('background-ol') ? 'background-ol' : 'background';
    const scene = compatible ? architecture.team('scene') : null;
    const state = compatible ? host.state : null;
    const api = () => window.__JND?.skinBattleBackground;
    let lastReport = '', pendingChoice = null, applyingShared = false, appliedChoiceKey = '', projectedKey = '', unavailableChoiceKey = '';
    let reconciling = false, reconcileAgain = false;
    let dynamicWritePending = '', choiceWritePending = '';
    let transitionTimer = null;
    let gameBackgroundClass = null, captureLease = null, captureTimeout = null, captureAttempted = false;
    let thumbnail = null, thumbnailWindow = null, previewFailure = '', projectionFailure = '';
    const thumbnailRenderers = new Map(), imageOwners = new WeakMap(), imageReferences = new Map();
    const choice = () => pendingChoice || configuration?.choice;
    const customSelected = () => choice()?.kind === 'custom';
    const installed = () => window.__JND?.plugins?.get(backgroundPluginId)?.installed === true;
    const available = () => !!(compatible && configuration?.enabled && configuration.asset && !state?.disposed && installed());
    const native = name => api()?.moduleApi?.(name) || architecture?.team(name);
    function releaseGameCapture() {
        if (captureTimeout !== null) clearTimeout(captureTimeout);
        captureTimeout = null;
        if (captureLease && captureLease.target.event === captureLease.wrapper) captureLease.target.event = captureLease.original;
        captureLease = null;
    }
    function captureGameBackground() {
        if (captureAttempted || !available()) return;
        const page = window.__JND?.getOfficialPageWindow?.() || window;
        if (page.BattleBgConfiger?.GetInstance) { gameBackgroundClass = page.BattleBgConfiger; captureAttempted = true; return; }
        const target = page.Laya?.EventDispatcher?.prototype;
        if (typeof target?.event !== 'function') return;
        captureAttempted = true;
        const original = target.event;
        // ConfigerBase emits CONFIG_PARSE_COMPLETE on the actual config instance.
        // Capture only this verified shape, then immediately restore the dispatcher.
        const wrapper = function (...args) {
            if (!disposed && this?.configName === 'BattleBgConfig_json' &&
                typeof this.GetBattleBgById === 'function' && typeof this.SetDefaultBg === 'function' &&
                typeof this.constructor?.GetInstance === 'function') {
                gameBackgroundClass = this.constructor; releaseGameCapture(); schedule();
            }
            return original.apply(this,args);
        };
        captureLease = {target,original,wrapper}; target.event = wrapper;
        captureTimeout = setTimeout(releaseGameCapture,60000);
    }
    function officialBackground(value) {
        const page = window.__JND?.getOfficialPageWindow?.() || window;
        const manager = (gameBackgroundClass || page.BattleBgConfiger)?.GetInstance?.();
        if (!manager || typeof manager.SetDefaultBg !== 'function' || typeof manager.GetBattleBgById !== 'function') return null;
        const item = manager.GetBattleBgById(value.staticItemId);
        if (!item || item.IsInValid !== true || item.IsHide === true) return null;
        return {manager,item};
    }
    const sharedKey = value => configuration.revision+':'+JSON.stringify(value)+':'+(native('preferences')?.accountOwnerKey()||'')+':'+
        scene.currentSceneKey()+':'+(state.candidates?.length||0)+':'+(value?.kind==='official'?(state.selectorLifecycle?.generation||0):0);
    let selectorItem = null;
    const customControlLabels = new WeakMap();
    function customItem() {
        const a = configuration?.asset;
        if (!a) return null;
        const key = configuration.revision + ':' + a.id;
        if (!selectorItem || selectorItem.__jndHostKey !== key) selectorItem = {
            ID:-2147483648, Name:'自定义背景', MResource:a.poster,
            IsRandomBg:false, IsExistDynamic:false, __jndHostBackground:true, __jndHostKey:key,
            [architecture.contract.CUSTOM_ITEM_MARK]:true
        };
        return selectorItem;
    }
    function selectInWindow(win) {
        const index = win?.panel?.DataProvider?.findIndex(x => x?.__jndHostBackground);
        if (!(index >= 0)) return false;
        win.panel.SetSelected(index, true); win.selectItemData = win.panel.DataProvider[index];
        refreshProjection();
        return true;
    }
    function submitChoice(value) {
        if (disposed || !configuration) return;
        if (transitionTimer !== null) clearTimeout(transitionTimer);
        transitionTimer = null;
        pendingChoice = value;
        appliedChoiceKey = ''; generation++; preparing?.cancel(); preparing = null;
        try { bridge.postMessage({type:'jnd-background-select',documentToken:token,revision:configuration.revision,choice:value}); }
        catch (_) { pendingChoice = null; }
        schedule();
    }
    function stopNative() {
        native('scheduler')?.stopAutoSwitch('host-custom-choice');
        native('sceneRenderer')?.cancelBackgroundPreload?.();
        api()?.restore('host-custom-choice');
    }
    if (compatible) Object.assign(host, {
        hasItem: available,
        orderItems(items) {
            const clean = items.filter(x => !x?.__jndHostBackground);
            if (!available()) return clean;
            const random = clean.findIndex(x => x?.IsRandomBg === true || Number(x?.ID) === 0);
            if (clean.length === 0) return clean;
            // Keep the local choice at index 1 even when newer game builds omit
            // the random-background anchor from their candidate list.
            const first = clean.splice(random >= 0 ? random : 0, 1)[0];
            return [first,customItem(),...clean];
        },
        filterItems(filtered, all) {
            if (!available()) return filtered;
            const clean = filtered.filter(x => !x?.__jndHostBackground);
            const source = Array.isArray(all) ? all.filter(x => !x?.__jndHostBackground) : clean;
            const first = source.find(x => x?.IsRandomBg === true || Number(x?.ID) === 0) ?? source[0];
            if (!first) return [customItem()];
            return [first,customItem(),...clean.filter(x => x !== first)];
        },
        overrideChoice(original) {
            return available() && customSelected() ? {kind:'host-custom',useDynamic:false,formIndex:0} : original;
        },
        interceptRoom() { return available() && customSelected(); },
        guardSelection(win) { return available() && customSelected() ? (selectInWindow(win),true) : false; },
        selectItem(win,index,item) {
            if (!item?.__jndHostBackground) return false;
            if (available()) { submitChoice({kind:'custom',staticItemId:0,useDynamic:true,formIndex:0}); selectInWindow(win); }
            return true;
        },
        beforeNativeSelection(item) {
            if (!item || item.__jndHostBackground) return;
            if (customSelected()) {
                pendingChoice={kind:'transition'};
                transitionTimer=setTimeout(() => {
                    transitionTimer=null;
                    if (pendingChoice?.kind === 'transition') { pendingChoice=null; schedule(); }
                },20000);
            }
        },
        nativeChoiceSaved(value,reason,saved) {
            if (!saved || applyingShared || !String(reason).startsWith('selector-') || !['skin','official','random'].includes(value?.kind)) return;
            let item = value.staticItemId || 0;
            // The bundled dynamic toggle saves only kind/useDynamic. Recover
            // the selected game item before broadcasting the shared choice.
            if (value.kind === 'official' && !(item > 0)) {
                const selected = state.windowLease?.win?.selectItemData;
                item = !selected?.[architecture.contract.CUSTOM_ITEM_MARK] && !selected?.__jndHostBackground ? Number(selected?.ID) : 0;
                if (!(item > 0) && choice()?.kind === 'official') item = choice().staticItemId;
            }
            if (value.kind !== 'random' && (!Number.isSafeInteger(item) || item <= 0)) return;
            if (active || preparing) release();
            submitChoice({kind:value.kind,staticItemId:value.kind==='random'?0:item,useDynamic:value.useDynamic!==false,formIndex:value.kind==='skin'?(value.formIndex||0):0});
        },
        renderItem(renderer,item) {
            if (!item?.__jndHostBackground) { releaseThumbnail(renderer); return false; }
            try { native('selectorView')?.releaseThumbnailCrop(renderer); } catch (_) { projectionFailure='背景菜单贴图清理失败'; }
            renderer.rendererData=item; renderer.battleBgVO=item;
            if (renderer.nameTxt) renderer.nameTxt.text='自定义背景';
            renderThumbnail(renderer,item);
            if (renderer.dynamicsTag) renderer.dynamicsTag.visible=false;
            if (renderer.useTag) renderer.useTag.visible=customSelected();
            if (renderer.selectframe) renderer.selectframe.visible=customSelected();
            renderer.Selected=customSelected(); return true;
        },
        controls(win) {
            if (!win) return false;
            if (!win.selectItemData?.__jndHostBackground) {
                if (customControlLabels.has(win)) {
                    if(win.tipsTxt) win.tipsTxt.text=customControlLabels.get(win);
                    customControlLabels.delete(win);
                }
                return false;
            }
            if (!customControlLabels.has(win)) customControlLabels.set(win,win.tipsTxt?.text||'');
            if(win.setDynamicBtn) win.setDynamicBtn.visible=false;
            if(win.checkBox) win.checkBox.visible=false;
            if(win.lockBtn) win.lockBtn.visible=false;
            if(win.tipsTxt) {win.tipsTxt.text='在客户端「实验性功能」中更换图片或视频';win.tipsTxt.visible=true;}
            return true;
        }
    });
    const v30HookLeases = [];
    function projectV30Items(items, officialItems) {
        if (!available()) return items;
        const projected = items.filter(item => item && !item.__jndHostBackground);
        const official = officialItems.filter(item => item && !item.__jndHostBackground);
        const random = official.find(item => item.IsRandomBg === true || Number(item.ID) === 0);
        const first = random || projected[0] || official[0];
        if (!first) return projected;
        return [first, customItem(), ...projected.filter(item => item !== first)];
    }
    function wrapV30(teamName, member, invoke) {
        const target = native(teamName), original = target?.[member];
        if (!target || typeof original !== 'function') return;
        const wrapped = function (...args) { return invoke.call(this, original, args); };
        try { target[member] = wrapped; if (target[member] === wrapped) v30HookLeases.push({target,member,original,wrapped}); } catch (_) {}
    }
    function installV30Hooks() {
        if (!v30) return;
        host.projectV30Items = projectV30Items;
        host.v30SelectedIndex = items => {
            if (!available() || !customSelected()) return undefined;
            const index = items.findIndex(item => item?.__jndHostBackground);
            return index < 0 ? undefined : index;
        };
        wrapV30('selectorView','refreshVisibleChoiceState',function(original,args) {
            const result = original.apply(this,args);
            host.controls?.(state.windowLease?.win);
            return result;
        });
        wrapV30('selectorView','applyProjection',function(original,args) {
            const result = original.apply(this,args);
            const win = args.find(value => value?.panel?.DataProvider) || state.windowLease?.win;
            const panel = win?.panel;
            if (panel && Array.isArray(panel.DataProvider)) {
                panel.DataProvider = projectV30Items(panel.DataProvider,state.officialItems || []);
                if (customSelected()) selectInWindow(win);
            }
            return result;
        });
        wrapV30('selectorView','handleSelectorItemClick',function(original,args) {
            const item = args.find(value => value?.__jndHostBackground);
            if (!item) return original.apply(this,args);
            const win = args.find(value => value?.panel?.DataProvider) || state.windowLease?.win;
            const index = win?.panel?.DataProvider?.indexOf(item) ?? -1;
            if (index >= 0) host.selectItem?.(win,index,item);
            return true;
        });
        wrapV30('selectorView','bindCustomRendererData',function(original,args) {
            if (host.renderItem?.(args[0],args[1])) return true;
            return original.apply(this,args);
        });
        wrapV30('selectorView','handleDynamicClick',function(original,args) {
            if (host.controls?.(args[0])) return;
            return original.apply(this,args);
        });
        wrapV30('preferences','loadChoice',function(original,args) {
            const value = original.apply(this,args);
            return host.overrideChoice ? host.overrideChoice(value) : value;
        });
        wrapV30('preferences','saveChoice',function(original,args) {
            const result = original.apply(this,args), reason = String(args[2] || '');
            const notify = saved => { host.nativeChoiceSaved?.(args[0],reason,saved); return saved; };
            return result && typeof result.then === 'function' ? result.then(notify) : (notify(result),result);
        });
        wrapV30('scheduler','applySavedChoiceToRoom',function(original,args) {
            if (available() && host.interceptRoom?.()) return false;
            return original.apply(this,args);
        });
    }
    function releaseV30Hooks() {
        for (const lease of v30HookLeases.splice(0)) {
            try { if (lease.target[lease.member] === lease.wrapped) lease.target[lease.member] = lease.original; } catch (_) {}
        }
    }
    try { installV30Hooks(); } catch (_) { projectionFailure='新版背景选择器适配未能安装'; }
    async function applySharedChoice() {
        const shared = choice();
        if (!compatible || !shared || shared.kind === 'transition' || !api() || state?.disposed) return;
        const owner = native('preferences')?.accountOwnerKey() || '';
        const key = sharedKey(shared);
        if (key === appliedChoiceKey || key === unavailableChoiceKey) return;
        if (customSelected()) {
            if (available()) { appliedChoiceKey=key; refreshProjection(); }
            return;
        }
        const view = native('selectorView'), prefs = native('preferences');
        if (!owner) return;
        if (shared.kind === 'skin') {
            await native('candidates')?.refreshCandidates();
            if (disposed || key !== sharedKey(choice())) { schedule(); return; }
            if (!state.candidates?.some(x=>x.staticItemId===shared.staticItemId && x.activationAvailable!==false)) {
                unavailableChoiceKey=key;
                report('背景不可用','当前账号没有对应背景资源或使用权限，已保留可用背景'); return;
            }
        }
        applyingShared=true;
        try {
            if (shared.kind === 'official') {
                if (!scene.gameViewCanHostBackground()) { report('等待牌局'); return; }
                const background=officialBackground(shared);
                const lease=state.windowLease, win=lease?.win;
                const item=state.officialItems?.find(x=>Number(x.ID)===shared.staticItemId);
                if (background) {
                    const dynamic=shared.useDynamic!==false && background.item.IsExistDynamic===true &&
                        background.manager.isDynamicBgOpen?.(shared.staticItemId)===true;
                    background.manager.SetDefaultBg(shared.staticItemId,dynamic);
                } else if (win && !win.destroyed && item && typeof lease.originalOnItemClick==='function') {
                    lease.officialSelectionInProgress=true;
                    try {
                        lease.originalOnItemClick.call(win,win.panel.DataProvider.indexOf(item),item);
                        win.setDynamicBtn.selected=shared.useDynamic!==false && item.IsExistDynamic===true;
                        win.checkBox.selected=true; lease.originalOnCheckBoxClick?.call(win);
                    } finally { lease.officialSelectionInProgress=false; }
                } else {
                    report('等待背景菜单','共享选择已保存；打开“切换背景”后完成官方背景同步'); return;
                }
            }
            // This runtime stores dynamic preference independently. saveChoice
            // normalizes through that value, so update it before the choice.
            const dynamic = shared.useDynamic !== false;
            if (typeof prefs.saveDynamicPreference === 'function' && (prefs.loadDynamicPreference?.(owner) !== dynamic || dynamicWritePending === key)) {
                dynamicWritePending = key;
                if (!prefs.saveDynamicPreference(dynamic,owner)) { report('同步失败','动态背景偏好尚未保存，已保留当前画面'); return; }
                dynamicWritePending = '';
            }
            const current=prefs.loadChoice(owner);
            const same=current?.kind===shared.kind && (current.staticItemId||0)===(shared.staticItemId||0) &&
                (current.useDynamic!==false)===(shared.useDynamic!==false) && (current.formIndex||0)===(shared.formIndex||0);
            if (!same || choiceWritePending === key) {
                // Upstream updates its memory before persistence can fail. A
                // matching in-memory choice does not prove a retry was saved.
                choiceWritePending = key;
                if (!prefs.saveChoice(shared,owner,'host-shared-choice')) { report('同步失败','当前账号尚未准备好，稍后重试'); return; }
                choiceWritePending = '';
            }
            applyingShared=false;
            const applied = await native('scheduler').applySavedChoiceToRoom('host-shared-choice');
            if (disposed || key !== sharedKey(choice())) return;
            if (applied) { release(); appliedChoiceKey=key; view.refreshVisibleChoiceState(); report('共享背景已同步'); }
            else report('等待同步','当前牌局尚未就绪或账号无法使用该背景');
        } finally { applyingShared=false; }
    }
    const isVisible = () => visible && !cached && !document.hidden;
    const report = (status, detail = '') => {
        if (disposed || !configuration) return;
        detail = [detail, previewFailure, projectionFailure].filter(Boolean).join('；').slice(0,200);
        const assetId = active?.asset.id || null;
        const signature = configuration.revision + ':' + status + ':' + detail + ':' + assetId;
        if (signature === lastReport) return;
        lastReport = signature;
        try { bridge.postMessage({type:'jnd-background-state',documentToken:token,revision:configuration.revision,assetId,state:status,detail}); } catch (_) {}
    };
    const destroyNode = node => { try { if (node && !node.destroyed) node.destroy(true); } catch (_) {} };
    const releaseImage = (image, url) => {
        if (!imageOwners.has(image)) return;
        imageOwners.delete(image);
        destroyNode(image);
        const remaining = (imageReferences.get(url) || 1) - 1;
        if (remaining > 0) { imageReferences.set(url,remaining); return; }
        imageReferences.delete(url);
        // Only this document's nonce-prefixed resources are ours to evict.
        try { window.Laya.loader?.cancelLoadByUrl?.(url); window.Laya.loader?.clearRes?.(url); } catch (_) {}
    };
    function releaseThumbnail(renderer) {
        const lease = thumbnailRenderers.get(renderer);
        if (!lease) return;
        thumbnailRenderers.delete(renderer);
        try {
            if (lease.image.texture === lease.texture) lease.image.texture = null;
            if (lease.image.source === lease.texture) lease.image.source = null;
        } catch (_) {}
        try { lease.texture?.destroy?.(false); } catch (_) {}
    }
    function releaseThumbnails(keepPoster = false) {
        for (const renderer of thumbnailRenderers.keys()) releaseThumbnail(renderer);
        if (thumbnail && !keepPoster) {
            thumbnail.pending.cancel();
            releaseImage(thumbnail.pending.image,thumbnail.url);
            thumbnail = null;
        }
    }
    function prepareThumbnail(url) {
        if (disposed || !url || !available() || !window.Laya?.Image) return null;
        if (thumbnail?.url === url) return thumbnail;
        releaseThumbnails();
        const pending = loadImage(url), entry = thumbnail = {url,pending,ready:false};
        // Saving a configuration starts the immutable poster load immediately,
        // even in the lobby with the battle menu still closed.
        entry.promise = pending.promise.then(() => {
            if (disposed || thumbnail !== entry) return null;
            entry.ready = true; previewFailure='';
            report('预览已同步', '自定义背景封面已准备，可直接打开背景列表');
            return entry;
        }, () => {
            if (!disposed && thumbnail === entry) { previewFailure='缩略图加载失败，素材已保留；可在设置中重试同步'; report('缩略图不可用'); }
            return null;
        });
        return entry;
    }
    function renderThumbnail(renderer,item) {
        const image = renderer?.image;
        if (!image || disposed) return;
        const previous = thumbnailRenderers.get(renderer);
        if (previous?.key === item.__jndHostKey && previous.image === image) return;
        releaseThumbnail(renderer);
        const entry = prepareThumbnail(item.MResource);
        if (!entry) return;
        const lease = {image,key:item.__jndHostKey,texture:null};
        thumbnailRenderers.set(renderer,lease);
        image.skin=''; image.visible=true;
        entry.promise.then(ready => {
            if (!ready || disposed || thumbnail !== entry || thumbnailRenderers.get(renderer) !== lease ||
                renderer.destroyed || renderer._destroyed || renderer.image !== image ||
                renderer.battleBgVO?.__jndHostKey !== lease.key) return;
            try {
                const source = ready.pending.image.source;
                const width = Number(source?.sourceWidth || source?.width), height = Number(source?.sourceHeight || source?.height);
                if (!(width > 0 && height > 0)) throw new Error('thumbnail-texture');
                const targetWidth = architecture.contract.THUMBNAIL_FRAME?.width || 260;
                const targetHeight = architecture.contract.THUMBNAIL_FRAME?.height || 128;
                const scale = Math.max(targetWidth/width,targetHeight/height);
                lease.texture = window.Laya.Texture.createFromTexture(source,(width-targetWidth/scale)/2,(height-targetHeight/scale)/2,targetWidth/scale,targetHeight/scale);
                if (!lease.texture) throw new Error('thumbnail-crop');
                image.skin=''; image.texture=lease.texture;
                if ('source' in image) image.source=lease.texture;
                image.pos?.(0,0); image.size?.(targetWidth,targetHeight); image.visible=true;
                image.invalidateUpdate?.(); renderer.invalidateDisplayList?.();
            } catch (_) { previewFailure='缩略图绘制失败，请重新选择素材或重试'; report('缩略图不可用'); }
        }).catch(() => { if (!disposed) { previewFailure='缩略图绘制失败'; report('缩略图不可用'); } });
    }
    function refreshProjection(changed = false) {
        if (!compatible) return;
        const win=state.windowLease?.win;
        if (thumbnailWindow !== win || !available()) {
            if (thumbnailWindow !== win || thumbnail) releaseThumbnails(available());
            thumbnailWindow=win;
        }
        try {
            if (changed && win && !win.destroyed) native('selectorView')?.applyProjection(win);
            native('selectorView')?.refreshVisibleChoiceState();
            projectionFailure=''; return true;
        } catch (_) {
            projectionFailure='背景菜单尚未就绪，稍后自动重试'; return false;
        }
    }
    function stopVideo(view) {
        if (!view) return;
        view.videoGeneration++;
        if (view.releaseTimer !== null) clearTimeout(view.releaseTimer);
        view.releaseTimer = null;
        view.cancelVideo?.(); view.cancelVideo = null;
        const video = view.video; view.video = null;
        view.videoReady = false;
        view.playing = false; view.playPending = false;
        try { video?.pause(); } catch (_) {}
        try { const element = video?.videoElement; if (element) { element.removeAttribute('src'); element.load(); } } catch (_) {}
        destroyNode(video);
        if (view.image && !view.image.destroyed) view.image.visible = true;
    }
    const disposeView = view => {
        if (!view || view.closed) return;
        view.closed = true;
        stopVideo(view);
        try { scene?.restoreOfficialNodes(view.leases); } catch (_) {}
        destroyNode(view.root);
        releaseImage(view.image, view.imageUrl);
    };
    function release() {
        const owned = !!(active || preparing);
        generation++;
        preparing?.cancel(); preparing = null;
        disposeView(active); active = null;
        if (owned && !disposed && !customSelected()) {
            try { Promise.resolve(native('selectorView')?.requestBackgroundReconcile?.('host-background-released')).catch(() => {}); } catch (_) {}
        }
    }
    function layout(view, viewport = view.viewport) {
        if (!view || view.closed || !viewport || !(viewport.width > 0 && viewport.height > 0)) return;
        view.viewport = viewport;
        view.root.pos(viewport.x, viewport.y);
        view.root.size(viewport.width, viewport.height);
        view.root.scrollRect = new window.Laya.Rectangle(0, 0, viewport.width, viewport.height);
        const place = (node, width, height) => {
            if (!node || node.destroyed || !(width > 0 && height > 0)) return;
            const scale = Math.max(viewport.width / width, viewport.height / height);
            node.size(width * scale, height * scale);
            node.pos((viewport.width - width * scale) / 2, (viewport.height - height * scale) / 2);
        };
        place(view.image, view.asset.width, view.asset.height);
        place(view.video, view.asset.width, view.asset.height);
    }
    function loadImage(url) {
        const image = new window.Laya.Image();
        imageOwners.set(image,url); imageReferences.set(url,(imageReferences.get(url)||0)+1);
        let finish, done = false, timeout = null;
        const cancel = () => finish(new Error('cancelled'));
        const promise = new Promise((resolve, reject) => {
            const loaded = () => finish();
            const failed = () => finish(new Error('image-load'));
            finish = error => {
                if (done) return;
                done = true;
                clearTimeout(timeout);
                image.off?.('loaded', image, loaded); image.off?.('error', image, failed);
                if (error) { releaseImage(image, url); reject(error); } else resolve(image);
            };
            timeout = setTimeout(failed, 15000);
            try { image.once('loaded', image, loaded); image.once('error', image, failed); image.skin = url; }
            catch (error) { finish(error); }
        });
        return {image, promise, cancel};
    }
    function createVideo(asset,onFailure) {
        const engine=window.Laya;
        if (typeof engine.Video === 'function') return new engine.Video(asset.width,asset.height);
        // The game's Laya build exports Texture2D, but does not ship Laya.Video.
        // Upload decoded frames into one owned texture; never append a DOM overlay
        // that could cover cards, dialogs, or receive game input.
        if (!engine.Texture2D || !engine.Texture || !document.createElement) throw new Error('video-capability');
        const element=document.createElement('video'), sprite=new engine.Sprite();
        element.width=asset.width; element.height=asset.height;
        let bitmap=null, texture=null, frame=null, playing=false, closed=false, lastTime=0, drawWidth=0, drawHeight=0;
        const stopFrame=()=>{
            if (frame!==null) {
                if (element.cancelVideoFrameCallback) element.cancelVideoFrameCallback(frame);
                else window.cancelAnimationFrame?.(frame);
            }
            frame=null;
        };
        const draw=()=>{
            frame=null;
            if (closed || !playing) return;
            try {
                if (element.readyState>=2 && Date.now()-lastTime>=32) {
                    if (!bitmap) {
                        bitmap=new engine.Texture2D(asset.width,asset.height,engine.TextureFormat.R8G8B8A8,false,false);
                        texture=new engine.Texture(bitmap,null,asset.width,asset.height);
                    }
                    bitmap.loadImageSource(element);
                    if (drawWidth!==sprite.width || drawHeight!==sprite.height) {
                        sprite.graphics.clear(); sprite.graphics.drawTexture(texture,0,0,sprite.width,sprite.height);
                        drawWidth=sprite.width; drawHeight=sprite.height;
                    }
                    sprite.repaint?.(); lastTime=Date.now();
                }
                frame=element.requestVideoFrameCallback ? element.requestVideoFrameCallback(draw) : window.requestAnimationFrame(draw);
            } catch (_) { playing=false; onFailure(); }
        };
        sprite.videoElement=element;
        sprite.play=()=>{playing=true;const result=element.play();stopFrame();draw();return result;};
        sprite.pause=()=>{playing=false;stopFrame();element.pause();};
        const destroy=sprite.destroy.bind(sprite);
        sprite.destroy=deep=>{
            if(closed)return;
            closed=true;playing=false;stopFrame();
            try { element.pause();element.removeAttribute('src');element.load(); } catch (_) {}
            sprite.graphics.clear(); destroy(deep);
            texture?.destroy?.(); if(bitmap && !bitmap.destroyed)bitmap.destroy(); texture=null;bitmap=null;
        };
        return sprite;
    }
    function startVideo(view) {
        if (view.closed || view.video || view.videoFailed || !isVisible() || view.asset.kind !== 'video') return;
        const epoch = ++view.videoGeneration;
        let video, element, timeout = null, finished = false;
        const current = () => !disposed && active === view && !view.closed && view.videoGeneration === epoch;
        const finish = (error = null) => {
            if (finished) return;
            finished = true;
            clearTimeout(timeout);
            element?.removeEventListener('loadeddata', loaded);
            if (error && current()) {
                view.videoFailed = true; stopVideo(view);
                report('静态封面', '视频无法播放，已自动使用封面');
            }
        };
        const loaded = () => {
            if (!current()) return;
            finish();
            view.videoReady = true;
            layout(view);
            synchronizeVideo();
        };
        try {
            video = createVideo(view.asset,()=>{
                if(current()) {view.videoFailed=true;stopVideo(view);report('静态封面','视频绘制失败，已自动使用封面');}
            });
            view.video = video;
            element = video.videoElement;
            if (!element?.addEventListener || !element.canPlayType(view.asset.contentType)) throw new Error('video-codec');
            element.muted = true; element.defaultMuted = true; element.loop = true; element.playsInline = true;
            element.crossOrigin = 'anonymous';
            const play = element.play.bind(element);
            // Some Laya versions ignore HTMLMediaElement.play's Promise.
            // Observe the owned element's promise even when the engine ignores it.
            element.play = () => {
                let result;
                try { result = play(); } catch (error) { result = Promise.reject(error); }
                return Promise.resolve(result).then(() => {
                    if (!current() || !isVisible()) { try { video.pause(); } catch (_) {} view.playPending = false; return; }
                    view.playing = true; view.playPending = false; view.image.visible = false; report('动态背景');
                }, () => {
                    if (!current()) return;
                    view.playPending = false;
                    if (!isVisible()) return;
                    view.videoFailed = true; stopVideo(view); report('静态封面', '视频无法播放，已使用封面');
                });
            };
            video.mouseEnabled = false; video.mouseThrough = true;
            view.root.addChild(video); layout(view);
            element.addEventListener('loadeddata', loaded);
            const failed = () => { view.videoFailed = true; if (current()) { stopVideo(view); report('静态封面', '视频解码失败，已自动使用封面'); } };
            element.addEventListener('error', failed);
            view.cancelVideo = () => { finished = true; clearTimeout(timeout); element.removeEventListener('loadeddata', loaded); element.removeEventListener('error', failed); };
            timeout = setTimeout(() => finish(new Error('video-timeout')), 15000);
            // Use the validated exact MIME source; no extension-based URL rewrite.
            element.src = view.asset.url;
            element.load();
        } catch (_) { finish(new Error('video-capability')); }
    }
    function synchronizeVideo() {
        const view = active;
        if (!view || view.asset.kind !== 'video') return;
        if (!isVisible()) {
            if (view.video && configuration?.releaseHiddenVideo === true) stopVideo(view);
            try { view.video?.pause(); } catch (_) {}
            view.playing = false;
            if (view.video && view.releaseTimer === null) view.releaseTimer = setTimeout(() => { view.releaseTimer = null; if (!isVisible() && active === view) stopVideo(view); }, 30000);
            report('动态背景已暂停', '后台保持游戏在线');
        } else {
            if (view.releaseTimer !== null) clearTimeout(view.releaseTimer);
            view.releaseTimer = null;
            if (view.video) {
                if (!view.videoReady || view.playing || view.playPending) return;
                try {
                    view.playPending = true;
                    const result = view.video.play();
                    if (result?.catch) result.catch(() => { if (active === view) { view.videoFailed = true; stopVideo(view); report('静态封面', '视频恢复失败'); } });
                } catch (_) { view.videoFailed = true; stopVideo(view); report('静态封面', '视频恢复失败'); }
            } else startVideo(view);
        }
    }
    function rebind(view,probe) {
        if (!probe.ok) return;
        const nodes=probe.baseNodes.filter(node=>node!==view.root);
        const old=new Map((view.leases||[]).map(lease=>[lease.node,lease]));
        scene.restoreOfficialNodes((view.leases||[]).filter(lease=>!nodes.includes(lease.node)));
        view.leases=nodes.flatMap(node=>{
            const lease=old.get(node);
            if (lease) { node.visible=false; return [lease]; }
            return scene.leaseOfficialNodes([node]);
        });
        view.baseNodes=nodes;
        const parent=probe.parent, rootIndex=parent.getChildIndex?.(view.root) ?? -1;
        // The probe's insertion index still counts an existing host layer.
        const desired=probe.insertionIndex-(rootIndex>=0&&rootIndex<probe.insertionIndex?1:0);
        if (rootIndex!==desired) scene.attachLayer(parent,view.root,desired);
        layout(view,probe.localViewport);
    }
    async function reconcile() {
        if (disposed || !configuration) return;
        captureGameBackground();
        if (available()) prepareThumbnail(configuration.asset.poster);
        const owner=native('preferences')?.accountOwnerKey?.() || '';
        const projection=configuration.revision+':'+owner+':'+installed()+':'+(state?.windowLease?.win ? state.selectorLifecycle?.generation : 'closed');
        if(compatible && projection!==projectedKey && refreshProjection(true)) projectedKey=projection;
        await applySharedChoice();
        if (disposed) return;
        if (choice()?.kind === 'transition') { synchronizeVideo(); return; }
        if (!customSelected()) {
            if (!choice() && (active || preparing)) release();
            if (!choice()) {
                if (available()) report('已加入背景列表', '游戏内“切换背景”第二项可选择；选择在全部账号间同步');
                else report(configuration.enabled ? '等待插件' : '已关闭');
            }
            return;
        }
        if (!configuration.enabled) { release(); report('已关闭', '使用插件原背景'); return; }
        if (!configuration.asset) { release(); report('资源不可用', '请重新导入背景文件'); return; }
        if (!compatible || !api() || api().revision !== architecture.contract.MODULE_REVISION || state?.disposed) { release(); report('等待插件', '当前组件尚未初始化或版本不兼容；可结束牌局后手动重载'); return; }
        if (!installed()) { release(); report('插件未安装', '已恢复原背景'); return; }
        if (!isVisible()) { synchronizeVideo(); if (active?.asset.kind !== 'video') report('后台等待', '后台保持游戏在线'); return; }
        if (!scene.gameViewCanHostBackground() || api().getActivitySnapshot()?.guideSuppressed || api().getActivitySnapshot()?.sweepSuppressed) {
            release(); report('等待牌局'); return;
        }
        const sceneKey = scene.currentSceneKey();
        if (active && (active.root.destroyed || !active.root.parent || active.scene !== sceneKey)) release();
        const probe = scene.probeBattleBackground(window.Laya?.stage);
        if (!probe.ok && !active) { release(); report('等待牌局', '尚无可用背景锚点'); return; }
        if (probe.ok && active && active.root.parent !== probe.parent) release();
        if (active?.asset.id === configuration.asset?.id) { rebind(active,probe); synchronizeVideo(); return; }
        if (preparing || !configuration.asset || !(window.Laya?.Image && window.Laya?.Sprite && window.Laya?.Rectangle)) return;
        const preparationKey = configuration.revision + ':' + configuration.asset.id + ':' + sceneKey;
        if (failedKey === preparationKey) return;
        const epoch = ++generation, asset = configuration.asset;
        const imageUrl = asset.kind === 'video' ? asset.poster : asset.url;
        const pending = preparing = loadImage(imageUrl);
        report('正在准备', '准备完成后替换，失败时保留原背景');
        let next = null, previous = null;
        try {
            const image = await pending.promise;
            if (disposed || epoch !== generation || configuration.asset?.id !== asset.id || !isVisible() || scene.currentSceneKey() !== sceneKey) { releaseImage(image, imageUrl); return; }
            const root = new window.Laya.Sprite();
            next = {root,image,imageUrl,asset,leases:null,closed:false,video:null,videoGeneration:0,videoFailed:false,videoReady:false,playing:false,playPending:false,releaseTimer:null,cancelVideo:null,scene:sceneKey,viewport:probe.localViewport || active?.viewport};
            root.name = 'jnd-host-battle-background';
            for (const node of [root, image]) { node.mouseEnabled = false; node.mouseThrough = true; }
            root.addChild(image); layout(next);
            stopNative();
            // Release previous leases before acquiring new leases over the same nodes.
            previous = active;
            if (previous) { scene.restoreOfficialNodes(previous.leases); previous.leases = null; }
            const anchor = scene.probeBattleBackground(window.Laya.stage);
            if (!anchor.ok) throw new Error('anchor-replaced');
            next.viewport = anchor.localViewport; layout(next);
            scene.attachLayer(anchor.parent, root, anchor.insertionIndex);
            next.leases = scene.leaseOfficialNodes(anchor.baseNodes);
            next.baseNodes = anchor.baseNodes;
            active = next; next = null;
            disposeView(previous); previous = null;
            report(asset.kind === 'video' ? '静态封面' : '图片背景');
            synchronizeVideo();
        } catch (error) {
            disposeView(next);
            if (previous && !previous.closed) {
                try { previous.leases = scene.leaseOfficialNodes(previous.baseNodes); } catch (_) { disposeView(previous); active = null; }
            }
            if (!disposed && epoch === generation) { failedKey = preparationKey; report('准备失败', '原背景已保留，请重新选择媒体'); }
        } finally { if (preparing === pending) preparing = null; }
    }
    const schedule = () => {
        if (reconciling) { reconcileAgain = true; return; }
        if (disposed || timer !== null) return;
        timer = setTimeout(() => {
            timer = null; reconciling = true;
            reconcile().catch(() => { report('背景未能更新', '已保留当前画面，等待可用资源'); }).finally(() => {
                reconciling = false;
                if (reconcileAgain) { reconcileAgain = false; schedule(); }
            });
        }, 100);
    };
    const receive = event => {
        const message = event.data;
        if (disposed || message?.type !== 'jnd-background-config' || message.documentToken !== token ||
            !Number.isSafeInteger(message.revision) || message.revision < (configuration?.revision ?? 0)) return;
        if (!configuration || message.revision !== configuration.revision) {
            generation++; preparing?.cancel(); preparing = null;
            failedKey = '';
        }
        const changed = !configuration || configuration.revision !== message.revision;
        if (previewFailure && message.previewGeneration !== configuration?.previewGeneration) { releaseThumbnails(); previewFailure=''; }
        configuration = message; visible = message.visible === true;
        pendingChoice = null;
        if (transitionTimer !== null) clearTimeout(transitionTimer);
        transitionTimer = null;
        if (compatible && changed) {
            appliedChoiceKey=''; selectorItem=null;
            previewFailure='';
            if (thumbnail?.url !== message.asset?.poster) releaseThumbnails();
        }
        if (available()) prepareThumbnail(message.asset.poster);
        refreshProjection(changed);
        if (!message.enabled) releaseGameCapture();
        report(message.enabled ? (isVisible() ? '等待准备' : '后台等待') : '已关闭');
        if (poll === null && (message.enabled || message.choice)) poll = setInterval(schedule, 1000);
        if (poll !== null && !message.enabled && !message.choice) { clearInterval(poll); poll = null; }
        synchronizeVideo(); schedule();
    };
    const hidden = () => { synchronizeVideo(); schedule(); };
    const shown = () => { cached = false; hidden(); };
    function dispose(event) {
        if (event?.persisted) { cached = true; synchronizeVideo(); return; }
        if (disposed) return;
        disposed = true; release();
        releaseV30Hooks();
        releaseThumbnails(); thumbnailWindow=null;
        releaseGameCapture(); gameBackgroundClass = null;
        const win=state?.windowLease?.win;
        if (win && !win.destroyed && customControlLabels.has(win) && win.tipsTxt) win.tipsTxt.text=customControlLabels.get(win);
        if (timer !== null) clearTimeout(timer);
        if (poll !== null) clearInterval(poll);
        if (transitionTimer !== null) clearTimeout(transitionTimer);
        try { if (typeof releaseSession === 'function') releaseSession(); } catch (_) {}
        try { if (typeof releaseMarket === 'function') releaseMarket(); } catch (_) {}
        document.removeEventListener('visibilitychange', hidden);
        removeEventListener('resize', schedule); removeEventListener('pagehide', dispose);
        removeEventListener('pageshow', shown);
        bridge.removeEventListener?.('message', receive);
        if (compatible) for (const name of ['hasItem','orderItems','filterItems','overrideChoice','interceptRoom','guardSelection','selectItem','beforeNativeSelection','nativeChoiceSaved','renderItem','controls','projectV30Items','v30SelectedIndex']) delete host[name];
    }
    bridge.addEventListener('message', receive);
    document.addEventListener('visibilitychange', hidden);
    addEventListener('resize', schedule); addEventListener('pagehide', dispose);
    addEventListener('pageshow', shown);
    try { releaseSession = window.__JND?.onGameViewSession?.(schedule); } catch (_) {}
    try { releaseMarket = window.__JND?.plugins?.subscribe?.(schedule); } catch (_) {}
    window.__JND_BATTLE_BACKGROUND = Object.freeze({dispose, getDiagnostics: () => ({previewReady:thumbnail?.ready === true, previewFailure})});
})();
