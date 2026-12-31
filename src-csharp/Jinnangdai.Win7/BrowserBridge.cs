using System.Reflection;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Core.Entries;
using Jinnangdai.Core.Navigation;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Security;
using Microsoft.Web.WebView2.Core;

namespace Jinnangdai.Win7;

internal sealed class BrowserBridge : IDisposable
{
    private static readonly Lazy<string> LoginCode = new(() => string.Concat(
        JsonSerializer.Deserialize<string[]>(Resource("LoginBridge/bundle.json"))!.Select(name => Resource("LoginBridge/" + name.Replace('/', '\\')))));
    private static readonly Lazy<string> GameCode = new(() => "(() => { if (!(" + GameDocumentScript.Ready + @")) return false;
        if (window.__JND_ENHANCEMENTS_APPLIED) return true;
        window.SGSMODULE ||= [];
        if (!window.__JND_WIN7_NOTES) {
        (function() {
" + Resource("GameNotes") + @"
        })();
        window.__JND_WIN7_NOTES = true;
        }
        (function() {
" + Resource("GameRuntime") + @"
        })();
        window.__JND_ENHANCEMENTS_APPLIED = true;
        " + GameIdentityScript.Install + @"
        return true;
        })();");

    private readonly CoreWebView2 _core;
    private readonly GmRequestHost _requests;
    private readonly GmStorageHost _storage;
    private readonly CredentialStore _credentials;
    private readonly Func<bool> _rememberAccounts;
    private readonly ChannelEntry _entry;
    private readonly string _session;
    private readonly int _slot;
    private readonly Document _top = new();
    private bool _disposed;
    private bool _loginReady;
    private int _loginRequest;
    private ProviderEntry? _provider;
    private bool _awaitingWebCallback;
    private ProviderEntry? _restoreProvider;
    private int _completedLoginRequest;
    private TaskCompletionSource<Uri?>? _webUrl;
    private CredentialLoginCandidate? _candidate;
    private string? _candidateProvider;
    private long _gameSequence;

    internal event Action<string, string, string, bool>? LoginState;

    internal BrowserBridge(CoreWebView2 core, string session, ChannelEntry entry, int slot, GmStorageHost storage,
        CredentialStore credentials, Func<bool> rememberAccounts)
    {
        _core = core;
        _session = session;
        _slot = slot;
        _entry = entry;
        _storage = storage;
        _credentials = credentials;
        _rememberAccounts = rememberAccounts;
        _requests = new GmRequestHost(message => StartupLog.Write(session, "login-bridge", message));
    }

    internal async Task InitializeAsync()
    {
        _core.NavigationStarting += (_, args) =>
        {
            if (args.Cancel) return;
            Reset(_top);
            _loginReady = false;
            if (IsGame(args.Uri)) _gameSequence++;
            else if (!CredentialOriginPolicy.CanUse(_entry.Id, args.Uri)) ClearCandidate();
            if (_provider != null)
            {
                _provider = null;
                _awaitingWebCallback = false;
                _webUrl?.TrySetResult(null);
                LoginState?.Invoke("navigated", "", "", false);
            }
        };
        _core.WebMessageReceived += async (_, args) => await ReceiveAsync(_top, args, _core.PostWebMessageAsJson, _core.ExecuteScriptAsync);
        _core.FrameCreated += (_, args) => Attach(args.Frame);
        _core.DOMContentLoaded += (_, _) =>
        {
            if (!_disposed && IsLogin(_core.Source))
                _core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-login-bridge-ping", generation = _top.Generation }));
        };
        await _core.AddScriptToExecuteOnDocumentCreatedAsync(BrowserBootstrapScript.Build(_slot, _entry.Id, null, "WinForms",
            "1.8.1", _entry.Id == "guanfu" ? LoginCode.Value : "", _storage.GetAll(_slot, "unified-login"),
            automaticUpdates: false, seedStorageOnce: true));
    }

    internal void NavigateRecovered(string address)
    {
        if (_entry.Id == "guanfu" && Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
            uri.Host == "web.sanguosha.com" && uri.AbsolutePath is "/10/pc/index.php" or "/10/pc/bilibiliWD_index.php" &&
            _storage.GetValue(_slot, "unified-login", "wegame.qq.session.v1", null) is JsonElement session &&
            EntriesManager.GetProviderById(String(session, "provider")) is { } provider)
        {
            _restoreProvider = provider;
            address = "https://web.sanguosha.com/login/index.html";
        }
        _core.Navigate(address);
    }

    internal bool StartLogin(ProviderEntry provider)
    {
        if (!CanStartLogin) return false;
        CancelLogin();
        ClearCandidate();
        _provider = provider;
        _loginRequest++;
        if (_loginReady) SendLogin();
        return true;
    }

    internal bool CanStartLogin => !_disposed && _entry.Id == "guanfu" && IsLogin(_core.Source);

    internal async Task<Uri?> RequestWebLoginAsync(ProviderEntry provider)
    {
        if (!CanStartLogin) return null;
        CancelLogin();
        ClearCandidate();
        _provider = provider;
        _awaitingWebCallback = true;
        _loginRequest++;
        var completion = _webUrl = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (_loginReady) SendLogin();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var registration = timeout.Token.Register(() => completion.TrySetResult(null));
            return await completion.Task;
        }
        finally { if (ReferenceEquals(_webUrl, completion)) _webUrl = null; }
    }

    internal bool FinishWebLogin(WebCallbackPayload payload)
    {
        if (!CanStartLogin || !_loginReady || !_awaitingWebCallback || _provider == null) return false;
        _awaitingWebCallback = false;
        _core.PostWebMessageAsJson(JsonSerializer.Serialize(new
        {
            type = "jnd-login-web-finish", provider = _provider.Id, requestId = _loginRequest, web = payload.ToSerializableObject()
        }));
        return true;
    }

    internal void CancelLogin()
    {
        if (_disposed || _provider == null) return;
        _provider = null;
        _awaitingWebCallback = false;
        _webUrl?.TrySetResult(null);
        ClearCandidate();
        if (_loginReady && IsLogin(_core.Source))
            _core.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "jnd-login-cancel", requestId = _loginRequest }));
        _requests.AbortAll();
    }

    private void SendLogin(bool resume = false) => _core.PostWebMessageAsJson(JsonSerializer.Serialize(new
    {
        type = _awaitingWebCallback ? "jnd-login-web-url" : "jnd-login-start", provider = _provider!.Id, requestId = _loginRequest, resume
    }));

    private void Attach(CoreWebView2Frame frame)
    {
        var document = new Document();
        frame.NavigationStarting += (_, args) =>
        {
            if (args.Cancel) return;
            Reset(document);
            if (IsGame(args.Uri)) _gameSequence++;
        };
        frame.Destroyed += (_, _) => Reset(document);
        frame.WebMessageReceived += async (_, args) => await ReceiveAsync(document, args, frame.PostWebMessageAsJson, frame.ExecuteScriptAsync);
    }

    private async Task ReceiveAsync(Document document, CoreWebView2WebMessageReceivedEventArgs args,
        Action<string> post, Func<string, Task<string>> execute)
    {
        if (_disposed || !Uri.TryCreate(args.Source, UriKind.Absolute, out var source) ||
            source.Scheme != Uri.UriSchemeHttps || !source.IsDefaultPort || source.UserInfo.Length != 0) return;
        bool top = ReferenceEquals(document, _top);
        bool login = top && _entry.Id == "guanfu" && IsLogin(args.Source) && args.Source == _core.Source;
        bool game = IsGame(args.Source);
        bool credential = top && CredentialOriginPolicy.CanUse(_entry.Id, args.Source) && args.Source == _core.Source;
        if (!login && !game && !credential) return;
        int generation = document.Generation;
        try
        {
            string json = args.WebMessageAsJson;
            if (json.Length > 4 * 1024 * 1024) return;
            using var message = JsonDocument.Parse(json);
            var data = message.RootElement;
            switch (String(data, "type"))
            {
                case "gm-xhr" when login || game:
                    string id = String(data, "reqId");
                    if (id.Length is 0 or > 160 || !data.TryGetProperty("details", out var details)) break;
                    string response = await _requests.ExecuteRequestAsync(document.Prefix + id, details.GetRawText());
                    if (!_disposed && generation == document.Generation)
                    {
                        using var payload = JsonDocument.Parse(response);
                        post(JsonSerializer.Serialize(new { type = "jnd-gm-xhr-response", reqId = id, payload = payload.RootElement }));
                    }
                    break;
                case "gm-xhr-abort":
                    _requests.AbortRequest(document.Prefix + String(data, "reqId"));
                    break;
                case "gm-store-set" when login:
                    if (data.TryGetProperty("value", out var value) && String(data, "key") is { Length: > 0 and <= 180 } key)
                    {
                        if (key == "wegame.qq.session.v1" && _rememberAccounts() && _provider != null && !_awaitingWebCallback)
                            SetCandidate(CredentialLoginCandidate.Authorization(_entry.Id, _provider.Id, _slot, _loginRequest,
                                _gameSequence, DateTimeOffset.UtcNow, value), _provider.Id);
                        await _storage.SetValueAsync(_slot, "unified-login", key, value.Clone());
                    }
                    break;
                case "gm-store-delete" when login || game && top && source.Host == "web.sanguosha.com":
                    if (String(data, "key") is { Length: > 0 and <= 180 } deleted)
                    {
                        if (deleted == "wegame.qq.session.v1") ClearCandidate();
                        await _storage.DeleteValueAsync(_slot, "unified-login", deleted);
                    }
                    break;
                case "jnd-login-bridge-ready" when login && !_loginReady:
                    if (data.TryGetProperty("generation", out var bridgeGeneration) && bridgeGeneration.TryGetInt32(out int bridgeId) && bridgeId == generation)
                    {
                        _loginReady = true;
                        StartupLog.Write(_session, "channel-login-ready", $"slot={_slot}");
                        if (_restoreProvider is { } restore)
                        {
                            _restoreProvider = null;
                            _provider = restore;
                            _loginRequest++;
                            SendLogin(resume: true);
                        }
                        else if (_provider != null) SendLogin();
                    }
                    break;
                case "jnd-login-web-url-result" when login && _awaitingWebCallback && _webUrl != null:
                    if (IsCurrentRequest(data, "reqId", "provider"))
                    {
                        bool valid = Uri.TryCreate(String(data, "url"), UriKind.Absolute, out var address) &&
                            address.Scheme == Uri.UriSchemeHttps && address.IsDefaultPort && address.UserInfo.Length == 0 &&
                            GmRequestHost.HostAllowed(address.Host);
                        _webUrl.TrySetResult(valid ? address : null);
                    }
                    break;
                case "jnd-login-state" when login && !_awaitingWebCallback:
                    if (_completedLoginRequest != _loginRequest && IsCurrentRequest(data, "requestId", "requestProvider"))
                    {
                        string stage = String(data, "stage");
                        bool failed = data.TryGetProperty("error", out var failure) && failure.ValueKind == JsonValueKind.Object;
                        if (!failed && stage is "ready" or "done" or "logged_in") _completedLoginRequest = _loginRequest;
                        LoginState?.Invoke(stage, String(data, "qr"), String(data, "text"), failed);
                    }
                    break;
                case "credential-submit" when credential && _rememberAccounts():
                    SetCandidate(CredentialLoginCandidate.Password(_entry.Id, null, _slot, _loginRequest, _gameSequence,
                        DateTimeOffset.UtcNow, String(data, "account"), String(data, "password")), null);
                    break;
                case "credential-query" when credential && _rememberAccounts():
                    var summary = _credentials.ListSummaries(_entry.Id, verifiedOnly: true).FirstOrDefault(item => item.Provider.Length == 0);
                    if (summary != null && _credentials.Get(_entry.Id, summary.Account, allowMostRecent: false) is { } account)
                        post(JsonSerializer.Serialize(new { type = "credential-fill", account = account.Account, password = account.Password, submit = false }));
                    break;
                case "account-identity" when game && document.Injected && _rememberAccounts():
                    if (_candidate != null && _candidate.TryVerify(_credentials, _entry.Id, _candidateProvider, _slot, _loginRequest, _gameSequence,
                        DateTimeOffset.UtcNow, String(data, "nickname"), String(data, "userId"), out _)) ClearCandidate();
                    break;
                case "request-game-enhancements" when game && !document.Injected:
                    document.Injected = true;
                    try
                    {
                        string result = await execute(GameCode.Value);
                        if (generation == document.Generation) document.Injected = result == "true";
                        StartupLog.Write(_session, "game-components", $"channel={_entry.Id}; success={result == "true"}");
                    }
                    catch (Exception error)
                    {
                        if (generation == document.Generation) document.Injected = false;
                        StartupLog.Write(_session, "game-components-failure", $"code=0x{error.HResult:X8}");
                    }
                    break;
            }
        }
        catch (Exception error)
        {
            StartupLog.Write(_session, "bridge-message-failure", $"type={error.GetType().Name}; code=0x{error.HResult:X8}");
        }
    }

    private bool IsCurrentRequest(JsonElement data, string requestKey, string providerKey) =>
        _provider != null && String(data, providerKey) == _provider.Id && data.TryGetProperty(requestKey, out var request) &&
        request.ValueKind == JsonValueKind.Number && request.TryGetInt32(out int id) && id == _loginRequest;

    private void Reset(Document document)
    {
        _requests.AbortPrefix(document.Prefix);
        document.Generation++;
        document.Injected = false;
    }

    private void SetCandidate(CredentialLoginCandidate? candidate, string? provider)
    {
        ClearCandidate();
        _candidate = candidate;
        _candidateProvider = provider;
    }

    internal void ClearCandidate()
    {
        _candidate?.Dispose();
        _candidate = null;
        _candidateProvider = null;
    }

    private static string String(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() ?? "" : "";

    private static bool IsLogin(string address) => CredentialOriginPolicy.CanUse("guanfu", address);

    private bool IsGame(string address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 && EntriesManager.MatchesEntry(_entry.Id, uri);

    private static string Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Missing embedded browser component: " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public void Dispose()
    {
        _disposed = true;
        _webUrl?.TrySetResult(null);
        ClearCandidate();
        _requests.Dispose();
    }

    private sealed class Document
    {
        internal string Prefix { get; } = Guid.NewGuid().ToString("N") + ":";
        internal int Generation { get; set; }
        internal bool Injected { get; set; }
    }
}
