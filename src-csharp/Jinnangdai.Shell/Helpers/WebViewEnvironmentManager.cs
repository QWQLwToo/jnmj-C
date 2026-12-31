using Jinnangdai.Core;
using Jinnangdai.Core.Services;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Common.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Shell.Helpers;

internal interface IWebViewEnvironmentManager
{
    Task<CoreWebView2Environment> GetEnvironmentAsync();
    Task InitializeAsync(WebView2 view, int slot);
    Task InitializeLoginAsync(WebView2 view, AuthorizationAttempt attempt);
}

// Called on the WinUI dispatcher: cache the creation task as well as its result.
internal sealed class WebViewEnvironmentManager : IWebViewEnvironmentManager
{
    internal static WebViewEnvironmentManager Shared { get; } = new();
    private Task<CoreWebView2Environment>? _environment;
    private CoreWebView2Environment? _current;
    private readonly RecoverableEnvironment<CoreWebView2Environment> _steamAuthentication;
    private SteamWebViewConnectProxy? _steamConnectProxy;
    private CoreWebView2Environment? _retired, _recoverySource;
    private Task<CoreWebView2Environment>? _recovery;
    internal event Func<CoreWebView2Environment, Task>? PreparingRecovery;
    private readonly string? _runtimeFolder;
    private readonly bool? _gpuEnabled;
    private bool _gpuFailureFallback;
    private CoreWebView2Environment? _gpuFailureSource;
    internal bool HardwareAccelerationEnabled => BrowserProfilePolicy.UseHardwareAcceleration(ClientLaunchContext.Current.Compatibility,
        !_gpuFailureFallback && !ClientLaunchContext.Current.GpuFallback &&
        (_gpuEnabled ?? ClientLaunchContext.Current.DiagnosticGpu ??
        (CoreApp.Current?.HardwareAccelerationEnabled ?? SettingsService.Instance.Current.HardwareAccelerationEnabled)),
        ClientLaunchContext.Current.LowResourceDevice);
    private int _generation;
    internal int Generation => _generation;
    internal WebViewEnvironmentManager(string? dataRoot = null, string? runtimeFolder = null, bool? gpuEnabled = null)
    {
        Profiles = new(dataRoot);
        _runtimeFolder = runtimeFolder ?? Jinnangdai.Common.Runtime.ClientLaunchContext.Current.RuntimeFolder;
        _gpuEnabled = gpuEnabled;
        _steamAuthentication = new(CreateSteamAuthenticationEnvironmentAsync, PrepareSteamAuthenticationRecoveryAsync);
    }
    internal BrowserProfilePolicy Profiles { get; }
    public async Task<CoreWebView2Environment> GetEnvironmentAsync()
        => await (_recovery is { IsCompleted: false } ? _recovery : GetOrCreateAsync());
    private async Task<CoreWebView2Environment> GetOrCreateAsync()
    {
        var task = _environment ??= CreateAsync();
        try { return await task; }
        catch { if (ReferenceEquals(_environment, task)) _environment = null; throw; }
    }
    private async Task<CoreWebView2Environment> CreateAsync()
    {
        Directory.CreateDirectory(Profiles.UserDataFolder);
        var options = new CoreWebView2EnvironmentOptions
        {
            AdditionalBrowserArguments = BrowserProfilePolicy.GetBrowserArguments(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Compatibility,
                HardwareAccelerationEnabled, ClientLaunchContext.Current.LowResourceDevice) +
                " --disable-component-update --disable-features=Translate,OptimizationHints" +
                (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic ? " --disable-background-networking --proxy-server=127.0.0.1:9 --proxy-bypass-list=<-loopback>" : "")
        };
        var environment = await CoreWebView2Environment.CreateWithOptionsAsync(_runtimeFolder, Profiles.UserDataFolder, options);
        _current = environment;
        _generation++;
        DiagnosticLog.Write("webview-rendering", $"scope=main; generation={_generation}; compatibility={ClientLaunchContext.Current.Compatibility}; gpu={HardwareAccelerationEnabled}");
        environment.BrowserProcessExited += (_, _) => Invalidate(environment);
        return environment;
    }
    internal void Invalidate(CoreWebView2Environment failed)
    {
        // A late event from the previous process must never evict its replacement.
        if (!ReferenceEquals(_current, failed)) return;
        _current = null;
        _environment = null;
        _retired = failed;
    }
    internal Task<CoreWebView2Environment> RecoverAsync(CoreWebView2Environment failed)
    {
        if (_steamAuthentication.Owns(failed))
            return RecoverSteamAuthenticationAsync(failed);
        // Share an in-flight/successful recovery, but let an explicit retry
        // recover from a transient failure in controller cleanup or creation.
        if (ReferenceEquals(_recoverySource, failed) && _recovery != null && !_recovery.IsFaulted && !_recovery.IsCanceled) return _recovery;
        if (!ReferenceEquals(_current, failed) && !ReferenceEquals(_retired, failed)) return GetEnvironmentAsync();
        Invalidate(failed);
        _recoverySource = failed;
        return _recovery = RecoverCoreAsync(failed);
    }
    internal bool ObserveGpuFailure(CoreWebView2Environment environment)
    {
        if (!HardwareAccelerationEnabled || (!ReferenceEquals(_current, environment) && !ReferenceEquals(_retired, environment))) return false;
        bool first = !ReferenceEquals(_gpuFailureSource, environment);
        _gpuFailureSource = environment;
        return first;
    }
    internal Task<CoreWebView2Environment> RecoverAfterBrowserExitAsync(CoreWebView2Environment failed)
    {
        if (ReferenceEquals(_gpuFailureSource, failed) && HardwareAccelerationEnabled &&
            (ReferenceEquals(_current, failed) || ReferenceEquals(_retired, failed)))
        {
            _gpuFailureFallback = true;
            Jinnangdai.Common.Diagnostics.DiagnosticLog.Write("webview-fallback", "trigger=browser-exit-after-gpu-failure; gpu=False");
        }
        return RecoverAsync(failed);
    }
    private async Task<CoreWebView2Environment> RecoverCoreAsync(CoreWebView2Environment failed)
    {
        await Task.Yield();
        // All windows release their failed controllers before any tab creates a
        // replacement. Every ProcessFailed callback awaits this same task.
        var participants = PreparingRecovery?.GetInvocationList().Cast<Func<CoreWebView2Environment, Task>>().ToArray() ?? [];
        await Task.WhenAll(participants.Select(participant => participant(failed)));
        return await GetOrCreateAsync();
    }
    public async Task InitializeAsync(WebView2 view, int slot)
        => await InitializeProfileAsync(view, BrowserProfilePolicy.ProfileName(slot));

    public async Task InitializeLoginAsync(WebView2 view, AuthorizationAttempt attempt)
    {
        if (attempt.Provider.Equals("steam", StringComparison.OrdinalIgnoreCase))
        {
            var environment = await GetSteamAuthenticationEnvironmentAsync();
            await InitializeProfileAsync(view, attempt.ProfileName, inPrivate: true, selectedEnvironment: environment);
            return;
        }
        await InitializeProfileAsync(view, attempt.ProfileName, inPrivate: true);
    }

    internal Task InitializeShellAsync(WebView2 view) => InitializeProfileAsync(view, "shell-ui", inPrivate: true);

    private async Task InitializeProfileAsync(WebView2 view, string profile, bool inPrivate = false, CoreWebView2Environment? selectedEnvironment = null)
    {
        var environment = selectedEnvironment ?? await GetEnvironmentAsync();
        var options = environment.CreateCoreWebView2ControllerOptions();
        options.ProfileName = profile;
        options.IsInPrivateModeEnabled = inPrivate;
        await view.EnsureCoreWebView2Async(environment, options);
    }

    private Task<CoreWebView2Environment> GetSteamAuthenticationEnvironmentAsync() => _steamAuthentication.GetAsync();

    private async Task<CoreWebView2Environment> CreateSteamAuthenticationEnvironmentAsync(Action<CoreWebView2Environment> onProcessExited)
    {
        var transport = CoreApp.Current?.GmRequests.Transport ?? throw new InvalidOperationException("Channel transport is not initialized.");
        _steamConnectProxy ??= await SteamWebViewConnectProxy.StartAsync(transport);
        string profileRoot = Path.Combine(Profiles.UserDataFolder, "steam-auth");
        Directory.CreateDirectory(profileRoot);
        string arguments = BrowserProfilePolicy.GetBrowserArguments(Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Compatibility,
            HardwareAccelerationEnabled, ClientLaunchContext.Current.LowResourceDevice) +
            " --disable-component-update --disable-features=Translate,OptimizationHints " +
            _steamConnectProxy.BrowserArguments +
            (Jinnangdai.Common.Runtime.ClientLaunchContext.Current.Diagnostic ? " --disable-background-networking" : "");
        var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = arguments };
        var environment = await CoreWebView2Environment.CreateWithOptionsAsync(_runtimeFolder, profileRoot, options);
        DiagnosticLog.Write("webview-rendering", $"scope=steam-auth; compatibility={ClientLaunchContext.Current.Compatibility}; gpu={HardwareAccelerationEnabled}");
        environment.BrowserProcessExited += (_, _) => onProcessExited(environment);
        return environment;
    }

    private Task<CoreWebView2Environment> RecoverSteamAuthenticationAsync(CoreWebView2Environment failed)
        => _steamAuthentication.RecoverAsync(failed);

    private async Task PrepareSteamAuthenticationRecoveryAsync(CoreWebView2Environment failed)
    {
        await Task.Yield();
        var participants = PreparingRecovery?.GetInvocationList().Cast<Func<CoreWebView2Environment, Task>>().ToArray() ?? [];
        await Task.WhenAll(participants.Select(participant => participant(failed)));
    }

}
