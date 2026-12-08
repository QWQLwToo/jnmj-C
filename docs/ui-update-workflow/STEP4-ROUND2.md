# 第4步第2轮：交互和性能复测

日期：2026-12-08（Asia/Singapore）。当前产品提交 `359c283f9289228068baeb260bd0b95211f5feaa`，原任务分支和工作树。承接 [顶部/设置返修](STEP2-ROUND2.md) 和 [更新窗口返修](STEP3-ROUND2.md)，不覆盖 [本步骤上一轮失败](STEP4.md)。本轮未修改产品代码，仅重建、测试、采样和提交证据。

结论：**更新窗口需要修复**。同一当前 Release 夹具的“最后主窗口关闭”直启路径两次进程退出0，但均没有最终报告，无法验收 stopped、无活动 worker、更新 HWND 已销毁的终态。启动器同场和更新窗显式退出有完整报告及退出0，不能替代失败路径。应先修复可靠的关闭终态取证；不据缺报告推断产品崩溃，不为使测试通过改动正确的退出语义。其余大量未验证项仍存在，不宣称四项目标完成、可发布或安装获准；最终结论仍须既定独立复核。

## 环境、身份和安全

Windows11 Insider26220、Core Ultra7 251HX、18逻辑CPU、50,873,262,080字节（47.38GiB）内存；**不是16GB实机**。原生日志记录当前150%DPI。未更改用户系统显示/信任/撤销配置，未购买授权、推送、发布、上传或安装生产更新。

当前Debug在本轮对源码干净Rebuild，隔离包 `artifacts/ui-step2-step4-r2-debug`，直启/启动器同DLL哈希。更新原生使用当前实施交接的 `artifacts/ui-step3-r2-fixture-v4`，标准性能后包为 `artifacts/ui-step3-r2-standard-final`；执行前和结束均逐文件重算交接SHA，没有冒称这两个Release包是本轮重建。基线前包为用户确认源码安全导入后的准确 `bf493f3`，不是初始旧包。详见 [构建指纹](evidence/step4-round2/build-fingerprints.json)、[采样身份](evidence/step4-round2/performance/identity.json)、[测试输入](evidence/step4-round2/test-inputs.json) 和 [标准包排除检查](evidence/step4-round2/standard-release-check.json)。这些是本地未签名诊断布局，不是发行安装器或用户deliverable。

原目录保护与无遗留进程检查见 [source-safety.json](evidence/step4-round2/source-safety.json)。268源码哈希/473状态须不变；本轮预览页和5186/5187终端在资源采样前已关闭，未动无关服务。仅收集允许列表内的报告、原始采样、TRX、公开证书元数据和隔离截图；不提交完整日志、二进制、转储、账号、浏览器profile或环境变量。

## 原生逐场结果与复现

[全部7场运行](evidence/step4-round2/native-summary.json)：**5通过、2取证失败**。通过要求同时有最终marker和进程退出0，部分checkpoint绝不当作整场通过。

| 场景 | 实际结果 | 证据 |
|---|---|---|
| 当前Debug顶部设置，原长路径直启 | 完整HERO_SETTINGS_PASSED、退出0 | [直启](evidence/step4-round2/native/ui-step2-step4-r2-direct/report/result.txt) |
| 相同Debug，经启动器 | 完整marker、退出0 | [启动器](evidence/step4-round2/native/ui-step2-step4-r2-launcher/report/result.txt) |
| Release v4，设置/顶部/最后主窗关闭，直启 | exit0，缺result.txt；最后checkpoint为安装故障替身可恢复；随后日志记录确认关闭与标签清理 | [第一次](evidence/step4-round2/native/ui-step3-step4-r2-main/launch-result.json) |
| 相同包、相同直启参数再执行 | 再次exit0且缺最终报告，同一checkpoint终点 | [第二次](evidence/step4-round2/native/ui-step3-step4-r2-main-direct-repeat/launch-result.json) |
| 相同包，同一场景经启动器 | 完整UPDATE_WINDOW_PASSED、退出0 | [启动器对照](evidence/step4-round2/native/ui-step3-step4-r2-main-repeat/report/result.txt) |
| 两主窗/普通关闭待确认，更新窗显式退出 | 取消保留双主窗/worker；确认后停止并销毁窗口，完整marker、退出0 | [明确退出](evidence/step4-round2/native/ui-step3-step4-r2-exit/report/result.txt) |
| 当前签名字节夹具，直启 | 真实下载/校验/隐藏恢复/取消/重试，完整marker、退出0 | [签名数据](evidence/step4-round2/native/ui-step3-step4-r2-signed/report/result.txt) |

两个失败都已完成顶部/设置实际入口、普通关闭取消、隐藏、WM_CLOSE、20轮恢复、重载、下载失败重试、ready不自动安装与安装替身故障的checkpoint；**最后主窗确认关闭后的断言未写出，不能说退出终态通过**。没有本轮0xc0000374，不删除历史同码失败。没有堆栈证明当前缺报告来自产品退出错误，也没有证据证明所有退出路径可靠。

复现（任务根运行，输出名称须全新；原生串行，不与其他焦点操作并行）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-step4-r2-main-new -BinaryDirectory artifacts/ui-step3-r2-fixture-v4 -SettingsEntry -MainEntry
# 对照只加 -UseLauncher。修复后直启/启动器均须完整终态与退出0。
```

返修要求：在实际关闭事件或进程外可靠观测点取得最后主窗确认后 session=stopped、Busy=false、worker已结束、更新HWND释放，且进程退出0；不能依赖已经销毁dispatcher之后的CDP异步续体。保留本轮两个失败，给出失败前/修复后的同条件直启和启动器证据。若只是诊断续体竞态，明确为取证修复；若发现产品退出顺序缺陷，再修产品并补回归。不得通过提前写PASS/只看exit0掩盖终态缺口。

## 控件和场景覆盖

交付 [172逻辑控件](step4-round2-acceptance.csv)、[100条逐场操作/预期/实际/证据](step4-round2-scenes.csv)、[1376个控件×R01–R08缺口](step4-round2-profile-gaps.csv)。逻辑控件为85部分有证据、1直启终态取证失败/阻塞、86未验证，完整控件通过数仍为0。每项保留历史状态、当前范围和未验证原因。不能把共享Switch/Modal或一场总marker扩展为全部业务实例通过。

本轮原生覆盖包括：九分类、主题保存、数值/滑块、凭据分页/查询及陈旧确认ID拒绝、插件管理取消、600条日志上限/暂停/筛选/清空/内嵌外置切换；真实拖窗/双击/边缘缩放、Ctrl+Tab和Inline关闭、More图标三轮真实鼠标Tooltip；多宽度切换、预热/加速20s与30s到期释放、拥有者关闭、故障及旧回调恢复。详见上述逐条报告，不替代未运行的外部账号/插件/渠道实例。

原生更新覆盖：50次管理器复用、实际设置按钮3次、两个主窗真实顶部菜单3次复用同HWND/worker；设置销毁不取消下载；17→68%隐藏恢复、WM_CLOSE后83%、20轮恢复、故障重载86%；取消与失败重试；隐藏完成ready安装0调用；取消安装0调用、显式确认一次失败替身；普通关闭序列及显式退出。顶部与设置按钮为CDP鼠标分发进入真实React/生产桥接；复用/20隐藏循环调用原生所有者；WM_CLOSE不是物理Alt+F4。没有冒称所有输入都是OS鼠标键盘。

[732/732单元测试](evidence/step4-round2/tests/step4-r2.trx)，0失败/跳过，包含显式开启的2项Windows可信签名数据集成测试。[顶部设置12组](evidence/step4-round2/browser/top-settings.json)＋[更新9组](evidence/step4-round2/browser/update.json)生产React/内存宿主回归通过，无pageerror，含20次50ms快速切换、50轮确认取消/焦点、故障重试、未知总量、动态减少动效和窄窗。不是OS DPI或真实业务副作用认证。Kettu浏览器实际打开设置/更新，分别打开确认再Escape，焦点返回触发按钮；更新仍ready、installs=0，见 [观察记录](evidence/step4-round2/kettu-browser-observation.json)。

原生日志限制：7场均无NullReferenceException条目，但各有1条first-chance（新隔离根尚无settings.json的FileNotFoundException，随后正常加载默认设置）。捕获日志不是未处理异常；未冒称原生零记录，完整日志留本地而不提交。数量、哈希和关闭事件摘要见全部运行汇总。

## 受控签名正路径与安装边界

使用本机已有微软签名 `dotnet.exe` 167,208字节作为惰性数据，内存HTTP限速流；复制成隔离“已安装客户端”后走实际生产下载→SHA256→WinVerifyTrust→同公钥策略。没有执行样本、创建/导入证书或放宽安全策略。

[签名夹具原始记录](evidence/step4-round2/native/ui-step3-step4-r2-signed/report/signed-fixture.json)：隐藏期间字节8192→16384，恢复至少9%且仍一次传输；真实取消后partial清空；显式重试后隐藏至167208字节、ready，Downloads=2、Installs=0；恢复取消安装仍0调用。另一可信嵌入签名文件先过WinTrust再因公钥不同被拒绝，篡改哈希/签名拒绝，由本轮显式集成测试复测。

这些不证明锦囊妙计发布者/产品包、真实网络、便携ZIP完整正路径。真实安装、UAC、文件占用、覆盖迁移、回滚、重启、证书轮换/过期/撤销/离线全组合未验证。安装调用只用保护替身或失败替身，未执行生产更新；缺少可信非生产产品安装包和可恢复目标，不能将必要安装行为写为完成。

## 同条件前后性能

固定八场：准确前包与当前标准Release各3×30秒，再各300秒；不选低值轮次、不以长测替换短测。固定WebView159.0.4402.43、GPU、一个标签、无脚本、全新数据、Turbo电源；运行诊断页250ms心跳和宿主诊断，**非真实游戏空闲**。方法不变：客户端＋观察到的子进程＋存活启动器，实际单调CPU间隔，PID首样本不计CPU，稳态elapsed≥10s至最后样本−2s；每轮中位后取跨轮中位。WS可能重复共享页，无强制GC/trim。预算Private增量≤max(30MiB,5%)，单核CPU增量≤0.5个百分点。

八场均有完整诊断结果且退出0。比较结果如下，门槛只针对所列合成负载，不是全场景性能放行：

| 固定计划 | Private MiB | WS MiB | 单核CPU | 启动ms | 门槛 |
|---|---|---|---|---|---|
| 前3×30秒跨轮中位 | 738.02 | 1070.94 | 2.40217% | 635 | 3场退出0 |
| 后3×30秒跨轮中位 | 707.98 | 1055.03 | 2.27891% | 749 | 3场退出0 |
| 短测差 | -30.04（-4.070%） | -15.91 | -0.12326个百分点 | +114 | Private预算36.90MiB、CPU预算+0.5个百分点，均未超限 |
| 前300秒 | 730.49 | 1101.02 | 1.86908% | 681 | 退出0 |
| 后300秒 | 649.98 | 896.43 | 1.66762% | 623 | 退出0 |
| 长测差 | -80.51（-11.021%） | -204.59 | -0.20146个百分点 | -58 | 未超限；仅一场/包，不替代短测或真实空闲 |

短测进程组数量中位13→12，长测13→10；每轮成员、角色CPU增量和原始时间间隔均保留，没有固定裁掉任一子进程。短测三轮CPU前2.88638/1.87756/2.40217%，后2.27891/1.91210/2.28421%，仍有轮间波动；启动仅各3样本，749ms不等同每控件冷开延迟，不能证明尾延迟达标。

原始 [全部样本及重算结果](evidence/step4-round2/performance.json) 和 [全部运行身份/时间](evidence/step4-round2/performance/attempts.json) 保留。本轮组件20次开关click到状态＋两次rAF的p50/p95/max为32.20/36.80/39.40ms，只是浏览器调度诊断；原生直启cold-settings=874ms、prepared-show=21ms、warm-channel=31ms等仅少量样本，终点为桥接/窗口位置或文本条件，并非输入到GPU帧。**没有同方法原生前后20样本可见反馈对照，此门槛仍未验证**，不能用这些数或WM_NULL消息泵响应代替。

历史 [上一轮CPU+0.51056个百分点失败](evidence/step4/performance.json) 与 [返修轮+0.46485接近门槛](evidence/step2-round2/performance.json) 全部保留。新一轮结果不能证明旧失败无效、CPU根因已消失或统计显著改善。

## 剩余前提、参考和交接

仍未验证：100/125/200%系统DPI/多屏、每控件完整键盘/焦点/系统减少动效、全部动态业务实例、20样本真实可见帧、原生50生命周期＋60秒回稳、更新打开/隐藏/实际下载各阶段开销、真实空闲、16GB实机，以及前述实际安装。已允许47.38GiB可比环境只解决比较条件，不豁免其余证据。不能以环境不足或单元通过将这些项计通过。

依赖沿用HeroUI3.2.8与用户确认有效授权Pro1.0.1，未新增授权或模板。官方版本/组件覆盖见 [初始官方引用](evidence/official-references.json)、[更新组件引用](evidence/step3/official-references.json)、[本轮继承引用](evidence/step3-round2/official-references.json) 与 [依赖修复官方记录](evidence/step2-round2/official-fix.json)；本轮重读本地Modal和ProgressBar官方文档。在线官方检索/打开未返回正文，不能冒称最新网页核验。Pro不覆盖原生生命周期、信任或安装事务。

WindowsAppSDK1.7.260224002支持周期风险继承前步报告，当前版本发布适用性未批准；本轮没有擅自升级或给出当前官方支持保证，须独立复核另核官方支持线。

复现工具：[固定八场脚本](Run-Step4Round2Performance.ps1)、[允许列表收集器](collect-step4-round2.cjs)、[原始数据与清单校验器](verify-step4-round2.cjs)。[校验结果](evidence/step4-round2/handoff-validation.json)核验所有JSON、ID、本地引用、原始哈希、原生marker＋退出码和8场性能重算；原目录268源码哈希及473状态不变，结束无诊断客户端。按“更新窗口需要修复”交回对应实施步骤，仅交接诊断证据和明确缺口，不宣称最终验收完成。
