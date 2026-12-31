// Focused acceptance only. Preserve old failures and allowlist all collected data.
const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const base='docs/ui-update-workflow',out=base+'/evidence/step4-round8',parent='47759d8';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const git=(...a)=>cp.execFileSync('git',a,{encoding:'utf8',stdio:['ignore','pipe','ignore']}).trimEnd();
const ps=c=>cp.execFileSync('powershell',['-NoProfile','-Command',c],{encoding:'utf8'}).trim();
const median=a=>{a=[...a].sort((a,b)=>a-b);return a.length?(a[Math.floor((a.length-1)/2)]+a[Math.ceil((a.length-1)/2)])/2:null;};
const percentile=(a,p)=>{a=[...a].sort((a,b)=>a-b);return a.length?a[Math.ceil(a.length*p)-1]:null;};
function terminalValid(t,e){return !!(t&&e&&t.source==='last-main.Closed'&&t.liveMainWindows===0&&t.phase==='stopped'&&!t.busy&&t.workCompleted&&t.activeDownloads===0&&t.downloads===t.retiredDownloads&&t.updateOwnerReleased&&t.updateClosed&&!t.updateHwndExists&&e.source==='external-after-WaitForExit'&&e.terminalValid&&e.clientExited&&e.launcherExited&&e.exitCode===0&&!e.updateHwndExists&&e.updateHwndOwnerPid===0&&e.clientPid===t.processId);}
function native(label){
  const root=out+'/native/'+label,l=read(root+'/launch-result.json'),t=read(root+'/report/terminal-state.json'),e=read(root+'/exit-observation.json');
  const marker=fs.readFileSync(root+'/report/result.txt','utf8').split(/\r?\n/).includes('UPDATE_WINDOW_PASSED');
  const trace=fs.readFileSync(root+'/report/activation-trace.jsonl','utf8').trim().split(/\r?\n/).map(JSON.parse);
  const clientPid=label==='launcher'?read(root+'/launcher-child.json').pid:l.pid;
  trace.forEach((r,i)=>{assert.equal(r.sequence,i+1);assert.equal(r.processId,clientPid);if(i)assert(r.ticks>=trace[i-1].ticks);});
  const preconditions=trace.filter(r=>r.stage==='input.update-entry.precondition'),commands=trace.filter(r=>r.stage==='update.command.received');
  const chains=commands.map(command=>{
    const before=trace.slice(0,command.sequence-1),after=trace.slice(command.sequence);
    const choose=before.findLast(r=>r.stage==='menu.choose.received'),decision=after.find(r=>r.stage==='update.show.source-decision');
    const shown=after.find(r=>r.stage==='update.show.after'),inputReturn=after.find(r=>r.stage==='input.update-entry.after');
    const detach=after.find(r=>r.stage==='menu.detach.after'&&r.hwnd===command.source);
    assert(choose.sequence<command.sequence&&decision.sequence<shown.sequence&&shown.sequence<inputReturn.sequence&&shown.sequence<detach.sequence);
    assert(command.sourceExists&&command.sourceVisible&&command.foreground===command.source&&choose.hwnd===command.source);
    assert.equal(decision.detail,'transfer=True');assert(shown.visible&&shown.exists&&shown.foreground===shown.hwnd&&shown.hwnd===t.updateHwnd);
    assert.equal(inputReturn.foreground,shown.hwnd);assert.equal(detach.visible,false);
    return {command:command.sequence,shown:shown.sequence,detach:detach.sequence,menu:command.source,update:shown.hwnd};
  });
  for(const r of preconditions){assert.match(r.detail,/interactive=True/);assert(r.exists&&r.visible&&r.foreground===r.hwnd);}
  for(const name of ['settings','top']){const a=read(root+'/report/'+name+'-activation.json');assert.equal(a.length,3);for(const r of a)assert.equal(r.foregroundAfterClick,t.updateHwnd);}
  return {label,scope:label==='direct'?'Inherited step3-round8 current-byte direct run; not rerun here':'New single launcher run; no retry',clientSha256:l.clientSha256,exitCode:l.exitCode,marker,terminalValid:terminalValid(t,e),passed:l.exitCode===0&&marker&&terminalValid(t,e),preconditions:preconditions.length,chains,terminal:t,external:e};
}
function performance(label){
  const root=out+'/performance/'+label,env=read(root+'/environment.json'),run=read(root+'/run-1/run.json'),a=read(root+'/run-1/samples.json');
  const kept=a.filter(s=>s.elapsedMs>=10000&&s.elapsedMs<=a.at(-1).elapsedMs-2000),interval=kept.reduce((n,s)=>n+s.intervalMs,0),probes=kept.filter(s=>typeof s.wmNullMs==='number');
  const rolePrivate=role=>median(kept.map(s=>(s.members||[]).filter(m=>m.role===role).reduce((n,m)=>n+m.privateBytes/1048576,0)));
  return {physicalGiB:env.physicalBytes/1073741824,rounds:env.rounds,seconds:env.seconds,samples:a.length,retainedSamples:kept.length,exitCode:run.exitCode,passed:run.result?.passed,
    optionalSettingsAbsentAtHandoff:run.result?.optionalSettingsAbsentAtHandoff??null,startupMs:run.result?.startupMs,privateMiB:median(kept.map(s=>s.privateBytes/1048576)),workingSetMiB:median(kept.map(s=>s.workingSetBytes/1048576)),
    processCount:median(kept.map(s=>s.processCount)),cpuOneCorePercent:100*kept.reduce((n,s)=>n+s.cpuDeltaMs,0)/interval,gpuPrivateMiB:rolePrivate('gpu-process'),rendererPrivateMiB:rolePrivate('renderer'),
    rendererCount:median(kept.map(s=>(s.members||[]).filter(m=>m.role==='renderer').length)),wmNullP50Ms:median(probes.map(s=>s.wmNullMs)),wmNullP95Ms:percentile(probes.map(s=>s.wmNullMs),.95),unresponsive:probes.filter(s=>!s.responsive).length};
}
if(!process.argv.includes('--verify')){
  assert(!fs.existsSync(out+'/inputs.json'),'Preserve sealed collection; use --verify');
  const copied=[],write=(p,v)=>{fs.mkdirSync(path.dirname(out+'/'+p),{recursive:true});fs.writeFileSync(out+'/'+p,JSON.stringify(v,null,2)+'\n');};
  const copy=(source,target)=>{if(!fs.existsSync(source))return;fs.mkdirSync(path.dirname(out+'/'+target),{recursive:true});fs.copyFileSync(source,out+'/'+target);copied.push({source,target,sha256:hash(source)});};
  for(const [label,root]of [['direct',base+'/evidence/step3-round8/native'],['launcher','artifacts/ui-step3-step4-r8-launcher-exit']])for(const f of ['launch-result.json','launcher-child.json','exit-observation.json','report/result.txt','report/checkpoints.txt','report/activation-trace.jsonl','report/foreground-preparation.json','report/foreground.json','report/settings-activation.json','report/top-activation.json','report/top-precondition.json','report/terminal-state.json','report/close-command-awaiting.txt'])copy(root+'/'+f,'native/'+label+'/'+f);
  copy('artifacts/ui-step4-round8-runs.json','runs.json');
  for(const label of ['before','after'])for(const f of ['environment.json','run-1/run.json','run-1/samples.json','run-1/data/diagnostic-result.json'])copy('artifacts/ui-step4-round8-performance/'+label+'/'+f,'performance/'+label+'/'+f);
  for(const [label,pkg]of [['fixture','artifacts/ui-step3-r8-fixture'],['standard','artifacts/ui-step3-step2-r7-standard']])copy(pkg+'/build-identity.json','build/'+label+'-identity.json');
  const ns=['direct','launcher'].map(native),before=performance('before'),after=performance('after');write('native-summary.json',ns);
  const deltaPrivate=after.privateMiB-before.privateMiB,budget=Math.max(30,before.privateMiB*.05),deltaCpu=after.cpuOneCorePercent-before.cpuOneCorePercent;
  write('performance.json',{method:'Same >=10s to last sample minus2s window as rounds3/7; Private/WS medians and actual-interval weighted one-core CPU; WM_NULL nearest-rank p95. 1x30s requested per package, fresh data, same runtime/GPU/tab/heartbeat. No trim/GC or simultaneous build/browser/native automation.',
    scope:'Reduced single-run memory follow-up on47.38GiB NOT16GB; external load uncontrolled. Not stable game idle, visible-frame latency, full original3x30s/300s gate or release approval.',before,after,
    delta:{privateMiB:deltaPrivate,privatePercent:100*deltaPrivate/before.privateMiB,workingSetMiB:after.workingSetMiB-before.workingSetMiB,cpuPercentagePoints:deltaCpu},
    reference:{privateBudgetMiB:budget,singleRunMemoryWithinBudget:deltaPrivate<=budget,singleRunCpuWithinPoint5:deltaCpu<=.5},originalPerformanceGateAccepted:false});
  const snap=read(base+'/evidence/source-snapshot.json'),status=git('-c','core.quotePath=false','-C',snap.root,'status','--porcelain=v1','-uall').split(/\r?\n/).filter(Boolean);
  const processes=ps('$taskRoot='+JSON.stringify(path.resolve('.'))+';ConvertTo-Json -InputObject @(Get-CimInstance Win32_Process -Filter "Name=\'Jinnangdai.Client.exe\' OR Name=\'Jinnangdai.exe\'"|Where-Object{$_.ExecutablePath -like ($taskRoot+\'*\')}|Select-Object ProcessId,ExecutablePath)');
  write('safety.json',{at:new Date().toISOString(),originalRoot:snap.root,sourceFiles:snap.sourceFiles.length,statusEntries:status.length,mismatches:snap.sourceFiles.filter(f=>!fs.existsSync(path.join(snap.root,f.path))||hash(path.join(snap.root,f.path))!==f.sha256.toUpperCase()).map(f=>f.path),
    statusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snap.status].sort()),remainingTaskClients:JSON.parse(processes),productDiff:git('diff',parent,'--','src-csharp','src-ui','version.props','Directory.Build.props'),branch:git('branch','--show-current'),powerSchemeObservedAfterRuns:ps('powercfg /getactivescheme'),
    scope:'No product edits, unrelated-client operation, original overwrite, purchase, certificate import, candidate execution, production installation, upload, publication, merge, push or version bump.'});
  const files=['Run-Step4Round8.ps1','collect-step4-round8.cjs','Measure-Baseline.ps1','Run-UpdateWindowNative.ps1','STEP2-ROUND7.md','STEP3-ROUND8.md','STEP4-ROUND7.md',
    'evidence/step2-round7/performance.json','evidence/step2-round7/tests/step2-round7.trx','evidence/step2-round7/native/intent/report/supplemental.json','evidence/step2-round7/native/intent/report/result.txt',
    'evidence/step3-round8/inputs.json','evidence/step3-round8/standard-check.json','evidence/step4-round6/browser/basic.json','evidence/step4-round7/native-summary.json',
    'evidence/step3-round2/official-references.json','evidence/step3-round6/native/ui-step3-r6-final-signed/report/signed-fixture.json'].map(f=>base+'/'+f);
  if(fs.existsSync(out+'/browser-check.json'))files.push(out+'/browser-check.json');
  write('inputs.json',{sourceHead:git('rev-parse','HEAD'),parentCommit:git('rev-parse',parent),files:files.map(p=>({path:p,sha256:hash(p)})),copied,
    newNativeRuns:1,inheritedCurrentByteDirectRuns:1,oldFailuresRetained:true,allFourGoalsComplete:false,releaseApproved:false});
}
const i=read(out+'/inputs.json');for(const f of i.files)assert.equal(hash(f.path),f.sha256,f.path);for(const f of i.copied){assert.equal(hash(f.source),f.sha256,f.source);assert.equal(hash(out+'/'+f.target),f.sha256,f.target);}
const ns=read(out+'/native-summary.json');assert.deepEqual(ns,['direct','launcher'].map(native));assert(ns.every(r=>r.passed&&r.preconditions===6&&r.chains.length===3));assert.equal(ns[0].clientSha256,ns[1].clientSha256);
for(const [label,pkg]of [['fixture','artifacts/ui-step3-r8-fixture'],['standard','artifacts/ui-step3-step2-r7-standard']]){const identity=read(out+'/build/'+label+'-identity.json');assert.equal(identity.clientSha256,hash(pkg+'/Jinnangdai.Client.dll'));for(const f of identity.sources)assert.equal(hash(f.path),f.sha256,f.path);}
const runs=read(out+'/runs.json');assert.equal(runs.length,3);assert(runs.every(r=>r.exitCode===0));
const p=read(out+'/performance.json');for(const label of ['before','after']){assert.deepEqual(p[label],performance(label));assert(p[label].retainedSamples>5&&p[label].passed&&p[label].exitCode===0);}
assert.equal(p.delta.privateMiB,p.after.privateMiB-p.before.privateMiB);assert.equal(p.reference.privateBudgetMiB,Math.max(30,p.before.privateMiB*.05));assert.equal(p.reference.singleRunMemoryWithinBudget,p.delta.privateMiB<=p.reference.privateBudgetMiB);assert.equal(p.originalPerformanceGateAccepted,false);
const s=read(out+'/safety.json');assert.equal(s.sourceFiles,268);assert.equal(s.statusEntries,473);assert(s.statusUnchanged);assert.deepEqual(s.mismatches,[]);assert.deepEqual(s.remainingTaskClients,[]);assert.equal(s.productDiff,'');assert.equal(i.allFourGoalsComplete,false);assert.equal(i.releaseApproved,false);
let browserPassed=null;if(fs.existsSync(out+'/browser-check.json')){const b=read(out+'/browser-check.json'),v=typeof b.layout.value==='string'?JSON.parse(b.layout.value):b.layout.value;assert.equal(v.sidebarAppLogos,0);assert.equal(v.categoryIcons,9);assert.equal(v.titlebarLogos,1);assert.equal(v.mainWidth,880);assert.equal(v.bodyWidth,1120);assert.equal(b.console.messages.filter(m=>m.level==='error').length,0);browserPassed=true;}
let links=0;if(fs.existsSync(base+'/STEP4-ROUND8.md'))for(const m of fs.readFileSync(base+'/STEP4-ROUND8.md','utf8').matchAll(/\]\(([^)]+)\)/g))if(!/^https?:/.test(m[1])){assert(fs.existsSync(path.resolve(base,m[1])),m[1]);links++;}
console.log(JSON.stringify({verified:true,hashedInputs:i.files.length,rawCopies:i.copied.length,newNativePassed:1,inheritedCurrentByteDirectPassed:1,currentBytePairPassed:true,pairIsAcrossStepsNotSimultaneous:true,performance:p,browserPassed,links,allFourGoalsComplete:false,releaseApproved:false}));
