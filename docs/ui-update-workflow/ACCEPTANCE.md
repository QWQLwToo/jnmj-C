# 逐控件与场景验收清单（第1步盘点）

本表为待用户确认的执行清单。所有控件均未在最终源码构建上验收；“已盘点”仅代表已从目标目录代码定位，不代表通过。更新独立窗口为待实现项。相同模板按每个动态实例（每个标签、账号、插件、菜单项）展开并保存实例ID；不记录真实输入值。

公共场景：R01 单次鼠标操作；R02 20次/50ms快速重复及反向切换；R03 Tab/Shift+Tab/Enter/Space/Escape/方向键与焦点返回；R04 100/125/150/200% DPI、窄窗与溢出；R05 动画开关/系统减少动效；R06 打开关闭50轮、过渡中切换、陈旧回调；R07 网络/存储/渲染失败与重试；R08 同条件资源和实际反馈时延。仅对适用的键盘/拖动行为执行，无法适用时写明原因，不自动判通过。

每次运行追加：构建SHA、环境、实例ID、输入方法、开始/结束时间、断言、截图/日志、结果（通过/失败/阻塞/未运行）和原因。修复后保留原失败证据，并对受影响场景复测。

| ID | 窗口/区域 | 控件 | 状态 | 期望与判定 | 候选组件 | 来源 | 场景 | 本步状态 |
|---|---|---|---|---|---|---|---|---|
| T01 | 顶部与窗口 | 标题空白拖窗/双击 | 正常/最大化/边缘/缩放 | 交互控件不入拖动区；双击还原；键盘通过系统菜单可达 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T02 | 顶部与窗口 | 最小化按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T03 | 顶部与窗口 | 最大化/还原按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T04 | 顶部与窗口 | 关闭按钮 | 单标签/多标签确认/取消 | 关闭确认仅一个；取消回焦点；退出边界遵循更新会话规则 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T05 | 顶部与窗口 | Alt+Space 系统菜单 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T06 | 顶部与窗口 | 后退按钮 | 有/无历史/加载中 | 按钮与 Alt+左 状态一致；禁用不发送导航 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T07 | 顶部与窗口 | 前进按钮 | 有/无历史/加载中 | 按钮与 Alt+右 状态一致；禁用不发送导航 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T08 | 顶部与窗口 | 刷新按钮/Ctrl+R | 普通/加载/失败 | 快速刷新20次不遗留旧回调；恢复到最新导航 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T09 | 顶部与窗口 | 标签与历史菜单按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T10 | 顶部与窗口 | 标签历史搜索框 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T11 | 顶部与窗口 | 标签历史清除搜索按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T12 | 顶部与窗口 | 正在运行标签项 | 当前/后台/静音/不存在 | 选择对应ID；关闭后旧ID安全忽略 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T13 | 顶部与窗口 | 最近关闭恢复项 | 有/无历史/快速重复恢复 | 恢复槽位与渠道正确；不复活已取消会话 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T14 | 顶部与窗口 | 新建标签按钮/Ctrl+T | 普通/初始化中/窄窗 | 每个明确动作的结果可追踪；后台初始化受控 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T15 | 顶部与窗口 | 标签选择/箭头/Ctrl+Tab/Shift | 选中/未选中/溢出 | 选中标签可见；键盘顺序与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T16 | 顶部与窗口 | 标签溢出前一页箭头 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T17 | 顶部与窗口 | 标签溢出后一页箭头 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T18 | 顶部与窗口 | 标签拖动排序 | 起点/中间/末位/Escape | 顺序与ID不变；取消不误拆窗 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T19 | 顶部与窗口 | 标签拖出独立窗口 | 有效拖出/取消/最后一页 | 不丢账号所属关系；新窗口焦点正确 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T20 | 顶部与窗口 | 渠道菜单按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T21 | 顶部与窗口 | 普通渠道选项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T22 | 顶部与窗口 | 快捷扫码子菜单 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T23 | 顶部与窗口 | 官方网页登录子菜单 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T24 | 顶部与窗口 | 渠道子页返回按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T25 | 顶部与窗口 | 当前标签静音按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T26 | 顶部与窗口 | 当前标签操作菜单按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T27 | 顶部与窗口 | 菜单向左移动项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T28 | 顶部与窗口 | 菜单向右移动项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T29 | 顶部与窗口 | 菜单独立窗口项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T30 | 顶部与窗口 | 菜单关闭当前标签项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T31 | 顶部与窗口 | 标签内关闭/中键/Ctrl+W | Grouped/Inline/最后标签 | 关闭目标一致；按钮事件不误触标签选择 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T32 | 顶部与窗口 | 全局静音按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T33 | 顶部与窗口 | 客户端设置按钮（含悬停/焦点预热） | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T34 | 顶部与窗口 | 更多功能按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T35 | 顶部与窗口 | 更多：窄窗后退/前进/新建/刷新/静音替代入口 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T36 | 顶部与窗口 | 更多：恢复外部脚本并重试 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T37 | 顶部与窗口 | 更多：渠道网页子菜单/返回游戏 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T38 | 顶部与窗口 | 更多：凭据箱/设置/插件/关于入口 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T39 | 顶部与窗口 | 更多：检查与覆盖更新入口 | 当前设置页/拟议独立更新窗 | 后续改为复用单实例更新窗；不重复启动任务 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T40 | 顶部与窗口 | Tooltip 悬停/焦点提示 | 首次/菜单替换后/快速重入 | 移出/失焦/卸载清理；提示不抢焦点 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| T41 | 顶部与窗口 | 通知卡片/关闭/行动按钮 | 成功/警告/失败/堆叠 | 最多可见数量有界；不遮挡重要控件；关闭回焦点 | Pro Navbar + OSS Toolbar/Button/Tooltip；WinUI 窗口宿主 | src-ui/src/Tabs.tsx；WindowDock.tsx；MainWindow.HeroUI.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| M01 | 相关主窗覆盖层 | 加载状态/取消 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Modal/Alert/Spinner/ProgressBar/Button | src-ui/src/MainPanel.tsx；MainWindow.HeroStates.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| M02 | 相关主窗覆盖层 | 加载失败：重试 | 原导航/失败/已切换标签 | 旧回调无效；重试按钮有忙碌反馈 | OSS Modal/Alert/Spinner/ProgressBar/Button | src-ui/src/MainPanel.tsx；MainWindow.HeroStates.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| M03 | 相关主窗覆盖层 | 加载失败：安全重试/诊断入口 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Modal/Alert/Spinner/ProgressBar/Button | src-ui/src/MainPanel.tsx；MainWindow.HeroStates.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| M04 | 相关主窗覆盖层 | 二维码：获取/展示/已扫码/确认中/过期/错误 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Modal/Alert/Spinner/ProgressBar/Button | src-ui/src/MainPanel.tsx；MainWindow.HeroStates.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| M05 | 相关主窗覆盖层 | 二维码：重新获取按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Modal/Alert/Spinner/ProgressBar/Button | src-ui/src/MainPanel.tsx；MainWindow.HeroStates.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| M06 | 相关主窗覆盖层 | 二维码：取消/关闭按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Modal/Alert/Spinner/ProgressBar/Button | src-ui/src/MainPanel.tsx；MainWindow.HeroStates.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| M07 | 相关主窗覆盖层 | 官方授权壳：加载/错误/重试/取消 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Modal/Alert/Spinner/ProgressBar/Button | src-ui/src/MainPanel.tsx；MainWindow.HeroStates.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| M08 | 相关主窗覆盖层 | 授权正文原生 WebView 焦点 | 键盘/缩放/小窗口 | 正文区域不遮住取消/重试；与当前授权尝试绑定 | OSS Modal/Alert/Spinner/ProgressBar/Button | src-ui/src/MainPanel.tsx；MainWindow.HeroStates.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| M09 | 相关主窗覆盖层 | 多标签关闭确认：取消按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Modal/Alert/Spinner/ProgressBar/Button | src-ui/src/MainPanel.tsx；MainWindow.HeroStates.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| M10 | 相关主窗覆盖层 | 多标签关闭确认：确认关闭按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Modal/Alert/Spinner/ProgressBar/Button | src-ui/src/MainPanel.tsx；MainWindow.HeroStates.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C01 | 设置公共区域 | 设置窗口拖动/最小化/最大化/还原/关闭 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C02 | 设置公共区域 | 常规与启动导航项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C03 | 设置公共区域 | 界面与主题导航项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C04 | 设置公共区域 | 账号与登录导航项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C05 | 设置公共区域 | 游戏显示导航项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C06 | 设置公共区域 | 脚本与插件导航项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C07 | 设置公共区域 | 性能与诊断导航项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C08 | 设置公共区域 | 隐私与权限导航项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C09 | 设置公共区域 | 更新与关于导航项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C10 | 设置公共区域 | 实验性功能导航项 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C11 | 设置公共区域 | 侧栏窄窗触发/关闭/Escape | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C12 | 设置公共区域 | Ctrl+B 侧栏快捷键及冲突检查 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C13 | 设置公共区域 | 设置搜索输入框 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C14 | 设置公共区域 | 搜索结果分类跳转按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C15 | 设置公共区域 | 保存状态/重试保存按钮 | 保存中/成功/失败/重开窗口 | 重复保存合并；失败保留会话值；重试后落盘与回读一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C16 | 设置公共区域 | 运行终端展开/收起按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C17 | 设置公共区域 | 通知关闭/通知行动按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C18 | 设置公共区域 | 确认对话框关闭按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C19 | 设置公共区域 | 确认对话框取消按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C20 | 设置公共区域 | 确认对话框次要按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| C21 | 设置公共区域 | 确认对话框主要按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Sidebar；OSS TextField/Input/Modal/Button/Toast | src-ui/src/Settings.tsx；WindowDock.tsx；Notifications.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| G01 | 常规与启动 | 打开外观设置按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Switch | SettingsWindow.xaml.cs：RenderGeneralSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| G02 | 常规与启动 | 恢复上次打开账号开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Switch | SettingsWindow.xaml.cs：RenderGeneralSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| G03 | 常规与启动 | 关闭前确认开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Switch | SettingsWindow.xaml.cs：RenderGeneralSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| G04 | 常规与启动 | 新标签默认静音开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Switch | SettingsWindow.xaml.cs：RenderGeneralSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| A01 | 界面与主题 | 颜色模式选择 | System/Light/Dark/系统变更 | 热切换不丢输入、滚动与游戏状态 | OSS Select/Switch/Button | SettingsWindow.Appearance.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| A02 | 界面与主题 | 标签操作方式选择 | Grouped/Inline/窄窗 | 显示正确操作；布局改变后焦点仍可达 | OSS Select/Switch/Button | SettingsWindow.Appearance.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| A03 | 界面与主题 | 主题切换动画开关 | 开/关/系统减少动效 | CSS、WAAPI、Pro 过渡同时尊重减少动效 | OSS Select/Switch/Button | SettingsWindow.Appearance.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| A04 | 界面与主题 | 预览主要操作按钮（仅示例） | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Select/Switch/Button | SettingsWindow.Appearance.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| A05 | 界面与主题 | 预览次要操作按钮（仅示例） | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Select/Switch/Button | SettingsWindow.Appearance.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| A06 | 界面与主题 | 预览开关（仅示例） | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Select/Switch/Button | SettingsWindow.Appearance.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L01 | 账号与登录 | 自动保存登录凭据开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L02 | 账号与登录 | 退出所有账号按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L03 | 账号与登录 | 清空已存账号按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L04 | 账号与登录 | 默认游戏渠道选择 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L05 | 账号与登录 | 默认扫码方式选择 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L06 | 账号与登录 | 当前标签快速换服选择 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L07 | 账号与登录 | 切换时退出登录复选框 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L08 | 账号与登录 | 快速换服确认按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L09 | 账号与登录 | 昵称/渠道搜索输入框 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L10 | 账号与登录 | 清除账号搜索按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L11 | 账号与登录 | 账号卡片登录按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L12 | 账号与登录 | 账号卡片删除按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L13 | 账号与登录 | 显示更多账号按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| L14 | 账号与登录 | 账号空态/读取失败/保存失败恢复 | 空/大列表/损坏/无权限 | 仅夹具数据；不读真实凭据；错误可见且不清空原数据 | OSS Switch/Select/Checkbox/Card/TextField/Button；Pro ItemCard | Settings.tsx；SettingsWindow.xaml.cs：Accounts/Entries | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| V01 | 游戏显示 | 显示模式选择（无/智能/手动） | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Select/Slider/NumberField/Button + 原生游戏调整框 | src-ui/src/ViewportSettings.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| V02 | 游戏显示 | 手动画面缩放滑块 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Select/Slider/NumberField/Button + 原生游戏调整框 | src-ui/src/ViewportSettings.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| V03 | 游戏显示 | 百分比数值输入（25–150） | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Select/Slider/NumberField/Button + 原生游戏调整框 | src-ui/src/ViewportSettings.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| V04 | 游戏显示 | 百分比减小按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Select/Slider/NumberField/Button + 原生游戏调整框 | src-ui/src/ViewportSettings.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| V05 | 游戏显示 | 百分比增大按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Select/Slider/NumberField/Button + 原生游戏调整框 | src-ui/src/ViewportSettings.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| V06 | 游戏显示 | 显示/隐藏调整框按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Select/Slider/NumberField/Button + 原生游戏调整框 | src-ui/src/ViewportSettings.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| V07 | 游戏显示 | 恢复最大游戏区域按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Select/Slider/NumberField/Button + 原生游戏调整框 | src-ui/src/ViewportSettings.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| V08 | 游戏显示 | 游戏四角调整框 | 四角/缩放/越界/切回智能 | 坐标与DPI一致；裁剪有说明；不修改游戏渲染业务 | OSS Select/Slider/NumberField/Button + 原生游戏调整框 | src-ui/src/ViewportSettings.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P01 | 脚本与插件 | 已安装/插件市场切换 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P02 | 脚本与插件 | 插件链接输入框 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P03 | 脚本与插件 | 从链接安装按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P04 | 脚本与插件 | 选择本地脚本按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P05 | 脚本与插件 | 插件启用开关（每个插件） | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P06 | 脚本与插件 | 插件管理按钮（每个插件） | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P07 | 脚本与插件 | 运行游戏标签选择 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P08 | 脚本与插件 | 应用并重载按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P09 | 脚本与插件 | 安装入口折叠开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P10 | 脚本与插件 | 管理对话框命令按钮（每条命令） | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P11 | 脚本与插件 | 重新导入替换/检查更新按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P12 | 脚本与插件 | 管理卸载按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P13 | 脚本与插件 | 管理关闭按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| P14 | 脚本与插件 | Dev 市场门控/列表/空态 | Stable禁用/Dev开启/目录未配置 | 使用可控夹具验证门控；没有真实目录不声称市场实际安装通过 | Pro Segment/ItemCard/EmptyState；OSS Switch/Input/Disclosure/Modal/Button | Settings.tsx；SettingsWindow.Plugins.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| F01 | 性能与诊断 | 硬件加速开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Alert | SettingsWindow.xaml.cs：RenderPerformanceSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| F02 | 性能与诊断 | 错峰加载标签开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Alert | SettingsWindow.xaml.cs：RenderPerformanceSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| F03 | 性能与诊断 | 后台内存优化开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Alert | SettingsWindow.xaml.cs：RenderPerformanceSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| F04 | 性能与诊断 | 导出诊断报告按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Alert | SettingsWindow.xaml.cs：RenderPerformanceSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| Q01 | 隐私与权限 | 摄像头权限开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Modal/Alert | SettingsWindow.xaml.cs：RenderPermissionsSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| Q02 | 隐私与权限 | 麦克风权限开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Modal/Alert | SettingsWindow.xaml.cs：RenderPermissionsSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| Q03 | 隐私与权限 | 地理位置权限开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Modal/Alert | SettingsWindow.xaml.cs：RenderPermissionsSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| Q04 | 隐私与权限 | 系统通知权限开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Modal/Alert | SettingsWindow.xaml.cs：RenderPermissionsSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| Q05 | 隐私与权限 | 剪贴板读取权限开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Modal/Alert | SettingsWindow.xaml.cs：RenderPermissionsSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| Q06 | 隐私与权限 | 重置所有权限按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Modal/Alert | SettingsWindow.xaml.cs：RenderPermissionsSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| Q07 | 隐私与权限 | 重置确认/取消按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Modal/Alert | SettingsWindow.xaml.cs：RenderPermissionsSection | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| U01 | 更新与关于（现有） | 内置插件自动更新开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Button/ProgressBar/Alert | SettingsWindow.xaml.cs：CreateClientUpdateCard | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| U02 | 更新与关于（现有） | 立即检查插件更新按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Button/ProgressBar/Alert | SettingsWindow.xaml.cs：CreateClientUpdateCard | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| U03 | 更新与关于（现有） | 稳定/Beta/Dev 渠道选择 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Button/ProgressBar/Alert | SettingsWindow.xaml.cs：CreateClientUpdateCard | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| U04 | 更新与关于（现有） | 客户端检查更新按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Button/ProgressBar/Alert | SettingsWindow.xaml.cs：CreateClientUpdateCard | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| U05 | 更新与关于（现有） | 下载并覆盖更新按钮（现有） | 发现更新/下载/失败 | 已发现下载后直接应用；后续拆分下载、校验、显式安装 | OSS Switch/Select/Button/ProgressBar/Alert | SettingsWindow.xaml.cs：CreateClientUpdateCard | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| U06 | 更新与关于（现有） | 当前实际运行版本与下载版本展示 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Button/ProgressBar/Alert | SettingsWindow.xaml.cs：CreateClientUpdateCard | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| U07 | 更新与关于（现有） | GitHub 仓库链接 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Select/Button/ProgressBar/Alert | SettingsWindow.xaml.cs：CreateClientUpdateCard | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B01 | 实验性背景 | 在游戏中提供自定义背景开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B02 | 实验性背景 | 安装依赖插件按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B03 | 实验性背景 | 应用牌局背景按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B04 | 实验性背景 | 牌局图片/视频文件选择按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B05 | 实验性背景 | 格式与运行说明折叠 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B06 | 实验性背景 | 游戏应用状态与故障详情折叠 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B07 | 实验性背景 | 选择标签并手动重载按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B08 | 实验性背景 | 重试牌局预览同步按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B09 | 实验性背景 | 启用大厅背景开关 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B10 | 实验性背景 | 应用大厅背景按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B11 | 实验性背景 | 大厅图片/视频文件选择按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B12 | 实验性背景 | 大厅实际应用状态折叠 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| B13 | 实验性背景 | 重新读取大厅预览按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Switch/Button/Disclosure/Alert + 原生文件选择器 | SettingsWindow.Experiments.cs；SettingsWindow.LobbyBackground.cs | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| N01 | 运行终端 | 暂停/继续按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Input；既有原生 select（候选OSS Select） | src-ui/src/Terminal.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| N02 | 运行终端 | 自动跟随按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Input；既有原生 select（候选OSS Select） | src-ui/src/Terminal.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| N03 | 运行终端 | 警告与错误/全部日志按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Input；既有原生 select（候选OSS Select） | src-ui/src/Terminal.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| N04 | 运行终端 | 终端关键字筛选输入 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Input；既有原生 select（候选OSS Select） | src-ui/src/Terminal.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| N05 | 运行终端 | 日志来源选择 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Input；既有原生 select（候选OSS Select） | src-ui/src/Terminal.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| N06 | 运行终端 | 日志导出按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Input；既有原生 select（候选OSS Select） | src-ui/src/Terminal.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| N07 | 运行终端 | 清屏按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Input；既有原生 select（候选OSS Select） | src-ui/src/Terminal.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| N08 | 运行终端 | 收起终端按钮 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | OSS Button/Input；既有原生 select（候选OSS Select） | src-ui/src/Terminal.tsx | R01–R05；生命周期/故障项加 R06–R08 | 未运行（已盘点） |
| W01 | 拟议独立更新窗口 | 打开/重复打开入口 | 未创建/可见/已隐藏/已有任务 | 全应用一份会话一扇窗口；重复打开仅恢复并激活 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W02 | 拟议独立更新窗口 | 检查按钮 | 空闲/检查中/失败/可更新/最新 | 重复点击只保留一个检查；渠道变更丢弃旧结果 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W03 | 拟议独立更新窗口 | 渠道选择（操作中禁用或需明确取消） | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W04 | 拟议独立更新窗口 | 版本/发布说明/已下载字节/速度/真实阶段展示 | 常态/焦点/禁用或忙碌 | 单次准确、重复操作受控；状态与宿主一致 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W05 | 拟议独立更新窗口 | 下载按钮 | 可更新/下载中/已完成 | 一次任务；未知长度显示不定进度；下载完成不自动安装 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W06 | 拟议独立更新窗口 | 取消下载按钮 | 下载中/取消中/已取消 | 显式取消；partial 清理受控；再次下载可恢复到定义状态 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W07 | 拟议独立更新窗口 | 重试按钮 | 网络/超时/校验失败/磁盘满 | 新会话ID；错误可见；不重复执行安装 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W08 | 拟议独立更新窗口 | 关闭 X/Alt+F4 | 检查/下载/校验/就绪/失败 | 统一隐藏；不释放任务；提示任务仍在运行 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W09 | 拟议独立更新窗口 | 隐藏按钮 | 可见/隐藏/正在下载 | 仅隐藏视图；已启动更新继续执行 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W10 | 拟议独立更新窗口 | 恢复窗口 | 所有可隐藏状态 | 读取同一会话当前字节和阶段；不重置为0/不伪造百分比 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W11 | 拟议独立更新窗口 | 立即安装按钮 | 可信校验完成/签名失败/未校验 | 仅可信就绪可点击；明确确认；本任务只在临时目标验证调用 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W12 | 拟议独立更新窗口 | 安装确认/取消 | 有账号运行/用户拒绝/准备退出 | 拒绝不丢已下载包；只有成功启动安装器才协调退出 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W13 | 拟议独立更新窗口 | 退出应用提示 | 更新运行/无更新/安装中 | 区别于隐藏；明确后台任务随应用退出终止，允许返回继续 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W14 | 拟议独立更新窗口 | 校验/错误详情 | 哈希错/签名错/无哈希/错误发布者 | 阻止安装；保留既有安全限制；错误有恢复入口 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
| W15 | 拟议独立更新窗口 | 安装过程/取消边界 | 启动失败/UAC拒绝/文件占用/回滚 | 只在临时安装目标和调用替身验证；生产安装未验证 | WinUI Window + OSS ProgressBar/Alert/Button/Select；应用级 UpdateSession | 待实现；复用 GitHubUpdateService/OverwriteUpdater | R01–R05；生命周期/故障项加 R06–R08 | 待实现、未运行 |
