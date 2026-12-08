const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const base='docs/ui-update-workflow',out=base+'/evidence/step3-round3';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
function terminalValid(t,e){return !!(t&&e&&t.source==='last-main.Closed'&&t.liveMainWindows===0&&t.phase==='stopped'&&!t.busy&&t.workCompleted&&t.activeDownloads===0&&t.downloads===t.retiredDownloads&&t.updateOwnerReleased&&t.updateClosed&&!t.updateHwndExists&&e.source==='external-after-WaitForExit'&&e.terminalValid&&e.clientExited&&e.launcherExited&&!e.updateHwndExists&&e.updateHwndOwnerPid===0&&e.exitCode===0&&e.clientPid===t.processId&&e.updateHwnd===t.updateHwnd);}
let jsonFiles=1;
function walk(p){for(const n of fs.readdirSync(p)){const f=path.join(p,n);if(fs.statSync(f).isDirectory())walk(f);else if(n.endsWith('.json')){read(f);if(n!=='handoff-validation.json')jsonFiles++;}}}walk(out);
const counts=read(out+'/counts.json'),native=read(out+'/native-summary.json');
assert.equal(native.length,12);assert.equal(counts.nativeRuns,12);assert.equal(counts.nativePassed,11);assert.equal(counts.nativeFailed,1);
for(const n of native){
 const p=out+'/native/'+n.name,report=fs.existsSync(p+'/report/result.txt')?fs.readFileSync(p+'/report/result.txt','utf8'):'';
 assert.equal(n.passed,n.exitCode===0&&report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'));
 assert.equal(n.clientSha256,hash(path.join(path.dirname(n.binary),'Jinnangdai.Client.dll')));
 for(const f of n.files)assert.equal(f.sha256,hash(out+'/'+f.path));
 if(n.terminal)assert(terminalValid(n.terminal,n.external),n.name+': terminal');
}
const control=native.find(n=>n.name==='ui-step3-r3-legacy-direct');
assert(control&&!control.passed&&!control.reportPresent&&control.exitCode===0&&control.terminal.legacyReport);
assert.equal(control.external.postCdpContinuationResumed,false);
assert(fs.existsSync(out+'/native/'+control.name+'/report/close-command-awaiting.txt'));
assert(!fs.existsSync(out+'/native/'+control.name+'/report/close-command-resumed.txt'));
const final=native.filter(n=>n.name.startsWith('ui-step3-r3-final-'));
assert.equal(final.length,9);assert(final.every(n=>n.passed));
assert.equal(new Set(final.map(n=>n.clientSha256)).size,1);
const closing=final.filter(n=>!n.name.endsWith('-signed'));
assert.equal(closing.length,8);assert(closing.every(n=>terminalValid(n.terminal,n.external)&&!n.terminal.legacyReport));
for(const entry of ['direct','launcher'])for(let i=1;i<=3;i++)assert(closing.some(n=>n.name==='ui-step3-r3-final-'+entry+i));
for(const n of final){const launcher=n.name.includes('launcher');assert.equal(path.basename(n.binary).toLowerCase(),launcher?'jinnangdai.exe':'jinnangdai.client.exe');}
const matrix=read(out+'/native-matrix.json');assert.equal(matrix.length,9);assert(matrix.every(n=>n.scriptExitCode===0));
for(let i=1;i<matrix.length;i++)assert(new Date(matrix[i].started)>=new Date(matrix[i-1].finished));
// Prove this verifier rejects the key false positives even with an exit0 marker.
const t=closing[0].terminal,e=closing[0].external;
const mutations=[{...t,phase:'downloading'},{...t,busy:true},{...t,workCompleted:false},{...t,activeDownloads:1},{...t,retiredDownloads:0},{...t,updateOwnerReleased:false},{...t,updateClosed:false},{...t,updateHwndExists:true}];
for(const bad of mutations)assert(!terminalValid(bad,e));
for(const bad of [{...e,clientExited:false},{...e,updateHwndExists:true},{...e,updateHwndOwnerPid:t.processId},{...e,exitCode:1}])assert(!terminalValid(t,bad));
const signed=read(out+'/native/ui-step3-r3-final-signed/report/signed-fixture.json');assert(signed.hiddenAfter>signed.hiddenBefore&&signed.hiddenAfter<signed.bytes);assert.equal(signed.finalBytes,167208);assert.equal(signed.finalBytes,signed.bytes);assert.equal(signed.Downloads,2);assert.equal(signed.Installs,0);
const units=read(out+'/unit-tests.json').attempts;assert.equal(units.length,4);assert.equal(units[0].counters.passed,731);assert.equal(units[0].counters.failed,1);assert.equal(units[1].counters.passed,1);
for(const u of units){assert.equal(u.sha256,hash(u.path));assert.equal(u.sha256,hash(out+'/tests/'+path.basename(u.path)));assert.equal(u.counters.notExecuted,0);}
for(const u of units.slice(2)){assert.equal(u.counters.passed,732);assert.equal(u.counters.failed,0);}
for(const b of read(out+'/build-fingerprints.json'))for(const f of b.files)assert.equal(f.sha256,hash('artifacts/'+b.name+'/'+f.file));
for(const f of read(out+'/test-inputs.json').files)assert.equal(f.sha256,hash(f.path));
const standard=read(out+'/standard-release-check.json');assert.equal(standard.productSourceDiff,'');assert(Object.values(standard.types).every(Boolean));assert(standard.devHtmlAbsent&&standard.freshRebuild);
assert(fs.readFileSync('src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs','utf8').startsWith('#if DEBUG || UPDATE_WINDOW_SMOKE'));
const inherited=read(out+'/inherited-evidence.json');for(const f of inherited.files)assert.equal(f.sha256,hash(f.path));
const old=read(base+'/evidence/step4-round2/native-summary.json');
for(const name of ['ui-step3-step4-r2-main','ui-step3-step4-r2-main-direct-repeat']){const n=old.find(n=>n.name===name);assert(n&&!n.passed&&!n.reportPresent&&n.exitCode===0);assert.equal(n.lastCheckpoint,'explicit install attempts once; injected launch failure remains retryable');}
assert.equal(inherited.performanceRemeasuredThisRound,false);assert.equal(inherited.reactRerunThisRound,false);
// Recompute inherited fixed eight samples, explicitly not new measurements.
const median=a=>{a=[...a].sort((a,b)=>a-b);return a.length%2?a[a.length>>1]:(a[a.length/2-1]+a[a.length/2])/2;};
const near=(a,b)=>assert(Math.abs(a-b)<1e-9,`${a} != ${b}`);
const perf=read(base+'/evidence/step4-round2/performance.json');let inheritedRuns=0;
for(const label of ['before','after','before-idle','after-idle'])for(const r of perf.measurements[label].rounds){
 inheritedRuns++;const p=base+'/evidence/step4-round2/performance/'+label+'/run-'+r.round,raw=read(p+'/samples.json'),run=read(p+'/run.json');
 assert.equal(run.exitCode,0);assert(run.result.passed);const steady=raw.filter(s=>s.elapsedMs>=10000&&s.elapsedMs<=raw.at(-1).elapsedMs-2000);
 near(r.privateMiBMedian,median(steady.map(s=>s.privateBytes/1048576)));near(r.workingSetMiBMedian,median(steady.map(s=>s.workingSetBytes/1048576)));near(r.cpuOneCorePercent,100*steady.reduce((n,s)=>n+s.cpuDeltaMs,0)/steady.reduce((n,s)=>n+s.intervalMs,0));
}
assert.equal(inheritedRuns,8);
const safety=read(out+'/source-safety.json');assert.equal(safety.checkedSourceFiles,268);assert.equal(safety.sourceStatusEntries,473);assert(safety.sourceStatusUnchanged);assert.deepEqual(safety.mismatches,[]);assert.deepEqual(safety.remainingDiagnosticProcesses,[]);
assert(read(out+'/powershell-syntax.json').every(r=>r.errors.length===0));
function csvRead(p){const s=fs.readFileSync(p,'utf8').replace(/^\uFEFF/,'');let rows=[],row=[],v='',q=false;for(let i=0;i<s.length;i++){const c=s[i];if(c==='"'){if(q&&s[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}const h=rows.shift();return rows.map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]||''])));}
let evidenceReferences=0;
for(const [file,total] of [['step3-round3-acceptance.csv',172],['step3-round3-scenes.csv',14]]){
 const rows=csvRead(base+'/'+file);assert.equal(rows.length,total);assert.equal(new Set(rows.map(r=>r.id)).size,total);
 for(const r of rows){assert(r.status&&r.remaining);for(const ref of r.evidence.split(';').map(s=>s.trim()).filter(Boolean)){assert(fs.existsSync(path.resolve(base,ref)),ref);evidenceReferences++;}}
}
const controls=csvRead(base+'/step3-round3-acceptance.csv');assert.equal(controls.filter(r=>r.status==='部分已验证；整项未通过').length,86);assert.equal(controls.filter(r=>r.status==='未验证').length,86);assert.equal(controls.find(r=>r.id==='W13').historical_status,'失败/阻塞（直启终态取证）');
const missing=[];let documentLinks=0;
for(const m of fs.readFileSync(base+'/STEP3-ROUND3.md','utf8').matchAll(/\]\(([^)]+)\)/g)){const f=m[1].split('#')[0];if(!/^https?:/.test(f)){documentLinks++;const target=path.resolve(base,f);if(target!==path.resolve(out+'/handoff-validation.json')&&!fs.existsSync(target))missing.push(f);}}
assert.deepEqual(missing,[]);
const result={jsonFiles,nativeRuns:12,nativePassed:11,legacyControlMissingReportPreserved:true,finalNativePassed:9,realClosedAndExternalExitPairs:8,sameFinalClientBytes:true,negativeTerminalMutationsRejected:12,initialUnitFailurePreserved:true,finalUnitPassed:732,finalUnitFailed:0,finalUnitSkipped:0,successfulFullRepeats:2,logicalControls:172,partialControls:86,unverifiedControls:86,fullyAcceptedControls:0,scenes:14,evidenceReferences,documentLinks,missingDocumentLinks:missing,historicalDirectFailuresPreserved:true,inheritedPerformanceRunsRecomputed:8,newPerformanceMeasurements:0,sourceHashesUnchanged:268,sourceStatusUnchanged:473};
fs.writeFileSync(out+'/handoff-validation.json',JSON.stringify(result,null,2)+'\n');console.log(JSON.stringify(result));
