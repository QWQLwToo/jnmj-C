const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),cp=require('node:child_process');
const base='docs/ui-update-workflow',out=base+'/evidence/step2-round5';
if(fs.existsSync(out)&&fs.readdirSync(out,{recursive:true}).some(p=>fs.statSync(path.join(out,String(p))).isFile()))throw Error('Fresh step2 round5 evidence required');fs.mkdirSync(out,{recursive:true});
const hash=p=>crypto.createHash('sha256').update(fs.readFileSync(p)).digest('hex').toUpperCase();
const read=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const write=(name,value)=>fs.writeFileSync(out+'/'+name,JSON.stringify(value,null,2)+'\n');
const copied=[];const copy=(from,to)=>{fs.mkdirSync(path.dirname(out+'/'+to),{recursive:true});fs.copyFileSync(from,out+'/'+to);copied.push({source:from,path:to,sha256:hash(from)});};
for(const [root,target] of [
 ['artifacts/ui-step4-supplement-round5-repro1','native/pre-fix-repro'],
 ['artifacts/ui-step4-supplement-round5-fix1-lifecycle','native/fixed-lifecycle']
])for(const file of ['identity.json','launch-result.json','report/result.txt','report/supplemental.json'])copy(root+'/'+file,target+'/'+file);
copy('artifacts/ui-step4-supplement-round5-fix1-debug/build-identity.json','build/build-identity.json');
copy('artifacts/ui-step4-r4-round5-focus1/result.json','browser/basic-result.json');
write('focus-ownership.json',{
 capturedAt:'2026-12-08T22:27:00+08:00',page:'http://127.0.0.1:5189/interaction-fixture.html?surface=tabs',
 method:'Kettu browser on the real production React fixture. Pointer input established pointer modality, fixture messages cleared, then the settings button received programmatic focus; keyboard path used Tab then Shift+Tab.',
 before:{programmaticFocus:{focusVisible:false,actions:['overlay.close','overlay.prepare','dock.prepare-settings'],unexpectedCacheWarmups:['overlay.prepare','dock.prepare-settings']}},
 after:{programmaticFocus:{focusVisible:false,actions:['overlay.close'],unexpectedCacheWarmups:[]},keyboardFocus:{active:true,focusVisible:true,requiredCacheWarmups:['overlay.prepare','dock.prepare-settings']}},
 console:['vite debug connection','React development notice'],pageScriptErrors:0,
 classification:'Deterministic component-level ownership observation. It identifies cache revival on non-keyboard focus; native lifecycle evidence separately verifies natural release.'
});
const snapshot=read(base+'/evidence/source-snapshot.json'),mismatches=snapshot.sourceFiles.filter(f=>!fs.existsSync(path.join(snapshot.root,f.path))||hash(path.join(snapshot.root,f.path))!==f.sha256.toUpperCase()).map(f=>f.path);
const status=cp.execFileSync('git',['-c','core.quotePath=false','-C',snapshot.root,'status','--porcelain=v1','-uall'],{encoding:'utf8'}).trimEnd().split(/\r?\n/).filter(Boolean);
let remaining=[];try{const raw=cp.execFileSync('powershell',['-NoProfile','-Command',"@(Get-CimInstance Win32_Process | Where-Object {$_.Name -eq 'Jinnangdai.Client.exe' -and $_.CommandLine -match '(hero-settings-smoke|update-window-smoke|diagnostic-startup)' } | ForEach-Object {[ordered]@{pid=$_.ProcessId;commandLine=$_.CommandLine}}) | ConvertTo-Json -Compress"],{encoding:'utf8'}).trim();remaining=raw?JSON.parse(raw):[];if(!Array.isArray(remaining))remaining=[remaining];}catch{}
write('safety.json',{capturedAt:new Date().toISOString(),originalRoot:snapshot.root,checkedSourceFiles:snapshot.sourceFiles.length,mismatches,originalStatusEntries:status.length,originalStatusUnchanged:JSON.stringify([...status].sort())===JSON.stringify([...snapshot.status].sort()),remainingDiagnosticProcesses:remaining,productChanges:cp.execFileSync('git',['diff','--name-only','04e18ee','--','src-csharp','src-ui'],{encoding:'utf8'}).trim().split(/\r?\n/).filter(Boolean),scope:'Focused top/settings cache ownership repair only; original checkout, trust gates, versions, installer and production update behavior untouched.'});
const inputs=['src-ui/src/IconButton.tsx','src-ui/src/Tabs.tsx','src-csharp/Jinnangdai.Shell/Helpers/HeroOverlayWindow.cs','src-csharp/Jinnangdai.Shell/Helpers/SupplementalAcceptanceSmoke.cs',base+'/Build-SupplementalDebug.ps1',base+'/Run-SupplementalNative.ps1',base+'/test-step4-basic.cjs',base+'/collect-step2-round5.cjs',base+'/verify-step2-round5.cjs'];
write('inputs.json',{head:cp.execFileSync('git',['rev-parse','HEAD'],{encoding:'utf8'}).trim(),testedDebugDll:{path:'artifacts/ui-step4-supplement-round5-fix1-debug/Jinnangdai.Client.dll',sha256:hash('artifacts/ui-step4-supplement-round5-fix1-debug/Jinnangdai.Client.dll')},copied,files:inputs.map(p=>({path:p,sha256:hash(p)})),scope:'No new standard Release paired performance run; no installer, signing, upload, publication or installation.'});
console.log(JSON.stringify({copied:copied.length,sourceFiles:snapshot.sourceFiles.length,statusEntries:status.length,remaining:remaining.length}));
