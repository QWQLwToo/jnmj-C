// User-approved reduced smoke scope. Real React + explicit in-memory host double.
const fs=require('node:fs'),assert=require('node:assert/strict'),path=require('node:path');
const {chromium}=require('C:/Users/24670/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright');
const output='artifacts/ui-step4-r4-'+(process.argv[2]||'basic');
if(fs.existsSync(output))throw Error('Fresh evidence required');fs.mkdirSync(output,{recursive:true});
(async()=>{
 const browser=await chromium.launch({headless:true,executablePath:'C:/Users/24670/AppData/Local/ms-playwright/chromium-1248/chrome-win64/chrome.exe'});
 const page=await browser.newPage({viewport:{width:1280,height:900}}),results=[],errors=[];
 page.setDefaultTimeout(5000);page.on('pageerror',e=>errors.push(String(e)));
 await page.route('**/brand.png',r=>r.fulfill({path:path.resolve('src-csharp/Jinnangdai.Assets/Images/LoadingLogo.png'),contentType:'image/png'}));
 const go=async name=>{await page.goto('http://127.0.0.1:5189/'+name);await page.getByRole('button',{name:name.startsWith('update-')?'隐藏更新窗口':'关闭窗口',exact:true}).waitFor();};
 const button=name=>page.getByRole('button',{name,exact:true});
 const phase=v=>page.waitForFunction(x=>window.__updateFixture.state.update.phase===x,v);
 const check=async(name,test)=>{try{await test();results.push({name,status:'passed'});}catch(e){results.push({name,status:'failed',error:String(e)});await page.screenshot({path:output+'/failure-'+results.length+'.png'});}fs.writeFileSync(output+'/result.json',JSON.stringify({scope:'Reduced basic smoke; production React with in-memory host, NOT native/DPI/install/performance certification',results,errors},null,2)+'\n');console.log(name+': '+results.at(-1).status);};
 await check('顶部标签切换与设置入口',async()=>{
  await go('interaction-fixture.html?surface=tabs');await page.getByRole('tab').nth(1).click();assert.equal(await page.getByRole('tab').nth(1).getAttribute('aria-selected'),'true');
  await button('刷新 (Ctrl+R)').click();
  const restored=await page.evaluate(()=>{window.__fixture.messages.length=0;const b=document.querySelector('[aria-label="客户端设置"]');b.focus();return{focusVisible:b.matches(':focus-visible'),messages:[...window.__fixture.messages]};});
  assert.equal(restored.focusVisible,false);assert.equal(restored.messages.some(m=>m.action==='overlay.prepare'||m.action==='dock.prepare-settings'),false);
  await page.keyboard.press('Tab');await page.evaluate(()=>window.__fixture.messages.length=0);await page.keyboard.press('Shift+Tab');
  assert.equal(await button('客户端设置').evaluate(e=>e.matches(':focus-visible')),true);
  const keyboardPrepare=await page.evaluate(()=>window.__fixture.messages.filter(m=>m.action==='overlay.prepare'||m.action==='dock.prepare-settings').map(m=>m.action));
  assert(keyboardPrepare.includes('overlay.prepare'));assert(keyboardPrepare.includes('dock.prepare-settings'));
  await button('客户端设置').click();assert(await page.evaluate(()=>window.__fixture.messages.some(m=>m.action==='dock.settings')));
 });
 await check('设置切换保存与键盘焦点',async()=>{
  await go('interaction-fixture.html?surface=settings');const toggle=page.getByRole('switch',{name:'隔离开关',exact:true});await toggle.focus();await page.keyboard.press('Space');assert(await toggle.isChecked());
  await page.keyboard.press('Control+f');assert(await page.getByRole('searchbox',{name:'搜索设置'}).evaluate(e=>e===document.activeElement));
  await page.getByRole('row',{name:'界面与主题',exact:true}).click();await page.getByRole('heading',{name:'界面与主题',exact:true}).waitFor();
 });
 await check('设置失败提示重试与关闭确认',async()=>{
  await go('interaction-fixture.html?surface=settings');await page.evaluate(()=>window.__fixture.rejectNext=true);
  await page.getByRole('switch',{name:'隔离开关',exact:true}).locator('xpath=ancestor::label').locator('.switch__control').click();await page.getByText('保存失败；测试故障，可重试',{exact:true}).waitFor();
  await button('重试保存').click();await button('打开隔离确认').click();await page.getByRole('dialog').waitFor();await page.keyboard.press('Escape');await page.getByRole('dialog').waitFor({state:'detached'});
 });
 await check('更新检查下载隐藏恢复与取消重试',async()=>{
  await go('update-fixture.html?surface=update');await button('检查更新').click();await phase('available');await button('下载并校验').click();await page.waitForFunction(()=>window.__updateFixture.state.update.progress>=20);
  await button('隐藏窗口，后台继续').click();const before=await page.evaluate(()=>window.__updateFixture.state.update.progress);await page.waitForTimeout(220);await page.evaluate(()=>window.__updateFixture.show());assert((await page.evaluate(()=>window.__updateFixture.state.update.progress))>before);
  await phase('ready');assert.equal(await page.evaluate(()=>window.__updateFixture.installs),0);
  await go('update-fixture.html?surface=update&scenario=available');await button('下载并校验').click();await button('取消下载').click();await phase('cancelled');await button('重新下载并校验').click();await phase('ready');
 });
 await check('安装取消无副作用与明确退出',async()=>{
  await go('update-fixture.html?surface=update&scenario=ready');await button('安装更新…').click();await button('继续留在应用').click();assert.equal(await page.evaluate(()=>window.__updateFixture.installs),0);
  await button('退出应用…').click();await button('继续留在应用').click();assert.equal(await page.evaluate(()=>window.__updateFixture.exits),0);
  await button('退出应用…').click();await button('确认退出应用').click();await phase('stopped');assert.equal(await page.evaluate(()=>window.__updateFixture.exits),1);
 });
 await browser.close();if(errors.length||results.some(r=>r.status!=='passed'))process.exitCode=1;
})().catch(e=>{console.error(e);process.exitCode=1;});
