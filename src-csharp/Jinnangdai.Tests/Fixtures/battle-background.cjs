const vm = require('node:vm'), assert = require('node:assert/strict');
let input = ''; process.stdin.on('data', x => input += x);
process.stdin.on('end', async () => { try {
    const {script, mode} = JSON.parse(input);
    function create(options = {}) {
        const timers = new Map(), listeners = new Map(), messages = [], images = [], videos = [], evicted = [];
        const docEvents = new Map(), bridgeEvents = new Map(); let sequence = 0, sessionReleases = 0, marketReleases = 0;
        const on = (map, type, cb) => { if (!map.has(type)) map.set(type, new Set()); map.get(type).add(cb); };
        const off = (map, type, cb) => map.get(type)?.delete(cb);
        const emit = (map, type, e = {}) => [...(map.get(type) || [])].forEach(cb => cb(e));
        const timeout = (cb, delay, repeat=false) => { const id = ++sequence; timers.set(id,{cb,delay,repeat}); return id; };
        class Sprite {
            constructor() { this.children=[]; this.destroyed=false; this.visible=true; }
            pos(x,y) { this.x=x; this.y=y; } size(width,height) { this.width=width; this.height=height; }
            addChild(child) { child.parent=this; this.children.push(child); return child; }
            getChildIndex(child) { return this.children.indexOf(child); }
            setChildIndex(child,index) { this.children=this.children.filter(x=>x!==child);this.children.splice(index,0,child); }
            destroy(deep) { this.destroyed=true; if (this.parent) this.parent.children=this.parent.children.filter(c => c!==this); this.parent=null; if(deep) [...this.children].forEach(c=>c.destroy(true)); this.children=[]; }
        }
        class Image extends Sprite {
            constructor() { super(); this.events=new Map(); images.push(this); }
            once(type, _, cb) { on(this.events,type,cb); } off(type,_,cb) { off(this.events,type,cb); }
            emit(type) { if(type==='loaded')this.source={width:1920,height:1080,url:this.url};emit(this.events,type); }
            set skin(url) { this.url=url; }
        }
        class Video extends Sprite {
            constructor() {
                super(); this.events=new Map(); this.plays=0; this.pauses=0; videos.push(this);
                this.videoElement={
                    canPlayType: () => options.unsupported ? '' : 'probably',
                    addEventListener:(t,cb)=>on(this.events,t,cb), removeEventListener:(t,cb)=>off(this.events,t,cb),
                    play:()=> options.rejectPlay ? Promise.reject(new Error('codec')) : Promise.resolve(),
                    load() {}, removeAttribute(name) { delete this[name]; }
                };
            }
            play() { this.plays++; this.videoElement.play(); } // Deliberately ignores its promise, as older engines do.
            pause() { this.pauses++; }
            emit(type) { emit(this.events,type); }
        }
        const parent=new Sprite(), base=parent.addChild(new Sprite()), state={yieldedToOfficial:false,disposed:false,candidates:[]};
        let baseNodes=[base];
        let sceneKey='scene-1', failAttach=false, sessionHandler, marketHandler;
        const viewport={x:0,y:0,width:876,height:632};
        const scene={
            currentSceneKey:()=>sceneKey, gameViewCanHostBackground:()=>!options.inLobby,
            probeBattleBackground:()=>({ok:options.persistentProbe||base.visible,parent,baseNodes,insertionIndex:Math.max(...baseNodes.map(x=>parent.getChildIndex(x)))+1,localViewport:viewport}),
            attachLayer(p,r,index) { if(failAttach) throw Error('anchor');if(r.parent!==p)p.addChild(r);p.setChildIndex(r,index); },
            leaseOfficialNodes(nodes) { return nodes.map(node=>{const visible=node.visible;node.visible=false;return {node,visible};}); },
            restoreOfficialNodes(leases) { (leases||[]).forEach(l=>l.node.visible=l.visible); }
        };
        const api={revision:options.v30?'20261203-rev-unify-v30':'20260915-maxbig-static-v29',moduleApi:name=>teams[name],getActivitySnapshot:()=>({}),restore(){base.visible=true;}};
        let nativeChoice={kind:'official',staticItemId:11,useDynamic:true,formIndex:0};
        let savedChoices=0, roomApplies=0, dynamicPreference=true, dynamicWrites=0;
        const preferences={accountOwnerKey:()=> 'test-account',
            saveDynamicPreference(value){dynamicWrites++;dynamicPreference=value;nativeChoice={...nativeChoice,useDynamic:value};return !options.failDynamicSave;},
            loadDynamicPreference:()=>dynamicPreference,
            saveChoice(c){savedChoices++;nativeChoice={...c,useDynamic:dynamicPreference};return !options.failSave;},loadChoice:()=>nativeChoice};
        let selectorItemClicks=0,selectorNativeRenders=0;
        const selectorView={refreshVisibleChoiceState(){if(options.failProjection)throw Error('selector state');},releaseThumbnailCrop(){},applyProjection(){if(options.failProjection)throw Error('selector projection');return true;},
            handleSelectorItemClick(){selectorItemClicks++;return 'native-click';},bindCustomRendererData(){selectorNativeRenders++;return 'native-render';},handleDynamicClick(){return 'native-dynamic';}};
        const scheduler={stopAutoSwitch(){},applySavedChoiceToRoom:async()=>{roomApplies++;return true;}};
        const originalV30Methods={...selectorView,saveChoice:preferences.saveChoice,loadChoice:preferences.loadChoice,applySavedChoiceToRoom:scheduler.applySavedChoiceToRoom};
        let finishCandidates;
        const candidates={refreshCandidates:()=>options.deferCandidates?new Promise(resolve=>{finishCandidates=resolve;}):Promise.resolve()};
        const teams={scene,preferences,selectorView,scheduler,candidates,sceneRenderer:{cancelBackgroundPreload(){}}};
        const architecture={contract:{MODULE_REVISION:options.unknown?'future':api.revision,CUSTOM_ITEM_MARK:'__jndSkinBattleBackground',...(options.v30?{DESIGN_WIDTH:876,DESIGN_HEIGHT:632}:{})},team:name=>teams[name]||{onGameViewEvent(){}}};
        const officialCalls=[], officialItem={ID:11,IsInValid:true,IsExistDynamic:true};
        const manager={GetBattleBgById:id=>id===11?officialItem:null,isDynamicBgOpen:()=>false,SetDefaultBg:(id,dynamic)=>officialCalls.push({id,dynamic})};
        class EventDispatcher { event(){return true;} }
        class CapturedConfig extends EventDispatcher {constructor(){super();this.configName='BattleBgConfig_json';}static GetInstance(){return manager;}GetBattleBgById(){} SetDefaultBg(){}}
        const document={hidden:false,addEventListener:(t,cb)=>on(docEvents,t,cb),removeEventListener:(t,cb)=>off(docEvents,t,cb)};
        const c=vm.createContext({document,console,
            setTimeout:(cb,d)=>timeout(cb,d),clearTimeout:id=>timers.delete(id),setInterval:(cb,d)=>timeout(cb,d,true),clearInterval:id=>timers.delete(id),
            addEventListener:(t,cb)=>on(listeners,t,cb),removeEventListener:(t,cb)=>off(listeners,t,cb),
            chrome:{webview:{postMessage:m=>messages.push(m),addEventListener:(t,cb)=>on(bridgeEvents,t,cb),removeEventListener:(t,cb)=>off(bridgeEvents,t,cb)}},
            __JND_REPORT_TOKEN:'a'.repeat(32),__JND_HOST_BACKGROUND:{architecture,state},
            __JND:{skinBattleBackground:api,plugins:{get:id=>id===(options.v30?'background-ol':'background')?{installed:options.installed!==false}:null,subscribe(cb){marketHandler=cb;return()=>marketReleases++;}},
                onGameViewSession(cb){sessionHandler=cb;return()=>sessionReleases++;},getGameViewSession:()=>({sceneLease:sceneKey})},
            ...(options.officialGlobal?{BattleBgConfiger:CapturedConfig}:{}),
            Laya:{Image,Sprite,Video,EventDispatcher,Texture:{createFromTexture(source,x,y,width,height){return {source,x,y,width,height,destroy(){this.destroyed=true;}};}},Rectangle:class {constructor(x,y,width,height){Object.assign(this,{x,y,width,height});}},stage:parent,
                loader:{cancelLoadByUrl(){},clearRes:url=>evicted.push(url)}}
        });
        c.window=c; vm.runInContext(script,c);
        const originalEvent=EventDispatcher.prototype.event;
        const flush=async()=>{ for(let i=0;i<8;i++) await Promise.resolve(); };
        const tick=async(delay)=>{for(const [id,t] of [...timers]) if(t.delay===delay&&timers.has(id)){if(!t.repeat)timers.delete(id);t.cb();} await flush();};
        const send=(revision=1,asset='one',visible=true,kind='image',enabled=true,choice={kind:'custom',staticItemId:0,useDynamic:true,formIndex:0},previewGeneration=0)=>emit(bridgeEvents,'message',{data:{type:'jnd-background-config',documentToken:c.__JND_REPORT_TOKEN,
            revision,enabled,visible,choice,previewGeneration,asset:{id:asset,kind,contentType:kind==='video'?'video/mp4':'image/png',width:1920,height:1080,
                url:`https://jnd-background.invalid/${c.__JND_REPORT_TOKEN}/${asset}/media`,poster:`https://jnd-background.invalid/${c.__JND_REPORT_TOKEN}/${asset}/poster`}}});
        const root=()=>parent.children.find(x=>x.name==='jnd-host-battle-background'&&!x.destroyed);
        const apply=async(revision=1,asset='one',kind='image')=>{send(revision,asset,true,kind);await tick(100);images.at(-1).emit('loaded');await flush();};
        return {c,state,base,parent,images,videos,messages,timers,listeners,docEvents,bridgeEvents,evicted,send,tick,flush,apply,root,
            close:()=>emit(listeners,'pagehide',{persisted:false}),cache:()=>emit(listeners,'pagehide',{persisted:true}),show:()=>emit(listeners,'pageshow'),
            scene:()=>{sceneKey='scene-2';sessionHandler();},failAttach:()=>{failAttach=true;},changeMarket:()=>marketHandler(),
            releases:()=>[sessionReleases,marketReleases],preferences,officialCalls,options,
            replaceBase(){const next=parent.addChild(new Sprite());baseNodes=[next];return next;},
            counts:()=>({savedChoices,roomApplies,dynamicWrites,selectorItemClicks,selectorNativeRenders}),selectorView,teams,originalV30Methods,
            finishCandidates:()=>finishCandidates?.(),
            captureConfig:()=>new CapturedConfig().event('parse-complete'),captureReleased:()=>EventDispatcher.prototype.event===originalEvent};
    }
    if(mode==='settings-apply') {
        const a=create({inLobby:true});
        a.send(3,'saved');await a.tick(100);
        assert(!a.root(),'applying in settings must wait for a battle scene');
        assert.equal(a.images.length,1,'the poster is ready to preload in the lobby');
        a.images[0].emit('loaded');await a.flush();
        a.options.inLobby=false;a.scene();await a.tick(100);
        a.images.at(-1).emit('loaded');await a.flush();
        assert(a.root(),'entering a battle automatically applies the settings choice without opening the selector');
        assert(!a.base.visible);
        assert(!a.messages.some(m=>m.type==='jnd-background-select'),'host application does not echo a game selection');
        a.close();assert.equal(a.timers.size,0);
        const reopened=create();reopened.send(3,'saved');await reopened.tick(100);
        reopened.images.at(-1).emit('loaded');await reopened.flush();
        assert(reopened.root(),'a reloaded page automatically applies the persisted custom choice');
        reopened.close();assert.equal(reopened.timers.size,0);
    } else if(mode==='preview-retry') {
        const a=create();a.send(1,'one',true,'image',true,null);await a.tick(100);
        a.images.at(-1).emit('error');await a.flush();assert(a.c.__JND_BATTLE_BACKGROUND.getDiagnostics().previewFailure);
        const count=a.images.length;a.send(1,'one',true,'image',true,null);await a.tick(100);assert.equal(a.images.length,count);
        a.send(1,'one',true,'image',true,null,1);await a.tick(100);assert.equal(a.images.length,count+1);
        a.images.at(-1).emit('loaded');await a.flush();assert(a.c.__JND_BATTLE_BACKGROUND.getDiagnostics().previewReady);assert(!a.root());a.close();
    } else if(mode==='rebind') {
        const a=create({persistentProbe:true});await a.apply();const root=a.root();
        a.base.visible=true;await a.tick(1000);await a.tick(100);
        assert(!a.base.visible,'game refresh cannot re-enable the original image over the host background');
        const replacement=a.replaceBase();await a.tick(1000);await a.tick(100);
        assert.equal(a.root(),root,'background anchor replacement must reuse the loaded media');
        assert(!replacement.visible);assert(a.base.visible,'retired official nodes regain their original visibility');
        assert(a.parent.children.indexOf(root)>a.parent.children.indexOf(replacement));
        a.close();assert(replacement.visible);assert.equal(a.timers.size,0);
    } else if(mode==='thumbnail') {
        const a=create(),h=a.c.__JND_HOST_BACKGROUND;
        a.state.windowLease={win:{panel:{}}};a.send(1,'one',true,'video',true,null);await a.tick(100);
        const renderer={image:{skin:'official.png',texture:null},nameTxt:{},dynamicsTag:{},useTag:{},selectframe:{}};
        const item=()=>h.orderItems([{ID:0}])[1];
        h.renderItem(renderer,item());const originalLoad=a.images.at(-1);
        assert(originalLoad.url.endsWith('/poster'),'videos always use static posters');
        h.renderItem(renderer,item());assert.equal(a.images.at(-1),originalLoad,'renderer refresh shares the pending load');
        a.send(2,'two',true,'image',true,null);h.renderItem(renderer,item());const currentLoad=a.images.at(-1);
        originalLoad.emit('loaded');await a.flush();assert.equal(renderer.image.texture,null,'stale result cannot draw over new selection');
        currentLoad.emit('loaded');await a.flush();const texture=renderer.image.texture;
        assert(texture);assert.equal(texture.source.url,currentLoad.url);assert.equal(renderer.image.skin,'');
        assert.equal(Math.round(texture.width/texture.height*1000),Math.round(260/128*1000));
        assert(!h.renderItem(renderer,{ID:11}));assert(texture.destroyed,'renderer reuse releases only the owned crop');
        assert.equal(renderer.image.texture,null);
        h.renderItem(renderer,item());await a.flush();assert(renderer.image.texture);
        a.close();assert.equal(a.timers.size,0);assert(currentLoad.destroyed);assert.equal(renderer.image.texture,null);
    } else if(mode==='thumbnail-error') {
        const a=create(),h=a.c.__JND_HOST_BACKGROUND;a.send(1,'one',true,'image',true,null);await a.tick(100);
        const renderer={image:{},nameTxt:{}};h.renderItem(renderer,h.orderItems([{ID:0}])[1]);
        a.images.at(-1).emit('error');await a.flush();assert(a.messages.some(m=>m.state==='缩略图不可用'));
        a.close();assert.equal(a.timers.size,0);
    } else if(mode==='projection-error') {
        const a=create({failProjection:true});a.state.windowLease={win:{panel:{}}};
        a.send();await a.tick(100);a.images.at(-1).emit('loaded');await a.flush();
        assert(a.root(),'selector errors cannot prevent the actual background from applying');
        assert(a.messages.some(m=>m.state==='图片背景'&&m.detail.includes('背景菜单')));
        a.options.failProjection=false;await a.tick(1000);await a.tick(100);assert(a.root());
        a.close();assert.equal(a.timers.size,0);
    } else if(mode==='v30-selector') {
        const a=create({v30:true}),random={ID:0,Name:'随机背景',IsRandomBg:true},first={ID:11,Name:'拨云见日'},second={ID:22,Name:'其他'};
        const panel={DataProvider:[first,random,second],SetSelected(i){this.selected=i;},GetSelectedData(){return this.DataProvider[this.selected]||null;},refresh(){this.refreshes=(this.refreshes||0)+1;}};
        const win={panel,selectItemData:first,setDynamicBtn:{visible:true},checkBox:{visible:true},lockBtn:{visible:true},tipsTxt:{text:'官方说明',visible:true}};
        a.state.officialItems=[first,random,second];a.state.windowLease={win,providerWriteInProgress:false};
        const view=a.selectorView,original=a.originalV30Methods;
        a.send();
        const hook=a.c.__JND_HOST_BACKGROUND;
        const project=()=>{panel.DataProvider=hook.projectV30Items(panel.DataProvider,a.state.officialItems);};
        project();
        assert.deepEqual(Array.from(panel.DataProvider,x=>x.ID),[0,-2147483648,11,22],'local background is second even when random was not first');
        project();assert.equal(panel.DataProvider.filter(x=>x.__jndHostBackground).length,1,'projection remains idempotent');
        panel.DataProvider=[second];project();
        assert.deepEqual(Array.from(panel.DataProvider,x=>x.ID),[0,-2147483648,22],'search projection keeps a real official item and local background pinned');
        const custom=panel.DataProvider[1];assert.equal(hook.selectItem(win,1,custom),true);
        assert.equal(a.messages.filter(m=>m.type==='jnd-background-select').at(-1).choice.kind,'custom');
        assert.equal(a.counts().selectorItemClicks,0,'custom click is consumed before the official selector');
        assert.equal(hook.selectItem(win,2,second),false);
        const renderer={image:{},nameTxt:{},dynamicsTag:{},useTag:{},selectframe:{}};
        assert.equal(hook.renderItem(renderer,custom),true);assert.equal(renderer.battleBgVO,custom);assert.equal(renderer.useTag.visible,true);
        assert.equal(a.counts().selectorNativeRenders,0,'custom renderer is handled by the host poster');
        view.refreshVisibleChoiceState();assert.equal(win.setDynamicBtn.visible,false);assert.equal(win.checkBox.visible,false);
        view.applyProjection(win);assert.equal(panel.DataProvider.filter(x=>x.__jndHostBackground).length,1,'selector API projection integrates the custom row');
        assert.equal(view.handleSelectorItemClick(win,1,custom),true,'selector API click consumes the custom row');
        const boundRenderer={image:{},nameTxt:{},dynamicsTag:{},useTag:{},selectframe:{}};
        assert.equal(view.bindCustomRendererData(boundRenderer,custom),true,'selector API renderer draws the host poster');
        assert.equal(await a.teams.scheduler.applySavedChoiceToRoom('selector-room'),false,'native scheduler cannot replace the host background');
        assert.equal(a.preferences.loadChoice('test-account').kind,'host-custom');
        a.close();assert.equal(view.applyProjection,original.applyProjection);assert.equal(view.handleSelectorItemClick,original.handleSelectorItemClick);
        assert.equal(view.bindCustomRendererData,original.bindCustomRendererData);assert.equal(view.refreshVisibleChoiceState,original.refreshVisibleChoiceState);
        assert.equal(view.handleDynamicClick,original.handleDynamicClick);assert.equal(a.teams.preferences.saveChoice,original.saveChoice);
        assert.equal(a.teams.preferences.loadChoice,original.loadChoice);assert.equal(a.teams.scheduler.applySavedChoiceToRoom,original.applySavedChoiceToRoom);
    } else if(mode==='selector') {
        const a=create();a.send(1,'one',true,'image',true,null);await a.tick(100);
        assert.equal(a.images.length,1,'saving preloads the poster before opening the selector');
        assert(a.images[0].url.endsWith('/poster'));assert(!a.root(),'preloading must not activate the background');
        a.images[0].emit('loaded');await a.flush();assert(a.c.__JND_BATTLE_BACKGROUND.getDiagnostics().previewReady);
        const h=a.c.__JND_HOST_BACKGROUND;
        const defaults=[{ID:0,Name:'随机背景',IsRandomBg:true},{ID:11,Name:'拨云见日'},{ID:22,Name:'other'}];
        const ordered=h.orderItems(defaults);assert.equal(ordered[0].ID,0);assert(ordered[1].__jndHostBackground);assert.equal(ordered[2].ID,11);
        assert.equal(h.orderItems(ordered).filter(x=>x.__jndHostBackground).length,1);
        assert.deepEqual(Array.from(h.filterItems([],ordered),x=>x.ID),[0,-2147483648]);
        const modern=[{ID:31,Name:'新版背景一'},{ID:41,Name:'新版背景二'},{ID:51,Name:'新版背景三'}];
        const modernOrdered=h.orderItems(modern),local=modernOrdered[1];
        assert.deepEqual(Array.from(modernOrdered,x=>x.__jndHostBackground?'local':x.ID),[31,'local',41,51]);
        assert.strictEqual(h.orderItems(modernOrdered)[1],local,'new game candidates cannot replace the locally pinned item');
        assert.deepEqual(Array.from(h.filterItems([modern[1],modern[2]],modern),x=>x.__jndHostBackground?'local':x.ID),[31,'local',41,51]);
        const win={panel:{DataProvider:ordered,SetSelected(i){this.selected=i;}}};
        assert(h.selectItem(win,1,ordered[1]));
        const selected=a.messages.find(m=>m.type==='jnd-background-select');assert.equal(selected.choice.kind,'custom');
        assert.equal(h.overrideChoice({kind:'official'}).kind,'host-custom');
        a.send(2,'one');await a.tick(100);a.images.at(-1).emit('loaded');await a.flush();assert(a.root());
        h.beforeNativeSelection(defaults[1]);assert(a.root(),'retain the old image until the native choice commits');
        h.nativeChoiceSaved({kind:'official',staticItemId:11,useDynamic:true,formIndex:0},'selector-official',true);
        assert(!a.root(),'a committed native choice releases owned media');
        assert.equal(a.messages.filter(m=>m.type==='jnd-background-select').at(-1).choice.kind,'official');
        const count=a.messages.filter(m=>m.type==='jnd-background-select').length;
        h.nativeChoiceSaved({kind:'official',staticItemId:11},'host-shared-choice',true);
        assert.equal(a.messages.filter(m=>m.type==='jnd-background-select').length,count,'remote synchronization never echoes');
        a.close();assert.equal(a.timers.size,0);assert.equal(h.orderItems,undefined);
    } else if(mode==='transition') {
        const a=create();await a.apply();const old=a.root(),h=a.c.__JND_HOST_BACKGROUND;
        h.beforeNativeSelection({ID:11});await a.tick(1000);await a.tick(100);
        assert.equal(a.root(),old,'native asynchronous transition preserves custom until commit');
        await a.tick(20000);await a.tick(100);assert.equal(a.root(),old,'failed native selection restores the selected custom item');a.close();
    } else if(mode==='official-toggle') {
        const a=create();a.send(1,'one',true,'image',true,null);await a.tick(100);
        a.state.windowLease={win:{selectItemData:{ID:11}}};
        const h=a.c.__JND_HOST_BACKGROUND;
        h.nativeChoiceSaved({kind:'official',useDynamic:false,formIndex:0},'selector-official-dynamic',true);
        const selected=a.messages.filter(m=>m.type==='jnd-background-select').at(-1);
        assert.equal(selected.choice.staticItemId,11);assert.equal(selected.choice.useDynamic,false);
        a.state.windowLease.win.selectItemData={ID:-2147483648,__jndHostBackground:true};
        h.nativeChoiceSaved({kind:'official',useDynamic:true},'selector-official-dynamic',true);
        assert.equal(a.messages.filter(m=>m.type==='jnd-background-select').length,2,'previous official choice can supply the ID');
        a.close();
    } else if(mode==='dynamic-preference') {
        const a=create();await a.apply();const original=a.root();
        a.options.failDynamicSave=true;
        const selected={kind:'skin',staticItemId:99,useDynamic:false,formIndex:0};
        a.state.candidates=[{staticItemId:99,activationAvailable:true}];
        a.send(2,'one',true,'image',true,selected);await a.tick(100);
        assert.equal(a.root(),original);assert.equal(a.counts().savedChoices,0,'failed preference write cannot commit shared choice');
        a.options.failDynamicSave=false;await a.tick(1000);await a.tick(100);
        assert.equal(a.counts().dynamicWrites,2,'failed write must retry even when upstream memory already changed');
        assert.equal(a.preferences.loadChoice().useDynamic,false);assert.equal(a.preferences.loadChoice().kind,'skin');assert(original.destroyed);
        a.send(3,'one',true,'image',true,{...selected,useDynamic:true});await a.tick(100);
        assert.equal(a.preferences.loadChoice().useDynamic,true);assert.equal(a.messages.filter(m=>m.type==='jnd-background-select').length,0);a.close();
    } else if(mode==='choice-retry') {
        const a=create();await a.apply();const original=a.root();a.options.failSave=true;
        a.send(2,'one',true,'image',true,{kind:'random',staticItemId:0,useDynamic:true,formIndex:0});await a.tick(100);
        assert.equal(a.root(),original);assert.equal(a.counts().savedChoices,1);
        assert.equal(a.preferences.loadChoice().kind,'random','upstream memory changes before failed persistence');
        a.options.failSave=false;await a.tick(1000);await a.tick(100);
        assert.equal(a.counts().savedChoices,2);assert(original.destroyed);assert.equal(a.messages.at(-1).state,'共享背景已同步');a.close();
    } else if(mode==='capture-cleanup') {
        const a=create();a.send(1,'one',true,'image',true,null);await a.tick(100);assert(!a.captureReleased());
        await a.tick(60000);assert(a.captureReleased());
        a.send(2,'one',true,'image',true,{kind:'official',staticItemId:11,useDynamic:true,formIndex:0});await a.tick(100);
        assert.equal(a.messages.at(-1).state,'等待背景菜单');a.close();assert.equal(a.timers.size,0);
        const b=create();b.send(1,'one',true,'image',true,null);await b.tick(100);assert(!b.captureReleased());
        b.send(2,'one',true,'image',false,null);assert(b.captureReleased());b.close();assert.equal(b.timers.size,0);
        const c=create();c.send(1,'one',true,'image',true,null);await c.tick(100);
        const replacement=()=>false;c.c.Laya.EventDispatcher.prototype.event=replacement;c.close();
        assert.equal(c.c.Laya.EventDispatcher.prototype.event,replacement,'cleanup must preserve a later third-party wrapper');assert.equal(c.timers.size,0);
    } else if(mode==='official') {
        for(const options of [{officialGlobal:true},{}]){
            const a=create(options);await a.apply();const previous=a.root();
            if(!options.officialGlobal){assert(!a.captureReleased());a.captureConfig();assert(a.captureReleased(),'capture detaches immediately');}
            a.send(2,'one',true,'image',true,{kind:'official',staticItemId:11,useDynamic:true,formIndex:0});await a.tick(100);
            assert(previous.destroyed);assert.deepEqual(a.officialCalls,[{id:11,dynamic:false}],'official sync uses game API without opening a menu, and respects dynamic eligibility');
            for(let i=0;i<4;i++){await a.tick(1000);await a.tick(100);}assert.equal(a.officialCalls.length,1);
            assert.equal(a.preferences.loadChoice().kind,'official');assert.equal(a.messages.filter(m=>m.type==='jnd-background-select').length,0);a.close();assert(a.captureReleased());
        }
    } else if(mode==='skin-ineligible') {
        const a=create();await a.apply();const original=a.root();
        a.send(2,'one',true,'image',true,{kind:'skin',staticItemId:99,useDynamic:true,formIndex:0});await a.tick(100);
        assert.equal(a.root(),original,'unavailable shared skin keeps the current image');assert.equal(a.counts().savedChoices,0);
        for(let i=0;i<3;i++){await a.tick(1000);await a.tick(100);}assert.equal(a.messages.filter(m=>m.state==='背景不可用').length,1);
        a.state.candidates=[{staticItemId:99,activationAvailable:true}];await a.tick(1000);await a.tick(100);
        assert(original.destroyed);assert.equal(a.preferences.loadChoice().kind,'skin');a.close();
    } else if(mode==='stale-shared') {
        const a=create({deferCandidates:true});await a.apply();
        a.send(2,'one',true,'image',true,{kind:'skin',staticItemId:99,useDynamic:true,formIndex:0});await a.tick(100);
        a.state.candidates=[{staticItemId:99,activationAvailable:true}];a.send(3,'one');a.finishCandidates();await a.flush();await a.tick(100);
        assert.equal(a.counts().savedChoices,0,'stale candidate result cannot overwrite a newer selection');assert(a.root());a.close();assert.equal(a.timers.size,0);
    } else if(mode==='rejected') {
        const a=create();a.send(1,'one',true,'image',true,null);await a.tick(100);
        const h=a.c.__JND_HOST_BACKGROUND;h.selectItem(null,1,{__jndHostBackground:true});assert.equal(h.overrideChoice({kind:'official'}).kind,'host-custom');
        a.send(1,'one',true,'image',true,null);await a.tick(100);assert.equal(h.overrideChoice({kind:'official'}).kind,'official');assert(!a.root());
        await a.apply(2);const old=a.root();a.options.failSave=true;
        a.send(3,'one',true,'image',true,{kind:'random',staticItemId:0,useDynamic:true,formIndex:0});await a.tick(100);
        assert.equal(a.root(),old,'failed preference persistence must keep the current media');a.close();
    } else if(mode==='replace-selected') {
        const a=create();await a.apply();const old=a.root();
        a.send(2,'two');await a.tick(100);a.images.at(-1).emit('loaded');await a.flush();
        assert(old.destroyed);assert.equal(a.messages.at(-1).assetId,'two');a.close();
    } else if(mode==='remote') {
        const a=create(),b=create();a.send(1,'one',true,'image',true,null);b.send(1,'one',true,'image',true,null);
        await a.tick(100);await b.tick(100);assert(!a.root()&&!b.root());
        a.c.__JND_HOST_BACKGROUND.selectItem({panel:{DataProvider:[],SetSelected(){}}},1,{__jndHostBackground:true});
        a.send(2);b.send(2);await a.tick(100);await b.tick(100);a.images.at(-1).emit('loaded');b.images.at(-1).emit('loaded');await a.flush();await b.flush();
        assert(a.root()&&b.root());assert.equal(b.messages.filter(m=>m.type==='jnd-background-select').length,0);
        a.close();b.close();
    } else if(mode==='atomic') {
        const a=create(); await a.apply(); const original=a.root(); assert(original); assert.equal(a.base.visible,false);
        a.send(2,'two');await a.tick(100);a.images.at(-1).emit('error');await a.flush();
        assert.equal(a.root(),original);assert.equal(a.messages.at(-1).state,'准备失败');assert.equal(a.messages.at(-1).assetId,'one');
        const count=a.images.length;await a.tick(1000);await a.tick(100);assert.equal(a.images.length,count,'failed media must not retry in a tight loop');
        a.send(3,'three');await a.tick(100);a.failAttach();a.images.at(-1).emit('loaded');await a.flush();
        assert.equal(a.root(),original,'failed attachment preserves the previous custom root');assert.equal(a.base.visible,false);
        a.send(4,'one',true,'image',false);await a.tick(100);
        assert.equal(a.root(),undefined);assert.equal(a.base.visible,true);assert.equal(a.state.yieldedToOfficial,false);
        a.close();assert.equal(a.timers.size,0);
    } else if(mode==='stale') {
        const a=create();a.send();await a.tick(100);const first=a.images.at(-1);
        a.send(2,'two');await a.flush();first.emit('loaded');await a.tick(100);
        const second=a.images.at(-1);assert.notEqual(first,second);second.emit('loaded');await a.flush();
        assert.equal(a.messages.at(-1).assetId,'two');assert(first.destroyed);
        a.send(3,'three');await a.tick(100);const hidden=a.images.at(-1);a.send(3,'three',false);hidden.emit('loaded');await a.flush();
        assert(hidden.destroyed);assert.equal(a.messages.filter(m=>m.state==='图片背景').at(-1).assetId,'two');
        a.close(); assert.equal(a.timers.size,0); assert.equal(a.base.visible,true);
        assert.deepEqual(a.releases(),[1,1]);assert.equal(a.bridgeEvents.get('message').size,0);
    } else if(mode==='video') {
        const a=create();await a.apply(1,'video','video');const v=a.videos.at(-1);assert(v);
        v.emit('loadeddata');await a.flush();assert.equal(v.plays,1);assert.equal(a.messages.at(-1).state,'动态背景');
        for(let i=0;i<5;i++){await a.tick(1000);await a.tick(100);}assert.equal(v.plays,1,'unchanged visibility must not repeatedly play');
        a.send(1,'video',false,'video');assert(v.pauses>0);await a.tick(30000);assert(v.destroyed);
        a.send(1,'video',true,'video');assert.equal(a.videos.length,2);const resumed=a.videos.at(-1);resumed.emit('loadeddata');await a.flush();
        assert.equal(resumed.plays,1);a.cache();assert(resumed.pauses>0);a.show();await a.flush();assert.equal(resumed.plays,2);
        a.close();a.close();assert.equal(a.timers.size,0);assert.deepEqual(a.releases(),[1,1]);
        assert(resumed.destroyed);assert.equal(resumed.events.get('error').size,0);
    } else if(mode==='video-failure') {
        const a=create({rejectPlay:true});await a.apply(1,'video','video');const v=a.videos.at(-1);v.emit('loadeddata');await a.flush();
        assert.equal(a.messages.at(-1).state,'静态封面');assert(v.destroyed);assert.equal(a.root().children[0].visible,true);
        const count=a.videos.length;for(let i=0;i<3;i++){await a.tick(1000);await a.tick(100);}assert.equal(a.videos.length,count);
        a.close();assert.equal(a.base.visible,true);
    } else if(mode==='isolation') {
        const a=create(),b=create();vm.runInContext(script,a.c);assert.equal(a.bridgeEvents.get('message').size,1);
        await a.apply();await b.apply();a.send(0,'stale');await a.tick(100);assert.equal(a.messages.at(-1).assetId,'one');
        a.close();assert(b.root());assert.equal(b.base.visible,false);b.close();assert(a.evicted.length>0);
    } else if(mode==='unsupported') {
        for(const options of [{unknown:true},{installed:false}]){const a=create(options);a.send();await a.tick(100);assert.equal(a.images.length,0);assert(a.base.visible);a.close();assert.equal(a.timers.size,0);}
    } else if(mode==='scene-change') {
        const a=create();await a.apply();const old=a.root();a.scene();await a.tick(100);
        assert(old.destroyed);a.images.at(-1).emit('loaded');await a.flush();assert(a.root());a.close();
    } else throw Error('unknown mode');
    process.stdout.write('OK '+mode);
} catch(error) {console.error(error);process.exitCode=1;} });
