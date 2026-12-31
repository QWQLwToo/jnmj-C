// Round-3 scope and unchanged-evidence audit. Does not run the application or install.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const cp = require('node:child_process');
const docs = __dirname, repo = path.resolve(docs, '../..');
const output = path.join(docs, 'evidence/step5-round3-review/validation.json');
const reviewedHead = 'd5de798f1da8224f3af53834b85ae3aa6cdd89da';
const previousReview = '231dc15ec5668782af86e166b3d3bee36a8e6849';
const read = file => fs.readFileSync(path.resolve(docs, file), 'utf8').replace(/^\uFEFF/, '');
const json = file => JSON.parse(read(file));
const hash = file => crypto.createHash('sha256').update(fs.readFileSync(path.resolve(docs, file))).digest('hex').toUpperCase();
const git = (...args) => cp.execFileSync('git', args, {cwd: repo, encoding: 'utf8'}).trim();
const changes = git('diff', '--name-only', previousReview, reviewedHead).split(/\r?\n/);
assert.deepEqual(changes, ['docs/ui-update-workflow/STEP4-ROUND10.md',
  'docs/ui-update-workflow/evidence/step4-round10/validation.json']);
assert.equal(git('diff', previousReview, '--', 'src-ui', 'src-csharp', 'version.props', 'Directory.Build.props', 'AGENTS.md'), '');
const decisionFile = 'evidence/step5-round3-review/scope-decision.json';
const decision = json(decisionFile);
assert.equal(decision.questionId, 'review_completion_scope');
assert.deepEqual(decision.actualToolResponse.answers[decision.questionId].answers, ['按基础阶段收尾 (Recommended)']);
assert(decision.confirmedInCurrentReview);
assert.equal(decision.previousRecordCheck.observedExcerpt, '[tool: 阶段收尾 (cancelled)]');
for (const key of ['allFourGoalsComplete', 'releaseApproved', 'newImplementationOrInstallationAuthority'])
  assert.equal(decision[key], false);
const handoff = json('evidence/step4-round10/validation.json');
for (const key of ['applicationRerun', 'newPerformanceSamples', 'installationExecuted',
  'fullInteractionMatrixComplete', 'originalPerformanceGateAccepted', 'realProductInstallationAccepted',
  'allFourGoalsComplete', 'releaseApproved']) assert.equal(handoff[key], false);
// The checks below verify consistency and integrity of the recorded decision;
// they are not a cryptographic proof of who answered the question.
const scripts = ['index-step4-round9.cjs', 'review-step5.cjs', 'collect-step4-round8.cjs', 'review-step5-round2.cjs'];
const results = Object.fromEntries(scripts.map(file => [file, JSON.parse(cp.execFileSync(process.execPath,
  [path.join(docs, file), '--verify'], {cwd: repo, encoding: 'utf8', maxBuffer: 4 * 1024 * 1024}))]));
const original = results['review-step5.cjs'], previous = results['review-step5-round2.cjs'];
const round8 = results['collect-step4-round8.cjs'], index = results['index-step4-round9.cjs'];
assert(previous.gates.focusedStageEvidenceAccepted && previous.gates.E1IndexStructureAccepted);
assert.equal(previous.gates.E1ActualMatrixComplete, false);
assert.equal(previous.gates.E2FullPerformanceAccepted, false);
assert.equal(previous.gates.E3RealInstallAccepted, false);
assert.equal(index.allOriginalGoalsAccepted, false);
assert.equal(round8.allFourGoalsComplete, false); assert.equal(round8.releaseApproved, false);
assert.equal(original.productChangedSinceReviewedHead, false);
assert.equal(original.originalPerformanceGateAccepted, false);
const reports = ['STEP4-ROUND10.md', 'STEP5-ROUND3-REVIEW.md'];
let reportLinks = 0;
for (const file of reports) for (const match of read(file).matchAll(/\]\(([^)]+)\)/g)) {
  const target = path.resolve(docs, match[1].split('#')[0]);
  // This one link is the record being created, not a missing inherited input.
  if (!(process.argv.includes('--record') && target === output)) assert(fs.existsSync(target), match[1]);
  reportLinks++;
}
const inputs = [...new Set([...scripts, ...reports, decisionFile, 'review-step5-round3.cjs',
  'evidence/step4-round10/validation.json', 'evidence/step5-review/validation.json',
  'evidence/step5-round2-review/validation.json'])].sort();
const result = {reviewedHead, previousReview, changes, productUnchanged: true,
  scopeDecision: {questionId: decision.questionId, confirmedInCurrentReview: true,
    previousHistoryInsufficient: true, record: decisionFile, automatedCheckIsConsistencyNotUserAuthentication: true},
  checks: scripts.map(file => ({file, exitCode: 0, readOnly: true})),
  index: {logicalControls: index.logicalControls, instanceKeys: index.instances, sceneRows: index.scenarios,
    statuses: index.statuses, fullMatrixAccepted: false},
  inherited: {versions: original.versions, identities: original.identities, originalProtected: original.originalProtected,
    references: previous.references, nativeRuns: original.nativeRuns,
    shortPerformance: {physicalGiB: original.before.physicalGiB, rounds: 1, seconds: 30,
      beforePrivateMiB: original.before.privateMiB, afterPrivateMiB: original.after.privateMiB,
      referenceBudgetMiB: original.referenceBudgetMiB, originalPerformanceGateAccepted: false}},
  reportLinks, focusedStageAccepted: true, allFourGoalsComplete: false, releaseApproved: false,
  deferred: ['E1 actual full interaction matrix', 'E2 full performance and real visible-frame latency',
    'E3 trusted product non-production packages, recoverable target and real installation'],
  retainedRisks: ['Windows App SDK 1.7 unsupported in the previous official snapshot',
    'Successful staging lacks unified safe reclamation', 'Portable ZIP lacks visible transactional backup and automatic rollback'],
  applicationRerun: false, installationExecuted: false,
  independentConclusion: '基础阶段交付通过；原四项目标全量未验齐',
  workflowCompletionRoute: '四项目标通过验收',
  routeMeaning: 'Fixed completion option used only for the basic-stage scope explicitly confirmed in this review; not original full-goal or release certification',
  inputs: inputs.map(file => ({file, sha256: hash(file)}))};
if (process.argv.includes('--record')) {
  assert(!fs.existsSync(output), 'Preserve sealed review evidence');
  fs.writeFileSync(output, JSON.stringify(result, null, 2) + '\n');
} else assert.deepEqual(json('evidence/step5-round3-review/validation.json'), result);
console.log(JSON.stringify({...result, inputs: {hashedFiles: result.inputs.length}}));
