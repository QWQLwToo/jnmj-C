using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core;
using Jinnangdai.Core.Caching;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Jinnangdai.Shell.Views;

public sealed partial class SettingsWindow
{
    private readonly BackgroundMediaStore _backgrounds = CoreApp.Current?.BackgroundMedia ?? new();
    private BackgroundMediaAsset? _backgroundDraft;
    private IDisposable? _backgroundDraftPin;
    private CancellationTokenSource? _backgroundImport;
    private Image? _backgroundPreview;
    private TextBlock? _backgroundFile, _backgroundState, _backgroundEmpty, _backgroundBadge, _backgroundDetails;
    private InfoBar? _backgroundWarning;
    private ProgressBar? _backgroundProgress;
    private ToggleSwitch? _backgroundEnabled;
    private Button? _backgroundApply, _backgroundChoose, _backgroundCancel, _backgroundInstall;
    private bool _backgroundSync, _backgroundRefreshQueued;
    private string? _backgroundPreviewFailed;

    private void RenderExperimentsSection()
    {
        ContentPanel.Children.Add(CreateHeader("实验性功能", "牌局与大厅背景独立设置，图片和视频仅保存在本机。"));
        var card = CreateCard("自定义牌局背景", "图片与静音循环视频，在背景列表中固定显示为第二项。所有账号共享素材与选择。");
        card.Spacing = 16;
        var labels = new StackPanel { Spacing = 4 };
        labels.Children.Add(new TextBlock { Text = "在游戏中提供自定义背景", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        labels.Children.Add(new TextBlock { Text = "点击“应用背景”后自动选用；进入牌局时生效，也可在游戏中切换其他背景。", TextWrapping = TextWrapping.Wrap,
            Foreground = HeroTheme.Brush("HeroTextSecondary"), FontSize = 13 });
        _backgroundEnabled = new ToggleSwitch { OnContent = "已启用", OffContent = "已关闭" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_backgroundEnabled, "在游戏中提供自定义背景");
        _backgroundEnabled.Toggled += (_, _) =>
        {
            if (_backgroundSync || _closed) return;
            try
            {
                var saved = _settings.Current.BattleBackground;
                if (_backgroundEnabled.IsOn && saved.AssetId == null) ShowToast("请先选择素材并点击“应用背景”。", true);
                else if (!_settings.SetBattleBackground(_backgroundEnabled.IsOn, saved.AssetId)) ShowToast("设置未能保存：" + _settings.LastPersistenceError, true);
                else ShowToast(_backgroundEnabled.IsOn ? "已在背景列表第二项提供自定义背景。" : "自定义背景入口已关闭，素材仍保留。");
            }
            catch (Exception ex) { ShowToast("设置未能更改：" + ex.Message, true); }
            RefreshBattleBackground();
        };
        card.Children.Add(new SettingsRow(labels, _backgroundEnabled));
        _backgroundWarning = new InfoBar { IsOpen = false, IsClosable = false, Severity = InfoBarSeverity.Warning };
        _backgroundInstall = new Button { Content = "安装依赖插件", Style = ResourceHelper.TryGetStyle("HeroFlatButton") };
        _backgroundInstall.Click += (_, _) =>
        {
            try { _marketplace.SetInstalled("background", true); _settings.TriggerPluginsStateChanged(); RefreshBattleBackground(); ShowToast("依赖状态已保存，等待游戏页面初始化。"); }
            catch (Exception ex) { ShowToast("插件安装失败：" + ex.Message, true); }
        };
        _backgroundWarning.ActionButton = _backgroundInstall;
        card.Children.Add(_backgroundWarning);
        var preview = new Grid { Background = HeroTheme.Brush("HeroElevated"), CornerRadius = new CornerRadius(12) };
        _backgroundPreview = new Image { Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
        _backgroundEmpty = new TextBlock { Text = "尚未选择背景\n选择图片或视频后在这里预览", TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = HeroTheme.Brush("HeroTextSecondary"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) };
        _backgroundPreview.ImageFailed += (_, _) =>
        {
            if (_closed) return;
            _backgroundPreviewFailed = _backgroundPreview.Tag as string;
            _backgroundPreview.Visibility = Visibility.Collapsed;
            _backgroundEmpty.Text = "预览暂不可用，已保存的素材不会被删除";
            _backgroundEmpty.Visibility = Visibility.Visible;
        };
        _backgroundBadge = new TextBlock { FontSize = 12, Margin = new Thickness(8), Padding = new Thickness(8, 4, 8, 4),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Foreground = HeroTheme.Brush("HeroTextPrimary") };
        preview.Children.Add(_backgroundPreview); preview.Children.Add(_backgroundEmpty);
        var badge = new Border { Child = _backgroundBadge, Background = HeroTheme.Brush("HeroSurface"), CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8) };
        preview.Children.Add(badge);
        var details = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        _backgroundFile = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14 };
        _backgroundState = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = HeroTheme.Brush("HeroTextSecondary") };
        _backgroundProgress = new ProgressBar { IsIndeterminate = true, Visibility = Visibility.Collapsed };
        details.Children.Add(_backgroundFile); details.Children.Add(_backgroundState); details.Children.Add(_backgroundProgress);
        var actions = new SettingsActionPanel();
        _backgroundChoose = new Button { Content = "选择图片或视频", Style = ResourceHelper.TryGetStyle("HeroFlatButton") };
        _backgroundChoose.Click += async (_, _) => await ChooseBattleBackgroundAsync();
        _backgroundCancel = new Button { Content = "取消导入", Visibility = Visibility.Collapsed, Style = ResourceHelper.TryGetStyle("HeroGhostButton") };
        _backgroundCancel.Click += (_, _) => _backgroundImport?.Cancel();
        _backgroundApply = new Button { Content = "应用背景", Style = ResourceHelper.TryGetStyle("HeroPrimaryButton") };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_backgroundApply, "应用牌局背景");
        _backgroundApply.Click += (_, _) => ApplyBattleBackground();
        foreach (var button in new[] { _backgroundApply, _backgroundChoose, _backgroundCancel }) actions.Children.Add(button);
        details.Children.Add(actions);
        card.Children.Add(new BackgroundMediaLayout(preview, details));
        var help = new Expander { Header = "格式与运行说明", HorizontalAlignment = HorizontalAlignment.Stretch };
        help.Content = new TextBlock { Text = "图片：JPG / PNG / WebP / BMP / GIF（首帧），最大 50 MB。\n视频：MP4 / WebM，最大 300 MB（300,000,000 字节）。建议 1080p、30 帧。\n文件仅保存在本机。画面居中铺满，视频静音循环；后台暂停并按需释放解码器，游戏保持在线。\n关闭入口会恢复可用的原背景，不自动重载游戏。", TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        card.Children.Add(help);
        var runtime = new Expander { Header = "游戏应用状态与故障详情", HorizontalAlignment = HorizontalAlignment.Stretch };
        var diagnostic = new StackPanel { Spacing = 12 };
        _backgroundDetails = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        diagnostic.Children.Add(_backgroundDetails);
        var reload = new Button { Content = "选择标签并手动重载…", Style = ResourceHelper.TryGetStyle("HeroFlatButton") };
        reload.Click += async (_, _) => await ApplyPluginsAsync();
        diagnostic.Children.Add(reload); runtime.Content = diagnostic; card.Children.Add(runtime);
        var retryPreview = new Button { Content = "重试预览同步", Style = ResourceHelper.TryGetStyle("HeroFlatButton") };
        retryPreview.Click += (_, _) =>
        {
            _backgroundPreviewFailed = null; _backgroundPreview!.Tag = null;
            _settings.RefreshBattleBackgroundPreview(); RefreshBattleBackground();
            ShowToast("已重新读取本地封面，并通知游戏同步预览。");
        };
        diagnostic.Children.Add(retryPreview);
        ContentPanel.Children.Add(card);
        RenderLobbyBackgroundSection();
        RefreshBattleBackground();
    }

    private void OnBackgroundStateChanged()
    {
        if (_closed || _backgroundRefreshQueued) return;
        _backgroundRefreshQueued = true;
        if (!DispatcherQueue.TryEnqueue(() => { _backgroundRefreshQueued = false; if (!_closed) { if (_currentSection == "Experiments") RefreshBattleBackground(); RefreshStatusTerminal(); } })) _backgroundRefreshQueued = false;
    }
    private void RefreshBattleBackground()
    {
        if (_closed || _backgroundState == null || _backgroundEnabled == null) return;
        RefreshLobbyBackground();
        _backgroundSync = true;
        try
        {
            var configuration = _settings.Current.BattleBackground;
            var asset = _backgroundDraft ?? _backgrounds.Read(configuration.AssetId);
            bool installed = _marketplace.Read().Plugins.GetValueOrDefault("background")?.Installed == true;
            _backgroundInstall!.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
            _backgroundEnabled.IsOn = configuration.Enabled;
            _backgroundApply!.IsEnabled = asset != null && installed && _backgroundImport == null;
            _backgroundEnabled.IsEnabled = installed && configuration.AssetId != null && _backgroundImport == null;
            _backgroundChoose!.Content = asset == null ? "选择图片或视频" : "替换文件";
            _backgroundWarning!.IsOpen = !installed;
            _backgroundWarning.Message = "需要安装「牌局背景更换」插件，才能在游戏背景列表中提供自定义素材。";
            _backgroundProgress!.Visibility = _backgroundImport != null ? Visibility.Visible : Visibility.Collapsed;
            _backgroundChoose!.IsEnabled = _backgroundImport == null;
            _backgroundCancel!.Visibility = _backgroundImport != null ? Visibility.Visible : Visibility.Collapsed;
            var reports = _backgrounds.Reports.Where(r => r.Purpose == "battle").Select(r => r.State + (r.Detail.Length > 0 ? " · " + r.Detail : "")).Distinct().ToArray();
            _backgroundDetails!.Text = reports.Length > 0 ? string.Join("\n", reports) : "等待游戏页面报告实际状态。点击“应用背景”后自动选用，牌局就绪时显示。";
            _backgroundState.Text = _backgroundImport != null ? "正在复制与验证媒体，可随时取消…" : _backgroundDraft != null ? "预览已准备 · 点击“应用背景”后自动选用" :
                configuration.AssetId == null ? "本地导入，不上传文件" : !configuration.Enabled ? "素材已保存 · 入口已关闭" :
                configuration.Choice?.Kind == "custom" ? "已选用自定义背景 · 牌局就绪时自动应用，实际状态见下方" : "素材已保存 · 点击“应用背景”可选用自定义背景";
            _backgroundFile!.Text = asset == null ? "支持图片与视频" :
                $"{asset.Name}\n{asset.Media.Width} × {asset.Media.Height} · {asset.Bytes / 1_000_000.0:0.##} MB" +
                (asset.Media.Kind == "video" ? $" · {asset.Media.Duration:0.#} 秒" : "");
            _backgroundBadge!.Text = asset?.Media.Kind == "video" ? "视频 · 静态封面预览" : asset == null ? "预览" : "图片";
            _backgroundEmpty!.Visibility = asset == null || _backgroundPreviewFailed == asset.Id ? Visibility.Visible : Visibility.Collapsed;
            if (asset == null)
            {
                _backgroundPreview!.Source = null; _backgroundPreview.Tag = null; _backgroundPreview.Visibility = Visibility.Collapsed;
                _backgroundPreviewFailed = null; _backgroundEmpty.Text = "尚未选择背景\n选择图片或视频后在这里预览";
            }
            else if ((_backgroundPreview!.Tag as string) != asset.Id)
            {
                _backgroundPreviewFailed = null; _backgroundPreview.Tag = asset.Id;
                _backgroundPreview.Visibility = Visibility.Visible;
                _ = LoadBackgroundPreviewAsync(_backgroundPreview, _backgroundEmpty, asset.Id);
            }
        }
        catch (Exception ex) { _backgroundState.Text = "背景记录暂不可用：" + ex.Message; if (_backgroundApply != null) _backgroundApply.IsEnabled = false; }
        finally { _backgroundSync = false; }
    }

    private async Task ChooseBattleBackgroundAsync()
    {
        using var pendingOperation = UiOperationRecord.Current?.Hold();
        if (_closed || _backgroundImport != null) { UiOperationRecord.Current?.Cancel(); return; }
        try
        {
            string? path = ScriptFilePicker.PickBackground(WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (path == null || _closed) { UiOperationRecord.Current?.Cancel(); return; }
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _backgroundImport = cancellation; RefreshBattleBackground(); RecordStatus("牌局背景", "开始复制、验证媒体并生成封面");
            try
            {
                var imported = await Task.Run(() => _backgrounds.ImportAsync(path, BackgroundMediaProbe.ProbeAsync, cancellation.Token), cancellation.Token);
                if (_closed || cancellation.IsCancellationRequested) { UiOperationRecord.Current?.Cancel(); imported.Dispose(); QueueBackgroundCleanup(); return; }
                _backgroundDraftPin?.Dispose(); _backgroundDraftPin = imported; _backgroundDraft = imported.Asset;
                QueueBackgroundCleanup();
                ShowToast("媒体已验证，点击“应用背景”后将在牌局内自动使用。");
            }
            finally { _backgroundImport = null; cancellation.Dispose(); if (!_closed) RefreshBattleBackground(); }
        }
        catch (OperationCanceledException) { UiOperationRecord.Current?.Cancel(); if (!_closed) ShowToast("导入已取消或验证超时，原背景已保留。"); }
        catch (Exception ex) { if (!_closed) ShowToast("媒体导入失败，原背景已保留：" + ex.Message, true); }
    }
    private void ApplyBattleBackground()
    {
        if (_closed || _backgroundImport != null) { UiOperationRecord.Current?.Cancel(); return; }
        try
        {
            if (_marketplace.Read().Plugins.GetValueOrDefault("background")?.Installed != true) { ShowToast("请先安装牌局背景更换插件。", true); return; }
            var asset = _backgroundDraft ?? _backgrounds.Read(_settings.Current.BattleBackground.AssetId);
            if (asset == null) { UiOperationRecord.Current?.Cancel(); return; }
            string? previous = _settings.Current.BattleBackground.AssetId;
            if (!_settings.ApplyBattleBackground(asset.Id)) { ShowToast("背景设置保存失败，原背景已保留：" + _settings.LastPersistenceError, true); return; }
            _backgrounds.Retain(asset.Id, previous);
            _backgroundDraftPin?.Dispose(); _backgroundDraftPin = null; _backgroundDraft = null;
            RefreshBattleBackground(); ShowToast("已选用自定义牌局背景，当前及后续牌局就绪时将自动应用。");
            QueueBackgroundCleanup();
        }
        catch (Exception ex) { ShowToast("背景未能应用：" + ex.Message, true); }
    }
    private void CloseBackgroundSettings()
    {
        _backgroundImport?.Cancel(); _backgroundDraftPin?.Dispose(); _backgroundDraftPin = null;
        CloseLobbyBackgroundSettings();
        if (_backgroundPreview != null) _backgroundPreview.Source = null;
        _backgrounds.StateChanged -= OnBackgroundStateChanged;
        QueueBackgroundCleanup();
    }
    private void QueueBackgroundCleanup()
    {
        var store = _backgrounds;
        _ = Task.Run(() => { try { store.Cleanup(_settings.BackgroundAssetsToRetain); } catch (Exception ex) { DiagnosticLog.Write("background-cleanup", ex.GetType().Name); } });
    }
}
