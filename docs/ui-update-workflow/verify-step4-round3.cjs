const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const base='docs/ui-update-workflow',out=base+'/evidence/step4-round3';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const median=a=>{a=[...a].sort((a,b)=>a-b);return a.length%2?a[a.length>>1]:(a[a.length/2-1]+a[a.length/2])/2;};
const near=(a,b)=>assert(Math.abs(a-b)<1e-9,`${a} != ${b}`);
function terminalValid(t,e){return !!(t&&e&&t.source==='last-main.Closed'&&t.liveMainWindows===0&&t.phase==='stopped'&&!t.busy&&t.workCompleted&&t.activeDownloads===0&&t.downloads===t.retiredDownloads&&t.updateOwnerReleased&&t.updateClosed&&!t.updateHwndExists&&e.source==='external-after-WaitForExit'&&e.terminalValid&&e.clientExited&&e.launcherExited&&!e.updateHwndExists&&e.updateHwndOwnerPid===0&&e.exitCode===0&&e.clientPid===t.processId&&e.updateHwnd===t.updateHwnd);}
let jsonFiles=1;
function walk(p){for(const name of fs.readdirSync(p)){const f=path.join(p,name);if(fs.statSync(f).isDirectory())walk(f);else if(name.endsWith('.json')){read(f);if(name!=='handoff-validation.json')jsonFiles++;}}}walk(out);
const counts=read(out+'/counts.json'),native=read(out+'/native-summary.json');
for(const f of read(out+'/raw-source-hashes.json')){assert.equal(f.sha256,hash(f.source));assert.equal(f.sha256,hash(out+'/'+f.target));}
assert.equal(native.length,11);assert.equal(counts.nativeRuns,11);assert.equal(counts.nativePassed,11);assert.equal(counts.nativeFailed,0);
for(const n of native){
 const p=out+'/native/'+n.name,report=fs.existsSync(p+'/report/result.txt')?fs.readFileSync(p+'/report/result.txt','utf8'):'';
 assert.equal(n.passed,n.exitCode===0&&report.split(/\r?\n/).some(l=>/^(HERO_SETTINGS_PASSED|UPDATE_WINDOW_PASSED)$/.test(l)));
 assert.equal(n.clientSha256,hash(path.join(path.dirname(n.binary),'Jinnangdai.Client.dll')));
 assert.equal(n.log.nullReferenceEntries,0);
 assert.equal(n.log.firstChanceEntries,1);assert.deepEqual(n.log.firstChanceTypes,['System.IO.FileNotFoundException']);assert(n.log.missingIsolatedSettings);
 for(const f of n.files)assert.equal(f.sha256,hash(out+'/'+f.path));
 if(n.terminal)assert(terminalValid(n.terminal,n.external),n.name+': terminal');
}
const update=native.filter(n=>n.name.startsWith('ui-step3-')),closing=update.filter(n=>!n.name.endsWith('-signed'));
assert.equal(update.length,9);assert.equal(closing.length,8);assert.equal(new Set(update.map(n=>n.clientSha256)).size,1);
assert(closing.every(n=>terminalValid(n.terminal,n.external)&&!n.terminal.legacyReport&&n.terminal.downloads===4&&n.terminal.retiredDownloads===4));
for(const entry of ['direct','launcher'])for(let i=1;i<=3;i++)assert(closing.some(n=>n.name==='ui-step3-step4-r3-'+entry+i));
assert(closing.some(n=>n.name.endsWith('exit-direct')));assert(closing.some(n=>n.name.endsWith('exit-launcher')));
for(const n of update)assert.equal(path.basename(n.binary).toLowerCase(),n.name.includes('launcher')?'jinnangdai.exe':'jinnangdai.client.exe');
const matrix=read(out+'/native-matrix.json');assert.equal(matrix.length,9);assert(matrix.every(n=>n.scriptExitCode===0));
for(let i=1;i<matrix.length;i++)assert(new Date(matrix[i].started)>=new Date(matrix[i-1].finished));
const t=closing[0].terminal,e=closing[0].external;
for(const bad of [{...t,phase:'downloading'},{...t,busy:true},{...t,workCompleted:false},{...t,activeDownloads:1},{...t,retiredDownloads:0},{...t,updateOwnerReleased:false},{...t,updateClosed:false},{...t,updateHwndExists:true}])assert(!terminalValid(bad,e));
for(const bad of [{...e,clientExited:false},{...e,updateHwndExists:true},{...e,updateHwndOwnerPid:t.processId},{...e,exitCode:1}])assert(!terminalValid(t,bad));
const top=native.filter(n=>n.name.startsWith('ui-step2-'));assert.equal(top.length,2);assert(top.every(n=>n.passed));assert.equal(new Set(top.map(n=>n.clientSha256)).size,1);
for(const n of top){const s=fs.readFileSync(out+'/native/'+n.name+'/report/result.txt','utf8');for(const needle of ['TOOLTIP real OS hover/leave cycle=3 passed','TABS Ctrl+Tab keyboard; Inline actual OS close; Grouped default restored','SECTION Experiments','THEME Select -> native persistence -> dark rendering','VIEWPORT manual typed 87% -> slider 88% -> handles; persisted with saved time','DIALOG stale id ignored; active confirmation and fixture vault preserved','VAULT 51 verified fixtures paged 24 -> 48; search empty/reset; secret fields excluded','PLUGIN management actual HeroUI Modal; cancellation preserved installed script','TERMINAL 600 log burst bounded <=400; pause/resume/error filter/query/clear verified','RESIZE native top border: actual OS mouse resized while preserving bottom and width','DOCK responsive 480','POPUP actual controller HeroUI loading/failure/retry/success/return; native fallback retained; close releases controller','LIFETIME popup 30s expiry configured; actual timer and owner-close disposal passed'])assert(s.includes(needle),n.name+': '+needle);}
for(const n of closing){const s=fs.readFileSync(out+'/native/'+n.name+'/report/result.txt','utf8');for(const needle of ['single instance reopen 49','closing settings does not cancel independent download','actual top entry across main owners restores same HWND and worker 2','hidden download survives and reopens with real session progress','WM_CLOSE hides without disposing','20 native hide/reopen cycles preserve exactly one download','injected view failure and reload preserve background session','hidden completion becomes ready without installing','cancel install confirmation does not launch','explicit install attempts once; injected launch failure remains retryable','real last-main Closed observes stopped session and fully retired worker','real last-main Closed observes update Closed, released owner and destroyed native HWND'])assert(s.includes(needle),n.name+': '+needle);}
const signed=read(out+'/native/ui-step3-step4-r3-signed/report/signed-fixture.json');assert(signed.hiddenAfter>signed.hiddenBefore&&signed.hiddenAfter<signed.bytes);assert.equal(signed.finalBytes,167208);assert.equal(signed.finalBytes,signed.bytes);assert.equal(signed.Downloads,2);assert.equal(signed.Installs,0);assert.equal(signed.sha256,hash('C:/Program Files/dotnet/dotnet.exe'));
const units=read(out+'/unit-tests.json');assert.equal(units.counters.passed,732);assert.equal(units.counters.failed,0);assert.equal(units.counters.notExecuted,0);assert.equal(units.sha256,hash(units.path));assert.equal(units.sha256,hash(out+'/tests/step4-r3.trx'));
for(const p of ['top-settings','update']){const b=read(out+'/browser/'+p+'.json');assert.equal(b.errors.length,0);assert(b.results.every(r=>r.status==='passed'));assert.equal(b.results.length,p==='update'?9:12);}
const observation=read(out+'/kettu-browser-observation.json');assert.equal(observation.settings.dialog,false);assert.equal(observation.settings.focus,'打开隔离确认');assert.equal(observation.update.dialog,false);assert.equal(observation.update.focus,'安装更新…');assert.equal(observation.update.installs,0);assert.equal(observation.update.phase,'ready');assert.equal(observation.console.warningEntries,1);
for(const p of read(out+'/build-fingerprints.json'))for(const f of p.files)assert.equal(f.sha256,hash('artifacts/'+p.name+'/'+f.file));
const inputs=read(out+'/test-inputs.json');for(const f of inputs.files)assert.equal(f.sha256,hash(f.path));assert.equal(inputs.testAssembly.sha256,hash(inputs.testAssembly.path));
const expectedRelease=read(base+'/evidence/step3-round3/build-fingerprints.json');
for(const p of read(out+'/build-fingerprints.json').filter(p=>p.name.startsWith('ui-step3')))assert.deepEqual(p,expectedRelease.find(r=>r.name===p.name));
const standard=read(out+'/standard-release-check.json');assert(Object.values(standard.types).every(Boolean));assert.equal(standard.productionDiff,'');assert(standard.devHtmlAbsent);assert(!standard.freshBuildThisStep);
for(const f of read(out+'/inherited-evidence.json').files)assert.equal(f.sha256,hash(f.path));
const old=read(base+'/evidence/step4-round2/native-summary.json');for(const name of ['ui-step3-step4-r2-main','ui-step3-step4-r2-main-direct-repeat']){const n=old.find(n=>n.name===name);assert(n&&!n.passed&&!n.reportPresent&&n.exitCode===0);}
const legacy=read(base+'/evidence/step3-round3/native-summary.json').find(n=>n.name==='ui-step3-r3-legacy-direct');assert(legacy&&!legacy.passed&&!legacy.reportPresent&&legacy.exitCode===0&&terminalValid(legacy.terminal,legacy.external));
const oldUnit=read(base+'/evidence/step3-round3/unit-tests.json');assert.equal(oldUnit.attempts[0].counters.failed,1);assert.equal(oldUnit.attempts[0].counters.passed,731);
assert.deepEqual(read(out+'/powershell-syntax.json').errors,[]);
const safety=read(out+'/source-safety.json');assert.equal(safety.checkedSourceFiles,268);assert.equal(safety.sourceStatusEntries,473);assert(safety.sourceStatusUnchanged);assert.deepEqual(safety.mismatches,[]);assert.deepEqual(safety.remainingDiagnosticProcesses,[]);assert.equal(safety.productDiffThisStep,'');
const perf=read(out+'/performance.json'),identity=read(out+'/performance/identity.json');
assert.equal(identity.after,'artifacts/ui-step3-r3-standard');assert.equal(identity.beforeCommit,'bf493f3');assert(identity.sourceCommit.startsWith('1ee2835'));
for(const p of identity.packages)for(const f of p.files)assert.equal(f.sha256,hash(p.path+'/'+f.file));
const attempts=read(out+'/performance/attempts.json');assert.equal(attempts.length,4);assert(attempts.every(r=>r.scriptExitCode===0));
for(let i=1;i<attempts.length;i++)assert(new Date(attempts[i].startedAt)>=new Date(attempts[i-1].endedAt));
assert(new Date(attempts[0].startedAt)>new Date(matrix.at(-1).finished));
let rawRuns=0;
for(const label of ['before','after','before-idle','after-idle']){
 const m=perf.measurements[label],p=out+'/performance/'+label;assert(m.comparable);assert.equal(m.environment.physicalBytes,50873262080);assert.equal(m.environment.logicalProcessors,18);assert.equal(m.environment.rounds,label.endsWith('idle')?1:3);
 assert.equal(m.environment.seconds,label.endsWith('idle')?300:30);assert.equal(m.environment.tabs,1);assert.equal(m.environment.scripts,'none');assert(m.environment.gpu);assert(m.environment.runtimeDirectory.endsWith('159.0.4402.43'));
 for(const r of m.rounds){rawRuns++;const raw=read(p+'/run-'+r.round+'/samples.json'),run=read(p+'/run-'+r.round+'/run.json');assert.equal(run.exitCode,0);assert(run.result.passed);const steady=raw.filter(s=>s.elapsedMs>=10000&&s.elapsedMs<=raw.at(-1).elapsedMs-2000);const interval=steady.reduce((n,s)=>n+s.intervalMs,0);near(r.privateMiBMedian,median(steady.map(s=>s.privateBytes/1048576)));near(r.workingSetMiBMedian,median(steady.map(s=>s.workingSetBytes/1048576)));near(r.cpuOneCorePercent,100*steady.reduce((n,s)=>n+s.cpuDeltaMs,0)/interval);assert.equal(r.steadySamples,steady.length);for(const s of raw){near(s.privateBytes,s.members.reduce((n,m)=>n+m.privateBytes,0));near(s.workingSetBytes,s.members.reduce((n,m)=>n+m.workingSetBytes,0));near(s.cpuDeltaMs,s.members.reduce((n,m)=>n+m.cpuDeltaMs,0));}}
 for(const k of Object.keys(m.acrossRoundMedians))near(m.acrossRoundMedians[k],median(m.rounds.map(r=>r[k])));
}
assert.equal(rawRuns,8);
for(const c of [perf.shortComparison,perf.idleComparison]){assert(c.comparable);near(c.privateDeltaMiB,c.after.privateMiBMedian-c.before.privateMiBMedian);near(c.cpuDeltaPercentagePoints,c.after.cpuOneCorePercent-c.before.cpuOneCorePercent);assert.equal(c.memoryPass,c.privateDeltaMiB<=Math.max(30,c.before.privateMiBMedian*.05));assert.equal(c.cpuPass,c.cpuDeltaPercentagePoints<=.5);}
function csvRows(file){const s=fs.readFileSync(base+'/'+file,'utf8').replace(/^\uFEFF/,'');let rows=[],row=[],v='',q=false;for(let i=0;i<s.length;i++){const c=s[i];if(c==='"'){if(q&&s[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}const h=rows.shift();return rows.map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]||''])));}
let evidenceReferences=0;
for(const [file,total] of [['step4-round3-acceptance.csv',172],['step4-round3-profile-gaps.csv',1376],['step4-round3-scenes.csv',counts.scenes]]){
 const rows=csvRows(file);assert.equal(rows.length,total);assert.equal(new Set(rows.map(r=>r.id)).size,total);
 for(const r of rows){assert(r.status);for(const ref of r.evidence.split(';').map(s=>s.trim()).filter(Boolean)){assert(fs.existsSync(path.resolve(base,ref)),file+': '+ref);evidenceReferences++;}if(file.includes('scenes'))for(const k of ['operation','expected','actual','remaining'])assert(r[k],r.id+': '+k);}
}
const controls=csvRows('step4-round3-acceptance.csv');assert.equal(controls.filter(r=>r.status==='部分已验证；整项未通过').length,86);assert.equal(controls.filter(r=>r.status==='未验证').length,86);assert.equal(controls.find(r=>r.id==='W13').historical_status,'失败/阻塞（直启终态取证）');
assert.equal(counts.fullyPassedControls,0);assert.equal(counts.fullyVerifiedProfiles,0);
const missing=[];let documentLinks=0;
for(const m of fs.readFileSync(base+'/STEP4-ROUND3.md','utf8').matchAll(/\]\(([^)]+)\)/g)){const f=m[1].split('#')[0];if(!/^https?:/.test(f)){documentLinks++;const target=path.resolve(base,f);if(target!==path.resolve(out+'/handoff-validation.json')&&!fs.existsSync(target))missing.push(f);}}
assert.deepEqual(missing,[]);
const result={jsonFiles,nativeRuns:11,nativePassed:11,nativeFailed:0,realClosedAndExternalExitPairs:8,negativeTerminalMutationsRejected:12,browserGroups:21,unitPassed:732,unitFailed:0,unitSkipped:0,historicalDirectReportFailuresPreserved:true,historicalLegacyReportFailurePreserved:true,historicalBrokenPipeFailurePreserved:true,rawPerformanceRunsRecomputed:rawRuns,shortMemoryBudgetPass:perf.shortComparison.memoryPass,shortCpuBudgetPass:perf.shortComparison.cpuPass,logicalControls:172,partialControls:86,unverifiedControls:86,fullyAcceptedControls:0,profileRows:1376,scenes:counts.scenes,evidenceReferences,documentLinks,missingDocumentLinks:missing,sourceHashesUnchanged:268,sourceStatusUnchanged:473};
fs.writeFileSync(out+'/handoff-validation.json',JSON.stringify(result,null,2)+'\n');console.log(JSON.stringify(result));
