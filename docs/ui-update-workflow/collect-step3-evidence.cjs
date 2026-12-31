const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process');
const root=path.resolve(__dirname,'../..'), out=path.join(__dirname,'evidence/step3');fs.mkdirSync(out,{recursive:true});
const read=p=>JSON.parse(fs.readFileSync(path.join(root,p),'utf8').replace(/^\uFEFF/,''));
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex');
const write=(name,data)=>fs.writeFileSync(path.join(out,name),JSON.stringify(data,null,2)+'\n');
function copy(from,to){const target=path.join(out,to);fs.mkdirSync(path.dirname(target),{recursive:true});fs.copyFileSync(path.join(root,from),target);}
for(const n of [1,2,3])for(const file of ['result.json','ready.png','narrow-dark-confirm.png'])if(fs.existsSync(path.join(root,`artifacts/ui-step3-browser-${n}/${file}`)))copy(`artifacts/ui-step3-browser-${n}/${file}`,`browser/${n}/${file}`);
const nativeNames=['ui-step3-native-1','ui-step3-native-release-1','ui-step3-native-launcher-1','ui-step3-native-launcher-2','ui-step3-native-launcher-3','ui-step3-native-launcher-original-repeat','ui-step3-native-launcher-4','ui-step3-native-settings-1'];
for(const name of nativeNames){
 for(const file of ['launch-result.json','launcher-error.txt','report/checkpoints.txt','report/result.txt','report/ready.png'])if(fs.existsSync(path.join(root,`artifacts/${name}/${file}`)))copy(`artifacts/${name}/${file}`,`native/${name}/${file}`);
}
write('native-summary.json',nativeNames.filter(n=>fs.existsSync(path.join(root,'artifacts',n,'launch-result.json'))).map(name=>{
 const launch=read(`artifacts/${name}/launch-result.json`),result=path.join(root,'artifacts',name,'report/result.txt'),checkpoint=path.join(root,'artifacts',name,'report/checkpoints.txt');
 const text=fs.existsSync(result)?fs.readFileSync(result,'utf8'):'';
 return {name,...launch,passed:launch.exitCode===0&&text.includes('UPDATE_WINDOW_PASSED'),assertionMarker:text.includes('UPDATE_WINDOW_PASSED'),lastCheckpoint:fs.existsSync(checkpoint)?fs.readFileSync(checkpoint,'utf8').trim().split(/\r?\n/).at(-1):null};
}));
const events=cp.execFileSync('powershell',['-NoProfile','-Command',"[Console]::OutputEncoding=[Text.Encoding]::UTF8;$taskEvents=@(Get-WinEvent -FilterHashtable @{LogName='Application';Id=1000;StartTime=(Get-Date).Date} -ErrorAction SilentlyContinue | Where-Object {$_.Message -like '*kettu-edesktopjinnangmia-5f3f066b*' -and $_.Message -like '*ui-step3*'} | ForEach-Object {[pscustomobject]@{time=$_.TimeCreated.ToString('o');message=$_.Message}});ConvertTo-Json -InputObject $taskEvents -Depth 3"],{encoding:'utf8'});
write('native-crash-events.json',JSON.parse(events.replace(/^\uFEFF/,'')));
for(const file of ['environment.json','run-1/run.json','run-1/samples.json'])if(fs.existsSync(path.join(root,'artifacts/ui-step3-startup',file)))copy('artifacts/ui-step3-startup/'+file,'startup/'+file);
const trxPath=path.join(root,'artifacts/ui-step3-tests/step3-transfer.trx'),trx=fs.readFileSync(trxPath,'utf8');
copy('artifacts/ui-step3-tests/step3-transfer.trx','tests/step3-transfer.trx');
const attrs=text=>Object.fromEntries([...text.matchAll(/([\w]+)="([^"]*)"/g)].map(m=>[m[1],m[2]]));
write('unit-tests.json',{rawPath:path.relative(root,trxPath),sha256:hash(trxPath),counters:attrs(trx.match(/<Counters\b([^>]+)\/>/)[1]),
 updateTests:[...trx.matchAll(/<UnitTestResult\b([^>]+)>?/g)].map(m=>attrs(m[1])).filter(x=>/ClientUpdateSessionTests|UpdatePackageTrustTests|UpdateDownloadRecoveryTests/.test(x.testName)).map(x=>({name:x.testName,outcome:x.outcome,duration:x.duration}))});
const logNames=['ui-step3-debug-build.log','ui-step3-debug-retry.log','ui-step3-debug-final.log','ui-step3-release-diagnostic-build.log','ui-step3-final-package-build.log','ui-step3-window-fixture-package-build.log','ui-step3-window-fixture-package-2-build.log','ui-step3-window-fixture-package-3-build.log'];
write('build-logs.json',logNames.filter(n=>fs.existsSync(path.join(root,'artifacts',n))).map(n=>{
 const filename=path.join(root,'artifacts',n), buffer=fs.readFileSync(filename);let text=buffer.toString(buffer[0]===255&&buffer[1]===254?'utf16le':'utf8');
 if(text.includes('\uFFFD'))text=new TextDecoder('gb18030').decode(buffer);
 const errors=[...new Set(text.split(/\r?\n/).filter(l=>/error (CS|MSB)\d+/.test(l)))];
 return {path:'artifacts/'+n,sha256:hash(filename),bytes:buffer.length,errors,tail:text.trim().split(/\r?\n/).slice(-8)};
}));
const packages=['artifacts/ui-step3-final-package','artifacts/ui-step3-window-fixture-package','artifacts/ui-step3-window-fixture-package-2','artifacts/ui-step3-window-fixture-package-3'];
write('build-fingerprints.json',packages.filter(p=>fs.existsSync(path.join(root,p))).map(p=>({path:p,diagnosticSymbols:p.includes('window-fixture'),files:['Jinnangdai.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Resources.dll'].map(f=>({file:f,sha256:hash(path.join(root,p,f))}))})));
const snapshot=read('docs/ui-update-workflow/evidence/source-snapshot.json');
const mismatches=snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toLowerCase());
const status=cp.execFileSync('git',['-C',snapshot.root,'-c','core.quotepath=false','status','--short','--untracked-files=all'],{encoding:'utf8'}).trimEnd().split(/\r?\n/);
write('source-safety.json',{capturedAt:new Date().toISOString(),sourceRoot:snapshot.root,checkedFiles:snapshot.sourceFiles.length,mismatches:mismatches.map(x=>x.path),sourceStatusEntries:status.length,sourceStatusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snapshot.status].sort())});
const production=path.join(root,'src-ui/dist');const files=fs.readdirSync(path.join(production,'assets')).filter(f=>f.endsWith('.js'));
const fixtureLeaks=files.filter(f=>/__updateFixture|fixture-only\.exe|模拟安装已交接|injected launch denied/.test(fs.readFileSync(path.join(production,'assets',f),'utf8')));
const productionDll=fs.readFileSync(path.join(root,'artifacts/ui-step3-final-package/Jinnangdai.Client.dll')).toString('latin1');
const diagnosticTypeAbsent=!productionDll.includes('UpdateWindowSmoke');
write('production-fixture-check.json',{entry:'src-ui/index.html',checkedBundles:files.length,fixtureLeaks,diagnosticTypeAbsent,devEntriesAbsent:!fs.existsSync(path.join(production,'update-fixture.html'))&&!fs.existsSync(path.join(production,'interaction-fixture.html'))});
const syntax=cp.execFileSync('powershell',['-NoProfile','-Command',"$taskFiles=@('docs/ui-update-workflow/Build-Step3Diagnostic.ps1','docs/ui-update-workflow/Run-UpdateWindowNative.ps1'); $taskResult=@(foreach($taskFile in $taskFiles){$taskTokens=$null;$taskErrors=$null;[Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath $taskFile),[ref]$taskTokens,[ref]$taskErrors)|Out-Null;[pscustomobject]@{file=$taskFile;errors=@($taskErrors|ForEach-Object Message)}});ConvertTo-Json -InputObject $taskResult -Depth 4"],{cwd:root,encoding:'utf8'});
write('powershell-syntax.json',JSON.parse(syntax.replace(/^\uFEFF/,'')));
if(mismatches.length||!JSON.parse(fs.readFileSync(path.join(out,'source-safety.json'),'utf8')).sourceStatusUnchanged||fixtureLeaks.length||!diagnosticTypeAbsent)throw Error('Evidence safety failed');
console.log('Collected step3 evidence; source files unchanged, fixture absent from production.');
