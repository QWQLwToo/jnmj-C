# 第 2 步：顶部与设置交互变更

更新：第 4 步退回后的根因修复和当前复测见 [第2轮补充](STEP2-ROUND2.md)。以下保留第1轮历史结果，不代表当前状态；旧失败不删除。

日期：2026-12-08，Asia/Singapore。任务分支 `kettu/edesktopjinnangmiaojijinnangmiaojidev`。

本报告交付可检查的代码、复现工具和有明确边界的运行证据，不是四项目标完成声明，不是可发布/可安装认证。独立更新窗口由下一步骤实现，最终结论由工作流独立复核给出。

**交接限制：增量构建包两次以 `0xc0000374` 在稳态窗口前退出，之后定向干净重建的不同字节包完成3×30秒及五分钟测量，约定内存/CPU门槛通过；早期版本短测 CPU 超门槛的失败仍保留。原生整场及实际 OS Tooltip 尚未通过，干净重建成功不足以认定崩溃根因已查明。705 项单元与 12 组浏览器组件通过不抵消这些缺口，不能据本步认定可发布。**

## 基准与用户改动

按用户已确认的源目录内容，重新核验 268 个源码 SHA-256 后安全同步。453 项同步记录、31 项排除及本机可恢复备份见 [导入清单](evidence/step2-source-import.json)。先提交 `bf493f3` 固定已确认源码，再构建 Release 准确前测，之后才改产品。未重置、切分支、推送或修改源目录。

私有 Payload 只用于本地构建并保持忽略，未提交账号、浏览器 profile、商业包源码、许可证或证书。源码目录仍保有用户的 473 条状态；结束核验见 [源码保护](evidence/step2/source-safety.json)。`node_modules` 复用现有安装，不购买或升级依赖。

## 具体改动

| 区域 | 本步改动 | 保持不变/边界 |
|---|---|---|
| 标题图标 | 根据 3.2.8 官方基本示例，Button 直接作为 Tooltip 子项，修正嵌套的两个可访问按钮 | 顶部原生独立 HWND 气泡路径不改；它仍有原生复测缺口 |
| 顶部键盘 | 快捷键大小写归一；Ctrl+T/W/R 抑制按住重复，Ctrl+Tab 允许连续切换；Alt+左右遵循导航启用态；Shift+F10/ContextMenu 打开指定标签菜单 | 新建的每次真实点击仍独立保留，不一律去抖；未重写拖窗宿主 |
| 命中区域 | 首次挂载时也观察按钮/标签尺寸变化，更新拖动排除区域；原观察器和 rAF 在卸载时释放 | WinUI 仍拥有拖动/缩放/窗口生命周期 |
| 设置搜索 | HeroUI SearchField、明确清除按钮、Escape、Ctrl/Cmd+F；空白归一；账号搜索变化重置分页 | 不把当前分类搜索伪装成所有业务数据全文索引 |
| 数值与选择 | 用对应版本 NumberField 代替裸数字输入，范围、步进、空值、有限数值处理；Select 忽略 null 选中 | 保留现有宿主二次范围验证；不代替业务保存结果 |
| 焦点与弹窗 | 安全的取消按钮初始焦点；记录弹窗外的最近焦点，关闭归还；目标失效/禁用时回到标题；每个原生对话框有独立 id，拒绝过时回复 | React Aria 的焦点陷阱继续使用；未删除其隐藏 dismiss 控件 |
| 忙碌与异常 | 本机明确账号删除/插件安装管理/重试命令用单所有者租约；异常或取消释放；对应入口禁用并显示处理中；只在保存失败时启用重试；凭据错误也归为失败 | 原投影按钮已有各自业务防护，不能称单操作门覆盖所有业务操作；登录新标签不做无依据的全局去重 |
| 减少动效 | 统一主题副作用，订阅实时系统偏好并清理；设置标准 `data-reduce-motion`，关闭已运行 WAAPI 动画；Pro Sidebar 传 reduceMotion | 原生系统显示设置/所有 WinUI 过渡尚未完整验收 |
| 终端及缓存 | 设置内终端按需加载，保留 Suspense 状态；启动/隐藏设置不再永久保留其 WebView 对，沿用 20 秒缓存到期回收；可见时停止并防止过时计时器关闭窗口 | 不改变独立更新会话语义；缓存到期后设置可能冷开，需单独补尾延迟测量 |

缓存优化是在首轮 Private 增长超出门槛之后实施的，首轮失败保留，不挑选较好轮次覆盖。原 `.keepPrepared` 启动路径会永久保留设置及终端；现仍预热首帧，但离屏缓存最多 20 秒，隐藏后重新计时，显示后停止，拥有者退出仍立即释放。

## 版本与官方来源

沿用 WinUI/.NET 8/WebView2/React；HeroUI React 与 styles 3.2.8、已授权 Pro 1.0.1。版本、官方滚动网页及固定 v3.2.8 源码的初始核对见 [第 1 步官方参考](evidence/official-references.json) 与 [授权确认](evidence/authorization.json)。网页不是 Pro 1.0.1 固定快照；本步以本地 1.0.1 类型声明校验参数，不声称网页所有功能可用。

| 参考/示例 | 本步使用 | 未采用/未覆盖 |
|---|---|---|
| [Tooltip 基本示例](https://heroui.com/docs/react/components/tooltip)、[v3.2.8 源码](https://github.com/heroui-inc/heroui/blob/v3.2.8/packages/react/src/components/tooltip/tooltip.tsx) | 本地 `docs/components/tooltip.md` 的直接 Button 组合 | 同文档 Anatomy 另有 Trigger 包装；对 Button 再包装在本版本产生额外 role=button，因此不用于此处 |
| [SearchField](https://heroui.com/docs/react/components/search-field) | 受控值、Group/Input/ClearButton，设置/账号搜索 | 不引入外部索引或远程搜索 |
| [NumberField](https://heroui.com/docs/react/components/number-field) | 受控范围、步进、Input/加减按钮 | 不用新组件改写整个原生设置模型 |
| [Switch](https://heroui.com/docs/react/components/switch)、[Modal](https://heroui.com/docs/react/components/modal) | 沿用受控开关与焦点范围；补取消焦点与令牌 | 库不覆盖保存失败、原生异步并发、真正退出 |
| [Tabs](https://heroui.com/docs/react/components/tabs) | 沿用受控选择/溢出；补上下文键与快捷键状态 | 不将普通页面 Tab 示例替代拖动/拆窗业务 |
| [Animation](https://heroui.com/docs/react/getting-started/animation) | 标准属性与实时偏好；取消正在运行的动画 | 不宣称已测试系统级动画开关与所有原生场景 |
| [Pro Sidebar](https://heroui.pro/docs/react/components/sidebar)、[Navbar](https://heroui.pro/docs/react/components/navbar)、[Segment](https://heroui.pro/docs/react/components/segment) | 沿用已授权组件；Sidebar reduceMotion；Navbar 标题和 Segment 现有选择 | 未引入营销导航、仪表板模板、全宿主重写或新 Pro API；ItemCard/EmptyState/PressableFeedback 沿用，不为覆盖率替换业务控件 |

版本匹配本地文档位于 `src-ui/node_modules/@heroui/react/docs/components/`。构建入口为 `tsc --noEmit && vite build`，Release 与 Debug 宿主构建均执行过。Settings 原始 chunk 263.05→265.06 kB（gzip 80.33→80.99 kB）；不是包体缩小优化，缓存生命周期才是本轮资源控制重点。

## 运行、失败与复测

- [705 项测试](evidence/step2/unit-tests.json)：705 通过，0 失败，0 跳过；包含新单操作门 3 项（20 个并发命令只有一个所有者、过时租约不能释放新操作、异常后可重试）。该测试项目不运行 WinUI 集成。
- [最终浏览器组件回归](evidence/step2/browser/after-6.json)：12 组通过，0 页面脚本异常；真实生产 React 组件，明确的内存宿主替身，非原生 WinUI。50 轮弹窗取消/Escape/焦点、20 次开关和新建、九分类/20 次切换、10 轮终端、数值/滑块/选择、失败重试和禁用、动态减少动效（含正在运行 WAAPI 动画取消）、480px 弹窗适配及 Close 归还焦点、标签溢出、快捷键抑制均有断言。快速开关实际消息间隔41.8–58.1 ms，50 ms 为请求节奏，不伪称精确调度。
- [准确前源码浏览器对照](evidence/step2/browser/before-2.json)：4 组通过、8 组不满足新要求；其中 NumberField 的失败是新结构尚不存在，不能当作原业务必坏。两版各 20 个开关事件到状态变化加两次 rAF 的样本：前 p50/p95/max 32.60/33.70/36.90 ms；后 29.60/35.30/36.20 ms。此值是 fixture 浏览器边界近似，**不是 GPU 展示/实际 WinUI 点击时延**，不据此认定原生 100 ms 门槛通过；本轮 p95 略增，不声称每项更快。
- 早期 after-1/2 包含选择器错误：点击隐藏 switch input、aria 值读取方式、模态取消双元素。修正测试后 after-3 真实复现了焦点归还失败；修改“焦点捕获时机”后 after-4/5 的 50 轮通过。所有结果 JSON 均保留，未把测试代码错误当作产品缺陷计数。
- [原生局部断言](evidence/step2/native/native-4/checkpoints.txt)：实际 WinUI/WebView2、隔离凭据/插件；九分类、主题保存、范围与滑块、旧 dialog id 被拒、取消不删除、51 凭据分页、插件管理取消、600 条终端突发/过滤/暂停/清理、标题拖动/缩放/标签与渠道菜单等已执行。**整场最终在实际 OS 悬停气泡未出现而失败**，不把此前局部断言写成整场通过。
- [气泡专项](evidence/step2/native/tooltip-1/result.txt) 的 CDP 虚拟指针三轮断言完成，但 [退出码](evidence/step2/native/tooltip-1/launch-result.json) 为 `0xc0000374`，不计专项通过。
- 最后一次定向干净 Debug 构建也成功，随后从独立 `ui-step2-clean-debug-package` 运行完整烟测（PID42916），仍在产出断言报告前以 `0xc0000374` 退出；[最终原生复测](evidence/step2/native/native-clean/launch-result.json)。因此未继续尝试 prepared 专项或声称干净重建修好了原生整场。Release 最终测量成功与 Debug 原生失败并列记录，不相互抵消。干净 Release 构建后的全量单元测试再次705/0/0，使用独立 `ui-step2-clean.trx` 保留结果。
- 原生完整 native-1/3/5/6 有无托管结果的 `ntdll.dll 0xc0000374` 退出；native-2 是测试运行时目录使用斜杠造成初始化未成功，规范路径后已运行。对照 `bf493f3` 未改产品源码的独立 Debug 构建也同样异常退出；[Windows 事件](evidence/step2/native-crash-events.json)、[对照退出](evidence/step2/native/before-native-test/launch-result.json)。只能证明修改前已有同类故障，**根因未定位，不能据异常码相同断言同一根因或断言当前无回归**。未用修改安全校验/安装生产运行时解决它。
- native-4 是有界缓存改动前的局部集成证据，不能冒充最终全场复测；缓存专项 prepared-1 也在产生断言记录前以同一异常码退出。早期有界缓存和干净重建 Release 定时回收有运行采样证据；隐藏/恢复/过时回调/冷开与50轮的原生验收仍须补齐。
- 封存前一轮全量测试出现704通过/1失败，诊断为对照构建的可写 Payload junction 改变了任务工作树内的生成输入行尾（CRLF/LF），规范化后内容完全一致。已保留 [失败/修复记录](evidence/step2/unit-lineending-failure.json)，将对照目录改为独立真实目录，并用各自现有 packager 重新生成；原用户目录非该链接目标、未写入。重新增量构建 `ui-step2-verified-package` 后全量705项通过；其性能尝试两次均启动崩溃，之后另作定向干净重建。各包指纹与全部结果分开，未沿用旧 Resources 哈希或旧性能结论。

Kettu 浏览器已实际 `browser_navigate` 打开本工作树的 `http://127.0.0.1:5186/interaction-fixture.html?surface=settings`，检查可访问树只有三枚标题按钮，并用真实点击/按 Escape 检查取消后焦点为“打开隔离确认”。该页是明确标注的隔离 fixture，未冒称完整原生应用。5173 为已有无关服务，未关闭或使用其结果。

## 性能比较

准确前测对应导入提交 `bf493f3` 新构建；后测对应本步修改的独立诊断布局。前/后同 AOT launcher、固定 WebView2 runtime 159.0.4402.43、Release/x64、单标签、无业务脚本/GPU开启、隔离数据、250 ms 诊断心跳和相同进程组统计口径。无签名/安装/发布，非生产安装器。

原始样本、每轮身份/结果、环境和二进制指纹见 [性能 JSON](evidence/step2/performance.json)、[SHA-256](evidence/step2/build-fingerprints.json)。稳态 `>=10s` 到末样本 `-2s`；Private/WS 用中位数，CPU 用总增量/总间隔，WM_NULL nearest-rank p95。工作集共享页可能重复计数；无主动 Trim/GC。采样程序不计入应用组。

初轮（尚未限制永久预热）Private 697.16→749.54 MiB，+52.37 MiB/+7.51%，超过 max(5%,30 MiB)=34.86 MiB；WS 1049.43→1060.38 MiB；单核 CPU 2.2913→1.7402%。这次内存结果**失败**，完整保留为 `ui-step2-after`。其后五分钟中间版测量与后续构建存在重叠，仅供诊断，不用于最终 CPU/性能门槛。

### 有界缓存早期构建（不是最终包）

以下是 `ui-step2-final` 的3×30秒完整运行与准确前源码的逐轮数据。该布局生成输入行尾隔离修复前构建，名字虽含 final，**不是后来重新构建的 `ui-step2-verified-package`**。二进制和 Resources 指纹不同，只作为优化过程证据，不转移为最终包的通过结论。

| 版本/轮 | 启动 ms | Private 中位 MiB | WS 中位 MiB | Private 峰值 MiB | 进程中位 | 单核 CPU % | WM_NULL p50/p95 ms |
|---|---:|---:|---:|---:|---:|---:|---|
| 前/1 | 814 | 694.58 | 1047.71 | 710.97 | 12 | 2.5592 | 0.1232/0.2735 |
| 前/2 | 701 | 711.50 | 1051.26 | 720.98 | 12 | 2.2913 | 0.1440/0.4468 |
| 前/3 | 707 | 697.16 | 1049.43 | 719.61 | 12 | 1.6418 | 0.1218/1.3984 |
| 早期缓存/1 | 805 | 726.65 | 1043.47 | 750.21 | 12 | 3.5155 | 0.1374/0.4153 |
| 早期缓存/2 | 700 | 701.44 | 1044.66 | 723.66 | 12 | 3.4203 | 0.1527/0.4521 |
| 早期缓存/3 | 711 | 705.20 | 1047.48 | 725.03 | 12 | 2.3316 | 0.1411/0.2526 |

跨轮中位：启动707→711 ms，Private697.16→705.20 MiB（+8.04 MiB/+1.15%，该早期构建内存门槛通过），WS1049.43→1044.66 MiB。单核CPU2.2913→3.4203%（**+1.1290个百分点，超过允许+0.5，失败**）。全机口径分别约0.1273%和0.1900%，不混用口径弱化回归。所有六轮退出0，探针无不响应，但 WM_NULL 不是控件输入延迟。

20秒缓存回收跨越了原短测窗口，不能改窗口只挑回收后的值。25秒后辅助样本三轮Private645.79/626.79/625.95 MiB、进程中位10，仅用于解释释放趋势；原门槛仍按表中的完整稳态口径判定。

| 五分钟诊断空闲 | 前 | 早期有界缓存 | 差异/限制 |
|---|---:|---:|---|
| Private 中位 MiB | 686.16 | 624.47 | -61.69 MiB；不是最终包结论 |
| WS 中位 MiB | 1064.92 | 899.61 | -165.31 MiB |
| Private 峰值 MiB | 715.23 | 734.62 | +19.39 MiB |
| 单核 CPU % | 1.6194 | 1.7410 | +0.1216个百分点；不抵消短窗失败 |
| 进程中位 | 12 | 11 | 进程树原始样本保留 |
| WM_NULL p50/p95 ms | 0.1272/0.6936 | 0.1290/0.2680 | 不是实际交互时延 |
| 退出码 | 0 | 0 | 两轮各300秒 |

### 增量重建包启动失败与当前环境对照

行尾输入修复后的增量构建已通过，之后未再改产品代码。`ui-step2-verified-package` 的 Client SHA-256 为 `D358878F3A0623A000FA9129BDC2DBB1EC8E4B8E4612E38CD5C5DA12A8954C1F`，Resources 为 `2BCF115B025ADF0011FCE29ACC72AACC371D7BA77668251C0AA67C71FF3673FD`。两次使用完全相同的包和固定运行时、独立新数据目录，均未进入10秒稳态窗口。

| 尝试/本地开始时间 | 客户端 PID | 退出码 | 采样/稳态样本 | 结果 |
|---|---:|---|---:|---|
| `ui-step2-verified`，11:41:54 | 37292 | -1073740940 (`0xc0000374`) | 3/0 | 第一轮失败后停止；未执行其余短测或五分钟 |
| `ui-step2-verified-retry`，11:46:03 | 40836 | -1073740940 (`0xc0000374`) | 3/0 | 同包新目录复现；未用反复重试挑成功轮次 |

[首次原始记录](evidence/step2/raw/ui-step2-verified/run-1.json)、[复测记录](evidence/step2/raw/ui-step2-verified-retry/run-1.json) 和启动器错误文本均保留。这两个测量对象的 `acrossRoundMedians=null`，没有把崩溃前的约69 MiB当稳态内存。日志最后到 `create-app`，未到 `app-launched`，因而不是已证实的设置缓存到期故障。相同异常码在更早的修改前 Debug 对照也发生过，但不足以证明当前无回归、同根因，或归咎于行尾修复。

随后在当前环境对准确前源码包、早期有界缓存包各作一次30秒对照（`ui-step2-before-recheck` / `ui-step2-preliminary-recheck`），PID44404/28236、启动640/647ms，均退出0。**不能把最终增量包失败笼统归为机器环境问题**。两个缓存包递归文件检查只有 Client DLL/PDB、Resources DLL 三项不同；尚无原生堆栈证实具体损坏来源。该两轮只是故障控制，不混入原3轮性能基线。

### 定向干净重建后的最终比较

未改产品代码，使用 `Build-Step2Diagnostic.ps1 -Name ui-step2-clean-package -Rebuild` 定向重建 Shell 和项目引用，不走签名、安装器或生产更新。Client SHA-256为 `474CFF5A898D35A84219FE1C4190D925F113AADDD9717C02A90D3A65CC22321C`，Resources为 `6E5B943BD5CF60B04D290F57B6F07894FF0C9D49FD2596E3D08A4113A8B84D9A`。这才是最终比较对象；不是把失败增量包改名视作通过。

| 最终干净重建/轮 | 启动 ms | Private 中位 MiB | WS 中位 MiB | Private 峰值 MiB | 进程中位 | 单核 CPU % | WM_NULL p50/p95 ms |
|---|---:|---:|---:|---:|---:|---:|---|
| 1 | 630 | 718.41 | 1060.82 | 730.57 | 13 | 1.9131 | 0.1264/0.2921 |
| 2 | 787 | 701.26 | 1042.49 | 716.29 | 12 | 3.0348 | 0.1326/0.2368 |
| 3 | 746 | 709.36 | 986.66 | 767.57 | 11 | 2.4969 | 0.1329/0.2814 |

三轮均退出0，跨轮中位：启动707→746ms（只3样本，不是20样本尾延迟验收）；Private697.16→709.36MiB（+12.20MiB/+1.75%，低于34.86MiB门槛）；WS1049.43→1042.49MiB；进程中位12→12；单核CPU2.2913→2.4969%（+0.2056个百分点，低于+0.5门槛）。预先约定的跨轮门槛本轮通过，但第二轮CPU较高、Private峰值最大767.57MiB（前720.98MiB），不隐去波动或声称每轮每项变好。25秒后辅助Private635.64/613.48/662.59MiB、进程11/10/10，仍不替代整个稳态口径。

五分钟最终测量仍是同一干净重建包，期间未并行构建、浏览器自动测试或原生交互：

| 五分钟诊断空闲 | 准确前测 | 最终干净重建 | 差异 |
|---|---:|---:|---|
| Private 中位 MiB | 686.16 | 605.96 | -80.20 MiB |
| WS 中位 MiB | 1064.92 | 873.96 | -190.96 MiB |
| Private 峰值 MiB | 715.23 | 705.30 | -9.93 MiB |
| 单核 CPU % | 1.6194 | 1.3273 | -0.2921个百分点 |
| 进程中位 | 12 | 10 | -2 |
| WM_NULL p50/p95 ms | 0.1272/0.6936 | 0.1248/0.2866 | 非真实点击时延 |
| 启动 ms / 退出码 | 630 / 0 | 658 / 0 | 各1轮300秒 |

最终五分钟保留239个外部样本、229个稳态样本；25秒后辅助Private605.81MiB。最终3×30秒与五分钟的包哈希完全一致。干净重建后的成功提示增量生成/二进制差异值得调查，但没有转储堆栈、同路径二进制交叉替换或反复复现，**不能认定根因已解决，也不能把 Release 诊断启动成功推广为完整原生交互通过**。包名/输出数据目录不同也是控制变量限制，不能把成功单独归因于 Rebuild。

证据校验脚本只校验记录完整性：明确检查两次失败退出、零稳态样本、最终包独立指纹/结果和保留的早期CPU失败，不是放宽性能门槛。

硬件为 47.38 GiB / 18 逻辑 CPU 的同一可比环境，**不是 16 GB 实机**。页面 fixture 有 250 ms 心跳，五分钟测量不是实际游戏的“零工作空闲”。真实控件输入到展示、冷/暖开至少20样本、16 GB、DPI100/125/150/200%、长期游戏及原生50轮+60秒回稳仍未完成。

## 逐项验收交接

[本步 172 项映射](step2-acceptance.csv) 保留原 ID；69 项有部分场景证据，1 项失败/阻塞，102 项未验证，**0 项宣称 R01–R08 全部通过**。每项列具体证据、实现处置、未验证原因；原清单不覆盖改写。映射由 [脚本](build-step2-acceptance.cjs) 机械生成，可重算。

浏览器 CSS viewport 为 1280/1024/853/640/480，标签为1280/960/683/480；这是缩放等效布局，不是操作系统 DPI 验证。真实账号登录/删除、权限系统弹窗、外部插件安装/市场、背景业务、更新安装未执行；不把共用 Switch 测试推广成每个业务开关通过。

后续必须处理：原生崩溃根因与整场退出、真实 OS 气泡、启动缓存到期/隐藏/可见保护在完整环境复验（包括操作进行中隐藏超过20秒、到期后重开时的跨窗口命令并发）、实际尾延迟、全实例键盘/DPI/异常/50轮回稳，以及独立更新可信门禁。当前操作门是每个设置窗口实例的防护，不能宣称跨窗口/跨实例全局去重。缺这些证据不能宣称四项目标完成或具备发布条件。

## 复现入口

1. `Build-Step2Diagnostic.ps1 -Name ui-step2-<新名称>-package -Rebuild`：定向 Release 干净构建并复制为全新隔离布局；`-Configuration Debug` 用于原生诊断。不签名、不安装。不要用有签名/打包副作用的整体构建脚本替代。
2. `Measure-Baseline.ps1`、`Run-Step2FinalPerformance.ps1 -EvidencePrefix ui-step2-verified-<新名称> -PackageName ui-step2-<包名称>-package`：独立数据目录的3×30秒和五分钟测量；新目录避免覆盖证据。前测固定为原`bf493f3`布局，不用本脚本新建当前源码包冒充前测。
3. `Run-NativeInteractions.ps1 -Name ui-step2-...`：Debug 原生完整；`-TooltipOnly`/`-PreparedOnly` 专项。180秒超时会报告目标 PID，不杀其他进程。整场通过要求结果标记和退出0同时满足。
4. 两个本地 Vite dev server（前5174、后5186）；`node docs/ui-update-workflow/test-interactions.cjs after <新名称>`。使用已安装 Playwright/Chromium，不新增依赖；`before` 对照旧组件。
5. `collect-step2-evidence.cjs`：重算指标、复制精选证据与哈希/状态安全核验。不复制浏览器 profile、测试密码库或私有 Payload。

依据 kettu-sessions，实质变更值得独立评审；本工作流已经安排独立复核，本步不另外消耗用户计划开启评审会话。上述缺口与失败均交该复核检查，不将本报告自评作为最终结论。
