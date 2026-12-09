// Recompute the registered gates from raw samples; never mutate input evidence.
const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict');
const [beforeRoot, afterRoot, output] = process.argv.slice(2);
assert(beforeRoot && afterRoot && output, 'Usage: node scripts/summarize-ui-performance.cjs before after fresh-output.json');
assert(!fs.existsSync(output), 'Preserve existing evidence; choose a fresh output.');
const read = p => JSON.parse(fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, ''));
const median = values => { const v = [...values].sort((a,b)=>a-b); return v.length ? (v[Math.floor((v.length-1)/2)]+v[Math.ceil((v.length-1)/2)])/2 : null; };
const p95 = values => { const v = [...values].sort((a,b)=>a-b); return v.length ? v[Math.ceil(v.length*.95)-1] : null; };
function summarize(root) {
  const environment = read(path.join(root, 'environment.json'));
  const rounds = Array.from({length:environment.rounds}, (_, i) => {
    const folder = path.join(root, 'run-'+(i+1)), run = read(path.join(folder,'run.json'));
    const raw = read(path.join(folder, 'samples.json'));
    const retained = raw.filter(s=>s.elapsedMs>=10000 && s.elapsedMs<=raw.at(-1).elapsedMs-2000);
    assert(retained.length>=5, 'Insufficient steady-state samples: '+folder);
    const probes = retained.filter(s=>typeof s.wmNullMs==='number');
    return {
      round:i+1, samples:raw.length, retained:retained.length,
      privateMiB:median(retained.map(s=>s.privateBytes/1048576)),
      privatePeakMiB:Math.max(...raw.map(s=>s.privateBytes/1048576)),
      workingSetMiB:median(retained.map(s=>s.workingSetBytes/1048576)),
      processCount:median(retained.map(s=>s.processCount)),
      cpuOneCorePercent:100*retained.reduce((n,s)=>n+s.cpuDeltaMs,0)/retained.reduce((n,s)=>n+s.intervalMs,0),
      wmNullP95Ms:p95(probes.map(s=>s.wmNullMs)),
      unresponsive:probes.filter(s=>!s.responsive).length,
      startupMs:run.result?.startupMs, splashReadyMs:run.result?.splashReadyMs??null,
      fixturePassed:run.result?.passed===true && run.exitCode===0,
      roles:['native','browser','gpu-process','renderer','utility'].map(role=>({role,
        privateMiB:retained.every(s=>Array.isArray(s.members)) ? median(retained.map(s=>s.members.filter(m=>m.role===role).reduce((n,m)=>n+m.privateBytes,0)/1048576)) : null}))
    };
  });
  return {root, physicalGiB:environment.physicalBytes/1073741824,
    seconds:environment.seconds, rounds,
    privateMiB:median(rounds.map(s=>s.privateMiB)),
    cpuOneCorePercent:median(rounds.map(s=>s.cpuOneCorePercent)),
    allFixturesPassed:rounds.every(s=>s.fixturePassed),
    classification:environment.classification};
}
const before=summarize(beforeRoot), after=summarize(afterRoot);
assert.equal(before.seconds,after.seconds,'Compare the same measurement duration.');
assert.equal(before.rounds.length,after.rounds.length,'Compare the same number of rounds.');
const privateBudgetMiB=Math.max(30,before.privateMiB*.05);
const privateDeltaMiB=after.privateMiB-before.privateMiB;
const cpuDeltaPercentagePoints=after.cpuOneCorePercent-before.cpuOneCorePercent;
const result={before,after,privateBudgetMiB,privateDeltaMiB,cpuDeltaPercentagePoints,
  privateWithinGate:privateDeltaMiB<=privateBudgetMiB,
  cpuWithinGate:cpuDeltaPercentagePoints<=.5,
  gatesChanged:false,
  originalPerformanceGateAccepted:false,
  method:'>=10s through last-sample-minus2s; per-round Private/WS medians; median across rounds; interval-weighted one-core CPU per round. WM_NULL is message-pump response, not input-to-visible-frame. No trim/forced GC. Synthetic fixture, not real game idle or 16 GB certification. A short/long comparison alone does not certify all gates.'};
fs.mkdirSync(path.dirname(output),{recursive:true});
fs.writeFileSync(output,JSON.stringify(result,null,2)+'\n');
console.log(JSON.stringify(result,null,2));
