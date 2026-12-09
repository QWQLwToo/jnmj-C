# 锦囊妙计 UI 与独立更新窗口：范围与性能基线确认

主目录后续实施：[2026-12-09 预加载、顶部长时交互与后台更新](IMPROVEMENTS-20261209.md)。用户已授权继续，Splash 已改为实际 HeroUI React；首帧/共享设置/终端取消竞态定向修复已复测，清单见 [Splash 与预加载验收](splash-preload-acceptance.csv)。标准候选 P 的短测/五分钟 Private 仍超限，更新 Q 聚合生命周期通过但真实安装/16GB/完整逐实例未验；旧文中的“待开始”仅保留为历史，不宣称四项目标完成或可发布。

第9轮验收索引已覆盖 172 个逻辑控件，明确保留用户缩减范围内的基础结果与完整验收的待办。见[本轮交接](STEP4-ROUND9.md)。

第8轮实际运行记录含同字节直启及启动器的限定通过、同方法 30 秒参考和历史失败。见[第8轮复测](STEP4-ROUND8.md)。

最新更新交接：[第3步第8轮：按意图加载后的更新窗口](STEP3-ROUND8.md)。承接前步现源，产品源码未改；重建诊断包、唯一一场直启定向运行完整通过，保留旧启动器失败及性能/安装未验证，不宣称四目标或发行批准。

最新定点返修：[第2步第7轮：按意图加载设置与终端](STEP2-ROUND7.md)。取消启动时无意图的设置/终端绘制；固定窗口三包各1×30秒Private679.85/837.70/574.43MiB，一场意图加载和自然回收原生冒烟、13项定点单测通过。只认定局部改善与本次单场参考预算内，不认证原完整性能门槛；历史启动器失败、全矩阵/16GB/安装缺口继续保留。现代Splash与安全合并仍待独立复核后收尾。

最新复测：[第4步第7轮：精简复测与短时资源风险](STEP4-ROUND7.md)。同字节直启完整通过；启动器场被QQ前台切换中断，保持运行未通过/后续未验证。当前标准与准确前包各1×30秒参考：Private709.60→814.97MiB超原参考预算，后段回收不代表稳定达标；定点退回启动/预热资源问题，不重开完整矩阵，不宣称四项目标或1.0.5可发布。

最新定向收尾：[第3步第7轮：顶部更新入口归因](STEP3-ROUND7.md)。补齐命令/来源/显示/菜单释放顺序；新复现场为点击关闭中菜单的诊断前置竞态，修正前置后唯一复测完整通过。3场2通过/1失败原样保留，无新启动器配对或性能长测，不宣称四目标或可发布。

最新复测：[第4步第6轮：必要复测](STEP4-ROUND6.md)。基础5组与默认布局通过，原生3场2通过/1未通过：预热到期和启动器设置入口通过，顶部更新入口仍超时、完整退出未走到，结论“更新窗口需要修复”。未扩大矩阵，未宣称四目标或1.0.5发行包通过。

最新复测：[第4步第5轮：精简复测与界面返修](STEP4-ROUND5.md)。基础5组及图标/侧栏3组通过；原生2场均未通过（预热到期检查、设置入口前台超时），未扩大矩阵。用户确认默认尺寸按截图、仅移除侧栏顶部应用Logo（保留分类图标和标题栏Logo），交回界面实施；不代表原四目标或1.0.5发行包通过。

最新收尾：[第3步第5轮：独立更新与图标/侧栏适配](STEP3-ROUND5.md)。按用户追加要求补齐下拉菜单/九分类图标、折叠轨道与窄窗抽屉；最终组件回归通过，原生直启/显式退出的前台准备失败仍保留。不是完整四目标或发布批准，详见该报告逐场结果与未验证边界。

最新返修：[第2步第5轮：顶部/设置缓存所有权返修](STEP2-ROUND5.md)。已将程序化焦点与键盘可见焦点分离，修复设置/菜单缓存被焦点归还重新预热及启动菜单 host 首次使用后仍跳过到期的问题；同场原生两组各50次、自然等待60秒通过。第4步第4轮的其他失败和未验证项仍保留，不代表原四目标完成。用户计划原目录转为1.0.5；本轮未改版本或发布，正式包仍需独立复核。

最新验收：[第4步第4轮：缩减基础验收](STEP4-ROUND4.md)。用户要求大幅收窄范围；仅基础冒烟5组通过，完整原生失败、缓存释放问题和未验证项保留，本步结论为“界面需要修复”，不代表原四目标完成。

最新实施交接：[第3步第4轮：共享窗口返修后的更新验收](STEP3-ROUND4.md)，承接[第2步第4轮菜单与设置缓存返修](STEP2-ROUND4.md)。本轮补验真实设置20秒缓存到期与后台更新独立性、活动更新菜单及关闭终态；历史失败、关键签名安装前提和逐控件缺口仍保留，不代表四目标完成或发布批准。旧[第4步补测](STEP4-SUPPLEMENT.md)、[原第3轮报告](STEP4-ROUND3.md)、[第3步第3轮关闭终态取证](STEP3-ROUND3.md)、[第4步第2轮退回](STEP4-ROUND2.md)、[第3步第2轮](STEP3-ROUND2.md)与[第2步第2轮](STEP2-ROUND2.md)保持历史原样；旧性能不替代当前新标准包复测，后文初始范围和基线不改写。

后续实现记录：[第 2 步：顶部与设置交互](STEP2.md)、[第 3 步：独立更新窗口](STEP3.md)、[更新窗场景验收](step3-update-acceptance.csv)、[第 4 步：交互与性能复测](STEP4.md)。本文件保留第 1 步历史基准，不将其旧包数据混作准确源码前测。

日期：2026-12-08（Asia/Singapore）
工作流第 1/5 步；提交用户审阅，不代表四项目标完成。

## 1. 审阅结论与必要选择

已完成目标目录只读盘点、版本与本地依赖核实、官方参考核对、逻辑控件清单和三轮隔离测量；未改产品代码、未重建当前源码、未安装或发布更新。

用户已明确确认，不重复索取：

- 源码基准：“以目标目录当前内容为准，后续先安全同步到任务分支（建议）”。
- Pro 授权：“确认已有有效 Pro 授权，后续继续沿用”。无需提供密钥；未读取或展示凭据。

请审阅剩余决策；接受本报告即采用以下建议，如需调整请在工作流审阅中退回说明：

| 项目 | 建议与取舍 |
|---|---|
| 实现基准 | 先安全同步目标目录用户改动到任务分支；同步后构建准确源码基线、采集前测，才开始产品修改 |
| UI 范围 | 保留 WinUI + WebView2 + React/HeroUI 和现有版本；完善顶部、设置九分类及相关覆盖层，不迁移回 Electron、不做全应用重设计 |
| 独立更新窗 | 一个应用级会话、一个顶层 WinUI 窗口，跨主窗口复用；独立于设置，但不是独立进程 |
| 隐藏与退出 | X/Alt+F4/隐藏只隐藏更新视图；应用仍运行时任务继续；真正退出应用需提示并停止应用所属任务 |
| 安装 | 下载完成仅进入“已就绪”；校验通过后另行明确确认安装。本任务只做隔离测试，不安装生产更新 |
| 性能环境 | 接受本机约 47.38 GiB 为明确标注的可比环境参考；16 GB 实机、当前源码与真实控件响应仍需补验 |
| 验收门槛 | 采用第 7 节拟议门槛；不把 WM_NULL 当成点击时延，不以均值掩盖尾延迟 |

关键限制：本步前测是既有包参考，不是当前脏源码准确基线。下一步必须在产品修改前补齐；如无法构建或运行，停止报告阻塞，不能以旧包代替源码前测。

## 2. 代码基准与用户改动保护

目标目录：`E:\Desktop\jinnangmiaoji\jinnangmiaoji_dev`。
本步工作树：`E:\Desktop\jinnangmiaoji\jinnangmiaoji_dev-worktrees\kettu-edesktopjinnangmia-5f3f066b`。
任务分支：`kettu/edesktopjinnangmiaojijinnangmiaojidev`。
盘点时两者 HEAD：`93388c9b9b4641bd1c0a23cc746a2444f25ce697`。

目标目录存在未提交的 WinUI/HeroUI 迁移，任务工作树仍是旧版 Electron 快照。主目录共 473 条变化：200 条已跟踪改动或删除、273 个未跟踪文件。不能仅按分支 HEAD 判断实际栈，不能直接在旧快照上实现。

[source-snapshot.json](evidence/source-snapshot.json) 记录状态及 268 个相关源码文件 SHA-256。范围指纹 `c82b0e3a91d29c2350a7afa3bd478e8658ac078c6a1cbebf0bf16e548bfe504a`，并非全目录或私有数据备份。结束复核 268 文件零哈希变化、473 条状态一致、包哈希不变、无客户端遗留，见 [final-safety-check.json](evidence/final-safety-check.json)。

下一步同步要求：

- 重新核对源目录与任务工作树差异，先保存可恢复的源码清单/快照再同步，保留本步报告。
- 精确同步源码、项目配置、资源输入及已删除的退役文件；不覆盖 `.git`，不搬账号、浏览器资料、凭据、证书、临时产物或 `node_modules`。
- 被忽略但构建必需的小抄/锦囊袋输入位于 `src-csharp/Jinnangdai.Resources/Payload/`；本地核验后按现有策略供构建使用，不自动提交私有载荷。
- 遇并发修改或冲突先停止确认；不重置、不丢弃改动、不切分支、不推送。本步未同步产品源码。

## 3. 实际平台、宿主、依赖与入口

| 层 | 核实结果 | 依据 |
|---|---|---|
| 产品 | 1.0.4，Windows x64 | 目标目录 version.props |
| 原生宿主 | .NET 8 / WinUI，net8.0-windows10.0.19041.0；unpackaged，自包含 Windows App SDK | Shell csproj；最低平台声明 17763，运行兼容性未重测 |
| Windows App SDK | 1.6.250108002 | csproj |
| WebView2 SDK | 1.0.3537.50 | csproj；与测量 runtime 版本分别记录 |
| UI 内容 | React 经 WebView2 呈现；加密资源离线映射至受信任的 https://shell.jinnang.local，受控 bridge 与宿主交互 | HeroWebSurface、bridge 和宿主消息处理 |
| HeroUI | React / styles 均 3.2.8 | package.json、lockfile、已安装包一致 |
| Pro | @heroui-pro/react 1.0.1 | lockfile、本地包，用户确认有效授权 |
| React / React DOM | 解析安装 19.3.1；声明范围 ^19.2.0 | lockfile、已安装包 |
| 其他解析版本 | motion 15.0.1、Vite 7.3.8、Tailwind 4.3.5、TypeScript 5.9.3、React Aria Components 1.23.0 | lockfile、已安装包 |

WinUI 拥有顶层窗口、拖动命中区、关闭/退出、原生授权正文和安装生命周期，React 不替代宿主职责。当前源码启动会准备主界面、设置和终端首帧；不能依历史 README 认定设置完全懒加载。预热与内存的取舍须实测，不能牺牲焦点和状态一致性。

### 授权与私有依赖

Pro 1.0.1 本地包完整；官方 CLI 显示已登录、会话剩余 174 天。登录不等于付费席位证明，有效授权由用户另行确认。未打开认证配置或展示密钥、未购买、未上传。

Pro 1.0.1 声明 HeroUI >=3.2.8、React >=19、Tailwind >=4，与当前版本匹配。本步只验证已安装包和会话，未测试全新环境私有包下载；后续恢复依赖仍可能受网络/注册表权限限制，不得嵌入密钥或提交商业包源码。

### 构建和测试入口（已检查入口，不代表本步通过）

| 入口 | 核实与边界 |
|---|---|
| src-ui：npm run build | tsc --noEmit 与 Vite，本步未重跑 |
| VS MSBuild，Shell csproj，Release/x64 | `F:\VisualStudio\Enterprise\MSBuild\Current\Bin\amd64\MSBuild.exe` 及 C++ 工具链存在；后续优先定向构建 |
| build-csharp.ps1 -Configuration Release -NoPause | 涉及打包/签名，不是纯编译入口；不借此发布或申请证书 |
| dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -c Release -p:Platform=x64 | xUnit 2.9.2、Test SDK 17.11.1 已解析；未执行、不借用历史通过 |
| scripts/test-heroui-native.ps1 | Debug 宿主交互脚本；完整运行会移动鼠标/窗口，须隔离数据和限定范围 |
| scripts/test-release-startup.ps1 | 部分 API 需新版 PowerShell；本机为 Windows PowerShell 5.1，故新增兼容测量脚本 |

Node 24.21.0；仅 .NET SDK 10.0.401，存在 .NET 8 runtime（含 8.0.31）。工具在位不证明 WinUI/XAML 已在此组合下构建通过，准确前测前必须定向验证。

## 4. 官方参考、组件与覆盖边界

官方网页是滚动文档。HeroUI 以本地 3.2.8 文档及 GitHub v3.2.8 源码校对；Pro 页面无 1.0.1 固定快照，使用本地 1.0.1 类型声明检查 API，不能宣称网页全部示例都适用。

2026-12-08 直接 HTTPS 阅读下列官方页面均 HTTP 200；搜索接口无结果，未用非官方教程替代。见 [official-references.json](evidence/official-references.json)。

| 官方参考 | 核对模式/示例 | 采用与未覆盖 |
|---|---|---|
| [HeroUI Tabs](https://heroui.com/docs/react/components/tabs) | 受控选择、溢出箭头、键盘焦点 | 参考选择/焦点规则；排序/拆窗仍由宿主协议，不硬套普通页面 Tabs |
| [HeroUI Switch](https://heroui.com/docs/react/components/switch)；[v3.2.8 源码](https://github.com/heroui-inc/heroui/blob/v3.2.8/packages/react/src/components/switch/switch.tsx) | 受控开关、选中/禁用 | 统一状态源与失败回滚；不解决持久化/并发写入 |
| [HeroUI Animation](https://heroui.com/docs/react/getting-started/animation) | 系统减少动效、data-reduce-motion | 组件、自定义 CSS/WAAPI 和宿主过渡均需检查 |
| [Pro Navbar](https://heroui.pro/docs/react/components/navbar) | Compact、With Dropdowns、floating position | 沿用紧凑顶部；已校对 1.0.1 的 height/position/shouldBlockScroll，不引入营销导航 |
| [Pro Sidebar](https://heroui.pro/docs/react/components/sidebar) | Compact、移动 sheet、快捷键、减少动效 | 设置分类、窄窗/焦点可达性；不覆盖 WinUI 生命周期 |
| [Pro Segment](https://heroui.pro/docs/react/components/segment) | 受控互斥选择 | 主题/密度/模式；后端校验、保存错误由应用处理 |
| [Pro Installation](https://heroui.pro/docs/react/getting-started/installation) | 依赖与安装方式 | 沿用已授权 1.0.1，不升级/购买/复制商业源码 |

本地匹配文档：目标目录 `src-ui/node_modules/@heroui/react/docs/`。

| 区域 | 候选/沿用组件 | 库不覆盖的职责 |
|---|---|---|
| 顶部 | Pro Navbar；OSS Toolbar/Button/Tooltip/Dropdown；参考 Tabs 模式 | OS 命中测试、拖动/拆窗、系统菜单、原生焦点/缩放 |
| 设置 | Pro Sidebar/Segment/ItemCard/EmptyState；OSS Switch/Select/Slider/NumberField/Input/Modal/Alert | 持久化、权限/账号、文件选择、跨窗状态、错误恢复 |
| 更新视图 | OSS ProgressBar/Alert/Button/Modal/Tooltip，必要时沿用 ItemCard | 共享会话、取消、可信校验、提权/覆盖/重启 |

这是兼容性核对后的候选，不为“覆盖”而替换全部自定义控件。优先复用，避免新增常驻 WebView、计时器及重复全量渲染。

## 5. 窗口、控件、状态与交互范围

[ACCEPTANCE.md](ACCEPTANCE.md) 与 [acceptance.csv](acceptance.csv) 共 172 条逻辑验收项；全部标为未运行或待实现，未当作通过：

| 区域 | 项数 | 内容 |
|---|---:|---|
| 顶部与窗口 | 41 | 窗口按钮/拖动、前进后退/刷新、标签新建/关闭/恢复/溢出/排序/拆窗、渠道子菜单、静音、设置/更多、提示/通知 |
| 相关主窗覆盖层 | 10 | 加载、失败重试、扫码状态、授权壳/原生正文焦点、多标签关闭确认 |
| 设置公共区域 | 21 | 窗口、九分类导航、搜索/清除、保存反馈、弹窗、焦点和恢复 |
| 常规与启动 | 4 | 启动、恢复、管理及关联开关 |
| 界面与主题 | 6 | 主题、密度、标签风格、动画等 |
| 账号与登录 | 14 | 渠道、凭据、登录/扫码和关联操作 |
| 游戏显示 | 8 | 尺寸、缩放、布局、恢复 |
| 脚本与插件 | 14 | 管理/启停、导入/编辑/删除、内置更新、异常 |
| 性能与诊断 | 4 | 性能、诊断、日志入口 |
| 隐私与权限 | 7 | 权限/隐私开关、清理/确认 |
| 更新与关于（现有） | 7 | 渠道、检查/下载、版本与说明 |
| 实验性背景 | 13 | 模式、来源、选择/预览、音量/移除 |
| 运行终端 | 8 | 切换、滚动、过滤/清理、窗口生命周期 |
| 拟议独立更新窗口 | 15 | 打开/隐藏/恢复、检查/下载、真实进度、取消、错误/重试、安装/退出/键盘 |

公共场景：R01 单次鼠标；R02 20 次、间隔 50 ms 快速重复与反向切换；R03 Tab/Shift+Tab/Enter/Space/Escape/方向键及焦点归还；R04 100/125/150/200% DPI、窄窗/溢出；R05 动画偏好/减少动效；R06 开关 50 轮、过渡中切换/旧回调；R07 网络/存储/渲染失败和恢复；R08 同条件资源与真实反馈时延。

逻辑模板不等于最终物理控件总数。动态标签/账号/插件/菜单项须按实例展开，窗口按钮组合须拆分结果；不能用“该组通过”替代逐按钮、逐适用场景证据。不适用需说明，不自动算通过。真实业务使用测试数据和替身，外部登录、删除、上传等不自动执行。

运行记录须含构建/资源 SHA、环境、实例 ID、前置状态、操作方法和节奏、断言、结果、截图/日志、未验证原因。保留修复前失败并复测；状态为通过/失败/阻塞/未运行。历史烟测后段曾失败，不冒充本轮当前源码通过。

## 6. 现有更新机制与拟议边界

### 当前事实与缺口

- `Views/SettingsWindow.xaml.cs` 持有 _updater 和 _lifetime，设置窗关闭会取消 lifetime；下载后直接进入覆盖/安装。
- `Core/Services/GitHubUpdateService.cs` 已有 HTTPS GitHub 主机白名单、重定向限制、最大 1 GiB、长度检查、超时和唯一临时文件清理；可注入 HttpClient 供受控测试。
- `Shell/Updater/OverwriteUpdater.cs` 支持可选 SHA-256，但 UpdateCheckResult.Sha256 默认空，检查结果映射未填入，不能称强制完整性闭环。
- ZIP 执行允许文件策略；release manifest 仅存在时校验。下载/安装调用链未发现 Authenticode 发布者校验。
- staging 位于当前用户 LocalAppData 全局路径，不能因测试 profile 隔离就直接调用覆盖入口。
- 安装入口启动可执行文件后请求应用退出，本步未执行。参考包 launcher 为 NotSigned。
- 本步独立检查参考包 manifest：schema 1、版本 1.0.4、73 文件，长度/哈希零不匹配，见 [package-manifest-check.json](evidence/package-manifest-check.json)。清单一致性不证明清单来源或可信发布者。

“保留签名和完整性验证”需保留现有限制并补齐可信门禁。缺可信签名非生产样本/发布者策略时，真实性与安装测试列阻塞；不能把未签名包当可安装合格样本，不能为测试关掉生产校验。

### 提交确认的行为边界

| 操作/状态 | 拟议结果 |
|---|---|
| 顶部、设置或其他主窗重复打开 | 激活同一更新窗/会话，不生成第二个任务 |
| X、Alt+F4、“隐藏” | 隐藏视图，不销毁会话；应用运行时已启动检查/下载/校验继续 |
| 恢复 | 显示真实阶段、字节数/总量/错误；未知总量用不定进度，不虚构百分比 |
| 渠道切换 | 空闲可切；运行中禁用或明确先取消，旧结果不能覆盖新会话 |
| “取消下载” | 取消任务、等待结束并清理部分文件，与隐藏不同 |
| 错误/重试 | 保留阶段和原因，显式重试；禁止重复并行任务/无限重试 |
| 下载/校验完成 | 只进入“已就绪”，不自动安装退出；不可信不得启用安装 |
| “安装并重启” | 明确确认、复查可信性与权限，走适用安装类型；本任务仅替身/隔离目标测试 |
| 真正退出/最后主窗关闭 | 更新进行时提示；取消退出继续，确认退出则结束应用内任务；安装阶段按安全边界处理 |
| 退出应用后仍下载 | 不在默认架构内，须另行授权独立进程/服务；不与“隐藏继续”混同 |

测试优先注入 HttpClient/下载/安装替身与临时目标目录，覆盖超时/断网、长度/重定向/超大包、哈希错误、签名缺失/不可信、磁盘错误、取消竞态与重试。不削弱生产来源白名单。安装替身记录调用，不执行生产安装；可信成功用例需先准备已授权非生产样本与信任策略。

## 7. 前测数据、方法与拟议门槛

### 已运行环境

2026-12-08 09:45–09:47（UTC+8）。Windows 11 专业版 Insider Preview 26220；Intel Core Ultra 7 251HX、18 逻辑 CPU；物理内存 50,873,262,080 字节，约 47.38 GiB，**不是 16 GB 实机**。Intel Graphics、RTX 5070 Laptop、虚拟显示适配器；报告屏幕 2560×1600，DPI 未交叉测量。

对象为目标目录既有 `artifacts/goal-ui-paused-package`，非当前源码新构建。WebView2 runtime 固定 `159.0.4402.43`（应用报告 beta）。现存 Debug client 哈希不同，不混作同一二进制。

- 每轮新数据目录、强制诊断标记，运行 --diagnostic-startup；3 轮 × 30 秒。
- 单标签、无注入脚本、请求 GPU 开启；fixture 拦截页面请求并含 250 ms 心跳，不用真实账号/插件、不运行生产更新。
- 外部枚举客户端、已观测后代和活跃 launcher；请求每秒采样，实际约 1.2–1.3 秒。范围比内部 7 进程统计更广，不混分母。
- 汇总 Private Bytes 与 Working Set（共享页可能重复）。稳态取 elapsedMs >=10000 且 <=最后样本 elapsedMs−2000。
- 内存用稳态中位数；CPU 为增量总和/实际间隔总和，表示单核占比，整机再除以 18。PID 初见 CPU 不计，枚举间短命进程可能漏采。
- WM_NULL 测原生消息循环，p50 中位数，p95 nearest-rank，**不是点击到绘制**。样本少，仅作诊断。
- 脚本不主动 Trim/强制 GC，宿主既有策略保留。未扣诊断/采样开销；短时 synthetic idle 不代表游戏负载/长时空闲。
- 三轮 fixture 均 passed、退出码 0，末尾无客户端遗留；不代表 172 条验收通过。

复现：[Measure-Baseline.ps1](Measure-Baseline.ps1)。同步后确认诊断参数仍有效，用新目录，不覆盖证据：

~~~powershell
.\docs\ui-update-workflow\Measure-Baseline.ps1 -PackageDirectory 'E:\Desktop\jinnangmiaoji\jinnangmiaoji_dev\artifacts\goal-ui-paused-package' -OutputRoot '.\artifacts\ui-update-baseline-repeat-new' -RuntimeDirectory 'C:\Program Files (x86)\Microsoft\EdgeWebView\Application\159.0.4402.43' -Rounds 3 -Seconds 30
~~~

### 既有包参考结果（无后测）

| 轮 | 启动 ms | 组进程数中位 | Private MiB 中位 | WS MiB 中位 | 单核 CPU % | WM_NULL p50 ms | WM_NULL p95 ms |
|---|---:|---:|---:|---:|---:|---:|---:|
| 1 | 832 | 10 | 565.93 | 825.78 | 1.7184 | 0.1314 | 0.2327 |
| 2 | 808 | 9 | 525.52 | 802.79 | 1.6992 | 0.1314 | 5.1372 |
| 3 | 744 | 9 | 560.57 | 814.28 | 2.2185 | 0.12965 | 0.2740 |

跨轮中位：启动 808 ms，Private 560.57 MiB，WS 814.28 MiB，进程数 9，单核 CPU 1.7184%（整机约 0.0955%）。必须保留第二轮 p95 5.1372 ms，不能以跨轮 p95 中位 0.274 ms 掩盖波动；所有已测 WM_NULL 探针响应。

内部 dispatcher 心跳见 [app-performance-log.json](evidence/app-performance-log.json)，也不是控件响应。[原始环境](evidence/raw/environment.json)、各轮 run/samples JSON 已保存，不包含浏览器 profile。[汇总](evidence/baseline-summary.json) 已按原始样本重算零差异，见 [calculation-check.json](evidence/calculation-check.json)。

| 对象 | SHA-256 |
|---|---|
| launcher | `C9AA6547AA0B540AC2A1DEBE59C6FFDA5C2A7BBD31ACE2F791509158E85AAE20` |
| client DLL | `BA732A71BFE6CF2A7EC4038D30BBF94498566FD6052F1A7E54F9FCFF8B40B54A` |
| resources DLL | `0CEC8182E5204241F7870D960BE019794FE4F217E56ECD318494B5CB9E95D7CA` |
| 现存 Debug client（未测） | `9699127C1F83BB1924F5F75EACD3C31DBF6F511FB45043B005605D5C04615720` |

### 后续同条件比较与门槛（待批准，不是达标结论）

同步后先构建准确包、记录 SHA/资源指纹，用同机器、电源/前后台、DPI/尺寸、runtime、标签/脚本/fixture、参数、采样方法和轮数采前测。修改后原条件重跑，不能把旧包与新源码差异直接归因本次修改。

| 指标 | 拟议判定 |
|---|---|
| 内存 | 三轮稳态 Private 中位相对准确源码前测增幅不超过 max(5%,30 MiB)；并列 WS/峰值/进程数，不改统计范围或强制 Trim 伪造优化 |
| 空闲 CPU | 单核占比增加不超过 0.5 个百分点；真实空闲另采至少 5 分钟；隐藏空闲不能新增持续高频渲染 |
| 可见反馈 | 顶部切换/开关/菜单 p95 <=100 ms，设置暖开 <=200 ms、冷开 <=1000 ms；网络耗时与即时忙碌反馈分开 |
| 实际时延取证 | 输入事件到对应可见帧，使用一致单调时钟或视频，每项至少 20 样本，报告失败与最大值；UIA 返回/WM_NULL 不可替代 |
| 重复/竞态 | 20 次、50 ms 间隔，反向切换/过渡中操作不丢状态/留旧回调；明确多次新建动作可追踪，不一律去抖为一次 |
| 50 轮生命周期 | 无僵尸窗口/计时器/任务；回稳 60 秒后不随轮次持续涨内存，超过容差必须排查 |
| 可访问/缩放 | 适用键盘、焦点归还、100/125/150/200% DPI、窄窗溢出、减少动效逐项验证 |
| 更新会话 | 各阶段隐藏/恢复真实状态；重复打开单窗口/任务；隐藏、取消、退出、安装确认分开 |
| 故障恢复 | 注入网络/存储/渲染/校验错误，保存失败、修复与原场景复测及受影响回归 |

这是比较门槛，不是 16 GB 体验认证，不承诺当前已达标。超限需解释或请求取舍，不能静默放宽。

## 8. 已验证与未验证

| 项目 | 本步状态 | 依据或原因 |
|---|---|---|
| 平台、版本、源码差异、包、入口 | 已静态核实 | 不等于新构建通过 |
| 有效 Pro 授权 | 用户确认，本地包/CLI 已查 | authorization.json，不含密钥 |
| 官方参考/版本适配 | 已阅读交叉核对 | v3.2.8、本地 1.0.1；网页仍滚动 |
| 73 文件 manifest 一致性 | 已验证 | 不等于发布者可信 |
| 包参考启动/进程组/消息循环 | 已运行 3 轮 | synthetic、47.38 GiB，非当前源码 |
| 当前源码构建/准确前测/全部后测 | 未运行 | 先安全同步；本步未改产品 |
| 172 项实际控件场景 | 未运行或待实现 | 本步仅盘点，不借历史烟测通过 |
| 实际点击时延、5 分钟空闲、长时游戏 | 未验证 | 本轮仅短诊断与 WM_NULL/心跳 |
| 16 GB 实机、多 DPI/多屏、减少动效 | 未验证 | 非 16 GB；未改显示配置或交叉测试 |
| 外部账号/权限弹窗/插件业务 | 未验证 | 不触生产数据，后续替身或请求配合 |
| 独立更新窗及隐藏/恢复/取消/重试 | 待实现 | 现有生命周期依附设置 |
| 可信签名成功/失败、真实安装/提权/重启 | 未验证 | 参考包未签名，缺可信非生产样本/策略；禁止生产安装 |
| 四项目标最终完成 | 不作结论 | 补齐证据后由独立复核给出 |

## 9. 交接及前置条件

本步仅新增测量工具、文档/脱敏证据和测量目录精确忽略规则。无产品源码/UI/更新修改，无安装器、商店构建、上传或发布。浏览器 profile 留在本机诊断目录但不提交，选定 JSON 进入版本管理。

后续由 Kettu 审阅推进，不自行跳步：

1. 用户审阅本报告范围、边界、门槛及可比环境限制。
2. 下一实现步先安全同步、检查构建/测试可用性、补准确源码前测；关键缺口先报告。
3. 再完善顶部/设置，独立更新窗使用共享会话、可信门禁和隔离测试。
4. 保留逐项失败/修复/复测、同条件前后数据及未验证原因；最终结论由独立复核给出。

附件：[授权/选择](evidence/authorization.json)、[逐项 Markdown](ACCEPTANCE.md)、[验收 CSV](acceptance.csv)、[测量脚本](Measure-Baseline.ps1)、[原始环境](evidence/raw/environment.json)、[第1轮](evidence/raw/run-1.json)、[第2轮](evidence/raw/run-2.json)、[第3轮](evidence/raw/run-3.json)。
