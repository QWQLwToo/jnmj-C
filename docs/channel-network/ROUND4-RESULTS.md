# 渠道与定向加速｜返工结果及验收边界

日期：2026-12-10。指定分支 `kettu/edesktopjinnangmiaojijinnangmiaoj`，本轮基于 `9a1960f`。本记录交给下一步独立评审，不表示整体任务、真实渠道或完整加速验收通过。

## 对退回意见的逐项回应

| 退回事项 | 本轮处理和证据 | 未完成的真实条件 |
|---|---|---|
| 生产 Steam WebView CONNECT 未接 | 基线 `9a1960f` 已接独立授权 WebView 的 loopback CONNECT，当前补用户显式同意后的本机 SOCKS5 适配和运行配置接线；CONNECT 13 个、SOCKS5 7 个用例通过 | 无真实 Watt 服务或获批运营 relay，不能等同完整内置 Steam 加速交付；未实测注册/登录资源主机覆盖 |
| 缺可用加速服务 | 按用户新增许可找到 `gh-proxy.org` 作为本项目公开 GitHub Release 下载备用，默认关闭、单独同意、官方摘要前置；真实公开包 GET 返回 200 且长度/摘要与官方匹配 | 不选用陌生公共节点承载 Steam 登录；Watt 上游配置不证明它提供本地监听，真实能力/条款/节点仍待核实 |
| 完整性/失败回退/网络恢复 | 20 个公共下载、25 个 transport、7 个下载恢复用例通过；覆盖官方网络失败→公共备用、备用失败→原官方 URL、取消、不符摘要/长度拒绝、关闭开关防迟到提交；沿用 transport 停用时释放在用隧道 | 模拟故障不是实际节点掉线/恢复或产品更新流程验收；缺可信非生产签名包的 2 项用例仍跳过 |
| 21 个入口真实使用待验 | 保留 `STEP-HANDOFF.md` 的 C01–C21 × L/U/R/F/O/E 全部待验；完整套件内 Node 登录协议用例通过 | 没有真实账号、扫码、授权及登录后入局/使用证据；不在对话或日志索取秘密 |
| A 的 Release 资源趋势/冷热启动/.tmp | 不改本分支以外实现，明确交回 A/集成评审 | B1/C Release 长时内存/句柄/线程，冷/热启动恢复、正常/异常缓存回收仍归 A，不继承 600 秒菜单测试为完整验收 |
| Shell PRI 构建失败 | 改用本机完整 VS MSBuild x64 Release，未跳过 PRI 任务，最终 0 警告/0 错误 | 历史 `dotnet build` MSB4062 留作工具选择限制，未宣称该命令也通过；无远端兼容主机证据 |
| 用户要求境内声明/严格范围 | 设置固定境内使用声明，Watt 和公共备用分别首次确认、默认关闭；精确 Steam 主机/443 + 本项目公开 Release 路径；API 直连 | 原生设置对话框实际同意/取消、物理键盘、多 DPI 仍需宿主验收；开发夹具不替代 |

## 实现范围与安全策略

- `DirectedTransport` / `SteamWebViewConnectProxy` 共用九个精确 Steam 主机，不接受未知子域；完整清单、数据流、隐私及来源见 `PUBLIC-ACCELERATION.md`。Steam 游戏、普通窗口和其他网站不使用该 relay。其他已授权渠道仍 direct-only。
- `WattSocks5TlsRelay` 只连 `127.0.0.1` 的用户指定端口，SOCKS5 no-auth，只 CONNECT 白名单主机 443，2 秒协商期限；保留官方 TLS/SNI 验证。本客户端不解密/记录凭据，不为外部工具或已信任证书作保证。未安装 Watt、未使用其远端节点或复制其 GPL 代码。
- `GitHubUpdateService` 将元数据 direct-only 与下载 transport 分开；公共服务仅接收本仓库精确公开 Release URL，无查询、账户、令牌、私有仓库、Steam 或 API。必须有官方 API SHA-256，校验成功前不替换目标文件；取消、越界重定向、摘要/长度失败不重试、不覆盖旧包。网络失败才回原官方 URL。禁用公共备用会取消生产中的请求，逐跳/读块/最终提交再检查；每次尝试独立释放 HttpClient。
- 配置默认关闭，端口为 0；首次确认写入独立同意值。保存失败恢复已提交值，重试成功才发送运行配置通知。境内声明并非法律意见，不提供网络访问资格，不得用于规避适用法律或网络管理要求。
- 未改系统代理、DNS、hosts、证书、驱动或权限。关闭/失败后无系统设置需要恢复；进程内隧道释放/直连恢复有离线覆盖，真实网络恢复仍待验。
- SteamTools 固定提交及 GPL/依赖研究沿用方案 §9 和 `STEP-HANDOFF.md`。未引入上游库、代码或分发物；本轮远端 HTTP 服务调用不是软件再分发，服务条款仍需核对，不能替代节点信任审查。GH-Proxy 条款正文未完整取得，不宣称已核实生效日期或合规结论。

## 最终回归与构建

命令在本工作树运行；不使用正式安装输出目录：

```powershell
dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -p:Platform=x64 -c Release --logger 'trx;LogFileName=round4-final.trx' --results-directory artifacts/channel-network-round4
& 'F:\VisualStudio\Enterprise\MSBuild\Current\Bin\MSBuild.exe' src-csharp/Jinnangdai.Shell/Jinnangdai.Shell.csproj /restore /p:Platform=x64 /p:Configuration=Release /v:minimal /fl /flp:logfile=artifacts/channel-network-round4/shell-release.log
pnpm --dir src-ui build
git diff --check
```

- 全量 C#：**863 总计，861 通过、0 失败、2 跳过**。最终 TRX 开始 `2026-12-10T08:33:05.2151601+08:00`，结束 `08:33:17.4462777+08:00`。其中 `DirectedTransportTests` 25、`SteamWebViewConnectProxyTests` 13、`WattSocks5TlsRelayTests` 7、`PublicGithubReleaseMirrorTests` 20、`UpdateDownloadRecoveryTests` 7、`SettingsServiceTests` 13，均通过。Node 登录协议由 `LoginProtocolTests.AllChannelProtocolsPreserveAttemptOwnershipAndAccountBinding` 解密资源后调用，结果通过；不是外网账号测试。
- 2 跳过：`TrustedUpdateFixtureTests.DifferentTrustedEmbeddedSignerIsRejectedAndTamperingFailsClosed`、`ActualSignedDownloadReachesReadyWithRealBytesButNeverInstalls`，缺非生产签名材料。
- VS x64 Release Shell：退出 0，**0 警告、0 错误**；最后一次 5.79 秒。未跳过 PRI，未生成发行安装器。
- TypeScript/Vite：退出 0，3286 模块转换成功。`git diff --check` 通过（只有 Git 的 LF/CRLF 提示，无 whitespace error）。
- 本机原始证据：`artifacts/channel-network-round4/round4-final.trx` 1,363,027 bytes，SHA-256 `be0fc3cda643924aadd76baa8b69589fe192b4020c9f261224f50cfdf3c7558b`；`shell-release.log` 3,086,086 bytes，SHA-256 `92d776ac6056ed897f4ca31d04a9ed61b35995901294fc7da8780eb98147677a`。该目录被仓库忽略，摘要和结果本身保存在本文；Kettu 报告只提供白名单结果摘要，不分发未经审查的原始构建日志。

### 保留的失败记录

早期完整回归有 4 个旧下载夹具不使用 Release URL，已改为 Release 形式；另一次 Node stdin 管道关闭仅复跑后不再出现，未删除/弱化该测试。随后版本 848/2、860/2 的通过记录不作为最终计数。最后新增取消事件测试首次失败，是测试错误预期 `started`，共享日志将其规范化为 `accepted`；按现有契约修正断言后最终 861/2 通过。取消时公共备用结束事件遗漏已补并受此回归保护。历史 `dotnet build` PRI MSB4062 与一次 PowerShell 5.1 不支持 `Convert.ToHexString` 的辅助命令错误也未当成成功；后者改用 BitConverter。

## 真实公开下载证据

可重跑 `powershell -NoProfile -File docs/channel-network/Verify-PublicRelease.ps1`。脚本禁用系统代理继承/Cookie/重定向，直连官方 GitHub API，流式计算公共返回体 SHA-256，不保存、启动或安装包。本轮实测输出：

```json
{
  "checkedAt": "2026-12-10T08:32:10.1426082+08:00",
  "metadataUrl": "https://api.github.com/repos/Clarrycy/jinnangmiaoji/releases/tags/v1.0.4",
  "officialUrl": "https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1.0.4/Jinnangdai_Setup_v1.0.4.exe",
  "gatewayHost": "gh-proxy.org",
  "httpStatus": 200,
  "bytes": 41489800,
  "expectedBytes": 41489800,
  "sha256": "8e49bd5f54f3bc4898f54a4d25ba1dca09c9d7471c535aa3ac32d3b70a33c54c",
  "officialSha256": "8e49bd5f54f3bc4898f54a4d25ba1dca09c9d7471c535aa3ac32d3b70a33c54c",
  "matched": true,
  "savedOrExecutedInstaller": false
}
```

只证明当次公开下载连通及字节一致；无官方完整下载对照计时，不宣称速度提升，不代表产品内更新全流程、签名、真实断网恢复通过。

## Kettu 浏览器检查

实际打开 `http://127.0.0.1:5173/interaction-fixture.html?surface=settings`（最初误开的 `/dev/fixture.html` 不是证据），390×844 窄窗截图和 DOM 检查：境内声明可读，端口 0，Watt 与 GH-Proxy 两个开关均 false，`document.documentElement.scrollWidth > innerWidth` 为 false；console 无 error，只有 Vite/React 开发提示。该页面仅展示 fixture，未访问账号或安装更新。生产设置的控件 AutomationProperties 名称已补；本轮没有原生窗口同意/取消、多 DPI 或物理输入验收。临时 dev server 和构建终端已关闭。

## 文件责任及隔离

- N 拥有本轮网络实现及相关测试。共享 `CoreApp.cs` 仅增加运行配置订阅/初始接线（11 行），`ShellSettings.cs` 仅增加 5 个非敏感配置字段；`SettingsService.cs` 的持久化/重试通知、`SettingsWindow.xaml.cs` 加速声明卡、开发 fixture 是本轮最小交叉接线，须由 A/U 集成评审确认，不宣称其已审核。未改共享事件 sink、Splash、全局窗口或 A 的缓存策略。
- 本轮只提交指定工作树，不切分支/push/PR/发布/覆盖正式输出；安全整合回主工作区交后续步骤。主工作区基线 60/60 文件 bytes/SHA-256 未变，HEAD 仍 `6f927facf7603af165c51d26de497673ded24012`；当前额外脏路径 `version.props` 单列，未包含在原 60 文件证明，也未写入。
- 根锁和 Payload 未改，runtime 为 9,897,872 bytes / `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`；小抄为 351,650 bytes / `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`，二者 bytes/SHA-256 均与 `csharp-components.lock.json` 匹配。
- 未建立可用跨主机或远程 Windows 验收条件，未迁移秘密。本次是分支实现和自验交接，不申请发布，不把构建产物作为正式 deliverable。
