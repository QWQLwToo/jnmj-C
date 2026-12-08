# 锦囊妙计 C# 客户端

Windows 10 及以上的 WinUI 3 多标签客户端。每个标签使用独立 WebView2 配置，支持官服、WeGame、Steam、哔哩哔哩、vivo、小米、华为、荣耀、OPPO 等渠道登录，账号恢复和插件状态保存在本机。

## 构建

全局版本只在根目录 `version.props` 的 `CSharpClientVersion` 中维护，当前为 `1.0.4`。程序集版本、客户端显示、更新检测、安装器版本和 ZIP／安装包名称均由此生成；旧 `csharp-client-version.txt` 已迁移，不再作为版本源。支持 `x.y.z`、`x.y.zBeta[N]`、`x.y.zDev[N]`，正式包使用不带后缀的版本。两个构建入口都会检查 MSBuild 与脚本的版本解析一致。

需要 Visual Studio 2022（含 C++ x64 工具）、.NET 8 SDK、Windows App SDK、WebView2 Runtime 和 Inno Setup 7。界面构建还需要 Node.js 20.19+ 或 22.12+、npm，以及有效的 HeroUI Pro 授权。先通过 HeroUI Pro 官方 CLI 配置本机授权；不要把授权信息写入源码。MSBuild 会在缺少依赖时执行 `npm ci` 和 Pro 组件安装，并在界面源码变化时重新打包。严格构建与测试：

```powershell
.\build-csharp.ps1 -Configuration Release -NoPause
```

也可以双击 `build-csharp.cmd`，结束后窗口会保留；在终端或自动化中使用 `.\build-csharp.cmd -NoPause` 可跳过暂停并保留真实退出码。此入口统一使用 UTF-8 和逐行构建日志，避免中文乱码及动态进度刷屏。构建时自动运行输出回归，也可单独执行 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/test-csharp-build-output.ps1`。

此入口的 `dist-win-x64` 是完整、可直接运行的预打包版本，请启动其中的 `Jinnangdai.exe`，不要单独搬走客户端或 DLL。构建先在隔离候选目录完成签名、资源与发布清单校验，再整体替换输出；旧目录保留在 `artifacts/release-backups/<唯一编号>`，替换失败时自动回滚。构建使用本工作区独占锁，且不会自动结束程序；重建前请退出从该目录启动的客户端（含隐藏窗口）。缺失清单且没有原生 PRI 的不完整目录会直接报错，不再由启动器与客户端互相拉起。签名复用本机已有有效证书，不创建证书或修改信任设置。目录替换与占用回归可单独运行 `scripts/test-csharp-release-output.ps1`。

默认生成采用 B 版界面的 v1.0.4 正式免安装包，不覆盖 `dist-win-x64` 或现有安装：

```powershell
.\scripts\build-v104-trials.ps1
```

输出在 `release-output\v104\`，支持用 `-OutputRoot` 指定新的构建目录。正式包没有试用标记，沿用正式数据目录。需要追溯 A/B 对比时可显式传入 `-ReleaseKind Trial -TrialFlavors A,B`；试用包使用独立数据目录并停用覆盖更新。

发布文件优先使用英文名：安装包 `Jinnangdai_Setup_v<版本>.exe`，免安装包 `Jinnangdai_Portable_v<版本>.zip`。更新器在同类附件中优先选择英文名，并兼容历史中文文件名。

已有隔离正式包时，可用 `scripts/build-csharp-installer.ps1 -PackageDirectory <解压后的正式包目录> -OutputRoot <新的安装包输出目录>` 编译英文安装包。该入口检查发布清单并生成独立的安装器输入，无需覆盖 `dist-win-x64`；复用已有签名证书，不创建证书。

用户侧变化见 [v1.0.4 更新说明](winui-docs/RELEASE_v1.0.4.md)，验证范围见 [验证报告](winui-docs/VALIDATION_v1.0.4.md)。

## 测试

```powershell
dotnet test src-csharp\Jinnangdai.Tests\Jinnangdai.Tests.csproj -c Release -p:Platform=x64
dotnet build src-csharp\Jinnangdai.WebViewSmoke\Jinnangdai.WebViewSmoke.csproj -c Release -p:Platform=x64
```

WebView2 渠道矩阵（只生成二维码和加载网页登录页，不执行真实账号登录）：

```powershell
src-csharp\Jinnangdai.WebViewSmoke\bin\x64\Release\net8.0-windows10.0.19041.0\Jinnangdai.WebViewSmoke.exe . --web-logins
```

## 目录

- `src-csharp/` C# 客户端、登录桥、资源、测试和 WebView2 验证宿主。
- `src-ui/` 实际的 React 19、HeroUI v3 和 HeroUI Pro 界面。顶部 Dock 使用 Pro Navbar，设置窗口按需创建并在关闭时释放；界面资源离线随程序发布，不连接远程页面。
- `src-csharp/Jinnangdai.Assets/` 不加密的静态资源 DLL，直接内嵌加载 Logo 原始 PNG；随主程序引用自动构建、发布并进入安装／更新清单。
- `winui-docs/` 版本说明、验证报告和第三方组件说明。
- `src-csharp/Jinnangdai.WebViewSmoke/Fixtures/LegacyMedia/` 需要随源码保留的引擎与媒体测试输入。
- `tools/ValidationArchive/` 从历史产物中迁出的独有验证源码。
- `release-output/` 构建、截图、日志和正式包校验结果，不参与源码管理。

旧 Electron 源码已移出项目并保存在 `E:\Desktop\jinnangmiaoji\v104-electron-retired-20261206`，用于回溯，不参与构建。

界面可单独使用 `cd src-ui; npm run build` 检查类型和打包。交互依赖本机 WinUI 消息桥；普通浏览器预览不包含凭据和窗口操作。界面修改请使用真实 WinUI/WebView2 验证宿主检查窄窗、主题切换、多标签和窗口控制。改造范围及验证结果见 [HeroUI 改造验证记录](winui-docs/HEROUI_REFACTOR_VALIDATION.md)。

## 许可证

[Apache License 2.0](LICENSE)
