# 第3步第4轮：共享窗口返修后的更新验收

日期：2026-12-08（Asia/Singapore），起点 `bd45122fa94707f722033faff82115138b7e5e42`，原任务分支。承接[第2步第4轮](STEP2-ROUND4.md)的共享系统菜单与设置有界缓存变更；本轮没有新的具体退回文字，故只补验它们对独立更新窗口的影响，并处理本轮发现的问题。历史[关闭终态取证](STEP3-ROUND3.md)、[第4步补测失败](STEP4-SUPPLEMENT.md)原样保留。

## 结果与边界

用户要求“尽快结束收尾”后，停止扩大前台补测。最终无临时日志候选直启完成自然缓存到期/新设置恢复、活动更新6条菜单路径及真实Closed+外部exit0；同字节启动器未通过：native/2时菜单关闭、原XAML按钮已恢复且更新窗仍可见，但前台即时记录为PID6692、进程Kettu，故原生前台断言失败、exit1，没有完整终态。**这场不算通过，当前直启/启动器完整配对未齐，共享三窗18路径及九场矩阵未执行。**不把外部抢前台推断成产品崩溃，也不拿直启或中间候选成功覆盖它。

最终结果、同字节身份和逐场数据见[校验结果](evidence/step3-round4/handoff-validation.json)、[运行索引](evidence/step3-round4/native-summary.json)和[逐场清单](step3-round4-scenes.csv)。校验器仅核验证据一致性，不证明验收通过。本步骤交接可复现代码、证据及明确缺口，不代表当前所有更新场景通过、172控件全部验收、四目标完成、安装验证或发布批准；最终结论仍由既定独立复核给出。

本轮共13次原生尝试，3次完整通过、10次未通过（包含所有早期候选及最终启动器受扰场），不挑选最好结果。最终诊断DLL为 `FC14C652E7700934960E554DCB86A2E0483B9C8F5DEB97B8C8EDBF2E3E7D0ED1`，直启/启动器同字节。干净标准Release构建成功，732/732单元通过、0失败/跳过，两个签名数据集成明确开启；新标准包未做启动/性能/安装验证。

## 本轮变更

生产代码仅修改共享 `WindowDockController.cs` 的菜单焦点恢复：保存原生 XAML `Control` 的弱引用，取消菜单后在已有50ms有界计时器中同时恢复HWND与原控件；不把 WebView 的DOM目标替换成原生控件。移除激活回调提前清掉恢复目标、以及手动重复发送 `WM_SETFOCUS` 的路径；每次恢复成功即停，最多10次，关闭时清掉弱引用、计时器和订阅。目标已销毁、原控件已卸载/换根或前台已换窗则停止，不能通过不断强制 `SetForegroundWindow` 抢回其他窗口。

这是对恢复路径的修正与安全收敛，不把所有早期失败归为同一个根因。诊断曾记录“菜单关闭后原按钮已恢复，但目标仍可见、页面未收到按键而前台变化”；最早失败没有即时前台PID，不能追溯认定它们全部由外部窗口导致，也不归咎用户。中间候选的焦点事件日志仅用于定位，最终候选已去除，最终验证不靠日志改变时序。

其他C#改动均为整文件受 `DEBUG || UPDATE_WINDOW_SMOKE` 保护的诊断：

- 复用同一个活动更新窗测试OS菜单，不额外创建更新会话。
- 从真实主窗打开其拥有的设置，再经Updates页打开更新窗口。3轮设置caption关闭/重开保持同一缓存owner；核实生产20秒计时器，不加速，自然等待至少25秒。到期后设置owner/Core/HWND释放，而隐藏的更新窗与唯一下载worker仍在；再建新设置，经实际入口恢复同一更新窗、当前76%进度，设置owner销毁不停止更新。
- 菜单每种原生/WebView焦点3次：OS SendInput Alt+Space，一次Escape down/up间隔50ms，再观察2秒。记录菜单flags、原焦点、前台PID、窗口可见性及页面实际收到的按键，不再仅凭XAML逻辑焦点就认定可操作。
- 对诊断的初始前台和CDP来源窗口作显式前台准备；它不是产品聚焦实现。实际设置/顶部入口执行后仍只允许生产Show/Activate满足目标前台断言，没有在入口后强行聚焦目标。顶部弹出层进入过渡自然等待250ms后才取指针坐标；没有关闭动画、删除断言或把超时当通过。
- 失败先写FAILED和exit1，再协调关闭隔离客户端，避免失败报告后还卡在普通主窗确认。成功仍只能来自实际最后主窗Closed终态，不能在销毁dispatcher前提前写PASS；运行器还要在进程外核验自然退出和HWND不存在。

构建脚本现在分别干净Rebuild Shell和Launcher，不再借用旧启动器，并记录最终源码/二进制指纹。标准Release不带上述诊断类型或fixture网页；[标准检查](evidence/step3-round4/standard-release-check.json)的名称扫描不是穷尽IL或安全认证。所有解包布局只是本地诊断/比较输入，不是签名安装器或用户发行产物。

## 失败必须保留

[本轮逐场清单](step3-round4-scenes.csv)包含所有尝试，不用成功重跑覆盖失败：初始前台15秒超时、菜单native/2丢失焦点、无自然退出的120秒诊断超时、后续候选的WebView焦点失败与顶部入口状态超时均保留。一次超时只在核实精确PID、任务路径与专用参数后清理隔离客户端，`exitCode=null`，不伪造自然退出码或launch-result。

运行器exit0与marker均不能替代最终终态。主窗关闭必须有 `last-main.Closed`：liveMainWindows=0、phase=stopped、busy=false、workCompleted=true、activeDownloads=0、retiredDownloads=downloads，以及更新Closed、owner释放、HWND不存在；外部WaitForExit后再次核验客户端退出、HWND不存在且ownerPID=0。校验器保留12种错误终态变体的拒绝测试；它们不是额外12场原生验收。

## 更新与安装语义未变

应用级唯一会话、唯一更新顶层窗；顶部/设置重新打开聚焦并投影同一会话当前状态。恢复保证只限同一存活应用会话，不承诺崩溃/真正退出后的断点续传。

- 隐藏、caption X、原生普通关闭：只隐藏更新视图，已开始的工作继续。
- 关闭设置（包括20秒缓存到期）：不停止更新；更新窗不归设置生命周期所有。
- 取消下载：停止并等清理后才可重试，不等于退出应用。
- 非最后主窗关闭：仅清理自身页面；最后主窗有活跃更新时先确认，取消则继续，确认后等待工作停止。
- 真正退出：先停止并等待应用所属更新工作，再释放全部窗口。
- ready只表示下载/校验后可请求安装；安装仍是另一轮明确确认和安装前重验，不自动安装。

[前轮可信字节场（仅继承，本轮未重跑）](evidence/step3-round3/native/ui-step3-r3-final-signed/report/signed-fixture.json)使用既有微软签名dotnet.exe作**惰性数据**，真实生产HTTP下载、SHA256、WinVerifyTrust和同SPKI校验；下载中隐藏仍增长、恢复真进度、取消清空partial、重试至ready，安装调用0。它不是产品发布者或真实产品安装包，从未执行。可信不同公钥、篡改拒绝由本轮显式开启的[签名集成全套](evidence/step3-round4/unit-tests.json)验证；不生成/导入证书、不改变撤销策略。

生产更新源白名单、试用版限制、SHA256/签名/同发布者、安装前重验与权限保护均未改动，见[安全记录](evidence/step3-round4/safety.json)。没有购买授权、推送、上传、发布、执行候选更新文件或安装生产更新。

## 性能、覆盖与未验证

[172控件清单](step3-round4-acceptance.csv)保留每项 `historical_status`，仅追加本轮限定证据，**0项整体验收通过**。原[公共场景缺口1376行](step4-supplement-profile-gaps.csv)、[原逐场清单](step4-supplement-scenes.csv)不被本轮少量整场覆盖。当前47.38GiB比较机不是16GB实机，150% OS DPI不是全DPI矩阵。

证据一致性检查通过77份JSON解析、172唯一控件、13逐场记录、945处证据引用、21个文档链接、6份PowerShell及2份CJS语法、输入和复制文件SHA；原目录268源码/473状态不变、无本工作树诊断进程遗留。这些检查不把失败与未验证场景升级为通过。

本轮没有新做标准Release前后性能测量或React组件回归。前步100设置生命周期、阶段资源、组件21组及所有前后性能数据均为[继承证据](evidence/step3-round4/inherited-evidence.json)，对应旧产品字节；本轮焦点恢复代码改变后，**不能把旧性能门槛或旧生命周期数据写成当前标准包通过**。旧CPU+0.51056个百分点失败、接近门槛+0.46485、历史MRM/0xc0000374/缺报告/单元管道失败全部保留，不声称根因消除。

下一复测步骤必须先补当前同包启动器完整终态、共享三窗18菜单、九场矩阵和受控签名字节，再针对本轮标准包重新比较和逐项验证；以下仍未验证：16GB实机、100/125/200%DPI/多屏、全业务实例键盘及系统减少动效；原生同法前后20样本输入到可见帧尾延迟、真实游戏5分钟空闲；当前包100生命周期自然回稳、更新各阶段完整资源；产品发布者可信非生产安装包及明确可恢复覆盖目标、实际安装/UAC/文件占用/迁移/便携ZIP/回滚/重启，以及证书轮换/过期/撤销/离线全组合。缺少这些前提，不得宣称四目标完成或可发布。

## 参考、保护与复现

继续沿用WinUI/.NET8/WebView2/React、HeroUI3.2.8和用户已确认有效Pro1.0.1。既有[官方参考与覆盖边界](evidence/step2-round4/official-references.json)、[更新组件参考](evidence/step3-round2/official-references.json)不冒称本轮最新官网核验；按根AGENTS重读本地ProgressBar indeterminate示例。本轮Microsoft官方页面检索/打开未返回正文，未据此作新API/支持周期断言。无新Pro组件或购买升级；HeroUI/Pro不代替原生生命周期、信任与安装事务。WindowsAppSDK1.7.260224002支持线风险继续交独立复核。

[收集器](collect-step3-round4.cjs)只复制允许列表，保留完整原始日志在本地，不提交用户Payload、浏览器profile、账号、证书私钥、完整环境、二进制或dump。[输入哈希](evidence/step3-round4/inputs.json)、[构建指纹](evidence/step3-round4/build-fingerprints.json)、[校验器](verify-step3-round4.cjs)供独立复核。结束必须重算原目录268源码哈希/473状态并核实无本工作树诊断进程遗留。

复现时用全新输出名，原生输入串行，不与构建/其他前台自动化同时执行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-Step3Diagnostic.ps1 -Name ui-step3-r4-new -WindowFixture
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-r4-new-lifetime -BinaryDirectory artifacts/ui-step3-r4-new -SettingsEntry -MainEntry -SettingsLifetime
$env:JND_TEST_TRUSTED_BINARY='C:/Program Files/dotnet/dotnet.exe'
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-Step3Round3Native.ps1 -BinaryDirectory artifacts/ui-step3-r4-new -Prefix ui-step3-r4-new-matrix
node docs/ui-update-workflow/collect-step3-round4.cjs
node docs/ui-update-workflow/verify-step3-round4.cjs
```

收集器固定本轮封存名；新的复现目录不得覆盖原始证据。提交到原分支后交Kettu检查与后续复测，最终结论不在本步骤给出。
