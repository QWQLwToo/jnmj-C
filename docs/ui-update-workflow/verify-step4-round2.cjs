const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const base='docs/ui-update-workflow',out=base+'/evidence/step4-round2';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const median=a=>{a=[...a].sort((a,b)=>a-b);return a.length%2?a[a.length>>1]:(a[a.length/2-1]+a[a.length/2])/2;};
const near=(a,b)=>assert(Math.abs(a-b)<1e-9,`${a} != ${b}`);
let jsonFiles=1;
function walk(p){for(const name of fs.readdirSync(p)){const f=path.join(p,name);if(fs.statSync(f).isDirectory())walk(f);else if(name.endsWith('.json')){read(f);if(name!=='handoff-validation.json')jsonFiles++;}}}
walk(out);
const counts=read(out+'/counts.json'),native=read(out+'/native-summary.json');
assert.equal(native.length,7);assert.equal(counts.nativeRuns,7);assert.equal(counts.nativePassed,5);assert.equal(counts.nativeFailed,2);
for(const n of native){const report=n.report?fs.readFileSync(base+'/'+n.report,'utf8'):'';assert.equal(n.passed,n.exitCode===0&&report.split(/\r?\n/).some(l=>/^(HERO_SETTINGS_PASSED|UPDATE_WINDOW_PASSED)$/.test(l)));assert.equal(n.clientSha256,hash(path.join(path.dirname(n.binary),'Jinnangdai.Client.dll')));}
for(const name of ['ui-step3-step4-r2-main','ui-step3-step4-r2-main-direct-repeat']){const n=native.find(n=>n.name===name);assert(!n.passed&&!n.reportPresent&&n.exitCode===0);assert.equal(n.lastCheckpoint,'explicit install attempts once; injected launch failure remains retryable');assert(n.log.closeEvents.some(l=>l.includes('确认关闭窗口')));}
for(const name of ['ui-step2-step4-r2-direct','ui-step2-step4-r2-launcher','ui-step3-step4-r2-main-repeat','ui-step3-step4-r2-exit','ui-step3-step4-r2-signed'])assert(native.find(n=>n.name===name)?.passed);
assert.equal(native.find(n=>n.name==='ui-step2-step4-r2-direct').clientSha256,native.find(n=>n.name==='ui-step2-step4-r2-launcher').clientSha256);
const units=read(out+'/unit-tests.json');assert.equal(units.counters.passed,732);assert.equal(units.counters.failed,0);assert.equal(units.counters.notExecuted,0);assert.equal(units.sha256,hash(units.path));assert.equal(units.sha256,hash(out+'/tests/step4-r2.trx'));
for(const p of ['top-settings','update']){const b=read(out+'/browser/'+p+'.json');assert.equal(b.errors.length,0);assert(b.results.every(r=>r.status==='passed'));assert.equal(b.results.length,p==='update'?9:12);}
const signed=read(out+'/native/ui-step3-step4-r2-signed/report/signed-fixture.json');assert(signed.hiddenAfter>signed.hiddenBefore);assert(signed.hiddenAfter<signed.bytes);assert.equal(signed.finalBytes,signed.bytes);assert.equal(signed.Installs,0);assert.equal(signed.Downloads,2);
for(const p of read(out+'/build-fingerprints.json'))for(const f of p.files)assert.equal(f.sha256,hash('artifacts/'+p.name+'/'+f.file));
for(const f of read(out+'/test-inputs.json').files)assert.equal(f.sha256,hash(f.path));
const standard=read(out+'/standard-release-check.json');assert(Object.values(standard.types).every(Boolean));
assert.deepEqual(read(out+'/powershell-syntax.json').errors,[]);
const safety=read(out+'/source-safety.json');assert.equal(safety.checkedSourceFiles,268);assert.equal(safety.sourceStatusEntries,473);assert(safety.sourceStatusUnchanged);assert.deepEqual(safety.mismatches,[]);assert.deepEqual(safety.remainingDiagnosticProcesses,[]);assert.equal(safety.productDiffFromTestedCommit,'');
const perf=read(out+'/performance.json'),identity=read(out+'/performance/identity.json');
assert.equal(identity.after,'artifacts/ui-step3-r2-standard-final');assert.equal(identity.beforeCommit,'bf493f3');assert(identity.sourceCommit.startsWith('359c283'));
for(const p of identity.packages)for(const f of p.files)assert.equal(f.sha256,hash(p.path+'/'+f.file));
const attempts=read(out+'/performance/attempts.json');assert.equal(attempts.length,4);assert(attempts.every(r=>r.scriptExitCode===0));
let rawRuns=0;
for(const label of ['before','after','before-idle','after-idle']){
 const m=perf.measurements[label],p=out+'/performance/'+label;assert(m.comparable);assert.equal(m.environment.physicalBytes,50873262080);assert.equal(m.environment.logicalProcessors,18);assert.equal(m.environment.rounds,label.endsWith('idle')?1:3);
 assert.equal(m.environment.seconds,label.endsWith('idle')?300:30);assert.equal(m.environment.tabs,1);assert.equal(m.environment.scripts,'none');assert(m.environment.gpu);assert(m.environment.runtimeDirectory.endsWith('159.0.4402.43'));
 for(const r of m.rounds){rawRuns++;const raw=read(p+'/run-'+r.round+'/samples.json'),run=read(p+'/run-'+r.round+'/run.json');assert.equal(run.exitCode,0);assert(run.result.passed);const steady=raw.filter(s=>s.elapsedMs>=10000&&s.elapsedMs<=raw.at(-1).elapsedMs-2000);const interval=steady.reduce((n,s)=>n+s.intervalMs,0);near(r.privateMiBMedian,median(steady.map(s=>s.privateBytes/1048576)));near(r.workingSetMiBMedian,median(steady.map(s=>s.workingSetBytes/1048576)));near(r.cpuOneCorePercent,100*steady.reduce((n,s)=>n+s.cpuDeltaMs,0)/interval);assert.equal(r.steadySamples,steady.length);for(const s of raw){near(s.privateBytes,s.members.reduce((n,m)=>n+m.privateBytes,0));near(s.workingSetBytes,s.members.reduce((n,m)=>n+m.workingSetBytes,0));near(s.cpuDeltaMs,s.members.reduce((n,m)=>n+m.cpuDeltaMs,0));} }
 for(const k of Object.keys(m.acrossRoundMedians))near(m.acrossRoundMedians[k],median(m.rounds.map(r=>r[k])));
}
assert.equal(rawRuns,8);
for(const c of [perf.shortComparison,perf.idleComparison]){assert(c.comparable);near(c.privateDeltaMiB,c.after.privateMiBMedian-c.before.privateMiBMedian);near(c.cpuDeltaPercentagePoints,c.after.cpuOneCorePercent-c.before.cpuOneCorePercent);assert.equal(c.memoryPass,c.privateDeltaMiB<=Math.max(30,c.before.privateMiBMedian*.05));assert.equal(c.cpuPass,c.cpuDeltaPercentagePoints<=.5);}
function csvRows(file){const s=fs.readFileSync(base+'/'+file,'utf8').replace(/^\uFEFF/,'');let rows=[],row=[],v='',q=false;for(let i=0;i<s.length;i++){const c=s[i];if(c==='"'){if(q&&s[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}const h=rows.shift();return rows.map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]||''])));}
let evidenceReferences=0;
for(const [file,total] of [['step4-round2-acceptance.csv',172],['step4-round2-profile-gaps.csv',1376],['step4-round2-scenes.csv',counts.scenes]]){const rows=csvRows(file);assert.equal(rows.length,total);assert.equal(new Set(rows.map(r=>r.id)).size,total);for(const r of rows){for(const ref of r.evidence.split(';').map(s=>s.trim()).filter(Boolean)){assert(fs.existsSync(path.resolve(base,ref)),file+': '+ref);evidenceReferences++;}assert(r.status);if(file.includes('scenes'))for(const field of ['operation','expected','actual','remaining'])assert(r[field],r.id+': '+field);}}
assert.equal(counts.fullyPassedControls,0);assert.equal(counts.fullyVerifiedProfiles,0);
const missing=[];let documentLinks=0;
for(const m of fs.readFileSync(base+'/STEP4-ROUND2.md','utf8').matchAll(/\]\(([^)]+)\)/g)){const f=m[1].split('#')[0];if(!/^https?:/.test(f)){documentLinks++;const target=path.resolve(base,f);if(target!==path.resolve(out+'/handoff-validation.json')&&!fs.existsSync(target))missing.push(f);}}
assert.deepEqual(missing,[]);
const result={jsonFiles,nativeRuns:7,nativePassed:5,nativeFailed:2,rawPerformanceRunsRecomputed:rawRuns,logicalControls:172,profileRows:1376,scenes:counts.scenes,evidenceReferences,documentLinks,missingDocumentLinks:missing,rawHashesRecomputed:true,failedDirectExitEvidencePreserved:true,fullyAcceptedControls:0};
fs.writeFileSync(out+'/handoff-validation.json',JSON.stringify(result,null,2)+'\n');console.log(JSON.stringify(result));
