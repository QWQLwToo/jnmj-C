using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core.Caching;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;

namespace Jinnangdai.Shell.Views;

public sealed partial class SettingsWindow
{
    private BackgroundMediaAsset? _lobbyDraft;
    private IDisposable? _lobbyDraftPin;
    private CancellationTokenSource? _lobbyImport;
    private ToggleSwitch? _lobbyEnabled;
    private Image? _lobbyPreview;
    private TextBlock? _lobbyEmpty, _lobbyFile, _lobbyState, _lobbyDetails;
    private Button? _lobbyChoose, _lobbyApply, _lobbyCancel;
    private ProgressBar? _lobbyProgress;
    private bool _lobbySync;

    private void RenderLobbyBackgroundSection()
    {
        var card = CreateCard("自定义大厅背景", "客户端独有功能，无需安装插件。仅更换主大厅的背景层，保留原有按钮与交互；进入牌局后自动恢复原场景。");
        card.Spacing = 16;
        _lobbyEnabled = new ToggleSwitch { OnContent = "已启用", OffContent = "已关闭" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_lobbyEnabled, "启用大厅背景");
        _lobbyEnabled.Toggled += (_, _) =>
        {
            if (_closed || _lobbySync) return;
            var saved = _settings.Current.LobbyBackground;
            if (!_settings.SetLobbyBackground(_lobbyEnabled.IsOn, saved.AssetId)) ShowToast("大厅背景设置未保存：" + _settings.LastPersistenceError, true);
            else ShowToast(_lobbyEnabled.IsOn ? "大厅背景已启用，进入主大厅时应用。" : "大厅背景已关闭，素材仍保留。");
            RefreshLobbyBackground();
        };
        card.Children.Add(new SettingsRow(new TextBlock { Text = "启用大厅背景", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }, _lobbyEnabled));
        var preview = new Grid { Background = HeroTheme.Brush("HeroElevated"), CornerRadius = new CornerRadius(12) };
        _lobbyPreview = new Image { Stretch = Stretch.UniformToFill, Visibility = Visibility.Collapsed };
        _lobbyEmpty = new TextBlock { Text = "尚未选择大厅背景", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16), Foreground = HeroTheme.Brush("HeroTextSecondary") };
        preview.Children.Add(_lobbyPreview); preview.Children.Add(_lobbyEmpty);
        var details = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        _lobbyFile = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 14 };
        _lobbyState = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = HeroTheme.Brush("HeroTextSecondary") };
        _lobbyProgress = new ProgressBar { IsIndeterminate = true, Visibility = Visibility.Collapsed };
        details.Children.Add(_lobbyFile); details.Children.Add(_lobbyState); details.Children.Add(_lobbyProgress);
        var actions = new SettingsActionPanel();
        _lobbyChoose = new Button { Content = "选择图片或视频", Style = ResourceHelper.TryGetStyle("HeroFlatButton") };
        _lobbyChoose.Click += async (_, _) => await ChooseLobbyBackgroundAsync();
        _lobbyApply = new Button { Content = "应用背景", Style = ResourceHelper.TryGetStyle("HeroPrimaryButton") };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_lobbyApply, "应用大厅背景");
        _lobbyApply.Click += (_, _) => ApplyLobbyBackground();
        _lobbyCancel = new Button { Content = "取消导入", Visibility = Visibility.Collapsed };
        _lobbyCancel.Click += (_, _) => _lobbyImport?.Cancel();
        actions.Children.Add(_lobbyApply); actions.Children.Add(_lobbyChoose); actions.Children.Add(_lobbyCancel); details.Children.Add(actions);
        card.Children.Add(new BackgroundMediaLayout(preview, details));
        card.Children.Add(new TextBlock { Text = "支持 JPG / PNG / WebP / BMP / GIF（首帧），最大 50 MB；MP4 / WebM，最大 300 MB。视频静音循环，后台暂停。大厅与牌局使用各自保存的素材，互不覆盖。", FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = HeroTheme.Brush("HeroTextSecondary") });
        var state = new Expander { Header = "大厅实际应用状态", HorizontalAlignment = HorizontalAlignment.Stretch };
        var body = new StackPanel { Spacing = 12 };
        _lobbyDetails = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        body.Children.Add(_lobbyDetails);
        var retry = new Button { Content = "重新读取预览" };
        retry.Click += (_, _) => { _lobbyPreview.Tag = null; RefreshLobbyBackground(); };
        body.Children.Add(retry); state.Content = body; card.Children.Add(state);
        ContentPanel.Children.Add(card); RefreshLobbyBackground();
    }

    private void RefreshLobbyBackground()
    {
        if (_closed || _lobbyState == null || _lobbyEnabled == null) return;
        _lobbySync = true;
        try
        {
            var saved = _settings.Current.LobbyBackground;
            var asset = _lobbyDraft ?? _backgrounds.Read(saved.AssetId);
            bool busy = _lobbyImport != null;
            _lobbyEnabled.IsOn = saved.Enabled; _lobbyEnabled.IsEnabled = saved.AssetId != null && !busy;
            _lobbyApply!.IsEnabled = asset != null && !busy;
            _lobbyChoose!.IsEnabled = !busy; _lobbyChoose.Content = asset == null ? "选择图片或视频" : "替换大厅文件";
            _lobbyCancel!.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _lobbyProgress!.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _lobbyFile!.Text = asset == null ? "支持图片与静音循环视频" : $"{asset.Name}\n{asset.Media.Width} × {asset.Media.Height} · {asset.Bytes / 1_000_000.0:0.##} MB";
            _lobbyState.Text = busy ? "正在复制、验证并生成预览…" : _lobbyDraft != null ? "预览已准备 · 点击“应用背景”后生效" : saved.AssetId == null ? "本机保存，无需插件" : saved.Enabled ? "已启用 · 主大厅就绪时自动应用" : "已保存 · 大厅背景已关闭";
            var reports = _backgrounds.Reports.Where(r => r.Purpose == "lobby").Select(r => r.State + (r.Detail.Length > 0 ? " · " + r.Detail : "")).Distinct().ToArray();
            _lobbyDetails!.Text = reports.Length > 0 ? string.Join("\n", reports) : "等待游戏主大厅就绪。登录页面与牌局中不会应用大厅背景。";
            if (asset == null) { _lobbyPreview!.Source = null; _lobbyPreview.Tag = null; _lobbyPreview.Visibility = Visibility.Collapsed; _lobbyEmpty!.Visibility = Visibility.Visible; }
            else if (_lobbyPreview!.Tag as string != asset.Id)
            {
                _lobbyPreview.Tag = asset.Id;
                _ = LoadBackgroundPreviewAsync(_lobbyPreview, _lobbyEmpty!, asset.Id);
            }
        }
        catch (Exception ex) { _lobbyState.Text = "大厅背景暂不可用：" + ex.Message; _lobbyApply!.IsEnabled = false; }
        finally { _lobbySync = false; }
    }

    private async Task LoadBackgroundPreviewAsync(Image image, TextBlock empty, string id)
    {
        var bitmap = new BitmapImage { DecodePixelWidth = 640 };
        image.Source = bitmap; image.Visibility = Visibility.Collapsed;
        empty.Text = "正在读取已保存的封面…"; empty.Visibility = Visibility.Visible;
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(_backgrounds.PosterPath(id)).AsTask(_lifetime.Token);
            using var stream = await file.OpenReadAsync().AsTask(_lifetime.Token);
            await bitmap.SetSourceAsync(stream).AsTask(_lifetime.Token);
            if (_closed || !ReferenceEquals(image.Source, bitmap)) return;
            var poster = new FileInfo(_backgrounds.PosterPath(id));
            if (poster.Length <= 2_000_000) SettingsWebProjection.SetPreview(image, "data:image/png;base64," + Convert.ToBase64String(await File.ReadAllBytesAsync(poster.FullName, _lifetime.Token)));
            image.Visibility = Visibility.Visible; empty.Visibility = Visibility.Collapsed;
            QueueHeroRefresh();
            RecordStatus("背景预览", image == _lobbyPreview ? "大厅封面已就绪" : "牌局封面已就绪");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (_closed || !ReferenceEquals(image.Source, bitmap)) return;
            empty.Text = "预览暂不可用，素材已保留\n可使用“重新读取预览”或“重试预览同步”重试"; empty.Visibility = Visibility.Visible;
            RecordStatus("背景预览", "封面读取失败，已保留素材", true);
            DiagnosticLog.Write("background-preview", ex.GetType().Name);
        }
    }

    private async Task ChooseLobbyBackgroundAsync()
    {
        using var pendingOperation = UiOperationRecord.Current?.Hold();
        if (_closed || _lobbyImport != null) { UiOperationRecord.Current?.Cancel(); return; }
        try
        {
            string? path = ScriptFilePicker.PickBackground(WinRT.Interop.WindowNative.GetWindowHandle(this));
            if (path == null || _closed) { UiOperationRecord.Current?.Cancel(); return; }
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _lobbyImport = cancellation; RefreshLobbyBackground(); RecordStatus("大厅背景", "正在导入并生成封面");
            try
            {
                var imported = await Task.Run(() => _backgrounds.ImportAsync(path, BackgroundMediaProbe.ProbeAsync, cancellation.Token), cancellation.Token);
                if (_closed || cancellation.IsCancellationRequested) { UiOperationRecord.Current?.Cancel(); imported.Dispose(); QueueBackgroundCleanup(); return; }
                _lobbyDraftPin?.Dispose(); _lobbyDraftPin = imported; _lobbyDraft = imported.Asset;
                QueueBackgroundCleanup(); ShowToast("大厅素材与预览已准备，点击“应用背景”后生效。");
            }
            finally { _lobbyImport = null; if (!_closed) RefreshLobbyBackground(); }
        }
        catch (OperationCanceledException) { UiOperationRecord.Current?.Cancel(); if (!_closed) ShowToast("大厅背景导入已取消，原背景已保留。"); }
        catch (Exception ex) { if (!_closed) ShowToast("大厅背景导入失败：" + ex.Message, true); }
    }

    private void ApplyLobbyBackground()
    {
        if (_closed || _lobbyImport != null) { UiOperationRecord.Current?.Cancel(); return; }
        try
        {
            var asset = _lobbyDraft ?? _backgrounds.Read(_settings.Current.LobbyBackground.AssetId);
            if (asset == null) { UiOperationRecord.Current?.Cancel(); return; }
            string? previous = _settings.Current.LobbyBackground.AssetId;
            if (!_settings.SetLobbyBackground(true, asset.Id)) { ShowToast("大厅背景未保存：" + _settings.LastPersistenceError, true); return; }
            _backgrounds.RetainFor("lobby", asset.Id, previous);
            _lobbyDraftPin?.Dispose(); _lobbyDraftPin = null; _lobbyDraft = null;
            RefreshLobbyBackground(); QueueBackgroundCleanup(); ShowToast("大厅背景已启用，主大厅就绪时将自动应用。");
        }
        catch (Exception ex) { ShowToast("大厅背景未能应用：" + ex.Message, true); }
    }

    private void CloseLobbyBackgroundSettings()
    {
        _lobbyImport?.Cancel(); _lobbyDraftPin?.Dispose(); _lobbyDraftPin = null;
        if (_lobbyPreview != null) _lobbyPreview.Source = null;
    }
}
