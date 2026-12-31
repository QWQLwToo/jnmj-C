const vm=require('node:vm'),assert=require('node:assert/strict');
let input='';process.stdin.on('data',x=>input+=x);process.stdin.on('end',async()=>{try{
 const {script,mode}=JSON.parse(input);
 function create(options={}){
  const timers=new Map(),listeners=new Map(),docEvents=new Map(),bridgeEvents=new Map(),images=[],videos=[],messages=[],bitmaps=[],clearedUrls=[],canceledUrls=[];let id=0,resolvePlay,now=1000;
  const on=(map,t,cb)=>{if(!map.has(t))map.set(t,new Set());map.get(t).add(cb);};
  const off=(map,t,cb)=>map.get(t)?.delete(cb),emit=(map,t,e={})=>[...(map.get(t)||[])].forEach(cb=>cb(e));
  const timer=(cb,delay,repeat=false)=>{timers.set(++id,{cb,delay,repeat});return id;};
  class Sprite{
   constructor(){this._children=[];this.visible=true;this.alpha=1;this._renderType=0;}
   customRender(){}set customRenderEnable(v){if(v)this._renderType|=1024;}_setRenderType(){}
   graphics={clear(){},drawTexture(){}};repaint(){}
   set videoElement(value){this._videoElement=value;this.plays=0;this.pauses=0;videos.push(this);}get videoElement(){return this._videoElement;}
   set play(fn){this._play=()=>{this.plays++;return fn();};}get play(){return this._play;}
   set pause(fn){this._pause=()=>{this.pauses++;return fn();};}get pause(){return this._pause;}
   emit(t){this.videoElement.emit(t);}
   size(width,height){Object.assign(this,{width,height});}pos(x,y){Object.assign(this,{x,y});}
   addChild(c){return this.addChildAt(c,this._children.length);}addChildAt(c,i){c.removeSelf();c.parent=this;this._children.splice(i,0,c);return c;}
   removeSelf(){if(this.parent)this.parent._children=this.parent._children.filter(x=>x!==this);this.parent=null;return this;}
   getChildIndex(c){return this._children.indexOf(c);}
   destroy(deep){this.destroyed=true;if(this.parent)this.parent._children=this.parent._children.filter(x=>x!==this);this.parent=null;if(deep)[...this._children].forEach(x=>x.destroy(true));this._children=[];}
  }
  class Image extends Sprite{
   constructor(){super();this.events=new Map();images.push(this);}on(t,_,cb){on(this.events,t,cb);}off(t,_,cb){off(this.events,t,cb);}
   set skin(url){this.url=url;}emit(t){if(t==='loaded')this.source={};emit(this.events,t);}
  }
  class Texture2D{
   constructor(width,height){Object.assign(this,{width,height});bitmaps.push(this);}loadImageSource(source){this.width=source.width;this.height=source.height;assert(this.width>0&&this.height>0);}
   _getSource(){return options.badTexture?null:{};}destroy(){this.destroyed=true;}
  }
  const createElement=()=>{const events=new Map();return{videoWidth:0,videoHeight:0,readyState:0,width:0,height:0,
   canPlayType:()=> 'probably',addEventListener:(t,cb)=>on(events,t,cb),removeEventListener:(t,cb)=>off(events,t,cb),load(){},removeAttribute(){},
   pause(){if(options.throwVideoPause)throw Error('pause');},
   requestVideoFrameCallback:cb=>timer(cb,16),cancelVideoFrameCallback:k=>timers.delete(k),
   play:()=>options.rejectPlay?Promise.reject(Error('codec')):options.deferPlay?new Promise(resolve=>resolvePlay=resolve):Promise.resolve(),
   emit(t){if(t==='loadeddata'){this.readyState=2;if(!options.noFrame){this.videoWidth=854;this.videoHeight=480;}}emit(events,t);}};};
  const stage=new Sprite();let scene,base;
  const newScene=()=>{scene=stage.addChild(new Sprite());scene.size(1600,900);
   Object.assign(scene,{SceneName:'ModeScene',initialized:true,topBar:new Sprite()});base=scene.addChild(new Sprite());scene.modeSceneAnimateView=base;};newScene();
  const c=vm.createContext({console,Date:class extends Date{static now(){return now;}},document:{hidden:false,createElement,addEventListener:(t,cb)=>on(docEvents,t,cb),removeEventListener:(t,cb)=>off(docEvents,t,cb)},
   addEventListener:(t,cb)=>on(listeners,t,cb),removeEventListener:(t,cb)=>off(listeners,t,cb),
   setTimeout:(cb,d)=>timer(cb,d),clearTimeout:k=>timers.delete(k),setInterval:(cb,d)=>timer(cb,d,true),clearInterval:k=>timers.delete(k),
   chrome:{webview:{postMessage:m=>messages.push(m),addEventListener:(t,cb)=>on(bridgeEvents,t,cb),removeEventListener:(t,cb)=>off(bridgeEvents,t,cb)}},
   __JND_REPORT_TOKEN:'t'.repeat(32),Laya:{stage,Sprite,Image,Video:class{constructor(){throw Error('legacy video must not be used');}},Texture2D,Texture:class{destroy(){}},TextureFormat:{R8G8B8A8:1},WarpMode:{Clamp:1},SpriteConst:{CUSTOM:1024},Rectangle:class{},loader:{clearRes:url=>clearedUrls.push(url),cancelLoadByUrl:url=>canceledUrls.push(url)}}});c.window=c;vm.runInContext(script,c);
  const flush=async()=>{for(let i=0;i<12;i++)await Promise.resolve();};
  const tick=async delay=>{now+=delay;for(const[k,t]of[...timers])if(t.delay===delay&&timers.has(k)){if(!t.repeat)timers.delete(k);t.cb();}await flush();};
  const send=(revision=1,asset='one',kind='image',visible=true,enabled=true)=>emit(bridgeEvents,'message',{data:{type:'jnd-lobby-background-config',documentToken:c.__JND_REPORT_TOKEN,revision,visible,enabled,
   asset:{id:asset,kind,width:1920,height:1080,contentType:kind==='video'?'video/mp4':'image/png',url:asset+'/media',poster:asset+'/poster'}}});
  const root=()=>scene._children.find(x=>x.name==='jnd-host-lobby-background');
  const apply=async(revision=1,asset='one',kind='image')=>{send(revision,asset,kind);await tick(50);images.at(-1).emit('loaded');await flush();};
  const render=before=>{before?.();if(stage._renderType&1024)stage.customRender();};
  const close=()=>{emit(listeners,'pagehide');assert.equal(timers.size,0);assert.equal(bridgeEvents.get('message').size,0);assert(base.visible);assert.equal(stage._renderType&1024,0);};
  return{c,options,get scene(){return scene;},get base(){return base;},stage,images,videos,bitmaps,clearedUrls,canceledUrls,messages,timers,send,tick,flush,root,apply,close,render,newScene,resolvePlay:()=>resolvePlay?.(),
   cache:()=>emit(listeners,'pagehide',{persisted:true}),show:()=>emit(listeners,'pageshow')};
 }
 if(mode==='scene'){
  const a=create();a.scene.SceneName='LoginScene';a.send();await a.tick(50);a.images.at(-1).emit('loaded');await a.flush();assert(!a.root());assert(a.base.visible);
  a.scene.SceneName='ModeScene';a.render();
  const r=a.root();assert(r);assert(!a.base.visible);assert.equal(r.mouseEnabled,false);assert.equal(r.mouseThrough,true);
  a.scene.size(800,1200);await a.tick(500);await a.tick(50);assert.equal(r.height,1200);assert.equal(r.width,800);
  a.base.visible=true;await a.tick(500);await a.tick(50);assert(!a.base.visible);
  a.scene.SceneName='GameScene';a.render();assert(!r.destroyed);assert(!r.parent);assert(!a.root());assert(a.base.visible);a.close();assert(r.destroyed);
 }else if(mode==='stage-pending'){
  const a=create();delete a.c.Laya.stage;await a.apply();assert(!a.root());assert(a.base.visible);
  a.c.Laya.stage=a.stage;await a.tick(500);await a.tick(50);assert(a.root());assert(!a.base.visible);a.close();
 }else if(mode==='transition'){
  const a=create();await a.apply();const r=a.root(),count=a.images.length;
  for(let i=0;i<120;i++){
   a.render(()=>{a.scene.visible=false;a.scene.isInAnimateOut=true;a.base.visible=true;});assert(a.base.visible);assert(!r.parent);
   a.render(()=>{a.scene.visible=true;a.scene.inOutStatus=1;a.scene.isInAnimateIn=true;a.base.visible=true;});
   assert.equal(a.root(),r);assert(!a.base.visible,'original background visible on first return frame');
   a.scene.inOutStatus=0;a.scene.isInAnimateOut=a.scene.isInAnimateIn=false;
  }
  assert.equal(a.images.length,count,'returning must not reload decoded assets');a.close();
 }else if(mode==='rebuild'){
  const a=create();await a.apply();const template=a.images[0],old=a.root();
  a.render(()=>{a.scene.destroy(true);a.newScene();a.scene.isInAnimateIn=true;});
  assert(old.destroyed);assert(!template.destroyed,'decoded source survives game-owned scene destruction');
  assert(a.root());assert(!a.base.visible);assert.equal(a.root()._children[0].source,template.source);
  const oldBase=a.base,replacement=a.scene.addChild(new a.c.Laya.Sprite());a.scene.modeSceneAnimateView=replacement;
  a.render();assert(oldBase.visible);assert(!replacement.visible);
  a.send(2,'one','image',true,false);assert(replacement.visible);assert(template.destroyed);a.close();
 }else if(mode==='probe-cycle'){
  const a=create(),duplicate=new a.c.Laya.Sprite(),scene=a.stage._children[0];duplicate._children.push(a.stage);
  a.stage._children=[...Array(700).fill(duplicate),scene];
  await a.apply();assert(a.root(),'cyclic/duplicate Laya nodes must not prevent finding the lobby');a.close();
 }else if(mode==='parent-cycle'){
  const a=create();a.scene.parent=a.scene;await a.apply();assert.equal(a.c.__JND_LOBBY_BACKGROUND.getDiagnostics().scene,null);assert(!a.root(),'cyclic parent chain must be rejected');a.close();
 }else if(mode==='render-chain'){
  const a=create();let calls=0;const original=function(){assert.equal(this,a.stage);calls++;return 7;};a.stage.customRender=original;a.stage.customRenderEnable=true;
  await a.apply();const callback=a.stage.customRender;assert.equal(callback.call(a.stage),7);assert.equal(calls,1);
  a.send(2,'one','image',true,false);assert.equal(a.stage.customRender,original);assert.equal(a.stage._renderType&1024,1024);
  a.stage._renderType=0;a.close();
 }else if(mode==='stale'){
  const a=create();a.send();await a.tick(50);const old=a.images.at(-1);a.send(2,'two');await a.tick(50);const current=a.images.at(-1);
  assert(a.canceledUrls.includes('one/media'));assert(a.clearedUrls.includes('one/media'));
  old.emit('loaded');await a.flush();assert(old.destroyed);assert(!a.root());current.emit('loaded');await a.flush();assert.equal(a.c.__JND_LOBBY_BACKGROUND.getDiagnostics().asset,'two');a.close();
 }else if(mode==='failure'){
  const a=create();await a.apply();const original=a.root();a.send(2,'two');await a.tick(50);a.images.at(-1).emit('error');await a.flush();
  assert.equal(a.root(),original);assert(!a.base.visible);const count=a.images.length;await a.tick(500);await a.tick(50);assert.equal(a.images.length,count);
  a.send(3,'two');await a.tick(50);a.images.at(-1).emit('loaded');await a.flush();assert(original.destroyed);a.send(4,'two','image',true,false);await a.tick(50);assert(!a.root());a.close();
 }else if(mode==='video'){
  const a=create();await a.apply(1,'movie','video');const v=a.videos.at(-1);v.emit('loadeddata');await a.flush();assert.equal(v.plays,1);await a.tick(16);assert.equal(a.messages.at(-1).state,'大厅动态背景');
  assert(v.videoElement.muted&&v.videoElement.loop);a.send(1,'movie','video',false);assert(v.pauses>0);await a.tick(30000);assert(v.destroyed);
  a.send(1,'movie','video',true);const fresh=a.videos.at(-1);assert.notEqual(fresh,v);fresh.emit('loadeddata');await a.flush();a.cache();assert(fresh.pauses>0);a.show();await a.flush();assert.equal(fresh.plays,2);a.close();assert(fresh.destroyed);
 }else if(mode==='video-scene'){
  const a=create();await a.apply(1,'movie','video');const v=a.videos.at(-1);v.emit('loadeddata');await a.flush();assert.equal(v.plays,1);
  a.render(()=>a.scene.visible=false);assert(v.pauses>0);await a.tick(30000);assert(v.destroyed);
  a.render(()=>a.scene.visible=true);const fresh=a.videos.at(-1);assert.notEqual(fresh,v);assert(a.root()._children[0].visible);
  fresh.emit('loadeddata');await a.flush();assert.equal(fresh.plays,1);assert(!a.base.visible);a.close();
 }else if(mode==='video-frame'){
  const a=create({throwVideoPause:true});await a.apply(1,'movie','video');const v=a.videos.at(-1);assert(a.root()._children[0].visible);assert(!v.visible);
  v.emit('loadeddata');await a.flush();assert(a.root()._children[0].visible,'play completion alone cannot hide the poster');assert.equal(a.bitmaps.length,0,'wait for a decoded frame before uploading');await a.tick(16);assert(!a.root()._children[0].visible);assert(v.visible);
  const first=a.bitmaps.at(-1);assert.equal(first.width,854);assert.equal(first.height,480);assert.equal(first.wrapModeU,1);assert.equal(first.wrapModeV,1);
  v.videoElement.videoWidth=1280;v.videoElement.videoHeight=720;await a.tick(16);await a.tick(16);
  assert(first.destroyed);assert.equal(a.bitmaps.at(-1).width,1280);a.close();assert(a.bitmaps.every(b=>b.destroyed));
 }else if(mode==='video-no-frame'||mode==='video-texture-failure'){
  const a=create({noFrame:mode==='video-no-frame',badTexture:mode==='video-texture-failure'});await a.apply(1,'movie','video');const v=a.videos.at(-1);
  v.emit('loadeddata');await a.flush();await a.tick(16);assert(a.root()._children[0].visible,'poster must stay until a valid texture is ready');
  if(mode==='video-no-frame'){assert(!v.destroyed);await a.tick(15000);}assert(v.destroyed);assert(a.root()._children[0].visible);assert.equal(a.messages.at(-1).state,'大厅静态封面');a.close();
 }else if(mode==='video-failure'){
  const a=create({rejectPlay:true});await a.apply(1,'movie','video');const v=a.videos.at(-1);v.emit('loadeddata');await a.flush();assert(v.destroyed);assert(a.root()._children[0].visible);assert.equal(a.messages.at(-1).state,'大厅静态封面');a.close();
 }else if(mode==='video-stale'){
  const a=create({deferPlay:true});await a.apply(1,'movie','video');const v=a.videos.at(-1);v.emit('loadeddata');await a.flush();const finish=a.resolvePlay;
  a.send(1,'movie','video',false);await a.tick(30000);assert(v.destroyed);a.send(1,'movie','video',true);finish();await a.flush();assert(a.root()._children[0].visible,'old playback promise cannot hide a new poster');a.close();
 }else if(mode==='isolation'){
  const a=create(),b=create();await a.apply();await b.apply();a.close();assert(b.root());assert(!b.base.visible);b.close();
 }else throw Error(mode);
 process.stdout.write('OK '+mode);
}catch(error){console.error(error);process.exitCode=1;}});
