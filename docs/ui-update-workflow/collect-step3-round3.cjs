// Allowlisted diagnostics only: never collect profiles, payloads, binaries,
// environment variables, complete native logs or crash dumps.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process');
const base='docs/ui-update-workflow',out=base+'/evidence/step3-round3';
fs.mkdirSync(out,{recursive:true});
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const git=(...args)=>cp.execFileSync('git',args,{encoding:'utf8'}).trimEnd();
const shell=s=>cp.execFileSync('powershell',['-NoProfile','-Command',s],{encoding:'utf8',maxBuffer:4*1024*1024}).replace(/^\uFEFF/,'').trim();
const write=(p,v)=>{const f=out+'/'+p;fs.mkdirSync(path.dirname(f),{recursive:true});fs.writeFileSync(f,JSON.stringify(v,null,2)+'\n');};
const copy=(p,target)=>{fs.mkdirSync(path.dirname(out+'/'+target),{recursive:true});fs.copyFileSync(p,out+'/'+target);};
const native=[];
for(const name of fs.readdirSync('artifacts').filter(n=>n.startsWith('ui-step3-r3-')).sort()){
 const p='artifacts/'+name;if(!fs.existsSync(p+'/launch-result.json'))continue;
 const launch=read(p+'/launch-result.json'),report=fs.existsSync(p+'/report/result.txt')?fs.readFileSync(p+'/report/result.txt','utf8'):'';
 const checkpoints=fs.existsSync(p+'/report/checkpoints.txt')?fs.readFileSync(p+'/report/checkpoints.txt','utf8').trim().split(/\r?\n/):[];
 const files=[];
 for(const f of ['launch-result.json','exit-observation.json','report/result.txt','report/checkpoints.txt','report/foreground.json','report/terminal-state.json','report/close-command-awaiting.txt','report/close-command-resumed.txt','report/signed-fixture.json'])
  if(fs.existsSync(p+'/'+f)){copy(p+'/'+f,'native/'+name+'/'+f);files.push({path:'native/'+name+'/'+f,sha256:hash(p+'/'+f)});}
 const log=p+'/local/logs/client.log',text=fs.existsSync(log)?fs.readFileSync(log,'utf8'):'';
 native.push({name,...launch,clientSha256:hash(path.join(path.dirname(launch.binary),'Jinnangdai.Client.dll')),passed:launch.exitCode===0&&report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'),
  reportPresent:!!report,markerPresent:report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'),checkpoints:checkpoints.length,lastCheckpoint:checkpoints.at(-1),files,
  terminal:fs.existsSync(p+'/report/terminal-state.json')?read(p+'/report/terminal-state.json'):null,
  external:fs.existsSync(p+'/exit-observation.json')?read(p+'/exit-observation.json'):null,
  log:{sha256:fs.existsSync(log)?hash(log):null,nullReferenceEntries:(text.match(/System.NullReferenceException:/g)||[]).length,firstChanceEntries:(text.match(/\[ui-first-chance\]/g)||[]).length,
   closeEvents:text.split(/\r?\n/).filter(l=>/\[navigation-close\]|确认关闭窗口|取消关闭窗口/.test(l)),
   scope:'smokeOnly omits real game/CoreApp. First-chance caught entries are not unhandled errors. Full logs retained locally, not committed.'}});
}
write('native-summary.json',native);
copy('artifacts/ui-step3-r3-final-matrix.json','native-matrix.json');
const unitAttempts=[['artifacts/ui-step3-r3-tests/round3.trx','round3.trx'],['artifacts/ui-step3-r3-focused/focused.trx','focused.trx'],['artifacts/ui-step3-r3-tests-repeat/round3-repeat.trx','round3-repeat.trx'],['artifacts/ui-step3-r3-tests-repeat2/round3-repeat2.trx','round3-repeat2.trx']].map(([p,name])=>{
 copy(p,'tests/'+name);const s=fs.readFileSync(p,'utf8');return {path:p,sha256:hash(p),counters:Object.fromEntries([...s.match(/<Counters\b([^>]+)\/>/)[1].matchAll(/(\w+)="([^"]*)"/g)].map(m=>[m[1],+m[2]]))};
});
write('unit-tests.json',{attempts:unitAttempts,scope:'First full run:731 pass/1 broken-pipe IOException in LoginProtocolTests. Same-byte focused1/1 and two no-build full732/732 repeats; no test/source/input fix, initial failure preserved, cause not established. Two Windows signed-data tests explicitly enabled; no installer executed.'});
const packages=['ui-step3-r2-fixture-v4','ui-step3-r3-fixture','ui-step3-r3-standard'];
write('build-fingerprints.json',packages.map(name=>({name,files:['Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll','MRM.dll'].map(file=>({file,sha256:hash('artifacts/'+name+'/'+file)}))})));
write('build-logs.json',packages.slice(1).map(name=>{const p='artifacts/'+name+'-build.log';return {path:p,sha256:hash(p),bytes:fs.statSync(p).size,scope:'Local clean Release Rebuild; diagnostic layout only, not signed/released.'};}));
const dll=fs.readFileSync('artifacts/ui-step3-r3-standard/Jinnangdai.Client.dll').toString('latin1');
write('standard-release-check.json',{package:'artifacts/ui-step3-r3-standard',freshRebuild:true,
 types:Object.fromEntries(['UpdateWindowSmoke','TrustedUpdateWindowSmoke','HeroNativeSmoke','HeroSettingsSmoke','ObserveTerminal'].map(n=>[n,!dll.includes(n)])),
 devHtmlAbsent:!fs.readdirSync('src-ui/dist').some(f=>/fixture/.test(f)),
 productSourceDiff:git('diff','359c283','--','src-csharp',':(exclude)src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs','src-ui','Directory.Build.props','version.props'),
 scope:'Only modified C# file is wholly DEBUG || UPDATE_WINDOW_SMOKE guarded. No production lifecycle, source, trust or install changes; byte-name scan is not exhaustive IL certification.'});
const inputs=['src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs','src-csharp/Jinnangdai.Shell/Views/MainWindow.xaml.cs','src-csharp/Jinnangdai.Shell/Helpers/ClientUpdateWindows.cs','src-csharp/Jinnangdai.Shell/Views/ClientUpdateWindow.cs','src-csharp/Jinnangdai.Core/Services/ClientUpdateSession.cs','src-csharp/Jinnangdai.Common/Installation/UpdatePackageTrust.cs','src-csharp/Jinnangdai.Shell/Updater/OverwriteUpdater.cs','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','docs/ui-update-workflow/Run-Step3Round3Native.ps1','docs/ui-update-workflow/collect-step3-round3.cjs','docs/ui-update-workflow/verify-step3-round3.cjs'];
write('test-inputs.json',{parentCommit:git('rev-parse','HEAD'),productCommit:'359c283f9289228068baeb260bd0b95211f5feaa',files:inputs.map(p=>({path:p,sha256:hash(p)}))});
const historical=['STEP3-ROUND2.md','STEP4-ROUND2.md','step4-round2-acceptance.csv','step4-round2-scenes.csv','step4-round2-profile-gaps.csv','evidence/step4-round2/native-summary.json','evidence/step4-round2/performance.json','evidence/step4-round2/performance/identity.json','evidence/step4-round2/native/ui-step3-step4-r2-main/launch-result.json','evidence/step4-round2/native/ui-step3-step4-r2-main-direct-repeat/launch-result.json','evidence/step3-round2/native-summary.json'];
write('inherited-evidence.json',{files:historical.map(p=>({path:base+'/'+p,sha256:hash(base+'/'+p)})),
 performanceRemeasuredThisRound:false,reactRerunThisRound:false,reason:'No production code or UI changed; old measured package remains byte-pinned. Diagnostic tests are not performance data.',
 limitations:['47.38GiB comparison machine, not 16GB','100/125/200%DPI and multi-monitor unverified; current150%','Native per-control20-sample visible-frame timing unverified','50 native lifecycles plus60s recovery unverified','Update visible/hidden/download phase resource cost unverified','True game idle unverified; prior300s run synthetic','All dynamic business instances/keyboard/system reduced motion unverified','Product-signed nonproduction install/UAC/locking/migration/rollback/restart unverified','WindowsAppSDK1.7.260224002 support-line risk remains for independent review'],
 references:['evidence/official-references.json','evidence/step3/official-references.json','evidence/step3-round2/official-references.json','evidence/step2-round2/official-fix.json'],
 officialLookup:'Online Microsoft search/open returned no text this round. No claim of freshly verified live documentation; implementation diagnosis is based on repository event order and observed native control.',
 licenses:'Unchanged HeroUI3.2.8 and user-authorized Pro1.0.1; no new component, purchase, license or platform upgrade.'});
function csvRead(p){const s=fs.readFileSync(p,'utf8').replace(/^\uFEFF/,'');let rows=[],row=[],v='',q=false;for(let i=0;i<s.length;i++){const c=s[i];if(c==='"'){if(q&&s[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}if(v||row.length){row.push(v);rows.push(row);}const h=rows.shift();return rows.map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]||''])));}
function csvWrite(p,rows){const h=Object.keys(rows[0]);fs.writeFileSync(base+'/'+p,'\uFEFF'+[h,...rows.map(r=>h.map(k=>r[k]))].map(r=>r.map(v=>'"'+String(v??'').replaceAll('"','""')+'"').join(',')).join('\r\n')+'\r\n');}
const controls=csvRead(base+'/step4-round2-acceptance.csv').map(r=>({...r,historical_status:r.status}));
const close=controls.find(r=>r.id==='W13');
Object.assign(close,{status:'部分已验证；整项未通过',instance:'same Release diagnostic package; 3 direct + 3 launcher ordinary close; 2 explicit exits',
 operation:'真实顶部/设置入口、并发普通关闭等待、取消、最终确认关闭；最后Closed同步断言＋进程外观测',
 actual:'三对同包直启/启动器完整终态和exit0；显式退出双主窗/待决关闭亦同；旧续体对照缺报告但真实终态正确，保留失败',
 evidence:close.evidence+'; evidence/step3-round3/native-summary.json; step3-round3-scenes.csv',
 remaining:'仅限本机150%DPI、smokeOnly和内存后端；全业务/键盘/50生命周期/16GB/真实安装未验；历史两次取证失败保留'});
csvWrite('step3-round3-acceptance.csv',controls);
const scenes=native.map(n=>({id:'R3-'+n.name.replace('ui-step3-r3-',''),control:'独立更新窗口/退出',instance:n.name,
 operation:n.arguments||(n.name.includes('before')?'old runner: -SettingsEntry -MainEntry':'see native matrix'),
 expected:n.name.includes('legacy')?'旧续体仍缺报告应拒绝；事件和进程外终态单独记录，不提前PASS':'最终marker＋exit0；新版主窗关闭另须真实Closed＋进程外终态',
 actual:n.terminal?`phase=${n.terminal.phase}; workCompleted=${n.terminal.workCompleted}; active=${n.terminal.activeDownloads}; retired=${n.terminal.retiredDownloads}/${n.terminal.downloads}; updateHwndExists=${n.terminal.updateHwndExists}; continuation=${n.external?.postCdpContinuationResumed}; marker=${n.markerPresent}; exit=${n.exitCode}`:`marker=${n.markerPresent}; exit=${n.exitCode}; original reporter lacks detailed Closed observation`,
 status:n.passed?'通过（限本场断言）':'失败（旧续体对照缺报告，保留）',evidence:'evidence/step3-round3/native/'+n.name+'/launch-result.json; evidence/step3-round3/native-summary.json',
 remaining:n.name.includes('signed')?'微软签名字节惰性数据，不是产品包或安装；Installs=0':'内存后端/smokeOnly，无真实账号、生产网络或安装；非全场景通过'}));
for(const [id,name] of [['old-direct1','ui-step3-step4-r2-main'],['old-direct2','ui-step3-step4-r2-main-direct-repeat']])scenes.push({id:'R3-'+id,control:'历史普通关闭取证失败',instance:name,operation:'上一轮同字节直启-SettingsEntry -MainEntry',expected:'最终终态报告＋exit0',actual:'exit0但无最终报告；不能将缺报告推断为崩溃',status:'历史失败（不覆盖）',evidence:'evidence/step4-round2/native/'+name+'/launch-result.json; evidence/step4-round2/native-summary.json',remaining:'保留原失败；本轮新证据不倒填历史终态'});
csvWrite('step3-round3-scenes.csv',scenes);
const snapshot=read(base+'/evidence/source-snapshot.json');
const mismatches=snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toUpperCase()).map(f=>f.path);
const status=git('-C',snapshot.root,'-c','core.quotepath=false','status','--short','--untracked-files=all').split(/\r?\n/);
const remaining=JSON.parse(shell('$taskRows=@(Get-CimInstance Win32_Process -Filter "Name=\'Jinnangdai.Client.exe\' OR Name=\'Jinnangdai.exe\'" | Where-Object {$_.ExecutablePath -like "*kettu-edesktopjinnangmia-5f3f066b*"} | Select-Object ProcessId,ExecutablePath);ConvertTo-Json -InputObject $taskRows -Depth 3'));
write('source-safety.json',{capturedAt:new Date().toISOString(),sourceRoot:snapshot.root,checkedSourceFiles:snapshot.sourceFiles.length,mismatches,sourceStatusEntries:status.length,sourceStatusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snapshot.status].sort()),remainingDiagnosticProcesses:remaining});
const psFiles=['Run-UpdateWindowNative.ps1','Run-Step3Round3Native.ps1','Build-Step3Diagnostic.ps1'];
write('powershell-syntax.json',JSON.parse(shell('$taskRows=@(foreach($taskFile in '+"@('"+psFiles.map(f=>base+'/'+f).join("','")+"')"+'){ $taskTokens=$null;$taskErrors=$null;[System.Management.Automation.Language.Parser]::ParseFile((Join-Path (Get-Location) $taskFile),[ref]$taskTokens,[ref]$taskErrors)|Out-Null;[pscustomobject]@{path=$taskFile;errors=@($taskErrors|ForEach-Object {$_.Message})}});ConvertTo-Json -InputObject $taskRows -Depth 5')));
write('counts.json',{nativeRuns:native.length,nativePassed:native.filter(n=>n.passed).length,nativeFailed:native.filter(n=>!n.passed).length,finalNativeRuns:9,logicalControls:controls.length,controlStatuses:Object.fromEntries([...new Set(controls.map(r=>r.status))].map(s=>[s,controls.filter(r=>r.status===s).length])),scenes:scenes.length,fullyAcceptedControls:0});
console.log(JSON.stringify(read(out+'/counts.json')));
