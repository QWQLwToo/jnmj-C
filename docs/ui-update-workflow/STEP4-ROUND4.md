# 第4步第4轮：用户缩减后的基础验收

日期：2026-12-08（Asia/Singapore）。起点 `a773d10`，指定任务分支。

## 范围与结论

用户在本轮明确要求“大砍”测试范围以节省 token，改为确保基础功能。按此调整：基础组件冒烟 **5/5通过、0页面脚本异常**；已有真实原生成功场补充基础更新流程证据。该结论仅为“缩减后的基础组件范围已验证”，不等于原172控件/1376组合全部通过、四项目标全部完成或批准发布。

本步报告结论为 **界面需要修复**：实际应用百轮开关后的自然缓存回收断言仍失败，原生入口另有未解决的状态/焦点超时。缩减范围不把已发生的失败变成通过。交回顶部与设置实施阶段时，只需针对下述已知失败定位并复测，不要求重新展开完整矩阵；最终结论仍由既定独立审查给出。

用户随后说明原目录 `E:\Desktop\jinnangmiaoji\jinnangmiaoji_dev` 将作为 **1.0.5正式版本**。这是版本目标；本轮实际测试布局仍为1.0.4，未修改版本、未同步覆盖原目录、未生成或发布1.0.5安装器，不能把这些证据称为1.0.5最终发行包验收。

[逐场基础清单](step4-round4-basic-acceptance.csv)、[范围变更](evidence/step4-round4/scope.json)、[计数](evidence/step4-round4/counts.json)是本轮交接入口。原[完整控件清单](step4-supplement-acceptance.csv)与[1376公共场景缺口](step4-supplement-profile-gaps.csv)保留，不把未测项批量改成通过。

## 已执行的基础验证

- 生产React＋明确内存宿主的五组短测：顶部标签切换/设置入口；设置开关/分类/搜索键盘焦点；保存失败重试/确认取消；更新检查下载/隐藏恢复/取消重试；安装确认取消无副作用/明确退出。见[最终结果](evidence/step4-round4/browser/final.json)。首跑误用更新窗的“关闭窗口”选择器，3通过2探针超时；改为实际“隐藏更新窗口”后全过，[首跑记录](evidence/step4-round4/browser/first-attempt.json)不删除。
- 用户缩减范围之前，当前Release诊断包九场原生矩阵已执行：4完整通过、5未通过；另首场启动器生命周期未通过。成功场含真实设置/顶部入口复用同HWND与单worker、20次隐藏恢复、渲染故障重载、取消/失败重试、安装确认取消、最后主窗Closed及进程外exit0。失败场不由成功覆盖，见[原生逐场汇总](evidence/step4-round4/native-summary.json)。
- 当前受控可信字节场通过：微软签名dotnet.exe仅作惰性数据，真实生产HTTP处理/下载器/SHA256/WinVerifyTrust/同SPKI校验；隐藏字节8192→16384、恢复真实进度、取消清理、重试至167208字节ready，Installs=0。它不是产品发布者或实际产品安装包，未执行。[原始记录](evidence/step4-round4/native/ui-step3-step4-r4-matrix1-signed/report/signed-fixture.json)。
- 用户缩减时已在跑的更新阶段采样自然结束、exit0；只有外层扩展编排器在核实PID和命令后停止，未杀更新任务，没有继续排队的额外原生场。Kettu浏览器实际打开顶部、设置和ready更新页，均200，[观察记录](evidence/step4-round4/browser-observation.json)。

## 失败与本轮不再扩测的边界

- 当前三窗菜单场在主窗首条路径记录：单Escape确实关闭、原XAML按钮逻辑焦点恢复，但前台变为Firefox，整场失败；不能当焦点通过，也不能仅据此前台变化认定产品崩溃。未取得完整18路径复测。
- 百轮开关已执行100循环，第二组自然60秒后仍触发 `Natural 60s recovery retained cached surfaces`。这是实测失败，不能因用户缩减范围写成通过；尚未进一步定位具体保留对象。长期缓存释放/资源回稳不纳入本轮基础放行结论，提交独立审查明确评估这个已知问题。
- 设置/顶部原生入口有多场15秒状态/前台超时；旧场没有足够即时现场信息，不能统一归因外部操作或断言根因已消除。本轮只新增完全受诊断宏保护的失败现场采集，不改产品聚焦逻辑、不降低原断言。
- 不再追加全矩阵、全量单元、全DPI/多屏/系统减少动效、每个业务实例、原生逐控件20样本尾延迟、真实游戏5分钟空闲或新标准Release前后性能长测；它们为未验证/延期，而非通过。
- 无产品发布者可信非生产安装包及明确可恢复覆盖目标，未做实际安装、UAC、文件占用、迁移、回滚或重启。完整性与签名门禁原样保留，不购买授权、不导入证书、不上传/发布/安装生产更新。

## 性能与参考

机器仍为47.38GiB可比环境，**不是16GB实机**。本轮采集了Debug实际进程组阶段样本（约1秒、实际时间间隔、无GC/Trim），各阶段Private/WS/CPU汇总在原生汇总的`phases`，原始样本同目录；它们不是新标准包前后比较。用户运行的任务外客户端未动、未计入任务进程组，其系统负载是不可控环境限制。

此前[第2步返修前后资源数据](evidence/step2-round4/lifecycle-comparison.json)、[第3轮标准Release前后数据](evidence/step4-round3/performance.json)保留其对应版本，不冒称本轮新代码或未来1.0.5达标。既有失败门槛不放宽、不删除。

沿用WinUI/.NET8/WebView2/React、HeroUI3.2.8与用户已授权Pro1.0.1。官方示例、已用/未用覆盖边界沿用[官方参考记录](evidence/step2-round4/official-references.json)和[更新参考](evidence/step3-round2/official-references.json)；本轮依AGENTS重读本地Toolbar和ProgressBar indeterminate示例，无新Pro使用或授权购买，不声称新官网核验。

## 保护与复现

[安全记录](evidence/step4-round4/safety.json)重算原目录268源码哈希与473条Git状态；原目录不变，无任务诊断客户端残留。5189基础预览用于复核，不是发行产物；未动其他用户客户端或旧预览。

[输入与复制SHA](evidence/step4-round4/inputs.json)、[构建身份](evidence/step4-round4/builds.json)保留原始成功与失败，只允许列表收集，不提交Payload、账号、profile、私钥、二进制或dump。复核入口：

```powershell
node docs/ui-update-workflow/verify-step4-basic.cjs
```

本轮没有发行安装器等文档以外交付物；无deliverables。最终结论由独立审查给出，尤其不得将缩减基础范围与完整1.0.5发布验收混同。
