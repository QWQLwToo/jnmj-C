# 第 2 步退回复修：原生崩溃与真实 Tooltip

日期：2026-12-08（Asia/Singapore）。本报告续接 [STEP4.md](STEP4.md)，不覆盖第 2/3/4 步的旧失败。实现基准仍是已安全同步的用户源码，工作目录与任务分支不变。

本轮交付可复现的根因证据、聚焦修复、原生整场及性能复测；**不是四项目标完成声明，也不是发布或安装许可**。最终结论交既定独立复核，本轮不额外发起评审会话。

## 退回事项如何处理

| 退回事项 | 本轮处理和证据边界 |
|---|---|
| 干净 Debug 整场、直启与启动器仍 `0xc0000374` | 用保留包再次复现，捕获实际越界写入及释放栈；修复后在原长路径运行，最终同字节 Debug 包直启和启动器两场均得到最终 marker 和退出 0 |
| 原 WER 只有 StackHash，不能推断同根因 | 新增本地原生调试探针；拿到 MRM 分配/路径调用参数、写断点和堆释放证据。只归因本轮捕获的越界，不把所有历史同码失败归成同根因 |
| 不能把重建成功写成修复 | 1.6 后期修补包仍失败并保留；1.7 实际 DLL 的参数从“字节数当字符数”变成正确字符数，另有完整场景复测。依赖修复而非仅重建 |
| 真实 OS Tooltip 旧失败 | 修复诊断鼠标注入：绝对虚拟桌面坐标的 `SendInput`，替换仅 warp/零相对位移；不改 React Tooltip 产品逻辑。最终两场各 3 次真实悬停/移出，记录 DOM hover、HWND 命中、几何和截图；只关闭 More 图标这一路的旧缺陷，不代表所有图标全部场景 |
| 更新窗口四失败/两通过不可混淆 | 旧 [第4步原生结果](evidence/step4/native-summary.json) 保留。当前依赖下 Debug 直启/启动器与 Release 更新夹具各完成一场；后台仍是内存替身，不是可信真实包正路径或全部主窗口协调退出 |
| 短测 CPU 超限 | 旧 +0.51056 个百分点明确仍失败。另按预先固定计划做同条件 3×30 秒和 300 秒前后复测；新增每个进程角色的 CPU 增量，不挑选低轮次。详见性能节及原始样本 |
| 证据和大量未验证项 | 另存 172 控件映射、1376 控件×场景缺口及本轮场景表；旧 80 场景、全部业务/安装/16GB 缺口不删除、不自动升级为通过 |

## 根因与最小修复

对 `ui-step2-step4-debug-package` 的复现，本次实际进入了 `app-launched` 和 `HeroSettingsSmoke`，不再把所有历史故障概括为“停在 create-app”。原生证据显示：

1. `MRM!MrmGetFilePathFromName` 请求分配 `0x118`（280）字节。
2. 同一输出缓冲区传给 `PathCchCombineEx` 的 `cchPathOut` 却是 `0x118`（280 个宽字符）。
3. 对缓冲区末尾设硬件写断点，捕获 `KERNELBASE!PathCchCombineEx+0xd9e` 的越界写入；随后 `MrmFreeResource/RtlFreeHeap` 检测尾部损坏并报 `0xc0000374`。缓冲区曾包含扩展路径前缀。
4. 托管栈关联 `Application.Start → Program.Run`。这比异常码/StackHash 相同有更直接的依据；仍不证明每个历史崩溃都来自此处。

微软官方修复是 [WindowsAppSDK PR #4873](https://github.com/microsoft/WindowsAppSDK/pull/4873)，2024-11-13 合入，commit `1db04b650194f090ba1b52ae48f61277737c19f0`，把 `MRM.cpp` 的容量参数从 `size` 改为 `length`。本轮通过官方 GitHub REST 的 PR/files 只读接口交叉核对；网页读取未返回文本。来源、实际参数和范围记于 [官方修复记录](evidence/step2-round2/official-fix.json)。

尝试 `Microsoft.WindowsAppSDK 1.6.250602001` 后，实际 MRM DLL 仍传错容量并崩溃；该失败不删除，也不因源码标签已有修复而宣称已修复。最终将 Shell 的自包含依赖由 `1.6.250108002` 定向更新为 `1.7.260224002`。保留 WinUI/.NET 8/WebView2/React 宿主，不做迁移或宿主重写、不安装系统运行时。

修复后同一路径调用捕获到：**同一指针分配 `0x11c`（284）字节，传入 `0x8e`（142）个宽字符**。这项探针在参数现场主动结束隔离进程，不计作 UI 整场通过。MRM 的微软签名与各版本 SHA-256 可查 [签名](evidence/step2-round2/mrm-signatures.json)、[构建指纹](evidence/step2-round2/build-fingerprints.json)。本轮不认证其他 Windows 版本兼容性，也不把已停止服务的依赖写成可发布支持结论。

支持周期是独立风险，不能被崩溃修复掩盖：微软 [稳定通道生命周期表](https://learn.microsoft.com/windows/apps/windows-app-sdk/stable-channel) 显示选用的 Windows App SDK 1.7.9 已于 **2026-05-27** 停止服务；任务日期 2026-12-08 时，表中当前稳定线为 2.7.0。这里选 1.7.9 是为了用最小依赖变化验证已捕获的 MRM 修复，不代表发布版本选择获批。迁移到受支持稳定线、重新完成兼容/性能/安装验收，仍交独立复核决定；本轮不能据此发布。

脱敏的有界栈和参数见 [原错误参数/写入](evidence/step2-round2/debugger/parameters.txt)、[越界写栈](evidence/step2-round2/debugger/writer.txt)、[1.6 后期包仍失败](evidence/step2-round2/debugger/fixed-probe.txt)、[修复后容量](evidence/step2-round2/debugger/capacity17.txt)。[原始来源与哈希](evidence/step2-round2/debugger-provenance.json) 指向本地原始文件；完整调试日志中的 PEB/环境、转储、隔离密码库和浏览器 profile 不提交。

## 交互变更与当前运行证据

本轮不扩展 HeroUI/Pro API，不升级这两个库、不改授权或更新信任门禁。继续沿用已确认的 HeroUI React/styles **3.2.8** 和已有有效授权的 Pro **1.0.1**。组件/官方示例的已用与未用覆盖仍见 [STEP2.md 的版本与来源表](STEP2.md#版本与官方来源) 和 [初始官方核对](evidence/official-references.json)。本轮实际重读本地 Tooltip 文档；独立 HWND 仍使用现有 HeroUI Tooltip 内容，Button 的 hover/focus/lease 不重写。未引入 Pro 模板或新宿主，也不因根因在平台依赖就替换 UI 框架。

产品修复只有定向的 Windows App SDK 依赖；另外修改两处 `#if DEBUG` 原生验收辅助代码，增加真实鼠标移动、命中/hover 取证、3 轮悬停/移出断言。诊断代码不进入标准 Release。[标准包排除检查](evidence/step2-round2/standard-release-check.json) 与构建指纹独立于更新夹具包。

| 运行 | 结果 | 限制 |
|---|---|---|
| 最终 Debug 原长路径，直接启动 | `HERO_SETTINGS_PASSED`，退出 0 | 隔离凭据/插件和 smokeOnly 主窗，不连接真实账号 |
| 相同 Debug 包，经启动器 | 同 marker，退出 0 | DLL SHA 与直启一致；两场各 3 轮 OS Tooltip |
| Debug 更新设置入口，经启动器与直接启动 | 两场 `UPDATE_WINDOW_PASSED`，退出 0 | 真实设置按钮/WinUI 窗口，后台下载及安装入口是内存/故障替身 |
| 新 Release 更新夹具 | `UPDATE_WINDOW_PASSED`，退出 0 | 非标准发行包，不证明可信包安装或全部主窗退出 |
| 最终标准 Release 干净重建 | MSBuild Rebuild 成功；诊断类型名扫描均不存在 | 本地未签名解包布局，不是安装器或发行包；未安装、未发布 |
| 单元测试 | 725/725，0 失败/跳过 | 不运行 WinUI；第一次省略 x64 导致 AnyCPU Packager 构建前置失败，已记录，非单元失败 |
| 生产 React＋内存宿主 | 顶部/设置 12 组＋更新 9 组通过，0 pageerror | 非原生、非 OS DPI，包含原有 20 次重复、50 轮焦点/取消、动态减少动效等明确断言 |

所有启动尝试，包括旧依赖、1.6 尝试、短路径对照、Tooltip 输入诊断失败和中间成功，逐条保存在 [原生摘要](evidence/step2-round2/native-summary.json)，不只收成功轮次。最终原生报告：[直启](evidence/step2-round2/native/ui-step2-round2-final-native1/report/result.txt)、[启动器](evidence/step2-round2/native/ui-step2-round2-final-native2/report/result.txt)、[更新 Release](evidence/step2-round2/native/ui-step3-round2-release-update1/report/result.txt)。

整场覆盖九分类投影、主题持久化、数值/滑块、过期确认 id 拒绝和取消、隔离凭据分页/查询、插件管理取消、终端日志与内嵌/外置切换、标题真实拖动/双击/边缘缩放、标签选择和关闭、菜单/授权替身状态、响应式窄窗、设置预热/过期释放、弹出宿主回收和拥有者关闭。部分输入是 CDP 或 DOM bridge 而非 OS；具体以每条断言为准，不能把整场 marker 扩大为每个控件所有输入方式通过。

保留设置缓存 **20 秒**和弹出宿主 **30 秒**上限，最终两场实际触发加速计时器并验证 WebView 释放和冷重开；加速计时器并不证明 50 轮＋60 秒自然回稳。本轮没有额外常驻轮询器、全局监听器或 React 动效更改，惰性终端和副作用释放沿用前轮实现。

更新回归重新覆盖：设置按钮 3 次复用同 HWND/worker、关闭设置后后台继续、50 次打开/聚焦/还原、17→68% 隐藏恢复、WM_CLOSE、20 轮隐藏恢复、故障重载后 86%、取消/失败重试、隐藏 ready 不自动安装、取消安装 0 调用、显式确认一次调用失败替身、StopAsync 等待。它不证明真实文件下载/签名校验的正路径，也不证明多主窗口整体协调退出。

Kettu 浏览器实际打开了顶部/设置/更新页面，检查设置确认 Escape 后回到触发按钮；更新安装确认 Escape 后回到“安装更新…”，安装调用 0。顶部点选标签 2 有效；**Kettu 浏览器中的 Control+Tab 没有改变标签，不把它计为原生键盘通过**。开发页有一条非致命 PressResponder 警告，未冒称控制台零警告。详见 [观察记录](evidence/step2-round2/kettu-browser-observation.json)。原生 smokeOnly 日志另有因未创建 CoreApp 引起的存储初始化空引用记录，逐场数量和范围在 [日志限制](evidence/step2-round2/diagnostic-log-findings.json)；整场通过不等于原生日志无错误，不据此归因生产启动问题。

## 性能复测与 CPU 波动分析

准确前测包仍是 `bf493f3`，执行前逐个核对原 SHA。后测为当前干净重建的**标准 Release**，不是带更新诊断类型的夹具。固定 WebView2 `159.0.4402.43`、GPU 开、一个标签、无脚本、新数据、同电源方案。47.38 GiB/18 逻辑 CPU 的同机可比环境，**不是 16 GB 实机**。诊断页有 250 ms 心跳、每 5 秒诊断检查/采样，不是真实游戏零工作空闲。

固定八场：前后各 3×30 秒，再各 300 秒；全部保留。不并行构建、浏览器自动化或原生交互；两个 dev server 已停、自己的浏览器页在首场稳态采样前关闭。采样稳态窗口和门槛不变：外部实际单调间隔，`elapsed >=10s` 到最后样本减 2 秒；跨轮中位；Private 增长不超过 max(30 MiB, 5%)，单核 CPU 增长不超过 0.5 个百分点。WS 可能重复计算共享页。`IncludeMembers` 对两包一致开启，新增 CPU 增量字段只记录已有读取值，不增加产品侧采样器。

最终数值和每轮/进程角色明细由 [performance.json](evidence/step2-round2/performance.json) 及 [八场身份](evidence/step2-round2/performance/identity.json) 重算；原始 samples/run 均随附。下表按该证据填写。

| 固定计划 | Private 中位（MiB） | WS 中位（MiB） | 单核 CPU | 启动中位 | 结果 |
|---|---:|---:|---:|---:|---|
| 3×30 秒前 | 702.04 | 1053.42 | 2.3575% | 662 ms | 三场均退出 0 |
| 3×30 秒后 | 721.78 | 1059.17 | 2.8223% | 674 ms | 三场均退出 0 |
| 短测差值 | +19.74（+2.812%，预算 35.10） | +5.75 | **+0.46485 个百分点** | +12 ms | 内存通过；CPU 以 0.03515 个百分点余量通过既定门槛 |
| 300 秒前 | 677.87 | 1044.56 | 2.5020% | 634 ms | 退出 0 |
| 300 秒后 | 620.09 | 877.71 | 1.9746% | 607 ms | 退出 0 |
| 长测差值 | -57.78（-8.523%） | -166.85 | -0.52734 个百分点 | -27 ms | 通过；单轮长测不能替代短测三轮 |

短测三轮总 CPU 前值为 2.2801/2.3575/2.9681%，后值为 3.1034/1.8242/2.8223%；波动仍明显。前/后的原生进程贡献分别为 2.2075/2.1427/2.4549% 与 2.6653/1.6753/2.0994%，WebView browser 角色为 0/0.2147/0.2913% 与 0.3643/0.0745/0.5051%。因此新结果只能说在预定门槛内复测通过，不能说 CPU 根因或方差已经消失。

旧第 4 步短测 `2.34295→2.85351%`、`+0.51056` 个百分点仍是失败，不因五分钟或本轮不同结果改写。新短测每轮原生进程贡献占大头，WebView browser 进程其次；不同轮次 CPU 起伏并非只有 React renderer。角色明细是本轮新增，不能追溯证明旧轮次是哪段函数造成的波动。诊断心跳/宿主诊断、预热缓存回收时点、少量稳态样本和 OS 调度均是未被本轮归因实验隔离的因素；没有 ETW 调用栈或锁频控制，因此不宣称 CPU 根因已消除或统计显著改善。新的完整固定计划是一次独立复测，仍需既定独立复核审查门槛余量。

WM_NULL 不是控件时延；浏览器两次 rAF 只作调度诊断。原生冷开/暖开仍只有少量整场样本，不满足各 20 样本分布；不能把数十毫秒的桥接/窗口位置记录当成输入到 GPU 可见帧验收。

## 清单、未验证与交接

本轮另存 [172 控件](step2-round2-acceptance.csv)、[1376 控件×R01–R08缺口](step2-round2-profile-gaps.csv)、[本轮场景](step2-round2-scenes.csv)，与 [旧 80 场景](step4-scenes.csv) 并列。每行保留历史状态、当前实例/证据和剩余原因；**0 个控件被标为全部场景整项通过**。共享 Switch/Modal 测试不替代每个业务实例。

仍未验证：16GB 实机、100/125/200% OS DPI 和全多屏、原生每控件输入到可见帧、冷暖开各 20 样本、50 生命周期＋60 秒回稳、更新打开/隐藏/下载阶段资源、顶部真实更新入口、所有动态账号/插件/渠道、真实外部登录与权限操作、多主窗口协调退出、可信签名真实包正路径、UAC/覆盖/迁移/回滚。未擅自安装生产更新来补这些缺口。

源目录保护见 [268 文件/473 状态核验](evidence/step2-round2/source-safety.json)；本轮只在任务工作树修改。两个 `C:\JND-Diag` 短路径对照包已送入 Windows 回收站（可恢复），最终无短路径 staging 条目或诊断进程。没有删除用户文件、购买授权、签名、推送、发布、上传或安装生产更新。调试器是本地工具，未改系统安全策略、注册系统级抓取或关闭防护；无法承诺安全软件对调试工具绝不提示。诊断包不是用户发行产物，不提供发行 deliverable。

复现入口：`Build-Step2Diagnostic.ps1` 构建 Debug；`Run-NativeInteractions.ps1` 原长路径直启/启动器；`Build-Step3Diagnostic.ps1` 默认标准 Release、`-WindowFixture` 仅更新夹具；`Run-UpdateWindowNative.ps1 -SettingsEntry`；`Run-Step2Round2Performance.ps1` 固定八场；`collect-step2-round2.cjs` 收集脱敏证据和清单；`verify-step2-round2.cjs` 校验证据。使用新输出名称，禁止覆盖旧轮次。原生调试探针只对隔离包使用；转储和 PEB 环境不可提交。
