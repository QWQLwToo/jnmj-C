# 渠道协议与定向加速｜并发恢复返工结果

日期：2026-12-10。分支 `kettu/edesktopjinnangmiaojijinnangmiaoj`，基于独立评审提交 `da21160cc7ed58f81e2bf508415a5fe268e813af`。本记录只陈述 N 的生命周期修复与本轮自验；不代表完整集成、真实登录/加速或总体验收通过。

## 评审退回项与本轮处置

### N-1：Steam environment 并发恢复与退出发布竞态

- 新增生产实际使用的 `RecoverableEnvironment<T>`，Steam 授权环境的创建、失效、恢复、重开全部通过同一 gate 和 Flight。source 与 recovery task 先预留后调用异步 delegate；同一个失败 environment 的并发恢复/重开返回同一 task；所有窗口的控制器清理完成后才创建同一 profileRoot 的替代环境。
- cleanup/替代创建失败或取消时保留 retired source；显式重试或窗口重开再次执行清理，不跳过未确认的 controller retirement。迟到旧实例事件按弱引用对象身份路由，不会淘汰新实例或被错误路由到普通 Shell environment。WinUI factory/cleanup 沿调用方 dispatcher context 继续，不使用 `Task.Run`。
- 修复创建期退出窗口：create delegate 获得绑定当前 Flight 的退出回调。若 `BrowserProcessExited` 在 factory 返回、环境发布之前到达，状态机在 gate 中锁存该候选退出并拒绝发布；若发布先线性化，后续退出回调按 current 失效。迟到旧 flight 回调不污染新 flight。
- 新增 10 个生命周期用例，覆盖初次创建 single-flight、64 路并发同源故障/重开、清理失败/重试、替代创建失败/取消、同步重入、旧源迟到、发布前退出和发布后退出/重开。独立共享生命周期责任方 A 对 N-1 发布前后退出锁序复核为通过；A 的审批不包含 UI 清理异常传播（见下节）。

### UI-owned Steam controller retirement 边界

A 首轮复核指出 UI `CloseWebSheet` 会在异步关闭之前清空环境身份，且吞掉关闭异常。U 分支修复提交 `d238c645d8bda0648367d17b59c2f12f1166a2e1` 已集成至 N。新 `RetryableRetirement` 保留旧 environment/view 身份和逐步清理进度，失败时 retirement task fault；失败步骤可重试、不重复已完成步骤；恢复/重开等待或重试原 retirement。Steam `BrowserProcessExited` 直接进入环境恢复，避免 manager recovery 前进行不带 source 保留的普通关闭。

A 随后发现普通关窗已取得 owner、Dispatcher 回调尚未执行时，重启可能抢先进入并让上层过早退出进程。U 提交 `f9c2c7144f7b9ec7f1a42ea243c82bb25933c3a7`，N 合入为 `6d2af95`：重启请求发现现有 owner 后释放关窗 gate 并等待 owner；owner 成功后复用 `NativeCloseReady` 不重复关闭，owner 失败后取得新 token 接管并重试。两条确定性回归覆盖“owner 成功等待”和“owner 失败后接管”，并断言退役/关闭调用次数。A 对 `6d2af95` 的只读复核通过：`ClientRestart.ShutdownCoreAsync` 等待每个窗口关闭完成后才调用 `Application.Current.Exit()`。测试模拟已取 owner、Dispatcher 回调未执行的共享状态，没有启动真实 WinUI Dispatcher。

## 验证

- 本轮复跑 `dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -p:Platform=x64 -c Release --filter FullyQualifiedName~BrowserLifecycleRegressionTests`：20/20 通过；合入 N-1 后完整 x64 Release suite：879 总计、877 通过、0 失败、2 跳过。跳过的两项可信签名更新包测试因缺少非生产签名材料；它们不计作通过。
- 本轮用完整 Visual Studio MSBuild x64 Shell Release 与 Debug 构建均退出码 0，通过 Windows App SDK PRI 任务；不覆盖真实签名发行包。
- `git diff --check` 通过。主工作区 `MAIN-WORKSPACE-BASELINE.json` 60 个文件 bytes/SHA-256 及 HEAD `6f927facf7603af165c51d26de497673ded24012` 已在本返工此前复核未变；本轮未访问/修改主目录。当前 Payload 与 `csharp-components.lock.json` 的长度和摘要匹配：runtime 9,897,872 / `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`，小抄 351,650 / `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`。

## 登录与加速验收边界（N-2）

- 已实现范围沿用 `PUBLIC-ACCELERATION.md` 与 `ROUND4-RESULTS.md`：Steam 只限九个精确 Steam 官方登录/授权主机的 443/TLS；GitHub 只限本项目公开 Release 客户端下载，GitHub API 元数据仍官方直连。其他站点、Steam 游戏业务、普通 WebView、整机网络均不走该路由。
- 设置页展示境内使用声明；两个加速选项默认关闭、分别同意。Steam 只接用户自愿配置的本机 Watt SOCKS5 listener，保持官方 TLS 验证；不使用陌生公共 relay 承载登录凭据。GitHub 可选 GH-Proxy 仅用于本项目公开发行包、官方下载网络失败且已有官方 SHA-256 时，完整性失败不替换旧文件并报告失败；下载服务不可用时回官方地址直连。应用不改系统代理、DNS、hosts、证书、驱动或管理员权限。
- 当前机器没有运行中的 Watt listener，也没有获批/可用 Steam relay、真实渠道帐号/验证码或可信发行签名材料。因此 21 个入口 L/U/R/F/O/E、真实 Steam 注册/登录和登录后使用、生产 GitHub 下载端到端完整性/直连回退/网络状态恢复均继续待验。已有一次公开包 HTTP 200 与官方摘要相同仅证明当次字节一致，不等于产品流程/速度/签名/回退验收。
- SteamTools 固定提交研究、GPL-3.0 及依赖分发义务沿用 `STEP-HANDOFF.md` 和第一步方案；本轮无新增第三方依赖/代码。用户补充同意寻找公开加速备用后，复核到 GH-Proxy 只作为本项目 GitHub Release 下载的公开备用，不接收 Steam 登录/授权流量。未找到可核验、可信且获批的 Steam 公共 TLS 透传节点；不把公开 SOCKS 列表或未经核验的运营节点接入授权页面。Watt 本地 SOCKS 适配仍保留，但当前没有 listener；公开服务条款和节点运营者信任边界仍需启用者核对，不作法律结论。
- 上轮 600 秒 Debug 报告的 P50/P95 bridge→HWND 35.81/50.50→35.05/45.64ms、Private 63.97→446.93MiB、句柄 522→5060、线程 23→318 不是本轮资源修复证据，也不是 B1/C Release 对照或 OS 输入到呈现帧数据，不能标记 10 分钟稳定验收通过。真实多 DPI、物理键盘、真实登录、加速回退/网络恢复和签名包仍需后续可用设备/服务条件。

## 交接

- 本轮没有更改系统网络/证书/权限，没有请求秘密，没有安装/执行公开下载包；没有发布、push、PR 或覆盖正式安装输出。
- 本记录不替代 12 项需求证据矩阵、集成复测、最终独立评审或用户最终验收。A 已复核 Steam environment 发布竞态及关窗/重启 request-state 并发竞态；登录/下载真实链路、可用 Steam relay、21 入口、Steam/GitHub 生产加速回退/网络恢复、多 DPI/物理输入、B1/C Release 资源趋势、真实冷/热启动与 `.tmp` 退出清理仍按整体验收流程待验。
