# Steam 与 GitHub 定向加速边界

日期：2026-12-10。此记录只说明当前分支实现和离线自验，不代替独立集成评审、真实账号或正式网络验收。

## 境内使用声明

设置页固定展示境内使用提示：仅在用户有权使用并符合所在地法律、网络接入管理要求及 Steam/GitHub 服务条款的网络环境下启用；此功能不提供网络访问资格，也不得用于规避适用法律或网络管理要求。

路由范围被限制为 Steam 官方登录/授权 HTTPS 页面和锦囊妙计客户端 GitHub Release 下载。Steam 游戏业务流量、其他网站、普通窗口、系统级流量和 GitHub API 元数据不走加速。应用不改 Windows 系统代理、DNS、hosts、证书、驱动或管理员设置。

## Steam 登录页面

- 生产 Steam 授权 WebView 的 CONNECT handler 调用共享 `DirectedTransport`；本分支接入用户勾选并同意声明后配置的 loopback SOCKS5 端口。该接口为通用本机 SOCKS5 兼容适配，不能仅凭命名推断 Watt Toolkit 一定提供此监听服务。
- 适配器只连接 `127.0.0.1`、SOCKS5 no-auth、CONNECT 443。本客户端不终止 TLS、不记录 Steam 凭据；WebView 与 Steam 官方站点建立 TLS，保留平台证书/SNI 校验。不能为用户外部节点行为或系统已经信任的证书背书。
- 目标仅限九个精确主机：`steamcommunity.com`、`api.steampowered.com`、`login.steampowered.com`、`store.steampowered.com`、`help.steampowered.com`、`cdn.steamstatic.com`、`community.cloudflare.steamstatic.com`、`store.cloudflare.steamstatic.com`、`shared.cloudflare.steamstatic.com`，端口仅 443。未知子域不加速；仅在 SteamAuthentication 用途生效。其他授权渠道的请求依旧走 direct-only；游戏 WebView 和普通浏览不复用授权环境。此列表仍需真实登录/注册抓取非敏感主机清单验证，未证明完整资源覆盖。
- 瓦特端口默认为 0、功能默认为关闭；仅在设置页显式启用并确认境内使用声明后创建适配器。连接失败短时退避并回到官方 TLS 直连；不能因为节点失败阻塞 UI 或其他窗口。适配器不保存代理用户名/密码，不接受远端 SOCKS 端口。
- 本机环境未安装/运行 Watt Toolkit，未拿真实账号测试其 SOCKS5 监听、节点授权流量、运营者、费用或隐私政策。因此适配器/假 SOCKS 服务测试通过不等于真实 Steam 登录、注册、扫码或登录后使用已通过。

## GitHub 客户端下载备用

- GH-Proxy 是公开第三方反向下载服务；本应用只构造本项目公开仓库 `Clarrycy/jinnangmiaoji` 的 `https://gh-proxy.org/https://github.com/Clarrycy/jinnangmiaoji/releases/download/{tag}/{asset}` URL。拒绝其他仓库、查询参数、API、Steam 和任意网页。
- 独立开关默认关闭，首次启用显示 GH-Proxy 来源、TLS 终点、可见元数据、篡改风险、范围和 SHA-256 行为，并持久记录单独同意。禁用该开关时不连接 GH-Proxy。
- GitHub Release 元数据只经官方 `api.github.com` 直连。只有用户同意、官方原始下载地址是本项目精确 Release 资产路径、初次官方下载遇网络失败，且该资产 API 元数据携带 SHA-256 时，才尝试公共备用。
- 公共服务只接收公开下载 URL 和返回包内容；不接收账户、令牌、Steam 页面、私有仓库链接或 GitHub API 请求。因为公共服务是 HTTPS 终止端，它能处理包内容且可返回错误或篡改字节。客户端只按直连 GitHub API 得到的 SHA-256 和资产长度验证；匹配前不重命名/交给安装器。校验不符删除部分文件并失败，不信任代理返回的 digest。
- 公共备用连接或服务失败后，重新从原始 GitHub 官方 Release URL 尝试一次；下载取消、文件摘要/长度不符及重定向出范围时不进行备用切换、不覆盖现有安装包。
- 不为该服务提供 SLA、文件真实性或速度保证。下列条款/隐私地址供启用前检查，本轮未取得可复核的完整条款正文，不宣称已审核其生效日期或法律适用性。本应用默认关闭并以官方 SHA-256 保护文件。仅调用远端 HTTPS URL，没有引入 GH-Proxy 代码、库或可再分发二进制；未新增其软件再分发，服务条款仍须用户核对。

官方来源：

- Watt Toolkit 上游配置源码（项目方案中锁定提交）：https://github.com/BeyondDimension/SteamTools/blob/8a4a2b32831b8e16c0d6f4ca83fafb344d955669/src/BD.WTTS.Client.Plugins.Accelerator/Settings/ProxySettings.cs
- GH-Proxy 快速入门：https://gh-proxy.com/en/docs/quick-start
- GH-Proxy 服务条款：https://gh-proxy.com/en/terms
- GH-Proxy 隐私政策：https://gh-proxy.com/en/privacy

以上来源只作为候选参考，不证明 SLA、合法适用性或独立安全审计。Watt 上游 `ProxySettings.cs` 的 SOCKS5 配置线索不能证明它是本地监听，而非上游二级代理；本机无 Watt，未核实该能力，不自动安装或调用其节点。Steam 登录未采用陌生公共代理，缺可用受信节点仍是完整内置 Steam 加速的交付缺口。

本轮从官方 GitHub API 直连取得 v1.0.4 安装包摘要，再对上述 GH-Proxy 地址执行一次真实流式 GET（不落盘、不执行）：HTTP 200，41,489,800 bytes，SHA-256 `8e49bd5f54f3bc4898f54a4d25ba1dca09c9d7471c535aa3ac32d3b70a33c54c` 与官方一致。此证据仅证明当次公开下载可用和字节一致，不代表速度提升、产品实际更新流程、签名验证、断网回退/恢复或真实账号验收。详见 `ROUND4-RESULTS.md`。
