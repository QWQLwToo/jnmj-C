# 第3步第7轮：顶部更新入口定向归因与收尾

日期：2026-12-09（Asia/Singapore）。起点 `0f7a2136892d9821573fad56515822ca00fe086f`，指定任务分支。本轮只处理[第4步第6轮退回](STEP4-ROUND6.md)的顶部菜单→更新窗链路；按用户要求尽快收尾，不重开172控件、性能或安装矩阵。

结论：已补齐命令接收、菜单关闭/释放、来源决定、ShowProgress前后可见性和前台顺序证据。新复现场证实诊断点击了**已失活、正在关闭的菜单**，并非命令到达后更新窗口显示回退；修正诊断前置条件后的唯一一次定向复测完整通过。原生共3场，2通过、1失败全部保留；不据此把历史失败改为通过，也不宣称四目标完成或可发布。最终结论仍交既定独立复核。

## 归因与最小变更

新增 `UpdateActivationTrace`：只有DEBUG/UPDATE_WINDOW_SMOKE编译及显式`--update-window-smoke`、数据根目录存在`.diagnostic-sandbox`才写入，最多3000条。记录递增序号、单调时钟、进程/线程、固定事件名、HWND存在/可见状态、来源窗口及系统前台/PID；不记录用户内容或凭据。普通Release移除调用，观察器自身异常不改变命令或退出。观测覆盖真实bridge消息、AutomationPeer Invoke前后、实际Click接收、owner入口、ShowProgress来源判定/Activate/完成、隐藏以及菜单Dismiss/Detach。

[失败场trace](evidence/step3-round7/native/ui-step3-r7-trace2-direct-exit/report/activation-trace.jsonl)的关键顺序如下，均为同一次运行：

| 序号 | 实际事件及状态 |
|---|---|
| 304–305 | 诊断主动隐藏更新窗 |
| 306–308 | 菜单CodeActivated时外部客户端仍在前台；随后Deactivated，开始Dismiss，closing此前为false |
| 309 | 旧诊断准备前台，把已关闭中的菜单重新激活 |
| 310–311 | CDP向该菜单输入点击；前台确为菜单，不能据此认定菜单可交互 |
| 312–317 | 关闭动画结束，菜单Detach/Hide；前台回到外部客户端 |

输入后没有`menu.host.message/overlay.choose`、真实更新命令或ShowProgress。对应CSS在`src-ui/src/style.css`的`.dock-menu-popover[data-closing]`明确设置`pointer-events: none`；[超时现场](evidence/step3-round7/native/ui-step3-r7-trace2-direct-exit/report/native-timeout.json)仍是同owner、隐藏、单worker下载72%、Installs0，exit1。由事件顺序与CSS可定位本场为诊断前置竞态，而不是已派发命令的失效来源/显示撤回。外部前台变化本身不构成全部原因；没有本轮trace的旧失败不能倒填这一根因。

仅在诊断顶部入口中新增：250ms进入过渡后、准备前台之前和之后，均要求`AcceptsPageChange && IsShown`，关闭中的菜单直接报前置失败，不重新打开、不重试、不提前写PASS。保留原来的前台、更新窗可见且聚焦断言。未重写命令派发：成功链路显示AutomationPeer Invoke同步进入实际Click，ShowProgress发生在菜单Detach之前，不支持“菜单销毁后才延迟派发”的猜测。

生产`ShowProgress`来源条件、SetForegroundWindow条件、菜单失活关闭规则均未放宽；未增加生产AttachThreadInput或后台抢外部应用焦点。除诊断观测及其只读外层条件外，不改更新会话、任务所有权、信任/安装或React行为。普通Release可能仍保留极少只读guard，不声称零开销。

## 本轮逐场与定向验收

全部使用`Run-UpdateWindowNative.ps1 -SettingsEntry -MainEntry -CoordinatedExit`、新隔离名称和直接客户端入口；[逐场摘要](evidence/step3-round7/native-summary.json)关联原始报告和构建身份。不是三次同字节重复运行，也没有自动重跑筛选成功。

| 运行名称 | 结果 | 实际边界 |
|---|---|---|
| ui-step3-r7-trace-direct-exit | marker＋exit0＋完整终态 | 第一版观测，顶部三次同步命令交接成功；不是最终字节 |
| ui-step3-r7-trace2-direct-exit | 失败，exit1 | 增加host消息观测；顶部第一次点击关闭中DOM，无命令派发，保留失败 |
| ui-step3-r7-final-direct-exit | marker＋exit0＋完整终态 | 加有效前置后唯一一次复测；三次来源均有效，三次Show后可见且前台，之后菜单才释放 |

最终客户端DLL SHA-256：`81AEF6E98C4A289C003464E4C5652D6108CED8725771D2A3D45DA11EB371F341`。见[最终身份](evidence/step3-round7/build/final-identity.json)与[四包指纹](evidence/step3-round7/build/fingerprints.json)。隔离夹具使用真实WinUI HWND、生产React和bridge，但主窗为smokeOnly、更新后端为明确注入的内存替身；不冒称真实更新源或安装验收。

最终[trace](evidence/step3-round7/native/ui-step3-r7-final-direct-exit/report/activation-trace.jsonl)包含六次有效前置检查，三条完整交接分别是：choose312→command314→source317→shown322→detach337；345→347→350→355→370；378→380→383→388→397。三次来源菜单均存在/可见且是前台、transfer=True，Show后同一更新HWND存在/可见且成为前台，释放菜单发生在之后。与[顶部三次记录](evidence/step3-round7/native/ui-step3-r7-final-direct-exit/report/top-activation.json)交叉一致。

前两次Show之后，下轮诊断主动Hide（328/361）早于上一菜单动画Detach（337/370），不能将这两次主动隐藏算产品显示撤回。三次命令到CDP输入返回期间均未撤回且前台为更新窗；本轮没有额外静候稳定显示窗口。收集器首次误断言Show至Detach间不能有任何Hide，因而失败；已按实际脚本边界修正，仅更新校验脚本身份，原始trace/运行结果完全未改，详见[校验更正记录](evidence/step3-round7/verification-attempt1.txt)。这不是新增原生失败或放宽原生可见/前台断言。

| 控件/场景 | 本轮实际结果 |
|---|---|
| 设置更新入口三次、两主窗顶部入口三次 | 同一更新HWND、真实来源转交成功；[设置记录](evidence/step3-round7/native/ui-step3-r7-final-direct-exit/report/settings-activation.json) |
| 50次单实例调用、20次隐藏/恢复、最小化恢复 | 受控下载单worker和真实进度保留 |
| 设置关闭、WM_CLOSE、主窗关闭取消 | 仅隐藏/取消关闭不终止已有受控下载，恢复显示当前进度 |
| 视图异常重载、取消下载、失败重试 | 会话不随视图销毁；取消清理后可重新下载 |
| 隐藏完成、安装取消、明确安装注入拒绝 | ready不会自动安装；取消0次调用；明确确认仅1次注入调用后失败可重试，不执行文件 |
| 待决普通关闭＋双主窗＋更新窗退出取消/确认 | 取消保留两个主窗与worker；确认走生产协调退出及真实Closed终态 |

以上以[最终逐项断言](evidence/step3-round7/native/ui-step3-r7-final-direct-exit/report/result.txt)为准，只是既有定向脚本随整场经过的场景，不等于扩大完整矩阵。

[真实last-main.Closed](evidence/step3-round7/native/ui-step3-r7-final-direct-exit/report/terminal-state.json)：liveMainWindows0、stopped、busy=false、workCompleted=true、activeDownloads0、下载/退休4/4、更新owner释放、Closed且HWND不存在。[进程外WaitForExit](evidence/step3-round7/native/ui-step3-r7-final-direct-exit/exit-observation.json)：自然exit0、clientExited=true、HWND不存在、ownerPID0、terminalValid=true；postCdpContinuationResumed=false说明不能依靠销毁dispatcher后的CDP续体收报告。沿用[第3轮真实Closed取证](STEP3-ROUND3.md)，未提前写PASS。终态Installs1仅为注入后端记录一次调用后抛拒绝，从未执行候选文件。

## 构建、专项与证据核验

- 最终诊断包及标准Release均干净Rebuild成功。[标准身份](evidence/step3-round7/build/standard-identity.json)与现源一致，DLL SHA-256为`3BE11AF202D013C7599AE91CE8A06DCCA18AA4F5AEB4782D9CC758CA53AFA03B`。[排除检查](evidence/step3-round7/standard-check.json)分别扫描ASCII/UTF-8与UTF-16LE：诊断执行类型、trace事件/文件字面量及开发fixture HTML未进入标准布局；空的UpdateActivationTrace类型/方法可以保留，不以类型名缺席作错误要求。字节扫描不等于穷尽IL审计、标准包运行/安装/性能认证。
- [更新专项](evidence/step3-round7/tests/summary.json)46/46、0失败跳过，[TRX](evidence/step3-round7/tests/step3-round7.trx)保留。本次使用`--no-build`复核既有未改测试字节，不声称全套重建或732项/全部UI回归。显式启用两个签名集成夹具，已有dotnet.exe与不同公钥WebView2二进制仅作惰性数据；校验篡改、不同可信公钥拒绝，不执行样本。本轮没有新原生签名字节场，继承[第6轮签名字节原始证据](evidence/step3-round6/native/ui-step3-r6-final-signed/report/signed-fixture.json)的准确边界：它不是产品发布者或真实安装包。
- [收集器](collect-step3-round7.cjs)固定允许列表并拒绝覆盖sealed输入；复核原始复制SHA、全部trace JSON/连续序号/单调时钟、失败顺序及无命令、六前置和三条交接、marker/exit/真实Closed/外部观测、构建身份、标准排除、安全记录及本地链接。15个坏终态变体仅验证校验器拒绝能力，不计额外原生场。复核命令：`node docs/ui-update-workflow/collect-step3-round7.cjs --verify`。
- [安全记录](evidence/step3-round7/safety.json)重核原目录268源码SHA、473状态不变；无本工作树任务客户端残留，未关闭或操作另两用户客户端。历史证据仅记录继承SHA，未重跑要求旧源等于现源的旧校验器，未改写历史失败。

## 明确继承与未验证

用户追加的菜单/九分类图标、侧栏折叠/窄窗适配以及默认1120×760布局已由[前步](STEP2-ROUND6.md)和[第4步第6轮](STEP4-ROUND6.md)交接，本轮保留，不重做界面。WinUI/.NET8/WebView2/React、HeroUI3.2.8及已有有效Pro1.0.1授权不变；没有新增Pro使用。本轮只读仓库内官方Dropdown图标示例，未做新的官网版本核验；沿用[官方参考](evidence/step3-round2/official-references.json)与原覆盖/未覆盖边界。

本轮没有同字节启动器完整配对；历史启动器失败、旧缺报告、0xc0000374/MRM失败及CPU超门槛保持原样。新直启成功不覆盖这些失败。原生150%DPI、47.38GiB可比机器，非16GB实机；没有新标准Release同条件性能前后长测、稳定回收后/循环资源、真实输入到可见帧、真实游戏空闲或更新各阶段资源数据。本轮诊断写文件会增加观测开销，不证明观测无扰动；前步单样本状态不同不可据此宣称性能改善/达标，旧数据只对应各自旧字节。

完整172控件/业务实例、全键盘/系统减少动效、100/125/200%DPI与多屏、百轮生命周期及真实空闲仍未补齐。缺产品发布者可信非生产安装包与可恢复目标，真实安装/UAC/占用/迁移/回滚/重启和证书生命周期仍未验；既有源白名单、SHA-256、WinTrust/同SPKI、撤销及安装保护未改。WindowsAppSDK支持周期风险仍交独立复核。

没有购买、导证书、执行候选包、安装生产更新、上传、推送、发布、合并或覆盖原目录。版本仍1.0.4测试布局，不是未来1.0.5发行包；现代Splash及独立复核后的安全合并仍为后续事项，本步不越步实施。没有文档以外用户发行产物，deliverables不填。此报告仅申报本步骤“独立窗口可验证”，不宣称全部任务结束或四目标完成。
