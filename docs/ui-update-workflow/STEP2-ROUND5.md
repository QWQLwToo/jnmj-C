# 第2步第5轮：顶部/设置缓存所有权返修

日期：2026-12-08（Asia/Singapore）。本轮只修复第4步退回的顶部/设置自然回收失败，并按用户要求只复测基础 lifecycle 场；不扩大为完整控件、DPI、16 GB 或性能矩阵。本报告是可核查的界面变更交接，不代表四项目标完成、1.0.5 已生成或正式版可发布。

## 结论

已定位到一个可确定复现的缓存复活路径：主窗口恢复焦点时，“客户端设置”按钮会获得非键盘的程序化焦点；修复前该焦点虽然 `:focus-visible=false`，仍发送 `overlay.prepare` 和 `dock.prepare-settings`，会在隐藏设置自然到期并归还焦点后重新准备设置 owner/WebView 和菜单 WebView。启动预热菜单 host 另有同一所有权问题：首次真实租用后仍保留 `_keepPrepared`，可能跳过正常的 30 秒空闲到期。

修复后，预热只由真实悬停或键盘可见焦点触发；菜单启动预热标记在首次真实租用时清除，之后回到有界空闲缓存。新 Debug 包在同一进程完成两组各 50 次设置/菜单开关，两组后各自然等待 60 秒；设置 owner、设置 Core、菜单 idle host 和菜单 Core 均释放，未调用 GC/Trim，最终 `HERO_SETTINGS_PASSED`、退出码 0。

返修前同字节包本轮也曾完整通过一次，说明旧问题具有时序性；该成功样本不覆盖第4步已封存的失败。历史失败仍保留在[第4步第4轮 lifecycle 结果](evidence/step4-round4/native/ui-step4-supplement-r4-retest-lifecycle1/report/result.txt)，本轮返修前重跑见[启动结果](evidence/step2-round5/native/pre-fix-repro/launch-result.json)。

## 具体变更

- `src-ui/src/IconButton.tsx`：标题栏图标按钮只在 `:focus-visible` 的键盘焦点上预热 tooltip/overlay；窗口激活、owner 焦点归还等程序化焦点不再复活缓存。鼠标悬停路径保持不变。
- `src-ui/src/Tabs.tsx`：“客户端设置”和渠道按钮的 focus 预热同样限定为 `:focus-visible`；点击仍执行原有命令，键盘焦点仍预热并显示真实焦点反馈。
- `src-csharp/Jinnangdai.Shell/Helpers/HeroOverlayWindow.cs`：启动阶段的 `_keepPrepared` 只持续到首次真实 `Attach`；租用结束后恢复现有 30 秒 idle-host 到期与 `Dispose` 所有权。
- `SupplementalAcceptanceSmoke`：仅在 Debug 验收入口记录两次自然回收后的设置 owner/Core、菜单 idle host/Core 和到期状态；断言未削弱。
- 基础组件脚本补充“程序化焦点不预热、键盘可见焦点仍预热”的回归断言；Debug 构建身份补录实际修改的 UI 与 host 文件。

没有为了组件重写 WinUI/WebView2 宿主，没有改更新会话、签名、完整性门禁、安装、版本或用户数据逻辑。

## HeroUI 与授权边界

沿用已核实的 WinUI/.NET 8/WebView2/React、HeroUI React/styles 3.2.8 和用户已确认授权的 HeroUI Pro 1.0.1，版本及参考记录见[第2步第4轮官方参考](evidence/step2-round4/official-references.json)。本轮继续使用现有 HeroUI `Button` 与已授权 Pro `PressableFeedback.Ripple`，只修正焦点触发条件；未新增 Pro 模板、未升级或购买授权、未导入商业源码。WinUI owner、WebView 与 DispatcherTimer 的释放仍由宿主负责，不属于 HeroUI 组件可替代的职责。

未使用项保持不变：未采用新 Pro Navbar/模板、未为了焦点修复迁移宿主、未用组件模拟 Win32/WinUI 窗口生命周期。

## 运行证据

### 确定性焦点复现与页面核查

Kettu 浏览器实际打开 `http://127.0.0.1:5189/interaction-fixture.html?surface=tabs`。修复前在鼠标输入模式下程序化聚焦“客户端设置”，`focusVisible=false`，消息为 `overlay.close`、`overlay.prepare`、`dock.prepare-settings`；修复后同法只剩 `overlay.close`。随后 Tab/Shift+Tab 返回该按钮时 `focusVisible=true`，仍收到 `overlay.prepare` 和 `dock.prepare-settings`。完整记录见[焦点所有权观察](evidence/step2-round5/focus-ownership.json)。页面仅有 Vite 连接和 React DevTools 提示，0 个页面脚本异常。

`npm --prefix src-ui run build` 通过 TypeScript 检查并完成 3287 个模块的 Vite 构建。缩减后的生产 React + 明确内存宿主基础测试仍为 5/5 通过、0 页面脚本异常，见[基础组件结果](evidence/step2-round5/browser/basic-result.json)。这不是原生 WinUI、OS DPI、真实安装或性能认证。

### 原生 lifecycle 复测

测试包：`artifacts/ui-step4-supplement-round5-fix1-debug`，`Jinnangdai.Client.dll` SHA-256 为 `FC700C20C20DEBF95CA3B790D10A13FA6B729709721E3D3066829AD58F32E6EF`，构建身份见[build-identity.json](evidence/step2-round5/build/build-identity.json)。它是本地未签名 Debug 诊断布局，不是安装器或发行物。

命令保持为退回指定场景：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-SupplementalNative.ps1 -Mode lifecycle -Name ui-step4-supplement-round5-fix1-lifecycle -Package artifacts/ui-step4-supplement-round5-fix1-debug
```

结果：100 条 `LIFECYCLE` 记录；第一、第二组各 50 次菜单显示/释放、设置打开、5 次重复打开、分类 Enter/Tab、隐藏缓存。每组后自然等待 60 秒，`menuCorePresent=false`、`menuIdleHost.found=false`、`settingsOwnerPresent=false`、`settingsCorePresent=false`；无强制 GC、无 Trim。见[启动结果](evidence/step2-round5/native/fixed-lifecycle/launch-result.json)、[最终断言](evidence/step2-round5/native/fixed-lifecycle/report/result.txt)和[逐循环/回收状态](evidence/step2-round5/native/fixed-lifecycle/report/supplemental.json)。

机器总内存仍约 47.38 GiB，明确是可比环境而非 16 GB 实机。本轮没有新的标准 Release 成对前后性能数据，不把 Debug lifecycle 采样或历史数据冒称为当前性能达标；第4步历史短测 CPU 超门槛仍需独立复核。

## 保留失败和未验证项

- 原生系统菜单首路径虽 Escape 已关闭且 XAML 逻辑焦点返回，但前台 HWND 曾变为 Firefox；本轮未复测，不称已解决。
- 更新入口多场 15 秒状态/前台超时仍未充分归因；本轮未改更新窗口或更新机制。
- 既有实际原生 13 场中的 5 通过、8 未通过保持历史原样；本轮只增加一个聚焦 lifecycle 成功场，不用基础 React 结果掩盖原生失败。
- 未做 16 GB、全 DPI、172 控件/全部业务实例、完整性能长测、真实顶部更新入口、多主窗口退出、可信产品发布者非生产测试包、隔离安装、UAC、文件占用、覆盖迁移或回滚。
- 既有受控微软签名字节的 SHA-256/WinVerifyTrust/同 SPKI 正向门禁及 `Installs=0` 证据不变；本轮没有安装生产更新，也没有新增可信产品安装包。
- 用户计划原目录未来转正 1.0.5；本轮测试布局仍是 1.0.4，没有改版本、覆盖原目录、签名或生成 1.0.5 安装器。

## 安全与复核

[安全核验](evidence/step2-round5/safety.json)确认原目录 268 个源码哈希零差异、473 条 Git 状态一致、无任务诊断客户端遗留。未购买、导入证书、上传、发布或安装生产更新；无文档外用户发行产物。证据输入与复制哈希见[inputs.json](evidence/step2-round5/inputs.json)，一致性结果见[validation.json](evidence/step2-round5/validation.json)。

本轮只能交接“界面变更可验证”。原四项目标是否完成、正式版是否可发布，仍由后续逐项复测和既定独立复核决定。
