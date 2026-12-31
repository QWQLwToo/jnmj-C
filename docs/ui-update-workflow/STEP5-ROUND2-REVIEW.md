# 第5步第2轮独立审查

审查日期：2026-12-09（America/Los_Angeles，会话日期）。审查提交 `0e9b081566dc3c78acebe86e8c9a27cb358d4c70`，对照上轮复核 `d25a8eeec84548ce0a738d4291acfdc97ca03031`。结论：**验收证据需补全**。用户缩减范围内的阶段基础证据可接受；原四项目标及发行条件仍未全部达到。本轮不是界面或更新实现返工判定。

## 本轮变化与结论

第4步第9轮仅变更六份报告、索引及生成器文件，未改产品代码、版本、构建或既有原始观察。本轮核实该差异，独立解析三张 CSV，检查关联键、全部证据文字锚点和源码路径，并抽查原始元数据、断言实现及真实终态。没有运行客户端、浏览器场景、新性能采样或实际安装。独立校验结果见 [validation.json](evidence/step5-round2-review/validation.json)，复现入口为 [review-step5-round2.cjs](review-step5-round2.cjs)。

上轮 E1 的“统一索引结构缺失”已解决，不再退回重建索引。新增索引没有填补尚未执行的实际交互、完整性能及真实安装。第9轮报告对这些限制的表述正确，没有把延期或聚合冒烟升级成原四目标通过。

| 原持续目标 | 本轮判定 | 依据及边界 |
|---|---|---|
| ① 技术栈、公开/Pro 选型及授权 | 原限定范围通过，未出现新增授权问题 | WinUI/.NET8/WebView2/React，HeroUI React/styles 3.2.8、已有授权 Pro 1.0.1 保持不变；沿用用户明确授权及匹配版本源码/本地类型交叉核对。官方滚动 Pro 文档不是 1.0.1 固定快照，库能力不等于产品验收。 |
| ② 顶部/设置全部交互与性能 | 阶段基础可接受，完整目标未通过 | 意图加载、若干组件、原生入口有证据；全业务实例、全键盘/焦点、系统减少动效、多 DPI/多屏及完整资源/可见帧门槛仍缺。 |
| ③ 逐控件场景实际验收 | 索引结构通过，实际矩阵未完成 | 172 逻辑控件、299 实例键、2392 场景行已关联。93 个键只是待枚举规则；不能称299个实际控件已全部运行。 |
| ④ 独立更新窗口与后台生命周期 | 基础语义通过，完整目标未通过 | 同字节原生路径支持单实例、隐藏继续、恢复当前进度、取消/重试、视图恢复和真正退出；可信产品非生产包与可恢复目标缺失，真实安装/UAC/占用/迁移/恢复/重启仍未验。 |

技术栈与选型依据见 [前轮独立审查](STEP5-REVIEW.md)、[组件覆盖表](STEP2.md)、[官方参考索引](evidence/official-references.json)、[授权确认](evidence/authorization.json)。Pro Navbar 用于顶部，Sidebar/Segment/ItemCard/EmptyState 用于设置，PressableFeedback 用于图标按钮；公开 Toolbar/Button/Tooltip/Tabs/Dropdown、输入/开关及更新页 Select/ProgressBar/Modal 等负责对应 UI。跨窗焦点、持久化、后台任务、信任校验和安装事务不由这些组件覆盖。本轮没有新增组件或 Pro 模板，也未重新读取凭据、购买许可。线上工具本轮未返回可读正文，官方页面和支持日期沿用[前轮抓取记录](evidence/step5-review/official-check.json)，不冒称本轮完成最新网页/API兼容认证。

## 索引及证据抽查

三表的逻辑ID集合与原172项一致，实例键唯一，场景键唯一，每实例恰有R01–R08八行。全部源码路径、历史关联和非空证据定位可读；`#`后为文件内搜索文字，不是网页跳转锚点。锚点存在只证明可定位，语义判断另对照以下原始记录及断言代码。

| 层级 | 独立重算结果 |
|---|---|
| 逻辑控件172项 | 25项部分验证，146项未验证，1项已移除 |
| 实例键299个 | 55个有原始观察，93个动态规则待枚举，150个逻辑实例待逐场景验证，1个已移除 |
| 场景2392行 | 78条部分验证，2279条未验证，27条阻塞，8条不适用；没有完整通过标签 |

抽查结论：

- U05旧设置直接覆盖入口确已移除；[现行设置卡片](../../src-csharp/Jinnangdai.Shell/Views/SettingsWindow.xaml.cs)只打开独立窗口。八条不适用不计通过，U04/W01、W05、W11/W12仍分别承接打开、下载和显式安装。
- 设置标题栏五种行为有独立实例键；布局观察、owner关闭不冒充拖动/最小化/最大化/还原/标题关闭均已实测。浏览器1120×760、侧栏240/主区880、Logo与图标数值只证明所列比例，不证明系统DPI矩阵。
- [五组件组脚本](test-step4-basic.cjs)与[原始结果](evidence/step4-round6/browser/basic.json)对应。刷新只断言点击可完成，重试保存没有真实落盘认证；隔离开关属于内存宿主夹具，不是全部业务开关通过。
- [顶部三次](evidence/step4-round8/native/launcher/report/top-activation.json)跨两个主窗，[设置三次](evidence/step4-round8/native/launcher/report/settings-activation.json)与之共用一个更新HWND，且有相应前台值。R03只支持所列焦点/鼠标交接，不支持全部键盘。50次管理器Show、20轮诊断隐藏恢复不满足50ms物理输入/反向竞态或逐实例50轮。
- [原生断言代码](../../src-csharp/Jinnangdai.Shell/Helpers/UpdateWindowSmoke.cs)确有下载取消、注入失败、重试后ready、隐藏完成不自动安装、安装取消零调用与一次安装拒绝。[真实终态](evidence/step4-round8/native/launcher/report/terminal-state.json)来自last-main.Closed：主窗0、stopped、busy=false、workCompleted=true、activeDownloads0、下载/退休4/4、owner释放及HWND销毁；[外部观察](evidence/step4-round8/native/launcher/exit-observation.json)确认自然exit0。不能只凭PASS/exit0推导这些状态，也不能由worker退休推导磁盘暂存已清空。
- 惰性微软签名样本及信任专项TRX仍按夹具/历史单测边界继承，未变成产品签名包安装成功。`Installs=1`为替身抛出拒绝，未执行文件。W14安装前重验索引只支持拒绝任意路径的已有单测，未宣称已验ready后文件变更的完整安装路径。

关联索引见[逻辑表](step4-round9-logical.csv)、[实例表](step4-round9-instances.csv)、[场景表](step4-round9-scenarios.csv)。未发现足以撤销已通过基础场景的新运行反例；本轮没有新增运行，也不将原有失败或未验证抹除。

## 性能与构建证据边界

前轮独立样本重算及当前只读复验均通过；数据继承第4步第8轮，**不是本轮新采样**。准确`bf493f3`前包与当前标准包同方法各1×30秒，机器47.3794GiB，明确是可比环境而非16GB实机。Private 735.10→542.24MiB，WS 1066.79→871.06MiB，单核CPU 2.8197%→2.1143%，GPU Private 280.37→166.79MiB，renderer5→3。WM_NULL p95 0.9140→0.2425ms；启动740→742ms各1样本。Private差−192.859375MiB，未改的单场参考预算36.7548828125MiB内。

进程组成员、>=10秒至末样本减2秒口径及原始指纹保持；未GC/Trim或停GPU。外部负载未控制，单次短测不足稳定认证，WM_NULL不是输入到可见帧。当前标准DLL `4FAA9A2386E2B9A89AE81E0CDB73F573377D13BCBE29851364183827C0B9DC0E`、诊断DLL `D354B68E9D49E4AF356166B9D3E8545533F7A590C0EB91A27A8127EA68A9914D`及选定源身份复核一致。同字节直启/启动器是跨步骤不同时间的历史运行，不是本轮双场或统计重复。13/13与46/46 TRX也只是核验旧报告，不称本轮重跑。

完整3×30秒、300秒空闲、更新各阶段资源、循环回稳及每项20次真实输入到可见帧仍未认证。旧超预算、崩溃、缺报告及外部前台干扰失败保留。详见[原始样本](evidence/step4-round8/performance/)、[前轮重算](evidence/step5-review/validation.json)及[第9轮明确延期条件](STEP4-ROUND9.md)。

## 仍阻止完整验收的事项

| 编号 | 本轮已完成 | 仍需什么，或为何未验证 |
|---|---|---|
| E1 | 统一结构、证据定位及未验证原因已补齐；无需再造索引 | 实际枚举安全业务实例，并在适用R01–R08下完成输入、状态、键盘/焦点、减少动效、DPI/多屏、快速反向及故障恢复。按用户阶段范围延期的继续列未验证，不以模板行数代替实际运行。 |
| E2 | 当前同条件短测、构建指纹和方法边界可复核 | 原完整性能门槛及各阶段/循环资源、真实可见帧证据未补；16GB未做仍明确标注。按用户阶段范围延期，不以重复一次短测代替。 |
| E3 | 信任负路径、惰性样本与安装替身的边界清楚 | 缺产品发布者已有可信身份签署的非生产安装器及ZIP、摘要/受控源、可恢复隔离目标。前提齐备才验真实安装/UAC/占用/迁移/故障恢复/重启及重复交接；不能放宽签名/SHA/SPKI/撤销/白名单或安装生产更新。 |

残余风险仍成立，未被本轮文档修复：

- Windows App SDK 1.7.260224002所属1.7在前轮微软表中为Out of Support，结束日期为2026-03-18；不沿用旧摘要的2026-05-27。受支持版本取舍及重测留后续，不据MRM修复或构建成功宣称受支持发行。
- [会话](../../src-csharp/Jinnangdai.Core/Services/ClientUpdateSession.cs)清空路径不等于[后端](../../src-csharp/Jinnangdai.Shell/Updater/OverwriteUpdater.cs)回收成功下载后的GUID staging。仍缺放弃ready、重检/换渠道、退出/异常退出和安装交接的安全回收规则与资源证据。
- ZIP脚本等待旧进程退出后xcopy、迁移并启动，未见事务备份/自动回滚。复制中断、迁移失败或文件锁下旧版本及用户数据是否可恢复，不能由签名/哈希检查推导；需可恢复目标实测，若失败再由工作流安排实现返工。

下一步需由用户/Kettu统一“当前基础阶段已接受”与“原四项目标完成”的边界。本复核不能改写工作流完成条件，也不因延期强行扩大运行授权。若保持原完整目标，沿现有索引补实际证据或等待所需前提；若仅结束基础阶段，应先明确调整任务完成条件。不要仅改标签、再生成相同索引或重复相同冒烟后宣称全部完成。

## 复现与保护

本轮仅新增本报告、独立校验器及其JSON，不改被审查实现。原目录268源码SHA及473条Git状态由只读复验再次确认不变。旧证据封存，未覆盖前轮validation或官方抓取。

```powershell
node docs/ui-update-workflow/index-step4-round9.cjs --verify
node docs/ui-update-workflow/review-step5.cjs --verify
node docs/ui-update-workflow/collect-step4-round8.cjs --verify
node docs/ui-update-workflow/review-step5-round2.cjs --verify
```

这些命令不启动产品、不操作桌面、不安装。产品仍1.0.4测试布局；现代Splash、安全合并及未来1.0.5均非本步实现授权。未切分支、合并覆盖原目录、购买、导证书、签名、上传、推送、发布或安装生产更新，无文档以外用户发行产物，`deliverables`不填。
