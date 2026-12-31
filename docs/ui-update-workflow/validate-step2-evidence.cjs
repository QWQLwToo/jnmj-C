const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const root='docs/ui-update-workflow/evidence/step2';
const read=name=>JSON.parse(fs.readFileSync(path.join(root,name),'utf8').replace(/^\uFEFF/,''));
const files=fs.readdirSync(root,{recursive:true}).filter(name=>fs.statSync(path.join(root,name)).isFile());
const json=files.filter(name=>name.endsWith('.json'));for(const file of json)read(file);
assert.equal(files.some(name=>/\.(pfx|p12|db)$|vault\.json|^profile[\\/]/i.test(name)),false);
const csv=fs.readFileSync('docs/ui-update-workflow/step2-acceptance.csv','utf8').trim().split(/\r?\n/).slice(1),ids=csv.map(line=>line.match(/^"([^"]+)"/)[1]);
assert.equal(ids.length,172);assert.equal(new Set(ids).size,172);
const safety=read('source-safety.json');assert.equal(safety.checkedSourceFiles,268);assert.deepEqual(safety.mismatches,[]);assert.equal(safety.sourceStatusMatchesConfirmation,true);
const performance=read('performance.json');for(const key of ['ui-step2-before','ui-step2-before-idle','ui-step2-final','ui-step2-final-idle']){
 assert.ok(performance.measurements[key],key+' missing');
 for(const round of performance.measurements[key].rounds){assert.equal(round.passed,true);assert.equal(round.exitCode,0);assert.ok(round.steadySamples>0);}
}
assert.equal(performance.measurements['ui-step2-before'].rounds.length,3);
assert.equal(performance.measurements['ui-step2-final'].rounds.length,3);
assert.equal(performance.measurements['ui-step2-before-idle'].environment.seconds,300);
assert.equal(performance.measurements['ui-step2-final-idle'].environment.seconds,300);
// Final launches failed. Validate their negative evidence, never replace them with an earlier package.
for(const key of ['ui-step2-verified','ui-step2-verified-retry']){
 const attempt=performance.measurements[key];assert.ok(attempt,key+' missing');
 assert.equal(attempt.environment.rounds,3);assert.equal(attempt.comparable,false);
 assert.equal(attempt.rounds.length,1);assert.equal(attempt.rounds[0].exitCode,-1073740940);
 assert.equal(attempt.rounds[0].steadySamples,0);assert.equal(attempt.acrossRoundMedians,null);
}
assert.deepEqual(performance.measurements['ui-step2-verified'].environment.packageHashes,performance.measurements['ui-step2-verified-retry'].environment.packageHashes);
if(performance.finalMeasurement){
 assert.equal(performance.finalMeasurement,'ui-step2-verified-clean');
 const clean=performance.measurements[performance.finalMeasurement],idle=performance.measurements[performance.finalMeasurement+'-idle'];
 assert.equal(clean.comparable,true);assert.equal(clean.rounds.length,3);
 assert.equal(idle.comparable,true);assert.equal(idle.environment.seconds,300);
 for(const round of [...clean.rounds,...idle.rounds]){assert.equal(round.passed,true);assert.equal(round.exitCode,0);assert.ok(round.steadySamples>0);}
 assert.deepEqual(clean.environment.packageHashes,idle.environment.packageHashes);
 assert.ok(performance.comparison);
}else{assert.equal(performance.finalMeasurement,null);assert.equal(performance.comparison,null);}
assert.ok(performance.finalLimitations.length>0);assert.equal(performance.preliminaryBoundedCacheComparison.cpuPass,false);
for(const entry of read('powershell-syntax.json'))assert.deepEqual(entry.errors,[]);
const unit=read('unit-tests.json');assert.ok(unit.counters.includes('passed="705"'));assert.ok(unit.counters.includes('failed="0"'));assert.equal(unit.gateCases.length,3);unit.gateCases.forEach(test=>assert.equal(test.outcome,'Passed'));
const browser=read('browser/after-6.json');assert.equal(browser.results.length,12);assert.deepEqual(browser.errors,[]);browser.results.forEach(test=>assert.equal(test.status,'passed'));
const latency=browser.results.find(test=>test.name.includes('latency')).data;assert.equal(latency.samples.length,20);
const reportText=fs.readFileSync('docs/ui-update-workflow/STEP2.md','utf8');
assert.equal(reportText.includes('将在测量结束后填入'),false);
for(const match of reportText.matchAll(/\]\(([^)]+)\)/g))if(!/^https?:/.test(match[1]))assert.ok(fs.existsSync(path.resolve('docs/ui-update-workflow',match[1].split('#')[0])),match[1]+' missing');
const nativeClean=read('native/native-clean/launch-result.json');assert.equal(nativeClean.exitCode,-1073740940);
const uiRoot='src-csharp/Jinnangdai.Resources/obj/x64/Release/ui',uiFiles=fs.readdirSync(uiRoot,{recursive:true}).filter(name=>fs.statSync(path.join(uiRoot,name)).isFile());
assert.equal(uiFiles.some(name=>/interaction-fixture|fixture\.ts/.test(name)),false);
const report={capturedAt:new Date().toISOString(),evidenceStatus:'recorded_with_explicit_blockers',jsonFilesParsed:json.length,acceptanceRows:ids.length,sourceFilesUnchanged:safety.checkedSourceFiles,unitPassed:705,browserGroupsPassed:12,localReportLinksValid:true,productionFixtureEntryExcluded:true,nativeFinalExitCode:nativeClean.exitCode,finalPerformanceStatus:performance.finalMeasurement?'measured_on_clean_rebuild':'blocked_no_complete_final_comparison',performanceShortWindowGates:performance.comparison,preliminaryShortWindowGates:performance.preliminaryBoundedCacheComparison,
 note:'Validates the evidence records including both failed incremental launches, NOT all product acceptance. Native crash/tooltip and any failed or unavailable performance gates remain blockers; clean-rebuild results must be judged separately.'};
fs.writeFileSync(path.join(root,'validation.json'),JSON.stringify(report,null,2)+'\n');console.log(JSON.stringify(report));
