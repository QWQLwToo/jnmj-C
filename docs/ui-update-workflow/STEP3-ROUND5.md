# 第3步第5轮：独立更新收尾与图标/侧栏适配

日期：2026-12-08（Asia/Singapore）；起点 `77c7860`，原任务分支。本轮承接[顶部/设置缓存返修](STEP2-ROUND5.md)。用户要求尽快收尾，随后明确追加“下拉菜单加图标、设置导航全部加图标、收起侧栏适配”，已实施这三项；不自行切换工作流步骤、不扩大为完整性能矩阵。

结论：图标/侧栏适配可核查；最终生产 React 的三组新增回归和五组基础回归通过，更新专项46/46通过。最终原生诊断包的启动器普通关闭整场及惰性签名字节场通过，**直启及显式退出场在诊断前台准备时失败，仍未通过**。本轮共8次原生尝试，4通过、4未通过，分两种产品字节/场景封存。没有宣称当前同包直启/启动器完整配对通过、全部菜单路径通过、四项目标完成或可发布，最终结论仍由既定独立复核给出。

## 本轮产品改动

- `Settings.tsx`：九个分类均使用已有 Gravity SVG 图标和 Pro `Sidebar.MenuIcon`；保留中文可访问名称、当前分类和折叠提示。品牌改为图标+文字，折叠时只保留标志，底部版本/说明不再挤出图标轨道。窄窗使用已有 `Sidebar.Mobile`，以当前 HeroUI 的 `Sheet.Heading`提供具名对话框。
- `style.css`：修正折叠后的双重内边距；48px轨道内实际分类命中区约35×36px。局部恢复 `.sidebar__mobile-sheet` 的 `content-box`：原全局 `border-box` 将 Sheet 的100vw离屏滑动内边距计入固定宽度，导致内容宽度0；560px窗口下恢复448px抽屉。未修改整个应用的盒模型。
- `HeroMenuItem`/`MainWindow.HeroUI.cs`/`bridge.ts`：仅向现有菜单数据增加可选原生图标元数据，原命令、禁用和选择分发不变。`Overlay.tsx`将原生图标、稳定的标签/渠道命令ID映射到现有SVG，动态条目有统一回退图标；选中勾与动作图标分开，危险/禁用状态保留。

没有修改更新单实例所有权、下载会话、签名/完整性校验、官方源白名单、权限门禁、安装或版本逻辑。隐藏/更新窗关闭/Alt+F4仍只隐藏；取消下载停止并清理；真正退出及最后主窗关闭停止后台任务；安装仍须明确确认并重新通过既有保护。

## 界面验证与失败保留

[最终新增回归](evidence/step3-round5/browser/icons-settled.json)：展开和折叠均有9个图标；折叠分类逐项点击、提示、展开后品牌/版本恢复；560px抽屉有9个图标、真实命中、选择后关闭且正文无横向溢出；菜单6项图标、选中勾、禁用和原命令桥接。三组通过、0页面脚本异常。截图：[折叠](evidence/step3-round5/browser/collapsed.png)、[展开](evidence/step3-round5/browser/expanded.png)、[抽屉](evidence/step3-round5/browser/drawer.png)、[菜单](evidence/step3-round5/browser/menu.png)。

[五组基础回归](evidence/step3-round5/browser/basic.json)通过、0页面脚本异常，覆盖顶部设置入口、设置键盘/失败重试、更新隐藏/恢复/取消重试及安装确认取消。它运行于本轮图标与盒模型修复后、最终补齐抽屉标题前；具名抽屉和命中断言由上述最终三组补测，不把基础五组冒称最终全部业务实例测试。

保留所有过程中暴露的问题：

- [首跑](evidence/step3-round5/browser/icons-first.json)发现真实抽屉宽度0，以及菜单测试在开发夹具初始状态准备好前注入数据的探针竞态；分别局部修复盒模型、等待真实初始菜单后再配置测试数据。
- [中间复测](evidence/step3-round5/browser/icons-fixed.json)三组通过，但尚无最终标题和真实命中断言。
- [标题首修](evidence/step3-round5/browser/icons-final.json)曾错误使用通用 `Heading slot="title"`，产生1个页面异常；已改为匹配版本的 `Sheet.Heading`，不隐藏该失败。
- [命中首测](evidence/step3-round5/browser/icons-complete.json)在抽屉真实滑动/吸附完成前采样而失败；最终探针有界等待同一“宽度/位置/未遮挡命中”条件，不放宽断言，之后三组通过。

Kettu浏览器实际打开本地隔离页检查折叠轨道、560px具名抽屉、5个真实样式的功能菜单图标；最终抽屉448px、9图标且命中在抽屉内。浏览器CSS尺寸检查不是Windows DPI认证；夹具仅用于开发，不进入生产UI打包。

## 原生更新与终态证据

[逐场清单](step3-round5-scenes.csv)、[汇总](evidence/step3-round5/native-summary.json)保留两阶段的原始结果。所有通过均须marker和退出0；主窗关闭另须真实最后主窗`Closed`和进程外`WaitForExit`后终态，不能只凭退出码或对照场通过。

| 阶段/场景 | 结果 | 边界 |
|---|---|---|
| 图标改动前，启动器+真实设置自然到期 | 通过 | 25秒自然等待、设置owner/Core/HWND释放、后台单worker仍在、恢复真实76%进度、活动更新6条OS菜单路径及完整终态 |
| 图标改动前，直启+自然到期 | 未通过 | `update-downloading/native/1`菜单关闭且逻辑焦点恢复，但即时前台为Kettu PID6692；exit1，缺完整终态 |
| 图标改动前，显式退出 | 未通过 | 实际顶部入口后15秒未恢复更新窗；现场前台Kettu、更新窗隐藏、单worker仍下载；来源菜单DOM已空，不能据此确定全部根因 |
| 图标改动前，受控签名字节 | 通过 | 惰性微软签名字节，Installs=0 |
| 最终图标包，启动器普通关闭 | 通过 | 设置/两主窗真实顶部入口、20次隐藏恢复、视图故障重载、取消/失败重试、安装取消及注入启动拒绝、完整终态 |
| 最终图标包，直启 | 未通过 | `PrepareForegroundAsync`→`FocusTarget`诊断前置失败，exit1；尚未进入后续整场，不能算产品通过或产品崩溃 |
| 最终图标包，显式退出 | 未通过 | 同样停在诊断前台准备，exit1；未取得本包该路径完整终态 |
| 最终图标包，受控签名字节 | 通过 | 生产下载/哈希/WinVerifyTrust/同SPKI门禁，Installs=0 |

最终启动器整场的[真实Closed](evidence/step3-round5/native/ui-step3-r5-complete-launcher/report/terminal-state.json)记录stopped、busy=false、workCompleted=true、活跃下载0、4个worker全退役、更新Closed/owner释放/HWND销毁；[外部观察](evidence/step3-round5/native/ui-step3-r5-complete-launcher/exit-observation.json)确认自然exit0、客户端退出、HWND不存在、ownerPID=0。该整场的`Installs=1`是注入后端仅记录一次安装调用并抛出拒绝，**从未启动可执行文件**，不等于实际安装。

[最终签名字节](evidence/step3-round5/native/ui-step3-r5-complete-signed/report/signed-fixture.json)使用已有微软dotnet.exe作惰性数据，隐藏8192→16384字节、恢复至少9%、取消清理后重试至167208字节ready，Installs=0。不是产品发布者签名或真实安装包；不执行样本。[46项专项](evidence/step3-round5/unit-tests.json)包含显式启用的两个可信字节集成测试，0失败/跳过，覆盖不同公钥与篡改拒绝。

第3轮已证实的“销毁dispatcher后CDP续体丢报告”修复与旧负对照保留在[终态取证交接](STEP3-ROUND3.md)。本轮没有改写历史缺报告、0xc0000374/MRM、CPU超门槛或原生失败；也没有为了保住报告提前写PASS、减弱前台断言或修改退出顺序。用户要求尽快收尾后不继续占用前台反复重跑，当前直启/显式退出和共享三窗18菜单路径仍需后续复核。

## 构建、参考及保护

[最终诊断构建身份](evidence/step3-round5/build-identity.json)和[标准Release核查](evidence/step3-round5/standard-build.json)分开记录；标准Release干净Rebuild成功，诊断类型名称和开发HTML排除检查通过。标准包未做新的启动/性能/安装测量；解包布局是本地测试资料，不是安装器、发行物或1.0.5发布包。

沿用HeroUI3.2.8和已授权Pro1.0.1，未购买/升级。依AGENTS读取本地官方Dropdown `with-icons`、Tabs、Toolbar/ProgressBar例子及当前安装的Pro Sidebar声明，采用已有MenuIcon/tooltip/Mobile；抽屉标题采用当前Sheet组合。官方版本及覆盖边界见[既有官方参考](evidence/step2-round4/official-references.json)和[更新参考](evidence/step3-round2/official-references.json)。本轮没有新官网版本核验；组件不能替代WinUI所有权、系统焦点、信任/安装保护。

[保护核验](evidence/step3-round5/safety.json)重算原目录268源码哈希、473状态，无变化、无本工作树诊断客户端遗留；未购买、导入证书、执行更新样本、安装生产更新、上传、推送或发布。无文档以外用户发行产物，deliverables留空。5189隔离预览用于本轮检查，与生产安装无关。

机器仍为47.38GiB可比环境、原生150%DPI，**不是16GB实机**。本轮不新增标准Release同条件前后性能数据；旧数据仅属对应旧字节。完整172控件/业务实例、全键盘/系统减少动效、DPI/多屏、原生可见帧尾延迟、真实游戏空闲、当前百轮生命周期及各更新阶段资源未补齐。缺产品发布者可信非生产安装包与明确可恢复覆盖目标；真实安装/UAC/占用/迁移/回滚/重启、证书生命周期未验。WindowsAppSDK支持线风险仍交独立复核。当前步骤结果名称仅为“独立窗口可验证”，不是上述缺口已通过。

复核命令：`node docs/ui-update-workflow/verify-step3-round5.cjs`。它只验证复制SHA、构建身份、证据语义/计数、语法和安全记录一致性；即使执行成功也不等于原生8场全部通过或正式版验收通过。
