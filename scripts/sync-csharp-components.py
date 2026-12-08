"""Fetch the original component update sources and write a reproducible release lock.

Development/release preparation only. The client keeps using its original update URLs.
"""
import hashlib
import json
from pathlib import Path
import re
import urllib.request

ROOT = Path(__file__).resolve().parents[1]


def fetch(url):
    request = urllib.request.Request(url, headers={"Cache-Control": "no-cache", "User-Agent": "Jinnangmiaoji-Component-Lock"})
    with urllib.request.urlopen(request, timeout=45) as response:
        data = response.read(24 * 1024 * 1024 + 1)
    if not data or len(data) > 24 * 1024 * 1024:
        raise ValueError("Invalid component length")
    return data


metadata_url = "https://sh-sgs.net/script/jinnangdai.version.json"
metadata = json.loads(fetch(metadata_url))
runtime_url = metadata["runtime"]["url"]
if not runtime_url.startswith("https://sh-sgs.net/script/runtime/"):
    raise ValueError("Unexpected runtime source")
runtime = fetch(runtime_url)
assert len(runtime) == metadata["runtime"]["bytes"]
assert hashlib.sha256(runtime).hexdigest() == metadata["runtime"]["sha256"]
assert re.search(r"jinnangdai-runtime-version:\s*" + re.escape(metadata["version"]) + r"\s", runtime.decode("utf-8"))

small_meta_url = "https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/daxiaochao.meta.js"
small_meta = fetch(small_meta_url).decode("utf-8-sig")
small_version = re.search(r"^//\s*@version\s+(\S+)", small_meta, re.M)[1]
small_url = re.search(r"^//\s*@downloadURL\s+(\S+)", small_meta, re.M)[1]
assert small_url.startswith("https://cdn.jsdelivr.net/gh/lkfun/lkfun.github.io@main/script/")
small = fetch(small_url)
assert re.search(r"^//\s*@version\s+(\S+)", small.decode("utf-8-sig"), re.M)[1] == small_version

items = []
for component, version, url, data, filename in [
    ("jinnangdai", metadata["version"], runtime_url, runtime, "jinnangdai.runtime.js"),
    ("daxiaochao", small_version, small_url, small, "daxiaochao.user.js"),
]:
    target = ROOT / "src-csharp" / "Jinnangdai.Resources" / "Payload" / filename
    target.write_bytes(data)
    items.append(dict(component=component, version=version, source=url, file=str(target.relative_to(ROOT)).replace("\\", "/"),
                      bytes=len(data), sha256=hashlib.sha256(data).hexdigest()))

lock = dict(schema=1, metadataSources=[metadata_url, small_meta_url], components=items,
            compatibility=dict(runtimeUpdateBridge="webview2-cache-v1", marketplace="jnd:plugins:v1", inputDiagnostics="getOfficialCanvasInputDiagnostics"))
(ROOT / "csharp-components.lock.json").write_text(json.dumps(lock, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(json.dumps(items, ensure_ascii=False, indent=2))
