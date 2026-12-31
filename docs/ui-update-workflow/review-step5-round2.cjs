// Independent round-2 index audit. No client, browser, installer, or desktop input.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const cp = require('node:child_process');
const repo = path.resolve(__dirname, '../..');
const docs = __dirname;
const reviewedHead = '0e9b081566dc3c78acebe86e8c9a27cb358d4c70';
const previousReview = 'd25a8eeec84548ce0a738d4291acfdc97ca03031';
const read = file => fs.readFileSync(path.resolve(docs, file), 'utf8').replace(/^\uFEFF/, '');
const json = file => JSON.parse(read(file));
const sha = file => crypto.createHash('sha256').update(fs.readFileSync(path.resolve(docs, file))).digest('hex').toUpperCase();
const git = (...args) => cp.execFileSync('git', args, {cwd: repo, encoding: 'utf8'}).trim();
function csv(file) {
  const text = read(file), rows = [];
  let row = [], cell = '', quoted = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (c === '"') {
      if (quoted && text[i + 1] === '"') { cell += '"'; i++; }
      else quoted = !quoted;
    } else if (c === ',' && !quoted) { row.push(cell); cell = ''; }
    else if (c === '\n' && !quoted) { row.push(cell.replace(/\r$/, '')); rows.push(row); row = []; cell = ''; }
    else cell += c;
  }
  assert(!quoted, file);
  if (cell || row.length) { row.push(cell.replace(/\r$/, '')); rows.push(row); }
  const headers = rows.shift();
  return rows.filter(r => r.some(Boolean)).map(r => {
    assert.equal(r.length, headers.length, file);
    return Object.fromEntries(headers.map((key, i) => [key, r[i]]));
  });
}
const tally = (rows, field) => rows.reduce((out, row) => {
  out[row[field]] = (out[row[field]] || 0) + 1; return out;
}, {});
const sameSet = (a, b) => assert.deepEqual([...a].sort(), [...b].sort());
const files = new Set(['review-step5-round2.cjs', 'STEP5-ROUND2-REVIEW.md']);
let referenceOccurrences = 0, anchoredOccurrences = 0;
function checkReference(reference) {
  const at = reference.indexOf('#');
  const file = at < 0 ? reference : reference.slice(0, at);
  assert(fs.existsSync(path.resolve(docs, file)), reference);
  files.add(file); referenceOccurrences++;
  if (at >= 0) {
    const anchor = reference.slice(at + 1);
    assert(anchor && read(file).includes(anchor), reference);
    anchoredOccurrences++;
  }
}
const changedFiles = git('diff', '--name-only', previousReview, reviewedHead).split(/\r?\n/);
const expectedFiles = ['README.md', 'STEP4-ROUND9.md', 'index-step4-round9.cjs',
  'step4-round9-logical.csv', 'step4-round9-instances.csv', 'step4-round9-scenarios.csv'];
sameSet(changedFiles, expectedFiles.map(file => `docs/ui-update-workflow/${file}`));
expectedFiles.forEach(file => files.add(file));
assert.equal(git('diff', previousReview, '--', 'src-ui', 'src-csharp', 'version.props', 'Directory.Build.props', 'AGENTS.md'), '');
const baseline = csv('acceptance.csv'), logical = csv('step4-round9-logical.csv');
const instances = csv('step4-round9-instances.csv'), scenarios = csv('step4-round9-scenarios.csv');
const logicalIds = new Set(logical.map(row => row.logical_id));
const instanceKey = row => JSON.stringify([row.logical_id, row.instance_key]);
const sceneKey = row => JSON.stringify([row.logical_id, row.instance_key, row.profile]);
const instanceKeys = new Set(instances.map(instanceKey));
assert.equal(baseline.length, 172); assert.equal(logical.length, logicalIds.size);
sameSet(logicalIds, baseline.map(row => row.id));
assert.equal(instances.length, instanceKeys.size);
assert.equal(scenarios.length, new Set(scenarios.map(sceneKey)).size);
assert.equal(scenarios.length, instances.length * 8);
for (const row of logical) {
  assert.equal(Number(row.instances), instances.filter(item => item.logical_id === row.logical_id).length);
  for (const field of ['source', 'instance_index', 'scenario_index', 'historical_reference'])
    row[field].split(' | ').forEach(checkReference);
}
for (const row of instances) {
  assert(logicalIds.has(row.logical_id));
  sameSet(scenarios.filter(scene => instanceKey(scene) === instanceKey(row)).map(scene => scene.profile),
    ['R01', 'R02', 'R03', 'R04', 'R05', 'R06', 'R07', 'R08']);
  row.source.split(' | ').forEach(checkReference);
  checkReference(row.historical_reference);
}
for (const row of scenarios) {
  assert(instanceKeys.has(instanceKey(row)));
  assert(row.operation && row.expected && row.actual && row.remaining);
  checkReference(row.historical_reference);
  assert(['部分验证（所列断言）', '未验证', '阻塞', '不适用'].includes(row.status));
  if (row.evidence) {
    assert.equal(row.status, '部分验证（所列断言）');
    assert(row.scope);
    row.evidence.split(' | ').flatMap(part => part.split(' + ')).forEach(checkReference);
  } else assert.notEqual(row.status, '部分验证（所列断言）');
  if (row.status === '不适用') assert.equal(row.logical_id, 'U05');
  if (row.status === '阻塞') assert(['W14', 'W15'].includes(row.logical_id));
}
assert.deepEqual(tally(logical, 'status'), {'部分验证（所列断言）': 25, '未验证': 146, '不适用（当前已移除）': 1});
assert.deepEqual(tally(instances, 'kind'), {'源码展开规则／待枚举': 93, '有原始观察': 55,
  '逻辑实例／待逐场景验证': 150, '源码确认已移除': 1});
assert.deepEqual(tally(scenarios, 'status'), {'未验证': 2279, '部分验证（所列断言）': 78, '不适用': 8, '阻塞': 27});
// Independently inspect metadata and real terminal state, not just textual PASS anchors.
const native = 'evidence/step4-round8/native/launcher';
const top = json(`${native}/report/top-activation.json`);
const settings = json(`${native}/report/settings-activation.json`);
assert.equal(top.length, 3); assert.equal(settings.length, 3);
assert.equal(new Set(top.map(row => row.mainHwnd)).size, 2);
assert.equal(new Set([...top, ...settings].map(row => row.updateHwnd)).size, 1);
for (const row of top) {
  assert.equal(row.foregroundBeforeClick, row.menuHwnd);
  assert.equal(row.foregroundAfterClick, row.updateHwnd);
  for (const id of ['T39', 'W01']) assert(instanceKeys.has(instanceKey({logical_id: id,
    instance_key: `top:${row.mainHwnd}/menu:${row.menuHwnd}/click:${row.repeat}`})));
}
for (const row of settings) {
  assert.equal(row.foregroundBeforeClick, row.settingsHwnd);
  assert.equal(row.foregroundAfterWait, row.updateHwnd);
  for (const id of ['U04', 'W01']) assert(instanceKeys.has(instanceKey({logical_id: id,
    instance_key: `settings:${row.settingsHwnd}/click:${row.repeat}`})));
}
const terminal = json(`${native}/report/terminal-state.json`), exit = json(`${native}/exit-observation.json`);
assert.equal(terminal.source, 'last-main.Closed'); assert.equal(terminal.phase, 'stopped');
assert.equal(terminal.liveMainWindows, 0); assert.equal(terminal.busy, false); assert(terminal.workCompleted);
assert.equal(terminal.activeDownloads, 0); assert.equal(terminal.downloads, 4); assert.equal(terminal.retiredDownloads, 4);
assert(terminal.updateOwnerReleased && terminal.updateClosed); assert.equal(terminal.updateHwndExists, false);
assert.equal(terminal.Installs, 1); // Injected refusal, not a successful installation.
assert.equal(exit.source, 'external-after-WaitForExit'); assert(exit.clientExited && exit.launcherExited);
assert.equal(exit.clientPid, terminal.processId); assert.equal(exit.exitCode, 0);
assert.equal(exit.updateHwndOwnerPid, 0); assert.equal(exit.updateHwndExists, false);
const basic = json('evidence/step4-round6/browser/basic.json');
assert.equal(basic.results.length, 5); assert(basic.results.every(row => row.status === 'passed'));
assert.equal(basic.errors.length, 0);
const layout = JSON.parse(json('evidence/step4-round8/browser-check.json').layout.value);
assert.equal(layout.sidebarWidth, 240); assert.equal(layout.mainWidth, 880);
assert.equal(layout.sidebarAppLogos, 0); assert.equal(layout.titlebarLogos, 1); assert.equal(layout.categoryIcons, 9);
assert.equal(layout.documentWidth, layout.viewport.width);
// Safety and evidence checks are inherited but rerun as read-only validation, not new UI tests.
const oldRecord = 'evidence/step5-review/validation.json';
const oldHash = sha(oldRecord);
const previous = JSON.parse(cp.execFileSync(process.execPath, [path.join(docs, 'review-step5.cjs'), '--verify'],
  {cwd: repo, encoding: 'utf8', maxBuffer: 4 * 1024 * 1024}));
assert.equal(sha(oldRecord), oldHash);
assert.equal(previous.originalPerformanceGateAccepted, false);
assert.equal(previous.allFourGoalsComplete, false);
files.add(oldRecord);
const result = {reviewedHead, previousReview, changedFiles, productChangesSincePreviousReview: false,
  logicalControls: logical.length, instanceKeys: instances.length, sceneRows: scenarios.length,
  logicalStatuses: tally(logical, 'status'), instanceKinds: tally(instances, 'kind'), scenarioStatuses: tally(scenarios, 'status'),
  references: {occurrences: referenceOccurrences, anchoredOccurrences, uniqueFiles: files.size},
  sampledMetadata: {topEntries: top.length, settingsEntries: settings.length, mainWindows: 2, updateWindows: 1,
    realClosedAndExternalExit: true, installsMeaning: 'One injected refusal, no file executed', browserGroups: 5,
    scope: 'Inherited observations, no application or UI tests rerun in review'},
  inheritedReadOnlyAudit: {passed: true, originalProtected: previous.originalProtected,
    standardSha256: previous.identities.find(row => row.label === 'standard').clientSha256,
    fixtureSha256: previous.identities.find(row => row.label === 'fixture').clientSha256,
    performanceGateAccepted: false},
  gates: {E1IndexStructureAccepted: true, E1ActualMatrixComplete: false, E2FullPerformanceAccepted: false,
    E3RealInstallAccepted: false, focusedStageEvidenceAccepted: true, allFourGoalsComplete: false, releaseApproved: false},
  conclusion: '验收证据需补全',
  inputs: [...files].sort().map(file => ({file, sha256: sha(file)}))};
const target = path.join(docs, 'evidence/step5-round2-review/validation.json');
if (process.argv.includes('--record')) {
  assert(!fs.existsSync(target), 'Do not overwrite sealed round-2 evidence');
  fs.mkdirSync(path.dirname(target), {recursive: true});
  fs.writeFileSync(target, JSON.stringify(result, null, 2) + '\n');
} else assert.deepEqual(JSON.parse(fs.readFileSync(target, 'utf8')), result);
console.log(JSON.stringify({...result, inputs: {hashedFiles: result.inputs.length}}));
