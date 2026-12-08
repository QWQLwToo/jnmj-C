# 第 3 步：独立更新窗口实现与可核查边界

后续补验与关闭修复见 [第 3 步第 2 轮](STEP3-ROUND2.md)。本文件的初版版本、失败和缺口保持历史原样，不当作当前复测结论。

日期：2026-12-08（Asia/Singapore）。基于第 2 步 `f3f70b3`，任务分支不变。这里只交接可验证实现、测试及失败记录，不给出可发布或四项目标全部完成的结论。

## 结论与阻塞

已实现应用级后台会话与单实例 WinUI 更新窗口。顶部和设置入口调用同一所有者；窗口隐藏不取消任务，恢复读取当前会话进度。下载与安装分离，补齐 SHA-256、Windows 信任及当前发布者公钥校验，未引入放行开关。

725 项单元测试全部通过；真实 React 组件的 9 组浏览器隔离回归通过。早期更新窗原生受控整场通过且同包重复通过，覆盖 50 次打开、聚焦、20 轮隐藏恢复、后台完成、失败重试及显式安装替身。

**仍有发布阻塞：扩展原生回归多次以 `0xc0000374` 退出。** 设置入口三次恢复已有窗口的断言曾通过，但下一动作销毁设置后没有完成报告；另一轮全部更新窗断言已写出，退出阶段仍崩溃，整场必须记为失败。事件仅给出 `ntdll.dll`，没有可归因堆栈；不能认定与第 2 步同根因，不能认定已经解决，也不能因局部断言通过而宣布宿主稳定。后续第 4 步必须继续定位、修复并复测。

尚无可信签名更新包的完整正向夹具；真实安装、UAC、文件占用、迁移/回滚及多主窗口协调退出均未验。没有购买、签名、发布、上传或安装生产更新。

## 1. 实现范围

| 位置 | 本步变化 |
|---|---|
| `Core/Services/ClientUpdateSession.cs` | 脱离视图的状态所有者，单操作预留、命令版本、取消与停止、过期进度隔离 |
| `Core/Services/UpdateDownloadProgress.cs`、`GitHubUpdateService.cs` | GitHub asset `digest` 传递；实际字节/总量/累计平均速度，未知总量不用伪百分比，约 10Hz 限频 |
| `Shell/Helpers/ClientUpdateWindows.cs` | 全进程唯一会话与窗口，重新打开恢复并激活已有实例 |
| `Shell/Views/ClientUpdateWindow.cs` | 独立 HWND、最小化恢复、关闭拦截、隐藏无轮询刷新、WebView 故障原生恢复界面 |
| `src-ui/src/Update.tsx` | 渠道、状态、进度、版本说明、取消、隐藏、安装及退出确认 |
| `Common/Installation/UpdatePackageTrust.cs`、`Shell/Updater/OverwriteUpdater.cs` | 强制哈希/签名/同公钥；会话独占 staging；安装前重验及重解压；复用既有安装策略 |
| `MainWindow`、`SettingsWindow`、`ClientRestart` | 顶部和设置共同入口；删除原设置中的直接下载覆盖；真正退出先停止后台任务 |

沿用 WinUI 3 / Windows App SDK **1.6.250108002**、.NET 8、WebView2、React、HeroUI **3.2.8** 和已获用户确认授权的 Pro **1.0.1**。独立窗口不是独立进程，不把任务放到设置窗口生命周期中。

## 2. 操作语义与状态

| 操作 | 结果与限制 |
|---|---|
| 顶部“客户端更新窗口” / 设置“打开独立更新窗口” | 复用已有窗口、还原最小化并聚焦；不自动重复检查或下载 |
| 隐藏、右上角 X、系统 WM_CLOSE / Alt+F4 路径 | 仅隐藏，不释放后台会话；恢复时发最新快照，不从 0 重新下载。原生 WM_CLOSE 已验，真实 Alt+F4 按键未输入 |
| Escape | 没有确认框时隐藏；确认框中先取消确认。浏览器已验，原生按键未验 |
| 取消下载 | 进入取消中，发令牌并等待工作退出；partial 清理后可重试，不终止应用。不等于隐藏 |
| 下载结束 | 进入校验，验证通过才显示可以安装；**不会自动安装** |
| 安装 | 单独确认；重验原始包及签名后才启动安装器/覆盖脚本。失败可重试，不重复交接；真实执行未验 |
| 退出应用 / 关闭最后主窗口 | 设计为停止并等待后台任务、关闭窗口；忙碌的最后主窗口要求确认。全窗口原生协调与退出稳定性仍阻塞 |
| 安装器启动后的取消 | 属于安装器行为，不再是“取消下载”；实际行为未验证 |

状态覆盖：等待、检查中、无更新、发现更新、下载中、校验中、取消中、已取消、可安装、启动安装中、已交接、失败和停止。渠道变更/重新检查使旧 offer 和会话就绪路径失效。命令 Revision 不随每次进度刷新变更，避免用户点击取消时被新百分比误判为过时命令。

恢复保证限于**同一应用会话**。退出后不续传、不自动从磁盘恢复上次下载；需重新检查/下载。旧 staging 的跨进程清理策略、长期磁盘占用未作完整验证。后台的持续性以应用仍存活为前提，不能覆盖本次原生崩溃。

## 3. 官方参考、组件覆盖与授权

沿用[第 1 步官方参考](evidence/official-references.json)和[已有授权核对](evidence/authorization.json)，本步新增[8 份官方引用元数据](evidence/step3/official-references.json)。在线搜索/打开工具未返回正文，改为直接 HTTPS 获取官方页面并保存时间、状态、标题、长度和 SHA-256，不复制商业源码。

- HeroUI 官方 ProgressBar 的确定/不确定进度示例、Select 受控值与禁用示例、Modal 受控确认和关闭示例；滚动文档与本地 `.heroui-docs/react`、安装包 3.2.8 定义交叉检查，并核对固定 `v3.2.8` ProgressBar 官方源码。
- 使用 `ProgressBar`、`Select/ListBox`、`Card`、`Chip`、`Button`、`Modal`；沿用原 `WindowDock` 的已授权 Pro Navbar，没有购买/升级。没有新增 Pro 组件或声称 Pro 覆盖原生 HWND、系统菜单、更新后台、签名校验或安装事务。
- GitHub REST release assets 官方响应示例中的 `digest: sha256:…` 用于现有官方源资产摘要；无摘要失败关闭，不做静默兼容放行。
- Microsoft AppWindow 1.6 的 Hide 语义用于视图隐藏；WinVerifyTrust 及 WINTRUST_DATA 官方说明用于信任判断、缓存撤销查询和结果判断。

网页 URL 和校验元数据见 JSON；本地版本核对优先于可能已滚动更新的网页 API。继承前步的主题/实时减少动效和焦点机制；不是全 DPI、高对比或屏幕阅读器认证。

## 4. 安全门禁及未验证正路径

1. 保留官方 GitHub 更新渠道及来源白名单、试用版停用覆盖更新、安装目录/清单/目标预检等现有保护。
2. 下载前要求有效 64 位十六进制 SHA-256；完成后实际计算；失败不进入 ready，清理本次下载，不覆盖已有成功文件。
3. 对安装器或便携包内的 `Jinnangdai.Client.exe` 运行 Windows Authenticode；当前安装客户端也必须可信。两者签名公钥 SHA-256 固定时间比较。不凭同名发布者字符串放行，不导入证书。
4. WinTrust 使用缓存撤销查询及除根以外链撤销检查，返回值非零失败关闭。缓存/信任不可用可能阻止合法离线安装；未穷举证书、时间戳和撤销环境，不能将单位测试的无签名拒绝等同于所有证书策略都验证完毕。
5. staging 放在应用 LocalRoot 的进程/GUID 独占目录。安装前锁定原始包、重新哈希/签名校验；便携包由原始 zip 重新解压，必须含既有完整性清单，再跑内容策略和目标预检；不信任旧 extracted 目录。
6. 同公钥策略会阻止没有可信签名的本地构建及更换签名密钥的更新。后续若要轮换密钥，需要明确设计和授权，不能在 UI 步骤中绕过。没有可信签名正向夹具，真实生产包可用性**未验证**。

保留既有安装器/覆盖脚本路径，未把它升级成事务性安装或保证回滚。脚本执行、权限、磁盘满、锁文件、重启及清理等不能仅据静态核对宣称完成。

## 5. 测试证据与失败记录

| 层级 | 结果 | 证据及边界 |
|---|---|---|
| 单元 | **725/725**，0 失败/跳过 | [摘要](evidence/step3/unit-tests.json)、[原始 TRX](evidence/step3/tests/step3-transfer.trx)；HTTP/安装后台用内存替身，文件与无签名 Windows 信任拒绝使用真实实现 |
| 浏览器 | **9 组通过**，0 页面异常 | [第 3 轮结果](evidence/step3/browser/3/result.json)；真实生产 React + 内存宿主，非 HWND。50 轮确认取消/Escape与焦点、快速双击、失败重试、未知大小、Space取消、隐藏恢复及360px深色/减少动效 |
| 原生初版 | **2 场通过**，退出码均 0 | [首次](evidence/step3/native/ui-step3-native-launcher-1/report/result.txt)、[同包复跑](evidence/step3/native/ui-step3-native-launcher-original-repeat/report/result.txt)；真实 WinUI/WebView/React + 受控后台，不启动真实安装器 |
| 原生扩展 | **失败阻塞** | [8 场汇总](evidence/step3/native-summary.json)、[系统事件](evidence/step3/native-crash-events.json)；6 场非零退出，具体见下文；不能合并成“整场全部通过” |
| 标准 Release | 干净构建成功；启动冒烟退出 0 | [构建摘要](evidence/step3/build-logs.json)、[布局指纹](evidence/step3/build-fingerprints.json)、[启动结果](evidence/step3/startup/run-1/run.json)；12秒冒烟不是性能验收 |

原生初版通过的场景：50 次复用和前台 HWND；下载17%隐藏、68%恢复；真实 WM_CLOSE 只隐藏；20轮隐藏恢复仍一次下载；注入视图故障重载后86%；取消、失败重试；隐藏期间完成恢复ready但安装调用为0；取消安装确认不调用；显式确认只一次失败调用；StopAsync等待后台取消。

扩展测试与失败不能省略：

- `native-1` / `native-release-1`：直接启动 Debug / 诊断 Release，`0xc0000374`，没有断言报告。
- `native-launcher-1` 和 `native-launcher-original-repeat`：经启动器均完整通过。**不能由此推导启动器已修复根因。**
- `native-launcher-2`：经启动器仍同码退出，无断言。
- `native-launcher-3`：最小化恢复和实际设置按钮3次恢复同一 HWND/worker 的 checkpoint 已记录。随后销毁设置的流程未完成，进程同码退出；最后 checkpoint 只定位执行进度，不是 native 出错点或因果堆栈。
- `native-launcher-4`：包含最小化恢复的全部更新窗断言及 `UPDATE_WINDOW_PASSED` 已写出，但**进程退出码仍为同一错误，所以整场失败**。当前脚本同时校验报告及退出码，不接受仅 marker 通过。
- `native-settings-1`：最新专用设置入口诊断开关复测，同码退出；只到隐藏恢复 checkpoint，未取得设置入口最终报告。

保留两次早期编译失败及修正后的构建记录（流类型、Helpers 命名空间）；首次单元命令缺少 x64 参数的失败不算单元失败通过。旧报告不覆盖，后续原生问题需带堆栈或等效根因证据定位，修复后用新输出目录重跑。

## 6. 逐项验收及性能边界

[32 个控件/场景条目](step3-update-acceptance.csv)展开原清单 W01–W15，追加 W16 主题/窗口、W17 资源。W13-c 明确为失败阻塞。这里的“已验证”仅指所列层级/条件；无一项据此升级成所有设备和场景通过。

原 172 项清单保持历史不改写：设置 U03–U05 的渠道、检查、直接覆盖行为移入新窗，原设置卡只保留打开入口；顶部新增直接打开新窗的菜单项，其他“关于”/设置入口仍保留原设置分组。第 4 步应合并本步新增场景逐条复测，不能只复用第 2 步 CSV 状态。

机器为 **47.38 GiB 可比环境，非16 GB实机**，Windows 11 Insider Preview 26220、固定 WebView2 159.0.4402.43。这里只保存标准Release一轮12秒启动/进程组外部样本，[环境与方法](evidence/step3/startup/environment.json)已标注非前后比较；启动655ms只有1次，不能推导改善或达标。CPU/Private/WS、真实20样本交互尾延迟、长时空闲、16GB、全DPI留第4步，继续使用前步同条件基线。

隐藏不新增轮询定时器，进度通过事件且只在可见时投递视图刷新；后台实际下载/校验仍按任务执行。没有用无刷新实现来冒充已经测得低空闲开销。

## 7. 复现与交接

在任务根目录运行（所有运行根由脚本隔离，名称必须新建，不覆盖旧证据）：

```powershell
dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -p:Platform=x64 --logger "trx;LogFileName=step3-recheck.trx" --results-directory artifacts/ui-step3-recheck-tests
node docs/ui-update-workflow/test-update-window.cjs recheck
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-Step3Diagnostic.ps1 -Name ui-step3-recheck-fixture -WindowFixture
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-recheck-native -BinaryDirectory artifacts/ui-step3-recheck-fixture -UseLauncher
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-recheck-settings -BinaryDirectory artifacts/ui-step3-recheck-fixture -UseLauncher -SettingsEntry
node docs/ui-update-workflow/collect-step3-evidence.cjs
```

浏览器脚本要求5187隔离Vite服务及现有Playwright/Chromium，可用 `PLAYWRIGHT_MODULE` / `CHROMIUM_EXE` 指定，具体见脚本。上述浏览器命令输出到 `artifacts/ui-step3-browser-recheck`。Kettu浏览器已实际打开该夹具检查ready及安装确认并取消；它不是生产下载源。5187预览保留，未动前步5186和无关5173。原生测试不打开生产游戏、不安装真实更新。

诊断入口只在 `DEBUG || UPDATE_WINDOW_SMOKE` 编译；标准Release不含诊断类型。Dev HTML没有进入Vite生产输出，[排除检查](evidence/step3/production-fixture-check.json)可重算。`artifacts/ui-step3-final-package`是本地未签名调试布局，不是发行安装器，不能用于生产升级，也不登记为发行 deliverable。

[源目录保护](evidence/step3/source-safety.json)：原目录268源码SHA-256无变化、473状态不变。没有复制账号、浏览器资料或私有Payload进Git。构建布局、浏览器配置和原生数据均留忽略的artifacts目录；仓库只收集脱敏测试报告、截图、指纹及脚本。结束检查未发现遗留诊断客户端。

本步交给后续的优先事项：原生堆损坏（启动、设置创建/销毁与最终退出）根因及修复复测；实际顶部菜单和多主窗口协调退出；可信签名正向可控包；安装/UAC/迁移保护；32场景合并172逻辑控件逐项验收；同条件性能比较。最终结论仍由已安排的独立复核给出，不另开未经用户同意的新评审会话。
