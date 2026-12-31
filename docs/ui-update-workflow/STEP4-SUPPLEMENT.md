# 第4步第3轮：缺口补测与明确返修项

2026-12-08，Asia/Singapore。承接提交 `f02a370` 的[历史报告](STEP4-ROUND3.md)。用户要求一并补缺口，并明确可发送桌面授权框；本轮授权已获得。历史报告、失败和原始样本不改写。本步只补测试、诊断和证据，不擅自进入实施或独立复核阶段。

## 结论与返修要求

结论：**界面需要修复**，不是“验收证据齐全”。新增两个明确失败：一是顶部系统菜单 `T05`，Alt+Space打开后单次Escape已送达，但等待2秒仍为原生菜单模式 `flags=12`，第二次才退出；当前包与准确前包均有观察，**不声称是本次改动新引入**。二是同进程两组50轮自然60秒暖恢复后，进程组Private **571.21→620.10MiB，+48.89MiB（约8.56%）**，超过 `max(30MiB,5%)=30MiB` 容差。功能关闭/释放断言通过不能覆盖这个资源失败，也不能在验收阶段直接宣称已证明泄漏根因。两者均需回到顶部/设置实施阶段排查、修复和同法复测。

返修复现方法：在本机150%系统DPI、可见主窗口、实际WebView焦点路径下，按 Alt+Space，再按一次 Escape（探针分别发送down/up，中间50ms），等2秒检查菜单状态与焦点；第二次 Escape用于受控清理。使用[原生探针](Probe-DesktopFeedback.ps1)的 `system-menu`，或 `menu-open` / `menu-escape` 分步复现。输入前核实前台/目标HWND；记录每次SendInput返回值，拒绝输入不算产品失败。原始逐次记录见[全部运行](evidence/step4-supplement/runs.json)及其 `report/system-menu.json`。

实施阶段须令单次快捷键只打开一个有效系统菜单，单次Escape退出并归还可操作焦点；覆盖主窗、设置及更新窗中适用的标题栏、反复打开和WebView/非WebView焦点两条路径。应排查原生默认系统菜单与 `WindowDock` 的桥接处理是否重复、`TrackPopupMenu`重入与焦点/默认消息处理；**目前没有堆栈、菜单层数或桥接命令计数证明根因**。探针菜单键事件观测可能为空，不能据此断言JS分支一定执行。不要直接按猜测删除系统默认行为。修复后重跑本复现及相邻键盘/拖动/关闭回归，再回到复测步骤。

资源返修复现：干净Debug3隔离布局运行 `Run-SupplementalNative.ps1 -Mode lifecycle`，同一进程两组50轮，每组60秒自然恢复。保留完整进程成员、句柄、WS和Private，排查设置/菜单循环的托管、原生/WebView缓存及释放；不通过强制GC/Trim、缩小进程组、删失败样本或把暖态比较改成冷启动比较规避。单轮不足以确定泄漏或原生缓存根因，但当前已确认门槛失败，不标资源回稳通过。

顶部设置的自然生命周期、更新分阶段资源和局部桌面反馈已追加实际证据，但不覆盖所有控件和安装边界。最终四目标是否完成仍由既定独立复核判断，本步不宣称完成或可发布。

## 身份、工具和失败归类

固定 WinUI/.NET8/WebView2/React、HeroUI3.2.8、用户既有有效授权Pro1.0.1；未购买、升级或引入新模板。按根AGENTS重读本地官方受控Modal例子；继续采用[前轮官方参考与覆盖边界](evidence/step3-round2/official-references.json)，本轮没有新增在线版本核验。Pro不提供原生生命周期、签名或安装事务能力。WindowsAppSDK支持线风险仍待独立复核。

环境为 Windows11 Insider26220、Core Ultra7 251HX/18逻辑核、47.38GiB物理内存（50873262080字节）、WebView159.0.4402.43、Turbo，**可比环境，不是16GB实机**。未更改系统DPI、动画、证书库、撤销设置或安全策略。只操作任务启动的隔离客户端，未操作其他桌面应用。

[测试输入与包SHA](evidence/step4-supplement/inputs.json)固定新Debug诊断布局和保留的标准Release前后包；前包准确 `bf493f3`，后包 `ui-step3-r3-standard`，均非签名发行包。新C#只位于 `DEBUG` 或 `UPDATE_WINDOW_SMOKE` 保护内，不改产品实现、信任策略、安装器；标准前后包未重建。诊断源码与构建关系有区别：debug为初版，debug2修正分类选择器，debug3增加同进程第二组50轮并写构建源指纹；不得把最终源SHA倒填为早期构建源码。

所有失败尝试保留，不挑最好结果：

- lifecycle1 因测试选择器错把Pro GridList导航当button/a，第二分类超时；改为实际 `[role=row]` 后新目录复测。不是产品修复。
- feedback-before1/after1 的系统菜单单Escape未退出；未获得有效反馈/空闲样本。after1提前退出且无完整诊断结果，原因未知，不称为崩溃或归因用户。
- before2/3 的窄窗隐藏控件、离屏位置与DPI坐标导致探针拒绝或校准无效；before4先后两次前台焦点拒绝；before5错误依赖前包不存在的 `aria-pressed`，出现“前帧已匹配目标”。这些是工具失败，不是产品响应失败。before5提前退出缺完整诊断结果，原因同样未明。
- 纠正后的同法前后观察使用语义label识别状态、物理像素DPI上下文、明确窗口位置和正尺寸布局、前台和点击命中检查、off/on/off校准状态断言。焦点只针对任务客户端，失败则拒绝发键/鼠标；错误输出不再把整段像素模板写入终端。失败整场即使有局部可用数据也不改标通过。
- before6已完成20样本和90秒观察，随后日志出现关闭命令并在诊断收尾抛DivideByZeroException，exit1且无完整结果；before7在窗口准备阶段就有关闭命令，运行器报driver仍在，未写launch结果。关闭来源未明，不归因用户，也不把它们称为产品未处理崩溃；全部保留为失败/不完整。after2诊断终态成功、exit0，但菜单断言失败，整场仍失败。

## 逐项验收与自然生命周期

[172控件清单](step4-supplement-acceptance.csv)、[1376控件×场景清单](step4-supplement-profile-gaps.csv)、[逐次场景与证据](step4-supplement-scenes.csv)保留历史状态并追加操作、预期、实际、证据和剩余原因。每条周期记录包含分类、HWND、关闭/释放断言、焦点与可见控件清点；清点不等于对其中每个控件实际操作。

限定操作为真实WinUI/WebView/生产React：主窗两个smoke标签；更多菜单打开/释放；设置通过实际顶部入口打开，5次50ms重复打开仍为同一设置所有者；九分类轮转，聚焦导航行后CDP Enter和3次Tab；caption关闭后真实Closed、主窗owner空、WebView Core空。**这些键盘为CDP，不是OS物理输入**；更多菜单关闭使用实际所有者Dispose，不冒称Escape交互验收。没有真实账号、脚本或游戏事务。

自然缓存预热配置20秒，实等25秒检查owner和Core释放；每组50轮后自然等60秒，不加速Timer、不调用GC、不Trim。第一场50轮完整通过；新增同进程两组50轮用于暖恢复对比，最终结果及阶段资源见[生命周期比较](evidence/step4-supplement/lifecycle-comparison.json)。不把冷启动→首次使用后内存增量隐藏，也不单凭owner/Core释放推定进程内存回到冷态或无泄漏。

新增100轮功能报告完整、exit0，各组50轮均遍历九分类。阶段最后20秒排除末2秒后，冷基线/第一组恢复/第二组恢复Private为 **345.41/571.21/620.10MiB**，WS **616.89/867.00/975.34MiB**，单核CPU **0.0905/0/0.3473%**；第一组CPU采样为0不代表进程永久零开销。冷到暖 +225.80MiB与暖到再暖 +48.89MiB分列。当前第二组内存超容差，**自然生命周期的功能释放子项通过，资源回稳失败**，不能合称100轮全部验收通过。

## 更新窗口与资源阶段

[阶段字节和可见性](evidence/step4-supplement/runs/ui-step4-supplement-update1/report/phases.json)记录可见空闲、可见下载、隐藏下载、恢复下载、取消后隐藏空闲各30秒。实际生产下载器，内存HTTP处理器提供每秒1024字节受控Stream；文件仅微软签名dotnet.exe的惰性数据，**不执行**，不是产品发布者安装包。本次分阶段测试在下载未完成时取消，因此**没有再次执行下载完成后的SHA256/WinTrust/同SPKI校验**；这些门禁未改动，完整正向证据沿用原第3轮签名字节场景，不把本次取消路径计为新的信任正向通过。

隐藏前后真实字节增加，恢复相同HWND且源下载计数1；取消后partial清理，安装调用0，完整 `UPDATE_WINDOW_PASSED` 且退出0。资源统计见[运行阶段汇总](evidence/step4-supplement/runs.json)：外部约1秒进程组采样，Private、WS、CPU、进程数、句柄；实际间隔计算CPU，阶段首末各排除2秒，成员原始数据保留。隐藏期间没有把整个工作取消，恢复没有新建第二个传输。阶段数据不是不同软件版本的性能比较，也不据30秒证明无限期空闲稳定。

| 更新阶段（各30秒） | Private MiB | WS MiB | 单核CPU % |
|---|---:|---:|---:|
| 可见空闲 | 368.57 | 570.79 | 0.5917 |
| 可见下载 | 358.36 | 607.64 | 8.0258 |
| 隐藏下载 | 345.70 | 604.18 | 0.2424 |
| 恢复下载 | 348.16 | 612.29 | 7.0834 |
| 取消后隐藏空闲 | 369.79 | 625.16 | 0.6704 |

每阶段只一场，原始相邻CPU区间按时间加权，内存列中位；采样峰值、进程数、句柄均在JSON，不把WS当独占物理占用。可见与隐藏下载CPU差只说明本次同进程受控阶段，不作长期/因果优化保证。

## 前后反馈与空闲

保留[原第3轮八场同法资源数据](evidence/step4-round3/performance.json)：前后三轮30秒Private743.50→720.9492MiB、WS1062.0625→1057.50MiB、单核CPU3.418318→2.546728%；300秒Private699.3672→660.7246MiB、CPU1.839380→1.551775%。这仍是原轮采样，不冒称本次重新执行；250ms fixture心跳也不是实际游戏空闲。

新增[局部前后观察](evidence/step4-supplement/comparison.json)只覆盖全局静音：20次OS SendInput鼠标，QPC起点在发down/up之前，到桌面GDI小块首次匹配相反状态图标；两次连续截图确认、请求4ms轮询，再独立读DOM语义label核对。只截取控件中央22CSS像素，不收集无关桌面。是实际桌面反馈观察，**不是ETW/GPU呈现时间、所有控件或UIA返回时间**；采样/轮询本身有分辨率和开销。p50/p95/max和全部失败见原始文件，不只报均值。

新增90秒受控静置显式清除fixture同源帧的JS interval，并以虚拟单调getter提供诊断pulse断言。实际生产/原生定时器、诊断轮询仍在。它只排除已知250ms心跳负载，**不是实际游戏空闲、不是已要求的5分钟真实空闲**；不以虚拟pulse值冒充真实工作。前后标准字节未改、单标签、无脚本、GPU、相同尺寸/DPI/工具；单对观察不取代原3轮门槛和波动记录，也不能做统计显著改善结论。

两包观测段使用同一探针，各完成20次状态确认。前包随后收尾失败，故以局部数据封存，正式配对 `comparable=false`。原始观察见[局部数据](evidence/step4-supplement/partial-observations.json)。

| 指标 | 前包 before6 | 后包 after2 |
|---|---:|---:|
| 静音图标 p50 / p95 / max（ms） | 23.47 / 35.34 / 36.81 | 20.96 / 35.79 / 42.18 |
| 90秒受控静置 Private / WS（MiB） | 688.76 / 1107.00 | 580.61 / 930.24 |
| 90秒受控静置单核CPU（%） | 1.7742 | 1.9499 |

本补测封存13场尝试，3场夹具完整通过。172控件中84项部分有证据、84项未验证、4项有明确失败、0项全部场景通过。173条新增场景与历史167条分开保存，部分是整场断言展开。

## 仍缺的前提与不可越界项

用户的桌面访问授权解决了应用操作权限，**不产生产品发布者签名、16GB硬件、独立显示DPI环境或安装包**。只读核实当前标准Client.exe为NotSigned；任务内仅见既有微软惰性签名字节，没有用户提供的产品发布者可信签名非生产安装器/便携包及明确可覆盖/可恢复目标。因此真实安装、UAC、占用、覆盖迁移、回滚、重启和证书轮换/撤销/离线全组合仍未验证。不给替身安装调用或微软签名冠以产品安装成功，不自造证书、导入信任根、索取私钥或放宽门禁。需要的是测试包及目标路径，不能仅靠再发一个授权框补齐。

全部172控件/业务实例、逐项20样本、100/125/200%OS DPI、多屏、系统减少动效、真实账号/插件/渠道异常、16GB实机与5分钟真实游戏空闲仍有明确未验证行。150%DPI或CSS视口测试不能替代其他系统配置，3次Tab也不能认证整个键盘链。更新真正退出/确认取消/隐藏完成不自动安装等沿用[原第3轮明确原生证据](STEP4-ROUND3.md)，本补测没有把它们重新执行或覆盖为完整安装验收。

## 复现、校验与保护

工具：[构建](Build-SupplementalDebug.ps1)、[运行器](Run-SupplementalNative.ps1)、[反馈驱动](drive-native-feedback.cjs)、[收集器](collect-step4-supplement.cjs)、[清单生成器](build-step4-supplement-checklists.cjs)、[校验器](verify-step4-supplement.cjs)。必须使用全新目录名、串行客户端；性能不与构建/浏览器焦点操作并行。不覆盖已有布局或失败证据。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Build-SupplementalDebug.ps1 -Name ui-step4-supplement-newdebug
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-SupplementalNative.ps1 -Mode lifecycle -Name ui-step4-supplement-lifecycle99 -Package artifacts/ui-step4-supplement-newdebug
powershell -NoProfile -ExecutionPolicy Bypass -File docs/ui-update-workflow/Run-SupplementalNative.ps1 -Mode feedback -Name ui-step4-supplement-feedback-before99 -Package artifacts/ui-step2-before-package -DebugPort 9188
node docs/ui-update-workflow/collect-step4-supplement.cjs
node docs/ui-update-workflow/build-step4-supplement-checklists.cjs
node docs/ui-update-workflow/verify-step4-supplement.cjs
```

收集器仅封存允许列表，完整日志/二进制/profile/用户载荷不提交。历史源码指纹由 `git show f02a370:path` 核对，不能拿新增诊断源码使旧校验失败就修改旧证据。[安全检查](evidence/step4-supplement/safety.json)、[语法检查](evidence/step4-supplement/syntax.json)、[最终一致性验证](evidence/step4-supplement/validation.json)保留原目录268源码/473用户状态检查与新原始数据重算。证据校验器通过不是产品全通过。

本分支提交后向Kettu报告返修；不切分支、不推送/PR、不购买、不上传/发布、不安装生产更新。没有用户发行安装器或商店构建，deliverables不填。
