# 第4步：逐项复测交互和性能

本文件保留第1轮历史失败。当前复测与返修要求见 [第4步第2轮](STEP4-ROUND2.md)，不得将历史失败或新一轮成功互相覆盖。

2026-12-08，Asia/Singapore。测试产品源码为 `f4a35e824351ae224f488782f38d3cd7da2108c8`；本步只修改复测脚本和证据文档，不修产品代码，不代替最终独立复核。

## 阶段结论

**提交「界面需要修复」，退回「完善顶部和设置交互」。** 当前源码干净 Debug 构建经启动器运行顶部/设置原生整场，仍以 `0xc0000374` 退出，没有最终断言报告。另一次保留 Debug 直接运行也失败。必须先取得可归因的原生堆栈或等效证据，修复创建/销毁/退出稳定性，再补逐控件验收；不能用单元、浏览器或更新窗专项成功关闭这个阻塞。

该失败来自明确的诊断入口，不足以证明标准生产启动存在相同故障；标准Release诊断启动链本轮8次均退出0。当前无法区分是产品宿主、诊断入口还是该运行组合造成，退回阶段须定位并修复验收路径或产品根因，随后提供稳定的实际应用交互证据，不能未经归因改动产品绕过失败。

独立更新窗的**新构建受控原生夹具连续两场通过，退出均为0**，补到了设置关闭后下载继续的证据。但保留的第3步更新窗包在本轮两次仍崩溃，没有产品修复或根因证据，不能声称干净重建解决问题。完整验收证据尚不齐全，不进入独立审查放行，不宣称四项目标完成或可发布。

## 本轮运行与结果

| 对象 | 操作与预期 | 实际与判定 | 原始证据 |
|---|---|---|---|
| 原生顶部/设置，保留Debug直接运行 | 完成HeroSettingsSmoke场景和退出0 | 退出`-1073740940`，无报告；失败。该次未在重建前另存DLL指纹，仅作辅助复现 | [运行结果](evidence/step4/native/ui-step2-step4-current/launch-result.json) |
| 原生顶部/设置，当前源码干净Debug包，经启动器 | 同一场景，最终marker且退出0 | 退出`-1073740940`，无报告；失败。新包指纹已封存 | [运行结果](evidence/step4/native/ui-step2-step4-clean-launcher/launch-result.json)、[启动器错误](evidence/step4/native/ui-step2-step4-clean-launcher/launcher-error.txt) |
| 第3步保留更新窗包，SettingsEntry，重复两次 | 设置入口复用、关闭设置、后台继续和最终退出 | 两次同码崩溃，无完整报告；失败 | [首次](evidence/step4/native/ui-step3-step4-native-1/launch-result.json)、[重复](evidence/step4/native/ui-step3-step4-native-2/launch-result.json) |
| 当前源码干净Release更新夹具，SettingsEntry，重复两次 | 同一场景，完整marker且退出0 | 两次完整通过；限原生受控后台 | [首次整场](evidence/step4/native/ui-step3-step4-clean-native/report/result.txt)、[重复整场](evidence/step4/native/ui-step3-step4-clean-native-repeat/report/result.txt) |
| 生产React组件＋内存宿主 | 顶部/设置12组、更新窗9组显式断言 | 21组通过，0页面脚本异常；非WinUI验收 | [顶部/设置](evidence/step4/browser/top-settings.json)、[更新窗](evidence/step4/browser/update.json) |
| 单元、受控HTTP、临时文件、Windows无签名拒绝 | 既有725测试 | 725通过，0失败/跳过；无签名正向夹具 | [摘要](evidence/step4/unit-tests.json)、[原始TRX](evidence/step4/tests/step4.trx) |

[6次原生汇总](evidence/step4/native-summary.json)与[系统事件](evidence/step4/native-crash-events.json)完整保留。失败事件仅显示`ntdll.dll`、`0xc0000374`；另查[本轮WER元数据](evidence/step4/wer-metadata.json)，只有Report.wer和StackHash分桶，没有转储或可归因调用栈。不能认定不同场景同根因或无回归。新包的成功与旧包的失败都有效，不能挑选成功结果替换失败。

原生输入方法：更新窗按钮由WebView的CDP输入分发，命中真实生产React、桥接和应用级会话；重复打开和隐藏循环调用真实窗口所有者；系统关闭使用真正的`WM_CLOSE`；设置关闭使用`CloseFromOwner`；渲染故障和重载由诊断方法注入。它们不是全部物理鼠标/原生键盘输入，也不等于实测杀渲染进程。Computer use列应用调用未获得返回，本轮没有宣称人工桌面工具验收。

## 补到的更新场景及边界

两次成功整场均完成：50次复用同一窗口、还原最小化及前台聚焦；17%隐藏、恢复68%；实际设置按钮3次恢复同一HWND和worker；销毁设置后显示72%、下载仍为1；`WM_CLOSE`只隐藏并恢复83%；20轮隐藏恢复不重复下载；注入视图故障并重载后显示86%；取消后重试、注入下载失败后重试；隐藏完成后ready且安装调用为0；取消安装确认不调用安装器；明确确认只记录一次安装启动失败；下载中`StopAsync`等待取消，最后正常退出。

后台是明确的内存替身，未发生网络下载或真实安装。注入百分比证明读取当前共享会话快照，**不证明真实网络字节传输**。HTTP下载和partial清理、哈希不匹配、无签名拒绝分别由实际服务单元覆盖，不能拼接成完整可信更新包到ready的原生端到端正路径。退出测试只证明会话停止及该专项退出，不证明全主窗口协调关闭。

组件层补验包括：20次/50ms开关和新建动作；九分类快速往返；50轮模态取消/Escape与焦点返回；数字越界、空值、Select和Slider键盘；保存失败与重试/忙碌；实时减少动效；标签选择、上下文、静音、快捷键重复保护；下载检查重复命令、错误重试、未知长度字节与速度、取消、安装确认、退出确认。1280/1024/853/640/480等CSS宽度及更新窗360px深色确认框通过，**不是100/125/150/200%系统DPI测试**。

Kettu浏览器也实际打开ready、点击安装确认再按Escape：焦点回到安装按钮，`installs=0`、仍为ready，见[观察记录](evidence/step4/kettu-browser-observation.json)。该页面明确标注内存宿主夹具，不是生产应用或更新源。

## 逐项清单

- [172条逻辑控件映射](step4-acceptance.csv)：保留原ID，列操作、预期、实际、结果、证据、历史覆盖及缺口；没有一项声称全部适用场景通过。
- [本轮逐场景记录](step4-scenes.csv)：每次原生整场、21组组件回归、11项原生细分、前步32项更新场景逐一对应，并列未验证场景。范围限定的场景通过不提升为整个控件通过。
- [1376条控件×R01–R08缺口](step4-profile-gaps.csv)：172×8全部逐行说明，避免共享Switch或一个菜单场景替代每个业务实例。各项公共场景尚未完整验收，不自动标“不适用”或通过。
- [机器可读汇总](evidence/step4/acceptance-summary.json)：保留失败和未验证；第2步真实OS Tooltip未出现的旧失败没有被本轮启动失败覆盖或关闭。

原生整场未到达的顶部/设置业务控件均标未验证；不能把前步的部分checkpoint、九分类渲染清单或本轮组件通用测试写成每个实际业务控件通过。账户、插件、菜单等动态实例仍须在稳定宿主里逐个展开。

## 同条件性能

使用原[Measure-Baseline.ps1](Measure-Baseline.ps1)方法，新建数据目录，用固定WebView2 `159.0.4402.43`、单标签、GPU开启、无注入脚本、零popup/frame/window循环。准确导入前测包对应`bf493f3`，先逐文件核对前步SHA；后测为当前源码干净标准Release，未含专项诊断类型。前后同机同电源Turbo、相同运行参数，采样期间未并行构建、浏览器自动化或原生交互。顺序为前3×30秒、后3×30秒、前300秒、后300秒，未随机交错，仍有时序/系统背景负载限制。

Windows 11专业版Insider Preview 26220，Intel Core Ultra 7 251HX、18逻辑CPU、物理50,873,262,080字节（47.38GiB），**非16GB实机**。此诊断页有250ms心跳和iframe，未运行实际游戏，不是真实零工作空闲。更新窗未打开，这些数据不能证明下载/隐藏阶段开销或50轮生命周期回稳。

进程组为client＋已观测后代＋活跃launcher；未主动trim/GC。每秒请求采样，按实际单调间隔计CPU；初见PID不计CPU增量。稳态截取`elapsedMs >=10000 && <=最后样本-2000`；Private/WS用稳态中位，跨三轮再取中位；WS共享页可能重复。p95用nearest-rank，保留各轮而非隐藏波动。详情和原始样本见[performance.json](evidence/step4/performance.json)、[运行身份](evidence/step4/performance/identity.json)和[四组运行结果](evidence/step4/performance/attempts.json)。

采样于12:52:35–13:06:15完成，前后共8次运行，全部fixture成功且退出0。四组原始样本与结果均保留。

| 指标 | 前3×30秒跨轮中位 | 后3×30秒跨轮中位 | 差异/判定 |
|---|---:|---:|---|
| Private MiB | 745.86 | 749.58 | +3.71 MiB / +0.498%；门槛37.29 MiB，内存通过 |
| Working Set MiB | 1063.15 | 1055.92 | -7.23 MiB；共享页可能重复计数 |
| 进程数 | 12 | 12 | 0 |
| 单核CPU % | 2.34295 | 2.85351 | **+0.51056个百分点，超过0.5，失败** |
| 启动ms | 718 | 625 | 仅3样本，不作改善结论或p95认证 |

保留逐轮Private：前744.54/745.86/750.57，后758.75/749.58/709.30 MiB；逐轮单核CPU：前2.0997/3.3599/2.3430%，后3.7190/1.8205/2.8535%。CPU跨轮波动明显，超限幅度虽小，仍不能四舍五入为通过；需后续分析和独立复测，不挑选更低轮次或以五分钟结果替代短测门槛。

| 300秒诊断空闲指标 | 前 | 后 | 差异/判定 |
|---|---:|---:|---|
| Private MiB中位 | 708.40 | 627.95 | -80.45 MiB；该场景内存通过 |
| Working Set MiB中位 | 1059.06 | 890.14 | -168.93 MiB |
| 进程数中位 | 12 | 10 | -2 |
| 单核CPU % | 2.67807 | 2.05342 | -0.62465个百分点；该场景通过 |
| 启动ms | 615 | 648 | 各仅1次 |

这是默认未打开更新窗的诊断负载比较；五分钟内存下降与缓存回收相符，但没有本步归因实验，不把相关性写成根因。长场景CPU通过不消除短场景失败。全部峰值、稳态样本数、单轮WM_NULL p50/p95及未响应计数保存在performance.json，可由原始样本独立重算。

WM_NULL只测原生消息泵，不是控件点击到绘制；组件点击→状态变化＋两个rAF也不等于GPU实际呈现。本轮组件开关20样本p50/p95/max为31.70/45.60/46.80ms；前步同方法历史对照为32.60/33.70/36.90ms，只作调度诊断参考，不能宣称原生尾延迟门槛通过。该历史组件整场另有失败，原记录完整保留，不把一个时延场景通过推广成旧组件整场通过。实际顶部切换/菜单、设置暖开/冷开20样本和显示帧证据缺失。

## 修复交接与复现

退回界面实施阶段需处理：

1. 保留失败包和对应SHA，取得创建设置/原生整场`0xc0000374`的堆栈或等效根因证据；修产品根因后用新目录复测，要求完整断言和退出0同时成立。只有重建成功不足以闭环。
2. 保留新更新夹具两次通过，同时排查旧更新包重复崩溃。不能将它归因于同一问题，除非有证据。设置生命周期的修改必须重跑独立更新窗后台继续场景。
3. 补实际顶部更新入口、每个业务控件适用的快速重复/切换/打开关闭/键盘焦点/缩放/减少动效/异常恢复，及50轮后60秒回稳；保存旧失败并复测受影响场景。
4. 处理性能门槛超限与完整原生时延证据；不放宽原约定统计口径。后续完整验收仍需可信非生产签名包、安装边界及全窗口退出测试。

可复现命令（任务根目录；每次名称须新建）：

```powershell
# 关键失败：当前源码干净Debug，经既有启动器，隔离数据
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-Step2Diagnostic.ps1 -Name ui-step2-step4-debug-new -Rebuild -Configuration Debug
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-NativeInteractions.ps1 -Name ui-step2-step4-native-new -BinaryDirectory artifacts/ui-step2-step4-debug-new -UseLauncher
# 更新窗专项，受控后台，不下载或安装真实包
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-Step3Diagnostic.ps1 -Name ui-step3-step4-fixture-new -WindowFixture
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-step4-native-new -BinaryDirectory artifacts/ui-step3-step4-fixture-new -UseLauncher -SettingsEntry
```

原生脚本的失败必须检查`launch-result.json`；退出`-1073740940`即`0xc0000374`。用同一字节包和全新数据重复；不要覆盖原失败、禁用退出码检查或加入绕过信任开关。性能复现见[Run-Step4Performance.ps1](Run-Step4Performance.ps1)，默认包路径是本轮固定布局，重建后需显式核对新身份，不能把后来包冒充本轮测量。

## 未验证及保护

仍缺16GB实机、系统全DPI/多屏/高对比/屏幕阅读器、全部真实业务实例、原生输入到可见帧、50轮/60秒回稳、真实网络隐藏下载、跨进程重复入口、全主窗口退出/并发关闭、可信签名正向包及不同发布者/撤销组合、UAC/锁文件/迁移/回滚/安装取消边界。每项原因见CSV，不视为通过。恢复仅限应用仍存活的同一会话，不承诺崩溃后断点续传。

本轮未改变UI栈或授权，沿用HeroUI3.2.8及用户已确认授权Pro1.0.1。官方例子及使用/未覆盖边界继承[第1步引用](evidence/official-references.json)、[第3步引用](evidence/step3/official-references.json)、[实现说明](STEP3.md)；本轮没有新增组件、购买授权或将Pro当作原生生命周期/更新信任能力。

[源目录保护](evidence/step4/source-safety.json)核验原目录268源码SHA及473状态；[本轮构建指纹](evidence/step4/build-fingerprints.json)、[测试输入](evidence/step4/test-inputs.json)、[标准Release排除检查](evidence/step4/standard-release-check.json)和[证据一致性校验](evidence/step4/handoff-validation.json)可独立核对。仓库不收录账户、浏览器profile、私有Payload、运行缓存、未签名诊断包或安装器。未发布、上传、购买、签名或安装生产更新；没有发行deliverable。最终放行仍由工作流已安排的独立复核给出。
