# 第2步第7轮：按意图加载设置与终端

日期：2026-12-09（Asia/Singapore）。起点 `d6e77eda1f0436e80f3c6ea116434ac7d1cda596`，指定任务分支。按用户缩减范围，只处理上轮退回的启动预热资源问题，保留所有历史失败和缺口；未重开172控件、全DPI或长测矩阵。

交接结论：**界面变更可验证**。已去掉启动时无用户意图的设置/终端绘制，完成准确前包、未改动控制包、候选包各一次同方法30秒短测，以及一场受影响原生冒烟、13项定点单测。新单场在原内存预算公式内，但不等于原完整性能门槛通过，更不是四项目标完成或1.0.5可发布。最终结论仍由既定独立复核给出。

## 定点修改与归因边界

代码确认：`App.StartAsync` 原先在主窗首帧之后仍依次创建并等待设置和终端首帧；设置已放大至1120×760逻辑尺寸，尚未打开的视图也会进入WebView合成树。上轮GPU增加和约28秒后自然回收与该预热租约的时序相符，但没有GPU分配堆栈，不能将全部显存/Private归为一个已证实根因。

本轮仅改变启动策略：

- `App.xaml.cs` 不再安排设置与终端启动预热；主界面/浏览器首帧和菜单准备仍需完成。Splash样式未改，启动阶段数量自然对应实际工作。
- `MainWindow.HeroUI.cs` 移除两个启动预热入口；原有设置悬停、键盘可见焦点准备、点击入口不变。终端仍只在展开时加载，沿用已有占位状态。
- `MainWindow.Diagnostics.cs` 不再要求可选表面提前绘制，改为同时断言必需主界面就绪、无输入启动交接时设置owner不存在。诊断结果新增明确策略和absence字段，不是简单删除原断言。

没有缩短设置20秒缓存、停用GPU、主动GC/Trim、改采样窗口或扩大预算。没有修改设置内容、更新会话/安装逻辑、焦点保护或HeroUI依赖。新Debug诊断分支仅用于检验按意图打开和自然释放，未进入标准Release类型。

## 原窗口三包对照

[预先固定的运行器](Run-Step2Round7.ps1)按before/control/after顺序各1×30秒，无自动重试、无并发构建/浏览器操作/原生自动输入。准确前包仍是`bf493f3`构建，逐文件核对[前包指纹](evidence/step2/build-fingerprints.json)；控制包是上轮同一标准Release，DLL `3BE11AF202D013C7599AE91CE8A06DCCA18AA4F5AEB4782D9CC758CA53AFA03B`。

候选标准DLL：`4FAA9A2386E2B9A89AE81E0CDB73F573377D13BCBE29851364183827C0B9DC0E`。使用无诊断宏的干净Release构建；构建器检查四个诊断类型均不在标准DLL。源身份含本次修改的App与MainWindow.Diagnostics，见[标准身份](evidence/step2-round7/build/standard-identity.json)。布局为本地未签名测试构建，非安装器/发行产物。

机器47.3794GiB，**可比环境而非16GB实机**；固定WebView2 159.0.4402.43、GPU、单标签、无脚本、独立新数据及同一受控心跳。系统外部负载未控制，测后观察电源方案为Turbo，非全程功耗监测。

沿用`Measure-Baseline.ps1`及原数值方法：启动后≥10秒且≤最后样本减2秒；Private/WS取中位数，CPU按实际区间加权，WM_NULL取近邻秩p95。[原始记录、完整计算和各成员分解](evidence/step2-round7/performance.json)均保留，不用末点替代窗口。

| 指标 | 准确前包 | 未改动控制包 | 惰性候选包 |
|---|---:|---:|---:|
| 进程组Private中位MiB | 679.85 | 837.70 | 574.43 |
| WebView GPU进程Private中位MiB | 232.13 | 390.72 | 204.20 |
| renderer合计Private中位MiB / 数量 | 170.59 / 5 | 172.23 / 5 | 92.86 / 3 |
| 进程组WS中位MiB | 1038.98 | 1082.37 | 875.49 |
| 进程数中位 | 12 | 13 | 10 |
| 单核CPU% | 2.09285 | 2.22575 | 2.48042 |
| WM_NULL p95毫秒 | 0.3609 | 3.0584 | 0.3363 |
| 启动毫秒（各1样本） | 646 | 658 | 645 |
| 外部样本 / 纳入窗口样本 | 26 / 16 | 27 / 17 | 26 / 16 |

三场均正常自然退出0、受控启动场景通过，无消息泵不响应。候选包在启动交接处实际记录`optionalSettingsAbsentAtHandoff=true`。

候选相对准确前包Private −105.41MiB，约−15.51%；相对未改动控制包−263.27MiB。控制包本轮仍高于准确前包157.85MiB，保留了同方法风险；候选的两个renderer减少、GPU Private降低186.52MiB与去掉两个可选表面的改动一致，是局部改善证据，不是所有GPU内存来源或长期稳定态的认证。

预算公式仍`max(30MiB, 前包5%)`，本轮准确前包对应33.99MiB；上轮35.48MiB来自其不同的单场前包中位数，未更改预算。候选本次在该参考预算内；CPU相对前包+0.38757个百分点，也只作单场记录。WM_NULL不是输入到可见帧时延，启动各1样本不能宣称加速。未重跑3×30秒/300秒、稳定长时或完整门槛，因此`originalPerformanceGateAccepted=false`。

## 受影响路径验证

[单场原生报告](evidence/step2-round7/native/intent/report/result.txt)、[逐阶段数据](evidence/step2-round7/native/intent/report/supplemental.json)、[外部退出记录](evidence/step2-round7/native/intent/launch-result.json)完整保留，exit0且`HERO_SETTINGS_PASSED`，没有失败后择优重试。Debug DLL：`1401325078A425E34A9F66D912304F9DF5948D465C9BED91D95F99E2F0B18E41`。

真实WinUI/WebView2/生产React，通过CDP指针移动、Enter及DOM点击走现有bridge；不是物理OS键鼠或前台焦点认证。主窗为明确smokeOnly、独立测试数据，无账户/网络更新：

1. 未输入前设置owner不存在；移动到实际设置按钮后完成设置首帧，终端尚未创建，20秒租约仍在。
2. Enter打开同一个已预热设置owner，正常显示于切换器。
3. 点击实际“运行终端”，才创建docked终端并实际渲染`.terminal [role=log]`。
4. 点击关闭设置，隐藏后自然等待25秒；设置owner、设置Core、终端Core全部不存在，未加速计时器、未强制GC/Trim。

[定点TRX](evidence/step2-round7/tests/step2-round7.trx)：13/13通过，0失败/跳过；包括新增2条启动策略源码契约，以及既有设置主题、操作门、终端布局/日志测试。源码契约不是原生行为替身；原生步骤如上。历史全套测试不冒称本轮重跑。

Kettu浏览器本轮实际打开未改的5189设置隔离页，HTTP200、1120×760、侧栏240、横向宽1120、侧栏应用图片0、标题栏Logo1、分类图标9、0console error，见[浏览器记录](evidence/step2-round7/browser-check.json)。该页面是生产React+明确内存宿主，不是标准包GPU或完整业务/DPI证据；没有重新宣称五组组件测试跑过。

## 逐项继承与未验证

[26条交接清单](step2-round7-acceptance.csv)逐条映射上轮22项，另加4项本次策略、意图路径、单测和安全核对。继承项均注明未重跑。

上轮真实顶部/更新/双主窗退出直启完整通过继续只按原边界继承；启动器场菜单被外部QQ前台切换中断仍是**整场未通过、后续未验证**，本轮未操作QQ、未重跑该场、不称已派发更新命令失效、崩溃或其根因被本次修复。前轮缓存、Tooltip、CPU及原生异常的历史记录不删除，不用本次短测覆盖。按意图的首次冷打开/可见帧尾延迟、完整物理键盘/焦点、多DPI/减少动效、全部业务实例、16GB实机及长时稳态仍未验证。

信任/SHA-256/SPKI/撤销/白名单/安装保护未改。受控签名字节历史证据不是产品安装包；缺发布者非生产安装包与隔离恢复目标，UAC/占用/迁移/回滚/真实安装仍未验证。未购买、导证书、签名、安装生产更新、发布、上传、推送或覆盖原目录。

沿用WinUI/.NET8/WebView2/React、HeroUI3.2.8和用户已授权Pro1.0.1；阅读本地HeroUI设计原则，保持渐进披露/可预测状态，未新增组件/Pro模板或宿主重写。[既有官方来源与覆盖边界](evidence/step3-round2/official-references.json)继续适用。本轮在线官方页面抓取没有可读返回，不冒称重新核验线上版本；版本以锁文件和已有核验为准。

用户要求的1120×760默认比例、仅去掉侧栏应用Logo且保留分类/标题栏图标已保持。现代Splash与最终安全合并仍在独立复核后的收尾清单，本步不越步修改；实际受测版本仍1.0.4，未生成1.0.5安装器。

## 复现与安全

- 标准构建：`Build-Step3Diagnostic.ps1 -Name ui-step3-NEW-standard`，不加`-WindowFixture`。三包短测运行器路径和名称固定保留，复现必须改成新证据目录，不能覆盖历史样本。
- 本次单场：`Run-SupplementalNative.ps1 -Mode intent -Name ui-step4-supplement-NEW -Package artifacts/ui-step4-supplement-step2-r7-intent-debug`。不自动重试，不把CDP输入当成OS输入。
- 定点测试：`dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -c Release -p:Platform=x64 --filter "FullyQualifiedName~StartupSurfaceContractTests|FullyQualifiedName~SettingsThemeContractTests|FullyQualifiedName~UiOperationGateTests|FullyQualifiedName~TerminalDockAndLogTests"`。
- 证据重算：`node docs/ui-update-workflow/collect-step2-round7.cjs --verify`，校验19输入SHA、23原始复制SHA、候选标准/Debug源身份、三场性能、13项TRX及自然释放。

[安全记录](evidence/step2-round7/safety.json)：原目录268源文件SHA与473条Git状态未变，无任务客户端遗留。5189预览保留，未动无关用户客户端。构建布局均为隔离本地诊断/标准测试资料，没有安装器或文档以外用户发行产物，deliverables不填。
