# 2026-12-09：预加载、顶部长时交互与后台更新

本轮直接在用户指定主目录实施，保留既有改动；没有购买、上传、发布、生产安装、强制 GC、内存 Trim，未终止用户真实客户端。日期按当前会话日期记录；原始采样保留 Windows 自带 `+08:00` 时间戳，不改写时区。

## 当前结论

实现不等于验收完成。四项目标仍未全部完成；16 GB 实机、完整逐控件物理输入、多屏 DPI、真实账号认证和可信产品更新包安装仍未验证。预加载额外常驻资源超过原内存门槛，不能将此前短测或回收结果当成当前性能通过。

历史标准候选 L 位于 `artifacts/ui-step2-r4-candidate-20261209-l`。后续 HeroUI Splash 标准候选 P 位于 `artifacts/ui-step2-r4-splash-20261209-p`，均为未签名本地可运行布局，不是发行批准。构建器新增构建前后源码哈希一致性检查及 `source-identity.json`，包含当时已跟踪和未跟踪源码；后续新增验收脚本不反填为构建前输入。Debug 诊断与标准 Release 分开，正式 `dist-win-x64` 未被占用覆盖。

## 实施与官方组件覆盖

固定沿用 HeroUI React/styles 3.2.8、Pro 1.0.1，不升级。Pro 使用依据是用户既有明确授权，见 `evidence/authorization.json`，未读取或显示凭据。

| 区域 | 使用与参考 | 边界 |
|---|---|---|
| 顶部与菜单 | 已授权 Pro Navbar；HeroUI Button、Toolbar、Tooltip、Popover/菜单模式；单 owner 单菜单宿主与 CSS opacity/transform 动效 | 拖窗、命中区、所有权与焦点仍由 WinUI 处理；不采用营销导航或仪表板模板 |
| 设置 | Pro Sidebar、Segment、ItemCard、EmptyState；HeroUI Select、Slider、NumberField、Switch、Input、Modal、Alert、ProgressBar | 只映射已支持的业务节点，不将组件存在当成所有实例可用 |
| 更新 | HeroUI 进度、反馈和确认组件；独立顶层 WinUI HWND 与应用级业务会话 | 独立窗口不是独立进程；关闭整个应用会先确认并停止本应用任务 |
| Splash | 实际 HeroUI React Card、ProgressBar、Chip、Alert、Button；按 3.2.8 本地 Card/进度条/反馈/动画文档和官方示例组合；模块化 StartupCoordinator | WinUI HWND 托管独立 `splash` WebView；资源或 WebView 故障时保留原生重试/退出兜底。此处没有套用 Pro 模板，不扩大 Pro 授权范围 |

本地阅读版本匹配的 animation、popover、select 文档和已安装声明。`artifacts/ui-improvements-20261209/official-references-new.json` 记录七个官方入口的 HTTP 状态/哈希；开源来源使用 v3.2.8 标签，Pro 官方网页是滚动文档，不是 1.0.1 不可变快照，因此同时核对安装声明，不能称全部上游案例逐项验齐。完整历史覆盖见 STEP2 和 README，不修改旧失败记录。

## 核心变化

- Splash 串行注册模块、唯一 ID、依赖先注册、取消和每模块 30 秒 deadline，主界面/菜单/设置/终端/更新本地准备后交接。预加载不检查网络更新；设置和更新保持隐藏，隐藏视图挂起。准备阶段仅 64×64 离屏窗口，显示时恢复实际边界。
- Splash 的模块列表由 `StartupCoordinator.Labels` 发布到 React，不再要求每次扩展同时修改 UI 静态列表。等待 Splash 实际首帧后再运行初始化模块；其 WebView 在交接/退出时释放，不长期保留。小高度失败界面内部滚动，长模块标签换行，品牌图使用宿主 `/brand.png`。真实资源失败/兼容重启尚未完整实测。
- 菜单隐藏 30 秒销毁曾导致下一次点击重建 WebView/React。现仅保留每 owner 一个已使用或 startup 菜单，隐藏挂起，owner 关闭释放；未使用的 tooltip/意图宿主仍可到期。过时 timer 不销毁活跃菜单。
- 主窗口失焦判断沿实际 `GW_OWNER` 链识别 owned tool window，修复渠道/扫码/网页授权页内部切换时标题栏失活闪烁，同时保留外部真正失焦行为。
- 设置进程级共享、隐藏停止刷新/挂起、重新打开恢复，终端已静态导入。旧“已打开设置 20 秒销毁”验收改为自然等待后仍单实例挂起，并验证显式释放不影响后台更新。
- 显式打开设置在等待首帧之前即锁定保留并取消旧预热租约，修复旧过期回调销毁正在打开的窗口；主窗口显示同时等待标签首帧和浏览器就绪。终端冷开共享单一屏外准备任务，首帧完成前不发布 docked 状态，连续点击使用 revision 防止过时等待覆盖新状态；准备取消/销毁及时结束等待，后续隐藏/恢复不重新导航。
- Splash 重复失败文案改成幂等赋值，不重复追加后缀。
- 窗口/标签适配 latest-wins、单 rAF；游戏引擎覆盖 canvas 样式后重算，按 DPR≤2 与 830 万像素预算更新引擎 buffer。此结论不等于所有真实游戏清晰度已解决。
- 日志三来源累计计数、2000 ID 有界去重、清屏不归零；组件来源/token/生命周期门禁。活动卡槽数量使用 live tabs，而非累计槽位标识；持久化 slot ID 不重新编号以免混用账号。
- Steam 桥请求匿名、attempt cookieScope、忽略取消后迟到 onload，防止跨 attempt cookie 污染。未实现 Steam/GitHub 加速：缺少已授权节点/部署方案，不改系统代理、hosts 或证书，也不复制 GPL 实现。
- 更新会话操作 ID 与阶段计数去重，放弃/重检/停止回收本会话暂存，worker 退休后释放；准确 PID+GUID 目录校验、防 reparse、安装交接保留。既有 ZIP 非事务覆盖/自动回滚缺口仍在。

## 已保存验证与反例

| 验证 | 实际证据 | 结论边界 |
|---|---|---|
| 标题栏/授权过渡 | `artifacts/ui-step2-motion-20261209-g/report/result.txt` | 渠道→扫码→返回→网页授权同 HWND、0 inactive transitions；本地 DOM/CDP，不是真实登录或物理帧延迟 |
| 设置九分类 | `artifacts/ui-step2-settings-20261209-g/report/result.txt` | Select 落盘、缩放、账号夹具、插件、600 日志 burst、480/683/1366；物理拖窗未验证 |
| Splash 初轮 | `artifacts/ui-step2-prepared-splash-20261209-i/report/result.txt` | 模块、预取消、异常传播、ready/failure/timeout 截图、重试焦点、UIA 取消；不执行重启，超时只注入展示 |
| 更新主/设置入口 | `artifacts/ui-step3-improvements-20261209-j` | 50 reopen/同 HWND、隐藏继续、进度恢复、设置关闭独立、拒绝安装/重试、真实 Closed 与进程外退出；Installs1 为替身拒绝，未执行安装器 |
| React 与更新回归 | `artifacts/ui-step2-browser-after-improvements-final-20261209` / `artifacts/ui-step3-browser-improvements-final-20261209` | 原组件夹具分别 12/12、9/9，不是完整业务实例矩阵 |
| 游戏适配 | `artifacts/ui-improvements-20261209/viewport-vm-3.json`、`viewport-native-retest3.log` | VM 21/21；原生两 host×两模式×四 DPR×75 次，不是真实线上游戏认证 |
| 最新全套单测 | `artifacts/ui-improvements-20261209/tests-final/ui-improvements-20261209-final.trx` | 753 通过、2 跳过、0 失败；跳过可信签名夹具缺失不能算通过 |
| 旧菜单策略对照 | `artifacts/ui-step2-long-idle-control-20261209-i/report` | 真实等待 31 秒后 retained/reused=false，首次重开 444.8242ms；不是修改前十分钟测试 |

### HeroUI Splash 与“再次准备”定向验证

逐项清单见 `splash-preload-acceptance.csv`；这是新增预加载范围，不反填原 172 项完整矩阵。

| 验证 | 实际证据 | 结论边界 |
|---|---|---|
| 主窗口/设置/终端与 Splash 最新原生检查 | `artifacts/ui-step2-ready-preparedonly-20261209-p/report/result.txt` | 主窗口双首帧门禁；确定性首帧前设置过期竞态；终端冷开/并发/20 次开关同 WebView、导航不增加；隐藏挂起、取消/销毁。主浏览器 ready 为受控注入，非真实游戏 |
| Splash DOM 与品牌 | 同上及 `splash-ready.json`、`splash-failure.json`、`splash-timeout.json`、`splash-small-timeout.json` | 真实 HWND/WebView/打包 React；注册模块 2→12、390×300 长标签滚动无横向溢出、重试焦点、退出关闭 HWND；不执行真实重启，超时为状态注入 |
| 设置与终端 | `artifacts/ui-step2-ready-settingsonly-20261209-p/report/result.txt` | 九分类、下拉落盘、模式、日志、响应式；终端接缝 0px。DOM/CDP，不认证物理拖窗/多 DPI |
| 顶部与授权过渡 | `artifacts/ui-step2-ready-motiononly-20261209-p/report/result.txt` | 同 HWND、0 inactive transitions；扫码/网页错误与取消。非真实登录 |
| Splash 前端状态与键盘 | `artifacts/ui-splash-browser-20261209-n/result.json` | 4/4：实际组件/品牌/进度、ready/failure/timeout/重试禁用、390×300 滚动/Tab/退出、深色/减少动画；无 pageerror。浏览器宿主替身 |
| 设置下拉 60 次重开 | `artifacts/ui-step2-browser-after-improvements-select-lifecycle-20261209-l` | 13/13 聚合夹具，含 60 次 select 打开/选择或 Escape/恢复焦点和多宽度；不是所有业务 select 的物理验收 |
| 十一分钟菜单保留 | `artifacts/ui-step2-long-idle-warm-20261209-j/report/result.txt`、`artifacts/ui-improvements-20261209/long-idle-summary.json` | 实际 660 秒，无 timer 加速/GC/Trim；retained/suspended/reused=true，首次重开49.47ms、中位32.45ms。旧策略对照仅31秒，不能当作匹配时长 A/B；DOM 到 HWND/DOM-ready，不是物理输入到帧 |
| x64 全套单测 | `artifacts/ui-improvements-20261209/tests-splash-terminal-n-x64/splash-terminal-20261209-n-x64.trx` | 753 通过、2 跳过、0 失败。发生在 P 最后状态门禁修改前；后续复测独立记录，不追写原文件 |
| 最终源码全套单测 | `artifacts/ui-improvements-20261209/tests-splash-final-q/splash-final-20261209-q.trx` | x64：753 通过、2 跳过、0 失败；包括 P 生命周期逻辑及 Q 诊断代码后的当前源码 |

本次保留失败：`ui-step2-splash-prepared-20261209-m` 的首帧/过期竞态已修复并定向复测；`ui-step2-final-settingsonly-20261209-o` 的 -20491px 接缝误采样揭示“预热可见不等于已显示”，产品状态发布和断言等待均已调整，P 为0px。默认 AnyCPU 全套单测命令曾在资源打包退出3，改成 `-p:Platform=x64` 后上述单测通过；不以未跑到的断言为通过。

更新独立性在 PreparedOnly 受控检查通过：隐藏 renderer 时17→68、恢复当前68、50 次同 HWND、退出取消并释放，无安装。更广生命周期 `artifacts/ui-step3-improvements-lifetime-20261209-l` 曾在前台准备时失败；`artifacts/ui-step3-ready-lifetime-20261209-p` 通过三个顶部入口及初始设置入口，但共享设置冷开入口点击后超时，完整退出未走到。超时前台为同进程设置 HWND、更新隐藏、后台72%，不能归因外部抢焦点。其测试只等待预热 HWND 的 IsVisible，点击坐标 y≈36，后续已补实际 show 完成与 elementFromPoint 命中前提；修改后的结果单列，绝不抹去这些失败。

`artifacts/ui-step3-hitchecked-lifetime-20261209-q/report/result.txt` 为加入实际 show 完成、布局稳定和命中检查后的新场，完整 `UPDATE_WINDOW_PASSED`。三轮共享设置入口、25.01 秒自然等待后同设置 HWND/WebView 挂起并恢复、设置 owner 释放不取消下载、六条 OS 系统菜单/Escape、20 次隐藏恢复、视图失败重载、隐藏完成/进度/拒绝安装重试和最后主窗口实际关闭全部完成。`exit-observation.json` 从进程外确认 clientExited/terminalValid=true、更新 HWND 不存在；Installs1 是替身主动拒绝的安装尝试，没有执行真实安装器。这是聚合场，不替代所有逐实例场景或可信安装验收。Q 对 P 只改诊断测试，不修改产品逻辑；标准 P 的性能不能被称为 Q Debug 性能。

## 性能门槛与未通过记录

本机 47.3794 GiB，仅为可比环境。固定 >=10 秒至最后样本−2秒，每轮 Private/WS 中位数、跨轮中位数；CPU 按实际区间加权。Private 增量门槛 `max(5%,30 MiB)`，单核 CPU 增量 ≤0.5 百分点，不改变预算或采样口径。WM_NULL 只代表消息泵，不是控件输入到可见帧。

| 候选/场景 | before Private | after Private | 增量 | CPU 增量 | 判定 |
|---|---:|---:|---:|---:|---|
| H 3×30 秒 | 535.6914 MiB | 669.4355 MiB | +133.7441 MiB | +2.03762 百分点 | 内存/CPU 均未通过 |
| H 1×300 秒 | 533.25 MiB | 709.9785 MiB | +176.7285 MiB | +0.25418 百分点 | 内存未通过，CPU 通过 |
| P 3×30 秒，HeroUI Splash | 535.6914 MiB | 764.0156 MiB | +228.3242 MiB | +0.17267 百分点 | 内存未通过，CPU 通过 |
| P 1×300 秒，HeroUI Splash | 533.25 MiB | 741.6680 MiB | +208.4180 MiB | -0.62908 百分点 | 内存未通过，CPU 通过 |

原始数据/摘要：`artifacts/ui-improvements-20261209/performance-h-short.json`、`performance-h-idle.json`。H 不含后来的菜单 warm 与 Splash 幂等修改，不可当成 L。额外预热 renderer/GPU 常驻成本仍是明确风险；不通过强制 GC/Trim、混用低内存 API 或放宽门槛掩盖。

P 短测数据/摘要为 `artifacts/ui-improvements-20261209/splash-p-short`、`performance-splash-p-short.json`。三轮启动夹具退出0，无进程崩溃；主窗口/设置/终端/更新准备标记均true。`startupMs` 只测主窗口内部初始化，不能当成用户完整启动耗时；`splashReadyMs` 才记录 Splash 到交接的总时间，三轮4015/4119/3983ms。Private 角色分解主要增加在 renderer/GPU；这是观察，不足以证明某个具体组件泄漏。P 是同日不同时间的串行可比环境前后测，未控制用户原有进程负载，不认证16GB。

五分钟数据/摘要为 `splash-p-idle`、`performance-splash-p-idle.json`；CPU 2.51229%→1.88321%，Private533.25→741.6680MiB，WorkingSet中位927.3125MiB（共享页可能重复计数），消息泵超时0，启动交接3985ms，无进程失败/恢复。采样期间未并行启动构建、浏览器交互或原生验收，未关闭既有用户进程。内存门槛仍未通过，不依据CPU或较低后段回收值改写判定。安装SDK `1.0.3537.50` 官方 XML 中 `MemoryUsageTargetLevel` 明确不建议和 TrySuspend/Resume 混用，故未为过门槛叠加该API。

## 尚需完成

- 最新 P 标准包内存门槛仍未通过；继续降低常驻开销，补更新阶段资源、真实输入到可见帧、16 GB 实机和真实游戏长时交互。
- HeroUI Splash 与重复准备问题的本轮定向修复已验证；不代表原始完整逐实例矩阵完成。标准候选 P 与当前产品逻辑一致，Q 只补诊断点击前提；包不是发行批准，正式输出目录保留。
- 原 172 逻辑项/299 实例键/2392 场景中未执行项目，物理键盘/拖窗/跨屏 DPI、故障恢复和无障碍。不把本轮聚合冒烟反填整张旧矩阵。
- 真实账号与验证码；Steam/GitHub 定向加速节点及授权部署方案。
- 可信产品发布者非生产 EXE/ZIP、隔离可恢复目标、UAC/占用/迁移/回滚/重启/重复交接；不以微软签名惰性字节替代产品安装证据。

`allFourGoalsComplete=false`，`releaseApproved=false`。
