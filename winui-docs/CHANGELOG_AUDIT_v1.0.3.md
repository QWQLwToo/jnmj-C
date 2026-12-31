# v1.0.3 用户更新日志核对表

**定稿日期**：2026-11-29（America/Los_Angeles）  
**对象**：[用户更新日志](RELEASE_v1.0.3.md)；版本仍为未发布的 1.0.3。文案定稿不等于发布验收全部通过。

2026-11-29 已补齐安装器依赖检测、下载与等待问题的用户说明；新候选的构建、599 项测试和指纹见 [安装器修复报告](../artifacts/installer-repair-20261129/installer-repair-report.md)。本表末尾“证据与产物”保留的是 2026-11-28 文案核验结论，不代表新候选的完整运行验收。

以用户指定的 [GitHub v1.0.2 正式发布说明](https://github.com/Clarrycy/jinnangmiaoji/releases/tag/v1.0.2) 为公开基线，结合 [本地 v1.0.2 验证记录](RELEASE_v1.0.2.md)、当前源码、各阶段报告和最近完整构建日志交叉核对。本地未取回可用的 v1.0.2 标签，因此这里是功能与行为对照，不声称完成两个干净 Git 标签之间的逐行差异审计。远程 v1.0.2 Release 已确认存在，不将本地标签缺失写成远程版本不存在。

用户更新日志增加 v1.0.1 / v1.0.2 / v1.0.3 三版本对比表。v1.0.1 列仅使用正式 v1.0.2 正文中的回顾，不补造早期版本行为；「未单列」仅表示发布说明没有单独记载，不推断旧版没有功能。正文只讲用户可见行为，不列源码行数、修改文件清单、构建日志或包指纹；这些证据只放在本表和验证记录中。当前软件仍使用 C# / WinUI 3 / WebView2，不引入 React，不改造游戏本身的视觉界面。

公开基线的 Release API 元数据与原正文分别保存在 `artifacts/changelog-final-20261128/github-v1.0.2-release.json`、`github-v1.0.2-release-body.md`，用于核对来源，不改写历史发布说明。

## 已有能力与本次增量

| v1.0.2 已有能力 | 1.0.3 的实际增量与文案处理 |
| --- | --- |
| 错峰加载、当前标签优先 | 补齐取消 / 禁用竞争、过期工作检查；写为完善，不写成首次新增。 |
| GPU 开关、后台延迟 5 秒低内存目标、后台在线 | 保留设置；补齐生命周期和兼容启动，不把后台低内存策略再次列为新功能。 |
| 公共资源与脚本共享 | 单共享浏览器环境、独立账号 Profile；脚本包和资源缓存加上容量预算，缓存未命中直通浏览器。 |
| 五分钟两次自动恢复、故障诊断 | 统一环境恢复、帧销毁修复、安全重试、启动恢复页、按会话诊断。 |
| 设置分组和运行版本展示 | 全局主题重做、页面复用、列表虚拟化、实际版本与昵称回报修复、右下角通知。 |
| 游戏缩放、已有动态背景兼容 | 修正输入框定位和坐标协作；新增的是用户本地图片 / 视频背景，不是首次支持所有动态背景。 |
| 加密资源 DLL、语言资源合并、发布清单、中文包名及英文兼容附件 | 延续原格式；本次补齐新页面发布资源、长路径规避、严格构建与目录占用检查。 |
| 稳定版 / Beta / Dev 独立更新 | 沿用原规则，不列为新功能，不创建 Release 或标签。 |

## 历史需求与最终行为逐项核对

“已实现”指源码存在对应行为；原生、生产账号及长测的验证范围以 [验证记录](VALIDATION_v1.0.3.md) 为准，不由本表推定通过。

| 需求 / 修复 | 最终行为与状态 | 核对依据 |
| --- | --- | --- |
| 全局 HeroUI 风格、暖灰金色、三种主题 | 已实现；统一外观，旧 Classic 配置规范化；主题切换保留当前页面。 | `Common/Presentation/HeroThemeTokens.cs`、`Shell/Helpers/AppThemeService.cs`、[主题报告](../artifacts/heroui-performance/IMPLEMENTATION.md) |
| 设置页卡片、懒加载与虚拟列表 | 已实现；页面复用，输入与滚动位置保留，账号与自定义插件列表虚拟化。 | `Shell/Views/SettingsWindow*.cs`、`VirtualSettingsList.cs` |
| 单行顶栏、槽位 / 标签 / 加号 / 字体错位 | 已实现；常规字号按 48 / 36 / 32 DIP 高度层级居中，允许字体放大；原生标签行为保留。 | `Shell/Views/MainWindow.xaml`、`MainWindow.xaml.cs`、[顶栏报告](../artifacts/native-stability/STABILITY-REPORT-2026-11-27.md) |
| 当前渠道入口与窄窗口 | 已实现；独立渠道箭头；低于 640 DIP 收纳辅助导航。 | 同上；用户文案不要求读者理解尺寸令牌。 |
| 快速换服重复提交 | 已实现；选择不提交，一次按钮操作只走一条通知路径。 | `Shell/Views/SettingsWindow.xaml.cs`、`Helpers/SettingsSmoke.cs` |
| 移除红框、扩大游戏区域 | 已实现；移除子页面至少 44 DIP 常驻栏，返回与关闭由主工具栏 / 更多菜单承接。 | [游戏空间说明](../artifacts/v103-game-space/游戏空间调整说明.md) |
| 异常弹独立网页窗口 | 已实现；最终方案是标签内受管理页面，保留授权、opener、命名复用和关闭句柄。 | `Shell/Helpers/BrowserPopupManager.cs`、[渠道页面报告](../artifacts/v103-repair/渠道子页面修复报告-2026-11-27.md) |
| 当前运行版本获取失败 | 已实现；按文档归属显示当前标签与全部在线标签；缓存版本不冒充实际运行版本。 | `Core/Services/BuiltInPluginUpdateService.cs`、[设置修复报告](../artifacts/settings-fix-20261128/report.md) |
| 标签、凭据和设置昵称缺失 | 已实现；根标签身份关联、跨层回报、凭据事件刷新，空昵称 / 不同 UID 不覆盖。 | `Shell/Views/MainWindow.xaml.cs`、`Core/Security/CredentialStore.cs`、同上报告 |
| 设置页其他遗漏问题 | 已实现；缓存页面同步设置、过期更新结果丢弃、保存失败重试、闭窗取消与退订。 | `SettingsWindow.Appearance.cs`、`SettingsDataRegressionTests.cs` |
| 左下试剂瓶实验性入口 | 已实现；使用导航 FooterMenuItems，与「游戏显示」区分。 | `Shell/Views/SettingsWindow.xaml.cs` |
| 自定义背景导入、图片 / 视频限制 | 已实现；图片 50,000,000 字节，视频 300,000,000 字节；图片归一化，视频不转码，系统解码验证。 | `Core/Caching/BackgroundMediaStore.cs`、`Shell/Helpers/BackgroundMediaProbe.cs` |
| 游戏切换背景第二项 | 已实现；随机之后固定插入自定义；保存不强制选中，多账号共享素材与选择。 | `Core/Scripting/BackgroundBridgeScript.cs`、`BattleBackground.js`、[选择器报告](../artifacts/background-feature-20261128/selector-report.md) |
| 背景缩略图、视频封面、选择无效 | 已实现；真实游戏图像类型适配、独立封面纹理、无 Laya.Video 时的视频帧上传、官方场景重建后挂载。 | `Core/Scripting/BattleBackground.js`、[全渠道修复报告](../artifacts/background-feature-20261128/channel-background-repair-report.md) |
| 多层跨域背景加载失败 | 已实现；导航前登记控制器专属媒体映射，按文档 / 素材租约发布；不公开用户数据目录。 | `Core/Caching/BackgroundMediaPublisher.cs`、`Shell/Views/MainWindow.Background.cs`、同上报告 |
| 背景失败、后台暂停与关闭释放 | 已实现；保留旧画面、丢弃过期结果、后台暂停视频，清理媒体、纹理、任务与租约。 | `BattleBackground.js`、`BattleBackgroundLifecycleTests.cs` |
| 实验性页面布局不好 | 已实现；预览、依赖提示、卡片操作、状态详情、窄窗纵向布局。 | `Shell/Views/SettingsWindow.Experiments.cs`、`BackgroundMediaLayout.cs` |
| 成功提示在滚动区底部不可见 | 已实现；根层右下通知，最多三条，焦点 / 指针暂停、重复合并、关闭释放。 | `Shell/Views/SettingsNotifications.cs`、`Common/Presentation/SettingsToastQueue.cs` |
| 移除内置组件及市场目录区域 | 已实现；只移除设置页两个区域；市场后端、游戏内市场及背景依赖入口保留，版本见更新页。 | `Shell/Views/SettingsWindow.Plugins.cs` |
| 安装入口默认展开、允许折叠 | 已实现；页面复用期间保留本窗口手动折叠及输入；不宣称跨重启持久化折叠。 | 同上 |
| 自助观星双启动及修复后锦囊袋不加载 | 已实现；仅真实游戏文档启动组件，可信顶层轻量协调面板；移除旧粘滞启动锁，保留组件自身单文档防重。 | `Core/Scripting/RuntimeFrameCoordinatorScript.cs`、[全渠道报告](../artifacts/background-feature-20261128/channel-background-repair-report.md) |
| 官服、4399、QQ 大厅、百度、360 | 五渠道顶层 / 嵌套面板、观星和媒体链路有 40 项双运行时隔离验证；真实账号登录未验收。 | `all-channels-current.json`、`all-channels-stable.json`，均位于 `artifacts/background-feature-20261128/`。 |
| 市场插件丢失、旧记录覆盖卸载 | 已实现；独立清单、备份、共享安装状态与显式卸载优先。旧标记仅在可读时迁移，不保证旧浏览器数据库转入新 Profile。 | `Core/Plugins/MarketplaceInstallStore.cs`、旧版验证记录 |
| 自定义插件安装、更新与运行状态 | 已实现；JS / user.js 匹配、执行时机、依赖准备、权限提示、单文档防重；变更由用户选择标签重载。 | `Core/Plugins/PluginStore.cs`、`Core/Scripting/ScriptInjector.cs`、`SettingsWindow.Plugins.cs` |
| GM 监听、开页与异常兼容 | 已实现；账号 / 插件隔离，受管理开页与关闭句柄，文档销毁释放监听；存储初始化与不可变脚本分离。 | `Core/Scripting/GmStorageHost.cs`、`ScriptInjector.cs`、`GmAndPluginTests.cs` |
| 外部登录脚本任务堆积 | 已实现；仅匹配 1.4.9 版本和故障代码形态的轮询合并；不修改用户脚本文件。 | `Core/Scripting/CustomPluginCompatibilityPolicy.cs`、[脚本稳定性报告](../artifacts/native-stability/STABILITY-REPORT-2026-11-27.md) |
| iframe Destroyed 原生崩溃 | 已实现；统一帧注册、失效对象不再原生注销、嵌套清理与重复销毁幂等。已确认路径曾在旧包复现并有修复阶段回归。 | `Core/Services/FrameLifetimeContext.cs`、`Tests/FrameLifetimeTests.cs`、[转储与回归报告](../artifacts/v103-frame-repair/1.0.3原生崩溃修复与验证报告.md) |
| 过期回调、导航 / 重建 / 关闭竞争 | 已实现；视图与文档代次检查、UI 调度串行入口、取消并按序关闭一次控制器。 | `Core/Services/ViewLifetimeContext.cs`、`Shell/Views/MainWindow.xaml.cs` |
| 共享环境与账号隔离迁移 | 已实现；应用级共享环境，持久化 `slot-{slot}`，旧容器不复制数据库、不删除。每次网页登录使用独立临时授权 Profile，替代早期固定 login-sheet 方案。 | `Shell/Helpers/WebViewEnvironmentManager.cs`、`Core/Services/BrowserProfilePolicy.cs`、`AuthorizationAttempt.cs` |
| 共享环境恢复、安全重试 | 已实现；单次协调重建；五分钟两次自动恢复沿用，超限可诊断 / 安全重试；仅影响当前标签。 | `WebViewEnvironmentManager.cs`、`TabRecoveryPolicy.cs`、`MainWindow.xaml.cs` |
| 异常启动托底 | 已实现；异常后兼容启动，兼容再次失败进入恢复页；临时关闭 GPU / 外部脚本，原配置保留。 | `Common/Runtime/ClientRunState.cs`、`Shell/Views/RecoveryWindow.cs` |
| 最大化、布局、单实例激活卡住 | 已实现；合并尺寸更新、可取消内存任务、激活超时停止同步等待。历史并发窗口 3–4 秒停顿仍待归因，不写为全部卡顿已修好。 | `MainWindow.xaml.cs`、`Helpers/PrimaryInstanceCoordinator.cs`、帧修复报告 |
| 资源缓存与多开占用 | 已实现；脚本 LRU 最多 16 包 / 96 MiB，校验记录最多 512 条，公共磁盘缓存维护预算 512 MiB；私有请求直通。 | `Core/Caching/ScriptBundleCache.cs`、`SharedAssetCache.cs`、`BrowserRequestFilters.cs` |
| 临时流 sync-async 测试失败 | 已实现；混合释放清理竞争修复，只清理所属文件；相关测试纳入回归。 | `Tests/TemporaryAssetStreamTests.cs`、脚本稳定性报告、选择器阶段重复测试记录 |
| 游戏输入框与皮肤点击协调 | 已实现客户端定位、坐标与监听修正；真实武将动作、语音与具体游戏界面仍待验收。 | `Core/Scripting/GameViewportScript.cs`、历史输入定位验证 |
| F01 / F03：多进程槽位及所选凭据 | 已实现单实例协调、槽位保护与精确账号查询。 | `PrimaryInstanceCoordinator.cs`、`SettingsService.cs`、`Tests/LogicAuditRepairTests.cs` |
| F02 / F08：旧授权会话及授权页恢复 | 已实现每次授权隔离与视图恢复协调，过期授权丢弃。 | `AuthorizationAttempt.cs`、`WebViewEnvironmentManager.cs`、`MainWindow.xaml.cs` |
| F04 / F05：待应用插件授权及调度竞争 | 已实现按文档保留执行快照，变更待重载；取消 / 禁用不会丢失等待完成通知。 | `MainWindow.xaml.cs`、`TabWorkScheduler.cs`、`LogicAuditRepairTests.cs` |
| F06 / F09：损坏配置与 GM 数据 | 已实现备份恢复、保留损坏原件、失败写入不污染有效缓存；无法恢复时拒绝覆盖。 | `Common/Storage/DurableJsonFile.cs`、`SettingsService.cs`、`GmStorageHost.cs`、同上测试 |
| F07 / F10：关闭确认与静音默认值 | 已实现多标签窗口关闭确认；静音默认值不修改现有标签。 | `MainWindow.xaml.cs` |
| 正常更新、重启、诊断 | 已实现正常退出状态、按会话导出、版本 / 运行时 / GPU / 窗口 / 崩溃签名关联及性能采样。 | `Helpers/ClientRestart.cs`、`Common/Diagnostics/`、`ClientRunState.cs` |
| 长路径启动、严格构建与新资源打包 | 已实现运行缓存路径约束、显式开发回退、目录占用检查、编译 / 安装器警告阻断及新 XBF 入包。 | `Common/Security/RuntimeCachePreparer.cs`、`build-csharp.ps1`、渠道页面报告与历史构建报告 |
| WPF 安装界面与 R01 卸载归属 | WPF 界面已统一主题；WPF 卸载按归属清单处理。当前 Setup 包实际由 Inno Setup 生成，不在用户日志中宣称该包全面换肤。 | `Installer/MainWindow.xaml`、`Installer/Services/InstallEngine.cs`、`Common/Installation/OwnedFileUninstaller.cs`、`installer/setup.iss` |
| 安装缺少 .NET / WebView2、最后一步卡住 | 原生维护助手不依赖 .NET 启动；检测并复用运行环境，缺失经确认后下载并打开微软官方向导，重新检测；维护、下载和校验均设超时，独立会话日志。 | `SetupHost/`、`Common/Installation/InstallerMaintenance.cs`、`installer/prerequisites.iss`；[安装器修复报告](../artifacts/installer-repair-20261129/installer-repair-report.md) |
| 区分内置 WebView2 与 SDK / Loader | 统一发布清单声明、完整性及 x64 检查；当前包无完整内置运行时，复用系统。安装、启动与实际浏览器宿主使用相同的内置路径选择规则；不新增运行时捆绑。 | `Common/Runtime/WebViewRuntimeSelection.cs`、`Launcher/RuntimeDiscovery.cs`、`Common/Runtime/ClientLaunchContext.cs` |

表中 `Common/`、`Core/`、`Shell/`、`Tests/`、`Installer/` 分别指 `src-csharp/Jinnangdai.Common/`、`Jinnangdai.Core/`、`Jinnangdai.Shell/`、`Jinnangdai.Tests/`、`Jinnangdai.Installer/`。

## 已清理的旧文案冲突

- 删除「经典与 HeroUI 双风格」「安装入口默认收起」「设置页仍有市场插件目录」等已被后续实现替代的表述。
- 删除通过设置页已移除入口卸载市场插件的说明，改为游戏内市场；保留背景依赖入口与组件版本页。
- 不再宣传独立原生弹窗、固定登录授权 Profile、旧圆点入口或旧请求拦截媒体方案为当前实现。
- 区分已保存插件清单与仅在旧 Chromium 目录内的状态，不承诺在禁止复制内部数据库的同时无损搬迁全部浏览器会话。
- 各阶段测试数分别记录，不累加不同轮次；安装器修复后的当前测试与包指纹以验证记录顶部为准，558 项及早期结果只归属原阶段。
- 早期合成负载的内存降幅、启动时间及旧包长测不写成当前包或真实游戏的通用收益。
- 不把「实现了修复」「隔离用例通过」「生产端到端验收通过」混为同一状态，也不把文案定稿写成软件已正式发布。
- 已将原候选「更新就绪提醒」中实际落地的版本 / 待重载显示与选标签应用从候选表移出，避免与正式更新日志相互冲突。

## 文案核对发现的包指纹差异

最近全渠道报告绑定的包与当前 `installer_output/` 同名文件不一致。该证据文件列出的源码 / 夹具等仍匹配，发生差异的五项为客户端 DLL、资源 DLL、发布清单及两个发布包；不根据文件时间或同一版本号推断它们属于同一已验证构建。

本次另外运行了无界面的文件验证脚本：当前分发目录、实际 ZIP 清单及哈希、未知源码阻断、英文兼容附件一致性通过。当前目录未找到 v1.0.2 ZIP，因此本次覆盖模拟没有执行；历史候选的覆盖模拟通过仍只属于原记录。详见 [当前核验记录](VALIDATION_v1.0.3.md) 与 `artifacts/changelog-final-20261128/`。没有为了文案核对启动窗口、安装软件、登录账号或重新生成发布包。

## 不计入已完成功能或已通过验收

- `FEATURE_IDEAS_v1.0.3.md` 中未实施的修复向导、插件方案备份、账号工作区、缓存空间管理、后台事件提醒等候选功能。
- 真实账号全渠道登录、完整牌局背景、皮肤与语音、PVE 连续 20 次，以及真实双开 / 四开 8 小时。
- 当前精确发布包的全部 iframe / 渠道页面循环、故障注入、三主题五档宽度四档 DPI、最大化 / F11 与双运行时 20 / 30 分钟矩阵。
- 并发窗口停顿的完整归因、持续内存增长的长期排除，以及当前包 Private Bytes 降低至少 20% / 启动增幅不超过 15% 的同机验收。
- 实际安装、安装器覆盖升级与卸载、干净目标系统验证，以及未发布 Release 的真实在线更新链路。

以上限制均在用户日志或验证记录明确保留。当前任务完成的是更新日志定稿与一致性核对，不据此关闭上述软件验收项。
