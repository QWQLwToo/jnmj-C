const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const base='docs/ui-update-workflow',out=base+'/evidence/step3-round2';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
let jsonCount=1; // The validation record written below is also a JSON file.
function walk(p){for(const name of fs.readdirSync(p)){const file=path.join(p,name);if(fs.statSync(file).isDirectory())walk(file);else if(name.endsWith('.json')){read(file);if(name!=='handoff-validation.json')jsonCount++;}}}
walk(out);
const counts=read(out+'/counts.json'),native=read(out+'/native-summary.json');
assert.equal(counts.nativeRuns,native.length);
for(const n of native){const file=n.report?base+'/'+n.report:null;const report=file&&fs.existsSync(file)?fs.readFileSync(file,'utf8'):'';assert.equal(n.passed,n.exitCode===0&&report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'));}
assert(native.some(n=>n.name==='ui-step3-r2-final-main-direct'&&!n.passed&&n.exitCode===1));
assert(native.some(n=>n.name==='ui-step3-r2-final-exit3'&&!n.passed&&n.exitCode===0&&!n.markerPresent));
for(const name of ['ui-step3-r2-final-exit4','ui-step3-r2-final-main4','ui-step3-r2-final-signed-direct'])assert(native.some(n=>n.name===name&&n.passed),'Missing final native run '+name);
const tests=read(out+'/unit-tests.json');assert.equal(tests[0].counters.failed,4);assert.equal(tests.at(-1).counters.passed,732);assert.equal(tests.at(-1).counters.notExecuted,0);
for(const test of tests)assert.equal(test.sha256,hash(test.path));
for(const build of read(out+'/build-fingerprints.json'))for(const file of build.files)assert.equal(file.sha256,hash('artifacts/'+build.name+'/'+file.file));
for(const file of read(out+'/test-inputs.json').files)assert.equal(file.sha256,hash(file.path));
const signed=read(out+'/native/ui-step3-r2-signed-native1/report/signed-fixture.json');
assert(signed.hiddenAfter>signed.hiddenBefore);assert.equal(signed.finalBytes,signed.bytes);assert.equal(signed.Installs,0);assert.equal(signed.Downloads,2);
const safety=read(out+'/source-safety.json');assert.equal(safety.checkedSourceFiles,268);assert.equal(safety.sourceStatusEntries,473);assert.equal(safety.sourceStatusUnchanged,true);assert.deepEqual(safety.mismatches,[]);assert.deepEqual(safety.remainingDiagnosticProcesses,[]);
const csv=fs.readFileSync(base+'/step3-round2-acceptance.csv','utf8');const ids=[...csv.matchAll(/^"(W[^"]+)"/gm)].map(m=>m[1]);assert.equal(ids.length,37);assert.equal(new Set(ids).size,37);
const missing=[];const doc=fs.readFileSync(base+'/STEP3-ROUND2.md','utf8');
for(const m of doc.matchAll(/\]\(([^)]+)\)/g)){const file=m[1].split('#')[0];if(!/^https?:/.test(file)&&!fs.existsSync(path.resolve(base,file)))missing.push(file);}
assert.deepEqual(missing,[]);
const validation={jsonFiles:jsonCount,updateScenarioIds:ids.length,uniqueIds:new Set(ids).size,missingDocumentLinks:missing,rawHashesRecomputed:true,historicalFailuresPreserved:true,finalNativeReportsAndExitCodesVerified:true,fullyAcceptedControls:0};
fs.writeFileSync(out+'/handoff-validation.json',JSON.stringify(validation,null,2)+'\n');console.log(JSON.stringify(validation));
