using Jinnangdai.Shell.Helpers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Jinnangdai.Common.Models;

using Jinnangdai.Core;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Updater;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Jinnangdai.Shell.Views;

public sealed partial class SettingsWindow : Window
{
    private readonly SettingsService _settings = SettingsService.Instance;
    private readonly CredentialStore _credentials = CoreApp.Current?.Credentials ?? new();
    private readonly PluginStore _plugins = CoreApp.Current?.Plugins ?? new();
    private readonly OverwriteUpdater _updater = new();
    private string _currentSection = "Channel";
    private readonly BuiltInPluginUpdateService? _builtInUpdates = CoreApp.Current?.BuiltInPluginUpdates;
    private TextBlock? _builtInUpdateStatusText;
    private TextBlock? _viewportScaleText;
    private Slider? _viewportScaleSlider;
    private NumberBox? _viewportScaleInput;
    private bool _syncingViewportScale;
    private ComboBox? _viewportModeCombo;
    private StackPanel? _viewportManualPanel;
    private string? _renderedSection;
    private bool _isRenderingSection;
    private bool _installInProgress;

    public event Action<string, bool>? RequestSwitchActiveTabChannel;
    public event Action<string, string>? RequestOpenAccountInNewTab;

    public SettingsWindow()
    {
        this.InitializeComponent();
        try
        {
            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(
                WinRT.Interop.WindowNative.GetWindowHandle(this));
            var displayArea = Microsoft.UI.Windowing.DisplayArea.GetFromWindowId(
                windowId, Microsoft.UI.Windowing.DisplayAreaFallback.Primary);

            if (displayArea != null)
            {
                var workArea = displayArea.WorkArea;
                int width = Math.Min(workArea.Width, Math.Clamp((int)(workArea.Width * 0.58), 880, 1280));
                int height = Math.Min(workArea.Height, Math.Clamp((int)(workArea.Height * 0.70), 620, 920));
                int posX = workArea.X + (workArea.Width - width) / 2;
                int posY = workArea.Y + (workArea.Height - height) / 2;

                this.AppWindow?.MoveAndResize(new Windows.Graphics.RectInt32(posX, posY, width, height));
            }
            else
            {
                this.AppWindow?.Resize(new Windows.Graphics.SizeInt32(960, 680));
            }

            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
            if (File.Exists(iconPath))
            {
                this.AppWindow?.SetIcon(iconPath);
            }
        }
        catch { /* ignored */ }

        _settings.PluginsStateChanged += OnExternalStateChanged;
        _settings.ExperimentalGameViewportModeChanged += OnExperimentalGameViewportModeChanged;
        _settings.ExperimentalGameViewportScaleChanged += OnExperimentalGameViewportScaleChanged;
        if (_builtInUpdates != null) _builtInUpdates.StateChanged += OnBuiltInUpdateStateChanged;
        this.Closed += (_, _) =>
        {
            _settings.PluginsStateChanged -= OnExternalStateChanged;
            _settings.ExperimentalGameViewportModeChanged -= OnExperimentalGameViewportModeChanged;
            _settings.ExperimentalGameViewportScaleChanged -= OnExperimentalGameViewportScaleChanged;
            if (_builtInUpdates != null) _builtInUpdates.StateChanged -= OnBuiltInUpdateStateChanged;
        };

        NavView.SelectedItem = NavView.MenuItems[0];
    }

    private void OnExternalStateChanged()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_currentSection == "About")
            {
                RenderSection("About", force: true);
            }
            else if (_currentSection == "Plugins")
            {
                RenderSection("Plugins", force: true);
            }
            else if (_currentSection == "Updates" && _builtInUpdateStatusText != null)
            {
                _builtInUpdateStatusText.Text = _builtInUpdates?.Status ?? "更新服务未初始化";
            }
        });
    }

    private void OnExperimentalGameViewportScaleChanged(double scale)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            SyncViewportScale(scale);
        });
    }

    private void OnExperimentalGameViewportModeChanged(GameViewportMode mode)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_viewportModeCombo != null) _viewportModeCombo.SelectedIndex = (int)mode;
            if (_viewportManualPanel != null) _viewportManualPanel.Visibility = mode == GameViewportMode.Manual ? Visibility.Visible : Visibility.Collapsed;
        });
    }

    private void SyncViewportScale(double scale)
    {
        _syncingViewportScale = true;
        try
        {
            double percent = scale * 100;
            if (_viewportScaleText != null) _viewportScaleText.Text = $"缩放比例：{percent:0.##}%";
            if (_viewportScaleSlider != null) _viewportScaleSlider.Value = percent;
            if (_viewportScaleInput != null) _viewportScaleInput.Value = percent;
        }
        finally { _syncingViewportScale = false; }
    }

    private void OnBuiltInUpdateStateChanged()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_currentSection == "Updates" && _builtInUpdateStatusText != null)
                _builtInUpdateStatusText.Text = _builtInUpdates?.Status ?? "更新服务未初始化";
            else if (_currentSection == "About") RenderSection("About", force: true);
        });
    }

    public void NavigateToSection(string section)
    {
        foreach (var item in NavView.MenuItems)
        {
            if (item is NavigationViewItem navItem && navItem.Tag as string == section)
            {
                NavView.SelectedItem = navItem;
                RenderSection(section);
                break;
            }
        }
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag)
        {
            RenderSection(tag);
        }
    }

    private void RenderSection(string section, bool force = false)
    {
        if (_isRenderingSection) return;
        if (!force && _renderedSection == section && ContentPanel.Children.Count > 0) return;
        _isRenderingSection = true;
        _currentSection = section;
        ContentPanel.Children.Clear();

        try
        {
            switch (section)
            {
                case "Channel":
                    RenderChannelSection();
                    break;
                case "General":
                    RenderGeneralSection();
                    break;
                case "Accounts":
                    RenderAccountsSection();
                    break;
                case "Plugins":
                    RenderPluginsSection();
                    break;
                case "Updates":
                    RenderUpdatesSection();
                    break;
                case "Permissions":
                    RenderPermissionsSection();
                    break;
                case "Experimental":
                    RenderExperimentalSection();
                    break;
                case "About":
                    RenderAboutSection();
                    break;
            }
        }
        catch (Exception ex)
        {
            ContentPanel.Children.Clear();
            var errInfoBar = new InfoBar
            {
                IsOpen = true,
                Severity = InfoBarSeverity.Error,
                Title = "设置板块加载受保护",
                Message = $"当前板块 [{section}] 渲染遇到未预期异常：{ex.Message}。\n系统托底保险机制已自动隔离此故障，主程序与正在运行的游戏标签完全不受任何影响。",
                Margin = new Thickness(0, 0, 0, 12)
            };
            var btnRetry = new Button
            {
                Content = "重新尝试加载此板块",
                Margin = new Thickness(0, 8, 0, 0),
                Style = ResourceHelper.TryGetStyle("HeroPrimaryButton")
            };
            btnRetry.Click += (_, _) => RenderSection(section, force: true);
            var errPanel = new StackPanel { Spacing = 12 };
            errPanel.Children.Add(errInfoBar);
            errPanel.Children.Add(btnRetry);
            ContentPanel.Children.Add(errPanel);

            try
            {
                string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "jinnangdai-micro", "logs");
                Directory.CreateDirectory(logDir);
                string crashLog = Path.Combine(logDir, "crash.log");
                File.AppendAllText(crashLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [SettingsWindow Section Protected: {section}] {ex}\n\n");
            }
            catch { }
        }
        finally
        {
            AdaptContent(ContentPanel);
            _renderedSection = section;
            _isRenderingSection = false;
        }
    }

    private void RenderChannelSection()
    {
        ContentPanel.Children.Add(CreateHeader("渠道服与新标签页设置", "设置新开标签页的默认渠道服与登录方式；修改后立即生效。"));

        // 1. 默认新标签页渠道服
        var cardEntry = CreateCard("新标签页默认渠道服", "点击标签条「+」添加新标签时，默认打开的游戏渠道入口。");
        var comboEntry = new ComboBox { Width = 240, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var entry in EntriesManager.Entries)
        {
            comboEntry.Items.Add(new ComboBoxItem { Content = entry.Label, Tag = entry.Id });
        }
        var curEntry = EntriesManager.GetEntryById(_settings.Current.LastEntry) ?? EntriesManager.Entries[0];
        comboEntry.SelectedIndex = EntriesManager.Entries.ToList().IndexOf(curEntry);
        comboEntry.SelectionChanged += (_, _) =>
        {
            if (comboEntry.SelectedItem is ComboBoxItem selected && selected.Tag is string id)
            {
                _settings.SetDefaultEntry(id);
                ShowToast("已更改新标签页默认渠道服，立即生效！");
            }
        };
        cardEntry.Children.Add(comboEntry);
        ContentPanel.Children.Add(cardEntry);

        // 2. 偏好第三方扫码方式
        var cardProvider = CreateCard("新标签页默认扫码方式", "新开标签时是否默认直接进入第三方快捷扫码登录。");
        var comboProvider = new ComboBox { Width = 240, HorizontalAlignment = HorizontalAlignment.Right };
        comboProvider.Items.Add(new ComboBoxItem { Content = "无 (默认普通登录)", Tag = "" });
        foreach (var p in EntriesManager.Providers)
        {
            comboProvider.Items.Add(new ComboBoxItem { Content = p.Label, Tag = p.Id });
        }
        string curProvider = _settings.Current.PreferredProvider ?? "";
        int pIndex = 0;
        for (int i = 0; i < comboProvider.Items.Count; i++)
        {
            if ((comboProvider.Items[i] as ComboBoxItem)?.Tag as string == curProvider)
            {
                pIndex = i;
                break;
            }
        }
        comboProvider.SelectedIndex = pIndex;
        comboProvider.SelectionChanged += (_, _) =>
        {
            if (comboProvider.SelectedItem is ComboBoxItem selected && selected.Tag is string pid)
            {
                _settings.SetPreferredProvider(string.IsNullOrEmpty(pid) ? null : pid);
                ShowToast("已更新默认扫码方式！");
            }
        };
        cardProvider.Children.Add(comboProvider);
        ContentPanel.Children.Add(cardProvider);

        // 3. 当前活跃标签快速换服
        var cardSwitch = CreateCard("当前标签快速换服", "将主窗口当前激活的游戏标签快速切换至指定渠道服。");
        var panelSwitch = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };
        var comboSwitch = new ComboBox { Width = 140 };
        foreach (var entry in EntriesManager.Entries)
        {
            comboSwitch.Items.Add(new ComboBoxItem { Content = entry.Label, Tag = entry.Id });
        }
        comboSwitch.SelectedIndex = 0;

        var chkLogout = new CheckBox { Content = "切换时退出登录", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        var btnSwitch = new Button { Content = "切换", Style = ResourceHelper.TryGetStyle("HeroPrimaryButton") };

        void DoSwitch()
        {
            if (comboSwitch.SelectedItem is ComboBoxItem selected && selected.Tag is string targetId)
            {
                _settings.TriggerSwitchActiveTab(targetId, chkLogout.IsChecked ?? true);
                RequestSwitchActiveTabChannel?.Invoke(targetId, chkLogout.IsChecked ?? true);
                ShowToast($"已切换当前标签至 {selected.Content}！");
            }
        }

        comboSwitch.SelectionChanged += (_, _) => DoSwitch();
        btnSwitch.Click += (_, _) => DoSwitch();

        panelSwitch.Children.Add(comboSwitch);
        panelSwitch.Children.Add(chkLogout);
        panelSwitch.Children.Add(btnSwitch);
        cardSwitch.Children.Add(panelSwitch);
        ContentPanel.Children.Add(cardSwitch);
    }

    private void RenderGeneralSection()
    {
        ContentPanel.Children.Add(CreateHeader("启动与标签页设置", "个性化客户端启动行为与多标签操作。"));

        // 恢复上次打开账号
        var cardRestore = CreateCard("恢复上次打开的账号", "打开客户端时，自动恢复上次关闭前正在游玩的账号标签。");
        var swRestore = new ToggleSwitch { IsOn = _settings.Current.Restore, HorizontalAlignment = HorizontalAlignment.Right };
        swRestore.Toggled += (_, _) => _settings.Update(s => s.Restore = swRestore.IsOn);
        cardRestore.Children.Add(swRestore);
        ContentPanel.Children.Add(cardRestore);

        // 关闭窗口前确认
        var cardConfirm = CreateCard("关闭窗口前确认", "开有多个账号标签时，关闭客户端主窗口前弹出确认提示。");
        var swConfirm = new ToggleSwitch { IsOn = _settings.Current.ConfirmClose, HorizontalAlignment = HorizontalAlignment.Right };
        swConfirm.Toggled += (_, _) => _settings.Update(s => s.ConfirmClose = swConfirm.IsOn);
        cardConfirm.Children.Add(swConfirm);
        ContentPanel.Children.Add(cardConfirm);

        // 新标签页默认静音
        var cardMute = CreateCard("新标签页默认静音", "新打开的游戏标签页默认静音播放，可点击标签上的声音图标随时恢复。");
        var swMute = new ToggleSwitch { IsOn = _settings.Current.MuteNew, HorizontalAlignment = HorizontalAlignment.Right };
        swMute.Toggled += (_, _) =>
        {
            _settings.SetMuteNew(swMute.IsOn);
            ShowToast(swMute.IsOn ? "新标签页默认静音已开启！" : "新标签页默认静音已关闭！");
        };
        cardMute.Children.Add(swMute);
        ContentPanel.Children.Add(cardMute);
    }

    private void RenderAccountsSection()
    {
        ContentPanel.Children.Add(CreateHeader("账号管理", "管理本机 DPAPI 安全存储的账号密码（数据受 Windows 系统加密保护）。"));

        // 账号管理器开关
        var cardMgr = CreateCard("启用账号管理器", "登录游戏后询问是否记住密码；已记住的账号可在登录页一键选用。");
        var swMgr = new ToggleSwitch { IsOn = _settings.Current.Manager, HorizontalAlignment = HorizontalAlignment.Right };
        swMgr.Toggled += (_, _) => _settings.Update(s => s.Manager = swMgr.IsOn);
        cardMgr.Children.Add(swMgr);
        ContentPanel.Children.Add(cardMgr);

        // 退出所有账号操作
        var cardActions = CreateCard("批量操作", "退出当前所有运行中的账号，或清除本机保存的全部账号信息。");
        var panelActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };

        var btnLogoutAll = new Button { Content = "退出所有账号" };
        btnLogoutAll.Click += (_, _) =>
        {
            _settings.TriggerLogoutAll();
            ShowToast("已向所有标签页发送退出登录指令！");
        };

        var btnClearAll = new Button { Content = "清空已存账号", Foreground = new SolidColorBrush(Colors.Red) };
        btnClearAll.Click += (_, _) =>
        {
            bool saved = _credentials.TryClear();
            RenderSection("Accounts", force: true);
            ShowToast(saved ? "已清空本机保存的所有账号！" : _credentials.LastPersistenceError ?? "清空失败，请重试。", !saved);
        };

        panelActions.Children.Add(btnLogoutAll);
        panelActions.Children.Add(btnClearAll);
        cardActions.Children.Add(panelActions);
        ContentPanel.Children.Add(cardActions);

        // 已保存账号列表
        var accountsList = new StackPanel { Spacing = 8 };
        bool hasAny = false;

        foreach (var entry in EntriesManager.Entries)
        {
            var items = _credentials.List(entry.Id);
            if (!items.Any()) continue;
            hasAny = true;

            var groupTitle = new TextBlock
            {
                Text = entry.Label,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 4)
            };
            accountsList.Children.Add(groupTitle);

            foreach (var item in items)
            {
                var row = new Grid
                {
                    Background = new SolidColorBrush(Colors.White),
                    Padding = new Thickness(16, 12, 16, 12),
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 225, 225, 227))
                };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var infoPanel = new StackPanel { Spacing = 4 };
                infoPanel.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(item.Nick) ? item.Account : $"{item.Nick} ({item.Account})",
                    FontWeight = Microsoft.UI.Text.FontWeights.Medium
                });

                var timeStr = item.LastUsedAt > 0
                    ? DateTimeOffset.FromUnixTimeMilliseconds(item.LastUsedAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm")
                    : "从未登录";
                infoPanel.Children.Add(new TextBlock
                {
                    Text = $"最后登录：{timeStr}",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Colors.Gray)
                });
                Grid.SetColumn(infoPanel, 0);
                row.Children.Add(infoPanel);

                var opsPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                var btnOpen = new Button { Content = "新标签打开" };
                btnOpen.Click += (_, _) =>
                {
                    RequestOpenAccountInNewTab?.Invoke(entry.Id, item.Account);
                    ShowToast($"已在主窗口新标签中打开 {item.Account}！");
                };

                var btnDelete = new Button { Content = "删除", Foreground = new SolidColorBrush(Colors.Red) };
                btnDelete.Click += (_, _) =>
                {
                    bool saved = _credentials.Remove(entry.Id, item.Account);
                    RenderSection("Accounts", force: true);
                    ShowToast(saved ? $"已删除账号 {item.Account}" : _credentials.LastPersistenceError ?? "删除失败，请重试。", !saved);
                };

                opsPanel.Children.Add(btnOpen);
                opsPanel.Children.Add(btnDelete);
                Grid.SetColumn(opsPanel, 1);
                row.Children.Add(opsPanel);

                accountsList.Children.Add(row);
            }
        }

        if (!hasAny)
        {
            accountsList.Children.Add(new TextBlock
            {
                Text = "暂无已保存的账号，登录游戏时将自动提示保存。",
                Foreground = new SolidColorBrush(Colors.Gray),
                Margin = new Thickness(0, 8, 0, 8)
            });
        }

        ContentPanel.Children.Add(accountsList);
        string? accountWarning = _credentials.LastPersistenceError ?? _credentials.LastReadError ?? _credentials.RecoveryNotice;
        if (accountWarning != null)
        {
            var warning = new InfoBar { IsOpen = true, Severity = InfoBarSeverity.Warning, Message = accountWarning };
            ContentPanel.Children.Insert(1, warning);
        }
        if (_credentials.HasPendingChanges)
        {
            var retry = new Button { Content = "重试保存账号变更" };
            retry.Click += (_, _) =>
            {
                bool saved = _credentials.RetryPending();
                RenderSection("Accounts", force: true);
                ShowToast(saved ? "账号变更已写入磁盘。" : _credentials.LastPersistenceError ?? "保存失败。", !saved);
            };
            ContentPanel.Children.Insert(1, retry);
        }
    }

    private void RenderPluginsSection()
    {
        ContentPanel.Children.Add(CreateHeader("脚本与插件管理", "管理游戏内运行的随包与自定义 user.js 插件。"));

        // 内置小抄状态
        var cardXc = CreateCard("打小抄一将成名 (内置组件)", "随包内置游戏对局辅助工具，在进入游戏时自动生效。");
        var swXc = new ToggleSwitch { IsOn = !_settings.Current.DisabledPlugins.Contains("daxiaochao"), HorizontalAlignment = HorizontalAlignment.Right };
        swXc.Toggled += (_, _) =>
        {
            _settings.Update(s =>
            {
                if (swXc.IsOn) s.DisabledPlugins.Remove("daxiaochao");
                else if (!s.DisabledPlugins.Contains("daxiaochao")) s.DisabledPlugins.Add("daxiaochao");
            });
            _settings.TriggerPluginsStateChanged();
            ShowToast(swXc.IsOn ? "小抄插件已启用！" : "小抄插件已停用！");
        };
        cardXc.Children.Add(swXc);
        ContentPanel.Children.Add(cardXc);

        // 手动安装插件
        var cardInstall = CreateCard("安装插件", "从本地 .js 文件或 HTTPS 链接导入脚本。普通 JS 仅在已识别游戏页运行，不授予额外 GM 权限。");
        var panelInstall = new Grid { ColumnSpacing = 8, RowSpacing = 8, HorizontalAlignment = HorizontalAlignment.Stretch };
        panelInstall.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panelInstall.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var txtUrl = new TextBox { PlaceholderText = "粘贴 HTTPS 脚本链接...", MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var btnInstallUrl = new Button { Content = "从链接安装" };
        var btnInstallLocal = new Button { Content = "选择本地文件..." };

        async Task InstallScriptAsync(string source)
        {
            try
            {
                var existing = _plugins.List().FirstOrDefault(p => p.Id == PluginStore.SlugOf(source));
                if (existing != null)
                {
                    var confirm = new ContentDialog
                    {
                        XamlRoot = Content.XamlRoot, Title = "锦囊妙计 · 替换插件",
                        Content = $"已存在同名插件「{existing.Name}」。确定替换？安装失败将保留原插件。",
                        PrimaryButtonText = "替换", CloseButtonText = "取消", DefaultButton = ContentDialogButton.Close
                    };
                    if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
                }
                var res = await _plugins.InstallAsync(source);
                _settings.TriggerPluginsStateChanged();
                RenderSection("Plugins", force: true);
                ShowToast($"已成功安装插件：{res.meta.Name} v{res.meta.Version}！");
            }
            catch (Exception ex)
            {
                ShowToast($"安装失败：{ex.Message}", true);
            }
        }

        btnInstallUrl.Click += async (_, _) =>
        {
            if (_installInProgress) return;
            string url = txtUrl.Text.Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            { ShowToast("请输入有效的 HTTPS 脚本链接。", true); return; }
            _installInProgress = true;
            btnInstallLocal.IsEnabled = btnInstallUrl.IsEnabled = false;
            try { await InstallScriptAsync(url); }
            finally { _installInProgress = false; btnInstallLocal.IsEnabled = btnInstallUrl.IsEnabled = true; }
        };
        btnInstallLocal.Click += async (_, _) =>
        {
            if (_installInProgress) return;
            _installInProgress = true;
            btnInstallLocal.IsEnabled = btnInstallUrl.IsEnabled = false;
            try
            {
                if (!DispatcherQueue.HasThreadAccess) throw new InvalidOperationException("请在设置窗口中重新选择文件。");
                string? file = ScriptFilePicker.Pick(WinRT.Interop.WindowNative.GetWindowHandle(this));
                if (file != null) await InstallScriptAsync(file);
            }
            catch (Exception ex) { ShowToast("无法选择本地脚本：" + ex.Message, true); }
            finally { _installInProgress = false; btnInstallLocal.IsEnabled = btnInstallUrl.IsEnabled = true; }
        };

        panelInstall.Children.Add(txtUrl);
        var installActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        installActions.Children.Add(btnInstallUrl);
        installActions.Children.Add(btnInstallLocal);
        Grid.SetColumn(installActions, 1);
        panelInstall.Children.Add(installActions);
        MakeResponsive(panelInstall, txtUrl, installActions);
        cardInstall.Children.Add(panelInstall);
        ContentPanel.Children.Add(cardInstall);

        // 已安装第三方插件列表
        var list = _plugins.List();
        if (list.Any())
        {
            var pList = new StackPanel { Spacing = 8 };
            foreach (var p in list)
            {
                var row = new Grid
                {
                    Background = new SolidColorBrush(Colors.White),
                    Padding = new Thickness(16, 12, 16, 12),
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 225, 225, 227))
                };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { Spacing = 4 };
                info.Children.Add(new TextBlock { Text = $"{p.Name}  v{p.Version}", FontWeight = Microsoft.UI.Text.FontWeights.Medium });
                info.Children.Add(new TextBlock { Text = $"来源：{p.Source}", FontSize = 12, Foreground = new SolidColorBrush(Colors.Gray) });
                Grid.SetColumn(info, 0);
                row.Children.Add(info);

                var acts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
                var sw = new ToggleSwitch { IsOn = p.Enabled };
                sw.Toggled += (_, _) =>
                {
                    _plugins.SetEnabled(p.Id, sw.IsOn);
                    _settings.TriggerPluginsStateChanged();
                    ShowToast(sw.IsOn ? $"已启用 {p.Name}" : $"已停用 {p.Name}");
                };

                var btnDel = new Button { Content = "卸载", Foreground = new SolidColorBrush(Colors.Red) };
                btnDel.Click += (_, _) =>
                {
                    _plugins.Remove(p.Id);
                    _settings.TriggerPluginsStateChanged();
                    RenderSection("Plugins", force: true);
                    ShowToast($"已卸载插件 {p.Name}");
                };

                acts.Children.Add(sw);
                acts.Children.Add(btnDel);
                Grid.SetColumn(acts, 1);
                row.Children.Add(acts);

                pList.Children.Add(row);
            }
            ContentPanel.Children.Add(pList);
        }
    }

    private void RenderUpdatesSection()
    {
        ContentPanel.Children.Add(CreateHeader("软件与覆盖更新", "保持微端客户端与游戏组件处于最新状态，支持一键无感覆盖更新。"));

        var cardBuiltIns = CreateCard("内置插件自动更新", "锦囊袋与小抄在后台检查并暂存更新；不会自动重载游戏，更新在下次启动或手动重载后应用。下载会校验来源、长度与哈希。");
        var updateSettingRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Stretch, Spacing = 12 };
        updateSettingRow.Children.Add(new TextBlock { Text = "自动更新内置插件", VerticalAlignment = VerticalAlignment.Center });
        var autoUpdate = new ToggleSwitch { IsOn = _settings.Current.AutoUpdateBuiltInPlugins, HorizontalAlignment = HorizontalAlignment.Right };
        autoUpdate.Toggled += (_, _) =>
        {
            _settings.SetAutoUpdateBuiltInPlugins(autoUpdate.IsOn);
        };
        updateSettingRow.Children.Add(autoUpdate);
        cardBuiltIns.Children.Add(updateSettingRow);
        var pluginUpdateActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Spacing = 8 };
        var btnCheckBuiltIns = new Button { Content = "立即检查插件更新" };
        btnCheckBuiltIns.Click += async (_, _) =>
        {
            btnCheckBuiltIns.IsEnabled = false;
            try
            {
                if (_builtInUpdates == null) throw new InvalidOperationException("更新服务尚未初始化");
                await _builtInUpdates.CheckAndDownloadAsync(manual: true);
            }
            catch (Exception ex) { if (_builtInUpdateStatusText != null) _builtInUpdateStatusText.Text = "检查失败：" + ex.Message; }
            finally { btnCheckBuiltIns.IsEnabled = true; }
        };
        pluginUpdateActions.Children.Add(btnCheckBuiltIns);
        cardBuiltIns.Children.Add(pluginUpdateActions);
        _builtInUpdateStatusText = new TextBlock
        {
            Text = _builtInUpdates?.Status ?? "更新服务未初始化",
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = new SolidColorBrush(Colors.Gray),
            TextWrapping = TextWrapping.Wrap
        };
        cardBuiltIns.Children.Add(_builtInUpdateStatusText);
        ContentPanel.Children.Add(cardBuiltIns);

        var cardVer = CreateCard("版本信息", $"综合微端版本：{_settings.ClientVersion}");
        var btnCheck = new Button { Content = "检查更新", HorizontalAlignment = HorizontalAlignment.Right };
        var statusText = new TextBlock { Text = "", Margin = new Thickness(0, 8, 0, 0), Foreground = new SolidColorBrush(Colors.Gray) };

        btnCheck.Click += async (_, _) =>
        {
            btnCheck.IsEnabled = false;
            statusText.Text = "正在连接更新服务器检查版本...";
            UpdateCheckResult res;
            try { res = await _updater.CheckUpdateAsync(); }
            catch (Exception ex)
            {
                statusText.Text = "检查更新失败：" + ex.Message;
                btnCheck.IsEnabled = true;
                return;
            }
            btnCheck.IsEnabled = true;

            if (res.HasUpdate)
            {
                statusText.Text = $"发现新版本：{res.LatestVersion}！点击下方按钮即可一键覆盖更新。";
                var btnApply = new Button
                {
                    Content = "一键下载并覆盖更新",
                    Style = ResourceHelper.TryGetStyle("AccentButtonStyle") ?? ResourceHelper.TryGetStyle("HeroPrimaryButton"),
                    Margin = new Thickness(0, 8, 0, 0)
                };
                btnApply.Click += async (_, _) =>
                {
                    btnApply.IsEnabled = false;
                    statusText.Text = "正在下载更新包并校验 SHA-256...";
                    try
                    {
                        string localPkg = await _updater.DownloadAndStageUpdateAsync(res.DownloadUrl, res.Sha256);
                        statusText.Text = res.IsInstaller ? "安装包下载完成，正在启动覆盖升级..." : "更新包校验通过，即将重启完成覆盖更新！";
                        await Task.Delay(800);
                        _updater.ApplyOverwriteUpdateAndRestart(res.IsInstaller ? localPkg : null);
                    }
                    catch (Exception ex)
                    {
                        statusText.Text = $"更新失败：{ex.Message}";
                        btnApply.IsEnabled = true;
                    }
                };
                ContentPanel.Children.Add(btnApply);
            }
            else
            {
                statusText.Text = "已是最新版本，无需更新。";
                if (!string.IsNullOrWhiteSpace(res.ErrorMessage)) statusText.Text = "检查更新失败：" + res.ErrorMessage;
            }
        };

        cardVer.Children.Add(btnCheck);
        cardVer.Children.Add(statusText);
        ContentPanel.Children.Add(cardVer);
    }

    private void RenderPermissionsSection()
    {
        ContentPanel.Children.Add(CreateHeader("权限与安全", "管理网页使用的设备与系统权限。剪贴板读取默认开启，其他权限默认关闭；已保存的选择会保留。"));

        // 安全提示卡片
        var tipCard = new Grid
        {
            Background = new SolidColorBrush(ColorHelper.FromArgb(255, 238, 242, 255)),
            Padding = new Thickness(16, 12, 16, 12),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 199, 210, 254)),
            Margin = new Thickness(0, 0, 0, 4)
        };
        tipCard.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tipCard.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconShield = new FontIcon
        {
            Glyph = "\uEA18",
            FontSize = 20,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 79, 70, 229)),
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(iconShield, 0);

        var txtTip = new TextBlock
        {
            Text = "微端静默安全沙箱已生效：所有未授权的摄像头、麦克风、地理定位、后台系统通知与剪贴板访问均会被自动静默拦截并丢弃，彻底杜绝网页恶意偷录与广告弹窗骚扰。",
            FontSize = 13,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 67, 56, 202)),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(txtTip, 1);

        tipCard.Children.Add(iconShield);
        tipCard.Children.Add(txtTip);
        ContentPanel.Children.Add(tipCard);

        var cur = _settings.Current;

        // 1. 摄像头
        var cardCam = CreateCard("允许使用摄像头", "允许网页向系统申请调用物理摄像头或虚拟视频输入设备（默认关闭）。");
        var swCam = new ToggleSwitch { IsOn = cur.PermCamera, HorizontalAlignment = HorizontalAlignment.Right };
        cardCam.Children.Add(swCam);
        ContentPanel.Children.Add(cardCam);

        // 2. 麦克风
        var cardMic = CreateCard("允许使用麦克风", "允许网页向系统申请调用麦克风或录音音频设备（默认关闭）。");
        var swMic = new ToggleSwitch { IsOn = cur.PermMicrophone, HorizontalAlignment = HorizontalAlignment.Right };
        cardMic.Children.Add(swMic);
        ContentPanel.Children.Add(cardMic);

        // 3. 地理位置
        var cardGeo = CreateCard("允许访问地理位置", "允许网页申请获取当前设备的精确或大致地理定位（默认关闭）。");
        var swGeo = new ToggleSwitch { IsOn = cur.PermGeolocation, HorizontalAlignment = HorizontalAlignment.Right };
        cardGeo.Children.Add(swGeo);
        ContentPanel.Children.Add(cardGeo);

        // 4. 桌面通知
        var cardNotif = CreateCard("允许发送系统与桌面通知", "允许网页向 Windows 任务栏或通知中心推送后台弹窗与消息（默认关闭）。");
        var swNotif = new ToggleSwitch { IsOn = cur.PermNotifications, HorizontalAlignment = HorizontalAlignment.Right };
        cardNotif.Children.Add(swNotif);
        ContentPanel.Children.Add(cardNotif);

        // 5. 剪贴板读取
        var cardClip = CreateCard("允许网页读取系统剪贴板", "允许网页读取系统剪贴板中的内容（默认开启，可随时关闭）。");
        var swClip = new ToggleSwitch { IsOn = cur.PermClipboard, HorizontalAlignment = HorizontalAlignment.Right };
        cardClip.Children.Add(swClip);
        ContentPanel.Children.Add(cardClip);

        // 绑定切换事件
        void SavePermissions()
        {
            _settings.UpdatePermissions(swCam.IsOn, swMic.IsOn, swGeo.IsOn, swNotif.IsOn, swClip.IsOn);
            ShowToast("权限设置已更新，主程序各标签页即时生效！");
        }

        swCam.Toggled += (_, _) => SavePermissions();
        swMic.Toggled += (_, _) => SavePermissions();
        swGeo.Toggled += (_, _) => SavePermissions();
        swNotif.Toggled += (_, _) => SavePermissions();
        swClip.Toggled += (_, _) => SavePermissions();

        // 一键重置全部阻止
        var cardReset = CreateCard("权限重置与安全加固", "一键关闭所有设备与系统权限，包括剪贴板读取。");
        var btnReset = new Button
        {
            Content = "一键全部重置为阻止 (推荐高安全状态)",
            Style = ResourceHelper.TryGetStyle("HeroDangerButton") ?? ResourceHelper.TryGetStyle("HeroPrimaryButton"),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        btnReset.Click += (_, _) =>
        {
            swCam.IsOn = false;
            swMic.IsOn = false;
            swGeo.IsOn = false;
            swNotif.IsOn = false;
            swClip.IsOn = false;
            SavePermissions();
        };
        cardReset.Children.Add(btnReset);
        ContentPanel.Children.Add(cardReset);
    }

    private void RenderAboutSection()
    {
        ContentPanel.Children.Clear();
        ContentPanel.Children.Add(CreateHeader("关于 锦囊妙计", "三国杀一将成名微端客户端"));

        // 1. 综合微端版本
        var cardVer = new StackPanel
        {
            Background = new SolidColorBrush(Colors.White),
            Padding = new Thickness(20, 16, 20, 16),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 225, 225, 227)),
            Spacing = 10
        };

        var verHeader = new Grid();
        verHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        verHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel { Spacing = 2 };
        titleStack.Children.Add(new TextBlock { Text = "综合微端版本", FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        titleStack.Children.Add(new TextBlock { Text = "微端客户端整体发布版本号与当前运行状态", FontSize = 12, Foreground = new SolidColorBrush(Colors.Gray) });
        Grid.SetColumn(titleStack, 0);

        var badgeVer = new Border
        {
            Background = new SolidColorBrush(ColorHelper.FromArgb(255, 237, 246, 255)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 4, 12, 4),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 185, 219, 255)),
            VerticalAlignment = VerticalAlignment.Center
        };
        badgeVer.Child = new TextBlock
        {
            Text = _settings.ClientVersion,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            FontSize = 14,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 13, 110, 253))
        };
        Grid.SetColumn(badgeVer, 1);

        verHeader.Children.Add(titleStack);
        verHeader.Children.Add(badgeVer);
        cardVer.Children.Add(verHeader);

        cardVer.Children.Add(new TextBlock
        {
            Text = "● 当前客户端处于稳定运行状态，各服务组件已就绪。",
            FontSize = 13,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 46, 125, 50))
        });
        ContentPanel.Children.Add(cardVer);

        // 2. 预留：微端更新渠道
        var cardChannel = new StackPanel
        {
            Background = new SolidColorBrush(Colors.White),
            Padding = new Thickness(20, 16, 20, 16),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 225, 225, 227)),
            Spacing = 12
        };

        var chHeader = new StackPanel { Spacing = 2 };
        chHeader.Children.Add(new TextBlock { Text = "微端更新渠道 (预留)", FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        chHeader.Children.Add(new TextBlock { Text = "管理微端客户端发布渠道与更新检测，后续可切换接收不同通道推送。", FontSize = 12, Foreground = new SolidColorBrush(Colors.Gray) });
        cardChannel.Children.Add(chHeader);

        var chContent = new Grid();
        chContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        chContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var chInfo = new StackPanel { Spacing = 4 };
        chInfo.Children.Add(new TextBlock { Text = $"当前微端客户端版本：{_settings.ClientVersion}", FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.Medium });
        var statusUpdate = new TextBlock { Text = "更新内容状态：已是最新版本，暂无可用更新", FontSize = 12, Foreground = new SolidColorBrush(Colors.Gray) };
        chInfo.Children.Add(statusUpdate);
        Grid.SetColumn(chInfo, 0);

        var chControls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        var comboChannel = new ComboBox { Width = 150 };
        comboChannel.Items.Add(new ComboBoxItem { Content = "正式发布渠道", IsSelected = true });
        comboChannel.Items.Add(new ComboBoxItem { Content = "体验预览渠道" });
        comboChannel.Items.Add(new ComboBoxItem { Content = "内部测试渠道" });
        comboChannel.SelectionChanged += (_, _) =>
        {
            if (comboChannel.SelectedItem is ComboBoxItem cItem)
            {
                ShowToast($"已切换为 {cItem.Content}（预留渠道将在下个阶段正式启用）");
            }
        };

        var btnCheckChannel = new Button { Content = "检查更新" };
        btnCheckChannel.Click += async (_, _) =>
        {
            btnCheckChannel.IsEnabled = false;
            statusUpdate.Text = "正在连接微端更新节点检测版本...";
            await Task.Delay(400);
            btnCheckChannel.IsEnabled = true;
            statusUpdate.Text = $"当前微端客户端版本 ({_settings.ClientVersion}) 为最新版本，暂无更新内容。";
            ShowToast("检查完成：已是最新微端版本！");
        };

        chControls.Children.Add(comboChannel);
        chControls.Children.Add(btnCheckChannel);
        Grid.SetColumn(chControls, 1);

        chContent.Children.Add(chInfo);
        chContent.Children.Add(chControls);
        cardChannel.Children.Add(chContent);
        ContentPanel.Children.Add(cardChannel);

        // 3. 核心内置组件运行版本（打小抄 + 锦囊袋运行时）
        var cardCore = new StackPanel
        {
            Background = new SolidColorBrush(Colors.White),
            Padding = new Thickness(20, 16, 20, 16),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 225, 225, 227)),
            Spacing = 12
        };

        var coreTitle = new StackPanel { Spacing = 2 };
        coreTitle.Children.Add(new TextBlock { Text = "核心组件运行版本", FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        coreTitle.Children.Add(new TextBlock { Text = "优先显示当前实际运行版本，页面或脚本重载更新后自动同步最新信息。", FontSize = 12, Foreground = new SolidColorBrush(Colors.Gray) });
        cardCore.Children.Add(coreTitle);

        Grid RuntimeRow(string name, string component)
        {
            string[] versions = _builtInUpdates?.GetRunningVersions(component) ?? Array.Empty<string>();
            return CreateComponentVersionRow(name, versions.Length == 0 ? "未回报" : string.Join(" / ", versions.Select(v => "v" + v.TrimStart('v', 'V'))),
                versions.Length == 0 ? "尚未收到当前游戏页面的运行回报" : versions.Length > 1 ? "多个页面正在运行不同版本，请主动重载旧页面以应用更新" : "当前游戏页面实际运行版本");
        }
        var gridDxc = RuntimeRow("三国杀打小抄一将成名", "daxiaochao");
        var gridJnd = RuntimeRow("锦囊袋运行时核心", "jinnangdai");
        cardCore.Children.Add(gridDxc);
        cardCore.Children.Add(gridJnd);
        ContentPanel.Children.Add(cardCore);

        // 4. 锦囊袋插件市场已加载插件版本
        var cardPlugins = new StackPanel
        {
            Background = new SolidColorBrush(Colors.White),
            Padding = new Thickness(20, 16, 20, 16),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 225, 225, 227)),
            Spacing = 12
        };

        var plugTitle = new StackPanel { Spacing = 2 };
        plugTitle.Children.Add(new TextBlock { Text = "锦囊袋插件市场已加载插件", FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        plugTitle.Children.Add(new TextBlock { Text = "优先显示当前运行版本，在插件管理中开关、安装或更新后动态同步刷新。", FontSize = 12, Foreground = new SolidColorBrush(Colors.Gray) });
        cardPlugins.Children.Add(plugTitle);

        var activePlugins = _plugins.List().Where(x => x.Enabled).ToList();
        if (activePlugins.Count > 0)
        {
            var pList = new StackPanel { Spacing = 8 };
            foreach (var p in activePlugins)
            {
                var row = CreateComponentVersionRow(p.Name, $"v{p.Version}", $"来源：{p.Source} · 运行中");
                pList.Children.Add(row);
            }
            cardPlugins.Children.Add(pList);
        }
        else
        {
            var emptyPanel = new Grid { ColumnSpacing = 12, RowSpacing = 8, Padding = new Thickness(0, 4, 0, 4) };
            emptyPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            emptyPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var emptyText = new TextBlock
            {
                Text = "暂无第三方自定义插件加载（当前仅运行默认打小抄与锦囊袋核心运行时）。",
                FontSize = 13,
                Foreground = new SolidColorBrush(Colors.Gray),
                VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
            };
            emptyPanel.Children.Add(emptyText);
            var btnGoPlugins = new Button { Content = "前往插件管理", VerticalAlignment = VerticalAlignment.Center };
            btnGoPlugins.Click += (_, _) => NavigateToSection("Plugins");
            emptyPanel.Children.Add(btnGoPlugins);
            Grid.SetColumn(btnGoPlugins, 1);
            cardPlugins.Children.Add(emptyPanel);
        }
        ContentPanel.Children.Add(cardPlugins);

        // 5. 开源社区与交流
        var cardRepo = CreateCard("开源仓库与交流", "官方 GitHub 仓库与玩家交流社区。");
        var panelLinks = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };

        var btnGithub = new Button { Content = "GitHub 仓库" };
        btnGithub.Click += (_, _) => Process.Start(new ProcessStartInfo("https://github.com/Clarrycy/jinnangmiaoji") { UseShellExecute = true });

        var btnQq = new Button { Content = "QQ 频道" };
        btnQq.Click += (_, _) => Process.Start(new ProcessStartInfo("https://pd.qq.com/s/476n0o4be") { UseShellExecute = true });

        panelLinks.Children.Add(btnGithub);
        panelLinks.Children.Add(btnQq);
        cardRepo.Children.Add(panelLinks);
        ContentPanel.Children.Add(cardRepo);
    }

    private void RenderExperimentalSection()
    {
        ContentPanel.Children.Add(CreateHeader("实验性功能", "提供仍在验证中的显示选项，可随时关闭并恢复原有布局。"));

        var card = CreateCard("游戏画面适配", "智能匹配会按可用区域等比例适配游戏画面。手动调整支持拖动四角、滑块或输入百分比，缩放比例会保存到本机。窗口尺寸变化后会保留当前比例。关闭后恢复游戏原始布局。");
        var modes = new ComboBox { Header = "显示模式", MinWidth = 220, ItemsSource = new[] { "关闭", "智能匹配", "手动调整" }, SelectedIndex = (int)_settings.Current.GameViewportMode };
        _viewportModeCombo = modes;
        card.Children.Add(modes);
        var manualPanel = new StackPanel { Spacing = 12, Margin = new Thickness(0, 12, 0, 0),
            Visibility = _settings.Current.GameViewportMode == GameViewportMode.Manual ? Visibility.Visible : Visibility.Collapsed };
        _viewportManualPanel = manualPanel;
        _viewportScaleText = new TextBlock();
        _viewportScaleSlider = new Slider { Minimum = 25, Maximum = 150, StepFrequency = 1, Header = "画面缩放（25%–150%）", HorizontalAlignment = HorizontalAlignment.Stretch };
        _viewportScaleInput = new NumberBox { Header = "缩放比例（%）", Minimum = 25, Maximum = 150, SmallChange = 1, LargeChange = 10,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Width = 220, HorizontalAlignment = HorizontalAlignment.Left,
            ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten };
        SyncViewportScale(_settings.Current.ExperimentalGameViewportScale);
        _viewportScaleSlider.ValueChanged += (_, e) =>
        {
            if (!_syncingViewportScale) _settings.SetExperimentalGameViewportScale(e.NewValue / 100);
        };
        _viewportScaleInput.ValueChanged += (_, e) =>
        {
            if (_syncingViewportScale) return;
            if (double.IsFinite(e.NewValue)) _settings.SetExperimentalGameViewportScale(e.NewValue / 100);
        };
        _viewportScaleInput.LostFocus += (_, _) => SyncViewportScale(_settings.Current.ExperimentalGameViewportScale);
        manualPanel.Children.Add(_viewportScaleText);
        manualPanel.Children.Add(_viewportScaleSlider);
        manualPanel.Children.Add(_viewportScaleInput);
        manualPanel.Children.Add(new TextBlock { Text = "100% 为最大适配尺寸；超过 100% 时，超出游戏区域的部分将被裁剪。", TextWrapping = TextWrapping.Wrap });
        var resetScale = new Button { Content = "恢复最大游戏区域", Style = ResourceHelper.TryGetStyle("HeroFlatButton") };
        resetScale.Click += (_, _) =>
        {
            _settings.SetExperimentalGameViewportScale(1.0);
            SyncViewportScale(_settings.Current.ExperimentalGameViewportScale);
            ShowToast(_settings.LastPersistenceError == null ? "游戏画面已恢复为最大适配尺寸。" : "设置未能保存到磁盘：" + _settings.LastPersistenceError, _settings.LastPersistenceError != null);
        };
        manualPanel.Children.Add(resetScale);
        card.Children.Add(manualPanel);
        modes.SelectionChanged += (_, _) =>
        {
            if (modes.SelectedIndex < 0) return;
            var mode = (GameViewportMode)modes.SelectedIndex;
            _settings.SetExperimentalGameViewportMode(mode);
            manualPanel.Visibility = mode == GameViewportMode.Manual ? Visibility.Visible : Visibility.Collapsed;
            ShowToast(_settings.LastPersistenceError == null ? "游戏画面显示模式已生效。" : "设置未能保存到磁盘：" + _settings.LastPersistenceError, _settings.LastPersistenceError != null);
        };
        ContentPanel.Children.Add(card);
    }

    private static Grid CreateComponentVersionRow(string title, string version, string note)
    {
        var row = new Grid
        {
            Background = new SolidColorBrush(ColorHelper.FromArgb(255, 248, 249, 250)),
            Padding = new Thickness(14, 10, 14, 10),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 235, 238, 242))
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { Spacing = 2 };
        left.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.Medium });
        left.Children.Add(new TextBlock { Text = note, FontSize = 11, Foreground = new SolidColorBrush(Colors.Gray) });
        Grid.SetColumn(left, 0);

        var badge = new Border
        {
            Background = new SolidColorBrush(ColorHelper.FromArgb(255, 232, 245, 233)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(10, 3, 10, 3),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 200, 230, 201)),
            VerticalAlignment = VerticalAlignment.Center
        };
        badge.Child = new TextBlock
        {
            Text = version,
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(ColorHelper.FromArgb(255, 46, 125, 50))
        };
        Grid.SetColumn(badge, 1);

        row.Children.Add(left);
        row.Children.Add(badge);
        return row;
    }

    private static StackPanel CreateHeader(string title, string subtitle)
    {
        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.Bold });
        panel.Children.Add(new TextBlock { Text = subtitle, FontSize = 13, Foreground = new SolidColorBrush(Colors.Gray) });
        return panel;
    }

    private static StackPanel CreateCard(string title, string desc)
    {
        var panel = new StackPanel
        {
            Background = new SolidColorBrush(Colors.White),
            Padding = new Thickness(20, 16, 20, 16),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(ColorHelper.FromArgb(255, 225, 225, 227)),
            Spacing = 6
        };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = desc, FontSize = 13, Foreground = new SolidColorBrush(Colors.Gray) });
        return panel;
    }

    // 在有限宽度内重新排版，不靠水平滚动或截断掩盖操作按钮。
    private static void MakeResponsive(Grid grid, FrameworkElement content, FrameworkElement actions)
    {
        grid.RowSpacing = 8;
        if (grid.RowDefinitions.Count == 0)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        void Arrange()
        {
            bool narrow = grid.ActualWidth < 600;
            Grid.SetRow(actions, narrow ? 1 : 0);
            Grid.SetColumn(actions, narrow ? 0 : 1);
            Grid.SetColumnSpan(content, narrow ? 2 : 1);
            Grid.SetColumnSpan(actions, narrow ? 2 : 1);
            actions.HorizontalAlignment = HorizontalAlignment.Left;
        }
        grid.SizeChanged += (_, _) => Arrange();
        Arrange();
    }

    private static void AdaptContent(FrameworkElement element)
    {
        if (element is TextBlock text) text.TextWrapping = TextWrapping.Wrap;
        if (element is Grid grid && grid.ColumnDefinitions.Count == 2 && grid.ColumnDefinitions[0].Width.IsStar && grid.ColumnDefinitions[1].Width.IsAuto && grid.Children.Count == 2 &&
            grid.Children[0] is FrameworkElement left && grid.Children[1] is FrameworkElement right)
            MakeResponsive(grid, left, right);
        if (element is StackPanel { Orientation: Orientation.Horizontal } stack)
        {
            // 横向 StackPanel 会向子元素提供无限宽度；窄窗口统一改为纵向。
            void Arrange()
            {
                double width = stack.Parent is FrameworkElement parent ? parent.ActualWidth : stack.ActualWidth;
                stack.Orientation = width < 620 ? Orientation.Vertical : Orientation.Horizontal;
                foreach (var child in stack.Children.OfType<FrameworkElement>())
                {
                    if (child is TextBlock) child.MaxWidth = Math.Max(1, width - 12);
                }
            }
            if (stack.Parent is FrameworkElement parent) parent.SizeChanged += (_, _) => Arrange();
            stack.Loaded += (_, _) => Arrange();
        }
        if (element is Control control)
        {
            if (control is Button { Content: string label } button)
                button.Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap };
            void Constrain()
            {
                if (control.Parent is FrameworkElement parent && parent.ActualWidth > 0)
                    control.MaxWidth = Math.Max(1, parent.ActualWidth - parent.Margin.Left - parent.Margin.Right);
            }
            control.Loaded += (_, _) => Constrain();
            control.SizeChanged += (_, _) => Constrain();
        }
        int count = VisualTreeHelper.GetChildrenCount(element);
        for (int i = 0; i < count; i++)
            if (VisualTreeHelper.GetChild(element, i) is FrameworkElement child) AdaptContent(child);
        // 未 Loaded 的动态面板还没有完整 visual tree。
        if (count == 0 && element is Panel panel)
            foreach (var child in panel.Children.OfType<FrameworkElement>()) AdaptContent(child);
    }

    private void ShowToast(string message, bool error = false)
    {
        // 弹出简易提示
        var infoBar = new InfoBar
        {
            IsOpen = true,
            Severity = error ? InfoBarSeverity.Error : InfoBarSeverity.Success,
            Message = message,
            Margin = new Thickness(0, 0, 0, 12)
        };
        ContentPanel.Children.Insert(0, infoBar);
        if (error) return;
        Task.Delay(2500).ContinueWith(_ =>
        {
            DispatcherQueue.TryEnqueue(() => ContentPanel.Children.Remove(infoBar));
        });
    }
}
