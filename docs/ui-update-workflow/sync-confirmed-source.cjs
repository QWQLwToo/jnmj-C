// One-time, reviewable import of the user-approved working copy. Never writes to source.
const fs = require('node:fs');
const path = require('node:path');
const cp = require('node:child_process');
const crypto = require('node:crypto');
const source = 'E:/Desktop/jinnangmiaoji/jinnangmiaoji_dev';
const target = process.cwd();
const expected = 'E:/Desktop/jinnangmiaoji/jinnangmiaoji_dev-worktrees/kettu-edesktopjinnangmia-5f3f066b';
if (path.resolve(target).toLowerCase() !== path.resolve(expected).toLowerCase()) throw Error('Unexpected destination');
function git(...args) { return cp.execFileSync('git', ['-C', source, '-c', 'core.quotepath=false', ...args], {encoding:'utf8'}); }
const snapshot = JSON.parse(fs.readFileSync('docs/ui-update-workflow/evidence/source-snapshot.json','utf8').replace(/^\uFEFF/,''));
const hash = p => crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex');
const mismatches = snapshot.sourceFiles.filter(f => !fs.existsSync(path.join(source,f.path)) || hash(path.join(source,f.path)) !== f.sha256.toLowerCase());
if (mismatches.length) throw Error('Source changed since confirmation: '+mismatches.map(f=>f.path).join(', '));
const backup = path.join(target,'artifacts','ui-step2-import-backup');
if(fs.existsSync(backup)) throw Error('Backup already exists');
fs.mkdirSync(backup,{recursive:true});
const files = [...new Set(git('ls-files','--cached','--others','--exclude-standard','-z').split('\0').filter(Boolean))];
const skipped = [], records = [];
for(const rel of files) {
  if (/^(src-csharp\/Jinnangdai.Resources\/Payload\/|.*\/TestResults\/|winui-docs\/screenshots\/)/.test(rel)) { skipped.push(rel); continue; }
  if (/(^|\/)(node_modules|\.git|bin|obj)(\/|$)|\.(pfx|p12|key)$/i.test(rel)) throw Error('Unexpected sensitive/generated path: '+rel);
  const from=path.resolve(source,rel), to=path.resolve(target,rel);
  if (!to.startsWith(path.resolve(target)+path.sep)) throw Error('Invalid target');
  const exists = fs.existsSync(from), old = fs.existsSync(to);
  if (exists && fs.statSync(from).isDirectory()) throw Error('Unexpected directory');
  const before = old ? hash(to) : null, after = exists ? hash(from) : null;
  if(before===after) continue;
  if(old) { const saved=path.join(backup,rel); fs.mkdirSync(path.dirname(saved),{recursive:true}); fs.copyFileSync(to,saved); }
  if(exists) { fs.mkdirSync(path.dirname(to),{recursive:true}); fs.copyFileSync(from,to); }
  else if(old) fs.unlinkSync(to); // Exact previously tracked file removed by the user.
  records.push({path:rel,before,after,action:exists?'copy':'remove retired tracked file'});
}
const report={capturedAt:new Date().toISOString(),source,target,sourceHead:git('rev-parse','HEAD').trim(),records,skipped,backup,sourceFingerprint:snapshot.sourceFingerprint};
fs.writeFileSync('docs/ui-update-workflow/evidence/step2-source-import.json',JSON.stringify(report,null,2)+'\n');
console.log(JSON.stringify({changed:records.length,skipped:skipped.length,backup,sourceHashMismatches:mismatches.length}));
