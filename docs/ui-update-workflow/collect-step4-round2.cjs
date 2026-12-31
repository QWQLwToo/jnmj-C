// Evidence allowlist only. Never collect profiles, credentials, executables,
// user payloads, full client logs, process command lines or environment values.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process');
const base='docs/ui-update-workflow',out=base+'/evidence/step4-round2';
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const write=(p,v)=>{fs.mkdirSync(path.dirname(out+'/'+p),{recursive:true});fs.writeFileSync(out+'/'+p,JSON.stringify(v,null,2)+'\n');};
const copy=(p,to)=>{fs.mkdirSync(path.dirname(out+'/'+to),{recursive:true});fs.copyFileSync(p,out+'/'+to);};
const shell=s=>cp.execFileSync('powershell',['-NoProfile','-Command',s],{encoding:'utf8',maxBuffer:4*1024*1024}).replace(/^\uFEFF/,'').trim();
const median=a=>{a=[...a].sort((a,b)=>a-b);return a.length?a.length%2?a[a.length>>1]:(a[a.length/2-1]+a[a.length/2])/2:null;};
const percentile=(a,q)=>[...a].sort((a,b)=>a-b)[Math.max(0,Math.ceil(a.length*q)-1)]??null;
function csvRead(p){const s=fs.readFileSync(base+'/'+p,'utf8').replace(/^\uFEFF/,'');let rows=[],row=[],v='',q=false;for(let i=0;i<s.length;i++){const c=s[i];if(c==='"'){if(q&&s[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}if(v||row.length){row.push(v);rows.push(row);}const h=rows.shift();return rows.map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]||''])));}
function csvWrite(p,rows){const h=Object.keys(rows[0]);fs.writeFileSync(base+'/'+p,'\uFEFF'+[h,...rows.map(r=>h.map(k=>r[k]))].map(r=>r.map(v=>'"'+String(v??'').replaceAll('"','""')+'"').join(',')).join('\r\n')+'\r\n');}
const native=[];
for(const name of fs.readdirSync('artifacts').filter(n=>/^ui-step[23]-step4-r2-/.test(n)).sort()){
 const p='artifacts/'+name;if(!fs.statSync(p).isDirectory()||!fs.existsSync(p+'/launch-result.json'))continue;
 const launch=read(p+'/launch-result.json'),report=fs.existsSync(p+'/report/result.txt')?fs.readFileSync(p+'/report/result.txt','utf8'):'';
 const checkpoints=fs.existsSync(p+'/report/checkpoints.txt')?fs.readFileSync(p+'/report/checkpoints.txt','utf8'):'';
 for(const f of ['launch-result.json','report/result.txt','report/checkpoints.txt','report/foreground.json','report/signed-fixture.json','report/coverage-inventory.json'])if(fs.existsSync(p+'/'+f))copy(p+'/'+f,'native/'+name+'/'+f);
 const log=p+'/local/logs/client.log',text=fs.existsSync(log)?fs.readFileSync(log,'utf8'):'';
 const markerPresent=report.split(/\r?\n/).some(l=>/^(HERO_SETTINGS_PASSED|UPDATE_WINDOW_PASSED)$/.test(l));
 native.push({name,...launch,clientSha256:hash(path.join(path.dirname(launch.binary),'Jinnangdai.Client.dll')),markerPresent,passed:markerPresent&&launch.exitCode===0,
  reportPresent:!!report,checkpoints:checkpoints.trim().split(/\r?\n/).filter(Boolean).length,lastCheckpoint:checkpoints.trim().split(/\r?\n/).at(-1)||null,
  report:report?'evidence/step4-round2/native/'+name+'/report/result.txt':null,
  log:{sha256:fs.existsSync(log)?hash(log):null,nullReferenceEntries:(text.match(/System.NullReferenceException:/g)||[]).length,firstChanceEntries:(text.match(/\[ui-first-chance\]/g)||[]).length,
   firstChanceTypes:[...new Set([...text.matchAll(/\[ui-first-chance\][^\r\n]*?\[Info\] ([\w.]+):/g)].map(m=>m[1]))],missingIsolatedSettings:text.includes("Could not find file '")&&text.includes(name+"\\settings.json'"),
   dpi:[...new Set([...text.matchAll(/dpi=(\d+\.\d+)/g)].map(m=>m[1]))],
   closeEvents:text.split(/\r?\n/).filter(l=>/\[(navigation-close|operation)\]/.test(l)&&/确认关闭窗口|取消关闭窗口|正在取消该页面请求/.test(l)).map(l=>l.replace(/ \[pid=.*?\]/,'')),
   limit:'Diagnostic smokeOnly omits real game/CoreApp transactions. Caught first-chance entries do not establish unhandled errors; no zero-error-log claim.'}});
}
write('native-summary.json',native);
for(const [name,file] of [['ui-step2-step4-r2-direct','dock-tooltip.png'],['ui-step2-step4-r2-launcher','settings-general.png'],['ui-step3-step4-r2-signed','ready.png']])copy('artifacts/'+name+'/report/'+file,'screenshots/'+name+'-'+file);
const browserInputs=[['artifacts/ui-step2-browser-after-step4-r2/results.json','top-settings.json'],['artifacts/ui-step3-browser-step4-r2/result.json','update.json']];
const browser=browserInputs.map(([p,to])=>{copy(p,'browser/'+to);return read(p);});
if(browser.some(b=>b.errors.length||b.results.some(r=>r.status!=='passed')))throw Error('Component regression failed; preserve result and investigate.');
const trx='artifacts/ui-step4-r2-tests/step4-r2.trx',xml=fs.readFileSync(trx,'utf8');
const counters=Object.fromEntries([...xml.match(/<Counters\b([^>]+)\/>/)[1].matchAll(/(\w+)="([^"]*)"/g)].map(m=>[m[1],Number(m[2])]));
copy(trx,'tests/step4-r2.trx');write('unit-tests.json',{path:trx,sha256:hash(trx),counters,explicitTrustedInputs:true,scope:'732 tests including two opt-in Windows signed-data integrations; no fixture execution or real installation.'});
if(counters.passed!==732||counters.failed!==0||counters.notExecuted!==0)throw Error('Unexpected test outcome.');
write('kettu-browser-observation.json',{date:'2026-12-08',engine:'Kettu session browser',
 settings:{url:'http://127.0.0.1:5186/interaction-fixture.html?surface=settings',actions:['Open confirmation','Escape','Inspect focus'],dialog:false,focus:'打开隔离确认'},
 update:{url:'http://127.0.0.1:5187/update-fixture.html?surface=update&scenario=ready',actions:['Open install confirmation','Escape','Inspect state/focus'],dialog:false,focus:'安装更新…',installs:0,phase:'ready'},
 scope:'Actual production React with explicit memory-host data; not native HWND, OS DPI or real installation.',cleanup:'Own page closed; both own dev-server terminals stopped before performance sampling.'});
const perf='artifacts/ui-step4-round2-performance';
for(const f of ['identity.json','attempts.json'])copy(perf+'/'+f,'performance/'+f);
function measure(label){const p=perf+'/'+label,environment=read(p+'/environment.json');copy(p+'/environment.json','performance/'+label+'/environment.json');const rounds=[];
 for(let n=1;n<=environment.rounds;n++){
  const r=p+'/run-'+n,run=read(r+'/run.json'),samples=read(r+'/samples.json');for(const f of ['run.json','samples.json'])copy(r+'/'+f,'performance/'+label+'/run-'+n+'/'+f);
  const last=samples.at(-1).elapsedMs,steady=samples.filter(s=>s.elapsedMs>=10000&&s.elapsedMs<=last-2000),interval=steady.reduce((a,s)=>a+s.intervalMs,0),cpu=steady.reduce((a,s)=>a+s.cpuDeltaMs,0),roles={};
  for(const s of steady)for(const m of s.members||[]){const role=roles[m.role]??={cpuDeltaMs:0};role.cpuDeltaMs+=m.cpuDeltaMs||0;}
  for(const r of Object.values(roles))r.cpuOneCorePercent=100*r.cpuDeltaMs/interval;
  const probe=steady.filter(s=>typeof s.wmNullMs==='number');
  rounds.push({round:n,exitCode:run.exitCode,passed:run.result?.passed===true,startupMs:run.result?.startupMs,sampleCount:samples.length,steadySamples:steady.length,
   privateMiBMedian:median(steady.map(s=>s.privateBytes/1048576)),workingSetMiBMedian:median(steady.map(s=>s.workingSetBytes/1048576)),privateMiBPeak:Math.max(...samples.map(s=>s.privateBytes/1048576)),processCountMedian:median(steady.map(s=>s.processCount)),
   cpuDeltaMs:cpu,cpuIntervalMs:interval,cpuOneCorePercent:100*cpu/interval,roles,wmNullP50:median(probe.map(s=>s.wmNullMs)),wmNullP95:percentile(probe.map(s=>s.wmNullMs),.95),unresponsive:probe.filter(s=>!s.responsive).length});
 }
 const comparable=rounds.length===environment.rounds&&rounds.every(r=>r.passed&&r.exitCode===0&&r.steadySamples>0);
 return {environment,rounds,comparable,acrossRoundMedians:comparable?Object.fromEntries(['startupMs','privateMiBMedian','workingSetMiBMedian','processCountMedian','cpuOneCorePercent'].map(k=>[k,median(rounds.map(r=>r[k]))])):null};
}
const measurements=Object.fromEntries(['before','after','before-idle','after-idle'].map(l=>[l,measure(l)]));
function compare(a,b){if(!a.comparable||!b.comparable)return {comparable:false};const before=a.acrossRoundMedians,after=b.acrossRoundMedians,privateDeltaMiB=after.privateMiBMedian-before.privateMiBMedian,cpuDeltaPercentagePoints=after.cpuOneCorePercent-before.cpuOneCorePercent;return {comparable:true,before,after,privateDeltaMiB,privateDeltaPercent:100*(after.privateMiBMedian/before.privateMiBMedian-1),privateBudgetMiB:Math.max(30,before.privateMiBMedian*.05),memoryPass:privateDeltaMiB<=Math.max(30,before.privateMiBMedian*.05),cpuDeltaPercentagePoints,cpuPass:cpuDeltaPercentagePoints<=.5};}
write('performance.json',{measurements,shortComparison:compare(measurements.before,measurements.after),idleComparison:compare(measurements['before-idle'],measurements['after-idle']),
 historicalFailuresRetained:['../step4/performance.json','../step2-round2/performance.json'],componentLatency:browser[0].results.find(r=>r.name==='switch-visible-frame-latency-20-samples')?.data,
 classification:'Exact bf493f3 before vs current 359c283 standard Release; 47.38GiB comparable NOT16GB. Same heartbeat diagnostic workload, not true/game idle. WM_NULL and component two-rAF are not native input-to-visible-frame acceptance.',
 limitations:['No real idle workload.','No update-open/downloading/hidden resource comparison.','No 50 native lifecycle cycles plus 60s recovery.','No native per-control 20-sample input-to-visible-frame distributions.']});
const packages=['ui-step2-step4-r2-debug','ui-step3-r2-fixture-v4','ui-step3-r2-standard-final'];
write('build-fingerprints.json',packages.map(name=>({name,files:['Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll','MRM.dll'].map(file=>({file,sha256:hash('artifacts/'+name+'/'+file)}))})));
const inputs=['src-csharp/Jinnangdai.Shell/Jinnangdai.Shell.csproj','src-csharp/Jinnangdai.Shell/Helpers/HeroSettingsSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/HeroNativeSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/TrustedUpdateWindowSmoke.cs','src-csharp/Jinnangdai.Core/Services/ClientUpdateSession.cs','src-csharp/Jinnangdai.Shell/Views/MainWindow.xaml.cs','src-csharp/Jinnangdai.Shell/Views/MainWindow.Smoke.cs','src-ui/package.json','src-ui/dev/fixture.ts','src-ui/dev/update-fixture.ts','docs/ui-update-workflow/Measure-Baseline.ps1','docs/ui-update-workflow/Run-Step4Round2Performance.ps1','docs/ui-update-workflow/Run-NativeInteractions.ps1','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','docs/ui-update-workflow/test-interactions.cjs','docs/ui-update-workflow/test-update-window.cjs'];
write('test-inputs.json',{productCommit:cp.execFileSync('git',['rev-parse','359c283'],{encoding:'utf8'}).trim(),actualHead:cp.execFileSync('git',['rev-parse','HEAD'],{encoding:'utf8'}).trim(),files:inputs.map(p=>({path:p,sha256:hash(p)})),fixturePolicy:'Existing signed Microsoft files as inert data only; no certificate creation/import, trust-policy changes or installer execution.'});
const standard=fs.readFileSync('artifacts/ui-step3-r2-standard-final/Jinnangdai.Client.dll').toString('latin1');
write('standard-release-check.json',{package:'artifacts/ui-step3-r2-standard-final',retainedBytePinnedHandoff:true,freshBuildThisStep:false,types:Object.fromEntries(['UpdateWindowSmoke','TrustedUpdateWindowSmoke','HeroSettingsSmoke','HeroNativeSmoke'].map(n=>[n,!standard.includes(n)])),method:'Recomputed handoff fingerprints and metadata-name exclusion scan. Fresh Debug build this round; standard Release retained from current implementation commit, not rebuilt or signed here.'});
write('powershell-syntax.json',JSON.parse(shell("$taskTokens=$null;$taskErrors=$null;[void][Management.Automation.Language.Parser]::ParseFile((Resolve-Path 'docs/ui-update-workflow/Run-Step4Round2Performance.ps1'),[ref]$taskTokens,[ref]$taskErrors);[pscustomobject]@{file='Run-Step4Round2Performance.ps1';errors=@($taskErrors|ForEach-Object Message)}|ConvertTo-Json -Depth 4")));
const scenes=[];
const scene=(id,control,instance,operation,expected,actual,status,evidence,remaining='')=>scenes.push({id,control,instance,operation,expected,actual,status,evidence,remaining});
for(const n of native)scene('N-'+n.name,/step2/.test(n.name)?'顶部/设置原生整场':'独立更新窗原生整场',n.name,/signed/.test(n.name)?'受控签名字节下载/隐藏/恢复/取消/重试':/main/.test(n.name)?'设置及顶部入口、两主窗关闭/取消、下载恢复、最后主窗关闭':/exit/.test(n.name)?'两主窗/待决普通关闭时更新窗显式退出':'全套顶部设置原生断言','最终marker且退出0',`exit=${n.exitCode}; report=${n.reportPresent}; marker=${n.markerPresent}; last=${n.lastCheckpoint}`,n.passed?'通过（限本夹具）':'失败（最终取证未完成）','evidence/step4-round2/native/'+n.name+'/launch-result.json',n.passed?'不覆盖全部业务实例、输入、DPI和真实安装':'退出0不是崩溃证据；缺少最终状态断言，不得整场通过');
const topReport='evidence/step4-round2/native/ui-step2-step4-r2-direct/report/result.txt',updateReport='evidence/step4-round2/native/ui-step3-step4-r2-main-repeat/report/result.txt',signedReport='evidence/step4-round2/native/ui-step3-step4-r2-signed/report/result.txt';
const mainRows=[
 ['UI-tooltip','T40','真实绝对SendInput悬停/移出More三轮','显示独立提示HWND且移出释放','3轮显式断言，整场退出0','TOOLTIP real OS hover/leave cycle=3 passed'],
 ['UI-keyboard','T15/T31','Ctrl+Tab切换；Inline实际OS关闭','切换/关闭对应标签，Grouped布局恢复','原生键盘/鼠标断言','TABS Ctrl+Tab keyboard; Inline actual OS close; Grouped default restored'],
 ['UI-sections','S01','九分类逐页打开','九页均投影卡片且可导航','General到Experiments均有记录','SECTION Experiments'],
 ['UI-theme','settings theme','主题Select→dark','宿主保存主题并重渲染','明确持久化/深色断言','THEME Select -> native persistence -> dark rendering'],
 ['UI-viewport','viewport number/slider','键入87%再滑动88%','数值及持久化一致','87→88%及handles保存','VIEWPORT manual typed 87% -> slider 88% -> handles; persisted with saved time'],
 ['UI-stale','credential modal','提交陈旧确认ID，再取消当前模态','陈旧ID无效，凭据未清除','陈旧拒绝与当前取消已断言','DIALOG stale id ignored; active confirmation and fixture vault preserved'],
 ['UI-vault','credential search/paging','51条隔离凭据分页24→48、搜索空/恢复','不暴露秘密字段；分页和查询状态正确','明确分页/查询断言；无真实登录','VAULT 51 verified fixtures paged 24 -> 48; search empty/reset; secret fields excluded'],
 ['UI-plugin','plugin manage','打开管理确认并取消','保留脚本且焦点恢复范围可核查','隔离管理取消保留安装脚本','PLUGIN management actual HeroUI Modal; cancellation preserved installed script'],
 ['UI-terminal','terminal controls','600日志；暂停/恢复/错误过滤/搜索/清空；内嵌外置往返','日志有上限且终端保持同一任务','<=400及各控制断言','TERMINAL 600 log burst bounded <=400; pause/resume/error filter/query/clear verified'],
 ['UI-drag','T01','设置/主窗拖动、双击、上边缘缩放','只有空白区域拖动；最大化/还原；边缘改变尺寸','真实OS输入断言','RESIZE native top border: actual OS mouse resized while preserving bottom and width'],
 ['UI-narrow','T35/S sidebar','480/683/1366及反向窗口宽度切换','内容/菜单仍可达，Dock高度64DIP','真实150%DPI下多宽度断言，非各OS DPI','DOCK responsive 480'],
 ['UI-failure','loading/QR/web/popup','注入加载与扫码/网页/弹窗错误再重试/关闭','错误可见，旧回调拒绝并释放控制器','隔离控制器恢复断言，非真实授权','POPUP actual controller HeroUI loading/failure/retry/success/return; native fallback retained; close releases controller'],
 ['UI-lifetime','T33/settings/popups','预热、显示、加速到期、关闭重开','20s/30s配置与实际释放一致','加速timer与owner-close释放通过；非自然50轮','LIFETIME popup 30s expiry configured; actual timer and owner-close disposal passed']
];
const topText=fs.readFileSync(base+'/'+topReport,'utf8');
for(const [id,control,operation,expected,actual,needle] of mainRows)scene(id,control,'current Debug isolated HWND',operation,expected,actual,topText.includes(needle)?'通过（所列断言）':'未验证',topReport,'输入方法依断言：标明OS的为SendInput，其余CDP/DOM/桥接；不是全部控件R01–R08通过');
const updateRows=[
 ['UP-single','W01','50次Show及最小化再开','同HWND且前台激活/还原','single instance reopen 49'],
 ['UP-top','T39/W01','两主窗顶部More真实组件3次打开更新','同HWND/worker','actual top entry across main owners restores same HWND and worker 2'],
 ['UP-settings','W01/W13','设置实际更新按钮3次后销毁设置','同worker继续到72%','closing settings does not cancel independent download'],
 ['UP-close-cancel','W13','首主窗清理gate挂起，次窗WM_CLOSE等待，再取消最后窗关闭','重新判断最后窗口并确认；取消继续','cancel last-main close preserves current download and restored progress'],
 ['UP-hide','W09/W10','17%隐藏→68%恢复','显示当前会话不重复下载','hidden download survives and reopens with real session progress'],
 ['UP-wmclose','W08','下载中真实WM_CLOSE','隐藏不释放会话','WM_CLOSE hides without disposing'],
 ['UP-cycles','W10','20轮隐藏恢复','一个下载，状态不丢','20 native hide/reopen cycles preserve exactly one download'],
 ['UP-reload','W10','注入view failure→重载→86%','后台会话保持、真实当前状态','injected view failure and reload preserve background session'],
 ['UP-ready','W05','隐藏中释放下载gate','ready不自动安装','hidden completion becomes ready without installing'],
 ['UP-install-cancel','W12','ready打开安装确认再取消','安装调用0','cancel install confirmation does not launch'],
 ['UP-install-fail','W11/W15','显式确认安装，启动替身故障','一次调用且可恢复','explicit install attempts once; injected launch failure remains retryable'],
 ['UP-lastclose','W13','最后主窗下载忙碌时确认关闭','stopped且更新HWND销毁，再进程退出0','confirmed last-main close stops worker and destroys independent update HWND']
];
const updateText=fs.readFileSync(base+'/'+updateReport,'utf8');
for(const [id,control,operation,expected,needle] of updateRows)scene(id,control,'Release v4 controlled backend',operation,expected,needle,updateText.includes(needle)?(id==='UP-lastclose'?'部分通过；直启取证失败':'通过（所列断言）'):'未验证',updateReport,id==='UP-lastclose'?'同包直启2场缺最终报告；不能据单场启动器通过关闭缺陷':'真实HWND/React/bridge；下载/安装后台为替身，WM_CLOSE不是物理Alt+F4');
const signed=read('artifacts/ui-step3-step4-r2-signed/report/signed-fixture.json');
scene('UP-signed','W04/W05/W06/W09/W10/W14','existing dotnet.exe inert data','限速内存HTTP流；隐藏恢复；真实取消清partial；再下载校验到ready','真实字节继续、生产SHA256/WinTrust/同SPKI通过，不执行',JSON.stringify(signed),'通过（非产品签名包）',signedReport,'微软样本，不是锦囊妙计发布者/真实网络/安装正路径');
scene('UP-explicit-exit','W13','Release v4 coordinated-exit fixture','普通关闭待确认时新开第二主窗；更新窗退出先取消再确认','取消保留两个主窗/下载；确认先停止后销毁全部HWND',fs.readFileSync('artifacts/ui-step3-step4-r2-exit/report/result.txt','utf8'),'通过（限所列断言）','evidence/step4-round2/native/ui-step3-step4-r2-exit/report/result.txt','关闭清理为受控gate；并非全部游戏/账号事务组合或直启路径');
for(const [i,b] of browser.entries())for(const t of b.results)scene('B-'+t.name,t.name,'production React/memory-host',t.name,'脚本显式断言且无pageerror',JSON.stringify(t.data||{status:t.status}),t.status==='passed'?'通过（组件替身）':'失败','evidence/step4-round2/browser/'+browserInputs[i][1],'非原生输入、OS DPI或逐业务实例；重复20次与模态50轮仅限所列组件');
for(const r of csvRead('step3-round2-acceptance.csv'))scene('S3R2-'+r.id,r.control,'expanded update scenario',r.scenario,r.scenario,r.verified_scope,
 ['W13-a','W13-b','W18-c'].includes(r.id)?'部分验证；直启终态取证失败':r.id==='W17-a'?'未验证':r.status==='已验证（仅所列条件）'?'部分验证（本轮单元/受控原生）':'部分验证；整项未通过',
 'evidence/step4-round2/native-summary.json; evidence/step4-round2/unit-tests.json; '+r.evidence,
 r.id==='W17-a'?'当前标准包默认未打开更新窗的性能已测，但更新显示/隐藏/下载成本及回稳未测':r.remaining);
for(const [id,control,reason] of [
 ['GAP-dpi','100/125/200%OS DPI和多屏','当前真实150%DPI；CSS viewport不替代系统DPI，未更改用户显示配置'],
 ['GAP-native-latency','20样本真实反馈时延','只有少量原生桥接/窗口位置记录；无同钟输入到显示/GPU证据；WM_NULL/rAF不替代'],
 ['GAP-lifecycle','50原生生命周期＋60秒回稳','现有场景仅20更新隐藏恢复、加速到期和组件50确认，未测原生50＋60秒'],
 ['GAP-update-cost','更新显示/隐藏/下载成本','标准包默认未打开更新窗资源对照不覆盖更新各阶段'],
 ['GAP-idle','真实空闲与16GB','47.38GiB比较机；五分钟为诊断心跳负载，非真实游戏空闲或16GB实机'],
 ['GAP-install','安装正路径/UAC/占用/迁移/回滚','没有产品发布者可信非生产安装包及可恢复目标；没有执行任何候选二进制或生产安装'],
 ['GAP-business','每个动态账号/插件/渠道实例','隔离数据与内存HTTP；没有真实外部登录/权限操作；不得用共享组件替代业务实例'],
 ['GAP-native-motion','系统减少动效/键盘全实例','组件动态媒体偏好通过；没有原生每控件键盘与系统减少动效全覆盖']
])scene(id,control,'not tested','按基线独立取证','实际场景证据',reason,'未验证','STEP4-ROUND2.md',reason);
csvWrite('step4-round2-scenes.csv',scenes);
const baseline=csvRead('acceptance.csv'),previous=new Map(csvRead('step2-round2-acceptance.csv').map(r=>[r.id,r]));
const updateScope={W01:'50次管理器复用；设置按钮3次；两主窗真实顶部菜单3次；相同HWND/worker',W02:'原生UI检查/重试；组件双击检查只有一次；其他异常组合未验',W03:'组件渠道切换与忙碌禁用通过；原生全渠道未验',W04:'原生签名字节8192→16384，最终167208；恢复当前进度；未知长度仅组件',W05:'真实签名字节经生产门禁到ready；隐藏完成安装0调用',W06:'真实字节取消后partial清空，可重试到ready；耗时取消尾延迟未测',W07:'受控下载故障恢复；不同可信发布者及篡改拒绝单元通过；非全网络错误',W08:'真实WM_CLOSE隐藏，不释放会话；物理AltF4未输入',W09:'内存HTTP真实限速字节在隐藏HWND后增加；后台不取消',W10:'20轮隐藏恢复和86%重载保持worker；真实字节恢复不重启',W11:'ready需独立确认；显式确认一次故障替身调用；不执行候选',W12:'原生取消安装0调用；组件50轮确认取消/焦点通过',W13:'直启两场exit0无最终报告；启动器最后主窗及显式退出两场通过',W14:'真实SHA256/Windows可信签名/相同公钥正向，另一可信公钥与篡改拒绝；非产品发布者',W15:'原生安装启动故障替身；真实UAC/占用/迁移/回滚均未验'};
const accepted=baseline.map(item=>{const p=previous.get(item.id),update=item.id.startsWith('W'),failed=item.id==='W13';
 const partial=update||p.status.startsWith('部分')||item.id==='T39';
 return {id:item.id,region:item.region,control:item.control,instance:update?'isolated HWND/session; current Release v4':'current Debug native fixtures; not every business instance',
 operation:update?'对应S3R2/UP场景；完整操作见step4-round2-scenes.csv':'基线R01–R08逐实例；本轮只执行明确列出原生/组件断言',expected:item.acceptance,
 actual:item.id==='T39'?'两个主窗顶部真实More菜单3次复用同HWND/worker':update?updateScope[item.id]:partial?(p.verified_scope||'所列原生/组件断言通过；不推定全部状态'):'未因整场marker推定本控件有独立证据',
 status:failed?'失败/阻塞（直启终态取证）':partial?'部分已验证；整项未通过':'未验证',
 evidence:partial?'step4-round2-scenes.csv; evidence/step4-round2/native-summary.json; '+p.evidence:'step4-round2-profile-gaps.csv',
 historical_status:p.status,remaining:failed?'须在直启关闭/退出前后获得stopped、无worker、HWND释放与进程退出0证据；不能依赖销毁dispatcher后的续体':update?'见37条更新展开及R01–R08缺口；安装真实正路径、逐状态输入/缩放未验':p.remaining};
});
csvWrite('step4-round2-acceptance.csv',accepted);
csvWrite('step4-round2-profile-gaps.csv',csvRead('step2-round2-profile-gaps.csv').map(r=>({...r,status:'未完整验证',reason:r.profile==='R08'?'当前标准包同条件8场资源对照已测；逐控件可见帧/更新各阶段/50轮回稳仍未测':r.control_id==='W13'?'本轮直启两场终态取证失败；启动器和显式退出成功不能覆盖该路径':r.reason,evidence:'step4-round2-acceptance.csv; step4-round2-scenes.csv'})));
const snapshot=read(base+'/evidence/source-snapshot.json'),mismatches=snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toUpperCase());
const status=cp.execFileSync('git',['-C',snapshot.root,'-c','core.quotepath=false','status','--short','--untracked-files=all'],{encoding:'utf8'}).trimEnd().split(/\r?\n/);
const processes=JSON.parse(shell('$taskRows=@(Get-CimInstance Win32_Process -Filter "Name=\'Jinnangdai.Client.exe\' OR Name=\'Jinnangdai.exe\'" | Where-Object {$_.ExecutablePath -like "*kettu-edesktopjinnangmia-5f3f066b*"} | Select-Object ProcessId,ExecutablePath);ConvertTo-Json -InputObject $taskRows -Depth 3'));
const productDiff=cp.execFileSync('git',['diff','--name-only','359c283','--','src-ui','src-csharp'],{encoding:'utf8'}).trim();
write('source-safety.json',{capturedAt:new Date().toISOString(),sourceRoot:snapshot.root,checkedSourceFiles:snapshot.sourceFiles.length,mismatches:mismatches.map(f=>f.path),sourceStatusEntries:status.length,sourceStatusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snapshot.status].sort()),productDiffFromTestedCommit:productDiff,remainingDiagnosticProcesses:processes});
if(mismatches.length||processes.length||productDiff||JSON.stringify([...status].sort())!==JSON.stringify([...snapshot.status].sort()))throw Error('Source/process safety failure.');
write('counts.json',{logicalControls:accepted.length,uniqueControlIds:new Set(accepted.map(r=>r.id)).size,fullyPassedControls:0,controlStatuses:accepted.reduce((a,r)=>(a[r.status]=(a[r.status]||0)+1,a),{}),scenes:scenes.length,sceneStatuses:scenes.reduce((a,r)=>(a[r.status]=(a[r.status]||0)+1,a),{}),profileRows:baseline.length*8,fullyVerifiedProfiles:0,nativeRuns:native.length,nativePassed:native.filter(r=>r.passed).length,nativeFailed:native.filter(r=>!r.passed).length,unitPassed:counters.passed,browserGroups:browser.reduce((s,b)=>s+b.results.length,0)});
console.log(JSON.stringify({counts:read(out+'/counts.json'),short:compare(measurements.before,measurements.after),idle:compare(measurements['before-idle'],measurements['after-idle'])}));
