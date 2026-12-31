const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),assert=require('node:assert/strict');
const folder=__dirname,evidence=path.join(folder,'evidence/step3');
const read=p=>JSON.parse(fs.readFileSync(path.join(evidence,p),'utf8').replace(/^\uFEFF/,''));
function allFiles(p){return fs.readdirSync(p,{withFileTypes:true}).flatMap(x=>x.isDirectory()?allFiles(path.join(p,x.name)):[path.join(p,x.name)]);}
const jsons=allFiles(evidence).filter(p=>p.endsWith('.json'));for(const p of jsons)JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const tests=read('unit-tests.json').counters;assert.equal(tests.total,'725');assert.equal(tests.passed,'725');assert.equal(tests.failed,'0');
const browser=read('browser/3/result.json');assert.equal(browser.results.length,9);assert(browser.results.every(x=>x.status==='passed'));assert.equal(browser.errors.length,0);
const native=read('native-summary.json');assert.equal(native.length,8);assert.equal(native.filter(x=>x.passed).length,2);
assert(native.find(x=>x.name==='ui-step3-native-launcher-4').assertionMarker);assert(!native.find(x=>x.name==='ui-step3-native-launcher-4').passed);
const source=read('source-safety.json');assert.equal(source.checkedFiles,268);assert.equal(source.mismatches.length,0);assert.equal(source.sourceStatusEntries,473);assert(source.sourceStatusUnchanged);
const production=read('production-fixture-check.json');assert.equal(production.fixtureLeaks.length,0);assert(production.diagnosticTypeAbsent&&production.devEntriesAbsent);
assert(read('official-references.json').pages.every(p=>p.status===200));assert(read('powershell-syntax.json').every(p=>p.errors.length===0));
const csv=cp.execFileSync('powershell',['-NoProfile','-Command',"[Console]::OutputEncoding=[Text.Encoding]::UTF8;ConvertTo-Json -InputObject @(Import-Csv 'docs/ui-update-workflow/step3-update-acceptance.csv') -Depth 3"],{encoding:'utf8',cwd:path.resolve(folder,'../..')});
const rows=JSON.parse(csv.replace(/^\uFEFF/,''));assert.equal(rows.length,32);assert.equal(new Set(rows.map(r=>r.id)).size,32);assert(rows.every(r=>r.status&&r.evidence&&r.unverified_reason));assert.equal(rows.find(r=>r.id==='W13-c').status,'失败阻塞');
const links=[];for(const doc of ['STEP3.md']){
 const content=fs.readFileSync(path.join(folder,doc),'utf8');for(const match of content.matchAll(/\]\(([^)]+)\)/g)){
  if(/^(https?:|#)/.test(match[1]))continue;const target=path.resolve(folder,decodeURIComponent(match[1].split('#')[0]));assert(fs.existsSync(target),'Missing document link: '+match[1]);links.push(match[1]);
 }
}
for(const file of ['collect-step3-evidence.cjs','check-step3-references.cjs','test-update-window.cjs','verify-step3-handoff.cjs'])cp.execFileSync(process.execPath,['--check',path.join(folder,file)]);
const result={checkedAt:new Date().toISOString(),jsonFiles:jsons.length,csvRows:rows.length,uniqueIds:32,localDocumentLinks:links.length,cjsSyntaxFiles:4,powershellSyntaxFiles:2,unitPassed:725,browserGroupsPassed:9,nativeRunsPassed:2,nativeRunsFailed:6,unresolvedNativeHeapCorruption:true,sourceUnchanged:true,productionFixtureAbsent:true};
fs.writeFileSync(path.join(evidence,'handoff-check.json'),JSON.stringify(result,null,2)+'\n');console.log(JSON.stringify(result,null,2));
