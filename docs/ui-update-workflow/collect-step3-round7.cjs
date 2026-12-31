// Allowlisted isolated diagnostics only; never copy profiles, payloads or binaries.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const cp = require('node:child_process');
const assert = require('node:assert/strict');
const base = 'docs/ui-update-workflow';
const out = `${base}/evidence/step3-round7`;
const parent = '0f7a2136892d9821573fad56515822ca00fe086f';
const packages = ['trace', 'trace2', 'final', 'standard'].map(n => `artifacts/ui-step3-r7-${n}${n === 'standard' ? '' : '-fixture'}`);
const names = ['trace', 'trace2', 'final'].map(n => `ui-step3-r7-${n}-direct-exit`);
const hash = p => crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const read = p => JSON.parse(fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, ''));
const git = (...args) => cp.execFileSync('git', args, {encoding: 'utf8'}).trimEnd();
const write = (p, value) => {
  const target = path.join(out, p);
  fs.mkdirSync(path.dirname(target), {recursive: true});
  fs.writeFileSync(target, JSON.stringify(value, null, 2) + '\n');
};
const terminalValid = t => !!t && t.source === 'last-main.Closed' && t.liveMainWindows === 0 &&
  t.phase === 'stopped' && t.busy === false && t.workCompleted === true && t.activeDownloads === 0 &&
  t.downloads === t.retiredDownloads && t.updateOwnerReleased === true && t.updateClosed === true && t.updateHwndExists === false;
const externalValid = e => !!e && e.source === 'external-after-WaitForExit' && e.exitCode === 0 &&
  e.launcherExited === true && e.clientExited === true && e.updateHwndExists === false && e.updateHwndOwnerPid === 0;
const standardCheck = () => {
  const dll = fs.readFileSync(`${packages[3]}/Jinnangdai.Client.dll`);
  const absent = value => !['utf8', 'utf16le'].some(encoding => dll.includes(Buffer.from(value, encoding)));
  return {package: packages[3], sha256: hash(`${packages[3]}/Jinnangdai.Client.dll`),
    diagnosticTypesAbsent: Object.fromEntries(['UpdateWindowSmoke', 'TrustedUpdateWindowSmoke', 'HeroNativeSmoke', 'HeroSettingsSmoke'].map(n => [n, absent(n)])),
    traceLiteralsAbsent: Object.fromEntries(['activation-trace.jsonl', 'update.command.received', 'update.show.source-decision',
      'input.update-entry.precondition', 'menu.choose.received', 'menu.host.message'].map(n => [n, absent(n)])),
    productionFixtureHtmlAbsent: !fs.readdirSync('src-ui/dist', {recursive: true}).some(n => /fixture.*\.html$/i.test(String(n))),
    traceTypeMayRemain: true,
    scope: 'Both ASCII/UTF-8 and UTF-16LE byte-name scans, not exhaustive IL certification. The empty Conditional trace method/type may remain. Calls and the diagnostic Activated subscription are compiled out; outer read-only guards may remain. No zero-overhead, runtime, performance or installer claim.'};
};

if (!process.argv.includes('--verify')) {
  assert(!fs.existsSync(`${out}/inputs.json`), 'Do not overwrite sealed evidence');
  const copied = [];
  const copy = (source, file) => {
    const target = path.join(out, file);
    fs.mkdirSync(path.dirname(target), {recursive: true});
    fs.copyFileSync(source, target);
    copied.push({source, path: file, sha256: hash(source)});
  };
  packages.forEach((pkg, i) => copy(`${pkg}/build-identity.json`, `build/${['trace', 'trace2', 'final', 'standard'][i]}-identity.json`));
  const native = names.map((name, i) => {
    const root = `artifacts/${name}`;
    for (const file of ['launch-result.json', 'exit-observation.json', 'report/result.txt', 'report/checkpoints.txt',
      'report/activation-trace.jsonl', 'report/foreground-preparation.json', 'report/foreground.json',
      'report/native-timeout.json', 'report/settings-activation.json', 'report/top-activation.json',
      'report/top-precondition.json', 'report/terminal-state.json', 'report/close-command-awaiting.txt']) {
      if (fs.existsSync(`${root}/${file}`)) copy(`${root}/${file}`, `native/${name}/${file}`);
    }
    const launch = read(`${root}/launch-result.json`);
    const report = fs.readFileSync(`${root}/report/result.txt`, 'utf8');
    const marker = report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED');
    const terminal = fs.existsSync(`${root}/report/terminal-state.json`) ? read(`${root}/report/terminal-state.json`) : null;
    const external = fs.existsSync(`${root}/exit-observation.json`) ? read(`${root}/exit-observation.json`) : null;
    return {name, package: packages[i], ...launch, marker, terminal, external,
      passed: launch.exitCode === 0 && marker && terminalValid(terminal) && externalValid(external),
      scope: 'Same targeted direct-client route with real HWND/production React/bridge, smokeOnly main windows and an explicitly injected memory backend. No production download or execution. Installs=1 means a recorded injected call that throws, not file execution.'};
  });
  write('native-summary.json', native);
  write('build/fingerprints.json', packages.map(pkg => ({package: pkg,
    files: ['Jinnangdai.exe', 'Jinnangdai.Client.exe', 'Jinnangdai.Client.dll', 'Jinnangdai.Common.dll',
      'Jinnangdai.Core.dll', 'Jinnangdai.Resources.dll', 'MRM.dll'].map(file => ({file, sha256: hash(`${pkg}/${file}`)}))})));
  write('build/logs.json', packages.map(pkg => ({path: `${pkg}-build.log`, sha256: hash(`${pkg}-build.log`)})));
  copy('artifacts/ui-step3-r7-tests/step3-round7.trx', 'tests/step3-round7.trx');
  const trx = fs.readFileSync(`${out}/tests/step3-round7.trx`, 'utf8');
  const counters = Object.fromEntries([...trx.match(/<Counters\b([^>]+)\/>/)[1].matchAll(/(\w+)="([^"]*)"/g)].map(m => [m[1], +m[2]]));
  write('tests/summary.json', {counters, noBuild: true, explicitSignedFixture: true, inertDataOnly: true,
    command: "dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -c Release -p:Platform=x64 --no-build --filter 'FullyQualifiedName~ClientUpdateSessionTests|FullyQualifiedName~UpdateDownloadRecoveryTests|FullyQualifiedName~UpdatePackageTrustTests|FullyQualifiedName~TrustedUpdateFixtureTests|FullyQualifiedName~AppVersionAndGitHubUpdateTests'",
    signedInputs: ['C:/Program Files/dotnet/dotnet.exe', 'C:/Program Files (x86)/Microsoft/EdgeWebView/Application/159.0.4402.43/msedgewebview2.exe'].map(p => ({path: p, sha256: hash(p)})),
    scope: 'Rerun existing unchanged test bytes, not a new full-suite build; explicit trust integration fixtures, never executed.'});
  write('standard-check.json', standardCheck());
  const snapshot = read(`${base}/evidence/source-snapshot.json`);
  const mismatches = snapshot.sourceFiles.filter(f => !fs.existsSync(path.join(snapshot.root, f.path)) || hash(path.join(snapshot.root, f.path)) !== f.sha256.toUpperCase()).map(f => f.path);
  const status = git('-c', 'core.quotePath=false', '-C', snapshot.root, 'status', '--porcelain=v1', '-uall').split(/\r?\n/).filter(Boolean);
  const processes = cp.execFileSync('powershell', ['-NoProfile', '-Command',
    "$taskRows=@(Get-CimInstance Win32_Process -Filter \"Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'\" | Where-Object {$_.ExecutablePath -like ((Get-Location).Path+'*')} | Select-Object ProcessId,ExecutablePath);ConvertTo-Json -InputObject $taskRows -Depth 3"], {encoding: 'utf8'}).trim();
  const changed = (...paths) => git('diff', '--name-only', parent, '--', ...paths).split(/\r?\n/).filter(Boolean);
  write('safety.json', {capturedAt: new Date().toISOString(), originalRoot: snapshot.root, checkedSourceFiles: snapshot.sourceFiles.length,
    mismatches, originalStatusEntries: status.length, originalStatusUnchanged: JSON.stringify([...status].sort()) === JSON.stringify([...snapshot.status].sort()),
    remainingTaskClients: JSON.parse(processes), changedTrackedSources: changed('src-csharp', 'src-ui'),
    newDiagnosticSource: 'src-csharp/Jinnangdai.Shell/Helpers/UpdateActivationTrace.cs', reactChanges: changed('src-ui'),
    trustOrInstallerChanges: changed('src-csharp/Jinnangdai.Common/Installation', 'src-csharp/Jinnangdai.Core/Services/ClientUpdateSession.cs',
      'src-csharp/Jinnangdai.Core/Services/GitHubUpdateService.cs', 'src-csharp/Jinnangdai.Shell/Updater', 'src-csharp/Jinnangdai.Installer'),
    versionChanges: changed('Directory.Build.props', 'version.props'),
    scope: 'No original checkout edits, external client control, certificate import, sample execution, production install, purchase, publication, upload, push, version bump or merge.'});
  const inputFiles = ['src-csharp/Jinnangdai.Shell/Helpers/UpdateActivationTrace.cs', 'src-csharp/Jinnangdai.Shell/Helpers/HeroOverlayWindow.cs',
    'src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs', 'src-csharp/Jinnangdai.Shell/Views/MainWindow.xaml.cs',
    'src-csharp/Jinnangdai.Shell/Views/MainWindow.HeroUI.cs', 'src-csharp/Jinnangdai.Shell/Views/ClientUpdateWindow.cs',
    'src-csharp/Jinnangdai.Shell/Helpers/ClientUpdateWindows.cs', `${base}/Build-Step3Diagnostic.ps1`,
    `${base}/Run-UpdateWindowNative.ps1`, `${base}/collect-step3-round7.cjs`];
  const inherited = ['STEP2-ROUND6.md', 'STEP3-ROUND3.md', 'STEP3-ROUND5.md', 'STEP3-ROUND6.md', 'STEP4-ROUND6.md',
    'evidence/step3-round6/native-summary.json', 'evidence/step3-round6/native/ui-step3-r6-final-signed/report/signed-fixture.json',
    'evidence/step4-round6/native-summary.json', 'evidence/step4-round6/diagnostic-phases.json',
    'evidence/step4-round3/performance.json', 'evidence/step3-round2/official-references.json'];
  write('inputs.json', {parentCommit: parent, collectedFromHead: git('rev-parse', 'HEAD'), copied,
    files: inputFiles.map(p => ({path: p, sha256: hash(p)})),
    inherited: inherited.map(p => ({path: `${base}/${p}`, sha256: hash(`${base}/${p}`)})),
    performanceRemeasured: false, reactRerun: false, sameByteLauncherPair: false, allFourGoalsComplete: false, releaseApproved: false});
}

const inputs = read(`${out}/inputs.json`);
for (const file of [...inputs.files, ...inputs.inherited]) assert.equal(hash(file.path), file.sha256, file.path);
for (const file of inputs.copied) {
  assert.equal(hash(file.source), file.sha256, file.source);
  assert.equal(hash(`${out}/${file.path}`), file.sha256, file.path);
}
for (const pkg of read(`${out}/build/fingerprints.json`)) for (const file of pkg.files) assert.equal(hash(`${pkg.package}/${file.file}`), file.sha256, file.file);
for (const i of [2, 3]) {
  const identity = read(`${out}/build/${['trace', 'trace2', 'final', 'standard'][i]}-identity.json`);
  assert.equal(identity.clientSha256, hash(`${packages[i]}/Jinnangdai.Client.dll`));
  for (const source of identity.sources) assert.equal(hash(source.path), source.sha256, source.path);
}
const runs = read(`${out}/native-summary.json`);
assert.deepEqual(runs.map(r => r.name), names);
assert.deepEqual(runs.map(r => r.passed), [true, false, true]);
const traces = runs.map(run => {
  const root = `${out}/native/${run.name}`;
  const launch = read(`${root}/launch-result.json`);
  const report = fs.readFileSync(`${root}/report/result.txt`, 'utf8');
  assert.equal(run.marker, report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'));
  assert.equal(run.exitCode, launch.exitCode);
  assert.equal(run.clientSha256, hash(`${run.package}/Jinnangdai.Client.dll`));
  assert.equal(run.passed, run.exitCode === 0 && run.marker && terminalValid(run.terminal) && externalValid(run.external));
  const trace = fs.readFileSync(`${root}/report/activation-trace.jsonl`, 'utf8').trim().split(/\r?\n/).map(JSON.parse);
  trace.forEach((row, i) => {
    assert.equal(row.sequence, i + 1); assert.equal(row.processId, launch.pid);
    if (i) assert(row.ticks >= trace[i - 1].ticks);
  });
  return trace;
});
const failure = traces[1];
const at = seq => failure[seq - 1];
assert.equal(at(307).stage, 'menu.activated'); assert.equal(at(307).detail, 'Deactivated');
assert.equal(at(308).stage, 'menu.dismiss.request'); assert.match(at(308).detail, /closing=False/);
assert.notEqual(at(308).foregroundPid, at(308).processId);
assert.equal(at(309).foreground, at(309).hwnd); assert.equal(at(309).detail, 'CodeActivated');
assert.equal(at(310).stage, 'input.update-entry.before'); assert.equal(at(311).stage, 'input.update-entry.after');
assert.equal(at(312).stage, 'menu.dismiss.finish'); assert.equal(at(316).stage, 'menu.detach.after'); assert.equal(at(316).visible, false);
assert(!failure.some(row => row.sequence >= 310 && /choose|command.received|update.show/.test(row.stage)));
const timeout = read(`${out}/native/${names[1]}/report/native-timeout.json`);
assert.equal(timeout.updateVisible, false); assert.equal(timeout.sameUpdateOwner, true);
assert.equal(timeout.ActiveDownloads, 1); assert.equal(timeout.session.Progress, 72); assert.equal(timeout.Installs, 0);
const final = traces[2];
const preconditions = final.filter(row => row.stage === 'input.update-entry.precondition');
assert.equal(preconditions.length, 6);
for (const row of preconditions) {
  assert.match(row.detail, /interactive=True/); assert.equal(row.visible, true);
  assert.equal(row.foreground, row.hwnd);
}
const commands = final.filter(row => row.stage === 'update.command.received');
assert.equal(commands.length, 3);
const chains = commands.map(command => {
  const before = final.slice(0, command.sequence - 1);
  const choose = before.findLast(row => row.stage === 'menu.choose.received');
  const invoke = before.findLast(row => row.stage === 'menu.command.invoke.before');
  const after = final.slice(command.sequence);
  const decision = after.find(row => row.stage === 'update.show.source-decision');
  const shown = after.find(row => row.stage === 'update.show.after');
  const invoked = after.find(row => row.stage === 'menu.command.invoke.after');
  const inputReturned = after.find(row => row.stage === 'input.update-entry.after');
  const detach = after.find(row => row.stage === 'menu.detach.after' && row.hwnd === command.source);
  assert(choose.sequence < invoke.sequence && invoke.sequence < command.sequence);
  assert.equal(choose.hwnd, command.source);
  assert(command.sourceExists && command.sourceVisible); assert.equal(command.foreground, command.source);
  assert.equal(decision.source, command.source); assert.equal(decision.detail, 'transfer=True');
  assert(decision.sourceExists && decision.sourceVisible);
  assert(shown.sequence < invoked.sequence && invoked.sequence < detach.sequence);
  assert(shown.visible && shown.exists); assert.equal(shown.foreground, shown.hwnd);
  assert.equal(shown.hwnd, runs[2].terminal.updateHwnd); assert.equal(detach.visible, false);
  // The next test iteration deliberately hides the window. It may start before
  // the previous menu's 160ms closing animation detaches. Only the command/input
  // interval may be asserted not to withdraw the freshly displayed window.
  assert(shown.sequence < inputReturned.sequence);
  assert.equal(inputReturned.foreground, shown.hwnd);
  assert(!final.some(row => row.sequence > shown.sequence && row.sequence < inputReturned.sequence && row.stage === 'update.hide.before'));
  return {choose: choose.sequence, invoke: invoke.sequence, command: command.sequence, decision: decision.sequence, shown: shown.sequence, detach: detach.sequence,
    inputReturned: inputReturned.sequence, menuHwnd: command.source, updateHwnd: shown.hwnd};
});
const finalRoot = `${out}/native/${names[2]}/report`;
for (const file of ['top-activation.json', 'settings-activation.json']) {
  const rows = read(`${finalRoot}/${file}`); assert.equal(rows.length, 3);
  for (const row of rows) assert.equal(row.foregroundAfterClick, runs[2].terminal.updateHwnd);
}
assert.equal(runs[2].terminal.Installs, 1); assert.equal(runs[2].terminal.downloads, 4);
// Verifier negative variants are not extra native runs.
const badTerminals = [null, {...runs[2].terminal, source: 'before-close'}, {...runs[2].terminal, phase: 'downloading'},
  {...runs[2].terminal, busy: true}, {...runs[2].terminal, workCompleted: false}, {...runs[2].terminal, activeDownloads: 1},
  {...runs[2].terminal, retiredDownloads: -1}, {...runs[2].terminal, updateOwnerReleased: false},
  {...runs[2].terminal, updateClosed: false}, {...runs[2].terminal, updateHwndExists: true}];
for (const value of badTerminals) assert.equal(terminalValid(value), false);
for (const value of [null, {...runs[2].external, exitCode: 1}, {...runs[2].external, clientExited: false},
  {...runs[2].external, updateHwndExists: true}, {...runs[2].external, updateHwndOwnerPid: 12}]) assert.equal(externalValid(value), false);
const tests = read(`${out}/tests/summary.json`).counters;
assert.equal(tests.total, 46); assert.equal(tests.passed, 46); assert.equal(tests.failed, 0); assert.equal(tests.notExecuted, 0);
const standard = read(`${out}/standard-check.json`);
assert.deepEqual(standard, standardCheck());
assert(Object.values(standard.diagnosticTypesAbsent).every(Boolean)); assert(Object.values(standard.traceLiteralsAbsent).every(Boolean));
assert(standard.productionFixtureHtmlAbsent);
const safety = read(`${out}/safety.json`);
assert.equal(safety.checkedSourceFiles, 268); assert.equal(safety.originalStatusEntries, 473);
assert.equal(safety.originalStatusUnchanged, true); assert.deepEqual(safety.mismatches, []);
assert.deepEqual(safety.remainingTaskClients, []); assert.deepEqual(safety.reactChanges, []);
assert.deepEqual(safety.trustOrInstallerChanges, []); assert.deepEqual(safety.versionChanges, []);
const report = fs.readFileSync(`${base}/STEP3-ROUND7.md`, 'utf8');
const links = [...report.matchAll(/\]\(([^)]+)\)/g)].map(m => m[1]).filter(x => !/^(https?:|#)/.test(x));
for (const link of links) assert(fs.existsSync(path.resolve(base, link)), link);
const jsonFiles = fs.readdirSync(out, {recursive: true}).filter(f => String(f).endsWith('.json') && String(f) !== 'validation.json');
for (const file of jsonFiles) read(path.join(out, String(file)));
const result = {jsonFiles: jsonFiles.length + 1, copiedFiles: inputs.copied.length,
  traceLines: traces.map(t => t.length), nativeRuns: 3, nativePassed: 2, nativeFailed: 1,
  failureInputAfterDismissal: true, failureNoCommandDelivered: true, finalPreconditions: preconditions.length, finalCommandChains: chains,
  finalRealClosedAndExternalExit: true, sameByteLauncherPair: false, unitTests: tests.passed, negativeVerifierCases: 15,
  localLinks: links.length, performanceRemeasured: false, allFourGoalsComplete: false, releaseApproved: false};
write('validation.json', result);
console.log(JSON.stringify(result));
