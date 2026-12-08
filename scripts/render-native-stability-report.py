"""Render the local, isolated verification results without third-party packages."""
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "artifacts/native-stability"
data = json.loads((OUT / "verification-summary.json").read_text(encoding="utf-8-sig"))


def mib(value):
    return f"{value / 1024**2:,.1f}"


def chart():
    width, height = 1000, 510
    left, top, plot_w, plot_h = 80, 65, 860, 350
    maximum = max(s["PrivateBytes"] / 1024**2 for r in data["LongRuns"] for s in r["Samples"])
    maximum = max(200, ((int(maximum) // 200) + 1) * 200)
    parts = [f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}">',
             '<rect width="100%" height="100%" fill="#f7f5f1"/>',
             '<g font-family="Segoe UI,Arial,sans-serif" fill="#36332e">',
             '<text x="80" y="30" font-size="20">Native WinUI + WebView2: process group private bytes</text>',
             '<text x="80" y="49" font-size="12">Both copied userscripts; temporary profiles; one tab reopened every 30 seconds</text>']
    for value in range(0, maximum + 1, 200):
        y = top + plot_h * (1 - value / maximum)
        parts += [f'<path d="M{left},{y}h{plot_w}" stroke="#ded9cf"/>',
                  f'<text x="68" y="{y+4}" font-size="12" text-anchor="end">{value}</text>']
    for minute in range(0, 31, 5):
        x = left + minute / 30 * plot_w
        parts += [f'<text x="{x}" y="{top+plot_h+22}" font-size="12" text-anchor="middle">{minute}</text>']
    colors = ["#9a701d", "#376c79"]
    labels = ["4 tabs / GPU off / 20 min", "8 tabs / GPU on / 30 min"]
    for index, run in enumerate(data["LongRuns"]):
        points = " ".join(f'{left+s["ElapsedMilliseconds"]/60000/30*plot_w:.1f},{top+plot_h*(1-s["PrivateBytes"]/1024**2/maximum):.1f}' for s in run["Samples"])
        parts += [f'<polyline points="{points}" fill="none" stroke="{colors[index]}" stroke-width="2.5"/>',
                  f'<path d="M{left+index*400},465h25" stroke="{colors[index]}" stroke-width="3"/>',
                  f'<text x="{left+35+index*400}" y="470" font-size="14">{labels[index]}</text>']
    parts += ['<text x="18" y="60" font-size="12">MiB</text>',
              '<text x="940" y="452" font-size="12" text-anchor="end">Elapsed minutes</text>',
              '</g></svg>']
    (OUT / "memory-trend.svg").write_text("\n".join(parts), encoding="utf-8")


chart()
lines = ["# 单行标签栏与外部脚本稳定性验证报告", "", f'生成时间：{data["Generated"]}（Asia/Singapore）。', "",
         "验证状态：" + ("完整长测已结束。" if data["Completed"] else "长测进行中；下列未完成行不能视为通过。"), "",
         "## 实现与定位", "",
         "- 单行顶栏按同一垂直中心布局，常规字号顶栏 48 DIP、标签 36 DIP、导航和添加按钮 32 DIP、渠道入口最小 26 DIP；昵称省略并提供完整提示，窄窗将辅助导航收入更多菜单。标签头与菜单原位更新。",
         "- 快速换服只由按钮提交一条事件；下拉选择不提交。浏览器导航、重建和释放增加 UI 调度、串行操作及视图/文档代次校验；主窗口等待原生视图关闭后再退出。",
         "- 弹窗使用 NewWindowRequested deferral 和受管理子窗口，继承父 Profile，按父标签复用命名窗口；初始化中关闭、重复关闭、嵌套子窗口和父窗口先关闭均纳入测试。",
         "- 共享环境故障由一个恢复任务协调；补齐临时恢复失败后的再次重试。保留五分钟最多两次自动恢复和仅影响当前标签的无外部脚本重试。",
         "- 补齐 GM 值变化监听、移除监听和打开/关闭子窗口；按槽位及插件隔离。可变存储初始化与大型脚本代码分离，写值不再重注册整个脚本包；菜单、XHR 和异步拒绝进入插件状态。",
         "- 修复临时资源流在混合同步/异步释放时的清理竞争，限定只删除该流拥有的文件；完善缓存发布/淘汰竞争保护。", "",
         "**已复现的脚本负载问题**：多渠道登录 1.4.9 在等待 Sgs 对象时，poll 与 installNotifyHook 每轮各排出一个新 poll，导致待执行定时器指数增长。适配仅命中版本及故障代码形态，通过局部 setTimeout/clearTimeout 合并同一轮询；不修改用户脚本文件和全局页面定时器。100 轮 JS 回归验证待执行轮询上限为 1，游戏对象出现后清空。", "",
         "修复前隔离 2 标签在约 10 秒时 Private Bytes 达 2,614,173,696 字节，约 21 秒时心跳停止；适配后同一脚本 2 标签 20 秒样本为 571,510,784 字节，心跳持续。两者为局部复现实验，并非真实游戏基准。", "",
         "此前 2026-11-27 10:47–10:50 的 WER 记录确认 EmbeddedBrowserWebView.dll 159.0.4402.13、异常 0x80000003、偏移 0x12c03d。缺少 dump，不能据此认定脚本或 Beta 运行时就是该原生崩溃根因。脱敏签名见 original-wer-signatures.json。", "",
         "## 构建与 UI", "",
         f'- Release 测试：{data["Tests"]["passed"]}/{data["Tests"]["total"]}，失败 {data["Tests"]["failed"]}；记录 test-results/release-tests.trx。',
         "- build-csharp.ps1 -NoPause 全流程通过，包含严格构建、测试、发布、安装包与便携包；日志 full-build.log。构建诊断的 7 个受控正反例通过。",
         "- TemporaryAssetStreamTests 连续 25 轮、每轮 11 项全部通过，含 8 路并发 × 32 次临时下载；记录 temporary-stream-stress.log。",
         "- 原生 SettingsSmoke 通过：Light/Dark/System，480/683/960/1366/2560 DIP，1/4/8 标签，主界面及 Modal/WebModal/Popover/Toast、1000 行虚拟化、键盘禁用态、窗口事件释放、缓存页面输入保持、换服事件次数。",
         "- 实际 DPI 为 150%。实测顶栏 48、标签 36，刷新/设置/添加/标签头中心均为 23.3 DIP。2560 DIP 为显式根布局宽度，超出本显示器允许的原生窗口跟踪宽度。100%/125%/200% DPI 尚未在对应显示设置下验证。",
         "- 截图与明细：../v103-ui/result.txt、../v103-ui/toolbar-Light-480.png、../v103-ui/toolbar-Dark-1366.png、../v103-ui/main-modal-Dark.png、../v103-ui/accounts.png。", "",
         "## 原生浏览器循环与故障", "",
         "测试宿主为真实 WinUI Window/WebView2，复用产品环境管理器、弹窗管理器及脚本注入代码。所有 HTTP 请求在本地夹具响应或拒绝，GM 网络请求不进入真实服务；使用临时 Profile、脚本副本，不操作生产账号。", "",
         "|测试|脚本|运行时|循环|创建/关闭弹窗|进程退出码|原生崩溃事件|",
         "|---|---|---|---:|---:|---:|---:|"]
for run in data["CycleMatrix"]:
    lines.append(f'|{run["Name"]}|{run["Scripts"]}|{run["Runtime"]}|{run["Cycles"]}|{run["PopupCreated"]}/{run["PopupClosed"]}|{run["ExitCode"]}|{run["NativeCrashes"]}|')
lines += ["", "每个运行时覆盖无脚本、登录脚本、棋类脚本、同时启用四组。带 faults 的组只终止自身临时浏览器进程，并模拟 renderer crash；8 个并发环境恢复请求只生成一个替代环境。latest-edges 额外验证嵌套窗口释放、原生初始化中关闭、重复关闭和准备阶段故障后重试。故障注入产生的预期 ProcessFailed 单列在各组 events.jsonl，不能视作意外故障。", "",
          "Stable 使用官方 Microsoft Fixed Version 158.0.4370.45 x64，放置于独立测试目录，没有修改系统运行时。CAB SHA-256：A7D41BC8B51F5594130113C8E218742A2762FBC74C4EE4C2A4E59B9EC172AFF5；下载后的 msedgewebview2.exe Authenticode 为 Microsoft Corporation、Valid。系统运行时为 159.0.4402.13 beta。来源记录 runtime/source.txt。", "",
          "## 完整长测", "",
          "两组均启用两个脚本，每 5 秒检查每个标签心跳、Cookie 与 LocalStorage 隔离；持续切换标签，每 30 秒关闭并重开末尾标签。后台保留在线，仅降为 Low 内存目标。", "",
          "|测试|状态|实际经过秒|重开次数|心跳检查|意外 ProcessFailed|退出码|末次 Private MiB|末次 Working Set MiB|",
          "|---|---|---:|---:|---:|---:|---:|---:|---:|"]
for run in data["LongRuns"]:
    lines.append(f'|{run["Name"]}|{"通过" if run["Passed"] else "未完成"}|{run["ElapsedSeconds"]}|{run["Reopenings"]}|{run["HeartbeatChecks"]}|{run["ProcessFailures"]}|{run["HostExitCode"]}|{mib(run["PrivateBytesLast"])}|{mib(run["WorkingSetLast"])}|')
lines += ["", f'![内存采样]({(OUT / "memory-trend.svg").as_posix()})', "",
          "采样含客户端及 WebView2 环境返回的进程组；CPU 记录为两次采样间 CPU 时间增量，不是 CPU 百分比。曲线包含重开、GC 和浏览器缓存波动，不能用有限时长证明所有场景不存在泄漏。此前中断的 beta-4/beta-8 长测仅保留诊断，不计入通过结果。", "",
          f'冻结的 Debug 原生长测宿主 Jinnangdai.Client.dll SHA-256：{data["SnapshotClientSha256"]}。后续修正 DEBUG SettingsSmoke 的控件定位与路径规范化，以及主题动画取消时避免访问已关闭视图的保护；浏览器运行代码未更改。主题关闭保护由最新 SettingsSmoke 单独验证。', "",
          "## 8 标签合成性能对照", "",
          "独立 WinForms WebView2 测试夹具，8 个本地 Canvas 页面、30 秒、临时数据，GPU 开启；并行组及旧独立环境为并行启动，错峰组逐个等待 DOM 就绪。不同于含用户脚本的原生长测，也不同于真实游戏。内存为末 10 次采样均值，仅一次样本组。", "",
          "|方式|启动毫秒|进程数|Private MiB 均值|", "|---|---:|---:|---:|"]
for run in data["SyntheticBenchmarks"]:
    lines.append(f'|{run["Name"]}|{run["StartupMilliseconds"]}|{run["Processes"]}|{mib(run["PrivateBytesMean"])}|')
legacy, shared, staggered = data["SyntheticBenchmarks"]
reduction = 100 * (1 - shared["PrivateBytesMean"] / legacy["PrivateBytesMean"])
startup = 100 * (shared["StartupMilliseconds"] / legacy["StartupMilliseconds"] - 1)
lines += ["", f'此夹具共享并行组的 Private Bytes 比旧独立环境降低 {reduction:.1f}%，启动变化 {startup:+.1f}%。逐个等待 DOM 的错峰组全部标签就绪较慢（{staggered["StartupMilliseconds"]} ms）；不能据此宣称产品默认错峰启动已满足“不增加超过 15%”。真实账号下 8 标签内存降低 20% 与启动 15% 两项目标仍缺少有效生产前后基线。', "",
          "## 脚本指纹与发布物", "", "|脚本|版本|字节|SHA-256|", "|---|---|---:|---|"]
for script in data["Scripts"]:
    lines.append(f'|{script["Name"]}|{script["Version"]}|{script["bytes"]}|{script["sha256"]}|')
lines += ["", "|文件|字节|SHA-256|", "|---|---:|---|"]
for artifact in data["Artifacts"]:
    lines.append(f'|{artifact["Name"]}|{artifact["Bytes"]}|{artifact["Sha256"]}|')
lines += ["", "发布校验覆盖运行目录清单与哈希、便携包解压、1.0.2 覆盖升级模拟及旧下载别名一致性，见 ../v103-release-validation.json。安装器未实际执行。安装器使用本机自签名证书 CN=Jinnangdai Secure Client，系统显示根证书不受信任；不代表公开受信任的代码签名。", "",
          "## 验证边界与后续验收", "",
          "- 未验证真实渠道授权、二维码确认、生产账号登录与游戏对局；本轮验证启动、iframe、窗口生命周期、隔离、心跳与受控故障。",
          "- 原生主窗口完整生产初始化与上述隔离浏览器宿主存在差异，不能把夹具通过等同于全部生产功能通过。",
          "- 100%/125%/200% DPI、真实游戏的严格内存/启动基准及长期泄漏评估仍需验收。有限循环和 20/30 分钟夹具运行不构成永不卡顿或崩溃的保证。",
          "- 不引入 React，不修改用户脚本源码，不复制旧 WebView2 内部数据库，不修改插件启用配置或系统运行时。", ""]
(OUT / "STABILITY-REPORT-2026-11-27.md").write_text("\n".join(lines), encoding="utf-8")
print(OUT / "STABILITY-REPORT-2026-11-27.md")
