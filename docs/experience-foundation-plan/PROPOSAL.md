# 锦囊妙计整体体验与底层改造：需求、方案与验收基线

版本：2026-12-09 / 第1步交付。状态：**待用户批准，未进入实施**。

主工作区：`E:\Desktop\jinnangmiaoji\jinnangmiaoji_dev`。本阶段提交分支：`kettu/edesktopjinnangmiaojijinnangmiaoj`，位于指定隔离工作树。主目录与隔离分支起点均为 `6f927facf7603af165c51d26de497673ded24012`；实际审阅以主目录未提交文件为准。本阶段只新增方案和证据索引，不修改产品、不发布、不覆盖正式安装输出。

## 1. 请批准的关键方案（由你拍板）

这里的“由你拍板”表示提交给用户的最终选择；表中的推荐是本阶段根据代码证据给出的判断，不表示用户已经批准。Kettu 的本步骤审批通过后才允许启动三个实现分支。

| 决策 | 可比较方案 | 推荐与批准边界 |
|---|---|---|
| D1 模块中枢 | A 继续串行函数列表；B 扩展现有 StartupCoordinator，加入依赖图、就绪等级和生命周期；C 换通用插件/DI框架 | **推荐B，由你拍板。** 复用入口，避免再造启动器；当前规模无需引入重型框架。 |
| D2 预加载与内存 | A 当前主/菜单/设置/终端/更新视图全部常驻；B 必需界面一次真实准备，合并共享资源与环境，更新等非关键视图只做资源预热；C 只预热资源，首次点击再建窗口 | **推荐B，由你拍板。** 主窗口、设置和终端交接前达到各自真实就绪；普通重开复用。更新窗口不进入启动关键路径。是否减少独立WebView必须以实测确认，不能用“prepared”掩饰首次点击仍无内容。C不符合本任务首次打开要求，不作为默认。 |
| D3 UI方向 | A 继续现有HeroUI语言并完善；B 大面积换Pro模板；C 全部回原生控件 | **推荐A，由你拍板。** 保留暖金色、中文字体、卡片和现有导航；按官方公开案例改善布局与动效。现有HeroUI 3.2.8/Pro 1.0.1不主动升级，不新增付费素材依赖；Pro新增素材未确认权益时使用开源组件组合。 |
| D4 渠道协议 | A 推倒现有桥；B 保留模块化LoginBridge与当前行为，统一attempt、能力、存储、会话和恢复契约 | **推荐B，由你拍板。** 以现有21条入口路径为行为基线，先建立兼容性断言，再逐渠道替换实现；不承诺渠道未提供的服务端令牌撤销能力。 |
| D5 定向加速 | A 应用内定向连接及可选TLS透传隧道；B SteamTools式本地CA反代/系统引流；C 仅兼容用户外部代理 | **推荐A，由你拍板。** 无系统代理/hosts/DNS修改、无证书安装、无驱动、无管理员；仍严格校验证书。节点、运营方、费用和隐私尚待选择。B需要单独批准系统改动及分发/开源策略；C可兼容但不能算内置加速交付。 |
| D6 缓存路径 | A 安装目录.tmp只容纳本会话非敏感派生缓存；B 安装不可写时自动提权；C 不可写时明确降级到受控LocalAppData或内存 | **推荐A+C，由你拍板。** 不自动提权。可写安装场景必须完成安装目录隐藏.tmp验收；降级路径要展示并记录，不能将其称为原路径已通过。 |
| D7 验收与设备 | A 沿用历史聚合冒烟；B 冻结源码和设备，逐路径实测并保留历史失败；延长到30分钟观察 | **推荐B，由你拍板。** 最低10分钟；建议每候选30分钟。保留既有内存/CPU门槛，不因当前候选失败而放宽；绝对启动/输入时延预算需首轮同机基线和噪声测量后冻结。 |

建议一次批准D1–D4、D6及D7方法；D5可以批准架构，但具体节点/网络和分发选择必须单列确认。只有接口或直连优化、没有有效加速路径时，需求6仍是未完成。未提供账号或设备只影响相应真实验收，不允许将其回填为通过。

## 2. 仓库、环境与证据可信度

已检查两处AGENTS.md及上级目录：仅根目录有AGENTS.md，未找到更深的模块指令。内容是HeroUI文档索引，要求先读本地文档；本阶段完整读取Select、Popover、Animation，并查阅官方公开页面和固定3.2.8源码。

主目录现有 **49个已跟踪修改、11个未跟踪文件**，本工作树起始干净。`MAIN-WORKSPACE-BASELINE.json`记录这60个文件的状态、字节数和SHA-256，包括尚未跟踪的`Splash.tsx`、`HeroPreloadSmoke.cs`和验证脚本。该清单不是用户变更的授权归属证明；所有既有内容都按用户改动保留，不计为本步骤成果。Git忽略的Payload和历史artifacts另行核对，不能从Git提交推断其存在。

| 环境/资源 | 本次核对 | 边界 |
|---|---|---|
| 主机 | Kettu list_targets仅返回本机QWQ、win32、online，注册主项目；Codex可用 | 无已配对远程主机。本次不作跨主机派发，不假定远端兼容。 |
| OS与内存 | Windows 11专业版Insider Preview 10.0.26220 x64；50,873,262,080字节物理内存，约47.3794 GiB | 不代表16GB机器，也不代表正式稳定Windows版本。 |
| 工具链 | Node24.21.0、npm11.19.0、.NET SDK10.0.401；Visual Studio MSBuild位于F盘；Windows SDK目录F:/Windows Kits/10，Lib含10.0.22621.0 | Shell目标net8.0-windows10.0.19041.0、x64；具体恢复/编译兼容性仍需新候选构建实证。 |
| WebView | 安装目录有159.0.4402.43及159.0.4402.48；项目SDK1.0.3537.50 | 验收须记录进程实际运行版本，不以目录存在代替实际加载。 |
| 前端依赖 | package.json锁定HeroUI React/styles3.2.8、Pro1.0.1；现有node_modules可用 | 不读取许可令牌；旧文档声称已有授权不构成本任务新增Pro付费素材授权。 |
| Payload锦囊袋 | 9,897,872字节；SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f` | 与当前锁文件完全匹配。 |
| Payload小抄 | 351,650字节；SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6` | 与当前锁文件完全匹配；本阶段未复制或改动Payload。 |

本阶段新运行：主目录`src-ui`执行`tsc --noEmit`退出0；Kettu浏览器访问现成开发夹具，见第3节。本阶段未运行全套.NET构建、未新做10分钟采样、未登录账号。桌面运行应用列表没有锦囊妙计客户端，因此未借用用户真实客户端窗口。历史753通过/2跳过和原生冒烟仅为已有记录，不宣称本阶段新通过。

## 3. 现状复现与确定缺口

| 编号 | 检查与现象 | 结论及下一步 |
|---|---|---|
| R1 设置下拉 | Kettu浏览器打开`http://127.0.0.1:4181/interaction-fixture.html?surface=settings`。1280px宽时触发器x781，popover同x781；选择第二项正确回写 | 当前夹具未复现旧的静态错位，不能再假设原修复不存在。 |
| R2 窄窗 | 重新导航后480×683、DPR1.5：触发器x32.667、底513.281；popover x32.667、顶515、底636.600；document无横向溢出 | 证明该夹具当前布局在此CSS尺寸可用；非物理多DPI/跨屏窗口验证。 |
| R3 下拉退出 | 桌面尺寸选择后，退出popover一度保留在可访问性树；缩窗后仍有旧坐标。inspect看到entering与exiting同时存在、CSS动画running但currentTime=0、pointer-events:none | 列为“宿主/动画调度待复核”，不能认定产品必现缺陷；新导航的480布局正常。实现分支须在可见原生WebView和前台浏览器重测选择/Escape/缩窗/焦点回归。 |
| R4 Splash | 同夹具`?surface=splash`：品牌图加载、6模块、3/6进度、480×683无横向溢出 | 确认实际React Splash已使用HeroUI。夹具不模拟真实失败/重启；本次未注入业务状态。 |
| R5 首帧前空准备 | `HeroWebSurface.cs:82`仍以“正在准备界面…”占位；Program.cs在Application.Start前解密/载入/构造Core | 代码可确认。应尽早显示有内容的原生轻量启动壳，随后交接HeroUI；测launcher起点，不能只计Splash。 |
| R6 日志阻塞 | `DiagnosticLog.cs:65`的WriteCore在全局锁内CreateDirectory、轮转和AppendAllText | 同步IO是卡顿候选，尚未建立十分钟卡顿因果；应测UI栈/IO和锁等待，再验证异步落盘效果。 |
| R7 真实完成事件 | `MainWindow.xaml.cs:1956`将除initialize外的组件事件强制为Accepted | 已确认不满足全部操作成功/失败记录；新增operationId与来源完成反馈，受理不能冒充成功。 |
| R8 敏感检查点 | `LoginBridge/channels/steam.js:74`保存pending token/cookies；`GmStorageHost.cs:109,171`只对wegame.qq.session.v1加密 | 高优先级：统一敏感存储保护、旧值迁移与到期删除，或内存保留并明确重启需授权；不得进入.tmp。未读取任何真实存储内容。 |
| R9 请求资源 | `GmRequestHost.cs:156,168`连接失败catch前创建Socket，未见失败Dispose，宽catch还可能吞取消 | 疑似句柄/取消延迟风险，需受控失败循环采样证实，不直接归因菜单卡顿。 |
| R10 内存与长时 | 历史P五分钟Private533.25→741.668MiB；660秒菜单复用存在，但旧对照31秒 | 内存历史门槛未通过；长时证据不构成等时长A/B，也不是物理输入到帧。 |

设置现有九分类由`Settings.tsx:28`定义，真实业务由SettingsWindow各partial与SettingsWebProjection投影；夹具在各分类展示的是通用测试节点，不能证明每个业务功能已修复。

## 4. 十二项需求与证据矩阵

责任简称：启动运行=A，界面设置=U，渠道网络=N；最终集成=I。以下“已有”均指主目录本次核对内容。

| 需求 | 已有代码证据 | 实施交付/责任 | 验收与当前状态 |
|---|---|---|---|
| 1 Splash预加载与盘点 | App.xaml.cs:123–144注册core/main/menu/settings/terminal/update；StartupCoordinator.cs:11 | 扩展现有注册，盘点配置、WebView环境、资源、脚本、插件/背景索引；分资源热/窗口就绪；A主责U接入 | 冷/热启动及首开；模块缺失、环依赖、取消、超时、恢复；**部分已有，完整待验** |
| 2 标题闪屏与过渡 | MainWindow.xaml.cs的owned HWND焦点链；HeroOverlayWindow；Overlay.tsx页面方向动画 | 复核焦点所有权，菜单/扫码/网页登录进退同一连续视图；U，N提供登录状态 | 渠道→扫码→返回→网页→返回；快速/键盘/真实失焦；原生帧和焦点证据；**历史定向验证，未新认证** |
| 3 下拉尺寸/DPI | NodeView.tsx:142 bottom start；style.css:324宽高约束；HeroOverlayWindow负责原生定位 | 普通Select与原生顶层菜单分坐标职责；内容实测尺寸、工作区裁边与DPI变更；U | 100/125/150/200%、四边、长内容、缩窗、展开关闭/减少动效；**本次夹具局部可用** |
| 4 卡槽统一口径 | MainWindow.Diagnostics.cs:13用LiveWindows有效tabs；SettingsWindow.Status.cs引用摘要；持久slot ID仍单调 | 单一RuntimeSlotSnapshot；明确全局/本窗/活动卡槽，文案按语境；A契约，U显示 | 新增/关闭/拆窗/恢复后各处同一snapshot；持久ID不重编号；**现有修复待全面查漏** |
| 5 统一事件记录 | RuntimeOutputBuffer有界；三来源计数；component-operation白名单/限流；非初始化只Accepted | 所有业务动作清单+开始/受理/完成/失败/取消；入口脱敏、异步批写、有界丢弃反馈；A主责，U/N接入 | 每项动作成功/失败、突发/慢盘、隐藏终端、导出脱敏、无UI阻塞；**存在明确缺口** |
| 6 渠道与加速 | EntriesManager5+9+7；LoginBridge已模块化；Steam仅GM定向连接；GitHub有摘要和发布者校验 | 保持兼容基线，统一协议能力与安全会话，应用内定向加速、失败回退、完整性；N | 第8节21路径真实矩阵+Steam注册+两路下载/网络恢复；**账号/节点待决，不能算完成** |
| 7 设置异常逐项 | Settings九分类、SettingsWebProjection.cs；历史172逻辑项/299实例/2392场景 | 使用第7节问题单及旧实例矩阵映射，逐项结论；U | 实际保存/重开/失败重试/依赖开关/键盘/DPI；**通用夹具不替代业务实例** |
| 8 十分钟卡顿/资源 | 菜单保留/挂起已有；DiagnosticLog同步IO；PerformanceSampler无handle/thread字段 | 等时长基线、UI栈/IO/长任务/资源采样；修复后10分钟及建议30分钟；A，U/N各自修复 | 真实顶部全部控件、输入到可见帧、内存/句柄/线程趋势；**未完成** |
| 9 HeroUI Splash与自身启动 | Splash.tsx导入Card/ProgressBar/Chip/Alert/Button；StartupSplash.cs:92原生故障兜底 | 保留HeroUI，提前轻量品牌/阶段UI；真实失败与兼容重启反馈；U展示，A早期启动/恢复 | 资源缺失、WebView失败、真实deadline/取消/重启与焦点；**HeroUI已有，前段/真实恢复待验** |
| 10 不重复无意义准备 | 设置进程共享；terminal单飞prepare；主窗双ready门禁；隐藏不销毁 | 单次准备与surface代次；普通开关只恢复；故障重建说明真实原因；A/U | 主/设置/终端首开、20/50轮重开、恢复、并发点击、真实renderer故障；**部分定向证据** |
| 11 内存与.tmp | 脚本LRU6项/32MiB；shared-assets512MiB；runtime展开与profile独立；无统一安装.tmp服务 | 第10节SessionCacheManager、容量/ACL/多实例清理；按D2降低常驻；A | 同条件内存门槛、16GB、正常/异常/权限/多实例/reparse；**内存未过，.tmp未建** |
| 12 可扩展模块中枢 | StartupCoordinator唯一ID/注册依赖先后/30s deadline，但无存储的依赖图 | 描述符、DAG、就绪、进度、失败传播、恢复/退役和统一事件；A | 插入一个独立示例模块，无需改UI静态模块表；缺依赖/环/失败隔离/幂等；**需扩展** |

## 5. 中枢边界与模块依赖

中枢管理进程内模块注册、依赖、生命周期、共享就绪快照、预算和事件；不接管渠道业务协议、不实现窗口布局、不成为通用网络代理。保留Core、Shell、Resources职责：Common放数据契约，Core放无UI业务服务，Shell适配WinUI/WebView。启动阶段与运行阶段使用同一个中枢，不能维护第二套ready bool。

| 模块ID | 依赖 | 准备内容/就绪契约 | 生命周期/失败策略 |
|---|---|---|---|
| boot-ui | 最小原生资源 | 进程最早可显示阶段的品牌、阶段、取消/错误入口；HeroUI接替前不空白 | 不等待Core/React；资源失败保留原生反馈；U展示A接线 |
| resource-health | 路径/发布清单 | 资源可读与哈希验证、安装/数据路径健康 | 必需资源失败阻断对应消费者；禁止篡改锁摘要 |
| config-services | resource-health | 配置与安全凭据摘要、事件管道、缓存lease | 秘密不传Splash；损坏原值保留并报告降级 |
| browser-environment | config-services | WebView环境建立、配置安全边界；不等远程页面 | 单飞；环境失败提供真实重试/兼容重启 |
| main-surface | browser-environment | tabs本地首帧+首浏览器初始化+屏内布局/命中验证 | SurfaceReady不等于游戏认证；主交接按Interactive本地壳判定 |
| menus-auth-ui | main-surface | 本地菜单/扫码/网页导航资源与事件桥准备 | 每owner一个可复用菜单；保留真实外部失焦 |
| settings-surface | config-services,browser-environment | 九类节点/静态终端模块、窗口首帧与实际显示条件 | 进程级复用；隐藏停止刷新和挂起；显式打开撤销过期租约 |
| terminal | event-pipeline,settings-surface | 事件订阅、初始快照、内联/独立终端展示模块 | 不预先堆积完整日志DOM；离屏首帧与屏内show分状态 |
| scripts-plugins-index | config-services | 清单/模块编译与小型索引、有界缓存 | 不执行游戏操作；单个可选插件失败不让整个启动失败 |
| background-index | config-services | 本地背景配置/小型元信息 | 大媒体解码按激活需要；媒体失败可降级 |
| update-service | config-services,event-pipeline | 本地状态与完整性策略资源热；网络检查在交接后 | 下载业务会话与view分离；更新view按需建立，不冒称已就绪 |
| channel-session | main-surface,secure-store,transport | 本地能力与安全恢复元信息；远程换票/登录按激活执行 | attempt隔离、取消、到期、恢复由协议契约管理，不阻塞本地Splash |

所列event-pipeline、secure-store、transport由config-services注册为明确子模块/服务，不是隐式字符串依赖。注册冻结时校验缺失和环；启动DAG存储真实Dependencies。先以有界并发2作为实验配置（非性能承诺），共享WebView/IO资源冲突仍串行；按同机测量决定是否保留。进度来自模块实际完成/失败，不用定时器推进假百分比；未知工作量显示阶段与不定进度，不伪装100%。

拟定契约v1：`ModuleDescriptor(Id,Version,Dependencies,Phase,Criticality,ReadinessContract,MemoryPolicy)`；生命周期`Registered → Preparing → ResourcesWarm → SurfaceReady → Interactive`，可转`Degraded/Failed/Suspended/Retiring/Disposed`。资源预热、可信DOM首帧、屏内布局、物理可交互、远程业务可用分别记录，不复用一个bool。

`PrepareAsync(context,progress,token)`必须单飞、幂等并绑定generation；`ActivateAsync/DeactivateAsync/RecoverAsync/DisposeAsync`提供运行阶段动作。`WaitAsync`超时不等于底层已停止，现有同步Initialize不能取消的问题要由安全退役/过时代次隔离或真正取消解决。失败只传播到依赖者；重试清理当前代次所有订阅/句柄，旧回调不得写入新状态。UI只消费`ModuleSnapshot`和命令，不引入另一份模块表。Splash在交接后释放自身WebView。

普通开关主/设置/终端不重复导航、不显示通用“准备”；隐藏停止DOM更新并TrySuspend，恢复使用已有状态。真实renderer故障允许记录原因后重建代次；必须展示可理解的恢复反馈，不能无限转圈。更新view、tooltip、未使用模块优先按预算懒建；设置/终端已承诺的就绪不得以静默丢弃换取内存绿灯。内存不足时保留有内容的静态快照/恢复说明，并明确记为降级，不作为普通重开通过。

## 6. 官方设计参考与降级

本阶段实际查阅以下公开官方页面。HeroUI在线页面显示3.2.9，项目固定3.2.8，所以引用页面用于方向，API以固定标签源码及安装声明交叉核对。Pro页面是滚动文档，不声称为1.0.1快照，也不假定付费模板权限。

| 官方链接与具体示例 | 适用区域 | 动画、降级与限制 |
|---|---|---|
| [Select：Controlled / With Sections / Full Width](https://www.heroui.com/docs/react/components/select)；[3.2.8固定源码](https://github.com/heroui-inc/heroui/blob/v3.2.8/packages/react/src/components/select/select.tsx) | 设置下拉与可访问性 | portal保持trigger相对定位，按available-height滚动；不继承原生顶层菜单坐标CSS；键盘/关闭焦点必须实测。 |
| [Popover：Placement / Interactive Content](https://www.heroui.com/docs/react/components/popover) | 普通下拉层与帮助 | 普通popover允许翻转；原生独立HWND由宿主负责翻转、裁边，React只在其局部坐标测内容，不能两层重复定位。 |
| [Card](https://www.heroui.com/docs/react/components/card)、[ProgressBar](https://www.heroui.com/docs/react/components/progress-bar)、[Alert](https://www.heroui.com/docs/react/components/alert) | Splash阶段、设置卡片、失败/重试 | 当前Splash组合继续使用。资源失败时原生品牌/阶段/重试卡仍可用；进度与真实模块匹配。 |
| [Animation](https://www.heroui.com/docs/react/getting-started/animation) | 进退、下拉、终端展开 | 优先opacity/transform，enter/exit状态成对；系统prefers-reduced-motion和应用动画开关优先；无永久will-change。 |
| [Pro Navbar：Docs Site / With Dropdowns](https://heroui.pro/docs/react/components/navbar) | 顶部按钮密度、渠道与账户菜单 | 借鉴信息层级，不照搬营销导航。拖窗/系统按钮/焦点仍由WinUI；无新付费权益时OSS Toolbar/Button组合。 |
| [Pro Sidebar：Complex / Compact / Collapsible / Pages](https://heroui.pro/docs/react/components/sidebar) | 设置九分类、窄窗收起、子页返回 | 借鉴可折叠导航和方向过渡；维持当前中文分类。新增Pro接口先核对1.0.1；必要时OSS Tabs/Disclosure/Drawer组合。 |
| [Pro Empty State：Minimal / Full Height](https://heroui.pro/docs/react/components/empty-state) | 无账号、无插件、搜索无结果 | 必须有明确下一动作；无需下载付费示例源码，可用Card/文案/Button组合。 |
| [Pro Licensing](https://heroui.pro/docs/react/getting-started/licensing) | 组件/模板分发前检查 | 当前包存在不证明所有新模板/版本的使用权；不购买、不索取或保存许可令牌。 |

动效建议先用既有150–200ms量级：菜单进入约200ms、退出约150–175ms，子页方向小幅位移+淡入；这些是交互设计候选，不是已测性能。输入立即受理，不能为等动画延迟业务请求；latest-wins取消旧过渡，焦点在新内容可见后移动。减少动效时去掉位移/缩放并保证不依赖animationend完成生命周期。顶部品牌/标题栏不随渠道子页卸载。高对比/低性能/故障下用静态反馈。

设置初始窗口沿用当前1120×760逻辑像素、最多工作区85%的策略作为基线，默认大小需在1366×768及16GB机器评估后批准；允许用户调整、记忆有效边界，跨DPI/屏幕移除时重新裁边。统一单位：DOM传CSS px，WinUI在明确边界按DPI换算为物理px；记录显示器工作区、缩放和锚点屏幕坐标；处理负屏幕坐标、最小窗口、任务栏和长内容。缩窗中菜单重新测量，最终命中区域不得由过渡中的transform尺寸推算。

## 7. 设置功能与卡槽/事件口径

| 清单ID/分类 | 要核对的真实功能 | 已知风险/逐项交付 |
|---|---|---|
| S1 常规与启动 | 默认渠道/扫码方式、启动恢复、账号管理器、错峰加载、关闭确认、新标签静音 | 选项保存/重开、退役渠道配置迁移；首开生命周期竞态已有修复需保留。 |
| S2 界面与主题 | 主题、动画、标签操作布局、窗口大小与缩放 | 系统主题/减少动效即时更新；缩窗/跨DPI、选择关闭回焦点；R3待复核。 |
| S3 账号与登录 | 搜索、分页/更多、打开账号、删除/取消、保存失败重试 | 凭据不投影为普通文本；多账号/并发/旧ID防护；与N的会话退出契约联测。 |
| S4 游戏显示 | 模式、比例、清晰度、调整框 | 真实游戏、重开、重置、DPR/画布buffer；不能只凭VM夹具证明显示正常。 |
| S5 脚本与插件 | 启停、安装/URL安装、管理、应用至现有页、市场开关 | 失败反馈、权限/域名、逐标签状态；每次动作完成事件；不得用通用toggle当所有插件已验证。 |
| S6 性能与诊断 | 硬件加速、后台优化、运行摘要、终端清屏/筛选/导出 | 需要重启的选项说明；卡槽snapshot一致；慢盘/日志洪峰不阻塞UI。 |
| S7 隐私与权限 | 相机/麦克风/定位/通知/剪贴板 | 授权、拒绝、撤回与重开；安全UI范围；日志不得包含实际内容。 |
| S8 更新与关于 | 渠道、检查、进度、隐藏继续、重试、安装确认 | 下载业务与窗口分离；可信包/哈希/签名与回退；安装UAC/回滚专门验收。 |
| S9 实验性背景 | 大厅/牌局背景、媒体预览、清除、失败恢复 | 路径/权限/文件缺失/大媒体有界；静态资源与敏感数据不进.tmp。 |

每个实际控件沿用旧`docs/ui-update-workflow/ACCEPTANCE.md`的实例ID/场景映射，再记录当前源码指纹、业务值落盘/恢复、截图与失败原因。旧表中“更新独立窗口待实现”等内容已过时，只用作实例清单，不能原样当作当前结论。交付需逐项为通过/失败/阻塞/未运行，不能把九分类冒烟填成299实例通过。

卡槽口径：`ActiveSlotCount`指进程内所有未关闭窗口中的未关闭游戏卡槽，已分配但关闭的历史ID不计入；另提供`WindowSlotCount`、`LoadingCount`、`FailedCount`。持久化slot ID用于profile/账号隔离，不重排；“卡槽7”不是“当前7个”。顶部列表、设置摘要、终端与诊断读取同一带sequence的snapshot；文案为“X个卡槽”，页面导航/标签操作语境仍可用“标签页”，不能将历史ID累加显示“标签XX个”。拆窗不增加全局卡槽数，关闭减少，恢复只在真正创建后增加。

统一事件v1字段：schemaVersion、sequence、UTC时间、monotonic duration、module/source、operationId、attempt/generation、phase、result、errorCode、displaySlot、允许的detail。三来源固定Client/Daxiaochao/Jinnangdai；Accepted、Success、Failure、Cancelled分别记录。小抄/锦囊袋/壳子先盘点操作清单，每项必须有完成或明确不支持的理由，缺上游回报不伪造成功；开始事件与完成事件用同operationId关联，统计仅一次。

入队前使用字段白名单与脱敏，账号用本机会话假名，禁止密码、验证码、二维码内容、token、Cookie、Authorization、请求/响应正文和完整敏感URL。保留现有可信文档token/来源校验和限流。有界内存沿用当前最多2000条、前端最多400行；异步磁盘sink批写并记录丢弃数/队列压力，终端隐藏停止渲染、不停业务记录。慢盘不能在UI线程落盘或无限排队；正常退出有有界flush与失败标记。日志仍位于用户数据日志目录，现有2MiB×5份轮转作为基线，不放.tmp。导出仅用户显式动作，检查二次脱敏与文件归属。

## 8. 全部渠道与真实测试矩阵

代码来源`EntriesManager.cs:26,40,53`，定义5条网页渠道、9扫码、7官方网页登录，共21条独立入口路径。`Verified=true`仅是代码元数据，不是本阶段真实通过。7k7k在RetiredEntries，不纳入当前正常支持；须验旧配置不会重新激活它。未确认运营状态的QQ大厅/百度/360不能仅因菜单有入口就宣布可用。

用例列：L首次登录；U正确账号/区服进入大厅并至少一次正常游戏/功能使用；R刷新及应用关闭重开/重启恢复；F到期刷新或明确重新授权；O本地登出、官方SSO登出、服务端撤销分别说明；E异常恢复。所有行的真实账号结果均为待验。

| 路径ID | 渠道/入口 | 已有行为基线 | L | U | R | F | O | E |
|---|---|---|---|---|---|---|---|---|
| C01 | 官服网页guanfu | official-new，Verified元数据true | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C02 | 4399网页 | 4399-new，AppNavigation，Verified元数据true | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C03 | QQ大厅网页qqgame | 未核实当前实际能力 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C04 | 百度网页baidu | 未核实运营/登录能力 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C05 | 360网页 | 未核实运营/登录能力 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C06 | WeGame QQ扫码 | 已有access_token/ct及refresh_ct_proxy | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C07 | WeGame微信扫码 | 独立扫码，后段共享WeGame授权/刷新 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C08 | bilibili扫码 | expires校验，恢复换新游戏授权 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C09 | Steam扫码 | QR→poll→finalize→Community OAuth→SGS换票；pending检查点 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C10 | OPPO扫码 | token/ssoid/game-ticket、验证页与换票 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C11 | 小米扫码 | uid/session恢复换一次性授权 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C12 | vivo扫码 | uid/session、实名与唯一游戏账号 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C13 | 华为扫码 | uid/session/expires/gameUID | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C14 | 荣耀扫码 | uid/session/expires及换票 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C15 | Steam官方网页登录 | 独立授权profile/InPrivate controller与Steam OAuth；专用代理environment待实现 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C16 | QQ官方网页登录 | 独立授权前段，WeGame游戏授权 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C17 | OPPO官方网页登录 | 官方授权/换票 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C18 | vivo官方网页登录 | 独立packageName/实名/换票 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C19 | 小米官方网页登录 | 官方授权/换票 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C20 | 华为官方网页登录 | 期限/账号绑定校验 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |
| C21 | 荣耀官方网页登录 | 期限/账号绑定与换票 | 待验 | 待验 | 待验 | 待验 | 待验 | 待验 |

E每条适用路径至少包含：断网→恢复、超时/HTTP错误/schema变更、取消→重试、快速提供方切换、迟到回调、双标签双账号隔离、绑定错误、用户拒绝授权、存储失败。R要区分同文档刷新、卡槽关闭重开、主窗口重开和应用进程重启。F记录服务器实际期限语义，不凭本地时间延长token；一次性grant不重复消费。O当前orchestrator明确local-only且`serverRevoked:false`，官服另有CAS logout；不支持的服务端撤销必须写“不支持/服务方未提供”，不可标成功。

协议改造沿用`LoginBridge/bundle.json`及shared/channels源码组装，不只改生成Payload。统一`ProviderDescriptor(capabilities,allowedOrigins,authModes,expirySemantics)`、attempt上下文和Acquire/Confirm/Exchange/Restore/Refresh/Logout/Recover。requestId/provider/slot/generation绑定、cookieScope、取消和迟到响应门禁继续保留；存储/日志/网络复用宿主接口。pending和session按敏感类别统一DPAPI CurrentUser保护（或明确内存策略）、到期清理及跨账号隔离，生命周期记录移除原account/savedId。

账号、密码、验证码、扫码和注册邮箱验证由用户在安全界面操作，绝不在对话索取/记录。当前没有确认可用的21路径账号组合和真实游戏设备/网络条件；实现测试可用受控夹具，真实矩阵保持待验。

## 9. SteamTools研究与加速接入

研究固定提交`8a4a2b32831b8e16c0d6f4ca83fafb344d955669`（develop，2026-12-01），不使用浮动主分支来做许可证/依赖结论。主代理架构相关直接依赖已读，完整传递SBOM尚未完成。

| 公开证据 | 核实结果 |
|---|---|
| [README](https://github.com/BeyondDimension/SteamTools/blob/8a4a2b32831b8e16c0d6f4ca83fafb344d955669/README.md#L46) | 使用YARP本地反向代理加速访问游戏网站，并具备注入脚本等能力；不是单一可随手拷贝的下载DLL。 |
| [LICENSE](https://github.com/BeyondDimension/SteamTools/blob/8a4a2b32831b8e16c0d6f4ca83fafb344d955669/LICENSE) | 根LICENSE为GNU GPL v3文本；不能推断所有子模块/资源同许可。 |
| [代理模式](https://github.com/BeyondDimension/SteamTools/blob/8a4a2b32831b8e16c0d6f4ca83fafb344d955669/src/BD.WTTS.Client.Plugins.Accelerator/Enums/ProxyMode.cs) | DNSIntercept、Hosts、System、VPN、ProxyOnly、PAC。 |
| [代理启停](https://github.com/BeyondDimension/SteamTools/blob/8a4a2b32831b8e16c0d6f4ca83fafb344d955669/src/BD.WTTS.Client.Plugins.Accelerator/Services/Mvvm/ProxyService.Operate.cs#L114) | 不同模式涉及证书、系统/PAC代理或hosts，停止时撤销；不是无系统状态的HttpClient封装。 |
| [证书生成](https://github.com/BeyondDimension/SteamTools/blob/8a4a2b32831b8e16c0d6f4ca83fafb344d955669/src/BD.WTTS.Client.Plugins.Accelerator.ReverseProxy/Services.Implementation/Certificate/CertificateManagerImpl.cs#L114)、[Windows信任](https://github.com/BeyondDimension/SteamTools/blob/8a4a2b32831b8e16c0d6f4ca83fafb344d955669/src/BD.WTTS.Client.Plugins.Accelerator.ReverseProxy/Services/Certificate/WindowsCertificateTrust.cs#L12) | 本地CA/PFX；用户或机器信任视权限选择，不能笼统说每模式都必须管理员。DNS拦截/驱动另涉提升。 |
| [HTTP handler](https://github.com/BeyondDimension/SteamTools/blob/8a4a2b32831b8e16c0d6f4ca83fafb344d955669/src/BD.WTTS.Client.Plugins.Accelerator.ReverseProxy/Services.Implementation/Http/ReverseProxyHttpClientHandler.cs#L307) | 候选IP、二级HTTP/SOCKS代理、SNI配置；可配置忽略名称不匹配的选项不应照搬。 |
| [反代项目](https://github.com/BeyondDimension/SteamTools/blob/8a4a2b32831b8e16c0d6f4ca83fafb344d955669/src/BD.WTTS.Client.Plugins.Accelerator.ReverseProxy/BD.WTTS.Client.Plugins.Accelerator.ReverseProxy.csproj)、[子模块](https://github.com/BeyondDimension/SteamTools/blob/8a4a2b32831b8e16c0d6f4ca83fafb344d955669/.gitmodules) | ASP.NET Core、Yarp.ReverseProxy、Ae.Dns.Protocol、DnsClient、NLog.Web.AspNetCore、Windows条件WinDivert/DNS，以及Common/IPC/MicroServices SDK。 |
| [固定依赖表](https://github.com/BeyondDimension/DirectoryPackages/blob/0d815bb9a7cee7a26dc2f55ef75c5aab4de57b06/Directory.Packages.props) | 相关声明YARP2.3.0、Ae.Dns.Protocol3.1.0、DnsClient1.8.0、NLog.Web.AspNetCore6.3.0、DNS7.0.0、Aigio.WinDivertSharp1.4.4.5；不等于完整传递分发清单。 |

复制/链接GPL源码或内置二进制，需要处理对应源码、许可证通知、修改和组合作品许可边界；独立进程不自动免责。若选择B必须完成传递依赖、驱动/证书组件清单及分发审查，并由用户确认开源与分发策略。公开仓库不代表获得其线上配置服务、节点或带宽授权。本阶段不复制GPL实现。

推荐A的具体设计：统一`IDirectedTransport`与路由策略，逻辑URL保留官方域名，TLS链和名称始终严格验证。先复用当前GM ConnectCallback进行候选连接、总deadline、取消、退避/熔断和失败Dispose；当前只覆盖steamcommunity.com/api.steampowered.com，不声称已覆盖网页登录/注册。

Steam网页登录/注册需要专用认证WebView环境：代理配置通常属于environment级别，不能无影响地更改现有共享环境。现有WebViewEnvironmentManager.cs:96–110共享environment，隔离的是授权profile与InPrivate controller，不是已具备专用代理环境。可用仅loopback随机端口的应用内显式CONNECT转发，限制官方域名/端口和本实例能力，不暴露通用代理、不解密TLS；远端节点只透传官方TLS密文，外层节点链路也必须加密并认证，节点凭据不得进入Chromium命令行、代理URL或日志。随机loopback端口不等于仅本实例可用：先验证WebView2代理认证、本实例能力校验和远端DNS策略，再冻结接入接口。透传保留官方SNI，不具备SteamTools本地CA解密/SNI改写能力，覆盖须在实际网络验证。必须盘点steamcommunity、steampowered及登录/注册重定向和必需资源域名，逐项证据化扩白名单，禁止通配开放转发。注册由用户在官方界面完成，验证码/人机验证不自动绕过。专用环境可能增加renderer/GPU内存，纳入D2预算。纯直连候选优化在部分网络无收益，不能承诺跨网络稳定加速。

GitHub现状`GitHubUpdateService.cs:195`已有流式partial、5分钟deadline、最多5跳重定向、1GiB限制及长度检查；`OverwriteUpdater.cs:105`及`UpdatePackageTrust.cs`已有SHA-256与发布者校验。新加速从可信官方元数据取得版本/摘要，下载走获批节点后仍按同一SHA/长度/发布者校验。镜像自报摘要不能成为独立信任根。失败回官方HTTPS，独立partial重新开始；如实现Range续传，必须绑定同一资产/ETag/长度，不能拼混不同来源。签名、摘要缺失或不一致时拒绝安装，不因加速关闭校验。

网络恢复状态：Direct/Accelerating/BackingOff/Offline/Recovering；节点失败可取消并回直连，网络恢复后按请求语义有限重试。transport不自动重放登录、一次性code/grant交换或注册POST；结果不明时由渠道状态机核实并恢复，下载GET按固定资产身份安全重试。用户关闭加速立即对新请求生效，旧attempt取消后无迟到写入。只记录路由标签/host/错误码/耗时，不存请求秘密。

必须由用户确认的D5细项：①仅本机候选连接是否足够，还是需要远端TLS透传节点；②运营方/自建部署、区域与带宽费用、可用性、隐私与保留策略；③远端节点接入凭据通过安全设置输入，不跨主机迁移；④是否接受专用认证环境内存成本；⑤如改选SteamTools路线，逐项批准根证书、系统/PAC/hosts/DNS、提升权限/驱动及GPL分发策略。本次未选择或启用任何网络改动，未假定已有节点。

加速验收至少覆盖Steam扫码/网页登录/注册分别直连与加速、节点不可达/证书错误/超时/取消/断网重连、用户关闭加速、退出无残留；GitHub相同资产两路字节/SHA一致、错误包拒绝、重定向越界拒绝、下载失败回退及可信产品包安装验证。真实可用节点和签名产品测试包缺失时保留待验。

## 10. 安装目录.tmp与内存策略

拟定路径：`<InstallRoot>/.tmp/<installId>/<userHash>/<pid>-<creationTicks>-<sessionGuid>/`。根.tmp设Hidden属性（不是安全边界）；installId绑定规范化安装路径，userHash不含账号；lease记录PID+创建时间+会话标识，防PID复用。只删除可以证明属于自身的session目录，空父目录才逐级回收，不能对InstallRoot或.tmp根盲目递归删除。

允许：可重建的布局测量/非敏感公共元数据解析结果、无凭据的路由健康统计和短期序列化中间结果。禁止：静态UI/JS/native资源、完整插件/图片/媒体资源、账号/密码/token/Cookie/profile、日志和诊断保留件、安装器/最终更新包。运行资源展开、游戏静态共享缓存、浏览器profile和安装staging分别管理，不为满足路径要求迁入.tmp。

容量建议作为产品硬预算提交批准：每会话16MiB、每安装当前用户64MiB，仅用于上述小型派生数据，不是实测最优值；文件写前检查单项/总量与可用空间，超额丢弃可重建项，不能无限增长或迁走秘密。实现前记录实际类型和峰值，若预算不足需提交证据调整，不能默默抬高。下载partial继续走受控更新staging，不挤占.tmp或混入静态资源。

创建前规范化完整路径、验证祖先与目标无reparse/junction逃逸、检查所有者/ACL；共享安装目录只允许当前用户拥有的子树写入，不提权、不放宽整个安装ACL。安装不可写时按批准的D6降级到内存或LocalAppData隔离会话目录；同样执行容量/归属/清理，明确原路径不适用。多实例各自lease，不能删除存活实例数据。

正常退出：停止生产者→取消并等待worker退役→flush必要日志（在数据目录）→释放文件/窗口→删自身session缓存目录，失败记录脱敏原因并下次受控回收。异常退出：下次启动仅回收本用户、已证明进程不存在且创建时间不匹配/lease过期的目录；活进程/无法确认归属则跳过。建议过期观察窗24小时用于无法立刻判定的孤儿项，是清理策略候选，需批准；不删他用户/他安装/活实例。安装器接管的staging不由客户端退出清理。

已有可复用边界：RuntimeCachePreparer是清单验证的静态运行展开，SharedAssetCache默认512MiB存静态游戏资产，ScriptBundleCache为6项/32MiB LRU；profile含会话秘密。上述均不得直接迁入.tmp。OverwriteUpdater已有PID+GUID、直接父目录、reparse防护与安装交接保留，可抽取归属检查；不能把现有原子写入`.tmp`扩展名当作统一缓存服务。

内存策略：优先共享本地UI资源archive/environment、有界事件与脚本缓存，隐藏停止刷新并挂起，减少非关键更新/tooltip renderer，退出解除订阅与任务。不得用强制GC/WorkingSet Trim或混用SDK不建议的MemoryUsageTargetLevel与TrySuspend掩盖结果。当前预热常驻带来约208–228MiB额外Private风险；若推荐B仍过不了既有门槛，提交测量和更明确的预热/驻留取舍重新批准，不能自行牺牲首开体验或宣称完成。

## 11. 测量方法、阈值与验收设备

先固定三份基线：B0提交6f927fa；B1本次主目录60文件指纹代表的现状；C实现候选。B0/B1/C必须使用相同Release配置、运行时版本、资源字节、设备/DPI、电源/GPU、账号/卡槽、网络路由和操作脚本。历史P不能自动等同未来C。性能轮不并行构建/自动化UI/另一路采样；不终止用户进程，记录其环境负载，不能伪称完全受控。source-identity与产物哈希关联，构建前后源码变化则该轮不可比较。

| 项目 | 测法/样本 | 门槛与证据 |
|---|---|---|
| 冷启动 | 从launcher/process创建到最早内容、Splash、主窗口本地可交互分别计时；至少5次独立进程冷开，明确OS缓存是否冷；重启后真冷另列 | 给中位/最大和各阶段耗时；不能把内部startupMs当整体启动。首轮建立B1噪声后冻结具体预算，当前不承诺无依据秒数；C不能出现额外无内容阶段。 |
| 热启动/恢复 | 同环境至少5次重开进程，固定恢复卡槽/账号状态 | 分别记录本地壳可用与游戏/认证可用；与B0/B1比较，超出基线测量不确定性的退化不通过。 |
| 首次/重复开窗 | 主/设置/终端各首次+20轮普通开关；关键生命周期50轮、快速重复20次/50ms；菜单20次以上 | 普通重复同有效surface/generation、导航不增长、无通用准备；取消/销毁无旧回调。报告首次、P50/P95/最大，实际show/布局/命中和物理反馈分别计时。 |
| 动画与定位 | 屏幕录制/帧时标，真实鼠标与物理键盘；减少动效开关 | 无空白闪烁/标题失活跳变、无裁切/越界、返回焦点正确；P95输入到可见帧预算由同机前置测量冻结。设计时长不能当响应时延。 |
| 10分钟问题 | B1与C等时长至少10分钟，推荐各30分钟×3轮，AB/BA交错；空闲与真实游戏活动分别跑，0/5/10/30分钟重复所有顶部控件 | 不再出现长等待，实际输入到帧尾部不随运行恶化；有退化必须关联UI栈/IO/长任务而非猜测。660秒对31秒历史对照不合格。 |
| 内存/CPU | 完整进程树按native/browser/renderer/GPU/utility分解；固定>=10秒到末样本−2秒；轮内中位、跨轮中位与峰值 | 保留历史Private增量≤max(B0的5%,30MiB)、单核CPU增量≤0.5百分点；同时C的稳态Private应低于B1（超过测量噪声），否则“降低内存”未达成。历史P门槛未过。 |
| 句柄/线程/进程 | 增补PerformanceSampler字段、socket计数、订阅/定时器/任务与renderer生命周期；同样50轮+30分钟趋势 | 结束并冷却后返回B1正常波动带；波动带由改动前重复空闲样本冻结，不能事后调整。无每轮线性增长/残留worker；泄漏疑点需heap/ETW证据。 |
| 资源/日志开销 | 慢盘/拒写/高频事件、终端显隐；记录队列、drop、批写与UI线程时间 | 缓冲有界、来源结果正确、没有同步UI写盘/全量重复序列化，不能以丢日志隐藏业务失败。 |
| 缓存 | 可写/不可写安装、双实例、正常退出、异常终止、PID复用、reparse、磁盘满 | 正常删自身session目录；异常受控回收；用户数据/静态资源/他实例不受损；容量/Hidden/ACL证据。 |
| 加速和协议 | 第8/9节逐入口真实用户流程、直连/节点两路与错误注入 | 账号与正常使用、恢复/退出语义、下载完整性/失败回退均有独立结果；缺条件仍待验。 |

噪声冻结要求：在改动前预先选择同机重复样本、统计口径和容许偏差，形成一页带数字的补充基线并交用户确认后用于性能判定；不得边看候选边决定门槛。当前能依据的硬数据只有历史内存/CPU门槛，启动/输入绝对目标未获足够测量支持。若用户本次批准D7，即授权按此方法采集，未授权事后降低完成标准。

设备矩阵：本机QWQ用于Windows集成；另需16GB实际机器（未确认）和稳定Windows11/目标最低支持系统验证。至少1366×768与1920×1080工作区、100/125/150/200%缩放、混合DPI双屏/负坐标、任务栏边界、物理鼠标键盘与触控适用场景。浏览器480/683、1366等CSS尺寸是补充，不替代多DPI。账号、真实游戏、Steam注册邮箱/验证及可用节点由安全界面/环境提供；不可由对话获取秘密。跨主机只传源码/公开资源/脱敏证据，不传profile、token或许可密钥。

构建与回归：前端tsc+vite生产构建；WinUI Shell/Launcher与适用Core/Resources项目x64构建；.NET测试显式`-p:Platform=x64`并逐项报告跳过；LoginBridge最终内嵌脚本Node协议夹具；原生生命周期、物理输入、DPI和网络验收。构建输出进入新隔离artifacts候选目录，核对source-identity与二进制哈希；不覆盖`dist-win-x64`、`installer_output`等正式输出。本阶段只通过前端类型检查。

## 12. 三分支文件归属与接口契约

审批后由Kettu推进并行步骤，不由本会话提前启动、跳步或结束。当前单机足以并行源码工作，但同一台机器的性能/原生焦点验收排他执行。远端未配对时不安排跨主机；未来有兼容Windows主机再核对工具链、资源哈希、许可与秘密边界。

| 文件/服务边界 | 单一修改责任方 | 其他分支如何接入 |
|---|---|---|
| StartupCoordinator、Program.cs、App.xaml.cs、CoreApp生命周期、模块契约新文件 | A启动运行 | U/N提交注册适配器/描述符，A修改唯一组合根；不能三个分支各写App.xaml。 |
| Common/Diagnostics、PerformanceSampler、RuntimeOutputBuffer、SessionCacheManager、RuntimeSlotSnapshot | A | U/N只消费统一事件/快照，新增来源动作映射由A核定schema。 |
| WebViewEnvironmentManager、共享HeroWebSurface生命周期 | A | U通过surface接口提出显示/挂起/首帧需求；N通过认证环境工厂请求专用路由，不直接改共享环境参数。 |
| StartupSplash.cs、Splash.tsx、所有src-ui展示、bridge.ts/style.css/入口、SettingsWindow各UI partial、SettingsWebProjection、SettingsTerminalDock | U界面设置 | A提供早期boot状态和生命周期，U单独修改展示文件；N提供只读登录状态DTO。 |
| MainWindow.xaml.cs及MainWindow.HeroUI/显示/焦点、HeroOverlayWindow、WindowDockController | U | A/N把非展示逻辑抽到各自新partial/服务，U负责大文件消息路由接线；避免同文件互改。 |
| LoginBridge/shared及channels、Entries/登录能力、LoginStatePolicy、GmRequestHost、GmStorageHost、账号清理与网络路由 | N渠道网络 | A提供中枢/事件/安全路径接口，U接收状态/命令；新MainWindow.ChannelProtocol.cs由N实现，唯一调用点U接入。 |
| GitHubUpdateService、CredentialStore.cs、IDirectedTransport/路由策略、网络测试 | N | ClientUpdateSession消费下载接口；不得N另建日志/cache中枢。 |
| ClientUpdateSession、OverwriteUpdater、UpdatePackageTrust.cs、BrowserProfilePolicy.cs、资源/缓存归属与ClientUpdateWindows业务生命周期 | A | N提供流/完整性元信息，U拥有ClientUpdateWindow展示；共享新契约归A。 |
| package.json/package-lock.json、前端构建配置 | U | 无批准不升级/新增Pro素材；依赖变动通过A集成登记。 |
| csharp-components.lock.json、Resources/Payload验证、Directory.Build.props/项目依赖接线 | A为唯一维护人 | N修改LoginBridge源模块，组装派生脚本；不得修改第三方锁摘要绕过不匹配。新依赖先列许可证/尺寸/用途。 |
| 共享旧验收清单/主目录整合/候选构建指纹 | I集成步骤负责 | A/U/N各写独立测试与证据文件；I合并，不在并行分支共同改一份报告。 |

接口冻结v1：A拥有`ModuleDescriptor/ModuleSnapshot/ModuleCommand`、`RuntimeEvent`、`RuntimeSlotSnapshot`、`SessionCacheLease`及认证环境工厂签名；U拥有Web消息外形与可访问性表现，字段与A/N共同确认后由单方提交；N拥有`ProviderDescriptor/AuthAttempt/AuthSessionSnapshot/IDirectedTransport`。统一字段携带schemaVersion、operationId、generation；无秘密的DTO可以跨进程/前端。秘密仅在受限授权脚本、隔离认证WebView与宿主安全服务之间经专用白名单通道流转，禁止进入普通React DTO、通用事件、终端或日志；授权脚本不得向游戏页暴露可复用凭据。消费者遇新字段忽略，未知命令拒绝并记录错误码；变更接口先修改契约版本和调用者编译检查，不靠复制同名DTO。注册顺序、取消/超时、singleflight、错误码、事件结束语义和释放所有者随契约一并固定。

并行前的必要基线接力：A作为第一组合根责任方先核对60文件清单与主目录最新状态，将现状按原字节受控备份/快照（含未跟踪Splash），为三个工作树提供相同基线。既有改动单独保留归属，不从旧6f927fa覆盖主目录；不`git add -A`混收，不擅自清理用户改动。共享基线与契约就绪后，U/N可继续各自文件；契约需要变化时由责任方出一次变更，其余消费，避免三份独立“中枢”。

集成时重新核对主目录HEAD/脏文件及快照哈希；主目录若又变化，做三方比较和按文件合并，冲突由责任人解决，不能硬重置。隔离成果最终安全整合回主目录；保留Payload原始字节、用户本地资源与恢复备份。当前步骤只提交自己的方案文档，不切分支、不推送、不创建PR、不把60个用户文件收入本分支。

## 13. 交接、待决条件与完成定义

本步骤交付：本方案文档artifact；仓库同文档`docs/experience-foundation-plan/PROPOSAL.md`；60文件基线清单；本阶段验证与引用索引。市场工作流library/marketplace为空且signed_out，流程为专门编排；本方案没有宣称采用市场模板。

批准之前不实施产品改造。仍待用户确认：D1–D7的关键取舍，尤其D2预热/驻留、D5节点和网络/分发权限、D6安装不可写降级和容量策略、D7实际设备及延长观察。账号/邮箱验证码只在安全界面完成；当前16GB/混合DPI实机、完整渠道账号、授权加速节点和可信签名非生产测试包均未确认。

后续每个实现步骤交付源码commit、构建指纹、12项矩阵更新和可追溯原始证据；集成步骤逐项复测并由**独立于实现分支的评审者**审查，发现缺陷按A/U/N归属返工。浏览器改动须在Kettu浏览器实际打开检查；Windows真实窗口/物理键盘/多DPI/冷热启动/重复开窗/至少10分钟资源与输入、各渠道真实使用、加速回退与缓存清理全部按批准基线验收。缺条件写待验，冒烟/源码字符串测试/聚合脚本不等同完整验收。

最终完成须有用户最终验收；本阶段方案审批不等于产品验收、发布批准或正式安装输出授权。不会自动发布、上传或覆盖正式安装产物。
