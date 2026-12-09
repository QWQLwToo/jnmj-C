// Runs the production viewport script against the same deterministic harness
// as xUnit, without compiling or editing its source. Evidence is append-free.
const fs = require('node:fs');
const path = require('node:path');
const cp = require('node:child_process');
const root = path.resolve(__dirname, '..');
const script = fs.readFileSync(path.join(root, 'src-csharp/Jinnangdai.Core/Scripting/GameViewportScript.cs'), 'utf8')
  .match(/Install = """\r?\n([\s\S]*?)\r?\n    """;/)[1];
const source = fs.readFileSync(path.join(root, 'src-csharp/Jinnangdai.Tests/InjectionLifecycleTests.cs'), 'utf8')
  .split('public class GameViewportScriptTests')[1];
const harness = source.match(/Harness = """\r?\n([\s\S]*?)\r?\n        """;/)[1];
const results = [...source.matchAll(/\[InlineData\("([^"]+)"\)\]/g)].map(([, scenario]) => {
  const result = cp.spawnSync(process.execPath, ['-e', harness], {
    input: JSON.stringify({ script, scenario }), encoding: 'utf8', timeout: 15000,
  });
  console.log(`${result.status === 0 ? 'PASS' : 'FAIL'} ${scenario}`);
  return { scenario, exitCode: result.status, output: result.stdout, error: result.stderr };
});
if (process.argv[2]) {
  const output = path.resolve(process.argv[2]);
  if (fs.existsSync(output)) throw new Error('Fresh evidence filename required');
  fs.mkdirSync(path.dirname(output), { recursive: true });
  fs.writeFileSync(output, JSON.stringify({ at: new Date().toISOString(), kind: 'deterministic VM, not native game', results }, null, 2));
}
if (results.some(result => result.exitCode !== 0)) process.exitCode = 1;
