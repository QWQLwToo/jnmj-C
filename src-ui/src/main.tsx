import { lazy, Suspense } from "react";
import { createRoot } from "react-dom/client";
import "./style.css";
const params = new URLSearchParams(location.search);
const surface = params.get("surface") || "settings";
document.documentElement.dataset.surface = surface;
const theme = params.get("theme") || "System";
document.documentElement.classList.toggle("dark", theme === "Dark" || (theme === "System" && matchMedia("(prefers-color-scheme: dark)").matches));
const App = surface === "tabs" ? lazy(() => import("./Tabs"))
  : surface === "splash" ? lazy(() => import("./Splash"))
  : surface === "overlay" ? lazy(() => import("./Overlay"))
  : surface === "terminal" ? lazy(() => import("./Terminal"))
  : surface === "update" ? lazy(() => import("./Update"))
  : lazy(() => import("./Settings"));
createRoot(document.getElementById("root")!).render(
  <Suspense
    fallback={
      <div className="boot" role="status">
        正在准备界面…
      </div>
    }
  >
    <App />
  </Suspense>,
);
