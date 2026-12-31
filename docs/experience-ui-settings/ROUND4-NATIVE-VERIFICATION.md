# HeroUI 交互与设置｜第 4 轮原生复核

日期：2026-12-11。基线提交 `d1803016228f463b45cab69bbc51f037164c07ce`。本轮只重跑隔离的 WinUI/WebView2 验证并保存证据，没有修改产品实现。测试进程使用当前分支已有的 Debug Shell，`JND_DATA_ROOT` 指向各自新建的 `artifacts/ui-round4-*` 沙盒；提交的截图、指标和摘要位于 [`evidence/round4`](evidence/round4/)。

## 本轮结果

| 检查 | 结果 | 证据边界 |
|---|---|---|
| 主加载、扫码、网页授权页、Popup 的旋转与位置 | 8/8 通过，四类页面各测动画开/关；每格至少 1100.5 ms。最大槽位偏移 0 CSS px，最大中心漂移约 0.000021 CSS px，最大附加平移 0 px。关闭动画时静止，开启时各页围绕原中心旋转。 | 真实 WinUI Shell/WebView2 渲染表面上的隔离诊断；测试窗口移至屏幕外，截图来自 WebView2 CapturePreview，不是用户桌面前台窗口截图。测试页和二维码/网页内容为隔离夹具，不代表远端授权。截图在 `evidence/round4/loading/`。 |
| Escape 关闭 Select 与焦点返回 | 390/1120 CSS px × 动画开/关 × 每格 5 次，共 20 次，均在 500 ms 内关闭并回到触发器；最大记录耗时 148.67 ms。 | 键盘事件由 WebView2 CDP 注入，不是实体键盘。原始事件和计时见 `artifacts/ui-round4-operations-20261211/report/operation-events.json`；汇总见 `evidence/round4/operations/result.txt` 与 `identity.json`。 |
| 设置窗口与页面 | 实际 `SettingsWindow`/HeroUI 在隔离数据目录运行通过；覆盖 9 个设置分区、主题保存与深色呈现、插件/确认对话框、终端 600 条日志有界渲染及暂停/恢复/筛选/搜索/清空，480/683/1366 CSS px 均无横向溢出。 | 窗口未获得前台焦点；控件由 DOM/CDP 驱动，截图是 WebView2 内容捕获。store/vault/plugins 为测试沙盒；不等于生产账号、权限弹窗或真实业务后端验收。截图与逐项记录见 `evidence/round4/settings/`。 |
| 品牌 favicon、DLL 资源路由与菜单 | 14 份静态图标的源清单长度及 SHA-256 均匹配；源码保留固定 key 白名单、`Jinnangdai.Assets.dll` 嵌入资源、`StaticAssets.TryOpenSiteIcon` 与本机 `/site-icons/{key}` WebView 路由，缺失资源使用中性 SVG。 | 本轮新鲜菜单视觉运行在首个点击前被前台窗口安全命中检查挡下，故不记为菜单通过。已有同一原生测试的品牌图截图与路由结果保留为第 3 轮历史证据：[`site-icons-channels.png`](evidence/round3/motion/site-icons-channels.png)、[`site-icons-qr.png`](evidence/round3/motion/site-icons-qr.png)、[`site-icons-web.png`](evidence/round3/motion/site-icons-web.png)。用户确认采用对应品牌的公开免费站点图标；未扩张该决定对其他用途的许可范围。 |

## 菜单运行的保护性拦截

第 4 轮 Motion 诊断在打开渠道菜单前尝试把测试 Shell 激活到屏幕上。Windows 命中检查发现一个全屏前台应用覆盖着目标 HWND，当前焦点也不属于测试窗口，因此在调用 `SendInput` 前主动失败并恢复指针，没有把点击发给遮挡窗口。原始局部报告留在本机忽略目录 `artifacts/ui-round4-motion-20261211/report/result.txt`；本仓库仅保留去除进程标识的说明：[`guard-block.md`](evidence/round4/motion/guard-block.md)。

因此，本轮没有新的渠道菜单截图，以下仍待实际桌面验收：逐项图标呈现与缺失回退的当前窗口复核、菜单贴边/动画和缩放、多 DPI、实体键盘 Escape/焦点、扫码和网页登录真实进入/返回。上轮菜单图截图与旧结果不替代这些项目。

## 客户端前台补验尝试

2026-12-11 使用 Kettu 枚举到隔离数据目录启动的 Release `Jinnangdai.Client.exe`（pid 36536，窗口 bounds 为 1348×831，x=199、y=190）。窗口截图只确认顶部栏显示 1 个卡槽、当前渠道为“官服”，内容区是未登录游戏登录页；没有输入或读取凭据，也没有进入游戏页面。尝试点击客户端顶部渠道菜单时，Kettu UIA 报告 busy 且明确说明未发送 fallback input；随后前台重试被 Windows 窗口句柄一致性保护拒绝，提示实际前台 HWND 与目标 HWND 不同且没有发送鼠标输入。查询遮挡的 `S1Game-Win64-Shipping.exe` 窗口时，Kettu 返回该进程未获桌面操作许可。故停止实机交互，不把菜单、Logo、设置、物理键盘或 DPI 记作当前 Release 窗口通过；本节只记录保护性拦截。继续验收需要用户先手动将游戏切到后台，并在 Kettu 对 `Jinnangdai.Client.exe` 的操作授权界面明确允许客户端操作。

## 可复核材料与边界

- 新鲜 loading 原始逐帧指标：`evidence/round4/loading/loading-frames.json`；四页动画开/关截图与成功记录同目录。
- 设置及 Escape 运行结果：`evidence/round4/settings/result.txt`、`evidence/round4/operations/result.txt`；运行时 DLL 字节数、摘要、矩阵计数、最大位置偏差与已知限制列在 `evidence/round4/identity.json`。
- icon 字节数及摘要按 `docs/experience-ui-settings/site-icons.json` 逐项复核；DLL 固定白名单代码见 `src-csharp/Jinnangdai.Assets/StaticAssets.cs`，资源嵌入规则见 `src-csharp/Jinnangdai.Assets/Jinnangdai.Assets.csproj`，WebView 路由见 `src-csharp/Jinnangdai.Shell/Helpers/HeroWebSurface.cs`。
- 本轮没有重新构建 Release，也没有修改 Payload、锁文件、系统设置、网络或正式输出。未获得物理键盘、多 DPI 与无遮挡的产品窗口复核，因此不能把本轮称作完整桌面验收。
