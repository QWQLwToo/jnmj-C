# 第4步第8轮：定点返修后的精简验收

日期：2026-12-09（Asia/Singapore），起点`47759d8`、指定任务分支。承接[按意图加载返修](STEP2-ROUND7.md)和[当前更新窗交接](STEP3-ROUND8.md)。用户已要求大幅缩减测试，且明确本阶段不急于发布1.0.5。本轮只补一次启动器整场、标准包前后各一次30秒短测及默认布局检查；无自动重试、未改产品代码、不重开全矩阵。

本步结论：**验收证据齐全（限用户缩减的本阶段基础范围，提交独立复核）**。新的启动器整场通过，结合前步同字节直启证据，两路径均有完整真实Closed/外部退出记录；本轮单场Private与CPU在原参考预算内，未再出现第7轮短时超预算信号。不是原四项目标/完整性能门槛全部通过，更不是1.0.5发行批准。最终结论仍由既定独立复核给出，未验证项不改成通过。

## 本轮实际运行与逐项状态

[24条精简清单](step4-round8-acceptance.csv)逐项记录操作、预期、实际、状态及证据；[运行器](Run-Step4Round8.ps1)及[参数/时段/退出码](evidence/step4-round8/runs.json)固定三场，全部exit0。未失败后择优重跑。

新原生运行`ui-step3-step4-r8-launcher-exit`使用`artifacts/ui-step3-r8-fixture`，通过真实WinUI HWND/WebView2、生产React与bridge。主窗是smokeOnly，更新下载/安装为明确内存后端；不连接或安装生产更新。[原始断言](evidence/step4-round8/native/launcher/report/result.txt)与[608行trace](evidence/step4-round8/native/launcher/report/activation-trace.jsonl)保留：

- 50次单实例调用、最小化恢复、下载期间隐藏/恢复及20轮隐藏/恢复：同一个更新owner/HWND和单worker，恢复显示真实受控会话进度。
- 设置按钮三次和两主窗顶部入口三次均恢复同一窗口。六次菜单前置均可交互、可见、前台；命令来源有效，Show后窗口可见并在前台，随后菜单Detach。不放宽来源安全、不抢外部应用焦点。
- 关闭设置不取消后台下载；WM_CLOSE只隐藏；取消主窗关闭保留任务。视图注入故障/重载不销毁会话；明确取消和下载失败后重试通过。
- 隐藏完成只到ready、不自动安装；安装取消0次调用；明确确认仅一次注入调用后受控拒绝、可重试。没有执行候选文件，不能称真实安装通过。
- 普通关闭待决与双主窗协调退出：取消保留两个owner和worker；确认进入生产协调停止路径。[真实last-main.Closed](evidence/step4-round8/native/launcher/report/terminal-state.json)证明主窗0、stopped、busy=false、workCompleted、活动下载0、下载/退休4/4、更新owner释放、Closed及HWND销毁。[进程外观测](evidence/step4-round8/native/launcher/exit-observation.json)证明客户端自然退出、HWND不存在且ownerPID0；不是仅凭PASS或exit0。Installs1只代表注入调用被拒绝，不是安装成功。

本轮新跑1场，不冒称新跑2场。前步[直启原始记录](evidence/step4-round8/native/direct/report/result.txt)作为明确继承，已核对其与本轮客户端DLL相同：`D354B68E9D49E4AF356166B9D3E8545533F7A590C0EB91A27A8127EA68A9914D`。[跨步骤摘要](evidence/step4-round8/native-summary.json)区分继承直启与新启动器：两者各有marker、exit0及完整终态。是相同构建的跨步骤、不同时间配对，不是同一时段的统计重复试验。历史启动器QQ前台切换、旧缺报告、0xc0000374/MRM等失败保持原样，不将本次成功倒填为其根因已解决。

该更新诊断分支绕过常规StartAsync，不能据其证明正常启动预热策略。正常启动策略由本轮标准启动采样实际记录`optionalSettingsAbsentAtHandoff=true`；悬停准备、Enter打开、终端首次展开绘制和关闭后自然25秒等待、20秒租约释放，仅继承前步同源的[逐阶段意图路径](evidence/step2-round7/native/intent/report/supplemental.json)与[原生报告](evidence/step2-round7/native/intent/report/result.txt)。13项定点单测和早前46项更新专项只按各自边界继承，不冒称本轮重跑全套。

Kettu浏览器本轮实际打开5189设置隔离页、HTTP200，在1120×760逻辑尺寸检查：侧栏240、右侧880、文档/主体宽1120；侧栏应用Logo0、标题栏Logo1、分类图标9，0console error。[浏览器记录](evidence/step4-round8/browser-check.json)。未改React，既有五组基础组件证据仍按原边界继承；本轮没有重跑所有设置业务实例或全物理键盘/DPI场景。

## 原窗口、同方法短对照

准确前包仍为bf493f3构建，运行前逐文件核对原封存指纹。当前标准包是前步干净Release`artifacts/ui-step3-step2-r7-standard`，客户端SHA-256`4FAA9A2386E2B9A89AE81E0CDB73F573377D13BCBE29851364183827C0B9DC0E`；[标准源身份](evidence/step4-round8/build/standard-identity.json)与现源匹配。未重建换包或改变GPU、缓存租约、采样窗口、预算，也未主动GC/Trim。

同一47.3794GiB机器，**可比环境而非16GB实机**；Windows11 Insider26220、固定WebView159.0.4402.43、GPU、单标签、无脚本、独立新数据及受控heartbeat。无并发构建/浏览器操作/原生输入；系统外部负载未控制。测后观察Turbo电源方案，不冒称全程功耗监测。

沿用`Measure-Baseline.ps1`及第3/7轮同一算法：请求每边1×30秒，取启动后>=10秒且<=最后样本减2秒的固定窗口；Private/WS中位、CPU按实际单调区间加权，WM_NULL近邻秩p95。[完整重算及成员原始采样](evidence/step4-round8/performance.json)：

| 指标 | 准确前包 | 当前标准 |
|---|---:|---:|
| 进程组Private中位MiB | 735.10 | 542.24 |
| 进程组WS中位MiB | 1066.79 | 871.06 |
| WebView GPU Private中位MiB | 280.37 | 166.79 |
| renderer合计Private中位MiB / 数量 | 166.77 / 5 | 94.63 / 3 |
| 进程数中位 | 12 | 11 |
| 单核CPU% | 2.8197 | 2.1143 |
| WM_NULL p50 / p95 ms | 0.1308 / 0.9140 | 0.1348 / 0.2425 |
| 启动ms（各1样本） | 740 | 742 |
| 原始/纳入样本数 | 27 / 17 | 26 / 16 |

Private差−192.86MiB（−26.24%）、WS差−195.74MiB、单核CPU差−0.7053个百分点，消息泵均无不响应。本轮原预算公式`max(30MiB,前包5%)`得到36.75MiB，单场内存及CPU参考都在预算内；仅为本轮数据，不声明全负载/长期改善百分比或启动加速。两个renderer减少、GPU降低与取消无意图可选表面预热一致，是局部改善证据，不是GPU分配堆栈或所有内存来源的证明。

前步三包短测及本轮前后短测分别对应各自时间和字节；没有与第7轮旧单场混算。该轮超预算不删除。WM_NULL不代表控件输入到可见帧；本轮也不认证3×30秒/300秒、游戏空闲、稳定释放后/循环资源或更新各阶段开销。`originalPerformanceGateAccepted=false`继续保留。

## 证据、未验证与阶段边界

[收集器](collect-step4-round8.cjs)只复制白名单文件、拒绝覆盖sealed输入，核验18个输入SHA、36份原始复制SHA、两构建源身份、相同客户端字节、三条入口交接/六前置、真实Closed及外部退出、两组性能重算、浏览器与安全记录。复核：`node docs/ui-update-workflow/collect-step4-round8.cjs --verify`。本轮不含用户资料、私有包、载荷或发行二进制。

完整172控件/业务实例、全物理键盘/焦点/系统减少动效、多DPI/多屏、百轮生命周期、16GB及原完整性能门槛仍未验证。缺产品发布者可信非生产安装包与可恢复目标，UAC/占用/迁移/回滚/重启及真实安装仍未验证；沿用历史惰性签名字节的准确边界，不把它称产品安装包。新精简基础范围已具备审查证据，不等于上述缺口获得豁免或原四目标全完成。

WinUI/.NET8/WebView2/React、HeroUI3.2.8和用户已有授权Pro1.0.1未变；未新增组件/Pro使用，仅阅读本地官方Toolbar文档，沿用[官方参考与已用/未用边界](evidence/step3-round2/official-references.json)，不冒称新线上版本核验。SHA-256、WinTrust/同SPKI、撤销及源白名单/安装保护未改。

[安全记录](evidence/step4-round8/safety.json)：原目录268源码SHA和473条状态不变，任务客户端无残留；未操作QQ等用户应用，5189预览保留。未购买、导证书、执行候选包、安装生产更新、覆盖原目录、上传、推送、发布、合并或改版本。受测布局仍1.0.4，不是1.0.5发行包。用户现阶段只要求完成更新、不急发布；现代Splash和安全合并仍在既定独立复核后清单，本步不越步实施。无文档以外用户发行产物，deliverables不填。
