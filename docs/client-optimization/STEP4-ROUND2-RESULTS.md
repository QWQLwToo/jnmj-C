# 资源与内置脚本复核（第二轮）

日期：2026-12-13。分支：`kettu/windows`。

## 上游脚本与宿主兼容性

- 直连上游 `https://sh-sgs.net/script/jinnangdai.version.json`，清单发布 `1.8.0`，发布时间 `2026-12-12T01:36:07+11:00`，运行时为 14,029,858 字节，SHA-256 `28241e75c50f20962bff06b3561a1fc70c590b04955d7b46eb327a5b9924feb0`。下载字节与清单长度、摘要及源码版本标记相符。
- 清单声明 `minimum.shell = 1.2.0`；当前 `version.props` 是 `1.0.4`。运行时公开的背景架构合同为 `20261203-rev-unify-v30`；现有背景宿主适配器要求 `20260915-maxbig-static-v29`，并按 1.7.3 的固定 SHA-256 和 12 个源码补丁适配。1.8.0 的源码没有这些补丁锚点，不能据此认定宿主行为仍兼容。
- 不把 1.8.0 写入 Payload 或资源锁。`scripts/sync-csharp-components.py` 现在会先核对上游字节，再比较宿主适配器指纹和 `minimum.shell`，兼容性检查未通过时在任何 Payload/lock 写入之前终止。对 1.8.0 的实测同步退出码为 1，并确认两个 Payload 与资源锁摘要均未改变。
- 小抄作者元数据的 `@version` 和 `@downloadURL` 指向上游 jsDelivr；本轮直连下载为 1.21.0、351,650 字节、SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`，与内置资源锁和 Payload 字节一致。上游当前稳定锦囊袋高于可安全内置版本，因此“最新版锦囊袋”仍是本轮未满足的交付项，等待客户端达到上游最低壳版本并完成 v30 背景适配后再升级。

## 运行时资源证据

- 已有隔离 Release 便携包运行样本位于 `artifacts/client-optimization-step4-release-20261213-r3-soak/run/resource-samples.json`：622 秒、64 个进程树样本。启动稳定后（第 120 秒起）48 个样本的 Private Bytes 中位数 880.6 MiB、Working Set 中位数 1,132.1 MiB、handles 中位数 7,066；末样本 Private Bytes 891.8 MiB。正常主窗关闭后进程树为 0。样本不是已登录牌局，也不采集输入到画面时延。
- 本机并无同配置旧版/新版配对采样，历史约 1,339 MiB 数据的环境和观测窗口未匹配，因此不据此宣称因果性能提升。该机器也没有 16 GiB 内存配置可供压力回归。
- 已通过的 WebView2 图片/视频背景 smoke 验证资源加载与释放路径；本轮没有同源、同尺寸的旧版与新版原图截图对照，不能声称已验证原图视觉质量或实战帧率。

## 本轮构建与回归

- 使用 `scripts/build-v104-trials.ps1` 完成 Official Release x64 构建、组件锁校验、manifest 校验和便携 ZIP 解包校验。C# 回归 **918 通过、2 跳过、0 失败**；客户端版本校验通过 11 个 stable/prerelease/invalid 案例。
- 便携包：`artifacts/client-optimization-step4-round2-release-20261213/Jinnangdai_Portable_v1.0.4.zip`，55,032,504 字节，SHA-256 `F9E4B3046C506216F424605E231DA0B0DFCE5CA729E3B9723E3B799860AEDF2E`。
- 从构建目录启动新包进行 12 秒隔离启动回归：通过，退出码 0、无原生崩溃事件，首窗 479 ms、Splash ready 2,942 ms。样本 WebView2 为 `160.0.4443.13 beta`。
- 构建入口在构建前逐项比较资源锁字节数和 SHA-256；构建后测试从加密 Payload 中解密已打包脚本。当前 1.7.3 锦囊袋和 1.21.0 小抄仍逐字节匹配锁。便携 Release ZIP 仅包含这两个已适配版本。
