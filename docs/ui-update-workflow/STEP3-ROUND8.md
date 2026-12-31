# 第3步第8轮：按意图加载后的更新窗口交接

日期：2026-12-09（Asia/Singapore）。起点 `1b3054cfd7c1aac54a415d38a09f3ba5f43ae098`，指定任务分支。本轮承接[第2步第7轮](STEP2-ROUND7.md)移除无用户意图的设置/终端启动预热；没有新增更新逻辑返修要求。按用户尽快收尾、缩减范围的要求，只做现源诊断构建及一场定向直启，**不改产品源码、不重跑全矩阵或性能长测**。

结论：当前源码构建的独立更新窗可验证；唯一一场定向运行完整通过，无失败后重试或择优删除。只申报本步骤，不代表四项目标全部完成、启动器配对或1.0.5可发布；最终结论仍交既定独立复核。

## 本轮实际工作和边界

核对前步差异：产品改动仅为`App.StartAsync`移除设置/终端启动预热、删除两个对应入口，并更新隔离启动断言；设置悬停/键盘意图准备、点击、终端展开加载不变。更新会话、单实例owner、来源安全、隐藏/关闭/取消/退出及信任安装门禁未改。本轮没有需要再次实现的更新功能，保留[第7轮修正](STEP3-ROUND7.md)及所有历史失败。

通过已有构建器对当前源进行干净Release诊断Rebuild，隔离包`artifacts/ui-step3-r8-fixture`；未签名、未打安装器或发布。客户端DLL SHA-256：`D354B68E9D49E4AF356166B9D3E8545533F7A590C0EB91A27A8127EA68A9914D`，见[身份](evidence/step3-round8/build/fixture-identity.json)和[关键文件指纹](evidence/step3-round8/build/fingerprints.json)。

唯一原生运行：

```powershell
powershell -NoProfile -File docs/ui-update-workflow/Run-UpdateWindowNative.ps1 -Name ui-step3-r8-direct-exit -BinaryDirectory artifacts/ui-step3-r8-fixture -SettingsEntry -MainEntry -CoordinatedExit
```

此诊断分支在`App.OnLaunched`直接进入UpdateWindowSmoke，**绕过常规StartAsync启动编排**；它证明当前编译字节中的真实WinUI/WebView2、生产React和bridge更新路径，不是本轮新的常规启动性能/绘制认证。主窗为smokeOnly，下载/安装为显式注入内存后端；不会下载或执行生产更新。正常启动按意图策略仅继承前步实际证据，不冒称本场也验证了它。

## 定向逐项实际结果

[原始断言](evidence/step3-round8/native/report/result.txt)、[608行事件trace](evidence/step3-round8/native/report/activation-trace.jsonl)、[启动退出码](evidence/step3-round8/native/launch-result.json)是本轮验收入口，marker为UPDATE_WINDOW_PASSED、自然exit0。

| 场景 | 本轮结果与边界 |
|---|---|
| 设置入口三次、两主窗顶部入口三次 | 同一更新HWND12389494；[设置](evidence/step3-round8/native/report/settings-activation.json)和[顶部](evidence/step3-round8/native/report/top-activation.json)的来源转交均成功 |
| 顶部菜单有效性和命令交接 | 六前置均interactive且显示/前台；三次命令收到时source存在、可见且前台，transfer=True，Show后可见且前台，菜单随后Detach；不放宽来源检查 |
| 单实例50次、隐藏恢复20次、最小化恢复 | 同owner、单worker和当前受控进度保留；不宣称50次完整原生生命周期 |
| 关闭设置、WM_CLOSE/隐藏、取消主窗关闭 | 隐藏/取消关闭不取消后台任务，恢复显示会话进度；取消下载是独立操作 |
| 视图异常恢复、取消、下载失败重试 | 受控会话继续或按明确取消停止，可重新下载；非生产网络故障认证 |
| 隐藏完成、安装取消、明确安装注入拒绝 | 隐藏完成到ready不自动安装；安装取消0次调用；明确确认仅1次注入调用后抛拒绝、可重试，不执行文件 |
| 待决普通关闭＋双主窗退出取消/确认 | 取消保留两个owner和下载；确认后真实last-main.Closed和外部观察证明协调停止并退出 |

沿用第7轮“关闭中菜单直接报前置失败、无自动重试”的诊断条件。trace同时保留Show后下一轮脚本主动Hide的记录，不把它算作产品显示撤回，也不声称额外静候稳定显示或物理输入到可见帧时延。

[真实Closed终态](evidence/step3-round8/native/report/terminal-state.json)：主窗0、stopped、busy=false、workCompleted=true、activeDownloads0、下载/退休4/4、更新owner释放、Closed且HWND不存在。[进程外WaitForExit](evidence/step3-round8/native/exit-observation.json)：clientExited=true、exit0、HWND无效且ownerPID0、terminalValid=true，postCdpContinuationResumed=false。不是用exit0替代终态；沿用真实Closed报告，不依赖销毁dispatcher后的CDP异步续体。Installs1仅指被拒绝的注入调用，不是安装成功。

## 证据复核和继承

[收集器](collect-step3-round8.cjs)仅复制允许列表，拒绝覆盖sealed输入；校验原始复制SHA、两个构建身份与现源、关键加载文件指纹、所有JSON、trace连续序号/单调时钟、六前置/三条同步交接、marker/真实Closed/进程外终态、原目录保护及本地链接。复核：`node docs/ui-update-workflow/collect-step3-round8.cjs --verify`。

[标准身份](evidence/step3-round8/build/standard-identity.json)沿用前步已建、已短测的标准包`artifacts/ui-step3-step2-r7-standard`，SHA-256仍为`4FAA9A2386E2B9A89AE81E0CDB73F573377D13BCBE29851364183827C0B9DC0E`，全部记录源SHA与现源一致。[双编码排除检查](evidence/step3-round8/standard-check.json)复核ASCII/UTF-8与UTF-16LE中诊断执行类型、trace字面量及fixture HTML缺席；允许空trace类型保留。这不是本轮新标准重建/运行、穷尽IL或零开销认证。

没有新单元测试或组件回归；前步13/13启动/设置/终端定点测试、第7轮46/46更新专项及第6轮惰性签名字节原生证据均只按原边界继承，不称本轮重跑。前步短测准确前包/控制包/候选包Private中位679.85/837.70/574.43MiB、单核CPU2.09285/2.22575/2.48042%仅属前步各一次30秒及各自字节；本轮未测性能，不据此放行原3×30秒/300秒门槛或改写历史CPU/内存超预算。详见[前步原始计算](evidence/step2-round7/performance.json)。

旧第7轮启动器场被外部前台切换中断，仍为整场未通过、后续未验证；**本轮没有新启动器或同字节完整配对**，直启成功不能覆盖旧失败。历史缺报告、0xc0000374/MRM、菜单前置和性能失败全部保留。没有操作外部客户端或用焦点重试筛选成功。

环境仍47.38GiB可比机器非16GB、固定WebView2 159.0.4402.43、原生150%DPI。完整172控件/业务实例、全键盘/系统减少动效、全DPI/多屏、百轮生命周期、稳定回收及更新各阶段资源、真实游戏空闲和可见帧尾延迟未补齐。缺产品发布者可信非生产安装包及可恢复目标，真实安装/UAC/占用/迁移/回滚/重启仍未验；SHA-256、WinTrust/同SPKI、撤销及源白名单门禁未改。

沿用WinUI/.NET8/WebView2/React、HeroUI3.2.8与已有授权Pro1.0.1。本轮只读本地官方Dropdown图标示例，无新组件/Pro使用或线上版本核验，沿用[官方参考与覆盖边界](evidence/step3-round2/official-references.json)。网页源码未改，不将前步浏览器检查冒称本轮重跑；已交接的菜单/九分类图标、侧栏折叠/窄窗和1120×760默认布局均保留。

[安全记录](evidence/step3-round8/safety.json)：原目录268源码SHA、473条状态不变，无本工作树任务客户端残留，本轮产品源码差异0。未购买、导证书、执行候选文件、安装生产更新、覆盖原目录、上传、推送、发布、合并或改版本；仍1.0.4测试布局，不是1.0.5发行包。现代Splash、WindowsAppSDK支持风险与独立复核后的安全合并仍留既定后续。无文档以外用户发行产物，deliverables不填。
