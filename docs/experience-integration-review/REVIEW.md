# 锦囊妙计整体改造｜集成复测与独立评审

日期：2026-12-09；第 2 轮独立评审。评审工作树：`kettu/edesktopjinnangmiaojijinnangmiaoj`；本轮产品候选 HEAD `b592a6951ce54fc71c246606982446ebda59c7ed`。三个实现分支的合并提交均在候选提交链中；本轮只更新评审材料与复测工具，未修改产品实现。

## 结论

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

## 12 项需求—改动—证据—缺口矩阵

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

## 缺陷归属与返工顺序

1. **当前路由：U（HeroUI交互与设置完善）**。处理两项新增人工视觉要求：盘点并修复各页面 loading 动画的位置漂移；在渠道下拉为每种渠道/provider 展示品牌 Logo，并通过 DLL 静态资源加载。另用稳定的动画开启/关闭用例确定性复核需求 3 的 Escape/焦点关闭结果。需求 5 的操作结果配对已通过本轮复核，不需重复返工；复用原有布局、Splash 和事件交付。
2. **之后必须路由：N（渠道协议与定向加速）**。补齐获批 relay 后的生产 WebView CONNECT 路由、Steam/GitHub 真实加速/直连回退/完整性验证；未获授权 relay 前，将加速保持为未交付并待授权，不可改系统代理、证书、hosts/DNS 或权限来绕开。
3. **之后必须路由：A（启动中枢与运行优化）**。补齐获批 B1/C Release 性能与进程资源对照、真实冷/热启动和缓存退出/异常回收证据；按设备/账号条件缺失项如实标待验，不降低内存阈值。

此三项处理和必需真实环境验收全部满足后，才重新评审并提交最终用户验收；本次没有发布、上传或覆盖正式安装输出。

## 可复核记录

- 构建与测试日志：`integration-release-build.log`、`artifacts/integration-review-r2/tests-debug/review-r2-debug.trx`、`docs/experience-ui-settings/evidence/rework/identity.json`、`artifacts/ui-events-review-r2/report/operation-events.json`、`docs/channel-network/STEP-HANDOFF.md`。
- 第 2 轮 600 秒资源/桥接采样：`artifacts/integrated-review-r2-longidle/report/long-idle-result.json`、`long-idle-samples.json`、`resource-samples.json`、`result.txt`；启动命令为 `scripts/Run-IntegrationLongIdle.ps1`，启动摘要为 `artifacts/integrated-review-r2-longidle/launch-result.json`。
- 整合源码/锁/基线封印：`docs/experience-integration-review/evidence/identity.json`；使用 `scripts/Collect-IntegrationReviewEvidence.ps1` 重采。脚本只读源码和锁、可选执行隔离 x64 Release 构建，并在构建前后复核源码/Payload 与主工作区基线。
