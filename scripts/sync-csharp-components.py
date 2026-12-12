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


def version_key(value):
    match = re.fullmatch(r"(\d+)\.(\d+)\.(\d+)(?:([A-Za-z]+)(\d*))?", str(value))
    if not match:
        raise ValueError(f"Invalid client version: {value}")
    major, minor, patch, label, sequence = match.groups()
    return (int(major), int(minor), int(patch), 0 if label else 1, label or "", int(sequence or 0))


metadata_url = "https://sh-sgs.net/script/jinnangdai.version.json"
metadata = json.loads(fetch(metadata_url))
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

# The current host adapter is pinned to an exact upstream runtime fingerprint.
# Do not let a newer verified bundle overwrite the payload before it is adapted.
adapter_source = (ROOT / "src-csharp/Jinnangdai.Core/Scripting/BackgroundBridgeScript.cs").read_text(encoding="utf-8")
adapter_hash = re.search(r'BundledHash\s*=\s*"([0-9A-Fa-f]{64})"', adapter_source)
minimum_shell = metadata.get("minimum", {}).get("shell")
version_props = (ROOT / "version.props").read_text(encoding="utf-8")
client_version = re.search(r"<CSharpClientVersion>([^<]+)</CSharpClientVersion>", version_props)
if not client_version:
    raise ValueError("version.props 缺少 CSharpClientVersion")
compatibility_errors = []
if not adapter_hash or runtime_sha256.lower() != adapter_hash.group(1).lower():
    compatibility_errors.append("尚无当前宿主适配器的精确指纹")
if minimum_shell and version_key(client_version.group(1)) < version_key(minimum_shell):
    compatibility_errors.append(f"要求 shell >= {minimum_shell}，当前为 {client_version.group(1)}")
if compatibility_errors:
    raise ValueError(f"锦囊袋 {metadata['version']} ({runtime_sha256}) 不可安全内置：" + "；".join(compatibility_errors))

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
    items.append(dict(component=component, version=version, source=url, file=str(target.relative_to(ROOT)).replace("\\", "/"),
                      bytes=len(data), sha256=hashlib.sha256(data).hexdigest()))

# All sources and compatibility gates are checked before changing either payload or lock.
for item, data in zip(items, (runtime, small)):
    (ROOT / item["file"]).write_bytes(data)

lock = dict(schema=1, metadataSources=[metadata_url, small_meta_url], components=items,
            compatibility=dict(runtimeUpdateBridge="webview2-cache-v1", marketplace="jnd:plugins:v1", inputDiagnostics="getOfficialCanvasInputDiagnostics"))
(ROOT / "csharp-components.lock.json").write_text(json.dumps(lock, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print(json.dumps(items, ensure_ascii=False, indent=2))
