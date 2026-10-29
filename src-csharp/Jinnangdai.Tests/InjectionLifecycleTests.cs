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
                while (probe != null && !File.Exists(Path.Combine(probe, "jinnangdai", "payload", "jinnangdai.runtime.js"))) probe = Directory.GetParent(probe)?.FullName;
                Assert.NotNull(probe);
                updateCore = File.ReadAllText(Path.Combine(probe!, "jinnangdai", "payload", "jinnangdai.runtime.js")).Split("(function installJinnangdaiBrowserUpdateHost", 2)[0];
            }
            var injector = new ScriptInjector(dir, Path.Combine(dir, "runtime-cache"), Path.Combine(dir, "builtin-plugins"));
            var plugin = new PluginMeta { Id = "counter", Match = new() { "https://game.4399iw2.com/*" }, Code = "window.pluginRuns = (window.pluginRuns || 0) + 1;" };
            string bootstrap = injector.BuildBootstrapScript(3, "4399");
            string enhancement = injector.BuildGameEnhancementsScript(3, "4399", new[] { plugin });
            string viewportEnabledEnhancement = injector.BuildGameEnhancementsScript(3, "4399", new[] { plugin }, GameViewportMode.Manual);
            string viewportSmart = injector.BuildGameViewportModeScript(GameViewportMode.SmartMatch);
            string viewportManual = injector.BuildGameViewportModeScript(GameViewportMode.Manual);
            string viewportOff = injector.BuildGameViewportModeScript(GameViewportMode.Disabled);
            string viewportScale = injector.BuildGameViewportFitScaleScript(0.5);
            var start = new ProcessStartInfo("node") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, UseShellExecute = false };
            start.ArgumentList.Add("-e");
            start.ArgumentList.Add(Harness);
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { bootstrap, enhancement, viewportEnabledEnhancement, viewportSmart, viewportManual, viewportOff, viewportScale, mode, updateCore }));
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
                        addEventListener(type, cb) { (this.listeners[type] ||= []).push(cb); },
                        appendChild(el) { this.children.push(el); el.parentNode = this; el.isConnected = true; },
                        remove() { this.isConnected = false; },
                        setPointerCapture() {}, focus() {}
                    }), addEventListener: (type, cb) => (documentEvents[type] ||= []).push(cb),
                    removeEventListener() {}, querySelector: () => null,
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
                    }, chrome: { webview: { postMessage: msg => messages.push(msg), addEventListener: (type, cb) => (handlers[type] ||= []).push(cb) } },
                    setInterval: (cb, delay) => { timers.push({ cb, delay }); return timers.length; }, clearInterval() {}, setTimeout: timeout, clearTimeout: clear,
                    addEventListener: (type, cb) => (windowEvents[type] ||= []).push(cb),
                    removeEventListener: (type, cb) => { windowEvents[type] = (windowEvents[type] || []).filter(fn => fn !== cb); },
                    sessionStorage: { getItem: () => null, setItem() {}, removeItem() {} },
                    navigator: { userAgent: 'TestBrowser/1.0' }, runtimeAttempts: 0, starts: [], state: { busy: false } });
                c.window = c; c.top = c;
                c.__JND_REPORT_TOKEN = 'test-document-token';
                if (viewport) { c.innerWidth = viewport.width; c.innerHeight = viewport.height; }
                vm.runInContext(data.bootstrap, c);
                return { c, messages, observers, timers, styles, parent, windowEvents, documentEvents,
                    send: msg => handlers.message.forEach(cb => cb({ data: msg })) };
            }
            if (data.mode === 'early-document') {
                const a = create('https://game.4399iw2.com/yxxsgs/pc/index.php', true);
                assert(a.messages.some(m => m.type === 'request-game-enhancements'));
                a.c.document.documentElement = a.parent; a.observers.forEach(cb => cb());
                assert(a.styles.some(s => s.id === 'jnd-landing-trim'));
            } else if (data.mode === 'landing-fit') {
                const a = create('https://web.sanguosha.com/login/x/index', false, { width: 1280, height: 720 });
                a.timers.find(t => t.delay === 500).cb();
                const fitStyle = a.styles.find(s => s.id === 'jnd-landing-fit');
                assert(fitStyle);
                assert.match(fitStyle.textContent, /\.container,.video-bg,.bg-ani\{transform:scale\(0\.8\)!important;transform-origin:center center!important\}/);
                assert.equal(a.c.document.documentElement.style.zoom, undefined);
                a.c.innerWidth = 2048; a.c.innerHeight = 1140;
                a.windowEvents.resize[0]();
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
                a.timers.filter(t => t.delay === 100).at(-1).cb();
                assert.equal(properties.width[0], '1768px');
                assert.equal(properties.height[0], '994px');
                assert.equal(properties.top[0], '74px');
                assert.equal(properties.left[0], '0px');

                a.c.innerWidth = 1200; a.c.innerHeight = 600;
                a.c.document.stage.getBoundingClientRect = () => ({left:0,top:0,width:1200,height:600});
                a.windowEvents.resize[0]();
                a.timers.filter(t => t.delay === 100).at(-1).cb();
                assert.equal(properties.width[0], '1066px');
                assert.equal(properties.height[0], '600px');
                assert.equal(properties.left[0], '67px');
                assert.equal(properties.top[0], '0px');

                a.c.innerWidth = 550; a.c.innerHeight = 450;
                a.c.document.stage.getBoundingClientRect = () => ({left:0,top:0,width:550,height:450});
                const dock = { contains: () => false, getBoundingClientRect: () => ({left:310,top:0,right:550,bottom:450,width:240,height:450}) };
                a.c.getComputedStyle = () => ({display:'block',visibility:'visible',position:'fixed'});
                a.c.document.body.querySelectorAll = () => [dock];
                a.windowEvents.resize[0]();
                a.timers.filter(t => t.delay === 100).at(-1).cb();
                assert.equal(properties.width[0], '310px');
                assert.equal(properties.height[0], '174px');
                assert.equal(properties.left[0], '0px');
                assert.equal(properties.top[0], '138px');

                vm.runInContext(data.viewportScale, a.c);
                a.timers.filter(t => t.delay === 100).at(-1).cb();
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
                a.timers.filter(t => t.delay === 100).at(-1).cb();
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
                const metadata = { schema: 1, channel: 'stable', version: '9.0.0', publishedAt: '2026-10-22T00:00:00Z',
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
                assert.equal(commit.payload.sha256,hash); respond(commit,true);
                assert.equal((await download).phase,'ready');
                assert.equal(a.c.__JND_BOOTSTRAP.getUpdateState().ready,true);
            } else {
                const a = create('https://web.sanguosha.com/login/x/index', true);
                a.send({ type: 'jnd-login-bridge-ping', generation: 8 });
                a.send({ type: 'jnd-login-start', provider: data.mode, requestId: 42 });
                a.timers.find(t => t.delay === 100).cb();
                await new Promise(resolve => setImmediate(resolve));
                a.timers.find(t => t.delay === 400).cb();
                assert(a.messages.some(m => m.type === 'jnd-login-bridge-ready' && m.generation === 8));
                assert.equal(a.c.starts[0], data.mode);
                assert(a.messages.some(m => m.type === 'jnd-login-state' && m.requestId === 42 && m.requestProvider === data.mode));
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
