using System.Net;
using System.Text.Json;
using Jinnangdai.Common.Installation;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class HeroRefactorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-hero-tests-" + Guid.NewGuid().ToString("N"));
    public HeroRefactorTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);
    private static JsonElement Session(string provider = "qq", string account = "game-account") => JsonSerializer.SerializeToElement(new
    {
        v = 1, provider, account, id = new string('a', 32), created = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        wegame = new { openid = "private-openid", access_token = "private-token", uid = "private-uid", channel = "0" }
    });
    [Fact]
    public void AuthorizationIsEncryptedAndReloadsWithoutReplacingPasswordOrNickname()
    {
        string path = Path.Combine(_root, "vault.json");
        var store = new CredentialStore(path);
        Assert.True(store.Set("guanfu", "password-account", "private-password", "密码昵称"));
        Assert.True(store.SetAuthorization("guanfu", Session(), "扫码昵称", "uid"));
        Assert.True(store.SetAuthorization("guanfu", Session()));
        var reloaded = new CredentialStore(path);
        Assert.Equal("private-password", reloaded.Get("guanfu")!.Password);
        var authorization = Assert.Single(reloaded.ListSummaries("guanfu"), x => x.Provider == "qq");
        Assert.Equal("扫码昵称", authorization.Nick);
        Assert.Equal("private-token", reloaded.GetAuthorization("guanfu", authorization.Account)!.Value.GetProperty("wegame").GetProperty("access_token").GetString());
        Assert.Null(reloaded.Get("guanfu", authorization.Account, false));
        Assert.True(reloaded.Contains("guanfu", authorization.Account));
        Assert.True(reloaded.Contains("guanfu", "password-account"));
        Assert.False(reloaded.Contains("guanfu", "missing"));
        foreach (string file in Directory.GetFiles(_root))
        {
            string persisted = File.ReadAllText(file);
            Assert.DoesNotContain("private-password", persisted); Assert.DoesNotContain("private-token", persisted);
        }
    }
    [Fact]
    public void AuthorizationKeysSeparateProvidersAndValidateAccountShape()
    {
        var store = new CredentialStore(Path.Combine(_root, "vault.json"));
        Assert.True(store.SetAuthorization("guanfu", Session("qq")));
        Assert.True(store.SetAuthorization("guanfu", Session("wx")));
        Assert.Equal(2, store.ListSummaries("guanfu").Count);
        Assert.False(store.SetAuthorization("guanfu", JsonSerializer.SerializeToElement(new { provider = "qq", account = new { bad = true } })));
        Assert.False(store.SetAuthorization("guanfu", Session("unknown")));
    }
    [Fact]
    public void LegacyAuthorizationsSynchronizeIntoVaultOnceAndKeepExistingIdentity()
    {
        var storage = new GmStorageHost(Path.Combine(_root, "gm"));
        storage.SetValue(1, "unified-login", "wegame.qq.session.v1", Session());
        storage.SetValue(2, "unified-login", "wegame.qq.session.v1", Session());
        storage.SetValue(3, "unified-login", "wegame.qq.session.v1", Session("wx"));
        var credentials = new CredentialStore(Path.Combine(_root, "vault.json"));
        credentials.SetAuthorization("guanfu", Session(), "保留昵称", "uid");
        storage.SynchronizeAuthorizations(credentials);
        Assert.Equal(2, credentials.ListSummaries("guanfu").Count);
        Assert.Equal("保留昵称", credentials.ListSummaries("guanfu").Single(x => x.Provider == "qq").Nick);
        storage.SynchronizeAuthorizations(credentials);
        Assert.Equal(2, credentials.ListSummaries("guanfu").Count);
    }
    [Fact]
    public void UnreadableAuthorizationKeepsEncryptedRecordAndRecoveryReference()
    {
        string path = Path.Combine(_root, "broken-vault.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { Schema = 2, Entries = new Dictionary<string, object> { ["guanfu"] = new[] {
            new { Account = "authorization:qq:fixture", Provider = "qq", AuthorizationEnc = "bad-ciphertext", PasswordEnc = "", LastUsedAt = 1, Nick = "测试昵称", Uid = "" }
        } } }));
        var store = new CredentialStore(path);
        Assert.True(store.Contains("guanfu", "authorization:qq:fixture"));
        Assert.Null(store.GetAuthorization("guanfu", "authorization:qq:fixture"));
        Assert.Contains("原密文已保留", store.LastReadError);
        Assert.Contains("bad-ciphertext", File.ReadAllText(path));
    }
    [Fact]
    public void UnifiedCheckpointEncryptsBothCopiesAndMigratesLegacyWithoutChangingPluginValues()
    {
        string folder = Path.Combine(_root, "slot-1"); Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "unified-login.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new Dictionary<string, object?> { ["wegame.qq.session.v1"] = Session(), ["ordinary"] = 42 }));
        var storage = new GmStorageHost(_root);
        var session = Assert.IsType<JsonElement>(storage.GetValue(1, "unified-login", "wegame.qq.session.v1", null));
        Assert.Equal("qq", session.GetProperty("provider").GetString());
        Assert.Equal(42, Assert.IsType<JsonElement>(storage.GetAll(1, "unified-login")["ordinary"]).GetInt32());
        storage.SetValue(1, "unified-login", "wegame.qq.session.v1", Session("wx"));
        foreach (string file in new[] { path, path + ".bak" }) Assert.DoesNotContain("private-token", File.ReadAllText(file));
        Assert.Equal("wx", Assert.IsType<JsonElement>(new GmStorageHost(_root).GetValue(1, "unified-login", "wegame.qq.session.v1", null)).GetProperty("provider").GetString());
    }
    [Theory]
    [InlineData("1.0.4", false)]
    [InlineData("V1.0.4Beta1", false)]
    [InlineData("V1.0.4Dev1", true)]
    [InlineData("invalid-dev", false)]
    public void MarketplaceRequiresDevBinary(string version, bool expected) => Assert.Equal(expected, ShellMarketplacePlugin.IsAvailable(version));
    [Theory]
    [InlineData("4399", "https://passport.4399.com/login", true)]
    [InlineData("4399", "https://passport.4399.com.attacker.test/login", false)]
    [InlineData("4399", "http://passport.4399.com/login", false)]
    [InlineData("4399", "https://passport.4399.com:8443/login", false)]
    [InlineData("guanfu", "https://web.sanguosha.com/login/x/index", true)]
    [InlineData("guanfu", "https://web.sanguosha.com/x/pc/index.html", false)]
    [InlineData("baidu", "https://passport.baidu.com/login", true)]
    [InlineData("360", "https://i.360.cn/login", true)]
    [InlineData("qqgame", "https://xui.ptlogin2.qq.com/login", true)]
    public void CredentialFormOriginMatchesTheSelectedChannel(string entry, string url, bool expected) => Assert.Equal(expected, CredentialOriginPolicy.CanUse(entry, url));
    [Theory]
    [InlineData("UI/index.html", false)]
    [InlineData("UI/assets/Settings-a1B2_c.js", false)]
    [InlineData("UI/assets/index-a1.css", false)]
    [InlineData("UI/../payload.js", false)]
    [InlineData("UI/assets/nested/payload.js", false)]
    [InlineData("UI/assets/source.ts", false)]
    [InlineData("payload.js", false)]
    public void ReleaseRejectsPlaintextUiAssetPaths(string path, bool expected) => Assert.Equal(expected, ReleasePackage.IsRuntimeFile(path));
    [Fact]
    public void ResourceDllPassesInstallationPreflightAndManifestRejectsTampering()
    {
        foreach (string file in new[] { "Jinnangdai.exe", "Jinnangdai.Client.exe", "Jinnangdai.Resources.dll", "Jinnangdai.Common.dll", "Jinnangdai.Client.runtimeconfig.json", "Jinnangdai.Client.deps.json" })
            File.WriteAllText(Path.Combine(_root, file), "fixture");
        ReleasePackage.WriteManifest(_root); ReleasePackage.PreflightTarget(_root); ReleasePackage.Validate(_root);
        File.AppendAllText(Path.Combine(_root, "Jinnangdai.Resources.dll"), "tampered");
        Assert.Contains("发布文件损坏", Assert.Throws<InvalidDataException>(() => ReleasePackage.Validate(_root)).Message);
    }
    [Fact]
    public async Task LoginCookieScopesKeepRedirectContinuityAndDoNotReuseAbandonedAttemptCookies()
    {
        var handler = new CookieHandler();
        using var host = new GmRequestHost(new HttpClient(handler));
        async Task Call(string scope, string path)
        {
            string result = await host.ExecuteRequestAsync(Guid.NewGuid().ToString("N"), JsonSerializer.Serialize(new { url = "https://ssl.ptlogin2.qq.com/" + path, cookieScope = scope }), []);
            using var json = JsonDocument.Parse(result); Assert.Equal("load", json.RootElement.GetProperty("kind").GetString());
        }
        await Call("first", "seed");
        Assert.Contains("session=first-token", handler.LastCookie);
        await Call("second", "check"); Assert.Equal("", handler.LastCookie);
        await Call("first", "check"); Assert.Contains("session=first-token", handler.LastCookie);
        for (int i = 0; i < 9; i++) await Call("later-" + i, "check");
        await Call("first", "check"); Assert.Equal("", handler.LastCookie);
    }
    private sealed class CookieHandler : HttpMessageHandler
    {
        internal string LastCookie = "";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastCookie = request.Headers.TryGetValues("Cookie", out var cookies) ? string.Join("; ", cookies) : "";
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") };
            if (request.RequestUri!.AbsolutePath == "/seed")
            {
                response.StatusCode = HttpStatusCode.Redirect;
                response.Headers.Location = new Uri("https://graph.qq.com/final");
                response.Headers.TryAddWithoutValidation("Set-Cookie", "session=first-token; Domain=.qq.com; Path=/; Secure");
            }
            return Task.FromResult(response);
        }
    }
}
