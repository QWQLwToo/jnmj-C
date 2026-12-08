# v1.0.4 正式版验证报告

记录日期：2026-12-06（Asia/Singapore）。正式版采用已选定的 B 版新版外壳，不含 `trial-flavor.txt`，程序集 ProductVersion 为 `1.0.4`、FileVersion 为 `1.0.4.0`。

最新追加将运行终端改为设置窗口外侧底部的磁吸面板，修复通知在展开／收起后的旧高度偏移，并扩展用户侧真实日志、分类和技术详情。英文文件名、B 版正式外壳、两处「应用背景」和根目录版本配置继续保留。下文区分本轮复测与历史记录。

## 最新追加验证：磁吸终端与通知定位

本轮交付位于 `release-output/v1.0.4-20261206-terminal-dock/`，正式 ZIP 位于 `build/`，安装器位于 `setup/`。此前嵌入设置视觉树的终端验证属于历史实现。

- 磁吸终端使用设置窗口的附属工具面板；原生检查确认 HWND 所属关系、没有独立窗口切换入口、设置窗口和设置内容高度均保持不变。面板跟随设置移动与宽度变化，随最小化／隐藏收起，恢复后重新附着；关闭设置后释放面板与事件。
- 通知仅避让设置自身保存栏，完全移除终端高度预留。原生检查覆盖连续 **12 次展开／收起**、移动、窄窗口、隐藏／恢复及空间不足后的通知边界与底部间距，最终包含 `TERMINAL_NOTIFICATION_OK`；截图 `save-status.png` 显示提示位于设置内容右下角。
- 下方空间不足时保留设置位置与尺寸并提示还原、上移或缩小窗口。几何测试覆盖完整高度、减小面板高度、空间不足、最大化占满工作区、负坐标显示器和 100%／150%／200% 缩放；原生附着检查使用屏幕外隔离窗口与虚拟工作区，未移动用户正在使用的窗口。真实跨显示器拖动尚需用户环境验收。
- 日志默认显示中文阶段与建议，提供七类运行分类、级别与关键词筛选及「技术详情」。性能展示使用实际采样的进程数与内存，不把 CPU 耗时误称为占用百分比；运行摘要读取真实标签、页面与待处理通信请求计数。新增实际导航、扫码／授权、游戏身份、权限、后台资源策略和关闭清理事件。
- 原生终端检查确认真实 stdout／stderr、保存日志、脱敏、暂停补读、分类筛选、技术原文、复制、清屏、1,200 条突发输出与 500 条显示上限。INFO 蓝色、performance 紫色仍正确。证据：`verification/native-ui-final/artifacts/v103-ui/result.txt`、`status-terminal.png`、`status-terminal-narrow.png`。
- 严格 Debug／Release 构建通过；两种配置均 **651 项通过，0 失败、0 跳过**。新增几何策略与日志解释测试。证据：`verification/debug-build-verified.log`、`verification/debug-tests-final/regression.trx`、`verification/release-build.log`、`build/tests/regression.trx`。
- 完整原生界面检查通过，浅／深／系统主题，480／683／960／1366／2560 逻辑宽度、背景应用与预览、恢复列表和关闭生命周期最终为 `NATIVE_SETTINGS_OK`；当前原生显示缩放为 150%。正式包启动、重复激活、四标签、子页面／窗口生命周期和空恢复历史通过。证据：`verification/native-ui-final/artifacts/v103-ui/result.txt`、`verification/package-startup/result.json`。
- 英文安装器实际编译成功，安装维护宿主 **10/10 项通过**，复用已有签名身份；未执行系统安装／卸载。ZIP 解压清单与版本检查通过，新的 EXE／ZIP 同步到 `installer_output/`，复制后再次校验 SHA-256。证据：`setup/installer-package.json`、`setup/verification/summary.json`、`verification/terminal-dock-summary.json`。

本轮未使用真实账号扫码、授权或进入大厅；这些场景的日志来自真实事件接入，完整账号流程仍按后文验收范围处理。

## 前轮追加验证：应用背景与牌局自动选用

本轮交付位于 `release-output/v1.0.4-20261206-background-apply/`，ZIP 位于 `build-final/`，安装器位于 `setup/`。

- 两个按钮均为「应用背景」，辅助功能名称分别为「应用牌局背景」「应用大厅背景」。已有素材也可重新应用；牌局中切回官方背景后，无需重新导入即可再次选用自定义素材。
- 牌局应用将素材、启用状态和 `custom` 选择作为一次配置写入，只增加一次版本并发送一次通知。覆盖首次应用、同素材重选、重复应用、拒绝过期游戏选择、写入失败整体回滚与重试后整体提交。旧配置不会在未操作时强行改变游戏选择。
- 严格 Debug／Release 构建通过。相关 Debug 回归 **43 项通过**，完整 Release 回归 **644 项通过，0 失败、0 跳过**。证据：`verification/debug-build-final.log`、`verification/debug-ui-build.log`、`verification/debug-tests/background-apply.trx`、`verification/release-build-final.log`、`build-final/tests/regression.trx`。
- 实际牌局桥脚本在确定性生命周期夹具中验证：大厅接收应用选择时预加载封面；牌局就绪后无需打开菜单自动显示；重建页面收到持久化选择后继续自动应用，无选择回包循环。证据：`BattleBackgroundLifecycleTests` 的 `settings-apply` 场景；本项不等同真实账号牌局验收。
- 原生 WinUI 设置界面通过：两个「应用背景」按钮的文字和可用状态正确；牌局应用后配置已选中 `custom`，切换官方背景后能直接重新应用；大厅关闭后能直接应用已有素材；两处封面立即解码并可重读。浅／深／系统主题及 480／683／960／1366／2560 逻辑宽度检查通过，最终为 `NATIVE_SETTINGS_OK`。证据：`verification/native-ui-verified/artifacts/v103-ui/result.txt` 中的 `BACKGROUND_APPLY_OK`、`BACKGROUND_PREVIEW_OK`。
- 完整回归发现旧安装器检查仍要求固定 `obj/release-files.iss` 路径，已改为验证当前 `MyAppBuildDir` 清单引用及默认 `obj` 配置。原生检查也同步识别新按钮文字及界面包装后的文本控件，保留未选文件时禁用的检查。初次失败记录保存在 `verification/release-build.log` 与 `verification/native-ui*/`，最终结果见本节列出的最终日志。
- ZIP 解压允许清单和文件校验、根目录版本脚本检查通过；正式包启动、重复激活、四标签与页面／子窗口生命周期通过，未登录标签未进入恢复列表。证据：`verification/release-build-final.log`、`verification/package-startup.log`、`verification/package-startup/result.json`。
- 英文安装器编译成功，原生安装维护宿主 **10/10 项检查通过**，复用已有签名身份；未执行实际安装／卸载。证据：`verification/installer-build.log`、`setup/installer-package.json`、`setup/verification/summary.json`。

## 前轮追加验证：英文发布文件名

本轮交付位于 `release-output/v1.0.4-20261206-english/`，英文主文件同时同步至 `installer_output/`。

- 完整构建脚本、隔离免安装构建脚本及 Inno Setup 输出统一使用 `Jinnangdai_Setup_v1.0.4.exe`、`Jinnangdai_Portable_v1.0.4.zip`，版本继续从根目录 `version.props` 读取。
- 更新器保持安装器优先，同类附件改为优先英文名，历史中文名继续作为兼容项；已覆盖两种附件排列顺序及安装包／便携包混合情况。
- 严格 Release 构建和完整回归 **640 项通过，0 失败、0 跳过**。证据：`verification/build.log`、`build/tests/regression.trx`。
- ZIP 解压清单与文件校验通过，包内清晰 Logo 原始 SHA-256 保持一致。正式包启动、重复激活、四标签与页面／子窗口生命周期通过，未登录标签未进入恢复列表。证据：`verification/english-packaging.json`、`verification/package-startup.log`。
- 新增 `scripts/build-csharp-installer.ps1`，从经清单验证的正式包生成独立安装器输入；本轮 Inno Setup 实际编译成功，严格阻断编译警告和错误，安装器 ProductVersion 去除模板尾部填充后为 `1.0.4`。
- 原生安装维护宿主 **10/10 项通过**。安装 EXE 复用已有签名身份，未创建证书或更改系统信任；本轮未实际执行安装／卸载。证据：`verification/installer-final-build.log`、`setup/installer-package.json`、`setup/verification/`。

## 前轮追加验证：加载 Logo 与全局版本控制

证据和正式包位于 `release-output/v1.0.4-20261206-logo/`，本次使用原有 `scripts/build-v104-trials.ps1` 的默认正式 B 外壳构建流程，在新的 `build/` 中生成交付，不覆盖现有安装。

| 项目 | 结果与范围 | 证据 |
| --- | --- | --- |
| 不加密静态资源 DLL | 新增 `Jinnangdai.Assets.dll`，直接嵌入完整 PNG；Shell 引用并从 DLL 资源流加载，独立于加密 Core／Payload。解压 ZIP 后直接提取资源，长度和 SHA-256 均与用户附件、源码原图一致 | `verification/static-assets.json`、`StaticAssetsTests` |
| 原图与显示 | PNG 为 512×512、367,325 字节；显示尺寸为 52×52 逻辑像素，等比缩放并对齐布局。原生 WinUI 实际解码尺寸为 512×512；150% 显示缩放下检查加载界面和图标截图 | `verification/ui/artifacts/v103-ui/loading-logo.png`、`toolbar-Light-960.png`、`result.txt` 中的 `LOADING_LOGO_OK` |
| 版本唯一来源 | 根目录新增 `version.props`，旧 txt 迁移；MSBuild、完整发布脚本、隔离正式包脚本和包启动检查共享版本源。稳定版、Beta／Dev、无效格式及文件缺失检查通过，脚本和 MSBuild 的各版本字段一致 | `scripts/test-client-version.ps1`；`verification/release-build.log` 中的 `CLIENT_VERSION_PASSED` |
| 构建与回归 | 严格 Debug／Release 构建通过；Debug／Release 各 637 项通过，0 失败、0 跳过，包含两项静态资源回归 | `verification/debug-build.log`、`verification/debug-tests/regression.trx`、`verification/release-build.log`、`build/tests/regression.trx` |
| 包内版本与清单 | Common、Client、加密 Resources、不加密 Assets DLL 和原生启动器五个运行文件的 ProductVersion 均为 1.0.4，FileVersion 均为 1.0.4.0；Assets DLL 进入发布清单与 ZIP，解压完整性校验通过 | `verification/static-assets.json`、`build/check-B/release-manifest.json` |
| 原生 UI | 浅／深／系统主题，480／683／960／1366／2560 逻辑宽度、多标签、原生浮层、设置终端和关闭生命周期检查通过 | `verification/ui/artifacts/v103-ui/result.txt`，最终为 `NATIVE_SETTINGS_OK` |
| 正式包启动 | 原生启动器 → 资源缓存 → WinUI 启动通过，重复激活和四标签页面／子窗口／主窗口生命周期通过，未登录标签未进入账号恢复历史 | `verification/package-startup.log`、`verification/package-startup/result.json` |

PNG SHA-256：`116C2BAD4805AA4F43AF41D782B9C42B7E609B0C3E027DE8C723FE76F75431C7`。图像不重采样、不转换成 ICO，也不经过加密打包。完整安装器入口已接通同一版本配置；本次交付为脚本生成的免安装正式 ZIP，未重新生成安装 EXE。真实账号渠道授权和大厅最终验收范围继续见后文。

## 前轮：小抄、视频与工程检查

所有本轮证据位于 `release-output/v1.0.4-20261206/verification/`，构建与交付位于同级 `build/`。

| 项目 | 结果与范围 | 证据 |
| --- | --- | --- |
| 严格构建 | C# 整体 Debug／Release 构建通过，警告视为错误；WebViewSmoke 单独严格构建通过 | `debug-build.log`、`release-build.log` |
| 完整回归 | Debug／Release 各 635 项通过，0 失败、0 跳过；其中一项执行 103 个 JS 登录协议场景 | `debug-tests/regression.trx`、`../build/tests/regression.trx` |
| 小抄源站核对 | 作者源站 metadata、CDN metadata、实际下载脚本均为 1.21.0；实际脚本长度与 SHA-256 和锁文件一致 | `component-upstream-verification.json`、`../components-lock.json` |
| 加密资源与注入 | 回归检查源码、锁文件和加密资源解出的脚本逐字一致；开发源码与本次 ZIP 解压目录分别在真实 WebView2 注入 1.21.0；组件安装／卸载状态经页面重载保持 | `V104AppendTests.BundledSmallHelperIs121AndMatchesSourceAndLockedDigest`、`components.log`、`packaged-components.log` |
| 大厅真实引擎 | 从游戏站点获取真实 Laya core+UI；WebGL 1 和 2 分别验证 ModeScene／YJModeScene／HallScene。每场景 120 次转场、可见性和销毁重建变化，91 个可见绘制帧，原背景绘制与自定义层缺失均为 0；两种渲染模式合计 546 个可见绘制帧 | `lobby-webgl1.log`、`lobby-webgl2.log` |
| 大厅视频画面 | 录制 854×480 VP8 WebM，并经 Windows 媒体编码器转为 1280×720 H.264 MP4；每种视频在 WebGL 1／2 中分别捕获 8 次画面，全部非黑、非封面，且每组至少出现两种画面颜色，确认帧在更新 | 同上；`lobby-webgl1-lobby-video-recorded.*.png`、`lobby-webgl2-lobby-video-recorded.*.png` |
| 真实媒体传输 | 视频经实际 BackgroundMediaStore 导入与 C# BackgroundMediaResponse 返回，使用隔离文档授权及跨源请求；每次引擎检查两次媒体请求均带 Range。视频后台暂停、恢复播放、错误保留封面与禁用释放通过 | `lobby-webgl1.log`、`lobby-webgl2.log` |
| 视频生命周期回归 | loadeddata／play 完成后封面仍保留；解码帧回调后才创建纹理并显示视频；正确使用实际尺寸和 Clamp；尺寸变化释放旧纹理；无帧 15 秒超时与上传失败回退；离开／返回、30 秒释放、旧异步结果隔离和销毁通过 | `V104AppendTests`、`Fixtures/lobby-background.cjs` 的 14 种场景 |
| 迁移后的测试输入 | 使用源码中的 LegacyMedia 引擎夹具，嵌套游戏页完整组件注入、插件安装重载与重复注入通过；牌局媒体默认夹具的真实图片／视频像素验证通过 | `component-lifecycle.log`、`background-media.log` |
| ZIP 允许清单 | 本次正式 ZIP 解压后的文件允许清单和 SHA-256 校验通过 | `release-build.log`、`../release-packages.json` |
| 正式发布启动链 | ZIP 解压后通过原生启动器、资源解包及 WinUI 启动；4 标签、重复启动激活原实例、页面／子窗口／主窗口生命周期通过；未登录标签未进入账号恢复历史 | `package-startup.log`、`package-startup.json` |

实际 WebView2 为 `159.0.4402.43 beta`。WebGL 1／2 是同一运行时的不同渲染模式，不代表两套 WebView2 通道验证，也不代表所有显卡／驱动均已覆盖。媒体和场景均为隔离夹具，未使用真实账号进入游戏。

## 本轮修复与复现记录

### 内置小抄 1.21.0

原内置脚本为 1.20.0，已替换为作者发布的 1.21.0 完整脚本，并同步组件锁文件和版本回退值。内置资源重新加密打包，未仅修改显示文字。脚本为 351,650 字节，SHA-256：

`1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`

新测试从实际加密资源解出代码，与锁文件及源码逐字核对；本次正式 ZIP 中的资源也已在隔离浏览器实际注入并报告 1.21.0。

### 大厅动态视频黑屏

原路径可能在 play 完成时立即隐藏封面，且 Laya 上传读取 video 元素 width／height，而不是 videoWidth／videoHeight，可能得到零尺寸。修复统一使用受控 HTML video／Texture2D 路径，按实际解码尺寸上传、关闭纹理重复包裹，并在尺寸变化时释放并重建纹理。

补测 WebGL 1 时进一步复现：H.264 MP4 已解码为正常彩色画面，但 loadeddata／play 后立即上传的第一张纹理仍是黑色，且没有 GL 错误。现改为等待 requestVideoFrameCallback 通知解码帧就绪后才上传并隐藏封面；在两个渲染模式重新验证 MP4／WebM 的非黑画面及帧变化均通过。封面保留到有效帧，无法获得可用纹理时超时回退；没有引入产品运行期间的逐像素检测。

大厅背景仍只修改背景层并穿透鼠标；保留此前返回大厅前同步处理原背景可见性的修复。真实活动大厅、弹窗层级与用户素材的最终兼容性需登录验收。

## 前轮验证：保留证据，本轮未全部重跑

精选原始日志和截图已复制到本轮 `verification/previous/`。这些结果属于前轮，不冒充本轮重新测试。

- 游戏显示：真实 Laya noscale／showall × DPR 1／1.25／1.5／2 × 两个隔离宿主 × 每组 75 次，共 1,200 次缩放；检查窗口几何、清晰度缓冲与点击命中。证据：`viewport-append.log`。
- 原生 B 版界面：480／683／960／1366／2560 逻辑宽度、多标签、浅深及系统主题；设置搜索、栏目恢复、保存失败重试、恢复搜索清空通过。测试物理显示缩放为 150%，其他 DPR 属于浏览器模拟。
- 底部终端：嵌在设置视觉树内，展开／收起不改变外部窗口尺寸；真实标准输出／错误输出、日志脱敏、筛选、复制导出、暂停补读、1,200 条突发输出与面板 500 条上限通过。INFO 蓝色、performance 紫色，分段文字可选择复制。证据：`result.txt`、`status-terminal.png`、`status-terminal-narrow.png`。
- 背景封面：未打开游戏时导入 PNG 并生成封面，牌局和大厅分别保存后立即显示；实际预加载生命周期继续包含于本轮 635 项回归。
- 渠道矩阵：WeGame QQ／微信、哔哩哔哩、Steam、OPPO、小米、vivo、华为、荣耀共 9 种二维码生成通过；支持网页登录的 7 个官方授权页加载通过。Steam→OPPO 连续切换 3 轮通过。证据：`channel-matrix-final.log`、`channel-switch-stable.log`。

此前微信二维码在本机改动前也可生成；vivo 公开授权页改动前也能加载，因此用户环境的微信“该方式不可用”及 vivo“系统繁忙”尚未被证明彻底解决。没有将二维码生成或网页加载记为真实账号授权完成。

## 8 小时通信长测

<!-- BRIDGE_SOAK_START -->
状态：**通过：已完成 8 小时**。采样持续时间：08:00:01；已完成请求：85677；积压：0；宿主错误：0。

回调计数：成功 28559、超时 28559、主动取消 28559、错误 0。
<!-- BRIDGE_SOAK_END -->

这是前轮独立 WebView2 宿主与确定性 HTTP 夹具的实际 JS↔C# 消息路由长测，未重新运行，也不代表生产渠道授权或真实账号持续在线 8 小时。保留证据：`verification/previous/bridge-soak-status.json`、`bridge-soak-8h.log` 与 `bridge-soak-8h-error.log`。

## artifacts 检查与清理状态

检查目标为当前项目内的 `artifacts`，共 12,110 个文件、7,393,028,290 字节（约 6.885 GiB）。检查时没有从该目录运行的可执行程序。

已迁移并保留 14 个独有源码与必要测试输入，共 736,598 字节（迁移前原始大小）：

- `tools/ValidationArchive/`：ReleaseAudit、LogicAudit、历史升级和证据脚本。已修正移动后的项目引用及仓库根目录定位；历史工具仍需原版本输入，不属于正常构建。
- `src-csharp/Jinnangdai.WebViewSmoke/Fixtures/LegacyMedia/`：引擎与背景测试夹具。当前测试已改为读取该目录，并通过实际运行验证。
- `verification/source-preservation.json`：原始及保留副本的长度与 SHA-256；旧报告精选证据保存在 `verification/previous/`。

**清理尚未执行。** 整目录递归删除和按已核验清单逐项删除产物均被自动审批拒绝，返回原因为 `blocked by policy`；删除文件数为 0，原 `artifacts` 完整保留。已记录在 `verification/artifacts-cleanup.json`，没有将待清理大小记为已释放空间。当前构建改用忽略的 `release-output/`，未继续向旧 artifacts 写入交付包。

## 待用户验收

- 真实账号主大厅使用用户的图片和视频素材；活动大厅／弹窗层级，进入牌局及返回大厅的实际画面。
- WeGame／vivo 真实扫码、验证码和授权确认；账号恢复后身份正确与进入游戏。
- 已登录游戏跨显示器、长期多开与反复缩放的清晰度和点击位置。

## 交付与数据边界

本次仅本地交付，未上传 GitHub、未执行 Git 提交、未覆盖正式安装或生产账号资料。测试均使用独立浏览器／数据沙箱。正式版沿用 `%APPDATA%\jinnangdai-micro`，不自动合并历史 A/B 试用数据。

旧 Electron 副本仍位于项目外 `E:\Desktop\jinnangmiaoji\v104-electron-retired-20261206`，ZIP 为 `v104-electron-archive-20261206-015331.zip`；前轮校验覆盖 9,047 个文件，SHA-256 为 `1045d4a97606528fba3d8c163254fbfa326947c5fe6bee085074d83eaaf5bc2e`。记录副本见 `verification/previous/electron-archive.json` 和 `electron-cleanup.json`。

## 本次正式包校验

<!-- TRIAL_PACKAGES_START -->

| 版本 | 文件 | 大小 | SHA-256 |
| --- | --- | --- | --- |
| v1.0.4 正式安装版（B 外壳） | `setup/Jinnangdai_Setup_v1.0.4.exe` | 41,477,512 字节 | `7A5D30E8903EC3A4975B8C3F794F338723D4354889F1F144AA3D6497DCF896FF` |
| v1.0.4 正式免安装版（B 外壳） | `build-final/Jinnangdai_Portable_v1.0.4.zip` | 50,618,559 字节 | `586BD7FE46CBD79983F7091D937894B66FD853BE69D6BA901C22D9B639AFD4C4` |

最新交付目录：`release-output/v1.0.4-20261206-background-apply/`，英文主包同时同步至 `installer_output/`。本次包包含「应用背景」及牌局自动选用，并保留清晰加载 Logo、不加密静态资源 DLL 和内置小抄 1.21.0。免安装索引为 `release-packages.json`，安装包索引为 `setup/installer-package.json`，摘要为 `SHA256SUMS.txt`，用户说明为 `更新说明_v1.0.4.md`。

<!-- TRIAL_PACKAGES_END -->
