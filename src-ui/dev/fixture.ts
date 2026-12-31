// Dev-only host double. This is not imported by the production entry or bundled UI.
import type { State, Node } from "../src/bridge";
if (!import.meta.env.DEV) throw new Error("Fixture is available only on the development server");
const callbacks = new Set<(event: MessageEvent) => void>();
const params = new URLSearchParams(location.search);
const surface = params.get("surface") || "settings";
const card = (id: string, kind: string, text: string, value?: string | number | boolean): Node => ({ id: `card-${id}`, kind: "hero-card", children: [{ id: `title-${id}`, kind: "text", text }, { id: `description-${id}`, kind: "text", text: "隔离测试数据；不连接账号、不安装更新。" }, { id, kind, text, value, ...(kind === "select" ? { options: ["第一项", "第二项", "第三项"] } : {}), ...(kind === "number" || kind === "slider" ? { min: 25, max: 150, step: 1 } : {}) }] });
const initialNodes = () => [card("switch", "switch", "隔离开关", false), card("select", "select", "隔离选项", 0), card("number", "number", "隔离数值", 100), card("slider", "slider", "隔离滑块", 100), card("input", "input", "隔离文本", ""), card("dialog", "button", "打开隔离确认"), card("disabled", "switch", "禁用开关", false), card("disclosure", "expander", "展开隔离说明", false), {
  id: "directed-acceleration-card", kind: "hero-card", children: [
    { id: "directed-acceleration-title", kind: "text", text: "Steam 与 GitHub 连接" },
    { id: "directed-acceleration-description", kind: "text", text: "Steam 登录和客户端更新使用官方 HTTPS 地址直连。" },
    { id: "directed-acceleration-advanced", kind: "expander", text: "连接详情", value: false, children: [
      { id: "directed-acceleration-policy", kind: "text", text: "Steam 登录连接官方授权服务，GitHub 更新从官方 Release 下载。" },
    ] },
  ],
}];
let state: State = {
  type: "state", section: params.get("section") || "General", version: "1.0.5 · 隔离测试", versions: [
    { name: ".NET 运行时", version: "8.0.12", detail: "客户端托管运行时" },
    { name: "WebView2", version: "131.0.2903.112", detail: "设置页渲染运行时" },
    { name: "锦囊袋", version: "1.8.1", detail: "随客户端内置" },
    { name: "小抄", version: "1.21.0", detail: "随客户端内置" },
  ], theme: "Light", animations: true,
  dockEnabled: true, windowActive: true, windowMaximized: false, canGoBack: true, canGoForward: false,
  nodes: initialNodes(), accounts: Array.from({length:30},(_,i)=>({id:`account-${i}`,nick:`测试账号 ${i+1}`,channel:"隔离渠道",lastUsedAt:0,kind:"password"})),
  plugins: [{id:"fixture-plugin",name:"隔离插件",version:"0.0.0",enabled:false,source:"fixture",status:"未运行"}],
  marketAvailable: true, marketEnabled: false, status: "所有更改已保存到本机", terminal: "closed", pages: [],
  slotSnapshot: {sequence: 1, activeSlotCount: 3, windowSlotCount: 3, loadingCount: 0, failedCount: 0},
  persistencePhase: "saved", tabs: [1,2,3].map(i=>({id:`tab-${i}`,nick:`隔离账号 ${i}`,channel:"官服",muted:false,active:i===1,slot:i})),
};
state.nodes[6].children![2].disabled = true;
if (state.section === "Experimental") state.viewport = { mode: 2, percent: 100, handles: true };
if (surface === "splash") {
  state.splash = { stage: "正在准备设置窗口", completed: 3, total: 6, phase: "loading" };
  state.componentUpdates = [
    { component: "jinnangdai", bundledVersion: "1.8.1", availableVersion: "1.8.1", latestVersion: "1.8.1", phase: "latest" },
    { component: "daxiaochao", bundledVersion: "1.21.0", availableVersion: "1.21.0", phase: "checking" },
  ];
}
const scenario = params.get("scenario") ?? "loading";
state.animations = params.get("motion") !== "off";
if (surface === "splash") state.startup = { generation: 7, retrying: false,
  errorCode: scenario === "failed" ? "startup-timeout" : null,
  modules: ["resource-health", "config-services", "browser-environment", "main-surface", "menus-auth-ui", "settings-surface", "terminal-surface"].map((moduleId, i) => ({
    moduleId, generation: 7, phase: i < 3 ? "surfaceReady" : i === 3 ? scenario === "failed" ? "failed" : "resourcesWarm" : "registered",
    progress: i < 3 ? 1 : i === 3 ? .5 : 0,
  })) };
if (surface === "tabs" && ["main", "popup", "qr", "web", "qr-failed"].includes(scenario)) state.main = {
  id: "fixture-login", kind: scenario === "web" ? "web" : scenario === "main" ? "loading" : scenario === "popup" ? "popup" : "qr", title: scenario === "web" ? "Steam 官方安全授权" : scenario === "qr" ? "Steam 扫码登录" : "正在打开渠道页面",
  text: scenario === "qr-failed" ? "授权暂时不可用，请重试。" : "正在连接授权服务", status: "等待授权", image: "",
  retry: scenario === "qr-failed", safeRetry: false, diagnostics: false, loading: scenario !== "qr-failed", confirmed: false, width: 460, height: 500,
};
if (surface === "tabs" && scenario === "qr") {
  const providers: Record<string, string> = { qq: "QQ", wx: "微信", steam: "Steam", oppo: "OPPO", vivo: "vivo", huawei: "华为", honor: "荣耀", xiaomi: "小米", bilibili: "哔哩哔哩" };
  const requested = params.get("provider") ?? "steam";
  const provider = Object.hasOwn(providers, requested) ? requested : "steam";
  state.main = { ...state.main!, title: `${providers[provider]} 扫码安全登录`, status: "正在获取二维码", text: "正在连接扫码授权网关…" };
  // Deliberately simulate an older host summary: preparation must not render it.
  state.authSession = { schemaVersion: 1, generation: 1, providerId: provider, phase: "working", stage: "authorize", progress: null, canCancel: true, canRetry: false, errorCode: null, message: "正在登录" };
}
state.nodes[7].children![2].children = [{id:"disclosure-text",kind:"text",text:"展开后的说明"}];
const messages: Record<string, unknown>[] = [];
const emit = () => callbacks.forEach(callback => callback(new MessageEvent("message",{data: structuredClone(state)})));
const find = (id: unknown, nodes = state.nodes): Node | undefined => {
  for (const node of nodes) { if (node.id === id) return node; const child = find(id,node.children || []); if (child) return child; }
};
const fixture = { get state() { return state; }, messages, patch: (patch: Partial<State>) => { state = {...state,...patch}; emit(); },
  rejectNext: false, delay: 0 };
Object.assign(window, { __fixture: fixture });
const host = {
  addEventListener: (_: string, callback: (event: MessageEvent) => void) => callbacks.add(callback),
  removeEventListener: (_: string, callback: (event: MessageEvent) => void) => callbacks.delete(callback),
  postMessage: (message: Record<string, unknown>) => {
    messages.push({...message, at: performance.now()});
    const action = message.action;
    if (action === "ready") { emit(); return; }
    if (action === "startup.retry") {
      if (!state.startup || message.generation !== state.startup.generation || state.startup.retrying) return;
      state.startup = {...state.startup, retrying: true};
    } else if (action === "main.cancel") state.main = null;
    else if (action === "main.retry" && state.main) state.main = {...state.main, retry: false, loading: true, text: "正在重新连接授权服务"};
    else if (action === "navigate") {
      state.section = String(message.section); state.nodes = initialNodes();
      if (state.section === "Experimental") state.viewport = {mode:2,percent:100,handles:false};
      else state.viewport = undefined;
    } else if (action === "control") {
      const node = find(message.id);
      if (!node || node.disabled) return;
      if (message.id === "dialog") state.dialog = { id: crypto.randomUUID(), title: "隔离确认", nodes: [{id:"confirmation-description",kind:"text",text:"仅验证焦点与取消，不执行真实操作。"}], primary:"确认", secondary:"", close:"取消" };
      else if (fixture.rejectNext) { fixture.rejectNext = false; state.status = "保存失败；测试故障，可重试"; state.persistencePhase = "failed"; }
      else { node.value = message.value as Node["value"]; state.status = "所有更改已保存到本机"; }
    } else if (action === "dialog") {
      if (message.id !== undefined && message.id !== state.dialog?.id) return;
      state.dialog = undefined;
    } else if (action === "settings.retry") { state.persistencePhase="saved"; state.status="所有更改已保存到本机"; }
    else if (action === "terminal.toggle") state.terminal = state.terminal === "closed" ? "inline" : "closed";
    else if (action === "terminal.view") state.terminalView = { query: "", paused: false, errors: false, follow: true, ...state.terminalView, ...message };
    else if (typeof action === "string" && (action.startsWith("plugin.upload.") || action === "plugin.install-url" || action === "plugin.install-upload")) {
      queueMicrotask(() => callbacks.forEach(callback => callback(new MessageEvent("message", {data: {
        type: "plugin-install-result", operationId: message.operationId, error: action === "plugin.install-url" ? "测试服务器暂不可用。" : null,
      }}))));
    }
    else if (action === "plugin.toggle") {
      if (message.id === "shell-marketplace") state.marketEnabled = Boolean(message.enabled);
      else state.plugins = state.plugins.map(plugin => plugin.id === message.id ? {...plugin,enabled:Boolean(message.enabled)} : plugin);
    } else if (action === "tabs.select") state.tabs = state.tabs.map(tab => ({...tab,active:tab.id===message.id}));
    else if (action === "tabs.mute") state.tabs = state.tabs.map(tab => tab.id===message.id ? {...tab,muted:!tab.muted} : tab);
    else if (action === "dock.mute") state.tabs = state.tabs.map(tab => ({...tab,muted:!state.allMuted}));
    else if (action === "tabs.add") { const slot=state.tabs.length+1; state.tabs.push({id:`tab-${slot}`,slot,nick:"",channel:"官服",muted:false,active:false}); state.slotSnapshot = {...state.slotSnapshot!,sequence:state.slotSnapshot!.sequence+1,activeSlotCount:state.slotSnapshot!.activeSlotCount+1,windowSlotCount:state.slotSnapshot!.windowSlotCount+1}; }
    else if (action === "overlay.open") state.openOverlayToken = String(message.token);
    else if (action === "viewport.scale" && state.viewport) state.viewport.percent = Number(message.value);
    else if (action === "viewport.mode" && state.viewport) state.viewport.mode = Number(message.value);
    else if (action === "viewport.handles" && state.viewport) state.viewport.handles = Boolean(message.value);
    else if (action === "window.maximize") state.windowMaximized = !state.windowMaximized;
    state.allMuted = state.tabs.length > 0 && state.tabs.every(tab => tab.muted);
    if (fixture.delay) setTimeout(emit,fixture.delay); else queueMicrotask(emit);
  },
};
Object.assign(window.chrome ?? (window.chrome = {}), {webview: host});
// The desktop host normally serves the bundled brand image at /brand.png.
const brand = (await import("../../src-csharp/Jinnangdai.Assets/Images/LoadingLogo.png")).default;
new MutationObserver(() => document.querySelectorAll<HTMLImageElement>('img[src="/brand.png"]').forEach(image => { image.src = brand; })).observe(document.getElementById("root")!, {childList:true,subtree:true});
if (surface === "overlay") {
  const icons = ["sanguosha", "4399", "qqgame", "baidu", "360", "wegame", "bilibili", "steam", "qq", "oppo", "xiaomi", "vivo", "huawei", "honor"];
  state.overlay = scenario === "site-icons" ? { id:"fixture-icons",kind:"menu",label:"官网站点图标",maxWidth:360,maxHeight:760,items: icons.map((key,index)=>({id:`entry:${key}`,text:key,selected:index===0,danger:false,siteIcon:key})) }
    : {id:"fixture-menu",kind:"menu",label:"隔离菜单",searchable:true,items:[{id:"first",text:"第一项",selected:true,danger:false},{id:"second",text:"第二项",selected:false,danger:false},{id:"disabled",text:"不可用项",selected:false,danger:false,disabled:true}]};
}
state.theme = params.get("theme") ?? state.theme;
await import("../src/main");
