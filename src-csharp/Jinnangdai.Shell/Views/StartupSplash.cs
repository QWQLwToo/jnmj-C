using System.Runtime.InteropServices;
using System.Text.Json;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Runtime;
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
    // Keep first-frame splash construction independent of SettingsService/Core.
    private readonly HeroWebSurface _surface = new("splash", "System");
    private IReadOnlyList<StartupModuleSnapshot> _modules = [];
    private BuiltInPluginUpdateService.ComponentUpdateSnapshot[] _componentUpdates = [];
    private int _generation;
    private string? _errorCode;
    private bool _ready, _closed, _retrying;
    private bool _themeInitialized;
    private string _theme = "System";
    private bool _animations = true;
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
            case "startup.diagnostics":
                try
                {
                    string path = Jinnangdai.Common.Diagnostics.DiagnosticLog.Export();
                    _ = Windows.System.Launcher.LaunchFolderPathAsync(Path.GetDirectoryName(path)!);
                }
                catch (Exception error) { Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("startup-export", error.GetType().Name); }
                break;
            case "startup.retry" when _errorCode != null &&
                (!message.TryGetProperty("generation", out var generation) || generation.TryGetInt32(out int value) && value == _generation):
                _ = RetryAsync(_generation); break;
        }
    }

    internal void SetStartupSnapshots(int generation, IReadOnlyList<StartupModuleSnapshot> modules)
    {
        if (generation < _generation || _closed) return;
        _generation = generation;
        _modules = modules.ToArray();
        Publish();
    }

    internal void SetComponentUpdates(BuiltInPluginUpdateService.ComponentUpdateSnapshot[] updates)
    {
        if (_closed) return;
        _componentUpdates = updates.ToArray();
        Publish();
    }

    internal void ApplyInitializedTheme()
    {
        if (_closed || _themeInitialized) return;
        _themeInitialized = true;
        AppThemeService.Register(this);
        var settings = Jinnangdai.Core.Services.SettingsService.Instance.Current;
        _theme = settings.UiThemeMode;
        _animations = settings.UiAnimationsEnabled;
        Publish();
    }

    internal void ShowFailure(string errorCode)
    {
        _errorCode = IsSafeErrorCode(errorCode) ? errorCode : "startup.module.failed";
        Publish();
    }

    private static bool IsSafeErrorCode(string value) => value.Length is > 0 and <= 64 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');

    private void Publish()
    {
        if (_closed) return;
        if (_fallback != null) { _fallback.Text = "启动界面加载失败。可以用兼容模式重试或退出。"; return; }
        if (!_ready) return;
        string? errorCode = _errorCode ?? _modules.FirstOrDefault(module => module.Phase == StartupReadiness.Failed)?.ErrorCode;
        int completed = _modules.Count(module => module.Progress >= 1 && Rank(module.Phase) >= Rank(module.ReadyWhen));
        bool hasFailure = errorCode != null;
        bool timedOut = errorCode?.Contains("timeout", StringComparison.OrdinalIgnoreCase) == true;
        string stage = hasFailure ? "启动遇到问题" : completed == _modules.Count && _modules.Count > 0 ? "本地界面准备完成" :
            _modules.FirstOrDefault(module => module.Progress < 1 || Rank(module.Phase) < Rank(module.ReadyWhen))?.Label ?? "正在连接本地启动服务";
        var modules = _modules.Select(module => new
        {
            moduleId = module.ModuleId,
            label = module.Label,
            generation = module.Generation,
            readyWhen = PhaseName(module.ReadyWhen),
            phase = PhaseName(module.Phase),
            progress = module.Progress,
            errorCode = module.ErrorCode
        }).ToArray();
        _surface.Post(new
        {
            // Keep the state envelope understood by the current UI bridge,
            // and publish the newer registry contract alongside its legacy view.
            type = "state",
            generation = _generation,
            retrying = _retrying,
            errorCode,
            theme = _theme,
            animations = _animations,
            warning = Program.SessionCache?.UsingFallback == true ? "安装目录不可写，临时数据已降级到当前用户的本地数据目录。" : null,
            startup = new { generation = _generation, retrying = _retrying, errorCode, modules },
            componentUpdates = _componentUpdates.Select(component => new
            {
                component = component.Component,
                bundledVersion = component.BundledVersion,
                availableVersion = component.AvailableVersion,
                latestVersion = component.LatestVersion,
                phase = component.Phase,
                error = component.Error
            }).ToArray(),
            splash = new
            {
                stage,
                completed,
                total = _modules.Count,
                phase = hasFailure ? timedOut ? "timeout" : "failed" : completed == _modules.Count && _modules.Count > 0 ? "ready" : "loading",
                modules = _modules.Select(module => module.Label).ToArray(),
                error = errorCode,
                retrying = _retrying
            }
        });
    }

    private static int Rank(StartupReadiness phase) => phase switch
    {
        StartupReadiness.ResourcesWarm => 1,
        StartupReadiness.SurfaceReady => 2,
        StartupReadiness.Interactive => 3,
        _ => 0
    };

    private static string PhaseName(StartupReadiness phase) => phase switch
    {
        StartupReadiness.ResourcesWarm => "resourcesWarm",
        StartupReadiness.SurfaceReady => "surfaceReady",
        StartupReadiness.Interactive => "interactive",
        _ => char.ToLowerInvariant(phase.ToString()[0]) + phase.ToString()[1..]
    };

    private async Task RetryAsync(int generation)
    {
        if (_closed || _retrying || generation != _generation) return;
        _retrying = true; Publish();
        try { await ClientRestart.RestartAsync(false); }
        catch (Exception error)
        {
            DiagnosticLog.Write("startup-retry", error.GetType().Name);
            _errorCode = "startup.retry.failed";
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
        retry.Click += async (_, _) => { retry.IsEnabled = false; await RetryAsync(_generation); if (!_closed) retry.IsEnabled = true; };
        panel.Children.Add(retry);
        var exit = new Button { Content = "退出" }; exit.Click += (_, _) => Close(); panel.Children.Add(exit);
        _root.Children.Add(panel);
    }
}
