# 渠道协议与定向加速｜并发恢复返工结果

日期：2026-12-10。分支 `kettu/edesktopjinnangmiaojijinnangmiaoj`，基于独立评审提交 `da21160cc7ed58f81e2bf508415a5fe268e813af`。本记录只陈述 N 的生命周期修复与本轮自验；不代表完整集成、真实登录/加速或总体验收通过。

## 评审退回项与本轮处置

### N-1：Steam environment 并发恢复与退出发布竞态

- 新增生产实际使用的 `RecoverableEnvironment<T>`，Steam 授权环境的创建、失效、恢复、重开全部通过同一 gate 和 Flight。source 与 recovery task 先预留后调用异步 delegate；同一个失败 environment 的并发恢复/重开返回同一 task；所有窗口的控制器清理完成后才创建同一 profileRoot 的替代环境。
- cleanup/替代创建失败或取消时保留 retired source；显式重试或窗口重开再次执行清理，不跳过未确认的 controller retirement。迟到旧实例事件按弱引用对象身份路由，不会淘汰新实例或被错误路由到普通 Shell environment。WinUI factory/cleanup 沿调用方 dispatcher context 继续，不使用 `Task.Run`。
- 修复创建期退出窗口：create delegate 获得绑定当前 Flight 的退出回调。若 `BrowserProcessExited` 在 factory 返回、环境发布之前到达，状态机在 gate 中锁存该候选退出并拒绝发布；若发布先线性化，后续退出回调按 current 失效。迟到旧 flight 回调不污染新 flight。
- 新增 10 个生命周期用例，覆盖初次创建 single-flight、64 路并发同源故障/重开、清理失败/重试、替代创建失败/取消、同步重入、旧源迟到、发布前退出和发布后退出/重开。独立共享生命周期责任方 A 对 N-1 发布前后退出锁序复核为通过；A 的审批不包含 UI 清理异常传播（见下节）。

### UI-owned Steam controller retirement 边界

A 复核指出 UI 的 `CloseWebSheet` 目前会在异步关闭之前清空环境身份，且 catch 关闭异常后仍将 retirement task 完成为成功；因此 helper 的 cleanup-failure retry 契约不能单独证明实际 Steam WebView controller 已关闭。该路径归 U 的文件责任范围。本轮已向既有 UI 所属会话交付窄修请求，要求异常沿 Steam recovery await 传播、保留旧 environment/controller 关联并支持原 view 幂等重试；不在 N 工作树改写 U 文件，也不将其标记为已修复/已通过。下一次步骤报告之前应将 U 的提交集成并验证；如提交未交付，该项仍是阻塞的产品集成缺陷。

## 验证

- `dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -p:Platform=x64 -c Release --filter FullyQualifiedName~RecoverableEnvironmentTests`：10/10 通过。
- 完整 x64 Release 测试复跑：873 总计，871 通过，0 失败，2 跳过。两项是可信签名更新包测试，缺非生产签名材料。一次中间完整跑在无关 `V103PersistenceTests.RepeatedCacheMissesAfterCompletedDownloadsStartFreshTransfers` 上短暂失败；该项单测 1/1 通过，随后完整套件通过。结果见 `artifacts/channel-network-round5/round5-final-recheck.trx`。
- VS MSBuild x64 Shell Release 与 Debug 均通过（构建退出码 0；Release 日志 `artifacts/channel-network-round5/shell-release-final.log`，Debug 日志 `shell-debug-final.log`）。没有跳过 Windows App SDK PRI 任务。该构建未覆盖真实签名发行包。
- `git diff --check` 通过。复核主工作区 `MAIN-WORKSPACE-BASELINE.json` 记录的 60 个文件 bytes/SHA-256 全匹配，HEAD 仍为 `6f927facf7603af165c51d26de497673ded24012`；额外 dirty `version.props` 不属于基线且未改。Payload 两文件与 `csharp-components.lock.json` 的长度和摘要逐字节匹配：runtime 9,897,872 / `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`，小抄 351,650 / `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`。

## 登录与加速验收边界（N-2）

- 已实现范围沿用 `PUBLIC-ACCELERATION.md` 与 `ROUND4-RESULTS.md`：Steam 只限九个精确 Steam 官方登录/授权主机的 443/TLS；GitHub 只限本项目公开 Release 客户端下载，GitHub API 元数据仍官方直连。其他站点、Steam 游戏业务、普通 WebView、整机网络均不走该路由。
- 设置页展示境内使用声明；两个加速选项默认关闭、分别同意。Steam 只接用户自愿配置的本机 Watt SOCKS5 listener，保持官方 TLS 验证；不使用陌生公共 relay 承载登录凭据。GitHub 可选 GH-Proxy 仅用于本项目公开发行包、官方下载网络失败且已有官方 SHA-256 时，完整性失败不替换旧文件并报告失败；下载服务不可用时回官方地址直连。应用不改系统代理、DNS、hosts、证书、驱动或管理员权限。
- 当前机器没有运行中的 Watt listener，也没有获批/可用 Steam relay、真实渠道帐号/验证码或可信发行签名材料。因此 21 个入口 L/U/R/F/O/E、真实 Steam 注册/登录和登录后使用、生产 GitHub 下载端到端完整性/直连回退/网络状态恢复均继续待验。已有一次公开包 HTTP 200 与官方摘要相同仅证明当次字节一致，不等于产品流程/速度/签名/回退验收。
- SteamTools 固定提交研究、GPL-3.0 及依赖分发义务沿用 `STEP-HANDOFF.md` 和第一步方案；本轮无新增第三方依赖/代码。公开服务条款完整性和运营节点信任仍未核实，不作法律结论。
- 上轮 600 秒 Debug 报告的 P50/P95 bridge→HWND 35.81/50.50→35.05/45.64ms、Private 63.97→446.93MiB、句柄 522→5060、线程 23→318 不是本轮资源修复证据，也不是 B1/C Release 对照或 OS 输入到呈现帧数据，不能标记 10 分钟稳定验收通过。真实多 DPI、物理键盘、真实登录、加速回退/网络恢复和签名包仍需后续可用设备/服务条件。

## 交接

- 本轮没有更改系统网络/证书/权限，没有请求秘密，没有安装/执行公开下载包；没有发布、push、PR 或覆盖正式安装输出。
- 本记录不替代 12 项需求证据矩阵、集成复测、独立最终评审或用户最终验收。N-1 helper 修复经 A 只读复核通过；UI controller cleanup 项只有在 U 所属变更提交并复测后才可关闭。
