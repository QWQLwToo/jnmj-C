import hashlib
import json
import re
from pathlib import Path
from xml.etree import ElementTree

root = Path(__file__).resolve().parents[3]
evidence_dir = Path(__file__).resolve().parent
tree = ElementTree.parse(evidence_dir / "full-debug.trx")
counters = tree.find(".//{*}Counters").attrib
assert counters["total"] == "462" and counters["passed"] == "462" and counters["failed"] == "0"
release = (evidence_dir / "build-release-full.log").read_text(encoding="utf-8-sig", errors="replace")
assert "All Tasks Succeeded!" in release
assert re.search(r"通过:\s*462", release)
assert root.joinpath("csharp-client-version.txt").read_text(encoding="utf-8-sig").strip() == "1.0.3"

paths = [
    "src-csharp/Jinnangdai.Core/Services/BuiltInPluginUpdateService.cs",
    "src-csharp/Jinnangdai.Core/Security/CredentialStore.cs",
    "src-csharp/Jinnangdai.Core/Plugins/PluginStore.cs",
    "src-csharp/Jinnangdai.Core/Scripting/ScriptInjector.cs",
    "src-csharp/Jinnangdai.Shell/Views/MainWindow.xaml.cs",
    "src-csharp/Jinnangdai.Shell/Views/MainWindow.BrowserLifecycle.cs",
    "src-csharp/Jinnangdai.Shell/Views/MainWindow.Plugins.cs",
    "src-csharp/Jinnangdai.Shell/Views/SettingsWindow.xaml.cs",
    "src-csharp/Jinnangdai.Shell/Views/SettingsWindow.Appearance.cs",
    "src-csharp/Jinnangdai.Shell/Views/SettingsWindow.Plugins.cs",
    "src-csharp/Jinnangdai.Shell/Updater/OverwriteUpdater.cs",
    "src-csharp/Jinnangdai.Tests/SettingsDataRegressionTests.cs",
    "src-csharp/Jinnangdai.Tests/InjectionLifecycleTests.cs",
    "dist-win-x64/Jinnangdai.Client.dll",
    "dist-win-x64/Jinnangdai.Resources.dll",
    "dist-win-x64/release-manifest.json",
    "installer_output/锦囊妙计_Setup_v1.0.3.exe",
    "installer_output/锦囊妙计_免安装_v1.0.3.zip",
]

files = []
for relative in paths:
    path = root / relative
    with path.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    files.append({"path": relative, "bytes": path.stat().st_size, "sha256": digest})

data = {
    "clientVersion": "1.0.3",
    "clientDate": "2026-11-28",
    "debugTests": {key: counters[key] for key in ("total", "passed", "failed", "notExecuted")},
    "releaseTests": {"total": 462, "passed": 462, "failed": 0, "notExecuted": 0},
    "releaseBuildExitCode": 0,
    "nativeUiAndRealLoginValidatedThisRound": False,
    "files": files,
}
(evidence_dir / "evidence.json").write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
print(json.dumps({"version": data["clientVersion"], "debug": data["debugTests"], "release": data["releaseTests"], "evidenceFiles": len(files)}, ensure_ascii=False))
