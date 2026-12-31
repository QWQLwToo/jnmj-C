const fs=require('node:fs'), path=require('node:path'), assert=require('node:assert/strict');
const {chromium}=require(process.env.PLAYWRIGHT_MODULE||'C:/Users/24670/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright');
const output=path.resolve('artifacts/ui-step3-browser-'+(process.argv[2]||'1'));
if(fs.existsSync(output))throw Error('Use fresh evidence name');fs.mkdirSync(output,{recursive:true});
(async()=>{
 const browser=await chromium.launch({headless:true,executablePath:process.env.CHROMIUM_EXE||'C:/Users/24670/AppData/Local/ms-playwright/chromium-1248/chrome-win64/chrome.exe'});
 const context=await browser.newContext({viewport:{width:680,height:760}});
 await context.route('**/brand.png',r=>r.fulfill({path:path.resolve('src-csharp/Jinnangdai.Assets/Images/LoadingLogo.png'),contentType:'image/png'}));
 const page=await context.newPage(), results=[],errors=[];page.on('pageerror',e=>errors.push(String(e)));page.setDefaultTimeout(5000);
 const button=name=>page.getByRole('button',{name,exact:true});
 const port=Number(process.env.UI_PORT||5187);
 const reset=async(s='')=>{await page.goto('http://127.0.0.1:'+port+'/update-fixture.html?surface=update&scenario='+s);await button('检查更新').waitFor();};
 const phase=async(value)=>page.waitForFunction(v=>window.__updateFixture.state.update.phase===v,value);
 const check=async(name,test)=>{try{await reset();await test();results.push({name,status:'passed'});}catch(e){results.push({name,status:'failed',error:String(e)});await page.screenshot({path:path.join(output,`failed-${results.length}.png`)});}console.log(name,results.at(-1).status);fs.writeFileSync(path.join(output,'partial.json'),JSON.stringify(results,null,2));};
 await check('rapid-check-single-command-and-busy-channel',async()=>{
   await button('检查更新').dblclick({delay:10});assert.equal(await page.evaluate(()=>window.__updateFixture.checks),1);
   assert.equal(await page.getByRole('button',{name:/稳定版/}).isDisabled(),true);await phase('available');
 });
 await check('check-failure-retry-and-channel-invalidation',async()=>{
   await page.evaluate(()=>window.__updateFixture.failCheck=true);await button('检查更新').click();await phase('failed');
   await page.evaluate(()=>window.__updateFixture.failCheck=false);await button('重试检查').click();await phase('available');
   await page.getByRole('button',{name:/稳定版/}).click();await page.getByRole('option',{name:'Beta 体验版',exact:true}).click();
   await phase('idle');assert.equal(await button('下载并校验').count(),0);
 });
 await check('hide-continue-and-restore-current-progress-host-double',async()=>{
   await reset('available');await button('下载并校验').click();await page.waitForFunction(()=>window.__updateFixture.state.update.progress>=20);
   await button('隐藏窗口，后台继续').click();const before=await page.evaluate(()=>window.__updateFixture.state.update.progress);
   await page.waitForTimeout(220);await page.evaluate(()=>window.__updateFixture.show());
   const after=await page.evaluate(()=>window.__updateFixture.state.update.progress);assert.ok(after>before);await phase('ready');
   assert.equal(await page.evaluate(()=>window.__updateFixture.installs),0);assert.equal(await page.getByRole('progressbar').getAttribute('aria-valuenow'),'100');
   await page.screenshot({path:path.join(output,'ready.png')});
 });
 await check('cancel-clean-retry-and-verification-failure',async()=>{
   await reset('available');await button('下载并校验').click();await button('取消下载').click();await phase('cancelled');
   await page.evaluate(()=>window.__updateFixture.failDownload=true);await button('重新下载并校验').click();await phase('failed');
   await page.evaluate(()=>window.__updateFixture.failDownload=false);await button('重新下载并校验').click();await phase('ready');
   assert.equal(await page.evaluate(()=>window.__updateFixture.downloads),3);
 });
 await check('unknown-length-progress-bytes-speed-and-keyboard',async()=>{
   await reset('available');
   await page.evaluate(()=>window.__updateFixture.set({phase:'downloading',indeterminate:true,bytes:81920,totalBytes:null,bytesPerSecond:40960,message:'总大小未知'}));
   assert.equal(await page.getByRole('progressbar').getAttribute('aria-valuenow'),null);
   assert.ok((await page.locator('.update-content').innerText()).includes('80.0 KiB'));
   assert.ok((await page.locator('.update-content').innerText()).includes('40.0 KiB/s'));
   await button('取消下载').focus();await page.keyboard.press('Space');await phase('cancelled');
 });
 await check('install-confirm-50-cycles-focus-and-no-side-effect',async()=>{
   await reset('ready');const install=button('安装更新…');
   for(let i=0;i<50;i++){
     await install.click();await page.getByRole('dialog').waitFor();assert.equal(await button('继续留在应用').evaluate(el=>el===document.activeElement),true);
     if(i%2)await page.keyboard.press('Escape');else await button('继续留在应用').click();
     await page.getByRole('dialog').waitFor({state:'detached'});await page.waitForFunction(()=>document.activeElement?.textContent==='安装更新…');
   }
   assert.equal(await page.evaluate(()=>window.__updateFixture.installs),0);
 });
 await check('explicit-install-launch-failure-retry-and-single-handoff',async()=>{
   await reset('ready');await page.evaluate(()=>window.__updateFixture.failInstall=true);
   await button('安装更新…').click();await button('确认安装并关闭应用').click();await phase('failed');
   await page.evaluate(()=>window.__updateFixture.failInstall=false);await button('重试安装').click();await button('确认安装并关闭应用').dblclick({delay:10});await phase('handed-off');
   assert.equal(await page.evaluate(()=>window.__updateFixture.installs),2);assert.equal(await button('检查更新').isDisabled(),true);
 });
 await check('escape-close-and-real-exit-are-distinct',async()=>{
   await page.keyboard.press('Escape');await button('隐藏更新窗口').click();assert.equal(await page.evaluate(()=>window.__updateFixture.hides),2);
   await button('退出应用…').click();await button('继续留在应用').click();assert.equal(await page.evaluate(()=>window.__updateFixture.exits),0);
   await button('退出应用…').click();await button('确认退出应用').click();await phase('stopped');assert.equal(await page.evaluate(()=>window.__updateFixture.exits),1);
 });
 await check('narrow-layout-theme-and-live-reduced-motion',async()=>{
   await reset('ready');await page.setViewportSize({width:360,height:640});await page.emulateMedia({reducedMotion:'reduce'});
   await page.evaluate(()=>{window.__updateFixture.state.theme='Dark';window.__updateFixture.emit();});
   await page.waitForFunction(()=>document.documentElement.dataset.reduceMotion==='true');
   assert.equal(await page.evaluate(()=>document.documentElement.classList.contains('dark')),true);
   assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),true);
   await button('安装更新…').click();assert.equal(await button('继续留在应用').isVisible(),true);
   await page.screenshot({path:path.join(output,'narrow-dark-confirm.png')});await page.keyboard.press('Escape');
 });
 fs.writeFileSync(path.join(output,'result.json'),JSON.stringify({environment:'Real production React component; controlled in-memory host double; no native HWND or real installer',results,errors},null,2));
 await browser.close();if(errors.length||results.some(r=>r.status==='failed'))process.exitCode=1;
})().catch(e=>{console.error(e);process.exitCode=1;});
