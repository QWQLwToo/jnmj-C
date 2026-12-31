# HeroUI 设置页复核（第三轮）

日期：2026-12-13。工作树：`kettu/windows`，起始提交 `3d94043`。

## 设置页

- 根目录 `DESIGN.md` 由 HeroUI 官方 `https://heroui.com/react/DESIGN.md` 下载，保留上游正文。进行布局和组件修改时，以安装版本的 HeroUI 样式为准。
- Kettu 浏览器运行项目的实际 Settings React 入口（隔离数据、不执行生产操作）。展开时“客户端设置”在 x=20–90，收拢按钮在 x=100–132，相距 10 CSS px（复核前为 97）；收拢时图标仍在侧栏顶部，实验性功能的烧瓶图标保留在侧栏最底部。
- 插件 Modal 与可按压的打开按钮组合；由宿主驱动、没有 DOM 打开按钮的确认框改用受控 `Modal.Backdrop`。Kettu 核查冷启动、插件弹窗、宿主确认弹窗和 Esc 归还焦点；没有再观察到 `PressResponder was rendered without a pressable child`。

## 定向加速边界

- 第二轮对官方客户端 `v1.0.4` 便携包发出真实 HTTPS GET：`gh-proxy.org`、`gh-proxy.com`、`ghfast.top` 均收到完整的 50,626,574 字节，摘要均匹配 GitHub 官方 Release API：`1a07535180e7c79dbd01ecf78085dea009dd40fd2ddbbfaeb1f9707810e25708`。见 `STEP3-ROUND2-RESULTS.md`。这是单次公开下载验证，不涵盖 Steam、长期稳定性或运营方信任。
- 网易 UU 是独立客户端，未取得供本应用调用的明确端点、精确域名和 TLS 透传合同。Cloudflare One 文档描述的 Endpoint 面向租户配置的 PAC 与策略，WARP Local Proxy 又要求部署、配置自己的 Cloudflare 客户端；没有本项目已获批准的租户、地区、网络账户或固定地址可用于实际 Steam 登录与 Release 下载验收。现有 Watt 是本机 SOCKS5，不记作合格的第三方服务。
- **未完成服务替换。** 两个开关默认关闭。保留现有精确主机和用途限制、官方证书和包哈希校验、失败直连，不接入 v2rayN、系统代理或未知代理，不硬编码未获批准的端点。要继续，需要用户明确批准并提供能在目标网络验收的长期服务或可用的受管租户。

## 原生全量复跑

- 用 Visual Studio MSBuild 完整重建 Debug x64（产出 1,339,064 字节的 Client PRI），使用独立数据目录运行完整 `--hero-settings-smoke`，未启用 settings-only。`artifacts/client-review-native-r14/report/result.txt` 共 86 行，进程退出码 0，末行 `HERO_SETTINGS_PASSED`。覆盖实际设置/主窗口拖动、插件管理打开并关闭后真实鼠标点开独立标签菜单、手动缩放拖动预览先于保存（87% 起点）、释放提交、调整框显示/隐藏与新建 SettingsService 回读。
- r9/r10 最小化时原生异常 `0xe0464645`。r13 的隔离 first-chance 跟踪定位到 `HeroOverlayWindow.OnOwnerChanged`：通知窗口销毁时，所有者 `AppWindow.Changed` 仍可能投递到旧通知对象，访问已拆除的 AppWindow。改为合并通知位置/可见性更新、在后续 dispatcher 回调检查 lease 与 HWND，再按 `IsIconic` 隐藏，避免在窗口状态事件内重入。r14 使用真实通知覆盖最大化、还原、最小化与再次还原，没有跳过该段或改动系统最小化命令。
- 单独运行 x64 Release 定向测试，111 通过、0 失败、0 跳过，含默认关闭、精确域名、TLS、失败回退、官方摘要校验、设置持久化及视口脚本。

## 交给后续资源与性能步骤

- 锁和内置负载中锦囊袋仍为 1.7.3。上游 1.8.0 要求最低 shell 1.2.0 和 v30 背景宿主合同；当前 shell 1.0.4、合同 v29，不绕过兼容性守卫，需要后续适配并重新生成受验证资源锁和发行包。
- 第二轮的 Release 包与 622 秒 / 64 点采样不是本轮新构建产物，不能替代匹配旧版对照、实战帧延迟/FPS、原尺寸像素对照或 16 GiB 设备数据。已安装 WebView2 目录为 160.0.4443.13 / 160.0.4443.8；默认运行时 smoke 不证明 Stable 通道。
