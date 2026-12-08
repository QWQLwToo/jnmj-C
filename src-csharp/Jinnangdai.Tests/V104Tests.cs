using System.Net;
using System.Text.Json;
using Jinnangdai.Common.Models;
using Jinnangdai.Common.Runtime;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class V104Tests
{
    [Fact]
    public void RestoringAnUnboundSessionNeverSelectsAnotherSavedAccount()
    {
        string directory = Path.Combine(Path.GetTempPath(), "jnd-restore-credential-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new Jinnangdai.Core.Security.CredentialStore(Path.Combine(directory, "vault.json"));
            Assert.True(store.Set("guanfu", "other-account", "fixture-only"));
            Assert.Null(store.Get("guanfu", null, allowMostRecent: false));
            Assert.Null(store.Get("guanfu", "removed-account", allowMostRecent: false));
            Assert.Equal("other-account", store.Get("guanfu", "other-account", allowMostRecent: false)?.Account);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void TrialRootsStaySeparateEvenWithACommonEnvironmentOverride()
    {
        string root = Path.Combine(Path.GetTempPath(), "jnd-trial-test");
        string a = TrialDataPolicy.ResolveRoot("A", root, false), b = TrialDataPolicy.ResolveRoot("B", root, false);
        Assert.NotEqual(a, b);
        Assert.Equal(a, TrialDataPolicy.ResolveRoot("A", a, false));
        Assert.Throws<InvalidDataException>(() => TrialDataPolicy.ResolveRoot("A", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "jinnangdai-micro"), false));
        Assert.Throws<InvalidDataException>(() => TrialDataPolicy.ResolveRoot("B", root, true));
    }

    [Fact]
    public void DisplayNumbersCanBeReusedWithoutReusingBrowserIdentity()
    {
        string directory = Path.Combine(Path.GetTempPath(), "jnd-v104-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var service = new SettingsService(Path.Combine(directory, "settings.json"));
            int first = service.GetNextSlot(), second = service.GetNextSlot();
            Assert.Equal(1, service.LeaseDisplaySlot(first));
            Assert.Equal(2, service.LeaseDisplaySlot(second));
            service.ReleaseSlot(first);
            int third = service.GetNextSlot();
            Assert.NotEqual(first, third);
            Assert.Equal(1, service.LeaseDisplaySlot(third));
            Assert.Equal(2, service.LeaseDisplaySlot(second));
            service.RememberClosedTab(new() { Slot = first, HasConfirmedIdentity = false, ClosedAt = 1 });
            Assert.Empty(service.GetClosedTabs());
            service.RememberClosedTab(new() { Slot = second, HasConfirmedIdentity = true, Account = "selected-account", UserId = "user", DisplaySlot = 2, ClosedAt = 2 });
            var loaded = new SettingsService(Path.Combine(directory, "settings.json"));
            Assert.Equal("selected-account", loaded.FindSession(second)?.Account);
            loaded.ClearClosedTabs();
            Assert.Empty(new SettingsService(Path.Combine(directory, "settings.json")).GetClosedTabs());
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void HandlesPreferenceDefaultsHiddenAndPersists()
    {
        string path = Path.Combine(Path.GetTempPath(), "jnd-handles-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var service = new SettingsService(path);
            Assert.False(service.Current.GameViewportHandlesVisible);
            int changes = 0; service.GameViewportHandlesVisibleChanged += _ => changes++;
            service.SetGameViewportHandlesVisible(true);
            Assert.True(new SettingsService(path).Current.GameViewportHandlesVisible);
            service.SetGameViewportHandlesVisible(false);
            Assert.False(new SettingsService(path).Current.GameViewportHandlesVisible);
            Assert.Equal(2, changes);
        }
        finally { foreach (string file in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(path) + "*")) File.Delete(file); }
    }

    [Fact]
    public async Task TransportDistinguishesTimeoutFromExplicitCancellationAndCanRetry()
    {
        using var host = new GmRequestHost(new HttpClient(new SlowHandler()));
        using var timeout = JsonDocument.Parse(await host.ExecuteRequestAsync("deadline", "{\"url\":\"https://passport.vivo.com.cn/slow\",\"timeout\":10}"));
        Assert.Equal("timeout", timeout.RootElement.GetProperty("kind").GetString());
        var pending = host.ExecuteRequestAsync("cancel", "{\"url\":\"https://open.weixin.qq.com/slow\",\"timeout\":65000}");
        await Task.Delay(15); host.AbortRequest("cancel");
        using var cancelled = JsonDocument.Parse(await pending);
        Assert.Equal("abort", cancelled.RootElement.GetProperty("kind").GetString());
        using var retry = JsonDocument.Parse(await host.ExecuteRequestAsync("cancel", "{\"url\":\"https://open.weixin.qq.com/ok\",\"timeout\":65000}"));
        Assert.Equal("load", retry.RootElement.GetProperty("kind").GetString());
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath == "/slow") await Task.Delay(60000, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") };
        }
    }

    [Fact]
    public void ChannelBundleExactlyMatchesPackagedSourceAndTrialMarkerIsStrict()
    {
        string root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src-csharp", "Jinnangdai.Resources", "LoginBridge"))) root = Directory.GetParent(root)!.FullName;
        string resources = Path.Combine(root, "src-csharp", "Jinnangdai.Resources");
        Assert.Equal(File.ReadAllText(Path.Combine(resources, "Payload", "unified-login.user.js")), LoginBridgeBundle.Assemble(Path.Combine(resources, "LoginBridge")));
        string directory = Path.Combine(Path.GetTempPath(), "jnd-marker-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            Assert.Null(ClientLaunchContext.ReadTrialFlavor(directory));
            File.WriteAllText(Path.Combine(directory, "trial-flavor.txt"), "B\n"); Assert.Equal("B", ClientLaunchContext.ReadTrialFlavor(directory));
            File.WriteAllText(Path.Combine(directory, "trial-flavor.txt"), "production"); Assert.Throws<InvalidDataException>(() => ClientLaunchContext.ReadTrialFlavor(directory));
        }
        finally { Directory.Delete(directory, true); }
    }
}
