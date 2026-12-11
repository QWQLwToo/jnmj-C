# 渠道协议与定向加速｜分支实现与自验

更新：2026-12-11。当前返工分支：`kettu/edesktopjinnangmiaojijinnangmiaoj`；初版渠道分支为 `kettu/edesktopjinnangmiaojijinnangmiaoj-login-and-acceleration`。本交接只陈述渠道/网络改动，不代替独立集成复测或最终产品验收；N-1 并发 Steam environment 恢复返工最新结果见 `ROUND5-RESULTS.md`；此前网络加速配置、同意/免责范围、候选节点与一次公开 GitHub 下载摘要核验的历史证据见 `ROUND4-RESULTS.md` 和 `PUBLIC-ACCELERATION.md`，以下保留其历史验证记录。

2026-12-11 增量修复、当前构建/扫码回归和限制见 [`ROUND9-CODE-FOLLOWUP.md`](ROUND9-CODE-FOLLOWUP.md)；该记录优先于下方历史条目中旧的免责声明/端口配置描述。

## 结果摘要

- 将既有登录行为继续保留为各官方渠道适配器，通过共享 bridge/exchange 生命周期接入；增强请求超时、取消、错误分类、会话迁移和取消后的迟到响应隔离。历史持久化格式继续接受 v1/v2，敏感官方 checkpoint 按当前用户 DPAPI 保护，损坏的旧数据不被当作成功授权。
- 增加 Web 授权状态 DTO 与请求作用域。授权 URL 准备、失败重试、取消、十分钟失效和回调均绑定 generation / requestId；取消底层 pending fetch，不能让旧回调覆盖新授权。
- 统一 GM 渠道请求、GitHub 更新下载和定向网络路由的安全运行事件；只记录固定描述、类别化错误、随机 operation ID，不保存 URL、查询参数、响应、Cookie、授权码或账号。
- 定向 TLS passthrough 的目标域名精确匹配，按用途区分 Steam 认证与 GitHub 更新，只允许 443；禁用系统代理继承、不更改系统代理/DNS/hosts/证书、不提升权限。传输 seam、失败冷却、直接连接回退和下载 SHA-256/长度校验有实现与离线回归。
- Steam 授权 WebView 的生产 CONNECT 现可选连接用户明确配置的本机 SOCKS5；GitHub 自身更新可单独选择 GH-Proxy 公共 Release 下载备用。两者默认关闭、首次使用显示统一说明；SOCKS5 路径保留 Steam TLS 验证，GH-Proxy 只接收本应用公开 Release 下载且仅在官方 API 提供 SHA-256 时尝试。用户早先报告在隔离客户端完成微信 QR 扫描，但完整授权交换/恢复/实际使用未证实；当前环境没有 Watt listener。GH-Proxy 已完成一次公开包真实 GET 与官方摘要核对，但产品回退/恢复及速度提升未验。不能标记完整渠道/加速通过。未引入 SteamTools 代码或外部二进制。实施和边界见 `CONNECT-REWORK.md` 与 `PUBLIC-ACCELERATION.md`。

## 第 9 轮当前实现与复核

- 所有扫码提供方的 `working` 会话摘要不再映射到“正在登录”；共享 HeroUI 弹窗只显示真实终态摘要，创建/等候/确认/授权交换分别由扫码状态文案表达。Kettu Browser 的九渠道隔离页均显示对应二维码弹窗，摘要节点数为 0，渲染正文不含“正在登录”；原生 focused QR smoke 也逐项通过。
- GitHub/Steam 加速使用首次统一免责声明。瓦特 SOCKS5 默认端口 8868，配置收在默认折叠的“高级连接设置”；实际启用前只对 loopback 设置端口做 SOCKS5 方法握手。当前未发现 Watt 进程或 8868 listener，所以没有真实瓦特路由验收。
- 当前重跑：Release C# 895 总计、893 通过、0 失败、2 项签名测试因非生产材料缺失跳过；前端 `npm run build` 通过；VS MSBuild Shell x64 Release Rebuild 0 警告/0 错误。真实 Steam 安全网页未在本轮构建中打开，`ValidProxyAuthenticationRequired` 尚未复测。21 个渠道入口及 GitHub/Steam 产品级下载加速、失败回退与网络恢复仍待真实账号/获批节点验收。
- 更大范围的设置 smoke 在独立菜单渲染断言处停止，不能当作完整设置验收；请按 UI 分支归属继续处理。`ROUND9-CODE-FOLLOWUP.md` 记录具体文件、命令和限制。

## 登录渠道行为对照

代码注册表含九个渠道。行为测试运行于 Node VM 假请求器，不访问真实帐号服务；“模拟通过”只说明协议状态/归属逻辑，不代表渠道真实成功。

| 渠道 | 现有授权入口/会话方向 | 本分支的回归覆盖 | 真实设备/账号验收 |
|---|---|---|---|
| QQ | QR、官方网页授权；WeGame/游戏票据；续期/恢复 | QQ URL 生成失败分类、pending 取消；回调状态约束；恢复/请求归属 | 待验 |
| 微信 | QR；WeGame/游戏票据 | 回调、授权交换、会话恢复路径 | 待验 |
| Steam | Steam QR、官方 OAuth 页面；独立 Steam checkpoint 与游戏 handoff | state/应用/账户绑定、cookie 隔离、迟到回复丢弃、保存恢复、请求取消 | 待验；Steam 社区网页登录、真实扫码、注册及实际入局均未测 |
| OPPO | QR、官方网页回调；游戏票据 | 签名、会话持久化/恢复及错误路径 | 待验 |
| Vivo | QR、官方网页/子账号；AnySDK 游戏会话 | 账号确认绑定、回调、取消、恢复 | 待验 |
| Huawei | QR、OAuth/PKCE 网页；过期时间与刷新 | state/nonce/PKCE、续期、账号不匹配、取消 | 待验 |
| Honor | QR、OAuth 网页回调；游戏子账号 | state、服务端票据校验、取消与过期/恢复 | 待验 |
| Xiaomi | QR、OAuth 网页回调；游戏会话 | 确认票据、state 单次使用、过期及重试 | 待验 |
| Bilibili | QR；官方令牌有效期/恢复 | channel 固定、恢复及退出路径 | 待验 |

方案需求中识别的 21 条入口矩阵（各入口的登录、授权返回、恢复/刷新、登出、过期、失败重试、登录后真实使用组合）仍逐项待验；微信扫码报告仅覆盖扫码动作，未据此推定授权换票或登录后使用通过。本分支没有将任何入口标成完整真实通过，也未索取账号秘密。

21 个独立产品入口按验收项逐项记录。L/U/R/F/O/E 分别指首次登录、进入大厅后的正常使用、刷新/重启恢复、过期续期、登出/服务端撤销、异常恢复。协议夹具覆盖只代表离线逻辑测试，不代表实际渠道成功；所有真实验收列均保持待验。

| ID | 产品入口 | 离线协议夹具证据 | L | U | R | F | O | E |
|---|---|---|---|---|---|---|---|---|
| C01 | 官服网页 guanfu | 无 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C02 | 4399 网页 | 无 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C03 | QQ 大厅网页 qqgame | 无；运营/能力待核 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C04 | 百度网页 baidu | 无；运营/能力待核 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C05 | 360 网页 | 无；运营/能力待核 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C06 | WeGame QQ 扫码 | QQ/WeGame 状态恢复离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C07 | WeGame 微信扫码 | WX/WeGame 状态恢复离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C08 | Bilibili 扫码 | token/恢复离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C09 | Steam 扫码 | QR/checkpoint/handoff 离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C10 | OPPO 扫码 | exchange/恢复离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C11 | 小米扫码 | exchange/恢复离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C12 | Vivo 扫码 | 确认/恢复离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C13 | 华为扫码 | OAuth/期限/恢复离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C14 | 荣耀扫码 | OAuth/恢复离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C15 | Steam 官方网页登录 | OAuth 回调状态离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C16 | QQ 官方网页登录 | URL 失败/取消离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C17 | OPPO 官方网页登录 | callback/exchange 离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C18 | Vivo 官方网页登录 | callback/exchange 离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C19 | 小米官方网页登录 | state/callback 离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C20 | 华为官方网页登录 | PKCE/state/callback 离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C21 | 荣耀官方网页登录 | state/callback 离线覆盖 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |

## 冻结的 Shell / UI 协议

安全会话消息：

```text
jnd-login-session = {
  type, slot,
  requestScope: "web" | "login",
  requestId, requestProvider,
  documentGeneration,
  session: {
    schemaVersion: 1, generation, providerId,
    phase: "idle" | "working" | "ready" | "failed",
    stage, progress: null, canCancel, canRetry, errorCode, message
  }
}
```

`documentGeneration` 必须等于当前登录文档的 `LoginHandshakeGeneration`。Web URL 准备阶段使用宿主 `ActiveWebUrlRequestId=N` 及 provider；完成回调时宿主先关闭 Web sheet，再新建 `LoginRequest=M` 并将 scope 切换为 `login/M`。因此不能把 M 错误地要求与 N 相等。接收方应同时验证 top-level frame、登录桥来源、slot、document generation、scope 对应的活跃 request/provider/generation；每个 scope 内仅接受最新 auth generation。DTO 仅白名单字段，不得承载凭据或原始异常。UI 分支已收到此契约，集成复查仍需要其消费后确认。

## 定向网络与更新包边界

- D5 批准边界：进程内、指定用途、指定精确域名的 TLS 字节转发；官方 WebView TLS/SNI/证书校验保持原样。不开系统代理、hosts/DNS、CA 注入、驱动/VPN、管理员权限，也不自动配置网络。
- Steam 加速只接受 Steam 官方登录/授权 WebView 里的十一个精确主机（完整列表在 `PUBLIC-ACCELERATION.md`）和 443，不匹配所有子域；其余获授权渠道页面仍 direct-only，游戏和普通窗口不共享授权 WebView。GitHub 元数据始终从 `api.github.com` 官方直连；TLS relay 只作用于更新客户端下载流中精确列出的官方 Release 主机，端口 443。
- 瓦特适配器只连接 loopback 用户配置端口、SOCKS5 无认证、只发起 CONNECT 443，未修改系统网络设置。瓦特节点不在线时退避后官方地址直连，请求取消不改走直连重试。
- 可选 GH-Proxy 公共备用只接受本项目公开 GitHub Release 下载 URL，不能处理 API、Steam、任意 GitHub 地址、私有仓库或带查询参数的 URL。它仅在官方下载网络失败、用户已单独同意且 GitHub API 直连提供 SHA-256 时尝试；服务返回内容按官方元数据 SHA-256 和文件长度校验，校验不符删除临时文件并失败，不把代理内容作为哈希来源。公共节点失败后重试原始官方 URL。取消、哈希/长度失败不替换旧文件；重定向重新验证协议和主机。
- `OverwriteUpdater` 将签名信任流程提供的期望 SHA-256 传给下载服务；下载服务在 staging 前比对长度（若提供）与 SHA-256。可信签名包的真实证书/分发回归仍受测试签名材料缺失而跳过。
- SteamTools 研究锁定在方案所记的 `BeyondDimension/SteamTools` 提交 `8a4a2b32831b8e16c0d6f4ca83fafb344d955669`。所读上游展示 YARP 本地反代及 DNS/hosts/系统代理/VPN/仅代理/PAC 多种路由；上游根许可 GPL-3.0。所审依赖的声明许可证包含 MIT、Apache-2.0、BSD-3-Clause、GPL/LGPL 选项；完整递归 SBOM/再分发义务未完成核实，故没有引入其包、驱动、代码或分发物。源链接与逐项研究见先前方案文档 `docs/experience-foundation-plan/PROPOSAL.md` §9。
- 用户新增同意用于按以上边界查找公开备选。Steam 凭据和授权页不送陌生公共节点；GH-Proxy 仅接收公开 Release URL/包内容。本应用默认关闭且要求从直连 GitHub API 取得 SHA-256；一次真实公开包下载摘要匹配，不证明稳定 SLA 或速度提升。未引入其代码/库；条款正文未完整核实，不能推断日期或法律结论。瓦特 `ProxySettings.cs` 的 SOCKS5 配置线索尚不能证明本地监听能力；本机未安装/运行瓦特，未确认节点运营者、授权流量、费用或监听行为。该适配不能等同完整内置 Steam 加速，真实条件缺口保留。

## 验证记录

- `dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -p:Platform=x64 --filter "FullyQualifiedName~LoginProtocolTests|FullyQualifiedName~DirectedTransportTests|FullyQualifiedName~ChannelSecureStorageTests|FullyQualifiedName~AuthSessionSnapshotTests" ...`：38/38 通过，覆盖新增 Web requestScope 及存储/请求事件测试。
- x64 全量 `Jinnangdai.Tests` 最终：790 通过、2 跳过、0 失败（792 总数）。两项跳过均为真实受信签名包测试：可信嵌入签名者拒绝/篡改与下载完整真实签名包；缺非生产签名材料。
- Node 协议 fixture 共 113/113 通过，含 3 项 Web URL 失败、取消/迟到请求和回调 requestId 测试。过程由 `LoginProtocolTests` 自动用资源包内嵌桥运行；本地临时输出留在 `artifacts/channel-network/`，无秘密。
- Kettu 浏览器打开 `http://127.0.0.1:5197` 的只读假网络 fixture：QQ Web URL 请求模拟网络失败投影为 `failed/web_login/NETWORK_ERROR`；随后 Steam Web URL 生成显示 `working/web_authorized`；取消后为 `idle`。仅有本机 loopback 页面和桥脚本两条请求，无 console errors。它没有连接外网授权、也没有验证 WebView/真实登录。
- 句柄回归经 UI 分支报告的全进程句柄差值偶发 +9 后，改为逐个断言被测 `Socket.SafeHandle.IsClosed`：221 个被取消/拒绝的连接均关闭，15 秒上限保留；用例独立 1/1 通过、全套再次 790/790 非跳过项通过。仅此结论，不推断长时进程泄漏验收完成。
- `dotnet build ...Jinnangdai.Shell.csproj -p:Platform=x64 -c Release` 的 Core、Resources 与 Vite/TypeScript 产物阶段成功，最终 Shell 打包失败：本机 Windows App SDK 1.7 的 `Microsoft.Build.Packaging.Pri.Tasks.dll` 不存在，MSB4062 `ExpandPriContent`。需在具备兼容 Windows 桌面构建工具的宿主复建。
- 返工后 x64 `Jinnangdai.Tests`：824 通过、2 跳过、0 失败；新增 `SteamWebViewConnectProxyTests` 11/11 通过。VS `MSBuild.exe` 的 x64 Debug Shell 构建通过（0 警告/错误）。直接 `dotnet build` 仍因其绑定的 Windows App SDK PRI 任务程序集缺失而停止（MSB4062）；没有跳过 PRI 任务。
- 登录/更新加速网络状态恢复、真实签名下载、安全更新替换、Steam 实际网页登录/扫码/注册/入局，真实多渠道会话、证书链、真实下载完整性均待验。自动化协议测试不等同这些验收。
- 本轮增加 GH-Proxy 精确路径/用户同意/网络失败回退/官方摘要校验夹具，及境内使用声明 UI；最终用例、构建、浏览器检查和真实公开下载结果在 `ROUND4-RESULTS.md`。Kettu 浏览器只检查开发夹具展示，不代表 Windows 设置窗口或真实节点性能验收。

## 主工作区隔离与分支归属

- 本分支只提交本工作树；未切分支、push、PR、合并主工作区或覆盖正式安装输出。
- 根据 `docs/experience-foundation-plan/MAIN-WORKSPACE-BASELINE.json` 重核主工作区 60/60 文件的 bytes + SHA-256 未变；主工作区 HEAD 仍为 `6f927facf7603af165c51d26de497673ded24012`。
- Payload 未修改。`jinnangdai.runtime.js` 为 9,897,872 bytes / SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`；`daxiaochao.user.js` 为 351,650 bytes / SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`，与根 `csharp-components.lock.json` 对应摘要完全相同。统一登录脚本是源码模块构建产物，不在锁定静态 payload 内。
- 本分支负责 `Core/Scripting/{GmRequestHost,GmStorageHost,ScriptInjector}`、`Core/Services/{DirectedTransport,GitHubUpdateService,ChannelRuntimeEvents}`、`Resources/LoginBridge/shared/{00-bootstrap,99-orchestrator}`、`Shell/Updater/OverwriteUpdater` 中仅传递预期哈希的调用点及其协议测试。共享 Common 事件实现由启动运行分支负责；UI 及 Shell 消息验证接收逻辑由 UI 分支负责。
- 合作分支提交基线：A `af367a36`（shared Common/runtime 契约）；U `67ba0d6`（消费之前协议实现的 UI 集成基线）；本 N follow-up `1e5c09deebec5e34e43631dcd14b7377007f9665`。本交接后若有新提交，以分支 HEAD 为准。

## 总体需求归属矩阵（本分支贡献）

| 需求 | 本渠道分支交付/证据 | 不宣称完成的边界 |
|---|---|---|
| 1 启动预热/模块就绪 | 无；交由启动分支 | 全项集成待验 |
| 2 页面与登录过渡 | 登录 Web 状态/请求作用域契约 | 原生视觉过渡由 UI 分支验证 |
| 3 标题栏下拉 | 无 | UI 分支 |
| 4 卡槽计数 | 无 | UI/集成 |
| 5 统一事件 | GM 请求、更新下载、路由转移安全事件适配；测试成对生命周期/脱敏 | 全 app 操作事件覆盖由 A/U 集成 |
| 6 渠道/协议/加速 | 九渠道兼容型模块协议、敏感会话迁移、请求取消/超时/恢复、Steam CONNECT/SOCKS5 接线、可选公共 Release 下载和完整性限制 | 真实 21 入口和受信 Steam 节点缺失；默认关闭；一次公开下载不等于完整加速验收 |
| 7 设置功能 | 本轮仅加速声明/开关/端口/保存失败恢复 | 其他设置和实际原生窗口交互仍由 UI/集成验证 |
| 8 十分钟性能/资源 | 单连接失败/取消 SafeHandle 断言 | 十分钟实际窗口量测由集成/最终验收 |
| 9 Splash | 无 | 启动/UI 分支 |
| 10 重复开窗/恢复 | 渠道 token/checkpoint 恢复逻辑回归 | 原生窗口重开需桌面验收 |
| 11 内存/.tmp | 无 | 启动分支 |
| 12 中枢接口 | 消费模块化渠道注册表/安全会话事件 seam；UI scope 协议 | 全局模块生命周期由启动分支 |

## 下一步交接

集成复测需先合入本提交及 A/U 最新兼容提交，在 Windows App SDK 工具齐备的真实宿主重新 Release 构建；由独立评审查阅 Socket 失败路径、Web 回调 scope 和存储迁移。真实渠道/relay 仍待账号、设备和授权服务条件，必须明确标为待验，不能以这份分支回归替代。
