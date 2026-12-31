// Collect only allowlisted evidence. Never copy profiles, fixture executables,
// user payloads, complete native logs, crash dumps or environment variables.
const fs = require('node:fs'), path = require('node:path'), crypto = require('node:crypto'), cp = require('node:child_process');
const output = 'docs/ui-update-workflow/evidence/step3-round2';
fs.mkdirSync(output, {recursive:true});
const read = p => JSON.parse(fs.readFileSync(p, 'utf8').replace(/^\uFEFF/, ''));
const hash = p => crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
function write(p, value) { fs.mkdirSync(path.dirname(path.join(output,p)), {recursive:true}); fs.writeFileSync(path.join(output,p), JSON.stringify(value,null,2)+'\n'); }
function copy(source, target) { fs.mkdirSync(path.dirname(path.join(output,target)), {recursive:true}); fs.copyFileSync(source,path.join(output,target)); }
const shell = script => cp.execFileSync('powershell',['-NoProfile','-Command',script],{encoding:'utf8',maxBuffer:4*1024*1024}).replace(/^\uFEFF/,'').trim();
const native = [];
for (const name of fs.readdirSync('artifacts').filter(n=>n.startsWith('ui-step3-r2-')).sort()) {
 const base = 'artifacts/'+name;
 if (!fs.statSync(base).isDirectory() || !fs.existsSync(base+'/launch-result.json')) continue;
 const launch=read(base+'/launch-result.json'), report=fs.existsSync(base+'/report/result.txt')?fs.readFileSync(base+'/report/result.txt','utf8'):'';
 const passed=report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED')&&launch.exitCode===0;
 for(const file of ['launch-result.json','report/result.txt','report/checkpoints.txt','report/foreground.json','report/signed-fixture.json'])
  if(fs.existsSync(base+'/'+file))copy(base+'/'+file,'native/'+name+'/'+file);
 const log=base+'/local/logs/client.log', text=fs.existsSync(log)?fs.readFileSync(log,'utf8'):'';
 native.push({name,...launch,passed,markerPresent:report.includes('UPDATE_WINDOW_PASSED'),report:fs.existsSync(base+'/report/result.txt')?'evidence/step3-round2/native/'+name+'/report/result.txt':null,
  checkpoints:fs.existsSync(base+'/report/checkpoints.txt')?'evidence/step3-round2/native/'+name+'/report/checkpoints.txt':null,
  log:{sha256:fs.existsSync(log)?hash(log):null,nullReferenceEntries:(text.match(/System.NullReferenceException:/g)||[]).length,
   firstChanceEntries:(text.match(/\[ui-first-chance\]/g)||[]).length,
   limit:'Isolated SettingsService/MainWindow smoke omits CoreApp bootstrap; a passing marker is not a zero-error native log claim. Full logs are not submitted.'}});
}
write('native-summary.json',native);
for(const name of ['ui-step3-r2-signed-native1','ui-step3-r2-final-signed-direct','ui-step3-r2-final-main3','ui-step3-r2-final-exit3']) {
 const p='artifacts/'+name+'/report/ready.png'; if(fs.existsSync(p))copy(p,'screenshots/'+name+'-ready.png');
}
const counters = p => {const text=fs.readFileSync(p,'utf8');return Object.fromEntries([...text.match(/<Counters\b([^>]+)\/>/)[1].matchAll(/(\w+)="([^"]*)"/g)].map(m=>[m[1],Number(m[2])]));};
const tests=[['artifacts/ui-step3-round2-stop-before/stop-before.trx','stop-before.trx'],['artifacts/ui-step3-round2-focused/focused.trx','focused.trx'],['artifacts/ui-step3-r2-full-tests/round2-full.trx','round2-full.trx'],['artifacts/ui-step3-r2-final-tests/round2-final.trx','round2-final.trx'],['artifacts/ui-step3-r2-final2-tests/round2-final2.trx','round2-final2.trx']];
write('unit-tests.json',tests.map(([p,name])=>{copy(p,'tests/'+name);return {path:p,counters:counters(p),sha256:hash(p)};}));
if(counters(tests[0][0]).failed!==4||counters(tests.at(-1)[0]).passed!==732||counters(tests.at(-1)[0]).notExecuted!==0)throw Error('Unexpected red/final test counts');
copy('artifacts/ui-step3-browser-r2-final/result.json','browser/result.json');
const browser=read('artifacts/ui-step3-browser-r2-final/result.json');
if(browser.errors.length||browser.results.length!==9||browser.results.some(r=>r.status!=='passed'))throw Error('Browser regression failed');
write('kettu-browser-observation.json',{date:'2026-12-08',url:'http://127.0.0.1:5187/update-fixture.html?surface=update&scenario=ready',
 actions:['browser_navigate','Click 安装更新…','Escape','Inspect state/focus'],observed:{dialog:false,focused:'安装更新…',installs:0,phase:'ready'},
 scope:'Kettu browser, actual production React with explicit memory-host fixture. Not native HWND or actual installation.'});
const packages=['ui-step3-r2-fixture-v1','ui-step3-r2-fixture-v2','ui-step3-r2-fixture-v3','ui-step3-r2-fixture-v4','ui-step3-r2-standard-final'];
write('build-fingerprints.json',packages.map(name=>({name,files:['Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll','MRM.dll'].map(file=>({file,sha256:hash('artifacts/'+name+'/'+file)}))})));
write('build-logs.json',packages.map(name=>{const p='artifacts/'+name+'-build.log';return {package:name,path:p,sha256:hash(p),bytes:fs.statSync(p).size,fullLog:'Local only; not an installer/release deliverable.'};}));
const standard=fs.readFileSync('artifacts/ui-step3-r2-standard-final/Jinnangdai.Client.dll').toString('latin1');
const exclusion={package:'artifacts/ui-step3-r2-standard-final',method:'Clean Release Rebuild without diagnostic macro; metadata-name byte scan, not exhaustive IL certification.',
 types:Object.fromEntries(['UpdateWindowSmoke','TrustedUpdateWindowSmoke','HeroNativeSmoke','HeroSettingsSmoke'].map(n=>[n,!standard.includes(n)])),
 devHtmlAbsent:!fs.readdirSync('src-ui/dist').some(p=>/fixture/.test(p))};
write('standard-release-check.json',exclusion);if(Object.values(exclusion.types).some(v=>!v)||!exclusion.devHtmlAbsent)throw Error('Diagnostic leaked into production layout');
const inputs=['src-csharp/Jinnangdai.Core/Services/ClientUpdateSession.cs','src-csharp/Jinnangdai.Shell/Views/MainWindow.xaml.cs','src-csharp/Jinnangdai.Shell/Views/MainWindow.Smoke.cs','src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/TrustedUpdateWindowSmoke.cs','src-csharp/Jinnangdai.Shell/Updater/OverwriteUpdater.cs','src-csharp/Jinnangdai.Common/Installation/UpdatePackageTrust.cs','src-csharp/Jinnangdai.Tests/ClientUpdateSessionTests.cs','src-csharp/Jinnangdai.Tests/TrustedUpdateFixtureTests.cs','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','docs/ui-update-workflow/collect-step3-round2.cjs','docs/ui-update-workflow/verify-step3-round2.cjs'];
write('test-inputs.json',{parentCommit:cp.execFileSync('git',['rev-parse','HEAD'],{encoding:'utf8'}).trim(),files:inputs.map(p=>({path:p,sha256:hash(p)})),signedFixtures:JSON.parse(shell("$taskRows=@(foreach($taskFile in @('C:/Program Files/dotnet/dotnet.exe','C:/Program Files (x86)/Microsoft/EdgeWebView/Application/159.0.4402.43/msedgewebview2.exe')){$taskSig=Get-AuthenticodeSignature -LiteralPath $taskFile;[pscustomobject]@{path=$taskFile;sha256=(Get-FileHash -LiteralPath $taskFile -Algorithm SHA256).Hash;status=[string]$taskSig.Status;subject=$taskSig.SignerCertificate.Subject;thumbprint=$taskSig.SignerCertificate.Thumbprint}});ConvertTo-Json -InputObject $taskRows -Depth 4"))});
write('official-references.json',{date:'2026-12-08',version:'HeroUI3.2.8 / licensed Pro1.0.1 / inherited WindowsAppSDK1.7.260224002',
 inherited:['../official-references.json','../step3/official-references.json','../step2-round2/official-fix.json'],
 localExamples:['.heroui-docs/react/demos/cn/modal/controlled.tsx','.heroui-docs/react/demos/cn/progress-bar/indeterminate.tsx'],
 officialUrls:['https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.windowing.appwindow.closing?view=windows-app-sdk-1.7','https://learn.microsoft.com/en-us/windows/win32/api/wintrust/nf-wintrust-winverifytrust','https://learn.microsoft.com/en-us/windows/win32/api/wintrust/ns-wintrust-wintrust_data'],
 boundary:'Web search/open returned no text this round; do not claim fresh live-page content verification. Version-matched component examples and archived primary-source references were read locally. No new UI library, Pro template, license purchase or platform upgrade. Pro does not implement native lifecycle/signature/install security.'});
function csvRead(p) {const text=fs.readFileSync(p,'utf8').replace(/^\uFEFF/,'');let rows=[],row=[],v='',q=false;for(let i=0;i<text.length;i++){const c=text[i];if(c==='"'){if(q&&text[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}if(v||row.length){row.push(v);rows.push(row);}const h=rows.shift();return rows.map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]||''])));}
const overrides={
 'W01-a':['实际设置按钮3次；两个主窗口真实More菜单3次；恢复同一HWND/worker','跨进程和顶部50次实际输入未验'],
 'W02-b':['原50并发会话命令测试通过；两个原生主窗口顺序入口复用','两个主窗口同时下载命令竞争未验，不能用顺序入口代替'],
 'W04-b':['未知总量由浏览器/单元验证；已知总量167208字节在原生窗实际显示','未知总量的原生显示、速度精度和网络带宽环境未验'],
 'W05-a':['微软签名惰性字节夹具：真实下载/哈希/WinTrust/同公钥→原生ready，安装调用0','不是锦囊妙计发布者包；便携包完整正路径和真实安装未验'],
 'W05-b':['签名字节真实传输并恢复进度，隐藏完成后显示ready','HTTP响应在内存；真实网络、磁盘满、校验耗时分布未验'],
 'W06-a':['原生真实字节下载取消后partial清空，再下载校验成功；原有服务单元保留旧文件保护','HTTP为内存流，校验中取消时延未测'],
 'W09-a':['原生签名夹具隐藏时实际字节继续增加，worker数不增','内存HTTP，非生产网络，不保证进程退出后恢复'],
 'W10-a':['真实字节恢复到至少隐藏后当前百分比；隐藏完成到ready','保证仅限同应用会话；跨进程/崩溃后续传未实现'],
 'W13-a':['真实更新窗退出确认：取消保留两个主窗/worker，确认经生产桥接协调退出；待普通关闭对话框同时存在','未运行真实游戏业务/账号事务中的整体退出'],
 'W13-b':['两主窗真实WM_CLOSE；首窗异步清理受控挂起，次窗等待；成为最后窗后提示；取消继续；确认停止','清理等待使用测试gate控制，非长时间真实游戏I/O；全业务并发未穷举'],
 'W13-c':['当前包整场设置按钮3次恢复后CloseFromOwner；后台继续且整场退出0','原历史失败原样保留；无真实系统设置X/AltF4全部输入覆盖'],
 'W14-b':['真实Windows API：同公钥可信签名正向；另一可信嵌入签名公钥拒绝；篡改副本拒绝','仅现有微软样本，不是产品签名包；证书轮换/过期/撤销/离线组合未穷举'],
 'W16-b':['原生整场最小化/还原及现有HWND前台聚焦断言通过，新增等待激活settle','本轮一次立即前台断言失败并保留；原因未定。真实拖动/全DPI/多屏未验']
};
let rows=csvRead('docs/ui-update-workflow/step3-update-acceptance.csv').map(r=>({id:r.id,control:r.control,scenario:r.scenario,
 status:r.id==='W17-a'?'未验证（本轮未测性能）':'范围内部分已验证；整项未通过',
 verified_scope:overrides[r.id]?.[0]||'沿用对应本轮单元/9组浏览器/原生显式断言；不提升为所有输入与实例通过',
 evidence:'evidence/step3-round2/native-summary.json; evidence/step3-round2/unit-tests.json; evidence/step3-round2/browser/result.json',
 remaining:overrides[r.id]?.[1]||r.unverified_reason,historical_status:r.status,historical_remaining:r.unverified_reason}));
for(const [id,control,scenario,scope,remaining] of [
 ['W18-a','停止快照','idle/available/ready/failed停止','4项修复前全部失败、修复后全部stopped；通知一次且清除offer/安装资格','不是UI退出时延认证'],
 ['W18-b','退出等待','后端延迟响应取消','StopAsync等待后端gate释放；期间拒绝新命令；结束清除offer','真实磁盘/网络取消尾延迟未测'],
 ['W18-c','并发关闭/显式退出','普通关闭待确认时真正退出','两个真实主窗口、待关闭模态和更新窗；显式退出先停worker再关闭全部','非全部业务/窗口组合'],
 ['W14-d','可信正路径夹具','实际下载→SHA256→WinTrust→同SPKI→ready','单元和原生同公钥微软签名副本通过，实际字节完整；从不执行','不是产品安装包或生产发布者验证'],
 ['W14-e','签名负路径','不同可信发布者/篡改','两个样本先通过生产WinVerifyTrust策略，随后同公钥门禁拒绝；篡改副本哈希与签名拒绝','未验证密钥轮换、撤销缓存失效及全部证书组合']])
 rows.push({id,control,scenario,status:'已验证（仅所列条件）',verified_scope:scope,evidence:'evidence/step3-round2/native-summary.json; evidence/step3-round2/unit-tests.json',remaining,historical_status:'本轮新增',historical_remaining:''});
function csvWrite(p, rows) {const keys=Object.keys(rows[0]);fs.writeFileSync('docs/ui-update-workflow/'+p,'\uFEFF'+[keys,...rows.map(r=>keys.map(k=>r[k]))].map(r=>r.map(v=>'"'+String(v??'').replaceAll('"','""')+'"').join(',')).join('\r\n')+'\r\n');}
csvWrite('step3-round2-acceptance.csv',rows);
const snapshot=read('docs/ui-update-workflow/evidence/source-snapshot.json');
const mismatches=snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toUpperCase());
const status=cp.execFileSync('git',['-C',snapshot.root,'-c','core.quotepath=false','status','--short','--untracked-files=all'],{encoding:'utf8'}).trimEnd().split(/\r?\n/);
const processes=JSON.parse(shell('$taskRows=@(Get-CimInstance Win32_Process -Filter "Name=\'Jinnangdai.Client.exe\' OR Name=\'Jinnangdai.exe\'" | Where-Object {$_.ExecutablePath -like "*kettu-edesktopjinnangmia-5f3f066b*"} | Select-Object ProcessId,ExecutablePath);ConvertTo-Json -InputObject $taskRows -Depth 3'));
write('source-safety.json',{capturedAt:new Date().toISOString(),sourceRoot:snapshot.root,checkedSourceFiles:snapshot.sourceFiles.length,mismatches:mismatches.map(f=>f.path),sourceStatusEntries:status.length,sourceStatusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snapshot.status].sort()),remainingDiagnosticProcesses:processes});
if(mismatches.length||processes.length||JSON.stringify([...status].sort())!==JSON.stringify([...snapshot.status].sort()))throw Error('Original source/process safety failed');
write('counts.json',{nativeRuns:native.length,nativePassed:native.filter(n=>n.passed).length,nativeFailed:native.filter(n=>!n.passed).length,unitPassed:732,browserGroups:9,updateScenarios:rows.length,fullyAcceptedControls:0});
console.log(JSON.stringify(read(output+'/counts.json')));
