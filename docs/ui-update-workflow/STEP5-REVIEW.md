# 独立复核：阶段基础验收成立，四项目标尚未验齐

日期：2026-12-09（Asia/Singapore）。审查对象为指定分支提交 `7de3c8a6a33a641d59719cf83247a6b1b8e4ccc5`，包含第2步第7轮、第3步第8轮和第4步第8轮。结论：**验收证据需补全**，退回“逐项复测交互和性能”。不选择“四项目标通过验收”。

用户缩减后的基础范围有明确成功证据，可以保留其阶段结论；它没有豁免原四项目标的缺口。原工作流的完成条件仍要求全部验收达到，且明确规定缺关键环境、许可或证据不能宣称完成。此次退回主要针对完整验收证据，并非认定已通过的基础交互又失败，也不要求下一步自行重开用户已叫停的长测。若本阶段只保留缩减范围，下一步应明确交付边界和阻塞条件，不能以改标签或重复同一冒烟获得完整通过。

本步只读复核产品与既有记录，新增本报告及[独立校验器](review-step5.cjs)、[校验结果](evidence/step5-review/validation.json)、[官方抓取记录](evidence/step5-review/official-check.json)。没有修改实现、重建产品、重跑桌面输入、执行安装器或新增性能采样。下文“核实”指独立检查已有原始材料，不能理解成本步重新实施了那些测试。

## 四项目标的判定

| 目标 | 独立判定 | 支持材料与边界 |
|---|---|---|
| ① 技术栈、公开/Pro选型及授权 | 核实已交付部分成立 | WinUI/.NET8/WebView2/React，HeroUI react/styles 3.2.8，已有授权 Pro1.0.1；官方案例、实际导入、当地版本声明与覆盖边界相符。不能将库的可访问性能力当作本产品全部交互已验收。 |
| ② 顶部/设置全部交互与资源 | 部分通过，完整目标未通过 | 有切换、保存失败、焦点及按意图加载的限定证据；当前短测有改善。全键盘/系统减少动效/多DPI/逐业务实例与完整性能门槛仍缺。 |
| ③ 逐控件、逐场景实际验收 | 未达到完整要求 | 初始172项逻辑清单、历史1376场景模板与最新24条基础组不是相同粒度；未形成当前构建逐实例完整结案表。最新清单自身保留4条未验证。 |
| ④ 独立单实例更新窗口 | 生命周期基础通过，完整目标未通过 | 同字节直启/启动器有完整终态；隐藏、恢复、取消、重试、视图恢复等成立。真实产品发布者可信非生产包、ZIP正路径、安装/UAC/占用/迁移/回滚/重启仍缺，不能用替身或微软惰性样本代替。 |

依据：[第2步交接](STEP2-ROUND7.md)、[第3步交接](STEP3-ROUND8.md)、[第4步交接](STEP4-ROUND8.md)、[最新24条验收](step4-round8-acceptance.csv)、[原范围及门槛](README.md)、[原172项](acceptance.csv)、[历史场景缺口](step2-round2-profile-gaps.csv)。历史清单保留的是当时状态；本报告不将其旧失败直接认作当前构建仍失败，也不把最新组通过反填成172项全通过。

## 已核实的通过项

### 组件与已有授权

`src-ui/package.json` 与本地包分别核实 HeroUI React/styles 3.2.8、Pro1.0.1；React/DOM19.3.1、React Aria Components1.23.0、motion15.0.1。Shell为 `net8.0-windows10.0.19041.0`，WebView2 SDK1.0.3537.50，Windows App SDK现为 **1.7.260224002**；初始报告的1.6是历史基准，不是当前版本。

[授权记录](evidence/authorization.json)有用户明确确认有效Pro授权。登录状态本身不证明席位；本步沿用用户确认，没有重新读取认证配置、索取密钥或购买授权。Pro1.0.1声明接受HeroUI>=3.2.8及React>=19，所用Navbar height/position/shouldBlockScroll、Sidebar reduceMotion、Segment selectedKey等在安装版本声明中存在。

代码实际使用：WindowDock的Pro Navbar、Settings的Sidebar/Segment/ItemCard/EmptyState，以及IconButton的PressableFeedback；公开组件用于Toolbar/Button/Tooltip/Tabs/Dropdown、SearchField/NumberField/Switch和更新页Select/ProgressBar/Modal/Card/Chip。对照[原选型表](STEP2.md)及[官方参考索引](evidence/official-references.json)，不存在本步新增未获许可Pro模板的迹象。

已读本地官方设计原则、Switch受控示例、Modal受控示例、Animation说明及已安装Pro类型声明。固定版本来源为HeroUI GitHub `v3.2.8`；HeroUI Pro网页为滚动文档，没有1.0.1固定快照，本地声明交叉核对不能扩展为所有网页示例兼容。本次直接HTTPS抓取的结果单独记录，不把HTTP200等同于逐API兼容认证。库不覆盖WinUI命中区、跨窗焦点、设置持久化、异步任务、可信包校验或安装事务。

### 顶部、设置与更新会话

独立检查 `App.xaml.cs`、`MainWindow.HeroUI.cs`、`SettingsWindow.HeroUI.cs`、`IconButton.tsx`、`Settings.tsx`、`NodeView.tsx`、`Tabs.tsx`、`bridge.ts` 与相关差异，按意图加载与交接一致：启动保留主窗及菜单，设置由悬停/键盘意图准备，终端首次展开加载，隐藏设置仍按20秒租约自然回收。对话框ID、操作门、过期消息拒绝、受控输入与减少动效处理均能在代码中定位。但这些实现检查不是全部物理输入场景的运行证据。

`ClientUpdateWindows`持有进程级唯一owner和会话；`ClientUpdateWindow.HideProgress`只隐藏，不停止会话；显示时读取当前snapshot。`ClientUpdateSession`以锁、reservation和revision阻止重复worker及旧命令覆盖。进度包含真实字节数/总量，未知大小不虚构百分比；下载完成只到ready。应用退出经StopAsync等待任务，再关闭owner；最后主窗关闭提示与显式退出路径不同。

[直启与启动器原始记录](evidence/step4-round8/native-summary.json)使用相同诊断DLL `D354B68E9D49E4AF356166B9D3E8545533F7A590C0EB91A27A8127EA68A9914D`。直启继承自前步，启动器为第4步新增；不是本步新跑两场，也不是同时统计重复试验。两条路径的608行trace各有6个有效前置与3条命令显示链。50次owner复用、20次隐藏恢复、最小化、设置关闭、WM_CLOSE、视图故障重载、取消/失败重试、隐藏完成不自动安装及退出取消/确认的断言可追溯。

不只依赖PASS/exit0：[真实Closed终态](evidence/step4-round8/native/launcher/report/terminal-state.json)记录主窗0、stopped、busy=false、workCompleted=true、activeDownloads0、download/retired4/4、owner释放及HWND销毁；[进程外观察](evidence/step4-round8/native/launcher/exit-observation.json)确认自然exit0、clientExited、HWND不存在且ownerPID0。`Installs=1`是注入安装调用后拒绝，**不是执行了文件或安装成功**。50次复用/20次隐藏也不是50次完整进程生命周期。

诊断入口绕过常规StartAsync且主窗为smokeOnly；不能据此认证真实游戏/账号/插件事务或正常启动全部编排。标准包启动的 `optionalSettingsAbsentAtHandoff=true` 有另行记录；前步意图路径和13/13定点TRX只按原边界继承。46/46更新专项TRX也已读取，属于历史运行，没有冒称本步新跑。

### 信任与完整性保护

已读 `GitHubUpdateService`、`OverwriteUpdater`、`UpdatePackageTrust`、`ReleasePackage`、`InstallPayloadPolicy`及对应测试。GitHub资产digest映射到SHA-256；缺失/格式错误先拒绝下载。下载源HTTPS主机限制、重定向/大小/长度/超时及partial清理仍在。安装前重新验证哈希与发布者；WinVerifyTrust策略及与当前可信客户端SPKI比较没有为夹具放宽。ZIP要求安全文件策略和完整清单；当前安装无可信签名时失败关闭。

已有[惰性签名字节证据](evidence/step3-round6/native/ui-step3-r6-final-signed/report/signed-fixture.json)确实将微软已签名文件当作数据，通过内存HTTP与实际信任门禁达到ready，Installs0。它证明该夹具的字节/信任路径，不证明锦囊妙计发布者包、真实官方网络或实际安装。不同发布者和篡改测试也不能替代证书轮换、失效、撤销缓存不可用等全部组合。

## 性能的独立重算与限制

已运行第4步只读 `collect-step4-round8.cjs --verify`：18输入SHA、36原始复制、所列构建源身份、同字节路径、19本地链接和摘要重算通过。另用本步独立校验器从原始samples重新计算，没有调用其统计函数或用摘要数值代替样本。标准DLL `4FAA9A2386E2B9A89AE81E0CDB73F573377D13BCBE29851364183827C0B9DC0E`及前包指纹与现存包核对；产品源码相对审查提交零差异。

| 指标 | bf493f3准确前包 | 当前标准包 |
|---|---:|---:|
| 进程组Private中位 MiB | 735.10 | 542.24 |
| 进程组WS中位 MiB | 1066.79 | 871.06 |
| 单核CPU占比 % | 2.8197 | 2.1143 |
| GPU进程Private中位 MiB | 280.37 | 166.79 |
| renderer数量中位 | 5 | 3 |
| WM_NULL p95 ms | 0.9140 | 0.2425 |
| 启动ms，各1样本 | 740 | 742 |

Private差−192.859375MiB，−26.2359%，原参考预算公式max(30MiB,前包5%)=36.7548828125MiB；单场参考预算内。没有改统计范围、强制GC/Trim或关闭GPU。

口径为启动后>=10秒至最后采样减2秒；前27个/后26个样本，分别保留17/16个；CPU按实际单调区间加权，p95用nearest-rank。统计应用客户端、观察到的子进程及存活launcher，WS可能重复计共享页。机器47.3794GiB，**可比环境而非16GB实机**；固定WebView159.0.4402.43、GPU、单tab、无脚本、新数据与受控心跳。运行顺序及无并发构建/原生输入有记录；系统外部负载未受控，电源方案仅事后观察。

该结果支持本次短测改善，不支持稳定/真实游戏空闲认证。当前候选没有完成原3×30秒/300秒要求，未测冷/暖设置及顶部操作每项至少20次输入到可见帧的p95/最大值；WM_NULL只测消息泵，不能替代它们。原CPU/内存超限、缺报告与崩溃记录仍保留，不以本次成功抹除历史风险。`originalPerformanceGateAccepted=false`是正确边界。

## 退回项与残余风险

| 编号 | 缺口与下一步要求 | 不能据此提升为通过 |
|---|---|---|
| E1 | 为当前构建建立172逻辑ID→动态控件实例→适用R01–R08场景→原始证据的统一索引。逐项给结果/未验证原因，补键盘、焦点、减少动效、缩放/多屏、快速反向/重复操作及故障恢复。尊重用户缩减范围，未获环境或阶段不做的继续列阻塞。 | 5组浏览器基础测试、24条聚合清单、150%DPI单场或旧全局通过标签。 |
| E2 | 完整放行前补当前标准包同条件三轮与至少300秒空闲、更新打开/隐藏/下载各阶段资源、循环后回稳，以及真实输入到可见帧证据；对外部负载/电源/尺寸/DPI/前后台保留可比性记录。 | 各一次30秒、旧候选的长测、WM_NULL或浏览器双rAF。16GB未做须继续明确，不得冒称16GB认证。 |
| E3 | 缺产品发布者可信非生产安装包及可恢复目标。具备前提后验证实际安装器/便携ZIP、UAC拒绝与成功、文件占用、迁移/失败恢复、重启和重复调用。前提未到则记录阻塞，禁止改信任策略或安装生产更新。 | 微软签名惰性样本、安装替身调用被拒绝、安装确认取消。 |
| R1 | 当前Windows App SDK1.7处于停止支持状态，后续正式版本需作支持线取舍并重测。本次现行微软表为1.7/1.7.260224002/Out of Support，结束日期 **2026-03-18**；旧[抓取摘要](evidence/step2-round2/official-fix.json)写2026-05-27，不应继续当作现行日期。 | MRM定向修复或标准构建成功不能等于受支持发行。旧摘要保持历史，日期校正在本报告及本步官方记录中明确。 |
| R2 | ready后切渠道/重新检查/退出只清会话路径，backend无统一成功staging回收；每进程GUID目录可能留下下载包及解压内容。该旧缺口也见[第3步第2轮](STEP3-ROUND2.md)。需要受限于本应用所属目录的清理策略/取证，不能清用户目录或正在安装的源文件。 | activeDownloads0/worker退休仅说明后台任务结束，不说明磁盘暂存已清空。 |
| R3 | 真实安装尚未执行；ZIP覆盖脚本没有可见的事务式备份/自动回滚，安装进程启动后取消、提权/占用与崩溃恢复边界仍需审查。 | 签名/哈希校验只能证明检查时的输入条件，不证明安装全过程成功或失败可恢复。 |

没有发现足以把当前已通过基础场景直接改判失败的新运行反例；以上完整证据缺口已经足以阻止“四项目标通过验收”。若补测暴露实现缺陷，再由工作流返回相应实现步骤；本步不代改被审查实现。原用户目录268源码SHA及473条Git状态独立复核一致，未覆盖主目录、合并、改版本、签名、购买、导证书、执行候选包、上传、推送、发布或安装生产更新。

实际仍1.0.4测试布局；现代Splash、安全合并及未来1.0.5发行是已交接后续，并非本复核步骤的授权实现范围。无安装器或其他文档以外发行交付物，`deliverables`不填。

复核复现：`node docs/ui-update-workflow/review-step5.cjs --verify`；既有第4步证据：`node docs/ui-update-workflow/collect-step4-round8.cjs --verify`。这两个命令不启动客户端、不进行安装或桌面输入。本步不会执行会重写旧validation文件的第3步收集器。
