# 第 5 轮渠道返工｜授权条件与公开节点核验

日期：2026-12-10。工作树：`kettu/edesktopjinnangmiaojijinnangmiaoj`，评审基线 `1c825c344e07010c79f74a222b923074ef769f59`（1c825c3）。本次只新增本文件；不改产品实现、系统网络状态或正式输出。

## 独立评审要求及本次结果

第六轮评审已接受 N-1 Steam environment single-flight / close-restart owner 修复的代码复核，记录 x64 Release C# 879 项（877 通过、0 失败、2 项签名测试因缺非生产材料跳过）、VS MSBuild Shell x64 Release Rebuild 成功，以及两个 WinUI Payload 的长度和 SHA-256 与锁匹配。该评审仍明确要求 Steam 实际登录、21 条入口 L/U/R/F/O/E 共 126 个真实结果、GitHub 产品更新直连回退和网络恢复、可信签名闭环补充真实证据。

本次于 2026-12-10 13:13:17 +08:00 只读取本机进程名和对应 PID 的 TCP Listen socket。匹配名称规则 `watt|steam|jinnangdai` 得到进程 0 个、其所属监听 socket 0 个。此快照仅证明本次检查窗口没有可运行的本地 Watt/Steam/产品授权宿主；不证明全网没有公开节点，也不是登录或网络可用性测试。

没有拿到用户在安全界面提供的真实渠道测试账号/授权、获批 Steam relay 或非生产签名测试材料。因此不执行真实登录、注册、扫码、授权返回、会话恢复/刷新/登出或登录后操作；不将之前的协议夹具和单次公共下载结果记为真实通过。C01–C21 × L/U/R/F/O/E 的 126 格继续全部为待验。Steam C09/C15 真实注册/登录/handoff/使用、真实 Steam 定向转发、GitHub 产品级下载失败回退/网络恢复及可信签名安装闭环也继续待验。

## Watt 与公开 Steam 节点核查

已按用户允许寻找 Watt 对应节点或公开备用进行公开资料检查，并对照 Watt Toolkit 的官方 `ProxySettings.cs`：

- 官方源码区分“本地代理设置”(`Socks5ProxyEnable`、`Socks5ProxyPortId`) 和由使用者填写的“二级代理”IP/端口/凭据；同时也有系统代理、DNS 等设置字段。源码说明如何配置 Watt 的本地监听器或用户自有上游代理，但没有给出一个可直接由本客户端消费、且用途和数据边界可核验的公共 Steam relay 地址。
- 当前主机无匹配 Watt 进程和 listener；没有可验证的 Watt endpoint 可供本产品连接。
- 本次没有发现同时满足可核验运营方、TLS 透传、仅 Steam 官方登录/授权 HTTPS 主机、免系统代理/CA/DNS/hosts/管理员改动这些已批准边界的公开 Steam 节点。故不把搜索到的匿名代理地址当可信备用，也不拿 SteamTools 的本地监听配置冒充远端节点。

官方源码参考（本次公开核对，2026-12-10）：
https://github.com/BeyondDimension/SteamTools/blob/develop/src/BD.WTTS.Client.Plugins.Accelerator/Settings/ProxySettings.cs

## 加速范围、免责提示与现有 GitHub 备用

仓库现有 UI 源码包含“境内使用提示”、用户分别同意、默认关闭及明确范围：Steam 官方登录/授权 HTTPS 页面，以及 GitHub 客户端 Release 下载。GH-Proxy 仅接收本项目公开 Release 下载，不接 Steam、其他网页、私有仓库或 GitHub 元数据；SHA-256 必须来自直连 GitHub 官方 API，下载长度/摘要不匹配即拒绝文件。瓦特/relay 不可用时不阻塞无关窗口，按既定请求策略回到官方 HTTPS 直连。以上为源码/设置文案边界检查，不等同真实授权或生产回退验收。

前序曾对一个公开 GH-Proxy 资产做过一次 GET，字节数与 GitHub 官方摘要一致；它只证明当次数据一致，不证明产品升级流程、断网转移、网络恢复、签名信任或稳定可用性。可信签名的两个测试本轮仍因缺少非生产测试材料而跳过，不能闭合真实安装验收。

## 留给集成/最终验收的状态

| 项目 | 当前状态 | 缺少的条件/证据 |
|---|---|---|
| N-1 环境 single-flight 与关闭/重开 owner 竞态 | 代码复核通过 | 不替代真实渠道验收 |
| Steam 授权页真实登录/注册、handoff、登录后使用 | 待验 | 安全界面中的测试账号与实际宿主 |
| Steam 官方页面定向加速 | 待验 | 用户认可且范围相符的可用 relay、TLS 与失败回退证据 |
| C01–C21 的 L/U/R/F/O/E | 126 格待验 | 各入口可用账号、验证码/授权、安全 UI 与必要网络 |
| GitHub 产品下载、官方直连失败后的备用/恢复 | 待验 | 产品级下载流程与受控网络失败/恢复记录 |
| 更新包可信签名闭环 | 2 个签名用例跳过，端到端待验 | 非生产签名材料及受信验证记录 |
| A/U 生产验收缺口 | 待归属分支处理 | Release 资源趋势、冷/热启动与 `.tmp` 回收、原生多 DPI/物理键盘、设置/终端实机 |

本次没有更改评审已通过的代码修复，没有将条件快照扩大解释成全局网络结论，也没有向用户对话索取或记录账号、密码、验证码或代理凭据。系统代理、证书、权限和正式安装输出均未修改。
