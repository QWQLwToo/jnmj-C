# 第五轮资源构建与回归

2026-12-13，`kettu/windows`。主工作区仍有原有的 22 项本地改动，本轮仅提交工作树。产物保留在工作树的 `artifacts/client-optimization-step4-round5-delivery-20261213/`。

## 1.8.0 插件合同

- 真实载荷暴露 `__JND.plugins.API_VERSION === 1`，沿用 `jnd:plugins:v1`，OL 背景目录项改为 `background-ol`。宿主沿用现有 `background` 键，版本适配覆盖目录上报、安装和卸载事件、宿主广播、启动前水合。旧 profile 重新检查一次背景键，保留显式停用与本账号的 pin。目录观察到的默认值不会变成跨账号的显式设置。
- v30 的投影、项目点击、缩略图走模块内部函数。运行态适配只应用于指纹与锁定载荷完全一致的脚本，所有锚点通过唯一性检查后才应用。搜索后的投影保留本地项第二位，无随机背景时以现有真实项目作第一位。嵌套渠道继续校验 `event.source === window.top`，通过宿主允许列表识别渠道外框。
- `artifacts/round5-runtime-smoke/final-components-{clean,migrated}.log` 为两个全新隔离 WebView2 profile。迁移组预置旧版宿主记录与浏览器旧键。两组均收到 9 项真实目录，验证用户变更、宿主同步无回环、清空运行时键后从宿主重载、初次与重复投影、重排、无匹配搜索、缩略图和点击选择。选择器使用真实 1.8.0 算法及 Laya，对局窗口和目录数据为测试夹具。
- `release-output/background-validation/all-channels-round5-final.json` 记录五个渠道顶层与嵌套的 20 项通过。图片和视频烟测使用真实 1.8.0 插件及背景宿主，合成牌桌只提供场景几何。默认不再使用 v29 媒体替身。官服和 4399 输入与视口烟测退出 0。原始附件 SHA-256 `6C14584C2F9170F8554DF6145FB22B95EDA1BDBDF1F1EB1BCE93E2F7592B4F68`，DPR 0.75 / 1 / 1.25 / 1.5 / 2 的拖动均为 `(-30,-8)`，1.25 页面缩放下开关和复选框通过。

## 原生设置和图片

- Kettu 浏览器打开真实设置组件的隔离预览。修复前 `aria-expanded=false` 后退出动画仍停在 0，弹层保留。仅移除说明 Popover 的退出动画。重跑 Escape 后无残留 dialog，焦点回到“说明”，两个定向加速开关初始关闭。
- `artifacts/round5-native-settings-focus/report/checkpoints.txt` 记录原生 WinUI 设置窗通过 Escape、焦点恢复、四角框、Slider 拖动中实时预览、释放保存和重开回读。Escape 使用定向到 WebView 文档的键盘事件。生产 WinRT 图片导入对 720×480 的不透明测试 PNG 保留了全部 345,600 个 BGRA 像素。合成画面中心像素用于确认实际绘制，画面捕获颜色与源文件数值有差异。真实牌局的原图截图像素对比、FPS 和输入到显示时延仍待验证。

## 发行包和上游

- 直连官方 stable 清单及内容地址重新下载锦囊袋 1.8.0，14,029,858 字节，SHA-256 `28241e75c50f20962bff06b3561a1fc70c590b04955d7b46eb327a5b9924feb0`，最低 shell 1.2.0。jsDelivr 直连被重置，改用同一作者的 GitHub 仓库元数据和 GitHub Pages 原文件核对小抄 1.21.0，351,650 字节，SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`。两者均与 Payload 和资源锁逐字节校验一致。
- `Jinnangdai_Portable_v1.2.0.zip` 为 x64 Release，59,179,577 字节，SHA-256 `AFECB6621C5D57F1096B61854ED6651DAA6A380C18301EE9955B29159CDEFFBB`。构建输出、分发目录、解包目录和 ZIP 条目中的 `Jinnangdai.Resources.dll` SHA-256 均为 `29442C72EB6072E93048A4A74DE461A9D3B5086A72284F495A7683E83A34CC92`。内嵌脚本解密摘要测试通过。`tests/regression.trx` 共 921 项，919 通过、2 跳过、0 失败。Launcher 和 Client 无 Authenticode 签名，本轮交付便携包。
- `artifacts/v103-repair/startup/round5-delivery/monitor.json` 为解包启动压力烟测。4 标签、4 次 frame、2 次窗口、3 次弹窗、12 秒运行，退出码 0，首窗 454 ms，Splash 就绪 2,793 ms，进程失败及恢复次数均为 0。本轮未复现历史 `CoreMessagingXP.dll / 0xC000027B`，根因仍未知。尝试限制 WebView2 通道时仍实际加载 `160.0.4443.13 beta`，Stable 独立验证仍缺失。

## 内存对照及未验证范围

`artifacts/client-optimization-step4-round5-ab/{v104,v120}/` 为同机、独立数据根、顺序执行的两次空闲 Release 采样。对照是第三轮 1.0.4。候选是本轮首个 1.2.0 包，采样开始早于后续说明弹层和嵌套渠道修复，构建指纹随原始记录保留。每 10 秒取样，下面以 60 秒后仍运行的进程树为统计窗口。

| 版本 | 时长 / 样本 | Private Bytes 中位数 | Working Set 中位数 | Private Bytes 首末 | Handles 中位数 |
| --- | --- | --- | --- | --- | --- |
| 1.0.4 | 625.936 s / 53 | 873.4 MiB | 1,483.9 MiB | 853.3 → 895.2 MiB | 7,158 |
| 1.2.0 候选 | 626.281 s / 54 | 1,041.2 MiB | 1,056.9 MiB | 871.3 → 1,042.0 MiB | 7,269 |

两组 launcher 均正常退出并清理安装目录 `.tmp`。候选首末增量以 GPU 进程为主，该进程由 304.2 增至 441.9 MiB，同期客户端本身由 248.5 增至 249.0 MiB。同轮其他构建与测试在后台执行，两次采样为单对单的观察结果，GPU 增长根因、重复样本和最终包的长期表现仍需复核。没有 16 GiB 实机与登录态长期样本。定向加速仍保持默认关闭。第三方服务的可信长期运营、Steam 精确覆盖与实际下载尚未达到验收，现有系统代理、v2rayN、域名、TLS 和失败回退边界保留。
