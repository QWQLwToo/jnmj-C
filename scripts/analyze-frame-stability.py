"""Summarize only this repair's isolated release-chain evidence; never infer a pass."""
import csv
import hashlib
import json
import math
import re
import statistics
from datetime import datetime
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "artifacts/v103-frame-repair"
RUNS = ROOT / "artifacts/v103-repair/startup"


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def logs(directory):
    folder = directory / "data/local/logs"
    files = sorted(folder.glob("client.log*"), reverse=True)
    return [line for file in files for line in file.read_text(encoding="utf-8-sig").splitlines()]


def analyze(directory):
    monitor = read_json(directory / "monitor.json") if (directory / "monitor.json").exists() else {}
    result = monitor.get("Result") or {}
    state_path = directory / "data/run-state.json"
    state = read_json(state_path) if state_path.exists() else {}
    clean_shutdown = (bool(state.get("Completed")) and state.get("Pid") == result.get("pid")
                      and state.get("SessionId") == result.get("SessionId"))
    lines = logs(directory)
    samples, delays, problems, stalls = [], [], [], []
    for line in lines:
        match = re.search(r"\[performance\].*?(\{.*\})$", line)
        if match:
            samples.append(json.loads(match[1]))
        if "[ui-latency]" in line:
            delays.append(float(line.rsplit("=", 1)[1]))
        if re.search(r"\[(fatal|fatal-ui|unobserved-task|diagnostic-failed|webview-failure|ui-stall)\]", line):
            problems.append(line)
        if "[ui-stall]" in line:
            stalls.append(dict(Time=line.split(" ", 1)[0],
                               DelayMs=int(re.search(r"delayMs=(\d+)", line)[1]), Raw=line))
    warm = [s for s in samples if s["ElapsedMilliseconds"] >= 180000]
    head, tail = warm[:12], warm[-12:]
    mean = lambda values, key: statistics.mean(s[key] for s in values) if values else None
    first, last = mean(head, "PrivateBytes"), mean(tail, "PrivateBytes")
    # Least-squares trend after warmup, in MiB per minute. Retain the full series
    # and beginning/end means so a slope is never used alone as a leak verdict.
    x = [s["ElapsedMilliseconds"] / 60000 for s in warm]
    y = [s["PrivateBytes"] / 2**20 for s in warm]
    slope = None
    if len(x) > 1:
        xm, ym = statistics.mean(x), statistics.mean(y)
        slope = sum((a-xm)*(b-ym) for a, b in zip(x, y)) / sum((a-xm)**2 for a in x)
    group_cpu = sum(s["CpuMilliseconds"] for s in warm[1:])
    elapsed = warm[-1]["ElapsedMilliseconds"] - warm[0]["ElapsedMilliseconds"] if len(warm) > 1 else 0
    fingerprint = next((l.rsplit("] ", 1)[1] for l in lines if "[build-fingerprint]" in l), None)
    expected = hashlib.sha256((ROOT / "dist-win-x64/Jinnangdai.Client.dll").read_bytes()).hexdigest().upper()
    native_problems = [line for line in problems if "[ui-stall]" not in line]
    counts = {name: sum(f"[{event}]" in line for line in lines) for name, event in
              [("frameCycles", "diagnostic-frame-cycle"), ("cycles", "diagnostic-popup"),
               ("windowCycles", "diagnostic-window-cycle")]}
    counts_match = bool(result) and all(counts[key] == result.get(key) for key in counts)
    expected_scenario = dict(frameCycles=100, cycles=50, windowCycles=5, seconds=5, count=4, gpu=True)
    if "-long-" in directory.name:
        tabs = 4 if "-4-" in directory.name else 8
        expected_scenario.update(seconds=1200 if tabs == 4 else 1800, count=tabs, gpu=tabs == 8)
    elif "-serial-" in directory.name:
        expected_scenario.update(windowCycles=30)
    elif "-windows-" in directory.name:
        expected_scenario.update(frameCycles=0, cycles=0, windowCycles=30, count=int(directory.name.rsplit("-", 1)[1]))
    scenario_matches = bool(result) and all(result.get(key) == value for key, value in expected_scenario.items())
    if "-long-" in directory.name:
        scenario_matches = scenario_matches and result.get("reopenCount", 0) > 0
    native_passed = (bool(result.get("passed")) and monitor.get("ExitCode") == 0
              and monitor.get("SupervisorExitCode") == 0 and not monitor.get("NativeCrashEvents")
              and not native_problems and result.get("_processFailures", 0) == 0
              and counts_match and scenario_matches and clean_shutdown and fingerprint == expected)
    responsiveness_passed = bool(monitor) and bool(delays) and not stalls
    record = dict(Name=directory.name, Complete=bool(monitor),
                  Passed=native_passed and responsiveness_passed,
                  NativePassed=native_passed, ResponsivenessPassed=responsiveness_passed,
                  CycleCounts=counts, CycleCountsMatch=counts_match, UiStalls=stalls,
                  ExpectedScenario=expected_scenario, ScenarioMatches=scenario_matches,
                  CleanShutdown=clean_shutdown,
                  Started=monitor.get("Started"), Ended=monitor.get("Ended"),
                  DurationSeconds=(datetime.fromisoformat(monitor["Ended"])-datetime.fromisoformat(monitor["Started"])).total_seconds() if monitor else None,
                  Result=result, NativeCrashEvents=monitor.get("NativeCrashEvents", []),
                  Heartbeats=sum("[diagnostic-heartbeat]" in l for l in lines),
                  Reopens=result.get("reopenCount", sum("[diagnostic-reopen]" in l for l in lines)),
                  Samples=len(samples), MaximumUiDelayMs=max(delays, default=None), Problems=problems,
                  WarmFirstPrivateBytes=first, WarmLastPrivateBytes=last,
                  WarmChangePercent=100*(last-first)/first if first else None,
                  WarmSlopeMiBPerMinute=slope,
                  CpuSingleCorePercent=100*group_cpu/elapsed if elapsed else None,
                  PrivateBytesPeak=max((s["PrivateBytes"] for s in samples), default=None),
                  WorkingSetLast=samples[-1]["WorkingSet"] if samples else None,
                  Fingerprint=fingerprint, FingerprintMatches=fingerprint == expected)
    record["PrivateBytesThreeMinuteMeans"] = [
        dict(StartMinute=minute, Samples=len(bucket), MeanPrivateBytes=statistics.mean(s["PrivateBytes"] for s in bucket))
        for minute in range(3, 33, 3)
        if (bucket := [s for s in warm if minute <= s["ElapsedMilliseconds"]/60000 < minute+3])]
    if samples:
        with (OUT / (directory.name + "-performance.csv")).open("w", encoding="utf-8", newline="") as f:
            writer = csv.DictWriter(f, fieldnames=list(samples[0]))
            writer.writeheader()
            writer.writerows(samples)
    return record, samples


def benchmark(edition, runtime):
    trials = []
    # Final matched comparisons alternate old/new without the long tests. The
    # earlier baseline trials under concurrent stress are retained separately.
    for directory in sorted(RUNS.glob(f"frame-benchmark-{edition}-{runtime}-*"))[-3:]:
        if not (directory / "monitor.json").exists():
            continue
        m = read_json(directory / "monitor.json")
        result = m.get("Result") or {}
        if m["ExitCode"] != 0 or not result.get("passed"):
            continue
        ready = [l for l in logs(directory) if "[webview-ready]" in l]
        last_ready = None
        if len(ready) >= 8:
            last_ready = (datetime.fromisoformat(ready[7].split(" ", 1)[0]) - datetime.fromisoformat(m["Started"])).total_seconds()*1000
        trials.append(dict(Name=directory.name, FirstNavigationMs=result["startupMs"],
                           EightControllersReadyMs=last_ready, Runtime=result["runtime"]))
    return dict(Edition=edition, Runtime=runtime, Trials=trials,
                FirstNavigationMedianMs=statistics.median(t["FirstNavigationMs"] for t in trials) if trials else None,
                EightControllersMedianMs=statistics.median(t["EightControllersReadyMs"] for t in trials if t["EightControllersReadyMs"] is not None) if trials else None)


def chart(series):
    maximum = math.ceil(max((s["PrivateBytes"]/2**20 for _, samples in series for s in samples), default=200) / 200) * 200
    colors = ["#9a701d", "#377a89", "#755da3", "#4e7958"]
    parts = ['<svg xmlns="http://www.w3.org/2000/svg" width="1100" height="560" viewBox="0 0 1100 560">',
             '<rect width="100%" height="100%" fill="#f6f4ef"/>',
             '<g font-family="Segoe UI,Arial,sans-serif" fill="#34312c">',
             '<text x="75" y="32" font-size="21">1.0.3 repaired native client: browser process private bytes</text>',
             '<text x="75" y="54" font-size="13">Isolated fixture, copied userscripts; last tab closes and reopens every 30 seconds</text>']
    for value in range(0, maximum+1, 200):
        y = 420 - value/maximum*340
        parts += [f'<path d="M75,{y:.1f}h960" stroke="#ddd7cc"/>', f'<text x="65" y="{y+4:.1f}" text-anchor="end" font-size="12">{value}</text>']
    for minute in range(0, 36, 5):
        x = 75+minute/35*960
        parts.append(f'<text x="{x:.1f}" y="444" text-anchor="middle" font-size="12">{minute}</text>')
    for index, (run, samples) in enumerate(series):
        points = " ".join(f'{75+s["ElapsedMilliseconds"]/60000/35*960:.1f},{420-s["PrivateBytes"]/2**20/maximum*340:.1f}' for s in samples)
        color = colors[index % len(colors)]
        parts.append(f'<polyline points="{points}" fill="none" stroke="{color}" stroke-width="2"/>')
        row, col = divmod(index, 2)
        parts += [f'<path d="M{75+col*490},{480+row*27}h25" stroke="{color}" stroke-width="3"/>',
                  f'<text x="{110+col*490}" y="{485+row*27}" font-size="13">{run["Name"]}</text>']
    parts += ['<text x="16" y="75" font-size="12">MiB</text>', '<text x="1035" y="463" text-anchor="end" font-size="12">Elapsed minutes</text>', '</g></svg>']
    (OUT / "memory-trend.svg").write_text("\n".join(parts), encoding="utf-8")


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    long_runs, series = [], []
    for directory in sorted(RUNS.glob("frame-delivery-long-*")):
        run, samples = analyze(directory)
        long_runs.append(run)
        series.append((run, samples))
    matrix = [analyze(d)[0] for d in sorted(RUNS.glob("frame-delivery-matrix-*"))]
    windows = [analyze(d)[0] for d in sorted(RUNS.glob("frame-delivery-windows-*"))]
    serial = [analyze(d)[0] for d in sorted(RUNS.glob("frame-delivery-serial-*"))]
    startup = [benchmark(e, r) for r in ["beta", "stable"] for e in ["old", "new"]]
    artifacts = []
    for path in [ROOT / "installer_output/锦囊妙计_Setup_v1.0.3.exe", ROOT / "installer_output/锦囊妙计_免安装_v1.0.3.zip"]:
        if path.exists():
            artifacts.append(dict(Name=path.name, Bytes=path.stat().st_size, Sha256=hashlib.sha256(path.read_bytes()).hexdigest().upper()))
    all_runs = long_runs + matrix + windows + serial
    complete = (len(long_runs) == 4 and len(matrix) == 8 and len(windows) == 4 and len(serial) == 2
                and all(r["Complete"] for r in all_runs))
    incidents = [dict(Name=r["Name"], **stall) for r in all_runs for stall in r["UiStalls"]]
    summary = dict(Version="1.0.3", LongRuns=long_runs, Matrix=matrix, WindowTests=windows,
                   SerialRetests=serial, UiStallIncidents=incidents,
                   Startup=startup, Packages=artifacts,
                   ExecutionCompleted=complete,
                   NativeRegressionPassed=complete and all(r["NativePassed"] for r in all_runs),
                   ResponsivenessPassed=complete and all(r["ResponsivenessPassed"] for r in all_runs),
                   # Preserve the original strict all-gates meaning. Serial
                   # reruns never erase failures from the concurrent matrix.
                   Completed=complete and all(r["Passed"] for r in all_runs),
                   Limits=["Local fixtures and temporary profiles; authenticated login and actual gameplay unverified.",
                           "Actual DPI: 150%. 100%, 125%, 200% not exercised; 2560 DIP is an explicit layout width.",
                           "CPU is browser process group time; UI stalls are dispatcher delay, not a game FPS metric.",
                           "Concurrent isolated sessions stress the same host; startup comparisons use repeated sequential runs.",
                           "Four original dispatcher stalls remain unresolved even if serial reruns pass; WPR sampling could not start (0xc5585011).",
                           "Further foreground, maximize/minimize/fullscreen and DPI tests stopped at the user's request; continuing runs stay offscreen."])
    (OUT / "verification-summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    chart(series)
    print(json.dumps(dict(Completed=summary["Completed"], ExecutionCompleted=complete,
                         NativeRegressionPassed=summary["NativeRegressionPassed"],
                         UiStalls=len(incidents), LongRuns=len(long_runs), Matrix=len(matrix), Windows=len(windows), SerialRetests=len(serial))))


if __name__ == "__main__":
    main()
