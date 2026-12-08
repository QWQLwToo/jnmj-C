// Generated evidence only. Never copies profiles, vaults, private payloads or installers.
const fs = require('node:fs'), path = require('node:path'), crypto = require('node:crypto'), cp = require('node:child_process');
const root = path.resolve(__dirname, '../..'), out = path.join(__dirname, 'evidence/step4');
fs.mkdirSync(out, {recursive:true});
const abs = p => path.join(root,p);
const read = p => JSON.parse(fs.readFileSync(abs(p),'utf8').replace(/^\uFEFF/,''));
const hash = p => crypto.createHash('sha256').update(fs.readFileSync(abs(p))).digest('hex');
const write = (p,v) => {fs.mkdirSync(path.dirname(path.join(out,p)),{recursive:true});fs.writeFileSync(path.join(out,p),JSON.stringify(v,null,2)+'\n');};
const copy = (p,to) => {fs.mkdirSync(path.dirname(path.join(out,to)),{recursive:true});fs.copyFileSync(abs(p),path.join(out,to));};
const median = a => {a=[...a].sort((a,b)=>a-b);return a.length ? a.length%2 ? a[a.length>>1] : (a[a.length/2-1]+a[a.length/2])/2 : null;};
const rank = (a,q) => a.length ? [...a].sort((a,b)=>a-b)[Math.max(0,Math.ceil(a.length*q)-1)] : null;
const shell = command => cp.execFileSync('powershell',['-NoProfile','-Command','[Console]::OutputEncoding=[Text.Encoding]::UTF8;'+command],{cwd:root,encoding:'utf8'}).replace(/^\uFEFF/,'');
function csvParse(text) {
 let rows=[],row=[],value='',quoted=false;
 for(let i=0;i<text.length;i++){let c=text[i];if(c==='"'){if(quoted&&text[i+1]==='"'){value+='"';i++;}else quoted=!quoted;}else if(c===','&&!quoted){row.push(value);value='';}else if(c==='\n'&&!quoted){row.push(value.replace(/\r$/,''));rows.push(row);row=[];value='';}else value+=c;}
 if(value||row.length){row.push(value);rows.push(row);} const keys=rows.shift();return rows.map(r=>Object.fromEntries(keys.map((k,i)=>[k,r[i]])));
}
function csvWrite(p,rows){const keys=Object.keys(rows[0]);fs.writeFileSync(path.join(__dirname,p),'\uFEFF'+[keys,...rows.map(r=>keys.map(k=>r[k]??''))].map(r=>r.map(v=>'"'+String(v).replaceAll('"','""')+'"').join(',')).join('\r\n')+'\r\n');}
const nativeCases = [
 ['ui-step3-step4-native-1','update','retained step3 fixture; SettingsEntry'],
 ['ui-step3-step4-native-2','update','same retained step3 fixture; SettingsEntry repeat'],
 ['ui-step3-step4-clean-native','update','fresh current-source Release diagnostic fixture; SettingsEntry'],
 ['ui-step3-step4-clean-native-repeat','update','same fresh fixture; SettingsEntry repeat'],
 ['ui-step2-step4-current','settings','retained current Debug direct client'],
 ['ui-step2-step4-clean-launcher','settings','fresh current-source Debug via launcher']
];
const native = nativeCases.map(([name,area,condition])=>{
 const dir='artifacts/'+name,launch=read(dir+'/launch-result.json');
 const report=fs.existsSync(abs(dir+'/report/result.txt'))?fs.readFileSync(abs(dir+'/report/result.txt'),'utf8'):'';
 const checkpoints=fs.existsSync(abs(dir+'/report/checkpoints.txt'))?fs.readFileSync(abs(dir+'/report/checkpoints.txt'),'utf8'):'';
 for(const f of ['launch-result.json','launcher-child.json','launcher-error.txt','report/result.txt','report/checkpoints.txt','report/ready.png','report/coverage-inventory.json'])if(fs.existsSync(abs(dir+'/'+f)))copy(dir+'/'+f,'native/'+name+'/'+f);
 const marker=area==='update'?'UPDATE_WINDOW_PASSED':'HERO_SETTINGS_PASSED';
 return {name,area,condition,...launch,markerPresent:report.includes(marker),passed:launch.exitCode===0&&report.includes(marker),lastCheckpoint:checkpoints.trim().split(/\r?\n/).at(-1)||null,reportExists:!!report};
});
write('native-summary.json',native);
write('native-crash-events.json',JSON.parse(shell("$taskEvents=@(Get-WinEvent -FilterHashtable @{LogName='Application';Id=1000;StartTime=[datetime]'2026-12-08T12:46:00'} -ErrorAction SilentlyContinue | Where-Object {$_.Message -like '*kettu-edesktopjinnangmia-5f3f066b*' -and $_.Message -like '*Jinnangdai.Client.exe*'} | ForEach-Object {[pscustomobject]@{recordId=$_.RecordId;time=$_.TimeCreated.ToString('o');message=$_.Message}});ConvertTo-Json -InputObject $taskEvents -Depth 4")));
write('wer-metadata.json',JSON.parse(shell(`
$taskRows=@(foreach($taskRoot in @('C:/ProgramData/Microsoft/Windows/WER/ReportArchive','C:/ProgramData/Microsoft/Windows/WER/ReportQueue')) {
 if(Test-Path -LiteralPath $taskRoot) {foreach($taskCrash in (Get-ChildItem -LiteralPath $taskRoot -Directory -Filter 'AppCrash_Jinnangdai.Clien*' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 16)) {
  $taskReport=Join-Path $taskCrash.FullName 'Report.wer';if(Test-Path -LiteralPath $taskReport) {
   $taskFields=@{};foreach($taskLine in (Get-Content -LiteralPath $taskReport -Encoding Unicode)){$taskEquals=$taskLine.IndexOf('=');if($taskEquals -gt 0){$taskFields[$taskLine.Substring(0,$taskEquals)]=$taskLine.Substring($taskEquals+1)}}
   if($taskFields['AppPath'] -like '*kettu-edesktopjinnangmia-5f3f066b*' -and $taskFields['EventTime'] -and [DateTimeOffset]::FromFileTime([long]$taskFields['EventTime']).ToLocalTime() -ge [DateTimeOffset]'2026-12-08T12:46:00+08:00') {
    [pscustomobject]@{folder=$taskCrash.Name;appPath=$taskFields['AppPath'];session=$taskFields['AppSessionGuid'];eventTime=$taskFields['EventTime'];bucketModule=$taskFields['Sig[3].Value'];code=$taskFields['Sig[6].Value'];files=@(Get-ChildItem -LiteralPath $taskCrash.FullName -File | Select-Object -ExpandProperty Name)}
   }
  }
 }}
});ConvertTo-Json -InputObject $taskRows -Depth 4
`)));
const browserInputs=[['artifacts/ui-step2-browser-after-step4/results.json','browser/top-settings.json'],['artifacts/ui-step3-browser-step4/result.json','browser/update.json']];
for(const [p,to] of browserInputs)copy(p,to);
for(const [dir,files] of [
 ['artifacts/ui-step2-browser-after-step4',['settings.png','settings-narrow.png','tabs-narrow.png']],
 ['artifacts/ui-step3-browser-step4',['ready.png','narrow-dark-confirm.png']]
])for(const f of files)if(fs.existsSync(abs(dir+'/'+f)))copy(dir+'/'+f,'browser/'+f);
const trxPath='artifacts/ui-step4-tests/step4.trx',trx=fs.readFileSync(abs(trxPath),'utf8');copy(trxPath,'tests/step4.trx');
const attrs = s => Object.fromEntries([...s.matchAll(/([\w]+)="([^"]*)"/g)].map(m=>[m[1],m[2]]));
const testResults=[...trx.matchAll(/<UnitTestResult\b([^>]+)>?/g)].map(m=>attrs(m[1]));
write('unit-tests.json',{source:trxPath,sha256:hash(trxPath),counters:attrs(trx.match(/<Counters\b([^>]+)\/>/)[1]),updateTests:testResults.filter(x=>/ClientUpdateSessionTests|UpdatePackageTrustTests|UpdateDownloadRecoveryTests/.test(x.testName)).map(x=>({name:x.testName,outcome:x.outcome,duration:x.duration}))});
const perfBase='artifacts/ui-step4-performance';
copy(perfBase+'/identity.json','performance/identity.json');copy(perfBase+'/attempts.json','performance/attempts.json');
write('performance/final-environment.json',{capturedAt:new Date().toISOString(),power:JSON.parse(shell("$taskPower=@(& powercfg /getactivescheme);ConvertTo-Json -InputObject $taskPower"))});
function measure(label){
 const base=perfBase+'/'+label,environment=read(base+'/environment.json');copy(base+'/environment.json','performance/'+label+'/environment.json');
 const rounds=[];
 for(let n=1;n<=environment.rounds;n++){
  const dir=base+'/run-'+n;if(!fs.existsSync(abs(dir+'/run.json')))break;
  const run=read(dir+'/run.json'),samples=read(dir+'/samples.json');
  for(const f of ['run.json','samples.json'])copy(dir+'/'+f,'performance/'+label+'/run-'+n+'/'+f);
  const last=samples.at(-1)?.elapsedMs??0,steady=samples.filter(s=>s.elapsedMs>=10000&&s.elapsedMs<=last-2000),probe=steady.filter(s=>typeof s.wmNullMs==='number');
  const cpu=steady.reduce((a,s)=>a+s.cpuDeltaMs,0),interval=steady.reduce((a,s)=>a+s.intervalMs,0);
  rounds.push({round:n,passed:run.result?.passed??false,exitCode:run.exitCode,startupMs:run.result?.startupMs??null,sampleCount:samples.length,steadySamples:steady.length,lastElapsedMs:last,
   privateMiBMedian:median(steady.map(s=>s.privateBytes/1048576)),workingSetMiBMedian:median(steady.map(s=>s.workingSetBytes/1048576)),processCountMedian:median(steady.map(s=>s.processCount)),
   privateMiBPeak:samples.length?Math.max(...samples.map(s=>s.privateBytes/1048576)):null,workingSetMiBPeak:samples.length?Math.max(...samples.map(s=>s.workingSetBytes/1048576)):null,
   cpuDeltaMs:cpu,cpuIntervalMs:interval,cpuOneCorePercent:interval?100*cpu/interval:null,cpuMachinePercent:interval?100*cpu/interval/environment.logicalProcessors:null,
   wmNullP50:median(probe.map(s=>s.wmNullMs)),wmNullP95:rank(probe.map(s=>s.wmNullMs),.95),unresponsive:probe.filter(s=>!s.responsive).length});
 }
 const comparable=rounds.length===environment.rounds&&rounds.every(r=>r.passed&&r.exitCode===0&&r.steadySamples>0);
 return {environment,rounds,comparable,acrossRoundMedians:comparable?Object.fromEntries(['startupMs','privateMiBMedian','workingSetMiBMedian','processCountMedian','cpuOneCorePercent'].map(k=>[k,median(rounds.map(r=>r[k]))])):null};
}
const measurements=Object.fromEntries(['before','after','before-idle','after-idle'].map(label=>[label,measure(label)]));
function comparison(a,b){
 if(!a?.acrossRoundMedians||!b?.acrossRoundMedians)return {comparable:false,reason:'Incomplete or failing native run: do not compare as a passing performance result.'};
 const left=a.acrossRoundMedians,right=b.acrossRoundMedians,privateDeltaMiB=right.privateMiBMedian-left.privateMiBMedian,cpuDeltaPercentagePoints=right.cpuOneCorePercent-left.cpuOneCorePercent;
 return {comparable:true,before:left,after:right,privateDeltaMiB,privateDeltaPercent:100*(right.privateMiBMedian/left.privateMiBMedian-1),privateBudgetMiB:Math.max(30,left.privateMiBMedian*.05),cpuDeltaPercentagePoints,memoryPass:privateDeltaMiB<=Math.max(30,left.privateMiBMedian*.05),cpuPass:cpuDeltaPercentagePoints<=.5};
}
const browserBefore=read('docs/ui-update-workflow/evidence/step2/browser/before-2.json'),browserAfter=read('artifacts/ui-step2-browser-after-step4/results.json');
copy('docs/ui-update-workflow/evidence/step2/browser/before-2.json','browser/historical-before-reference.json');
const latency = b => b.results.find(r=>r.name==='switch-visible-frame-latency-20-samples')?.data??null;
write('performance.json',{capturedAt:new Date().toISOString(),classification:'47.38GiB comparison machine, NOT 16GB; diagnostic startup with 250ms heartbeat, not real-game idle; default unopened updater',measurements,shortComparison:comparison(measurements.before,measurements.after),idleComparison:comparison(measurements['before-idle'],measurements['after-idle']),
 browserLatencyReference:{before:latency(browserBefore),after:latency(browserAfter),beforeSource:'evidence/step4/browser/historical-before-reference.json',afterSource:'evidence/step4/browser/top-settings.json',classification:'Component host-double scheduling diagnostic across earlier/current runs, not paired native controls or GPU presentation. Historical reference has unrelated failed component tests, retained explicitly. Native 20-input visible latency unavailable because native settings regression crashes.'},
 limitations:['No 16GB hardware.','No real game workload/true idle.','Update window open/downloading/hidden resource deltas and 50-cycle/60s recovery were not measured.','WM_NULL measures a message pump, not input-to-visible response.','No complete native cold/warm settings latency distribution.']});
const packages=['artifacts/ui-step3-window-fixture-package-3','artifacts/ui-step3-step4-standard-package','artifacts/ui-step3-step4-fixture-package','artifacts/ui-step2-step4-debug-package'];
write('build-fingerprints.json',packages.map(p=>({path:p,files:['Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll'].filter(f=>fs.existsSync(abs(p+'/'+f))).map(f=>({file:f,sha256:hash(p+'/'+f)}))})));
const logs=['ui-step3-step4-standard-package-build.log','ui-step3-step4-fixture-package-build.log'];
write('build-logs.json',logs.map(name=>{const p='artifacts/'+name,b=fs.readFileSync(abs(p));let s=b.toString(b[0]===255&&b[1]===254?'utf16le':'utf8');if(s.includes('\uFFFD'))s=new TextDecoder('gb18030').decode(b);return {path:p,sha256:hash(p),errors:[...new Set(s.split(/\r?\n/).filter(l=>/error (CS|MSB)\d+/.test(l)))],tail:s.trim().split(/\r?\n/).slice(-10)};}));
write('kettu-browser-observation.json',{url:'http://127.0.0.1:5187/update-fixture.html?surface=update&scenario=ready',engine:'Kettu session browser',actions:['Open ready view','Click 安装更新…','Press Escape','Read focus and fixture counters'],observed:{dialog:false,focus:'安装更新…',installs:0,phase:'ready'},classification:'Recorded tool observation; explicit in-memory host, not native application evidence.'});
write('computer-use-availability.json',{attempt:'computer_list_apps',result:'No response before the exec call was terminated; no desktop app permission/state result available, no computer-use interaction performed.',alternative:'Real native HWND/WebView regression harnesses and logs; no claim of manual computer-use verification.'});
const snapshot=read('docs/ui-update-workflow/evidence/source-snapshot.json');
const mismatches=snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||crypto.createHash('sha256').update(fs.readFileSync(path.join(snapshot.root,f.path))).digest('hex')!==f.sha256.toLowerCase());
const sourceStatus=cp.execFileSync('git',['-C',snapshot.root,'-c','core.quotepath=false','status','--short','--untracked-files=all'],{encoding:'utf8'}).trimEnd().split(/\r?\n/);
const productDiff=cp.execFileSync('git',['diff','--name-only','f4a35e8','--','src-ui','src-csharp'],{cwd:root,encoding:'utf8'}).trim();
const processes=JSON.parse(shell("$taskRows=@(Get-CimInstance Win32_Process -Filter \"Name='Jinnangdai.Client.exe' OR Name='Jinnangdai.exe'\" | Where-Object {$_.ExecutablePath -like '*kettu-edesktopjinnangmia-5f3f066b*'} | Select-Object ProcessId,ParentProcessId,ExecutablePath);ConvertTo-Json -InputObject $taskRows -Depth 4"));
write('source-safety.json',{capturedAt:new Date().toISOString(),sourceRoot:snapshot.root,checkedSourceFiles:snapshot.sourceFiles.length,mismatches:mismatches.map(f=>f.path),sourceStatusEntries:sourceStatus.length,sourceStatusUnchanged:JSON.stringify([...sourceStatus].sort())===JSON.stringify([...snapshot.status].sort()),productDiffFromTestedCommit:productDiff,remainingDiagnosticProcesses:processes});
write('test-inputs.json',{productCommit:'f4a35e824351ae224f488782f38d3cd7da2108c8',method:'Product source unchanged; fresh builds plus retained byte-pinned layouts; scripts and fixture hashes below.',files:['src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/HeroSettingsSmoke.cs','src-ui/dev/fixture.ts','src-ui/dev/update-fixture.ts','docs/ui-update-workflow/test-interactions.cjs','docs/ui-update-workflow/test-update-window.cjs','docs/ui-update-workflow/Measure-Baseline.ps1','docs/ui-update-workflow/Run-NativeInteractions.ps1','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','docs/ui-update-workflow/Run-Step4Performance.ps1'].filter(p=>fs.existsSync(abs(p))).map(p=>({path:p,sha256:hash(p)}))});
const productionDll=fs.readFileSync(abs('artifacts/ui-step3-step4-standard-package/Jinnangdai.Client.dll')).toString('latin1');
write('standard-release-check.json',{updateWindowSmokeAbsent:!productionDll.includes('UpdateWindowSmoke'),heroSettingsSmokeAbsent:!productionDll.includes('HeroSettingsSmoke'),note:'Fresh standard Release excludes diagnostic types; package is unsigned local test layout, not an installer or release.'});
write('powershell-syntax.json',JSON.parse(shell("$taskFiles=@('docs/ui-update-workflow/Run-NativeInteractions.ps1','docs/ui-update-workflow/Run-Step4Performance.ps1');$taskRows=@(foreach($taskFile in $taskFiles){$taskTokens=$null;$taskErrors=$null;[void][Management.Automation.Language.Parser]::ParseFile((Resolve-Path $taskFile),[ref]$taskTokens,[ref]$taskErrors);[pscustomobject]@{file=$taskFile;errors=@($taskErrors|ForEach-Object Message)}});ConvertTo-Json -InputObject $taskRows -Depth 4")));
if(mismatches.length||productDiff||processes.length||JSON.stringify([...sourceStatus].sort())!==JSON.stringify([...snapshot.status].sort()))throw Error('Source/process safety check failed');
const baseline=csvParse(fs.readFileSync(path.join(__dirname,'acceptance.csv'),'utf8').replace(/^\uFEFF/,''));
const inherited=csvParse(fs.readFileSync(path.join(__dirname,'step2-acceptance.csv'),'utf8').replace(/^\uFEFF/,''));
const previous=new Map(inherited.map(r=>[r.id,r]));
const updateNative='evidence/step4/native/ui-step3-step4-clean-native/report/result.txt; evidence/step4/native/ui-step3-step4-clean-native-repeat/report/result.txt';
const updateScope={
 W01:'50次管理器复用和聚焦/还原；实际设置入口3次；尚未实际顶部菜单与跨进程输入',W02:'实际UI单次检查；双击/50并发仅组件/会话测试',W03:'原生默认渠道；Beta切换和忙碌禁用仅组件/单元',W04:'原生17/68/72/83/86%会话快照；真实字节和速度为组件/下载单元，原生未验',
 W05:'受控后端完成后ready，无自动安装；非可信包正路径',W06:'原生取消下载后重试；HTTP内存响应的真实partial清理单元通过',W07:'原生注入下载失败后重试；磁盘满/超时等未验',W08:'原生WM_CLOSE隐藏；实际Alt+F4与原生Escape未输入',W09:'原生隐藏后后端保持；没有真实网络传输',W10:'17→68%与20轮恢复；重载保留86%；同一会话不重启下载',W11:'原生ready后显式确认，仅记录一次失败安装替身调用',W12:'原生取消确认保持0调用；50轮焦点仅组件',W13:'关闭设置不停止后台和StopAsync等待已两轮通过；真正多主窗协调退出未验，其他原生测试仍崩溃',W14:'实际SHA/Windows无签名拒绝单元通过；无可信签名正向包/不同发布者组合',W15:'原生安装替身失败；UAC/覆盖/迁移/回滚/真实安装未验'
};
const fullRows=baseline.map(item=>{
 const prior=previous.get(item.id),isUpdate=item.id.startsWith('W');
 const blocked=['C01','T40'].includes(item.id);
 return {id:item.id,region:item.region,control:item.control,instance:isUpdate?'isolated-update-HWND/session':'logical-control; native instances not reached in failed full runs',
  operation:isUpdate?updateScope[item.id]:'按基线R01–R08逐实例；本轮原生整场启动未完成，未擅自执行外部业务',expected:item.acceptance,
  actual:isUpdate?updateScope[item.id]:item.id==='T40'?'第2步真实OS气泡未出现且原生整场失败；本轮整场未到达，旧失败未关闭':blocked?'原生整场启动至首个断言之间0xc0000374；没有最终报告，不能计通过':'本轮原生未到达此控件；继承证据只保留层级和限制',
  status:blocked?'失败/阻塞':isUpdate?'部分已验证；整项未通过':'未验证',
  evidence:isUpdate?updateNative+'; evidence/step4/browser/update.json; evidence/step4/unit-tests.json':'evidence/step4/native-summary.json; '+(prior?.evidence||''),
  historical_scope_only:prior?.verified_scope||'',remaining:isUpdate?'见step4-scenes.csv逐场景状态；所有R03/R04/R05/R07/R08缺口须分别补足':(prior?.unverified_reason||'实际宿主未到达该控件；缺少逐实例操作/预期/可见帧证据')};
});
csvWrite('step4-acceptance.csv',fullRows);
const scenes=[];
const scene=(id,control,instance,operation,expected,actual,status,evidence,remaining='')=>scenes.push({id,control,instance,operation,expected,actual,status,evidence,remaining});
for(const item of native)scene('N-'+item.name,item.area==='update'?'独立更新窗口原生整场':'顶部/设置原生整场',item.name,item.condition,'最终marker且退出0',`exit=${item.exitCode}; marker=${item.markerPresent}; last=${item.lastCheckpoint}`,item.passed?'通过（原生受控整场）':'失败','evidence/step4/native/'+item.name+'/launch-result.json',item.passed?'仅限该夹具；不证明所有源码布局/原生生命周期稳定':'无可归因堆栈；保留失败包，定位创建/销毁/退出');
for(const [source,evidence] of browserInputs){const data=read(source);for(const test of data.results)scene('B-'+test.name,test.name,'production-React/memory-host',test.name,'脚本中的显式断言且无pageerror',JSON.stringify(test.data||{pageErrors:data.errors}),test.status==='passed'?'通过（组件替身）':'失败','evidence/step4/'+evidence,'非WinUI/非系统DPI；不替代每个真实业务控件');}
const nativeScenes=[
 ['W01-b','同一更新窗','50次调用Show；最小化后再打开','同HWND、聚焦、还原，下载无重复','50次复用、原生前台和还原断言通过','actual settings entry restores same HWND and worker 2'],
 ['W01-a-settings','设置更新入口','原生设置Updates实际按钮点击3次','恢复同一HWND与worker','3次断言通过','actual settings entry restores same HWND and worker 2'],
 ['W13-c','关闭设置','下载中CloseFromOwner，报告72%','设置销毁不取消更新，更新UI显示72%','两轮完整通过','closing settings does not cancel independent download'],
 ['W09-a','隐藏按钮','17%隐藏；后台Report68；恢复','隐藏不取消，恢复当前进度','隐藏与68%显示断言通过','hidden download survives and reopens with real session progress'],
 ['W08-b','系统关闭','下载中SendMessage WM_CLOSE；恢复83%','只隐藏不销毁或取消','两轮通过','WM_CLOSE hides without disposing'],
 ['W10-a','恢复','20轮隐藏/恢复','同一后台下载不重复','Downloads==1','20 native hide/reopen cycles preserve exactly one download'],
 ['W10-b','故障恢复','注入view失败，SmokeReloadSurface，Report86','会话不丢，86%显示','两轮断言通过','injected view failure and reload preserve background session'],
 ['W05-a','隐藏完成','隐藏中释放后端Gate','恢复ready且不自动安装','Installs==0','hidden completion becomes ready without installing'],
 ['W12-a-native','安装取消','打开安装确认，再继续留在应用','不调用安装器','Installs==0','cancel install confirmation does not launch'],
 ['W12-b-native','安装失败','明确确认安装，注入启动失败','一次调用；UI可恢复','Installs==1，install失败态','explicit install attempts once; injected launch failure remains retryable'],
 ['W13-stop','真正停止','下载中session.StopAsync','等待工作取消后不busy','断言通过，整场退出0','true exit waits for active worker cancellation']
];
for(const [id,control,operation,expected,actual,checkpoint] of nativeScenes){
 const passed=native.filter(r=>r.name.includes('clean-native')).every(r=>r.passed&&fs.readFileSync(path.join(out,'native',r.name,'report/result.txt'),'utf8').includes(checkpoint));
 scene(id,control,'isolated-update-HWND/session',operation,expected,actual,passed?'通过（原生受控）':'失败',updateNative,'后端为内存替身；不下载/安装真实包，故障恢复为诊断方法触发；非20次真实入口鼠标/全键盘/全DPI');
}
const step3Rows=csvParse(fs.readFileSync(path.join(__dirname,'step3-update-acceptance.csv'),'utf8').replace(/^\uFEFF/,''));
const nativeMapped=new Set(['W01-a','W01-b','W05-a','W05-b','W06-b','W07-a','W08-b','W09-a','W10-a','W10-b','W11-a','W12-b','W13-a','W13-c']);
const notRun=new Set(['W13-b','W14-c','W15-a','W15-b','W16-b','W17-a']);
const updatedRemaining={
 'W01-a':'实际设置入口3次在新包两场完整通过；实际顶部菜单和多窗口入口仍未验；旧包崩溃保留。',
 'W13-a':'新夹具StopAsync和整场退出0已两次通过；全主窗口协调退出/取消退出/并发关闭未验。',
 'W13-c':'本轮新构建受控条件两次通过；旧包失败保留，无根因证据，不声称已修复；其他原生整场仍崩溃。',
 'W16-b':'新包最小化恢复两场通过；系统菜单、拖动、原生缩放、全DPI和多显示器未验。',
 'W17-a':'默认未打开更新窗的前后资源采样已执行；下载/隐藏/已就绪和50轮后60秒回稳资源未验。'
};
for(const item of step3Rows){
 const id=item.id,base=id.split('-')[0],row=fullRows.find(r=>r.id===base);
 scene('S3-'+id,item.control,'expanded-step3-scenario',item.scenario,item.scenario,
  id==='W13-c'?'两轮新构建整场：设置入口3次，关闭设置后72%可见且下载仍为1；旧失败保留':notRun.has(id)?'当前未取得此完整场景证据':(row?.actual||'组件深色/减少动效/360px确认通过；原生未验'),
  notRun.has(id)?'未验证':nativeMapped.has(id)?'部分通过（原生受控）':'部分通过（组件/单元）',
  nativeMapped.has(id)?updateNative:'evidence/step4/browser/update.json; evidence/step4/unit-tests.json',
  updatedRemaining[id]||item.unverified_reason);
}
for(const [id,control,reason] of [
 ['GAP-top-entry','实际顶部更新菜单','新原生整场未到达顶部菜单；源码接线不能算实际点击'],
 ['GAP-dpi','系统100/125/150/200% DPI','只有CSS viewport等效布局；未改变系统设置/显示设备'],
 ['GAP-native-input','原生全部控件键盘/焦点/减少动效','组件键盘和媒体偏好通过，原生整场崩溃；不能推及真实业务实例'],
 ['GAP-native-latency','原生20输入可见帧时延','实际宿主未取得控件输入到显示/GPU帧证据；WM_NULL和rAF均不能替代'],
 ['GAP-real-exit','全主窗口最后关闭/多窗并发/退出取消','StopAsync和组件确认不是全应用协调退出证据'],
 ['GAP-trust-positive','可信签名正向更新夹具','未提供已授权可信签名客户端/更新包及匹配信任策略；禁止放宽门禁'],
 ['GAP-install','安装器/UAC/文件占用/覆盖迁移/回滚','无可信非生产安装夹具；未安装生产更新'],
 ['GAP-memory16','16GB实机','当前物理47.38GiB，不作16GB认证'],
 ['GAP-hidden-cost','更新下载/隐藏资源及50轮后60秒回稳','仅测未打开更新窗的诊断启动负载；未完成隐藏资源采样'],
 ['GAP-external','实际账号/市场/文件选择/背景业务','使用隔离测试数据；未逐业务实例执行外部操作']
])scene(id,control,'not-tested','按基线独立场景执行','取得实际控件/安全临时目标证据',reason,'未验证','evidence/step4/native-summary.json; STEP4.md',reason);
csvWrite('step4-scenes.csv',scenes);
const profiles={R01:'单次鼠标与状态',R02:'20次/50ms快速重复与反向切换',R03:'键盘与焦点归还',R04:'100/125/150/200%系统DPI和窄窗',R05:'应用动画和系统减少动效',R06:'50轮开关/过渡/旧回调',R07:'异常及恢复',R08:'同条件性能和输入到可见帧'};
csvWrite('step4-profile-gaps.csv',baseline.flatMap(item=>Object.entries(profiles).map(([profile,action])=>({id:item.id+'-'+profile,control_id:item.id,control:item.control,profile,operation:action,expected:item.acceptance,status:'未完整验证',reason:item.id.startsWith('W')?'部分受控场景见step4-scenes.csv；未覆盖全部状态/输入/物理实例':'原生整场崩溃，组件替身/旧证据不足以通过此业务实例的全部场景',evidence:'step4-acceptance.csv; step4-scenes.csv'}))));
write('acceptance-summary.json',{logicalControls:fullRows.length,uniqueIds:new Set(fullRows.map(r=>r.id)).size,fullControlPasses:0,controlStatuses:fullRows.reduce((a,r)=>(a[r.status]=(a[r.status]||0)+1,a),{}),scenes:scenes.length,sceneStatuses:scenes.reduce((a,r)=>(a[r.status]=(a[r.status]||0)+1,a),{}),profileRows:baseline.length*8,profileFullyVerified:0,nativePassed:native.filter(r=>r.passed).length,nativeFailed:native.filter(r=>!r.passed).length,warning:'Passing a scoped scene is not passing the whole logical control or workflow.'});
console.log(JSON.stringify({nativePassed:native.filter(r=>r.passed).length,nativeFailed:native.filter(r=>!r.passed).length,short:comparison(measurements.before,measurements.after),idle:comparison(measurements['before-idle'],measurements['after-idle']),controls:fullRows.length,scenes:scenes.length}));
