"""Fetch the original component update sources and write a reproducible release lock.

Development/release preparation only. The client keeps using its original update URLs.
"""
import hashlib
import json
from pathlib import Path
import re
import urllib.request
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parents[1]


class OfficialRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        source, target = urlsplit(req.full_url), urlsplit(newurl)
        if target.scheme != "https" or source.netloc != target.netloc or not target.path.startswith(source.path.rsplit("/", 1)[0] + "/"):
            raise ValueError("Unexpected component redirect")
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def fetch(url):
    request = urllib.request.Request(url, headers={"Cache-Control": "no-cache", "User-Agent": "Jinnangmiaoji-Component-Lock"})
    with urllib.request.build_opener(OfficialRedirect).open(request, timeout=45) as response:
        data = response.read(24 * 1024 * 1024 + 1)
    if not data or len(data) > 24 * 1024 * 1024:
        raise ValueError("Invalid component length")
    return data


metadata_url = "https://sh-sgs.net/script/jinnangdai.version.json"
metadata = json.loads(fetch(metadata_url))
if metadata.get("channel", "stable") != "stable" or not re.fullmatch(r"\d+\.\d+\.\d+(?:\.\d+)?", metadata["version"]):
    raise ValueError("Unexpected runtime channel or version")
runtime_url = metadata["runtime"]["url"]
if not runtime_url.startswith("https://sh-sgs.net/script/runtime/"):
    raise ValueError("Unexpected runtime source")
runtime = fetch(runtime_url)
runtime_sha256 = hashlib.sha256(runtime).hexdigest()
if len(runtime) != metadata["runtime"]["bytes"] or runtime_sha256 != metadata["runtime"]["sha256"]:
    raise ValueError("锦囊袋运行时长度或 SHA-256 与官方清单不符")
runtime_code = runtime.decode("utf-8")
if not re.search(r"jinnangdai-runtime-version:\s*" + re.escape(metadata["version"]) + r"\s", runtime_code):
    raise ValueError("锦囊袋运行时版本标记与官方清单不符")

# Host-specific adapters are optional. The upstream shell uses a separate version series.
minimum_shell = metadata.get("minimum", {}).get("shell")
if minimum_shell:
    print(f"Upstream shell recommendation: {minimum_shell}")

small_meta_url = "https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js"
small_meta = fetch(small_meta_url).decode("utf-8-sig")
small_version = re.search(r"^//\s*@version\s+(\S+)", small_meta, re.M)[1]
small_url = re.search(r"^//\s*@downloadURL\s+(\S+)", small_meta, re.M)[1]
if not small_url.startswith("https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/"):
    raise ValueError("Unexpected helper source")
small = fetch(small_url)
if re.search(r"^//\s*@version\s+(\S+)", small.decode("utf-8-sig"), re.M)[1] != small_version:
    raise ValueError("Helper version mismatch")

items = []
for component, version, url, data, filename in [
    ("jinnangdai", metadata["version"], runtime_url, runtime, "jinnangdai.runtime.js"),
    ("daxiaochao", small_version, small_url, small, "daxiaochao.user.js"),
]:
    target = ROOT / "src-csharp" / "Jinnangdai.Resources" / "Payload" / filename
    items.append(dict(component=component, version=version, source=url, file=str(target.relative_to(ROOT)).replace("\\", "/"),
                      bytes=len(data), sha256=hashlib.sha256(data).hexdigest()))

# Verify both downloads before changing either payload or lock.
for item, data in zip(items, (runtime, small)):
    (ROOT / item["file"]).write_bytes(data)

lock = dict(schema=1, metadataSources=[metadata_url, small_meta_url], components=items,
            compatibility=dict(runtimeUpdateBridge="webview2-cache-v1", marketplace="jnd:plugins:v1", inputDiagnostics="getOfficialCanvasInputDiagnostics"))
(ROOT / "csharp-components.lock.json").write_text(json.dumps(lock, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(json.dumps(items, ensure_ascii=False, indent=2))
