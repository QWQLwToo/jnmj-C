// Allowlist only: do not copy profiles, payloads, certificates, binaries or full app logs.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process');
const base='docs/ui-update-workflow',out=base+'/evidence/step4-supplement';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const git=(...args)=>cp.execFileSync('git',args,{encoding:'utf8'}).trimEnd();
const write=(name,data)=>{fs.mkdirSync(path.dirname(out+'/'+name),{recursive:true});fs.writeFileSync(out+'/'+name,JSON.stringify(data,null,2)+'\n');};
const copies=[];const copy=(from,to)=>{fs.mkdirSync(path.dirname(out+'/'+to),{recursive:true});fs.copyFileSync(from,out+'/'+to);copies.push({source:from,target:to,sha256:hash(from)});};
const median=a=>{a=[...a].sort((a,b)=>a-b);return a.length?(a.length%2?a[a.length>>1]:(a[a.length/2-1]+a[a.length/2])/2):null;};
const percentile=(a,q)=>[...a].sort((a,b)=>a-b)[Math.ceil(a.length*q)-1]??null;
function stats(a){return {samples:a.length,privateMiB:median(a.map(s=>s.privateBytes/1048576)),workingSetMiB:median(a.map(s=>s.workingSetBytes/1048576)),sampledPrivatePeakMiB:a.length?Math.max(...a.map(s=>s.privateBytes/1048576)):null,sampledWorkingSetPeakMiB:a.length?Math.max(...a.map(s=>s.workingSetBytes/1048576)):null,processes:median(a.map(s=>s.processCount)),handles:median(a.map(s=>s.members.reduce((n,m)=>n+m.handles,0))),cpuOneCorePercent:100*a.reduce((n,s)=>n+s.cpuDeltaMs,0)/a.reduce((n,s)=>n+s.intervalMs,0)};}
const runs=[];
for(const name of fs.readdirSync('artifacts').filter(n=>/^ui-step4-supplement-(lifecycle\d+|update\d+|feedback-(before|after)\d+)$/.test(n)).sort()){
 const p='artifacts/'+name;if(!fs.existsSync(p+'/identity.json')||!fs.existsSync(p+'/samples.json'))continue;
 const identity=read(p+'/identity.json'),launch=fs.existsSync(p+'/launch-result.json')?read(p+'/launch-result.json'):{mode:read(p+'/identity.json').mode,passed:false,exitCode:null,incomplete:true,reason:'Runner threw before persisting launch result (driver still running); no exit code inferred. Preserved raw samples/identity only.'},samples=read(p+'/samples.json');
 const files=[];
 for(const f of ['identity.json','launch-result.json','samples.json','diagnostic-result.json','report/result.txt','report/checkpoints.txt','report/supplemental.json','report/keyboard-failure.json','report/phases.json','report/system-menu.json','report/menu-input.json','report/window-position.json','report/templates.json','report/feedback.json','report/quiescence.json','report/driver-result.json','report/driver-result-initial.json'])if(fs.existsSync(p+'/'+f)){copy(p+'/'+f,'runs/'+name+'/'+f);files.push(f);}
 const phases={};
 for(const phase of [...new Set(samples.map(s=>s.phase))]){
  const group=samples.filter(s=>s.phase===phase);const start=group[0]?.elapsedMs,end=group.at(-1)?.elapsedMs;
  // Exclude phase transition intervals and first2s/last2s from aggregate metrics.
  const steady=group.filter(s=>s.elapsedMs>=start+2000&&s.elapsedMs<=end-2000);
  phases[phase]={...stats(steady),elapsedMs:end-start,firstAt:group[0]?.at,lastAt:group.at(-1)?.at};
 }
 const records=files.includes('report/supplemental.json')?read(p+'/report/supplemental.json'):[];
 const cycles=records.filter(r=>r.phase==='cycle');
 const feedback=files.includes('report/feedback.json')?read(p+'/report/feedback.json'):null;
 const logPath=p+'/local/logs/client.log',log=fs.existsSync(logPath)?fs.readFileSync(logPath,'utf8'):'';
 const driver=files.includes('report/driver-result.json')?read(p+'/report/driver-result.json'):null;
 const diagnostic=files.includes('diagnostic-result.json')?read(p+'/diagnostic-result.json'):null;
 runs.push({name,identity,launch,phases,files,driver,diagnostic,systemMenu:files.includes('report/system-menu.json')?read(p+'/report/system-menu.json'):null,cycles:cycles.map(c=>({at:c.at,series:c.data.series||1,cycle:c.data.cycle,section:c.data.section,hwnd:c.data.hwnd,elapsedMs:c.data.elapsedMs,closed:c.data.closed,surfaceReleased:c.data.surfaceReleased})),sections:[...new Set(cycles.map(c=>c.data.section))],naturalRecovery:records.filter(r=>r.phase.startsWith('recovered')),
  feedback:feedback?{samples:feedback.samples.length,passed:feedback.samples.every(s=>s.passed),p50:median(feedback.samples.map(s=>s.firstObservedMs)),p95:percentile(feedback.samples.map(s=>s.firstObservedMs),.95),max:Math.max(...feedback.samples.map(s=>s.firstObservedMs)),method:feedback.method}:null,
  log:{sha256:fs.existsSync(logPath)?hash(logPath):null,heapCorruption:log.includes('0xc0000374'),nullReferenceEntries:(log.match(/System.NullReferenceException:/g)||[]).length,diagnosticFailures:log.split(/\r?\n/).filter(line=>line.includes('[diagnostic-failed]')).map(line=>line.slice(0,900)),closeCommands:log.split(/\r?\n/).filter(line=>line.includes('[Client/window.close/Accepted]')).map(line=>line.slice(0,500)),scope:'Complete logs stay local; text scan is not a crash-stack or a claim of no faults. Close-command source is not inferred from the operation tag.'}});
}
write('runs.json',runs);
const lifecycleComparisons=[];
for(const r of runs.filter(r=>r.cycles.length===100&&r.launch.passed)){
 const a=read('artifacts/'+r.name+'/samples.json');
 const tail=phase=>{const g=a.filter(s=>s.phase===phase),end=g.at(-1).elapsedMs;return stats(g.filter(s=>s.elapsedMs>=end-20000&&s.elapsedMs<=end-2000));};
 const cold=tail('baseline-idle'),first=tail('recovery-idle-1'),second=tail('recovery-idle-2');
 const delta=second.privateMiB-first.privateMiB,tolerance=Math.max(30,first.privateMiB*.05);
 lifecycleComparisons.push({name:r.name,cold,firstWarmRecovery:first,secondWarmRecovery:second,coldToFirstPrivateMiB:first.privateMiB-cold.privateMiB,warmPrivateDeltaMiB:delta,toleranceMiB:tolerance,warmMemoryWithinTolerance:delta<=tolerance,scope:'Same process, two50-cycle series. Natural60s recovery after each, final20s excluding last2s. No GC/trim. Debug smokeOnly with native WinUI/WebView/React, not production game or16GB. Cold-to-warm is retained and not silently treated as memory recovery pass; one repeated series is not a long-term leak proof.'});
}
write('lifecycle-comparison.json',lifecycleComparisons);
const validObservation=r=>r.launch.exitCode===0&&r.diagnostic?.passed&&r.driver?.feedbackPassed&&r.driver?.quiescentSeconds===90&&r.feedback?.samples===20&&r.feedback.passed;
const before=runs.findLast(r=>r.name.includes('feedback-before')&&validObservation(r)),after=runs.findLast(r=>r.name.includes('feedback-after')&&validObservation(r));
write('comparison.json',{comparable:!!(before&&after),before:before?{name:before.name,feedback:before.feedback,idle:before.phases['quiescent-idle']}:null,after:after?{name:after.name,feedback:after.feedback,idle:after.phases['quiescent-idle']}:null,
 delta:before&&after?{privateMiB:after.phases['quiescent-idle'].privateMiB-before.phases['quiescent-idle'].privateMiB,cpuPercentagePoints:after.phases['quiescent-idle'].cpuOneCorePercent-before.phases['quiescent-idle'].cpuOneCorePercent,p95Ms:after.feedback.p95-before.feedback.p95}:null,
 scope:'One paired90s controlled quiescent observation and20 OS click-to-desktop-icon samples per retained standard package. Fixture JS intervals removed with explicit virtual pulse getter; native diagnostic timers/polling remain. NOT actual game idle,16GB,all controls,ETW/GPU timestamps or a3-round statistical gate.'});
write('partial-observations.json',runs.filter(r=>r.driver?.feedbackPassed).map(r=>({name:r.name,feedback:r.feedback,idle:r.phases['quiescent-idle'],launch:r.launch,diagnosticResultPresent:!!r.diagnostic,scope:'The observed epochs completed, but a missing/failing whole-run terminal cannot be promoted to a full pass. Comparison eligibility is separately strict in comparison.json.'})));
if(fs.existsSync('artifacts/ui-step4-supplement-matrix.json'))copy('artifacts/ui-step4-supplement-matrix.json','matrix.json');
if(fs.existsSync('artifacts/ui-step4-supplement-followup.json'))copy('artifacts/ui-step4-supplement-followup.json','followup.json');
const source=read(base+'/evidence/source-snapshot.json'),sourceFiles=source.sourceFiles;
const mismatches=sourceFiles.filter(f=>hash(path.join(source.root,f.path)).toLowerCase()!==f.sha256.toLowerCase()).map(f=>f.path);
const status=cp.execFileSync('git',['-c','core.quotepath=false','-C',source.root,'status','--porcelain=v1','--untracked-files=all'],{encoding:'utf8'}).trimEnd().split(/\r?\n/);
const processText=cp.execFileSync('powershell',['-NoProfile','-Command',"Get-CimInstance Win32_Process -Filter \"Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'\" | Select-Object ProcessId,ExecutablePath | ConvertTo-Json -Compress"],{encoding:'utf8'}).trim();
const signatureText=cp.execFileSync('powershell',['-NoProfile','-Command',"$paths=@('artifacts/ui-step2-before-package/Jinnangdai.Client.exe','artifacts/ui-step3-r3-standard/Jinnangdai.Client.exe','C:/Program Files/dotnet/dotnet.exe');@($paths | ForEach-Object {$s=Get-AuthenticodeSignature -LiteralPath $_;[ordered]@{path=$_;status=[string]$s.Status;subject=$s.SignerCertificate.Subject}}) | ConvertTo-Json -Compress"],{encoding:'utf8'}).trim();
write('signatures.json',JSON.parse(signatureText));
write('safety.json',{at:new Date().toISOString(),checkedSourceFiles:sourceFiles.length,mismatches,sourceStatusEntries:status.length,sourceStatusUnchanged:JSON.stringify(status)===JSON.stringify(source.status),remainingClients:processText?JSON.parse(processText):[],sourceChanges:git('diff','--name-only','f02a370','--','src-csharp','src-ui'),scope:'Only DEBUG/UPDATE_WINDOW_SMOKE guarded diagnostics changed; no product implementation, trust or installer change.'});
const inputs=['src-csharp/Jinnangdai.Shell/Helpers/HeroSettingsSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/SupplementalAcceptanceSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/TrustedUpdateWindowSmoke.cs','docs/ui-update-workflow/Build-SupplementalDebug.ps1','docs/ui-update-workflow/Run-SupplementalNative.ps1','docs/ui-update-workflow/Run-SupplementalMatrix.ps1','docs/ui-update-workflow/Probe-DesktopFeedback.ps1','docs/ui-update-workflow/drive-native-feedback.cjs','docs/ui-update-workflow/collect-step4-supplement.cjs','docs/ui-update-workflow/build-step4-supplement-checklists.cjs','docs/ui-update-workflow/verify-step4-supplement.cjs'];
inputs.push('docs/ui-update-workflow/Run-SupplementalFollowup.ps1','docs/ui-update-workflow/Test-SupplementalSyntax.ps1');
write('inputs.json',{parentCommit:git('rev-parse','HEAD'),files:inputs.filter(p=>fs.existsSync(p)).map(p=>({path:p,sha256:hash(p)})),packages:['ui-step4-supplement-debug','ui-step4-supplement-debug2','ui-step4-supplement-debug3','ui-step2-before-package','ui-step3-r3-standard'].filter(name=>fs.existsSync('artifacts/'+name)).map(name=>({name,files:['Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll','MRM.dll'].map(file=>({file,sha256:hash('artifacts/'+name+'/'+file)})),buildIdentity:fs.existsSync('artifacts/'+name+'/build-identity.json')?read('artifacts/'+name+'/build-identity.json'):null})),historicalReport:{path:base+'/STEP4-ROUND3.md',sha256:hash(base+'/STEP4-ROUND3.md')},classification:'New supplemental Debug build, retained byte-identical before/after standard Release. Prior report is immutable historical snapshot. Comparison may contain valid bounded feedback/idle observations despite a failed menu assertion; never treat these runs as whole acceptance passes.'});
write('copies.json',copies);console.log(JSON.stringify({runs:runs.map(r=>({name:r.name,passed:r.launch.passed,cycles:r.cycles.length,feedback:r.feedback})),sourceMismatches:mismatches,statusUnchanged:JSON.stringify(status)===JSON.stringify(source.status)}));
