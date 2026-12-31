using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Jinnangdai.Core;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Views;

public sealed partial class SettingsWindow
{
    private sealed record PluginUpload(string Id, string Path, int Length, int Offset);
    private const int PluginUploadChunkSize = 16 * 1024;
    private PluginUpload? _pluginUpload;

    private void ReplyPluginInstall(string operationId, string? error) =>
        _heroSettings?.Post(new { type = "plugin-install-result", operationId, error });

    private void ReleasePluginUpload()
    {
        if (_pluginUpload is not { } upload) return;
        _pluginUpload = null;
        Jinnangdai.Common.Runtime.TemporaryWorkspace.Release(upload.Path);
    }

    private void HandlePluginUpload(string action, System.Text.Json.JsonElement message)
    {
        string Text(string key) => message.TryGetProperty(key, out var value) && value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() ?? "" : "";
        string id = Text("uploadId");
        string operationId = Text("operationId");
        try
        {
            if (!Guid.TryParse(id, out _)) throw new InvalidDataException("无效的脚本上传请求。");
            if (action == "plugin.upload.cancel")
            {
                if (_pluginUpload?.Id == id) ReleasePluginUpload();
                return;
            }
            if (action == "plugin.upload.begin")
            {
                string filename = Text("filename");
                if (filename.Length is 0 or > 200 || Path.GetFileName(filename) != filename || filename.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !Path.GetExtension(filename).Equals(".js", StringComparison.OrdinalIgnoreCase) ||
                    !message.TryGetProperty("length", out var size) || !size.TryGetInt32(out int length) || length is <= 0 or > 16 * 1024 * 1024)
                    throw new InvalidDataException("请选择不超过 16 MB 的非空 .js 文件。");
                ReleasePluginUpload();
                string directory = Jinnangdai.Common.Runtime.TemporaryWorkspace.Create("plugin-import");
                _pluginUpload = new(id, Path.Combine(directory, filename), length, 0);
            }
            else if (action == "plugin.upload.append" && _pluginUpload is { } upload && upload.Id == id)
            {
                string content = Text("content");
                if (content.Length is 0 or > (PluginUploadChunkSize + 2) / 3 * 4 || !message.TryGetProperty("offset", out var offset) || !offset.TryGetInt32(out int position) || position != upload.Offset)
                    throw new InvalidDataException("脚本上传顺序无效。");
                byte[] bytes = Convert.FromBase64String(content);
                if (bytes.Length is 0 or > PluginUploadChunkSize || upload.Offset + bytes.Length > upload.Length) throw new InvalidDataException("脚本上传大小超出限制。");
                using var stream = new FileStream(upload.Path, upload.Offset == 0 ? FileMode.CreateNew : FileMode.Append, FileAccess.Write, FileShare.None);
                stream.Write(bytes);
                _pluginUpload = upload with { Offset = upload.Offset + bytes.Length };
            }
            else throw new InvalidDataException("脚本上传已失效，请重试。");
            ReplyPluginInstall(operationId, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            if (_pluginUpload?.Id == id) ReleasePluginUpload();
            ReplyPluginInstall(operationId, ex.Message);
        }
    }
    private VirtualSettingsList? _customCards;
    private TextBlock? _customEmpty;
    private Expander? _nativePluginInstall;
    private ComboBox? _pluginPageSelector;
    private bool _refreshingPluginCards, _workspaceQueued;
    private string? SelectedPluginPage => (_pluginPageSelector?.SelectedItem as ComboBoxItem)?.Tag as string;
    private object ReadMarketplaceProjection()
    {
        try
        {
            var catalog = _marketplace.Read();
            var pages = PluginWorkspace.Current.Pages;
            bool online = pages.Any(page => page.Plugins.Keys.Any(id => id.StartsWith("market:", StringComparison.Ordinal)));
            return new
            {
                revision = catalog.Revision, version = catalog.CatalogVersion, syncedAt = catalog.SyncedAt?.ToString("O"),
                online, error = _marketplace.LastError,
                plugins = catalog.Plugins.Values.OrderBy(plugin => plugin.Name).Select(plugin => new
                {
                    id = plugin.Id, name = plugin.Name.Length > 0 ? plugin.Name : plugin.Id, version = plugin.Version,
                    description = plugin.Description, installed = plugin.Installed, enabled = plugin.Enabled, available = plugin.Available,
                    status = string.Join(" · ", pages.Select(page => page.Plugins.GetValueOrDefault("market:" + plugin.Id)?.State)
                        .OfType<string>().Distinct())
                }).ToArray()
            };
        }
        catch (Exception ex)
        {
            return new { revision = 0L, version = "", syncedAt = (string?)null, online = false,
                error = "无法读取市场记录，请保留原文件并重试：" + ex.Message, plugins = Array.Empty<object>() };
        }
    }
    private PluginPage? SelectedPage => PluginWorkspace.Current.Pages.FirstOrDefault(p => p.Id == SelectedPluginPage);

    private void OnWorkspaceChanged()
    {
        QueueHeroRefresh();
        if (_closed || _workspaceQueued) return;
        _workspaceQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _workspaceQueued = false;
            if (_closed) return;
            if (_currentSection == "Plugins") RefreshPluginCards();
            if (_currentSection == "Updates") RefreshRunningVersions();
            if (_currentSection == "Experiments") RefreshBattleBackground();
        });
    }

    private void RenderPluginsSection()
    {
        ContentPanel.Children.Add(CreateHeader("脚本与插件", "安装清单共享，账号设置独立。更改先保存，当前牌局继续运行。"));
        var pages = CreateCard("查看运行状态与应用更改", "选择游戏标签查看状态；只有“应用并重载”会中断所选页面，请先结束牌局。");
        _pluginPageSelector = new ComboBox { PlaceholderText = "暂无游戏标签", HorizontalAlignment = HorizontalAlignment.Stretch };
        _pluginPageSelector.SelectionChanged += (_, _) => RefreshPluginStatuses();
        pages.Children.Add(_pluginPageSelector);
        var apply = new Button { Content = "应用并重载…" };
        apply.Click += async (_, _) => await ApplyPluginsAsync();
        pages.Children.Add(apply); ContentPanel.Children.Add(pages);

        ContentPanel.Children.Add(CreateHeader("自定义插件", "支持普通 JS 和常见 user.js，按页面匹配与声明时机运行。"));
        _customCards = new VirtualSettingsList("自定义插件"); ContentPanel.Children.Add(_customCards);
        _customEmpty = new TextBlock { Text = "尚未安装自定义插件，可使用下方安装入口。", TextWrapping = TextWrapping.Wrap, Foreground = HeroTheme.Brush("HeroTextSecondary"), Visibility = Visibility.Collapsed };
        ContentPanel.Children.Add(_customEmpty);
        if (_plugins.LastReadError is { } readError) ContentPanel.Children.Add(new InfoBar { IsOpen = true, Severity = InfoBarSeverity.Warning, Message = readError });

        var installPanel = new StackPanel { Spacing = 10 };
        var url = new TextBox { PlaceholderText = "HTTPS 脚本链接", HorizontalAlignment = HorizontalAlignment.Stretch };
        installPanel.Children.Add(url);
        var actions = new SettingsActionPanel();
        var local = new Button { Content = "选择本地 .js 文件" };
        var remote = new Button { Content = "从链接安装" };
        local.Click += async (_, _) =>
        {
            string? file = ScriptFilePicker.Pick(WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (file != null) await InstallCustomAsync(file);
            else UiOperationRecord.Current?.Cancel();
        };
        remote.Click += async (_, _) => await InstallCustomAsync(url.Text.Trim());
        actions.Children.Add(local); actions.Children.Add(remote); installPanel.Children.Add(actions);
        _nativePluginInstall = new Expander { Header = "安装入口", IsExpanded = true, Content = installPanel, HorizontalContentAlignment = HorizontalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch };
        ContentPanel.Children.Add(_nativePluginInstall);
        RefreshPluginCards();
    }

    private void RefreshPluginCards()
    {
        if (_closed || _currentSection != "Plugins" || _refreshingPluginCards || _customCards == null) return;
        _refreshingPluginCards = true;
        try
        {
            string? selected = SelectedPluginPage;
            var pages = PluginWorkspace.Current.Pages;
            var oldPages = _pluginPageSelector!.Items.Cast<ComboBoxItem>().Select(i => ((string)i.Tag, i.Content?.ToString())).ToArray();
            if (!oldPages.SequenceEqual(pages.Select(p => (p.Id, (string?)p.Title))))
            {
                _pluginPageSelector.Items.Clear();
                foreach (var page in pages) _pluginPageSelector.Items.Add(new ComboBoxItem { Content = page.Title, Tag = page.Id });
                _pluginPageSelector.SelectedItem = _pluginPageSelector.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == selected)
                    ?? _pluginPageSelector.Items.Cast<ComboBoxItem>().FirstOrDefault(i => pages.Any(p => p.Id == (string)i.Tag && p.Active))
                    ?? _pluginPageSelector.Items.Cast<ComboBoxItem>().FirstOrDefault();
            }
            var custom = _plugins.ListSummaries().OrderBy(p => p.Name).ToArray();
            _customCards.Reconcile(custom.Select(p => new SettingsListItem(p.Id, $"{p.Id}:{p.UpdatedAt}:{p.Enabled}:{p.Version}", () =>
            {
                var row = CreateCard(p.Name + " · " + p.Version, "来源：" + p.Source);
                row.Children.Add(new TextBlock { Text = RuntimeState(p.Id, p.Enabled, p.Version), FontSize = 13, TextWrapping = TextWrapping.Wrap });
                var actions = new SettingsActionPanel();
                var toggle = new ToggleSwitch { IsOn = p.Enabled, OnContent = "启用", OffContent = "停用" };
                toggle.Toggled += (_, _) => MutatePlugin(() => _plugins.SetEnabled(p.Id, toggle.IsOn));
                var manage = new Button { Content = "管理" };
                manage.Click += async (_, _) => await ManageCustomAsync(p.Id);
                actions.Children.Add(toggle); actions.Children.Add(manage); row.Children.Add(actions); PrepareContent(row); return row;
            }, view => RefreshCardStatus(view, RuntimeState(p.Id, p.Enabled, p.Version)))));
            if (_customEmpty != null) _customEmpty.Visibility = custom.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshPluginStatuses(); AppThemeService.Refresh(this);
        }
        catch (Exception ex) { ShowToast("插件列表读取失败：" + ex.Message, true); }
        finally { _refreshingPluginCards = false; }
    }

    private static void RefreshCardStatus(FrameworkElement view, string text)
    {
        if (view is StackPanel panel && panel.Children.OfType<TextBlock>().Skip(2).FirstOrDefault() is { } status) status.Text = text;
    }
    private void RefreshPluginStatuses()
    {
        _customCards?.RefreshVisible();
    }
    private string RuntimeState(string id, bool enabled, string? version = null)
    {
        var page = SelectedPage;
        if (page == null) return enabled ? "已安装 · 等待打开游戏" : "已停用";
        if (_builtInUpdates != null && id is "jinnangdai" or "daxiaochao")
        {
            var actual = _builtInUpdates.GetRunningSnapshots().Where(document => document.PageId == page.Id && document.Versions.ContainsKey(id))
                .Select(document => document.Versions[id]).Distinct().ToArray();
            if (actual.Length == 0) return enabled ? "已安装 · 等待当前游戏页面回报" : "已停用";
            return (enabled ? "正在运行 · " : "待应用 · 当前页面仍在运行 · ") + string.Join(" / ", actual);
        }
        if (page.Plugins.TryGetValue(id, out var running))
        {
            if (!enabled && running.State == "正在运行" || version != null && version != running.Version) return "待应用 · 当前页面仍使用原版本或状态";
            if (enabled && running.State == "未安装") return "待应用 · 下次重载生效";
            return running.State + (running.Version.Length > 0 ? " · " + running.Version : "") + (running.Error.Length > 0 ? " · " + running.Error : "");
        }
        return enabled ? "已安装 · 等待运行时机或下次重载" : "已停用";
    }

    private void MutatePlugin(Action action)
    {
        try { action(); _settings.TriggerPluginsStateChanged(); RefreshPluginCards(); ShowToast("已保存，当前牌局继续运行；可选择应用并重载。"); }
        catch (Exception ex) { ShowToast("操作失败，原数据已保留：" + ex.Message, true); }
    }

    private ContentDialog Details(string title, string description) => new()
    {
        XamlRoot = Content.XamlRoot, RequestedTheme = ((FrameworkElement)Content).ActualTheme, Title = title,
        Content = new ScrollViewer { MaxHeight = 430, Content = new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true } },
        CloseButtonText = "关闭", DefaultButton = ContentDialogButton.Close
    };
    private async Task ManageCustomAsync(string id)
    {
        using var pendingOperation = UiOperationRecord.Current?.Hold();
        if (_closed) { UiOperationRecord.Current?.Cancel(); return; }
        var p = _plugins.ListSummaries().FirstOrDefault(p => p.Id == id); if (p == null) { UiOperationRecord.Current?.Cancel(); return; }
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = $"版本：{p.Version}\n来源：{p.Source}\n{p.Note}\n运行时机：{p.RunAt}\n{RuntimeState(id, p.Enabled, p.Version)}", TextWrapping = TextWrapping.Wrap });
        if (SelectedPage?.Plugins.GetValueOrDefault(id)?.Commands is { Length: > 0 } commands)
            foreach (string command in commands)
            {
                var button = new Button { Content = command };
                button.Click += (_, _) => { if (!_closed && SelectedPluginPage is { } pageId) PluginWorkspace.Current.Request(new(pageId, "menu", id, command)); };
                panel.Children.Add(button);
            }
        var dialog = Details(p.Name + " · 管理", "");
        dialog.Content = new ScrollViewer { MaxHeight = 430, Content = panel };
        dialog.PrimaryButtonText = string.IsNullOrEmpty(p.UpdateUrl) ? "重新导入替换" : "检查并下载更新";
        dialog.SecondaryButtonText = "卸载";
        var result = await ShowSettingsDialogAsync(dialog);
        if (_closed) { UiOperationRecord.Current?.Cancel(); return; }
        if (result == ContentDialogResult.Secondary) { MutatePlugin(() => _plugins.Remove(id)); return; }
        if (result != ContentDialogResult.Primary) { UiOperationRecord.Current?.Cancel(); return; }
        if (string.IsNullOrEmpty(p.UpdateUrl))
        {
            string? file = ScriptFilePicker.Pick(WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (file != null) await InstallCustomAsync(file, id);
            else UiOperationRecord.Current?.Cancel();
            return;
        }
        try
        {
            var token = _lifetime.Token;
            var update = await Task.Run(() => _plugins.UpdateAsync(id, token), token);
            if (_closed) { UiOperationRecord.Current?.Cancel(); return; }
            _settings.TriggerPluginsStateChanged(); RefreshPluginCards();
            ShowToast(update.updated ? "新版已保存，选择应用并重载后生效。" : "当前插件已是最新版本。");
        }
        catch (OperationCanceledException) when (_closed) { UiOperationRecord.Current?.Cancel(); }
        catch (Exception ex) { ShowToast("更新失败，保留原版本：" + ex.Message, true); }
    }
    private async Task<string?> InstallCustomAsync(string source, string? id = null)
    {
        using var pendingOperation = UiOperationRecord.Current?.Hold();
        if (_closed || _installInProgress) { UiOperationRecord.Current?.Cancel(); return "已有安装操作正在处理。"; } _installInProgress = true;
        try
        {
            var old = _plugins.ListSummaries().FirstOrDefault(p => p.Id == (id ?? PluginStore.SlugOf(source)));
            if (old != null)
            {
                var confirm = Details("替换插件", $"替换「{old.Name}」并保留其启用状态及账号内设置；失败时保留旧版本。");
                confirm.PrimaryButtonText = "替换";
                if (await ShowSettingsDialogAsync(confirm) != ContentDialogResult.Primary || _closed) { UiOperationRecord.Current?.Cancel(); return "已取消替换。"; }
            }
            var token = _lifetime.Token;
            var result = await Task.Run(() => _plugins.InstallAsync(source, id, token), token);
            if (_closed) { UiOperationRecord.Current?.Cancel(); return "已取消安装。"; }
            _settings.TriggerPluginsStateChanged(); RefreshPluginCards();
            ShowToast("已安装 " + result.meta.Name + "，下次重载时应用。");
            return null;
        }
        catch (OperationCanceledException) when (_closed) { UiOperationRecord.Current?.Cancel(); return "已取消安装。"; }
        catch (Exception ex) { ShowToast("安装失败：" + ex.Message, true); return ex.Message; }
        finally { _installInProgress = false; }
    }
    private async Task ApplyPluginsAsync()
    {
        using var pendingOperation = UiOperationRecord.Current?.Hold();
        if (_closed) { UiOperationRecord.Current?.Cancel(); return; }
        var pages = PluginWorkspace.Current.Pages;
        if (pages.Length == 0) { ShowToast("暂无可应用的游戏标签。", true); return; }
        var list = new StackPanel { Spacing = 10 };
        list.Children.Add(new TextBlock { Text = "所选标签将立即重载，请先结束牌局。未选择的标签继续运行。", TextWrapping = TextWrapping.Wrap });
        string? selected = SelectedPluginPage ?? pages.FirstOrDefault(p => p.Active)?.Id;
        foreach (var page in pages) list.Children.Add(new CheckBox { Content = page.Title, Tag = page.Id, IsChecked = page.Id == selected });
        var dialog = Details("应用并重载", ""); dialog.Content = new ScrollViewer { MaxHeight = 430, Content = list }; dialog.PrimaryButtonText = "应用并重载";
        if (await ShowSettingsDialogAsync(dialog) != ContentDialogResult.Primary || _closed) { UiOperationRecord.Current?.Cancel(); return; }
        foreach (var item in list.Children.OfType<CheckBox>().Where(c => c.IsChecked == true)) PluginWorkspace.Current.Request(new((string)item.Tag, "reload"));
    }

    private async Task<ContentDialogResult> ShowSettingsDialogAsync(ContentDialog dialog)
    {
        if (_closed || _activeDialog != null) return ContentDialogResult.None;
        _activeDialog = dialog;
        try { return _heroReady ? await ShowHeroDialogAsync(dialog) : await dialog.ShowAsync(); }
        catch (Exception ex) { if (!_closed) ShowToast("无法打开管理面板：" + ex.Message, true); return ContentDialogResult.None; }
        finally { if (ReferenceEquals(_activeDialog, dialog)) _activeDialog = null; }
    }
}

