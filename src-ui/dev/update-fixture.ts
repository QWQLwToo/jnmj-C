// Development entry only. Vite's production input is index.html.
// Simulates the bridge; never downloads, installs, closes a process or contacts GitHub.
import logo from "../../src-csharp/Jinnangdai.Assets/Images/LoadingLogo.png";
const logoObserver = new MutationObserver(() => {
  document.querySelectorAll<HTMLImageElement>('img[src="/brand.png"]').forEach(img => { img.src = logo; });
});
logoObserver.observe(document.documentElement, { childList: true, subtree: true });
const events = new Set<(e: MessageEvent) => void>();
let timer: ReturnType<typeof setInterval> | undefined;
const scenario = new URLSearchParams(location.search).get("scenario");
const u = { revision: 1, phase: scenario === "ready" ? "ready" : scenario === "available" ? "available" : "idle",
  channel: 0, progress: scenario === "ready" ? 100 : 0, message: "隔离内存宿主夹具：不会下载或安装真实更新。",
  version: "v99.0.0", notes: "可控更新源示例\n仅验证真实 React 组件与内存桥接。", installer: true, hasOffer: scenario === "ready" || scenario === "available", failedAction: null as string | null };
const state = { type: "state", theme: "Light", animations: true, version: "v1.0.0 · 隔离夹具", dockEnabled: true,
  updatePresentation: 1, update: u };
const fixture = { state, messages: [] as Record<string, unknown>[], checks: 0, downloads: 0, installs: 0, hides: 0, exits: 0,
  failCheck: false, failDownload: false, failInstall: false,
  emit() { events.forEach(f => f(new MessageEvent("message", { data: structuredClone(state) }))); },
  show() { state.updatePresentation++; fixture.emit(); },
  set(data: Partial<typeof u>) { Object.assign(u, data); u.revision++; fixture.emit(); } };
(window as any).__updateFixture = fixture;
const busy = () => ["checking", "downloading", "verifying", "cancelling", "installing"].includes(u.phase);
Object.assign(window, { chrome: { ...(window as any).chrome, webview: {
  addEventListener: (_: string, f: (e: MessageEvent) => void) => events.add(f),
  removeEventListener: (_: string, f: (e: MessageEvent) => void) => events.delete(f),
  postMessage(m: any) {
    fixture.messages.push({ ...m, at: performance.now() });
    if (m.action === "ready") { fixture.emit(); return; }
    if (m.action === "update.hide" || m.action === "window.close") { fixture.hides++; return; }
    if (m.revision !== u.revision) return;
    switch (m.action) {
      case "update.check":
        if (busy()) return; fixture.checks++; fixture.set({ phase: "checking", message: "正在检查夹具…", hasOffer: false });
        setTimeout(() => fixture.set(fixture.failCheck ? { phase: "failed", failedAction: "check", message: "夹具检查失败" } : { phase: "available", message: "发现可控更新", hasOffer: true }), 200); break;
      case "update.channel": if (!busy()) fixture.set({ channel: m.channel, phase: "idle", hasOffer: false, progress: 0, message: "渠道已更改，请重新检查。" }); break;
      case "update.download":
        if (busy() || !u.hasOffer) return; fixture.downloads++; fixture.set({ phase: "downloading", progress: 0, message: "正在下载夹具…" });
        timer = setInterval(() => {
          if (u.progress >= 90) { clearInterval(timer); fixture.set({ phase: "verifying", message: "正在校验夹具…" });
            setTimeout(() => fixture.set(fixture.failDownload ? { phase: "failed", failedAction: "download", message: "夹具校验失败" } : { phase: "ready", progress: 100, message: "夹具就绪，未启动安装。" }), 150);
          } else fixture.set({ progress: u.progress + 10, message: `夹具下载 ${u.progress + 10}%` });
        }, 90); break;
      case "update.cancel":
        if (u.phase === "downloading") { clearInterval(timer); fixture.set({ phase: "cancelled", message: "夹具下载已取消" }); } break;
      case "update.install":
        if (u.phase !== "ready" && !(u.phase === "failed" && u.failedAction === "install")) return;
        fixture.installs++; fixture.set({ phase: "installing", message: "模拟安装交接，不会执行程序。" });
        setTimeout(() => fixture.set(fixture.failInstall ? { phase: "failed", failedAction: "install", message: "夹具启动安装失败" } : { phase: "handed-off", message: "模拟安装已交接" }), 150); break;
      case "update.exit": clearInterval(timer); fixture.exits++; fixture.set({ phase: "stopped", message: "模拟退出；后台任务停止。" }); break;
    }
  },
} } });
import("../src/main");
