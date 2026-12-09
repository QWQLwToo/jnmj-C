# 本阶段验证与证据索引

日期：2026-12-09。范围：需求与方案第1步；未进入产品实施。以下均为本会话实际核查，历史结果单独标记。

本会话交付的审批文档：`art_01M9CJ7AHK87H0SMZFMMJAA77P`，版本1；入口为 [需求、方案与验收基线](kettu://artifact/art_01M9CJ7AHK87H0SMZFMMJAA77P)。内容来自同目录PROPOSAL.md，状态待用户批准。

## 本次验证

| 检查 | 结果 | 限制 |
|---|---|---|
| 分支/主目录 | 起始HEAD均6f927facf7603af165c51d26de497673ded24012；工作分支kettu/edesktopjinnangmiaojijinnangmiaoj；交付前主目录HEAD未变 | 主目录49修改+11未跟踪；本分支只新增docs/experience-foundation-plan |
| 用户改动保留 | MAIN-WORKSPACE-BASELINE.json记录60个文件SHA-256；交付前复核60/60未变，主目录status仍60条 | 不包含Git忽略的所有历史artifacts/本地资源；Payload单独验证 |
| AGENTS | 已读主目录与本工作树根AGENTS；搜索上级和src-ui/src-csharp/docs未见其他模块AGENTS | HeroUI索引要求先读本地文档；Select/Popover/Animation完整读取 |
| Payload | 锦囊袋9897872字节，082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f；小抄351650字节，1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6；均与当前csharp-components.lock.json匹配 | 未复制/更改锁与Payload |
| 前端类型 | 主目录src-ui执行 .\node_modules\.bin\tsc.cmd --noEmit，退出0 | 未运行vite生产构建或.NET全量构建 |
| Kettu浏览器设置 | 现成interaction-fixture.html，1280宽、DPR1.5：popover与trigger同x781；选第二项回写 | fixture是开发宿主替身，无真实账号和设置落盘 |
| 窄窗设置 | 重新导航后480×683、DPR1.5，popover x32.667，y515，bottom636.600；trigger x32.667/bottom513.281；横向溢出false | 非物理DPI/多屏，动画中的尺寸未作最终稳定值认证 |
| 下拉退出疑点 | 选择后旧popover在可访问性树残留，data-entering与data-exiting同在、CSS animation running/currentTime0、pointer-events none；缩窗保留旧x781 | 不足以归因为产品缺陷，浏览器宿主调度待复核；重导航后的窄窗下拉正常 |
| Kettu浏览器Splash | 品牌加载、6模块、3/6、aria-valuenow3/max6；480×683无横向溢出 | 仅现有loading夹具；未做真实重启/故障注入 |
| 可用主机 | list_targets仅本机QWQ(win32 online)，项目主目录，Codex ready | 无远端配对，不作跨主机假设 |
| 原生窗口 | computer_list_apps及进程只读检查未见锦囊妙计客户端运行 | 未启动或操作用户真实账号客户端；后续原生复现需候选构建与隔离资料目录 |

开发夹具通过Kettu可见终端启动，命令：
`npm --prefix E:/Desktop/jinnangmiaoji/jinnangmiaoji_dev/src-ui run dev -- --port 4181 --strictPort`。
只访问隔离宿主页面，不连接账号、不安装更新。前端代码未修改。

## 核实的代码位置

主目录相对路径：

- Shell/Helpers/StartupCoordinator.cs:11：已有Add唯一ID与注册先后检查；Dependencies未保存。
- Shell/App.xaml.cs:123：已有6个模块；等待Splash FirstPaint。
- Shell/Views/StartupSplash.cs:16、:92；src-ui/src/Splash.tsx:2：HeroUI现状及原生失败兜底。
- Shell/Helpers/HeroWebSurface.cs:82、:168：通用准备占位与painted消息完成FirstPaint。
- Shell/Views/MainWindow.Diagnostics.cs:13：live tabs全局卡槽摘要。
- Shell/Views/SettingsWindow.Status.cs:70附近：终端复用全局摘要。
- Common/Diagnostics/DiagnosticLog.cs:65：全局锁内同步文件写入。
- Shell/Views/MainWindow.xaml.cs:1956：非initialize组件操作强制Accepted。
- Resources/LoginBridge/channels/steam.js:74：pending checkpoint含授权数据。
- Core/Scripting/GmStorageHost.cs:109、:171：仅正式SessionKey进入DPAPI。
- Core/Scripting/GmRequestHost.cs:156、:168：失败socket/取消候选风险，非泄漏已证结论。
- Shell/Helpers/WebViewEnvironmentManager.cs:96–110：授权profile/InPrivate controller隔离，但仍共享environment；专用代理environment尚待实现。
- Core/Services/GitHubUpdateService.cs:195、Shell/Updater/OverwriteUpdater.cs:105、Common/Installation/UpdatePackageTrust.cs：下载限制及完整性。
- Common/Diagnostics/PerformanceSampler.cs:5：原采样字段未含句柄/线程。

以上前缀均在src-csharp/Jinnangdai.*下，完整路径见PROPOSAL及源代码。行号以本次主目录快照为准；不能拿隔离工作树旧文件冒充当前源码。

## 官方研究

PROPOSAL第6节列HeroUI公开示例链接，在线页面实际显示3.2.9，与项目3.2.8区分；另读3.2.8 Select固定源码及安装d.ts。Pro Navbar/Sidebar/EmptyState/Licensing公开页面成功读取，只作公开案例与许可方向，不下载付费模板或凭据。

SteamTools固定8a4a2b32831b8e16c0d6f4ca83fafb344d955669。实际读取根LICENSE、README、ProxyMode、反代项目依赖；协议审阅同时定位代理启停、证书信任和HTTP handler。具体可追溯链接在PROPOSAL第9节。未复制GPL代码或使用其线上服务。

方案事实复核补齐六处边界：区分授权profile与代理environment；节点外层链路认证、loopback访问控制与DNS须验证，保留官方SNI的透传覆盖不可预先承诺；非幂等登录/注册请求不得由transport盲重试；秘密仅在受限授权脚本、隔离认证WebView和宿主安全服务的专用白名单通道流转；CredentialStore由渠道分支拥有；UpdatePackageTrust与BrowserProfilePolicy由启动运行分支拥有。这些是方案更正，不是产品实现。

## 历史记录的使用边界

已核对主目录现有IMPROVEMENTS-20261209.md，以及performance-splash-p-idle.json、long-idle-summary.json；前者Private533.25→741.668MiB且内存门槛未过，后者候选660秒/旧31秒，不是等时长A/B。历史753通过/2跳过、聚合原生与前端冒烟均未继承为本阶段通过。

本阶段没有完整真实登录、注册、真实游戏使用、物理键盘、混合DPI、16GB、10分钟新采样、安装或加速节点实测。PROPOSAL明确保留待验，要求实现及集成后补齐。

## 本阶段变更范围

只新增方案、主目录脏文件哈希清单和本索引；不修改主目录产品文件，不生成/覆盖正式安装输出。提交前执行git diff --cached --check，并核对暂存路径限定为docs/experience-foundation-plan。
