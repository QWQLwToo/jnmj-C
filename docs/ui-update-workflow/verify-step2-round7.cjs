const fs=require('node:fs'),path=require('node:path'),cp=require('node:child_process'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const base='docs/ui-update-workflow',out=`${base}/evidence/step2-round7`;
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const ps=s=>cp.execFileSync('powershell',['-NoProfile','-Command',s],{encoding:'utf8'}).trim();
cp.execFileSync('node',[`${base}/collect-step2-round7.cjs`,'--verify'],{stdio:['ignore','pipe','inherit']});
const perf=read(`${out}/performance.json`),envs=['before','control','after'].map(l=>read(`${out}/performance/${l}/environment.json`));
for(const key of ['physicalBytes','logicalProcessors','runtimeDirectory','rounds','seconds','tabs','scripts','gpu'])for(const e of envs)assert.equal(e[key],envs[0][key],key);
assert.equal(envs[0].rounds,1);assert.equal(envs[0].seconds,30);assert.equal(envs[0].tabs,1);assert.equal(envs[0].scripts,'none');assert.equal(envs[0].gpu,true);
const baseline=read(`${base}/evidence/step2/build-fingerprints.json`).beforeRelease;
for(const f of envs[0].packageHashes)assert.equal(f.Hash.toUpperCase(),baseline[f.File].toUpperCase(),f.File);
const control=read(`${out}/build/control-identity.json`),candidate=read(`${out}/build/standard-identity.json`);
assert.equal(envs[1].packageHashes.find(f=>f.File==='Jinnangdai.Client.dll').Hash,control.clientSha256);
assert.equal(envs[2].packageHashes.find(f=>f.File==='Jinnangdai.Client.dll').Hash,candidate.clientSha256);
for(const e of [envs[1],envs[2]])assert.equal(e.packageHashes.find(f=>f.File==='Jinnangdai.exe').Hash,control.launcherSha256);
assert.equal(candidate.windowFixture,false);
const bytes=fs.readFileSync('artifacts/ui-step3-step2-r7-standard/Jinnangdai.Client.dll');
for(const type of ['SupplementalAcceptanceSmoke','SystemMenuSmoke','TrustedUpdateWindowSmoke','UpdateWindowSmoke'])assert(!bytes.includes(Buffer.from(type)),type);
const browser=read(`${out}/browser-check.json`);assert.equal(browser.status,200);assert.deepEqual(browser.layout.viewport,{width:1120,height:760});
assert.equal(browser.layout.documentWidth,1120);assert.equal(browser.layout.sidebarWidth,240);assert.equal(browser.layout.sidebarAppLogos,0);assert.equal(browser.layout.titlebarLogos,1);assert.equal(browser.layout.categoryIcons,9);assert(!browser.console.messages.some(m=>m.level==='error'));
const csv=fs.readFileSync(`${base}/step2-round7-acceptance.csv`,'utf8').trim().split(/\r?\n/).slice(1);
assert.equal(csv.length,26);assert.equal(new Set(csv.map(l=>l.split(',')[0])).size,26);
for(const row of csv)assert(fs.existsSync(path.resolve(base,row.split(',').at(-1))),row);
const scripts=['Run-Step2Round7.ps1','Run-SupplementalNative.ps1','Build-Step3Diagnostic.ps1','Build-SupplementalDebug.ps1','Measure-Baseline.ps1'];
for(const script of scripts)assert.equal(ps('$taskTokens=$null;$taskErrors=$null;[void][Management.Automation.Language.Parser]::ParseFile("'+path.resolve(base,script).replace(/\\/g,'/')+'",[ref]$taskTokens,[ref]$taskErrors);$taskErrors.Count'),'0',script);
const snap=read(`${base}/evidence/source-snapshot.json`);
for(const f of snap.sourceFiles)assert.equal(hash(path.join(snap.root,f.path)),f.sha256.toUpperCase(),f.path);
const status=cp.execFileSync('git',['-c','core.quotePath=false','-C',snap.root,'status','--porcelain=v1','-uall'],{encoding:'utf8'}).trimEnd().split(/\r?\n/).filter(Boolean);
assert.deepEqual([...status].sort(),[...snap.status].sort());
const command='$taskRoot='+JSON.stringify(path.resolve('.'))+';@(Get-CimInstance Win32_Process -Filter "Name=\'Jinnangdai.Client.exe\' OR Name=\'Jinnangdai.exe\'" | Where-Object {$_.ExecutablePath -like ($taskRoot+\'*\')}).Count';assert.equal(ps(command),'0');
const checks={verified:true,at:new Date().toISOString(),comparisonInputsMatched:true,baselineFingerprintMatched:true,standardDiagnosticTypesAbsent:true,
  performance:perf,acceptanceRows:26,uniqueIds:26,browserLayoutChecked:true,powershellScriptsParsed:scripts.length,sourceFilesChecked:snap.sourceFiles.length,originalStatusEntries:status.length,
  originalDirectoryUnchanged:true,remainingTaskClients:0,allFourGoalsComplete:false,releaseApproved:false};
if(!process.argv.includes('--verify')){
  assert(!fs.existsSync(`${out}/checks.json`));assert(!fs.existsSync(`${out}/index.json`));
  fs.writeFileSync(`${out}/checks.json`,JSON.stringify(checks,null,2)+'\n');
  const walk=dir=>fs.readdirSync(dir,{withFileTypes:true}).flatMap(e=>e.isDirectory()?walk(`${dir}/${e.name}`):[`${dir}/${e.name}`]);
  const files=[...walk(out),`${base}/STEP2-ROUND7.md`,`${base}/step2-round7-acceptance.csv`,`${base}/README.md`,`${base}/verify-step2-round7.cjs`];
  fs.writeFileSync(`${out}/index.json`,JSON.stringify(files.map(p=>({path:p,sha256:hash(p)})),null,2)+'\n');
}
for(const f of read(`${out}/index.json`))assert.equal(hash(f.path),f.sha256,f.path);
console.log(JSON.stringify({...checks,indexHashes:read(`${out}/index.json`).length,performance:'see performance.json'},null,2));
