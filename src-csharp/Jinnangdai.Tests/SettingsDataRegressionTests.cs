using System.Net;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class SettingsDataRegressionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-settings-data-" + Guid.NewGuid().ToString("N"));
    private BuiltInPluginUpdateService Updates() => new(new HttpClient(new NoNetwork()),
        new RuntimePayloadStore(Path.Combine(_root, "runtime")), new BuiltInPluginPayloadStore(Path.Combine(_root, "builtins")));

    [Fact]
    public void CurrentPageVersionSummaryDoesNotMixOtherAccountsOrStagedVersions()
    {
        var service = Updates();
        service.RegisterDocument("root", "page-1", 1, "主页面");
        service.RegisterDocument("channel", "page-1", 1, "渠道子页面");
        service.RegisterDocument("other", "page-2", 2, "iframe");
        service.ReportRuntimeVersion("root", "daxiaochao", "1.20.0");
        service.ReportRuntimeVersion("channel", "jinnangdai", "1.7.3");
        service.ReportRuntimeVersion("other", "jinnangdai", "9.9.9");
        string text = service.DescribeRunningVersions("V1.0.3", "page-1");
        string current = text.Split("全部在线卡槽")[0];
        Assert.Contains("客户端：V1.0.3", current);
        Assert.Contains("小抄：1.20.0", current);
        Assert.Contains("锦囊袋：1.7.3", current);
        Assert.DoesNotContain("9.9.9", current);
        Assert.Contains("9.9.9（2）", text);
    }

    [Fact]
    public void ClosingChannelRemovesOnlyItsReports()
    {
        var service = Updates();
        service.RegisterDocument("root", "page", 3, "主页面");
        service.RegisterDocument("child", "page", 3, "渠道子页面");
        service.ReportRuntimeVersion("root", "daxiaochao", "1.20.0");
        service.ReportRuntimeVersion("child", "jinnangdai", "1.7.3");
        service.ForgetDocument("child");
        Assert.False(service.ReportRuntimeVersion("child", "jinnangdai", "9.0.0"));
        Assert.Single(service.GetRunningSnapshots());
        Assert.Contains("小抄：1.20.0", service.DescribeRunningVersions("V1.0.3", "page"));
        Assert.Empty(service.GetRunningVersions("jinnangdai"));
    }

    [Fact]
    public void InitializingDocumentsAreVisibleAndNeverPresentedAsRunningBundledVersion()
    {
        var service = Updates();
        Assert.Contains("未选择游戏标签", service.DescribeRunningVersions("V1.0.3", null));
        Assert.Contains("尚未进入游戏", service.DescribeRunningVersions("V1.0.3", "page"));
        service.RegisterDocument("pending", "page", 1, "iframe");
        Assert.Contains("初始化中", service.DescribeRunningVersions("V1.0.3", "page"));
        Assert.Empty(Assert.Single(service.GetRunningSnapshots()).Versions);
    }

    [Fact]
    public void SameVersionInSeveralDocumentsIsGroupedByDistinctSlot()
    {
        var service = Updates();
        foreach (var (token, slot) in new[] { ("a", 1), ("b", 1), ("c", 2) })
        {
            service.RegisterDocument(token, "page-" + slot, slot, "iframe");
            service.ReportRuntimeVersion(token, "daxiaochao", "1.20.0");
        }
        string summary = service.DescribeRunningVersions("V1.0.3", "page-1");
        Assert.Contains("全部在线卡槽（2）", summary);
        Assert.Contains("1.20.0（1、2）", summary);
    }

    [Fact]
    public void SnapshotsAreCopiesAndDocumentRemovalNotifiesObservers()
    {
        var service = Updates();
        int changes = 0;
        service.StateChanged += () => changes++;
        service.RegisterDocument("a", "page", 4, "iframe");
        var before = Assert.Single(service.GetRunningSnapshots());
        service.ReportRuntimeVersion("a", "jinnangdai", "1.7.3");
        Assert.Empty(before.Versions);
        Assert.Equal("page", before.PageId);
        Assert.Equal(4, before.Slot);
        service.ReportRuntimeVersion("a", "jinnangdai", "1.7.3");
        service.ForgetDocument("a");
        service.ForgetDocument("a");
        Assert.Equal(3, changes);
    }

    [Fact]
    public void VaultChangeNotificationsExposeLatestNicknameAndCanBeReleased()
    {
        var store = new CredentialStore(Path.Combine(_root, "vault.json"));
        string? seen = null;
        int notifications = 0;
        void Changed() { notifications++; seen = store.ListSummaries("guanfu").FirstOrDefault()?.Nick; }
        store.Changed += Changed;
        Assert.True(store.Set("guanfu", "account", "secret"));
        Assert.True(store.UpdateIdentity("guanfu", "account", "玩家昵称", "42"));
        Assert.Equal("玩家昵称", seen);
        Assert.Equal(2, notifications);
        Assert.True(store.UpdateIdentity("guanfu", "account", "玩家昵称", "42"));
        Assert.Equal(2, notifications);
        store.Changed -= Changed;
        store.Remove("guanfu", "account");
        Assert.Equal(2, notifications);
    }

    [Theory]
    [InlineData("", "42")]
    [InlineData("   ", "42")]
    [InlineData("昵称", "")]
    [InlineData("其他账号", "99")]
    public void InvalidIdentityDoesNotEraseOrCrossAccounts(string nick, string uid)
    {
        var store = new CredentialStore(Path.Combine(_root, "vault.json"));
        store.Set("guanfu", "account", "secret", "原昵称", "42");
        Assert.False(store.UpdateIdentity("guanfu", "account", nick, uid));
        Assert.Equal("原昵称", Assert.Single(store.ListSummaries("guanfu")).Nick);
        Assert.Equal("secret", store.Get("guanfu", "account")!.Password);
        Assert.False(store.UpdateIdentity("4399", "account", "其他渠道", "42"));
        Assert.Empty(store.ListSummaries("4399"));
    }

    [Fact]
    public void DuplicateIdentityDoesNotClaimPersistenceAfterADiskFailure()
    {
        string path = Path.Combine(_root, "vault.json");
        var store = new CredentialStore(path);
        Assert.True(store.Set("guanfu", "account", "secret"));
        File.Move(path, path + ".held");
        Directory.CreateDirectory(path);
        Assert.False(store.UpdateIdentity("guanfu", "account", "昵称", "42"));
        Assert.False(store.UpdateIdentity("guanfu", "account", "昵称", "42"));
        Assert.True(store.HasPendingChanges);
        Directory.Delete(path);
        File.Move(path + ".held", path);
        Assert.True(store.RetryPending());
        Assert.Equal("昵称", Assert.Single(new CredentialStore(path).ListSummaries("guanfu")).Nick);
    }

    [Fact]
    public void AccountListSnapshotContainsEveryChannelAndDoesNotChangeAfterAWrite()
    {
        var store = new CredentialStore(Path.Combine(_root, "vault.json"));
        store.Set("guanfu", "account", "secret", "官服昵称", "42");
        store.Set("4399", "account", "other-secret", "渠道昵称", "43");
        var snapshot = store.ListAllSummaries();
        Assert.Equal(2, snapshot.Count);
        Assert.Equal("官服昵称", Assert.Single(snapshot["guanfu"]).Nick);
        Assert.Equal("渠道昵称", Assert.Single(snapshot["4399"]).Nick);
        store.UpdateIdentity("guanfu", "account", "新昵称", "42");
        Assert.Equal("官服昵称", Assert.Single(snapshot["guanfu"]).Nick);
        Assert.Equal("新昵称", Assert.Single(store.ListAllSummaries()["guanfu"]).Nick);
        Assert.DoesNotContain("secret", System.Text.Json.JsonSerializer.Serialize(snapshot));
    }

    [Fact]
    public async Task CancelledPluginInstallDoesNotCreateAnInstalledRecord()
    {
        using var client = new HttpClient(new WaitForCancellation());
        var store = new PluginStore(Path.Combine(_root, "plugins"), client);
        using var cancellation = new CancellationTokenSource();
        var install = store.InstallAsync("https://example.com/test.user.js", cancellationToken: cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => install);
        Assert.Empty(store.ListSummaries());
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "plugins"), "*.tmp"));
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private sealed class WaitForCancellation : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
