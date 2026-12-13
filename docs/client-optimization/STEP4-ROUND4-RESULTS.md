# 资源与内置脚本（第四轮）

日期：2026-12-13。分支：`kettu/windows`。

## 上游、兼容与内置资源

- 直连 `https://sh-sgs.net/script/jinnangdai.version.json` 并下载清单指定的运行时。当前 stable 为 **1.8.0**，最低 shell 为 **1.2.0**；实际下载 14,029,858 字节、SHA-256 `28241e75c50f20962bff06b3561a1fc70c590b04955d7b46eb327a5b9924feb0`，与清单完全相符。
- 通过 GitHub Contents API 读取作者仓库当前 `main` 的 `daxiaochao.meta.js` 与 `daxiaochao.user.js`。元数据版本为 **1.21.0**，声明的更新/下载 URL 分别为 jsDelivr `daxiaochao.meta.js` 与 `daxiaochao.user.js`。当前 JS 为 351,650 字节，SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`；与本地 Payload 和 lock 相符。
- `version.props` 升至 `1.2.0`。lock 将锦囊袋更新到 1.8.0、小抄保留为作者当前 1.21.0。未绕过上游最低 shell 版本或运行时兼容守卫。
- `BackgroundBridgeScript` 现在仅对锁定的 1.8.0 SHA-256 和 v30 版本/结构标记应用新版适配，同时保留精确锁定的 v29 适配。新版选择器适配把本地背景固定为第二项，能在随机项不在首位及搜索投影变化时保持位置；自定义选取、缩略图及控件委托到宿主，新装钩子在页面退出时恢复。合成 selector fixture 覆盖这些分支。未把官方 `FALLBACK_FPS:24` 改写成其他帧率。
- 兼容桥对不提供旧 `__JND.plugins` 契约的 1.8+ 运行时提前退出，避免每个页面留下 30 秒轮询定时器。该行为通过桥接契约 fixture 验证；官方运行时插件 API 的真实牌局集成仍未单独验证。

## 缓存、生命周期与性能

- 本分支已有的缓存处理包含生成脚本包的有界保留、过期/孤儿会话缓存回收、按运行时摘要分区及校验兼容后才提交更新。资源下载最多四路并发，临时文件以唯一 `.tmp` 名创建，校验后原子替换；取消、失败或流释放会删除本次临时数据，避免误删其他并发文件。`SessionCacheManagerTests`、`TemporaryAssetStreamTests` 和完整 Release 回归均通过。
- 安装资源缓存位于安装目录 `.tmp`，运行时展开缓存位于 LocalAppData 的 `jinnangdai-micro/runtime`（自定义数据根时在其 `local/runtime` 下）；它们可从已验证安装资源或锁定源重建，不是账号状态。隔离 Release 正常关闭后 `.tmp` 根目录不存在、遗留列表为空。该次数据根中的日志目录保留作诊断证据。
- 官方便携 Release 正常启动空闲 **622.138 秒**，每 10 秒采样，共 63 个样本。稳定窗口（从 62.2 秒至关闭前，53 个样本）的进程树 Private Bytes 中位数 **881.1 MiB**、范围 **853.8–918.0 MiB**；Working Set 中位数 **949.2 MiB**；handles 中位数 **7,184**、threads 中位数 **401**。稳定窗口首个样本到最后活动样本：Private Bytes 853.8→884.4 MiB，Working Set 1,106.7→1,013.3 MiB，handles 7,184→7,225，threads 426→402。正常关闭请求被接受，RunState `Completed=true`，launcher 退出码 0，之后进程树为 0；脚本没有读到客户端子进程退出码，故不把它记作子进程退出码实测通过。
- 这是约 47.4 GiB Windows 11 Insider Preview build 26220 主机上的单次空闲 Release 采样，不是已登录牌局，也没有同配置旧版配对样本；不能据此断言内存增长已被因果消除或宣称性能提升。当前机器不具备 16 GiB 验收环境。

## 构建、资源锁与启动回归

- Official x64 Release **1.2.0** 构建、manifest 验证、ZIP 解包验证完成。发行包 `artifacts/client-optimization-step4-round4-release-final-20261213/Jinnangdai_Portable_v1.2.0.zip`：59,175,742 字节，SHA-256 `D36FF9FB6E96B0F9E98BAAB7ACE367818AE8F490C3EBE78118F90EB0542B68BC`。
- Release 全量回归 **921 项：919 通过、2 跳过、0 失败**；记录在 `artifacts/client-optimization-step4-round4-release-final-20261213/tests/regression.trx`。资源解密测试逐项比较内嵌脚本长度和 SHA-256 与 lock；定向资源/兼容复跑 **17 项全部通过**。Release 输出与解包目录中的 `Jinnangdai.Resources.dll` SHA-256 均为 `E657121F12D1726F282112A1440AF588F122EBF3E643DD47C121DDC15D69AE8F`，ZIP 中该 DLL 条目也是相同摘要。
- 官方包隔离 smoke 使用全新数据根和内置脚本：4 标签、iframe 生命周期 4 轮、窗口状态 2 轮、弹窗 3 轮、12 秒；重复启动复用现有实例，退出码 0，诊断 `passed=true`，恢复数及浏览器进程失败数均为 0，关闭标签历史为空。WebView2 版本为 `160.0.4443.13 beta`。
- 本轮另有早期高压力启动记录两次以 `CoreMessagingXP.dll / 0xC000027B` 异常退出，run-state 未完成。对同包逐类降低/拆分负载及完整组合复跑后，1、2、3、4 标签与 iframe、窗口、弹窗分项样本，以及全配置重新运行均通过；全配置复跑退出码 0、无原生崩溃事件。早期异常未找到触发原因，不能声称已修复或排除间歇性启动故障。

## 图像与可复现限制

- 本轮新加的是锦囊袋 v30 选择器/生命周期宿主钩子，没有改写或重编码用户图片；场景仍使用原资源 URL/尺寸，背景切换 fixture 覆盖加载、替换、视频帧调度取消和销毁。v30 fixture 的本地背景排序、选择及渲染委托通过测试。
- 没有在真实登录牌局内做同源、同尺寸的原画像素差分，也没有测真实游戏 FPS 或输入到显示帧时延。WebView2 使用 beta 运行时；本地背景固定第二项只通过合成新版 selector API 验证，尚未在真实牌局验收。16 GiB 设备压力与长期已登录牌局内存仍未验证。

详细历史基线与样本边界见 `STEP4-ROUND2-RESULTS.md`、`STEP4-ROUND3-RESULTS.md`。
