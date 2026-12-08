const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process'),assert=require('node:assert/strict');
const base='docs/ui-update-workflow',out=base+'/evidence/step4-supplement';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const digest=b=>crypto.createHash('sha256').update(b).digest('hex').toUpperCase(),hash=p=>digest(fs.readFileSync(p));
const median=a=>{a=[...a].sort((a,b)=>a-b);return a.length?(a.length%2?a[a.length>>1]:(a[a.length/2-1]+a[a.length/2])/2):null;};
const near=(a,b)=>assert(Math.abs(a-b)<1e-8,`${a} != ${b}`);
const feedbackValid=s=>s.matched&&s.passed&&s.after===s.expected&&s.before!==s.expected&&Number.isFinite(s.firstObservedMs)&&s.firstObservedMs>=0&&s.confirmedMs>=s.firstObservedMs&&s.polls>=2&&s.maskPixels>=12&&s.templateContrast>0&&s.hwnd>0;
let jsonFiles=0;function walk(p){for(const n of fs.readdirSync(p)){const f=path.join(p,n);if(fs.statSync(f).isDirectory())walk(f);else if(n.endsWith('.json')){read(f);if(n!=='validation.json')jsonFiles++;}}}walk(out);
for(const f of read(out+'/copies.json')){assert.equal(hash(f.source),f.sha256);assert.equal(hash(out+'/'+f.target),f.sha256);}
const inputs=read(out+'/inputs.json');for(const f of inputs.files)assert.equal(hash(f.path),f.sha256);
for(const p of inputs.packages)for(const f of p.files)assert.equal(hash('artifacts/'+p.name+'/'+f.file),f.sha256);
const historical=cp.execFileSync('git',['show','f02a370:'+inputs.historicalReport.path]);assert.equal(digest(historical),inputs.historicalReport.sha256);assert.equal(hash(inputs.historicalReport.path),inputs.historicalReport.sha256);
// Historical diagnostic hashes are checked against their actual historical
// revision, not the new supplemental source. Do not rewrite earlier evidence.
for(const f of read(base+'/evidence/step4-round3/test-inputs.json').files){
 const historicalBlob=cp.execFileSync('git',['show','f02a370:'+f.path]);
 const crlf=Buffer.from(historicalBlob.toString('utf8').replace(/\r?\n/g,'\r\n'));
 if([digest(historicalBlob),digest(crlf)].includes(f.sha256))continue;
 const checkedOut=fs.readFileSync(f.path);
 assert.equal(digest(checkedOut),f.sha256,f.path+': original working-tree bytes');
 assert.deepEqual(Buffer.from(checkedOut.toString('utf8').replace(/\r\n/g,'\n')),historicalBlob,f.path+': original Git content');
}
const runs=read(out+'/runs.json');let rawSamples=0,feedbackSamples=0,cycles=0;
for(const r of runs){
 const p=out+'/runs/'+r.name,a=read(p+'/samples.json');assert(a.length>0);
 assert.equal(hash(path.join(r.identity.package,'Jinnangdai.Client.dll')),r.identity.clientSha256);
 for(const s of a){rawSamples++;near(s.privateBytes,s.members.reduce((n,m)=>n+m.privateBytes,0));near(s.workingSetBytes,s.members.reduce((n,m)=>n+m.workingSetBytes,0));near(s.cpuDeltaMs,s.members.reduce((n,m)=>n+m.cpuDeltaMs,0));near(s.cpuOneCorePercent,100*s.cpuDeltaMs/s.intervalMs);assert.equal(s.processCount,s.members.length);assert(s.intervalMs>0);}
 for(const phase of Object.keys(r.phases)){const g=a.filter(s=>s.phase===phase),steady=g.filter(s=>s.elapsedMs>=g[0].elapsedMs+2000&&s.elapsedMs<=g.at(-1).elapsedMs-2000),v=r.phases[phase];assert.equal(v.samples,steady.length);assert.equal(v.privateMiB,median(steady.map(s=>s.privateBytes/1048576)));assert.equal(v.workingSetMiB,median(steady.map(s=>s.workingSetBytes/1048576)));if(steady.length)near(v.cpuOneCorePercent,100*steady.reduce((n,s)=>n+s.cpuDeltaMs,0)/steady.reduce((n,s)=>n+s.intervalMs,0));}
 if(r.launch.passed){assert.equal(r.launch.exitCode,0);const report=fs.readFileSync(p+'/report/result.txt','utf8');assert(report.includes(r.identity.mode==='lifecycle'?'HERO_SETTINGS_PASSED':'UPDATE_WINDOW_PASSED'));}
 if(r.cycles.length){cycles+=r.cycles.length;assert(r.cycles.every(c=>c.closed&&c.surfaceReleased));if(r.launch.passed){assert.equal(r.sections.length,9);assert(r.naturalRecovery.length>0);for(const series of new Set(r.cycles.map(c=>c.series)))assert.equal(r.cycles.filter(c=>c.series===series).length,50);}}
 if(r.feedback){const f=read(p+'/report/feedback.json');feedbackSamples+=f.samples.length;assert(f.samples.every(feedbackValid));near(r.feedback.p50,median(f.samples.map(s=>s.firstObservedMs)));const sorted=f.samples.map(s=>s.firstObservedMs).sort((a,b)=>a-b);near(r.feedback.p95,sorted[Math.ceil(sorted.length*.95)-1]);if(r.driver?.feedbackPassed){assert.equal(f.samples.length,20);const t=read(p+'/report/templates.json');assert.equal(t.offState,'false');assert.equal(t.onState,'true');assert.equal(t.restoredState,'false');assert(t.geometry.width>0&&t.geometry.height>0);}}
 if(r.systemMenu&&!r.systemMenu.closedByEscape){assert(!r.launch.passed);assert(r.systemMenu.flags&4);if('escapeDownAccepted' in r.systemMenu){assert(r.systemMenu.afterFlags&4);assert.equal(r.systemMenu.escapeDownAccepted,1);assert.equal(r.systemMenu.escapeUpAccepted,1);}}
}
const update=runs.find(r=>r.identity.mode==='update'&&r.launch.passed);assert(update);
const updateReport=fs.readFileSync(out+'/runs/'+update.name+'/report/result.txt','utf8');for(const text of ['phase probe restores same HWND and one real byte transfer','phase probe cancellation removes partial bytes','phase probe never invokes installation'])assert(updateReport.includes(text));
const u=read(out+'/runs/'+update.name+'/report/phases.json'),start=name=>u.find(v=>v.name===name&&v.kind==='start'),end=name=>u.find(v=>v.name===name&&v.kind==='end');
for(const name of ['visible-idle','visible-downloading','hidden-downloading','restored-downloading','hidden-cancelled-idle']){assert(new Date(end(name).at)-new Date(start(name).at)>=29000);assert(update.phases[name].samples>=20);}
assert(end('hidden-downloading').bytes>start('hidden-downloading').bytes);assert(!start('hidden-downloading').visible&&!end('hidden-downloading').visible);
const comp=read(out+'/comparison.json');if(comp.comparable){const b=runs.find(r=>r.name===comp.before.name),a=runs.find(r=>r.name===comp.after.name);for(const r of [b,a]){assert.equal(r.feedback.samples,20);assert(r.feedback.passed&&r.diagnostic.passed&&r.driver.feedbackPassed);assert.equal(r.driver.quiescentSeconds,90);assert.equal(r.launch.exitCode,0);assert.equal(r.identity.physicalBytes,50873262080);assert(r.phases['quiescent-idle'].samples>=60&&r.phases['quiescent-idle'].elapsedMs>=85000);}near(comp.delta.privateMiB,a.phases['quiescent-idle'].privateMiB-b.phases['quiescent-idle'].privateMiB);near(comp.delta.p95Ms,a.feedback.p95-b.feedback.p95);assert.deepEqual(b.identity.tools,a.identity.tools);}
for(const c of read(out+'/lifecycle-comparison.json')){
 const raw=read(out+'/runs/'+c.name+'/samples.json');
 for(const [phase,value] of [['baseline-idle',c.cold],['recovery-idle-1',c.firstWarmRecovery],['recovery-idle-2',c.secondWarmRecovery]]){const g=raw.filter(s=>s.phase===phase),end=g.at(-1).elapsedMs,s=g.filter(s=>s.elapsedMs>=end-20000&&s.elapsedMs<=end-2000);assert.equal(value.samples,s.length);near(value.privateMiB,median(s.map(v=>v.privateBytes/1048576)));near(value.workingSetMiB,median(s.map(v=>v.workingSetBytes/1048576)));near(value.cpuOneCorePercent,100*s.reduce((n,v)=>n+v.cpuDeltaMs,0)/s.reduce((n,v)=>n+v.intervalMs,0));}
 near(c.warmPrivateDeltaMiB,c.secondWarmRecovery.privateMiB-c.firstWarmRecovery.privateMiB);near(c.toleranceMiB,Math.max(30,c.firstWarmRecovery.privateMiB*.05));assert.equal(c.warmMemoryWithinTolerance,c.warmPrivateDeltaMiB<=c.toleranceMiB);
}
const sampleRun=runs.find(r=>r.feedback?.passed);assert(sampleRun);const sample=read(out+'/runs/'+sampleRun.name+'/report/feedback.json').samples[0];assert(feedbackValid(sample));
for(const invalid of [{...sample,matched:false},{...sample,after:sample.before},{...sample,firstObservedMs:-1},{...sample,confirmedMs:sample.firstObservedMs-1},{...sample,polls:1},{...sample,maskPixels:0}])assert(!feedbackValid(invalid));
const safety=read(out+'/safety.json');assert.equal(safety.checkedSourceFiles,268);assert.equal(safety.sourceStatusEntries,473);assert(safety.sourceStatusUnchanged);assert.deepEqual(safety.mismatches,[]);assert.deepEqual(safety.remainingClients,[]);
const sourceDiff=safety.sourceChanges.split(/\r?\n/).filter(Boolean);assert(sourceDiff.every(p=>/Helpers\/(HeroSettingsSmoke|TrustedUpdateWindowSmoke|SupplementalAcceptanceSmoke)\.cs$/.test(p)));
for(const name of ['HeroSettingsSmoke','SupplementalAcceptanceSmoke','TrustedUpdateWindowSmoke']){const source=fs.readFileSync('src-csharp/Jinnangdai.Shell/Helpers/'+name+'.cs','utf8').replace(/^\uFEFF/,'');assert(/^#if DEBUG(?: \|\| UPDATE_WINDOW_SMOKE)?\r?\n/.test(source));assert(source.trimEnd().endsWith('#endif'));}
function csvRows(file){const s=fs.readFileSync(base+'/'+file,'utf8');let rows=[],row=[],v='',q=false;for(let i=0;i<s.length;i++){const c=s[i];if(c==='"'){if(q&&s[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}const h=rows.shift();return rows.map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]||''])));}
const counts=read(out+'/counts.json');let evidenceReferences=0;
for(const [file,total] of [['step4-supplement-acceptance.csv',172],['step4-supplement-profile-gaps.csv',1376],['step4-supplement-scenes.csv',counts.scenes]]){const rows=csvRows(file);assert.equal(rows.length,total);assert.equal(new Set(rows.map(r=>r.id)).size,total);for(const r of rows){assert(r.status);for(const ref of r.evidence.split(';').map(s=>s.trim()).filter(Boolean)){assert(fs.existsSync(path.resolve(base,ref)),file+': '+ref);evidenceReferences++;}}}
assert.equal(counts.fullyAcceptedControls,0);assert(counts.failedControls>=1);const controls=csvRows('step4-supplement-acceptance.csv');assert(controls.find(r=>r.id==='T05').status.startsWith('失败'));assert.equal(controls.find(r=>r.id==='W13').historical_status,'失败/阻塞（直启终态取证）');
let links=0;for(const m of fs.readFileSync(base+'/STEP4-SUPPLEMENT.md','utf8').matchAll(/\]\(([^)]+)\)/g)){const p=m[1].split('#')[0];if(!/^https?:/.test(p)){links++;if(path.resolve(base,p)!==path.resolve(out+'/validation.json'))assert(fs.existsSync(path.resolve(base,p)),p);}}
const syntax=read(out+'/syntax.json');assert.deepEqual(syntax.powershellErrors,[]);assert.deepEqual(syntax.nodeErrors,[]);
const result={jsonFiles,rawSamplesRecomputed:rawSamples,feedbackSamplesRecomputed:feedbackSamples,invalidFeedbackMutationsRejected:6,lifecycleCycles:cycles,runs:runs.length,wholePassed:runs.filter(r=>r.launch.passed).length,failed:runs.filter(r=>!r.launch.passed).length,menuFailures:runs.filter(r=>r.systemMenu?.shown&&!r.systemMenu.closedByEscape).length,comparisonAvailable:comp.comparable,evidenceReferences,documentLinks:links,logicalControls:172,profiles:1376,scenes:counts.scenes,fullyAcceptedControls:0,sourceHashesUnchanged:268,sourceStatusUnchanged:473,historicalSourcePinsCheckedAt:'f02a370'};
fs.writeFileSync(out+'/validation.json',JSON.stringify(result,null,2)+'\n');console.log(JSON.stringify(result));
