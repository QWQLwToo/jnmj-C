// Explicit build-time acquisition; the application never requests remote icons.
// Sources are the official site's rel=icon link (or conventional /favicon.ico).
import { mkdir, writeFile } from "node:fs/promises";
import { createHash } from "node:crypto";
import { fileURLToPath } from "node:url";
const sources = {
  sanguosha: ["https://web.sanguosha.com/login/x/index", "https://web.sanguosha.com/img/favicon.ico"],
  "4399": ["https://my.4399.com/yxsgs/", "https://s1.img4399.com/base/favicon.ico?7086288"],
  qqgame: ["https://qqgame.qq.com/", "https://qqgame.qq.com/favicon.ico"],
  baidu: ["https://wan.baidu.com/", "https://gamepc.cdn.bcebos.com/lewan_images/fav_icon.png"],
  "360": ["https://wan.360.cn/", "https://wan.360.cn/favicon.ico"],
  wegame: ["https://www.wegame.com.cn/home/", "https://www.wegame.com.cn/favicon.ico"],
  bilibili: ["https://www.bilibili.com/", "https://i0.hdslb.com/bfs/static/jinkela/long/images/favicon.ico"],
  steam: ["https://store.steampowered.com/", "https://store.steampowered.com/favicon.ico"],
  qq: ["https://im.qq.com/", "https://im.qq.com/favicon.ico"],
  oppo: ["https://www.oppo.com/cn/", "https://www.oppo.com/jimu/oppo-site/resources/images/favicon.ico"],
  xiaomi: ["https://www.mi.com/", "https://s01.mifile.cn/favicon.ico"],
  vivo: ["https://www.vivo.com.cn/", "declared-data-uri"],
  huawei: ["https://consumer.huawei.com/cn/", "https://consumer.huawei.com/content/dam/huawei-cbg-site/common/huawei-logo.png"],
  honor: ["https://www.honor.com/cn/", "https://www.honor.com/etc/designs/honor-site/assets/favicon-32x32.png"],
};
if (!process.argv.includes("--refresh")) throw Error("Use --refresh to explicitly acquire official site icons.");
const root = new URL("../", import.meta.url);
const assets = new URL("src-csharp/Jinnangdai.Assets/SiteIcons/", root);
await mkdir(assets, { recursive: true });
const records = await Promise.all(Object.entries(sources).map(async ([key, [page, originalSource]]) => {
  let source = originalSource;
  let bytes, finalUrl;
  if (source === "declared-data-uri") {
    const html = await (await fetch(page, { signal: AbortSignal.timeout(20000) })).text();
    const icon = html.match(/<link\b[^>]*rel="icon"[^>]*href="(data:image\/[^" ]+)"/i)?.[1];
    if (!icon?.includes(";base64,")) throw Error("Official embedded favicon missing: " + key);
    bytes = Buffer.from(icon.split(",")[1], "base64"); finalUrl = "rel=icon data URI in official page";
  } else {
    const response = await fetch(source, { signal: AbortSignal.timeout(20000) });
    if (!response.ok) throw Error(key + ": " + response.status);
    bytes = Buffer.from(await response.arrayBuffer()); finalUrl = response.url;
  }
  if (!bytes.length || bytes.length > 262144) throw Error("Icon exceeds 256KiB limit: " + key);
  const format = bytes.subarray(0, 8).equals(Buffer.from([137,80,78,71,13,10,26,10])) ? "png"
    : bytes.subarray(0, 4).equals(Buffer.from([0,0,1,0])) ? "ico" : null;
  if (!format) throw Error("Unexpected icon magic; no HTML or script accepted: " + key);
  const file = key + "." + format;
  await writeFile(new URL(file, assets), bytes);
  const record = { key, file, page, source, finalUrl, format, bytes: bytes.length,
    sha256: createHash("sha256").update(bytes).digest("hex") };
  console.log(JSON.stringify(record));
  return record;
}));
await writeFile(new URL("docs/experience-ui-settings/site-icons.json", root), JSON.stringify({
  capturedAt: new Date().toISOString(), acquisition: "Public official website favicon, unchanged original bytes; selected by user 2026-12-09 and confirmed by user as publicly free on 2026-12-10. This records the selected source and use, not a broader asset licence.",
  icons: records.sort((a,b) => a.key.localeCompare(b.key)),
}, null, 2) + "\n");
