// Rebuild or verify the evidence index. This does not run the desktop client.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {execFileSync} = require('node:child_process');

const docs = __dirname;
const repo = path.resolve(docs, '../..');
function unchangedSince(commit, files) {
  execFileSync('git', ['diff', '--exit-code', commit, '--', ...files], {cwd: repo, stdio: 'pipe'});
}
unchangedSince('7de3c8a', ['src-ui', 'src-csharp', 'version.props', 'Directory.Build.props']);
unchangedSince('0f7a213', ['src-ui/src', 'src-ui/dev', 'docs/ui-update-workflow/test-step4-basic.cjs']);
const read = file => fs.readFileSync(path.resolve(docs, file), 'utf8').replace(/^\uFEFF/, '');
const json = file => JSON.parse(read(file));
function csv(file) {
  const records = read(file).trimEnd().split(/\r?\n/).map(line =>
    [...line.matchAll(/(?:^|,)(?:"((?:""|[^"])*)"|([^,]*))/g)]
      .map(([, quoted, plain]) => quoted === undefined ? plain : quoted.replaceAll('""', '"')));
  const header = records.shift();
  return records.map(record => {
    assert.equal(record.length, header.length, file);
    return Object.fromEntries(header.map((key, index) => [key, record[index]]));
  });
}
const baseline = csv('acceptance.csv');
const historical = new Map(csv('step4-round3-acceptance.csv').map(row => [row.id, row]));
const oldScenes = new Set(csv('step4-round3-profile-gaps.csv').map(row => row.id));
assert.equal(baseline.length, 172);
assert.equal(new Set(baseline.map(row => row.id)).size, 172);

const ui = file => `src-ui/src/${file}.tsx`;
const shell = file => `src-csharp/Jinnangdai.Shell/Views/${file}.cs`;
const sources = {
  T: [ui('Tabs'), ui('WindowDock'), ui('Overlay'), shell('MainWindow.HeroUI')],
  M: [ui('MainPanel'), shell('MainWindow.HeroStates')],
  C: [ui('Settings'), ui('WindowDock'), ui('Notifications')],
  G: [shell('SettingsWindow.xaml')], A: [shell('SettingsWindow.Appearance')],
  L: [ui('Settings'), shell('SettingsWindow.xaml')], V: [ui('ViewportSettings')],
  P: [ui('Settings'), shell('SettingsWindow.Plugins')], F: [shell('SettingsWindow.xaml')],
  Q: [shell('SettingsWindow.xaml')], U: [shell('SettingsWindow.xaml')],
  B: [shell('SettingsWindow.Experiments'), shell('SettingsWindow.LobbyBackground')],
  N: [ui('Terminal')], W: [ui('Update'), shell('ClientUpdateWindow'),
    'src-csharp/Jinnangdai.Core/Services/ClientUpdateSession.cs'],
};
for (const file of Object.values(sources).flat()) assert(fs.existsSync(path.join(repo, file)), file);

const split = {
  T22: ['submenu-trigger', 'qr:{providerId}'], T23: ['submenu-trigger', 'web:{providerId}'],
  T35: ['back', 'forward', 'new-tab', 'refresh', 'mute'], T37: ['web:{providerId}', 'return-to-game'],
  T38: ['accounts', 'settings', 'plugins', 'about'], T41: ['{toastId}:card', '{toastId}:dismiss', '{toastId}:action'],
  M01: ['loading-state', 'cancel'], M04: ['request', 'display', 'scanned', 'confirming', 'expired', 'error'],
  M07: ['loading', 'error', 'retry', 'cancel'],
  C01: ['drag', 'minimize', 'maximize', 'restore', 'close'], C11: ['trigger', 'close', 'escape'],
  C15: ['indicator', 'retry'], C16: ['expand', 'collapse'], C17: ['{toastId}:dismiss', '{toastId}:action'],
  A01: ['selector', 'system', 'light', 'dark'],
  L14: ['empty', 'read-error', 'save-error'], V01: ['selector', 'none', 'auto', 'manual'],
  V08: ['top-left', 'top-right', 'bottom-left', 'bottom-right'],
  P01: ['installed', 'market'], P11: ['reimport', 'check-update'], P14: ['gate', 'list', 'empty'],
  Q07: ['confirm', 'cancel'], U03: ['selector', 'stable', 'beta', 'dev'], U06: ['running', 'offered'],
  N01: ['pause', 'resume'], N03: ['warning-and-error', 'all'],
  W01: ['manager', 'top:{mainHwnd}', 'settings:{settingsHwnd}'],
  W03: ['selector', 'stable', 'beta', 'dev'], W04: ['version', 'release-notes', 'bytes', 'speed', 'phase', 'percent'],
  W07: ['check', 'download', 'install'], W08: ['title-x', 'wm-close', 'alt-f4', 'escape'],
  W10: ['latest-progress', 'minimized', 'view-reload'], W12: ['cancel', 'confirm', 'dialog-x', 'escape'],
  W13: ['ordinary-last-main-close', 'update-exit-cancel', 'update-exit-confirm'],
  W14: ['missing-digest', 'wrong-digest', 'unsigned', 'different-publisher', 'trusted-fixture', 'revocation-unavailable', 'revalidate'],
  W15: ['installer', 'portable-zip', 'uac', 'file-lock', 'migration', 'recovery', 'restart', 'duplicate-handoff'],
};
const patterns = {
  T12: '{mainHwnd}/{tab.id}', T13: '{mainHwnd}/{historyEntryId}',
  T15: '{mainHwnd}/{tab.id}', T18: '{mainHwnd}/{tab.id}/{dropPosition}', T19: '{mainHwnd}/{tab.id}/{destination}',
  T21: '{tab.id}/entry:{entryId}', T24: '{mainHwnd}/{menuPage}', T31: '{mainHwnd}/{tab.id}/{inputMethod}',
  T40: '{mainHwnd}/{trigger}/{inputMethod}', C14: '{section.id}',
  C18: '{dialogPurpose}/{dialog.id}', C19: '{dialogPurpose}/{dialog.id}',
  C20: '{dialogPurpose}/{dialog.id}', C21: '{dialogPurpose}/{dialog.id}',
  L04: '{entryOrProviderId}', L05: '{providerId}', L06: '{tab.id}/{entryOrProviderId}',
  L11: '{account.id}', L12: '{account.id}', P05: '{plugin.id}', P06: '{plugin.id}',
  P07: '{tab.id}', P10: '{plugin.id}/{commandNode.id}', P11: '{plugin.id}', P12: '{plugin.id}',
  P13: '{plugin.id}', B07: '{tab.id}', N05: '{logSource}',
};
const sections = ['General', 'Appearance', 'Accounts', 'Experimental', 'Plugins', 'Performance', 'Permissions', 'Updates', 'Experiments'];
for (const [index, section] of sections.entries()) split[`C${String(index + 2).padStart(2, '0')}`] = [`${section}:wide`, `${section}:sheet`];
for (const id of ['T25', 'T26', 'T27', 'T28', 'T29', 'T30', 'M01', 'M02', 'M03', 'M04', 'M05', 'M06', 'M07', 'M08']) patterns[id] = '{tab.id}';
for (const id of ['T01', 'T02', 'T03', 'T04', 'T05', 'T06', 'T07', 'T08', 'T09', 'T10', 'T11', 'T14', 'T16', 'T17', 'T32', 'T33', 'T34', 'T35', 'T36', 'T37', 'T38', 'T39', 'M09', 'M10']) patterns[id] = '{mainHwnd}';

const r8 = 'evidence/step4-round8';
const native = `${r8}/native/launcher/report`;
const result = `${native}/result.txt`;
const exitObservation = `${r8}/native/launcher/exit-observation.json`;
const browserLayout = `${r8}/browser-check.json`;
const defaultLayout = JSON.parse(json(browserLayout).layout.value);
assert.deepEqual(defaultLayout, {bodyWidth: 1120, categoryIcons: 9, documentWidth: 1120,
  mainWidth: 880, sidebarAppLogos: 0, sidebarWidth: 240, titlebarLogos: 1, viewport: {height: 760, width: 1120}});
const basic = 'evidence/step4-round6/browser/basic.json';
const intent = 'evidence/step2-round7/native/intent/report/supplemental.json';
const findings = [];
function finding(id, key, profiles, scope, operation, expected, actual, evidence, anchor) {
  const raw = read(evidence);
  assert(raw.includes(anchor), `${evidence} lacks ${anchor}`);
  findings.push({id, key, profiles: profiles.split(' '), scope, operation, expected, actual, evidence, anchor});
}
function supplement(evidence) {
  assert(fs.existsSync(path.resolve(docs, evidence)), evidence);
  findings.at(-1).metadata = evidence;
}
function browser(id, key, profiles, operation, expected, actual, group, selector) {
  const passed = json(basic).results.find(row => row.name === group);
  assert.equal(passed?.status, 'passed');
  assert(read('test-step4-basic.cjs').includes(selector));
  finding(id, key, profiles, '继承组件／内存宿主', operation, expected, actual, basic, group);
  findings.at(-1).assertion = `test-step4-basic.cjs#${selector}`;
}
const topGroup = '顶部标签切换与设置入口';
const settingsGroup = '设置切换保存与键盘焦点';
const failureGroup = '设置失败提示重试与关闭确认';
const updateGroup = '更新检查下载隐藏恢复与取消重试';
const exitGroup = '安装取消无副作用与明确退出';
browser('T15', 'browser/tab-2', 'R01', '点击夹具第2个 tab', '第2个 tab 被选中', 'aria-selected=true', topGroup, "getByRole('tab').nth(1).click");
browser('T08', 'browser/tab-header', 'R01', '点击刷新', '刷新按钮可操作', '点击完成，脚本未断言宿主导航/加载结果', topGroup, "button('刷新 (Ctrl+R)').click");
browser('T33', 'browser/settings-trigger', 'R01 R03', '程序焦点、Tab/Shift+Tab、点击', '仅键盘焦点发准备，点击发打开', '键盘具 focus-visible 与两种 prepare，点击发 dock.settings', topGroup, "m.action==='dock.settings'");
browser('C03', 'Appearance:wide', 'R01', '点击界面与主题分类', '显示对应标题', '已等到界面与主题标题', settingsGroup, "getByRole('row',{name:'界面与主题'");
browser('C13', 'default', 'R03', 'Control+f', '焦点进入搜索框', 'activeElement 为搜索框', settingsGroup, "page.keyboard.press('Control+f')");
browser('C15', 'indicator', 'R07', '拒绝一次隔离开关保存', '失败提示可见', '已等到失败与可重试文案', failureGroup, '保存失败；测试故障，可重试');
browser('C15', 'retry', 'R07', '点击重试保存', '存在重试入口', '点击完成，脚本未断言真实设置落盘', failureGroup, "button('重试保存').click");
browser('C18', 'browser/隔离确认/Escape', 'R03', '打开夹具对话框后按 Escape', '对话框关闭', '对话框分离，未测关闭 X 或归还焦点', failureGroup, "waitFor({state:'detached'})");
browser('W02', 'browser/check', 'R01', '点击检查更新', '进入 available', '内存宿主到 available', updateGroup, "await phase('available')");
browser('W05', 'browser/download', 'R01', '下载并等待 ready', '有进度且不自动安装', '进度至少20，ready 时 installs=0', updateGroup, 'state.update.progress>=20');
browser('W06', 'browser/cancel', 'R01', '下载后点击取消下载', '进入 cancelled', '内存宿主到 cancelled', updateGroup, "await phase('cancelled')");
browser('W09', 'browser/hide', 'R01', '点击隐藏等待后恢复', '进度继续', '夹具进度比隐藏后取样更大', updateGroup, 'progress))>before');
browser('W10', 'browser/restore', 'R01', '等待220ms后以夹具 show 恢复', '取到更高进度', '内存宿主进度上升', updateGroup, 'window.__updateFixture.show()');
browser('W07', 'browser/retry-download', 'R07', '取消后点击重新下载', '再次 ready', '夹具重新下载后到 ready', updateGroup, "button('重新下载并校验').click");
browser('W12', 'cancel', 'R01', '安装确认点继续留在应用', '零安装调用', '内存宿主 installs=0', exitGroup, "button('继续留在应用').click");
browser('W13', 'update-exit-cancel', 'R01', '退出确认点继续留在应用', '零退出调用', '内存宿主 exits=0', exitGroup, 'window.__updateFixture.exits),0');
browser('W13', 'update-exit-confirm', 'R01', '确认退出应用', '一次退出调用并到 stopped', '内存宿主 exits=1，phase=stopped', exitGroup, "await phase('stopped')");

const nativeFinding = (id, key, profiles, operation, expected, actual, anchor, evidence = result) =>
  finding(id, key, profiles, '同字节原生, 受控后台', operation, expected, actual, evidence, anchor);
nativeFinding('W01', 'manager', 'R02 R03 R06', '直接调用 Show 50 次，再最小化和恢复', '复用窗口并恢复前台', '同实例且前台，50 次管理器调用无50ms或物理点击约束', 'reopen restores minimized native HWND');
const topActivations = json(`${native}/top-activation.json`);
const settingsActivations = json(`${native}/settings-activation.json`);
assert.equal(topActivations.length, 3);
assert.equal(settingsActivations.length, 3);
for (const row of topActivations) {
  assert.equal(row.foregroundBeforeClick, row.menuHwnd);
  assert.equal(row.foregroundAfterClick, row.updateHwnd);
  for (const id of ['T39', 'W01']) nativeFinding(id, `top:${row.mainHwnd}/menu:${row.menuHwnd}/click:${row.repeat}`, 'R01 R03',
    '从真实顶部菜单打开独立窗口', '复用 HWND 并完成前台交接', `更新 HWND ${row.updateHwnd} 已前台，限定鼠标入口`, `actual top entry across main owners restores same HWND and worker ${row.repeat}`, result);
  for (const item of findings.slice(-2)) item.metadata = `${native}/top-activation.json`;
}
for (const row of settingsActivations) {
  assert.equal(row.foregroundAfterWait, row.updateHwnd);
  for (const id of ['U04', 'W01']) nativeFinding(id, `settings:${row.settingsHwnd}/click:${row.repeat}`, 'R01 R03',
    '在更新与关于点击打开独立更新窗口', '复用 HWND 和下载任务', `更新 HWND ${row.updateHwnd} 持续前台`, `actual settings entry restores same HWND and worker ${row.repeat}`);
  for (const item of findings.slice(-2)) item.metadata = `${native}/settings-activation.json`;
}
nativeFinding('T04', 'last-main/WM_CLOSE', 'R06', '触发两主窗并发关闭并取消最后一窗关闭', '等待首窗退休并保持现有下载', '关闭等待与取消后任务保留均有断言，未测标题按钮', 'cancel last-main close preserves current download and restored progress');
nativeFinding('C01', 'owner-close', 'R06', '关闭设置 owner', '不停止独立更新下载', '后台下载仍是一份，未点设置标题关闭', 'closing settings does not cancel independent download');
finding('C01', 'browser/default-layout', 'R04', '比例限定浏览器观察', '检查1120×760视口与标题栏、侧栏比例',
  '右侧内容宽880、侧栏宽240，页面无横向溢出，保留标题Logo和分类图标',
  '布局数值相符，标题Logo 1、分类图标9、侧栏Logo 0。系统DPI及窗框行为待验', browserLayout, 'sidebarAppLogos');
nativeFinding('W02', 'native/check', 'R01', '通过真实 UI bridge 检查可用更新', '检查抵达受控后台并可下载', '检查与重试结果满足夹具断言', 'checks and retries reached controlled backend through real UI bridge');
nativeFinding('W04', 'percent', 'R01', '受控下载从17%恢复到68%', '恢复显示当前百分比', '重新打开等到68%，未测生产字节、速度和发布说明', 'hidden download survives and reopens with real session progress');
nativeFinding('W05', 'native/download', 'R01', '下载，隐藏并释放完成 gate', '完成到 ready，零自动安装', '恢复可见安装入口，Installs=0', 'hidden completion becomes ready without installing');
nativeFinding('W06', 'native/cancel', 'R01', '下载中点击取消，等待 cancelled', '允许重新下载', '后续下载能够失败、重试再就绪，未测真实 partial 文件', 'checks and retries reached controlled backend through real UI bridge');
nativeFinding('W07', 'download', 'R07', '注入失败后点重新下载并校验', '出错可见且重试进入 ready', '显示注入失败，关闭失败注入后到 ready', 'hidden completion becomes ready without installing');
nativeFinding('W07', 'install', 'R07', '确认安装并触发注入拒绝', '失败保持可重试', '一次后端调用被拒绝，未再次确认安装', 'explicit install attempts once; injected launch failure remains retryable');
nativeFinding('W08', 'wm-close', 'R01', '下载中 SendMessage(WM_CLOSE)', '只隐藏并保留会话', '窗口隐藏，再打开显示83%，未做Alt+F4实体按键', 'WM_CLOSE hides without disposing');
nativeFinding('W09', 'native/hide', 'R01 R06', '点击隐藏并检查 HWND，另调用20轮隐藏恢复', '窗口隐藏且一份下载继续', '真实原生窗口隐藏，worker始终一份，20轮操作走诊断方法', '20 native hide/reopen cycles preserve exactly one download');
nativeFinding('W10', 'latest-progress', 'R01 R06', '隐藏期间推进受控进度后恢复，另20轮切换', '显示同会话当前进度', '17→68%，20轮后仍一份下载', 'hidden download survives and reopens with real session progress');
nativeFinding('W10', 'minimized', 'R01 R03', '诊断最小化后调用 Show', '还原原窗口并聚焦', '相同 HWND 还原到前台', 'reopen restores minimized native HWND');
nativeFinding('W10', 'view-reload', 'R07', '注入视图故障，经诊断方法重载', '保留会话与86%进度', '新视图显示86%，一份下载', 'injected view failure and reload preserve background session');
nativeFinding('W11', 'native/ready', 'R01', 'ready 点击安装更新', '先进入明确确认', '取消前零安装调用', 'cancel install confirmation does not launch');
nativeFinding('W12', 'cancel', 'R01', '点击继续留在应用', '保持零安装调用', 'Installs=0', 'cancel install confirmation does not launch');
nativeFinding('W12', 'confirm', 'R01 R07', '点击确认安装并关闭应用', '单次交接，注入拒绝后可重试', 'Installs=1仅拒绝，未执行文件', 'explicit install attempts once; injected launch failure remains retryable');
nativeFinding('W13', 'ordinary-last-main-close', 'R06', '双主窗待决关闭与取消最后一窗关闭', '出现警告并保留任务', '关闭等待与取消后同任务通过', 'cancel last-main close preserves current download and restored progress');
nativeFinding('W13', 'update-exit-cancel', 'R01', '取消更新窗退出确认', '保留两主窗及任务', '两个 owner 和 worker 保留', 'cancel update-window app-exit confirmation preserves both main owners and worker');
nativeFinding('W13', 'update-exit-confirm', 'R01 R06', '确认退出后观察真实 Closed 与进程自然退出', '停止任务、关闭窗口', 'stopped，下载4/4退休、释放owner、HWND销毁、进程外退出0', 'last-main.Closed', `${native}/terminal-state.json`);
assert.equal(json(exitObservation).exitCode, 0);
assert.equal(json(exitObservation).updateHwndExists, false);
supplement(exitObservation);
finding('W14', 'trusted-fixture', 'R07', '历史惰性签名夹具', '以内存HTTP供给微软签名数据至校验结束', '实际信任门禁接受匹配的惰性样本', '仅夹具进入ready，未启动安装',
  'evidence/step3-round6/native/ui-step3-r6-final-signed/report/result.txt', 'actual SHA256 WinTrust same-key package validation reaches ready');
supplement('evidence/step3-round6/native/ui-step3-r6-final-signed/report/signed-fixture.json');
const trustTests = 'evidence/step3-round7/tests/step3-round7.trx';
for (const [key, test, operation, expected, actual] of [
  ['missing-digest', 'MissingOrInvalidDigestNeverStartsDownload', '内存HTTP返回缺失或无效摘要', '无下载请求', '三种输入均拒绝且只记录一次检查请求'],
  ['wrong-digest', 'ActualDownloadRejectsHashMismatchAndUnsignedPackageAndCleansItsOwnStage(correctHash: False)', '提供错误摘要并下载、再尝试重试', '拒绝就绪及安装', '两次均拒绝并清理该夹具暂存文件'],
  ['unsigned', 'ActualDownloadRejectsHashMismatchAndUnsignedPackageAndCleansItsOwnStage(correctHash: True)', '提供正确摘要和未签名文件', '拒绝就绪及安装', '相同摘要不能绕过签名，夹具暂存已清理'],
  ['different-publisher', 'DifferentTrustedEmbeddedSignerIsRejectedAndTamperingFailsClosed', '以受信惰性样本测试不同签名者与篡改', '拒绝不同发布者和篡改输入', '两项拒绝已有单测断言'],
  ['revalidate', 'ApplyCannotBypassStagingWithArbitraryInstaller', '未就绪时传入任意安装器路径', '拒绝安装', '单测异常符合预期，ready后变更的实装场景仍待测'],
]) {
  assert(read(trustTests).split(/\r?\n/).some(line => line.includes('<UnitTestResult') && line.includes(`.${test}`) && line.includes('outcome="Passed"')), test);
  finding('W14', key, 'R07', '继承信任单测', operation, expected, actual, trustTests, test);
}
finding('T33', 'native/intent', 'R01 R03 R06', '同源原生意图夹具, CDP输入', '指针准备，Enter 打开，离屏等待25秒', '开启当前设置owner并在20秒租约后释放', '画面就绪，原owner复用，结束时owner和两个core均释放', intent, 'intent-released');
finding('C16', 'expand', 'R01 R06', '同源原生意图夹具, CDP输入', '打开设置后展开终端', '终端按意图出现', '展开后已构建并绘制，离屏20秒租约自然过期', intent, 'intent-expanded');

const profiles = {
  R01: ['单次鼠标并核对对应状态', '未逐实例观察点击前后与实际业务结果'],
  R02: ['20次、间隔50ms连点并快速反向操作', '缺该实例的输入节奏、反向结果和去重断言'],
  R03: ['Tab/Shift+Tab、适用快捷键、Enter/Space/Escape/方向键与焦点归还', '缺逐键、原生焦点归还或跨窗口 Tab 顺序'],
  R04: ['100/125/150/200%系统DPI、窄窗/溢出、多屏切换', '缺此实例在各系统DPI和多屏的交互记录'],
  R05: ['应用动画开/关与系统减少动效运行中切换', '缺窗口和控件适用的系统减少动效与过渡记录'],
  R06: ['相关页面/窗口50轮开关、过渡中切换和过时回调', '缺逐实例50轮、过时响应和循环后状态检查'],
  R07: ['注入与该控件相关的网络/存储/渲染/状态异常并恢复', '缺逐实例故障恢复组合或真实后端条件'],
  R08: ['同条件资源、回稳和至少20次真实输入到可见帧', '仅有第8轮全局各1×30秒参考，无此实例实时可见帧或资源序列'],
};
const passiveInstances = new Set(['W04', 'U06']);
const installBlocked = new Set(['installer', 'portable-zip', 'uac', 'file-lock', 'migration', 'recovery', 'restart', 'duplicate-handoff']);
const scenarios = [];
const instances = [];
const logical = [];
for (const row of baseline) {
  const {id, control, states, acceptance} = row;
  const hasRemovedEntry = id === 'U05';
  const display = id === 'U04' ? '打开独立更新窗口（设置）' : id === 'U05' ? '旧设置直接覆盖入口（已移除）' :
    id === 'U03' ? '更新渠道选择（已移至W03）' : id === 'U06' ? '当前运行版本（设置）；目标版本已移至W04' : control;
  const region = id.startsWith('W') ? '独立更新窗口' : row.region;
  const rule = patterns[id];
  const partKeys = split[id] ?? ['default'];
  const templates = partKeys.map(part => rule ? part === 'default' ? rule : `${rule}/${part}` : part);
  const observed = findings.filter(item => item.id === id);
  const keys = new Set([...templates, ...observed.map(item => item.key)]);
  for (const key of keys) {
    const matches = observed.filter(item => item.key === key);
    const dynamic = key.includes('{');
    const type = hasRemovedEntry ? '源码确认已移除' : matches.length ? '有原始观察' : dynamic ? '源码展开规则／待枚举' : '逻辑实例／待逐场景验证';
    const currentSources = ['U03','U06'].includes(id) ? [...sources.U, ...sources.W] : sources[id[0]];
    const source = currentSources.map(file => `../../${file}`).join(' | ');
    const note = hasRemovedEntry ? '设置卡仅保留打开入口 U04/W01，下载 W05 与显式安装 W11/W12 分离' :
      id === 'U03' ? '设置已无客户端渠道控件，改由W03交互；保留逻辑追溯，未将迁移计为通过' :
      id === 'U06' ? '设置卡保留当前运行版本；目标版本由W04呈现，二者仍需对照验证' :
      dynamic ? '按该键展开当前夹具安全数据，保留空、单个、多个及过期键样本，当前未穷举' : '见同键场景行';
    instances.push({logical_id: id, region, control: display, instance_key: key, kind: type, states, note, source,
      historical_reference: `step4-round3-acceptance.csv#${id}`});
    for (const [profile, [operation, gap]] of Object.entries(profiles)) {
      assert(oldScenes.has(`${id}-${profile}`));
      const evidence = matches.filter(item => item.profiles.includes(profile));
      const blocked = (id === 'W15' && installBlocked.has(key) || id === 'W14' && key === 'revocation-unavailable') && ['R01', 'R07', 'R08'].includes(profile);
      const moved = id === 'U03' ? '由W03执行' : id === 'U06' && key === 'offered' ? '由W04执行' : '';
      const passive = passiveInstances.has(id) && !(id === 'W04' && key === 'release-notes');
      const applicability = hasRemovedEntry ? '不适用：现行入口已移除' : moved ||
        (passive && ['R01','R02','R03','R06','R07','R08'].includes(profile) ? '适用：随相关交互观察显示状态' :
          ['R05','R06','R07'].includes(profile) ? '按控件及宿主状态执行' : '适用');
      const expected = id === 'U04' ? '打开或恢复独立更新窗，设置不直接下载或覆盖' : acceptance;
      const reason = hasRemovedEntry ? note : blocked ? '缺产品发布者可信非生产包、可恢复测试目标或适用信任状态' :
        `${gap}${dynamic ? '，实例集合未枚举' : ''}。阶段范围按用户要求缩减。`;
      scenarios.push({logical_id: id, instance_key: key, profile, applicability,
        operation: evidence.map(item => item.operation).join(' | ') || (moved ? `转到${moved.slice(1, 4)}。${operation}` : passive && ['R01','R02','R03'].includes(profile) ? `在触发关联操作时观察显示状态。${operation}` : operation),
        expected: evidence.map(item => item.expected).join(' | ') || expected,
        actual: evidence.map(item => item.actual).join(' | ') || (hasRemovedEntry ? '当前源码已无该按钮' : '没有本实例本场景的实际结果记录'),
        status: hasRemovedEntry ? '不适用' : blocked ? '阻塞' : evidence.length ? '部分验证（所列断言）' : '未验证',
        scope: evidence.map(item => item.scope).join(' | '),
        evidence: evidence.map(item => `${item.evidence}#${item.anchor}${item.assertion ? ` + ${item.assertion}` : ''}${item.metadata ? ` + ${item.metadata}` : ''}`).join(' | '),
        remaining: reason,
        historical_reference: `step4-round3-profile-gaps.csv#${id}-${profile}`});
    }
  }
  assert(historical.has(id), id);
  logical.push({logical_id: id, baseline_control: control, current_control: display,
    current_mapping: hasRemovedEntry ? '入口已移除；下载与安装分离到W05/W11/W12' : id === 'U03' ? '渠道已移至W03' :
      id === 'U04' ? '改为打开独立窗口W01' : id === 'U06' ? '运行版本留设置；目标版本移至W04' :
      '按源码组及实例规则索引；未主张所有状态已渲染',
    source: (['U03','U06'].includes(id) ? [...sources.U, ...sources.W] : sources[id[0]]).map(file => `../../${file}`).join(' | '),
    instances: keys.size, observations: observed.length,
    status: hasRemovedEntry ? '不适用（当前已移除）' : observed.length ? '部分验证（所列断言）' : '未验证',
    actual: observed.map(item => item.actual).join(' | ') || (hasRemovedEntry ? '源码卡片仅有打开独立更新窗口' : '没有当前构建逐实例结果'),
    remaining: hasRemovedEntry ? noteForRemoved() : 'R01–R08逐项结果和缺口见场景索引；本逻辑控件不按聚合组判为全通过',
    instance_index: `step4-round9-instances.csv#${id}`, scenario_index: `step4-round9-scenarios.csv#${id}`,
    historical_reference: `step4-round3-acceptance.csv#${id}`});
}
function noteForRemoved() { return 'U04打开窗口，W05下载、W11/W12显式安装分别验收；旧按钮不计通过'; }

const serialize = rows => [Object.keys(rows[0]), ...rows.map(Object.values)]
  .map(row => row.map(value => `"${String(value).replaceAll('"', '""')}"`).join(',')).join('\n') + '\n';
const instanceKeys = new Set(instances.map(row => `${row.logical_id}/${row.instance_key}`));
assert.equal(instanceKeys.size, instances.length);
assert.equal(scenarios.length, instances.length * 8);
assert.equal(new Set(scenarios.map(row => `${row.logical_id}/${row.instance_key}/${row.profile}`)).size, scenarios.length);
for (const item of findings) {
  assert(instanceKeys.has(`${item.id}/${item.key}`));
  if (item.assertion) {
    const [file, needle] = item.assertion.split('#');
    assert(read(file).includes(needle), item.assertion);
  }
  if (item.metadata) assert(fs.existsSync(path.resolve(docs, item.metadata)), item.metadata);
}
assert(scenarios.every(row => row.remaining && (!row.scope || row.evidence)));
assert.equal(scenarios.filter(row => row.status === '不适用').length, 8);
for (const [file, rows] of [['step4-round9-logical.csv', logical], ['step4-round9-instances.csv', instances], ['step4-round9-scenarios.csv', scenarios]]) {
  const content = serialize(rows);
  // Verification tolerates Git's platform-specific checkout line endings.
  if (process.argv.includes('--write')) fs.writeFileSync(path.join(docs, file), content);
  else assert.equal(read(file).replaceAll('\r\n', '\n'), content, file);
}
const tally = (rows, field) => rows.reduce((counts, row) => ({...counts, [row[field]]: (counts[row[field]] ?? 0) + 1}), {});
console.log(JSON.stringify({logicalControls: baseline.length, instances: instances.length, instanceKinds: tally(instances, 'kind'),
  scenarios: scenarios.length, statuses: tally(scenarios, 'status'), observations: findings.length,
  controlsWithObservations: new Set(findings.map(item => item.id)).size, logicalStatuses: tally(logical, 'status'), allOriginalGoalsAccepted: false}));
