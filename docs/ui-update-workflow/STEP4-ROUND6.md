# 第4步第6轮：必要复测

日期：2026-12-09（Asia/Singapore）。起点 `5f66484`，指定任务分支。继续用户明确缩减的范围，不重开完整矩阵、不筛选重跑成功、不做新性能长测。结论：**更新窗口需要修复**。顶部入口仍有实际失败，不申报“四项目标全部完成”或1.0.5正式包通过。

## 结果与证据

[逐项清单](step4-round6-acceptance.csv)、[计数](evidence/step4-round6/counts.json)、[运行命令](evidence/step4-round6/runs.json)、[原生逐场结果](evidence/step4-round6/native-summary.json)是复核入口。本轮仅三场原生：2通过、1未通过，全部保留。

- [五组基础组件](evidence/step4-round6/browser/basic.json)5/5通过、0脚本异常：顶部切换/设置入口，程序化与键盘焦点预热区别，设置切换/保存失败重试/确认取消，更新隐藏恢复/取消重试，安装确认取消/明确退出。真实生产React＋明确内存宿主，不是原生安装或全业务认证。
- [默认布局](evidence/step4-round6/browser/layout.json)通过：[1120×760截图](evidence/step4-round6/browser/settings.png)中侧栏240px、右主区880px、双栏约392.5px，无横向溢出；侧栏应用图片0、标题栏Logo1、分类图标9。符合用户“仅去侧栏顶部Logo，保留分类图标”。Kettu浏览器[实际打开](evidence/step4-round6/browser-observation.json)设置页200，不把CSS像素检查冒充全DPI认证。
- [新Debug身份](evidence/step4-round6/build/debug-identity.json)和[预热分项](evidence/step4-round6/native/prewarm/report/supplemental.json)：自然等待30秒后仅预热设置，配置20秒租约、等待25秒；到期前owner/Core存在，到期后均不存在，marker及exit0。150%DPI原生物理尺寸1680×1140，对应1120×760逻辑目标。未GC/Trim，未缩短产品租约。本次关闭“预热到期”定向失败，不代表百轮或所有缓存路径完成。
- [启动器设置入口](evidence/step4-round6/native/launcher-settings/report/settings-activation.json)三次从settings HWND转交同update HWND通过；50次复用、20次隐藏恢复、最小化恢复及设置关闭不停止受控下载由本场断言覆盖。[摘要](evidence/step4-round6/native/launcher-settings/report/settings-entry-summary.json)Checks1、Downloads1、Installs0；关闭设置后仍到72%，随后显式协调停止，active0、retired1，marker及exit0。它是settings-only测试主动StopAsync，不是完整主窗真正退出路径。
- 直启协调退出整场**未通过**：[断言](evidence/step4-round6/native/direct-exit/report/result.txt)显示设置三次入口通过，顶部第一次菜单点击前已为前台，点击后15秒未显示/聚焦更新窗。[顶部现场](evidence/step4-round6/native/direct-exit/report/top-activation.json)菜单HWND11471398，更新HWND23072070，点击前前台为菜单；点击后前台变25890060。[超时现场](evidence/step4-round6/native/direct-exit/report/native-timeout.json)前台PID44424为任务外客户端，更新窗隐藏、同owner、单worker仍下载72%、Installs0。来源菜单DOM已空；尚未证明命令是否在菜单释放前正确派发，不将全部原因直接归于外部输入。未走到显式退出确认及完整Closed终态，exit1，不算通过，也不称崩溃。

最终更新诊断布局客户端SHA为 `F6096FA6EBE9E4192266B811BED0A688F5DCF64397C6272F92589D95DF75C796`，[身份](evidence/step4-round6/build/update-identity.json)与当前源文件逐项核对一致。它在[第3步本轮](STEP3-ROUND6.md)的普通直启关闭、受控签名字节场通过，但启动器/显式退出失败历史保持原样，不能覆盖本次失败。

## 最小返修要求

请只处理顶部菜单→独立更新窗的命令交接：记录真实命令接收、菜单关闭/释放、来源判定、ShowProgress前后可见性和前台变化顺序，区分命令未派发、来源窗口已失效、显示被撤回及外部前台切换。不得放宽来源安全检查、后台抢外部焦点或改写本次失败；若证实是环境干扰，应提供对应顺序证据并在有效前台条件下仅补此路径。代码中的`ActivationSource`修正本身不能替代本次复测。

复现是[运行索引](evidence/step4-round6/runs.json)里的`direct-coordinated-exit`，等价于`Run-UpdateWindowNative.ps1 -Name <ui-step3-新名称> -BinaryDirectory artifacts/ui-step3-r6-final-fixture -SettingsEntry -MainEntry -CoordinatedExit`。无需重开172控件或性能矩阵。现有其他用户客户端均未关闭或操作。

## 性能记录，不作达标结论

[原始样本](evidence/step4-round6/native/prewarm/samples.json)和[按同算法重算的诊断阶段](evidence/step4-round6/diagnostic-phases.json)：客户端及后代进程组，约1秒采样、实际时间间隔，阶段两端各裁2秒，Private/WS中位数，CPU增量除实际间隔；无GC/Trim。

| 初始阶段 | 第5轮旧Debug | 本轮新Debug |
|---|---:|---:|
| Private / WS MiB | 701.66 / 889.14 | 341.70 / 613.97 |
| 单核CPU | 60.919% | 0.618% |
| 进程数中位数 | 9 | 8 |

本轮预热阶段Private519.61MiB、WS746.51MiB、单核CPU0.762%。到期后没有稳定窗口样本；循环耗时、真实输入到可见帧时延均未取得。上述不同初始/预热状态、非受控系统负载和单样本**不构成同状态性能配对**，不能据差值声称改善、回归或门槛通过。

环境仍47.38GiB可比机而非16GB，WebView2 159.0.4402.43、Turbo、原生150%DPI。按用户精简要求没有追加当前标准Release成对3×30秒或300秒；[旧性能](evidence/step4-round3/performance.json)仅属各自旧字节，保留其失败门槛。真实游戏空闲、各更新阶段标准包资源、全DPI/减少动效/多屏、完整172控件及1376组合未补齐。

## 保护和后续

本步未改产品源码、更新源或签名/完整性门禁，未下载/执行生产更新。原生场明确注入受控内存后端；继承第3步的惰性微软签名字节正向校验（Installs0），不冒充产品发布者包或实际安装。真实安装/UAC/占用/迁移/回滚/重启仍缺可信非生产产品包及可恢复目标。

沿用WinUI/.NET8/WebView2/React、HeroUI3.2.8和用户既有Pro1.0.1授权；本轮只读本地官方Toolbar/Dropdown示例，无新增Pro用法或官网版本核验。[组件与授权边界](evidence/step2-round6/heroui-boundary.json)不变。

[安全核验](evidence/step4-round6/safety.json)：原目录268源码哈希与473状态不变，无任务客户端遗留；未触碰用户另两客户端、证书、版本、安装器，未上传/推送/发布/合并。受测仍1.0.4测试布局，不是未来原目录1.0.5发行包。现代Splash和独立复核后安全合并按[前步交接](STEP2-ROUND6.md)仍为后续事项，本步未提前实施，也不宣称全部任务结束。无文档以外交付物，deliverables为空。

一致性复核：`node docs/ui-update-workflow/collect-step4-round6.cjs --verify`，核对[输入与复制SHA](evidence/step4-round6/inputs.json)、统计、失败分类和本地链接。验证器通过不表示原生三场全通过。最终结论仍由工作流独立复核给出。
