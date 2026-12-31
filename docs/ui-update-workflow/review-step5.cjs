// Independent evidence audit. Does not launch the client, install, or edit product files.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const cp = require('node:child_process');
const assert = require('node:assert/strict');
const base = 'docs/ui-update-workflow';
const out = `${base}/evidence/step5-review`;
const reviewedHead = '7de3c8a6a33a641d59719cf83247a6b1b8e4ccc5';
const read = p => JSON.parse(fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, ''));
const hash = p => crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const git = (...args) => cp.execFileSync('git', args, {encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe']}).trimEnd();
const median = values => {
  const sorted = [...values].sort((a, b) => a - b), middle = Math.floor(sorted.length / 2);
  return sorted.length % 2 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
};
function csv(p) {
  const text = fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, '');
  const rows = []; let row = [], cell = '', quoted = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (c === '"') {
      if (quoted && text[i + 1] === '"') { cell += '"'; i++; }
      else quoted = !quoted;
    } else if (c === ',' && !quoted) { row.push(cell); cell = ''; }
    else if (c === '\n' && !quoted) { row.push(cell.replace(/\r$/, '')); rows.push(row); row = []; cell = ''; }
    else cell += c;
  }
  assert(!quoted, `Unclosed CSV field: ${p}`);
  if (cell || row.length) { row.push(cell.replace(/\r$/, '')); rows.push(row); }
  const headers = rows.shift();
  return rows.filter(r => r.some(Boolean)).map(r => {
    assert.equal(r.length, headers.length, p);
    return Object.fromEntries(headers.map((key, i) => [key, r[i]]));
  });
}
function counts(rows, field) {
  return rows.reduce((result, r) => { result[r[field]] = (result[r[field]] || 0) + 1; return result; }, {});
}
function performance(label) {
  const root = `${base}/evidence/step4-round8/performance/${label}`;
  const samples = read(`${root}/run-1/samples.json`), env = read(`${root}/environment.json`);
  const run = read(`${root}/run-1/run.json`);
  assert(samples.every((s, i) => i === 0 || s.elapsedMs > samples[i - 1].elapsedMs));
  const kept = samples.filter(s => s.elapsedMs >= 10000 && s.elapsedMs <= samples[samples.length - 1].elapsedMs - 2000);
  const probes = kept.filter(s => Number.isFinite(s.wmNullMs)).map(s => s.wmNullMs).sort((a, b) => a - b);
  const result = {
    physicalGiB: env.physicalBytes / 2 ** 30, samples: samples.length, retained: kept.length,
    firstRetainedMs: kept[0].elapsedMs, lastRetainedMs: kept.at(-1).elapsedMs,
    privateMiB: median(kept.map(s => s.privateBytes / 2 ** 20)),
    wsMiB: median(kept.map(s => s.workingSetBytes / 2 ** 20)),
    cpuOneCorePercent: 100 * kept.reduce((sum, s) => sum + s.cpuDeltaMs, 0) / kept.reduce((sum, s) => sum + s.intervalMs, 0),
    gpuPrivateMiB: median(kept.map(s => s.members.filter(m => m.role === 'gpu-process').reduce((sum, m) => sum + m.privateBytes / 2 ** 20, 0))),
    renderers: median(kept.map(s => s.members.filter(m => m.role === 'renderer').length)),
    wmNullP95Ms: probes[Math.ceil(probes.length * .95) - 1],
    startupMs: run.result.startupMs, exitCode: run.exitCode, unresponsive: kept.filter(s => s.responsive === false).length
  };
  assert.equal(env.rounds, 1); assert.equal(env.seconds, 30); assert.equal(run.exitCode, 0); assert(run.result.passed);
  const recorded = read(`${base}/evidence/step4-round8/performance.json`)[label];
  for (const key of ['privateMiB', 'cpuOneCorePercent', 'gpuPrivateMiB', 'wmNullP95Ms', 'startupMs']) assert.equal(result[key], recorded[key]);
  assert.equal(result.wsMiB, recorded.workingSetMiB); assert.equal(result.renderers, recorded.rendererCount);
  for (const f of env.packageHashes) assert.equal(hash(path.join(env.packageDirectory, f.File)), f.Hash.toUpperCase());
  return result;
}
function native(label) {
  const root = `${base}/evidence/step4-round8/native/${label}`;
  const terminal = read(`${root}/report/terminal-state.json`), external = read(`${root}/exit-observation.json`);
  const launch = read(`${root}/launch-result.json`);
  assert(fs.readFileSync(`${root}/report/result.txt`, 'utf8').split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'));
  assert.equal(terminal.source, 'last-main.Closed'); assert.equal(terminal.liveMainWindows, 0);
  assert.equal(terminal.phase, 'stopped'); assert.equal(terminal.busy, false); assert(terminal.workCompleted);
  assert.equal(terminal.activeDownloads, 0); assert.equal(terminal.downloads, terminal.retiredDownloads);
  assert(terminal.updateOwnerReleased && terminal.updateClosed); assert.equal(terminal.updateHwndExists, false);
  assert.equal(external.source, 'external-after-WaitForExit'); assert(external.clientExited && external.launcherExited);
  assert.equal(external.clientPid, terminal.processId); assert.equal(external.updateHwndOwnerPid, 0);
  assert.equal(external.exitCode, 0); assert.equal(external.updateHwndExists, false); assert.equal(launch.exitCode, 0);
  const trace = fs.readFileSync(`${root}/report/activation-trace.jsonl`, 'utf8').trim().split(/\r?\n/).map(JSON.parse);
  trace.forEach((r, i) => { assert.equal(r.sequence, i + 1); assert.equal(r.processId, terminal.processId); if (i) assert(r.ticks >= trace[i - 1].ticks); });
  const commands = trace.filter(r => r.stage === 'update.command.received'); assert.equal(commands.length, 3);
  const preconditions = trace.filter(r => r.stage === 'input.update-entry.precondition'); assert.equal(preconditions.length, 6);
  preconditions.forEach(r => { assert(r.exists && r.visible); assert.equal(r.foreground, r.hwnd); assert.match(r.detail, /interactive=True/); });
  for (const command of commands) {
    assert(command.sourceExists && command.sourceVisible); assert.equal(command.foreground, command.source);
    const later = trace.slice(command.sequence);
    const decision = later.find(r => r.stage === 'update.show.source-decision');
    const shown = later.find(r => r.stage === 'update.show.after');
    const detach = later.find(r => r.stage === 'menu.detach.after' && r.hwnd === command.source);
    assert.equal(decision.detail, 'transfer=True'); assert.equal(decision.source, command.source);
    assert(shown.visible && shown.exists); assert.equal(shown.foreground, terminal.updateHwnd);
    assert.equal(shown.hwnd, terminal.updateHwnd); assert(shown.sequence < detach.sequence);
  }
  return {label, clientSha256: launch.clientSha256, traceLines: trace.length, commands: commands.length,
    preconditions: preconditions.length, realClosedAndExternalExit: true, installsAreInjectedRefusals: terminal.Installs,
    interpretation: label === 'direct' ? 'Inherited step3 round8 run, not rerun by reviewer' : 'Step4 round8 launcher run, not rerun by reviewer'};
}
function trx(p) {
  const text = fs.readFileSync(p, 'utf8');
  const tag = text.match(/<Counters\s+([^>]+)\/>/)[1];
  const attrs = Object.fromEntries([...tag.matchAll(/(\w+)="(\d+)"/g)].map(m => [m[1], Number(m[2])]));
  assert.equal(attrs.failed, 0); assert.equal(attrs.notExecuted, 0); assert.equal(attrs.executed, attrs.passed);
  return {path: p, executed: attrs.executed, passed: attrs.passed, rerunByReviewer: false};
}
async function officialChecks() {
  const urls = [
    'https://raw.githubusercontent.com/heroui-inc/heroui/v3.2.8/packages/react/src/components/switch/switch.tsx',
    'https://heroui.com/docs/react/components/number-field',
    'https://heroui.pro/docs/react/components/navbar',
    'https://heroui.pro/docs/react/components/sidebar',
    'https://heroui.pro/docs/react/components/segment',
    'https://learn.microsoft.com/windows/apps/windows-app-sdk/stable-channel'
  ];
  return Promise.all(urls.map(async url => {
    try {
      const response = await fetch(url, {signal: AbortSignal.timeout(15000)}), text = await response.text();
      const entry = {url, checkedAt: new Date().toISOString(), status: response.status,
        bytes: Buffer.byteLength(text), responseSha256: crypto.createHash('sha256').update(text).digest('hex').toUpperCase(),
        title: text.match(/<title>([^<]*)<\/title>/i)?.[1] ?? null};
      if (url.includes('stable-channel')) {
        const row = text.match(/<tr>\s*<td>1\.7<\/td>[\s\S]*?<\/tr>/)?.[0];
        entry.windowsAppSdk17Row = row ? [...row.matchAll(/<td>([^<]*)<\/td>/g)].map(m => m[1]) : null;
        entry.lastModified = response.headers.get('last-modified');
      }
      return entry;
    } catch (error) { return {url, checkedAt: new Date().toISOString(), error: error.message}; }
  }));
}
function audit() {
  assert.equal(git('diff', reviewedHead, '--', 'src-ui', 'src-csharp', 'version.props', 'Directory.Build.props'), '');
  const ledger = csv(`${base}/acceptance.csv`), gaps = csv(`${base}/step2-round2-profile-gaps.csv`), focused = csv(`${base}/step4-round8-acceptance.csv`);
  assert.equal(ledger.length, 172); assert.equal(gaps.length, 1376); assert.equal(focused.length, 24);
  for (const rows of [ledger, gaps, focused]) assert.equal(new Set(rows.map(r => r.id)).size, rows.length);
  const identities = ['standard', 'fixture'].map(label => {
    const identity = read(`${base}/evidence/step4-round8/build/${label}-identity.json`);
    for (const file of identity.sources) assert.equal(hash(file.path), file.sha256.toUpperCase(), file.path);
    const pkg = label === 'standard' ? 'artifacts/ui-step3-step2-r7-standard' : 'artifacts/ui-step3-r8-fixture';
    assert.equal(hash(`${pkg}/Jinnangdai.Client.dll`), identity.clientSha256);
    return {label, clientSha256: identity.clientSha256, selectedSourceHashesMatched: identity.sources.length};
  });
  const before = performance('before'), after = performance('after'), nativeRuns = ['direct', 'launcher'].map(native);
  assert.equal(nativeRuns[0].clientSha256, nativeRuns[1].clientSha256);
  const original = read(`${base}/evidence/source-snapshot.json`);
  for (const file of original.sourceFiles) assert.equal(hash(path.join(original.root, file.path)), file.sha256.toUpperCase());
  const status = git('-c', 'core.quotePath=false', '-C', original.root, 'status', '--porcelain=v1', '-uall').split(/\r?\n/).filter(Boolean);
  assert.deepEqual(status.sort(), [...original.status].sort());
  const versions = Object.fromEntries(['@heroui/react', '@heroui/styles', '@heroui-pro/react', 'react', 'react-dom', 'react-aria-components', 'motion'].map(name => [name, read(`src-ui/node_modules/${name}/package.json`).version]));
  assert.equal(versions['@heroui/react'], '3.2.8'); assert.equal(versions['@heroui-pro/react'], '1.0.1');
  return {reviewedHead, productChangedSinceReviewedHead: false, versions, identities, before, after,
    deltaPrivateMiB: after.privateMiB - before.privateMiB, referenceBudgetMiB: Math.max(30, before.privateMiB * .05),
    originalPerformanceGateAccepted: false, nativeRuns,
    inheritedTests: [trx(`${base}/evidence/step2-round7/tests/step2-round7.trx`), trx(`${base}/evidence/step3-round7/tests/step3-round7.trx`)],
    ledger: {originalControls: ledger.length, historicalScenarioRows: gaps.length, focusedRows: focused.length, focusedStatuses: counts(focused, 'status'),
      interpretation: 'Historical ledgers and focused groups are different scopes; no assertion that all 172 controls passed.'},
    originalProtected: {files: original.sourceFiles.length, statusEntries: status.length, hashesAndStatusMatch: true},
    conclusion: '验收证据需补全', allFourGoalsComplete: false, releaseApproved: false};
}
async function main() {
  const result = audit();
  if (process.argv.includes('--record')) {
    assert(!fs.existsSync(`${out}/validation.json`), 'Preserve sealed review evidence');
    const official = await officialChecks();
    fs.mkdirSync(out, {recursive: true});
    fs.writeFileSync(`${out}/official-check.json`, JSON.stringify(official, null, 2) + '\n');
    const inputs = [__filename, `${base}/STEP5-REVIEW.md`, `${out}/official-check.json`,
      `${base}/STEP2-ROUND7.md`, `${base}/STEP3-ROUND8.md`, `${base}/STEP4-ROUND8.md`,
      `${base}/evidence/step4-round8/inputs.json`, `${base}/evidence/step4-round8/performance.json`,
      `${base}/evidence/step4-round8/native-summary.json`, `${base}/evidence/authorization.json`,
      `${base}/evidence/step2-round2/official-fix.json`];
    result.inputs = inputs.map(p => ({path: path.relative('.', p).replaceAll('\\', '/'), sha256: hash(p)}));
    result.recordedAt = new Date().toISOString();
    fs.writeFileSync(`${out}/validation.json`, JSON.stringify(result, null, 2) + '\n');
  } else {
    const recorded = read(`${out}/validation.json`);
    for (const file of recorded.inputs) assert.equal(hash(file.path), file.sha256, file.path);
    const {inputs, recordedAt, ...previous} = recorded;
    assert.deepEqual(result, previous);
  }
  console.log(JSON.stringify(result));
}
main().catch(error => { console.error(error); process.exitCode = 1; });
