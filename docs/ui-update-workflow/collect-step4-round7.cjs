// Bounded acceptance evidence. No profiles, payloads, private packages or executables.
const fs = require('node:fs'), path = require('node:path'), cp = require('node:child_process');
const crypto = require('node:crypto'), assert = require('node:assert/strict');
const base = 'docs/ui-update-workflow', out = `${base}/evidence/step4-round7`;
const parent = 'f4b2d0f';
const read = p => JSON.parse(fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, ''));
const hash = p => crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const git = (...args) => cp.execFileSync('git', args, {encoding:'utf8', stdio:['ignore','pipe','ignore']}).trimEnd();
const ps = command => cp.execFileSync('powershell', ['-NoProfile','-Command',command], {encoding:'utf8'}).trim();
const median = a => { a = [...a].sort((a,b) => a-b); return a.length ? (a[Math.floor((a.length-1)/2)] + a[Math.ceil((a.length-1)/2)])/2 : null; };
const percentile = (a,p) => { a = [...a].sort((a,b) => a-b); return a.length ? a[Math.ceil(a.length*p)-1] : null; };
const terminalValid = (t,e) => !!(t && e && t.source === 'last-main.Closed' && t.liveMainWindows === 0 &&
  t.phase === 'stopped' && !t.busy && t.workCompleted && t.activeDownloads === 0 && t.downloads === t.retiredDownloads &&
  t.updateOwnerReleased && t.updateClosed && !t.updateHwndExists && e.terminalValid && e.clientExited && e.launcherExited &&
  e.exitCode === 0 && !e.updateHwndExists && e.updateHwndOwnerPid === 0 && e.clientPid === t.processId);
function performance(label) {
  const root = `${out}/performance/${label}`, env = read(`${root}/environment.json`);
  const run = read(`${root}/run-1/run.json`), samples = read(`${root}/run-1/samples.json`);
  // Same numerical method as round3: >=10s after launch and <=last observed sample minus2s.
  const steady = samples.filter(s => s.elapsedMs >= 10000 && s.elapsedMs <= samples.at(-1).elapsedMs-2000);
  const interval = steady.reduce((n,s) => n+s.intervalMs,0), probes = steady.filter(s => typeof s.wmNullMs === 'number');
  return {physicalGiB:env.physicalBytes/1073741824, rounds:env.rounds, seconds:env.seconds,
    samples:samples.length, retainedSamples:steady.length, exitCode:run.exitCode, fixturePassed:run.result?.passed,
    startupMs:run.result?.startupMs, privateMiB:median(steady.map(s => s.privateBytes/1048576)),
    workingSetMiB:median(steady.map(s => s.workingSetBytes/1048576)), processCount:median(steady.map(s => s.processCount)),
    cpuOneCorePercent:100*steady.reduce((n,s) => n+s.cpuDeltaMs,0)/interval,
    wmNullP50Ms:median(probes.map(s => s.wmNullMs)), wmNullP95Ms:percentile(probes.map(s => s.wmNullMs),.95),
    unresponsive:probes.filter(s => !s.responsive).length};
}
if (!process.argv.includes('--verify')) {
  assert(!fs.existsSync(`${out}/inputs.json`), 'Preserve sealed evidence; use --verify');
  const copied = [], write = (p,v) => { fs.mkdirSync(path.dirname(`${out}/${p}`),{recursive:true}); fs.writeFileSync(`${out}/${p}`,JSON.stringify(v,null,2)+'\n'); };
  const copy = (source,target) => { if (!fs.existsSync(source)) return; fs.mkdirSync(path.dirname(`${out}/${target}`),{recursive:true}); fs.copyFileSync(source,`${out}/${target}`); copied.push({source,target,sha256:hash(source)}); };
  const native = [];
  for (const name of ['direct-exit','launcher-exit']) {
    const root = `artifacts/ui-step3-step4-r7-${name}`;
    for (const file of ['launch-result.json','launcher-child.json','exit-observation.json','report/result.txt','report/checkpoints.txt',
      'report/activation-trace.jsonl','report/foreground-preparation.json','report/foreground.json','report/native-timeout.json',
      'report/settings-activation.json','report/top-activation.json','report/top-precondition.json','report/terminal-state.json','report/close-command-awaiting.txt']) copy(`${root}/${file}`,`native/${name}/${file}`);
    const launch = read(`${root}/launch-result.json`), text = fs.readFileSync(`${root}/report/result.txt`,'utf8');
    const t = fs.existsSync(`${root}/report/terminal-state.json`) ? read(`${root}/report/terminal-state.json`) : null;
    const e = read(`${root}/exit-observation.json`), marker = text.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED');
    native.push({name, ...launch, marker, terminalValid:terminalValid(t,e), passed:launch.exitCode === 0 && marker && terminalValid(t,e), terminal:t, external:e});
  }
  write('native-summary.json',native);
  copy('artifacts/ui-step4-round7-runs.json','runs.json');
  for (const label of ['before','after']) for (const file of ['environment.json','run-1/run.json','run-1/samples.json','run-1/data/diagnostic-result.json']) copy(`artifacts/ui-step4-round7-performance/${label}/${file}`,`performance/${label}/${file}`);
  for (const [label,pkg] of [['fixture','artifacts/ui-step3-r7-final-fixture'],['standard','artifacts/ui-step3-r7-standard']]) copy(`${pkg}/build-identity.json`,`build/${label}-identity.json`);
  const before = performance('before'), after = performance('after');
  write('performance.json',{method:'Same sampler and >=10s / last-2s arithmetic as round3; private/WS medians, weighted one-core CPU, WM_NULL nearest-rank p95. Fresh data, pinned WebView, no injection, 1tab, GPU, heartbeat. No concurrent build/browser/native automation. No trim/GC.',
    scope:'One 30s requested standard pair, 47.38GiB NOT16GB; startup/transient synthetic diagnostic workload, not real game idle, visible frame, stability or original3x30s/300s gate. External system load is not controlled.',
    before,after,delta:{privateMiB:after.privateMiB-before.privateMiB,workingSetMiB:after.workingSetMiB-before.workingSetMiB,cpuPercentagePoints:after.cpuOneCorePercent-before.cpuOneCorePercent},
    originalPerformanceGateAccepted:false});
  const snap = read(`${base}/evidence/source-snapshot.json`);
  const status = git('-c','core.quotePath=false','-C',snap.root,'status','--porcelain=v1','-uall').split(/\r?\n/).filter(Boolean);
  const command = '$taskRoot='+JSON.stringify(path.resolve('.'))+';ConvertTo-Json -InputObject @(Get-CimInstance Win32_Process -Filter "Name=\'Jinnangdai.Client.exe\' OR Name=\'Jinnangdai.exe\'"|Where-Object{$_.ExecutablePath -like ($taskRoot+\'*\')}|Select-Object ProcessId,ExecutablePath)';
  write('safety.json',{capturedAt:new Date().toISOString(),originalRoot:snap.root,sourceFiles:snap.sourceFiles.length,
    mismatches:snap.sourceFiles.filter(f => !fs.existsSync(path.join(snap.root,f.path)) || hash(path.join(snap.root,f.path)) !== f.sha256.toUpperCase()).map(f => f.path),
    statusEntries:status.length,statusUnchanged:JSON.stringify([...status].sort()) === JSON.stringify([...snap.status].sort()),
    remainingTaskClients:JSON.parse(ps(command)),branch:git('branch','--show-current'),productDiff:git('diff',parent,'--','src-ui','src-csharp','Directory.Build.props','version.props'),
    powerSchemeObservedAfterRuns:ps('powercfg /getactivescheme'),stopwatchFrequency:+ps('[Diagnostics.Stopwatch]::Frequency'),
    scope:'No product edits, original overwrite, unrelated-client control, certificate import, production download/install, upload, publication, push, merge or version bump. QQ process identity read only.'});
  const own = ['Run-Step4Round7.ps1','collect-step4-round7.cjs','Run-UpdateWindowNative.ps1','Measure-Baseline.ps1'].map(p => `${base}/${p}`);
  const inherited = ['STEP3-ROUND7.md','STEP4-ROUND6.md','STEP2-ROUND6.md','evidence/step3-round7/inputs.json','evidence/step3-round7/standard-check.json',
    'evidence/step3-round7/tests/summary.json','evidence/step4-round6/browser/basic.json','evidence/step4-round6/browser/layout.json',
    'evidence/step4-round6/native/prewarm/report/result.txt','evidence/step3-round6/native/ui-step3-r6-final-signed/report/signed-fixture.json',
    'evidence/step3-round2/official-references.json'].map(p => `${base}/${p}`);
  write('inputs.json',{parentCommit:git('rev-parse',parent),sourceHead:git('rev-parse','HEAD'),
    files:[...own,...inherited,`${out}/browser-check.json`].map(p => ({path:p,sha256:hash(p)})),copied,
    scope:'User-reduced basic acceptance only. Raw launcher attempt failed before command, not passed. Broader prerequisites remain open for independent review.',
    allFourGoalsComplete:false,releaseApproved:false});
}
const inputs = read(`${out}/inputs.json`);
for (const f of inputs.files) assert.equal(hash(f.path),f.sha256,f.path);
for (const f of inputs.copied) { assert.equal(hash(f.source),f.sha256,f.source); assert.equal(hash(`${out}/${f.target}`),f.sha256,f.target); }
const native = read(`${out}/native-summary.json`), runs = read(`${out}/runs.json`);
assert.equal(runs.length,4); assert.deepEqual(runs.map(r => r.exitCode),[0,1,0,0]);
assert.deepEqual(native.map(r => r.passed),[true,false]);
for (const r of native) {
  const root = `${out}/native/${r.name}`, text = fs.readFileSync(`${root}/report/result.txt`,'utf8');
  assert.equal(r.marker,text.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'));
  assert.equal(r.terminalValid,terminalValid(r.terminal,r.external));
  assert.equal(r.passed,r.exitCode === 0 && r.marker && r.terminalValid);
  assert.equal(r.clientSha256,hash('artifacts/ui-step3-r7-final-fixture/Jinnangdai.Client.dll'));
}
for (const [label,pkg] of [['fixture','artifacts/ui-step3-r7-final-fixture'],['standard','artifacts/ui-step3-r7-standard']]) {
  const identity = read(`${out}/build/${label}-identity.json`); assert.equal(identity.clientSha256,hash(`${pkg}/Jinnangdai.Client.dll`));
  for (const f of identity.sources) assert.equal(hash(f.path),f.sha256,f.path);
}
const traces = native.map(r => fs.readFileSync(`${out}/native/${r.name}/report/activation-trace.jsonl`,'utf8').trim().split(/\r?\n/).map(JSON.parse));
for (const trace of traces) trace.forEach((r,i) => { assert.equal(r.sequence,i+1); if (i) assert(r.ticks >= trace[i-1].ticks); });
const top = read(`${out}/native/direct-exit/report/top-activation.json`);
assert.equal(top.length,3); for (const row of top) { assert.equal(row.foregroundBeforeClick,row.menuHwnd); assert.equal(row.foregroundAfterClick,row.updateHwnd); }
assert.equal(new Set(top.map(r => r.updateHwnd)).size,1);
const direct = traces[0], commands = direct.filter(r => r.stage === 'update.command.received');
assert.equal(commands.length,3);
const safety = read(`${out}/safety.json`), commandToShowMs = commands.map(command => {
  const shown = direct.find(r => r.sequence > command.sequence && r.stage === 'update.show.after');
  assert(shown.visible && shown.foreground === shown.hwnd);
  return (shown.ticks-command.ticks)*1000/safety.stopwatchFrequency;
});
const launcher = traces[1], deactivation = launcher.findLast(r => r.stage === 'menu.activated' && r.detail === 'Deactivated');
assert(deactivation); const dismissal = launcher.find(r => r.sequence > deactivation.sequence && r.stage === 'menu.dismiss.request');
assert(dismissal); assert.notEqual(deactivation.foregroundPid,deactivation.processId);
assert(!launcher.some(r => r.stage === 'update.command.received' || r.stage === 'input.update-entry.before'));
assert.match(fs.readFileSync(`${out}/native/launcher-exit/report/result.txt`,'utf8'),/FAILED[\s\S]*actual top menu contains update entry 0/);
const perf = read(`${out}/performance.json`); for (const label of ['before','after']) { assert.deepEqual(perf[label],performance(label)); assert(perf[label].retainedSamples>5 && perf[label].fixturePassed && perf[label].exitCode === 0); }
assert.equal(perf.originalPerformanceGateAccepted,false);
assert.equal(safety.sourceFiles,268); assert.equal(safety.statusEntries,473); assert(safety.statusUnchanged);
assert.deepEqual(safety.mismatches,[]); assert.deepEqual(safety.remainingTaskClients,[]); assert.equal(safety.productDiff,'');
const browser = read(`${out}/browser-check.json`), layout = typeof browser.layout.value === 'string' ? JSON.parse(browser.layout.value) : browser.layout.value;
assert.deepEqual(layout,{bodyWidth:1120,categoryIcons:9,documentWidth:1120,mainWidth:880,sidebarAppLogos:0,sidebarWidth:240,titlebarLogos:1,viewport:{height:760,width:1120}});
assert.equal(browser.console.messages.filter(r => r.level === 'error').length,0);
assert.equal(inputs.allFourGoalsComplete,false); assert.equal(inputs.releaseApproved,false);
let links = 0; const report = `${base}/STEP4-ROUND7.md`;
if (fs.existsSync(report)) for (const m of fs.readFileSync(report,'utf8').matchAll(/\]\(([^)]+)\)/g)) if (!/^https?:/.test(m[1])) { assert(fs.existsSync(path.resolve(base,m[1])),m[1]); links++; }
console.log(JSON.stringify({verified:true,hashedInputs:inputs.files.length,rawCopies:inputs.copied.length,nativeRuns:2,nativePassed:1,nativeNotPassed:1,
  sameBytePairAttempted:true,sameBytePairPassed:false,launcherCommandNotReached:true,launcherDeactivationExternalPid:deactivation.foregroundPid,
  commandToNativeShowMs:commandToShowMs,performance:perf,layoutPassed:true,links,allFourGoalsComplete:false,releaseApproved:false}));
