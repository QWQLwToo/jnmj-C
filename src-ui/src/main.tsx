import { lazy, Suspense, useEffect } from "react";
import { createRoot } from "react-dom/client";
import "./style.css";
import { send, useHost, useReducedMotion, useSurfaceReady } from "./bridge";
import { startupErrorMessage, startupModuleName, startupPhaseLabel, startupSummary } from "./startup";
const params = new URLSearchParams(location.search);
const surface = params.get("surface") || "settings";
const surfaceNames: Record<string, string> = {
  tabs: "主窗口",
  splash: "启动界面",
  settings: "设置窗口",
  terminal: "运行终端",
  overlay: "快捷菜单",
  update: "更新窗口",
};
document.documentElement.dataset.surface = surface;
const theme = params.get("theme") || "System";
document.documentElement.classList.toggle("dark", theme === "Dark" || (theme === "System" && matchMedia("(prefers-color-scheme: dark)").matches));
const App = surface === "tabs" ? lazy(() => import("./Tabs"))
  : surface === "splash" ? lazy(() => import("./Splash"))
  : surface === "overlay" ? lazy(() => import("./Overlay"))
  : surface === "terminal" ? lazy(() => import("./Terminal"))
  : surface === "update" ? lazy(() => import("./Update"))
  : lazy(() => import("./Settings"));

function BootSurface() {
  // The visible fallback receives progress, but is not the requested surface.
  // Only the resolved surface may complete the host's FirstPaint readiness.
  useSurfaceReady(false);
  const host = useHost();
  const reduceMotion = useReducedMotion(host.animations);
  const startup = host.startup;
  const { modules, failed, completed, activeModule } = startupSummary(startup);
  useEffect(() => {
    document.documentElement.dataset.motion = host.animations ? "on" : "off";
    document.documentElement.dataset.reduceMotion = String(reduceMotion);
  }, [host.animations, reduceMotion]);
  return (
    <main className="boot-surface" role="status" aria-live="polite">
      <div className="boot-card">
        <img className="boot-brand" src="/brand.png" alt="" width="48" height="48" />
        <span className="boot-eyebrow">锦囊妙计 · 本机界面</span>
        <h1>{failed ? "启动界面遇到问题" : surface === "splash" ? "正在连接启动服务" : "正在载入" + (surfaceNames[surface] ?? "客户端")}</h1>
        <p>{failed
          ? startupErrorMessage(startup?.errorCode ?? modules.find(module => module.phase === "failed")?.errorCode)
          : activeModule
            ? startupModuleName(activeModule.moduleId) + " · " + startupPhaseLabel(activeModule.phase)
            : modules.length
              ? `启动模块进度完成（${completed} 项）。正在载入界面。`
              : "正在载入" + (surfaceNames[surface] ?? "客户端") + "的操作界面。"}</p>
        {modules.length > 0 && !failed && <div className="boot-track" aria-label="启动模块进度"><span style={{ width: `${Math.round(completed / modules.length * 100)}%` }} /></div>}
        {modules.length > 0 && <ul className="boot-module-list" aria-label="启动模块状态">
          {modules.filter(module => module.phase !== "registered").slice(0, 4).map(module => (
            <li key={module.moduleId + ":" + module.generation}>{startupModuleName(module.moduleId)}<span>{startupPhaseLabel(module.phase)}</span></li>
          ))}
        </ul>}
        {failed && <button className="boot-retry" onClick={() => send("startup.retry", { generation: startup?.generation })} disabled={startup?.retrying}>
          {startup?.retrying ? "正在重新启动…" : "以兼容模式重试"}
        </button>}
      </div>
    </main>
  );
}

createRoot(document.getElementById("root")!).render(
  <Suspense
    fallback={
      <BootSurface />
    }
  >
    <App />
  </Suspense>,
);
