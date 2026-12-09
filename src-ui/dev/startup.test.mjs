import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { readStartupSnapshot, startupSummary, startupErrorMessage, startupPhaseLabel } from '../src/startup.ts';
const module = { moduleId:'settings-surface', generation:4, phase:'resourcesWarm', progress:.5 };
const snapshot = () => ({ generation:4, retrying:false, modules:[{...module}] });

test('lazy fallback cannot certify the actual surface first paint', () => {
  const main = readFileSync(new URL('../src/main.tsx', import.meta.url), 'utf8');
  const bridge = readFileSync(new URL('../src/bridge.ts', import.meta.url), 'utf8');
  assert.match(main, /function BootSurface\(\)\s*\{[\s\S]*?useSurfaceReady\(false\)/);
  assert.match(bridge, /useSurfaceReady\(reportPainted = true\)/);
  assert.match(bridge, /if \(!reportPainted \|\| host.type !== "state"\) return;/);
});
test('retired generation cannot replace current startup', () => assert.equal(readStartupSnapshot(snapshot(), 5), null));
test('readiness target is projected only from known contracts', () => {
  const s = snapshot(); s.modules[0].readyWhen = 'surfaceReady';
  assert.equal(readStartupSnapshot(s).modules[0].readyWhen, 'surfaceReady');
  s.modules[0].readyWhen = 'remoteLoginSucceeded'; assert.equal(readStartupSnapshot(s), null);
});
test('same generation updates and future generation are accepted', () => { assert.ok(readStartupSnapshot(snapshot(),4)); assert.ok(readStartupSnapshot(snapshot(),3)); });
test('Shell state contract can carry a nested startup snapshot without losing its generation', () => {
  const message = { type:'state', startup:{generation:4, retrying:false, modules:[{...module}]}, theme:'System', animations:true };
  const startup = readStartupSnapshot(message.startup, 3);
  assert.equal(startup.generation, 4);
  assert.equal(startup.modules[0].moduleId, 'settings-surface');
});
test('mismatched module generation is rejected', () => { const s=snapshot(); s.modules[0].generation=3; assert.equal(readStartupSnapshot(s),null); });
test('duplicate registry IDs are rejected', () => { const s=snapshot(); s.modules.push({...module}); assert.equal(readStartupSnapshot(s),null); });
test('the frontend accepts the host 96-character module ID limit', () => {
  const moduleId = 'x'.repeat(96);
  const value = {generation:1, retrying:false, modules:[{moduleId, generation:1, phase:'registered', progress:0}]};
  assert.equal(readStartupSnapshot(value)?.modules[0].moduleId, moduleId);
  value.modules[0].moduleId = 'x'.repeat(97);
  assert.equal(readStartupSnapshot(value), null);
});
test('nonfinite and malformed progress are rejected', () => { for(const progress of [NaN,Infinity,'1']) { const s=snapshot(); s.modules[0].progress=progress; assert.equal(readStartupSnapshot(s),null); } });
test('progress bounds are clamped, not incremented by UI timers', () => { const s=snapshot(); s.modules[0].progress=2; assert.equal(readStartupSnapshot(s).modules[0].progress,1); });
test('resource warm is distinct from interactive', () => { assert.equal(startupPhaseLabel('resourcesWarm'),'资源已预热'); assert.equal(startupSummary(snapshot()).completed,0); });
test('completed resource-only module does not block the active module label', () => { const s=snapshot(); s.modules.unshift({...module,moduleId:'resource-health',progress:1}); assert.equal(startupSummary(s).activeModule.moduleId,'settings-surface'); });
test('failure never becomes completed just because progress is one', () => { const s=snapshot(); s.modules[0]={...module,phase:'failed',progress:1}; const summary=startupSummary(s); assert.equal(summary.failed,true); assert.equal(summary.completed,0); });
test('safe projection drops unrecognized fields and unsafe error text', () => { const s={...snapshot(),token:'not-projected'}; assert.ok(!('token' in readStartupSnapshot(s))); assert.equal(readStartupSnapshot({...s,errorCode:'https://secret.invalid/?token=x'}),null); assert.ok(!startupErrorMessage('arbitrary-secret').includes('arbitrary-secret')); });
