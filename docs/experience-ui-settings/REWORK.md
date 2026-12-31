# U 分支返工交接：操作事件生命周期

2026-12-09；基于集成评审提交 `5a2f3f34d91f4349193c76e68cd3493b82354bad`，当前分支 `kettu/edesktopjinnangmiaojijinnangmiaoj`。本次只处理评审退回 U 的需求 5 事件完成结果和需求 3 Escape/焦点复测；不改独立评审结论，不替 A/N 补报通过，不代表整体完成。

## 改动与契约

- `ComponentOperationBridge` 在内置 payload 执行前安装。实际处理函数运行才产生开始事件，使用 `documentToken:sequence`；同一事件的同步回调及返回 Promise 归为同一操作，正常结束、抛错/拒绝分别回传 success/failure。30 秒未完成记 failure，文档退役记 cancelled。初始化也使用独立、可配对的 ID。
- 捕获 `click/change/mousedown` 和既有小抄 Space 快捷键，兼容事件监听器、对象监听器、属性及 HTML 内联处理器。保留原监听器身份、移除、this、返回值；一个文档只建一套弱引用适配器，重注入不叠加。停止观测后保留弱引用移除映射，避免破坏 payload 后续 removeEventListener；文档销毁随之释放。无 DOM 能力的精简宿主跳过可选观测，不阻断业务初始化。
- `ComponentOperationLedger` 每标签最多 120 个 pending，开始限流 120/s，重放记忆有界 2000。只有匹配来源/动作/文档/ID 的 terminal 能结束 pending；terminal 不受开始限流丢弃，`count:false` 不再累计两次。导航、frame 销毁和关页取消未完成项。原有来源 URL、同文档及 documentToken 校验保持不变。
- 通用 Web `send()` 增加 schemaVersion=1 和新 operationId，不能被 data 覆盖。设置消息的 accepted 和 completed 贯穿同一 ID；取消、忙碌/失效返回不标成功。设置重试读取真实保存结果；异步安装、管理、应用、媒体导入和内置更新按钮持有操作 lease，防止 native async void 回调未结束就记完成；被业务捕获后显示的错误通过原操作归为 failure。
- `UiOperationRecord` 只属 U 适配层，用 AsyncLocal 传递上下文、锁保护并发 lease，terminal 最多一次。沿用 A 的 `DiagnosticLog.RecordOperation`，未改共享 sink、容量、schema 或缓存策略。HTTPS 外链等待 Launcher 返回值。窗口控制由 Accepted-only 改为同步命令结果配对。内置插件检查服务保留原有 public `Task` API；新增内部结构化结果适配器读取被服务内部捕获的组件失败/取消，设置按钮据此结算原 operationId，不会把网络/校验失败误记 success。
- 事件只发固定来源、动作、结果、ID 和安全错误码，不采集控件值、输入文本、异常正文、账号密码、二维码或请求响应。源错误码在现有 sink 中仍归一为 `operation.failed`。

边界：组件 success 表示实际回调及其**返回的 Promise** 完成，不冒充远端游戏业务成功。第三方 payload 自行捕获的失败、未返回的 detached 异步任务无法由 DOM 通用适配器推断；其网络请求沿 N 的独立事件记录。设置中的“发出登录/退出/重载请求”同样只表示命令交接，不表示账号已完成远端登录/登出。真实业务结果仍须账号逐场景验证；第三方锁定 payload 未改字节或摘要。

## 本轮证据

| 验证 | 实际结果与限制 |
|---|---|
| x64 Debug / Release Shell | 均成功、0 警告/0 错误；返工后日志 `artifacts/ui-rework-events/shell-debug-return.log`、`shell-release-return.log`。仅工作树候选输出，不是安装器，不覆盖正式输出。 |
| C# 全量回归 | `ui-rework-full-return.trx`：813 通过、0 失败、2 跳过。两项可信签名包测试仍因非生产签名材料缺失跳过。新增生命周期测试覆盖真实注入字符串的 Node 执行、并发 lease、文档取消、重放/畸形消息、限流后 terminal 不丢失；内置更新 adapter 对成功、内部捕获下载失败和取消有结果断言，并验证取消后检查门释放。 |
| 前端 | `npm --prefix src-ui run build` 通过；`node --test src-ui/dev/startup.test.mjs` 14/14。未改组件 API、布局或依赖，复用原 HeroUI 方向。 |
| 实际 WinUI/WebView2 | 返工后 `artifacts/ui-operation-return-final/report/result.txt` 通过；12 组成对事件：设置开关、无效 HTTPS 插件链接失败、真实 sandbox PluginStore 文件安装成功/缺文件失败、延迟 400ms 的 native 控件失败、删除凭据取消、锦囊袋同步成功/抛错/Promise resolve/reject、小抄成功/抛错。同 ID 两条、仅一次 terminal。 |
| Escape / 回焦点 | 同一真实设置 WebView，应用动画开/关各 5 次，CDP Enter 打开与 Escape 关闭，每次等待 Select.Popover 移除和 trigger 重获焦点。此为宿主自动输入，不是物理键盘。 |
| Kettu 浏览器 | 已用运行于 4197 的 Vite 打开 settings、tabs、splash、terminal、overlay 和 update 六个共享 bridge 界面。设置在 1280 宽及 390×844、动画 on/off 检查 Select Escape 与回焦点，无横向溢出；tabs.mute、terminal.view、update.check 保持原动作且新增 schema/ID；Splash 失败仍有真实状态、重试/退出。夹具不连接账号/下载，不替代桌面业务验收。最终设置页 console 无 error。 |
| 资源及用户工作区 | Payload 两文件 bytes+SHA-256 均匹配当前锁；主工作区 HEAD 仍 `6f927facf7603af165c51d26de497673ded24012`，60/60 既有文件指纹未变。最终封印包含全部受跟踪及未忽略新增源码/脚本，不再仅选少量文件。 |

白名单封存：`evidence/rework/identity.json`（源码/候选 DLL/测试/构建摘要）、`operation-events.json`（12 对+10 次 Escape）、`result.txt`、`settings-events.png`。截图仅含隔离合成账号及预期的“缺文件”失败提示；没有真实账号秘密，sandbox vault/profile 不进入提交。Identity 的 source hashes 对应本次返工后的当前源码；`baseHead` 为本分支提交前的集成 HEAD，用来标明它是候选证据。

未隐去早期失败：`ui-rework-full.trx` 的 6 项失败为精简 Node 无 EventTarget，已加能力保护并回归；`ui-rework-full-r3.trx` 有一次原有 LoginProtocolTests stdin 管道关闭失败，`ui-rework-login-repeat.trx` 1/1 和后续两次全量通过，根因仍未完全定位，未改 N 测试掩盖。native r1/r2 是 CDP pointer/滚动坐标路径，r3 是未聚焦 WebView 的 Escape 输入，r4 是 Enter 缺 text 未触发 button 默认 click；保留原报告。采集器改用设置 DOM 命令、真实聚焦 WebView 的 CDP 键入，并未放宽产品 trusted-event 校验；r5/final/final2 通过。以上不能证明物理输入或多 DPI 已通过。

## 复跑

```powershell
& 'F:/VisualStudio/Enterprise/MSBuild/Current/Bin/amd64/MSBuild.exe' src-csharp/Jinnangdai.Shell/Jinnangdai.Shell.csproj -restore -p:Configuration=Debug -p:Platform=x64
powershell -NoProfile -File scripts/Test-UiOperationRework.ps1 -Name ui-events-fresh-name
dotnet test src-csharp/Jinnangdai.Tests/Jinnangdai.Tests.csproj -c Debug -p:Platform=x64 --logger 'trx;LogFileName=ui-rework-full-final.trx' --results-directory artifacts/ui-rework-events/tests
npm --prefix src-ui run build
node --test src-ui/dev/startup.test.mjs
powershell -NoProfile -File scripts/Collect-UiOperationEvidence.ps1 -NativeName ui-operation-return-final -TrxName ui-rework-full-return.trx
```

采集器兼容 Windows PowerShell 5.1，显式校验顶层 JSON 数组未被包装成单对象、12 对和动画各 5 次，验证 Payload/主目录指纹；只复制白名单产物，不复制 WebView profile、vault、插件安装数据。

## 12 项矩阵增量及交还评审

原完整实现矩阵在 `HANDOFF.md`，集成矩阵在 `../experience-integration-review/REVIEW.md`；保持其历史不变。本轮增量为：

| 需求 | 本轮状态 |
|---|---|
| 1、9、10、12 | 不重写启动/Splash/中枢；共享 bridge 编译、前端 14 项及六界面打开检查回归通过；生产启动/复开完整验收沿既有待验。 |
| 2、4、7 | 原过渡/卡槽/设置布局保留；设置操作事件及真实 sandbox 安装成功/失败已补证；真实全业务实例/计数场景仍待最终验收。 |
| 3 | 本次 Escape/回焦点不稳定疑点在浏览器及宿主 10 次复测未重现。物理键盘、100/125/150/200% 与混合 DPI 仍待验。 |
| 5 | U 的非 initialize 强制 Accepted 缺陷已移除；组件及设置有同 ID 开始/完成/失败/取消和回归证据。第三方未返回异步业务的可观测边界如上，不能称全部真实游戏业务已验。 |
| 6 | N 的真实 Steam/GitHub 定向加速、21 入口登录后矩阵仍未交付/待验，不在本轮修改系统网络或索取账号。 |
| 8、11 | A 的匹配 B1/C Release 性能、内存/句柄/线程及缓存清理待验；本轮未重跑 600 秒，不继承历史冒烟为验收。 |

下一步仅由 Kettu 路由至独立评审。建议复核重注入后的监听器移除、返回 Promise 结算、设置 async void lease、terminal 限流与日志脱敏；未自动开新评审会话。主目录安全整合仍归集成步骤，本轮只在指定分支提交，不切分支/push/PR/发布。
