# 第 2 步第 4 轮：顶部与设置返修交接

日期：2026-12-08（Asia/Singapore）。本轮承接 `c505d26` 及 [第 4 步补测退回](STEP4-SUPPLEMENT.md)，只处理退回明确要求的系统菜单与设置资源生命周期，同时保持已有顶部/设置交互不回退。结果是“界面变更可验证”，不是四项目标完成、发布批准或最终独立复核。

## 结论

两个明确退回项均已按同法复测闭环：

- 系统菜单：最终同字节 Debug 包在主窗、设置窗、更新窗，分别覆盖原生与 WebView 焦点，每条路径 3 次，共 18/18。每次以 OS `SendInput` 发送 Alt+Space，再只发送一组按住 50 ms 的 Escape down/up；两次发送返回值均为 1，持续观察 2 秒后菜单 flags 全为 0，无额外清理 Escape。原生路径由 XAML `FocusManager` 断言原按钮，WebView 路径断言同一 DOM 元素，焦点 18/18 归还。见 [汇总](evidence/step2-round4/system-menu-summary.json) 与 [原始路径记录](evidence/step2-round4/runs/ui-step4-supplement-r4-final19-menu/report/system-menu-paths.json)。
- 设置资源：同一最终 DLL、同一进程两组各 50 轮，每组后自然等待 60 秒，不调用强制 GC/Trim。退回基线的暖态进程组 Private 为 571.21→620.10 MiB，`+48.89 MiB`，超过 30 MiB；最终为 503.90→518.55 MiB，`+14.65 MiB`，低于 `max(30 MiB, 5%)=30 MiB`。最终 Host Private `136.15→136.78 MiB`（`+0.63 MiB`）、句柄 `1303→1350`（`+47`）、GDI `72→88`（`+16`）、USER `52→54`（`+2`）；100 条循环记录、两次设置和弹出缓存自然释放断言及进程退出 0 均齐全。见 [前后比较](evidence/step2-round4/lifecycle-comparison.json) 与 [最终原始样本](evidence/step2-round4/runs/ui-step4-supplement-r4-final19-lifecycle/samples.json)。该数据不证明无限期无增长，也不把退回现象直接定性为泄漏。

两场最终原生验收使用相同 `Jinnangdai.Client.dll`，SHA-256 为 `04CC460DAAE2852FDA6CE1D0012F1B209662A606579F0D4886294E4DDB3ABBA7`。机器为 **47.38 GiB 可比环境，不是 16 GB 实机**；菜单场为 150% OS DPI，未替代全 DPI 矩阵。

## 产品改动

### Alt+Space、Escape 与焦点

页面层不再拦截 Alt+Space 或发送第二条 `window.system-menu` 命令。三个窗口统一由 HWND subclass 接收键盘 `WM_SYSCOMMAND/SC_KEYMENU`，只对 Alt+Space 的 `lParam=0x20` 进入单个 `TrackPopupMenu` 循环；鼠标标题栏系统菜单仍保留 Windows 默认路径。取消后延迟恢复先前焦点，恢复成功即停止计时器，避免后续重放抢走刚切入 WebView 的焦点；subclass、计时器和订阅在释放时解除。

这解决了退回记录中的“一次 Escape 后 flags 仍为 12，第二次才退出”，同时没有为组件重写 WinUI 宿主。最终前一候选 `final18` 暴露了焦点恢复计时器仍会抢回原生焦点，整场失败已保留；停止条件修正后才生成 `final19` 并重跑全部 18 项。[尝试索引](evidence/step2-round4/attempt-index.json) 保留通过、失败和无最终报告的区别。

### 设置窗口有界缓存与释放

HeroUI 设置投影不再把隐藏的原生 `NavigationView` / `ScrollViewer` 继续挂在同一设置 HWND 的第二视觉树上；匿名 DispatcherTimer/尺寸事件改为可解除的命名处理器，真实关闭时解除窗口、选择、尺寸、计时器等订阅并清理视觉树。

用户关闭设置时改为隐藏同一个 HWND/WebView，并从任务切换器移除；再次打开恢复同一实例并重新加入任务切换器。既有 20 秒离屏缓存到期后执行真实关闭与释放，所有者退出仍通过 `CloseFromOwner()` 立即关闭，故障重开也不绕过该语义。这样快速开关不再为每次手势反复构造 WinUI HWND、模板和 WebView，同时仍有明确的自然释放边界。诊断断言逐轮验证同 HWND、隐藏状态、九分类键盘路径，并在每组 60 秒恢复后验证 owner 和 WebView Core 均为空。

## HeroUI 与授权边界

技术栈继续为 WinUI / .NET 8 / WebView2 / React，HeroUI React/styles `3.2.8`，HeroUI Pro `1.0.1`。沿用用户在第 1 步确认的有效 Pro 授权，没有购买、升级或引入新 Pro 模板。

- 使用：现有 HeroUI `Toolbar` 与已授权 Pro `Navbar`；本地匹配参考为 `.heroui-docs/react/components/(layout)/toolbar.mdx` 和 `src-ui/node_modules/@heroui-pro/react/dist/components/navbar/navbar.d.ts`。
- 未使用：没有为覆盖率替换业务控件、引入新 Pro API 或重写宿主。系统菜单循环、WinUI 视觉树和 WebView 生命周期属于宿主职责，不由 HeroUI/Pro 组件代替。

完整版本与边界见 [官方参考记录](evidence/step2-round4/official-references.json)。

## 构建与回归

- 真实生产 React 组件 + 明确内存宿主：顶部/设置 12/12、更新窗 9/9，通过且无页面脚本异常。测试包含重复点击、50 轮模态焦点、键盘、减少动效、缩放/窄布局、隐藏/恢复和安装确认无副作用。见 [组件汇总](evidence/step2-round4/component-summary.json)。
- Kettu 浏览器实际打开端口 5188 的 tabs、settings、update 三个页面，均 HTTP 200；顶部与设置结构正常，控制台只有 Vite 连接与 React DevTools 提示。浏览器只证明实际 Web 页面，原生菜单由上述 HWND 场证明。
- Release 单元测试首次与组件测试并行时为 732 总计、729 通过、1 失败、2 跳过；失败是 `ConcurrentChecksReserveOneWorkerAndRejectStaleRevision` 在 100 ms 观察到 `idle` 而非 `checking`。该 [失败 TRX](evidence/step2-round4/tests/first-failure.trx) 保留。无并行负载的完整复跑为 732 总计、730 通过、0 失败、2 个可信签名夹具因缺少明确输入按设计跳过，见 [最终 TRX](evidence/step2-round4/tests/final.trx)。不把重跑写成首次通过。
- 标准 Release 先暴露封装脚本依赖不存在的 `rg`，随后又暴露只复制 Shell、缺少 Launcher；两次失败目录均保留。最终脚本独立重建 Shell 和 Launcher，以本地字节扫描确认诊断类型未进入标准包。最终标准 DLL SHA-256 为 `157B8F12F5114C637D0D5C97175FF5E43774718200235B83587D6A0B9BF78AB1`；12 秒完整启动链退出 0，启动 620 ms，仅 1 样本，不作性能改善结论。见 [构建身份](evidence/step2-round4/release/build-identity.json) 与 [启动结果](evidence/step2-round4/release/smoke-run.json)。

## 保留失败与仍未验证

没有删除或覆盖退回失败：原始资源增长、早期每次真实关闭仍增长、一次不完整清理场、`final18` 焦点竞态、首次单测失败和标准布局脚本失败均保留；提交证据只复制允许列表，全部本地原始尝试仍在 `artifacts/`，索引共记录 55 个本轮构建/运行目录。

仍未验证，因此本轮不宣称四项目标完成或可发布：

- 16 GB 实机、100/125/200% 等全 DPI、多屏与完整系统减少动效组合；
- 全部 172 控件、全部业务实例和原生输入到可见帧尾延迟；
- 用户提供的可信产品发布者非生产测试包、可覆盖且可恢复的隔离安装目标；
- 真实安装的 UAC、文件占用、覆盖/迁移、回滚、重启及证书轮换/撤销/离线组合。

本轮未修改更新签名/完整性门禁，未安装生产更新，未购买、签名、发布、上传或生成发行安装器。最终结论仍交工作流既定的独立复核。

## 安全与复现

[安全记录](evidence/step2-round4/safety.json) 重算原目录 268 个源码哈希和 473 条 Git 状态，均与第 1 步快照一致；更新信任路径没有差异，结束时无本工作树诊断客户端残留。证据校验器检查 39 份 JSON、复制文件 SHA、同字节 Debug、Release、单元测试、18 项菜单和生命周期门槛：

```powershell
node docs/ui-update-workflow/verify-step2-round4.cjs
```

原始运行身份、复制清单和限制见 [输入记录](evidence/step2-round4/inputs.json)。这些本地 Debug/Release 解包布局不是用户发行产物，不作为 deliverable。
