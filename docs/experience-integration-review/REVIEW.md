# 锦囊妙计整体改造｜集成复测与独立评审

日期：2026-12-10；第 4 轮独立评审。评审候选 HEAD 为 `bab0ea10f9eda2792472a8472b179227051380f3`，本轮 N 返工提交 `9a1960f`、`bab0ea1` 均已纳入。以下为当前结论；第 3 轮及更早章节保留为历史证据。

## 第 4 轮结论

**不通过整体验收；当前退回“渠道协议与定向加速”分支补修 Steam 专用 WebView 的并发恢复。** 本轮已把 loopback CONNECT 接入隔离 Steam 授权 WebView，加入可选本机 SOCKS5 转发和严格范围的公开 GitHub Release 备用下载；静态评审发现 Steam 环境并发恢复会重复创建替代环境，必须先解决并加入确定性回归。没有可用且获批的 Watt/Steam relay，无法验收真实 Steam 登录、注册和登录后使用，也不能宣称 Steam 定向加速交付。此后仍须 A 完成匹配 Release 资源、启动/恢复及 `.tmp` 退出清理验收。

### 第 4 轮十二项需求—改动—证据—缺口矩阵

| # | 范围 / 责任分支 | 第 4 轮结论与证据 | 缺口与后续归属 |
|---|---|---|---|
| 1 | Splash 预热与就绪（A/U） | 已合并模块 DAG、失败/重试 UI 与复用实现；未作生产冷启动/故障恢复认证。 | 真实冷/热启动、失败恢复和重复窗口待验。A。 |
| 2 | 渠道/扫码/网页授权过渡（U/N） | N 状态 bridge/CONNECT 离线测试和 U 同 HWND 过渡可复用；Kettu 隔离设置夹具打开正常。 | 真实渠道会话、物理输入到帧及完整 Steam 网页回程待验。U/N。 |
| 3 | 标题栏/设置下拉、定位/动画/DPI（U） | U 上轮完成中心旋转 loading、Escape/焦点回归和 14 个 DLL 渠道图标；本轮 390×844 设置夹具无横向溢出、加速选项默认关闭。 | 100/125/150/200% 与混合 DPI、屏幕边界和物理键盘尚未实测。 |
| 4 | 卡槽统一计数（A/U） | RuntimeSlotSnapshot/序列门禁已集成。 | 双窗口/关闭恢复/失败后的生产计数待验。A/U。 |
| 5 | 所有操作事件记录（A/U/N） | 有界脱敏事件和 N 的网络操作配对实现纳入；当前 x64 Release C# 861 通过、0 失败。 | 生产全部来源及慢盘/拒写压力、端到端业务结果仍待验。A/U/N。 |
| 6 | 协议、定向加速与更新完整性（N） | 新生产 Steam CONNECT handler/loopback challenge、精确 9 主机和 443 白名单；GitHub 仅官方 API 元数据、可选 GH-Proxy 公共 Release 备用、官方 SHA-256/长度校验。N 交付 861/0/2，实测公开包 GET 41,489,800 bytes 与官方 SHA-256 一致。**部分通过，未验真实加速。** | **返 N：** Steam 专用 environment 并发恢复任务未合并；无获批/可用 relay，21 入口 L/U/R/F/O/E 均待真实账号和业务验收；真实失败回退/网络恢复、可信签名包两个跳过项待补。 |
| 7 | 设置功能与窗口（U/N） | 原生设置卡提供端口、明确范围/隐私提示、两项默认关闭的选择；隔离 Kettu 夹具显示提示完整且无横向溢出，console 无错误。 | 未操作/签署节点；原生多 DPI、真实保存拒写恢复及用户设备验证待验。 |
| 8 | 10 分钟按钮响应及资源趋势（A/U） | 全新 Debug 候选自然等待 600 秒；菜单 before/after idle 各 20 次 bridge→HWND P50/P95/max 为 35.81/50.50/522.23 ms → 35.05/45.64/63.50 ms，40 次复用同一 Surface/HWND。 | 不是 OS 输入到呈现帧；同进程树 Private 63.97→446.93 MiB、working set 99.11→719.86 MiB、handles 522→5060、threads 23→318；无匹配 B1/C Release 对照，不能判定内存门槛或无泄漏。A。 |
| 9 | HeroUI Splash 与可恢复错误（A/U） | 既有 U 浏览器失败夹具和真实 WinUI loading 帧证据保留。 | 本轮未重做冷启动资源故障注入。A/U。 |
| 10 | 窗口初开/重开/恢复（A/U） | 前轮隔离 native lifecycle smoke 保留；本轮 Release 与 Debug Shell 均能编译。 | 本轮未完成真实设置/终端反复开关及生产异常重试。A/U。 |
| 11 | 内存与隐藏 `.tmp`（A） | 两项本地 Payload 字节数、SHA-256 均与锁匹配；不据此推断 `.tmp` 清理通过。 | 16GB/多实例/正常退出删除/异常孤儿回收/容量权限条件待验。A。 |
| 12 | 模块中枢/生命周期/统一事件接口（A/U/N） | 共用 transport、日志 DTO 与启动模块代码纳入；未发现新增产品 NuGet/npm 依赖，也未复制 SteamTools/GPL 代码。 | 扩展模块及恢复矩阵仍待验；Steam environment 恢复 single-flight 缺陷由 N 修复、A 审阅。 |

### 第 4 轮新增缺陷归属

- **N-1（阻断，Steam environment 生命周期）：** `src-csharp/Jinnangdai.Shell/Helpers/WebViewEnvironmentManager.cs` 的 `RecoverSteamAuthenticationAsync` 在多个 `BrowserProcessExited/ProcessFailed` 回调并发时，每次都覆盖 `_steamAuthenticationEnvironment` 并启动新的 `RecoverSteamAuthenticationCoreAsync`。当前只合并冷启动 `GetSteamAuthenticationEnvironmentAsync`，没有恢复中的 single-flight 检查，多个恢复参与者可并发释放同一组 controller 并对相同 WebView 用户数据目录重复建 environment。请由负责 Steam 接入的 N 加入恢复 task/source 锁定并覆盖并发失败/重复重试；A 是该共享环境生命周期的原责任人，集成时须让 A 审阅契约，不应再次并行编辑共享文件。
- **N-2（验收阻断，真实链路未具备）：** 当前只支持显式配置的本机无认证 SOCKS5 loopback 适配器；本机没有 Watt listener/获批运营 relay。GH-Proxy 一次公开下载比对只证明单次连通与内容摘要一致，不证明真实产品更新回退/恢复、签名信任或速度提升。不得把两者写成已验收 Steam/GitHub 定向加速。
- **A 后续未结项（不是本轮先行回退）：** 依第 3 轮顺序，N 修复/重交后再评估：匹配 B1/C Release 的进程资源趋势、冷/热启动与恢复、受限 `.tmp` 正常关闭清理/异常孤儿回收。物理键盘、多 DPI、真实 21 入口以及账号/relay 条件继续明确待验。

### 第 4 轮构建与证据

- x64 Shell Release 与 Launcher Release：VS MSBuild 通过，各 0 warning、0 error；单独 Shell Debug 构建通过。Vite/TypeScript 生产构建通过。全量 x64 Release C# 用例 863 总数、861 通过、0 失败、2 个可信签名下载测试因无非生产签名材料跳过。
- 419 个纳入封印的源码/构建输入已记录；A、U、初始 N 交付提交均在 HEAD 祖先链，Payload 锁定文件字节数和 SHA-256 一致。主工作区基线内 60/60 文件没有差异；额外 `version.props` 本地改动不在该 60 项基线，已保留未触碰。
- Kettu 浏览器实际打开本轮 settings fixture；390×844 `scrollWidth=390`、无横向溢出，加速两个开关均默认关闭，控制台没有 error。该页面是本地隔离夹具，不是原生 SettingsWindow、真实网络或用户签署证明。桌面进程树中发现正在运行的产品窗口，评审未操作该用户会话；故没有宣称本轮物理键盘/真实用户设备通过。
- 600 秒原生 smoke 于 `08:43:00–08:53:02 +08:00` 自然等待，未加速 timer、强制 GC 或 Trim；同一 Surface/HWND 被保留、挂起且重复调用复用。before/after 20 次菜单命令 P50 35.81→35.05 ms，P95 50.50→45.64 ms，max 522.23→63.50 ms；静置后全局 mute DOM-ready 3.2907 ms。该路径是测试 DOM 命令到原生窗口可见/DOM-ready，不是 OS 输入到呈现帧。
- 同一 Debug 进程树从 0.006 秒至 602.218 秒由 1 个进程增加到 9 个；Private 63.97→446.93 MiB、working set 99.11→719.86 MiB、handles 522→5060、threads 23→318。末次采样和过程趋势保留在被忽略的 `artifacts/integrated-review-r4-longidle/resource-samples.json`。前轮 Debug 10.4→604.6 秒约 451.1→774.3 MiB；测试场景/进程包含方式有差异，不应解读为对照实验或认定本轮已降低内存。尚缺冻结的 B1/C Release、多轮噪声带及 16GB 设备。
- 评审人没有修改产品实现。未添加依赖、调用系统网络/证书/权限配置、发布、上传或覆盖正式产物。

本轮证据封印：`evidence/identity.json`；C# 原始 TRX 和 MSBuild 日志位于忽略目录 `artifacts/integration-review-r4/`；N 的协议、公开下载及许可/范围细节见 `docs/channel-network/ROUND4-RESULTS.md`、`CONNECT-REWORK.md`、`PUBLIC-ACCELERATION.md`。

---

日期：2026-12-10；第 3 轮独立评审。评审工作树：`kettu/edesktopjinnangmiaojijinnangmiaoj`；本轮产品候选 HEAD `bc0b1212ee6bf231e589a63fec87bf86600d76b3`。三个实现分支的交付都在候选提交链中。本轮只更新评审材料，未修改产品实现。第 3 轮现状见下文；后续第 2 轮章节保留为历史证据。

## 第 3 轮结论

**不通过整体验收；本次路由至“渠道协议与定向加速”分支补交真实加速与回退验证。** U 已完成第 2 轮退回的两项视觉要求及 Escape 稳定性回归；本轮没有新的 U 代码缺陷。N 仍未接通生产 Steam 登录 WebView CONNECT relay，且无获批 relay 可做真实 Steam/GitHub 加速与下载回退验收。N 处理后，A 仍须补齐匹配 Release 资源趋势、启动/恢复和 `.tmp` 退出清理验收，不能跳过。

### 第 3 轮十二项需求—改动—证据—缺口矩阵

| # | 范围 / 责任分支 | 第 3 轮结论与证据 | 缺口与后续归属 |
|---|---|---|---|
| 1 | Splash 预热与就绪（A/U） | 模块 DAG、真实阶段 UI、就绪/失败/超时界面及首开/复用 smoke 已集成；本轮浏览器打开真实注册表投影的失败状态。部分通过。 | 冷/热启动、真实资源故障重试、生产恢复待验。A。 |
| 2 | 渠道/扫码/网页授权过渡（U/N） | 既有同 HWND 前进/返回与取消 smoke 通过；扫码加载 UI 本轮复看。部分通过。 | 真实渠道授权与物理输入到呈现帧待验。U/N 与兼容桌面环境。 |
| 3 | 标题栏/设置下拉、定位/动画/DPI（U） | 390/1120 宽度 × 动画开关共 20/20 次 Escape 在 500ms 内关闭并回焦点；14 个渠道/provider 图标通过 DLL 白名单资源路线。Kettu 390×844 菜单夹具已查看。视觉返工通过。 | 100/125/150/200% 与混合 DPI、负坐标/任务栏边缘、物理键盘仍待桌面验收。 |
| 4 | 卡槽统一计数（A/U） | 共用 `RuntimeSlotSnapshot` 与 sequence 契约已集成，前序测试通过。部分通过。 | 双窗口、拆窗、失败、关闭/恢复的真实连续计数待验。A/U。 |
| 5 | 全操作事件记录（A/U/N） | 既有 `operationId` 配对返工复测覆盖 12 组设置/插件/凭据/小抄/锦囊袋成功、失败和取消；当前 C# 817 项中 815 通过。部分通过。 | 完整生产事件源、脱敏、有界/慢盘压力与远端业务结果仍待逐项验收。A/U/N。 |
| 6 | 渠道协议及 Steam/GitHub 加速（N） | 会话 scope/generation、取消/错误恢复、TLS 目标约束、直连回退及摘要校验代码已审查；没有批准 relay，生产 WebView CONNECT 未接。**未交付真实定向加速。** | Steam 登录/注册和 GitHub 更新的真实加速、完整性、失败回退、网络恢复及 21 入口真实使用待验。N。 |
| 7 | 设置功能与窗口布局（U） | SettingsOnly 与操作配对记录已交付；浏览器设置/下拉夹具可复看。部分通过。 | 真实权限弹窗、后端、媒体/文件故障恢复和物理操作待验。U/验收环境。 |
| 8 | 10 分钟交互及资源趋势（A/U） | 前序候选自然运行 600 秒，复用同一 Surface/HWND；仅为 Debug 隔离数据。 | 约 10.4→604.6 秒进程树 Private 451.1→774.3 MiB、working set 735.3→854.7 MiB、句柄 5001→6339、线程 329→387；缺批准的匹配 B1/C Release 基线，A 须复测并解释。 |
| 9 | HeroUI Splash 状态、重试（A/U） | Kettu 浏览器失败夹具显示真实模块状态、错误、兼容模式重试与退出；U 交付的实际 WebView 帧证据覆盖 loading 位置。部分通过。 | 生产进程冷启动无空白、注入真实资源失败后的重试/恢复待验。A/U。 |
| 10 | 设置/主窗口/终端重开恢复（A/U） | 同 surface 复用、设置/终端准备、更新窗复开与挂起恢复 smoke 通过。部分通过。 | 生产候选实际关开、进程重启和异常恢复多轮待验。A/U。 |
| 11 | 内存与受限 `.tmp` 生命周期（A） | lease、安装/用户隔离、ACL/容量、孤儿回收代码已审查；Payload 摘要一致。运行验收未通过/未完成。 | 16GB 与多实例、磁盘满/拒写、正常退出删除自身缓存、异常退出回收及匹配 Release 资源门槛待验。A。 |
| 12 | 模块中枢与生命周期/事件接口（A/U/N） | DAG、generation、进度/取消/超时/重试和统一事件契约已集成；U 改动复用现有接口。代码集成通过，运行面部分通过。 | 跨窗口失败恢复、扩展模块与高频事件压力须结合 A/U/N 后续实机验收。 |

### 本轮复核记录

- 候选 HEAD 为 `bc0b1212ee6bf231e589a63fec87bf86600d76b3`；U 交付的 `evidence/round3/identity.json` 所列 413 个文件字节数和 SHA-256 均与当前工作树相符。当前工作区在本轮改文件前干净。
- `npm --prefix src-ui run build` 成功；启动契约 Node 测试 14/14 通过；x64 Release C# 回归 817 项：815 通过、0 失败、2 个可信签名下载测试因缺非生产签名材料跳过。
- 当前宿主 `dotnet build ...Jinnangdai.Shell.csproj -c Release -p:Platform=x64 --no-restore` 因缺少 Windows App SDK `Microsoft.Build.Packaging.Pri.Tasks.dll` 在 MSB4062 失败；本机没有 Visual Studio MSBuild。U 的同源封印记录了 VS MSBuild 18.10.1 的 x64 Debug/Release 成功日志（0 警告/错误），但本轮宿主无法重跑 Shell build，没有绕过 PRI 任务。
- 两项 WinUI Payload 与根目录 `csharp-components.lock.json` 逐字节匹配：runtime 9,897,872 bytes / `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`；daxiaochao 351,650 bytes / `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`。锁未修改。
- Kettu 浏览器实际打开了隔离 Vite 页面：扫码加载动画 6 帧样本旋转角变化约 5.16 rad，矩阵平移为 0，图标中心相对固定槽中心最大偏差 0.000014 CSS px；动画关闭后无活动动画、中心偏差 0.000024 px。渠道菜单 14 个 `/site-icons/{key}` 图像请求均为 200，14/14 解码；Splash 失败页可见模块状态、错误/重试/退出。浏览器夹具控制台没有 error；另有一条既存 HeroUI `PressResponder` 开发 warning，尚未定位，不影响本轮这两项视觉验收。
- U 的实际 WinUI/WebView2 帧报告覆盖主加载、扫码、网页登录、小页面 × motion 开/关 8 格，每格超过 1.1 秒，SVG 中心与固定槽位偏差不超过 0.5 CSS px；Escape 4 格各 5 次，共 20/20 在固定 500ms 内关闭并回焦点。两项均未使用物理键盘。
- 本机应用清单没有锦囊妙计候选窗口；Kettu 目标列表只有本地 QWQ，没有可用的远程兼容宿主。没有物理键盘、多 DPI/混合屏、16GB 基线机、真实账号、获批 relay 或可信非生产签名安装包。本轮不能把浏览器/隔离 smoke 等同桌面和完整渠道验收。

### 缺陷归属与顺序

1. **本轮 U 已通过新增视觉返工**：统一 loading 指示器中心旋转、DLL 图标映射/回退及 Escape/焦点矩阵有代码与实测证据。本轮不退回 U。
2. **当前路由 N（渠道协议与定向加速）**：接通获批 relay 的生产 WebView CONNECT 路由，逐项验证 Steam/GitHub 直连/加速、下载摘要、失败回退及网络恢复；缺 relay 授权时保持未交付，禁止系统代理/DNS/证书/hosts/权限绕行。
3. **N 完成后路由 A（启动中枢与运行优化）**：按批准的 B1/C Release 基线验证资源趋势、冷/热启动、恢复重试及 `.tmp` 正常/异常退出回收；真实设备/账号缺失须保持待验。

本轮没有发布、上传或覆盖正式安装输出。

## 第 2 轮结论

**不通过整体验收；本次退回“HeroUI交互与设置完善”分支处理新增视觉要求，并确定性复核下拉关闭动画。** 上轮退回的组件操作结果配对已由 U 补齐并通过定向回归。N 的真实定向加速仍未交付，A 的运行资源趋势和启动/缓存验收证据仍未满足批准基线；这些后续阻断不因本轮 U 返工而豁免。三个分支的有效实现与测试可复用，返工仅处理归属项。

本次独立集成复核已确认的关键证据：

- 三个分支提交均是当前 HEAD 的祖先：A `5ed287ba378325e1d190f68ce0b3a9b531e16788`、U `d5692f00227b0a6cce388700188435ffc71183cf`、N `5943c123c92d1f48d932a44e158bff68feb8402b`。集成合并提交为 `4dbec90`、`9d27e2f`、`db5017f`。
- x64 Release Shell 构建成功，0 警告、0 错误；第 2 轮 x64 C# 回归 813 通过、0 失败，2 个可信签名包测试因缺非生产签名材料而跳过。前端构建通过，启动测试 14/14 通过；登录桥 Node 离线协议 fixture 113/113 通过。
- 集成候选进行新的 600 秒自然运行。休眠前/后各 20 个生产 React→bridge→原生窗口调用均复用同一 Surface/HWND；DOM-ready 延迟 P50 为 35.75→33.14 ms，P95 为 51.01→47.92 ms。前段最大值 512.78 ms 是首次菜单调用；休眠后最大值 55.60 ms。该指标不是物理输入到呈现帧延迟。Debug 进程树约 10.4 秒至 604.6 秒由 8 增至 10 个进程，Private 451.1→774.3 MiB、working set 735.3→854.7 MiB、句柄 5001→6339、线程 329→387。没有批准的 B1/C Release 对照，不能据此判定泄漏或内存门槛；增长需要 A 在匹配基线上解释。
- 当前集成源码封印核对了 389 个源码/构建输入。WinUI Payload 两文件逐字节及 SHA-256 均与当前 `csharp-components.lock.json` 相符。主工作区 HEAD 仍为 `6f927facf7603af165c51d26de497673ded24012`，核对基线的 60/60 文件无差异。
- Kettu 浏览器在 390×844 设置夹具中确认无横向溢出。当前动画开启的 Select 测试中，按一次 Escape 后弹层关闭；但前一轮 UI 重测曾记录动画开启时等待 500 ms 仍未关闭，结果存在不一致，要求 U 用稳定的动画开/关矩阵重测并固定超时与回焦点断言。Splash 夹具展示真实模块进度与状态。扫码夹具可见 HeroUI Spinner；DOM 采样两时点的 `transform` 平移分量均为 0、动画为旋转，当前夹具未重现用户报告的位移。标签栏实际界面显示渠道文字与箭头；`MainWindow.HeroUI.cs` 为渠道项只传 label/id，`Overlay.tsx` 将 entry/QR/web 项回退到通用图标，`Jinnangdai.Assets.dll` 目前只公开 LoadingLogo 资源，未向菜单提供各渠道 Logo。上述是隔离夹具和源码复核，不是实际桌面渠道弹层的截图验收。
- 未进行真实账号、21 个入口的真实登录后使用、物理键盘、多 DPI/混合屏、获批 relay、真实签名安装包、16GB 设备、正式 B1/C Release 前后资源对照、缓存正常关闭删除和异常退出回收验收。均明确为待验。
- 本机桌面应用清单中没有锦囊妙计候选窗口，因此本轮无法执行物理键盘或实际桌面控件验收；浏览器夹具与 HWND 隔离 smoke 只作补充证据。
- 依赖/许可复核：合并范围内未发现新增产品 NuGet/npm 包、包锁或 SteamTools/YARP/WinDivert 源码引用；`Jinnangdai.Tests.csproj` 的差异仅将现有宿主文件纳入测试资源/编译。渠道交接锁定的 SteamTools 提交根许可证为 GPL-3.0，且没有复制其代码或二进制。由于未引入其依赖，未见新增许可分发阻断；上游完整递归 SBOM 与各传递依赖许可证仍按 N 交接记录保持未核实。

## 第 2 轮十二项需求—改动—证据—缺口矩阵

| # | 改动/责任分支 | 当前证据与评审状态 | 缺口及后续归属 |
|---|---|---|---|
| 1 | Splash 启动预热与就绪状态（A/U） | StartupCoordinator 模块注册/依赖与进度接线、EarlyBoot/Splash 故障展示及首开/复用 smoke 有交付；本轮 x64 Release 成功。**部分通过**。 | 冷/热启动真实生产窗口、窗口恢复和真实资源失败重试未完成；纳入 A 的后续集成验收。 |
| 2 | 渠道/扫码/网页授权过渡（U） | r6 同 HWND 前进返回、取消旧菜单和动画用例通过；假网络浏览器夹具能投影授权失败/取消。**部分通过**。 | 无真实渠道账号及物理输入到呈现帧证据；后续 U/N 负责其功能，最终桌面条件由验收环境补齐。 |
| 3 | 标题栏/设置下拉定位、尺寸、动画与 DPI（U） | 窄屏无横向溢出；当前 Kettu 390×844 动画开启时 Escape 可关闭。**部分通过**。 | 与上一轮“500ms 后仍打开”观测不一致，U 增加动画开/关的稳定 Escape/回焦点回归；100/125/150/200% 和混合 DPI、负坐标/任务栏、物理键盘待验。 |
| 4 | 全局/设置卡槽统一计数（U/A） | 共用 RuntimeSlotSnapshot 与 sequence 门禁已集成，编译及离线契约测试通过。**部分通过**。 | 双窗口、拆窗、关闭/恢复、加载失败后的真实连续计数及残留“标签数”文案仍待逐场景验收。 |
| 5 | 全操作实时日志及成功/失败结果（A/U/N） | U 已补 `operationId` 开始/完成/失败/取消配对；实际 WinUI/WebView2 覆盖设置、插件、凭据、锦囊袋与小抄共 12 组操作，813 项 C# 回归通过。**本轮缺陷已修复，整体部分通过**。 | 组件 success 的范围限于回调及其返回 Promise 完成，不代表第三方远端业务成功；A/N/U 所有来源的完整业务清单、脱敏/有界/慢盘压力及真实业务结果仍待逐项验收。未要求 U 重做共享 sink。 |
| 6 | 渠道协议、Steam/GitHub 定向加速（N） | 会话 scope/generation/取消与恢复离线测试通过；TLS 目标边界、失败回退、下载 SHA-256/长度校验实现存在。**未交付真实加速**。 | 没有用户批准的 relay/运营方/授权带宽，生产 Steam 登录 WebView CONNECT 路由未接。Steam 登录/注册和 GitHub 更新加速不可标完成。21 个入口 L/U/R/F/O/E 全待真实验；两项可信签名包用例跳过。责任归 N，且 relay 真实验依赖先前方案授权与可用测试环境。 |
| 7 | 设置功能异常与尺寸（U） | 设置夹具和 WinUI 定向 SettingsOnly 逐项结果已交接；窄屏无横向溢出，窗口可按 owner/DPI 约束。**部分通过**。 | 真实权限系统弹窗、插件/更新后端、文件/媒体异常恢复和物理操作矩阵未齐；与事件语义相关的功能日志由 U 修复。 |
| 8 | 10 分钟按钮/菜单延迟与资源趋势（A/U） | 新一轮自然运行 600 秒；菜单 Surface/HWND 复用。休眠后 bridge→DOM-ready P50/P95 为 33.14/47.92 ms。**仅有隔离 Debug 信号**。 | 休眠前首次菜单调用为 512.78 ms；这不是物理输入延迟。约 10.4→604.6 秒进程树 Private 451.1→774.3 MiB、working set 735.3→854.7 MiB、句柄 5001→6339、线程 329→387；需 A 按批准的 B1/C Release 方法重测、解释并比较，不能声称无泄漏或通过内存门槛。 |
| 9 | HeroUI Splash 初始化 UI 与真实重试（U/A） | Splash 故障夹具有错误/重试/退出，EarlyBoot 与注册模块状态代码已集成。**部分通过**。 | 生产启动进程上的资源/WebView 故障注入、真实重试及冷启动无空白状态仍待 A/U 集成验证。 |
| 10 | 设置/主窗口/终端的首次及重复打开（A/U） | 同一设置/终端 surface 复用和重复开窗 smoke 有交付，600 秒场景窗口复用通过。**部分通过**。 | 实际关闭/再开、进程恢复、异常失败重试的真实多轮生产候选验收未完成；归 A/U。 |
| 11 | 内存、受限 `.tmp` 缓存归属及清理（A） | 已审查会话 lease、路径归属/ACL、容量和孤儿清理实现；Payload 未变。**实现代码可复用，运行验收未通过/未完成**。 | 当前 600 秒数据没有匹配 Release 基线；16GB 门槛、多实例、拒写/磁盘满、正常退出删除自身目录、异常退出受控回收无完整运行证据。责任归 A。 |
| 12 | 可扩展模块中枢、生命周期与事件接口（A/U/N） | 依赖 DAG、generation、进度/取消/超时/重试接口已合并；UI 和渠道适配契约已接入；构建、C# 测试通过。**代码集成通过，运行面覆盖部分通过**。 | 共享接口静态评审未见合并阻断；扩展模块生命周期/跨窗口异常恢复和高频事件压力仍需结合 A/U/N 的剩余验收完成。 |

## 第 2 轮人工视觉复核增量（U）

用户在人工视觉复核中新增两项明确要求，均由 U 处理：

| 要求 | 独立复核 | U 交付条件 |
|---|---|---|
| 所有页面加载指示器应绕自身中心自动旋转，不应一边旋转一边产生位置漂移 | Kettu QR 加载夹具当前 HeroUI Spinner 为 `spin`，两个采样时点 transform 平移分量为 0；Splash 使用进度条和模块状态，未显示位移型 loading icon。用户指出的生产画面问题在夹具里未复现，因此不能当作已修复或否定。 | 盘点 Splash、主/设置/终端、扫码/网页登录、更新等所有加载态；统一中心旋转且固定布局位置，检查动画过程中元素中心坐标稳定。补覆盖 motion on/off 和各实际页面的可复核视觉/自动回归；不得将进度条、淡入误作旋转 Spinner。 |
| 标签栏渠道下拉项显示相应品牌 Logo，静态资源由 DLL 加载 | 当前标签 trigger 只显示“官服”等文字与箭头；native menu DTO 没有品牌资源字段，Web fallback 对 `entry:`/`qr:`/`web:` 显示 Globe/QR 通用图标；Assets DLL 只公开 LoadingLogo。 | 为所有已注册渠道/授权 provider 加入准确映射；静态 Logo 打入 `Jinnangdai.Assets.dll` 并由资源 API/白名单 DTO 读取，不依赖远端图或复制静态文件到 `.tmp`。验证菜单、退回页、缺失资源 fallback、主题/缩放下清晰度，并记录资产来源/许可。 |

## 第 2 轮缺陷归属与返工顺序

1. **当前路由：U（HeroUI交互与设置完善）**。处理两项新增人工视觉要求：盘点并修复各页面 loading 动画的位置漂移；在渠道下拉为每种渠道/provider 展示品牌 Logo，并通过 DLL 静态资源加载。另用稳定的动画开启/关闭用例确定性复核需求 3 的 Escape/焦点关闭结果。需求 5 的操作结果配对已通过本轮复核，不需重复返工；复用原有布局、Splash 和事件交付。
2. **之后必须路由：N（渠道协议与定向加速）**。补齐获批 relay 后的生产 WebView CONNECT 路由、Steam/GitHub 真实加速/直连回退/完整性验证；未获授权 relay 前，将加速保持为未交付并待授权，不可改系统代理、证书、hosts/DNS 或权限来绕开。
3. **之后必须路由：A（启动中枢与运行优化）**。补齐获批 B1/C Release 性能与进程资源对照、真实冷/热启动和缓存退出/异常回收证据；按设备/账号条件缺失项如实标待验，不降低内存阈值。

此三项处理和必需真实环境验收全部满足后，才重新评审并提交最终用户验收；本次没有发布、上传或覆盖正式安装输出。

## 第 2 轮可复核记录

- 构建与测试日志：`integration-release-build.log`、`artifacts/integration-review-r2/tests-debug/review-r2-debug.trx`、`docs/experience-ui-settings/evidence/rework/identity.json`、`artifacts/ui-events-review-r2/report/operation-events.json`、`docs/channel-network/STEP-HANDOFF.md`。
- 第 2 轮 600 秒资源/桥接采样：`artifacts/integrated-review-r2-longidle/report/long-idle-result.json`、`long-idle-samples.json`、`resource-samples.json`、`result.txt`；启动命令为 `scripts/Run-IntegrationLongIdle.ps1`，启动摘要为 `artifacts/integrated-review-r2-longidle/launch-result.json`。
- 整合源码/锁/基线封印：`docs/experience-integration-review/evidence/identity.json`；使用 `scripts/Collect-IntegrationReviewEvidence.ps1` 重采。脚本只读源码和锁、可选执行隔离 x64 Release 构建，并在构建前后复核源码/Payload 与主工作区基线。

## 第 5 轮复评（2026-12-10）

评审候选 HEAD `f14548e`。N 分支已加入 single-flight 环境恢复和 UI controller retirement 重试。独立复跑 x64 Release C# 全套为 879 项：877 通过、0 失败、2 跳过；跳过的是缺少非生产可信签名材料的真实更新包测试。Visual Studio MSBuild x64 Shell Release `Rebuild` 成功。直接 `dotnet build` 使用 .NET SDK 路径时因找不到 Windows App SDK `Microsoft.Build.Packaging.Pri.Tasks.dll` 失败；兼容 VS MSBuild 构建通过。两份本地 WinUI Payload 的长度及 SHA-256 均与当前锁文件匹配。

**结论：不提交最终验收；本轮退回 N「渠道协议与定向加速」补真实链路验收。** N-1 并发恢复实现已通过代码审阅和确定性状态机回归，A 也只读复核了环境发布和窗口关闭/重启 owner 顺序。但没有获批的 Steam relay、运行中的 Watt listener、真实渠道账号或非生产签名包，故 Steam 登录/注册定向加速及 21 个入口真实使用仍未验。单次 GitHub 公开包摘要相符和离线 fixture 不能替代产品更新、直连回退、网络恢复及签名验证。

### 第 5 轮十二项需求—改动—证据—缺口矩阵

| # | 责任 | 本轮证据与结论 | 未完成项 / 后续归属 |
|---|---|---|---|
| 1 Splash 预热/模块就绪 | A/U | 模块 DAG、真实状态 Splash 与失败/重试夹具沿用前轮交付。 | 生产冷/热启动、资源故障重试和首次/重复窗口待实机；A。 |
| 2 渠道/扫码/网页登录过渡 | U/N | 授权 requestScope/requestId/generation 离线协议和同 HWND 过渡代码可复用；环境恢复重试新增回归。 | 真实授权往返和物理输入到屏幕帧待验；U/N。 |
| 3 下拉定位/动画/DPI | U | 中心原位旋转及 DLL 渠道 Logo 前轮已核；设置夹具视觉证据可复用。 | 原生窗口边界、多 DPI/混屏和物理键盘待验；U。 |
| 4 卡槽统一计数 | A/U | RuntimeSlotSnapshot 与旧值序列门禁已集成。 | 双窗口、失败、关闭和恢复生产结果待验；A/U。 |
| 5 全操作事件 | A/U/N | 有界脱敏事件实现及本轮 C# 回归通过。 | 生产全部来源、慢盘/拒写/高频压力和真实业务结果待验；A/U/N。 |
| 6 协议/登录/定向加速 | N | N-1 single-flight 修复；状态机覆盖并发同源、cleanup/create 失败重试、迟到事件及发布前退出。 | **本轮退 N 补验：** 无获批 Steam relay/Watt listener/真实账号；21 入口 L/U/R/F/O/E、Steam 注册及登录后使用、GitHub 产品下载回退/网络恢复、可信签名端到端均未实测。 |
| 7 设置功能 | U/N | 加速开关默认关闭，范围/隐私提示与设置夹具证据沿用。 | 原生真实窗口、保存失败恢复和 DPI/键盘操作待验；U/N。 |
| 8 10 分钟性能/资源 | A/U | 前轮自然 600 秒 Debug 菜单 bridge→HWND P50/P95 为 35.81/50.50 → 35.05/45.64 ms。 | Private 63.97→446.93 MiB、handles 522→5060、threads 23→318；不是匹配 Release 或 OS 输入帧指标。A 补 B1/C Release 对照。 |
| 9 HeroUI Splash | A/U | 失败夹具显示实际错误/重试，原位旋转 loading 证据沿用。 | 生产冷启动无空白与资源错误恢复待验；A/U。 |
| 10 初始化/重复开窗 | A/U | 隔离生命周期 smoke 可复用；本轮补关窗/重启 owner 竞态单测。 | 真实设置/终端多次打开、恢复及异常重试待验；A/U。 |
| 11 内存与隐藏 `.tmp` | A | runtime 9,897,872 bytes / `082795a5…76d26f`，小抄 351,650 bytes / `1a38f858…ad6`，两项均匹配锁。 | 匹配 Release 趋势、正常退出清理/异常孤儿、多实例权限和 16GB 条件待验；A。 |
| 12 扩展中枢/生命周期/接口 | A/U/N | 新增环境恢复源与 flight 同步、UI retirement 重试及 close/restart owner 等待回归；A 复核共享环境竞态。 | 生产扩展/恢复矩阵仍待实机；A/U。 |

### 本轮归属与限制

- **N-1 已修复。** `RecoverableEnvironment<T>` 在锁内预留 source/flight，旧 controller 清理成功后才创建同 profile root 的替代环境；cleanup/create 失败可通过重试或重开恢复，迟到旧事件不能使新环境失效。完整回归 879/877/0/2。A 对发布竞态及 `6d2af95` 关窗/重启 owner 顺序只读复核通过；单测没有启动真实 WinUI Dispatcher。
- **N-2 未满足真实验收条件。** 本机无 Watt listener、无获批 Steam relay、无真实账号和可信非生产签名材料。Steam 精确主机/443 与可选 GH-Proxy 备用仍为默认关闭；公开包一次摘要一致只证明当次内容完整，不能证明真实加速或产品更新闭环。
- A/U 的必验项仍需按归属补充：匹配 B1/C Release 资源趋势、生产冷/热启动与 `.tmp` 实际清理、原生多 DPI/物理键盘、设置/终端反复开窗及卡槽和操作事件端到端场景。按流程先由 N 补交，再继续返回负责分支。当前没有修改产品实现。
- `dotnet build` PRI 任务失败及成功的兼容 VS MSBuild 重建均已分别记录；未通过关闭/跳过 PRI 任务绕开。Payload 锁校验及本轮复测摘要见 `evidence/round5-results.json`。没有改动主工作区、系统网络/证书/权限或正式输出。

## 第 6 轮复评（2026-12-10）

评审候选 HEAD `26d7a7c620528e31cb96afac9ca2d9242bf02fec`。自第 5 轮复评提交 `984b094` 后只有新增的 `docs/channel-network/ROUND6-AUTH-EVIDENCE.md`，没有产品源码、测试、依赖或构建配置变化。N 本轮提供了本机条件核验：无 Watt/Steam/锦囊妙计匹配进程及相关监听 socket，并确认真实授权、登录后使用、21 入口及签名下载条件缺失。该记录诚实说明无法构造真实成功证据。

独立复跑 Release x64 C# 全套：879 项中 877 通过、0 失败、2 跳过（缺少非生产签名材料）；兼容 Visual Studio MSBuild x64 Shell Release Rebuild 成功。WinUI Payload 9,897,872 / 351,650 bytes，SHA-256 与 `csharp-components.lock.json` 逐项匹配。自 r5 后没有代码变化，故复用 N-1 状态机代码审阅结论；不把条件核验文档、离线 fixture 或既有单次公开 GET 提升为真实验收。

**结论：仍不通过整体验收；退回 N「渠道协议与定向加速」补验真实渠道和加速闭环。** N-1 环境恢复并发缺陷保持已修复，N 本轮没有新增代码缺陷；但第 6 项要求的 Steam 定向授权、真实渠道登录/登录后使用及 GitHub 产品下载回退/网络恢复/签名闭环仍无真实证据。设备与账号未提供时按待验处理；在必需验证完成前不能提交最终验收。

### 第 6 轮十二项需求—改动—证据—缺口矩阵

| # | 责任 | 当前证据 | 未完成项 / 归属 |
|---|---|---|---|
| 1 Splash 预热/模块就绪 | A/U | 已集成模块 DAG、真实状态 Splash 与失败/重试夹具。 | 生产冷/热启动、资源故障重试及重复窗口待验；A。 |
| 2 渠道/扫码/网页登录过渡 | U/N | 授权 scope/generation 离线协议、同 HWND 过渡代码可复用。 | 真实授权往返和物理输入到帧待验；U/N。 |
| 3 下拉定位/动画/DPI | U | 中心原位旋转和 DLL 品牌 Logo 前轮核过；窄屏夹具正常。 | 原生窗口边界、多 DPI/混屏和物理键盘待验；U。 |
| 4 卡槽统一计数 | A/U | RuntimeSlotSnapshot 与序列门禁已集成。 | 双窗、关闭/恢复/失败后的生产计数待验；A/U。 |
| 5 全操作事件 | A/U/N | 有界脱敏事件实现和 879 项 C# 回归。 | 生产全来源、慢盘/拒写压力与真实业务结果待验；A/U/N。 |
| 6 协议/登录/定向加速 | N | r5 single-flight 修复通过代码与回归评审；r6 独立检查确认真实条件不可用且没有声称通过。 | **退 N 补验：** Steam 获批 relay/Watt listener、21 入口 L/U/R/F/O/E、真实注册/登录后使用，以及 GitHub 产品直连回退/网络恢复/可信签名闭环。 |
| 7 设置功能 | U/N | 加速默认关闭、范围/隐私提示 fixture 前轮核过。 | 原生设置实际保存/失败恢复、键盘与 DPI 待验；U/N。 |
| 8 10 分钟性能/资源 | A/U | 前轮 600 秒 Debug bridge→HWND 菜单 P50/P95 `35.81/50.50 → 35.05/45.64 ms`。 | Private `63.97→446.93 MiB`、handles `522→5060`、threads `23→318`；缺匹配 Release 对照且非 OS 输入帧。A。 |
| 9 HeroUI Splash | A/U | 失败夹具展示真实错误/重试，原位旋转 loading 已核。 | 生产冷启无空白和资源失败恢复待验；A/U。 |
| 10 初始化/重复开窗 | A/U | 隔离生命周期 smoke；close/restart owner 竞态有确定性单测。 | 生产设置/终端反复打开、恢复与异常重试待验；A/U。 |
| 11 内存与隐藏 `.tmp` | A | 两项 Payload 长度及 SHA-256 仍与锁匹配。 | B1/C Release 资源趋势、退出清理/异常孤儿、多实例/16GB 实机待验；A。 |
| 12 扩展中枢/生命周期/接口 | A/U/N | single-flight/source、UI retirement 重试与关闭 owner 顺序通过代码及离线回归复核。 | 真实 WinUI Dispatcher、扩展与恢复运行矩阵待验；A/U。 |

### 第 6 轮归属与复测限制

- 本轮唯一 N 新交付是条件核验文档，未改产品代码。独立进程检查结果为匹配进程数 0、这些进程持有的 listen socket 数 0；这是设备条件快照，不构成 relay/授权可用性测试。
- 渠道矩阵 C01–C21 的 126 个真实 L/U/R/F/O/E 格均仍为待验。Steam 登录/注册、扫码、登录后的 handoff 与功能使用，更新下载回退/断网恢复和真实签名均无真实证据。测试账号、节点和测试证书不存在；未索取或记录账号、密码、验证码。
- x64 Release C# 879/877/0/2；VS MSBuild Shell Release Rebuild 成功；Payload 两项摘要匹配锁。构建/回归证明本地源码可编译和状态机测试通过，不证明真实授权或网络闭环。
- 其余 A/U 生产验收仍按负责分支挂起：冷/热启动、设置/终端重复打开、卡槽及事件端到端、B1/C Release 资源趋势、`.tmp` 退出清理、原生 DPI/物理键盘。来源证据见 `docs/channel-network/ROUND6-AUTH-EVIDENCE.md` 与 `evidence/round6-results.json`。本轮没有修改产品实现或正式输出。

## 第 7 轮复评（2026-12-10）

候选 HEAD `67d5497bea05b84d2c2e076c17b108dc98af8b84`。自第 6 轮评审基线 `1c825c344e07010c79f74a222b923074ef769f59` 起，唯一区别为渠道分支的本机授权条件记录；没有产品代码、测试、依赖、Payload 或构建配置变化。旧记录文件标题与轮次不符，已在 `docs/channel-network/ROUND7-AUTH-AVAILABILITY.md` 更正并明确本轮快照。

2026-12-10 14:10:28 +08:00 的只读条件检查得到匹配 `watt|steam|jinnangdai` 进程 0 个、其监听 socket 0 个；没有获批 Steam relay、真实渠道账号/授权或可信非生产签名材料。此结果只表示当时本机缺少测试条件，不表示网络或服务的全局结论。账号、验证码和凭据均未索取或记录。

独立复跑 x64 Release C# 全套 879 项：877 通过、0 失败、2 跳过（缺少可信非生产签名材料）。兼容 Visual Studio MSBuild x64 Shell Release Rebuild 成功，未观察到警告或错误。WinUI Payload 逐字节锁核验通过：runtime `9,897,872` bytes / SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`；小抄 `351,650` bytes / SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`。没有绕过 PRI 任务或修改锁摘要。

**结论：不通过整体验收；退回 N「渠道协议与定向加速」补真实渠道与加速闭环。** 本轮没有 N 实现差异可审，先前 N-1 single-flight/关闭重开竞态修复及离线状态机回归结论可复用；但没有条件完成 21 个入口的 126 项真实结果、Steam 登录/注册及登录后使用、获批 relay 下的定向加速与回退，或 GitHub 产品下载回退/网络恢复/可信签名端到端验证。测试和构建成功不能替代这些验收。

### 第 7 轮十二项需求—改动—证据—缺口矩阵

| # | 需求 | 本轮可复用证据 | 未完成项 / 归属 |
|---|---|---|---|
| 1 | Splash 预热主窗/设置/终端及其他模块，区分预热与窗口就绪 | 模块 DAG、注册状态与失败/重试夹具及重复 WebView 恢复代码评审可复用 | 生产冷/热启动、模块失败恢复、首次与重复窗口的无空白实机验证；A |
| 2 | 渠道切换、扫码及官方网页登录进出过渡 | requestScope/generation 离线协议及同 HWND 过渡实现可复用 | 真实扫码/网页登录往返与物理输入到呈现帧；U/N |
| 3 | 标题栏/设置下拉定位、动画、自适应及 DPI | 窄屏浏览器夹具、Escape/焦点回归；居中自转和渠道品牌 Logo DLL 资源前轮已核 | 原生窗口边界、混合多 DPI 和物理键盘；U |
| 4 | 卡槽重算后统一计数来源及文案 | RuntimeSlotSnapshot 与旧值序列门禁实现已集成 | 双窗口、失败、关闭/恢复后的生产计数与 UI 文案；A/U |
| 5 | 小抄、锦囊袋、壳子操作成功/失败均实时进入统一脱敏有界日志 | 异步有界脱敏 sink/事件实现可复用；879 项 C# 回归通过 | 所有生产事件源结果配对、慢盘/拒写/高频压力与卡顿测量；A/U/N |
| 6 | 各渠道协议/登录后使用/会话生命周期及 Steam/GitHub 加速完整性/回退 | N-1 并发恢复代码评审及离线协议回归可复用；条件记录诚实标注无测试环境 | **阻断，退 N：** 21×6=126 真实结果、Steam 授权登录/注册/使用、获批 relay/TLS/回退、GitHub 产品下载与网络恢复及可信签名闭环均待验 |
| 7 | 设置异常盘点、复现、修复及逐项交付 | 浏览器设置夹具及范围/隐私提示检查可复用 | 原生设置实际保存/拒写恢复、键盘和 DPI 逐项结果；U/N |
| 8 | 10 分钟后菜单/按钮响应与资源趋势 | 前轮自然 600 秒 Debug bridge→HWND 菜单 P50/P95 `35.81/50.50 → 35.05/45.64 ms` | 前轮 Private `63.97→446.93 MiB`、handles `522→5060`、threads `23→318` 未证明无泄漏；仍缺匹配批准基线的 Release 长测与物理输入到帧数据；A/U |
| 9 | HeroUI Splash 内容完整、真实失败/重试且加载动画原位自转 | Splash 失败/重试夹具和中心旋转检查可复用 | 生产冷启无空白及真实资源错误恢复；A/U |
| 10 | 主窗/设置/终端首次及重复打开、关闭重开、恢复/异常重试 | 同实例预备、挂起恢复 smoke 与 close/restart owner 回归可复用 | 生产窗口反复打开与真实异常恢复；A/U |
| 11 | 安装目录隐藏 `.tmp` 的归属/容量/ACL/多实例/退出清理及内存取舍 | 受限 lease/ACL/孤儿回收实现代码复核；Payload 锁核验通过 | 匹配 Release 资源趋势、多实例、16GB、正常退出删除及异常回收实测；A |
| 12 | 可扩展中枢模块注册/依赖/生命周期/就绪/进度/失败恢复/统一事件 | DAG、generation、single-flight 和统一事件接口及离线回归可复用 | 真实 WinUI Dispatcher 下扩展、并发、取消、恢复、关停矩阵；A/U/N |

### 归属及证据边界

- 本轮阻断交付为 N 的真实环境验收条件缺失，不是新发现的产品代码回归。N 需补齐安全环境下逐入口结果、获批 relay 与产品更新失败/恢复/签名闭环；未获授权时保持加速关闭并标待验。
- A/U 的矩阵缺口也未通过：Release 资源趋势与运行时长、生产 Splash/多窗生命周期和 `.tmp` 回收、原生多 DPI/物理键盘及设置/计数/操作事件端到端均不能以 smoke、fixture 或 Debug bridge 数据替代。完成 N 后继续按 A/U 责任补验，再进行最终复评。
- 依赖/许可证研究和 SteamTools 来源边界沿用 `docs/channel-network/STEP-HANDOFF.md`：锁定上游提交根许可证 GPL-3.0；没有复制上游代码/二进制或引入其依赖。本轮依赖无变化；完整递归 SBOM/传递依赖分发义务仍未核实。未执行真实账号操作、未改主工作区、网络/证书/权限或正式安装输出。
- 本轮证据索引：`evidence/round7-results.json`、`docs/channel-network/ROUND7-AUTH-AVAILABILITY.md`。`git diff --check` 通过。

## 第 8 轮复评（2026-12-11）

候选源码为 `6e0adb9`（当前分支 `kettu/edesktopjinnangmiaojijinnangmiaoj`）。结论仍是不提交最终验收，本轮按流程退回 N「渠道协议与定向加速」补真实链路验证。N-2 对 QR 状态、设置迁移与 Watt SOCKS5 检查的实现通过代码审阅及离线回归，没有新发现可证实的代码回归；但真实渠道账号、经批准的 relay 和非生产可信签名包均不可用，所以不得把离线用例记为网络闭环。

### 本轮复测

- 当前 Release x64 C# 测试：895 项，893 通过、0 失败、2 跳过（测试需要未提供的非生产可信签名材料）。Visual Studio MSBuild 18.10.1 x64 Shell Release Rebuild 成功。UI TypeScript/Vite 生产构建通过（本轮代码交接记录）。
- WinUI `Payload` 与根目录 `csharp-components.lock.json` 逐字节校验一致：`jinnangdai.runtime.js` 9,897,872 bytes / SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`；`daxiaochao.user.js` 351,650 bytes / SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`。本轮没有改 Payload 或锁摘要。
- 本轮 Kettu Browser 打开本地扫码 fixture（HTTP 200）。350 ms 两次采样中，旋转矩阵有变化，spinner 中心均为约 `(195, 372)`，与 QR 框中心偏移小于 `0.001 CSS px`；加载图标是在原位自转。项目已提交的原生取样另外覆盖主窗、扫码、网页、菜单 loading，动画开启/关闭各测至少 1,100 ms；结果文件说明该证据不是多 DPI/实体键盘认证。渠道菜单原生截图显示品牌图标，`StaticAssets.TryOpenSiteIcon` 仅从 `Jinnangdai.Assets.dll` 固定资源白名单读取；已记录 5 个渠道、9 个 QR、7 个网页登录图标成功解码，缺图回退中性 SVG。
- round 9 原生设置 smoke 已运行到渠道与 QR 子菜单并通过，但打开“更多功能”进入设置后，脚本继续对被遮挡主窗操作，并在独立 overlay 检查退出。因此该次结果是**不完整的测试证据**；不能据此声称设置菜单产品回归，也不能声称设置端到端通过。U 应按正确前台顺序重跑完整设置烟测。
- 隔离桌面诊断进程退出后，OS 窗口工具无法再列出该 PID；之前诊断主窗 bounds 在屏幕外，故第 8 轮没有新增可见 Windows 窗口、物理键盘或多 DPI 交互证据。浏览器中的 native-host fixture 也不是生产设置实例。

### 十二项需求—改动—证据—缺口矩阵

| # | 需求 / 责任分支 | 集成代码及本轮证据 | 结论 / 必需补验 |
|---|---|---|---|
| 1 | Splash 预热 A/U | StartupCoordinator 模块 DAG、阶段/代次/失败重试与现有 Splash 接线；隔离准备/失败 smoke 可复用。 | 部分完成；A 补生产冷/热启动、资源失败恢复及 Splash 无空白可见窗口证据。 |
| 2 | 渠道、扫码、网页登录过渡 U/N | same-HWND 和 requestId/generation 隔离代码；微信扫码 Kettu fixture 可见，原生过渡 smoke 有历史记录。 | UI 部分完成；U/N 补真实网页/扫码往返及可见实体输入到呈现证据。 |
| 3 | 标题栏与设置下拉、DPI U | HeroUI 窄窗 fixture、Escape/焦点记录；渠道品牌 Logo DLL 资源路由和原生菜单截图；本轮扫码 loading 原位转动。 | 这些局部视觉检查通过；U 补原生长内容、边界、多/混合 DPI、物理键盘及完整前台菜单链路。 |
| 4 | 卡槽统一计数 A/U | `RuntimeSlotSnapshot` 单一来源及旧值序列保护已集成，测试回归可复用。 | 代码部分完成；A/U 以双窗、新增/关闭/恢复实际流程核对全局与设置文案和计数。 |
| 5 | 全操作脱敏、有界统一日志 A/U/N | 有界异步诊断 sink 与跨模块 operation 事件实现；Release C# 回归通过。 | 生产操作清单、所有结果事件配对、慢盘/拒写/洪峰压力仍待逐分支验收。 |
| 6 | 渠道协议及 Steam/GitHub 加速 N | request generation、错误分类/恢复、Steam 主机白名单、TLS CONNECT 约束、SOCKS5 无凭据探测、官方 API SHA-256 校验和直连回退代码；相关离线测试通过。 | **阻断，退 N。**21 入口 × L/U/R/F/O/E 的 126 项真实登录/使用/恢复待验；Steam 登录注册和授权回退、获批 Watt listener/relay、GitHub 正式客户端更新下载/断网恢复/可信签名闭环均无真实证据。 |
| 7 | 设置异常逐项处理 U/N | 设置分类 fixture、保存提示及近期 native smoke 的渠道/二维码部分通过。 | **未通过完整验收，也无确定产品缺陷。**U 修正 smoke 前台操作顺序并补完整业务设置保存/拒写/重开、DPI/键盘结果；N 联测账号与加速设置。 |
| 8 | 10 分钟按钮/菜单延迟和资源趋势 A/U | 可复用历史 600 秒 Debug bridge→HWND 菜单样本。 | **待验。**它不测物理输入到帧，也不是匹配 Release 的资源 A/B；A/U 补至少 10 分钟并按获批基线采集响应、Private memory、handle、thread 趋势。 |
| 9 | HeroUI Splash、真实状态、loading 动画 A/U | 失败/重试 fixture；本轮直接采样确认 WebView spinner 只改变旋转矩阵、中心不移动；原生 loading probe 历史通过。 | 视觉转动要求有证据；A/U 补生产冷启动、资源故障和重试过程可见窗口验收。 |
| 10 | 主窗/设置/终端首开及重复恢复 A/U | shared surface/owner 与隔离 lifecycle smoke 记录可复用。 | A/U 补当前 Release 的真实首次/再次开窗、关闭重开、挂起恢复及 renderer 异常恢复。 |
| 11 | 受限 `.tmp` 与内存取舍 A | Cache lease 的路径归属、容量、ACL、并发/孤儿恢复代码复核；Payload 锁匹配。 | A 补隔离安装目录实测：多实例、权限失败、正常退出清除目录、异常退出清理及 16GB 内存基线；不得把秘密写入缓存。 |
| 12 | 扩展模块中枢及统一生命周期 A/U/N | DAG、注册/依赖、代次、取消、进度、重试和统一事件契约集成，回归通过。 | A/U/N 补 WinUI Dispatcher 上的新增模块、并发、取消、失败隔离、恢复和关停实际矩阵。 |

### 缺陷归属与边界

- 本轮所选 outcome 对应 N：主要阻断是缺真实链路证据，不是新增协议实现失败。N 应在用户安全操作授权、获批节点/网络、可信测试签名环境可用时提交脱敏后的逐入口结果、Steam/GitHub 成败与回退/恢复证据；条件未获批准时保持加速关闭并明确待验，不要修改系统代理、DNS、hosts、证书或权限。
- 另有 A 的生产启动/窗口恢复、`.tmp` 退出清理和等时长 Release 资源趋势缺口，以及 U 的原生 DPI/键盘/前台菜单和业务设置逐项验收缺口。它们不在本次 N outcome 中伪装通过，应在 N 回交后按 A、U 归属分别补验/退回。
- 本轮新增包为零。沿用 `docs/channel-network/STEP-HANDOFF.md` 的固定 SteamTools 来源与 GPL-3.0 边界；未复制其代码/二进制，也未添加依赖。完整递归 SBOM 和传递依赖的分发义务仍未核实。没有读取或记录账号、令牌、二维码、Cookie 或验证码。
- 本轮机器没有可用 Watt/SOCKS5 监听证据，且未提交获批 relay；公开 GitHub 下载 fixture/摘要检查与离线测试不等于产品更新闭环。未发布、上传、覆盖正式安装输出。

本轮证据索引：`evidence/round8-results.json`、`docs/channel-network/ROUND9-CODE-FOLLOWUP.md`、`artifacts/channel-qr-round9-20261211b/report/result.txt`、`docs/experience-ui-settings/evidence/round3/loading/result.txt`、`docs/experience-ui-settings/evidence/round3/motion/result.txt`。本轮不修改产品实现。

## 第 9 轮复评（2026-12-11）

候选源码为 `8a244339b7de6fd14ee861b007ca559fac494f48`。本轮复跑 x64 Release C# 全套 **895 项：893 通过、0 失败、2 跳过**（两项依赖未提供的非生产可信签名材料）；Visual Studio MSBuild 18.10.1 x64 Shell Release Rebuild 通过，0 警告/0 错误；`src-ui` TypeScript 与 Vite 生产构建通过。WinUI 两个本地 Payload 的字节数和 SHA-256 仍与 `csharp-components.lock.json` 相同。运行测试、构建和静态复核后没有改产品代码。

### QR 重试状态代码复核

第 11 轮渠道提交把 Steam QR 暂态网络错误的阶段设为 `steam_qr_retry`，并将重试次数写入当前尝试。最初只读 `LoginBridge` 时无法确认通知是否会在请求完成前发出；追到完整桥接后，已确认 `ScriptInjector` 在 `subscribe` 之外每 400 ms 轮询 `bridge.get()`，检测到 stage 变化就向当前 requestId/generation 发 `jnd-login-state`。原生宿主通过同一请求门禁接收状态；在无 QR、无终态错误时保留 loading 并把安全的人类可读 `text` 写到副阶段。该轮询足以在退避期间传达重试提示，故**未发现该处确定代码缺陷**。

现有回归测试覆盖四次请求上限和最终可重试失败，桥接测试覆盖轮询能发送状态；但没有单项回归将 `steam_qr_retry` 作为中间状态注入，并断言它在最终失败前被送到原生面板。N 可补这一确定性测试，保护新提示与实际桥接契约。它不替代真实 Steam 验收。

### 第 9 轮十二项需求—改动—证据—缺口矩阵

| # | 责任 | 本轮代码/测试证据 | 结论及剩余缺口 |
|---|---|---|---|
| 1 Splash 预热及模块就绪 | A/U | 已集成 StartupCoordinator DAG、分阶段状态和失败/重试视图；离线生命周期 smoke 可复用；当前 Release 构建通过。 | 部分完成；真实安装客户端冷/热启动、必需资源失败、无空白 Splash 与设置/终端窗口恢复待 A。 |
| 2 标题/渠道/扫码/网页登录连续过渡 | U/N | same-HWND UI 与 generation/request 隔离代码；既有原生 QR 提供者 smoke、网页登录 fixture 可复用。 | 无真实授权往返，也未以物理输入到呈现帧验证；U/N。 |
| 3 下拉自适应/动画/DPI、渠道品牌和 loading | U | `LoadingIndicator` 的固定 slot 只给 SVG spinner 应用原位旋转；原生 fallback 用固定尺寸 WinUI `ProgressRing`。`StaticAssets` 从 `Jinnangdai.Assets.dll` 白名单流读取渠道/品牌图标。既有 native loading/DLL 图标证据通过。 | 已支持用户提出的“原位转、不平移”及 DLL 静态 Logo。既有 loading 帧样本覆盖 main/QR/web/popup，不是 Splash、设置、终端每一路的生产帧认证；原生边界、多/混合 DPI、物理键盘和完整前台设置流程待 U。 |
| 4 全局/设置卡槽计数 | A/U | `RuntimeSlotSnapshot` 统一来源及序列保护已集成。 | 新增/关闭/失败/恢复和拆窗之后在实际双窗对照全局及设置文案/数字待 A/U。 |
| 5 小抄/锦囊袋/壳子统一事件日志 | A/U/N | 异步有界脱敏 sink 与跨模块操作事件；895 项 Release 回归通过。 | 业务操作成功/失败/取消清单全配对、慢盘/拒写/突发下的丢弃和 UI 延迟待逐支验证。 |
| 6 渠道协议与 Steam/GitHub 定向加速 | N | 四次 QR 请求界限、最终重试错误、代理 challenge/目标范围测试；当前代码轮询可传递中间状态。Release 构建与 UI 构建通过。 | **阻断并退 N。**21 入口×L/U/R/F/O/E 的126个真实结果格、Steam 注册/网页登录/授权返回/登录后使用/会话恢复、获批 Watt listener/relay 下的连接回退和网络恢复、GitHub 正式更新下载完整性/失败回退/恢复/可信签名闭环未验证。无可用 Watt listener，最近实际客户端没有取得 Steam QR。补中间状态桥接断言。 |
| 7 设置功能逐项复现/修复 | U/N | 已有分类 fixture；本轮沿用的原生设置 smoke 实际进入了渠道和 QR 子菜单。 | 进入设置后脚本仍向被遮挡的主窗发菜单动作，并在 overlay 检查中断；这是不完整测试过程，不证明产品故障也不证明完整通过。U 修正窗口前台顺序并逐项核对真实设置的保存/拒写/重开/DPI/键盘；加速项联测归 N。 |
| 8 十分钟以上响应与资源趋势 | A/U | 可复用之前的 600 秒 Debug bridge→HWND 菜单时间样本。 | 样本不等于物理输入到帧，也未提供匹配 Release 的响应、Private memory、handle、thread 长时趋势；按批准基线补测，至少10分钟并按条件延长；A/U。 |
| 9 HeroUI Splash、错误/重试、加载动画 | A/U | HeroUI Splash 和真实模块阶段反馈已有实现；共享 spinner 原位旋转；existing native loading probe 对 main/QR/web/popup 通过。 | 需要生产冷启动含 Splash、设置、终端、更新等加载路径的逐页可见检查及资源失败/重试/退出证据；A/U。 |
| 10 首次/重复开窗、恢复/重试 | A/U | 共享 surface/owner 与隔离 lifecycle smoke 可复用。 | 当前生产 Release 客户端的设置/终端首开、重复打开、关闭重开、renderer 失败与恢复仍待 A/U。 |
| 11 隐藏 `.tmp`、退出清理及内存 | A | lease 的路径归属、容量、ACL、多实例/孤儿代码；Payload 锁核验通过。 | 独立安装位置的拒权、多实例、正常退出删除目录、异常回收、16GB 与 Release 资源趋势实测待 A。 |
| 12 可扩展中枢及统一生命周期 | A/U/N | DAG 注册/依赖、代次、取消、进度、失败/恢复和事件接口在本分支集成；离线 C# 回归通过。 | 在真实 WinUI Dispatcher 上新增模块的并行、取消、失败隔离、窗口恢复和关停矩阵仍待 A/U/N。 |

### 归属、证据边界与环境

- 本轮选择 N 返工/补验：缺少必需真实渠道和加速证据，且真实二维码流程没有到达成功授权；不能由协议夹具、聚合回归、离线下载摘要或展示终态错误替代。N 在设备、授权账号、获批路由/网络及可信非生产签名环境可用后补交脱敏证据；无批准条件时明确保留待验且加速关闭。
- 另有 A 的真实启动/重复窗口、缓存退出清理和 Release 长期资源趋势缺口；U 的完整设置业务流程、原生下拉边界、多 DPI/实体键盘，以及 Splash/设置/终端逐页动效验收缺口。它们不在本轮伪装通过，应在 N 交付后继续按分支归属复评。
- SteamTools 沿用固定来源及 GPL-3.0 研究边界；本轮没有新依赖或复制上游代码/二进制。完整递归 SBOM 与传递依赖分发义务仍未核实。未改系统代理、DNS、hosts、证书或权限；没有收集账号、密码、验证码、二维码或 Cookie。
- 桌面设备当前无 Watt/SOCKS5 listener；浏览器扫码页和 UI fixture 不是 Steam 实际授权证据。没有部署、上传或覆盖正式安装输出。

本轮证据索引：`evidence/round9-results.json`、`docs/channel-network/ROUND11-CODE-AND-LIVE-STATUS.md`、`docs/channel-network/ROUND9-CODE-FOLLOWUP.md`、`docs/experience-ui-settings/evidence/round3/loading/result.txt`、`docs/experience-ui-settings/evidence/round3/motion/result.txt`、`artifacts/channel-qr-round9-20261211b/report/result.txt`。本轮未修改产品实现。

## 第 10 轮复评（2026-12-11）

候选源码 `1e07926`；从第 9 轮记录的 `8a24433` 后加入 Steam QR 中间重试回归及 CONNECT 无浏览器 Basic challenge 重构。独立复测重新运行 x64 Release C# 全套：895 项中 **893 通过、0 失败、2 跳过**（可信非生产签名材料缺失）；Visual Studio MSBuild 18.10.1 x64 Shell Release `Rebuild` 通过；UI `npm run build`（TypeScript 与 Vite）通过；`git diff --check` 通过。Release Shell 输出文件 `Jinnangdai.Client.dll` 存在（1,098,752 bytes）。Payload 逐项复核仍匹配锁：runtime 9,897,872 bytes / SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`，daxiaochao 351,650 bytes / SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`。未改产品实现、Payload 或锁文件。

### 第 10 轮新增交付的独立复核

- **N QR 重试回归：** `ROUND12-BRIDGE-REGRESSION.md` 及测试现在把 Steam 状态置于 `steam_qr_retry`、尝试次数 2，检查安全状态投影携带 provider/generation/stage/cancelability 与 `2/3`，并检查 QR/token 不进入投影；bootstrap 回归检查 `jnd-login-state` 和 400 ms bridge poll。该项关闭第 9 轮提出的中间阶段覆盖缺口，但不证明已取得真实 Steam QR 或授权。
- **N CONNECT 重构：** `SteamWebViewConnectProxy` 只监听随机 IPv4 loopback 端口，只对固定 Steam 主机树及精确游戏 OAuth callback 开 443 CONNECT；Steam 走 `PreferApprovedRelay`，精确 callback 走 `DirectOnly`，relay 建连异常映射为不含上游错误内容的 502。代理头不参与授权，不做 TLS 解密。专项测试覆盖无 407 的 CONNECT、固定主机拒绝、callback 路由、TLS 字节透传及脱敏 502。代码提供了有限网络面，未获批 relay 的运行失败/回退和恢复仍待实测；loopback listener 没有客户端进程身份认证，其他本机进程若能访问端口可尝试允许列表中的 CONNECT，这一共享本机边界尚无实机安全验证。
- 独立渠道交接记录：隔离 Release 客户端对 Steam 授权页顶层两次导航没有再次出现 `ValidProxyAuthenticationRequired`，但事件标记实际路由为 **Direct**；默认样式和图片等子资源仍缺失并出现滚动条。不得把这次顶层导航写成授权网页完整渲染、relay 成功或 Steam 登录通过。用户禁止连接 v2rayN，本轮未连接；未改系统代理、DNS、hosts、证书或权限。
- 用户提出的两个视觉要求按代码及先前证据复核：HeroUI `LoadingIndicator` 固定布局槽中使用 HeroUI `Spinner`，DLL 资源路径由 `StaticAssets` 固定键名/文件白名单解析；既有原生 motion/loading 证据覆盖部分主窗/QR/web/popup 并测得 SVG 旋转中心稳定，既有图标证据记录渠道、扫码、网页登录路由从 `Jinnangdai.Assets.dll` 解码。它们是可复用的局部证据，不等于每个产品页面在本轮均已实际打开并逐页视觉验收。Splash 可见滚动条及布局适配列 U 补验；全页面自转、原生下拉、多 DPI、物理键盘和设置完整流程也未通过本轮实机复测。
- 当前桌面工具列出 `wegame.exe` 但对其窗口请求返回 `not_allowed`；本轮没有 Windows 产品窗口、真实设置界面或物理输入操作证据。没有尝试绕过访问限制。没有可用/获批 relay、真实账号和可信非生产签名材料；条件缺失是待验原因，不作为功能通过或全局网络状态结论。

### 第 10 轮十二项需求—改动—证据—缺口矩阵

| # | 需求 / 归属 | 本轮可复用改动与证据 | 结论及必须补验 |
|---|---|---|---|
| 1 | Splash 预热、模块盘点 A/U | StartupCoordinator DAG、模块阶段/进度/失败重试、隔离生命周期 smoke；本轮 Release rebuild 通过。 | 生产冷/热启动、Splash 无空白、失败恢复、设置/终端首次和重复开窗未在本轮验；A。 |
| 2 | 渠道切换、扫码、网页过渡 U/N | request generation 与同 HWND 过渡实现、QR bridge 状态回归。 | 真实授权往返与实体输入到帧仍缺；U/N。Steam 网页样式/子资源当前观察不完整，N。 |
| 3 | 下拉定位/动画/DPI、品牌 Logo U | 既有浏览器窄屏/ESC、部分原生菜单与 loading 样本；DLL 固定清单图标路径代码复核。 | 用户要求的原位自转和 DLL 资源有实现/局部证据；不得扩大成全页面验收。Splash 滚动条、原生菜单边界、混合 DPI、实体键盘、完整设置实机未验；U。 |
| 4 | 卡槽单一计数来源 A/U | `RuntimeSlotSnapshot` 单一来源与序列保护已集成。 | 双窗口新增/关闭/失败/恢复的生产数字及文案核对待 A/U。 |
| 5 | 全操作统一脱敏有界日志 A/U/N | 异步有界 sink 与统一 operation 事件实现；C# 回归通过。 | 所有生产成功/失败源覆盖、慢盘/拒写/洪峰压力及交互卡顿未测；A/U/N。 |
| 6 | 渠道协议、Steam/GitHub 定向加速 N | QR 中间态回归新增；CONNECT 范围/TLS 透传专项测试；Shell 与 C# 全套通过。 | **阻断并退 N。**21×6=126 格真实结果、各渠道授权后使用/恢复/刷新/登出，Steam QR/注册/实际授权/获批 relay/回退/网络恢复，GitHub 产品更新完整性/回退/恢复与可信签名闭环均无证据。顶层 Direct 导航不是完整登录或加速结果；子资源失败仍存在。 |
| 7 | 设置功能逐项复现/修复 U/N | 既有设置夹具与代码/构建证据可复用。 | 完整 native 设置 smoke 不完整，桌面窗口访问拒绝；保存、失败恢复、重开、前台菜单/DPI/键盘逐项待 U，网络选项联测待 N。 |
| 8 | 10+ 分钟延迟及资源趋势 A/U | 前轮 600 秒 Debug bridge→HWND 记录可复用；不是本轮 Release 延时/资源实测。 | 至少 10 分钟、按获批基线延长至 30–60 分钟的按钮/菜单样本，以及 Private memory/handle/thread A/B 和物理输入到帧待 A/U。 |
| 9 | HeroUI Splash 与真实状态/原位转动 A/U | 失败/重试夹具及部分原生 WebView loading/motion 样本可复用；Spinner 固定槽实现已查。 | 每页面生产采样仍未做；Splash 可见滚动条、真实冷启/资源错误恢复待 A/U。 |
| 10 | 首次/再次开窗、恢复 A/U | startup 与 surface owner 代码、隔离 smoke 可复用。 | 本轮没有真实 Release 主窗/设置/终端首开、重开、关闭重开与 renderer 异常恢复验收；A/U。 |
| 11 | 隐藏 `.tmp`、退出清理及内存 A | cache lease/ACL/容量/孤儿逻辑代码审阅可复用，Payload 锁摘要匹配。 | 独立安装位置、多实例、拒权、正常退出删自身目录、异常清理、16GB/匹配 Release 资源门槛均未实测；A。 |
| 12 | 模块中枢生命周期/统一接口 A/U/N | DAG、依赖、generation、取消/失败/恢复契约与跨分支接口已集成；C# 回归通过。 | 真实 Dispatcher 上并行注册、关停、恢复、缓存与事件压力矩阵待 A/U/N。 |

**结论：不提交最终验收；退回 N「渠道协议与定向加速」补验。** N 本轮中间 QR 状态回归已落实，未复现浏览器 Basic 代理挑战，但 Steam 授权页资源仍不完整且请求为 Direct。主要阻断是全部真实渠道/后续使用、获批加速路线及回退、GitHub 产品更新/签名闭环无真实证据。无可用账号、设备权限、获批 relay 或可信签名材料时必须保持待验。A 仍承担生产启动、窗口恢复、`.tmp` 清理及匹配 Release 长期资源趋势；U 仍承担完整设置、Splash 滚动条、各页面加载动画、多 DPI/物理键盘和下拉实际交互。按归属 N 先补交后，再对 A/U 缺口复评，不把构建、聚合测试、fixture 或顶层网页导航当成真实验收。

本轮证据：`evidence/round10-results.json`、`docs/channel-network/ROUND12-BRIDGE-REGRESSION.md`、`docs/channel-network/ROUND14-CONNECT-AUTH-REWORK.md`、`docs/experience-ui-settings/evidence/round3/loading/result.txt`、`docs/experience-ui-settings/evidence/round3/motion/result.txt`。没有新增依赖或复制 SteamTools/GPL 代码/二进制；完整传递 SBOM/分发义务仍未核实。未要求或记录凭据、验证码、QR/token/Cookie，未发布或覆盖正式输出。

## 第 11 轮复评（2026-12-11）

候选 HEAD `51b1dbaf40395198384a1eaf8581b3c64e2e8722`。本轮仅新增提交 `51b1dba`，在 Steam 精确 host allowlist 添加 `cdn.fastly.steamstatic.com` 与 `store.steamstatic.com`，并补充两条精确接纳与 lookalike 拒绝用例。静态代码复核确认仍以端口 443、`SteamAuthentication` 用途与精确字符串集合约束；无通配子域规则。提交记录说明其匿名登录页资源发现 GET 返回静态页对这两个主机的引用，能支持“名单有缺项”的推论，不支持完整登录页或身份认证闭环已验收。

独立复跑 x64 Release C# 全套：903 项中 **901 通过、0 失败、2 跳过**（缺非生产可信签名材料）。Visual Studio MSBuild 18.10.1 x64 Shell Release `Rebuild` 成功，产物 `Jinnangdai.Client.dll` 1,098,752 bytes；UI `npm run build`（TypeScript noEmit + Vite）成功；`git diff --check` 成功。WinUI Payload 仍与当前 `csharp-components.lock.json` 匹配：runtime 9,897,872 bytes / SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`；daxiaochao 351,650 bytes / SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`。未改产品实现、Payload 或锁。

**新 host 列表尚未通过生产 WebView 复验。** 新交接记录说明 Kettu 对外站访问等待超时，桌面应用列表没有运行中的产品客户端，Steam 页面在这次提交之后未在产品窗口中打开；因此 CSS、图片加载与完整无滚动布局、QR/网页登录都不能记通过。工具此前对 `wegame.exe` 窗口返回 `not_allowed`，故本轮没有生产桌面、实际键盘或 DPI 证据。该限制不影响本地构建，但留下必需的真实页面验收缺口。

### 网络使用证据边界

- `ROUND15-STEAM-RESOURCES.md` 披露用于定位主机的匿名 `Invoke-WebRequest` 未显式禁用 Windows 系统代理；其实际路由不可由现有记录确定，可能经过系统配置的代理。请求没有用户凭据、Cookie、token、二维码或认证数据。**不能据此断言已连接 v2rayN，也不能断言没有经过它。** 用户要求禁止连接 v2rayN；本轮不做任何进一步外部探测。N 后续应只使用可证明符合已批准边界的测试路径；不能确定路由时继续如实标为未知，不重放该请求。
- 提交文档声明产品连接仍是应用内精确目标/用途路由，未主动配置或使用系统代理；但这与上面的 PowerShell 路由不确定属于不同证据，需分别表述。未发生凭据泄露的证据，也没有获得系统网络/证书改变的证据。
- Steam CONNECT listener 仍只绑定随机 IPv4 loopback 端口，没有额外的客户端进程身份认证。现有连接范围、速率/数量限制和随机端口是有限约束，不是进程认证；其他本机进程可尝试向 allowlist 发 CONNECT。该本机威胁边界没有实机隔离测试，应由 N 明确风险和批准边界，不能包装为已验证安全。

### 第 11 轮十二项需求—改动—证据—缺口矩阵

| # | 需求 / 归属 | 本轮证据 | 结论及必须补验 |
|---|---|---|---|
| 1 | Splash 预热与模块盘点 A/U | 已集成 DAG/模块状态及隔离 smoke；Shell Release Rebuild 通过。 | 生产冷/热启动、Splash 无空白、失败恢复、设置/终端第一次与再次打开待 A。 |
| 2 | 渠道/扫码/网页过渡 U/N | 代码与 QR 中间态离线回归可复用。 | Steam 页面完整生产渲染、真实授权往返与物理输入待 U/N；本轮未能打开产品 WebView。 |
| 3 | 下拉/动效/DPI/渠道 Logo U | HeroUI 固定布局 Spinner、DLL 嵌入图标代码和之前部分 loading 截图可复用。 | 每页面原位旋转实机帧、Splash 滚动条、下拉边界/动画、多 DPI/物理键盘未验；U。 |
| 4 | 卡槽单一计数 A/U | `RuntimeSlotSnapshot` 单一来源与序列保护代码可复用。 | 双窗口新增/关闭/失败/恢复后的数字及文案实机核对待 A/U。 |
| 5 | 全操作脱敏有界日志 A/U/N | 异步有界 sink/operation 事件和 903 项回归可复用。 | 生产全部成功/失败操作源、慢盘/拒写/洪峰压力和交互延迟待验；A/U/N。 |
| 6 | 渠道协议及 Steam/GitHub 加速 N | 新增两个精确 Steam 主机与攻击者 lookalike 测试；全套测试/构建通过。 | **阻断退 N。**产品 WebView 在新名单后未验证；126 个真实入口结果、Steam QR/注册/网页登录/登录后使用/会话生命周期、获批 relay/失败回退/网络恢复、GitHub 产品更新完整性与可信签名闭环仍待验。匿名页面 GET 的网络路由不确定；不得声称用过/未用 v2rayN。 |
| 7 | 设置逐项复现/修复 U/N | 之前设置夹具和代码证据可复用。 | 完整原生设置/终端业务操作、本轮菜单与保存/失败恢复/DPI/键盘待 U；网络项待 N。 |
| 8 | 10 分钟以上按钮/菜单和资源趋势 A/U | 之前 Debug bridge→HWND 样本仅作背景。 | 没有本轮匹配 Release 的物理输入响应及 Private memory/handle/thread 长测；A/U。 |
| 9 | HeroUI Splash/失败重试/全页 loading A/U | Splash HeroUI、失败夹具和部分页面加载证据可复用。 | Splash 滚动条、无空白冷启/资源失败恢复、所有页面逐页动画生产验收待 A/U。 |
| 10 | 窗口首次/重复打开/恢复 A/U | startup 与 surface owner 实现、隔离 smoke 可复用。 | 生产 Release 主窗/设置/终端重开、异常恢复未在本轮检查；A/U。 |
| 11 | 隐藏 `.tmp` 清理/内存 A | 受限 cache lease 实现审阅和 Payload 锁匹配可复用。 | 多实例/拒权/正常关闭清理/崩溃回收、16GB 与 Release 资源基线待 A。 |
| 12 | 可扩展模块中枢与生命周期 A/U/N | 模块 DAG、跨分支状态/事件契约与 C# 回归通过。 | 生产 Dispatcher 并发、取消、失败恢复、终止及事件矩阵待 A/U/N。 |

**结论：仍不提交最终验收；退回 N「渠道协议与定向加速」补验。** 第 15 轮缩小了发现到的静态资源主机缺口并通过相应自动化回归，但不能替代提交后实际 WebView 渲染验证；真实登录与加速链路缺口仍是阻断。N 还须解决/明确资源页复测、安全回退与未知的系统代理路由证据边界，保持 v2rayN 禁止项。A 的生产启动/恢复、`.tmp` 清理与匹配 Release 资源趋势，U 的完整设置、Splash 布局、逐页 loading、多 DPI/物理键盘也仍未验；按流程留待后续归属复评。

证据：`evidence/round11-results.json`、`docs/channel-network/ROUND15-STEAM-RESOURCES.md`、`docs/channel-network/PUBLIC-ACCELERATION.md`、`docs/channel-network/CONNECT-REWORK.md`。本轮未改产品代码/正式输出，未再发起外部网络请求。

## 第 12 轮复评（2026-12-11）

本轮评审源码基线：`b2c7966569413cc7b7a8575395242ee065ae49d3`。评审独立于三个实现交付提交，只增加本轮评审文档/证据；保留既有未跟踪 `.work/` 用户数据，不读取其中浏览器 profile、存储或日志内容，也不加入版本控制。

**结论：不通过整体验收；退回 N「渠道协议与定向加速」补验。** 用户最新决定是停止继续开发 Steam/GitHub 加速，因此 N 不得扩展代码、网络路由或接入未批准节点。本轮只可记录已有证据并指出真实验收前置条件；当前账号、可用 relay 和可信非生产签名材料不齐，不能把真实登录/生命周期、加速回退或更新签名闭环标为通过。A、U 的待验缺陷也继续按矩阵归属，后续分轮复评。

### 本轮复测与新增视觉证据

- x64 Release C#：903 项，901 通过、0 失败、2 跳过。跳过项需要可信非生产签名材料。Visual Studio MSBuild 18.10.1 x64 Shell Release Rebuild 成功，`Jinnangdai.Client.dll` 为 1,098,752 bytes。
- `npm --prefix src-ui run build` 通过（`tsc --noEmit` 与 Vite production build，3,286 个模块）。`git diff --check` 通过。
- `jinnangdai.runtime.js` 为 9,897,872 bytes，SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`；`daxiaochao.user.js` 为 351,650 bytes，SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`。均与当前 `csharp-components.lock.json` 完全匹配。
- Kettu 浏览器打开本地隔离 settings 与 Splash fixture，均 HTTP 200。390×844 的设置截图无可见横向溢出；Select 对齐触发器，Escape 可关闭。Splash 显示真实夹具状态与 3/7 阶段；本轮检查到 loading slot 为固定 48×48，公共组件 CSS 对 Spinner 施加 1 秒线性自转。浏览器没有错误日志，只有 Vite 调试和 React DevTools 提示。这不是产品原生窗口、真实冷启动、每一页面逐帧动画或多 DPI/物理键盘验收。
- 渠道图标路径已从代码核对：`MainWindow.HeroUI` 为每类菜单项取固定图标 key，`HeroWebSurface` 通过 `StaticAssets.TryOpenSiteIcon` 返回 `Jinnangdai.Assets.dll` 内嵌白名单资源；这确认了 DLL 静态资源实现路径，不构成 WinUI 产品下拉菜单逐渠道视觉验收。

### 第 16 轮 Steam 页面观察和网络边界

`docs/channel-network/ROUND16-USER-STOP-DECISION.md` 记录隔离 x64 Release 产品 WebView 在增加精确 CSS/脚本与图片 host 后，Steam 品牌背景和登录表单样式正常；capture id 为 `capture_5d37f7eeb2f54228bb13881d2532d926_0000000000000000`。记录还报告 Steam API HTTP 200，产品路由日志为 Direct。它只支持一次匿名登录页渲染，不支持 Steam QR、真实登录、授权回跳、登录后使用、会话生命周期或 relay 加速结论。本轮没有在产品 WebView 重抓该画面，也没有向 Steam、渠道或 relay 发起网络探测。

用户禁止连接 v2rayN。本轮遵守该范围，不读取其配置或连接它。旧的匿名 PowerShell 页探测没有显式禁用 Windows 系统代理，保存证据不足以判断是否经由 v2rayN；不得声称连过或没连过，也不得重放。Steam CONNECT bridge 的目标仍限于精确 host/443、8 KiB header、24 并发和 5 秒 header deadline，但没有客户端进程身份认证；本机隔离边界仍未在产品安装中验证。没有增加依赖或复制 SteamTools GPL 代码；完整传递 SBOM 仍未独立核实。

### 第 12 轮十二项需求—改动—证据—缺口矩阵

| # | 需求 / 归属 | 本轮证据 | 结论及必须补验 |
|---|---|---|---|
| 1 | Splash预热、模块盘点 A/U | StartupCoordinator DAG/状态和此前隔离 lifecycle smoke；本轮 Shell Release 重建通过。 | 生产冷/热启动、Splash无空白、真实失败/重试、设置/终端首开重开待 A。 |
| 2 | 渠道、扫码、网页进退过渡 U/N | WebView 的匿名 Steam 页面样式证据来自第16轮交接；本轮 Kettu Splash fixture。 | 登录授权往返、扫码真实状态和物理输入到帧待 U/N。 |
| 3 | 全页加载、下拉定位/动画、品牌 Logo、DPI U | 本地 Splash 夹具和固定 Spinner 源码；菜单图标代码使用 `Jinnangdai.Assets.dll` 嵌入白名单。 | 全页面原生逐帧旋转、品牌图实际渲染、菜单边缘/动画、多 DPI/实体键盘待 U。 |
| 4 | 卡槽统一来源与文案 A/U | `RuntimeSlotSnapshot` 单一来源和序列保护已集成。 | 新增/关闭/拆窗/失败/恢复后所有计数及“标签”文案待 A/U 实机核对。 |
| 5 | 全操作脱敏、有界、实时记录 A/U/N | 异步有界 sink/统一 operation 接口，C# 回归通过。 | 生产成功/失败源覆盖、慢盘/拒写/洪峰下交互和脱敏待 A/U/N。 |
| 6 | 21渠道与协议、Steam/GitHub 定向加速 N | 精确 Steam 资源 host 覆盖代码和自动化用例；Steam 匿名页面单次样式证据。 | **阻断补验：21×6=126真实生命周期单元仍全待验；Steam真实登录/会话、获批 relay/回退/网络恢复、GitHub产品更新完整性/可信签名闭环待验。不得因停止开发而假报通过。** |
| 7 | 设置逐项修复 U/N | 390×844 隔离夹具无可见横向溢出，菜单 Escape 行为成功。 | 原生设置真实业务保存/失败恢复/终端，以及网络设置待 U/N。 |
| 8 | 十分钟按钮延迟与资源趋势 A/U | 可复用历史 600 秒 bridge→HWND 数据，只作背景；本轮无匹配 Release 资源样本。 | 物理输入到帧、Private memory/handle/thread 长测待 A/U。 |
| 9 | HeroUI Splash、自身初始化/恢复 UI A/U | 本地 fixture 显示有内容的阶段、3/7进度和固定槽 Spinner。 | 生产进程前段、Splash滚动条、真实资源故障后的错误/重试及逐页动画待 A/U。 |
| 10 | 初始化后窗口首开/重复开/恢复 A/U | 既有 surface 复用实现与隔离 smoke 可复用。 | 产品 Release 主窗/设置/终端第一次与反复开窗、renderer异常恢复待 A/U。 |
| 11 | 受限安装目录 `.tmp`、容量/权限/退出清理与内存 A | cache lease/ACL/容量实现代码审查可复用；Payload锁匹配。 | 16GB匹配基线、多实例、拒权、正常退出自清理与异常孤儿回收待 A。 |
| 12 | 可扩展模块中枢/依赖/生命周期/统一事件 A/U/N | DAG、generation、进度、取消/重试契约代码和 C# 回归。 | 生产 Dispatcher 并发、取消、失败恢复、关停与事件完整度待 A/U/N。 |

### 归属与安全限制

- **N（本次结果）**：仅待真实渠道、Steam会话、已有 relay 回退/恢复以及 GitHub 产品更新/签名证据；遵照用户停止决定，不继续加速功能开发、不连接未获批 relay、不重放路由不明的 PowerShell 请求。现有可复用协议代码和 Steam 页面匿名样式证据保留。
- **A**：生产启动/窗口恢复、计数与日志实测、配对 Release 长测、`.tmp` 多实例/权限/退出与孤儿清理仍未验。
- **U**：原生设置业务、所有页面加载动画与 Splash布局、真实渠道切换/扫码/网页返回、实际品牌图、多 DPI/边界和物理键盘仍未验。
- 真实账号、设备/网络和签名材料缺少时相关结果须留在待验；fixture、聚合回归和代码审阅不能替代这些现场证据。本轮没有修改系统代理、DNS、hosts、证书、权限或正式输出。

本轮证据：`evidence/round12-results.json`。本轮没有修改产品实现或发布物；评审更改将在本工作分支单独提交后报告 Kettu。

## 第 12 轮后的用户决定（2026-12-11）

用户明确确认：**当前 Steam 加速与 GitHub 更新加速逻辑可以停止开发，并按用户验收通过处理。** 该决定覆盖第 12 轮评审对“加速实现是否可接受”的未决范围；不再以缺少 Watt listener 为由要求扩展实现或继续返工加速逻辑。

此用户验收是对当前交付逻辑与开发范围的产品决定，不是新增的网络/账号测试结果。21 个入口的 126 个真实登录、登录后使用及生命周期结果仍未采集；没有获批 relay 和可信非生产签名材料，因此本轮未实际证明 relay 回退、网络恢复、GitHub 产品下载与签名闭环。以上保持为“未实测/待验”，不否定用户对当前加速逻辑的验收。不得因此连接 v2rayN、加入新节点、改变路由或重放出口不明的 PowerShell 请求。A、U 归属的剩余体验与运行时缺口仍按矩阵处理。

结构化记录见 `evidence/round12-results.json` 的 `postReviewUserAcceptance`。

## 第 13 轮复评（2026-12-11）

评审候选 HEAD `582e1a3c34d45d53aafef239c8c57384fc7c4215`。自第 12 轮产品源码基线 `b2c7966569413cc7b7a8575395242ee065ae49d3` 后，本分支唯一新增提交为用户停止加速开发的决定记录；没有产品源码、测试、依赖或构建配置变更。本轮不重复执行第 12 轮已通过的 Release C#（903 项中 901 通过、0 失败、2 跳过）、Shell Release Rebuild、UI production build、Payload 锁校验与浏览器夹具检查，并将它们仅作为第 12 轮证据引用。没有新增原生桌面交互、帧采样、真实凭据/会话或网络/签名测试。

**结论：不提交最终验收；退回 U「HeroUI交互与设置完善」补验视觉验收。** 用户指出所有页面加载应在固定布局位置自动旋转，并要求渠道下拉菜单显示对应品牌 Logo、Logo 静态资源由 DLL 加载。第 12 轮已有 Spinner 固定 48×48 槽位/原位 CSS 旋转及 `Jinnangdai.Assets.dll` 白名单读取的代码和 fixture 证据，但没有在生产原生窗口逐页观察动画帧、逐渠道核对并看到品牌图、或完成 DPI/实体键盘实测。这里退回的是必需的视觉现场补验；现有自动化/实现代码证据保留，不据此断言实现缺陷已复现。U 仅补其职责内的视觉和设置验收，不重新实现已交付代码，除非复测明确复现问题。

### 十二项需求—改动—证据—缺口矩阵（第 13 轮状态）

| # | 需求 / 归属 | 已有改动与证据（来源轮次） | 当前结论 / 缺口 |
|---|---|---|---|
| 1 | Splash 预热/模块盘点 A/U | 模块 DAG、状态 Splash、隔离 lifecycle smoke；第12轮 Shell Release rebuild。 | 生产冷/热启动、Splash 无空白、故障重试及设置/终端首开重开待 A。 |
| 2 | 渠道/扫码/网页进退过渡 U/N | requestScope/requestId/generation 与同 HWND 过渡代码；匿名 Steam 页面曾有单次渲染记录。 | 真实授权往返、扫码和网页进退、登录后使用及物理输入到帧仍待 U/N。 |
| 3 | 全页 loading、下拉、渠道 Logo/DPI U | 第12轮源码核对固定尺寸 Spinner、自转 CSS 和 DLL 白名单图标路径；Kettu fixture。 | 原生逐页自动旋转帧、每渠道品牌图实际匹配与加载、窗口边界/动画、多 DPI/实体键盘未验；U 补验。 |
| 4 | 卡槽统一来源/文案 A/U | `RuntimeSlotSnapshot` 单一来源及序列保护已集成。 | 多窗口增删、失败/恢复后的全局和设置计数及“标签”文案待 A/U 实机核对。 |
| 5 | 全操作脱敏有界日志 A/U/N | 异步有界 sink、统一 operation 事件接口；第12轮 C# 回归。 | 生产成功/失败源完整性、慢盘/拒写/洪峰压力及脱敏待 A/U/N。 |
| 6 | 渠道协议/登录/Steam/GitHub N | LoginBridge/超时/恢复/下载校验代码及自动化回归；用户接受当前加速逻辑并要求停止开发。 | 加速当前逻辑按用户决定通过，停止扩展开发。126 个真实生命周期格、Steam 实际会话和既有 relay 回退/网络恢复、GitHub 更新/签名闭环仍无实测证据，维持待验；不作为扩大开发要求。 |
| 7 | 设置逐项修复 U/N | 第12轮 390×844 隔离设置夹具无横向溢出，Select 对齐、Escape 关闭。 | 完整原生设置业务/保存失败恢复、窗口定位/DPI/键盘待 U；网络项的真实链路待 N。 |
| 8 | 运行10分钟以上响应及资源 A/U | 可复用第2轮 Debug 600秒桥接样本和第12轮历史记录作为背景。 | 没有匹配 Release 的物理输入到帧、内存/句柄/线程前后趋势；A/U。 |
| 9 | HeroUI Splash/真实加载/失败恢复 A/U | Splash fixture 有内容阶段，失败夹具和固定槽 Spinner 源码证据来自此前轮次。 | 生产冷启无空白、Splash 失败重试及所有页面原生动画待 A/U。 |
| 10 | 首次/重复开窗及恢复 A/U | 同实例 surface 复用和隔离生命周期 smoke 来自启动分支交付。 | Release 下主窗/设置/终端首开、重复打开及 renderer 异常恢复待 A/U。 |
| 11 | `.tmp` 权限/容量/实例/清理及内存 A | cache lease/ACL/容量/孤儿处理代码审阅；Payload 锁匹配为第12轮证据。 | 实际权限、多实例、正常退出自清理、异常孤儿回收、16GB 和匹配 Release 内存基线待 A。 |
| 12 | 扩展模块中枢/接口/生命周期 A/U/N | DAG、generation、进度/取消/失败恢复接口；C# 回归证据来自第12轮。 | 生产 Dispatcher 并发、恢复/关停和跨窗口事件完整度待 A/U/N。 |

### 分支归属及复评顺序

- **U（本轮退回）**：在实际产品窗口逐页观察 loading 指示器是否只在原位自动旋转；逐渠道确认菜单品牌图及 DLL 内嵌资源呈现；复核设置业务、边界/动画、多 DPI、实体键盘、扫码/网页登录往返。交付逐项结果和真实窗口证据；fixture 仅作为补充。
- **A（仍待后续归属复评）**：生产冷/热启动、首开/重复开窗与异常恢复；卡槽计数及全量操作日志；`.tmp` 多实例/权限/退出清理；匹配 Release 长测响应、内存/句柄/线程。不能视为 U 补验完成。
- **N（不因开发范围退回）**：用户接受当前加速逻辑并要求停止开发；不得扩展路由或连接未批准节点。126 个真实渠道生命周期、Steam 登录后使用/会话、已有加速回退/网络恢复、GitHub 产品更新/签名闭环仍为未实测/待验，不可作为已验证结果。

证据来源：第12轮 `evidence/round12-results.json` 和本轮 `evidence/round13-results.json`。本轮没有产品代码、锁文件、系统网络/证书/权限或正式输出变更，未读取或改动未跟踪 `.work/` 用户数据。

## 第 14 轮复评（2026-12-12）

评审候选 HEAD `e2e4ef7815850a4d4fa9e1229e401bad2ccd661e`；U 第 4 轮证据基于 `d1803016228f463b45cab69bbc51f037164c07ce`，采样时间为 2026-12-11。该基线之后至候选 HEAD 只有交互复核文档与证据变化，没有产品源码/依赖/构建配置变化。评审复核了采样数据和截图、验证证据文件 18/18 SHA-256，检查 Debug Client/Assets DLL 的记录大小及 SHA-256 与本地文件一致，并独立核对 14/14 源 Logo 文件清单哈希及当前两项 WinUI Payload 与锁文件的字节数/SHA-256。第 12 轮 Release C#/Shell/UI 构建为继承证据；U 第 4 轮未重建 Release，本轮评审也未运行构建或测试。

**结论：不提交最终验收；本轮退回 A「启动中枢与运行优化」补验，U 剩余视觉项保留待验并继续阻断整体验收。** U 已补第 13 轮可执行范围内的隔离视觉证据，剩余当前菜单操作受前台遮挡/许可阻断；按多个归属逐一退回的要求，本轮转交尚欠生产启动、缓存与匹配 Release 长测证据的 A，而不将 U 未验项记为完成。第 4 轮给出有用的新实测：在实际 WinUI Shell/WebView2 隔离渲染面上，主加载、扫码、网页登录及 Popup 四种状态分别覆盖动画开启/关闭。记录中最后采样点计时达到至少 1100.5 ms，但首末实际点跨度为 963.1–1116.0 ms，不能解读为每格均有 1100 ms 完整连续帧区间。动画开启时每个状态观察到 53–66 个不同角度，插槽偏移 0 CSS px、CSS transform 平移为 0、旋转中心最大漂移约 0.000021 CSS px；证明这些测试状态中的 Spinner 是固定位置自转，而不是整体漂移。动画关闭组遵循 reduced-motion 策略，记录为静态/原生固定大小 fallback；该组不是旋转动画通过证据。Splash 和 Update 虽共用 `LoadingIndicator`，没有在本轮逐页采样确认它们的完整布局位置，故“所有页面”仍不能全部打勾。

14 个品牌图标的来源字节数与 SHA-256 匹配；实际 `Jinnangdai.Assets.dll` 在 `EmbeddedResource` 中包含固定白名单资源，`StaticAssets.TryOpenSiteIcon` 与本机 WebView 路由可以从 DLL 提供图标；已保存的第 3 轮渠道菜单截图可见各渠道图标。本轮新鲜菜单点击在输入前被窗口遮挡保护拦截，没有新菜单截图；所以来源和历史渲染路径有正面证据，但当前桌面产品版本的下拉定位、开合动画、各项品牌图/缺失回退未在本轮重新视觉核对。

设置部分使用 WinUI `SettingsWindow` 与生产 React/HeroUI 页面、隔离 `JND_DATA_ROOT`。记录覆盖九个设置分区、主题持久化与深色渲染、插件与确认对话框、终端 600 条日志有界渲染及暂停/筛选/搜索/清空、480/683/1366 CSS 宽度；Escape 的 20 次测试最多 148.67 ms 并返回触发器焦点。不过按键由 WebView2 CDP 注入，设置业务后端为沙盒，窗口未取得前台焦点，不等于实体键盘、生产账户或生产数据验证。Mixed-DPI、实际渠道/扫码/网页原生往返、完整设置生产工作流和匹配 Release 下当前窗口操作仍未证实。第 4 轮明确报告遮挡保护在 `SendInput` 之前停止测试，没有点击遮挡窗口，也没有擅自操作其他进程；这应作为待用户允许的设备/窗口验收条件，不可计为通过或产品故障。

### 十二项需求—改动—证据—缺口矩阵（第 14 轮）

| # | 需求 / 归属 | 第 14 轮证据与评审 | 当前结论 / 缺口 |
|---|---|---|---|
| 1 | Splash 预热/模块盘点 A/U | 先前模块中枢、Splash smoke 与窗口复用证据；本轮无产品源码变化。 | 真机冷/热启动、Splash无空白/失败重试、设置/终端首次和重复打开恢复仍待 A。 |
| 2 | 渠道/扫码/网页授权过渡 U/N | 第 4 轮隔离 QR/Web 页面采样和 SettingsWindow，不含远端授权。 | Splash/渠道/扫码/网页登录原生进入返回及真实登录后使用待 U/N；物理键盘到呈现帧未验。 |
| 3 | 全页加载、标题栏菜单、DLL Logo/DPI U | loading/QR/web/popup 开启动画 4/4 自转、零平移；14 图源哈希、DLL 实际哈希/嵌入路径与历史菜单截图核对通过。 | Splash/Update 未逐页采样；本轮菜单被挡未新开，当前菜单边界/开合动画/图标与缺图回退、mixed DPI 和实体键盘待 U。 |
| 4 | 卡槽统一来源及文案 A/U | 之前 `RuntimeSlotSnapshot` 单一来源代码证据可复用。 | 当前生产窗口中新建/关闭/失败/恢复后的全局与设置计数、标签文案待实机。 |
| 5 | 全操作有界脱敏日志 A/U/N | 第 4 轮真实 HeroUI/WinUI SettingsWindow 操作事件和 600 条终端日志有界行为通过隔离运行。 | 生产所有成功/失败事件源覆盖、拒写/洪峰脱敏及交互压力仍待 A/U/N。 |
| 6 | 协议、渠道真登及加速 N | 用户已接受当前 Steam/GitHub 加速逻辑并要求停止开发；用户决定保持。 | 不扩展 N 实现；126 格真实渠道生命周期、Steam 会话、已有加速回退/恢复与 GitHub 产品更新/签名仍是待验，不冒称通过。 |
| 7 | 设置功能逐项复现 U/N | 隔离真实 SettingsWindow 覆盖 9 区、主题/插件/对话框/终端及三种 CSS 宽度；Escape 20/20。 | DOM/CDP 和沙盒证据不替代实体键盘、前台原生窗口、真实后端/账号、mixed DPI 与完整生产设置闭环。 |
| 8 | 十分钟响应与资源趋势 A/U | 第 4 轮没有运行长时资源趋势。 | 匹配 Release 10–60 分钟响应、Private memory/handles/threads 前后数据仍待 A/U。 |
| 9 | HeroUI Splash/失败重试/全页动效 A/U | 主加载/QR/Web/Popup 旋转和中心稳定性已测；Spinner 共享组件源码可查。 | Splash 首帧、Update、各页面原生动画覆盖、Splash真实故障恢复和无空白仍待 A/U。 |
| 10 | 首开/重复开窗/恢复 A/U | SettingsWindow 本轮隔离运行；此前 Surface smoke 可复用。 | Release 下主/设置/终端首开重开、renderer恢复及生产前台桌面操作待 A/U。 |
| 11 | `.tmp` 权限/多实例/退出清理/内存 A | 当前 Payload 两文件重新匹配 `csharp-components.lock.json`。 | 安装目录缓存权限、多实例、正常退出自清理、异常孤儿回收和 16GB/Release 资源基线待 A。 |
| 12 | 模块中枢/生命周期/事件契约 A/U/N | 既有 DAG/重试接口与自动化回归证据无产品源码变化可复用。 | 生产 Dispatcher 并发、失败/关停恢复、跨窗口扩展/日志事件完整度仍待 A/U/N。 |

### 归属与后续顺序

- **U（部分证据通过，剩余待验）**：保留已通过的四种旋转采样、DLL 源码/哈希及第 3 轮 Logo 截图，不重复实现已验证代码。对 Splash 与 Update 补逐页位置/旋转取样；在允许无遮挡操作的真实产品窗口重新核对当期菜单 Logo、缺失回退、边界与开合动画；补物理键盘、mixed DPI 和完整设置业务的实际证据。当前窗口/遮挡不在许可范围时，记录待用户协助，不调用输入或测试其他前台应用。A 补验后仍须按这些项复评，不提前放行。
- **A（本轮退回）**：生产启动/重开/恢复、计数、全操作日志、`.tmp` 权限/多实例/清理、匹配 Release 长时内存/句柄/线程和按钮响应数据仍欠缺。本轮没有评审出新的 A 实现差异；补验应覆盖批准的冷/热、首次/重复开窗和恢复矩阵；自然持续至少 10 分钟，条件允许延至 30–60 分钟；给出前后菜单/按钮、进程树 Private memory/handles/threads 对照与采样方法，区分桥接就绪和物理输入到呈现；保持原内存门槛。缺设备或 B1 基线时明确列待验，不重写实现或放宽阈值。
- **N（不因开发范围退回）**：尊重用户验收当前加速逻辑和停止开发的决定；真实 126 格、Steam 生命周期和已有加速/产品更新闭环缺证据时保持待验，不新增代理、路由或网络探测。

结构化记录：`evidence/round14-results.json`。本轮没有修改产品代码、依赖、Payload、锁文件、系统网络/权限或正式输出；保留未跟踪 `.work/`。
