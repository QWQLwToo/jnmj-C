// Recomputable evidence only. Does not modify product data or the confirmed source directory.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process');
const output='docs/ui-update-workflow/evidence/step2';fs.mkdirSync(output,{recursive:true});
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const write=(p,data)=>fs.writeFileSync(path.join(output,p),JSON.stringify(data,null,2)+'\n');
const copy=(from,to)=>{fs.mkdirSync(path.dirname(path.join(output,to)),{recursive:true});fs.copyFileSync(from,path.join(output,to));};
const median=a=>{a=[...a].sort((a,b)=>a-b);return a.length%2?a[a.length>>1]:(a[a.length/2-1]+a[a.length/2])/2;};
const rank=(a,q)=>[...a].sort((a,b)=>a-b)[Math.max(0,Math.ceil(a.length*q)-1)];
function measure(name){
 const root='artifacts/'+name,environment=read(root+'/environment.json');copy(root+'/environment.json',`raw/${name}/environment.json`);
 const rounds=[];
 for(let n=1;n<=environment.rounds;n++){
  if(!fs.existsSync(`${root}/run-${n}/run.json`))break;
  const run=read(`${root}/run-${n}/run.json`),samples=read(`${root}/run-${n}/samples.json`);
  for(const file of ['run','samples'])copy(`${root}/run-${n}/${file}.json`,`raw/${name}/${file}-${n}.json`);
  if(fs.existsSync(`${root}/run-${n}/data/launcher-error.txt`))copy(`${root}/run-${n}/data/launcher-error.txt`,`raw/${name}/launcher-error-${n}.txt`);
  if(run.exitCode!==0&&fs.existsSync(`${root}/run-${n}/data/local/logs/client.log`))copy(`${root}/run-${n}/data/local/logs/client.log`,`raw/${name}/client-${n}.txt`);
  const steady=samples.filter(s=>s.elapsedMs>=10000&&s.elapsedMs<=samples.at(-1).elapsedMs-2000),probe=steady.filter(s=>typeof s.wmNullMs==='number');
  const cpuTime=steady.reduce((a,s)=>a+s.cpuDeltaMs,0),interval=steady.reduce((a,s)=>a+s.intervalMs,0);
  const late=steady.filter(s=>s.elapsedMs>=25000);
  rounds.push({round:n,passed:run.result?.passed??false,exitCode:run.exitCode,wallMs:run.wallMs,startupMs:run.result?.startupMs??null,sampleCount:samples.length,steadySamples:steady.length,
   measuredToMs:samples.at(-1).elapsedMs,processCountMedian:median(steady.map(s=>s.processCount)),privateMiBMedian:median(steady.map(s=>s.privateBytes/1048576)),workingSetMiBMedian:median(steady.map(s=>s.workingSetBytes/1048576)),
   privateMiBPeak:Math.max(...samples.map(s=>s.privateBytes/1048576)),workingSetMiBPeak:Math.max(...samples.map(s=>s.workingSetBytes/1048576)),
   cpuDeltaMs:cpuTime,cpuIntervalMs:interval,cpuOneCorePercent:100*cpuTime/interval,cpuMachinePercent:100*cpuTime/interval/environment.logicalProcessors,
   wmNullP50:median(probe.map(s=>s.wmNullMs)),wmNullP95:rank(probe.map(s=>s.wmNullMs),.95),unresponsive:probe.filter(s=>!s.responsive).length,
   after25Seconds:late.length?{samples:late.length,privateMiBMedian:median(late.map(s=>s.privateBytes/1048576)),processCountMedian:median(late.map(s=>s.processCount))}:null});
 }
 const comparable=rounds.length===environment.rounds&&rounds.every(r=>r.passed===true&&r.exitCode===0&&r.steadySamples>0);
 return {environment,rounds,completedRounds:rounds.length,comparable,acrossRoundMedians:comparable?Object.fromEntries(['startupMs','privateMiBMedian','workingSetMiBMedian','processCountMedian','cpuOneCorePercent'].map(k=>[k,median(rounds.map(r=>r[k]))])):null};
}
const measurements={};
for(const name of ['ui-step2-before','ui-step2-after','ui-step2-before-idle','ui-step2-after-idle','ui-step2-final','ui-step2-final-idle','ui-step2-verified','ui-step2-verified-idle','ui-step2-verified-retry','ui-step2-verified-retry-idle','ui-step2-before-recheck','ui-step2-preliminary-recheck','ui-step2-verified-clean','ui-step2-verified-clean-idle'])if(fs.existsSync(`artifacts/${name}/run-1/run.json`))measurements[name]=measure(name);
const before=measurements['ui-step2-before']?.acrossRoundMedians;
const finalMeasurement=['ui-step2-verified-clean','ui-step2-verified-retry','ui-step2-verified'].find(name=>measurements[name]?.comparable)||null;
const after=finalMeasurement?measurements[finalMeasurement].acrossRoundMedians:null;
const compare=after=>after?{privateDeltaMiB:after.privateMiBMedian-before.privateMiBMedian,privateDeltaPercent:100*(after.privateMiBMedian/before.privateMiBMedian-1),privateBudgetMiB:Math.max(30,before.privateMiBMedian*.05),cpuDeltaPercentagePoints:after.cpuOneCorePercent-before.cpuOneCorePercent,memoryPass:after.privateMiBMedian-before.privateMiBMedian<=Math.max(30,before.privateMiBMedian*.05),cpuPass:after.cpuOneCorePercent-before.cpuOneCorePercent<=.5}:null;
write('performance.json',{capturedAt:new Date().toISOString(),classification:'47.38 GiB comparison computer, exact imported Release source before vs modified Release after; diagnostic fixture with 250 ms heartbeat, NOT 16 GB hardware or real game idle',measurements,
 finalMeasurement,comparison:compare(after),preliminaryBoundedCacheComparison:compare(measurements['ui-step2-final']?.acrossRoundMedians),
 finalLimitations:finalMeasurement?['Two incremental-build package launches crashed with 0xc0000374 before a steady window. A successful clean rebuild does not establish their root cause or resolve failed native full-suite/OS tooltip acceptance.']:['Byte-matched incremental Release crashed with 0xc0000374 in both fresh-data attempts before a steady window; complete final 3x30s and 300s comparisons unavailable. Earlier bounded-cache measurements are preliminary only; do not transfer their pass/fail to the final package.']});
for(const name of ['before-1','before-2','after-1','after-2','after-3','after-4','after-5','after-6']){
 const root=`artifacts/ui-step2-browser-${name}`;
 if(fs.existsSync(root+'/results.json'))copy(root+'/results.json',`browser/${name}.json`);
}
for(const file of ['settings.png','settings-narrow.png','tabs-narrow.png'])if(fs.existsSync(`artifacts/ui-step2-browser-after-6/${file}`))copy(`artifacts/ui-step2-browser-after-6/${file}`,`browser/${file}`);
for(const name of ['native-2','native-3','native-4','native-5','native-6','tooltip-1','prepared-1','motion-1','before-native-test','native-clean']){
 const root=`artifacts/ui-step2-${name}`;
 for(const file of ['result.txt','checkpoints.txt','coverage-inventory.json'])if(fs.existsSync(`${root}/report/${file}`))copy(`${root}/report/${file}`,`native/${name}/${file}`);
 if(fs.existsSync(`${root}/launch-result.json`))copy(`${root}/launch-result.json`,`native/${name}/launch-result.json`);
}
for(const file of ['settings-general.png','settings-dark.png','settings-viewport.png','settings-accounts.png'])if(fs.existsSync(`artifacts/ui-step2-native-4/report/${file}`))copy(`artifacts/ui-step2-native-4/report/${file}`,`native/${file}`);
const trx=fs.existsSync('src-csharp/Jinnangdai.Tests/TestResults/ui-step2-clean.trx')?'src-csharp/Jinnangdai.Tests/TestResults/ui-step2-clean.trx':'src-csharp/Jinnangdai.Tests/TestResults/ui-step2-final.trx';
if(fs.existsSync(trx)){
 const text=fs.readFileSync(trx,'utf8'),counters=text.match(/<Counters[^>]+>/)?.[0],times=text.match(/<Times[^>]+>/)?.[0];
 const gateCases=[...text.matchAll(/<UnitTestResult\b[^>]*testName="([^"]*UiOperationGateTests[^"]*)"[^>]*>/g)].map(match=>({name:match[1],outcome:match[0].match(/outcome="([^"]+)"/)?.[1]}));
 write('unit-tests.json',{source:trx,counters,times,gateCases,sha256:crypto.createHash('sha256').update(text).digest('hex')});
}
write('build-logs.json',['ui-step2-before-build.log','ui-step2-after-build.log','ui-step2-final-build.log','ui-step2-verified-build.log','ui-step2-clean-build.log','ui-step2-clean-debug-build.log','ui-step2-debug-cache-build.log','ui-step2-before-native-build.log'].filter(name=>fs.existsSync('artifacts/'+name)).map(name=>{
 const bytes=fs.readFileSync('artifacts/'+name),content=bytes[0]===255&&bytes[1]===254?bytes.toString('utf16le'):bytes.toString('utf8');
 return {localPath:'artifacts/'+name,sha256:crypto.createHash('sha256').update(bytes).digest('hex'),tail:content.trimEnd().split(/\r?\n/).slice(-4)};
}));
const snapshot=read('docs/ui-update-workflow/evidence/source-snapshot.json');
const hashes=dir=>Object.fromEntries(['Jinnangdai.exe','Jinnangdai.Client.exe','Jinnangdai.Client.dll','Jinnangdai.Common.dll','Jinnangdai.Resources.dll'].filter(f=>fs.existsSync(path.join(dir,f))).map(f=>[f,crypto.createHash('sha256').update(fs.readFileSync(path.join(dir,f))).digest('hex')]));
write('build-fingerprints.json',{capturedAt:new Date().toISOString(),note:'Observed retained files after tests. Release measurement launch identities are separately pinned in each environment.json. Diagnostic builds are not installers or signed releases.',
 beforeRelease:hashes('artifacts/ui-step2-before-package'),intermediateRelease:hashes('artifacts/ui-step2-after-package'),boundedCacheFirstRelease:hashes('artifacts/ui-step2-final-package'),incrementalVerifiedRelease:hashes('artifacts/ui-step2-verified-package'),cleanRebuildRelease:hashes('artifacts/ui-step2-clean-package'),
 beforeDebug:hashes('artifacts/ui-step2-before-native/src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0'),afterDebug:hashes('src-csharp/Jinnangdai.Shell/bin/x64/Debug/net8.0-windows10.0.19041.0'),cleanDebug:hashes('artifacts/ui-step2-clean-debug-package')});
function packageDifference(left,right){
 const names=dir=>fs.readdirSync(dir,{recursive:true}).filter(file=>fs.statSync(path.join(dir,file)).isFile());
 const all=[...new Set([...names(left),...names(right)])].sort(),differences=[];
 const hash=file=>fs.existsSync(file)?crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex'):null;
 for(const file of all){const l=hash(path.join(left,file)),r=hash(path.join(right,file));if(l!==r)differences.push({file,leftSha256:l,rightSha256:r});}
 return {left,right,filesCompared:all.length,differences,note:'Binary differences only; no native fault root-cause attribution from hashes.'};
}
write('package-differences.json',[
 packageDifference('artifacts/ui-step2-final-package','artifacts/ui-step2-verified-package'),
 packageDifference('artifacts/ui-step2-verified-package','artifacts/ui-step2-clean-package')]);
write('generated-input-isolation.json',['src-csharp/Jinnangdai.Resources','artifacts/ui-step2-before-native/src-csharp/Jinnangdai.Resources'].map(dir=>{
 const manifest=readFileJson(dir+'/LoginBridge/bundle.json'),assembled=manifest.map(file=>fs.readFileSync(dir+'/LoginBridge/'+file,'utf8')).join(''),payload=fs.readFileSync(dir+'/Payload/unified-login.user.js','utf8');
 return {directory:dir,payloadIsJunction:fs.lstatSync(dir+'/Payload').isSymbolicLink(),generatedEqualsOwnSources:assembled===payload,sha256:crypto.createHash('sha256').update(payload).digest('hex'),lineEndings:payload.includes('\r\n')?'CRLF':'LF'};
}));
function readFileJson(file){return JSON.parse(fs.readFileSync(file,'utf8').replace(/^\uFEFF/,''));}
const syntax=cp.execFileSync('powershell',['-NoProfile','-Command',"@(Get-ChildItem -LiteralPath docs/ui-update-workflow -Filter *.ps1 | ForEach-Object { $taskParseTokens=$null; $taskParseErrors=$null; [void][System.Management.Automation.Language.Parser]::ParseFile($_.FullName,[ref]$taskParseTokens,[ref]$taskParseErrors); [pscustomobject]@{file=$_.Name;errors=@($taskParseErrors | ForEach-Object {$_.Message})} }) | ConvertTo-Json -Depth 4"],{encoding:'utf8'});
write('powershell-syntax.json',JSON.parse(syntax.replace(/^\uFEFF/,'')));
try {
 const events=cp.execFileSync('powershell',['-NoProfile','-Command',"Get-WinEvent -FilterHashtable @{LogName='Application';Id=1000;StartTime=(Get-Date).AddHours(-2)} -ErrorAction SilentlyContinue | Where-Object { $_.Message.Contains('Jinnangdai.Client.exe') -and $_.Message.Contains('kettu-edesktopjinnangmia-5f3f066b') } | Select-Object @{Name='time';Expression={$_.TimeCreated.ToString('o')}},Message | ConvertTo-Json -Depth 3"],{encoding:'utf8'});
 if(events.trim())write('native-crash-events.json',JSON.parse(events.replace(/^\uFEFF/,'')));
}catch(error){write('native-crash-events-error.json',{error:String(error)});}
const mismatches=snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||crypto.createHash('sha256').update(fs.readFileSync(path.join(snapshot.root,f.path))).digest('hex')!==f.sha256.toLowerCase());
const sourceStatus=cp.execFileSync('git',['-C',snapshot.root,'-c','core.quotepath=false','status','--short','--untracked-files=all'],{encoding:'utf8'}).trimEnd().split(/\r?\n/);
write('source-safety.json',{capturedAt:new Date().toISOString(),checkedSourceFiles:snapshot.sourceFiles.length,mismatches:mismatches.map(f=>f.path),sourceStatusEntries:sourceStatus.length,sourceStatusMatchesConfirmation:JSON.stringify([...sourceStatus].sort())===JSON.stringify([...snapshot.status].sort())});
console.log(JSON.stringify({measurements:Object.keys(measurements),comparison:before&&after?{before,after}:null,sourceMismatches:mismatches.length}));
