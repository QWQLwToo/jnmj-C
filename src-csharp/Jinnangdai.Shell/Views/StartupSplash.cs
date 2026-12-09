using System.Runtime.InteropServices;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Helpers;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Jinnangdai.Shell.Views;

internal sealed class StartupSplash : Window
{
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    private readonly Grid _root = new();
    private readonly HeroWebSurface _surface = new("splash");
    private string _stage = "正在连接本地启动服务", _phase = "loading", _error = "";
    private IReadOnlyList<string> _modules = ["客户端", "主窗口", "菜单与登录", "设置", "运行终端", "更新窗口"];
    private int _completed, _total = 6;
    private bool _ready, _closed, _retrying;
    private TextBlock? _fallback;
    internal Task FirstPaint => _surface.FirstPaint;
#if DEBUG
    internal HeroWebSurface SmokeSurface => _surface;
#endif
    internal StartupSplash()
    {
        Title = "锦囊妙计 · 启动";
        Content = _root; _root.Children.Add(_surface);
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.SetBorderAndTitleBar(true, false);
        presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = Math.Max(1, GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0);
        int width = Math.Min(area.Width, (int)(560 * scale)), height = Math.Min(area.Height, (int)(440 * scale));
        AppWindow.MoveAndResize(new(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        AppThemeService.Register(this);
        _surface.Message += OnMessage;
        _surface.Failed += ShowFallback;
        Closed += (_, _) => { _closed = true; _surface.Message -= OnMessage; _surface.Failed -= ShowFallback; _surface.Dispose(); };
    }
    private void OnMessage(JsonElement message)
    {
        if (_closed || !message.TryGetProperty("action", out var action)) return;
        switch (action.GetString())
        {
            case "ready": _ready = true; Publish(); break;
            case "startup.cancel": Close(); break;
            case "startup.retry" when _phase is "failed" or "timeout": _ = RetryAsync(); break;
        }
    }
    internal void ShowStage(string label, int completed, int total)
    {
        _stage = label; _completed = completed; _total = total;
        _phase = completed == total ? "ready" : "loading"; _error = "";
        Publish();
    }
    internal void SetModules(IReadOnlyList<string> modules)
    {
        if (modules.Count == 0) return;
        _modules = modules.ToArray();
        _total = modules.Count;
        Publish();
    }
    internal void ShowFailure(bool timedOut)
    {
        _phase = timedOut ? "timeout" : "failed";
        _error = "可以用兼容模式重新启动；现有账号与设置不会被删除。";
        Publish();
    }
    private void Publish()
    {
        if (_closed) return;
        if (_fallback != null) { _fallback.Text = _stage + "\n" + _error; return; }
        if (!_ready) return;
        var settings = SettingsService.Instance.Current;
        _surface.Post(new { type = "state", theme = settings.UiThemeMode, animations = settings.UiAnimationsEnabled,
            splash = new { stage = _stage, completed = _completed, total = _total, phase = _phase, error = _error, retrying = _retrying, modules = _modules } });
    }
    private async Task RetryAsync()
    {
        if (_closed || _retrying) return;
        _retrying = true; Publish();
        try { await ClientRestart.RestartAsync(false); }
        catch (Exception error)
        {
            DiagnosticLog.Write("startup-retry", error.GetType().Name);
            _error = "无法重新启动，请退出后再打开客户端。";
            _retrying = false; Publish();
        }
    }
    private void ShowFallback(string error)
    {
        if (_closed || _fallback != null) return;
        DiagnosticLog.Write("startup-view", error);
        _surface.Visibility = Visibility.Collapsed;
        var panel = new StackPanel { Margin = new(28), Spacing = 18, VerticalAlignment = VerticalAlignment.Center };
        _fallback = new TextBlock { Text = "启动界面加载失败。可用兼容模式重试或退出。", TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(_fallback);
        var retry = new Button { Content = "以兼容模式重试" };
        retry.Click += async (_, _) => { retry.IsEnabled = false; await RetryAsync(); if (!_closed) retry.IsEnabled = true; };
        panel.Children.Add(retry);
        var exit = new Button { Content = "退出" }; exit.Click += (_, _) => Close(); panel.Children.Add(exit);
        _root.Children.Add(panel);
    }
}
