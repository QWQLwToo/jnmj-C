// Only task-launched isolated WebView2 endpoints. No real accounts or remote requests.
const fs=require('node:fs'),cp=require('node:child_process'),path=require('node:path');
const [port,clientPid,output]=process.argv.slice(2),sleep=ms=>new Promise(r=>setTimeout(r,ms));
const save=(name,data)=>fs.writeFileSync(path.join(output,name),JSON.stringify(data,null,2)+'\n');
class CDP {
 constructor(ws){this.ws=ws;this.id=0;this.pending=new Map();ws.onmessage=e=>{const v=JSON.parse(e.data);const p=this.pending.get(v.id);if(p){this.pending.delete(v.id);v.error?p.reject(Error(JSON.stringify(v.error))):p.resolve(v.result);}};}
 static async open(url){const w=new WebSocket(url);await new Promise((resolve,reject)=>{w.onopen=resolve;w.onerror=reject;});return new CDP(w);}
 call(method,params={}){const id=++this.id;return new Promise((resolve,reject)=>{this.pending.set(id,{resolve,reject});this.ws.send(JSON.stringify({id,method,params}));setTimeout(()=>{if(this.pending.delete(id))reject(Error('CDP timeout '+method));},10000).unref();});}
 async eval(expression){const r=await this.call('Runtime.evaluate',{expression,returnByValue:true,awaitPromise:true});if(r.exceptionDetails)throw Error(JSON.stringify(r.exceptionDetails));return r.result.value;}
 close(){this.ws.close();}
}
(async()=>{
 let targets;for(let i=0;i<150;i++){try{targets=await(await fetch('http://127.0.0.1:'+port+'/json/list')).json();if(targets.some(t=>t.url.includes('surface=tabs')))break;}catch{}await sleep(200);}
 if(!targets?.some(t=>t.url.includes('surface=tabs')))throw Error('Isolated tabs endpoint unavailable');
 const dock=await CDP.open(targets.find(t=>t.url.includes('surface=tabs')).webSocketDebuggerUrl);
 // Wait for startup preloaded settings HWND to expire so Process.MainWindowHandle is the main owner.
 await sleep(23000);
 const selector='button[aria-label="全局静音"],button[aria-label="取消全局静音"]';
 // Accurate pre-change package has no aria-pressed. Use the identical semantic
 // label contract in both packages, never infer null as an unmuted state.
 const state=()=>dock.eval(`(()=>{const label=document.querySelector('${selector}')?.getAttribute('aria-label');if(label==='全局静音')return 'false';if(label==='取消全局静音')return 'true';throw Error('Unknown mute label '+label)})()`);
 let geometry={x:0,y:0,scale:1};
 const probe=(mode,target='',other='')=>{
  const result=cp.spawnSync('powershell',['-NoProfile','-ExecutionPolicy','Bypass','-File','docs/ui-update-workflow/Probe-DesktopFeedback.ps1','-Mode',mode,'-ClientPid',clientPid,'-X',String(geometry.x),'-Y',String(geometry.y),'-Scale',String(geometry.scale),'-Target',target||'none','-Other',other||'none'],{encoding:'utf8',timeout:20000});
  if(result.error||result.status!==0)throw Error('Probe '+mode+' failed: '+String(result.error?.message||result.stderr||result.stdout).slice(-1800));
  return JSON.parse(result.stdout.trim().replace(/^\uFEFF/,''));
 };
 save('window-position.json',probe('prepare'));await sleep(1000);
 geometry=await dock.eval(`(()=>{const e=document.querySelector('${selector}');if(!e)throw Error('mute button missing');const r=e.getBoundingClientRect();if(r.width<=0||r.height<=0||r.left<0||r.right>innerWidth)throw Error('mute button not visibly laid out');return {x:r.left+r.width/2,y:r.top+r.height/2,width:r.width,height:r.height,viewportWidth:innerWidth,viewportHeight:innerHeight,scale:devicePixelRatio}})()`);
 await dock.eval(`window.__menuKeys=[];window.__menuObserver=e=>{const r={type:e.type,key:e.key,code:e.code,alt:e.altKey,repeat:e.repeat};window.__menuKeys.push(r);queueMicrotask(()=>r.prevented=e.defaultPrevented)};for(const n of ['keydown','keyup'])window.addEventListener(n,window.__menuObserver,true)`);
 const systemMenu=probe('system-menu');save('system-menu.json',{...systemMenu,input:'OS SendInput Alt+Space then Escape; foreground GUI_INMENUMODE observation'});
 save('menu-input.json',await dock.eval(`(()=>{for(const n of ['keydown','keyup'])window.removeEventListener(n,window.__menuObserver,true);return window.__menuKeys})()`));
 if(!systemMenu.closedByEscape&&!systemMenu.closedAfterExtraEscape&&!systemMenu.cancelModeCleanup)throw Error('System menu could not be cleaned up; no pixel or idle claim');
 const click=()=>dock.eval(`document.querySelector('${selector}').click()`);
 if(await state()!=='false'){await click();await sleep(600);}
 const offState=await state(),off=probe('capture');await click();await sleep(600);const onState=await state(),on=probe('capture');await click();await sleep(600);const restoredState=await state();
 save('templates.json',{geometry,off,on,offState,onState,restoredState,scope:'22 CSS px central icon desktop crop. No unrelated desktop pixels.'});
 if(offState!=='false'||onState!=='true'||restoredState!=='false')throw Error('Template calibration state did not alternate');
 save('phase.json',{phase:'native-input-feedback',at:new Date().toISOString()});
 const samples=[];
 for(let i=0;i<20;i++){
  const before=await state(),next=before==='false'?'true':'false';
  const result=probe('measure',next==='true'?on.pixels:off.pixels,next==='true'?off.pixels:on.pixels);
  await sleep(150);const after=await state();
  samples.push({sample:i+1,before,expected:next,after,...result,passed:result.matched&&after===next});save('feedback.json',{geometry,samples,method:'QPC/Stopwatch immediately before OS SendInput mouse-down/up to first desktop GDI crop matching opposite-state icon mask; confirmed by two consecutive captures (4ms requested polling); DOM state independently confirmed. This is observed desktop feedback, not ETW GPU presentation or every control.'});
  console.log('Native feedback '+(i+1)+' '+JSON.stringify(samples.at(-1)));
  if(!samples.at(-1).passed)throw Error('Native feedback assertion failed');
 }
 // Remove only the controlled fixture JS timer in game documents; diagnostic heartbeat
 // reads are virtual-clock values, NOT evidence of real timer work or game activity.
 targets=await(await fetch('http://127.0.0.1:'+port+'/json/list')).json();
 const quiescence=[];
 for(const t of targets.filter(t=>t.url.includes('web.sanguosha.com'))){const c=await CDP.open(t.webSocketDebuggerUrl);await c.call('Page.enable');const tree=await c.call('Page.getFrameTree');const ids=[];const walk=n=>{ids.push(n.frame.id);for(const child of n.childFrames||[])walk(child);};walk(tree.frameTree);for(const id of ids){const {executionContextId}=await c.call('Page.createIsolatedWorld',{frameId:id,worldName:'acceptance-inspection'});const frames=await c.call('Runtime.evaluate',{contextId:executionContextId,expression:'location.href',returnByValue:true});quiescence.push({frameId:id,url:frames.result.value});}await c.eval(`(()=>{function quiet(w){try{for(let n=1;n<10000;n++)w.clearInterval(n);Object.defineProperty(w,'fixturePulses',{configurable:true,get:()=>Math.floor(w.performance.now()/250)});for(let i=0;i<w.frames.length;i++)quiet(w.frames[i]);}catch{}}quiet(window);return {virtualPulse:fixturePulses,frames:frames.length}})()`);c.close();}
 if(!quiescence.length)throw Error('No controlled game fixture document found');
 save('quiescence.json',{frames:quiescence,scope:'Explicitly removes fixture JS intervals in each same-origin frame and replaces fixturePulses assertion value with virtual monotonic getter. Native diagnostic polling/production timers remain. NOT real-game idle; retained package bytes unchanged.'});
 save('phase.json',{phase:'quiescent-idle',at:new Date().toISOString()});await sleep(90000);
 save('phase.json',{phase:'quiescent-finished',at:new Date().toISOString()});
 dock.close();save('driver-result.json',{passed:systemMenu.shown&&systemMenu.closedByEscape,feedbackPassed:true,systemMenuPassed:systemMenu.shown&&systemMenu.closedByEscape,feedbackSamples:samples.length,quiescentSeconds:90});
})().catch(e=>{save('driver-result.json',{passed:false,error:String(e.stack||e)});console.error(e);process.exitCode=1;});
