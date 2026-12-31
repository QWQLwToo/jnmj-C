// Dev host double only. Native first-paint/reuse is checked separately.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { chromium } = require(process.env.PLAYWRIGHT_MODULE || 'C:/Users/24670/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright');
const output = path.resolve('artifacts/ui-splash-browser-' + (process.argv[2] || 'local'));
assert(!fs.existsSync(output), 'Use fresh evidence');
fs.mkdirSync(output, { recursive: true });
(async () => {
  const browser = await chromium.launch({ headless: true, executablePath: process.env.CHROMIUM_EXE || 'C:/Users/24670/AppData/Local/ms-playwright/chromium-1248/chrome-win64/chrome.exe' });
  const context = await browser.newContext({ viewport: { width: 560, height: 440 } });
  const page = await context.newPage();
  const errors = [], checks = [];
  page.on('pageerror', error => errors.push(String(error)));
  async function check(name, action) {
    try { checks.push({ name, status: 'passed', data: await action() }); }
    catch (error) { checks.push({ name, status: 'failed', error: String(error) }); await page.screenshot({ path: path.join(output, 'failure-' + checks.length + '.png') }); }
    fs.writeFileSync(path.join(output, 'partial.json'), JSON.stringify({ checks, errors }, null, 2));
    console.log(name + ': ' + checks.at(-1).status);
  }
  const patch = value => page.evaluate(p => window.__fixture.patch(p), value);
  const boot = (phase, extra = {}) => page.evaluate(({ phase, extra }) => {
    const current = window.__fixture.state.startup;
    const source = extra.modules ?? current.modules;
    const modules = source.map((value, index) => {
      const module = typeof value === 'string' ? { moduleId: `extension-${index}`, label: value } : value;
      const failed = phase === 'failed' && index === 3;
      const ready = phase === 'ready' || (phase !== 'timeout' && index < 3);
      return { ...module, generation: current.generation, phase: failed ? 'failed' : ready ? 'interactive' : phase === 'loading' && index === 3 ? 'resourcesWarm' : 'registered', progress: failed ? 0 : ready ? 1 : phase === 'loading' && index === 3 ? .5 : 0 };
    });
    window.__fixture.patch({ startup: { ...current, retrying: !!extra.retrying, errorCode: phase === 'failed' || phase === 'timeout' ? 'startup-timeout' : null, modules } });
  }, { phase, extra });
  await page.goto(`http://127.0.0.1:${process.env.UI_PORT || 5173}/interaction-fixture.html?surface=splash`);
  await page.waitForFunction(() => window.__fixture && document.querySelector('.startup-card'));
  await check('actual-heroui-components-brand-and-loading', async () => {
    assert.equal(await page.locator('.card .progress-bar__fill').count(), 1);
    assert.equal(await page.locator('.startup-orbit strong').textContent(), '50%');
    const spacing = await page.evaluate(() => document.querySelector('.startup-hero').getBoundingClientRect().top - document.querySelector('.startup-heading').getBoundingClientRect().bottom);
    assert(spacing <= 16, `Startup hero starts too low: ${spacing}px`);
    await page.waitForFunction(() => document.querySelector('.startup-heading img').naturalWidth > 0);
    const progress = page.getByRole('progressbar', { name: '本地启动进度' });
    assert.equal(await progress.getAttribute('aria-valuenow'), '50');
    assert.equal(await progress.getAttribute('aria-valuemax'), '100');
    assert.equal(await page.locator('.startup-modules').count(), 0);
    await page.keyboard.press('Tab');
    assert.equal(await page.getByRole('button', { name: '取消启动并退出' }).evaluate(el => el === document.activeElement), true);
    await page.screenshot({ path: path.join(output, 'loading.png') });
  });
  await check('registry-ready-failure-timeout-and-retry-focus', async () => {
    await boot('ready', { completed: 4 });
    await page.locator('#startup-headline').getByText('桌面已就绪', { exact: true }).waitFor();
    assert.equal(await page.locator('.startup-modules').count(), 0);
    await boot('failed', { error: '隔离失败，不删除用户资料。' });
    await page.getByText('初始化未完成', { exact: true }).waitFor();
    const retry = page.getByRole('button', { name: '以兼容模式重试', exact: true });
    await page.waitForFunction(() => document.activeElement?.textContent === '以兼容模式重试');
    await retry.click();
    assert.equal(await page.evaluate(() => window.__fixture.messages.filter(m => m.action === 'startup.retry').length), 1);
    await boot('failed', { retrying: true });
    assert.equal(await page.getByRole('button', { name: '正在重新启动…', exact: true }).isDisabled(), true);
    await boot('timeout');
    await page.getByText(/启动模块响应超时/).waitFor();
    await page.screenshot({ path: path.join(output, 'timeout.png') });
  });
  await check('small-height-long-labels-scroll-keyboard-and-exit', async () => {
    await page.setViewportSize({ width: 390, height: 320 });
    await boot('failed', { modules: Array.from({ length: 12 }, (_, i) => '扩展模块' + i + 'X'.repeat(80)), total: 12 });
    await page.waitForFunction(() => document.querySelector('.startup-card .card__title')?.textContent.includes('扩展模块3'));
    assert.equal(await page.locator('.startup-modules').count(), 0);
    const layout = await page.evaluate(() => {
      const root = document.querySelector('.startup-splash');
      const actions = [...root.querySelectorAll('.card__footer button')].map(button => {
        const rect = button.getBoundingClientRect(); return rect.top >= 0 && rect.bottom <= innerHeight;
      });
      return { horizontalOverflow: document.documentElement.scrollWidth > innerWidth, scroll: root.scrollHeight, height: root.clientHeight, actionsVisible: actions.length === 2 && actions.every(Boolean) };
    });
    assert.equal(layout.horizontalOverflow, false);
    assert(layout.scroll <= layout.height);
    assert.equal(layout.actionsVisible, true);
    const retry = page.getByRole('button', { name: '以兼容模式重试', exact: true });
    await retry.focus();
    await page.keyboard.press('Tab');
    assert.equal(await page.getByRole('button', { name: '退出', exact: true }).evaluate(el => el === document.activeElement), true);
    await page.keyboard.press('Enter');
    assert.equal(await page.evaluate(() => window.__fixture.messages.filter(m => m.action === 'startup.cancel').length), 1);
    await page.screenshot({ path: path.join(output, 'small-actions.png') });
    return layout;
  });
  await check('dark-and-live-reduced-motion', async () => {
    await page.setViewportSize({ width: 560, height: 440 });
    await patch({ theme: 'Dark', animations: false });
    await boot('loading');
    await page.waitForFunction(() => document.documentElement.classList.contains('dark'));
    await page.emulateMedia({ reducedMotion: 'reduce' });
    const reduced = await page.evaluate(() => ({ matches: matchMedia('(prefers-reduced-motion: reduce)').matches, animations: document.getAnimations().map(a => ({ state: a.playState, duration: a.effect?.getTiming().duration })) }));
    assert(reduced.matches);
    assert(reduced.animations.every(a => a.state !== 'running' || Number(a.duration) <= 1));
    await page.screenshot({ path: path.join(output, 'dark-reduced.png') });
    return reduced;
  });
  const result = { checks, errors, passed: checks.filter(c => c.status === 'passed').length, classification: 'Playwright/dev host double; no actual restart/exit, native HWND, physical input, real 30-second deadline or performance certification.' };
  fs.writeFileSync(path.join(output, 'result.json'), JSON.stringify(result, null, 2));
  await browser.close();
  if (checks.some(c => c.status === 'failed') || errors.length) process.exitCode = 1;
})().catch(error => { console.error(error); process.exitCode = 1; });
