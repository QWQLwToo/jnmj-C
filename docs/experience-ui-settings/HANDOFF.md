# HeroUI 交互与设置完善：分支实现与自验交接

2026-12-10 第 3 轮视觉返工（加载旋转、官网图标、确定性 Escape）见 [REWORK-ROUND3.md](REWORK-ROUND3.md)。2026-12-09 集成退回 U 的事件语义与 Escape 复测增量见 [REWORK.md](REWORK.md)；以下保留初次分支交付记录。

日期：2026-12-09。流程第 3/6 步；本文件只交接 U 界面设置分支，不代表整体任务完成、独立评审通过或用户最终验收。

工作树：`E:/Desktop/jinnangmiaoji/jinnangmiaoji_dev-worktrees/kettu-edesktopjinnangmia-60cc7086`；分支：`kettu/edesktopjinnangmiaojijinnangmiaoj-ui-and-settings`。主工作区仍为 `E:/Desktop/jinnangmiaoji/jinnangmiaoji_dev`，由集成步骤安全合并，本分支没有覆盖、重置或清理它。

## 1. 实现范围与归属

复用既有 HeroUI React/styles 3.2.8、Pro 1.0.1 及暖金色、中文字体、卡片和九分类导航，没有升级依赖、购买模板或新增付费素材。既有 HeroUI Splash、菜单 owner 链闪屏修复、共享设置生命周期和终端有界展示是共同基线，不重复计为本分支从零实现。市场工作流此前为空且 signed_out，本流程为专门编排，不宣称套用市场模板。

| 本分支交接 | 源码与行为 |
|---|---|
| 早期启动展示适配 | `StartupSplash.cs` 消费 A 的注册模块快照、generation、真实阶段/进度/安全错误码，支持资源已预热、内容就绪、可交互的不同目标；保留原生 WebView 故障兜底和兼容重试/退出。 |
| HeroUI Splash 与占位 | `Splash.tsx`、`startup.ts`、`main.tsx`：模块列表不再硬编码为唯一事实；拒绝旧 generation、重复/超长 ID、非有限进度；失败不因进度为 1 被算为成功。懒加载期间显示品牌和当前模块，`BootSurface` 不能替真实界面认证首帧。前端 ID 上限与宿主统一为 96 字符。 |
| 登录状态展示 | `MainWindow.AuthPresentation.cs` / `AuthSessionProjection.cs`：只接收当前可信顶层登录文档，绑定 scope、slot、requestId、provider、documentGeneration 和 session generation；QR 与 web 不可串线。仅白名单 DTO 和静态安全摘要进入 React，不投影 token、二维码正文或不可信页面文案。 |
| 渠道与授权过渡 | 复用同一 HWND 的菜单前进/返回；切换标签时取消旧菜单；`MainWindow.Transitions.cs` 让原生降级动画 latest-wins，HeroUI 模式不再等待不可见原生 Grid 动画；关闭时停止并释放动画。既有 owner 链逻辑保持标题栏稳定。 |
| 菜单与下拉 | `bridge.ts` 从嵌套文字/箭头回溯实际 trigger 进行定位与回焦点；`HeroOverlayWindow.cs` 增加右边界横向翻转；设置 Select 约束宽高、可用高度、长文换行及内部滚动，保留既有进入/退出修复。 |
| 窗口尺寸 | 设置冷创建按 owner 所在显示器及 DPI 计算 1120×760 DIP、工作区最多 85%，围绕 owner 居中并裁边；重开重新裁边，避免旧边界脱屏。没有声称已验证跨屏尺寸记忆。 |
| 系统减少动画 | 原生 `UiMotionPolicy` 同时读取应用开关与 Windows client-area animation；React 同时响应应用开关和系统媒体查询，全局关闭相关动画/过渡。无需等 animationend 才能执行业务。 |
| 真实可交互上报 | 设置要求真实首帧、可见、已加载、可命中且有尺寸后上报 Interactive；外置终端验证实际 dock；内联终端以两帧后绘制回执、尺寸和 revision 校验上报，移除订阅与取消待执行 rAF。 |
| 卡槽口径 | 主标题栏及设置性能页消费同一 `RuntimeSlotSnapshot`；全局/当前窗口/加载中/失败分别展示，拒绝旧 sequence。持久化卡槽编号不等于累计数量；窄标题栏隐藏计数但设置保留。snapshot 生产者由 A 负责。 |
| 诊断退出修复 | 原生自验发现日志关闭等待已停 UI Dispatcher；`DiagnosticFileSink.CompleteAsync` 使用 `ConfigureAwait(false)`，新增停止 SynchronizationContext 回归。此跨归属小修正单独提交 `cdcdf99`，集成时由 A 复核，不另造日志服务。 |

本分支提交：`10d27a8`（早期启动展示适配）、`3b62f71`（界面设置主体）、`6885ecb`（真实首帧/命中）、`cdcdf99`（退出 continuation）、`d5a4713`（隔离进程树采样）、`a21b2ec`（超时断言）、`6ad1ea6`（ID 契约边界）。共同基线 `e52c958` 保留主目录原字节，A 的 `b2a4e6e` / `beed547` 和 N 的 `67ba0d6` / `27a93cf` 已在当前提交链中；它们不是 U 独立实现。

## 2. 官方公开设计参考

先读仓库根 `AGENTS.md` 和本地 Select、Popover、Animation 文档，再核对版本匹配的安装实现。沿用第 1 步方案第 6 节参考，复用布局/状态原则，不导入未授权模板源码。

| 公开参考 | 本次采用 |
|---|---|
| [HeroUI Select](https://www.heroui.com/docs/react/components/select) | 受控选择、触发器定位、键盘和返回焦点。 |
| [HeroUI Popover](https://www.heroui.com/docs/react/components/popover) | 自适应翻转、进入/退出与边界约束。 |
| [HeroUI Animation](https://www.heroui.com/docs/react/getting-started/animation) | opacity/transform、小幅方向过渡、减少动画偏好。 |
| [HeroUI Card](https://www.heroui.com/docs/react/components/card) / [ProgressBar](https://www.heroui.com/docs/react/components/progress-bar) / [Alert](https://www.heroui.com/docs/react/components/alert) | Splash 的模块状态、真实进度、故障反馈。 |
| [HeroUI Pro Navbar](https://heroui.pro/docs/react/components/navbar) / [Sidebar](https://heroui.pro/docs/react/components/sidebar) / [Empty State](https://heroui.pro/docs/react/components/empty-state) | 保留既有标题栏、九分类设置导航和明确下一动作的空状态。官方滚动文档不等于固定 1.0.1 快照。 |

## 3. 十二项需求对应矩阵

下表“自验”仅指明确列出的定向检查；不把聚合场景填为完整业务验收。原始报告及哈希见 `evidence/summary.json`。

| # | U 实现/接入 | 当前证据与结果 | 整体待验/责任 |
|---|---|---|---|
| 1 Splash 预加载 | 注册表展示、阶段区分、真实首帧与可交互回执 | r6 PreparedOnly：2/12 模块、首帧/取消/共享准备/复开通过 | A 模块依赖/真实启动恢复集成；冷/热启动最终基线。 |
| 2 标题栏与登录过渡 | 同 HWND 前后页、旧菜单取消、HeroUI/原生过渡协同 | r6 MotionOnly：渠道/扫码/web 前进返回失活转换 0，同 HWND；错误/取消通过 | 真实登录/物理输入到帧、外部真实失焦。 |
| 3 标题栏及设置下拉 | trigger 回溯、边界翻转、可滚动宽高、自适应与减少动画 | r6 实际宿主窄窗授权几何、设置 480/683/1366 CSS 宽度；Kettu 浏览器下拉/Esc 复核 | 100/125/150/200% 与混合 DPI、负坐标/任务栏、物理键盘逐控件。 |
| 4 卡槽计数 | 标题栏/设置同 snapshot、sequence 门禁与文案 | 编译/单测与隔离夹具展示；实时生产者已接 A | 集成核对双窗口、拆窗、关闭/恢复、加载/失败的连续计数。 |
| 5 统一终端记录 | 复用有界实时终端、内联/外置就绪与关闭恢复 | r6 SettingsOnly：600 条 burst <=400、暂停/继续/错误过滤/搜索/清屏，接缝 0px | A/N 三来源逐操作成功/失败、慢盘/脱敏/完成语义全清单。 |
| 6 协议与加速 | 只读安全 session 展示、scope/attempt 隔离，不改协议为新状态机 | AuthSessionProjection 单测；r6 登录 loading/error/cancel/迟到回调夹具 | N 的 21 入口真实账号/游戏/恢复/登出、授权加速节点、回退/完整性。U 不宣称加速交付。 |
| 7 设置异常与尺寸 | owner DPI/工作区裁边、共享窗口、真实操作节点与反馈 | r6 SettingsOnly，逐项结果见下一节 | 权限系统弹窗、真实插件/更新后端、游戏画面与物理操作矩阵。 |
| 8 十分钟延迟 | 保留菜单宿主/挂起策略、避免不可见动画阻塞，新增进程树采样 | r6 600 秒自然等待，最终结果单列于长时数据节 | 同机 B1/C Release 对照、延长观察、heap/ETW/订阅泄漏排查；未批准新阈值。 |
| 9 HeroUI Splash | 真实模块/故障/重试禁用、原生兜底、非空懒加载 | r6 准备场：390×300、12 个扩展模块滚动、无横向溢出、重试焦点/取消关闭；另验 96 字符 ID 契约 | 真实资源/WebView 故障与进程兼容重启；超时展示注入不等于生产 30s deadline 实测。扩展模块标签为夹具短标签，不将其夸大为超长中文名称已完整验齐。 |
| 10 不反复准备 | 保留共享设置/终端、真正首帧才就绪、revision 防迟到 | r6：终端 20 次同 WebView/navigation、设置竞态、双 owner 共用；更新受控 50 次 | 真实冷/热/关闭恢复/异常重试，最终生产候选多轮。 |
| 11 内存及 .tmp | UI 隐藏挂起、减少重建；不新增静态资源或秘密到 .tmp | 本轮 Debug 进程树趋势；Payload 字节/哈希核对 | A 缓存/多实例/异常退出/ACL/权限、16GB 与批准内存门槛。历史内存失败仍未被本轮推翻。 |
| 12 模块化中枢 | 消费 A 的 module/slot 契约、N 的只读 session；无重复服务 | TS 边界测试与 x64 编译/全测、展示适配接线 | I 审查共享文件所有权、生命周期/契约一致性和主目录安全合并。 |

## 4. 设置逐项结果

证据：`evidence/settings/result.txt`，r6 `coverage-inventory.json` 只作控件盘点，不代表所有实例均运行。以下操作在实际 WinUI HWND / 打包 React 中通过 CDP/DOM 自动化或直接生产方法完成，不是物理键盘验收。

| 类别/动作 | 定向结果 | 仍需验证 |
|---|---|---|
| 常规与启动 | 九分类导航；映射 native 按钮可调用；HeroUI ProgressBar/Alert 跟随 native 值/范围/错误 | 默认渠道/扫码方式、启动恢复/旧配置迁移逐项落盘与重启。 |
| 界面与主题 | Select → native 保存 → 深色渲染通过；480/683/1366 布局通过 | 系统偏好即时变化、混合 DPI、拖窗/最大化/屏幕移除。 |
| 账号与登录 | 仅昵称/opaque ID 投影、只路由一次；旧 dialog ID 被拒；取消保留 vault；51 条夹具 24→48 分页与搜索清空 | 真实账号新增/登录/删除/登出及保存失败恢复。 |
| 游戏显示 | 输入 87%→滑块 88%→调整框并保存状态通过 | 真实渠道画面、DPR/canvas、重开/重置与物理拖动。 |
| 脚本与插件 | 真实 HeroUI 管理 Modal、取消保留已安装脚本；Disclosure 初始/折叠同步 | URL 安装/失败反馈、权限/域名、应用到已有标签、真实市场后端。 |
| 性能与诊断 | terminal 内联→外置→内联不中断；35% 比例、0px 接缝；600 burst 有界与筛选/暂停/搜索/清空通过 | 真实三来源全操作、慢盘、导出二次脱敏、长时资源与重启选项。 |
| 隐私与权限 | 分类导航通过，未替用户修改系统权限 | 相机/麦克风/定位/通知/剪贴板授权、拒绝、撤回及重开。 |
| 更新与关于 | PreparedOnly 受控传输隐藏 17→68、恢复 68、50 次同 HWND、退出取消且释放通过 | 真实版本/下载、可信签名包、UAC/安装/回滚；两项签名样本单测跳过。 |
| 实验性背景 | 分类导航与已有节点映射保留 | 真实文件选择、媒体、缺失/权限/大文件、清除及异常恢复。 |
| 焦点与动画 | 浏览器 Select Esc 回焦点及减少动画失败页通过；原生本轮失活转换 0 | 物理 Tab/方向键/Enter/Esc、系统减少动画实际切换、读屏。 |

## 5. 可复测命令与构建边界

以下命令从本工作树执行。原生运行名称要求新目录，不覆盖旧证据。

```powershell
npm --prefix src-ui run build
node --experimental-strip-types --test src-ui/dev/startup.test.mjs
dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -p:Platform=x64 --logger "trx;LogFileName=ui-final-tests.trx" --results-directory artifacts/ui-final-tests-r7
./docs/ui-update-workflow/Build-SupplementalDebug.ps1 -Name ui-step4-supplement-ui-final-r6
./docs/ui-update-workflow/Run-NativeInteractions.ps1 -Name ui-step2-ui-prepared-r6 -PreparedOnly -BinaryDirectory artifacts/ui-step4-supplement-ui-final-r6
./docs/ui-update-workflow/Run-NativeInteractions.ps1 -Name ui-step2-ui-motion-r6 -MotionOnly -BinaryDirectory artifacts/ui-step4-supplement-ui-final-r6
./docs/ui-update-workflow/Run-NativeInteractions.ps1 -Name ui-step2-ui-settings-r6 -SettingsOnly -BinaryDirectory artifacts/ui-step4-supplement-ui-final-r6
./docs/ui-update-workflow/Run-NativeInteractions.ps1 -Name ui-step2-ui-longidle-r6 -LongIdleSeconds 600 -ExpectWarmMenu -SampleResources -BinaryDirectory artifacts/ui-step4-supplement-ui-final-r6
./scripts/Collect-UiSettingsEvidence.ps1
```

r6 WinUI Debug 构建 0 警告/0 错误；前端 TS/Vite 构建通过；启动前端 14/14；最新 x64 C# 全套 801 通过、2 签名样本缺失跳过、0 失败。TRX：`artifacts/ui-final-tests-r7/ui-final-tests.trx`，文件摘要和跳过全名见 summary。r6 DLL SHA-256：`497e839f42e655f1137b1f123587ccef0a7a89d8686d76a880f4da1c66d8c545`。

构建器的旧 `build-identity.json` 仅含构建后 28 个选定文件，已核对均未变化，但不能视为完整构建前/后不可变源码封印。本分支补充提交 ID、当前 UI/宿主源码指纹和每份证据摘要。I 必须从整合后源码新建封印的标准 Release 候选，再跑性能/桌面验收。Debug 可运行布局不等于安装器，不分发为生产输出。

### 十分钟长时复测证据（r6）

`evidence/longidle/long-idle-result.json`记录自然等待 600 秒；未加速计时、强制 GC 或 trim；菜单 retained/suspended/reused 均为 true。40 次生产 bridge 调用按休眠前/后各 20 次分组，汇总脚本要求两组完整且各 20 条，见 `evidence/summary.json`：

| 阶段 | n | P50 | P95 | 最大值 | Surface/HWND |
|---|---:|---:|---:|---:|---|
| before-idle | 20 | 27.766 ms | 43.826 ms | 508.453 ms | 全部复用 |
| after-idle | 20 | 30.620 ms | 35.343 ms | 43.923 ms | 全部复用 |

以上是生产 bridge 返回到 HWND 可见/DOM-ready 的就绪延迟，不是操作系统物理输入到屏幕帧延迟，也不代表全部顶部控件或真实登录操作。休眠前最大值来自首个菜单调用；休眠后最大值为 43.923 ms。不能据此声称物理输入延迟或 10 分钟问题已完全解决。

资源采样为 Debug WebView2 进程树，总计 59 个样本，时间约 0.39–599.05 秒。启动首样本仅包含原生进程：Private 108.86 MiB、working set 158.93 MiB、1 进程/1032 handles/70 threads；10.78 秒后进程树达到 8 个进程，Private 444.58 MiB、working set 746.01 MiB、4841 handles/316 threads。299.93 秒为 420.59 MiB/667.31 MiB/4905/300，599.05 秒为 421.36 MiB/672.59 MiB/4910/298。启动子进程出现后，最终相较 10.78 秒 Private -23.22 MiB、working set -73.42 MiB、handles +69、threads -18。该趋势不足以证明无泄漏，也非 B1/C Release 对照或 16GB 设备门槛；最终资源与真实物理交互仍由集成验收复测。

本次修正 `Collect-UiSettingsEvidence.ps1` 的 Windows PowerShell 5.1 JSON 数组枚举：原流水线和外层 `@()` 会把顶层数组包装为单对象。现在通过 `ConvertFrom-Json -InputObject` 读取，并断言 `before-idle`、`after-idle` 各 20 样本；重跑后检查通过。脚本将原始白名单数据、启动身份、TRX、失败样本、截图和路径指纹汇入 evidence，排除设置文件、profile、vault、Cookie、token、网络正文。

## 6. 原始失败与未解决风险

| 记录 | 当前处理/边界 |
|---|---|
| `artifacts/ui-step2-ui-motion-r2` | 点击目标尚未就绪导致读取坐标失败；补命中/真实 paint 前提。r6 重新通过，不改旧失败。 |
| 早期设置退出等待 | 已停 Dispatcher 无法执行日志 flush continuation；`cdcdf99` 最小修正和单测，r6 三种模式均自然退出码 0。 |
| `artifacts/ui-step2-ui-prepared-r4` | Splash 超时文案断言过时；`a21b2ec` 修断言；r6 通过。真实 30s 超时/兼容重启仍待验。 |
| `artifacts/ui-final-tests-r4` | 渠道协议聚合测试向 Node 子进程写 stdin 时一度失败；单项 r4-recheck、后续 r5/r6/r7 全量通过。N 复查也未确认是已知 Node 问题，不能归因于协议断言或因复跑成功断言根因已证明；再次出现时采集子进程路径、退出码、耗时并交 N/I 排查。 |
| HeroUI React `PressResponder` 开发警告 | Modal 场曾出现，来源尚未完全定位。不宣称 console 完全清洁；交集成评审复核复现范围。 |
| 历史标准候选内存失败 | `docs/ui-update-workflow/IMPROVEMENTS-20261209.md` 中旧 P/H 失败仍有效；本轮 Debug 趋势不替代固定 B1/C 前后测，不调宽内存门槛。 |

## 7. 主工作区保护与下一步

交接复核：主目录 `6f927facf7603af165c51d26de497673ded24012`、49 修改+11 未跟踪、60/60 文件字节/SHA-256 保持不变；本工作树未切分支、未 push/PR。Payload 两项分别 9,897,872 与 351,650 字节，SHA-256 与当前锁匹配；没有改锁摘要绕过。证据采集仅白名单合成报告/截图，不提交设置文件、profile、vault、Cookie、token 或原始网络内容。

I 需按方案单一责任方合并，保留用户改动和本地 Payload；A 复核日志小修正、UI Interactive 回执与模块阶段；N 复核只读 AuthSessionProjection 和真实登录状态。独立评审由后续流程指定的非实现评审者完成，不将本轮自验称为独立审查。

物理键盘、混合 DPI/16GB 实机、真实 21 入口登录及正常使用、授权节点/加速回退、可信更新包、完整设置实例、标准 Release 长时前后性能与缓存异常退出仍待验。未运行项目不填通过。没有发布、上传、执行安装器或覆盖正式输出。
