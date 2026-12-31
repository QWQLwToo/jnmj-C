# HeroUI 设置页复核（第二轮）

日期：2026-12-13。工作树：`kettu-windows`，起始提交 `eecf2c1`。

## WinUI 与手动缩放

- 使用 Visual Studio MSBuild 对 Debug x64 壳执行完整 Rebuild。生成的 `Jinnangdai.Client.pri` 为 1,339,064 字节，和 WinUI 框架 PRI 一起存在；此前隔离构建因关闭 PRI 工具而缺少此文件。
- 带显式 `JND_WEBVIEW_RUNTIME` 的首次 smoke 没有初始化 WebView2。清除该 override 后，用系统默认运行时重新启动原生 WinUI 设置页；应用成功加载设置 WebView 并生成完整 smoke 报告。测试机只发现 `160.0.4443.13` 和 `160.0.4443.8` WebView2 目录，本轮未验证 Stable 通道。
- 完整原生结果在 `artifacts/step3-native-slider-20261213-r3/report/result.txt`，末行 `SETTINGS_ONLY_PASSED`。覆盖常规、外观、账号、游戏显示、插件、隐私、更新及实验性设置、插件弹窗取消、各设置区展开/收起、响应式宽度、终端 600 条日志限长和资源释放。
- 手动视口 smoke 将数值输入为 87%，用 WebView2 鼠标事件拖动 HeroUI Slider，确认拖动期间页面值和 `ExperimentalGameViewportScalePreviewed` 预览一致且持久化值仍是 87%；释放后持久化最终值；隐藏/显示调整框后通过新建 `SettingsService` 重新读取，手动模式、缩放和框可见性均匹配。通过记录为 `VIEWPORT manual mode shows adjustment frame; slider drag previews before commit; scale and frame visibility read back after reopening`。
- 为修复独立复核中止在 Disclosure 断言的问题，更新 `HeroSettingsSmoke` 选择器以匹配当前 `.settings-details [data-slot=accordion-trigger]`。设置页生产代码没有因此改动。

## 加速候选与实际下载

- 直连官方 GitHub Release API 锁定 `v1.0.4` 便携包：`Jinnangdai_Portable_v1.0.4.zip`，50,626,574 字节，官方 API SHA-256 `1a07535180e7c79dbd01ecf78085dea009dd40fd2ddbbfaeb1f9707810e25708`。
- 对完全相同的官方资产 URL 执行真实 HTTPS GET。`gh-proxy.org`、`gh-proxy.com`、`ghfast.top` 均返回 HTTP 200、50,626,574 字节，TLS 验证结果为 0；三个文件 SHA-256 均与官方 API 摘要匹配。耗时分别约 24.32 秒、30.54 秒和 41.26 秒。
- 官方资产直连返回 HTTP 200，但 45 秒时只收到 32,913,047 字节，curl 超时退出，不能作为完整下载。此部分文件只用于测量，不曾解压或运行。
- 这些下载网关只验证了该次公开 GitHub Release 下载路径；GH-Proxy 服务条款不担保第三方资产真实性、合法性或完整性。它们没有覆盖 Steam 登录/授权流量，也没有达到可信、长期运营且可供本客户端调用的双用途服务验收要求。网易 UU、奇游等依赖各自客户端的 Steam 加速方案，没有验证到符合应用内精确域名、官方 TLS 透传且不改系统代理或证书的可调用 relay。
- 因而本轮不把 Watt 本机 SOCKS5 端口、GH-Proxy 候选或公共镜像报告为合格的 Steam/GitHub 加速服务。已有开关仍默认关闭；这项服务选择与 Steam 真实加速仍未解决，需在后续验收中明确保留为 blocker。既有精确主机、TLS 与失败回退约束不作放宽。

## Kettu 浏览器复查与限制

- `http://127.0.0.1:5174/settings-preview.html` 使用项目现有设置页 React 组件预览。在 Kettu 浏览器确认页头说明按钮打开包含完整细则的 Popover；加速主开关和 GitHub 备用开关初始 `checked=false`。实验性功能图标固定在左侧设置分类末尾的既有实现沿用前轮确认结果，本轮没有更改导航布局。
- 设置页 Console 仍出现一条 HeroUI `PressResponder was rendered without a pressable child` warning；本轮没有改动该组件。
- 原生 smoke 使用系统默认已安装 WebView2 运行时，未覆盖 Stable 通道；也没有可用的可信 Steam relay。因此不能把 Stable WebView2 或真实 Steam 加速列为已验证。
