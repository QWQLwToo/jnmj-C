const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {chromium}=require('C:/Users/24670/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright');
const output='artifacts/ui-step3-r5-icons-'+(process.argv[2]||'first');
if(fs.existsSync(output))throw Error('Fresh evidence required');fs.mkdirSync(output,{recursive:true});
(async()=>{
 const browser=await chromium.launch({headless:true,executablePath:'C:/Users/24670/AppData/Local/ms-playwright/chromium-1248/chrome-win64/chrome.exe'});
 const page=await browser.newPage({viewport:{width:1280,height:800}}),errors=[],results=[];
 page.setDefaultTimeout(5000);page.on('pageerror',e=>errors.push(String(e)));
 await page.route('**/brand.png',r=>r.fulfill({path:path.resolve('src-csharp/Jinnangdai.Assets/Images/LoadingLogo.png'),contentType:'image/png'}));
 const save=()=>fs.writeFileSync(output+'/result.json',JSON.stringify({scope:'Production React with explicit in-memory host; CSS-pixel responsive checks, not OS DPI or native installation',results,errors},null,2)+'\n');
 const check=async(name,run)=>{try{const details=await run();results.push({name,status:'passed',details});}catch(e){results.push({name,status:'failed',error:String(e)});await page.screenshot({path:output+'/failure-'+results.length+'.png'});}save();console.log(name+': '+results.at(-1).status);};
 const go=surface=>page.goto('http://127.0.0.1:5189/interaction-fixture.html?surface='+surface);
 const metrics=()=>page.evaluate(()=>{const s=document.querySelector('.settings-sidebar');return {width:s.getBoundingClientRect().width,scrollWidth:s.scrollWidth,state:s.dataset.state,icons:s.querySelectorAll('.sidebar__menu-icon svg').length,brandHidden:getComputedStyle(s.querySelector('.settings-brand-copy')).display==='none',footerHidden:getComputedStyle(s.querySelector('.version')).display==='none',rows:[...s.querySelectorAll('[role=row]')].map(e=>({name:e.getAttribute('aria-label'),width:e.getBoundingClientRect().width,height:e.getBoundingClientRect().height}))};});
 await check('九分类图标与折叠适配',async()=>{
  await go('settings');await page.getByRole('row').first().waitFor();assert.equal(await page.locator('.settings-sidebar .sidebar__menu-icon svg').count(),9);
  await page.getByRole('button',{name:'展开或收起设置分类'}).click();await page.waitForTimeout(300);const collapsed=await metrics();
  assert.equal(collapsed.state,'collapsed');assert.equal(collapsed.icons,9);assert(collapsed.brandHidden&&collapsed.footerHidden);assert(collapsed.scrollWidth<=collapsed.width+1);assert(collapsed.rows.every(r=>r.name&&r.width>=32&&r.height>=30));
  const names=collapsed.rows.map(r=>r.name);for(const name of names){await page.getByRole('row',{name,exact:true}).click();await page.getByRole('heading',{name,exact:true}).waitFor();}
  await page.getByRole('row',{name:'常规与启动',exact:true}).hover();await page.getByRole('tooltip',{name:'常规与启动',exact:true}).waitFor();
  await page.screenshot({path:output+'/collapsed.png'});await page.mouse.move(600,300);await page.getByRole('button',{name:'展开或收起设置分类'}).click();await page.waitForTimeout(300);
  const expanded=await metrics();assert.equal(expanded.state,'expanded');assert(!expanded.brandHidden&&!expanded.footerHidden);await page.screenshot({path:output+'/expanded.png'});return {collapsed,expanded};
 });
 await check('窄窗口抽屉与选择后关闭',async()=>{
  await page.setViewportSize({width:560,height:640});await go('settings');await page.getByRole('button',{name:'展开或收起设置分类'}).click();
  const dialog=page.getByRole('dialog',{name:'客户端设置',exact:true});await dialog.waitFor();assert.equal(await dialog.locator('.sidebar__menu-icon svg').count(),9);
  // Sheet visibility precedes scroll/snap completion. Wait for its real hit target.
  await page.waitForFunction(()=>{const e=document.querySelector('.sidebar__mobile-dialog');if(!e)return false;const r=e.getBoundingClientRect();return r.width>250&&r.left>=0&&e.contains(document.elementFromPoint(r.x+r.width/2,r.y+180));});
  const drawer=await dialog.evaluate(e=>{const r=e.getBoundingClientRect();return {width:r.width,left:r.left,hit:e.contains(document.elementFromPoint(r.x+r.width/2,r.y+180))};});assert(drawer.width>250&&drawer.left>=0&&drawer.hit);await page.screenshot({path:output+'/drawer.png'});
  await dialog.getByRole('row',{name:'更新与关于',exact:true}).click();await dialog.waitFor({state:'detached'});await page.getByRole('heading',{name:'更新与关于',exact:true}).waitFor();
  const overflow=await page.evaluate(()=>({viewport:innerWidth,scrollWidth:document.documentElement.scrollWidth}));assert(overflow.scrollWidth<=overflow.viewport);await page.screenshot({path:output+'/narrow.png'});return overflow;
 });
 await check('下拉命令图标与选中禁用行为',async()=>{
  await page.setViewportSize({width:900,height:650});await go('overlay');
  await page.getByRole('menuitem',{name:'第一项',exact:true}).waitFor();
  await page.evaluate(()=>window.__fixture.patch({overlay:{id:'icons-test',kind:'menu',label:'客户端功能',items:[{id:'account',text:'账号凭据箱',icon:'\uE77B',selected:true,danger:false},{id:'settings',text:'偏好与渠道设置',icon:'\uE713',selected:false,danger:false},{id:'plugins',text:'脚本与插件管理',icon:'\uE82D',selected:false,danger:false},{id:'updates',text:'客户端更新窗口',icon:'\uE896',selected:false,danger:false},{id:'about',text:'关于 锦囊妙计',icon:'\uE946',selected:false,danger:false},{id:'tabs.close',text:'关闭当前标签',selected:false,danger:true,disabled:true}]}}));
  await page.getByRole('menuitem',{name:'客户端更新窗口',exact:true}).waitFor();assert.equal(await page.locator('[role=menuitem] > .menu-item-icon').count(),6);assert.equal(await page.locator('.menu-check svg').count(),1);
  assert.equal(await page.getByRole('menuitem',{name:'关闭当前标签',exact:true}).getAttribute('aria-disabled'),'true');
  await page.screenshot({path:output+'/menu.png'});await page.getByRole('menuitem',{name:'客户端更新窗口',exact:true}).click();
  assert(await page.evaluate(()=>window.__fixture.messages.some(m=>m.action==='overlay.choose'&&m.key==='updates')));return {icons:6,selectedIndicators:1,disabledPreserved:true};
 });
 await browser.close();save();if(errors.length||results.some(r=>r.status==='failed'))process.exitCode=1;
})().catch(e=>{console.error(e);process.exitCode=1;});
