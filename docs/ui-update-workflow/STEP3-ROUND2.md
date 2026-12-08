# 第 3 步第 2 轮：独立更新窗口补验与关闭协调

日期：2026-12-08（Asia/Singapore）。起点为 `ef75a5dddc38f302135697337f9b6bca58ad4025`，仅在任务工作树和原分支继续。承接 [第 2 步返修](STEP2-ROUND2.md)，保留 [第 3 步初版](STEP3.md) 和 [第 4 步退回](STEP4.md) 的全部失败。

本轮交接“独立窗口可验证”的实现、范围限定的验收和未验证原因，**不是四项目标完成、可发布或安装批准**。最终结论仍由工作流既定独立复核给出，不额外发起评审会话。

## 本轮变化

1. 普通主窗口关闭使用应用级异步关闭门，覆盖“判断是否最后窗口→确认→等待标签清理→真实 Closed”。两个窗口同时关闭时，后一个须等待前一个退出 `LiveWindows` 后重新判断，不能都因看到两个窗口而跳过更新退出确认。确认期间其他普通关闭会排队；显式应用退出不等待这把门，仍走原协调退出。
2. 等待关闭门、确认或清理后，检查窗口是否已被显式应用退出关闭，避免访问已释放视图或重复调用 Close。清理解绑兼容未建立 CoreApp 的诊断构造；生产订阅/清理不另开绕过路径。
3. `StopAsync` 在 idle、available、ready、failed 等没有活跃工作的状态下，也发布明确 stopped 快照、使旧 offer/暂存安装资格失效；重复停止不重复通知。活跃工作仍等待后端真正结束；补上 Finish 与退役之间停止的竞态处理。
4. 新增仅诊断编译可用的真实顶部菜单、多主窗口关闭和可信签名字节夹具。标准 Release 排除这些类型，不引入测试源、证书信任开关或模拟安装入口。

核心文件：`ClientUpdateSession.cs`、`MainWindow.xaml.cs`。扩展诊断：`UpdateWindowSmoke.cs`、`MainWindow.Smoke.cs`、`TrustedUpdateWindowSmoke.cs`。本轮未改变更新来源白名单、SHA-256、WinVerifyTrust/同公钥策略、安装预检、试用版限制或真实安装器参数。

## 运行证据

完整逐次结果见 [native-summary.json](evidence/step3-round2/native-summary.json)，只接受最终 `UPDATE_WINDOW_PASSED` **且进程退出码 0**。不同构建、旧失败及未完成取证各自列出，不合并成“全部原生尝试通过”。

本轮共 **9 次原生尝试，7 次通过、2 次失败**。最终 v4 包的三场均有完整报告且退出 0：[直启顶部/最后主窗关闭](evidence/step3-round2/native/ui-step3-r2-final-main4/report/result.txt)、[启动器/实际退出按钮](evidence/step3-round2/native/ui-step3-r2-final-exit4/report/result.txt)、[直启/可信签名字节](evidence/step3-round2/native/ui-step3-r2-final-signed-direct/report/result.txt)。

| 层级 | 本轮结果及边界 |
|---|---|
| 修复前单元 | 新增 4 个停止状态用例全部失败，实际仍为 idle/available/ready/failed；见 [红测 TRX](evidence/step3-round2/tests/stop-before.trx) |
| 最终单元 | **732/732，0 失败/跳过**；含原 725 项、4 个停止状态、1 个延迟取消退役、2 个显式开启的 Windows 签名集成测试。见 [最终 TRX](evidence/step3-round2/tests/round2-final2.trx) 和 [全部轮次](evidence/step3-round2/unit-tests.json) |
| 生产 React＋内存宿主 | **9 组通过，0 pageerror**；50 轮安装确认取消/焦点、双击检查、下载失败重试、未知总量字节/速度、隐藏恢复、退出语义、360px/减少动效等明确断言。不是 OS DPI 或原生输入认证。见 [结果](evidence/step3-round2/browser/result.json) |
| 原生内存后台整场 | WinUI HWND＋生产 React＋桥接；设置入口、顶部真实菜单、主窗协调关闭以及完整退出均按汇总记录。网络/安装仍为明确替身；普通清理挂起由测试 gate 控制 |
| 原生签名数据正路径 | 内存 HTTP 的限速真实字节流＋实际生产下载/哈希/WinTrust/同公钥门禁＋真实更新 HWND；不执行任何候选文件。见 [签名夹具原始结果](evidence/step3-round2/native/ui-step3-r2-signed-native1/report/signed-fixture.json) |
| 标准 Release | 干净 Rebuild 成功；更新/顶部诊断类型及 dev HTML 排除检查见 [排除记录](evidence/step3-round2/standard-release-check.json)。仅本地未签名解包布局，不是发行安装器 |

原生输入区分：顶部 More、浮窗菜单项、设置及更新按钮使用 WebView CDP 鼠标分发，命中真实组件和生产桥接；系统关闭发送真实 `WM_CLOSE`，不冒称物理 Alt+F4。管理器 50 次复用、20 次隐藏恢复、最小化恢复直接调用真实窗口所有者。主窗口关闭挂接生产 `OnWindowClosing`/`RequestWindowClose`/`CleanupWindow`，不只是调用会话停止方法；账号/游戏服务故意不启动。

本轮明确补到：两个主窗口轮流从真实顶部菜单 3 次恢复同一更新 HWND/worker；实际设置按钮 3 次恢复后销毁设置，下载继续；首主窗真实清理受控挂起，次主窗等待，成为最后窗口后先提示；取消保留下载并显示当前进度，确认才停止任务。显式应用退出还覆盖普通主窗关闭确认待决、另一个主窗口新开时的协调关闭；更新窗“退出应用”确认取消与确认分开验收。

## 可信包正路径是什么、不是什么

使用本机已有的 `C:/Program Files/dotnet/dotnet.exe` 作为**惰性数据**，复制到隔离目录假扮当前已安装客户端，内存 HTTP 返回同一二进制。没有创建证书、导入信任、修改系统撤销策略或执行该文件。其 .NET 微软签名与当前真实产品的签名没有替代关系。

- 候选 SHA-256：`21A46F1E5235CF4E844B9DE5429F0E198B9C97A41F0503A66442F1D639CA3EE6`；大小 **167,208 字节**。
- 首场隐藏时实际字节 **8,192→16,384**，重新显示时至少为隐藏后 **9%**，仍是一次下载；随后真实取消，partial 文件清空。
- 显式重试后隐藏至完成，实际哈希、Windows 信任和相同 SPKI 校验成功，最终 **167,208 字节、ready、安装调用 0**。恢复后打开安装确认再取消，仍未调用安装保护替身。
- 另一已可信的嵌入签名样本 `msedgewebview2.exe` 先通过相同 WinVerifyTrust 策略，再因公钥不同被发布者门禁拒绝；不是把无签名拒绝冒充不同发布者拒绝。篡改副本同时被哈希与签名拒绝。样本公开证书元数据/哈希见 [输入身份](evidence/step3-round2/test-inputs.json)。

这证明所列 Windows 环境下的**可信签名数据夹具**下载→校验→原生 ready 正路径和不同公钥拒绝。仍未验证：锦囊妙计实际产品发布者证书、真实官方网络、便携 ZIP 全清单正路径、证书轮换/过期/撤销/缓存不可用的全部组合。缓存不可用继续失败关闭，不为测试放宽。

## 失败和诊断限制仍保留

- `ui-step3-r2-final-main-direct`：50 次实例复用已完成，但立即前台 HWND 断言失败，退出 1，没有进入顶部和多主窗补验。同期另有可见构建终端，但没有前台事件轨迹能证明因果，**不归因为外部焦点抢占，也不宣称产品焦点缺陷已修复**。相同字节包串行重复 `ui-step3-r2-final-main-direct-repeat` 整场通过；这不删除原失败。后续诊断加入有界状态等待和初始 HWND 观测，而非放宽前台必须正确的条件。
- `ui-step3-r2-final-exit3`：真实更新窗确认退出后进程退出 0，但没有最终报告，仍判取证失败。该桥接直接执行 Application.Exit，使 CDP 点击后的异步测试续体未运行；最终诊断改在最后主窗的真实 Closed 事件（列表移除之后）核验 stopped/更新 HWND 释放并写报告。仍须由外部运行器确认退出码 0，不能仅靠事件中的 marker。
- 隔离诊断省略 CoreApp；本轮汇总的空引用条目为 0，但仍有 first-chance 记录，例如全新隔离根首次读取尚不存在的 settings.json 时捕获 FileNotFoundException，随后 settings-load 成功。各场计数/哈希见汇总；捕获记录不等于未处理异常，也不能将整场成功写成原生日志零记录。前步诊断空引用保留在前步证据中，不据此推定生产启动错误。
- 历史 `0xc0000374`、第 4 步旧 CPU 超限和旧部分断言失败不改写。前步已给出的 MRM 越界证据和定向依赖修复见 [返修报告](STEP2-ROUND2.md)，本轮不重新升级平台，也不把历史所有崩溃归于同根因。

## 操作语义及未验证边界

| 操作 | 本实现及本轮验证 | 仍未覆盖 |
|---|---|---|
| 顶部/设置重新打开 | 同进程唯一更新窗口；还原最小化、激活、读取当前状态；不重复检查/下载 | 跨进程入口竞争；全部业务主窗实例 |
| 隐藏、X、WM_CLOSE | 只隐藏视图；下载/校验由应用会话持有，隐藏期间不投递视图刷新 | 物理 Alt+F4/系统所有关闭方式、实际网络环境 |
| 取消下载 | 请求取消并等待清理，真实 partial 清空后可重试，不退出应用 | 校验 CPU/磁盘耗时下的取消尾延迟 |
| 真正退出 | 停止并等待更新，再关闭窗口；最后主窗忙碌时确认；并发普通关闭重新判断 | 真实游戏/账号/插件事务的完整组合 |
| 下载完成 | 校验通过才 ready，不自动安装 | 产品签名包、便携包正路径 |
| 确认安装 | 旧有独立确认、安装前重验和保护保持；这里只验证取消、重复保护和模拟启动失败 | **真实安装、UAC、文件占用、迁移、回滚、安装器启动后取消和重启全部未验** |
| 退出后重新打开 | 需重新检查/下载；恢复保证只限同一存活应用会话 | 不实现退出/崩溃后断点续传；旧 staging 跨进程清理仍有缺口 |

新 [37 条更新场景表](step3-round2-acceptance.csv)保留每条历史状态和剩余原因，其中新增范围限定用例不等于整个控件通过；**0 个控件据此被提升为全场景验收完成**。原 [172 条逻辑控件](step2-round2-acceptance.csv)、[1376 个公共场景缺口](step2-round2-profile-gaps.csv)保留原样，供下一步合并逐项复测。

## 版本、参考与性能交接

继续使用既有 WinUI/.NET 8/WebView2/React、HeroUI **3.2.8** 和用户确认有效授权 Pro **1.0.1**；本轮没有新增 Pro 组件或升级授权。更新页既有 ProgressBar/Select/Modal/Card/Chip/Button 和 WindowDock Navbar 不重写；重读本地官方 Modal controlled 与 ProgressBar indeterminate 示例。Pro 不覆盖原生窗口所有权、任务生命周期、Windows 签名或安装事务。

[官方引用清单](evidence/step3-round2/official-references.json)承接版本固定源码和已封存官方案例；本轮也尝试在线检索/打开官方页，但工具未返回正文，不能冒称新一轮网页内容核验。关闭取消语义和签名策略另列 Microsoft AppWindow.Closing 1.7、WinVerifyTrust、WINTRUST_DATA 官方入口，实际实现以已有版本 API 与运行证据为准。

Windows App SDK 仍为前步选定的 `1.7.260224002`，其已停止服务风险和支持线迁移问题继续交独立复核，**本轮未获得发布版本批准**。

本轮没有新增轮询器或空闲计时器，但**没有重做前后性能测量，不能据此宣称低空闲开销/性能门槛通过**。下一步请对 `artifacts/ui-step3-r2-standard-final` 的标准包核对指纹后重测，不拿诊断包或旧数据冒充当前版本。

前一步历史参考（不是本轮新结果）：47.38 GiB 可比环境，非 16 GB 实机；Private 3×30 秒跨轮中位 **702.04→721.78 MiB**，单核 CPU **2.3575→2.8223%**（+0.46485 个百分点，距约定上限仅 0.03515）；300 秒 Private **677.87→620.09 MiB**。原始前后样本见 [前步数据](evidence/step2-round2/performance.json)。第 4 步更早 +0.51056 个百分点 CPU 失败仍保留。当前改动后的更新窗打开/隐藏/实际下载资源、50轮60秒回稳、每控件20样本可见帧时延、16GB及全DPI均待下一步实际测量。

## 复现与保护

在任务根目录运行，每次使用新的输出名；原生交互应串行执行，不与可见构建/其他原生输入任务并行：

```powershell
# 只读选择已有嵌入签名二进制作为惰性夹具，不生成/导入证书
$env:JND_TEST_TRUSTED_BINARY='C:/Program Files/dotnet/dotnet.exe'
$env:JND_TEST_DIFFERENT_PUBLISHER_BINARY='C:/Program Files (x86)/Microsoft/EdgeWebView/Application/159.0.4402.43/msedgewebview2.exe'
dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -c Release -p:Platform=x64 --logger 'trx;LogFileName=new.trx' --results-directory artifacts/ui-step3-r2-tests-new
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-Step3Diagnostic.ps1 -Name ui-step3-r2-fixture-new -WindowFixture
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-r2-main-new -BinaryDirectory artifacts/ui-step3-r2-fixture-new -UseLauncher -SettingsEntry -MainEntry
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-r2-exit-new -BinaryDirectory artifacts/ui-step3-r2-fixture-new -UseLauncher -SettingsEntry -CoordinatedExit
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-r2-signed-new -BinaryDirectory artifacts/ui-step3-r2-fixture-new -SignedPackage
```

若机器没有这些可信样本，两个显式集成测试会说明原因并跳过；不能计为正路径通过。原生签名夹具必须显式提供文件路径，否则拒绝运行。替代样本也须先通过未改动的生产信任策略。

浏览器：`npm --prefix src-ui run dev -- --host 127.0.0.1 --port 5187 --strictPort`，再运行 `node docs/ui-update-workflow/test-update-window.cjs 新名称`。Kettu 浏览器已实际打开 ready 页、打开安装确认并 Escape：焦点返回“安装更新…”，ready 不变，installs=0；见 [观察记录](evidence/step3-round2/kettu-browser-observation.json)。

已关闭本轮 5187 预览，避免干扰下一步性能测量；未动无关服务。结束核验原目录 **268 源码哈希全部不变、473 条状态不变**，无遗留诊断客户端。[证据校验](evidence/step3-round2/handoff-validation.json)重算原始测试/包/输入哈希、37 个唯一场景 ID、JSON 和本报告本地链接。

[构建指纹](evidence/step3-round2/build-fingerprints.json)、[输入身份](evidence/step3-round2/test-inputs.json)、[源目录保护](evidence/step3-round2/source-safety.json)和 `collect-step3-round2.cjs`/`verify-step3-round2.cjs` 支持独立重算。证据收集只复制允许列表中的报告、TRX、公开证书元数据和截图，不提交用户 Payload、账号、浏览器 profile、原始完整日志、二进制、转储或环境变量。

未购买、发布、推送、上传、安装生产更新或修改系统信任。没有用户发行产物，诊断解包布局不登记为发行 deliverable。原目录用户改动须继续保持；下一步按标准包身份复测交互/性能及上述缺口，最终放行仍由独立复核决定。
