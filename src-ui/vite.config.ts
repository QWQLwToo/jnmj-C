import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import tailwind from "@tailwindcss/vite";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";
const iconFiles: Record<string, string> = {
  sanguosha: "sanguosha.ico", "4399": "4399.ico", qqgame: "qqgame.ico", baidu: "baidu.png", "360": "360.ico",
  wegame: "wegame.ico", bilibili: "bilibili.ico", steam: "steam.ico", qq: "qq.ico", oppo: "oppo.ico",
  xiaomi: "xiaomi.ico", vivo: "vivo.png", huawei: "huawei.png", honor: "honor.png",
};
export default defineConfig({
  base: "./",
  plugins: [react(), tailwind(), {
    name: "local-site-icon-preview",
    configureServer(server) {
      server.middlewares.use((request, response, next) => {
        const path = new URL(request.url ?? "/", "http://127.0.0.1").pathname;
        if (!path.startsWith("/site-icons/")) return next();
        const key = path.slice("/site-icons/".length);
        const file = Object.hasOwn(iconFiles, key) ? iconFiles[key] : undefined;
        if (!file || request.method !== "GET") { response.writeHead(404); response.end(); return; }
        response.writeHead(200, { "Content-Type": file.endsWith("png") ? "image/png" : "image/vnd.microsoft.icon", "X-Content-Type-Options": "nosniff" });
        response.end(readFileSync(resolve(import.meta.dirname, "../src-csharp/Jinnangdai.Assets/SiteIcons", file)));
      });
    },
  }],
  build: { target: "es2022", sourcemap: false, chunkSizeWarningLimit: 850 },
});
