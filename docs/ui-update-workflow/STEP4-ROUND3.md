# 第4步第3轮：逐项复测与前提缺口

日期：2026-12-08（Asia/Singapore）。起点 `1ee2835`，原工作树、原任务分支。承接 [关闭取证返修](STEP3-ROUND3.md)，保留 [第4步第2轮](STEP4-ROUND2.md) 的所有失败和限制。本步只改测试工具与证据文档，不改产品实现、信任策略或安装路径。

## 本步结论

本轮取得更新窗9场、顶部设置2场完整原生报告及退出0，八场主窗关闭同时有真实 `Closed` 与进程外退出证据；21组组件回归、732单元均通过。这修补了上一轮缺报告路径的**当前限定取证**，不倒填上一轮终态、不抹除历史失败。

**仍不足以选择“验收证据齐全”或宣称四目标完成。**172项逻辑控件仍为86项部分有证据、86项未验证、0项全部场景通过；1376个控件×公共场景未完整验收。真实产品发布者签名的非生产包/可恢复隔离目标未交付，原生同法前后20样本反馈时延、完整键盘/DPI/业务实例、自然生命周期回稳和更新阶段资源证据缺失。没有把“代码可测试”“单元通过”或“有未验证清单”当成整体验收通过。

本轮固定八场资源对比达约定门槛，但不提供缺失项目的验收证据。**本步结论为“缺少验收前提”**：未发现足以再退回实施的明确新交互失败，关键前提与覆盖仍未齐，不能报“验收证据齐全”。这不是四目标完成或发布批准；最终产品完成结论仍只能由既定独立复核给出，本步不替代它，也未自行跳入复核步骤。

## 当前身份与复测方法

[构建指纹](evidence/step4-round3/build-fingerprints.json)、[测试输入](evidence/step4-round3/test-inputs.json) 和 [标准包检查](evidence/step4-round3/standard-release-check.json) 固定实际使用的文件：

- 更新原生：第3轮交接 `artifacts/ui-step3-r3-fixture`，相同Release诊断字节串行运行九场。本步没有重建该包。
- 顶部设置：保留 `artifacts/ui-step2-step4-r2-debug` 再运行直启/启动器两场，DLL `A0B0A0B07F82208AA9F00CF801E88ABB7E1032AD5EF8414977F0B57F047FD49A`。生产顶部/设置源码未变；相对第2轮唯一C#修改为宏保护的更新诊断取证。没有冒称本轮新Debug构建。
- 性能后包：第3轮新标准交接 `artifacts/ui-step3-r3-standard`，不是第2轮标准包。标准DLL `CE2ECD71F5FB9CC8E617BEDDF11100DF4ADCC440863AF8FD0926A2FF8F4A7A9E`。相对 `359c283` 生产源码无差异，名字扫描排除诊断类和fixture HTML；扫描不是穷尽IL或安全认证。
- 性能前包：安全导入用户确认源码的准确 `bf493f3`，`artifacts/ui-step2-before-package`，不是第1步旧包参考。前后启动器/客户端/资源/MRM逐文件SHA均核验。
- 单元：保留当前Release测试程序集，`--no-build` 重跑，显式开启两个Windows签名字节集成测试。程序集SHA固定；本步不声称新编译或修复历史管道故障。

所有包为本地未签名诊断布局，不是发行安装器、签名产品包或用户deliverable。HeroUI3.2.8、已有用户授权Pro1.0.1、WinUI/.NET8/WebView2/React沿用，未购买、升级、新增Pro模板或迁移平台。本轮按根AGENTS重读本地ProgressBar文档；[既有官方参考与边界](evidence/step3-round2/official-references.json) 继承，本轮没有在线文档新核验。Pro不提供原生窗口、签名或安装事务能力。WindowsAppSDK1.7.260224002支持线风险仍待独立复核，不能凭测试通过视为发布适用。

## 实际操作、预期与结果

逐项操作、预期、实际、证据、状态见 [167条场景记录](step4-round3-scenes.csv)，逐控件见 [172控件](step4-round3-acceptance.csv)，公共场景缺口见 [1376行清单](step4-round3-profile-gaps.csv)。以 `H2-` 前缀保留原100场景及其历史状态，另67条 `R3-` 为本轮整场、断言展开、组件/单元结果或当前缺口；整场和展开有重叠，不冒称167次独立新测试。每个控件仍保留原 `historical_status`，W13原失败未删除。

| 本轮运行 | 操作与预期 | 实际 |
|---|---|---|
| 普通关闭直启3＋启动器3 | 设置/顶部反复打开同一更新窗；两个主窗异步清理；取消保留下载；最终确认关闭 | 六场完整报告、真实Closed stopped/worker完成/active0/retired4of4/更新HWND销毁，外部退出0 |
| 显式退出直启1＋启动器1 | 普通关闭确认待决时有两个主窗；更新窗退出先取消、再确认 | 两场取消保留两个主窗和worker；确认停止、销毁并退出0，有相同终态证据 |
| 签名字节直启1 | 限速流真实字节隐藏增加、恢复不重启、取消清partial、重试校验ready | 8192→16384字节，恢复至少9%；最终167208，Downloads2/Installs0；完整报告、退出0 |
| 顶部设置直启1＋启动器1 | 真实Tooltip/键盘/拖动/缩放、九分类、状态错误恢复、旧回调及释放 | 两场完整HERO_SETTINGS_PASSED及退出0；仅对应明确断言范围 |

完整 [原生汇总](evidence/step4-round3/native-summary.json) 与 [串行矩阵](evidence/step4-round3/native-matrix.json) 包含每次参数、开始结束、marker、退出码、文件SHA、终态及日志摘要。九场更新包字节相同；所有原生运行先于性能，未并行构建或浏览器焦点操作。新关闭证据来自生产清理之后真实 `last-main.Closed`，再由外部WaitForExit核对客户端退出和原生句柄释放，不依赖CDP续体恢复。八场中六场CDP续体未恢复、两场恢复；`postCdpContinuationResumed` 真假不决定通过，只有marker＋exit0也不能替代终态。校验器用12种坏终态变体确认拒绝，这是证据校验器负测试，不是12个额外原生用例。

每场更新内存后端还核验：50次管理器复用与前台/最小化恢复；设置实际按钮3次、双主窗顶部实际菜单3次共用HWND/worker；设置销毁不停止；17→68%隐藏恢复、WM_CLOSE隐藏至83%、20轮隐藏恢复；注入视图故障重载至86%；取消、下载故障与重试；隐藏完成ready不自动安装；安装确认取消0调用；显式确认的一次启动故障替身调用可恢复。替身 `Installs=1` 仅抛出注入错误，从未执行文件；签名字节场景安装调用严格为0。

输入层级严格区分：Tooltip悬停/移出3轮、Ctrl+Tab、窗口拖动/双击/边缘缩放等标明OS的断言使用SendInput；设置/顶部命令多数为CDP鼠标、DOM或生产桥接；50次更新复用/20次隐藏恢复直接调用所有者。WM_CLOSE为真实原生消息，但不是物理Alt+F4。`smokeOnly` 保留实际关闭/清理事件而省略游戏/CoreApp，清理gate受控；不能替代真实账号、插件、渠道事务的全部组合。

顶部设置明确断言还包含：九分类逐页、主题保存并重渲染；viewport87→88%及手柄持久化；51条隔离凭据分页24→48与搜索恢复、无秘密字段；陈旧确认ID拒绝；插件管理取消保留；600条终端日志有界≤400与暂停/恢复/过滤/查询/清空/内嵌往返；480/683/1366等宽度和64DIP dock；加载/扫码/网页/弹窗错误重试；20s/30s配置和加速到期实际释放。加速timer不算自然60秒回稳，宽度变化不算OS不同DPI。

原生本轮未再出现0xc0000374；历史MRM越界因果与返修记录不删除。11场各记录1次第一机会FileNotFoundException（新隔离设置根），0条NullReferenceException；第一机会为捕获日志而非未处理崩溃，不声称零错误日志。上一轮两次exit0缺报告、本轮实施负对照缺报告、实施首轮731通过/1管道关闭IOException全部保留原始链接和SHA；这次通过不证明历史故障无效或根因已全部消除。

## 组件、键盘和动效

[顶部设置12组](evidence/step4-round3/browser/top-settings.json) 与 [更新9组](evidence/step4-round3/browser/update.json) 本轮重新实际运行，均通过、0 pageerror，使用真实生产React＋明确内存宿主，不是原生全业务验收。覆盖20次50ms快速点击、忙碌命令门、50轮确认/取消/焦点、九分类往返、终端、键盘/搜索/NumberField/Slider、失败重试、实时减少动效、窄宽布局、未知长度字节/速度、取消/隐藏/退出/安装区别。

按Kettu浏览器技能实际打开两页，点击确认入口再Escape，焦点分别回到“打开隔离确认”和“安装更新…”，更新状态ready/安装调用0，见 [浏览器观察](evidence/step4-round3/kettu-browser-observation.json)。截图目视检查ready布局和安装按钮焦点环，以及原生设置常规页和独立Tooltip紧边界；这不是完整可访问性或全缩放认证。浏览器控制台记录1条 `PressResponder` 无pressable child警告，0 error条目；不能声称零警告。只读检查显示更新确认使用外部受控Modal root（安装3.2.8实现包装DialogTrigger），而本地官方controlled例子直接控制Backdrop，已记录此复核线索。当前操作和自动键盘/焦点断言未失败，警告本身不足以证明产品交互失败，不在本验收步骤擅改产品。

[本轮TRX](evidence/step4-round3/tests/step4-r3.trx)：732/732通过，0失败/跳过，包含显式开启的可信同公钥正向、另一可信公钥拒绝、篡改拒绝集成。前步首轮管道异常原因未明，不归因为行尾、资源耗尽或产品回归，不通过改无关测试掩盖。

## 性能

固定方法和预定场次见 [运行器](Run-Step4Round3Performance.ps1)，原始 [采样身份](evidence/step4-round3/performance/identity.json)、[全部尝试](evidence/step4-round3/performance/attempts.json) 与 [重算数据](evidence/step4-round3/performance.json)。禁止选最好结果或把旧轮数据称本轮新采样。

8场完整marker/结果、退出0，全部保留原始采样并按同法重算，没有追加择优轮次。30秒组先算每轮稳态中位，再跨3轮中位；300秒列每包仅1场：

| 指标 | 前3×30s | 后3×30s | 前300s | 后300s |
|---|---:|---:|---:|---:|
| Private MiB | 743.5000 | 720.9492 | 699.3672 | 660.7246 |
| WS MiB | 1062.0625 | 1057.5000 | 1085.6797 | 905.8340 |
| 单核CPU % | 3.418318 | 2.546728 | 1.839380 | 1.551775 |
| 进程数中位 | 12 | 13 | 13 | 10 |
| 启动ms | 713 | 640 | 632 | 624 |

30秒组Private差 **−22.55078125MiB/−3.033057%**，约定容许增加 `max(30MiB,前值5%)=37.175MiB`，通过；CPU差 **−0.87158988个百分点**，容许增加≤0.5个百分点，通过。300秒Private差−38.642578MiB/−5.525363%，CPU差−0.28760460个百分点；只作本次合成长期参考。启动短组各仅3样本、长组各1，不声称启动性能改善认证。

波动必须同时看：前30秒各轮CPU **3.418318/2.307680/4.349471%**，后 **2.461455/2.729993/2.546728%**；后Private各轮 **767.253906/720.949219/714.449219MiB**。没有冻住所有系统背景活动，3轮无法建立统计显著改善、因果收益或消除历史CPU问题。第1次复测CPU+0.51055696个百分点超门槛、返修+0.46485个百分点接近门槛及第2轮结果全部保留，不能凭本轮较低中位宣称原CPU根因解决。

环境：Windows11 Insider26220、Core Ultra7 251HX/18逻辑核、50873262080字节=47.38GiB物理内存、固定WebView159.0.4402.43、GPU、单标签/无脚本、新隔离根、Turbo。可比环境不是16GB实机；250ms诊断心跳负载不是实际游戏空闲。前后各3×30s＋1×300s、同采样器，客户端＋观测到的后代＋存活启动器为进程组，CPU用真实单调间隔，首PID样本不计CPU；稳态elapsed≥10s至末−2s，先每轮中位再跨轮中位，不强制GC或裁剪。WS可能重复计共享页。两份本轮自有dev server和浏览器页已在采样前关闭，未停止无关5173。

交互响应：本轮组件20样本p50/p95/max为 **29.9/33.1/36.1ms**，仅点击到状态变化＋两次rAF的前端替身；WM_NULL仅消息泵探测，短组每轮p95前0.2701/0.2318/0.2247ms、后0.4514/0.1777/2.0544ms。两者均不是原生输入→实际可见/GPU帧，也没有同法原生前后20样本分布；此项仍未验证，不能用单次LATENCY、启动时间或WM_NULL替代。

## 未验证前提与安全边界

以下不可标通过，详见逐行原因：

- 真实产品发布者签名的非生产安装器/便携ZIP及允许覆盖的可恢复目标未获得。已异步询问用户，只请求路径、不请求私钥；没有由缺输入推断授权安装。微软已签名dotnet.exe只作惰性数据，由内存HTTP流经过实际生产SHA256/WinVerifyTrust/同SPKI门禁，不执行、不冒称产品发布者或真实网络/安装成功。
- 真实安装、UAC、占用、覆盖迁移、回滚、重启，以及证书轮换/过期/撤销/离线全组合未验证。不创建/导入证书、不改撤销策略、不降级放行。
- 原生逐控件同法前后20样本反馈、50轮顶部/设置打开关闭＋自然60s回稳、更新打开/下载/隐藏分阶段资源尚缺证据。不是环境可比资源测量已经通过就代表这些也通过。
- 100/125/200%OS DPI、多屏和原生每控件键盘/系统减少动效组合未验；当前真实150%DPI，未擅改用户系统显示/动效配置。浏览器viewport、CSS缩放、媒体偏好只算对应组件场景。
- 每个动态账号、插件和渠道实例与真实授权/异常组合未完成；内存宿主、隔离凭据、smokeOnly不能替代它们。86逻辑控件甚至没有足够独立断言，不按共享组件猜测通过。
- 16GB实机、真实游戏空闲未验证；已获接受的47.38GiB可比环境允许有限资源比较，但不提供这些认证。历史CPU超门槛、近门槛与波动全部保留，不因本轮结果删除。

没有明确当前交互失败时，不捏造代码缺陷来退回实施；关键前提/验收缺口则不能假称“证据齐全”。需要用户提供受控产品测试包及隔离目标，并补足上述验收环境和量测/业务范围后，才有条件再次完整验收。不得为了通过放宽签名/完整性或实际安装生产更新。

## 复现、封存与保护

全新输出名、串行运行原生；性能不得与构建/浏览器/原生并行。本轮没有源代码修复，不绕过流程自行进入实施阶段。

```powershell
$env:JND_TEST_TRUSTED_BINARY='C:/Program Files/dotnet/dotnet.exe'
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-Step3Round3Native.ps1 -BinaryDirectory artifacts/ui-step3-r3-fixture -Prefix ui-step3-step4-r3-new
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-NativeInteractions.ps1 -Name ui-step2-step4-r3-new -BinaryDirectory artifacts/ui-step2-step4-r2-debug
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-Step4Round3Performance.ps1 -Name ui-step4-round3-new
node docs/ui-update-workflow/collect-step4-round3.cjs
node docs/ui-update-workflow/verify-step4-round3.cjs
```

收集器固定本轮封存输入，其他复现目录需显式适配，不覆盖原证据。[校验器](verify-step4-round3.cjs) 校验SHA、终态、负变体、八场原始进程成员求和/区间/门槛、CSV唯一ID与证据/文档链接，不把校验器成功称产品全部通过。完整日志、二进制和用户载荷留本地不提交，报告仅允许列表摘要。

[源目录保护](evidence/step4-round3/source-safety.json) 与 [交接校验](evidence/step4-round3/handoff-validation.json) 已核验：原目录268源码哈希和473状态保持，工作树产品源码不变，无诊断客户端遗留。76份JSON可解析、172唯一控件、1376公共场景行、167场景记录、3747证据引用与22本地文档链接有效；原始复制文件SHA、8场采样求和与门槛、8对终态/外部观测及12坏终态变体均通过校验。这是证据一致性，不是产品全通过。不购买、上传、发布、推送、开PR或执行候选安装文件；无用户发行产物，deliverables不填。提交本分支后按实际结论报告Kettu并等待接受，工作流推进由Kettu决定。
