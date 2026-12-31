const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { chromium } = require(process.env.PLAYWRIGHT_MODULE || 'C:/Users/24670/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright');
const phase = process.argv[2] || 'after';
const port = Number(process.env.UI_PORT || (phase === 'before' ? 5174 : 5186));
const output = path.resolve(`artifacts/ui-step2-browser-${phase}-${process.argv[3] || '1'}`);
if (fs.existsSync(output)) throw Error('Use a fresh evidence name');
fs.mkdirSync(output,{recursive:true});
const results = [], errors = [];
const url = surface => `http://127.0.0.1:${port}/interaction-fixture.html?surface=${surface || 'settings'}`;
(async()=>{
 const browser=await chromium.launch({headless:true,executablePath:process.env.CHROMIUM_EXE || 'C:/Users/24670/AppData/Local/ms-playwright/chromium-1248/chrome-win64/chrome.exe'});
 const context=await browser.newContext({viewport:{width:1280,height:900},reducedMotion:'no-preference'});
 // The native host supplies this image at /brand.png; the dev host double serves the same asset.
 await context.route('**/brand.png', route=>route.fulfill({path:path.resolve('src-csharp/Jinnangdai.Assets/Images/LoadingLogo.png'),contentType:'image/png'}));
 const page=await context.newPage();
 page.setDefaultTimeout(5000);
 page.on('pageerror',e=>errors.push(String(e)));
 const reset=async(surface)=>{ await page.goto(url(surface)); await page.waitForFunction(()=>window.__fixture && document.querySelector('[aria-label="关闭窗口"]')); };
 const rapidClicks=async(locator,count)=>{
   await locator.scrollIntoViewIfNeeded();
   const box=await locator.boundingBox(),start=performance.now();
   for(let i=0;i<count;i++){
     const remaining=start+i*50-performance.now();
     if(remaining>0)await new Promise(resolve=>setTimeout(resolve,remaining));
     await page.mouse.click(box.x+box.width/2,box.y+box.height/2);
   }
   await page.waitForTimeout(100);
 };
 const check=async(name,fn)=>{ try{await reset(); const data=await fn(); results.push({name,status:'passed',data});}catch(e){results.push({name,status:'failed',error:String(e)});await page.screenshot({path:path.join(output,`failure-${results.length}.png`)});} fs.writeFileSync(path.join(output,'partial.json'),JSON.stringify(results,null,2)); console.log(name+': '+results.at(-1).status); };
 await check('single-caption-control-and-keyboard-focus',async()=>{
   assert.equal(await page.getByRole('button',{name:'关闭窗口',exact:true}).count(),1);
   await page.keyboard.press('Control+f');
   assert.equal(await page.getByRole('searchbox',{name:'搜索设置'}).evaluate(el=>el===document.activeElement),true);
   assert.equal(await page.evaluate(()=>!window.dispatchEvent(new KeyboardEvent('keydown',{altKey:true,code:'Space',key:' ',cancelable:true}))),false);
   assert.equal(await page.evaluate(()=>window.__fixture.messages.some(m=>m.action==='window.system-menu')),false);
 });
 await check('search-clear-escape-and-whitespace',async()=>{
   const input=page.getByLabel('搜索设置',{exact:true});
   await input.fill('不存在的设置');
   assert.equal(await page.locator('.setting-card').count(),0);
   await page.getByRole('button',{name:'清除设置搜索',exact:true}).click();
   assert.equal(await input.inputValue(),'');
   await input.fill('  '); assert.equal(await page.locator('.setting-card').count(),8);
   await input.press('Escape'); assert.equal(await input.inputValue(),'');
 });
 await check('switch-20-clicks-50ms-and-keyboard',async()=>{
   const toggle=page.getByRole('switch',{name:'隔离开关',exact:true});
   const prior=await page.evaluate(()=>window.__fixture.messages.length);
   const control=toggle.locator('xpath=ancestor::label').locator('.switch__control');
   await rapidClicks(control,20);
   assert.equal(await toggle.isChecked(),false);
   const changes=await page.evaluate(start=>window.__fixture.messages.slice(start).filter(m=>m.action==='control' && m.id==='switch'),prior);
   assert.equal(changes.length,20); changes.forEach((m,i)=>assert.equal(m.value,i%2===0));
   await toggle.focus();await page.keyboard.press('Space');assert.equal(await toggle.isChecked(),true);
   assert.equal(await page.getByRole('switch',{name:'禁用开关'}).isDisabled(),true);
   return {changes:changes.length,requestedIntervalMs:50,actualMessageGapsMs:changes.slice(1).map((m,i)=>m.at-changes[i].at)};
 });
 await check('select-number-slider-keyboard',async()=>{
   await page.getByRole('button',{name:'第一项 隔离选项',exact:true}).click();
   await page.getByRole('option',{name:'第二项',exact:true}).click();
   assert.equal(await page.evaluate(()=>window.__fixture.state.nodes[1].children[2].value),1);
   await page.locator('.shell-choice-popover').waitFor({state:'detached'});
   await page.waitForFunction(()=>document.activeElement?.getAttribute('aria-haspopup')==='listbox');
   const input=page.locator('.number-field__input');
   await input.fill('9999');await input.press('Tab'); assert.equal(await input.inputValue(),'150');
   await input.fill('');await input.press('Tab'); assert.equal(await input.inputValue(),'150');
   const slider=page.getByRole('slider',{name:'隔离滑块',exact:true});await slider.focus();await slider.press('ArrowRight');
   assert.equal(await slider.inputValue(),'101');
 });
 await check('select-60-reopen-escape-resize-focus-cycles',async()=>{
   const sizes=[];
   for(const width of [1280,683,480]){
     await page.setViewportSize({width,height:760});
     const trigger=page.locator('.setting-select [aria-haspopup=listbox]');
     for(let cycle=0;cycle<20;cycle++){
       await trigger.click();
       const popover=page.locator('.shell-choice-popover');await popover.waitFor();
       const rect=await popover.boundingBox();
       assert.ok(rect.x>=-1 && rect.x+rect.width<=width+1 && rect.y>=-1 && rect.y+rect.height<=761,JSON.stringify({width,cycle,rect}));
       assert.equal(await popover.evaluate(el=>el.scrollWidth>el.clientWidth+1),false);
       if(cycle%2) await page.keyboard.press('Escape');
       else await page.getByRole('option',{name:cycle%4?'第一项':'第二项',exact:true}).click();
       await popover.waitFor({state:'detached'});
       await page.waitForFunction(()=>document.activeElement?.getAttribute('aria-haspopup')==='listbox');
       assert.equal(await trigger.getAttribute('aria-expanded'),'false');
     }
     sizes.push({width,cycles:20,selectionAndEscape:true,focusReturned:true});
   }
   await page.setViewportSize({width:1280,height:900});
   return {sizes,realNativeDpi:false,physicalInputToFrame:false};
 });
 await check('modal-50-open-cancel-focus-cycles',async()=>{
   const button=page.getByRole('button',{name:'打开隔离确认',exact:true});
   for(let i=0;i<50;i++){
     await button.click(); await page.getByRole('dialog').waitFor();
     const cancel=page.locator('.modal__footer button').filter({hasText:'取消'});
     assert.equal(await cancel.evaluate(el=>el===document.activeElement),true);
     if(i%2) await page.keyboard.press('Escape'); else await cancel.click();
     await page.getByRole('dialog').waitFor({state:'detached'});
     await page.waitForFunction(()=>document.activeElement?.textContent==='打开隔离确认');
   }
   assert.equal(await page.locator('[role=dialog]').count(),0);return {cycles:50};
 });
 await check('nine-sections-rapid-roundtrip-and-terminal-lifecycle',async()=>{
   const sections=['界面与主题','账号与登录','游戏显示','脚本与插件','性能与诊断','隐私与权限','更新与关于','实验性功能','常规与启动'];
   for(const name of sections){await page.getByRole('row',{name,exact:true}).click();await page.getByRole('heading',{name,exact:true,level:1}).waitFor();}
   for(let i=0;i<20;i++){const name=i%2?'常规与启动':'界面与主题';await page.getByRole('row',{name,exact:true}).click();await page.waitForTimeout(50);}
   await page.getByRole('heading',{name:'常规与启动',level:1}).waitFor();
   for(let i=0;i<10;i++){await page.getByRole('button',{name:'运行终端',exact:true}).click();await page.locator('.terminal').waitFor();await page.getByRole('button',{name:'收起终端',exact:true}).first().click();await page.locator('.terminal').waitFor({state:'detached'});}
   return {sections:sections.length,rapidSwitches:20,terminalCycles:10};
 });
 await check('failure-visible-retry-and-busy-controls',async()=>{
   await page.evaluate(()=>window.__fixture.rejectNext=true);
   await page.getByRole('switch',{name:'隔离开关',exact:true}).locator('xpath=ancestor::label').locator('.switch__control').click();
   await page.getByText('保存失败；测试故障，可重试',{exact:true}).waitFor();
   await page.getByRole('button',{name:'重试保存'}).click();
   assert.equal(await page.getByRole('button',{name:'重试保存'}).isDisabled(),true);
   await page.evaluate(()=>window.__fixture.patch({busyAction:'plugin.install'}));
   await page.getByRole('row',{name:'账号与登录',exact:true}).click();
   assert.equal(await page.getByRole('button',{name:'登录',exact:true}).first().isDisabled(),true);
   await page.evaluate(()=>window.__fixture.patch({busyAction:null}));
   assert.equal(await page.getByRole('button',{name:'登录',exact:true}).first().isEnabled(),true);
 });
 await check('live-reduced-motion-and-app-motion-off',async()=>{
   await page.evaluate(()=>window.__fixture.patch({animations:false}));
   await page.waitForFunction(()=>document.documentElement.dataset.reduceMotion==='true');
   await page.evaluate(()=>window.__fixture.patch({animations:true}));
   await page.evaluate(()=>document.querySelector('h1').animate([{opacity:1},{opacity:.5}],{duration:5000,iterations:Infinity}));
   assert.ok(await page.evaluate(()=>document.getAnimations().some(animation=>animation.playState==='running')));
   await page.emulateMedia({reducedMotion:'reduce'});
   await page.waitForFunction(()=>document.documentElement.dataset.reduceMotion==='true');
   assert.equal(await page.evaluate(()=>document.getAnimations().filter(a=>a.playState==='running').length),0);
   await page.emulateMedia({reducedMotion:'no-preference'});
   await page.waitForFunction(()=>document.documentElement.dataset.reduceMotion==='false');
 });
 await check('settings-responsive-zoom-and-modal-fit',async()=>{
   const sizes=[];
   for(const width of [1280,1024,853,640,480]){
     await page.setViewportSize({width,height:900});await page.waitForTimeout(100);
     const geometry=await page.evaluate(()=>({width:innerWidth,documentWidth:document.documentElement.scrollWidth,mainWidth:document.querySelector('.settings-main').clientWidth}));
     assert.ok(geometry.documentWidth<=width+1,JSON.stringify(geometry));sizes.push(geometry);
   }
   await page.screenshot({path:path.join(output,'settings-narrow.png')});
   await page.getByRole('button',{name:'打开隔离确认',exact:true}).click();
   const modal=page.getByRole('dialog');await modal.waitFor();
   const bounds=await modal.boundingBox();assert.ok(bounds.x>=0 && bounds.x+bounds.width<=480+1);
   await modal.getByRole('button',{name:'Close',exact:true}).click();
   await modal.waitFor({state:'detached'});
   await page.waitForFunction(()=>document.activeElement?.textContent==='打开隔离确认');
   await page.setViewportSize({width:1280,height:900});return {sizes,method:'CSS viewport equivalents only; not OS DPI'};
 });
 await check('switch-visible-frame-latency-20-samples',async()=>{
   await page.evaluate(()=>{
     window.__timings=[];
     document.addEventListener('click',event=>{
       if(!event.target.closest('.switch'))return;
       const start=performance.now(),input=document.querySelector('[role=switch][aria-label="隔离开关"]'),before=input.checked;
       const check=()=>{if(input.checked===before){requestAnimationFrame(check);return;}requestAnimationFrame(()=>requestAnimationFrame(()=>window.__timings.push(performance.now()-start)));};
       requestAnimationFrame(check);
     },true);
   });
   const toggle=page.getByRole('switch',{name:'隔离开关',exact:true});
   const control=toggle.locator('xpath=ancestor::label').locator('.switch__control');
   for(let i=0;i<20;i++){await control.click();await page.waitForFunction(n=>window.__timings.length>=n,i+1);await page.waitForTimeout(50);}
   const samples=await page.evaluate(()=>window.__timings),sorted=[...samples].sort((a,b)=>a-b);
   return {samples,p50:sorted[9],p95:sorted[18],max:sorted[19],method:'captured click to changed checked state plus two requestAnimationFrame callbacks; browser fixture, not GPU presentation or native window latency'};
 });
 await check('tabs-keyboard-context-menu-mute-overflow',async()=>{
   await reset('tabs');
   await page.getByRole('tab').nth(1).click();
   assert.equal(await page.getByRole('tab').nth(1).getAttribute('aria-selected'),'true');
   await page.getByRole('tab').nth(1).focus();await page.keyboard.press('Shift+F10');
   assert.equal(await page.evaluate(()=>window.__fixture.state.openOverlayToken),'tab:tab-2');
   const mute=page.getByRole('button',{name:'静音此标签',exact:true});await mute.click();
   assert.equal(await page.getByRole('button',{name:'取消标签静音',exact:true}).getAttribute('aria-pressed'),'true');
   await rapidClicks(page.getByRole('button',{name:'新建标签 (Ctrl+T)',exact:true}),20);
   assert.equal(await page.getByRole('tab').count(),23);
   const sizes=[];
   for(const width of [1280,960,683,480]){await page.setViewportSize({width,height:900});await page.waitForTimeout(100);const g=await page.evaluate(()=>({width:innerWidth,scroll:document.documentElement.scrollWidth}));assert.ok(g.scroll<=width+1);sizes.push(g);}
   await page.screenshot({path:path.join(output,'tabs-narrow.png')});await page.setViewportSize({width:1280,height:900});return {sizes,added:20};
 });
 await check('tabs-shortcuts-repeat-guard-and-navigation-state',async()=>{
   await reset('tabs');
   await page.keyboard.down('Control');await page.keyboard.down('t');await page.keyboard.down('t');await page.keyboard.up('t');await page.keyboard.up('Control');
   await page.keyboard.press('Control+Shift+T');
   await page.keyboard.press('Alt+ArrowLeft');await page.keyboard.press('Alt+ArrowRight');
   const commands=await page.evaluate(()=>window.__fixture.messages);
   assert.equal(commands.filter(m=>m.action==='tabs.shortcut' && m.key==='t' && !m.shift).length,1);
   assert.equal(commands.filter(m=>m.action==='tabs.shortcut' && m.key==='t' && m.shift).length,1);
   assert.equal(commands.filter(m=>m.action==='dock.back').length,1);
   assert.equal(commands.filter(m=>m.action==='dock.forward').length,0);
   const forward=page.getByRole('button',{name:'前进 (Alt+→)',exact:true});
   assert.equal(await forward.isDisabled(),true);
   await page.evaluate(()=>window.__fixture.patch({canGoForward:true}));
   await page.keyboard.press('Alt+ArrowRight');
   assert.equal(await page.evaluate(()=>window.__fixture.messages.filter(m=>m.action==='dock.forward').length),1);
   return {method:'Bridge commands asserted; fixture does not navigate external pages'};
 });
 await page.goto(url());await page.waitForTimeout(300);await page.screenshot({path:path.join(output,'settings.png')});
 const report={capturedAt:new Date().toISOString(),phase,url:url(),browser:browser.version(),playwright:require('C:/Users/24670/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright/package.json').version,classification:'Browser component tests with explicit in-memory host double; not native WinUI integration, not OS DPI and not 16 GB hardware',results,errors};
 fs.writeFileSync(path.join(output,'results.json'),JSON.stringify(report,null,2));
 console.log(JSON.stringify({output,passed:results.filter(r=>r.status==='passed').length,failed:results.filter(r=>r.status==='failed').map(r=>({name:r.name,error:r.error})),errors}));
 await browser.close();
 if(phase!=='before' && (results.some(r=>r.status==='failed')||errors.length))process.exitCode=1;
})().catch(e=>{console.error(e);process.exitCode=1;});
