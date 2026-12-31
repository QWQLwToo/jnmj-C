// Mechanical addendum. Historical checklists remain immutable.
const fs=require('node:fs');
const base='docs/ui-update-workflow',ev='evidence/step4-supplement';
function readCsv(file){const s=fs.readFileSync(base+'/'+file,'utf8').replace(/^\uFEFF/,'');let rows=[],row=[],v='',q=false;for(let i=0;i<s.length;i++){const c=s[i];if(c==='"'){if(q&&s[i+1]==='"'){v+='"';i++;}else q=!q;}else if(c===','&&!q){row.push(v);v='';}else if(c==='\n'&&!q){row.push(v.replace(/\r$/,''));rows.push(row);row=[];v='';}else v+=c;}const h=rows.shift();return rows.filter(r=>r.length===h.length).map(r=>Object.fromEntries(h.map((k,i)=>[k,r[i]])));}
function csv(file,rows){const h=Object.keys(rows[0]),quote=v=>'"'+String(v??'').replaceAll('"','""')+'"';fs.writeFileSync(base+'/'+file,[h,...rows.map(r=>h.map(k=>r[k]))].map(r=>r.map(quote).join(',')).join('\n')+'\n');}
const runs=JSON.parse(fs.readFileSync(base+'/'+ev+'/runs.json','utf8'));
const refs=r=>r.files.map(f=>ev+'/runs/'+r.name+'/'+f).filter(f=>!f.endsWith('samples.json')&&!f.endsWith('templates.json')).join('; ');
const menuRuns=runs.filter(r=>r.systemMenu?.shown&&!r.systemMenu.closedByEscape);
const lifecycle=runs.filter(r=>r.identity.mode==='lifecycle'&&r.launch.passed);
const update=runs.find(r=>r.identity.mode==='update'&&r.launch.passed);
const lifecycleResource=JSON.parse(fs.readFileSync(base+'/'+ev+'/lifecycle-comparison.json','utf8'));
const controls=readCsv('step4-round3-acceptance.csv');
for(const r of controls){r.instance+='; supplemental isolated native fixtures, not every business instance';r.evidence+='; STEP4-SUPPLEMENT.md';}
function append(id,actual,remaining,evidence,status){const r=controls.find(r=>r.id===id);r.actual+='；补测：'+actual;r.remaining=remaining;r.evidence+='; '+evidence;if(status)r.status=status;}
if(menuRuns.length)append('T05','受控前后包Alt+Space进入GUI菜单模式；单次Escape已送达但2秒后flags仍12，再一次Escape后0','需实施修复并复测：单次Escape退菜单并归还焦点；排查原生默认与WebView桥接重复打开，不能直接据此认定根因',ev+'/runs.json','失败（单次Escape未关闭菜单）');
if(lifecycle.length){const text=lifecycle.map(r=>r.cycles.length+'轮/'+r.sections.length+'分类/exit0').join('；');
 for(const id of ['T33','T34','C01',...Array.from({length:9},(_,i)=>'C'+String(i+2).padStart(2,'0'))])append(id,text+'；每轮重复打开5次，Enter切页、Tab3次、关闭后owner/Core释放；自然预热到期和60s恢复','仅这些操作有新证据；控件清点/Tab3不是每个业务控件的键盘验收；OS键盘、全部DPI、全业务实例仍未完整验证；内存回稳以阶段数据单列，不由释放断言推定',lifecycle.map(r=>ev+'/runs/'+r.name+'/report/supplemental.json').join('; '));
}
for(const m of lifecycleResource.filter(r=>!r.warmMemoryWithinTolerance))for(const id of ['T33','T34','C01'])append(id,'同进程第二组50轮后自然60秒恢复Private '+m.firstWarmRecovery.privateMiB.toFixed(2)+'→'+m.secondWarmRecovery.privateMiB.toFixed(2)+'MiB，增长'+m.warmPrivateDeltaMiB.toFixed(2)+'MiB超过容差'+m.toleranceMiB.toFixed(2)+'MiB','功能关闭释放断言通过，但资源回稳门槛失败；需排查重复开关保留与原生/托管缓存，修复后同法复测，不直接断言泄漏根因',ev+'/lifecycle-comparison.json','失败（暖恢复内存增量超限）');
if(update)for(const id of ['W04','W05','W06','W09','W10'])append(id,'真实签名字节流可见/下载/隐藏/恢复/取消各30s，隐藏字节继续增长，同一HWND与单下载，取消清理partial，安装0','本次签名字节仅微软dotnet惰性数据，不是产品发布者包；完整安装、UAC、占用、迁移、回滚及所有输入组合仍未验证',ev+'/runs/'+update.name+'/report/phases.json');
const paired=runs.filter(r=>r.feedback?.passed&&r.feedback.samples===20);
if(paired.length)append('T32','20次OS鼠标输入至桌面图标像素反馈逐次独立DOM确认；比较资格与完整/异常终态分别见comparison及partial-observations','仅全局静音一种控件与本机桌面观察；终态异常的整场仍失败；不是每个控件、ETW/GPU呈现或16GB认证',ev+'/comparison.json; '+ev+'/partial-observations.json');
csv('step4-supplement-acceptance.csv',controls);
const profiles=readCsv('step4-round3-profile-gaps.csv');
for(const r of profiles){r.evidence+='; step4-supplement-acceptance.csv';if(r.id==='T05-R03'&&menuRuns.length){r.status='失败';r.reason='单次Escape后GUI菜单模式仍在，第二次才退出；见补测复现，须返修。';}else if(['T33','T34','C01'].includes(r.control_id)&&r.profile==='R06'){r.reason+='；补测50/100轮限定生命周期和自然到期已执行，详见阶段数据；其他实例和旧回调仍不推定通过。';}}
csv('step4-supplement-profile-gaps.csv',profiles);
const scenes=[];
for(const m of lifecycleResource)scenes.push({id:'S-MEMORY-'+m.name,control:'T33/T34/C01',instance:m.name,operation:'同进程两组50轮，各等自然60s，比较末20秒排除末2秒的进程组Private中位，不GC/Trim',expected:'暖恢复不随轮次持续增长，增量<=max(30MiB,5%)',actual:JSON.stringify(m),status:m.warmMemoryWithinTolerance?'通过（本次限定比较）':'失败',evidence:ev+'/lifecycle-comparison.json; '+ev+'/runs/'+m.name+'/samples.json',remaining:'需排查保留/缓存并复测；单次超门槛不是已证明泄漏根因；冷暖差与WS同时保留'});
for(const r of runs){scenes.push({id:'S-'+r.name,control:r.identity.mode,instance:r.name,operation:'按隔离运行器及相应驱动执行；完整参数/包SHA见identity',expected:'相应断言全部通过，完整报告且退出0；不得将缺报告、探针拒绝输入视为通过',actual:'exit='+r.launch.exitCode+'; wholePassed='+r.launch.passed+'; cycles='+r.cycles.length+'; feedbackSamples='+(r.feedback?.samples||0)+'; '+(r.driver?.error||'').slice(0,250),status:r.launch.passed?'通过（仅本夹具范围）':'失败（整场；区分产品断言与工具失败）',evidence:refs(r),remaining:'完整业务、16GB、全部DPI、产品签名与实际安装仍未验证；子项可有独立通过证据，整场不改为通过'});
 if(r.systemMenu)scenes.push({id:'S-MENU-'+r.name,control:'T05',instance:r.name,operation:'OS SendInput Alt+Space，Escape按住50ms，等2秒，再必要时额外Escape清理',expected:'菜单打开且单次Escape关闭，GUI菜单flag清零并恢复可操作',actual:JSON.stringify(r.systemMenu),status:r.systemMenu.shown&&r.systemMenu.closedByEscape?'通过（限该场）':'失败',evidence:ev+'/runs/'+r.name+'/report/system-menu.json',remaining:'根因未用堆栈或命令计数证实；需实际菜单/重复快捷键/焦点复测'});
 for(const c of r.cycles)scenes.push({id:'S-CYCLE-'+r.name+'-'+c.series+'-'+c.cycle,control:'T33/T34/C01/C02–C10',instance:r.name+'/'+c.series+'/'+c.cycle,operation:'更多菜单打开/释放；设置入口打开，5×50ms重复；焦点行Enter切分类、Tab3；caption关闭',expected:'相同settings所有者；分类正确、焦点留在DOM；Closed、owner/Core释放',actual:JSON.stringify(c),status:c.closed&&c.surfaceReleased?'通过（限定子场景）':'失败',evidence:ev+'/runs/'+r.name+'/report/supplemental.json',remaining:'CDP键盘不是OS输入；不因控件清点或3次Tab推定每个控件通过'});
}
scenes.push({id:'S-TRUST-INSTALL-GAP',control:'W11/W12/W14/W15',instance:'product publisher / isolated installation',operation:'只读检查现有客户端签名与任务内候选；不索取私钥、不执行安装',expected:'产品可信签名非生产包及可覆盖/可恢复目标，完整性和同公钥门禁保持',actual:'当前标准客户端未签名；没有用户提供的产品签名测试包/隔离目标。微软已签名惰性字节不替代它。',status:'未验证',evidence:'STEP4-SUPPLEMENT.md; '+ev+'/inputs.json',remaining:'提供真实产品测试包与明确目标后才可做安装/UAC/占用/回滚；不安装生产更新、不导入测试根证书'});
csv('step4-supplement-scenes.csv',scenes);
const counts={logicalControls:controls.length,partialControls:controls.filter(r=>r.status==='部分已验证；整项未通过').length,unverifiedControls:controls.filter(r=>r.status==='未验证').length,failedControls:controls.filter(r=>r.status.startsWith('失败')).length,fullyAcceptedControls:0,profiles:profiles.length,scenes:scenes.length,runs:runs.length,wholePassedRuns:runs.filter(r=>r.launch.passed).length,lifecycleCycles:lifecycle.reduce((n,r)=>n+r.cycles.length,0),menuFailures:menuRuns.length};
fs.writeFileSync(base+'/'+ev+'/counts.json',JSON.stringify(counts,null,2)+'\n');console.log(JSON.stringify(counts));
