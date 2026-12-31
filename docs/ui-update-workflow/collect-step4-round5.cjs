// Allowlisted acceptance evidence only. Existing observations are never overwritten.
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const base='docs/ui-update-workflow',out=base+'/evidence/step4-round5';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const git=(...a)=>cp.execFileSync('git',a,{encoding:'utf8',stdio:['ignore','pipe','ignore']}).trimEnd();
const median=a=>{a=a.filter(Number.isFinite).sort((a,b)=>a-b);return a.length?(a[Math.floor((a.length-1)/2)]+a[Math.ceil((a.length-1)/2)])/2:null;};
const percentile=(a,p)=>{a=a.filter(Number.isFinite).sort((a,b)=>a-b);return a.length?a[Math.ceil(a.length*p)-1]:null;};
const before=base+'/evidence/step4-round4/native/ui-step4-supplement-r4-retest-lifecycle1';
const lifecycle='artifacts/ui-step4-supplement-round5-accept-lifecycle',update='artifacts/ui-step3-step4-round5-accept-exit';
function metrics(samples,events){
 const phases={};
 for(const phase of [...new Set(samples.map(s=>s.phase))]){
  const all=samples.filter(s=>s.phase===phase),start=all[0].elapsedMs,end=all.at(-1).elapsedMs,a=all.filter(s=>s.elapsedMs>=start+2000&&s.elapsedMs<=end-2000);
  phases[phase]={samples:a.length,privateMiBMedian:median(a.map(s=>s.privateBytes/1048576)),workingSetMiBMedian:median(a.map(s=>s.workingSetBytes/1048576)),cpuOneCorePercent:a.length?100*a.reduce((n,s)=>n+s.cpuDeltaMs,0)/a.reduce((n,s)=>n+s.intervalMs,0):null,processCountMedian:median(a.map(s=>s.processCount))};
 }
 const cycles=events.filter(e=>e.phase==='cycle').map(e=>e.data.elapsedMs);
 return {phases,cycleCommandMs:{samples:cycles.length,p50:median(cycles),p95:percentile(cycles,.95),max:cycles.length?Math.max(...cycles):null},recovery:events.filter(e=>e.phase.startsWith('recovered-'))};
}
function verify(){
 const input=read(out+'/inputs.json');for(const f of input.current)assert.equal(hash(f.path),f.sha256);for(const f of input.copied){assert.equal(hash(out+'/'+f.target),f.sha256);assert.equal(hash(f.source),f.sha256);}for(const f of input.history)assert.equal(hash(f.path),f.sha256);
 const b=read(out+'/browser/basic.json'),i=read(out+'/browser/icons.json'),n=read(out+'/native-summary.json'),s=read(out+'/safety.json');
 assert.equal(b.results.length,5);assert.equal(i.results.length,3);assert(b.results.concat(i.results).every(r=>r.status==='passed'));assert.equal(b.errors.length+i.errors.length,0);
 for(const r of n){assert.equal(r.passed,r.exitCode===0&&r.marker&&(!r.mainRequired||r.terminalValid));}
 const perf=read(out+'/diagnostic-comparison.json');assert.deepEqual(perf.before,metrics(read(before+'/samples.json'),read(before+'/report/supplemental.json')));assert.deepEqual(perf.after,metrics(read(out+'/native/lifecycle/samples.json'),read(out+'/native/lifecycle/report/supplemental.json')));
 assert.equal(s.sourceFiles,268);assert.equal(s.statusEntries,473);assert(s.statusUnchanged);assert.deepEqual(s.mismatches,[]);assert.deepEqual(s.remainingTaskClients,[]);assert.equal(s.productDiff,'');
 const counts=read(out+'/counts.json');assert.equal(counts.allFourGoalsComplete,false);assert.equal(counts.nativePassed,n.filter(r=>r.passed).length);assert.equal(counts.nativeNotPassed,n.filter(r=>!r.passed).length);
 let links=0;for(const m of fs.readFileSync(base+'/STEP4-ROUND5.md','utf8').matchAll(/\]\(([^)]+)\)/g)){if(!/^https?:/.test(m[1])){assert(fs.existsSync(path.resolve(base,m[1])));links++;}}
 console.log(JSON.stringify({verified:true,copiedHashes:input.copied.length,currentHashes:input.current.length,historyHashes:input.history.length,documentLinks:links,...counts}));
}
if(process.argv.includes('--verify')){verify();process.exit(0);}
if(fs.existsSync(out)&&fs.readdirSync(out).some(f=>f!=='.gitattributes'))throw Error('Preserve existing collection; use --verify.');
const write=(p,v)=>{fs.mkdirSync(path.dirname(out+'/'+p),{recursive:true});fs.writeFileSync(out+'/'+p,JSON.stringify(v,null,2)+'\n');};
const copied=[],copy=(source,target)=>{if(!fs.existsSync(source))return;fs.mkdirSync(path.dirname(out+'/'+target),{recursive:true});fs.copyFileSync(source,out+'/'+target);copied.push({source,target,sha256:hash(source)});};
const summary=[];
for(const [name,root] of [['lifecycle',lifecycle],['update-exit',update]]){
 for(const f of ['identity.json','launch-result.json','exit-observation.json','samples.json','report/result.txt','report/checkpoints.txt','report/supplemental.json','report/foreground-preparation.json','report/foreground.json','report/native-timeout.json','report/terminal-state.json','report/close-command-awaiting.txt','report/close-command-resumed.txt'])copy(root+'/'+f,'native/'+name+'/'+f);
 const l=read(root+'/launch-result.json'),text=fs.readFileSync(root+'/report/result.txt','utf8'),marker=text.split(/\r?\n/).some(s=>/^(HERO_SETTINGS_PASSED|UPDATE_WINDOW_PASSED)$/.test(s)),mainRequired=name==='update-exit',terminal=fs.existsSync(root+'/report/terminal-state.json')?read(root+'/report/terminal-state.json'):null,external=fs.existsSync(root+'/exit-observation.json')?read(root+'/exit-observation.json'):null;
 const terminalValid=!!(terminal&&external&&terminal.source==='last-main.Closed'&&terminal.phase==='stopped'&&terminal.liveMainWindows===0&&!terminal.busy&&terminal.workCompleted&&terminal.activeDownloads===0&&terminal.downloads===terminal.retiredDownloads&&terminal.updateClosed&&terminal.updateOwnerReleased&&!terminal.updateHwndExists&&external.terminalValid&&external.clientExited&&external.launcherExited&&!external.updateHwndExists&&external.updateHwndOwnerPid===0&&external.exitCode===0&&external.clientPid===terminal.processId);
 summary.push({name,exitCode:l.exitCode,marker,mainRequired,terminalValid,passed:l.exitCode===0&&marker&&(!mainRequired||terminalValid),terminal,external,resultTail:text.split(/\r?\n/).slice(-9)});
}
copy('artifacts/ui-step4-r4-round5-accept/result.json','browser/basic.json');copy('artifacts/ui-step3-r5-icons-step4-accept/result.json','browser/icons.json');
for(const f of ['collapsed.png','expanded.png','drawer.png','menu.png'])copy('artifacts/ui-step3-r5-icons-step4-accept/'+f,'browser/'+f);
copy('artifacts/ui-step4-round5-runs.json','runs.json');
copy('artifacts/ui-step4-supplement-round5-accept-debug/build-identity.json','debug-build-identity.json');
copy(base+'/evidence/step3-round5/build-identity.json','update-build-identity.json');
for(const file of ['debug-build-identity.json','update-build-identity.json'])for(const s of read(out+'/'+file).sources)assert.equal(hash(s.path),s.sha256.toUpperCase());
write('native-summary.json',summary);
write('browser-observation.json',{method:'Kettu browser_navigate',url:'http://127.0.0.1:5189/interaction-fixture.html?surface=settings',status:200,observed:'Settings title bar, nine named categories, search, content and footer present. Explicit development memory host; not native default-size certification.'});
const b=read(out+'/browser/basic.json'),icons=read(out+'/browser/icons.json'),events=read(lifecycle+'/report/supplemental.json');
write('counts.json',{basicPassed:b.results.filter(r=>r.status==='passed').length,iconPassed:icons.results.filter(r=>r.status==='passed').length,browserErrors:b.errors.length+icons.errors.length,nativeRuns:summary.length,nativePassed:summary.filter(r=>r.passed).length,nativeNotPassed:summary.filter(r=>!r.passed).length,cycles:events.filter(e=>e.phase==='cycle').length,newStandardPairedPerformance:false,all172Accepted:false,allFourGoalsComplete:false});
write('diagnostic-comparison.json',{classification:'One before/after Debug lifecycle diagnostic on comparable47.38GiB NOT16GB; no GC/Trim. Same sampler and phase method, edge2s excluded, actual intervals. Not standard Release/true game idle/physical input-to-frame latency; foreground/system load not controlled. Earlier failed recovery remains failed.',beforeIdentity:read(before+'/identity.json'),afterIdentity:read(lifecycle+'/identity.json'),before:metrics(read(before+'/samples.json'),read(before+'/report/supplemental.json')),after:metrics(read(lifecycle+'/samples.json'),events)});
const snapshot=read(base+'/evidence/source-snapshot.json'),status=git('-c','core.quotepath=false','-C',snapshot.root,'status','--short','--untracked-files=all').split(/\r?\n/).filter(Boolean);
const remaining=cp.execFileSync('powershell',['-NoProfile','-Command','$taskRoot='+JSON.stringify(path.resolve('.'))+';ConvertTo-Json -InputObject @(Get-CimInstance Win32_Process -Filter "Name=\'Jinnangdai.Client.exe\' OR Name=\'Jinnangdai.exe\'"|Where-Object{$_.ExecutablePath -like ($taskRoot+\'*\')}|Select-Object ProcessId,Name)'],{encoding:'utf8'}).trim();
write('safety.json',{originalRoot:snapshot.root,sourceFiles:snapshot.sourceFiles.length,mismatches:snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toUpperCase()).map(f=>f.path),statusEntries:status.length,statusUnchanged:JSON.stringify(status.sort())===JSON.stringify(snapshot.status.slice().sort()),remainingTaskClients:remaining?JSON.parse(remaining):[],productDiff:git('diff','6e7ea92','--','src-ui','src-csharp'),scope:'Read/test only. No original checkout edits, version bump, trust/certificate changes, upload, production install, push or release.'});
write('scope.json',{date:'2026-12-08',timezone:'Asia/Singapore',start:git('rev-parse','HEAD'),scope:'User-requested reduced basic smoke plus previous cache-release failure, current icons/sidebar and one direct coordinated-exit path. No expanded matrix or performance long run.',newUiRequest:'Default settings-window proportions should follow the supplied screenshot, keeping right content appropriately sized. User asks no sidebar icon, title-bar icon sufficient; asked whether this means only duplicate app logo or also category icons. No product changes in acceptance step; return to UI implementation.',version:'Future1.0.5 original checkout target; layouts tested remain1.0.4. No final1.0.5 artifact or release certification.',unverified:['Full172 controls/1376 combinations','All OS menus/focus/DPI/reduced motion/multi-monitor','16GB machine/current standard Release paired performance','Product-publisher package and actual isolated installation/UAC/locking/migration/rollback/restart'],historicalFailuresRetained:true});
write('inputs.json',{current:['Run-Step4Round5.ps1','collect-step4-round5.cjs'].map(p=>base+'/'+p).concat(['docs/ui-update-workflow/test-step4-basic.cjs','docs/ui-update-workflow/test-step3-round5-icons.cjs','docs/ui-update-workflow/Run-SupplementalNative.ps1','docs/ui-update-workflow/Run-UpdateWindowNative.ps1']).map(p=>({path:p,sha256:hash(p)})),copied,history:[before+'/samples.json',before+'/report/supplemental.json',base+'/STEP2-ROUND5.md',base+'/STEP3-ROUND5.md',base+'/evidence/step3-round5/native-summary.json',base+'/evidence/step3-round5/standard-build.json',base+'/evidence/step4-round3/performance.json'].map(p=>({path:p,sha256:hash(p)}))});
const rows=[['id','operation','expected','actual','status','evidence']];
for(const [index,r] of b.results.concat(icons.results).entries())rows.push(['B'+(index+1),r.name,'限定断言全部满足，无页面脚本异常',r.error||'真实React+明确内存宿主；全部限定断言满足',r.status==='passed'?'通过（组件）':'失败',index<5?'evidence/step4-round5/browser/basic.json':'evidence/step4-round5/browser/icons.json']);
for(const r of summary)rows.push([r.name,r.name==='lifecycle'?'2×50次开关/重复5次/分类Enter及Tab；每组自然60秒':'直启；真实设置与顶部入口；隐藏恢复；取消重试；显式退出','marker及exit0；更新须真实Closed和外部退出终态',JSON.stringify(r),r.passed?'通过（限定原生场）':'未通过','evidence/step4-round5/native-summary.json']);
rows.push(['deferred','原始全部范围/当前标准Release性能/真实安装/1.0.5最终包','取得各自实际证据后方可通过','用户缩减范围；未测试，不改为通过','未验证','STEP4-ROUND5.md']);
fs.writeFileSync(base+'/step4-round5-acceptance.csv',rows.map(r=>r.map(v=>'"'+String(v).replaceAll('"','""')+'"').join(',')).join('\n')+'\n');
console.log(JSON.stringify(read(out+'/counts.json')));
