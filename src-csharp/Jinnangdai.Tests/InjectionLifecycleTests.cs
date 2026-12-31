using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

// Execute the generated JavaScript, so document-start exceptions and partial
// initialization failures are covered rather than only checking script text.
public class InjectionLifecycleTests
{
    [Theory]
    [InlineData("early-document")]
    [InlineData("game-document-readiness")]
    [InlineData("all-channel-documents")]
    [InlineData("shared-identity")]
    [InlineData("identity-getters")]
    [InlineData("identity-confirmation")]
    [InlineData("identity-lifecycle")]
    [InlineData("runtime-version-reports")]
    [InlineData("landing-fit")]
    [InlineData("viewport-controller")]
    [InlineData("ads")]
    [InlineData("ad-login")]
    [InlineData("retry")]
    [InlineData("xhr-isolation")]
    [InlineData("update")]
    [InlineData("qq")]
    [InlineData("wx")]
    [InlineData("bilibili")]
    [InlineData("steam")]
    [InlineData("oppo")]
    [InlineData("xiaomi")]
    [InlineData("vivo")]
    [InlineData("huawei")]
    [InlineData("honor")]
    public async Task GeneratedBridgeAndEnhancementsRunThroughLifecycle(string mode)
    {
        string dir = Path.Combine(Path.GetTempPath(), "jnd-js-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "payload"));
        try
        {
            File.WriteAllText(Path.Combine(dir, "payload", "daxiaochao.user.js"), "window.smallRuns = (window.smallRuns || 0) + 1;");
            File.WriteAllText(Path.Combine(dir, "payload", "jinnangdai.runtime.js"), "if (++window.runtimeAttempts === 1) throw new Error('transient'); window.runtimeRuns = (window.runtimeRuns || 0) + 1;");
            File.WriteAllText(Path.Combine(dir, "payload", "unified-login.user.js"), @"
                window.__JND_UNIFIED_LOGIN = {
                    start(provider) { window.starts.push(provider); window.state = { provider, stage: 'scan', qr: 'data:image/png;base64,AQID' }; window.subscriber?.(window.state); },
                    cancel() { window.state = { busy: false }; },
                    get() { return window.state; },
                    subscribe(cb) { window.subscriber = cb; }
                };");
            string updateCore = "";
            if (mode == "update")
            {
                string? probe = AppContext.BaseDirectory;
                while (probe != null && !File.Exists(Path.Combine(probe, "src-csharp", "Jinnangdai.Resources", "Payload", "jinnangdai.runtime.js"))) probe = Directory.GetParent(probe)?.FullName;
                Assert.NotNull(probe);
                updateCore = File.ReadAllText(Path.Combine(probe!, "src-csharp", "Jinnangdai.Resources", "Payload", "jinnangdai.runtime.js")).Split("(function installJinnangdaiBrowserUpdateHost", 2)[0];
            }
            var injector = new ScriptInjector(dir, Path.Combine(dir, "runtime-cache"), Path.Combine(dir, "builtin-plugins"));
            var plugin = new PluginMeta { Id = "counter", Match = new() { "https://game.4399iw2.com/*" }, Code = "window.pluginRuns = (window.pluginRuns || 0) + 1;" };
            string bootstrap = injector.BuildBootstrapScript(3, "4399");
            string custom = CustomPluginScript.Build(new[] { plugin }, 3, new GmStorageHost(Path.Combine(dir, "gm")));
            string enhancement = injector.BuildGameEnhancementsScript(3, "4399", new[] { plugin });
            string viewportEnabledEnhancement = injector.BuildGameEnhancementsScript(3, "4399", new[] { plugin }, GameViewportMode.Manual);
            string viewportSmart = injector.BuildGameViewportModeScript(GameViewportMode.SmartMatch);
            string viewportManual = injector.BuildGameViewportModeScript(GameViewportMode.Manual, handlesVisible: true);
            string viewportOff = injector.BuildGameViewportModeScript(GameViewportMode.Disabled);
            string viewportScale = injector.BuildGameViewportFitScaleScript(0.5);
            var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
            start.ArgumentList.Add("-e");
            start.ArgumentList.Add(Harness);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { bootstrap, custom, enhancement, viewportEnabledEnhancement, viewportSmart, viewportManual, viewportOff, viewportScale, mode, updateCore }));
            process.StandardInput.Close();
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
            catch (TimeoutException)
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                await process.WaitForExitAsync();
                throw new InvalidOperationException($"Node harness did not exit. stdout={await stdout}; stderr={await stderr}");
            }
            Assert.True(process.ExitCode == 0, await stderr + await stdout);
        }
        finally { Directory.Delete(dir, true); }
    }

    private const string Harness = """
        const vm = require('node:vm'), assert = require('node:assert/strict'), crypto = require('node:crypto');
        let input = ''; process.stdin.on('data', chunk => input += chunk);
        process.stdin.on('end', async () => { try {
            const data = JSON.parse(input);
            function create(url, early = false, viewport = null) {
                const messages = [], observers = [], timers = [], handlers = {}, styles = [], windowEvents = {}, documentEvents = {};
                const parent = { style: {}, appendChild(el) { styles.push(el); el.isConnected = true; } };
                const doc = { head: early ? null : parent, documentElement: early ? null : parent, nodes: [],
                    createElement: tag => ({
                        tagName: tag, style: {}, children: [], attributes: {}, listeners: {},
                        setAttribute(name, value) { this.attributes[name] = value; },
                        getAttribute(name) { return this.attributes[name] ?? null; },
                        addEventListener(type, cb) { (this.listeners[type] ||= []).push(cb); },
                        appendChild(el) { this.children.push(el); el.parentNode = this; el.isConnected = true; },
                        remove() { this.isConnected = false; },
                        setPointerCapture() {}, focus() {}
                    }), addEventListener: (type, cb) => (documentEvents[type] ||= []).push(cb),
                    removeEventListener() {}, getElementById: () => null, querySelector: () => null,
                    querySelectorAll(selector) {
                        if (selector === 'iframe[src],img[src]') return this.nodes.filter(n => ['iframe','img'].includes(n.tagName) && n.getAttribute('src'));
                        return this.nodes.filter(n => n.matches?.(selector));
                    } };
                if (viewport) {
                    doc.body = { querySelectorAll: () => [] };
                    doc.stage = { offsetWidth: 1600, offsetHeight: 900 };
                    doc.querySelector = selector => selector === '.container' ? doc.stage : null;
                }
                const timeout = (cb, delay) => { timers.push({ cb, delay }); return timers.length; };
                const clear = () => {};
                const c = vm.createContext({ URL, crypto, TextEncoder, TextDecoder, btoa, atob, console: { log() {}, error() {}, warn() {} },
                    document: doc, location: new URL(url), MutationObserver: class {
                        constructor(cb) { observers.push(cb); } observe() {} disconnect() {}
                    }, chrome: { webview: { postMessage: msg => messages.push(msg),
                        addEventListener: (type, cb) => (handlers[type] ||= []).push(cb),
                        removeEventListener: (type, cb) => { handlers[type] = (handlers[type] || []).filter(fn => fn !== cb); } } },
                    setInterval: (cb, delay) => { timers.push({ cb, delay }); return timers.length; }, clearInterval() {}, setTimeout: timeout, clearTimeout: clear,
                    addEventListener: (type, cb) => (windowEvents[type] ||= []).push(cb),
                    removeEventListener: (type, cb) => { windowEvents[type] = (windowEvents[type] || []).filter(fn => fn !== cb); },
                    sessionStorage: { getItem: () => null, setItem() {}, removeItem() {} },
                    navigator: { userAgent: 'TestBrowser/1.0' }, runtimeAttempts: 0, starts: [], state: { busy: false } });
                c.window = c; c.top = c; c.self = c;
                c.__JND_REPORT_TOKEN = 'test-document-token';
                if (viewport) { c.innerWidth = viewport.width; c.innerHeight = viewport.height; }
                vm.runInContext(data.bootstrap, c);
                vm.runInContext(data.custom, c);
                timers.filter(t=>t.delay===0).forEach(t=>t.cb());
                return { c, messages, observers, timers, styles, parent, windowEvents, documentEvents,
                    send: msg => handlers.message.forEach(cb => cb({ data: msg })) };
            }
            if (data.mode === 'shared-identity') {
                for (const slot of [3, 8]) {
                    const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                    a.c.__JND_HOST.slot = slot;
                    let result = vm.runInContext(data.enhancement, a.c);
                    if (!result.ok) result = vm.runInContext(data.enhancement, a.c);
                    assert.equal(result.ok, true, JSON.stringify(result));
                    a.c.__JND = { getAccountStatus: () => ({ selfNickname: 'account-' + slot, selfUserId: String(slot) }), onAccountStatus() {} };
                    a.timers.filter(t => t.delay === 500).at(-1).cb();
                    const identity = a.messages.find(m => m.type === 'account-identity');
                    assert.equal(identity?.slot, slot);
                    assert.equal(identity?.userId, String(slot));
                }
            } else if (data.mode === 'identity-confirmation') {
                const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                vm.runInContext(data.enhancement, a.c);
                vm.runInContext(data.enhancement, a.c);
                let account = { selfNickname: '缓存账号', selfUserId: 'old', authState: 'cached', sessionConfirmed:false };
                a.c.__JND = { getAccountStatus:()=>account, getPlayerState:()=>({ selfUserId:'old', selfNickname:'缓存账号' }) };
                a.timers.filter(t => t.delay === 500).at(-1).cb();
                const identities = () => a.messages.filter(m => m.type === 'account-identity');
                assert.equal(identities().length, 0);
                const poll = a.timers.filter(t => t.delay === 5000).at(-1);
                account = { selfNickname:'新账号', selfUserId:'new', authState:'confirmed', sessionConfirmed:true };
                poll.cb();
                assert.equal(identities().at(-1).userId, 'new');
                account = { authState:'signed-out', sessionConfirmed:false };
                poll.cb();
                assert.equal(identities().at(-1).userId, '');
            } else if (data.mode === 'identity-getters' || data.mode === 'identity-lifecycle') {
                const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                let result = vm.runInContext(data.enhancement, a.c);
                if (!result.ok) result = vm.runInContext(data.enhancement, a.c);
                assert.equal(result.ok, true, JSON.stringify(result));
                let nickname = '初始昵称', disposed = 0, listener;
                a.c.__JND = {
                    getAccountStatus() { throw new Error('not ready'); },
                    getPlayerState: () => ({ domains: { identity: { value: { selfNickname: nickname, selfUserId: '42' } } } })
                };
                if (data.mode === 'identity-lifecycle') Object.assign(a.c.__JND, {
                    onAccountStatus() { throw new Error('unsupported'); },
                    onPlayerState(cb) { listener = cb; return () => disposed++; }
                });
                a.timers.filter(t => t.delay === 500).at(-1).cb();
                const identities = () => a.messages.filter(m => m.type === 'account-identity');
                assert.equal(identities().at(-1).nickname, nickname);
                const poll = a.timers.filter(t => t.delay === 5000).at(-1);
                assert(poll, 'getter fallback must remain available');
                poll.cb();
                assert.equal(identities().length, 1, 'unchanged identity is coalesced');
                nickname = '更新昵称'; poll.cb();
                assert.equal(identities().at(-1).nickname, nickname);
                a.windowEvents.pagehide.forEach(cb => cb({ persisted: true }));
                assert.equal(disposed, 0, 'a cached document still owns its listeners');
                nickname = '返回缓存页面'; poll.cb();
                assert.equal(identities().at(-1).nickname, nickname);
                a.windowEvents.pagehide.forEach(cb => cb({ persisted: false }));
                nickname = '过期昵称'; poll.cb();
                listener?.({ selfNickname: nickname, selfUserId: '42' });
                assert.equal(identities().length, 3, 'no reports after document teardown');
                assert.equal(disposed, data.mode === 'identity-lifecycle' ? 1 : 0);
            } else if (data.mode === 'runtime-version-reports') {
                const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                assert.equal(vm.runInContext(data.enhancement, a.c).ok, false);
                assert(!a.messages.some(m => m.type === 'runtime-version-report' && m.component === 'jinnangdai'));
                assert.equal(vm.runInContext(data.enhancement, a.c).ok, true);
                const versions = a.messages.filter(m => m.type === 'runtime-version-report');
                assert(versions.some(m => m.component === 'daxiaochao'));
                assert(versions.some(m => m.component === 'jinnangdai' && m.version === a.c.__JND_RUNTIME_OWNER.version));
                assert(versions.every(m => m.documentToken === 'test-document-token'));
            } else if (data.mode === 'early-document') {
                const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php', true);
                assert(!a.messages.some(m => m.type === 'request-game-enhancements'));
                a.c.Laya = {stage:{}};
                a.c.document.getElementById = id => id === 'layaCanvas' ? {} : null;
                a.timers.filter(t => t.delay === 250).at(-1).cb();
                assert(a.messages.some(m => m.type === 'request-game-enhancements'));
                a.c.document.documentElement = a.parent; a.observers.forEach(cb => cb());
                assert(a.styles.some(s => s.id === 'jnd-landing-trim'));
            } else if (data.mode === 'game-document-readiness') {
                const wrapper = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                const game = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                const requests = a => a.messages.filter(m => m.type === 'request-game-enhancements').length;
                wrapper.c.document.querySelector = () => null;
                // A channel shell's iframe is not its own engine/canvas.
                wrapper.c.Laya = {stage:{}};
                wrapper.timers.filter(t => t.delay === 250).at(-1).cb();
                assert.equal(requests(wrapper), 0);
                game.c.Laya = {stage:{}};
                game.c.document.querySelector = selector => selector === 'canvas' ? {} : null;
                const ready = game.timers.filter(t => t.delay === 250).at(-1);
                ready.cb(); ready.cb();
                assert.equal(requests(game), 1, 'the real game document requests once');
                wrapper.windowEvents.pagehide.slice().forEach(cb => cb({persisted:false}));
                wrapper.c.document.querySelector = () => ({});
                wrapper.timers.filter(t => t.delay === 250).at(-1).cb();
                assert.equal(requests(wrapper), 0, 'closed documents cannot restart components');
            } else if (data.mode === 'all-channel-documents') {
                for (const url of ['https://web.sanguosha.com/10/pc/index.php',
                    'https://game.4399iw2.com/yxxsgs/pc/index.php',
                    'https://app1107877410.qqopenapp.com/pc/qqLobby_index.php',
                    'https://wan.baidu.com/game?gameId=19793616',
                    'https://sgsszn.wan.360.cn/game_login.php']) {
                    const a = create(url, true);
                    assert.equal(a.c.__JND_IS_GAME_DOCUMENT(), true, url);
                    assert.equal(a.c.__JND_HOST_FRAME_COORDINATOR.allowsOrigin(new URL(url).origin), true, url);
                    assert(!a.messages.some(m=>m.type==='request-game-enhancements'), 'wait for local canvas');
                    a.c.Laya = {stage:{}};
                    a.c.document.getElementById = id => id === 'layaCanvas' ? {} : null;
                    const ready = a.timers.filter(t=>t.delay===250).at(-1);
                    ready.cb(); ready.cb();
                    assert.equal(a.messages.filter(m=>m.type==='request-game-enhancements').length, 1, url);
                }
                for (const url of ['https://my.4399.com/yxsgs/',
                    'https://qqgame.qq.com/webappframe/?appid=10951',
                    'https://wan.baidu.com/gamedetail?gameId=19793616',
                    'https://web.sanguosha.com/login/x/index']) {
                    const a = create(url, true);
                    assert.equal(a.c.__JND_IS_GAME_DOCUMENT(), false, url);
                    assert(a.c.__JND_DOT_FRAME_COORD?.ready, 'shell must coordinate without starting components');
                    assert.equal(a.c.runtimeAttempts, 0);
                }
            } else if (data.mode === 'landing-fit') {
                const a = create('https://web.sanguosha.com/login/x/index', false, { width: 1280, height: 720 });
                a.timers.find(t => t.delay === 500).cb();
                const fitStyle = a.styles.find(s => s.id === 'jnd-landing-fit');
                assert(fitStyle);
                assert.match(fitStyle.textContent, /\.container,.video-bg,.bg-ani\{transform:scale\(0\.8\)!important;transform-origin:center center!important\}/);
                assert.equal(a.c.document.documentElement.style.zoom, undefined);
                a.c.innerWidth = 2048; a.c.innerHeight = 1140;
                a.windowEvents.resize.slice().forEach(cb => cb());
                a.timers.filter(t => t.delay === 80).at(-1).cb();
                assert.doesNotMatch(fitStyle.textContent, /transform:scale\(/);
            } else if (data.mode === 'viewport-controller') {
                const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php', false, { width: 1768, height: 1142 });
                const properties = { width: ['100%', ''], height: ['100%', ''], left: ['0px', ''], top: ['0px', ''],
                    'max-width': ['100%', ''], 'max-height': ['100%', ''] };
                const canvas = {
                    width: 1600, height: 900, hasAttribute: name => name === 'width' || name === 'height',
                    style: {
                        getPropertyValue: name => properties[name]?.[0] || '',
                        getPropertyPriority: name => properties[name]?.[1] || '',
                        setProperty(name, value, priority) { properties[name] = [value, priority || '']; },
                        removeProperty(name) { properties[name] = ['', '']; }
                    },
                    contains: () => false,
                    getBoundingClientRect: () => {
                        const value = (name, fallback) => {
                            const raw = properties[name]?.[0] || '';
                            return raw.endsWith('px') ? Number.parseFloat(raw) : fallback;
                        };
                        return {left:value('left',0),top:value('top',0),width:value('width',1600),height:value('height',900)};
                    }
                };
                a.c.innerWidth = 1768; a.c.innerHeight = 1142;
                a.c.requestAnimationFrame = callback => callback();
                a.c.document.stage.getBoundingClientRect = () => ({left:0,top:0,width:1768,height:1142});
                canvas.parentElement = a.c.document.stage;
                a.c.document.querySelector = selector => selector === 'canvas#layaCanvas' ? canvas : null;
                a.c.document.body.querySelectorAll = () => [];
                let result = vm.runInContext(data.viewportEnabledEnhancement, a.c);
                if (!result.ok) result = vm.runInContext(data.viewportEnabledEnhancement, a.c);
                assert.equal(result.ok, true, JSON.stringify(result));
                a.c.__JND_GAME_VIEWPORT_FIT_CONTROLLER.refresh();
                assert.equal(properties.width[0], '1768px');
                assert.equal(properties.height[0], '994px');
                assert.equal(properties.top[0], '74px');
                assert.equal(properties.left[0], '0px');

                a.c.innerWidth = 1200; a.c.innerHeight = 600;
                a.c.document.stage.getBoundingClientRect = () => ({left:0,top:0,width:1200,height:600});
                a.windowEvents.resize.slice().forEach(cb => cb());
                a.c.__JND_GAME_VIEWPORT_FIT_CONTROLLER.refresh();
                assert.equal(properties.width[0], '1066px');
                assert.equal(properties.height[0], '600px');
                assert.equal(properties.left[0], '67px');
                assert.equal(properties.top[0], '0px');

                a.c.innerWidth = 550; a.c.innerHeight = 450;
                a.c.document.stage.getBoundingClientRect = () => ({left:0,top:0,width:550,height:450});
                const dock = { contains: () => false, getBoundingClientRect: () => ({left:310,top:0,right:550,bottom:450,width:240,height:450}) };
                a.c.getComputedStyle = () => ({display:'block',visibility:'visible',position:'fixed'});
                a.c.document.body.querySelectorAll = () => [dock];
                a.windowEvents.resize.slice().forEach(cb => cb());
                a.c.__JND_GAME_VIEWPORT_FIT_CONTROLLER.refresh();
                assert.equal(properties.width[0], '310px');
                assert.equal(properties.height[0], '174px');
                assert.equal(properties.left[0], '0px');
                assert.equal(properties.top[0], '138px');

                vm.runInContext(data.viewportScale, a.c);
                a.c.__JND_GAME_VIEWPORT_FIT_CONTROLLER.setHandlesVisible(true);
                assert.equal(properties.width[0], '155px');
                assert.equal(properties.height[0], '87px');
                const viewportMessages = () => a.messages.filter(m => m.type === 'jnd-game-viewport-scale');
                assert.equal(viewportMessages().length, 0);
                const overlay = a.styles.find(s => s.attributes?.['aria-label'] === '调整游戏画面大小');
                const southeastHandle = overlay.children[3];
                const startRect = canvas.getBoundingClientRect();
                const pointerEvent = (x, y) => ({
                    clientX:x, clientY:y, pointerId:1,
                    preventDefault() {}, stopPropagation() {}
                });
                southeastHandle.listeners.pointerdown[0](pointerEvent(startRect.left + startRect.width, startRect.top + startRect.height));
                a.windowEvents.pointermove[0](pointerEvent(startRect.left + startRect.width + 10, startRect.top + startRect.height + 5));
                assert.equal(viewportMessages().length, 0);
                const resized = canvas.getBoundingClientRect();
                assert(resized.width <= 310 && resized.height <= 174);
                assert(Math.abs(resized.width / resized.height - 16 / 9) < 0.02);
                a.windowEvents.pointerup[0](pointerEvent(resized.left + resized.width, resized.top + resized.height));
                assert.equal(viewportMessages().length, 1);
                assert(viewportMessages()[0].scale > 0.5 && viewportMessages()[0].scale < 1);

                vm.runInContext(data.viewportSmart, a.c);
                assert.equal(a.styles.some(s => s.id === 'jnd-game-viewport-handles' && s.isConnected), false);
                vm.runInContext(data.viewportManual, a.c);
                assert.equal(a.styles.some(s => s.id === 'jnd-game-viewport-handles' && s.isConnected), true);
                vm.runInContext(data.viewportOff, a.c);
                assert.equal(properties.width[0], '100%');
                assert.equal(properties.height[0], '100%');
                assert.equal(properties['max-width'][0], '100%');
            } else if (data.mode === 'ads') {
                const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                const makeNode = (tagName, src, matches) => ({ tagName, removed:false,
                    getAttribute: name => name === 'src' ? src : null,
                    matches: selector => matches && selector.includes('.game-ad'),
                    remove() { this.removed = true; } });
                const ad = makeNode('img', 'https://securepubads.g.doubleclick.net/tag.js', true);
                const gameAsset = makeNode('img', 'https://cdn.sanguosha.com/res/cards.png', false);
                a.c.document.nodes.push(ad, gameAsset);
                a.observers[0]();
                assert.equal(ad.removed, true);
                assert.equal(gameAsset.removed, false);
            } else if (data.mode === 'ad-login') {
                const a = create('https://web.sanguosha.com/10/pc/index.php');
                assert.equal(a.c.__JND_GAME_AD_BLOCK, undefined);
            } else if (data.mode === 'retry') {
                const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                assert.equal(vm.runInContext(data.enhancement, a.c).ok, false);
                assert.equal(a.c.__JND_RUNTIME_STARTED, false);
                const retryResult = vm.runInContext(data.enhancement, a.c); assert.equal(retryResult.ok, true, JSON.stringify(retryResult));
                assert.equal(vm.runInContext(data.enhancement, a.c).ok, true);
                assert.equal(a.c.smallRuns, 1); assert.equal(a.c.runtimeRuns, 1); assert.equal(a.c.pluginRuns, 1);
                assert.equal(a.c.__JND_RUNTIME_OWNER.channel, '4399-new');
                assert.equal(a.c.__JND_ENHANCEMENTS_IN_PROGRESS, false);
                const versions = a.messages.filter(m => m.type === 'runtime-version-report');
                assert(versions.some(m => m.component === 'jinnangdai'));
                assert(versions.some(m => m.component === 'daxiaochao'));
                assert(versions.every(m => m.documentToken === 'test-document-token'));
            } else if (data.mode === 'xhr-isolation') {
                const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                const b = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                a.c.GM_xmlhttpRequest({url:'https://sh-sgs.net/a'}); b.c.GM_xmlhttpRequest({url:'https://sh-sgs.net/a'});
                assert.notEqual(a.messages.find(m => m.type === 'gm-xhr').reqId, b.messages.find(m => m.type === 'gm-xhr').reqId);
            } else if (data.mode === 'update') {
                const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php');
                vm.runInContext(data.updateCore, a.c);
                const bytes = new TextEncoder().encode('// verified next runtime');
                const hash = crypto.createHash('sha256').update(bytes).digest('hex');
                const metadata = { schema: 1, channel: 'stable', version: '9.0.0', publishedAt: '2026-10-22T00:00:00Z', minimum: { shell: '99.0.0' },
                    runtime: { url: 'https://sh-sgs.net/script/next.js', sha256: hash, bytes: bytes.length } };
                const take = async type => {
                    for (let i = 0; i < 30; i++) {
                        const index = a.messages.findIndex(m => m.type === type);
                        if (index >= 0) return a.messages.splice(index, 1)[0];
                        await new Promise(resolve => setImmediate(resolve));
                    }
                    throw new Error('Missing ' + type);
                };
                const respond = (msg, value, error) => a.send({type:'jnd-runtime-cache-result', requestId: msg.requestId, value, error});
                const checking = a.c.__JND_BOOTSTRAP.checkMetadata();
                const request = await take('gm-xhr');
                assert.equal(request.details.headers['User-Agent'], 'TestBrowser/1.0');
                a.send({type:'jnd-gm-xhr-response', reqId: request.reqId, payload:{kind:'load',status:200,responseText:JSON.stringify(metadata)}});
                respond(await take('jnd-runtime-cache'), null);
                assert.equal((await checking).phase, 'available');
                const download = a.c.__JND_BOOTSTRAP.downloadUpdate();
                const payloadRequest = await take('gm-xhr');
                a.send({type:'jnd-gm-xhr-response', reqId:payloadRequest.reqId,payload:{kind:'load',status:200,responseBase64:Buffer.from(bytes).toString('base64')}});
                const digest = await take('jnd-runtime-cache'); assert.equal(digest.operation, 'sha256');
                respond(digest, crypto.createHash('sha256').update(Buffer.from(digest.payload,'base64')).digest('hex'));
                const commit = await take('jnd-runtime-cache'); assert.equal(commit.operation,'commit');
                assert.equal(commit.payload.sha256,hash);
                assert.equal(commit.payload.minimum.shell,'99.0.0'); respond(commit,true);
                assert.equal((await download).phase,'ready');
                assert.equal(a.c.__JND_BOOTSTRAP.getUpdateState().ready,true);
            } else {
                const a = create('https://web.sanguosha.com/login/x/index', true);
                a.send({ type: 'jnd-login-bridge-ping', generation: 8 });
                a.send({ type: 'jnd-login-start', provider: data.mode, requestId: 42 });
                a.timers.find(t => t.delay === 100)?.cb();
                await new Promise(resolve => setImmediate(resolve));
                assert(a.messages.some(m => m.type === 'jnd-login-bridge-ready' && m.generation === 8));
                assert.equal(a.c.starts[0], data.mode);
                assert(a.messages.some(m => m.type === 'jnd-login-state' && m.requestId === 42 && m.requestProvider === data.mode));
                const afterScan = a.messages.length;
                a.c.subscriber(a.c.state);
                assert.equal(a.messages.length, afterScan);
                assert.equal(a.timers.some(t => t.delay === 400), false);
                a.send({ type: 'jnd-login-cancel', requestId: 42 });
                const before = a.messages.length;
                a.c.subscriber({ provider: data.mode, stage: 'scan', qr: 'old' });
                assert.equal(a.messages.length, before);
                a.send({ type: 'jnd-login-start', provider: data.mode, requestId: 43 });
                await new Promise(resolve => setImmediate(resolve));
                assert(a.messages.some(m => m.type === 'jnd-login-state' && m.requestId === 43));
            }
        } catch (error) { console.error(error); process.exitCode = 1; } });
        """;
}

public class GameViewportScriptTests
{
    [Theory]
    [InlineData("content-fit")]
    [InlineData("nested-content")]
    [InlineData("content-lifecycle")]
    [InlineData("corners")]
    [InlineData("clipping")]
    [InlineData("restore")]
    [InlineData("idempotence")]
    [InlineData("fallback")]
    [InlineData("offset-parent")]
    [InlineData("keyboard")]
    [InlineData("input-mapping")]
    [InlineData("transformed-input")]
    [InlineData("runtime-input-owner")]
    [InlineData("observer-lifecycle")]
    [InlineData("editor-mutations")]
    [InlineData("source-resize")]
    [InlineData("mode-lifecycle")]
    [InlineData("laya-container")]
    [InlineData("handle-visibility")]
    [InlineData("engine-style-resize")]
    [InlineData("quality-budget")]
    [InlineData("canonical-css")]
    public async Task FitsActualContentAndMaintainsInteraction(string scenario)
    {
        var start = new ProcessStartInfo("node")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true, UseShellExecute = false
        };
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add(Harness);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { script = GameViewportScript.Install, scenario }));
        process.StandardInput.Close();
        try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15)); }
        catch (TimeoutException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new InvalidOperationException($"Viewport harness timed out: {await stderr}");
        }
        Assert.True(process.ExitCode == 0, await stderr + await stdout);
    }

    private const string Harness = """
        const vm = require('node:vm'), assert = require('node:assert/strict');
        let input = ''; process.stdin.on('data', chunk => input += chunk);
        process.stdin.on('end', () => { try {
            const data = JSON.parse(input), events = {}, timers = new Map(), overlays = [], messages = [];
            let writes = 0, nextTimer = 0, mutationCallback = null, canvasMutationCallback = null, observed = false, computedReads = 0, dockQueries = 0;
            function style(initial = {}) {
                const values = new Map(Object.entries(initial).map(([k,v]) => [k, [v, '']]));
                return new Proxy({
                    getPropertyValue: k => values.get(k)?.[0] || '',
                    getPropertyPriority: k => values.get(k)?.[1] || '',
                    setProperty(k,v,p) { writes++; if(data.scenario==='canonical-css' && /^(left|top|width|height)$/.test(k) && /^-?[\d.]+px$/.test(v)) v=Number.parseFloat(v).toFixed(3).replace(/\.?0+$/,'')+'px'; values.set(k,[v,p || '']); },
                    removeProperty(k) { writes++; values.delete(k); }
                }, { get: (t,k) => k in t ? t[k] : values.get(k)?.[0] || '',
                    set(t,k,v) { writes++; values.set(k,[v,'']); return true; } });
            }
            function element() {
                return { style: style(), children: [], attributes: {}, listeners: {}, isConnected: true,
                    setAttribute(k,v) { writes++; this.attributes[k] = v; }, getAttribute(k) { return this.attributes[k] ?? null; },
                    addEventListener(k,cb) { this.listeners[k] = cb; }, contains(n) { return this.children.includes(n); },
                    appendChild(n) { this.children.push(n); }, remove() { this.isConnected = false; },
                    setPointerCapture(id) { this.pointer = id; }, releasePointerCapture() { this.pointer = null; } };
            }
            const area = { left: 0, top: 0, width: 1200, height: 800 };
            const container = { clientLeft: 0, clientTop: 0, scrollLeft: 0, scrollTop: 0,
                getBoundingClientRect: () => ({...area}) };
            const initial = { width:'2000px', height:'1400px', left:'0px', top:'0px',
                'max-width':'100%', 'max-height':'100%', position:'absolute', transform:'scale(1)', 'transform-origin':'0px 0px', 'clip-path':'none' };
            function makeCanvas() {
                return { width:2000, height:1400, parentElement:container, offsetParent:container, style:style(initial),
                    hasAttribute: name => name === 'width' || name === 'height', contains: () => false,
                    getBoundingClientRect() {
                        const s = this.style, parent = this.offsetParent ? container.getBoundingClientRect() : {left:0,top:0};
                        return {left:parent.left + Number.parseFloat(s.getPropertyValue('left')), top:parent.top + Number.parseFloat(s.getPropertyValue('top')),
                            width:Number.parseFloat(s.getPropertyValue('width')), height:Number.parseFloat(s.getPropertyValue('height'))};
                    } };
            }
            let canvas = makeCanvas(), dock = null;
            if (data.scenario === 'transformed-input') {
                canvas.getBoxQuads = () => [{p1:{x:80,y:40},p2:{x:80,y:640},p3:{x:-620,y:640},p4:{x:-620,y:40}}];
            }
            const matrix = { a:1,b:0,c:0,d:1,tx:0,ty:0, setTo(a,b,c,d,tx,ty) { Object.assign(this,{a,b,c,d,tx,ty}); } };
            const root = { x:0,y:0,scaleX:1,scaleY:1,visible:true,_children:[] };
            let game = { x:200,y:250,scaleX:1,scaleY:1,visible:true,
                localToGlobal(p) { return {x:this.x + p.x * this.scaleX,y:this.y + p.y * this.scaleY}; } };
            root._children = [game];
            const stage = { width:2000,height:1400,_children:[root],_canvasTransform:matrix };
            const document = { documentElement:{ appendChild: n => overlays.push(n) }, body:{querySelectorAll:() => { dockQueries++; return dock ? [dock] : []; }},
                querySelector: () => canvas, createElement: element };
            const c = vm.createContext({document, console, __jndViewportMode:'Manual', __jndViewportScale:1,
                __JND_GAME_VIEWPORT_HANDLES_VISIBLE:true,
                innerWidth:1200,innerHeight:800, Laya:{stage}, runComponent: (_,fn) => fn(),
                chrome:{webview:{postMessage:m => messages.push(m)}},
                addEventListener: (name,fn) => (events[name] ||= []).push(fn),
                requestAnimationFrame: cb => cb(), getComputedStyle: () => { computedReads++; return {display:'block',visibility:'visible',position:'fixed'}; },
                MutationObserver: class { constructor(cb) { if (!mutationCallback) mutationCallback=cb; else canvasMutationCallback=cb; } observe() { observed=true; } disconnect() { observed=false; } },
                setTimeout: (fn,delay) => { const id=++nextTimer; timers.set(id,{fn,delay,interval:false}); return id; },
                clearTimeout: id => timers.delete(id), clearInterval: id => timers.delete(id),
                setInterval: (fn,delay) => { const id=++nextTimer; timers.set(id,{fn,delay,interval:true}); return id; } });
            c.window = c;
            if (data.scenario === 'transformed-input') { c.scrollX=30; c.scrollY=50; }
            function flush() {
                for (let i=0;i<10;i++) {
                    const batch = [...timers].filter(([,t]) => !t.interval);
                    if (!batch.length) return;
                    batch.forEach(([id,t]) => { timers.delete(id); t.fn(); });
                }
                throw new Error('viewport update did not settle');
            }
            const poll = () => { [...timers.values()].filter(t => t.interval && t.delay === 2000).forEach(t => t.fn()); flush(); };
            const send = (name,event={}) => (events[name] || []).forEach(fn => fn(event));
            const overlay = () => overlays.filter(o => o.isConnected).at(-1);
            const rect = () => {
                const r = canvas.getBoundingClientRect(), p=game.localToGlobal({x:0,y:0}), q=game.localToGlobal({x:1600,y:900});
                return {left:r.left+p.x/stage.width*r.width,top:r.top+p.y/stage.height*r.height,
                    width:(q.x-p.x)/stage.width*r.width,height:(q.y-p.y)/stage.height*r.height};
            };
            const close = (actual,expected,message='') => assert(Math.abs(actual-expected)<2, `${message}: ${actual} vs ${expected}`);
            function assertFit() {
                const r=rect(), o=overlay(), ow=Number.parseFloat(o.style.width), oh=Number.parseFloat(o.style.height);
                close(Number.parseFloat(o.style.left),r.left,'left'); close(Number.parseFloat(o.style.top),r.top,'top');
                close(ow,r.width,'width'); close(oh,r.height,'height');
                assert(r.left >= area.left-1 && r.top >= area.top-1);
                assert(r.left+r.width <= (dock ? dock.getBoundingClientRect().left : area.left+area.width)+1);
                assert(r.top+r.height <= area.top+area.height+1);
                assert(Math.abs(r.width-area.width)<2 || Math.abs(r.height-area.height)<2 || dock && Math.abs(r.width-(dock.getBoundingClientRect().left-area.left))<2);
            }
            vm.runInContext(data.script,c); flush();
            const ctl = c.__JND_GAME_VIEWPORT_FIT_CONTROLLER;
            if (data.scenario === 'handle-visibility') {
                const before=JSON.stringify(rect());
                ctl.setHandlesVisible(false); flush(); assert(!overlay());
                assert.equal(JSON.stringify(rect()),before);
                ctl.setHandlesVisible(true); flush(); assertFit();
                assert.equal(JSON.stringify(rect()),before);
            } else if (data.scenario === 'content-fit') {
                assertFit(); close(rect().width,1200); close(rect().height,675);
                assert(canvas.getBoundingClientRect().left<0);
                dock={contains:()=>false,getBoundingClientRect:()=>({left:960,right:1200,top:0,width:240,height:800})};
                ctl.lastDockScan=0; mutationCallback([{target:document.body,type:'childList',addedNodes:[dock],removedNodes:[]}]); poll(); assertFit(); close(rect().width,960);
                ctl.setMode('SmartMatch'); flush(); assert(!overlay()); close(rect().width,960);
            } else if (data.scenario === 'nested-content') {
                root.x=100; root.y=150; root.scaleX=root.scaleY=0.8;
                game.x=150; game.y=250; game.scaleX=game.scaleY=0.75;
                game.localToGlobal=function(p) {return {x:root.x+(this.x+p.x*this.scaleX)*root.scaleX,y:root.y+(this.y+p.y*this.scaleY)*root.scaleY};};
                root._children.push({visible:false,x:0,y:0},{destroyed:true},{visible:true,localToGlobal:()=>({x:NaN,y:NaN})});
                poll(); assertFit(); close(rect().width/rect().height,1600/900);
            } else if (data.scenario === 'content-lifecycle') {
                c.Laya.stage=null; poll(); close(Number.parseFloat(overlay().style.width),1142);
                c.Laya.stage=stage; poll(); assertFit();
                game.scaleX=game.scaleY=0.75; game.x=400; game.y=362.5; poll(); assertFit();
                const old=canvas; canvas=makeCanvas(); poll(); assertFit();
                for (const [name,value] of Object.entries(initial)) assert.equal(old.style.getPropertyValue(name),value);
                canvas=null; poll(); assert(!overlay());
            } else if (data.scenario === 'corners') {
                for (let i=0;i<4;i++) for (const direction of [-1,1]) {
                    ctl.setScale(0.5); flush();
                    const r=rect(), handle=overlay().children[i], sx=i%2 ? 1 : -1, sy=i>=2 ? 1 : -1;
                    const x=r.left+(sx>0?r.width:0),y=r.top+(sy>0?r.height:0);
                    const event=(x,y) => ({clientX:x,clientY:y,pointerId:7,button:0,preventDefault(){},stopPropagation(){}});
                    const count=messages.length;
                    handle.listeners.pointerdown(event(x,y));
                    send('pointermove',event(x+sx*direction*r.width*0.1,y+sy*direction*r.height*0.1));
                    close(rect().width,r.width*(1+direction*0.2));
                    close(rect().left+rect().width/2,r.left+r.width/2);
                    assert.equal(messages.length,count);
                    send('pointerup',event(x,y)); assert.equal(messages.length,count+1);
                    assert.equal(messages.at(-1).type,'jnd-game-viewport-scale');
                    assert(Math.abs(messages.at(-1).scale-(0.5+direction*0.1))<1e-8);
                }
            } else if (data.scenario === 'clipping') {
                dock={contains:()=>false,getBoundingClientRect:()=>({left:960,right:1200,top:0,width:240,height:800})};
                ctl.lastDockScan=0; mutationCallback([{target:document.body,type:'childList',addedNodes:[dock],removedNodes:[]}]); poll(); ctl.setScale(1.5); flush();
                assert.equal(Number.parseFloat(overlay().style.left),0);
                assert.equal(Number.parseFloat(overlay().style.width),960);
                assert(Number.parseFloat(overlay().style.height)<=800);
                assert.match(canvas.style.getPropertyValue('clip-path'),/^inset\(/);
                ctl.setScale(10); assert.equal(ctl.scale,1.5); ctl.setScale(-1); assert.equal(ctl.scale,0.25);
            } else if (data.scenario === 'restore') {
                ctl.setMode('Disabled'); flush(); assert(!overlay());
                for (const [name,value] of Object.entries(initial)) {
                    assert.equal(canvas.style.getPropertyValue(name),value,name);
                    assert.equal(canvas.style.getPropertyPriority(name),'');
                }
                assert.equal(matrix.a,1); assert.equal(matrix.d,1); assert.equal(matrix.tx,0); assert.equal(matrix.ty,0);
                assert.equal([...timers.values()].filter(t => t.interval).length,0);
            } else if (data.scenario === 'idempotence') {
                const r=JSON.stringify(rect()), count=writes;
                for(let i=0;i<20;i++) { poll(); ctl.refresh(); flush(); }
                assert.equal(JSON.stringify(rect()),r); assert.equal(writes,count);
            } else if (data.scenario === 'fallback') {
                game.visible=false; root.visible=false; poll();
                close(Number.parseFloat(overlay().style.width),1142); assert(Number.isFinite(canvas.getBoundingClientRect().width));
                stage.width=NaN; poll(); assert(Number.isFinite(canvas.getBoundingClientRect().height));
                root.visible=true; game.visible=true; stage.width=2000; poll(); assertFit();
            } else if (data.scenario === 'offset-parent') {
                Object.assign(area,{left:60,top:40,width:1100,height:700}); poll(); assertFit();
                canvas.offsetParent=null; poll(); assertFit();
                area.width=0; poll(); assert(!overlay()); area.width=1100; poll(); assertFit();
            } else if (data.scenario === 'keyboard') {
                const key=key => ({key,preventDefault(){},stopPropagation(){}});
                overlay().children[0].listeners.keydown(key('ArrowDown')); assert.equal(ctl.scale,0.975);
                overlay().children[0].listeners.keydown(key('Home')); assert.equal(ctl.scale,1);
                assert.equal(messages.length,2); assert.equal(messages[1].scale,1);
            } else if (data.scenario === 'input-mapping') {
                for (const scale of [0.25,0.5,1,1.5]) {
                    ctl.setScale(scale); flush(); const r=rect();
                    const x=r.left+r.width*0.4,y=r.top+r.height*0.6;
                    close((x-matrix.tx)/matrix.a,game.x+1600*0.4);
                    close((y-matrix.ty)/matrix.d,game.y+900*0.6);
                }
                matrix.setTo(0.8,0,0,0.8,10,20); poll(); ctl.setMode('Disabled'); flush();
                assert.equal(matrix.a,0.8); assert.equal(matrix.tx,10); assert.equal(matrix.ty,20);
            } else if (data.scenario === 'transformed-input') {
                close(matrix.a,0); close(matrix.b,0.3); close(matrix.c,-0.5); close(matrix.d,0);
                close(matrix.tx,110); close(matrix.ty,90);
                const x=1000,y=700;
                close(matrix.a*x+matrix.c*y+matrix.tx,-240);
                close(matrix.b*x+matrix.d*y+matrix.ty,390);
            } else if (data.scenario === 'runtime-input-owner') {
                assert.notEqual(matrix.a,1);
                c.__JND={getOfficialCanvasInputDiagnostics:()=>({available:true})};
                poll(); assert.equal(matrix.a,1); assert.equal(matrix.tx,0);
                ctl.setScale(0.5); flush(); assert.equal(matrix.a,1); assert.equal(matrix.tx,0);
                c.__JND.getOfficialCanvasInputDiagnostics=()=>({available:false});
                poll(); assert.notEqual(matrix.a,1);
                const old=stage._canvasTransform;
                stage._canvasTransform={...matrix,a:0.8,d:0.8,tx:12,ty:20}; poll();
                assert.equal(old.a,1); assert.equal(old.tx,0);
                ctl.setMode('Disabled'); flush(); assert.equal(stage._canvasTransform.a,0.8); assert.equal(stage._canvasTransform.tx,12);
            } else if (data.scenario === 'observer-lifecycle') {
                assert(observed); ctl.setMode('Disabled'); flush(); assert(!observed);
                const count=writes; mutationCallback([{target:document.body,type:'childList',addedNodes:[],removedNodes:[]}]); flush(); assert.equal(writes,count);
                ctl.setMode('Manual'); flush(); assert(observed);
                send('pagehide'); assert(!observed); assert.equal([...timers.values()].filter(t=>t.interval).length,0);
                for(const [key,value] of Object.entries(initial)) assert.equal(canvas.style.getPropertyValue(key),value);
                send('pageshow'); flush(); assert(observed); assertFit();
                const fitCount=ctl.fitCount, reads=computedReads, queries=dockQueries;
                assert([...timers.values()].some(t=>t.interval && t.delay===2000));
                assert(![...timers.values()].some(t=>t.interval && t.delay===250));
                for(let i=0;i<20;i++) poll();
                assert.equal(ctl.fitCount,fitCount,'stable probes must not schedule full layout fitting');
                assert.equal(computedReads,reads,'stable probes must not read computed styles');
                assert.equal(dockQueries,queries,'stable probes must not enumerate dock candidates');
            } else if (data.scenario === 'editor-mutations') {
                const native={},editor={contains:n=>n===native};c.Laya.Input={inputContainer:editor};
                const count=writes;
                mutationCallback([{target:editor,attributeName:'style',type:'attributes'},{target:native,attributeName:'style',type:'attributes'}]);
                assert.equal([...timers.values()].filter(t=>!t.interval).length,0);flush();assert.equal(writes,count);
                dock={contains:()=>false,getBoundingClientRect:()=>({left:960,right:1200,top:0,width:240,height:800})};
                ctl.lastDockScan=0;mutationCallback([{target:document.body,type:'childList',addedNodes:[dock],removedNodes:[]}]);poll();assertFit();close(rect().width,960);
            } else if (data.scenario === 'engine-style-resize') {
                c.innerWidth=1000; c.innerHeight=600; Object.assign(area,{width:1000,height:600});
                send('resize'); flush(); assertFit();
                const fitted=canvas.style.getPropertyValue('width');
                canvas.style.setProperty('width','2000px','');
                canvasMutationCallback([{target:canvas,attributeName:'style',type:'attributes'}]); flush();
                assert.equal(canvas.style.getPropertyValue('width'),fitted,'engine overwrite must settle without the layout polling loop');
                const count=ctl.fitCount;
                canvasMutationCallback([{target:canvas,attributeName:'style',type:'attributes'}]); flush();
                assert.equal(ctl.fitCount,count,'our own writes must not cause another fit');
                ctl.setMode('Disabled'); flush();
                assert.equal(canvas.style.getPropertyValue('width'),'2000px');
                assert.equal(canvas.style.getPropertyPriority('width'),'','restore the engine-owned priority');
            } else if (data.scenario === 'canonical-css') {
                game.x=233.333333;game.y=212.123456;
                ctl.refresh();flush();
                const count=ctl.fitCount;
                canvasMutationCallback([{target:canvas,attributeName:'style',type:'attributes'}]);flush();
                assert.equal(ctl.fitCount,count,'canonical CSS is still our own write');
                ctl.setMode('Disabled');flush();
                assert.equal(canvas.style.getPropertyValue('left'),'0px');
                assert.equal(canvas.style.getPropertyPriority('left'),'');
                assert.equal(canvas.style.getPropertyValue('clip-path'),'none');
            } else if (data.scenario === 'quality-budget') {
                let qualityCalls=0;
                stage.scaleMode='showall'; stage.useRetinalCanvas=false;
                stage.setScreenSize=(w,h)=>{qualityCalls++;canvas.width=w;canvas.height=h;};
                c.devicePixelRatio=1.2499999701976776;c.innerWidth=1200;c.innerHeight=800;
                ctl.refresh();flush();
                assert.equal(canvas.width,1500,'fractional Chromium DPR rounds to a physical pixel');
                assert.equal(canvas.height,1000);
                c.innerWidth=714;c.innerHeight=586;ctl.refresh();flush();
                assert.equal(canvas.width,893,'fractional DPR must not move a half-pixel boundary');
                assert.equal(canvas.height,733);
                c.devicePixelRatio=4;c.innerWidth=7680;c.innerHeight=4320;
                ctl.refresh(); flush();
                assert(canvas.width*canvas.height<=8300000,'backing buffer pixel budget');
                assert(canvas.width/c.innerWidth<=2,'no unnecessary supersampling');
                const firstCalls=qualityCalls;for(let i=0;i<20;i++){poll();ctl.refresh();flush();}
                assert.equal(qualityCalls,firstCalls,'stable quality does not reallocate');
                ctl.setMode('Disabled');flush();assert.equal(stage.useRetinalCanvas,false);
            } else if (data.scenario === 'source-resize') {
                canvas.width=4000; canvas.height=2800; poll(); assertFit();
                stage.width=2400; stage.height=1600; game.x=400; game.y=350; poll(); assertFit();
                c.innerWidth=1000; c.innerHeight=600; Object.assign(area,{width:1000,height:600});
                send('resize'); flush(); assertFit();
            } else if (data.scenario === 'laya-container') {
                container.id='layaContainer'; area.height=0; poll();
                close(rect().width,1200); close(rect().height,675);
                close(Number.parseFloat(overlay().style.width),1200);
                close(Number.parseFloat(overlay().style.top),rect().top);
            } else if (data.scenario === 'mode-lifecycle') {
                ctl.setScale(0.6); ctl.setMode('SmartMatch'); flush(); assert(!overlay()); close(rect().width,1200);
                ctl.setMode('Manual'); flush(); close(rect().width,720); assert.equal(overlay().children[0].getAttribute('aria-valuenow'),'60');
                send('pagehide'); assert.equal([...timers.values()].filter(t=>t.interval).length,0);
                send('pageshow'); flush(); assert.equal([...timers.values()].filter(t=>t.interval).length,1);
                ctl.setMode('Disabled'); flush(); ctl.refresh(); flush(); assert(!overlay());
                ctl.setMode('Manual'); flush(); close(rect().width,720);
            }
            console.log('passed '+data.scenario);
        } catch (error) { console.error(error); process.exitCode=1; } });
        """;
}
