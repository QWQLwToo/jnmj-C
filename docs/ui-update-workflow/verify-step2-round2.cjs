const fs = require('node:fs');
const path = require('node:path');

const root = process.cwd();
const docs = path.join(root, 'docs/ui-update-workflow');
const evidence = path.join(docs, 'evidence/step2-round2');
const errors = [];
const checks = [];
const check = (name, ok, detail) => {
  checks.push({name, ok: Boolean(ok), detail});
  if (!ok) errors.push(`${name}: ${detail}`);
};
const json = relative => JSON.parse(fs.readFileSync(path.join(evidence, relative), 'utf8').replace(/^\uFEFF/, ''));
const text = relative => fs.readFileSync(path.join(docs, relative), 'utf8').replace(/^\uFEFF/, '');
const rows = relative => {
  const source = text(relative);
  let result = [], row = [], value = '', quoted = false;
  for (let i = 0; i < source.length; i++) {
    const c = source[i];
    if (c === '"') {
      if (quoted && source[i + 1] === '"') { value += '"'; i++; }
      else quoted = !quoted;
    } else if (c === ',' && !quoted) { row.push(value); value = ''; }
    else if (c === '\n' && !quoted) { row.push(value.replace(/\r$/, '')); result.push(row); row = []; value = ''; }
    else value += c;
  }
  if (value || row.length) { row.push(value); result.push(row); }
  const header = result.shift();
  return result.filter(r => r.some(Boolean)).map(r => Object.fromEntries(header.map((h, i) => [h, r[i] || ''])));
};

const counts = json('counts.json');
check('control count', counts.controls === 172, JSON.stringify(counts));
check('profile count', counts.profiles === 1376, JSON.stringify(counts));
check('unit count', counts.unitTests === 725, JSON.stringify(counts));
check('no full control claim', counts.fullyPassedControls === 0, JSON.stringify(counts));

const controls = rows('step2-round2-acceptance.csv');
const profiles = rows('step2-round2-profile-gaps.csv');
const scenes = rows('step2-round2-scenes.csv');
check('unique controls', controls.length === 172 && new Set(controls.map(r => r.id)).size === 172, `${controls.length}`);
check('all controls bounded', controls.every(r => r.status === '部分已验证；整项未通过' || r.status === '未验证'), [...new Set(controls.map(r => r.status))].join(', '));
check('unique profiles', profiles.length === 1376 && new Set(profiles.map(r => `${r.control_id}:${r.profile}`)).size === 1376, `${profiles.length}`);
check('profiles remain open', profiles.every(r => r.status === '未完整验证'), [...new Set(profiles.map(r => r.status))].join(', '));
check('unique scenes', scenes.length === counts.scenes && new Set(scenes.map(r => r.id)).size === scenes.length, `${scenes.length}`);

const native = json('native-summary.json');
const byName = new Map(native.map(r => [r.name, r]));
for (const name of ['ui-step2-round2-final-native1', 'ui-step2-round2-final-native2', 'ui-step3-round2-debug-update1', 'ui-step3-round2-debug-update2', 'ui-step3-round2-release-update1']) {
  const run = byName.get(name);
  check(`native pass ${name}`, run?.passed === true && run.exitCode === 0 && run.markerPresent === true, JSON.stringify(run));
}
check('same final debug bytes', byName.get('ui-step2-round2-final-native1')?.clientSha256 === byName.get('ui-step2-round2-final-native2')?.clientSha256, 'direct/launcher DLL hashes differ');
check('old crash retained', byName.get('ui-step2-round2-repro')?.exitCode === -1073740940 && byName.get('ui-step2-round2-repro')?.passed === false, JSON.stringify(byName.get('ui-step2-round2-repro')));
check('1.6 servicing failure retained', byName.get('ui-step2-round2-fixed-1')?.exitCode === -1073740940 && byName.get('ui-step2-round2-fixed-1')?.passed === false, JSON.stringify(byName.get('ui-step2-round2-fixed-1')));
const tooltip = fs.readFileSync(path.join(evidence, 'native/ui-step2-round2-final-native2/report/result.txt'), 'utf8');
check('tooltip repeated OS cycles', /TOOLTIP real OS hover\/leave cycle=2 passed/.test(tooltip) && /cycle=3 passed/.test(tooltip), 'missing repeated hover/leave markers');

const originalProbe = fs.readFileSync(path.join(evidence, 'debugger/parameters.txt'), 'utf8');
const fixedProbe = fs.readFileSync(path.join(evidence, 'debugger/capacity17.txt'), 'utf8');
check('captured bad capacity', /ALLOCATION size=0+118/.test(originalProbe) && /chars=0+118/.test(originalProbe) && /PathCchCombineEx/.test(originalProbe), 'old allocation/cch evidence missing');
check('captured fixed capacity', /ALLOCATION size=0+11c/i.test(fixedProbe) && /chars=0+8e/i.test(fixedProbe) && /PathCchCombineEx/.test(fixedProbe), 'fixed allocation/cch evidence missing');
const fix = json('official-fix.json');
check('official fix identity', fix.commit === '1db04b650194f090ba1b52ae48f61277737c19f0' && fix.observedAfter.cchPathOut === 142, JSON.stringify(fix));
check('lifecycle risk explicit', fix.lifecycle.supported === false && fix.lifecycle.selectedEndOfSupport === '2026-05-27', JSON.stringify(fix.lifecycle));

const signatures = json('mrm-signatures.json');
check('MRM signatures valid', signatures.length === 5 && signatures.every(r => r.status === 'Valid' && /Microsoft Corporation/.test(r.signer)), JSON.stringify(signatures));
const standard = json('standard-release-check.json');
check('diagnostics absent from standard Release', standard.updateWindowSmokeAbsent && standard.heroSettingsSmokeAbsent && standard.heroNativeSmokeAbsent, JSON.stringify(standard));

const unit = json('unit-tests.json');
check('725 tests passed', unit.counters.total === 725 && unit.counters.passed === 725 && unit.counters.failed === 0, JSON.stringify(unit.counters));
const browser = json('kettu-browser-observation.json');
check('browser limits recorded', browser.console.pageErrors === 0 && browser.console.nonfatalWarnings.length === 1 && /Control\+Tab left selection unchanged/.test(browser.tabs.limit) && /separate native overlay HWND/.test(browser.liveRecheck.tabs.fixtureLimit), JSON.stringify(browser));

const performance = json('performance.json');
check('short comparison passes fixed budget', performance.shortComparison.comparable && performance.shortComparison.memoryPass && performance.shortComparison.cpuPass && performance.shortComparison.cpuDeltaPercentagePoints <= 0.5, JSON.stringify(performance.shortComparison));
check('idle comparison passes fixed budget', performance.idleComparison.comparable && performance.idleComparison.memoryPass && performance.idleComparison.cpuPass, JSON.stringify(performance.idleComparison));
check('old CPU failure retained', performance.historicalStep4ShortFailure.cpuPass === false && performance.historicalStep4ShortFailure.cpuDeltaPercentagePoints > 0.5, JSON.stringify(performance.historicalStep4ShortFailure));
check('all eight performance launches usable', ['before','after','before-idle','after-idle'].every(k => performance.measurements[k].comparable && performance.measurements[k].rounds.every(r => r.exitCode === 0 && r.passed)), 'one or more fixed-plan launches failed');
check('non-16GB classification explicit', /not 16GB/.test(performance.classification), performance.classification);

const source = json('source-safety.json');
check('source tree preserved', source.checkedSourceFiles === 268 && source.mismatches.length === 0 && source.sourceStatusEntries === 473 && source.sourceStatusUnchanged, JSON.stringify(source));
check('no diagnostic process', source.remainingDiagnosticProcesses.length === 0, JSON.stringify(source.remainingDiagnosticProcesses));
check('no short-path staging', source.remainingShortPathEntries.length === 0, JSON.stringify(source.remainingShortPathEntries));

const report = text('STEP2-ROUND2.md');
const localLinks = [...report.matchAll(/\[[^\]]+\]\((?!https?:)([^)#]+)(?:#[^)]+)?\)/g)].map(m => m[1]);
const missingLinks = localLinks.filter(link => !fs.existsSync(path.resolve(docs, link)));
check('report local links', missingLinks.length === 0, missingLinks.join(', '));
check('report retains release boundary', /不是四项目标完成声明/.test(report) && /不是 16 GB 实机/.test(report) && /停止服务|停止支持|out of support/i.test(report), 'missing completion/environment/lifecycle boundary');

const result = {checkedAt: source.capturedAt, checks, passed: errors.length === 0, errors};
fs.writeFileSync(path.join(evidence, 'validation.json'), JSON.stringify(result, null, 2) + '\n');
if (errors.length) {
  console.error(errors.join('\n'));
  process.exit(1);
}
console.log(JSON.stringify({passed: true, checks: checks.length, controls: controls.length, profiles: profiles.length, scenes: scenes.length}));
