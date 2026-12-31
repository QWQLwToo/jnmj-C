// Evidence allowlist: never collect profiles, secrets, payloads, binaries,
// environment values, complete native logs, installer data or crash dumps.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process');
const base='docs/ui-update-workflow',out=base+'/evidence/step4-round3';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const git=(...a)=>cp.execFileSync('git',a,{encoding:'utf8'}).trimEnd();
const shell=s=>cp.execFileSync('powershell',['-NoProfile','-Command',s],{encoding:'utf8',maxBuffer:4*1024*1024}).replace(/^\uFEFF/,'').trim();
const write=(p,v)=>{fs.mkdirSync(path.dirname(out+'/'+p),{recursive:true});fs.writeFileSync(out+'/'+p,JSON.stringify(v,null,2)+'\n');};
const copied=[];
const copy=(p,to)=>{fs.mkdirSync(path.dirname(out+'/'+to),{recursive:true});fs.copyFileSync(p,out+'/'+to);copied.push({source:p,target:to,sha256:hash(p)});};
const median=a=>{a=[...a].sort((a,b)=>a-b);return a.length?a.length%2?a[a.length>>1]:(a[a.length/2-1]+a[a.length/2])/2:null;};
const percentile=(a,q)=>[...a].sort((a,b)=>a-b)[Math.max(0,Math.ceil(a.length*q)-1)]??null;
function csvRead(p){const s=fs.readFileSync(base+'/'+p,'utf8').replace(/^\uFEFF/,'');let rows=[],row=[],v='',q=false;for(let i=0;i<s.length;i++){const c=s[i];if(c==='"'){if(q&&s[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}if(v||row.length){row.push(v);rows.push(row);}const h=rows.shift();return rows.map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]||''])));}
function csvWrite(p,rows){const h=Object.keys(rows[0]);fs.writeFileSync(base+'/'+p,'\uFEFF'+[h,...rows.map(r=>h.map(k=>r[k]))].map(r=>r.map(v=>'"'+String(v??'').replaceAll('"','""')+'"').join(',')).join('\r\n')+'\r\n');}
const native=[];
for(const name of fs.readdirSync('artifacts').filter(n=>/^ui-step[23]-step4-r3-/.test(n)).sort()){
 const p='artifacts/'+name;if(!fs.statSync(p).isDirectory()||!fs.existsSync(p+'/launch-result.json'))continue;
 const launch=read(p+'/launch-result.json'),report=fs.existsSync(p+'/report/result.txt')?fs.readFileSync(p+'/report/result.txt','utf8'):'';
 const checkpoints=fs.existsSync(p+'/report/checkpoints.txt')?fs.readFileSync(p+'/report/checkpoints.txt','utf8').trim().split(/\r?\n/):[];
 const files=[];
 for(const f of ['launch-result.json','exit-observation.json','report/result.txt','report/checkpoints.txt','report/foreground.json','report/terminal-state.json','report/close-command-awaiting.txt','report/close-command-resumed.txt','report/signed-fixture.json','report/coverage-inventory.json'])
  if(fs.existsSync(p+'/'+f)){copy(p+'/'+f,'native/'+name+'/'+f);files.push({path:'native/'+name+'/'+f,sha256:hash(p+'/'+f)});}
 const log=p+'/local/logs/client.log',text=fs.existsSync(log)?fs.readFileSync(log,'utf8'):'';
 const markerPresent=report.split(/\r?\n/).some(l=>/^(HERO_SETTINGS_PASSED|UPDATE_WINDOW_PASSED)$/.test(l));
 native.push({name,...launch,clientSha256:hash(path.join(path.dirname(launch.binary),'Jinnangdai.Client.dll')),markerPresent,passed:launch.exitCode===0&&markerPresent,reportPresent:!!report,checkpoints:checkpoints.length,lastCheckpoint:checkpoints.at(-1),files,
  terminal:fs.existsSync(p+'/report/terminal-state.json')?read(p+'/report/terminal-state.json'):null,
  external:fs.existsSync(p+'/exit-observation.json')?read(p+'/exit-observation.json'):null,
  log:{sha256:fs.existsSync(log)?hash(log):null,nullReferenceEntries:(text.match(/System.NullReferenceException:/g)||[]).length,firstChanceEntries:(text.match(/\[ui-first-chance\]/g)||[]).length,
   firstChanceTypes:[...new Set([...text.matchAll(/\[ui-first-chance\][^\r\n]*?\[Info\] ([\w.]+):/g)].map(m=>m[1]))],
   missingIsolatedSettings:text.includes("Could not find file '")&&text.includes(name+"\\settings.json'"),
   dpi:[...new Set([...text.matchAll(/dpi=(\d+\.\d+)/g)].map(m=>m[1]))],
   closeEvents:text.split(/\r?\n/).filter(l=>/\[navigation-close\]|确认关闭窗口|取消关闭窗口/.test(l)),
   scope:'smokeOnly omits game/CoreApp; caught first-chance is not an unhandled exception; complete logs remain local.'}});
}
write('native-summary.json',native);copy('artifacts/ui-step3-step4-r3-matrix.json','native-matrix.json');
for(const [name,file] of [['ui-step2-step4-r3-direct','dock-tooltip.png'],['ui-step2-step4-r3-launcher','settings-general.png'],['ui-step3-step4-r3-signed','ready.png']])copy('artifacts/'+name+'/report/'+file,'screenshots/'+name+'-'+file);
const browserInputs=[['artifacts/ui-step2-browser-after-step4-r3/results.json','top-settings.json'],['artifacts/ui-step3-browser-step4-r3/result.json','update.json']];
const browser=browserInputs.map(([p,to])=>{copy(p,'browser/'+to);return read(p);});
const trx='artifacts/ui-step4-r3-tests/step4-r3.trx',xml=fs.readFileSync(trx,'utf8');
const counters=Object.fromEntries([...xml.match(/<Counters\b([^>]+)\/>/)[1].matchAll(/(\w+)="([^"]*)"/g)].map(m=>[m[1],+m[2]]));
copy(trx,'tests/step4-r3.trx');write('unit-tests.json',{path:trx,sha256:hash(trx),counters,explicitTrustedInputs:true,scope:'Same retained test assembly, --no-build; opt-in Windows signed-data integrations enabled. Historical731/1 run and broken-pipe cause unresolved; do not erase it with this run.'});
const perf='artifacts/ui-step4-round3-performance';
for(const f of ['identity.json','attempts.json'])copy(perf+'/'+f,'performance/'+f);
function measure(label){const p=perf+'/'+label,environment=read(p+'/environment.json');copy(p+'/environment.json','performance/'+label+'/environment.json');const rounds=[];
 for(let n=1;n<=environment.rounds;n++){
  const r=p+'/run-'+n,run=read(r+'/run.json'),samples=read(r+'/samples.json');for(const f of ['run.json','samples.json'])copy(r+'/'+f,'performance/'+label+'/run-'+n+'/'+f);
  const last=samples.at(-1).elapsedMs,steady=samples.filter(s=>s.elapsedMs>=10000&&s.elapsedMs<=last-2000),interval=steady.reduce((a,s)=>a+s.intervalMs,0),cpu=steady.reduce((a,s)=>a+s.cpuDeltaMs,0),roles={};
  for(const s of steady)for(const m of s.members||[]){const role=roles[m.role]??={cpuDeltaMs:0};role.cpuDeltaMs+=m.cpuDeltaMs||0;}
  for(const role of Object.values(roles))role.cpuOneCorePercent=100*role.cpuDeltaMs/interval;
  const probe=steady.filter(s=>typeof s.wmNullMs==='number');
  rounds.push({round:n,exitCode:run.exitCode,passed:run.result?.passed===true,startupMs:run.result?.startupMs,sampleCount:samples.length,steadySamples:steady.length,
   privateMiBMedian:median(steady.map(s=>s.privateBytes/1048576)),workingSetMiBMedian:median(steady.map(s=>s.workingSetBytes/1048576)),privateMiBPeak:Math.max(...samples.map(s=>s.privateBytes/1048576)),processCountMedian:median(steady.map(s=>s.processCount)),
   cpuDeltaMs:cpu,cpuIntervalMs:interval,cpuOneCorePercent:100*cpu/interval,roles,wmNullP50:median(probe.map(s=>s.wmNullMs)),wmNullP95:percentile(probe.map(s=>s.wmNullMs),.95),unresponsive:probe.filter(s=>!s.responsive).length});
 }
 return {environment,rounds,comparable:rounds.every(r=>r.passed&&r.exitCode===0&&r.steadySamples>5),acrossRoundMedians:Object.fromEntries(['startupMs','privateMiBMedian','workingSetMiBMedian','processCountMedian','cpuOneCorePercent'].map(k=>[k,median(rounds.map(r=>r[k]))]))};
}
const measurements=Object.fromEntries(['before','after','before-idle','after-idle'].map(label=>[label,measure(label)]));
function compare(a,b){if(!a.comparable||!b.comparable)return {comparable:false};const before=a.acrossRoundMedians,after=b.acrossRoundMedians,privateDeltaMiB=after.privateMiBMedian-before.privateMiBMedian,cpuDeltaPercentagePoints=after.cpuOneCorePercent-before.cpuOneCorePercent;return {comparable:true,before,after,privateDeltaMiB,privateDeltaPercent:100*(after.privateMiBMedian/before.privateMiBMedian-1),privateBudgetMiB:Math.max(30,before.privateMiBMedian*.05),memoryPass:privateDeltaMiB<=Math.max(30,before.privateMiBMedian*.05),cpuDeltaPercentagePoints,cpuPass:cpuDeltaPercentagePoints<=.5};}
write('performance.json',{measurements,shortComparison:compare(measurements.before,measurements.after),idleComparison:compare(measurements['before-idle'],measurements['after-idle']),
 historicalFailuresRetained:['../step4/performance.json','../step2-round2/performance.json','../step4-round2/performance.json'],componentLatency:browser[0].results.find(r=>r.name==='switch-visible-frame-latency-20-samples')?.data,
 classification:'Fresh fixed8 runs: imported bf493f3 baseline vs round3 standard Release. 47.38GiB NOT16GB; synthetic heartbeat not true/game idle. WM_NULL and component two-rAF are not native input-to-presentation timing.',
 limitations:['No native per-control20-sample paired input-to-visible/GPU timing.','No top/settings50 native open/close plus60s recovery.','No updater phase-specific resource-cost comparison.','No true game idle.']});
const packages=['ui-step2-step4-r2-debug','ui-step3-r3-fixture','ui-step3-r3-standard'];
write('build-fingerprints.json',packages.map(name=>({name,files:['Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll','MRM.dll'].map(file=>({file,sha256:hash('artifacts/'+name+'/'+file)}))})));
const inputs=['src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/HeroSettingsSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/HeroNativeSmoke.cs','src-csharp/Jinnangdai.Shell/Views/MainWindow.xaml.cs','src-csharp/Jinnangdai.Core/Services/ClientUpdateSession.cs','src-csharp/Jinnangdai.Common/Installation/UpdatePackageTrust.cs','src-ui/package.json','src-ui/dev/fixture.ts','src-ui/dev/update-fixture.ts','docs/ui-update-workflow/Measure-Baseline.ps1','docs/ui-update-workflow/Run-Step4Round3Performance.ps1','docs/ui-update-workflow/Run-Step3Round3Native.ps1','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','docs/ui-update-workflow/Run-NativeInteractions.ps1','docs/ui-update-workflow/test-interactions.cjs','docs/ui-update-workflow/test-update-window.cjs','docs/ui-update-workflow/collect-step4-round3.cjs','docs/ui-update-workflow/verify-step4-round3.cjs'];
write('test-inputs.json',{head:git('rev-parse','HEAD'),productionSourceCommit:'359c283f9289228068baeb260bd0b95211f5feaa',freshBuildThisStep:false,packages:'Byte-pinned round3 Release handoff; retained round2 Debug for unchanged production top/settings; no rebuild claim.',files:inputs.map(p=>({path:p,sha256:hash(p)})),testAssembly:{path:'src-csharp/Jinnangdai.Tests/bin/x64/Release/net8.0-windows10.0.19041.0/Jinnangdai.Tests.dll',sha256:hash('src-csharp/Jinnangdai.Tests/bin/x64/Release/net8.0-windows10.0.19041.0/Jinnangdai.Tests.dll')}});
const dll=fs.readFileSync('artifacts/ui-step3-r3-standard/Jinnangdai.Client.dll').toString('latin1');
write('standard-release-check.json',{package:'artifacts/ui-step3-r3-standard',freshBuildThisStep:false,types:Object.fromEntries(['UpdateWindowSmoke','TrustedUpdateWindowSmoke','HeroNativeSmoke','HeroSettingsSmoke','ObserveTerminal'].map(n=>[n,!dll.includes(n)])),devHtmlAbsent:!fs.readdirSync('src-ui/dist').some(n=>/fixture/.test(n)),productionDiff:git('diff','359c283','--','src-csharp',':(exclude)src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs','src-ui','Directory.Build.props','version.props'),scope:'Name scan and source comparison, not exhaustive IL/security certification. Newest standard handoff retained, not old r2 package or signed installer.'});
const historical=['STEP4-ROUND2.md','STEP3-ROUND3.md','step4-round2-acceptance.csv','step4-round2-scenes.csv','step4-round2-profile-gaps.csv','step3-round3-acceptance.csv','step3-round3-scenes.csv','evidence/step4-round2/native-summary.json','evidence/step4-round2/performance.json','evidence/step3-round3/unit-tests.json','evidence/step3-round3/native-summary.json','evidence/step3-round3/build-fingerprints.json'];
write('inherited-evidence.json',{files:historical.map(p=>({path:base+'/'+p,sha256:hash(base+'/'+p)})),noNewOfficialWebRetrieval:true,officialReferences:'evidence/step3-round2/official-references.json',license:'Existing user-authorized Pro1.0.1 retained; HeroUI3.2.8; no purchase, upgrade or new Pro template.',historicalFailures:'round2 direct2 missing terminal reports, round3 implementation legacy control missing marker and731/1 broken-pipe test, historical0xc0000374 and CPU overage all retained.'});
const scenes=csvRead('step4-round2-scenes.csv').map(r=>({...r,id:'H2-'+r.id,instance:'历史第2轮：'+r.instance,status:'历史：'+r.status}));
for(const n of native)scenes.push({id:'R3-'+n.name,control:n.name.startsWith('ui-step2')?'顶部/设置':'独立更新窗',instance:n.name,
 operation:n.arguments||'--hero-settings-smoke --diagnostic-startup；原长路径'+(n.useLauncher?'启动器':'直启'),expected:'最终marker＋exit0；主窗关闭另须真实Closed与进程外终态',
 actual:n.terminal?`stopped=${n.terminal.phase}; work=${n.terminal.workCompleted}; active=${n.terminal.activeDownloads}; retired=${n.terminal.retiredDownloads}/${n.terminal.downloads}; hwndExists=${n.terminal.updateHwndExists}; marker=${n.markerPresent}; exit=${n.exitCode}`:`marker=${n.markerPresent}; exit=${n.exitCode}; last=${n.lastCheckpoint}`,
 status:n.passed?'通过（仅本场断言）':'失败',evidence:'evidence/step4-round3/native/'+n.name+'/launch-result.json; evidence/step4-round3/native-summary.json',remaining:'真实HWND；混合OS/CDP/DOM/所有者输入，后台为受控替身或惰性数据；非真实业务/全键盘/DPI/安装验收'});
const top='evidence/step4-round3/native/ui-step2-step4-r3-direct/report/result.txt',up='evidence/step4-round3/native/ui-step3-step4-r3-direct1/report/result.txt';
for(const old of csvRead('step4-round2-scenes.csv').filter(r=>/^(UI-|UP-)/.test(r.id)&&r.id!=='UP-explicit-exit')){
 let actual=old.actual,expected=old.expected,evidence=old.id==='UP-signed'?'evidence/step4-round3/native/ui-step3-step4-r3-signed/report/signed-fixture.json':old.id.startsWith('UI-')?top:up;
 if(old.id==='UP-lastclose'){actual='六场普通关闭三对入口＋两场显式退出：真实Closed stopped/work完成/active0/retired4of4/更新HWND销毁，外部退出0';evidence='evidence/step4-round3/native-summary.json';}
 else if(old.id==='UP-signed')actual=JSON.stringify(read(out+'/native/ui-step3-step4-r3-signed/report/signed-fixture.json'));
 scenes.push({...old,id:'R3-'+old.id,instance:old.id.startsWith('UI-')?'同字节保留Debug重新运行；150%DPI':'第3轮Release受控原生包重新运行',actual,expected,evidence,status:'通过（仅所列断言）',remaining:old.remaining.replace('同包直启2场缺最终报告；不能据单场启动器通过关闭缺陷','历史缺报告不抹除；本轮补齐同包双入口终态，非真实业务组合')});
}
for(const [i,b] of browser.entries())for(const r of b.results)scenes.push({id:'R3-B-'+r.name,control:r.name,instance:'生产React＋明确内存宿主',operation:r.name,expected:'显式断言且0pageerror',actual:JSON.stringify(r.data||{status:r.status}),status:r.status==='passed'?'通过（组件替身）':'失败',evidence:'evidence/step4-round3/browser/'+browserInputs[i][1],remaining:'非原生输入/系统DPI/真实业务/安装；点击＋2rAF不是GPU显示时延'});
scenes.push({id:'R3-unit',control:'732单元/信任集成',instance:'保留Release测试字节',operation:'--no-build全套；显式开启两签名字节测试',expected:'0失败/跳过，保留历史失败',actual:JSON.stringify(counters),status:counters.failed===0&&counters.notExecuted===0?'通过（本轮）':'失败',evidence:'evidence/step4-round3/unit-tests.json; evidence/step3-round3/unit-tests.json',remaining:'历史管道关闭异常根因未明；测试通过不是产品安装认证'});
for(const r of csvRead('step4-round2-scenes.csv').filter(r=>r.id.startsWith('GAP-')))scenes.push({...r,id:'R3-'+r.id,instance:'当前仍未验证',status:'未验证',evidence:'STEP4-ROUND3.md'});
csvWrite('step4-round3-scenes.csv',scenes);
const controls=csvRead('step3-round3-acceptance.csv').map(r=>({...r,evidence:r.evidence+'; step4-round3-scenes.csv',remaining:r.remaining}));
const w13=controls.find(r=>r.id==='W13');Object.assign(w13,{actual:'本轮三对普通关闭＋两场显式退出，真实Closed与外部退出证据齐备，exit0；历史缺报告仍留存',evidence:w13.evidence+'; evidence/step4-round3/native-summary.json'});
csvWrite('step4-round3-acceptance.csv',controls);
csvWrite('step4-round3-profile-gaps.csv',csvRead('step4-round2-profile-gaps.csv').map(r=>({...r,status:'未完整验证',reason:r.control_id==='W13'?'本轮同包普通关闭/显式退出终态限定通过；历史失败保留，仍不覆盖所有输入/缩放/业务/性能组合':r.profile==='R08'?'当前标准包新8场资源比较；逐控件原生反馈时延、更新阶段成本和50轮回稳仍缺':r.reason,evidence:'step4-round3-acceptance.csv; step4-round3-scenes.csv'})));
const snapshot=read(base+'/evidence/source-snapshot.json'),mismatches=snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toUpperCase()).map(f=>f.path);
const status=git('-C',snapshot.root,'-c','core.quotepath=false','status','--short','--untracked-files=all').split(/\r?\n/);
const processes=JSON.parse(shell('$taskRows=@(Get-CimInstance Win32_Process -Filter "Name=\'Jinnangdai.Client.exe\' OR Name=\'Jinnangdai.exe\'" | Where-Object {$_.ExecutablePath -like "*kettu-edesktopjinnangmia-5f3f066b*"} | Select-Object ProcessId,ExecutablePath);ConvertTo-Json -InputObject $taskRows -Depth 3'));
write('source-safety.json',{capturedAt:new Date().toISOString(),sourceRoot:snapshot.root,checkedSourceFiles:snapshot.sourceFiles.length,mismatches,sourceStatusEntries:status.length,sourceStatusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snapshot.status].sort()),productDiffThisStep:git('diff','1ee2835','--','src-ui','src-csharp','Directory.Build.props','version.props'),remainingDiagnosticProcesses:processes});
write('powershell-syntax.json',JSON.parse(shell("$taskTokens=$null;$taskErrors=$null;[void][Management.Automation.Language.Parser]::ParseFile((Resolve-Path 'docs/ui-update-workflow/Run-Step4Round3Performance.ps1'),[ref]$taskTokens,[ref]$taskErrors);[pscustomobject]@{file='Run-Step4Round3Performance.ps1';errors=@($taskErrors|ForEach-Object Message)}|ConvertTo-Json -Depth 4")));
write('raw-source-hashes.json',copied);
write('counts.json',{logicalControls:controls.length,uniqueControlIds:new Set(controls.map(r=>r.id)).size,fullyPassedControls:0,controlStatuses:controls.reduce((a,r)=>(a[r.status]=(a[r.status]||0)+1,a),{}),scenes:scenes.length,sceneStatuses:scenes.reduce((a,r)=>(a[r.status]=(a[r.status]||0)+1,a),{}),profileRows:controls.length*8,fullyVerifiedProfiles:0,nativeRuns:native.length,nativePassed:native.filter(n=>n.passed).length,nativeFailed:native.filter(n=>!n.passed).length,browserGroups:browser.reduce((n,b)=>n+b.results.length,0),unitPassed:counters.passed});
console.log(JSON.stringify({counts:read(out+'/counts.json'),short:compare(measurements.before,measurements.after),idle:compare(measurements['before-idle'],measurements['after-idle'])}));
