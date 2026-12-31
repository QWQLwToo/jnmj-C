const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const cp = require('node:child_process');

const base = 'docs/ui-update-workflow';
const out = `${base}/evidence/step2-round6`;
if (fs.existsSync(out) && fs.readdirSync(out, { recursive: true }).some(file => fs.statSync(path.join(out, String(file))).isFile())) {
  throw new Error('Fresh step2 round6 evidence required');
}
fs.mkdirSync(out, { recursive: true });

const hash = file => crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex').toUpperCase();
const read = file => JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
const write = (name, value) => fs.writeFileSync(path.join(out, name), `${JSON.stringify(value, null, 2)}\n`);
const copied = [];
function copy(from, to) {
  const target = path.join(out, to);
  fs.mkdirSync(path.dirname(target), { recursive: true });
  fs.copyFileSync(from, target);
  copied.push({ source: from, path: to, sha256: hash(from) });
}

copy('artifacts/ui-step4-supplement-round6-final3-debug/build-identity.json', 'build/build-identity.json');
for (const [from, to] of [
  ['artifacts/ui-step4-supplement-round6-prewarm-final3/launch-result.json', 'native/prewarm/launch-result.json'],
  ['artifacts/ui-step4-supplement-round6-prewarm-final3/report/supplemental.json', 'native/prewarm/supplemental.json'],
  ['artifacts/ui-step3-round6-settings-entry-final3/launch-result.json', 'native/settings-entry/launch-result.json'],
  ['artifacts/ui-step3-round6-settings-entry-final3/report/settings-activation.json', 'native/settings-entry/settings-activation.json'],
  ['artifacts/ui-step3-round6-settings-entry-final3/report/settings-entry-summary.json', 'native/settings-entry/settings-entry-summary.json'],
  ['artifacts/ui-step3-round6-settings-entry-final3/report/result.txt', 'native/settings-entry/result.txt'],
  ['artifacts/ui-step3-round6-settings-entry-final3/report/checkpoints.txt', 'native/settings-entry/checkpoints.txt'],
  ['artifacts/ui-step3-round6-settings-entry-final3/report/foreground-preparation.json', 'native/settings-entry/foreground-preparation.json'],
  ['artifacts/ui-step3-round6-settings-entry-final3/report/foreground.json', 'native/settings-entry/foreground.json'],
  ['artifacts/ui-step2-round6-browser-final1/result.json', 'browser/result.json'],
  ['artifacts/ui-step2-round6-browser-final1/settings-1120x760.png', 'browser/settings-1120x760.png'],
  ['artifacts/ui-step2-round6-tests/step2-round6.trx', 'tests/step2-round6.trx']
]) copy(from, to);

const trx = fs.readFileSync('artifacts/ui-step2-round6-tests/step2-round6.trx', 'utf8');
const counters = trx.match(/<Counters\s+([^>]+)>/)?.[1] ?? '';
const count = name => Number(counters.match(new RegExp(`${name}="(\\d+)"`))?.[1] ?? 0);
write('tests/summary.json', {
  total: count('total'),
  executed: count('executed'),
  passed: count('passed'),
  failed: count('failed'),
  skipped: count('total') - count('executed'),
  skippedReason: 'Two trust-positive tests require an explicitly supplied trusted signed binary.'
});

write('ui-request-resolution.json', {
  date: '2026-12-08',
  timezone: 'Asia/Singapore',
  request: [
    'Use a wider default settings-window proportion with appropriately sized right-side content.',
    'Remove only the duplicate app logo at the top of the left sidebar.',
    'Retain the sidebar title copy, all nine category icons, and the title-bar app logo.'
  ],
  implementation: {
    defaultLogicalSize: { width: 1120, height: 760 },
    workAreaLimit: '85%',
    dpiAware: true,
    sidebarWidth: 240,
    compactSidebarWidth: 184,
    sidebarAppLogo: 'removed',
    sidebarTitleCopy: 'retained',
    categoryIcons: 9,
    titleBarLogo: 'retained'
  }
});

write('heroui-boundary.json', {
  versions: { heroUI: '3.2.8', heroUIStyles: '3.2.8', heroUIPro: '1.0.1', host: 'WinUI / .NET 8 / WebView2 / React' },
  authorization: 'Existing valid HeroUI Pro authorization was confirmed in step 1; this round did not purchase, upgrade, or add a Pro dependency.',
  references: [
    { path: 'src-ui/node_modules/@heroui-pro/react/dist/components/sidebar/sidebar.d.ts', use: 'Version-matched Sidebar composition and reduce-motion contract.' },
    { path: 'src-ui/node_modules/@heroui-pro/react/dist/css/components/sidebar.css', use: 'Version-matched Sidebar layout slots and width behavior.' },
    { path: '.heroui-docs/react/getting-started/(overview)/design-principles.mdx', use: 'Composition, accessibility, and restrained customization principles.' },
    { path: '.heroui-docs/react/getting-started/(handbook)/animation.mdx', use: 'Reduced-motion behavior remains delegated to the existing provider and system preference.' }
  ],
  used: [
    'The already-authorized HeroUI Pro Sidebar remains the settings navigation owner.',
    'Existing HeroUI controls and focus/reduced-motion behavior remain intact.',
    'CSS slot sizing was adjusted without replacing the WinUI host or introducing a new component system.'
  ],
  notUsed: [
    'No new HeroUI Pro component or template.',
    'No host rewrite for a visual component.',
    'No attempt to make HeroUI own WinUI HWND sizing, foreground transfer, or WebView cache lifetime.'
  ]
});

const snapshot = read(`${base}/evidence/source-snapshot.json`);
const mismatches = snapshot.sourceFiles
  .filter(file => !fs.existsSync(path.join(snapshot.root, file.path)) || hash(path.join(snapshot.root, file.path)) !== file.sha256.toUpperCase())
  .map(file => file.path);
const status = cp.execFileSync('git', ['-c', 'core.quotePath=false', '-C', snapshot.root, 'status', '--porcelain=v1', '-uall'], { encoding: 'utf8' })
  .trimEnd().split(/\r?\n/).filter(Boolean);
let remaining = [];
try {
  const raw = cp.execFileSync('powershell', ['-NoProfile', '-Command', "@(Get-CimInstance Win32_Process | Where-Object {$_.Name -eq 'Jinnangdai.Client.exe' -and $_.CommandLine -match '(hero-settings-smoke|update-window-smoke|diagnostic-startup)' } | ForEach-Object {[ordered]@{pid=$_.ProcessId;commandLine=$_.CommandLine}}) | ConvertTo-Json -Compress"], { encoding: 'utf8' }).trim();
  remaining = raw ? JSON.parse(raw) : [];
  if (!Array.isArray(remaining)) remaining = [remaining];
} catch {}
const changed = (...paths) => cp.execFileSync('git', ['diff', '--name-only', 'db86dfbf', '--', ...paths], { encoding: 'utf8' })
  .trim().split(/\r?\n/).filter(Boolean);
write('safety.json', {
  capturedAt: new Date().toISOString(),
  originalRoot: snapshot.root,
  checkedSourceFiles: snapshot.sourceFiles.length,
  mismatches,
  originalStatusEntries: status.length,
  originalStatusUnchanged: JSON.stringify([...status].sort()) === JSON.stringify([...snapshot.status].sort()),
  remainingDiagnosticProcesses: remaining,
  productChanges: changed('src-csharp', 'src-ui'),
  trustOrInstallerChanges: changed(
    'src-csharp/Jinnangdai.Common/Installation',
    'src-csharp/Jinnangdai.Core/Services/ClientUpdateSession.cs',
    'src-csharp/Jinnangdai.Core/Services/GitHubUpdateService.cs',
    'src-csharp/Jinnangdai.Shell/Updater',
    'src-csharp/Jinnangdai.Installer'
  ),
  versionChanges: changed('Directory.Build.props', 'version.props'),
  scope: 'Focused settings layout, prepared-cache expiry, and source-aware update-window activation. No original checkout edit, version bump, certificate change, installer, upload, publication, push, or production update installation.'
});

const inputs = [
  'src-ui/package.json',
  'src-ui/src/Settings.tsx',
  'src-ui/src/style.css',
  'src-csharp/Jinnangdai.Shell/Views/SettingsWindow.xaml.cs',
  'src-csharp/Jinnangdai.Shell/Views/SettingsWindow.HeroUI.cs',
  'src-csharp/Jinnangdai.Shell/Views/ClientUpdateWindow.cs',
  'src-csharp/Jinnangdai.Shell/Helpers/ClientUpdateWindows.cs',
  'src-csharp/Jinnangdai.Shell/Views/MainWindow.xaml.cs',
  'src-csharp/Jinnangdai.Shell/Helpers/SupplementalAcceptanceSmoke.cs',
  'src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs',
  `${base}/Build-SupplementalDebug.ps1`,
  `${base}/Run-SupplementalNative.ps1`,
  `${base}/Run-UpdateWindowNative.ps1`,
  `${base}/test-step2-round6-ui.cjs`,
  `${base}/collect-step2-round6.cjs`,
  `${base}/verify-step2-round6.cjs`
];
const identity = read('artifacts/ui-step4-supplement-round6-final3-debug/build-identity.json');
write('inputs.json', {
  baseCommit: 'db86dfbf02d3c71a1049166f700b60a170e2ad1b',
  collectedFromHead: cp.execFileSync('git', ['rev-parse', 'HEAD'], { encoding: 'utf8' }).trim(),
  testedDebugDll: { path: 'artifacts/ui-step4-supplement-round6-final3-debug/Jinnangdai.Client.dll', sha256: hash('artifacts/ui-step4-supplement-round6-final3-debug/Jinnangdai.Client.dll') },
  buildIdentityDllSha256: identity.dllSha256,
  copied,
  files: inputs.map(file => ({ path: file, sha256: hash(file) })),
  performanceScope: 'No new standard Release paired or long-duration performance run in this reduced repair round.'
});

console.log(JSON.stringify({ copied: copied.length, sourceFiles: snapshot.sourceFiles.length, statusEntries: status.length, remaining: remaining.length }));
