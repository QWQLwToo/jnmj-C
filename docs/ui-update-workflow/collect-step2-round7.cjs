// Focused startup evidence. Copies only explicit diagnostic reports, never user
// profiles, private assets, signed-byte fixtures or executable layouts.
const fs = require('node:fs'), path = require('node:path'), cp = require('node:child_process');
const crypto = require('node:crypto'), assert = require('node:assert/strict');
const base = 'docs/ui-update-workflow', out = `${base}/evidence/step2-round7`;
const read = p => JSON.parse(fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, ''));
const hash = p => crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const git = (...args) => cp.execFileSync('git', args, {encoding:'utf8', stdio:['ignore','pipe','ignore']}).trimEnd();
const ps = command => cp.execFileSync('powershell', ['-NoProfile','-Command',command], {encoding:'utf8'}).trim();
const median = a => { a = [...a].sort((a,b)=>a-b); return a.length ? (a[Math.floor((a.length-1)/2)] + a[Math.ceil((a.length-1)/2)])/2 : null; };
const p95 = a => [...a].sort((a,b)=>a-b)[Math.ceil(a.length*.95)-1];
function performance(label) {
  const root = `${out}/performance/${label}`, env = read(`${root}/environment.json`), run = read(`${root}/run-1/run.json`);
  const samples = read(`${root}/run-1/samples.json`), window = samples.filter(s=>s.elapsedMs>=10000 && s.elapsedMs<=samples.at(-1).elapsedMs-2000);
  const roles = ['native','browser','gpu-process','renderer','utility'].map(role=>({role,
    privateMiB:median(window.map(s=>s.members.filter(m=>m.role===role).reduce((n,m)=>n+m.privateBytes,0)/1048576)),
    count:median(window.map(s=>s.members.filter(m=>m.role===role).length))}));
  const probes=window.filter(s=>typeof s.wmNullMs==='number');
  return {physicalGiB:env.physicalBytes/1073741824,rounds:env.rounds,seconds:env.seconds,
    samples:samples.length,retainedSamples:window.length,windowFirstMs:window[0]?.elapsedMs,windowLastMs:window.at(-1)?.elapsedMs,
    privateMiB:median(window.map(s=>s.privateBytes/1048576)),workingSetMiB:median(window.map(s=>s.workingSetBytes/1048576)),
    processCount:median(window.map(s=>s.processCount)),cpuOneCorePercent:100*window.reduce((n,s)=>n+s.cpuDeltaMs,0)/window.reduce((n,s)=>n+s.intervalMs,0),
    wmNullP50Ms:median(probes.map(s=>s.wmNullMs)),wmNullP95Ms:p95(probes.map(s=>s.wmNullMs)),unresponsive:probes.filter(s=>!s.responsive).length,
    startupMs:run.result?.startupMs,exitCode:run.exitCode,fixturePassed:run.result?.passed,roles,
    optionalSettingsAbsentAtHandoff:run.result?.optionalSettingsAbsentAtHandoff??null};
}
function comparison() {
  const before=performance('before'),control=performance('control'),after=performance('after');
  const budget=Math.max(30,before.privateMiB*.05);
  return {method:'Registered order before/control/after, 1x30s each; unchanged sampler and >=10s through final-sample-minus2s. Private/WS medians; interval-weighted one-core CPU; WM_NULL nearest-rank p95. No GC/Trim or shifted window.',
    scope:'47.38GiB comparable NOT16GB. Pinned WebView159, GPU, one tab, no injection, fresh data heartbeat. External system load is uncontrolled; not real game idle or input-to-visible-frame. Single-run reference, not original3x30s/300s performance certification.',
    before,control,after,budgetMiB:budget,budgetChanged:false,
    afterMinusBeforeMiB:after.privateMiB-before.privateMiB,afterMinusControlMiB:after.privateMiB-control.privateMiB,
    cpuAfterMinusBeforePercentagePoints:after.cpuOneCorePercent-before.cpuOneCorePercent,
    singleRunPrivateWithinReferenceBudget:after.privateMiB-before.privateMiB<=budget,
    originalPerformanceGateAccepted:false};
}
if (!process.argv.includes('--verify')) {
  assert(!fs.existsSync(`${out}/inputs.json`),'Preserve sealed evidence; use --verify.');
  const copied=[], write=(p,v)=>{fs.mkdirSync(path.dirname(`${out}/${p}`),{recursive:true});fs.writeFileSync(`${out}/${p}`,JSON.stringify(v,null,2)+'\n');};
  const copy=(source,target)=>{assert(fs.existsSync(source),source);fs.mkdirSync(path.dirname(`${out}/${target}`),{recursive:true});fs.copyFileSync(source,`${out}/${target}`);copied.push({source,target,sha256:hash(source)});};
  for(const label of ['before','control','after']) for(const file of ['environment.json','run-1/run.json','run-1/samples.json','run-1/data/diagnostic-result.json']) copy(`artifacts/ui-step2-round7-performance/${label}/${file}`,`performance/${label}/${file}`);
  copy('artifacts/ui-step2-round7-runs.json','runs.json');
  for(const [label,pkg] of [['control','artifacts/ui-step3-r7-standard'],['standard','artifacts/ui-step3-step2-r7-standard'],['debug','artifacts/ui-step4-supplement-step2-r7-intent-debug']]) copy(`${pkg}/build-identity.json`,`build/${label}-identity.json`);
  for(const file of ['launch-result.json','identity.json','samples.json','report/result.txt','report/checkpoints.txt','report/supplemental.json']) copy(`artifacts/ui-step4-supplement-step2-r7-intent/${file}`,`native/intent/${file}`);
  copy('artifacts/ui-step2-round7-tests/step2-round7.trx','tests/step2-round7.trx');
  write('performance.json',comparison());
  const snapshot=read(`${base}/evidence/source-snapshot.json`),status=git('-c','core.quotePath=false','-C',snapshot.root,'status','--porcelain=v1','-uall').split(/\r?\n/).filter(Boolean);
  const command='$taskRoot='+JSON.stringify(path.resolve('.'))+';ConvertTo-Json -InputObject @(Get-CimInstance Win32_Process -Filter "Name=\'Jinnangdai.Client.exe\' OR Name=\'Jinnangdai.exe\'" | Where-Object {$_.ExecutablePath -like ($taskRoot+\'*\')} | Select-Object ProcessId,ExecutablePath)';
  write('safety.json',{at:new Date().toISOString(),originalRoot:snapshot.root,sourceFiles:snapshot.sourceFiles.length,statusEntries:status.length,
    mismatches:snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toUpperCase()).map(f=>f.path),
    statusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snapshot.status].sort()),remainingTaskClients:JSON.parse(ps(command)),branch:git('branch','--show-current'),
    powerSchemeObservedAfterRuns:ps('powercfg /getactivescheme'),
    scope:'Task worktree only. No version/Splash/original-directory merge, certificate import, purchase, signing, production update, install, upload, push, publication or unrelated-client control.'});
  const files=['Run-Step2Round7.ps1','collect-step2-round7.cjs','Measure-Baseline.ps1','Build-Step3Diagnostic.ps1','Build-SupplementalDebug.ps1','Run-SupplementalNative.ps1','STEP4-ROUND7.md',
    'evidence/step4-round7/performance.json','evidence/step4-round7/native-summary.json','evidence/step4-round7/browser-check.json',
    'evidence/step3-round2/official-references.json'].map(p=>`${base}/${p}`);
  const sources=['src-csharp/Jinnangdai.Shell/App.xaml.cs','src-csharp/Jinnangdai.Shell/Views/MainWindow.HeroUI.cs','src-csharp/Jinnangdai.Shell/Views/MainWindow.Diagnostics.cs',
    'src-csharp/Jinnangdai.Shell/Helpers/SupplementalAcceptanceSmoke.cs','src-csharp/Jinnangdai.Tests/StartupSurfaceContractTests.cs','src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj',
    '.heroui-docs/react/getting-started/(overview)/design-principles.mdx','src-ui/package-lock.json'];
  write('inputs.json',{sourceParent:'d6e77eda1f0436e80f3c6ea116434ac7d1cda596',sourceHead:git('rev-parse','HEAD'),files:[...files,...sources].map(p=>({path:p,sha256:hash(p)})),copied,
    officialReferencePolicy:'Existing HeroUI3.2.8/authorizedPro1.0.1 unchanged. Read repository design principles; no new component, Pro use or host rewrite. Online reference fetch returned no readable content this round; not claimed freshly version-verified.',
    allFourGoalsComplete:false,releaseApproved:false});
}
const inputs=read(`${out}/inputs.json`);
for(const f of inputs.files) assert.equal(hash(f.path),f.sha256,f.path);
for(const f of inputs.copied){assert.equal(hash(f.source),f.sha256,f.source);assert.equal(hash(`${out}/${f.target}`),f.sha256,f.target);}
const perf=read(`${out}/performance.json`);assert.deepEqual(perf,comparison());
for(const label of ['before','control','after']){assert.equal(perf[label].exitCode,0);assert(perf[label].fixturePassed);assert(perf[label].retainedSamples>5);}
assert.equal(perf.after.optionalSettingsAbsentAtHandoff,true);assert.equal(perf.budgetChanged,false);assert.equal(perf.originalPerformanceGateAccepted,false);
const runs=read(`${out}/runs.json`);assert.deepEqual(runs.map(r=>r.label),['before','control','after']);assert(runs.every(r=>r.exitCode===0));
const launch=read(`${out}/native/intent/launch-result.json`),phases=read(`${out}/native/intent/report/supplemental.json`);
assert.equal(launch.exitCode,0);assert(launch.passed);assert.match(fs.readFileSync(`${out}/native/intent/report/result.txt`,'utf8'),/HERO_SETTINGS_PASSED/);
for(const phase of ['intent-initial','intent-pointer-prepared','intent-expanded','intent-released']) assert(phases.some(p=>p.phase===phase),phase);
const released=phases.find(p=>p.phase==='intent-released').data;assert(released.settingsOwnerAbsent&&released.settingsCoreAbsent&&released.terminalCoreAbsent);
const safety=read(`${out}/safety.json`);assert.equal(safety.sourceFiles,268);assert.equal(safety.statusEntries,473);assert(safety.statusUnchanged);assert.deepEqual(safety.mismatches,[]);assert.deepEqual(safety.remainingTaskClients,[]);
for(const [label,pkg,key] of [['standard','artifacts/ui-step3-step2-r7-standard','clientSha256'],['debug','artifacts/ui-step4-supplement-step2-r7-intent-debug','dllSha256']]) {
  const identity=read(`${out}/build/${label}-identity.json`);assert.equal(hash(`${pkg}/Jinnangdai.Client.dll`),identity[key]);
  for(const f of identity.sources) assert.equal(hash(f.path),f.sha256,f.path);
}
const trx=fs.readFileSync(`${out}/tests/step2-round7.trx`,'utf8'),counters=trx.match(/<Counters ([^>]+)\/>/)[1];
const count=Object.fromEntries([...counters.matchAll(/(\w+)="(\d+)"/g)].map(m=>[m[1],+m[2]]));assert.equal(count.failed,0);assert.equal(count.total,count.passed);assert(count.passed>=2);
let links=0;const report=`${base}/STEP2-ROUND7.md`;if(fs.existsSync(report))for(const m of fs.readFileSync(report,'utf8').matchAll(/\]\(([^)]+)\)/g))if(!/^https?:/.test(m[1])){assert(fs.existsSync(path.resolve(base,m[1])),m[1]);links++;}
console.log(JSON.stringify({verified:true,inputHashes:inputs.files.length,rawCopies:inputs.copied.length,nativeIntentPassed:true,testCounters:count,performance:perf,links,allFourGoalsComplete:false,releaseApproved:false},null,2));
