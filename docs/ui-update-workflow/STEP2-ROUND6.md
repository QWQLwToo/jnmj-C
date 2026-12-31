# 第 2 步第 6 轮：顶部与设置返修交接

日期：2026-12-08（Asia/Singapore）。起点提交 `db86dfbf02d3c71a1049166f700b60a170e2ad1b`，指定任务分支。本轮只处理退回项：设置窗口默认比例与侧栏 Logo、预热缓存自然释放、设置入口到独立更新窗口的焦点转交。没有扩大到完整控件矩阵或新一轮性能长测。

本交接的结论是“界面变更可验证”，不是四项目标全部完成、1.0.5 发布批准或安装认证。最终结论仍由工作流的独立复核给出。

## 用户界面要求

[用户要求落地记录](evidence/step2-round6/ui-request-resolution.json)固定了以下边界：

- 设置窗口默认目标改为 `1120 × 760` 逻辑像素，按当前 DPI 换算物理尺寸，仍受当前显示器工作区 85% 上限约束；没有照抄截图物理像素。
- 设置侧栏默认宽度为 240px，窄布局为 184px；右侧主区在 1120px 视口中约 880px，双栏卡片约 392.5px，不产生横向溢出。
- 只移除左侧侧栏顶部重复的应用图片，保留“锦囊妙计 / 客户端设置”文字、九个分类图标和标题栏应用 Logo；折叠侧栏不再保留空品牌头。

Kettu 浏览器已实际打开 `http://127.0.0.1:5189/interaction-fixture.html?surface=settings`，HTTP 200，并在 1120 × 760 视口检查页面。生产 React 加明确内存宿主的[结果](evidence/step2-round6/browser/result.json)为：侧栏应用图片 0、标题栏 Logo 1、分类图标 9、侧栏 240px、主区 880px、无横向溢出、页面脚本异常 0；[截图](evidence/step2-round6/browser/settings-1120x760.png)只作为 Web 布局观察，不冒充原生 DPI 全矩阵。

## 预热缓存与自然释放

退回场曾在初始预热后报告 `Natural 20s prepared cache failed to release`，但没有定位具体 owner/Core。本轮将预热到期改为明确的 20 秒租约：

- 每次准备、展示或关闭都会推进租约并取消、释放旧 `CancellationTokenSource`，避免旧回调和重复计时器积压。
- 保留 WinUI `DispatcherTimer`，同时用同一 20 秒时限的可取消 `Task.Delay` 在高优先级 DispatcherQueue 上触发一次到期检查，避免诊断期间 UI 定时器被持续工作饿死。
- 到期仍只关闭隐藏或尚处于准备态的设置窗口；已真正展示的窗口不会被旧租约关闭。
- 没有调用强制 GC、工作集 Trim，也没有缩短 20 秒产品租约。

最终 Debug 诊断包的 DLL SHA-256 为 `D050DBE0EDEBB270A376034FE793D770A8B5664EE1C1C20792C6E1319B4EA12C`，见[构建身份](evidence/step2-round6/build/build-identity.json)。同一包的[预热运行](evidence/step2-round6/native/prewarm/launch-result.json)退出码 0、标记通过；[分项状态](evidence/step2-round6/native/prewarm/supplemental.json)显示 150% DPI 下，目标 `1120 × 760` 对应物理 `1680 × 1140`，到期前 settings owner/Core 均存在，到期后两者均不存在。该结果关闭了本轮聚焦的“预热自然到期”失败，但不把此前全部内存现象直接定性为泄漏或宣称所有生命周期场景完成。

## 更新入口焦点

顶部菜单和设置按钮现在把调用源窗口传给单实例更新窗口。只有调用源窗口在点击瞬间确实是系统前台窗口时，更新窗口才执行安全的前台转交；若 Firefox、Kettu 或其他外部应用已经在前台，不会凭后台调用抢走焦点。原有单实例、最小化恢复、隐藏继续后台工作和真实会话快照逻辑不变。

同一最终包的[设置入口运行](evidence/step2-round6/native/settings-entry/launch-result.json)退出码 0。连续三次真实设置 WebView 按钮点击均从同一 settings HWND 转到同一 update HWND，点击后和等待后前台均为 update HWND，见[逐次记录](evidence/step2-round6/native/settings-entry/settings-activation.json)。设置窗口关闭后，受控下载仍继续到 72%；随后显式协调停止，worker 被回收。[后端摘要](evidence/step2-round6/native/settings-entry/settings-entry-summary.json)为 Checks=1、Downloads=1、Installs=0、ActiveDownloads=0、RetiredDownloads=1；[原始断言](evidence/step2-round6/native/settings-entry/result.txt)包含 `UPDATE_WINDOW_PASSED`。该测试使用内存更新后端，没有网络下载、安装器或生产更新。

## HeroUI 与授权边界

[版本和组件边界](evidence/step2-round6/heroui-boundary.json)继续使用 WinUI / .NET 8 / WebView2 / React、HeroUI 3.2.8 和用户已确认授权的 HeroUI Pro 1.0.1。设置导航继续由已有 Pro Sidebar 负责，参考本地版本匹配的 Sidebar 类型声明、CSS，以及仓库内 HeroUI 设计原则和动效文档。现有 Sidebar Provider 的键盘、可访问性和减少动效契约未被替换。

本轮没有新增 Pro 组件或模板，没有购买或升级授权，也没有为了视觉组件重写 WinUI 宿主。WinUI HWND 尺寸、前台转交和 WebView 缓存生命周期仍由宿主负责，不伪装成 HeroUI 能力。

## 构建与检查

- 单元测试原始 [TRX](evidence/step2-round6/tests/step2-round6.trx) 与[摘要](evidence/step2-round6/tests/summary.json)：总计 732，执行并通过 730，失败 0；另 2 项需要显式可信签名二进制，未执行。
- 前端生产构建通过；Kettu 浏览器实际页面和独立 1120 × 760 自动布局检查均通过。
- 两项最终原生聚焦测试均使用上述同一 DLL 字节：预热自然到期通过，设置入口三次焦点转交和 worker 清理通过。
- PowerShell 语法、Node 脚本语法、`git diff --check`、证据 JSON、复制文件 SHA-256 和文档链接在提交前复核。

## 性能、安全和未验证项

本机约 47.38 GiB，为可比环境而非 16 GB 实机。本轮按用户缩减后的返修范围没有新增标准 Release 成对 3 × 30 秒或 300 秒长测，因此不宣称当前性能门槛通过，也不覆盖此前保留的数据与失败。原生输入到可见帧、16 GB、全 DPI、多屏、完整 172 控件、真实业务实例、真实产品签名正向安装包、UAC、文件占用、迁移和回滚仍未验证。

[安全记录](evidence/step2-round6/safety.json)重新核对原目录 268 个源码哈希和 473 条 Git 状态，均与已确认快照一致；无任务诊断客户端残留。没有改版本、可信发布者门禁或安装器，没有购买、导入证书、覆盖原目录、上传、推送、发布或安装生产更新。实际受测版本仍为 1.0.4，未生成 1.0.5 安装器或其他用户发行产物。

用户新增的“按 HeroUI 设计理念重新设计现代化 Splash”和“工作流独立复核后将工作树安全合并回主工作区”已作为后续明确事项保留。本轮没有提前修改 Splash，也没有提前覆盖 `E:\Desktop\jinnangmiaoji\jinnangmiaoji_dev`，以免绕过当前工作流和独立复核。
