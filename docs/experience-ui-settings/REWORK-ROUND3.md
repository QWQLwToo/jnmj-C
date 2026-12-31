# HeroUI 交互与设置完善：第 3 轮视觉返工

日期：2026-12-10。基于独立评审返工提交 `83b38e4d2dcbf17f67e1fabcf097920192da8c95`，只处理评审指定的 U 分支视觉返工项；本报告是该工作流步骤的实现与自验交接，不代表整体验收完成。

## 本轮返工项

1. 修复页面加载动画绕中心旋转时图形漂移，并覆盖主页面、扫码、网页登录和小页面，以及动画开关矩阵。
2. 为每个渠道/provider 显示对应官网站点图标，资源嵌入 `Jinnangdai.Assets.dll`，只允许固定资源 key，并保留缺失资源回退。
3. 稳定复核 Select 的 Escape 关闭和触发器回焦点，覆盖开关动画。

用户于 2026-12-10 确认采用对应官网公开免费的站点图标。图标按原始字节嵌入，官网页面、图标地址、格式、大小和 SHA-256 见 [`site-icons.json`](site-icons.json)；此处不把用户确认扩大表述为对其他用途或素材包的许可。菜单把图标和可读渠道名并列显示；Steam 使用站点 favicon 作为独立图像资源。未知 key、缺失资源或加载失败时回退中性图标，不传入任意路径或 URL。

## 实现

- `LoadingIndicator.tsx` 将布局槽位与旋转图形分开，固定外层几何中心；明确覆盖 SVG 的宽高规则，避免全局 18px SVG 规则把内图缩小后产生可见轨道偏移。正文、状态、二维码和按钮区预留尺寸，状态变化不会挤动加载槽位。主窗口进入/返回、扫码和官方网页的原生窗口保持同 HWND、窗口栏及选中标签稳定；小高度扫码页压缩内容布局。
- `StaticAssets` 通过固定 key 白名单打开嵌入资源；白名单 DTO 向 WebView 提供 `siteIcon` key，前端不能传文件名。14 个来源资源复用到渠道菜单、扫码和网页登录 provider 列表。开发夹具资源路由也只认相同白名单。
- 共用 `ChoiceSelect` 承担设置、视口和更新渠道 Select 的受控值、弹层、动画退场清理与焦点归还；关闭处理有界，不依赖 `animationend` 才继续业务。
- 动画响应应用设置与系统减少动画偏好。Splash 继续使用已有 HeroUI 状态卡片并消费 StartupCoordinator 的 generation、模块、进度和错误；不会用假定全部成功的定时进度填充失败状态。

## 本轮验证

| 检查 | 结果 |
|---|---|
| Release x64 Shell | Visual Studio MSBuild 18.10.1 成功，0 警告、0 错误；为隔离工作树候选构建，没有覆盖正式输出。Debug x64 Shell 也成功，0 警告、0 错误。 |
| C# 全量回归 | `artifacts/ui-r3-final3-tests/ui-r3-final3.trx`：817 项，815 通过、0 失败、2 跳过；两项需要非生产可信签名材料的下载测试仍跳过。 |
| 前端与 Splash 契约 | `npm --prefix src-ui run build` 成功；`node --experimental-strip-types --test src-ui/dev/startup.test.mjs` 为 14/14。 |
| 实际 WinUI/WebView2 加载 | `artifacts/ui-r3-loading-final/report/result.txt`：主加载、扫码、网页登录、小页面，应用动画开/关共 8 格；每格采样不少于 1.1 秒，检查 SVG 中心偏差及其相对固定槽位偏差均不超过 0.5 CSS px，覆盖中途文字更新。错误/重试与缩小窗口状态也在真实宿主检查。 |
| 实际 WinUI/WebView2 Escape | `artifacts/ui-r3-operations-final/report/result.txt`：390/1120 宽 × 应用动画开/关，每格 5 次，共 20 次；均在固定 500ms 内关闭 Select 并把焦点归还触发器。宿主键入由 CDP 自动化，不是物理键盘。 |
| 设置操作事件配对 | 同一实际宿主报告重跑 12 组设置、插件、凭据、小抄和锦囊袋操作，覆盖成功、失败、取消及同步/Promise 回调，沿用同一 operationId。此处只复核之前返工的事件语义，没有另建共享日志 sink。 |
| Splash/设置/更新复开 | `artifacts/ui-r3-prepared-final/report/result.txt`：Splash 的就绪/失败/超时界面、设置与终端复用、更新窗口复开/挂起恢复。测试中启动超时与部分 readiness 为注入状态，未证明真实 30 秒超时或进程重启。 |
| Kettu 浏览器 | 390×844 深色图标夹具 14/14 图标成功加载，17×17 CSS px，无横向溢出；主加载、QR、网页登录、Splash 失败界面和设置页均已实际打开检查。设置页在动画开/关各验证 Escape 关闭与回焦点；当前夹具页面 console 无 error，资源请求只到本地 Vite 服务。 |
| 资源完整性 | 根目录 `csharp-components.lock.json` 中运行时与大侠超文件长度、SHA-256 仍逐项匹配；未改锁。图标原始字节由 `site-icons.json` 留有来源和哈希。 |
| 用户工作区保护 | 主工作区 `E:/Desktop/jinnangmiaoji/jinnangmiaoji_dev` 的旧基线 60/60 文件字节数和 SHA-256 未变，HEAD 仍为 `6f927facf7603af165c51d26de497673ded24012`。当前 61 个脏路径比旧基线多 `version.props`；本轮未写入主工作区或合并，不将这个额外路径宣称为旧基线的一部分。 |

复跑脚本：`scripts/Test-UiVisualRework.ps1 -Mode Loading -Name <fresh-name>`、`-Mode Motion`、`-Mode Prepared`。脚本只在新的 `artifacts/<name>` 隔离目录生成结果，并报告应用 DLL SHA-256；需注意这些目录包含 WebView2 隔离 profile，不应整体提交或上传。

白名单封存位于 `evidence/round3/`，通过 `scripts/Collect-UiVisualReworkEvidence.ps1` 校验加载 8 格、Escape 20 次、事件 12 对、Payload/图标摘要、主工作区 60 文件，并复制规定的报告/截图。`identity.json` 记录构建、测试、候选 DLL 和全部源码/脚本的文件摘要，不包含 profile、vault、Cookie、原始网络内容或凭据。

源码盘点的页面加载位有主页面、扫码框、官方授权 WebView、小页面、Splash 和更新窗口，全部复用 `LoadingIndicator`；`BootSurface` 是带品牌/模块信息的懒加载占位，没有独立 Spinner。进度条继续表示真实进度，不强改为旋转圆环；原生故障兜底的系统 `ProgressRing` 只核对策略标志，不声称做过 OS 图形逐帧认证。原生 8 格数据中，动画开启 SVG 中心最大范围约 0.000021 CSS px、相对 wrapper 中心偏差为 0；动画关闭为 0 位移且只有一个角度。Escape 4 格各 5 次，最大关闭时长分别为 76.03/144.46/14.39/137.45ms，均小于固定 500ms 阈值。

参考继续沿用 [HeroUI Spinner](https://www.heroui.com/docs/react/components/spinner)、[Select](https://www.heroui.com/docs/react/components/select)、[Popover](https://www.heroui.com/docs/react/components/popover)、[Animation](https://www.heroui.com/docs/react/getting-started/animation) 与 [HeroUI Pro Navbar](https://heroui.pro/docs/react/components/navbar)/[Empty State](https://heroui.pro/docs/react/components/empty-state)。本轮已读取主工作区现有本地文档副本，未重新生成 AGENTS.md 或采用市场模板。

保留工具链差异：本轮一次 `dotnet build -c Release` 因其 SDK 查找位置缺 PRI 任务程序集 MSB4062 失败；随后使用本机完整 Visual Studio MSBuild 18.10.1 正常成功，没有跳过 PRI 任务、资源校验或更改生产源码来绕过。浏览器最初误开生产入口（没有 host 数据）呈现等待状态及 dev HMR 被生产 CSP 拒绝；实际功能/视觉检查使用 `interaction-fixture.html` 和 `update-fixture.html`，没有放宽生产 CSP。预览动画曾受绘制调度影响，最终采信真实原生 WebView 帧采样，不把一次预览的 transform 平移为零当作修复证明。

## 12 项需求的分支状态

| # | 本轮 U 分支结论 | 整体验收余项 |
|---|---|---|
| 1 | Splash 消费 A 的真实模块注册/readiness/错误状态；本轮复核模块 UI 与就绪/失败呈现。 | 真实冷启动恢复和资源预热/窗口就绪门槛由 A 集成验收。 |
| 2 | 标题栏与所选标签保持稳定，同 HWND 的渠道/扫码/网页前进返回检查通过。 | 物理输入到屏幕帧的最终验收仍需兼容桌面宿主。 |
| 3 | 下拉自适应、官网图标、缺失回退和 Escape/焦点矩阵通过。 | 100/125/150/200% 与混合 DPI、系统边界位置仍待实机验收。 |
| 4 | 本轮无计数算法改动，不回退已集成的 RuntimeSlotSnapshot 派生显示。 | 多窗口及真实载入/失败/关闭连续计数由集成验收。 |
| 5 | 既有 operationId 配对修复复测通过。 | A/N 的完整生产事件源清单、脱敏和长日志行为仍按集成结果验收。 |
| 6 | 本分支只改善渠道选择和授权状态呈现。 | N 的真实渠道账户矩阵及 Steam/GitHub 定向加速/relay 回退尚待后续验收。 |
| 7 | 共享 Select、窗口布局和本轮 UI 设置回归通过。 | 真实生产账户、权限弹窗与所有设置后端操作仍须逐项验收。 |
| 8 | 本轮没有用动画掩盖延迟；复用此前指标证据。 | A 仍须完成获批 B1/C Release 对照及长时资源趋势/泄漏检查。 |
| 9 | Splash 显示 StartupCoordinator 的真实模块与失败反馈，本轮通过就绪/失败夹具复核。 | 真实启动失败、重试和恢复仍要桌面端验证。 |
| 10 | 本轮准备/同 HWND 复用及更新窗口恢复回归通过。 | 真实退出重开和启动异常恢复由 A 做最终验证。 |
| 11 | 本轮不改缓存目录或内存策略。 | A 的 `.tmp` 权限、多实例、正常清理与异常回收及匹配 Release 资源基线仍待验。 |
| 12 | 复用 A 的 StartupCoordinator/readiness 与既有 WebView 事件接口，没有新增第二套中枢。 | 集成评审需继续核对模块契约、生命周期和共享文件归属。 |

物理键盘、多 DPI、真实渠道登录/加速、B1/C Release 长时资源阈值、`.tmp` 生命周期和完整最终验收不属于本轮通过范围；仍应由工作流后续集成复测与独立评审处理。本分支不发布、不上传，也不覆盖正式安装输出。
