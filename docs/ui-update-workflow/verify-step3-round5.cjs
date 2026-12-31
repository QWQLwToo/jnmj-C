// Evidence consistency, never a full product or release approval.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const base='docs/ui-update-workflow',out=base+'/evidence/step3-round5';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const inputs=read(out+'/inputs.json');
for(const f of inputs.files)assert.equal(hash(f.path),f.sha256,f.path);
for(const f of inputs.copied){assert.equal(hash(f.source),f.sha256,f.source);assert.equal(hash(out+'/'+f.path),f.sha256,f.path);}
const identity=read(out+'/build-identity.json'),build=read(out+'/build.json');
for(const f of identity.sources)assert.equal(hash(f.path),f.sha256,f.path);
for(const f of build.files)assert.equal(hash(build.package+'/'+f.file),f.sha256,f.file);
assert.equal(identity.clientSha256,build.files.find(f=>f.file==='Jinnangdai.Client.dll').sha256);
const before=read(out+'/build-before-icons.json'),runs=read(out+'/native-summary.json');assert.equal(runs.length,8);
for(const r of runs){
 assert.equal(r.launch.clientSha256,r.name.startsWith('ui-step3-r5-complete-')?identity.clientSha256:before.clientSha256);
 if(r.passed){assert.equal(r.scriptExitCode,0);assert.equal(r.launch.exitCode,0);assert(r.marker);if(r.requiresTerminal){assert(r.terminalValid);assert(r.externalValid);}}
 if(r.passed&&r.lifetime){const expiry=r.lifetime.find(x=>x.phase==='natural-expiry').data;assert.equal(expiry.configuredSeconds,20);assert(expiry.elapsedMs>=25000);assert(expiry.cachedClosed&&expiry.settingsOwnerNull&&expiry.settingsCoreNull);assert.equal(expiry.settingsHwndExists,false);assert(expiry.updateHwndExists&&!expiry.updateVisible);assert.equal(expiry.ActiveDownloads,1);assert.equal(expiry.Downloads,1);assert.equal(r.menu.length,6);for(const m of r.menu){assert(m.focusRestored&&m.observation.Closed);assert.equal(m.observation.EscapeDown,1);assert.equal(m.observation.EscapeUp,1);assert.equal(m.observation.CleanupEscapes,0);}}
 if(r.passed&&r.signed){assert.equal(r.signed.Installs,0);assert(r.signed.hiddenAfter>r.signed.hiddenBefore);assert.equal(r.signed.finalBytes,r.signed.bytes);}
}
const units=read(out+'/unit-tests.json').counters;assert.equal(units.failed,0);assert.equal(units.notExecuted,0);assert(units.passed>0);assert.equal(units.passed,units.total);
const safety=read(out+'/safety.json');assert.equal(safety.checkedSourceFiles,268);assert.deepEqual(safety.mismatches,[]);assert.equal(safety.originalStatusEntries,473);assert(safety.originalStatusUnchanged);assert.deepEqual(safety.remainingDiagnosticProcesses,[]);assert.equal(safety.trustDiff,'');assert.deepEqual(safety.productChanges.sort(),['src-csharp/Jinnangdai.Shell/Helpers/HeroOverlayWindow.cs','src-csharp/Jinnangdai.Shell/Views/MainWindow.HeroUI.cs','src-ui/src/Overlay.tsx','src-ui/src/Settings.tsx','src-ui/src/bridge.ts','src-ui/src/style.css'].sort());
const standard=read(out+'/standard-build.json');assert.equal(hash(standard.package+'/Jinnangdai.Client.dll'),standard.sha256);assert(Object.values(standard.excludedDiagnosticTypes).every(Boolean));assert(standard.productionFixtureHtmlAbsent);
for(const name of ['settled','basic']){const b=read(out+'/browser/'+(name==='basic'?'basic':'icons-'+name)+'.json');assert.deepEqual(b.errors,[]);assert(b.results.every(r=>r.status==='passed'));}
assert.equal(read(out+'/browser/icons-first.json').results.filter(r=>r.status==='failed').length,2);assert.equal(read(out+'/browser/icons-final.json').errors.length,1);
const scope=read(out+'/scope.json');for(const f of scope.inherited)assert.equal(hash(f.path),f.sha256,f.path);assert.equal(scope.fullyAcceptedControls,0);assert.equal(scope.newPerformanceMeasurements,0);
for(const f of read(out+'/powershell-syntax.json'))assert.deepEqual(f.errors,[]);
const doc=fs.readFileSync(base+'/STEP3-ROUND5.md','utf8'),links=[...doc.matchAll(/\[[^\]]+\]\(([^)]+)\)/g)].map(x=>x[1]);for(const link of links)assert(fs.existsSync(path.resolve(base,link)),link);
const jsonFiles=fs.readdirSync(out,{recursive:true}).filter(f=>String(f).endsWith('.json')&&String(f)!=='validation.json');for(const f of jsonFiles)read(path.join(out,String(f)));
const result={jsonFiles:jsonFiles.length+1,copiedFiles:inputs.copied.length,runs:runs.length,passed:runs.filter(r=>r.passed).length,failed:runs.filter(r=>!r.passed).length,unitTests:units.passed,browserFinalGroups:8,localDocumentLinks:links.length,productCodeChanges:6,allFourGoalsComplete:false,releaseApproved:false};
fs.writeFileSync(out+'/validation.json',JSON.stringify(result,null,2)+'\n');console.log(JSON.stringify(result));
