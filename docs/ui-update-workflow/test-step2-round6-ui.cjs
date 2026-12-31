const fs = require('node:fs');
const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require('C:/Users/24670/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright');

const output = 'artifacts/ui-step2-round6-browser-' + (process.argv[2] || 'settings');
if (fs.existsSync(output)) throw Error('Fresh evidence required');
fs.mkdirSync(output, { recursive: true });

(async () => {
  const browser = await chromium.launch({ headless: true, executablePath: 'C:/Users/24670/AppData/Local/ms-playwright/chromium-1248/chrome-win64/chrome.exe' });
  const page = await browser.newPage({ viewport: { width: 1120, height: 760 } });
  const errors = [];
  page.on('pageerror', error => errors.push(String(error)));
  await page.route('**/brand.png', route => route.fulfill({
    path: path.resolve('src-csharp/Jinnangdai.Assets/Images/LoadingLogo.png'),
    contentType: 'image/png'
  }));
  await page.goto('http://127.0.0.1:5189/interaction-fixture.html?surface=settings');
  await page.getByRole('row', { name: '界面与主题', exact: true }).click();
  await page.getByRole('heading', { name: '界面与主题', exact: true }).waitFor();
  const result = await page.evaluate(() => {
    const box = selector => document.querySelector(selector)?.getBoundingClientRect().toJSON();
    const cards = [...document.querySelectorAll('.setting-card')].map(element => element.getBoundingClientRect().toJSON());
    return {
      viewport: { width: innerWidth, height: innerHeight },
      sidebar: box('.settings-sidebar'),
      main: box('.settings-main'),
      content: box('.settings-content'),
      sidebarAppLogos: document.querySelectorAll('.settings-sidebar img, .settings-brand-mark').length,
      sidebarTitle: document.querySelector('.settings-brand-copy')?.textContent?.trim(),
      titlebarLogos: document.querySelectorAll('.window-dock .dock-mark').length,
      categoryIcons: document.querySelectorAll('.settings-sidebar .sidebar__menu-icon svg').length,
      cards,
      documentWidth: document.documentElement.scrollWidth,
      bodyWidth: document.body.scrollWidth
    };
  });
  assert.deepEqual(result.viewport, { width: 1120, height: 760 });
  assert.equal(result.sidebarAppLogos, 0);
  assert.match(result.sidebarTitle || '', /锦囊妙计.*客户端设置/);
  assert.equal(result.titlebarLogos, 1);
  assert.equal(result.categoryIcons, 9);
  assert(result.sidebar && result.sidebar.width >= 236 && result.sidebar.width <= 244);
  assert(result.main && result.main.width >= 875);
  assert(result.content && result.content.width >= 860);
  assert(result.cards.length >= 3);
  assert(result.cards[0].width >= 380 && result.cards[1].width >= 380);
  assert(Math.abs(result.cards[0].y - result.cards[1].y) < 2);
  assert(result.documentWidth <= result.viewport.width && result.bodyWidth <= result.viewport.width);
  assert.equal(errors.length, 0);
  await page.screenshot({ path: output + '/settings-1120x760.png', fullPage: false });
  fs.writeFileSync(output + '/result.json', JSON.stringify({
    scope: 'Production React with explicit in-memory host at the new 1120x760 logical default; not native DPI certification.',
    result,
    errors,
    passed: true
  }, null, 2) + '\n');
  await browser.close();
})().catch(error => {
  fs.writeFileSync(output + '/failure.txt', String(error.stack || error));
  console.error(error);
  process.exitCode = 1;
});
