"""Produce the reviewable Chinese delivery report from observed artifacts."""
import json
import shutil
import subprocess
import xml.etree.ElementTree as ET
from pathlib import Path
from datetime import datetime
from zoneinfo import ZoneInfo, ZoneInfoNotFoundError

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "artifacts/v103-frame-repair"
data = json.loads((OUT / "verification-summary.json").read_text(encoding="utf-8"))


def link(label, path):
    return f"[{label}](<{Path(path).resolve().as_posix()}>)"


def status(run):
    return "通过" if run.get("Passed") else "未完成" if not run.get("Complete") else "失败"


def mib(value):
    return f"{value/2**20:.1f}" if value is not None else "—"


def number(value):
    return f"{value:.2f}" if value is not None else "—"


def test_counts(name):
    path = OUT / "test-results" / name
    if not path.exists():
        return "未验证"
    root = ET.parse(path).getroot()
    node = root.find("{*}ResultSummary/{*}Counters")
    return f'{node.attrib["passed"]}/{node.attrib["total"]} 通过；失败 {node.attrib["failed"]}'


screens = OUT / "screenshots"
screens.mkdir(exist_ok=True)
for source in (ROOT / "artifacts/v103-ui").glob("*.png"):
    if source.name.startswith(("toolbar-", "main-modal-")) or source.name in ["accounts.png", "plugins.png"]:
        shutil.copy2(source, screens / source.name)

try:
    generated = datetime.now(ZoneInfo("America/Los_Angeles")).isoformat(timespec="seconds")
except ZoneInfoNotFoundError:
    # Windows Python installations may lack IANA tzdata. Use the operating
    # system's Pacific timezone rules instead of installing dependencies.
    generated = subprocess.check_output(["powershell", "-NoProfile", "-Command",
        "[TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([DateTimeOffset]::UtcNow, 'Pacific Standard Time').ToString('o')"], text=True).strip()

lines = [
    "# 1.0.3 原生崩溃修复与稳定性验证报告",
    "",
    f"生成时间：{generated}（America/Los_Angeles）。原始 Windows 日志保留主机 UTC+08:00 时间，分析以日志自带偏移为准。",
    "",
    "版本仍为未发布的 **1.0.3 候选版本**。" + ("下列最终包自动化回归及四组长测已执行完毕。" if data["ExecutionCompleted"] else "最终包长测尚在进行。") + ("全部已执行门槛通过。" if data["Completed"] else "**发布门槛未全部通过，不能作为全面稳定性通过报告。**"),
    "",
    "已确认的失效帧注销原生崩溃回归" + ("通过；18 个最终包隔离会话均正常退出，轮数、正常退出状态及程序指纹一致。" if data["NativeRegressionPassed"] else "尚未全部通过。") + "并发窗口切换的四次 3–4 秒停顿仍未完成归因；串行复测通过只能缩小触发范围，不能表示已经修复卡顿。",
    "",
    "## 根因与证据",
    "",
    "本机七份用户崩溃转储均存在相同托管调用链：`iframe Destroyed → EventSubscriptions.Dispose → CoreWebView2Frame.remove_FrameCreated → EmbeddedBrowserWebView.dll`。Windows 崩溃签名为 `0x80000003`，模块版本 `159.0.4402.13`，偏移 `0x12c03d`。普通模式与关闭 GPU 的兼容模式都曾出现，不能将根因归于外部脚本或 Beta 运行时。",
    "",
    "在未修改的旧包 `F:/测试/Jinnangdai`、临时数据目录和合成 iframe 删除脚本下，重新触发了相同原生退出，客户端退出码 `-2147483645`。外部监督器记录了第二机会异常并生成转储；相同用例在修复后通过。合成脚本只用于复现，没有修改用户两个脚本。最大化与真实游戏 iframe 销毁之间的具体因果关系仍不能单凭本地夹具下结论；本轮修复的是已被转储和可重复用例确认的失效帧注销路径。",
    "",
    "- " + link("七份用户转储调用栈", OUT / "crash-stacks.txt"),
    "- " + link("旧包定向复现调用栈", OUT / "before-reproduction-stack.txt"),
    "- " + link("Windows 同签名崩溃记录", OUT / "windows-crash-signatures.json") + "（归档中共 17 条同签名历史记录，不表示修复后新增故障）。",
    "- " + link("旧包监督器记录", ROOT / "artifacts/v103-repair/startup/frame-before-old-beta-01/monitor.json") + "；" + link("旧包第二机会异常事件", ROOT / "artifacts/v103-repair/startup/frame-before-old-beta-01/debug-events.jsonl"),
    "",
    "## 实施的修复",
    "",
    "1. 新增 `FrameLifetimeContext` 与统一注册表，以托管状态记录所属视图、父帧和文档代次。`Destroyed` 首先使当前帧及后代失效，只放弃订阅引用，不对失效 COM 帧再次调用事件注销或 `IsDestroyed()`。父文档导航后，其旧子帧也不得原生注销。",
    "2. 正常关闭通过 UI 调度串行执行，先停任务及取消请求，再清理有效订阅，关闭一次控制器，最后释放响应流。主标签等待控制器清理完成后才释放槽位；重建浏览器时也将流释放移至旧控制器关闭之后。子页面与授权页面沿用受管理关闭路径。",
    "3. 脚本注入、GM 请求、存储同步及菜单操作在异步返回后校验视图、帧和文档代次；导航与销毁取消所属文档工作。过期结果直接丢弃。",
    "4. 合并同轮尺寸布局更新并记录窗口状态/DPI；最大化仅更新布局。内存策略可取消，并检查窗口和视图代次。采样 UI 调度延迟，超过两秒写入停顿诊断。",
    "5. 单实例激活在 30 秒原生等待超时后不再同步无限等待；兼容性重复告警按有界签名集合合并。更新和重启经过统一窗口清理与正常退出状态落盘。",
    "6. Debug 的开发资源回退必须显式启用，公开构造入口保持资源缺失即报错；没有跳过原失败断言。",
    "7. 诊断导出包含当前会话，以及被运行状态确认的上次异常会话。崩溃签名只在 WER 的 PID 与进程创建/结束时间范围一致时关联；无法读取时明确记为不可用。包含构建指纹、实际运行时、GPU 和窗口状态。",
    "8. 构建脚本增加候选目录占用检查，在删除前拒绝仍被程序使用的目录。本轮一次重建因长测占用而失败，失败日志保留；后续完整构建成功。",
    "",
    "## 单元、构建和原生短测",
    "",
    f"- Debug：{test_counts('frame-debug-delivery.trx')}。",
    f"- Release：{test_counts('frame-release-delivery.trx')}。",
    "- 新增失效帧禁止原生注销、重复清理、后代清理、父文档导航、导航/重建/关闭过期回调、文档任务取消和诊断会话/崩溃签名匹配测试；既有恢复、监听释放、资源及临时流释放测试继续通过。",
    "- " + link("完整发布构建日志", OUT / "full-build-delivery-complete.log") + "，使用项目完整构建脚本，严格警告检查，校验免安装包清单后生成安装包。",
    "- " + link("构建诊断专项日志", OUT / "build-diagnostic-tests.log") + "：9 个用例通过；其中告警/错误夹具的非零退出为预期结果。",
    "",
    "原生短测通过真实发布启动器、加密资源加载和主窗口执行，使用临时 Profile。四种脚本组合为无脚本、登录脚本 1.4.9、自走棋脚本 2.0.4、两者同时启用。每组包含创建/删除/嵌套/替换 iframe、每十轮父文档导航、渠道子页面、命名页复用、Profile/opener、返回关闭和换服清理。",
    "",
    "| 运行时 | 脚本组合 | iframe 轮数 | 子页面轮数 | 窗口循环 | 原生回归 | UI 响应 |",
    "|---|---|---:|---:|---:|---|---|",
]
for run in data["Matrix"]:
    r = run["Result"]
    evidence = link(run["Name"].rsplit("-", 1)[1], ROOT / "artifacts/v103-repair/startup" / run["Name"] / "monitor.json")
    lines.append(f'| {r.get("runtime", "—")} | {evidence} | {r.get("frameCycles", "—")} | {r.get("cycles", "—")} | {r.get("windowCycles", "—")} | {"通过" if run["NativePassed"] else "未通过"} | {"通过" if run["ResponsivenessPassed"] else "未通过"} |')
lines += [
    "",
    "另在两种运行时下，分别对 1、8 标签执行 30 轮最大化、还原、最小化和两次 F11，并在每轮切换所有标签：",
    "",
    "| 用例 | 轮数 | 结果 |",
    "|---|---:|---|",
]
for run in data["WindowTests"]:
    evidence = link(run["Name"], ROOT / "artifacts/v103-repair/startup" / run["Name"] / "monitor.json")
    lines.append(f'| {evidence} | {run["Result"].get("windowCycles", "—")} | {status(run)} |')
lines += [
    "",
    "### 仍未解决的并发窗口卡顿",
    "",
    "最初短测与四组长测并发启动、多个客户端同时最大化/还原/F11 时，无脚本的两组短测记录了四次超过两秒的 UI 调度延迟。它们正常退出且没有原生异常，但 **UI 响应门槛失败**。原始失败不因之后复测通过而删除，也不能直接认定外部脚本或某个运行时是根因。",
    "",
    "| 用例 | 时间（原始偏移 +08:00） | UI 延迟 ms |",
    "|---|---|---:|",
]
for incident in data["UiStallIncidents"]:
    lines.append(f'| {incident["Name"]} | {incident["Time"]} | {incident["DelayMs"]} |')
lines += [
    "",
    "随后只串行执行窗口操作的两次无脚本复测，每次仍覆盖 100 轮 iframe、50 轮子页面及 30 轮窗口操作；其他四组长测继续在屏幕外运行，因此这不是全机空闲基线。结果如下：",
    "",
    "| 用例 | 最大 UI 延迟 ms | 结果 |",
    "|---|---:|---|",
]
for run in data["SerialRetests"]:
    evidence = link(run["Name"], ROOT / "artifacts/v103-repair/startup" / run["Name"] / "monitor.json")
    lines.append(f'| {evidence} | {number(run["MaximumUiDelayMs"])} | {status(run)} |')
lines += [
    "",
    "系统采样尝试 `wpr -start GeneralProfile -filemode` 返回 `0xc5585011`（无法启用分析策略），没有取得可用于归因的 ETW 记录。未修改系统策略或启动提权采样。另有已编译的独立响应监控工具，但未执行，不计入验证证据。并发窗口卡顿的具体线程/驱动归因仍未完成，当前证据只支持串行复测未复现。",
    "",
    "用户要求测试不打扰正常使用电脑后，已停止新的前台窗口、最大化、全屏及显示配置补测；仅让已进入屏幕外阶段的隔离长测自然结束。此限制覆盖后续验证，未以通过标记代替未执行项目。",
    "",
    "两种运行时的独立原生 WinUI 故障夹具也通过：真实终止浏览器进程，八个并发恢复请求只创建一次新环境；模拟渲染器退出后重开；覆盖初始化中关闭、重复关闭、父页面先关闭及一次恢复准备失败后的重试。它验证公共环境/弹窗管理路径，不等同于真实游戏中的自动恢复验证。",
    "",
    "- " + link("当前运行时故障事件", ROOT / "artifacts/native-stability/frame-fault-beta-delivery/events.jsonl"),
    "- " + link("独立 Stable 故障事件", ROOT / "artifacts/native-stability/frame-fault-stable-delivery/events.jsonl"),
    "",
    "## 最终交付包长测及性能",
    "",
    "四组并行隔离会话均先执行 100 轮 iframe、50 轮子页面和 5 轮窗口状态操作，然后保持后台心跳，每 30 秒关闭并重开最后一个标签。要求正常退出、监督器无第二机会原生异常、无 Windows 客户端崩溃事件、无未处理异常且无非预期 WebView 进程故障。每个会话的客户端 SHA-256 必须与最终分发文件一致才判通过。",
    "",
    "| 用例 | 保持运行秒数 | 启动至退出秒数 | 重开次数 | 心跳检查 | 最大 UI 延迟 ms | 结果 |",
    "|---|---:|---:|---:|---:|---:|---|",
]
for run in data["LongRuns"]:
    evidence = link(run["Name"], ROOT / "artifacts/v103-repair/startup" / run["Name"] / "monitor.json")
    lines.append(f'| {evidence} | {run["Result"].get("seconds", "—")} | {number(run["DurationSeconds"])} | {run["Reopens"]} | {run["Heartbeats"]} | {number(run["MaximumUiDelayMs"])} | {status(run)} |')
lines += [
    "",
    "以下是 WebView2 浏览器进程组指标，不包含客户端自身内存。预热三分钟后取前、后各 12 个采样点的 Private Bytes 均值，趋势为预热后线性拟合；原始 CSV 一并交付，不仅凭单次内存值判断泄漏。CPU 使用已存在进程相邻采样之间的 CPU 时间增量除以采样时长，表示占一个逻辑核心的百分比；新进程首次采样之前消耗的 CPU 未计入，因此不是总负载的完整上界。",
    "",
    "| 用例 | 预热头部 MiB | 尾部 MiB | 变化 | 趋势 MiB/min | 峰值 MiB | CPU 单核占比 |",
    "|---|---:|---:|---:|---:|---:|---:|",
]
for run in data["LongRuns"]:
    lines.append(f'| {run["Name"]} | {mib(run["WarmFirstPrivateBytes"])} | {mib(run["WarmLastPrivateBytes"])} | {number(run["WarmChangePercent"])}% | {number(run["WarmSlopeMiBPerMinute"])} | {mib(run["PrivateBytesPeak"])} | {number(run["CpuSingleCorePercent"])}% |')
if all(run["Complete"] for run in data["LongRuns"]):
    lines += [
        "",
        "本次观察窗内，4 标签两组内存有小幅正增长，8 标签两组尾部均低于预热头部；曲线存在回落，没有随每次关闭重开单调攀升。4 标签的小幅正趋势仍需更长时间和实际游戏数据排查，不能仅凭 20/30 分钟夹具排除慢速泄漏。机器汇总中保留三分钟分段均值，没有将内存门槛自动判为全部通过。",
        "",
    ]
    lines += ["- " + link(run["Name"] + " 性能 CSV", OUT / (run["Name"] + "-performance.csv")) for run in data["LongRuns"]]
lines += ["", "![](" + (OUT / "memory-trend.svg").as_posix() + ")", "",
          "启动对比在同机、同脚本和临时 8 Profile 下按旧/新包交替各三次，取中位数；使用最终匹配组，排除此前并发长测期间的旧包预采样。首个导航完成时间沿用客户端计时；8 个控制器就绪从原生启动器开始计时，包含公开发布启动链。两者均不是完成真实游戏登录的时间。", "",
          "| 运行时 | 指标 | 旧包 ms | 新包 ms | 增幅 | ≤15% |", "|---|---|---:|---:|---:|---|"]
for runtime in ["beta", "stable"]:
    old, new = [next(r for r in data["Startup"] if r["Runtime"] == runtime and r["Edition"] == e) for e in ["old", "new"]]
    for metric, label in [("FirstNavigationMedianMs", "首个导航完成"), ("EightControllersMedianMs", "8 控制器就绪")]:
        a, b = old[metric], new[metric]
        change = 100*(b-a)/a if a is not None and b is not None else None
        lines.append(f'| {runtime} | {label} | {number(a)} | {number(b)} | {number(change)}% | {"通过" if change is not None and change <= 15 else "未通过"} |')
lines += [
    "",
    "## UI、限制和独立回归项",
    "",
    "最终 Debug UI 烟雾检查通过 Light/Dark/System、480/683/960/1366/2560 DIP、1/4/8 标签；顶栏 48、标签 36，检查所有关键元素垂直中心、紧凑模式、覆盖层边界、焦点、禁用态、1000 行列表虚拟化及关闭后的事件释放。设置快速换服验证为选择不提交、一次点击只提交一次。",
    "",
    "- " + link("最终 UI 检查日志", OUT / "ui-delivery.txt") + "；" + link("浅色 683 宽截图", screens / "toolbar-Light-683.png") + "；" + link("深色 480 宽截图", screens / "toolbar-Dark-480.png") + "；" + link("登录 Modal 截图", screens / "main-modal-Light.png"),
    "- **未验证**：100%、125%、200% 实际显示 DPI。本机实际为 150%。2560 DIP 使用显式布局宽度，因为当前显示器限制原生窗口跟踪宽度。截图使用 RenderTargetBitmap，原生 WebView 像素不在其内。",
    "- **未验证**：生产账号真实登录、真实第三方授权和游戏对局中的帧率/长时行为。测试页面由本地夹具响应，未访问生产账号，未修改用户脚本或系统运行时。不能据此承诺任意电脑/游戏下永不崩溃。",
    "- 路径相关 `0xC0000374` 启动堆损坏作为独立回归保留；本轮深层临时数据路径启动与已有短运行缓存路径策略未复现该错误，不把它与本次 `0x80000003` 混为一个根因。",
    "- 首次 UI 检查因夹具在 XamlRoot 就绪前访问而失败，已增加明确就绪等待并重跑；" + link("保留的首次失败记录", OUT / "ui-initial-failure.txt") + "。",
    "- 最终安装包使用项目既有自签代码签名证书 `CN=Jinnangdai Secure Client`。本机证书链根不受信任，未导入根证书或修改系统信任；" + link("签名状态原始记录", OUT / "signatures.json") + "。",
    "",
    "## 交付文件与复查入口",
    "",
]
for package in data["Packages"]:
    path = ROOT / "installer_output" / package["Name"]
    lines += ["- " + link(package["Name"], path) + f'（{package["Bytes"]:,} 字节）', f'  - SHA-256：`{package["Sha256"]}`']
lines += [
    "- " + link("机器可读验证汇总", OUT / "verification-summary.json"),
    "- " + link("程序/核心/资源/包指纹", OUT / "package-fingerprints.json"),
    "- " + link("最终包指纹与隔离测试进程退出核对", OUT / "delivery-final-checks.json") + "（保留用户正常运行的程序；只核对已记录的隔离测试身份）。",
    "- " + link("最终发布文件清单", OUT / "release-manifest.json"),
    "",
    "所有 `frame-delivery-*` 会话的 `monitor.json`、`diagnostic-result.json`、客户端日志和监督器事件保存在 `artifacts/v103-repair/startup/`；性能 CSV 位于本报告目录。`frame-long-*-01` 为最终边界修复前的一轮已完成长测，只作为补充证据，不替代上述最终包长测。",
    "",
    "复查命令：`python scripts/analyze-frame-stability.py` 后运行 `python scripts/render-frame-repair-report.py`。完整构建为 `powershell -NoProfile -ExecutionPolicy Bypass -File build-csharp.ps1 -NoPause`，应先结束使用分发目录的程序。报告不会将未完成或失败项目自动标为通过。",
]
(OUT / "1.0.3原生崩溃修复与验证报告.md").write_text("\n".join(lines)+"\n", encoding="utf-8")
print("REPORT_WRITTEN completed=" + str(data["Completed"]))
