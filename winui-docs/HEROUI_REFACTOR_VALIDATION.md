# HeroUI 界面与登录桥改造验证

日期：2026-12-07，Asia/Singapore。最新独立可运行包：[artifacts/goal-ui-paused-package](../artifacts/goal-ui-paused-package/)，入口 Jinnangdai.exe。版本仍为 **1.0.4**，根 version.props 未修改。未停止用户程序、未覆盖生产安装、未签名或发布。

按用户“趋于完善后可以暂停”的要求，本阶段交付后暂停目标，保留文末的未验收事项。覆盖清单及九分类库存索引见 [HEROUI_COVERAGE_AUDIT.md](HEROUI_COVERAGE_AUDIT.md)。

## 本阶段实现

主窗加载、失败、安全重试、扫码全过程、官方授权网页外壳、渠道子页面加载/错误反馈、多标签关闭确认均改为实际 HeroUI Spinner / Alert / ProgressBar / Modal / Button。它们复用现有 Dock 的同一 WebView：平时 64 DIP，需要主状态时展开，结束后收起，不新增常驻 renderer。原 WinUI 状态机作为隐藏 backing model 和 UI 故障回退，停止隐藏原生进度动画。

授权正文继续由受来源限制的原生 WebView 承载，React 只接收非敏感状态和矩形。回调绑定当前状态 ID，拒绝旧尝试；二维码图片缓存离开状态时清除。授权 viewport 按页头/页脚/滚动和尺寸更新，缩放时先隐藏旧矩形，避免遮挡操作按钮。窄窗口 Modal 限制在 Dock 以下，二维码可缩放，说明与取消按钮完整可见；原生网页容器取消 transform 缩放动画。

顶部拖窗根据真实交互元素几何设置原生 Caption 矩形，覆盖标签列表空白、品牌区和 Dock 上下留白，保留按钮/标签交互和 Windows 顶边缩放。使用实际 OS 鼠标验证拖动、双击最大化/还原和标签点击排除。

设置投影补齐 Alert 标题、消息、严重级别和可见性，以及 ProgressBar 数值、范围和不定进度；搜索包含标题。Disclosure 同步初始状态并支持双向展开。凭据搜索无匹配与空凭据箱分开显示，51 条验证夹具检查分页。终端突发日志、暂停/恢复、筛选和清空已验证。

移除主窗 ready 时自动预热菜单宿主，仅在悬停/焦点有交互意图时准备；每所有者最多一个空闲宿主，30 秒释放。设置准备后未显示则 20 秒释放。Toast 首次需要时加载，待显示队列最多三条；关闭时清理观察器、订阅、视图和计时器，已移除的标签不再被观察器保留。

最后修复重复悬停 Tooltip：主窗原来创建没有 Content 的本地 Tooltip root，实际内容在另一个 HWND；菜单替换宿主后本地展开状态可能陈旧。主窗现在使用有界悬停计时器和键盘可见焦点触发独立宿主，移出、失焦、按下和卸载均清理。可见内容仍是实际 HeroUI Tooltip；设置等非主窗按钮继续使用正常 HeroUI Tooltip 结构。

## 最终验证与证据范围

| 验证 | 结果 |
| --- | --- |
| 严格构建 | 最终 x64 Debug、Release，TreatWarningsAsErrors=true 均退出码 0。Release 使用 artifacts/ui-unification-native-resources.bin。 |
| 前端 | tsc --noEmit 和 Vite 生产构建通过，最新前端进入加密 DLL；CSS 525.53 kB，gzip 51.69 kB。 |
| 自动测试 | **701/701，通过 701、失败 0、跳过 0**：[goal-ui-paused-final.trx](../src-csharp/Jinnangdai.Tests/TestResults/goal-ui-paused-final.trx)。 |
| 完整实际窗口整轮 | [goal-ui-stage3-smoke-1/report/result.txt](../artifacts/goal-ui-stage3-smoke-1/report/result.txt)：**HERO_SETTINGS_PASSED**。包括九分类、动态反馈、凭据、终端、真实拖窗、主窗各状态、菜单、通知及生命周期。该整轮在最后 Tooltip 计时器修复之前。 |
| 最后 Tooltip 专项 | [goal-ui-tooltip-final-1/report/result.txt](../artifacts/goal-ui-tooltip-final-1/report/result.txt)：**TOOLTIP_ONLY_PASSED**。真实 WinUI/WebView、屏外隔离 HWND，CDP 虚拟指针三轮悬停/移出/菜单替换/再悬停；不是 OS 鼠标测试。 |
| 最后新增窄窗口/键盘断言 | goal-ui-final-smoke-5 前半段通过二维码完整性、窄授权 footer、正文及取消真实 OS 点击、Ctrl+Tab、Inline 关闭并恢复 Grouped。该轮之后 Tooltip 失败，因此只记录已通过的断言，整轮记为失败。 |
| 设置库存 | [coverage-inventory.json](../artifacts/goal-ui-final-smoke-5/report/coverage-inventory.json)：九分类当前节点及实际 DOM 控件，脱敏、不含输入值。此文件在该轮后续失败之前成功写出。 |
| 最新独立包启动 | artifacts/v103-repair/startup/goal-ui-paused-{1,2,3}/monitor.json：三轮 12 秒夹具均通过、退出码 0；进程失败 0、恢复 0、关联 Windows 原生崩溃事件 0。 |
| 发布完整性 | [goal-ui-paused-package-validation.json](../artifacts/goal-ui-paused-package-validation.json)：73 个清单文件校验通过、版本 1.0.4、原生归档可读；20 个 UI 加密资源在内存读回并逐个匹配最终前端构建，无明文 UI 文件夹/HTML/JS/CSS，不解密落盘。 |

本阶段没有在最后修改后重新声称整个 OS 鼠标套件通过。用户桌面活动会改变前台焦点；测试发现目标被覆盖或没有前台时停止/失败，不继续向其他窗口发送输入，也没有为通过测试持续抢占用户桌面。

## 实际窗口检查细节

goal-ui-stage3-smoke-1 完整整轮中：

- 设置冷开 893 ms，准备约 474 ms，准备后显示 33 ms；深/浅色热渠道菜单 26/30 ms。它们是单次场景记录，不能承诺所有环境的打开速度。
- 真实 OS 鼠标拖动设置及预加载设置；主窗空白标签列表、品牌空白、Dock 上下留白拖窗；双击最大化/还原；标签点击不移动窗口。顶边约 3 DIP 实测保留缩放功能。
- 87% 手动输入、88% 键盘微调和调整框、保存时间；九分类遍历、动态 Alert/ProgressBar、折叠区双向同步。
- 凭据昵称卡片、不透明 ID 一次路由、删除取消，51 条夹具分页 24→48 和搜索恢复；React 中没有账号/密码/token。
- 终端 DWM 可见接缝 0 物理像素；内嵌高度比例 0.34999796147；往返不用关闭；600 条突发日志前端上限 400，暂停/恢复/错误筛选/搜索/清空。
- 扫码加载、图片、手机确认、交换、错误与取消；拒绝旧 ID。官方网页原生正文实际点击对齐，取消释放控制器；渠道子页面加载/错误/重试/成功/返回及关闭释放。
- 主窗加载失败、安全重试和诊断入口；关闭确认取消保留标签、确认路由正确，结束恢复 64 DIP。
- 渠道分类及扫码/网页登录子页、更多、标签列表、昵称/渠道搜索；菜单复用与陈旧关闭拒绝；480～1366 物理像素反复缩窗，选中标签和指示器对齐。
- 主窗四条通知最多保留三条，替换时复用宿主，最后关闭释放；实际 HWND region 排除外部原生画布，深浅色桌面截图通过。
- 4399 本地表单查询/填充/明确提交一次；普通填充不自动提交、外来源拒绝。未访问真实账号。
- 设置及菜单 20/30 秒期限配置，使用缩短的实际 DispatcherTimer 验证回收；关闭所有者释放，重开设置创建新 WebView。

## 性能与内存对照

基线仍为 artifacts/popup-native-fix-package，没有挪用更早版本的下降结论。原始单次样本 528.73 MiB / 8 进程保留在 artifacts/popup-native-fix-performance.json。本阶段对基线和最新独立包各测三轮，使用各组中位数。每轮单标签、无外部脚本、GPU 开启、12 秒，均使用实际 WebView2 159.0.4402.43 beta；取客户端及子进程合计的最后周期样本。

| 样本 | 启动 ms | 采样 ms | 进程 | 私有 MiB | 工作集 MiB |
| --- | --- | --- | --- | --- | --- |
| goal-ui-baseline-1 | 770 | 10908 | 8 | 532.98 | 821.70 |
| goal-ui-baseline-2 | 766 | 10945 | 8 | 529.90 | 814.94 |
| goal-ui-baseline-3 | 801 | 11010 | 8 | 536.88 | 824.26 |
| goal-ui-paused-1 | 922 | 11139 | 7 | 483.05 | 737.83 |
| goal-ui-paused-2 | 917 | 11135 | 7 | 482.34 | 739.63 |
| goal-ui-paused-3 | 891 | 11120 | 7 | 484.14 | 740.71 |
| 中位数：基线→最终 | 770→917 | 10945→11135 | 8→7 | 532.98→483.05 | 821.70→739.63 |

私有内存中位数减少 **9.37%**，工作集减少 **9.99%**；最新三次私有内存范围 482.34～484.14 MiB。取消无意图菜单预热后，三次启动样本均少一个进程。**启动时间没有改善**：最终 891～922 ms，基线 766～801 ms；后续仍需测量和分析，不能描述为启动提速。

完整原始数据和范围：[goal-ui-paused-performance-comparison.json](../artifacts/goal-ui-paused-performance-comparison.json)。每次 monitor.json 及 data/local/logs/client.log 均保留。两组按时间顺序、没有交错或随机运行；采样时间差约 0.2 秒，缓存、桌面负载及运行时后台工作可能影响数字。三次短合成启动不代表真实游戏、长期泄漏或实际账号场景。

中间 goal-ui-stage2-{1,2,3} 的中位数 491.01 MiB 是历史结果，不能作为此最终二进制数据。更早 ui-unification-final-* 的单/三/六标签结果同样只保留为历史证据。

## 包与加密资源

新建独立目录，没有覆盖任何旧包。以已验证 stage2 包的相同运行依赖为基础，检查 Common、Assets、Client.exe、deps、runtimeconfig 与最终 Release 输出哈希一致，再复制最新 Shell Client.dll 和 Resources.dll、重新生成并验证清单。三轮均从新目录入口独立启动。

| 文件 | SHA256 |
| --- | --- |
| Jinnangdai.Client.dll | BA732A71BFE6CF2A7EC4038D30BBF94498566FD6052F1A7E54F9FCFF8B40B54A |
| Jinnangdai.Resources.dll | 0CEC8182E5204241F7870D960BE019794FE4F217E56ECD318494B5CB9E95D7CA |

UI Brotli 压缩及认证加密后嵌入 DLL，运行时内存提供，不在包内生成明文 UI 文件夹。Debug/Release 构建资源分目录。本机既有 HeroUI Pro 授权继续使用；没有把授权密钥写入源码、日志或包。

## 保留的失败记录及修正

| 记录 | 结果和处理 |
| --- | --- |
| goal-ui-stage2-smoke-7 | 原测试 y=3 命中正常 Windows 顶部缩放区，改为分别验证顶边缩放和 y=10 的可用空白拖窗；stage3 整轮通过。 |
| goal-ui-final-smoke-1 | 测试 JS 返回 HTMLElement，经序列化成为 null，不能 GetBoolean；改显式 Boolean，测试自身问题。 |
| goal-ui-final-smoke-2 | 菜单动画等待期间 lease 失效；WaitOverlay 增加等待后重新检查和失败 DOM 诊断。该轮整体失败。 |
| goal-ui-final-smoke-3/5 | 更多/历史菜单之后重复悬停 Tooltip 未显示；修复空本地 Tooltip root 与独立宿主的状态不同步，最后三轮专项通过。上述整轮仍记录失败。 |
| goal-ui-final-smoke-4 | OS 拖动目标被其他窗口覆盖，保护检查拒绝发送输入。 |
| goal-ui-final-smoke-6 | 设置目标 foreground=False，真实拖动未移动 HWND；不作为产品拖窗修复失败或通过的依据，保留焦点干扰事实。 |

早期 final-smoke-2/3 的分类库存曾读取旧 backingPanel，已改每次读取当前分类，可靠库存使用 final-smoke-5。没有删除失败证据。

## 前轮仍有效的历史证据

| 记录 | 适用范围 |
| --- | --- |
| popup-native-fix-12/report/result.txt | 前轮原生白边裁剪、设置拖动和菜单有界复用整轮通过；该包后来被用作本阶段内存基线。 |
| popup-prepared-only-1/report/result.txt | 预加载设置后真实 OS 拖动通过。 |
| ui-unification-smoke-25 / ui-unification-smoke-dev-25 | 正式版禁用市场、隔离 Dev 二进制开启/关闭第二页；根版本未改变。 |
| ui-unification-wegame-live.log | QQ/微信交替各三次，6/6 获取二维码；未扫码授权真实账号。本阶段没有重复真实授权。 |
| ui-unification-installer-host-final/summary.json | 前轮隔离安装器 host 10/10 和 Inno Setup 预检通过；本阶段没有生产覆盖安装。 |

## 复现

~~~powershell
# 最终自动测试
dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -c Release -p:Platform=x64 --logger 'trx;LogFileName=review-new.trx'

# 严格 Release，路径按本机 Visual Studio 安装
& 'F:/VisualStudio/Enterprise/MSBuild/Current/Bin/amd64/MSBuild.exe' src-csharp/Jinnangdai.Shell/Jinnangdai.Shell.csproj -t:Build -p:Configuration=Release -p:Platform=x64 -p:TreatWarningsAsErrors=true '-p:NativeResourceArchivePath=E:/Desktop/jinnangmiaoji/jinnangmiaoji_dev/artifacts/ui-unification-native-resources.bin'

# 需要 Debug 构建；虚拟指针专项，不移动用户鼠标
./scripts/test-heroui-native.ps1 -Name review-tooltip-new -TooltipOnly

# 完整套件需要用户桌面不受其他操作干扰，会移动隔离窗口和鼠标
./scripts/test-heroui-native.ps1 -Name review-full-new

# 同场景性能，使用新 Name，顺序运行，不和构建/窗口测试并行
./scripts/test-release-startup.ps1 -Name review-startup-new -Scripts none -Tabs 1 -Seconds 12 -NoSupervisor -PackageDirectory ./artifacts/goal-ui-paused-package
~~~

所有原生 UI/性能测试使用新的隔离数据目录并包含 .diagnostic-sandbox，不能指向真实账号目录。脚本 Scripts=none 不读取用户插件索引。测试只操作隔离 HWND，不停止用户正在运行的软件。

## 暂停时的剩余验收

真实账号扫码/网页登录、验证码、二次验证、令牌过期和实际插件组合未验收；不以二维码获取或本地表单夹具替代真实授权。跨 DPI、拖出独立窗口及最后完整 OS 鼠标套件仍需用户方便时复核。没有同账号同游戏的长期内存测试，启动耗时仍有优化空间。

远程插件市场目录未配置，Dev 门控和页面壳已经实现，界面提示尚未开放。原生文件选择器、授权正文和紧急恢复/回退保留原生能力，不计为 React 页面迁移。旧 PromptSaveCredential 当前没有调用，正常流程验证登录后自动保存。没有签名发布、覆盖安装或系统 WebView runtime 更新。

## 窄窗口实拍及界面证据

以下两张来自 goal-ui-final-smoke-5 已通过的前半段；该轮最终失败原因另见上表，不把截图当作整轮通过证明。

![窄窗口扫码夹具](screenshots/heroui/goal-main-qr-small.png)

![窄窗口官方授权壳及原生正文夹具](screenshots/heroui/goal-main-web-small.png)

本阶段整轮的实际桌面深色通知、渠道菜单和主窗各状态原图保留在 artifacts/goal-ui-stage3-smoke-1/report/；旧图片仅作对应历史版本参考。
