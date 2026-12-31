# 第4步第5轮：精简复测与界面返修交接

日期：2026-12-08（Asia/Singapore）。起点 `6e7ea92`，指定任务分支。本轮沿用用户“大砍测试、保证基础功能”的范围，不展开完整矩阵。结论：**界面需要修复**，不是原四项目标完成或1.0.5发布批准。

## 本轮结果

[逐项清单](step4-round5-acceptance.csv)、[原生结果](evidence/step4-round5/native-summary.json)、[计数](evidence/step4-round5/counts.json)保留操作、预期、实际和通过/未通过/未验证。

- 五组[基础组件冒烟](evidence/step4-round5/browser/basic.json)通过；三组[图标与侧栏回归](evidence/step4-round5/browser/icons.json)通过，页面脚本异常0。覆盖顶部切换/设置入口、程序化与键盘焦点预热区别、设置切换保存/失败重试/确认取消、更新隐藏恢复/取消重试/安装取消/明确退出，以及九分类展开折叠、560px抽屉真实命中、菜单图标/选中/禁用。它们是真实生产React＋明确内存宿主，不是WinUI集成或安装认证。
- 新鲜Debug构建通过。[身份](evidence/step4-round5/debug-build-identity.json)中的客户端SHA为 `0E34F31027D054EF7AC485E520BAF60517EF3841377D93D3B06B67FAB6AA2AEE`；仅本地未签名诊断布局。
- 原生缓存复测**未通过**：主窗初始等待30秒、设置仅预热、按20秒配置自然等待25秒后，触发 `Natural 20s prepared cache failed to release`，exit1。**尚未进入2×50循环，实际循环数0**，不能借用第2步一次100轮成功称本轮通过。断言检查设置owner或原Core仍存在，但该失败分支未记录两者各自状态；不能据此认定具体保留对象或全部根因。见[原始断言](evidence/step4-round5/native/lifecycle/report/result.txt)。未强制GC/Trim，也未加重试或放宽断言。
- 原生直启＋协调退出场**未通过**：设置入口前两次恢复同窗成功，第三次等待更新窗可见且为前台时超时15014.8ms；现场更新窗可见、同owner、一个worker、进度68%、Installs=0，前台为Kettu PID6692。见[现场](evidence/step4-round5/native/update-exit/report/native-timeout.json)。显式退出和完整Closed终态未走到；不称产品崩溃，也不能仅凭Kettu在前台便认定全部问题来自外部操作。
- Kettu浏览器实际打开5189设置页，HTTP200，[观察](evidence/step4-round5/browser-observation.json)仅证明开发页可见，不证明原生默认尺寸。

两条原生场均保留失败，未重跑以筛选成功。此前[第2步成功场](STEP2-ROUND5.md)、[第3步最终原生4通过/4未通过](STEP3-ROUND5.md)及更早失败保持各自版本和语义，不互相覆盖。

## 交回实施阶段的最小工作

1. 用户本轮提供设置窗口截图，要求默认大小按图中比例、右侧内容大小适中。当前 `SettingsWindow.xaml.cs` 仍为880×640逻辑像素乘DPI、且受工作区85%限制；截图的物理像素不能直接当逻辑尺寸。请在界面实施阶段调整默认尺寸与右侧内容密度，并仅验证默认打开和窄窗不溢出，不重新扩展全DPI矩阵。
2. 用户已[明确确认](evidence/step4-round5/ui-request-resolution.json)：**仅去掉侧栏顶部应用Logo，保留分类图标**；标题栏应用Logo保留。实施阶段据此移除重复品牌图标，不删除九分类图标。该确认覆盖较早`scope.json`中的待澄清记录。本验收步骤没有改产品UI。
3. 定位上述预热到期失败，区分实际owner/Core保留、焦点/悬停重新预热与诊断初始状态；修复或补足可核查归因后，只重跑这个失败检查。复现：`Run-SupplementalNative.ps1 -Mode lifecycle -Name <ui-step4-supplement-新名称> -Package artifacts/ui-step4-supplement-round5-accept-debug`。
4. 设置入口前台超时仍需核查窗口激活/焦点与桌面输入条件；现场不能支持把它改成通过。待前置条件有效后，仅补对应路径。完整命令见[运行索引](evidence/step4-round5/runs.json)。

## 性能记录及限制

[诊断对照](evidence/step4-round5/diagnostic-comparison.json)按同一外部进程组采样方法重算第4轮失败前样本与本轮Debug样本：约1秒采样，实际时间间隔，阶段前后各裁2秒，Private/WS中位数，单核CPU按CPU增量除时间计算。样本均包含客户端和已观察到的后代，不Trim/GC；共享页可能重复计入WS。

| 阶段/指标 | 第4轮旧Debug | 本轮新Debug |
|---|---:|---:|
| 初始阶段Private / WS MiB | 339.64 / 595.45 | 701.66 / 889.14 |
| 初始阶段单核CPU | 0.384% | 60.919% |
| 初始阶段进程数中位数 | 7 | 9 |
| 周期命令耗时p50 / p95 ms | 464.71 / 532.93（100样本） | 无样本，前置失败 |

初始进程数/预热状态不同，当前原生场又提前失败，系统负载与前台并非受控；因此**不是同状态的性能配对，不能据此判定改善、回归幅度或达标**。高CPU是需要定位的诊断线索，不作为真实空闲开销认证。周期命令耗时也不是物理输入到可见帧延迟。新包恢复阶段没有样本，不能做对应比较。

机器仍约47.38GiB、WebView2 159.0.4402.43、Turbo，为可比环境而非16GB实机。用户缩减范围后，本轮没有追加标准Release成对前后测量；[旧标准Release数据](evidence/step4-round3/performance.json)仅属旧字节，原有超门槛不改写。完整172控件/1376组合、全键盘/减少动效、OS DPI/多屏、真实游戏空闲及原生可见帧尾延迟均未补齐。

## 安全、版本与更新边界

沿用已核实的WinUI/.NET8/WebView2/React、HeroUI3.2.8和用户已授权Pro1.0.1。本轮依据AGENTS读取本地官方Dropdown with-icons与Toolbar示例；[既有官方参考及覆盖边界](evidence/step2-round4/official-references.json)仍适用，没有新Pro用法、购买或官网版本核验。

未改更新会话、官方源、完整性/签名、公钥门禁、安装或产品源码。此前受控惰性微软签名字节的正向门禁和Installs=0证据见[第3步交接](STEP3-ROUND5.md)；本轮原生会话为明确受控后端，不下载/安装生产更新。缺产品发布者可信非生产安装包和可恢复目标，真实安装/UAC/占用/迁移/回滚/重启仍未验证。

用户拟将原目录 `E:\Desktop\jinnangmiaoji\jinnangmiaoji_dev` 转正1.0.5；实际受测布局仍1.0.4，未改版本、覆盖原目录、签名、生成发行安装器、上传、推送或发布。不能称1.0.5最终发行包已验收。

[安全记录](evidence/step4-round5/safety.json)重算原目录268源码哈希和473条Git状态，零差异；无本工作树客户端残留。5189预览保留供核查，没有操作其他用户应用。本轮无文档以外用户发行产物，deliverables为空。

复核：`node docs/ui-update-workflow/collect-step4-round5.cjs --verify`。它核验[输入及复制SHA](evidence/step4-round5/inputs.json)、计数、失败分类、诊断统计及文档链接一致性；验证器成功不表示原生场通过。最终验收结论仍由既定独立复核给出。
