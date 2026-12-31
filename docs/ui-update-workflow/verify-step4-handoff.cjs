const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const dir=__dirname,out=path.join(dir,'evidence/step4');
const read=p=>JSON.parse(fs.readFileSync(path.join(out,p),'utf8').replace(/^\uFEFF/,''));
const parse=text=>{let rows=[],row=[],value='',quoted=false;for(let i=0;i<text.length;i++){const c=text[i];if(c==='"'){if(quoted&&text[i+1]==='"'){value+='"';i++;}else quoted=!quoted;}else if(c===','&&!quoted){row.push(value);value='';}else if(c==='\n'&&!quoted){row.push(value.replace(/\r$/,''));rows.push(row);row=[];value='';}else value+=c;}if(value||row.length){row.push(value);rows.push(row);}let header=rows.shift();return rows.map(r=>Object.fromEntries(header.map((k,i)=>[k,r[i]])));};
const near=(a,b)=>assert.ok(Math.abs(a-b)<1e-8,`${a} != ${b}`);
const med=a=>{a=[...a].sort((a,b)=>a-b);const n=a.length;return n%2?a[Math.floor(n/2)]:(a[n/2-1]+a[n/2])/2;};
let jsonFiles=0;
function walk(p){for(const item of fs.readdirSync(p,{withFileTypes:true})){const next=path.join(p,item.name);if(item.isDirectory())walk(next);else if(item.name.endsWith('.json')){JSON.parse(fs.readFileSync(next,'utf8').replace(/^\uFEFF/,''));jsonFiles++;}}}walk(out);
const controls=parse(fs.readFileSync(path.join(dir,'step4-acceptance.csv'),'utf8').replace(/^\uFEFF/,''));
const scenes=parse(fs.readFileSync(path.join(dir,'step4-scenes.csv'),'utf8').replace(/^\uFEFF/,''));
const profiles=parse(fs.readFileSync(path.join(dir,'step4-profile-gaps.csv'),'utf8').replace(/^\uFEFF/,''));
assert.equal(controls.length,172);assert.equal(new Set(controls.map(r=>r.id)).size,172);assert.equal(profiles.length,172*8);
assert.equal(new Set(scenes.map(r=>r.id)).size,scenes.length);assert.equal(scenes.filter(r=>r.id.startsWith('S3-')).length,32);
for(const c of controls)assert.equal(profiles.filter(r=>r.control_id===c.id).length,8);
for(const row of scenes){for(const key of ['operation','expected','actual','status','evidence'])assert.ok(row[key],row.id+' missing '+key);}
const perf=read('performance.json');
const identity=read('performance/identity.json');
assert.deepEqual(read('performance/final-environment.json').power,identity.power);
for(const sample of Object.values(perf.measurements)){
 assert.equal(sample.environment.physicalBytes,50873262080);assert.equal(sample.environment.logicalProcessors,18);
 assert.equal(sample.environment.runtimeDirectory,perf.measurements.before.environment.runtimeDirectory);
 assert.equal(sample.environment.tabs,1);assert.equal(sample.environment.gpu,true);assert.equal(sample.environment.scripts,'none');
}
for(const [label,measurement] of Object.entries(perf.measurements)){
 for(const round of measurement.rounds){
  const samples=read('performance/'+label+'/run-'+round.round+'/samples.json');
  const last=samples.at(-1).elapsedMs,steady=samples.filter(s=>s.elapsedMs>=10000&&s.elapsedMs<=last-2000);
  assert.equal(steady.length,round.steadySamples);assert.equal(round.exitCode,0);assert.equal(round.passed,true);
  near(med(steady.map(s=>s.privateBytes))/1048576,round.privateMiBMedian);
  near(med(steady.map(s=>s.workingSetBytes))/1048576,round.workingSetMiBMedian);
  near(100*steady.reduce((a,s)=>a+s.cpuDeltaMs,0)/steady.reduce((a,s)=>a+s.intervalMs,0),round.cpuOneCorePercent);
 }
 assert.equal(measurement.comparable,true);
}
for(const comp of [perf.shortComparison,perf.idleComparison]){
 near(comp.after.privateMiBMedian-comp.before.privateMiBMedian,comp.privateDeltaMiB);
 near(comp.after.cpuOneCorePercent-comp.before.cpuOneCorePercent,comp.cpuDeltaPercentagePoints);
 assert.equal(comp.memoryPass,comp.privateDeltaMiB<=Math.max(30,comp.before.privateMiBMedian*.05));assert.equal(comp.cpuPass,comp.cpuDeltaPercentagePoints<=.5);
}
const native=read('native-summary.json');assert.equal(native.length,6);assert.equal(native.filter(r=>r.passed).length,2);assert.equal(native.filter(r=>r.exitCode===-1073740940).length,4);
for(const n of native)assert.equal(n.passed,n.exitCode===0&&n.markerPresent);
const tests=read('unit-tests.json');assert.equal(tests.counters.total,'725');assert.equal(tests.counters.passed,'725');assert.equal(tests.counters.failed,'0');
for(const p of ['browser/top-settings.json','browser/update.json']){const b=read(p);assert.equal(b.errors.length,0);assert.ok(b.results.every(r=>r.status==='passed'));}
const safety=read('source-safety.json');assert.equal(safety.checkedSourceFiles,268);assert.equal(safety.mismatches.length,0);assert.equal(safety.sourceStatusEntries,473);assert.equal(safety.sourceStatusUnchanged,true);assert.equal(safety.productDiffFromTestedCommit,'');assert.equal(safety.remainingDiagnosticProcesses.length,0);
const standard=read('standard-release-check.json');assert.equal(standard.updateWindowSmokeAbsent,true);assert.equal(standard.heroSettingsSmokeAbsent,true);
assert.ok(read('powershell-syntax.json').every(r=>r.errors.length===0));
let links=0;
for(const file of ['STEP4.md','README.md']){
 const text=fs.readFileSync(path.join(dir,file),'utf8');
 for(const m of text.matchAll(/\]\(([^)]+)\)/g)){
  if(/^(https?:|#)/.test(m[1]))continue;
  if(m[1]==='evidence/step4/handoff-validation.json'){links++;continue;}
  assert.ok(fs.existsSync(path.resolve(dir,m[1].split('#')[0])),file+' missing '+m[1]);links++;
 }
}
const result={checkedAt:new Date().toISOString(),jsonFiles,logicalControls:controls.length,scenes:scenes.length,profileRows:profiles.length,links,rawPerformanceRecomputed:true,sourceSafetyPassed:true,nativeFailuresPreserved:4,workflowAcceptance:false,note:'Evidence consistency only; does not turn failed/unverified application acceptance into a pass.'};
fs.writeFileSync(path.join(out,'handoff-validation.json'),JSON.stringify(result,null,2)+'\n');console.log(JSON.stringify(result));
assert.ok(fs.existsSync(path.join(out,'handoff-validation.json')));
