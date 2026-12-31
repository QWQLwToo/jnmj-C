// Allowlisted evidence only. Do not copy profiles, payloads, binaries or full native logs.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const cp = require('node:child_process');
const assert = require('node:assert/strict');
const base = 'docs/ui-update-workflow';
const out = `${base}/evidence/step3-round6`;
const parent = '5594ca4fd263841fd93af8fc7fe132bde1f6c612';
const finalPackage = 'artifacts/ui-step3-r6-final-fixture';
const standardPackage = 'artifacts/ui-step3-r6-standard';
const hash = p => crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const read = p => JSON.parse(fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, ''));
const write = (p, value) => {
  const target = path.join(out, p);
  fs.mkdirSync(path.dirname(target), {recursive: true});
  fs.writeFileSync(target, JSON.stringify(value, null, 2) + '\n');
};
const git = (...args) => cp.execFileSync('git', args, {encoding: 'utf8'}).trimEnd();
const terminalValid = t => !!t && t.source === 'last-main.Closed' && t.liveMainWindows === 0 &&
  t.phase === 'stopped' && t.busy === false && t.workCompleted === true && t.activeDownloads === 0 &&
  t.downloads === t.retiredDownloads && t.updateOwnerReleased === true && t.updateClosed === true && t.updateHwndExists === false;
const externalValid = e => !!e && e.source === 'external-after-WaitForExit' && e.exitCode === 0 &&
  e.launcherExited === true && e.clientExited === true && e.updateHwndExists === false && e.updateHwndOwnerPid === 0;

if (!process.argv.includes('--verify')) {
  assert(!fs.existsSync(`${out}/inputs.json`), 'Do not overwrite sealed evidence');
  const copied = [];
  const copy = (from, to) => {
    const target = path.join(out, to);
    fs.mkdirSync(path.dirname(target), {recursive: true});
    fs.copyFileSync(from, target);
    copied.push({source: from, path: to, sha256: hash(from)});
  };
  for (const [pkg, name] of [[finalPackage, 'final'], [standardPackage, 'standard'],
    ['artifacts/ui-step4-supplement-r6-menu-source-debug', 'intermediate'],
    ['artifacts/ui-step4-supplement-round6-final3-debug', 'before']]) {
    copy(`${pkg}/build-identity.json`, `build/${name}-identity.json`);
  }
  const names = fs.readdirSync('artifacts').filter(n => n.startsWith('ui-step3-r6-') &&
    fs.existsSync(`artifacts/${n}/launch-result.json`)).sort();
  const native = names.map(name => {
    const root = `artifacts/${name}`;
    const launch = read(`${root}/launch-result.json`);
    const report = fs.existsSync(`${root}/report/result.txt`) ? fs.readFileSync(`${root}/report/result.txt`, 'utf8') : '';
    const marker = report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED');
    const terminal = fs.existsSync(`${root}/report/terminal-state.json`) ? read(`${root}/report/terminal-state.json`) : null;
    const external = fs.existsSync(`${root}/exit-observation.json`) ? read(`${root}/exit-observation.json`) : null;
    const main = launch.arguments.includes('--update-window-main-entry-smoke');
    const signed = launch.arguments.includes('--update-window-signed-package-smoke');
    const passed = launch.exitCode === 0 && marker && (!main || (terminalValid(terminal) && externalValid(external)));
    const files = ['launch-result.json', 'exit-observation.json', 'report/result.txt', 'report/checkpoints.txt',
      'report/foreground-preparation.json', 'report/foreground.json', 'report/native-timeout.json',
      'report/settings-activation.json', 'report/top-activation.json', 'report/terminal-state.json',
      'report/close-command-awaiting.txt', 'report/close-command-resumed.txt', 'report/signed-fixture.json'];
    for (const file of files) if (fs.existsSync(`${root}/${file}`)) copy(`${root}/${file}`, `native/${name}/${file}`);
    return {name, ...launch, marker, passed, main, signed, terminal, external,
      failure: passed ? null : report.slice(report.indexOf('FAILED') >= 0 ? report.indexOf('FAILED') : -1800),
      scope: signed ? 'Existing signed file is inert data; never executed; not the product publisher or an installer.' :
        'Real HWND/production React/bridge with smokeOnly main windows and an explicitly injected memory backend. No production download or execution.'};
  });
  write('native-summary.json', native);
  write('build/fingerprints.json', [finalPackage, standardPackage].map(pkg => ({package: pkg,
    files: ['Jinnangdai.exe', 'Jinnangdai.Client.exe', 'Jinnangdai.Client.dll', 'Jinnangdai.Common.dll',
      'Jinnangdai.Core.dll', 'Jinnangdai.Resources.dll', 'MRM.dll'].map(file => ({file, sha256: hash(`${pkg}/${file}`)}))})));
  copy('artifacts/ui-step3-r6-tests/step3-round6.trx', 'tests/step3-round6.trx');
  const trx = fs.readFileSync(`${out}/tests/step3-round6.trx`, 'utf8');
  const counters = Object.fromEntries([...trx.match(/<Counters\b([^>]+)\/>/)[1].matchAll(/(\w+)="([^"]*)"/g)].map(m => [m[1], +m[2]]));
  write('tests/summary.json', {counters, explicitSignedFixture: true, inertDataOnly: true,
    initialBuild: 'Attempt 1 did not execute tests: CS2001 generated editorconfig missing and CS0006 Common ref missing while a standard Rebuild was running. Terminal excerpt retained; no assertion failed. Sequential rebuild/test then succeeded. Concurrent output cleanup is a plausible cause, not established by a trace.'});
  const standardDll = fs.readFileSync(`${standardPackage}/Jinnangdai.Client.dll`).toString('latin1');
  write('standard-check.json', {package: standardPackage, sha256: hash(`${standardPackage}/Jinnangdai.Client.dll`),
    diagnosticTypesAbsent: Object.fromEntries(['UpdateWindowSmoke', 'TrustedUpdateWindowSmoke', 'HeroNativeSmoke', 'HeroSettingsSmoke'].map(n => [n, !standardDll.includes(n)])),
    productionFixtureHtmlAbsent: !fs.readdirSync('src-ui/dist').some(n => /fixture/.test(n)),
    scope: 'Clean local Release build only. Byte-name scan is not exhaustive IL certification; no launch, performance or installation acceptance.'});
  write('build/logs.json', ['ui-step3-r6-final-fixture', 'ui-step3-r6-standard', 'ui-step4-supplement-r6-menu-source-debug'].map(n => ({path: `artifacts/${n}-build.log`, sha256: hash(`artifacts/${n}-build.log`)})));
  const snapshot = read(`${base}/evidence/source-snapshot.json`);
  const mismatches = snapshot.sourceFiles.filter(f => !fs.existsSync(path.join(snapshot.root, f.path)) || hash(path.join(snapshot.root, f.path)) !== f.sha256.toUpperCase()).map(f => f.path);
  const status = git('-c', 'core.quotePath=false', '-C', snapshot.root, 'status', '--porcelain=v1', '-uall').split(/\r?\n/).filter(Boolean);
  const processText = cp.execFileSync('powershell', ['-NoProfile', '-Command',
    "$taskRows=@(Get-CimInstance Win32_Process -Filter \"Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'\" | Where-Object {$_.ExecutablePath -like ((Get-Location).Path+'*')} | Select-Object ProcessId,ExecutablePath);ConvertTo-Json -InputObject $taskRows -Depth 3"], {encoding: 'utf8'}).trim();
  const changed = (...paths) => git('diff', '--name-only', parent, '--', ...paths).split(/\r?\n/).filter(Boolean);
  write('safety.json', {capturedAt: new Date().toISOString(), originalRoot: snapshot.root, checkedSourceFiles: snapshot.sourceFiles.length,
    mismatches, originalStatusEntries: status.length, originalStatusUnchanged: JSON.stringify([...status].sort()) === JSON.stringify([...snapshot.status].sort()),
    remainingTaskClients: JSON.parse(processText), productChanges: changed('src-csharp', 'src-ui'),
    trustOrInstallerChanges: changed('src-csharp/Jinnangdai.Common/Installation', 'src-csharp/Jinnangdai.Core/Services/ClientUpdateSession.cs',
      'src-csharp/Jinnangdai.Core/Services/GitHubUpdateService.cs', 'src-csharp/Jinnangdai.Shell/Updater', 'src-csharp/Jinnangdai.Installer'),
    versionChanges: changed('Directory.Build.props', 'version.props'),
    scope: 'No original checkout edits, external client control, certificate import, sample execution, production install, publication, upload, push, version bump or merge.'});
  const inputFiles = ['src-csharp/Jinnangdai.Shell/Helpers/HeroOverlayWindow.cs', 'src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs',
    'src-csharp/Jinnangdai.Shell/Views/MainWindow.xaml.cs', 'src-csharp/Jinnangdai.Shell/Views/ClientUpdateWindow.cs',
    'src-csharp/Jinnangdai.Shell/Helpers/ClientUpdateWindows.cs', `${base}/Build-Step3Diagnostic.ps1`, `${base}/Run-UpdateWindowNative.ps1`,
    `${base}/collect-step3-round6.cjs`];
  const inherited = ['STEP2-ROUND6.md', 'STEP3-ROUND5.md', 'STEP3-ROUND3.md', 'STEP4-ROUND5.md',
    'evidence/step2-round6/browser/result.json', 'evidence/step2-round6/native/settings-entry/settings-activation.json',
    'evidence/step3-round5/native-summary.json', 'evidence/step3-round2/official-references.json'];
  write('inputs.json', {parentCommit: parent, collectedFromHead: git('rev-parse', 'HEAD'), copied,
    files: inputFiles.map(p => ({path: p, sha256: hash(p)})),
    inherited: inherited.map(p => ({path: `${base}/${p}`, sha256: hash(`${base}/${p}`)})),
    testedPackages: [finalPackage, standardPackage].map(p => ({path: p, sha256: hash(`${p}/Jinnangdai.Client.dll`)})),
    performanceRemeasured: false, reactRerun: false, allFourGoalsComplete: false, releaseApproved: false});
}

const inputs = read(`${out}/inputs.json`);
for (const file of [...inputs.files, ...inputs.inherited]) assert.equal(hash(file.path), file.sha256, file.path);
for (const file of inputs.copied) {
  assert.equal(hash(file.source), file.sha256, file.source);
  assert.equal(hash(`${out}/${file.path}`), file.sha256, file.path);
}
for (const pkg of inputs.testedPackages) assert.equal(hash(`${pkg.path}/Jinnangdai.Client.dll`), pkg.sha256);
const identity = read(`${out}/build/final-identity.json`);
assert.equal(identity.clientSha256, hash(`${finalPackage}/Jinnangdai.Client.dll`));
for (const source of identity.sources) assert.equal(hash(source.path), source.sha256, source.path);
for (const pkg of read(`${out}/build/fingerprints.json`)) {
  for (const file of pkg.files) assert.equal(hash(`${pkg.package}/${file.file}`), file.sha256, file.file);
}
const runs = read(`${out}/native-summary.json`);
for (const run of runs) {
  const launch = read(`${out}/native/${run.name}/launch-result.json`);
  const report = fs.existsSync(`${out}/native/${run.name}/report/result.txt`) ? fs.readFileSync(`${out}/native/${run.name}/report/result.txt`, 'utf8') : '';
  assert.equal(run.marker, report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'));
  assert.equal(run.exitCode, launch.exitCode);
  assert.equal(run.passed, run.exitCode === 0 && run.marker && (!run.main || (terminalValid(run.terminal) && externalValid(run.external))));
}
const direct = runs.find(r => r.name === 'ui-step3-r6-final-direct');
assert(direct?.passed, 'Final direct must have a complete terminal, not merely exit0');
const candidateLaunchers = runs.filter(r => r.name === 'ui-step3-r6-final-launcher' || r.name === 'ui-step3-r6-final-launcher-repeat');
const paired = candidateLaunchers.some(r => r.passed && r.clientSha256 === direct.clientSha256 && r.arguments === direct.arguments);
// Negative terminal variants test this verifier, not additional native scenes.
const badTerminal = [null, {...direct.terminal, source: 'before-close'}, {...direct.terminal, phase: 'downloading'},
  {...direct.terminal, busy: true}, {...direct.terminal, workCompleted: false}, {...direct.terminal, activeDownloads: 1},
  {...direct.terminal, retiredDownloads: -1}, {...direct.terminal, updateOwnerReleased: false},
  {...direct.terminal, updateClosed: false}, {...direct.terminal, updateHwndExists: true}];
for (const value of badTerminal) assert.equal(terminalValid(value), false);
for (const value of [null, {...direct.external, exitCode: 1}, {...direct.external, clientExited: false}, {...direct.external, updateHwndExists: true}, {...direct.external, updateHwndOwnerPid: 12}]) assert.equal(externalValid(value), false);
const tests = read(`${out}/tests/summary.json`).counters;
assert.equal(tests.total, 46); assert.equal(tests.passed, 46); assert.equal(tests.failed, 0); assert.equal(tests.notExecuted, 0);
const signed = read(`${out}/native/ui-step3-r6-final-signed/report/signed-fixture.json`);
assert.equal(signed.Installs, 0); assert.equal(signed.Downloads, 2);
assert(signed.hiddenAfter > signed.hiddenBefore && signed.hiddenAfter < signed.bytes);
assert.equal(signed.finalBytes, signed.bytes); assert(signed.restoredProgressAtLeast >= 9);
assert.equal(signed.sha256, hash('C:/Program Files/dotnet/dotnet.exe'));
const standard = read(`${out}/standard-check.json`);
assert.equal(standard.sha256, hash(`${standardPackage}/Jinnangdai.Client.dll`));
assert(Object.values(standard.diagnosticTypesAbsent).every(Boolean)); assert(standard.productionFixtureHtmlAbsent);
const safety = read(`${out}/safety.json`);
assert.equal(safety.checkedSourceFiles, 268); assert.equal(safety.originalStatusEntries, 473);
assert.equal(safety.originalStatusUnchanged, true); assert.deepEqual(safety.mismatches, []);
assert.deepEqual(safety.remainingTaskClients, []); assert.deepEqual(safety.trustOrInstallerChanges, []); assert.deepEqual(safety.versionChanges, []);
const report = fs.readFileSync(`${base}/STEP3-ROUND6.md`, 'utf8');
const links = [...report.matchAll(/\]\(([^)]+)\)/g)].map(m => m[1]).filter(x => !/^(https?:|#)/.test(x));
for (const link of links) assert(fs.existsSync(path.resolve(base, link)), link);
const jsonFiles = fs.readdirSync(out, {recursive: true}).filter(f => String(f).endsWith('.json') && String(f) !== 'validation.json');
for (const file of jsonFiles) read(path.join(out, String(file)));
const result = {jsonFiles: jsonFiles.length + 1, copiedFiles: inputs.copied.length, nativeRuns: runs.length,
  nativePassed: runs.filter(r => r.passed).length, nativeFailed: runs.filter(r => !r.passed).length,
  finalDirectLauncherPairComplete: paired, explicitExitComplete: runs.some(r => r.name === 'ui-step3-r6-final-exit' && r.passed),
  unitTests: tests.passed, negativeVerifierCases: 15, localLinks: links.length,
  performanceRemeasured: false, allFourGoalsComplete: false, releaseApproved: false};
write('validation.json', result);
console.log(JSON.stringify(result));
