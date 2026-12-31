# v1.0.3 实施与验证记录

<!-- v103-installer-repair-validation-20261129 -->

## 2026-11-29 安装器修复候选

版本仍为 **1.0.3，未发布**。本次补齐运行环境检测、经确认后的官方下载与微软安装向导入口、安装维护限时及会话日志。详情与边界见 [安装器修复报告](../artifacts/installer-repair-20261129/installer-repair-report.md)，精确源码、证据及产物绑定见 [evidence.json](../artifacts/installer-repair-20261129/evidence.json)。

| 本次实际验证 | 结果 |
| --- | --- |
| Debug 严格 solution 构建 | 退出码 0 |
| Debug / Release 全量测试 | 各 **599 / 599**，无失败、无跳过 |
| 完整 Windows PowerShell 5.1 发布构建 | 退出码 0；AOT、Inno 无警告、签名和全部附件生成完成 |
| 依赖元数据 / 原生助手 | **7 / 7**、**10 / 10** |
| 真实微软 .NET 8.0.34 x64 下载 | 28,451,136 字节；SHA-512、Windows 签名及微软组织身份核验通过；未执行安装 |
| 分发清单 / 实际 ZIP / 未知源码阻断 / 英文兼容附件 | 通过 |
| 当前包内置完整 WebView2 | **没有**；只有 SDK / Loader，检测后复用可用系统环境 |
| 实际安装 / UAC / 重启 / 安装界面 | 未执行，保留隔离环境验收 |
| v1.0.2 文件覆盖模拟 | 未执行：缺少旧 ZIP，结果字段为 `false` |

| 当前产物 | 大小（字节） | SHA-256 |
| --- | ---: | --- |
| `锦囊妙计_Setup_v1.0.3.exe` | 41,009,640 | `8036A220653CAC018E1B9574B63787A400382369889C1EE0F220D2B6DA0D36C1` |
| `锦囊妙计_免安装_v1.0.3.zip` | 49,139,451 | `EEFECAA1962C1D157BD8D8E32F6E885E305E01DCD23ED9821717646D6F45602C` |

本次建立的是源码、构建和后台依赖检查与这些产物的对应关系，不能替代真实安装、游戏及全部原生 UI / 长测。用户日志已补齐安装体验改动，既有自签名证书信任边界保持不变。未安装软件、修改运行时或发布 Release。

**以下为 2026-11-28 文案核验及更早的历史记录；其中“当前文件”“最近测试”和哈希均指原记录时间，不表示上表候选。**

---

<!-- v103-changelog-final-validation-20261128 -->

**本次核对日期**：2026-11-28（America/Los_Angeles）  
**客户端版本**：1.0.3，未发布  
**文案状态**：[用户更新日志](RELEASE_v1.0.3.md) 已合并定稿；[逐项核对表](CHANGELOG_AUDIT_v1.0.3.md) 记录基线、改动和冲突处理。软件发布验收仍未全部完成。

本页顶部为本次核验结论，末尾折叠区保留早期原始记录。旧记录中的“最终产物”“本轮通过”和包哈希只对应各自构建，不代表当前同名发布包。

## 公开版本对照与用户文案范围

已读取用户指定的 [GitHub v1.0.2 Release](https://github.com/Clarrycy/jinnangmiaoji/releases/tag/v1.0.2) 及官方 Release API，用户日志以该正文为版本基线，增加 v1.0.1 / v1.0.2 / v1.0.3 三版本体验对比。v1.0.1 信息仅采用 v1.0.2 正文中的回顾；未被公开说明单列的项目标为「未单列」，不按缺失推定功能不存在。

原始正文和元数据保存于 [基线正文快照](../artifacts/changelog-final-20261128/github-v1.0.2-release-body.md)、[基线 API 元数据](../artifacts/changelog-final-20261128/github-v1.0.2-release.json)。本地 v1.0.2 历史记录保持原样。用户日志只包含版本对比、功能、体验、修复与使用提示，不包含代码行数、涉及的源码文件清单及内部构建证据；相关技术材料留在本页和核对表。

## 源码验证与发布包的对应关系

最近完整的全渠道修复报告为 [锦囊袋与自定义背景修复记录](../artifacts/background-feature-20261128/channel-background-repair-report.md)，指纹绑定于 [all-channels-repair-evidence.json](../artifacts/background-feature-20261128/all-channels-repair-evidence.json)。其中记录了 Debug / Release 各 558 项测试、完整发布构建和双运行时 40 项隐藏原生用例通过。

**本次核对发现该报告的包指纹与当前输出不同。** 该证据清单中源码、夹具和报告文件均匹配；差异为 `Jinnangdai.Client.dll`、`Jinnangdai.Resources.dll`、`release-manifest.json` 和两个发布包。未根据同一版本号、相近时间或部分源码匹配将旧测试绑定到新包，也未重新生成、安装或发布软件。

| 文件 | 全渠道报告绑定的 SHA-256 | 本次读取当前文件的 SHA-256 |
| --- | --- | --- |
| `锦囊妙计_Setup_v1.0.3.exe` | `82AF93EF57F27A05B9CD005B63AFA9B57C6BCA24D1DCBCD90EBA9C5BA4385C18` | `89AD62A3E82AC22C189D405EC0BDCDA3F813DA001C896CF67368B3707DD87E13` |
| `锦囊妙计_免安装_v1.0.3.zip` | `951CB1CDB8BC044FE775CCE97334335BEBEBD0BBC2D3B06E9DDF6AD4AE241D39` | `AE0F91412FD9D2DBD0ABA71F28091E0C77A7DE3D204C119791C51BD12AF08E3A` |
| `Jinnangdai.Client.dll` | `A5A3134DD9DE1B6659D3F2C705B15AFAD3AE13A869E65E12ACA71D001D9E5AEC` | `4A05EA82E08996D4F4C9E7B9EC4ED627D55042BE29F4097A62D3BC65D49BD194` |
| `Jinnangdai.Resources.dll` | `7A976D084F41916D767B2D1AB8DB677418EC0C81432FE82936C6D35E5A404703` | `AF1C5E06813966B441C471C43DF07BCE3A476F73567F135B05E046A90FD2FA3C` |
| `release-manifest.json` | `50BBBC52F53F6BE61A7D64BB6528F9801FBCCC063368EBADC6FF05BB0DA4171E` | `34E4289B4902649C9E49297D06DA067E1EBAE7BF4A463E4C8E46602156659D35` |

当前安装包 39,469,736 字节，免安装包 49,131,509 字节。启动器与客户端文件版本均为 `1.0.3.0`。上述是核对时的文件身份记录，不能据此宣布包的全部运行验收通过。

## 最近已记录的源码阶段验证

以下结果经日志及 JSON 复核，本次文案任务没有重新执行这些测试。

| 项目 | 已记录结果 | 证据 |
| --- | --- | --- |
| Debug 严格 solution 构建 | 退出码 0 | [构建日志](../artifacts/background-feature-20261128/all-channels-debug-build.log) |
| Debug 全量测试 | 558 / 558，0 失败、0 跳过 | [测试日志](../artifacts/background-feature-20261128/all-channels-debug-tests.log) |
| 完整 Release 构建入口 | `All Tasks Succeeded!`；含严格编译、558 项测试、AOT、加密资源、ZIP、安装器编译及签名步骤 | [完整日志](../artifacts/background-feature-20261128/all-channels-release-build.log) |
| 相关定向测试 | 103 / 103 | [定向日志](../artifacts/background-feature-20261128/all-channel-targeted-tests.log) |
| 当前运行时隐藏原生用例 | 20 / 20，159.0.4402.13 beta | [用例结果](../artifacts/background-feature-20261128/all-channels-current.json) |
| 独立 Stable 隐藏原生用例 | 20 / 20，158.0.4370.45 | [用例结果](../artifacts/background-feature-20261128/all-channels-stable.json) |
| 该报告绑定候选的发布清单、ZIP、旧英文兼容附件及 1.0.2 文件覆盖模拟 | 记录为通过；没有执行实际安装器 | [原包验证](../artifacts/background-feature-20261128/all-channels-package-validation.json) |

40 项用例为五渠道（官服、4399、QQ 大厅、百度、360）× 两个运行时 × 顶层 / 三层 iframe × 组件面板及图片 / 视频媒体两类。组件用例检查真实内置锦囊袋面板与观星按钮防重，媒体用例使用游戏引擎和隔离背景夹具。未使用生产账号，不能写成五渠道真实登录或完整对局通过。

## 本次对当前输出的后台文件校验

执行 `pwsh -NoProfile -File scripts/validate-csharp-release.ps1`，退出码 0。只读取输出，并在新建临时目录中解压、写入验证夹具；没有启动客户端窗口或安装程序，没有操作生产数据。旧通用验证 JSON 已保存至本次证据目录。

| 项目 | 本次结果 |
| --- | --- |
| 当前 `dist-win-x64` 分发清单与 SHA-256 | 通过 |
| 当前实际免安装 ZIP 解压后清单与 SHA-256 | 通过 |
| 未知 `.cs` 文件阻止覆盖预检 | 通过 |
| 当前中文包与旧英文兼容附件逐一哈希匹配 | 通过 |
| 当前启动器、客户端文件版本 | 均为 1.0.3.0 |
| 本次 1.0.2 → 1.0.3 覆盖模拟 | **未执行**：当前 `installer_output/` 缺少脚本所需的 v1.0.2 ZIP，结果字段 `overlaySimulationValidated=false`；不据退出码 0 标记该项通过。 |
| 实际安装器、实际在线更新、可见 UI 和运行长测 | 未执行 |

本次证据：[文件校验日志](../artifacts/changelog-final-20261128/package-validation.log)、[结构化结果](../artifacts/changelog-final-20261128/package-validation.json)、[原通用验证记录备份](../artifacts/changelog-final-20261128/previous-release-validation.json)。历史覆盖模拟的通过仍有效地描述原候选，不能替代当前包的缺失检查。

## 版本、数据及交互口径

- 客户端版本保持 1.0.3；[组件锁文件](../csharp-components.lock.json) 为锦囊袋 1.7.3、小抄 1.20.0，未在文案核对中更新组件或用户脚本。
- 主题最终统一为 HeroUI 风格；内置组件与市场目录两个设置区域已移除，安装入口默认展开并保留本窗口手动折叠。
- 受管理网页最终嵌入所属标签；网页授权为每次请求的独立临时 Profile。早期固定 `login-sheet` 方案不作为当前行为。
- 旧容器目录保留且不复制 Chromium 内部数据库；凭据库继续复用。新 Profile 不保证直接继承旧浏览器会话或尚未迁入独立清单的市场安装标记。
- 自定义背景依赖「牌局背景更换」插件；图片限 50,000,000 字节，视频限 300,000,000 字节，需系统支持的编码。素材与选择共享，保存不强制选中；实际入口为背景列表第二项。
- 背景媒体正式传输使用控制器专属映射及租约；早期 WebResourceRequested 媒体方案仅为历史，不能混写为最终方案。
- WPF 安装界面及卸载逻辑有改动；当前 Setup 包由 Inno Setup 生成。未将 WPF 视觉改动宣传为当前 Setup 包完整换肤。
- v1.0.2 已有的错峰、GPU、后台内存、加密资源合并和更新渠道规则写为延续 / 完善，未重复宣传为新增。

## 尚未完成的发布验收

| 范围 | 状态与边界 |
| --- | --- |
| 当前精确包的完整运行验证绑定 | 尚未建立。文件清单通过不代替源码测试 / 原生运行与当前二进制的一致性验证。 |
| 真实渠道登录、扫码、授权、退出重登及昵称 | 未使用生产账号验收；隔离桥接用例不替代真实服务。 |
| 真实牌局背景、各编码与完整游戏操作 | 未完成端到端；40 项隔离用例确认宿主媒体路径和纹理渲染。 |
| 代表性皮肤动作 / 语音、真实聊天 / 搜索输入、PVE 完成返回至少 20 次 | 仍待实际游戏验收。 |
| 当前包三主题、480 / 683 / 960 / 1366 / 2560 DIP、100% / 125% / 150% / 200% DPI、1 / 4 / 8 标签 | 未完成完整当前包矩阵；不挪用旧包截图作当前通过证据。 |
| 当前包两运行时 iframe / 子页面循环、故障注入、最大化 / 还原 / 最小化 / F11 | 未全部重跑；历史修复报告有旧包通过证据，作用范围保持为原指纹。 |
| 两运行时 4 标签 GPU 关闭 20 分钟、8 标签 GPU 开启 30 分钟；真实双开 / 四开各 8 小时 | 当前精确包未完成。 |
| 并发窗口操作停顿 | 历史记录有 3562 / 3285 / 3739 / 4076 ms 调度延迟，尚未完成归因；后续串行用例通过不等同修复。 |
| Private Bytes 下降至少 20%、启动增幅不超过 15%、长期无持续增长 | 当前包缺少有效同机基线，不标记达标，不排除慢速泄漏。 |
| 当前包覆盖模拟、实际全新安装 / 升级 / 卸载、干净系统与真实在线更新 | 覆盖模拟本次缺少旧 ZIP；其余未执行。 |

以上待验收项不影响“文案已定稿”的判断，但阻止将软件写成“全面验收通过”“永不崩溃”或“已经正式发布”。继续遵守用户要求：测试不打扰正常电脑使用，不激活窗口、不更改 DPI / 分辨率，不操作生产账号。

## 历史报告索引

- [v1.0.2 基线](RELEASE_v1.0.2.md)
- [全局主题与多开性能实现](../artifacts/heroui-performance/IMPLEMENTATION.md)
- [单行标签栏与脚本稳定性](../artifacts/native-stability/STABILITY-REPORT-2026-11-27.md)
- [功能逻辑巡检](../artifacts/logic-audit/巡检报告-2026-11-27.md)
- [渠道子页面修复](../artifacts/v103-repair/渠道子页面修复报告-2026-11-27.md)
- [iframe 原生崩溃根因、转储与旧候选验证](../artifacts/v103-frame-repair/1.0.3原生崩溃修复与验证报告.md)
- [游戏空间调整](../artifacts/v103-game-space/游戏空间调整说明.md)
- [版本、昵称与设置数据修复](../artifacts/settings-fix-20261128/report.md)
- [实验性背景初期实现](../artifacts/background-feature-20261128/交付报告.md)
- [背景选择器与设置通知](../artifacts/background-feature-20261128/selector-report.md)
- [全渠道面板与媒体修复](../artifacts/background-feature-20261128/channel-background-repair-report.md)

<details>
<summary>历史实施记录（仅对应各阶段源码与候选包；不代表当前发布验收）</summary>

## v1.0.3 实施与验证记录

**记录日期**：2026-11-26  
**客户端版本**：1.0.3  
**结论**：代码与本地发布包已完成，自动测试和下列 WebView2 本地测试通过；真实账号、皮肤、PVE、长时运行及实际安装验收仍待完成，不能将本记录视为全部发布验收通过。

### 自动测试与构建

- 执行 `./build-csharp.ps1 -NoPause`，结果为 `All Tasks Succeeded!`。
- 全套 C# 测试 **324 项通过，0 失败，0 跳过**；相对 v1.0.2 的 277 项新增 47 项。
- 覆盖市场安装与明确卸载、旧账号标记合并、并发保存、保存失败、备份恢复、原会话槽位、组件快照、较旧下载覆盖保护、认证清理范围、公共资源有效期及完整性、无响应与退出区分、场景诊断释放与隐私过滤等行为。
- 使用锦囊袋 1.7.3 的实际冻结市场模块验证 `subscribe` 安装/卸载事件，不通过替换冻结 API 或复制账号存储实现同步。
- x64 客户端和安装包构建成功。启动器与客户端文件版本均为 `1.0.3.0`，NativeAOT 编译器使用 8.0.33。构建仍有现有代码与测试样式警告；本地 WebView2 测试项目另有 WindowsBase 引用版本警告，均未导致错误。
- 构建日志：`artifacts/v103-build.log`；测试工具构建日志：`artifacts/v103-smoke-build.log`。

### 内置组件锁定

原更新源核对后，内置载荷及发布锁定清单一致。构建在打包前核对文件长度和 SHA-256；原始脚本继续通过加密资源 DLL 随包交付。

| 组件 | 锁定版本 | 字节数 | SHA-256 |
| :--- | :--- | ---: | :--- |
| 锦囊袋 | 1.7.3 | 9,897,872 | `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f` |
| 小抄 | 1.20.0 | 345,027 | `92da1723557cffb05dc06b80078b7906657803861514c2d226b06e4ff332ec10` |

来源和宿主契约记录于根目录 `csharp-components.lock.json`；`scripts/sync-csharp-components.py` 用于重新核对与同步，构建强制校验锁定载荷。本轮验证针对这两个具体版本，不代表未来未知上游版本已完成游戏兼容验收。

### 真实 WebView2 的本地测试

本机可用 WebView2 为 **159.0.4402.13 beta**。以下均使用临时独立用户目录及本地页面，不登录玩家账号；不能替代稳定版 WebView2、真实游戏页面和各渠道登录的验收。

| 测试 | 实际结果 | 证据 |
| :--- | :--- | :--- |
| 完整内置组件 | 实际注入锦囊袋 1.7.3、小抄 1.20.0；市场安装后重载保留，卸载后重载移除，其他偏好保留；读取到 6 个市场条目。最终 Core 构建后已重跑通过 | `artifacts/v103-components-smoke.log`，`COMPONENT_PERSISTENCE_OK` |
| 官服域名的本地 Laya 页面 | 50%、100%、150% 缩放；按钮真实点击、控制点拖动、内容层变化及关闭恢复通过 | `artifacts/v103-viewport-smoke.log`，`VIEWPORT_PASSED web.sanguosha.com` |
| 4399 域名的本地 Laya 页面 | 同上；域名映射到本地测试页，未操作真实官服或 4399 游戏 | 同日志，`VIEWPORT_PASSED game.4399iw2.com` |
| 四标签短时负载 | 4 个模拟 Canvas 标签运行 30 秒，GPU 和错峰加载开启，启动约 941ms；低内存与恢复正常模式切换完成，后台保持运行，未报告进程故障 | `artifacts/v103-multitab-smoke.log`，`MULTITAB_OK` |

缩放测试测得边界误差约 **0.015 CSS 像素以内**；100% 时可用宽度与内容宽度相差约 0.4 像素，未侵占预留右侧区域。这是本地固定几何用例的结果。

四开测试没有 v1.0.2 同设备同场景的对照组，不据此宣称 CPU 或内存减少某个百分比。30 秒测试不能证明双开、四开各 8 小时稳定。

### 发布目录与覆盖模拟

最终构建后执行 `./scripts/validate-csharp-release.ps1`，记录于 `artifacts/v103-release-validation.json` 和 `artifacts/v103-release-validation.log`。

| 检查 | 结果 |
| :--- | :--- |
| `dist-win-x64` 发布清单、允许文件和 SHA-256 | 通过 |
| 解压实际 v1.0.3 免安装 ZIP 后重新检查 | 通过 |
| 安装目录及 ZIP 不含工程源码、原始业务脚本、调试产物、散落语言目录或独立 PRI/XBF/WINMD/MUI | 通过发布规则检查；资源保存在有效加密资源程序集内 |
| 在临时目标目录注入未知 `accidental.cs` | 覆盖预检按预期阻止，未删除未知文件 |
| 解压保留的 v1.0.2 便携包，按实际发布清单复制并执行官方淘汰文件迁移 | 最终目录验证通过；属于覆盖模拟，未修改用户现有安装 |
| 中文包与旧英文兼容附件逐一核对哈希 | 内容一致 |
| 启动器及客户端版本元数据 | 均为 `1.0.3.0` |
| 执行实际安装器、全新环境运行或真实自动更新 | **未执行** |

生成的正式包：

| 文件 | 字节数 | SHA-256 |
| :--- | ---: | :--- |
| `installer_output/锦囊妙计_Setup_v1.0.3.exe` | 38,985,144 | `1ec9f58911eb839994e973bb2413b39119cc3a28a4181f6815c370b1cddb8bc3` |
| `installer_output/锦囊妙计_免安装_v1.0.3.zip` | 49,631,696 | `ba8988af4ccca0411e1d9d39b4c6a1552421c1a6894dee05e0a409a2032fb282` |

旧名兼容附件位于 `artifacts/update-compat/v1.0.3/`。GitHub Release 和 `v1.0.3` 标签未由本次操作创建或发布，仍由维护者执行；兼容旧更新器时需同时上传对应英文附件。

### 数据边界与迁移限制

- 市场安装记录保存在用户目录 `%APPDATA%/jinnangdai-micro/marketplace-installs.json`，带原子保存与 `.bak` 备份。仅共享安装标记和明确卸载记录；其他账号存储继续隔离。
- 旧目录按原账号和原页面来源首次进入时迁移。未对所有 Chromium 账号数据库做离线扫描；尚未重新进入的旧目录会在以后首次进入时合并。新建标签使用新身份，找回原数据需恢复原账号标签或最近关闭记录。
- 其他正在运行的页面在下次重载时应用安装清单和组件变更，不为同步而重载牌局。
- 退出登录仅处理已确认的认证键和 Cookie；官服采用原 CAS 退出入口。对未知渠道认证数据不做全量网页存储清理。真实扫码、官方登录、其他渠道退出是否完整仍需逐项验证。
- WinUI 必须从磁盘加载的原生资源会准备到用户运行缓存，安装目录与便携包保持合并；未宣称原生资源可以全部在内存中运行。
- `winui-docs/` 继续由本机 `.git/info/exclude` 忽略，本次文档留在本地，不更改跟踪策略。

### 发布前待验收

1. 所有现有渠道的扫码、官方登录、退出重登和会话恢复；官服、4399 必测。覆盖离线启动、异常退出、客户端升级、资源清理后插件保留。
2. 使用真实代表性皮肤核对背景点击、攻击/技能动作和语音，覆盖适配开启/关闭、后台返回和场景替换，尊重静音选择。
3. 真实 PVE 结算、完成及返回主界面至少连续 20 次；记录无响应、资源失败、脚本错误和进程退出，确认无误判重载。
4. 真实双开、四开各运行 8 小时；验证后台账号在线、异常恢复限流及插件清单保留。
5. 稳定版 WebView2 和目标 Windows 环境，实际安装器全新安装、v1.0.2 覆盖升级、便携包覆盖与用户配置保留；干净环境不依赖仓库启动。
6. Release 发布后验证正式版、Beta、Dev 各自仅发现本渠道更高版本，确认中文附件和旧英文兼容附件的在线下载入口。

当前没有真实账号中的皮肤与 PVE 复现证据。版本说明只描述已做的宿主修正和本地验证，不将上述问题写成「已彻底修复」。

---

### v1.0.3 追加实施与验证：插件管理、全局主题与加载稳定性

**本轮日期**：2026-11-26（America/Los_Angeles；工具日志使用执行主机时区，因此可显示 2026-11-27）  
**版本**：仍为 1.0.3；以下最终包信息取代上文较早一轮构建的包哈希，原记录保留。

#### 实际实现

- 原生 WinUI 设置导航调整为八个分组；新增 Classic / HeroUI 风格、System / Light / Dark 颜色模式和动画设置。主题服务同步客户端窗口，跳过游戏 WebView，使用原生淡入过渡；关闭窗口后停止主题回写。
- 设置主页增加外观入口与预览，账号列表使用不含密码的摘要和自适应卡片，不为显示列表解密密码；身份不一致时拒绝更新昵称。
- 修复内容宽度驱动父滚动容器边距的布局反馈，改用容器自身可用宽度并检查差异后写入。此问题在真实窗口激活时曾表现为原生 InvalidCastException / FileNotFoundException，修复后原生检查通过。
- 插件管理区提供内置组件、共享市场目录及安装清单、自定义插件和默认收起的安装入口；安装、更新、开关与卸载不自动重载全部标签，显式选择「应用并重载」后只重载所选页面。
- 自定义脚本在文档创建前注册独立管线，支持已列出的常见 user.js 声明、依赖和资源准备、GM 命名空间与声明权限、菜单及失败诊断；不承诺完整 Tampermonkey 兼容。
- 缓存未命中直接交给浏览器，响应后按原公开缓存规则限量写入；新增导航慢加载提示及过期任务检查。

#### 自动测试、构建和原生 UI

| 检查 | 本轮实际结果 / 证据 |
| :--- | :--- |
| `./build-csharp.ps1 -NoPause` | `All Tasks Succeeded!`；`artifacts/v103-expansion-build.log` |
| 全部 C# 测试 | **354 通过、0 失败、0 跳过**，比此前 324 项增加 30 项；随完整发布构建执行 |
| Release x64、NativeAOT 启动器、加密资源 DLL、Inno Setup 与 ZIP | 构建成功；启动器和客户端文件版本均为 `1.0.3.0` |
| 原生设置窗口 Debug smoke | `artifacts/v103-ui/result.txt`：`NATIVE_SETTINGS_OK`，没有游戏账号或真实设置写入 |
| 多窗口主题 | 两个真实设置窗口；Classic/HeroUI × Light/Dark/System 全部通过，含有动画和无动画路径 |
| 原生页面布局 | 宽度 480、683、960、1366、2560 像素下遍历全部八个页面，无加载异常；账号卡片未超出父容器 |
| 未提交状态 | 展开安装入口写入测试文本，切换主题及插件运行状态后仍为同一输入控件和原文本 |
| 账号卡片截图 | `artifacts/v103-ui/accounts.png`，使用临时虚构账号，包含长昵称换行与无昵称状态，已人工查看 |

自动测试增加配置默认值、匹配规则、声明解析、依赖准备失败回滚、更新身份/启用状态、损坏索引保护、市场元信息/卸载优先、显式页面命令、账号摘要、缓存未命中/响应保存/取消/截断/安全响应规则，以及在真实 JavaScript 引擎中执行运行时机、权限、资源、菜单、请求和存储隔离行为。

构建仍有空引用、引用比较、缓存流参数捕获及 smoke 项目的 WindowsBase 引用版本警告，没有构建错误。原生 smoke 的宽度检查不能替代 100%–200% DPI、混合显示器、所有弹窗交互及系统减少动画设置的完整实测。

#### 真实 WebView2 本地用例复核

本轮使用 WebView2 **159.0.4402.13 beta** 和独立临时配置，未登录真实游戏账号。

| 用例 | 实际结果 / 日志 |
| :--- | :--- |
| 自定义插件 | `CUSTOM_PLUGIN_OK document-start UI style noframes menu persistence isolation independent-failure`；`artifacts/v103-expansion-custom-smoke.log` |
| 完整内置组件与市场持久化 | `COMPONENT_PERSISTENCE_OK`；锦囊袋 1.7.3 / 小抄 1.20.0，6 个市场条目；`artifacts/v103-expansion-components-smoke.log` |
| 官服域名本地 Laya 页 | 50% / 100% / 150%、真实点击和拖动、场景内容层变化及关闭恢复通过；`VIEWPORT_PASSED web.sanguosha.com` |
| 4399 域名本地 Laya 页 | 同上；`VIEWPORT_PASSED game.4399iw2.com`；共同日志 `artifacts/v103-expansion-viewport-smoke.log` |
| 四标签短时模拟 | 4 标签、30 秒、GPU/错峰加载开启，后台心跳保留、低内存恢复正常、无进程故障；`artifacts/v103-expansion-multitab-smoke.log` 中 `MULTITAB_OK`，启动约 860ms |

缩放用例最大边界误差约 0.015 CSS 像素。上述域名映射到本地测试页；短时模拟数据没有修改前对照，不能据此宣称真实游戏性能提升比例或 8 小时稳定性通过。

#### 最终发布包与目录检查

再次执行 `./scripts/validate-csharp-release.ps1`，输出 `artifacts/v103-expansion-release-validation.log` 与 `artifacts/v103-release-validation.json`：

- `distributionValidated`、`zipValidated`、`unknownSourceBlocked`、`overlaySimulationValidated`、`compatibilityAliasesMatch` 均为 `true`。
- 发布目录和实际 ZIP 通过运行文件清单与哈希检查，没有工程源码、原始业务脚本、PDB、独立 PRI/XBF/WINMD/MUI 或散落语言目录；原生必需资源保留在有效的加密资源 DLL 中，启动时准备到用户运行缓存。
- v1.0.2 解压覆盖模拟通过，未知工程文件按预期阻止更新，没有按扩展名删除未知用户文件。
- `actualInstallerExecuted` 为 `false`：本次生成实际安装器，但未执行安装器及其注册、快捷方式和发布者证书操作。

| 最终包 | 字节数 | SHA-256 |
| :--- | ---: | :--- |
| `installer_output/锦囊妙计_Setup_v1.0.3.exe` | 39,050,040 | `914C59700D247F0623F99FF7D5CF9F935E38318E84B0876AB1D6B5E182EC5D0E` |
| `installer_output/锦囊妙计_免安装_v1.0.3.zip` | 49,712,935 | `C400AF4B77772560E593C68FA92586E45A317EFE5C84818825CEF7F6EC1D9A2C` |

旧英文兼容附件位于 `artifacts/update-compat/v1.0.3/`，与对应中文包逐字节哈希一致。没有创建、推送标签或发布 GitHub Release。文档仍由本机 `.git/info/exclude` 忽略，原有章节保留，本节仅追加。

#### 仍待发布验收

1. 真实官服和 4399 及其他渠道登录、真实插件功能界面/菜单/更新应用、皮肤点击动作及语音、PVE 完成与返回连续至少 20 次。
2. 双开、四开各 8 小时真实游戏，全部 DPI/混合显示器及系统减少动画设置，稳定版 WebView2 与目标 Windows 环境。
3. 同设备同真实场景至少三轮修改前后耗时、CPU、进程树内存对比。本次缓存行为测试与短时模拟不替代性能对照。
4. 实际安装器全新安装、旧版本覆盖升级、干净机器启动及已发布 Release 的三个独立渠道在线更新。

上述事项没有完成，继续作为发布门槛保留；本轮没有将未复现的上游或真实游戏故障写成已彻底修复。


---

### 追加验证：游戏输入框点击错位修复（2026-11-27）

#### 复现与修改边界

- 使用实际游戏发布的 Laya 核心引擎，以及完整内置锦囊袋 1.7.3 / 小抄 1.20.0，在独立临时 WebView2 配置中复现。域名映射为本地页面，没有读取玩家账号或 Cookie。
- 修复前，锦囊袋鼠标修正就绪后，客户端退出共用鼠标矩阵修正，Laya HTML 编辑框仍使用旧的 `_canvasTransform`；25% 缩放的单行输入样例边缘偏差为 **433.955 CSS 像素**。原始证据：`artifacts/input-alignment/before-runtime.log`。
- 增加独立编辑框定位，按 Canvas 可见几何、场景和控件变换、内边距及定位父容器换算。没有覆盖用户文字、焦点、选区或鼠标事件；不再修改已经由运行时负责的鼠标矩阵。
- 已聚焦控件和页面恢复时同步迁移 Laya 按方法标识注册的编辑回调，避免定位丢失或失焦后遗留回调。引擎延迟加载、替换和第一次点击前均重新确认绑定；页面离开解除客户端探测和事件。
- 适配观察器跳过引擎编辑容器及子元素的样式变化，避免编辑期间逐帧触发整页适配/侧栏发现。

#### 实际完成的检查

| 项目 | 实际结果 / 证据 |
| :--- | :--- |
| 完整 C# 回归 | **371 通过、0 失败、0 跳过**，比上一轮 354 项增加 17 项；`artifacts/input-alignment/tests.log` |
| 新增行为断言 | 编辑框投影、内边距、舞台变换、父容器偏移/缩放/滚动、旋转 Canvas、鼠标修正所有权、延迟/替换引擎、Canvas 替换、生命周期、上游包装、无效几何、普通 HTML 排除、焦点/选区/组合状态不改写、定时回调迁移和编辑样式不触发适配 |
| 真实 WebView2 | **159.0.4402.13 beta**；官服/4399 域名本地页 × 完整内置组件/客户端回退 × 25%/50%/100%/150% × 单行/密码/多行，48 组真实点击与 `Input.insertText` 输入检查通过 |
| 输入框定位 | 48 组最大边缘误差 **0.01025 CSS 像素**；`artifacts/input-alignment/after.log` |
| 编辑期间变化 | 每组追加场景位移并保留文字及焦点；另验证关闭适配、页面离开/恢复、父容器位移、替换 Canvas；失焦后控件回调数量为零 |
| 原有缩放交互 | 按钮命中、控制点拖动、场景边界和关闭恢复复核通过；`artifacts/input-alignment/viewport-regression.log` |
| 最终 Release x64 | `./build-csharp.ps1 -NoPause` 完成，包含 371 项回归与中文/英文兼容发布包；`artifacts/input-alignment/release-build.log` |
| 发布目录与覆盖模拟 | `./scripts/validate-csharp-release.ps1` 通过；目录/ZIP、工程文件阻止、v1.0.2 覆盖模拟、兼容附件哈希均通过；`artifacts/input-alignment/release-validation.json` |

选区与组合状态的保留有 JavaScript 行为断言；本轮没有进行真实中文输入法组合/候选窗口的人工验收。真实聊天、搜索、房间等具体游戏界面和各渠道账号流程，以及前文的长期运行、真实安装器和 DPI 矩阵仍待验收。

#### 本轮最终发布包

以下为包含输入框修复的本轮产物；前文同名包的哈希作为历史验证记录保留。版本仍为 **1.0.3**，没有发布 GitHub Release。

| 文件 | 字节数 | SHA-256 |
| :--- | ---: | :--- |
| `installer_output\锦囊妙计_Setup_v1.0.3.exe` | 39,097,480 | `C748145BA0406308EF6E67ACD5E01EA48B92D30ECBAFF39FC65BD4AB94D3711E` |
| `installer_output\锦囊妙计_免安装_v1.0.3.zip` | 49,750,400 | `FFFB2B66C39170C204E1BD018B565E5013C94C2D18317A1BE0AA01E0D2E8F5C0` |

旧英文兼容附件与对应中文包哈希一致。结果摘要保存在 `artifacts/input-alignment/result.json`。`winui-docs/` 继续保留本地忽略策略，旧版更新内容没有删除。

---

### 追加验证：构建警告修复与发布检查（2026-11-27）

#### 实际修复

- 原构建日志退出码为 0、371 项测试通过，存在 CS9107、CS8602、两处 CS0252，以及 Inno Setup 卸载项缺少 RunOnceId 的警告；WinUI 两轮编译中的重复输出没有重复计数。
- 临时缓存流改用普通构造函数；同步释放、异步释放、重复释放均清理本次资源及元数据。临时下载取消时先结束独占下载并释放响应流，再清理部分文件，避免后台任务继续向已经清理的目录写入。共享缓存的下载合并语义保留。
- 窗口资源策略保存实际订阅的 AppWindow，存在实例时订阅并同步初始最小化状态，关闭时解除同一实例的事件。两个遮罩改用显式引用相等判断，保留背景与内部控件的点击区别。
- 证书卸载项增加固定、不含版本号的 RunOnceId。独立 WinForms WebView2 验证工程在解析引用前排除未使用的 WPF 程序集；输出与 deps.json 均不再包含 WebView2.Wpf，Core、WinForms 和原生加载器保留。
- 全量严格编译额外发现两处 xUnit2009 / xUnit2017 断言分析器警告，已改用保持原有含义的 DoesNotContain 断言。
- 构建和发布调用同时启用编译器警告失败与 MSBuild 警告失败；Inno Setup 使用 JSONL 诊断，退出码为 0 但存在警告时同样阻止发布。缺少安装器编译器在开始构建前报错；签名和证书导出 API 错误不再静默忽略。未添加 NoWarn、警告禁用或空值断言来掩盖上述问题。

#### 本轮验证结果

| 项目 | 实际结果 / 证据 |
| :--- | :--- |
| Release x64 全量重建 | 严格检查通过，0 编译警告、0 错误；`artifacts/warning-cleanup/rebuild.log`，附 MSBuild 二进制日志 `rebuild.binlog` |
| 完整 C# 回归 | **377 通过、0 失败、0 跳过**；比上轮增加 6 项临时缓存行为用例；`artifacts/warning-cleanup/tests.log` 与 `test-results/warning-cleanup.trx` |
| 临时缓存新增回归 | 同步释放、异步释放、同步后异步、异步后同步，以及部分下载连接失败和取消；验证资源流已关闭、临时目录移除、原有缓存阻挡文件保留 |
| 独立 WebView2 工程 | 全量重建 0 警告、0 错误，WindowsBase 冲突消除；`artifacts/warning-cleanup/smoke-build.log` |
| 构建诊断行为回归 | **7 项通过**；干净 Inno 编译、退出码 0 的警告、编译错误、缺失编译器、缺失脚本、C# 警告与 MSBuild 任务警告；分别在 PowerShell 7.6.9 和 Windows PowerShell 5.1 验证；`diagnostic-gates.log`、`diagnostic-gates-ps51.log` |
| 实际完整发布入口 | Windows PowerShell 5.1 执行 `build-csharp.ps1 -NoPause` 成功，包含 377 项回归、NativeAOT、资源封装、ZIP、Inno Setup 7.1.0 和兼容附件；`artifacts/warning-cleanup/release-build.log` |
| 真实 WebView2 本地回归 | 159.0.4402.13 beta；官服与 4399 域名映射本地引擎页面，50% / 100% / 150%、按钮点击、控制点拖动及关闭恢复通过；`artifacts/warning-cleanup/webview-smoke.log` |
| 发布目录与覆盖模拟 | 目录和 ZIP 清单/哈希、未知工程文件阻止、v1.0.2 覆盖模拟及英文兼容附件哈希一致通过；`artifacts/warning-cleanup/release-validation.json` |

`diagnostic-gates*.log` 中的警告和错误来自主动注入的隔离失败用例，用于确认发布会被阻止。它们不属于实际发布构建；`rebuild.log`、`smoke-build.log`、`release-build.log` 中编译及安装器诊断数均为 0。构建入口仍保留 UTF-8 BOM、CRLF、原参数、暂停和失败退出码行为。

#### 本轮最终产物

版本继续为 **1.0.3**；以下覆盖同名本地发布包，前文哈希保留为历史记录。

| 文件 | 字节数 | SHA-256 |
| :--- | ---: | :--- |
| `installer_output/锦囊妙计_Setup_v1.0.3.exe` | 39,120,136 | `54616C4FD562DB57DB56F7000BD640B5DA39BBC07698172746C17397DB0AB72A` |
| `installer_output/锦囊妙计_免安装_v1.0.3.zip` | 48,732,324 | `763F332CE5550666BCC2AE939FA722D2AFC2452FA23B75B31A28F7CCB5C06F0C` |

英文兼容附件在 `artifacts/update-compat/v1.0.3/`，与中文包哈希一致；没有发布 GitHub Release，也没有改变文档目录的本地忽略策略。

#### 本轮未执行的验收

- 实际安装、覆盖安装和卸载程序未执行；RunOnceId 的编译及警告消除已验证，真实覆盖升级后卸载执行次数仍待人工验证。
- 主窗口最小化/恢复与两个遮罩的原生点击未进行本轮人工验收；编译及代码检查通过，WebView2 本地回归不替代这些原生 UI 操作。
- 既有自签名证书的信任策略保持不变；本机签名检查仍报告证书链终止于不受信任的根，本轮没有通过新增根证书信任消除该状态，也没有验证 SmartScreen 行为。
- 前文真实账号、PVE、长期多开、完整 DPI 和干净系统的待验收事项继续保留，不能据本轮构建通过宣称已经完成。

</details>
