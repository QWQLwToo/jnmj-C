# 客户端优化与回归范围梳理

日期为 2026-12-12。本记录来自主工作区和 kettu/windows 工作树的只读检查，用于后续修复和回归复用。

## 工作区和改动保护

主工作区为 E:/Desktop/jinnangmiaoji/jinnangmiaoji_dev，当前基线提交为 f4fe448。主工作区已有 22 个被修改或新建的源码、测试、设置页和启动文件，其中 version.props 同时有暂存与未暂存改动。已记录原始状态，未编辑、还原、暂存或提交主工作区内容。

当前步骤的工作树是干净的 kettu/windows 分支，基线也为 f4fe448。本记录只提交到当前分支。最终整合时需从主工作区现状开始核对工作树的提交，避免覆盖那里的本地改动。

## 插件坐标复现

附件是 C:/Users/24670/Downloads/landlord-true-score-v1.1.40.user.js，文件为 272,425 字节，SHA-256 为 6C14584C2F9170F8554DF6145FB22B95EDA1BDBDF1F1EB1BCE93E2F7592B4F68。脚本支持神杀网 PC 页，在浮动控件上注册 Pointer Events，使用 clientX 起始位置和 setPointerCapture 跟踪移动。宿主在 ScriptInjector 及自定义插件注入链处理插件，与单脚本逻辑分离。

后续复现时保留相同脚本和页面记录。分别拖动浮动按钮、打开面板标题栏和角点，在拖动前后点按面板开关、设置开关和普通游戏控件，检查指针落点、移动方向和控件事件是否对应可见位置。记录操作系统显示缩放、游戏内容缩放、窗口状态、WebView 可用尺寸和输入设备。用当前宿主与一份未修改的上游脚本各重复一次，判断是否由宿主坐标映射产生差异。

回归矩阵包含项目支持的 Windows DPI 档位、游戏与 WebView 页面缩放档位、窗口还原和最大化、四角及横纵拖动、点击、按压释放和拖动释放。使用实际支持的触控设备时补充触控 Pointer Events。验收要求插件事件按屏幕上实际位置进入同一目标，拖动距离、方向和最终位置一致，游戏按钮和插件开关可操作，其他插件不受一个脚本修复影响。

## 手动显示调整

项目有独立的 HeroUI 设置页 src-ui/src/ViewportSettings.tsx，并保留 WinUI 设置构建路径 SettingsWindow.xaml.cs。两边分别经 viewport.scale 消息或设置服务传入画面比例。现有 React Slider 先更新本地值，结束拖动时才发送保存消息，适合作为排查 Slider 只显示拖动但游戏画面未应用的入口。

手动模式应显示四角调整框。验收需先确认描边与角点在游戏画面四角可见，再使用鼠标拖动 Slider、键盘改变 Slider、百分比输入、显示或隐藏调整框及恢复最大适配尺寸。每个动作都核对实际游戏画面，关闭并重开设置后再次读取相同比例和模式。调整中与保存失败时的提示应与持久化结果一致。

## 缓存、内存及图像表现

资源加载集中于 SharedAssetCache。它限制同时下载的请求数，先写唯一 .tmp 文件和对应元数据，再校验并提交缓存。缓存不可写时资源可能回退到系统临时目录 %TEMP%/jnd-assets/<GUID>，响应流释放后删除该次下载持有的临时文件。对应的 TemporaryAssetStreamTests 已覆盖并发、取消、同步与异步释放及保留其他文件。运行时资源缓存路径派生自发布清单摘要，默认在 LocalAppData 的 jinnangdai-micro/runtime，数据目录自定义时位于其 local/runtime 下。这些路径保存可由安装文件和锁定源重建的资源缓存，不是账户登录数据。

已有 1.0.4 Release 证据的 25 分钟独立运行采样 150 次。Private Bytes 从稳定阶段的 1,348.3 MiB 上升到 10 分钟的 1,372.6 MiB，再到 24 分钟 59 秒的 1,407.6 MiB，watchdog 记录为 1,408.2 MiB。Working Set 在相同采样点为 1,318.4、1,338.5、1,371.1、1,371.7 MiB。Handle 数由 7,457 增至 7,788。到 watchdog 时安装目录存在 4 个临时项共 307 字节，正常关闭后这些项全部清理。

该 soak 没有匹配前版本基线，没有按键到显示帧时延数据，也没有图像帧表现数据。用户此前的物理操作反馈为主窗口按钮和渠道菜单正常。项目既有证据运行于约 47.4 GiB 内存的机器，不能代表 16 GiB 设备。本步骤主机为 ASUS TX Gaming FX608LPG、Intel Core Ultra 7 251HX、47.4 GiB，当前没有运行客户端，Steam 端口 8868 没有本机监听。因此这里没有伪装成新鲜客户端性能测量或坐标复现。

后续使用隔离的 Release 包和独立数据目录，固定启动和重复打开设置页场景，记录启动、线程数、Private Bytes、Working Set、handles、CPU、帧时延和图像。与相同机器上同包前版本匹配比较。测量范围需覆盖资源并发加载、关闭和重开窗口、长期待机和正常关闭，分别检查缓存 .tmp 提交、取消、清理及可重建运行时资源。以相同输入和图形资源做图像像素对比，确认性能修改没有降低原始图像质量。预先记录版本、包校验和、机器资源、采样时长及原始样本，报告缺失设备和不具备的交互。

复用入口为 scripts/Run-ReleaseStartupSoak.ps1、scripts/capture-ui-baseline.ps1 及 scripts/summarize-ui-performance.cjs。现有摘要脚本要求稳定预热后保留至少五个样本，并以各轮 Private Bytes、Working Set 中位数及采样窗口 CPU 作比较。该项目数据用于分析，不把探索性比较值升级成用户未给定的性能验收门槛。

## 设置页范围

客户端设置页保留一个左侧“客户端设置”入口。展开后折叠按钮位于入口文字右侧，收拢后图标位于导航顶端。页面头保留主标题及右侧“说明” Popover，规则和详细说明放入 Popover。

按 HeroUI v3 官方组件和动画整理全部设置展开项。客户端状态反馈和设置保存反馈按严重级别使用 Alert，完整性与保存失败需要可理解的细节。更新与关于区用 Table 展示版本并整理布局。添加插件改为 Modal 弹窗，支持本地拖放 JS 和输入网络链接下载 JS，且复用现有插件校验及安装存储。沿用已有 HeroUI Pro 授权。改动后需启动 WinUI/WebView2 真实设置页并在 Kettu 浏览器核对。

## Steam 与 GitHub 加速范围

本次请求明确重新授权调查及修改加速实现，覆盖项目中 Steam 授权 WebView 和 GitHub 更新下载入口。此前“停止加速开发”的记录不再覆盖这项明确的本轮授权。

保留 DirectedTransport 的精确目标域名、用途隔离、只建立 443 端口端到端官方 TLS 隧道、加速默认关闭和 relay 故障回退边界。Steam 认证流量和无凭据的 GitHub 发布下载分开审查。禁止接入 v2rayN，不读取它的设置，不使用系统代理，不扩大域名用途，不替换官方 TLS 验证。主工作区当前数据模型的 DirectedAccelerationEnabled 默认值为关闭。

本步骤直接用 curl.exe 的 --noproxy "*"、TLS 证书校验和 HEAD 检查访问公开首页，结果为 uu.163.com HTTP 200、gh-proxy.com HTTP 200、ghfast.top HTTP 200、ghproxy.net 12 秒超时。连接结果只证明本时刻到公开网站首页的可达性。没有访问任何账户页面，没有下载或使用镜像文件，没有验证产品调用、实际流量覆盖、长期运营证明、服务条款、可归属运营方或端到端恢复。

UU 可作为面向 Steam 的商业加速器调查对象，首页可达不证明有可供本应用调用的窄范围 relay。三个 GitHub 镜像目前仅为公共候选，首页可达不能证明 Release 文件可安全下载或长期受服务支持。当前没有任何候选通过本应用的信任与范围验收。实施前需逐个取得服务方和运营年限证据，核对具体 Steam 目标与 GitHub 官方 release 目标、服务是否允许应用内 TLS 隧道、服务运行状态、条款和隐私说明。只有在准确锁定的无凭据官方公开 Release 测试资产上检查实际 HTTP 状态、目标主机和下载摘要，并确认产品仍校验官方 TLS 和包签名，才能据此报告下载链路已验证。候选仍保持未验证，功能维持默认关闭。

## 内置脚本资源

主工作区 csharp-components.lock.json 锁定小抄组件 1.7.3，jinnangdai.runtime.js 为 9,897,872 字节，SHA-256 为 082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f。锦囊袋组件为 1.21.0，daxiaochao.user.js 为 351,650 字节，SHA-256 为 1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6。Payload 属于 Git 忽略目录。本步骤检查了主工作区的现有文件和锁，没有复制、更新或修改任何脚本。

当前 kettu/windows 工作树没有 Payload 目录，不能直接用它构建资源包。主工作区另有由登录桥构建测试读取的 unified-login.user.js。之后先从主工作区检查该文件并原样复制运行时缓存和全部 Payload 文件，再逐一检查两个锁定组件的大小和 SHA-256，避免将辅助登录桥产物当作锁定的小抄或锦囊袋组件。

构建前通过锁中或组件正式版本源核对小抄和锦囊袋的上游及当前版本，检查锦囊袋 JavaScript 更新来源，以 Windows 字节复制更新 Resources/Payload。没有经过来源和摘要验证的产物不能当作已内置最新版。

## 验收证据清单

1. 附件坐标复现记录、宿主通用修复、缩放和鼠标及触控输入结果。
2. 手动调整描边显示、实际游戏画面缩放、保存后回读和重开结果。
3. 设置页启动证明、Kettu 浏览器检查结果以及折叠导航、Popover、Alert、Table 和拖放下载交互。
4. 缓存可重建性、.tmp 并发与失败清理、同机长期性能对比、帧数据和图像比较。
5. 加速候选运营证据、真实公开 Release 下载及摘要，Steam/GitHub 目标规则、TLS、失败回退与默认值。
6. 小抄及锦囊袋的上游版本、Payload 文件大小与摘要锁核对，完整构建产物及实际回归数据。
7. 独立说明仍需真实账号、Steam relay、触控硬件、16 GiB 设备或签名材料的未验证项目。

## 核对来源

- 主工作区规则为 AGENTS.md。项目实现集中于 ScriptInjector.cs、SharedAssetCache.cs、RuntimeCachePreparer.cs、ViewportSettings.tsx、SettingsWindow.xaml.cs 和 DirectedTransport.cs。
- 过往运行数据为 docs/experience-integration-review/evidence/round15-results.json，其匹配基线、帧测量和 16 GiB 条件仍未齐备。
- 组件来源及锁为 csharp-components.lock.json，实际组件位于主工作区 src-csharp/Jinnangdai.Resources/Payload/。
