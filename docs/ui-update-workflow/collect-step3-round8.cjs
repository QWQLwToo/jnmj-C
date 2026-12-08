// A single targeted current-byte run, not a new full acceptance matrix.
const fs = require('node:fs'), path = require('node:path'), cp = require('node:child_process');
const crypto = require('node:crypto'), assert = require('node:assert/strict');
const base = 'docs/ui-update-workflow', out = `${base}/evidence/step3-round8`;
const parent = '1b3054cfd7c1aac54a415d38a09f3ba5f43ae098';
const native = 'artifacts/ui-step3-r8-direct-exit';
const fixture = 'artifacts/ui-step3-r8-fixture', standard = 'artifacts/ui-step3-step2-r7-standard';
const hash = p => crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const read = p => JSON.parse(fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, ''));
const git = (...args) => cp.execFileSync('git', args, {encoding: 'utf8', stdio: ['ignore','pipe','ignore']}).trimEnd();
const write = (p, value) => {
  fs.mkdirSync(path.dirname(`${out}/${p}`), {recursive: true});
  fs.writeFileSync(`${out}/${p}`, JSON.stringify(value, null, 2) + '\n');
};
const terminalValid = t => !!t && t.source === 'last-main.Closed' && t.liveMainWindows === 0 && t.phase === 'stopped' &&
  !t.busy && t.workCompleted === true && t.activeDownloads === 0 && t.downloads === t.retiredDownloads &&
  t.updateOwnerReleased === true && t.updateClosed === true && t.updateHwndExists === false;
const externalValid = e => !!e && e.source === 'external-after-WaitForExit' && e.exitCode === 0 &&
  e.launcherExited === true && e.clientExited === true && e.updateHwndExists === false && e.updateHwndOwnerPid === 0;
function standardCheck() {
  const dll = fs.readFileSync(`${standard}/Jinnangdai.Client.dll`);
  const absent = s => !['utf8','utf16le'].some(encoding => dll.includes(Buffer.from(s, encoding)));
  return {package: standard, sha256: hash(`${standard}/Jinnangdai.Client.dll`),
    diagnosticTypesAbsent: Object.fromEntries(['SupplementalAcceptanceSmoke','SystemMenuSmoke','TrustedUpdateWindowSmoke','UpdateWindowSmoke'].map(s=>[s,absent(s)])),
    traceLiteralsAbsent: Object.fromEntries(['activation-trace.jsonl','update.command.received','update.show.source-decision','input.update-entry.precondition'].map(s=>[s,absent(s)])),
    fixtureHtmlAbsent: !fs.readdirSync('src-ui/dist', {recursive: true}).some(f => /fixture.*\.html$/i.test(String(f))),
    scope: 'Existing step2-round7 standard package; no new standard build/run/performance measurement. Both byte encodings checked, not exhaustive IL certification. Empty trace type may remain.'};
}
if (!process.argv.includes('--verify')) {
  assert(!fs.existsSync(`${out}/inputs.json`), 'Do not overwrite sealed inputs');
  const copied = [], copy = (source, target) => {
    fs.mkdirSync(path.dirname(`${out}/${target}`), {recursive: true});
    fs.copyFileSync(source, `${out}/${target}`);
    copied.push({source, target, sha256: hash(source)});
  };
  for (const [label, pkg] of [['fixture',fixture],['standard',standard]]) copy(`${pkg}/build-identity.json`, `build/${label}-identity.json`);
  for (const file of ['launch-result.json','exit-observation.json','report/result.txt','report/checkpoints.txt',
    'report/activation-trace.jsonl','report/top-precondition.json','report/top-activation.json',
    'report/settings-activation.json','report/terminal-state.json','report/foreground-preparation.json',
    'report/foreground.json','report/close-command-awaiting.txt']) copy(`${native}/${file}`, `native/${file}`);
  write('build/fingerprints.json', [fixture, standard].map(pkg=>({package:pkg,
    files:['Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll','MRM.dll'].map(file=>({file,sha256:hash(`${pkg}/${file}`)}))})));
  write('build/log.json', {path:`${fixture}-build.log`,sha256:hash(`${fixture}-build.log`)});
  write('standard-check.json', standardCheck());
  const snapshot = read(`${base}/evidence/source-snapshot.json`);
  const status = git('-c','core.quotePath=false','-C',snapshot.root,'status','--porcelain=v1','-uall').split(/\r?\n/).filter(Boolean);
  const taskProcesses = cp.execFileSync('powershell', ['-NoProfile','-Command',
    "$taskRows=@(Get-CimInstance Win32_Process -Filter \"Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'\" | Where-Object {$_.ExecutablePath -like ((Get-Location).Path+'*')} | Select-Object ProcessId,ExecutablePath);ConvertTo-Json -InputObject $taskRows -Depth 3"], {encoding:'utf8'}).trim();
  write('safety.json', {at:new Date().toISOString(),originalRoot:snapshot.root,sourceFiles:snapshot.sourceFiles.length,statusEntries:status.length,
    mismatches:snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toUpperCase()).map(f=>f.path),
    statusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snapshot.status].sort()),remainingTaskClients:JSON.parse(taskProcesses),
    productChanges:git('diff',parent,'--name-only','--','src-csharp','src-ui','version.props','Directory.Build.props').split(/\r?\n/).filter(Boolean),
    branch:git('branch','--show-current'),scope:'No product edits, original checkout changes, unrelated client control, sample execution, production installation, purchase, certificate import, version bump, upload, push, release or merge.'});
  const files = ['collect-step3-round8.cjs','Build-Step3Diagnostic.ps1','Run-UpdateWindowNative.ps1','STEP2-ROUND7.md','STEP3-ROUND7.md','STEP4-ROUND7.md',
    'evidence/step2-round7/performance.json','evidence/step2-round7/tests/step2-round7.trx',
    'evidence/step4-round7/native-summary.json','evidence/step3-round7/validation.json',
    'evidence/step3-round6/native/ui-step3-r6-final-signed/report/signed-fixture.json',
    'evidence/step3-round2/official-references.json'].map(p=>`${base}/${p}`);
  write('inputs.json', {parentCommit:parent,collectedFromHead:git('rev-parse','HEAD'),files:files.map(p=>({path:p,sha256:hash(p)})),copied,
    nativeRuns:1,newUnitTests:false,productionStartupSequenceExercised:false,sameByteLauncherPair:false,
    performanceRemeasured:false,allFourGoalsComplete:false,releaseApproved:false});
}
const inputs = read(`${out}/inputs.json`);
for (const f of inputs.files) assert.equal(hash(f.path),f.sha256,f.path);
for (const f of inputs.copied) {
  assert.equal(hash(f.source),f.sha256,f.source); assert.equal(hash(`${out}/${f.target}`),f.sha256,f.target);
}
for (const [label,pkg] of [['fixture',fixture],['standard',standard]]) {
  const identity=read(`${out}/build/${label}-identity.json`);
  assert.equal(identity.clientSha256,hash(`${pkg}/Jinnangdai.Client.dll`));
  for(const f of identity.sources) assert.equal(hash(f.path),f.sha256,f.path);
}
for(const pkg of read(`${out}/build/fingerprints.json`)) for(const f of pkg.files) assert.equal(hash(`${pkg.package}/${f.file}`),f.sha256,f.file);
const launch=read(`${out}/native/launch-result.json`),terminal=read(`${out}/native/report/terminal-state.json`),external=read(`${out}/native/exit-observation.json`);
assert.equal(launch.clientSha256,hash(`${fixture}/Jinnangdai.Client.dll`)); assert.equal(launch.exitCode,0);
assert(fs.readFileSync(`${out}/native/report/result.txt`,'utf8').split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'));
assert(terminalValid(terminal)); assert(externalValid(external)); assert.equal(terminal.Installs,1); assert.equal(terminal.downloads,4);
const trace=fs.readFileSync(`${out}/native/report/activation-trace.jsonl`,'utf8').trim().split(/\r?\n/).map(JSON.parse);
trace.forEach((r,i)=>{assert.equal(r.sequence,i+1);assert.equal(r.processId,launch.pid);if(i)assert(r.ticks>=trace[i-1].ticks);});
const preconditions=trace.filter(r=>r.stage==='input.update-entry.precondition');assert.equal(preconditions.length,6);
for(const r of preconditions){assert.match(r.detail,/interactive=True/);assert(r.visible&&r.exists);assert.equal(r.foreground,r.hwnd);}
const commands=trace.filter(r=>r.stage==='update.command.received');assert.equal(commands.length,3);
const chains=commands.map(command=>{
  const before=trace.slice(0,command.sequence-1),after=trace.slice(command.sequence);
  const choose=before.findLast(r=>r.stage==='menu.choose.received'),invoke=before.findLast(r=>r.stage==='menu.command.invoke.before');
  const decision=after.find(r=>r.stage==='update.show.source-decision'),shown=after.find(r=>r.stage==='update.show.after');
  const inputReturn=after.find(r=>r.stage==='input.update-entry.after');
  const detach=after.find(r=>r.stage==='menu.detach.after'&&r.hwnd===command.source);
  assert(choose.sequence<invoke.sequence&&invoke.sequence<command.sequence);
  assert.equal(choose.hwnd,command.source);assert(command.sourceExists&&command.sourceVisible);assert.equal(command.foreground,command.source);
  assert.equal(decision.detail,'transfer=True');assert.equal(decision.source,command.source);assert(decision.sourceExists&&decision.sourceVisible);
  assert(shown.visible&&shown.exists);assert.equal(shown.hwnd,terminal.updateHwnd);assert.equal(shown.foreground,shown.hwnd);
  assert(shown.sequence<inputReturn.sequence&&shown.sequence<detach.sequence);assert.equal(inputReturn.foreground,shown.hwnd);assert.equal(detach.visible,false);
  assert(!trace.some(r=>r.sequence>shown.sequence&&r.sequence<inputReturn.sequence&&r.stage==='update.hide.before'));
  return {choose:choose.sequence,command:command.sequence,decision:decision.sequence,shown:shown.sequence,inputReturn:inputReturn.sequence,detach:detach.sequence,menu:command.source,update:shown.hwnd};
});
for(const name of ['settings','top']){
  const rows=read(`${out}/native/report/${name}-activation.json`);assert.equal(rows.length,3);
  for(const r of rows)assert.equal(r.foregroundAfterClick,terminal.updateHwnd);
}
const standardResult=read(`${out}/standard-check.json`);assert.deepEqual(standardResult,standardCheck());
assert(Object.values(standardResult.diagnosticTypesAbsent).every(Boolean));assert(Object.values(standardResult.traceLiteralsAbsent).every(Boolean));assert(standardResult.fixtureHtmlAbsent);
const safety=read(`${out}/safety.json`);assert.equal(safety.sourceFiles,268);assert.equal(safety.statusEntries,473);
assert(safety.statusUnchanged);assert.deepEqual(safety.mismatches,[]);assert.deepEqual(safety.remainingTaskClients,[]);assert.deepEqual(safety.productChanges,[]);
const report=fs.readFileSync(`${base}/STEP3-ROUND8.md`,'utf8');
const links=[...report.matchAll(/\]\(([^)]+)\)/g)].map(m=>m[1]).filter(s=>!/^(https?:|#)/.test(s));
for(const link of links)assert(fs.existsSync(path.resolve(base,link)),link);
const jsonFiles=fs.readdirSync(out,{recursive:true}).filter(f=>String(f).endsWith('.json')&&String(f)!=='validation.json');for(const f of jsonFiles)read(path.join(out,String(f)));
const result={jsonFiles:jsonFiles.length+1,copiedFiles:inputs.copied.length,nativeRuns:1,nativePassed:1,traceLines:trace.length,preconditions:6,commandChains:chains,
  markerAndRealClosedAndExternalExit:true,productSourceChanges:0,newUnitTests:false,localLinks:links.length,
  productionStartupSequenceExercised:false,sameByteLauncherPair:false,performanceRemeasured:false,allFourGoalsComplete:false,releaseApproved:false};
write('validation.json',result);console.log(JSON.stringify(result));
