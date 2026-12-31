// Copy allowlisted evidence only. No binaries, profiles, user payloads, full logs,
// private certificate material, dumps or environment-variable snapshots.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process');
const base='docs/ui-update-workflow',out=base+'/evidence/step3-round4';fs.mkdirSync(out,{recursive:true});
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const git=(...args)=>cp.execFileSync('git',args,{encoding:'utf8'}).trimEnd();
const write=(p,v)=>{const f=out+'/'+p;fs.mkdirSync(path.dirname(f),{recursive:true});fs.writeFileSync(f,JSON.stringify(v,null,2)+'\n');};
const copied=[];
function copy(p,target){fs.mkdirSync(path.dirname(out+'/'+target),{recursive:true});fs.copyFileSync(p,out+'/'+target);copied.push({source:p,path:target,sha256:hash(p)});}
const native=[];
for(const name of fs.readdirSync('artifacts').filter(n=>n.startsWith('ui-step3-r4-')).sort()){
 const p='artifacts/'+name;if(!fs.existsSync(p+'/launch-result.json')&&!fs.existsSync(p+'/timeout-observation.json'))continue;
 const launch=read(p+(fs.existsSync(p+'/launch-result.json')?'/launch-result.json':'/timeout-observation.json')),report=fs.existsSync(p+'/report/result.txt')?fs.readFileSync(p+'/report/result.txt','utf8'):'';
 for(const f of ['launch-result.json','timeout-observation.json','exit-observation.json','report/result.txt','report/checkpoints.txt','report/foreground.json','report/foreground-preparation.json','report/terminal-state.json','report/close-command-awaiting.txt','report/close-command-resumed.txt','report/signed-fixture.json','report/settings-lifetime.json','report/system-menu-paths.json','report/menu-focus-trace.txt'])
  if(fs.existsSync(p+'/'+f))copy(p+'/'+f,'native/'+name+'/'+f);
 const log=p+'/local/logs/client.log',text=fs.existsSync(log)?fs.readFileSync(log,'utf8'):'';
 native.push({name,...launch,passed:launch.exitCode===0&&report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'),markerPresent:report.split(/\r?\n/).includes('UPDATE_WINDOW_PASSED'),reportPresent:!!report,
  clientSha256:hash(path.join(path.dirname(launch.binary),'Jinnangdai.Client.dll')),lastLines:report.trim().split(/\r?\n/).slice(-6),
  terminal:fs.existsSync(p+'/report/terminal-state.json')?read(p+'/report/terminal-state.json'):null,external:fs.existsSync(p+'/exit-observation.json')?read(p+'/exit-observation.json'):null,
  log:{sha256:fs.existsSync(log)?hash(log):null,nullReferenceEntries:(text.match(/System.NullReferenceException:/g)||[]).length,firstChanceEntries:(text.match(/\[ui-first-chance\]/g)||[]).length,
   scope:'Caught first-chance entries are not unhandled exceptions. smokeOnly omits game/CoreApp. Full log local only.'}});
}
write('native-summary.json',native);
write('native-matrix.json',{completed:false,cases:[],reason:'User asked to finish promptly. Final lifetime launcher was interrupted with Kettu foreground, retained as failure; nine-case matrix not started. No inherited pass substituted.'});
const menuName='ui-step4-supplement-step3-r4-final-menu';
const activity=native.filter(n=>n.name==='ui-step3-r4-settings-lifetime-final-direct').flatMap(n=>read('artifacts/'+n.name+'/report/system-menu-paths.json').map(x=>({...x,run:n.name})));
write('system-menu-summary.json',{sharedRecords:0,sharedReason:'New eighteen-path shared main/settings/update sweep not run before user requested closeout. Prior eighteen-path pass remains inherited only.',activeUpdateRecords:activity.length,total:activity.length,finalLauncherPassed:false,allDirectSingleEscapeClosed:activity.every(x=>x.observation.Closed&&x.observation.AfterFlags===0&&x.observation.EscapeDown===1&&x.observation.EscapeUp===1&&x.observation.CleanupEscapes===0),allDirectFocusRestored:activity.every(x=>x.focusRestored),method:'OS SendInput Alt+Space, one Escape down/up 50ms, 2s menu observation. Native original XAML Button vs WebView original DOM target.150%DPI only. Final launcher failed with foreground Kettu; not counted as a pass.'});
const trx='artifacts/ui-step3-r4-tests/round4.trx';copy(trx,'tests/round4.trx');
write('unit-tests.json',{path:trx,sha256:hash(trx),counters:Object.fromEntries([...fs.readFileSync(trx,'utf8').match(/<Counters\b([^>]+)\/>/)[1].matchAll(/(\w+)="([^"]*)"/g)].map(m=>[m[1],+m[2]])),
 signedTestsExplicitlyEnabled:true,scope:'Existing trusted Microsoft binaries only, inert data. Does not execute an update candidate or installer.'});
const packages=fs.readdirSync('artifacts').filter(n=>/^ui-step3-r4-(fixture(?:-.+)?|standard)$/.test(n)&&fs.existsSync('artifacts/'+n+'/Jinnangdai.Client.dll')).sort();
write('build-fingerprints.json',packages.map(name=>({name,files:['Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Core.dll','Jinnangdai.Resources.dll','MRM.dll'].map(file=>({file,sha256:hash('artifacts/'+name+'/'+file)}))})));
write('build-logs.json',packages.map(name=>({path:'artifacts/'+name+'-build.log',sha256:hash('artifacts/'+name+'-build.log'),scope:'Shell + Launcher clean Release Rebuild. Local unpacked layout, no signing/install/publication.'})));
for(const name of packages)if(fs.existsSync('artifacts/'+name+'/build-identity.json'))copy('artifacts/'+name+'/build-identity.json','builds/'+name+'.json');
const dll=fs.readFileSync('artifacts/ui-step3-r4-standard/Jinnangdai.Client.dll').toString('latin1');
write('standard-release-check.json',{package:'artifacts/ui-step3-r4-standard',freshRebuild:true,types:Object.fromEntries(['UpdateWindowSmoke','TrustedUpdateWindowSmoke','SystemMenuSmoke','SupplementalAcceptanceSmoke','HeroNativeSmoke','HeroSettingsSmoke'].map(n=>[n,!dll.includes(n)])),devHtmlAbsent:!fs.readdirSync('src-ui/dist').some(f=>/fixture/.test(f)),
 productionDiff:git('diff','bd45122','--','src-csharp',':(exclude)src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs',':(exclude)src-csharp/Jinnangdai.Shell/Helpers/SystemMenuSmoke.cs','src-ui','Directory.Build.props','version.props'),
 changedProductionFiles:git('diff','--name-only','bd45122','--','src-csharp',':(exclude)src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs',':(exclude)src-csharp/Jinnangdai.Shell/Helpers/SystemMenuSmoke.cs','src-ui','Directory.Build.props','version.props').split(/\r?\n/).filter(Boolean),
 method:'WindowDockController has a production focus repair; other modified C# files are wholly DEBUG || UPDATE_WINDOW_SMOKE guarded. Metadata-name byte scan not exhaustive IL certification. New standard package unmeasured; no performance approval.'});
const inherited=['STEP2-ROUND4.md','STEP3-ROUND3.md','STEP4-ROUND3.md','STEP4-SUPPLEMENT.md','step4-supplement-acceptance.csv','step4-supplement-profile-gaps.csv','step4-supplement-scenes.csv','evidence/step2-round4/lifecycle-comparison.json','evidence/step2-round4/system-menu-summary.json','evidence/step2-round4/component-summary.json','evidence/step2-round4/tests/first-failure.trx','evidence/step2-round4/tests/final.trx','evidence/step4-round3/performance.json','evidence/step4-supplement/comparison.json','evidence/step4-supplement/runs.json','evidence/step3-round3/native-summary.json'];
write('inherited-evidence.json',{files:inherited.map(p=>({path:base+'/'+p,sha256:hash(base+'/'+p)})),newPerformanceMeasurements:0,newReactRuns:0,
 reason:'This step repairs shared native focus restoration. Both this repair and the shared dock/settings fix from bd45122 are new versus old step4 performance. Old performance is historical only; new standard Release requires paired retest next step.',
 references:['evidence/official-references.json','evidence/step3/official-references.json','evidence/step2-round4/official-references.json'],
 versions:'HeroUI3.2.8/styles3.2.8, authorized Pro1.0.1, WinUI/.NET8/WebView2/React; no upgrade/purchase/new component.',
 officialBoundary:'Read local matching ProgressBar indeterminate example. No fresh live official-page/support-line assertion. Pro cannot supply native lifecycle/trust/install guarantees.',
 limitations:['47.38GiB comparison, not16GB; current150%DPI, not allDPI/multi-monitor','No product-publisher trusted nonproduction package or recoverable install target supplied','No real installation/UAC/locking/migration/rollback/restart or full certificate lifecycle combinations','Not all172 controls/business instances/keyboard/reduced-motion profiles verified','No current paired native20-sample visible-frame tail latency/5min real-game idle','Lifecycle+phase-cost evidence inherited only, not remeasured here','WindowsAppSDK1.7.260224002 support-line risk and independent review remain']});
function csvRead(p){const s=fs.readFileSync(p,'utf8').replace(/^\uFEFF/,'');let rows=[],row=[],v='',q=false;for(let i=0;i<s.length;i++){const c=s[i];if(c==='"'){if(q&&s[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}const h=rows.shift();return rows.map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]||''])));}
function csvWrite(p,rows){const h=Object.keys(rows[0]);fs.writeFileSync(base+'/'+p,'\uFEFF'+[h,...rows.map(r=>h.map(k=>r[k]))].map(r=>r.map(v=>'"'+String(v??'').replaceAll('"','""')+'"').join(',')).join('\r\n')+'\r\n');}
const controls=csvRead(base+'/step4-supplement-acceptance.csv').map(r=>({...r,historical_status:r.status}));
for(const r of controls){
 if(['T05','T33','T34','C01'].includes(r.id))Object.assign(r,{status:'部分已验证；整项未通过',actual:r.actual+'；第2步第4轮18菜单与100生命周期仅继承；本轮最终直启活动更新6路径通过，启动器因前台转Kettu未通过；本轮未重跑共享18路径及生命周期',evidence:r.evidence+'; STEP2-ROUND4.md; evidence/step2-round4/system-menu-summary.json; evidence/step2-round4/lifecycle-comparison.json; evidence/step3-round4/system-menu-summary.json',remaining:'原失败及本轮新失败保留；当前共享三窗18路径/启动器完整终态/当前标准包性能仍缺。'+r.remaining});
 if(['W01','W09','W10','W12','W13','W16'].includes(r.id))Object.assign(r,{actual:r.actual+'；本轮最终直启自然缓存到期/再开、活动更新6菜单路径及完整Closed+外部exit0通过；启动器未通过、九场未开始，所有失败保留',evidence:r.evidence+'; evidence/step3-round4/native-summary.json; step3-round4-scenes.csv',remaining:r.remaining+'；本轮启动器原焦点已恢复但前台转Kettu，整场未通过；当前同包直启/启动器九场配对未齐，用户要求尽快收尾后未继续前台补测。'});
}
csvWrite('step3-round4-acceptance.csv',controls);
const scenes=native.map(n=>({id:n.name,control:n.name.includes('lifetime')?'设置缓存与活动更新':'独立更新整场',instance:'versioned Release fixture, isolated root,150%DPI; see each binary SHA',operation:n.arguments,
 expected:'最终marker+exit0；主窗关闭还须真实Closed+进程外终态；lifetime场须自然expiry/新设置恢复同更新窗及6个菜单路径',
 actual:n.passed?'完整报告+exit0；详见同名checkpoints/terminal与可选lifetime/menu记录':'失败，未覆盖为通过：'+n.lastLines.join(' | '),status:n.passed?'通过（限明确断言）':n.timedOut?'失败（菜单焦点失败后诊断超时，强制清理）':n.lastLines.join(' ').includes('System menu or focus')?'失败（菜单焦点）':'失败（原生状态超时，原因未定）',
 evidence:'evidence/step3-round4/native/'+n.name+'/'+(n.timedOut?'timeout-observation.json':'launch-result.json')+'; evidence/step3-round4/native/'+n.name+'/report/result.txt; evidence/step3-round4/native-summary.json',remaining:'内存后端或惰性签名字节，不是真实生产网络/账号/安装；所有原失败保留；全场景仍未验'}));
csvWrite('step3-round4-scenes.csv',scenes);
const snapshot=read(base+'/evidence/source-snapshot.json');
const mismatches=snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toUpperCase()).map(f=>f.path);
const status=git('-C',snapshot.root,'-c','core.quotepath=false','status','--short','--untracked-files=all').split(/\r?\n/).filter(Boolean);
const ps='$taskRows=@(Get-CimInstance Win32_Process -Filter "Name=\'Jinnangdai.Client.exe\' OR Name=\'Jinnangdai.exe\'"|Where-Object {$_.ExecutablePath -like "*kettu-edesktopjinnangmia-5f3f066b*"}|Select-Object ProcessId,ExecutablePath);ConvertTo-Json -InputObject $taskRows -Depth 3';
const remaining=JSON.parse(cp.execFileSync('powershell',['-NoProfile','-Command',ps],{encoding:'utf8'}).replace(/^\uFEFF/,''));
const trustPaths=['src-csharp/Jinnangdai.Common/Installation/UpdatePackageTrust.cs','src-csharp/Jinnangdai.Core/Services/GitHubUpdateService.cs','src-csharp/Jinnangdai.Core/Services/ClientUpdateSession.cs','src-csharp/Jinnangdai.Shell/Updater','src-csharp/Jinnangdai.Shell/Helpers/ClientUpdateWindows.cs','src-csharp/Jinnangdai.Shell/Views/ClientUpdateWindow.cs'];
write('safety.json',{at:new Date().toISOString(),originalRoot:snapshot.root,checkedSourceFiles:snapshot.sourceFiles.length,mismatches,originalStatusEntries:status.length,originalStatusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snapshot.status].sort()),remainingDiagnosticProcesses:remaining,updateProductDiffFromPriorRound:git('diff','1ee2835','--',...trustPaths)});
const syntaxFiles=['Build-Step3Diagnostic.ps1','Run-UpdateWindowNative.ps1','Run-Step3Round3Native.ps1','Run-Step3Round4Final.ps1','Build-SupplementalDebug.ps1','Run-SupplementalNative.ps1'];
const syntaxCommand='$taskFiles=@('+syntaxFiles.map(f=>"'"+path.resolve(base,f).replaceAll("'","''")+"'").join(',')+');$taskRows=@(foreach($taskFile in $taskFiles){$taskTokens=$null;$taskErrors=$null;[void][System.Management.Automation.Language.Parser]::ParseFile($taskFile,[ref]$taskTokens,[ref]$taskErrors);@{path=$taskFile;errors=@($taskErrors|ForEach-Object{$_.Message})}});ConvertTo-Json -InputObject $taskRows -Depth 5';
write('powershell-syntax.json',JSON.parse(cp.execFileSync('powershell',['-NoProfile','-Command',syntaxCommand],{encoding:'utf8'}).replace(/^\uFEFF/,'')));
const inputs=['src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/SystemMenuSmoke.cs','src-csharp/Jinnangdai.Shell/Helpers/WindowDockController.cs','src-csharp/Jinnangdai.Shell/Views/SettingsWindow.HeroUI.cs','src-csharp/Jinnangdai.Shell/Views/SettingsWindow.xaml.cs','src-ui/src/WindowDock.tsx','docs/ui-update-workflow/Build-Step3Diagnostic.ps1','docs/ui-update-workflow/Run-UpdateWindowNative.ps1','docs/ui-update-workflow/Run-Step3Round4Final.ps1','docs/ui-update-workflow/collect-step3-round4.cjs','docs/ui-update-workflow/verify-step3-round4.cjs'];
write('inputs.json',{parentCommit:git('rev-parse','HEAD'),copied,files:inputs.map(p=>({path:p,sha256:hash(p)}))});
write('counts.json',{nativeRuns:native.length,nativePassed:native.filter(n=>n.passed).length,nativeFailed:native.filter(n=>!n.passed).length,finalMatrixRuns:0,finalLifetimeDirectPassed:true,finalLifetimeLauncherPassed:false,targetedPassed:native.filter(n=>n.name.includes('settings-lifetime')&&n.passed).length,logicalControls:controls.length,controlStatuses:Object.fromEntries([...new Set(controls.map(r=>r.status))].map(s=>[s,controls.filter(r=>r.status===s).length])),fullyAcceptedControls:0,scenes:scenes.length,newPerformanceMeasurements:0});
console.log(JSON.stringify(read(out+'/counts.json')));
