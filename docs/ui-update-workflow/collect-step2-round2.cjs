// Generated evidence only: no product/user-data writes, profiles, dumps or secrets.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process');
const root=process.cwd(),out='docs/ui-update-workflow/evidence/step2-round2';
fs.mkdirSync(out,{recursive:true});
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const readText=p=>{const b=fs.readFileSync(p);return b[0]===0xff&&b[1]===0xfe?b.subarray(2).toString('utf16le'):b.toString('utf8').replace(/^\uFEFF/,'');};
const write=(p,v)=>{fs.mkdirSync(path.dirname(path.join(out,p)),{recursive:true});fs.writeFileSync(path.join(out,p),JSON.stringify(v,null,2)+'\n');};
const copy=(p,to)=>{fs.mkdirSync(path.dirname(path.join(out,to)),{recursive:true});fs.copyFileSync(p,path.join(out,to));};
const shell=s=>cp.execFileSync('powershell',['-NoProfile','-Command',s],{encoding:'utf8',maxBuffer:1024*1024*4}).replace(/^\uFEFF/,'').trim();
const median=a=>{a=[...a].sort((a,b)=>a-b);return a.length?a.length%2?a[a.length>>1]:(a[a.length/2-1]+a[a.length/2])/2:null;};
const rank=(a,q)=>[...a].sort((a,b)=>a-b)[Math.max(0,Math.ceil(a.length*q)-1)]??null;
function csvRead(p){const text=fs.readFileSync(p,'utf8').replace(/^\uFEFF/,'');let rows=[],row=[],v='',q=false;for(let i=0;i<text.length;i++){const c=text[i];if(c==='"'){if(q&&text[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}if(v||row.length){row.push(v);rows.push(row);}const h=rows.shift();return rows.map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]||''])));}
function csvWrite(p,rows){const h=Object.keys(rows[0]);fs.writeFileSync('docs/ui-update-workflow/'+p,'\uFEFF'+[h,...rows.map(r=>h.map(k=>r[k]))].map(r=>r.map(v=>'"'+String(v??'').replaceAll('"','""')+'"').join(',')).join('\r\n')+'\r\n');}

// All launch-result records from this round, including failed and short-path controls.
const native=[];
for(const name of fs.readdirSync('artifacts').filter(n=>/^ui-step[23]-round2-/.test(n)).sort()){
 const base='artifacts/'+name;if(!fs.statSync(base).isDirectory()||!fs.existsSync(base+'/launch-result.json'))continue;
 const launch=read(base+'/launch-result.json'),report=fs.existsSync(base+'/report/result.txt')?fs.readFileSync(base+'/report/result.txt','utf8'):'';
 for(const f of ['launch-result.json','report/result.txt','report/checkpoints.txt','report/coverage-inventory.json'])if(fs.existsSync(base+'/'+f))copy(base+'/'+f,'native/'+name+'/'+f);
 const lines=report.trim().split(/\r?\n/),marker=lines.some(l=>/^(HERO_SETTINGS_PASSED|UPDATE_WINDOW_PASSED)$/.test(l));
 native.push({name,...launch,markerPresent:marker,passed:marker&&launch.exitCode===0,lastCheckpoint:lines.at(-1)||null,evidence:'evidence/step2-round2/native/'+name+'/launch-result.json'});
}
write('native-summary.json',native);
write('diagnostic-log-findings.json',native.filter(n=>n.passed).map(n=>{
 const p='artifacts/'+n.name+'/local/logs/client.log',s=fs.existsSync(p)?fs.readFileSync(p,'utf8'):'';
 return {name:n.name,logSha256:fs.existsSync(p)?hash(p):null,nullReferenceLogEntries:(s.match(/System.NullReferenceException:/g)||[]).length,scope:'smokeOnly MainWindow omits CoreApp; RefreshStorageRegistrationAsync accesses CoreApp.Current!.GmStorage (line 119). Logged fixture bootstrap errors are retained as a limitation, not evidence of a normal production startup error or zero native logged errors.'};
}));
for(const f of ['dock-tooltip.png','window-dock.png','settings-dark.png','settings-terminal.png'])copy('artifacts/ui-step2-round2-final-native2/report/'+f,'native/screenshots/'+f);
copy('artifacts/ui-step3-round2-release-update1/report/ready.png','native/screenshots/update-ready.png');

// Only bounded stack/argument excerpts. Full debugger text may contain !peb
// environment values; never copy that or local dumps into the repository.
const probes=[];
for(const name of ['heap','writewatch','writer','parameters','fixed-probe','capacity17']){
 const source='artifacts/ui-step2-round2-'+name+'/debugger.txt';
 if(!fs.existsSync(source))continue;
 const text=readText(source);
 const lines=text.split(/\r?\n/);let start=lines.findIndex(l=>/ALLOCATION size=/.test(l));
 if(start<0)start=lines.findIndex(l=>/HEAP\[.*Invalid address specified to RtlFreeHeap|ExceptionCode:.*c0000374|ExceptionAddress:/.test(l));
 let end=lines.findIndex((l,i)=>i>start&&/^start\s+end\s+module name/.test(l));
 if(end<0)end=Math.min(start+100,lines.length);
 if(start<0)throw Error('Missing bounded probe evidence: '+source);
 const excerpt=lines.slice(start,end).join('\n');
 if(/Environment:|USERNAME=|TOKEN=|API_KEY=|PASSWORD=/i.test(excerpt))throw Error('Sensitive debugger section refused');
 fs.mkdirSync(out+'/debugger',{recursive:true});fs.writeFileSync(out+'/debugger/'+name+'.txt',excerpt+'\n');
 probes.push({source,sourceSha256:hash(source),excerpt:'debugger/'+name+'.txt',omitted:'Module inventory, PEB/environment, dumps and test profiles remain local; bounded arguments and stacks only.'});
}
write('debugger-provenance.json',probes);
write('official-fix.json',{capturedAt:new Date().toISOString(),retrieval:'Read-only GitHub REST pull/files endpoints and Microsoft lifecycle page on 2026-12-08.',url:'https://github.com/microsoft/WindowsAppSDK/pull/4873',api:'https://api.github.com/repos/microsoft/WindowsAppSDK/pulls/4873',title:'Fix incorrect cch param',mergedAt:'2024-11-13T23:15:44Z',commit:'1db04b650194f090ba1b52ae48f61277737c19f0',file:'dev/MRTCore/mrt/Core/src/MRM.cpp',change:'PathCchCombineEx(outputPath.get(), size, ...) -> PathCchCombineEx(outputPath.get(), length, ...); character count, not byte count.',observedBefore:{allocationBytes:280,cchPathOut:280,writeAt:'KERNELBASE!PathCchCombineEx+0xd9e',caller:'MRM!MrmGetFilePathFromName',downstream:'MrmFreeResource/RtlFreeHeap -> 0xc0000374'},observedAfter:{allocationBytes:284,cchPathOut:142,sameAllocationPointer:true},versions:{original:'1.6.250108002',attemptedStillFailing:'1.6.250602001',selected:'1.7.260224002'},lifecycle:{source:'https://learn.microsoft.com/windows/apps/windows-app-sdk/stable-channel',selectedRelease:'1.7.9',selectedEndOfSupport:'2026-05-27',statusOn:'2026-12-08',supported:false,currentStableShownBySource:'2.7.0',currentStableEndOfSupport:'2027-04-20'},limit:'Establishes the reproduced MRTCore overflow, not a common cause for every historical WER/StackHash. Selected actual binary was probed. Version 1.7.9 is already out of support on the task date, so this focused repair restores verifiability but is not a release-support approval; a supported-line migration remains for independent review.'});

for(const [p,to] of [['artifacts/ui-step2-browser-after-round2/results.json','browser/top-settings.json'],['artifacts/ui-step3-browser-round2/result.json','browser/update.json']])copy(p,to);
const browser=[read('artifacts/ui-step2-browser-after-round2/results.json'),read('artifacts/ui-step3-browser-round2/result.json')];
if(browser.some(b=>b.errors.length||b.results.some(t=>t.status!=='passed')))throw Error('Browser regression failed');
write('kettu-browser-observation.json',{date:'2026-12-08',engine:'Kettu session browser',classification:'Actual production React pages with in-memory host; not native HWND, GPU presentation, or OS DPI.',settings:{url:'http://127.0.0.1:5186/interaction-fixture.html?surface=settings',actions:['Open','Click 打开隔离确认','Escape'],observed:{dialog:false,focus:'打开隔离确认',confirmed:[]}},tabs:{url:'http://127.0.0.1:5186/interaction-fixture.html?surface=tabs',actions:['Click 标签2','Control+Tab'],observed:{selected:'标签 2，官服，隔离账号 2',focused:'标签 2，官服，隔离账号 2',forwardDisabled:true},limit:'Control+Tab left selection unchanged in the Kettu browser; do not count this browser-host shortcut as native keyboard acceptance.'},update:{url:'http://127.0.0.1:5187/update-fixture.html?surface=update&scenario=ready',actions:['Click 安装更新…','Escape'],observed:{dialog:false,focus:'安装更新…',installs:0,phase:'ready'}},liveRecheck:{url:'http://127.0.0.1:5190/interaction-fixture.html',viewport:['1280x900','768x1024 touch'],settings:{actions:['Open confirmation','Escape'],dialog:false,focus:'打开隔离确认'},tabs:{actions:['Select tab 2','Open 更多功能','Escape'],selected:'标签 2，官服，隔离账号 2',focus:'更多功能',fixtureLimit:'The browser host double records overlay.open but cannot create the separate native overlay HWND or receive its overlay.close; aria-expanded therefore remains true here. Native direct/launcher runs, not this fixture, are the acceptance evidence for menu close/focus return.'}},console:{pageErrors:0,nonfatalWarnings:['A PressResponder was rendered without a pressable child (settings development page). Retained, not represented as zero console warnings.']},cleanup:'Earlier 5186/5187 servers were stopped before steady sampling. The 5190 live recheck server is stopped before final source/process validation.'});
const trx='artifacts/ui-step2-round2-tests-final/round2-final.trx',text=fs.readFileSync(trx,'utf8'),counters=Object.fromEntries([...text.match(/<Counters\b([^>]+)\/>/)[1].matchAll(/([\w]+)="([^"]*)"/g)].map(m=>[m[1],Number(m[2])]));
copy(trx,'tests/round2-final.trx');write('unit-tests.json',{counters,command:'dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -c Release -p:Platform=x64 --logger "trx;LogFileName=round2-final.trx" --results-directory artifacts/ui-step2-round2-tests-final',firstAttempt:{command:'dotnet test ... -c Release (AnyCPU default)',result:'Build prerequisite failure: Packager/bin/AnyCPU missing. Not a test result; retained local log.',log:'artifacts/ui-step2-round2-tests.log',sha256:hash('artifacts/ui-step2-round2-tests.log')}});
if(counters.total!==725||counters.passed!==725)throw Error('Unit test count/outcome mismatch');

const packages=['ui-step2-step4-debug-package','ui-step2-round2-fixed-debug','ui-step2-round2-final-debug','ui-step3-round2-standard-package','ui-step3-round2-final-standard','ui-step3-round2-fixture-package'];
write('build-fingerprints.json',packages.map(name=>({name,files:['Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll','MRM.dll'].map(f=>({file:f,sha256:hash('artifacts/'+name+'/'+f)}))})));
write('mrm-signatures.json',JSON.parse(shell("$taskRows=@(foreach($taskName in @('ui-step2-step4-debug-package','ui-step2-round2-fixed-debug','ui-step2-round2-final-debug','ui-step3-round2-standard-package','ui-step3-round2-final-standard')){$taskFile=Get-Item ('artifacts/'+$taskName+'/MRM.dll');$taskSignature=Get-AuthenticodeSignature -LiteralPath $taskFile.FullName;[pscustomobject]@{package=$taskName;version=$taskFile.VersionInfo.FileVersion;status=[string]$taskSignature.Status;signer=$taskSignature.SignerCertificate.Subject;thumbprint=$taskSignature.SignerCertificate.Thumbprint}});ConvertTo-Json -InputObject $taskRows -Depth 4")));
const production=fs.readFileSync('artifacts/ui-step3-round2-final-standard/Jinnangdai.Client.dll').toString('latin1');
write('standard-release-check.json',{package:'artifacts/ui-step3-round2-final-standard',updateWindowSmokeAbsent:!production.includes('UpdateWindowSmoke'),heroSettingsSmokeAbsent:!production.includes('HeroSettingsSmoke'),heroNativeSmokeAbsent:!production.includes('HeroNativeSmoke'),method:'Fresh clean Rebuild without diagnostic property, then metadata-name byte scan; unpacked local layout only, not an installer.'});
const inputs=['src-csharp/Jinnangdai.Shell/Jinnangdai.Shell.csproj','src-csharp/Jinnangdai.Shell/Helpers/HeroNativeSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/HeroSettingsSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs','src-ui/dev/fixture.ts','src-ui/dev/update-fixture.ts','docs/ui-update-workflow/Measure-Baseline.ps1','docs/ui-update-workflow/Run-Step2Round2Performance.ps1'];
write('test-inputs.json',{parentCommit:cp.execFileSync('git',['rev-parse','HEAD'],{encoding:'utf8'}).trim(),files:inputs.map(p=>({path:p,sha256:hash(p)}))});

const perfBase='artifacts/ui-step2-round2-performance';
for(const f of ['identity.json','attempts.json'])copy(perfBase+'/'+f,'performance/'+f);
function measure(label){const base=perfBase+'/'+label,environment=read(base+'/environment.json');copy(base+'/environment.json','performance/'+label+'/environment.json');const rounds=[];
 for(let n=1;n<=environment.rounds;n++){
  const p=base+'/run-'+n,run=read(p+'/run.json'),samples=read(p+'/samples.json');for(const f of ['run.json','samples.json'])copy(p+'/'+f,'performance/'+label+'/run-'+n+'/'+f);
  const last=samples.at(-1).elapsedMs,steady=samples.filter(s=>s.elapsedMs>=10000&&s.elapsedMs<=last-2000),interval=steady.reduce((a,s)=>a+s.intervalMs,0),roles={};
  for(const s of steady)for(const m of s.members||[]){const r=roles[m.role]??={cpuDeltaMs:0};r.cpuDeltaMs+=m.cpuDeltaMs||0;}
  for(const r of Object.values(roles))r.cpuOneCorePercent=100*r.cpuDeltaMs/interval;
  const probe=steady.filter(s=>typeof s.wmNullMs==='number');
  rounds.push({round:n,exitCode:run.exitCode,passed:run.result?.passed===true,startupMs:run.result?.startupMs,sampleCount:samples.length,steadySamples:steady.length,privateMiBMedian:median(steady.map(s=>s.privateBytes/1048576)),workingSetMiBMedian:median(steady.map(s=>s.workingSetBytes/1048576)),privateMiBPeak:Math.max(...samples.map(s=>s.privateBytes/1048576)),processCountMedian:median(steady.map(s=>s.processCount)),cpuDeltaMs:steady.reduce((a,s)=>a+s.cpuDeltaMs,0),cpuIntervalMs:interval,cpuOneCorePercent:100*steady.reduce((a,s)=>a+s.cpuDeltaMs,0)/interval,roles,wmNullP50:median(probe.map(s=>s.wmNullMs)),wmNullP95:rank(probe.map(s=>s.wmNullMs),.95),unresponsive:probe.filter(s=>!s.responsive).length});
 }
 const comparable=rounds.length===environment.rounds&&rounds.every(r=>r.passed&&r.exitCode===0&&r.steadySamples>0);
 return {environment,rounds,comparable,acrossRoundMedians:comparable?Object.fromEntries(['startupMs','privateMiBMedian','workingSetMiBMedian','processCountMedian','cpuOneCorePercent'].map(k=>[k,median(rounds.map(r=>r[k]))])):null};
}
const measurements=Object.fromEntries(['before','after','before-idle','after-idle'].map(l=>[l,measure(l)]));
function compare(a,b){if(!a.comparable||!b.comparable)return {comparable:false};const before=a.acrossRoundMedians,after=b.acrossRoundMedians,privateDeltaMiB=after.privateMiBMedian-before.privateMiBMedian,cpuDeltaPercentagePoints=after.cpuOneCorePercent-before.cpuOneCorePercent;return {comparable:true,before,after,privateDeltaMiB,privateDeltaPercent:100*(after.privateMiBMedian/before.privateMiBMedian-1),privateBudgetMiB:Math.max(30,before.privateMiBMedian*.05),memoryPass:privateDeltaMiB<=Math.max(30,before.privateMiBMedian*.05),cpuDeltaPercentagePoints,cpuPass:cpuDeltaPercentagePoints<=.5};}
const previous=read('docs/ui-update-workflow/evidence/step4/performance.json');
write('performance.json',{measurements,shortComparison:compare(measurements.before,measurements.after),idleComparison:compare(measurements['before-idle'],measurements['after-idle']),historicalStep4ShortFailure:previous.shortComparison,classification:'47.38GiB comparison, not 16GB; exact imported bf493f3 vs repaired standard Release; all predeclared samples retained. Per-role CPU is measured only in this rerun, not retrospective attribution of old aggregate noise. WM_NULL is not control latency.'});

// Preserve old lists; publish a separately versioned 172/1376 mapping.
const baseline=csvRead('docs/ui-update-workflow/acceptance.csv'),old2=csvRead('docs/ui-update-workflow/step2-acceptance.csv'),old4=csvRead('docs/ui-update-workflow/step4-acceptance.csv');
const map2=new Map(old2.map(r=>[r.id,r])),map4=new Map(old4.map(r=>[r.id,r]));
const accepted=baseline.map(item=>{const a=map2.get(item.id),b=map4.get(item.id),isUpdate=item.id.startsWith('W'),partial=isUpdate?b.status.startsWith('部分'):a.status!=='未验证';
 let scope=isUpdate?(b.actual||b.historical_scope_only):a.verified_scope;
 if(item.id==='T40')scope='More 图标真实 SendInput 绝对鼠标：每场3轮悬停/移出，独立HWND气泡36px高、文本未裁切；两个同字节最终Debug整场退出0。不是所有图标全部状态通过。';
 if(item.id==='T02'||item.id==='T03')scope+='；最终原生整场主窗最小化/还原/最大化/还原断言通过（非20次/逐键盘全覆盖）';
 return {id:item.id,region:item.region,control:item.control,build:isUpdate?'final Debug + Release update fixture':'final Debug',instance:isUpdate?'隔离更新会话/内存后端':'原生测试夹具实例（非全部业务实例）',status:partial?'部分已验证；整项未通过':'未验证',verified_scope:partial?scope:'未因整场通过而推定本控件已验证',evidence:partial?'evidence/step2-round2/native-summary.json; '+(isUpdate?'evidence/step2-round2/native/ui-step3-round2-release-update1/report/result.txt':'evidence/step2-round2/native/ui-step2-round2-final-native2/report/result.txt; evidence/step2-round2/browser/top-settings.json'):'',historical_step4_status:b.status,remaining:item.id==='T40'?'旧失败关闭范围仅More的真实鼠标悬停/移出；全部图标、键盘、DPI和50轮未验证':isUpdate?b.remaining:a.unverified_reason};});
csvWrite('step2-round2-acceptance.csv',accepted);
const gaps=csvRead('docs/ui-update-workflow/step4-profile-gaps.csv').map(r=>({...r,status:'未完整验证',reason:r.profile==='R08'?'本轮只有进程组/消息泵及组件rAF诊断；不是逐控件可见帧时延或16GB验收':r.profile==='R04'?'本轮真实150%DPI和窄窗；其余DPI/多屏与每个控件实例未验证':r.profile==='R01'&&r.control_id==='T40'?'More图标3次真实悬停/移出已验证；其余图标/状态未逐项验证':'原生整场已恢复；仍须按每个业务实例补足本场景，不沿用旧崩溃作为当前未验证原因',evidence:'step2-round2-acceptance.csv; evidence/step2-round2/native-summary.json'}));
csvWrite('step2-round2-profile-gaps.csv',gaps);
const scenes=native.map(n=>({id:'R2-'+n.name,control:/update/.test(n.name)?'独立更新窗口':'顶部/设置原生整场',instance:n.name,operation:n.shortPath?'短路径同包对照':'原长路径直接/启动器（见launch字段）',expected:'最终marker且退出0',actual:'exit='+n.exitCode+'; marker='+n.markerPresent,status:n.passed?'通过（隔离原生夹具）':'失败（原样保留）',evidence:n.evidence,remaining:'非全实例、全DPI或可信安装正路径'}));
for(const b of browser)for(const t of b.results)scenes.push({id:'R2-B-'+t.name,control:t.name,instance:'React/内存宿主',operation:t.name,expected:'明确断言且无pageerror',actual:JSON.stringify(t.data||{}),status:t.status,evidence:'evidence/step2-round2/browser/'+(b.phase?'top-settings':'update')+'.json',remaining:'非原生OS/非真实业务副作用'});
csvWrite('step2-round2-scenes.csv',scenes);

const snapshot=read('docs/ui-update-workflow/evidence/source-snapshot.json'),mismatches=snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toUpperCase());
const status=cp.execFileSync('git',['-C',snapshot.root,'-c','core.quotepath=false','status','--short','--untracked-files=all'],{encoding:'utf8'}).trimEnd().split(/\r?\n/);
const processes=JSON.parse(shell("$taskRows=@(Get-CimInstance Win32_Process -Filter \"Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe' OR Name='NativeCrashProbe.exe'\" | Where-Object {$_.ExecutablePath -like '*kettu-edesktopjinnangmia-5f3f066b*' -or $_.ExecutablePath -like 'C:\\JND-Diag\\*'} | Select-Object ProcessId,ExecutablePath);ConvertTo-Json -InputObject $taskRows -Depth 4"));
const shortPathEntries=JSON.parse(shell("$taskRows=@(if(Test-Path -LiteralPath 'C:\\JND-Diag'){Get-ChildItem -LiteralPath 'C:\\JND-Diag' -Force | Select-Object Name,FullName});ConvertTo-Json -InputObject $taskRows -Depth 4"));
write('source-safety.json',{capturedAt:new Date().toISOString(),sourceRoot:snapshot.root,checkedSourceFiles:snapshot.sourceFiles.length,mismatches:mismatches.map(f=>f.path),sourceStatusEntries:status.length,sourceStatusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snapshot.status].sort()),remainingDiagnosticProcesses:processes,remainingShortPathEntries:shortPathEntries,shortPathCleanup:'Task staging directories were sent to the Windows Recycle Bin; repository evidence remains.'});
if(mismatches.length||processes.length||shortPathEntries.length||JSON.stringify([...status].sort())!==JSON.stringify([...snapshot.status].sort()))throw Error('Source/process safety failed');
write('counts.json',{controls:accepted.length,profiles:gaps.length,scenes:scenes.length,fullyPassedControls:0,partialControls:accepted.filter(r=>r.status.startsWith('部分')).length,nativeLaunchRecords:native.length,nativePassed:native.filter(r=>r.passed).length,browserGroups:browser.reduce((n,b)=>n+b.results.length,0),unitTests:counters.passed});
console.log(JSON.stringify(read(out+'/counts.json')));
