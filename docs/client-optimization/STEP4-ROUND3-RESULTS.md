# 资源与内置脚本复核（第三轮）

日期：2026-12-13。分支：`kettu/windows`。

## 上游核验与兼容门禁

- 直连官方锦囊袋清单 `https://sh-sgs.net/script/jinnangdai.version.json`，当前 stable 为 `1.8.0`，运行时 14,029,858 字节，SHA-256 `28241e75c50f20962bff06b3561a1fc70c590b04955d7b46eb327a5b9924feb0`。文件版本标记、长度及摘要相符；文件头声明由 `src/core/update-core.ts` 和 `node scripts/build-ts.js` 生成，但完整上游源码未单独取得。
- 解析运行时字符串表确认背景合同 `20261203-rev-unify-v30`、自定义标记 `__jndSkinBattleBackground`、层名 `jnd-skin-battle-background-layer`。清单要求 `minimum.shell = 1.2.0`，客户端为 `1.0.4`。现有宿主适配固定于 1.7.3 SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`、v29 合同及 12 个源码锚点；1.8.0 没有这些精确锚点，且低于清单的 shell 下限。
- 再次运行 `scripts/sync-csharp-components.py`，同步器在写入 Payload/资源锁前拒绝 1.8.0，指出宿主精确指纹缺失和 shell 下限不满足。拒绝后资源未变：锦囊袋 1.7.3 为 9,897,872 字节、SHA-256 `082795a5237a71999892cf961fba1f761a410a5ee527fde176c3a4e27976d26f`；小抄 1.21.0 为 351,650 字节、SHA-256 `1a38f8587457cc2e628fbb9698f171adf8a78518e67a4754038c3b6fd49e6ad6`；均匹配锁。
- 本轮直连小抄作者 jsDelivr 元数据及 `@downloadURL`，两者标记 `1.21.0`，下载字节、版本头及资源锁 SHA-256 一致。

**最新版锦囊袋尚未内置。** 强行内置 1.8.0 会越过最低 shell 版本及背景宿主适配边界，无法证明本地自定义背景仍固定在列表第二项。本轮保留已验证兼容的 1.7.3；需先升级客户端至至少 1.2.0，完成 v30 背景适配和真实游戏回归，再安全升级内置版本。

## 资源生命周期与性能

- 本分支已有 `f4fe448` 限制生成脚本包缓存保留，`eecf2c1` 拒绝不兼容运行时缓存升级；实现和运行时数据位置见第二轮记录。本轮没有另行改动产品代码。
- 隔离 Release 长时样本为 622 秒、64 个进程树样本：稳定阶段 Private Bytes 中位数 880.6 MiB、Working Set 中位数 1,132.1 MiB、handles 中位数 7,066，末样本 Private Bytes 891.8 MiB；正常关闭后进程树归零。样本不是已登录牌局，没有输入到画面帧时延，也没有匹配旧版/新版配置基线，不能据此宣称因果性能提升。
- 已有 WebView2 图片/视频背景 smoke 覆盖加载和释放。本轮无同源同尺寸原图像素对照、真实牌局帧率或 16 GiB 设备压力测试；原画质量及这些设备场景未验证。

## 构建与回归

- `scripts/build-v104-trials.ps1` 完成 Official Release x64 构建、组件锁校验、manifest 验证和 ZIP 解包验证。C# 测试 **918 通过、2 跳过、0 失败**；客户端版本校验 11 个 stable/prerelease/invalid 案例通过。
- 便携包 `artifacts/client-optimization-step4-round3-release-20261213/Jinnangdai_Portable_v1.0.4.zip`：55,032,685 字节，SHA-256 `70F013204C67631DBE0AF98541241B89F0515E3AE8D845B0FB18995691133C58`。包内为锁定的锦囊袋 1.7.3 和小抄 1.21.0。
- 新包隔离数据目录真实启动 smoke 运行 12 秒，通过，退出码 0、无原生崩溃事件；首窗 451 ms、Splash ready 2,846 ms；WebView2 `160.0.4443.13 beta`。这只验证启动，不等于真实牌局或原图回归。

更完整的缓存、运行时样本及限制见 [第二轮记录](STEP4-ROUND2-RESULTS.md)。
