# 第4步第7轮：精简复测与短时资源风险

日期：2026-12-09（Asia/Singapore）。起点 `f4b2d0f`，指定任务分支。按用户缩减测试的要求，本轮只做最终同字节诊断包的直启/启动器各一场、标准Release前后各一次30秒短测及默认布局检查，不重开172控件、全DPI或安装矩阵。产品代码未改。

本步结论：**界面需要修复**。有效前置下顶部更新入口及直启协调退出通过；启动器场被外部QQ前台切换中断，原始运行未通过，不能算启动器完整通过。新的标准短测进程组Private中位数增加105.38MiB，超出原参考预算；后段有回收迹象但不构成稳定达标证据。只退回启动/预热短时资源问题的定点排查或改善，不要求重做全部UI。本轮不判定四项目标完成、性能达标或1.0.5可发布；最终结论仍须独立复核。

## 基础功能与入口

[本轮清单](step4-round7-acceptance.csv)逐项列出操作、预期、实际、状态及证据；[原始摘要](evidence/step4-round7/native-summary.json)保留两场，不自动重试或择优删除。[前步归因](STEP3-ROUND7.md)所补的有效菜单前置检查没有被放宽。

- 直启 `ui-step3-step4-r7-direct-exit`：marker、exit0、真实last-main.Closed及进程外退出观测均通过。三次真实设置入口、跨两主窗的三次顶部菜单入口恢复同一更新HWND；50次单实例调用、20轮隐藏恢复、最小化恢复、设置关闭、WM_CLOSE、进度恢复、视图错误重载、下载取消和失败重试均经过现有定向脚本。[逐项断言](evidence/step4-round7/native/direct-exit/report/result.txt)。
- 直启的三次顶部来源均为实际前台菜单，Show后为可见更新窗口且成为前台。[入口记录](evidence/step4-round7/native/direct-exit/report/top-activation.json)与[trace](evidence/step4-round7/native/direct-exit/report/activation-trace.jsonl)交叉一致。命令接收到原生Show完成为15.3974/14.2976/19.2357ms；这是插桩同步区间，不是实际输入到React可见帧、尾延迟或用户响应认证。
- 隐藏完成不会自动安装；取消安装不调用后端；明确确认仅进入一次注入安装调用并抛出受控拒绝，没有执行文件。退出取消保留两主窗和worker；确认后[真实Closed](evidence/step4-round7/native/direct-exit/report/terminal-state.json)为stopped、下载/退休4/4、worker0、更新owner释放且HWND销毁；[外部观测](evidence/step4-round7/native/direct-exit/exit-observation.json)证明客户端自然退出、HWND无所属PID。终态Installs1只表示注入调用，不是安装成功。
- 启动器 `ui-step3-step4-r7-launcher-exit`：设置入口三次及设置关闭后的独立下载通过；首次顶部入口的菜单内容断言失败，exit1、无PASS/真实Closed。[失败记录](evidence/step4-round7/native/launcher-exit/report/result.txt)。[trace](evidence/step4-round7/native/launcher-exit/report/activation-trace.jsonl)304为菜单CodeActivated，305失活且前台为PID5092，306开始关闭，310隐藏；PID5092经只读进程查询对应`QQ.exe`，未操作该应用。没有顶部输入或更新命令接收事件。本场可归为前台前提失效、**运行未通过/后续场景未验证**，不是更新命令已经执行后失败，也不是崩溃；不能倒填历史失败根因。启动器完整配对仍未通过，不将其排除后冒称两场通过。

上述原生使用真实WinUI/WebView2、生产React及bridge，但主窗是smokeOnly，更新后端为明确注入内存替身。其下载进度是真实受控会话进度，不是生产网络/真实安装源验收。最终诊断DLL SHA-256：`81AEF6E98C4A289C003464E4C5652D6108CED8725771D2A3D45DA11EB371F341`；本轮没有重建或换包，源身份逐项匹配[交接身份](evidence/step4-round7/build/fixture-identity.json)。

Kettu浏览器实际打开现有5189隔离页，检查1120×760逻辑默认尺寸：侧栏240、右侧880，无横向溢出；只移除侧栏顶部应用Logo，保留标题栏Logo1个及分类图标9个；0控制台error。[本轮浏览器记录](evidence/step4-round7/browser-check.json)。未改React，因此[上轮五组基础组件](evidence/step4-round6/browser/basic.json)、[双列卡片布局](evidence/step4-round6/browser/layout.json)及自然20秒预热释放的证据仅按原边界继承，不虚称本轮重跑。这些不是完整原生DPI/业务控件验证。

## 同方法短时性能对照

47.3794GiB可比机器，**不是16GB实机**；Windows11 Insider26220、同一固定WebView159.0.4402.43、GPU/单tab/无脚本/独立新数据、相同诊断heartbeat。原有bf493f3标准包与本轮标准包依次各1×30秒，未并发构建/浏览器操作/原生自动输入，未主动GC或Trim。系统外部负载未控制；测后电源方案为Turbo，不冒称连续功耗监控。

采用同一`Measure-Baseline.ps1`与第3轮同一数值方法：启动后>=10秒、<=末样本减2秒；Private/WS中位数，CPU增量除实际单调区间，WM_NULL近邻秩p95。双方均25个原始样本、保留16个；当前标准DLL `3BE11AF202D013C7599AE91CE8A06DCCA18AA4F5AEB4782D9CC758CA53AFA03B`，源身份与[标准身份](evidence/step4-round7/build/standard-identity.json)一致。[计算结果](evidence/step4-round7/performance.json)与原始成员样本完整保留。

| 指标 | 变更前 | 当前标准 | 解释 |
|---|---:|---:|---|
| 进程组Private中位MiB | 709.60 | 814.97 | +105.38，约+14.85%；超出max(30MiB,5%)约35.48MiB参考预算 |
| 进程组WS中位MiB | 1048.27 | 1070.65 | +22.38；共享页可能重复计数 |
| 单核CPU% | 1.9543 | 2.3866 | +0.4322个百分点；单场不是原跨轮门槛通过 |
| 进程数中位 | 12 | 12 | 按成员采样，不只计主进程 |
| WM_NULL p50/p95 ms | 0.1593 / 0.2523 | 0.1377 / 5.5337 | 均无不响应，不是控件/可见帧响应 |
| 启动ms | 816 | 597 | 每边仅一个样本，不声明改善 |

原始成员样本显示增加主要在WebView GPU进程（前段约254→353MiB），不能直接推定托管泄漏。当前后段约28秒时进程数降到10、Private约624MiB，而前段仍约815MiB；这一自然回收迹象也**不能**用末点替换预定中位窗口来宣称通过。需实施阶段定点排查启动/预热GPU和视图重叠，减少短时额外分配，或提交同条件证据说明峰值/稳定态及预算；如要改变预算须用户明确认可。只有本轮单场，不宣称已经证实持续回归的根因；也不把这次超预算从报告中删掉。

未重跑3×30秒/300秒、稳定释放后窗口、循环资源、真实输入可见帧或游戏空闲。本轮是短时参考，`originalPerformanceGateAccepted=false`；旧长测及历史CPU/崩溃失败保持原样，不被新单场覆盖。

## 复现、保护与未验证

[运行器](Run-Step4Round7.ps1)用新隔离名称，固定两原生场及一短对照对，记录每场参数、时间和退出码；无自动重试。已用过的目录不能覆盖。[收集器](collect-step4-round7.cjs)仅复制白名单证据，不含用户资料、私有包或二进制；校验32份原始复制SHA、16个输入SHA、构建源身份、两场真实状态、前台事件顺序、性能重算、布局与安全记录。复核：`node docs/ui-update-workflow/collect-step4-round7.cjs --verify`。

复现原生：用新名称执行`Run-UpdateWindowNative.ps1 -Name ui-step3-NEW-NAME -BinaryDirectory artifacts/ui-step3-r7-final-fixture -SettingsEntry -MainEntry -CoordinatedExit`；启动器增加`-UseLauncher`。须在用户允许的稳定桌面前台条件下运行，不抢外部应用焦点。短测用`Measure-Baseline.ps1`，固定前包`artifacts/ui-step2-before-package`、后包`artifacts/ui-step3-r7-standard`，新输出目录、`-Rounds 1 -Seconds 30 -IncludeMembers`。失败均保留原始记录，不能把环境中断重命名为通过。

WinUI/.NET8/WebView2/React、HeroUI3.2.8、用户已授权Pro1.0.1未变；沿用[官方参考及覆盖边界](evidence/step3-round2/official-references.json)，本轮只读本地Dropdown/Toolbar官方文档，无新增Pro使用或官网版本核验。签名/SHA-256/SPKI/撤销/白名单和安装门禁未改；前步[46项专项](evidence/step3-round7/tests/summary.json)及惰性签名字节证据仍仅限各自边界，本轮未重跑全套。

完整172控件/业务实例、全键盘/减少动效、多DPI/多屏、百轮生命周期仍未验齐；缺产品发布者可信非生产安装包与可恢复目标，真实UAC/占用/迁移/回滚/重启未验证。用户虽要求缩减并希望尽快完成，缺口不会因此变成通过。现代Splash和独立复核后的安全合并仍为后续事项。本步不越步实施或发布。

[安全记录](evidence/step4-round7/safety.json)：原目录268源码SHA和473状态不变，任务客户端无残留；未动QQ或其他用户客户端，5189预览保留。未购买、导证书、执行候选包、安装生产更新、上传、推送、发布、合并或覆盖原目录。测试版本仍1.0.4，不是用户计划的1.0.5发行包。没有文档以外用户发行产物，deliverables不填。
