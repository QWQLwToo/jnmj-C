# 第3步第3轮：最后主窗关闭的可靠终态取证

日期：2026-12-08（Asia/Singapore）。起点 `e4a6e8688a84cd0ccfc7ed8278383d2bafadc87b`，在原任务工作树、原任务分支继续。承接 [第4步第2轮退回](STEP4-ROUND2.md)，保留 [第3步第2轮](STEP3-ROUND2.md) 及全部原失败。

结论：本次复现并修复的是**诊断报告依赖退出后 CDP 续体的竞态**，没有发现本场景产品退出顺序错误，未修改产品生命周期、安装或信任代码。同一新诊断包的普通关闭直启/启动器各3场、显式退出各1场、签名字节夹具1场，**9/9完整报告＋退出0**。八场主窗关闭还必须同时满足真实 `Closed` 终态和进程外退出观测。只交接“独立窗口可验证”，不是全部控件验收、四目标完成、发布或安装批准；最终仍交既定独立复核。

## 因果证据与修复边界

旧 v4 包本轮先做两次原参数直启，两场完整通过；这没有覆盖或否定上一轮两次“exit0却缺报告”的失败，说明问题并非每次发生。

新诊断包的 [旧续体报告模式对照](evidence/step3-round3/native/ui-step3-r3-legacy-direct/exit-observation.json) 重现：进程退出0、没有 `result.txt`、没有 `close-command-resumed.txt`，因此运行器仍明确拒绝通过；但 [真实Closed快照](evidence/step3-round3/native/ui-step3-r3-legacy-direct/report/terminal-state.json) 已记录：

- `liveMainWindows=0`、`phase=stopped`、`busy=false`。
- 会话 `_work.IsCompletedSuccessfully=true`，活跃下载0，4次下载全部执行退役finally。
- 更新窗口真实 `Closed` 已触发，管理器所有者为null，`IsWindow(updateHwnd)=false`。
- 进程外在 `WaitForExit` 后确认客户端已退出、更新HWND不存在且owner PID=0；CDP续体没有恢复。

这证明**此次同路径缺报告来自诊断续体丢失，而非本次观测的更新worker未停止或HWND未销毁**。上一轮两次没有此事件快照，不能倒填为产品终态通过，也不能推断产品崩溃。历史0xc0000374和已记录MRM越界/依赖修复保持原结论，本轮未出现该退出码。

仓库事件顺序是：普通关闭门重新判断最后主窗→确认→等待 `ClientUpdateWindows.ShutdownAsync`（会话停止并等待工作、关闭更新窗）→主窗清理/退役→Close→构造时注册的 `LiveWindows.Remove`→生产Closed清理→本轮诊断观察。显式应用退出先停止更新，再关闭主窗，最后退出应用。本轮没有通过增加隐藏保活窗、延迟退出、修改dispatcher模式、强制停止线程等改变产品来保住报告。

仅修改 `UpdateWindowSmoke.cs` 的诊断逻辑，整个文件受 `DEBUG || UPDATE_WINDOW_SMOKE` 保护：在最后真实Closed同步核验上述终态后才写marker；进程外运行器再核验退出0和原生句柄释放。CDP之后的代码仅作“续体是否恢复”记录，不能决定成功。两种退出复用同一终态断言，不提前写PASS。保留显式 `-LegacyReport` 负对照入口，仅诊断包可用，仍会因缺报告被拒绝。

## 实际逐场结果

[全部12次原生尝试](evidence/step3-round3/native-summary.json)：**11通过、1旧续体模式取证失败**，不是“全部尝试通过”。[九场串行矩阵](evidence/step3-round3/native-matrix.json) 包含开始/结束、参数、脚本退出码；新包每场DLL字节一致，见 [构建指纹](evidence/step3-round3/build-fingerprints.json)。原生输入无并行构建/浏览器操作。

| 分组 | 实际结果 | 边界 |
|---|---|---|
| 旧v4包原参数直启2场 | 两场marker＋exit0 | 未加Closed取证，不能代替历史失败 |
| 新包旧续体模式对照1场 | 终态正确、exit0，但无最终报告，运行器拒绝 | 原失败机制的诊断对照，保留失败 |
| 新包普通关闭：直启3场＋启动器3场 | 六场完整Closed终态＋进程外观测＋marker＋exit0 | 相同包、参数、runtime、新隔离根、150%DPI |
| 新包显式退出：直启1场＋启动器1场 | 两主窗、普通关闭确认待决；取消仍存活，确认后完整终态＋exit0 | 真实游戏/账号事务未启动 |
| 新包签名字节夹具直启1场 | 下载/校验/隐藏恢复/取消/重试，marker＋exit0 | 惰性微软样本，不执行、不安装 |

八场主窗关闭中有六场CDP续体没有恢复、两场恢复；**不论哪种情况，最终报告均来自实际Closed的有效终态**。最后主窗关闭时每场会话工作已完成，下载退役4/4、活跃0、更新HWND销毁；进程外再核验客户端退出。所列内存后端安装调用1是既有“注入启动失败、从不执行任何文件”的替身，不是实际安装成功。签名夹具则安装调用严格为0。

每场内存后台整场还实际覆盖：管理器50次复用、最小化恢复及前台、设置按钮3次、双主窗顶部菜单3次同HWND/worker、设置销毁不取消；首主窗清理受控挂起，次主窗等待后重新判断最后窗口，取消保留下载；17→68%隐藏恢复、WM_CLOSE隐藏后83%、20轮隐藏恢复、视图故障重载86%；取消、下载故障与重试、隐藏完成ready、安装确认取消以及注入安装启动失败。详见逐场checkpoints，不据整场marker提升全部业务实例。

输入层级：CDP鼠标分发命中真实React和生产桥接；WM_CLOSE是真实原生关闭消息但不是物理Alt+F4；管理器复用/隐藏循环直接调用真实所有者。smokeOnly挂接生产关闭/清理事件，但故意不初始化游戏/CoreApp；清理挂起由测试gate控制。没有把替身当成真实账号、生产网络或安装认证。

操作语义保持：更新窗“隐藏”/X/WM_CLOSE只隐藏，不取消已开始的工作；顶部/设置重开聚焦已有实例并投影当前进度。关闭设置不停止更新；关闭非最后主窗只清理自己的页面；最后主窗有活跃更新时先确认，取消继续、确认才停止。取消下载等待清理后可重试，不等于退出。真正退出先停止并等待工作，再关闭全部窗口。安装是另一次显式确认，ready不自动安装；恢复保证只限同一存活应用会话，不承诺进程退出/崩溃后断点续传。

## 测试、标准包与证据校验

[全部4轮TRX](evidence/step3-round3/unit-tests.json) 保留：首轮全套 **731通过/1失败/0跳过**，失败为 `LoginProtocolTests.AllChannelProtocolsPreserveAttemptOwnershipAndAccountBinding` 向Node标准输入写入时的 `IOException: 管道正在被关闭`。该测试没有输出子进程错误，未获得根因；不归因为行尾、产品回归或资源耗尽，也未修改无关测试来掩盖它。相同测试字节 `--no-build` 定向 **1/1**，再两次全套各 **732/732、0失败/跳过**。这证明复测通过，不证明首轮失败无效或根因消除。两个Windows签名数据集成测试均显式启用，未跳过。

诊断包与标准包均本轮干净Release Rebuild。标准包 [排除检查](evidence/step3-round3/standard-release-check.json) 核验诊断类型名/观察器及fixture HTML未进入标准布局；生产源码相对359c283无差异，唯一C#变化为全文件受宏保护的诊断。名字扫描不是穷尽IL认证；新解包目录不是签名安装器、发行包或用户deliverable。标准构建不提供发布适用性批准。

本轮未改网页、未重跑React回归或另开预览。前步顶部设置12组＋更新9组回归、Kettu浏览器焦点观察及Debug原生七十余断言仍为**继承证据，不冒称本轮新跑**。原失败、More真实Tooltip、Ctrl+Tab、拖动缩放、九分类/终端/过期回调和宿主释放的限定范围均保留在第4步第2轮交接中。

[校验器](verify-step3-round3.cjs) 逐场重算marker/退出码/文件SHA、Closed与进程外配对、同包字节、串行时序，并以12种坏终态变体检查拒绝逻辑；这是证据校验器的负测试，不是额外12个原生场景。[收集器](collect-step3-round3.cjs) 只收允许列表，完整原生日志留本地，提交日志哈希/计数/关闭事件摘要，不复制用户Payload、浏览器profile、账号、证书私钥、环境变量、二进制或dump。[校验结果](evidence/step3-round3/handoff-validation.json) 与 [源目录保护](evidence/step3-round3/source-safety.json) 供复核。

## 签名和安装保护不变

[本轮真实签名字节记录](evidence/step3-round3/native/ui-step3-r3-final-signed/report/signed-fixture.json)：已有微软签名 `dotnet.exe` 167208字节，仅复制为惰性数据，内存HTTP限速流→实际生产下载/SHA256/WinVerifyTrust/同SPKI→原生ready。隐藏8192→16384字节，恢复至少9%，仍一次传输；取消partial清空，再试隐藏至167208字节完成，Downloads=2、Installs=0；打开安装确认再取消仍0调用。没有执行样本、生成/导入证书或修改撤销策略。

不同可信公钥拒绝、篡改哈希/签名拒绝在两次全套单元复测中再次实际执行。当前未签名开发布局仍不得绕过发布者信任。GitHub白名单、试用版限制、完整性、Windows信任/同SPKI、安装前重验及权限保护均未改。

仍缺锦囊妙计产品发布者可信非生产安装包及可恢复目标，**真实安装、UAC、占用、覆盖迁移、便携ZIP正路径、回滚、重启、证书轮换/过期/撤销/离线全组合未验证**。本轮禁止且没有生产安装，不将微软样本冒称产品发布者证据。

## 清单、性能与未验证项

[172控件当前交接](step3-round3-acceptance.csv)：**86部分有证据、86未验证、0整项通过**。只将W13的“直启终态取证阻塞”改为限定范围部分验证，保留 `historical_status` 原失败；其他行沿用上一轮状态，不借本次整场扩大验证。[14条逐场记录](step3-round3-scenes.csv) 包含本轮12次原生尝试和上一轮两次失败原链接。[原100场景](step4-round2-scenes.csv) 和 [1376公共场景缺口](step4-round2-profile-gaps.csv) 原样保留，不在本实施步骤补写全通过。

本轮**没有新做性能测量**。产品源码未变，沿用第4步第2轮准确bf493f3前包vs359c283标准后包的固定八场、原始数据和身份；[继承清单](evidence/step3-round3/inherited-evidence.json) 逐文件SHA固定，本轮校验器再次重算八场内存/CPU，不把重算当新采样。47.38GiB可比机，**不是16GB**；固定runtime159.0.4402.43/GPU/单标签/无脚本/新根/Turbo/250ms心跳，非真实游戏空闲。

继承3×30秒跨轮Private **738.0195→707.9844MiB**（-30.0352/-4.0697%）、WS1070.9414→1055.0273MiB、单核CPU **2.402167→2.278905%**（-0.123262个百分点）；启动635→749ms仅各3样本。300秒Private730.4883→649.9805MiB、WS1101.0195→896.4258MiB、CPU1.869080→1.667622%，每包仅一场且合成负载。历史CPU+0.51056个百分点失败、返修接近门槛结果及全部波动继续保留，不能据新取证修复宣称性能改善、CPU根因消除或统计显著改善。

组件20样本32.2/36.8/39.4ms仍仅click-state＋两次rAF，不是GPU/原生帧；WM_NULL不是控件时延。以下全部保持未验证：原生同法前后20样本真实可见反馈；100/125/200%DPI/多屏（当前150%）；全业务实例键盘/系统减少动效；50原生生命周期＋60秒回稳；更新显示/隐藏/下载各阶段资源；真实空闲；16GB；上述实际安装。新做的三对整场不是50生命周期或性能门槛替代物。

WinUI/.NET8/WebView2/React、HeroUI3.2.8及用户已授权Pro1.0.1沿用，无新Pro组件/授权购买、升级或平台迁移。版本匹配的既有官方参考仍见 [引用清单](evidence/step3-round2/official-references.json)，本轮按根AGENTS重读本地ProgressBar indeterminate示例，但未改组件。Microsoft官方在线查询/打开未返回正文，不冒称本轮网页最新核验；本次因果结论以代码事件顺序和原生对照实测为依据。Pro不覆盖原生生命周期、信任和安装事务。WindowsAppSDK1.7.260224002支持线风险仍待独立复核，未获发布适用性批准。

## 复现与后续交接

任务根执行，输出名必须全新，原生串行。不要与构建/浏览器焦点任务同时运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-Step3Diagnostic.ps1 -Name ui-step3-r3-new -WindowFixture
$env:JND_TEST_TRUSTED_BINARY='C:/Program Files/dotnet/dotnet.exe'
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-Step3Round3Native.ps1 -BinaryDirectory artifacts/ui-step3-r3-new -Prefix ui-step3-r3-new-check
# 负对照预期会被运行器拒绝：终态正确仍不得替代旧续体缺失的最终报告
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-r3-new-control -BinaryDirectory artifacts/ui-step3-r3-new -SettingsEntry -MainEntry -LegacyReport
node docs/ui-update-workflow/collect-step3-round3.cjs
node docs/ui-update-workflow/verify-step3-round3.cjs
```

收集/校验器固定本轮封存目录，新复现目录不得覆盖本轮原始证据。`-LegacyReport` 缺报告是竞态，不承诺每次重现；本轮对照实际发生。标准Release不带该开关的处理类型。

结束核验原目录268源码哈希与473状态不变，无本轮诊断客户端遗留；未启动预览、未动无关端口。提交于原任务分支后交Kettu检查；未购买、上传、推送、发布、开PR、执行候选文件或安装生产更新，无用户发行产物，deliverables不填。下一复测步骤仍须独立核验限定场景及所有剩余证据缺口，最终结论不由本步骤给出。
