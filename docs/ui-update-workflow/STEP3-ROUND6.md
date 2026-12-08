# 第3步第6轮：更新入口来源修复与定向收尾

日期：2026-12-09（Asia/Singapore）。起点 `5594ca4fd263841fd93af8fc7fe132bde1f6c612`，指定任务分支。本轮承接[顶部/设置第6轮](STEP2-ROUND6.md)的默认尺寸、侧栏重复Logo移除、缓存租约及设置入口焦点修复，不重复实施。按用户要求尽快收尾，不重开完整测试矩阵，不提前修改Splash、合并原目录、改版或发布。

结论：本轮修复了顶部更新命令传错激活来源的问题。最终诊断包直启普通关闭整场通过，真实最后主窗Closed和进程外退出证据齐全；**启动器两次均未通过，显式退出场未走到终态**。本轮原生共7场：2通过、5失败；不能宣称当前同包直启/启动器完整配对通过、四项目标完成或可发布。最终结论仍交既定独立复核。

## 最小实现与归因边界

顶部HeroUI菜单是独立tool HWND。原命令传主窗 `this`，而点击时系统前台实际是菜单HWND，无法满足前步新增的“调用来源确实在前台才转交”条件。本轮向菜单宿主增加只读 `ActivationSource`，更新命令在实际菜单显示时传该窗口，否则仍传主窗。没有放宽 `ShowProgress` 的来源检查、没有生产 `AttachThreadInput`、强行抢外部应用焦点或后台重试。

诊断新增逐次[顶部激活记录](evidence/step3-round6/native/ui-step3-r6-final-direct/report/top-activation.json)：最终直启三次均为 menu HWND → 同一update HWND；来自两主窗的命令仍复用同一个下载worker。CDP输入本身不会建立系统前台，因此在点击**之前**准备实际弹窗并断言它是前台；点击之后不再强制焦点，也不放宽原来的“可见且为前台”断言。这是诊断前置修正，不计作额外产品能力。

开始时的旧包直启失败和第一次修复Debug包失败均保留。后者前两次真实顶部转交成功，但第三次点击前已经是另一个客户端的HWND，随后超时现场为QQ。最终启动器失败的超时现场也是外部客户端；显式退出场虽有点击前菜单前台记录，点击后仍停在菜单HWND，之后更新窗隐藏。**不能仅凭外部应用在前台便认定全部根因，也不能把这些场改为通过。** 本轮未操控、关闭或抢占那些用户应用；一次启动器复测后停止前台重跑。

## 逐场实际结果

[原生逐场摘要](evidence/step3-round6/native-summary.json)附原始报告、失败现场、入口记录与退出观测；不同字节不互相覆盖。

| 场景（artifacts中的名称） | 结果 | 实际边界 |
|---|---|---|
| ui-step3-r6-direct | 失败，exit1 | 起点Debug包；设置三次和顶部第一次恢复成功，第二次顶部恢复超时；同窗可见、单worker、72%，前台为另一客户端；无完整终态 |
| ui-step3-r6-fixed-direct | 失败，exit1 | 来源修复Debug包；顶部前两次成功，第三次输入前已经非菜单前台；无完整终态 |
| ui-step3-r6-final-direct | 通过（限本场断言），exit0 | 最终Release诊断包；设置三次/两主窗顶部三次、50次单实例调用、20次隐藏恢复、最小化恢复、视图故障重载、取消/失败重试、安装取消/注入拒绝、普通关闭完整终态 |
| ui-step3-r6-final-launcher | 失败，exit1 | 同一最终包启动器；设置第三次恢复超时，同窗可见、单worker、68%，前台为另一客户端；未到顶部及终态 |
| ui-step3-r6-final-exit | 失败，exit1 | 同一最终包启动器；设置三次成功，但顶部第一次恢复超时；未到显式退出确认及终态，不能声称该退出路径通过 |
| ui-step3-r6-final-launcher-repeat | 失败，exit1 | 同一最终包一次有界复测；设置第二次超时，同窗可见、单worker继续；原失败保留 |
| ui-step3-r6-final-signed | 通过（惰性数据），exit0 | 同一最终包；生产下载/哈希/WinTrust/同SPKI门禁，Installs=0，不执行样本 |

最终诊断客户端DLL SHA-256：`F6096FA6EBE9E4192266B811BED0A688F5DCF64397C6272F92589D95DF75C796`，见[构建身份](evidence/step3-round6/build/final-identity.json)及[关键加载文件指纹](evidence/step3-round6/build/fingerprints.json)。普通直启的[真实Closed](evidence/step3-round6/native/ui-step3-r6-final-direct/report/terminal-state.json)记录：stopped、busy=false、workCompleted=true、activeDownloads=0、4/4 worker退役、update owner释放/Closed/HWND不存在；[外部WaitForExit](evidence/step3-round6/native/ui-step3-r6-final-direct/exit-observation.json)确认自然exit0、客户端已退、HWND不存在、ownerPID=0。本场Installs=1只表示注入后端记录一次安装调用后抛出拒绝；从未启动可执行文件。

最终[签名字节场](evidence/step3-round6/native/ui-step3-r6-final-signed/report/signed-fixture.json)使用已有微软dotnet.exe作惰性数据：隐藏期间8192→16384字节，恢复至少9%，取消后partial清理，重试至167208字节ready；Downloads=2、Installs=0。不是产品发布者、真实安装包、真实公网可用性或安装认证。

隐藏按钮、关闭/Alt+F4仍仅隐藏且继续已开始的更新；取消下载停止并清理；真正退出/最后主窗关闭协调停止worker；安装仍需单独确认及既有安全门禁。没有改更新会话、任务所有权、源白名单、SHA-256、签名/SPKI、撤销策略、权限或安装器。[第3轮退出观察修复](STEP3-ROUND3.md)继续沿用；本轮不提前写PASS，也不改写历史缺报告、0xc0000374/MRM、CPU超门槛与[第5轮原生失败](STEP3-ROUND5.md)。

## 构建、专项和网页检查

- 最终Release诊断包与标准Release均干净Rebuild成功。标准DLL SHA-256为 `762581F12D76959C17496BDAED2CB33B2833A1564CBF287521C2821F5996B919`；[排除检查](evidence/step3-round6/standard-check.json)确认诊断类型名和开发fixture HTML未进入标准布局。名称扫描非穷尽IL认证；未启动标准包做性能或安装验收。解包布局不是发行安装器。
- [更新专项](evidence/step3-round6/tests/summary.json)最终46/46、0失败/跳过，显式启用两项可信签名数据集成测试，覆盖不同可信公钥与篡改拒绝。第一次将测试构建与共享输出的标准Rebuild并行，出现CS2001生成editorconfig缺失及CS0006 Common引用缺失，未执行测试；[终端原文](evidence/step3-round6/tests/build-attempt1-terminal.txt)保留。这是本轮调度不当；与重建清理竞态相符但未取得细粒度跟踪证明。标准构建结束后顺序复测成功，未修改断言或无关源码掩盖失败。
- 产品React未改，本轮没有新增组件回归；前步结果仅作继承证据。Kettu浏览器实际打开已有5189隔离更新页，HTTP200；[观察](evidence/step3-round6/browser-observation.json)仅证明页面及隐藏/退出说明可见。该未配置的开发页停在“正在连接”，不冒称可操作更新流程通过，更不能替代WinUI焦点集成验证。
- [收集/校验脚本](collect-step3-round6.cjs)固定输入SHA、复制文件SHA、同包身份、逐场marker/exit/Closed/外部观测、签名场字节、原目录保护及文档链接；15种坏终态变体仅检查校验器拒绝能力，不算额外原生测试。复核命令：`node docs/ui-update-workflow/collect-step3-round6.cjs --verify`。校验器成功不等于7场全部通过。

## 安全、性能与后续边界

[安全记录](evidence/step3-round6/safety.json)重核原目录268源码哈希和473状态；无差异、无本工作树诊断客户端残留。不覆盖原目录、不操作外部客户端、不导证书、不购买授权、不执行候选更新、不安装生产更新、不上传/推送/发布。沿用WinUI/.NET8/WebView2/React、HeroUI3.2.8和已授权Pro1.0.1；本轮无新网页组件或Pro用法，已读仓库官方Dropdown图标/Toolbar示例，不声称官网最新版本核验，既有[官方更新参考](evidence/step3-round2/official-references.json)及覆盖边界不变。

47.38GiB可比机，**非16GB实机**，原生150%DPI。本轮无新标准Release同条件前后性能、原生可见帧尾延迟、真实游戏空闲或各更新阶段资源数据；旧数据只对应各自旧字节。完整172控件/业务实例、全键盘/系统减少动效、全DPI/多屏、共享18菜单路径及百轮生命周期未补齐。[第4步第5轮](STEP4-ROUND5.md)及后续独立复核仍须据此限定结论。

当前同包启动器终态配对与显式退出仍缺。缺产品发布者可信非生产安装包及可恢复目标，真实安装/UAC/文件占用/迁移/回滚/重启与证书生命周期未验。WindowsAppSDK支持线风险保留给独立复核。用户要求的现代化Splash及独立复核后安全合并仍为后续事项，不在此提前实施。版本仍为1.0.4测试布局，没有1.0.5安装器或用户发行产物，deliverables为空。
