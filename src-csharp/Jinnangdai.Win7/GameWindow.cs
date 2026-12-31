using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using System.Text.Json;
using Jinnangdai.Common;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Security;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Jinnangdai.Win7;

internal sealed class GameWindow : Form
{
    private readonly string _session;
    private bool _gpu;
    private Task<CoreWebView2Environment>? _sharedEnvironment;
    private readonly HashSet<CoreWebView2Environment> _recovering = new();
    private readonly Dictionary<TabPage, ChannelEntry> _entries = new();
    private readonly Dictionary<TabPage, string> _recoveryAddresses = new();
    private readonly Dictionary<TabPage, (DateTime Started, int Count)> _recoveryAttempts = new();
    private readonly Dictionary<WebView2, (TabPage Tab, CoreWebView2Environment Environment)> _controllers = new();
    private int _recoveries, _processFailures;
    private readonly PerformanceSampler _performance = new();
    private readonly System.Windows.Forms.Timer _performanceTimer = new() { Interval = 30000 };
    private static readonly Color ShellBackground = Color.FromArgb(248, 246, 241);
    private static readonly Color ShellInk = Color.FromArgb(54, 46, 32);
    private static readonly Color ShellAccent = Color.FromArgb(130, 108, 56);
    private static bool UseCustomColors => !SystemInformation.HighContrast;
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly ToolStripStatusLabel _status = new();
    private readonly GmStorageHost _storage = new(Path.Combine(Program.DataRoot, "gm-storage"));
    private readonly CredentialStore _credentials = new(Path.Combine(Program.DataRoot, "vault_credentials.db"));
    private readonly Dictionary<WebView2, BrowserBridge> _bridges = new();
    private Form? _loginDialog;
    private bool _startupReady;
    internal int ExitCode { get; private set; }

    internal GameWindow(string session, bool gpu)
    {
        _session = session;
        _gpu = gpu;
        Text = $"{Program.Title} {ClientVersionInfo.DisplayVersion}";
        ClientSize = new System.Drawing.Size(1050, 650);
        MinimumSize = new System.Drawing.Size(650, 450);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;

        var channels = new ToolStripDropDownButton("新建标签");
        foreach (var entry in EntriesManager.Entries)
            channels.DropDownItems.Add(entry.Label, null, async (_, _) => await OpenTabAsync(entry));
        var login = new ToolStripDropDownButton("渠道扫码");
        foreach (var provider in EntriesManager.Providers)
            login.DropDownItems.Add(provider.Label, null, (_, _) => ShowLogin(provider));
        var webLogin = new ToolStripDropDownButton("网页登录");
        foreach (var provider in EntriesManager.WebProviders)
            webLogin.DropDownItems.Add(provider.Label, null, async (_, _) => await ShowWebLoginAsync(provider));
        var gpuToggle = new ToolStripButton("硬件加速") { Checked = Program.HardwareAccelerationEnabled, CheckOnClick = true };
        gpuToggle.Click += (_, _) => Execute(() =>
        {
            Program.SaveHardwareAcceleration(gpuToggle.Checked);
            _status.Text = "硬件加速设置已保存，下次启动生效。";
        });
        var update = new ToolStripButton("检查更新");
        update.Click += async (_, _) => await CheckUpdateAsync(update);
        string accountPreference = Path.Combine(Program.DataRoot, "remember-accounts");
        var accounts = new ToolStripDropDownButton("账号");
        var remember = new ToolStripMenuItem("记住已验证的账号") { Checked = File.Exists(accountPreference) };
        remember.Click += (_, _) => Execute(() =>
        {
            if (remember.Checked)
            {
                File.Delete(accountPreference);
                foreach (var bridge in _bridges.Values) bridge.ClearCandidate();
            }
            else File.WriteAllText(accountPreference, "");
            remember.Checked = !remember.Checked;
        });
        accounts.DropDownItems.Add(remember);
        accounts.DropDownItems.Add("清除账号库", null, (_, _) =>
        {
            if (MessageBox.Show(this, "清除 Windows 7 专版已保存的账号？", Program.Title, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            foreach (var bridge in _bridges.Values) bridge.ClearCandidate();
            _status.Text = _credentials.TryClear() ? "账号库已清除。" : "账号库写入失败，请导出诊断。";
        });
        var toolbar = new ToolStrip(channels, login, webLogin,
            new ToolStripButton("关闭标签", null, (_, _) => CloseTab()),
            new ToolStripButton("重新加载", null, async (_, _) => await ReloadSelectedTabAsync()),
            gpuToggle, accounts, update, new ToolStripButton("导出诊断", null, (_, _) => Execute(() => _status.Text = StartupLog.Export(_session))));
        var statusBar = new StatusStrip();
        statusBar.Items.Add(_status);
        toolbar.GripStyle = ToolStripGripStyle.Hidden;
        toolbar.Padding = new Padding(8, 4, 8, 4);
        statusBar.Padding = new Padding(8, 3, 12, 3);
        if (UseCustomColors)
        {
            BackColor = toolbar.BackColor = statusBar.BackColor = ShellBackground;
            ForeColor = toolbar.ForeColor = statusBar.ForeColor = ShellInk;
            toolbar.Renderer = new ToolStripProfessionalRenderer(new ShellColors());
            _tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
            _tabs.Padding = new Point(14, 7);
            _tabs.DrawItem += DrawTab;
        }
        _status.Text = gpu ? "本次启动已请求硬件加速" : "本次启动使用软件渲染";
        Controls.Add(_tabs);
        Controls.Add(toolbar);
        Controls.Add(statusBar);
        Shown += async (_, _) => await OpenTabAsync(EntriesManager.Entries[0], startup: true);
        _performanceTimer.Tick += (_, _) => SamplePerformance();
        _performanceTimer.Start();
        Disposed += (_, _) => _performanceTimer.Dispose();
    }

    private WebView2? SelectedBrowser => _tabs.SelectedTab?.Controls.OfType<WebView2>().FirstOrDefault();

    private void ShowLogin(ProviderEntry provider)
    {
        _loginDialog?.Close();
        if (SelectedBrowser is not { } browser || !_bridges.TryGetValue(browser, out var bridge) || !bridge.StartLogin(provider))
        {
            _status.Text = "请先打开官服登录页，再选择扫码渠道。";
            return;
        }

        var dialog = new Form { Text = provider.Label, ClientSize = new Size(320, 350), StartPosition = FormStartPosition.CenterParent,
            Padding = new Padding(20), ShowInTaskbar = false, AutoScaleMode = AutoScaleMode.Dpi, Font = Font };
        var qr = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White };
        var status = new Label { Dock = DockStyle.Bottom, Height = 44, TextAlign = ContentAlignment.MiddleCenter, Text = "正在获取二维码…" };
        if (UseCustomColors) { dialog.BackColor = ShellBackground; status.ForeColor = ShellInk; }
        dialog.Controls.Add(qr);
        dialog.Controls.Add(status);
        string lastImage = "";
        bool keepLogin = false;
        void OnLoginState(string stage, string image, string text, bool failed)
        {
            if (stage == "navigated") { dialog.Close(); return; }
            if (stage == "ready" && !failed)
            {
                keepLogin = true;
                _status.Text = "扫码成功，请在页面中点击进入游戏。";
                dialog.Close();
                return;
            }
            if (stage is "oppo_captcha" or "oppo_identify" && !failed)
            {
                dialog.Hide();
                _status.Text = "请在游戏登录页完成安全验证。";
                return;
            }
            if (!dialog.Visible) dialog.Show(this);
            status.Text = text.Length is > 0 and <= 160 ? text : failed ? "登录失败，请关闭窗口后重试。" : "正在获取二维码…";
            if (failed || image.Length == 0)
            {
                qr.Image?.Dispose();
                qr.Image = null;
                lastImage = "";
                return;
            }
            if (image == lastImage || image.Length > 1024 * 1024) return;
            int separator = image.IndexOf(',');
            if (separator < 0 || image.Substring(0, separator) is not ("data:image/png;base64" or "data:image/jpeg;base64" or "data:image/gif;base64")) return;
            try
            {
                using var bytes = new MemoryStream(Convert.FromBase64String(image.Substring(separator + 1)));
                using var decoded = System.Drawing.Image.FromStream(bytes);
                if (decoded.Width > 1024 || decoded.Height > 1024) return;
                var next = new System.Drawing.Bitmap(decoded);
                qr.Image?.Dispose();
                qr.Image = next;
                lastImage = image;
            }
            catch (Exception error) when (error is ArgumentException or FormatException) { }
        }
        bridge.LoginState += OnLoginState;
        dialog.FormClosed += (_, _) =>
        {
            bridge.LoginState -= OnLoginState;
            if (!keepLogin) bridge.CancelLogin();
            qr.Image?.Dispose();
            _loginDialog = null;
        };
        _loginDialog = dialog;
        ShowQrDialog(dialog);
    }

    private void ShowQrDialog(Form dialog)
    {
        if (!UseCustomColors || !SystemInformation.IsMenuAnimationEnabled || !SystemInformation.IsMenuFadeEnabled)
        {
            dialog.Show(this);
            return;
        }
        dialog.Opacity = 0.55;
        var elapsed = Stopwatch.StartNew();
        var fade = new System.Windows.Forms.Timer { Interval = 20 };
        fade.Tick += (_, _) =>
        {
            dialog.Opacity = Math.Min(1, 0.55 + elapsed.Elapsed.TotalMilliseconds / 320);
            if (dialog.Opacity >= 1) fade.Stop();
        };
        dialog.Disposed += (_, _) => fade.Dispose();
        dialog.Show(this);
        fade.Start();
    }

    private void DrawTab(object? sender, DrawItemEventArgs args)
    {
        bool selected = args.Index == _tabs.SelectedIndex;
        using var background = new SolidBrush(selected ? Color.FromArgb(239, 230, 210) : ShellBackground);
        args.Graphics.FillRectangle(background, args.Bounds);
        if (selected)
        {
            using var accent = new SolidBrush(ShellAccent);
            args.Graphics.FillRectangle(accent, args.Bounds.X, args.Bounds.Bottom - 2, args.Bounds.Width, 2);
        }
        TextRenderer.DrawText(args.Graphics, _tabs.TabPages[args.Index].Text, Font, args.Bounds, ShellInk,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        args.DrawFocusRectangle();
    }

    private sealed class ShellColors : ProfessionalColorTable
    {
        public override Color ButtonSelectedGradientBegin => Color.FromArgb(239, 230, 210);
        public override Color ButtonSelectedGradientEnd => ButtonSelectedGradientBegin;
        public override Color ButtonSelectedBorder => ShellAccent;
        public override Color MenuItemSelected => ButtonSelectedGradientBegin;
        public override Color ToolStripGradientBegin => ShellBackground;
        public override Color ToolStripGradientMiddle => ShellBackground;
        public override Color ToolStripGradientEnd => ShellBackground;
    }

    private async Task ShowWebLoginAsync(ProviderEntry provider)
    {
        _loginDialog?.Close();
        if (SelectedBrowser is not { } owner || !_bridges.TryGetValue(owner, out var bridge) || !bridge.CanStartLogin)
        {
            _status.Text = "请先打开官服登录页，再选择网页登录渠道。";
            return;
        }

        var dialog = new Form
        {
            Text = WebLoginOAuthHelper.GetTitle(provider.Id), StartPosition = FormStartPosition.CenterParent,
            Width = WebLoginOAuthHelper.GetWidth(provider.Id), Height = WebLoginOAuthHelper.GetHeight(provider.Id)
        };
        dialog.Font = Font;
        dialog.AutoScaleMode = AutoScaleMode.Dpi;
        if (UseCustomColors) { dialog.BackColor = ShellBackground; dialog.ForeColor = ShellInk; }
        var status = new Label { Dock = DockStyle.Bottom, Height = 38, TextAlign = ContentAlignment.MiddleCenter, Text = "正在获取官方授权链接…" };
        var browser = new WebView2 { Dock = DockStyle.Fill, Visible = false };
        dialog.Controls.Add(browser);
        dialog.Controls.Add(status);
        var cookieTimer = new System.Windows.Forms.Timer { Interval = 800 };
        bool submitted = false;

        void OnLoginState(string stage, string image, string text, bool failed)
        {
            if (stage == "navigated") dialog.Close();
        }

        void Complete(WebCallbackPayload payload)
        {
            if (dialog.IsDisposed || submitted) return;
            submitted = bridge.FinishWebLogin(payload);
            if (submitted) _status.Text = "已收到授权结果，请回到登录页继续。";
            dialog.Close();
        }

        bridge.LoginState += OnLoginState;
        dialog.FormClosed += (_, _) =>
        {
            bridge.LoginState -= OnLoginState;
            cookieTimer.Dispose();
            if (!submitted) bridge.CancelLogin();
            if (ReferenceEquals(_loginDialog, dialog)) _loginDialog = null;
        };
        _loginDialog = dialog;
        try
        {
            dialog.Show(this);
            var address = await bridge.RequestWebLoginAsync(provider);
            if (dialog.IsDisposed) return;
            if (address == null)
            {
                status.Text = "获取授权链接失败，请关闭窗口后重试。";
                return;
            }
            var environment = owner.CoreWebView2.Environment;
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            await browser.EnsureCoreWebView2Async(environment, options);
            if (dialog.IsDisposed) return;
            var core = browser.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.PermissionRequested += (_, request) => request.State = CoreWebView2PermissionState.Deny;
            core.NavigationStarting += (_, navigation) =>
            {
                var payload = WebLoginOAuthHelper.CheckCallback(provider.Id, navigation.Uri);
                navigation.Cancel = payload != null || !IsWebNavigation(navigation.Uri);
                if (payload != null) dialog.BeginInvoke((Action)(() => Complete(payload)));
            };
            core.NavigationCompleted += (_, navigation) => status.Text = navigation.IsSuccess ? "请在页面内完成授权。" : $"授权页面加载失败（{navigation.WebErrorStatus}）。";
            core.NewWindowRequested += (_, request) =>
            {
                request.Handled = true;
                if (IsWebNavigation(request.Uri)) core.Navigate(request.Uri);
            };
            core.ProcessFailed += (_, failure) =>
            {
                StartupLog.Write(_session, "authorization-process-failure", $"provider={provider.Id}; kind={failure.ProcessFailedKind}; code={failure.ExitCode}");
                if (!dialog.IsDisposed) status.Text = "授权页面异常，请关闭窗口后重试。";
            };
            if (provider.Id == "vivo")
            {
                bool reading = false;
                cookieTimer.Tick += async (_, _) =>
                {
                    if (reading || dialog.IsDisposed) return;
                    reading = true;
                    try
                    {
                        var cookies = await core.CookieManager.GetCookiesAsync("https://joint.vivo.com.cn");
                        var subOpenId = cookies.FirstOrDefault(cookie => cookie.Name == "vvf_subopenid")?.Value;
                        var openToken = cookies.FirstOrDefault(cookie => cookie.Name == "vvf_opentoken")?.Value;
                        if (!string.IsNullOrEmpty(subOpenId) && !string.IsNullOrEmpty(openToken))
                            Complete(new WebCallbackPayload { SubOpenId = subOpenId, OpenToken = openToken });
                    }
                    catch (Exception error) { StartupLog.Write(_session, "authorization-cookie-failure", $"code=0x{error.HResult:X8}"); }
                    finally { reading = false; }
                };
                cookieTimer.Start();
            }
            browser.Visible = true;
            core.Navigate(address.AbsoluteUri);
        }
        catch (Exception error)
        {
            StartupLog.Write(_session, "authorization-failure", $"provider={provider.Id}; code=0x{error.HResult:X8}");
            if (!dialog.IsDisposed) status.Text = "无法打开授权页面，请关闭窗口后重试。";
        }
    }

    private async Task CheckUpdateAsync(ToolStripButton update)
    {
        update.Enabled = false;
        _status.Text = "正在检查 Windows 7 专版更新…";
        try
        {
            var latest = await Win7Updates.CheckAsync();
            if (IsDisposed) return;
            if (latest is not { } release)
            {
                _status.Text = "当前渠道暂无可用的 Windows 7 专版更新。";
                return;
            }
            _status.Text = $"发现 Windows 7 专版 {release.Version}";
            if (MessageBox.Show(this, $"打开浏览器下载 Windows 7 专版 {release.Version}？", Program.Title,
                MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(release.Download.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error)
        {
            StartupLog.Write(_session, "update-failure", $"type={error.GetType().Name}; code=0x{error.HResult:X8}");
            if (!IsDisposed) _status.Text = "更新检查或下载打开失败，请稍后重试。";
        }
        finally { if (!IsDisposed) update.Enabled = true; }
    }

    private async Task OpenTabAsync(ChannelEntry entry, bool startup = false)
    {
        if (_recovering.Count != 0) return;
        int slot = Enumerable.Range(1, _tabs.TabCount + 1).First(candidate => !_tabs.TabPages.Cast<TabPage>().Any(tab => Equals(tab.Tag, candidate)));
        string profile = $"{entry.Id}-{slot}";
        var tab = new TabPage(entry.Label) { Name = profile, Tag = slot };
        _entries.Add(tab, entry);
        tab.Disposed += (_, _) => { _entries.Remove(tab); _recoveryAddresses.Remove(tab); _recoveryAttempts.Remove(tab); };
        _tabs.TabPages.Add(tab);
        _tabs.SelectedTab = tab;
        await OpenBrowserAsync(tab, entry, startup);
    }

    private Task<CoreWebView2Environment> CreateEnvironmentAsync(string root) => CoreWebView2Environment.CreateAsync(
        Program.RuntimeDirectory, root, new CoreWebView2EnvironmentOptions
        {
            AdditionalBrowserArguments = "--disable-component-update" + (_gpu ? "" : " --disable-gpu")
        });

    private async Task<CoreWebView2Environment> GetSharedEnvironmentAsync()
    {
        var pending = _sharedEnvironment ??= CreateEnvironmentAsync(Path.Combine(Program.DataRoot, "browser-profiles"));
        try { return await pending; }
        catch { if (ReferenceEquals(_sharedEnvironment, pending)) _sharedEnvironment = null; throw; }
    }

    private async Task OpenBrowserAsync(TabPage tab, ChannelEntry entry, bool startup = false)
    {
        if (IsDisposed || tab.IsDisposed || tab.Controls.OfType<WebView2>().Any()) return;
        int slot = (int)tab.Tag;
        var browser = new WebView2 { Dock = DockStyle.Fill };
        tab.Controls.Add(browser);
        try
        {
            string legacy = Path.Combine(Program.DataRoot, "profiles", tab.Name);
            bool hasLegacyProfile = Directory.Exists(legacy);
            var environment = hasLegacyProfile ? await CreateEnvironmentAsync(legacy) : await GetSharedEnvironmentAsync();
            if (browser.IsDisposed) return;
            _controllers.Add(browser, (tab, environment));
            browser.Disposed += (_, _) => _controllers.Remove(browser);
            await InitializeAsync(browser, environment, hasLegacyProfile ? null : tab.Name);
            if (browser.IsDisposed) return;
            var activeCore = browser.CoreWebView2;
            activeCore.NavigationCompleted += (_, navigation) =>
            {
                if (!navigation.IsSuccess) return;
                if (Uri.TryCreate(activeCore.Source, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
                    uri.IsDefaultPort && uri.UserInfo.Length == 0 && EntriesManager.MatchesEntry(entry.Id, uri))
                    _recoveryAddresses[tab] = uri.AbsoluteUri;
                else _recoveryAddresses.Remove(tab);
            };
            var bridge = new BrowserBridge(browser.CoreWebView2, _session, entry, slot, _storage, _credentials,
                () => File.Exists(Path.Combine(Program.DataRoot, "remember-accounts")));
            _bridges.Add(browser, bridge);
            browser.Disposed += (_, _) => { _bridges.Remove(browser); bridge.Dispose(); };
            await bridge.InitializeAsync();
            if (browser.IsDisposed) return;
            if (startup)
            {
                var core = browser.CoreWebView2;
                void OnFirstNavigation(object? sender, CoreWebView2NavigationCompletedEventArgs navigation)
                {
                    if (navigation.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled && !navigation.IsSuccess) return;
                    core.NavigationCompleted -= OnFirstNavigation;
                    StartupLog.Write(_session, "startup-navigation", $"success={navigation.IsSuccess}; error={navigation.WebErrorStatus}");
                    _startupReady = true;
                    Program.MarkReady(_session);
                }
                core.NavigationCompleted += OnFirstNavigation;
            }
            if (_recoveryAddresses.TryGetValue(tab, out string address)) bridge.NavigateRecovered(address);
            else browser.CoreWebView2.Navigate(entry.EntryUrl);
            StartupLog.Write(_session, "webview-ready", $"channel={entry.Id}; runtime={environment.BrowserVersionString}; gpuRequested={_gpu}; sharedEnvironment={!hasLegacyProfile}");
        }
        catch (Exception error)
        {
            if (tab.IsDisposed || IsDisposed) return;
            StartupLog.Write(_session, "webview-init-failure", $"channel={entry.Id}; type={error.GetType().Name}; code=0x{error.HResult:X8}");
            browser.Dispose();
            if (startup) { ExitCode = 1; Close(); }
            else _status.Text = "无法创建标签，请导出诊断。";
        }
    }

    private async Task InitializeAsync(WebView2 browser, CoreWebView2Environment environment, string? profile = null)
    {
        var options = environment.CreateCoreWebView2ControllerOptions();
        if (profile != null) options.ProfileName = profile;
        await browser.EnsureCoreWebView2Async(environment, options);
        if (browser.IsDisposed) return;
        var core = browser.CoreWebView2;
        core.Settings.AreHostObjectsAllowed = false;
        core.NavigationStarting += (_, navigation) => navigation.Cancel = !IsWebNavigation(navigation.Uri);
        core.NavigationCompleted += (_, navigation) =>
        {
            if (navigation.IsSuccess || navigation.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
            StartupLog.Write(_session, "navigation-failure", $"error={navigation.WebErrorStatus}");
            _status.Text = $"页面加载失败（{navigation.WebErrorStatus}）。";
        };
        core.ProcessFailed += (_, failure) =>
        {
            _processFailures++;
            var kind = failure.ProcessFailedKind;
            string details = $"kind={kind}; gpuRequested={_gpu}";
            try { details += $"; reason={failure.Reason}; code={failure.ExitCode}"; }
            catch (Exception error) when (error is System.Runtime.InteropServices.COMException or NotImplementedException) { }
            StartupLog.Write(_session, "webview-process-failure", details);
            if (!_startupReady && kind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.GpuProcessExited)
                BeginInvoke((Action)(() => { ExitCode = 1; Close(); }));
            else if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                BeginInvoke((Action)(async () => await RecoverBrowserAsync(environment)));
            else if (kind == CoreWebView2ProcessFailedKind.GpuProcessExited)
                _status.Text = "检测到 GPU 进程异常，已保留当前页面。";
            else if (kind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                _status.Text = "页面进程异常，可尝试重新加载。";
        };
        core.NewWindowRequested += async (_, request) => await OpenPopupAsync(environment, request, profile);
    }

    private async Task RecoverBrowserAsync(CoreWebView2Environment environment)
    {
        if (IsDisposed || !_recovering.Add(environment)) return;
        try
        {
            var affected = _controllers.Where(pair => ReferenceEquals(pair.Value.Environment, environment)).ToArray();
            if (affected.Length == 0) return;
            _recoveries++;
            foreach (Form window in OwnedForms) window.Close();
            foreach (var item in affected) item.Key.Dispose();
            if (_sharedEnvironment?.Status == TaskStatus.RanToCompletion && ReferenceEquals(_sharedEnvironment.Result, environment)) _sharedEnvironment = null;
            bool wasGpu = _gpu;
            _gpu = false;
            StartupLog.Write(_session, "browser-recovery", $"tabs={affected.Length}; gpuFallback={wasGpu}");
            _status.Text = "正在以软件渲染恢复页面…";
            var now = DateTime.UtcNow;
            var retries = new List<(TabPage Tab, int Attempt)>();
            foreach (var item in affected)
            {
                var tab = item.Value.Tab;
                if (tab.IsDisposed) continue;
                if (!_recoveryAttempts.TryGetValue(tab, out var attempt) || now - attempt.Started >= TimeSpan.FromMinutes(1))
                    attempt = (now, 0);
                if (attempt.Count >= 2) continue;
                _recoveryAttempts[tab] = (attempt.Started, attempt.Count + 1);
                retries.Add((tab, attempt.Count + 1));
            }
            if (retries.Any(retry => retry.Attempt == 2)) await Task.Delay(2000);
            foreach (var retry in retries)
                if (_entries.TryGetValue(retry.Tab, out var entry)) await OpenBrowserAsync(retry.Tab, entry);
            if (!IsDisposed)
                _status.Text = affected.All(item => item.Value.Tab.IsDisposed || item.Value.Tab.Controls.OfType<WebView2>().Any())
                    ? "浏览器已恢复，正在重新加载页面。"
                    : "部分页面恢复失败，请选中对应标签并点击重新加载。";
        }
        catch (Exception error)
        {
            StartupLog.Write(_session, "browser-recovery-failure", $"type={error.GetType().Name}; code=0x{error.HResult:X8}");
            if (!IsDisposed) _status.Text = "浏览器恢复失败，请重启客户端并导出诊断。";
        }
        finally { _recovering.Remove(environment); }
    }

    private async Task ReloadSelectedTabAsync()
    {
        if (_tabs.SelectedTab is not { } tab || !_entries.TryGetValue(tab, out var entry)) return;
        try
        {
            if (SelectedBrowser is { } browser) browser.CoreWebView2?.Reload();
            else
            {
                _recoveryAttempts.Remove(tab);
                await OpenBrowserAsync(tab, entry);
            }
        }
        catch (Exception error)
        {
            StartupLog.Write(_session, "reload-failure", $"type={error.GetType().Name}; code=0x{error.HResult:X8}");
            if (!IsDisposed) _status.Text = "页面重新加载失败，请导出诊断。";
        }
    }

    private void SamplePerformance()
    {
        try
        {
            var processes = _bridges.Keys.Select(browser => browser.CoreWebView2.Environment).Distinct()
                .SelectMany(environment => environment.GetProcessInfos()).GroupBy(process => process.ProcessId)
                .ToDictionary(group => (int)group.Key, group => group.First().Kind.ToString());
            using var client = Process.GetCurrentProcess();
            processes[client.Id] = "Client";
            StartupLog.Write(_session, "performance", JsonSerializer.Serialize(_performance.Capture(processes, _tabs.TabCount,
                recoveries: _recoveries, processFailures: _processFailures)));
        }
        catch (Exception error) { StartupLog.Write(_session, "performance-failure", $"type={error.GetType().Name}; code=0x{error.HResult:X8}"); }
    }

    private async Task OpenPopupAsync(CoreWebView2Environment environment, CoreWebView2NewWindowRequestedEventArgs request, string? profile)
    {
        var deferral = request.GetDeferral();
        request.Handled = true;
        Form? popup = null;
        try
        {
            if (!IsWebNavigation(request.Uri)) return;
            popup = new Form { Text = Program.Title, StartPosition = FormStartPosition.CenterParent, Width = 860, Height = 630 };
            var browser = new WebView2 { Dock = DockStyle.Fill };
            popup.Controls.Add(browser);
            popup.Show(this);
            await InitializeAsync(browser, environment, profile);
            if (browser.IsDisposed) return;
            request.NewWindow = browser.CoreWebView2;
            browser.CoreWebView2.WindowCloseRequested += (_, _) => popup.Close();
        }
        catch (Exception error)
        {
            popup?.Close();
            StartupLog.Write(_session, "popup-failure", $"type={error.GetType().Name}; code=0x{error.HResult:X8}");
        }
        finally { deferral.Complete(); }
    }

    private static bool IsWebNavigation(string address) => address == "about:blank" ||
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private void CloseTab()
    {
        if (_tabs.SelectedTab is not { } tab) return;
        _loginDialog?.Close();
        _tabs.TabPages.Remove(tab);
        tab.Dispose();
    }

    private void Execute(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { _status.Text = "无法写入本地目录。"; }
    }
}
