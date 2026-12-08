const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');

const base = 'docs/ui-update-workflow';
const out = `${base}/evidence/step2-round6`;
const read = file => JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
const hash = file => crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex').toUpperCase();

const inputs = read(`${out}/inputs.json`);
for (const file of inputs.files) assert.equal(hash(file.path), file.sha256, file.path);
for (const file of inputs.copied) {
  assert.equal(hash(file.source), file.sha256, file.source);
  assert.equal(hash(`${out}/${file.path}`), file.sha256, file.path);
}
assert.equal(hash(inputs.testedDebugDll.path), inputs.testedDebugDll.sha256);
assert.equal(inputs.testedDebugDll.sha256, inputs.buildIdentityDllSha256);

const prewarmLaunch = read(`${out}/native/prewarm/launch-result.json`);
assert.equal(prewarmLaunch.exitCode, 0);
assert.equal(prewarmLaunch.passed, true);
const supplemental = read(`${out}/native/prewarm/supplemental.json`);
const before = supplemental.find(record => record.phase === 'natural-prepare-expiry').data.before;
const after = supplemental.find(record => record.phase === 'natural-prepare-expiry-result').data;
assert.equal(before.settingsOwnerPresent, true);
assert.equal(before.settingsCorePresent, true);
assert.equal(before.rasterizationScale, 1.5);
assert.deepEqual(before.logicalTarget, { width: 1120, height: 760 });
assert.equal(before.physicalWidth, 1680);
assert.equal(before.physicalHeight, 1140);
assert.equal(after.settingsOwnerPresent, false);
assert.equal(after.settingsCorePresent, false);

const settingsLaunch = read(`${out}/native/settings-entry/launch-result.json`);
assert.equal(settingsLaunch.exitCode, 0);
assert.equal(settingsLaunch.clientSha256, inputs.testedDebugDll.sha256);
const activations = read(`${out}/native/settings-entry/settings-activation.json`);
assert.equal(activations.length, 3);
assert.equal(new Set(activations.map(record => record.settingsHwnd)).size, 1);
assert.equal(new Set(activations.map(record => record.updateHwnd)).size, 1);
for (const record of activations) {
  assert.equal(record.foregroundBeforeClick, record.settingsHwnd);
  assert.equal(record.foregroundAfterClick, record.updateHwnd);
  assert.equal(record.foregroundAfterWait, record.updateHwnd);
}
const nativeResult = fs.readFileSync(`${out}/native/settings-entry/result.txt`, 'utf8');
assert.equal((nativeResult.match(/actual settings entry restores same HWND and worker/g) || []).length, 3);
assert(nativeResult.includes('closing settings does not cancel independent download'));
assert(nativeResult.includes('focused settings-entry run retires its controlled worker'));
assert(nativeResult.includes('UPDATE_WINDOW_PASSED'));
const settingsSummary = read(`${out}/native/settings-entry/settings-entry-summary.json`);
assert.equal(settingsSummary.Checks, 1);
assert.equal(settingsSummary.Downloads, 1);
assert.equal(settingsSummary.Installs, 0);
assert.equal(settingsSummary.ActiveDownloads, 0);
assert.equal(settingsSummary.RetiredDownloads, 1);

const browser = read(`${out}/browser/result.json`);
assert.equal(browser.passed, true);
assert.deepEqual(browser.errors, []);
assert.deepEqual(browser.result.viewport, { width: 1120, height: 760 });
assert.equal(browser.result.sidebarAppLogos, 0);
assert.equal(browser.result.titlebarLogos, 1);
assert.equal(browser.result.categoryIcons, 9);
assert(browser.result.sidebar.width >= 236 && browser.result.sidebar.width <= 244);
assert(browser.result.main.width >= 875);
assert(browser.result.documentWidth <= browser.result.viewport.width);

const tests = read(`${out}/tests/summary.json`);
assert.deepEqual({ total: tests.total, executed: tests.executed, passed: tests.passed, failed: tests.failed, skipped: tests.skipped },
  { total: 732, executed: 730, passed: 730, failed: 0, skipped: 2 });

const safety = read(`${out}/safety.json`);
assert.equal(safety.checkedSourceFiles, 268);
assert.deepEqual(safety.mismatches, []);
assert.equal(safety.originalStatusEntries, 473);
assert.equal(safety.originalStatusUnchanged, true);
assert.deepEqual(safety.remainingDiagnosticProcesses, []);
assert.deepEqual(safety.trustOrInstallerChanges, []);
assert.deepEqual(safety.versionChanges, []);

const jsonFiles = [];
for (const file of fs.readdirSync(out, { recursive: true })) {
  if (String(file).endsWith('.json') && String(file) !== 'validation.json') {
    read(path.join(out, String(file)));
    jsonFiles.push(String(file));
  }
}
const document = fs.readFileSync(`${base}/STEP2-ROUND6.md`, 'utf8');
const links = [...document.matchAll(/\[[^\]]+\]\(([^)]+)\)/g)].map(match => match[1]).filter(link => !/^https?:/.test(link));
for (const link of links) assert(fs.existsSync(path.resolve(base, link)), link);

const validation = {
  jsonFiles: jsonFiles.length + 1,
  copiedFiles: inputs.copied.length,
  unit: tests,
  browserPassed: true,
  prewarmNaturalExpiryPassed: true,
  settingsEntryActivationsPassed: activations.length,
  originalSourceUnchanged: 268,
  originalStatusUnchanged: 473,
  standardReleasePerformanceClaim: false,
  versionBump: false,
  productionInstalls: 0,
  allFourGoalsComplete: false
};
fs.writeFileSync(`${out}/validation.json`, `${JSON.stringify(validation, null, 2)}\n`);
console.log(JSON.stringify(validation));
