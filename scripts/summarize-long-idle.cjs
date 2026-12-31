// Keep raw evidence immutable. Readiness is not a physical input-to-frame metric.
const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict');
const [controlRoot, candidateRoot, output] = process.argv.slice(2);
assert(controlRoot && candidateRoot && output, 'Usage: node scripts/summarize-long-idle.cjs control candidate fresh-output.json');
assert(!fs.existsSync(output), 'Choose fresh evidence; do not overwrite a previous result.');
const read = file => JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
const median = a => { const v = [...a].sort((a,b)=>a-b); return (v[Math.floor((v.length-1)/2)] + v[Math.ceil((v.length-1)/2)])/2; };
function summarize(root) {
  const samples = read(path.join(root, 'report/long-idle-samples.json'));
  const result = read(path.join(root, 'report/long-idle-result.json'));
  assert.equal(result.timerAccelerated, false);
  const phases = ['before-idle', 'after-idle'].map(phase => {
    const rows = samples.filter(s => s.phase === phase), values = rows.map(s=>s.elapsedMs).sort((a,b)=>a-b);
    assert.equal(rows.length, 20, 'Require all samples for ' + root + ' ' + phase);
    return {phase, samples: rows.length, firstMs: rows[0].elapsedMs, medianMs: median(values),
      p95Ms: values[Math.ceil(values.length*.95)-1], maxMs: values.at(-1),
      allSameSurface: rows.every(s=>s.sameSurface), allSameHwnd: rows.every(s=>s.sameHwnd)};
  });
  return {root, launch: read(path.join(root,'launch-result.json')), result, phases};
}
const control = summarize(controlRoot), candidate = summarize(candidateRoot);
assert(candidate.result.seconds >= 600, 'Candidate must actually wait at least ten minutes.');
assert(candidate.result.retained && candidate.result.suspended && candidate.result.reused, 'Warm retention failed.');
const report = {control, candidate,
  cacheLifecyclePassed: true, physicalLatencyGateAccepted: false, allTopControlsVerified: false,
  limitation: 'Old-policy control waits 31s, candidate waits at least 600s: different idle durations, not a matched-duration before/after benchmark. Both use DOM click through production bridge to HWND-visible/DOM-ready, not OS input-to-visible-frame. Other work occurred during the candidate idle; not a controlled all-idle resource test. No real game/network or 16 GB certification.'};
fs.mkdirSync(path.dirname(output), {recursive:true});
fs.writeFileSync(output, JSON.stringify(report,null,2)+'\n');
console.log(JSON.stringify(report,null,2));
