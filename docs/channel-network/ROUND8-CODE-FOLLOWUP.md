# 第 8 轮渠道故障代码复核

日期：2026-12-10。分支：`kettu/edesktopjinnangmiaojijinnangmiaoj`。本轮响应用户报告的 WeGame QQ/微信、Steam 网页/扫码和 QQ 网页登录异常，并先按用户指示审阅协议代码；没有请求或读取账号秘密。

## 已查明与修改

- **Steam 网页：** 登录页由隔离 WebView2 直接加载，浏览器 TLS CONNECT 通过 `SteamWebViewConnectProxy`。该代理此前除 Steam 固定主机外，还允许 `GmRequestHost.HostAllowed` 的其它登录域名并对其直连，扩大了 Steam 页面代理范围。现收紧为 Steam 固定主机列表只可走 Steam relay；准确的 `10th-ly-login.sanguosha.com` 游戏 OAuth 回调仅走直连；QQ、WeGame、普通游戏入口和其它未列主机返回 403。TLS 仍由浏览器直接与目标端验证，代理只转发 TLS 字节。改动见 `src-csharp/Jinnangdai.Core/Services/SteamWebViewConnectProxy.cs`。
- **Steam 页面加载失败：** 现有策略在 Steam 加速未启用/relay 不可用时尝试官方地址直连；本机先前快照没有 Watt listener，且此前 `steamcommunity.com` 直连探测超时。这支持“当前网络到登录页不可达”的可能性，但不是从失败客户端事件中取得的直接因果证据。本轮没有发现获批可用的 Steam relay，也没有擅自转用当前运行的其它代理进程。真实页面仍待验。
- **QQ 网页：** openmobile 页面生成阶段和授权结果消费阶段分别受 `web requestId/generation` 与新登录请求所有权校验；两者编号不同是预期生命周期切换，不应互换。本轮静态复核没有找到可证实的请求号错配。未完成真实网页授权。
- **WeGame QQ/微信：** 两种登录共用 `union_login → get_channel_info → AnySDK `/v1/login` → 游戏 `/wegame/app/login` 的分阶段换票，微信 code 与 QQ token 分别按各自官方字段发送。现有离线用例覆盖主体字段、重试和会话恢复。本轮没有可信官方资料或真实失败响应证明固定 WeGame 应用配置错误，因此没有猜测或替换 app key/app id；要定位“凭据交换失败”需要安全界面一次真实尝试后仅提供无凭据的失败阶段/错误码。QQ/微信扫码及网页登录仍待验。
- **Steam 扫码：** 使用单独的 Steam QR API 和 `DirectedTransport`，与 Steam WebView CONNECT 使用同一受限 relay 传输；离线 state/checkpoint/换票用例通过。本轮未真实扫码。

## 回归与限制

- x64 Release 定向 `SteamWebViewConnectProxyTests`：14/14 通过，覆盖 Steam 目标隧道、OAuth 回调 direct-only、QQ/WeGame/非白名单拒绝、错误凭据/端口、传输失败脱敏。
- x64 Release `LoginProtocolTests`：1/1 通过；该单项执行整个内嵌 Node 登录协议 fixture 集。它是离线协议回归，不等于渠道登录成功。
- `git diff --check` 通过。
- 静态 WinUI Payload 与 `csharp-components.lock.json` 匹配：runtime 9,897,872 bytes / SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`；daxiaochao 351,650 bytes / SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`。未修改两项静态 Payload 或锁摘要。
- 本机 `dotnet build src-csharp/Jinnangdai.Shell/Jinnangdai.Shell.csproj -p:Platform=x64 -c Release --no-restore` 仍在 Windows App SDK `ExpandPriContent` 以 MSB4062 失败，缺 `Microsoft.Build.Packaging.Pri.Tasks.dll`。因此本轮没有启动一个由当前源代码重新构建的桌面窗口，也没有用户扫码/网页登录/真实换票结果。
- C01–C21 × L/U/R/F/O/E 的 126 格真实授权/恢复/使用结果仍待验；Steam 登录/注册/游戏 handoff、已批准加速节点、网络失败回退/恢复，以及 GitHub 产品级回退/可信签名闭环仍待验。没有把夹具、已有登录二维码或单次静态网络检查记作通过。

## 交给集成复评与后续补验

复评本轮代理白名单和 direct-only OAuth 回调例外。兼容 Windows 宿主构建通过后，在隔离客户端中由用户安全操作扫码/网页授权；只记录 provider、stage、稳定错误码、HTTP status 和域名，不记录 URL 查询、Cookie、授权码、Token 或响应正文。分别取得 WeGame QQ/微信换票失败阶段和 Steam 页面失败阶段后再针对服务端协议/网络路径修复。缺少 relay 或授权仍保持待验，不启用系统代理、DNS、hosts、证书或管理员权限。
