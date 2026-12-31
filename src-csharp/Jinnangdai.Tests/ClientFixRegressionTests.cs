using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Jinnangdai.Core;
using Jinnangdai.Core.Plugins;
using Jinnangdai.Core.Security;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class ClientFixRegressionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-six-fixes-" + Guid.NewGuid().ToString("N"));
    public ClientFixRegressionTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);

    [Theory]
    [InlineData("{}", false)]
    [InlineData("{\"PermClipboard\":false}", false)]
    [InlineData("{\"PermClipboard\":true}", true)]
    public void ClipboardMissingFieldDefaultsDeniedAndExplicitChoiceSurvives(string json, bool expected)
    {
        string path = Path.Combine(_root, "settings.json");
        File.WriteAllText(path, json);
        var settings = new SettingsService(path);
        Assert.Equal(expected, settings.Current.PermClipboard);
        settings.Save();
        Assert.Equal(expected, new SettingsService(path).Current.PermClipboard);
    }

    [Fact]
    public void ClipboardFreshInstallDefaultsOnAndCanBeTurnedOff()
    {
        string path = Path.Combine(_root, "settings.json");
        var settings = new SettingsService(path);
        Assert.False(settings.Current.PermClipboard);
        settings.Update(s => s.PermClipboard = false);
        Assert.False(new SettingsService(path).Current.PermClipboard);
    }

    [Theory]
    [InlineData("--debug", true)]
    [InlineData("--DEBUG", true)]
    [InlineData("--Debug", true)]
    [InlineData("debug", false)]
    [InlineData("--debug=true", false)]
    [InlineData("x--debug", false)]
    [InlineData(" --debug", false)]
    public void DebugIsAnIndependentCaseInsensitiveProcessArgument(string argument, bool expected) =>
        Assert.Equal(expected, LaunchOptions.IsDebug(new[] { "Jinnangdai.exe", argument }));

    [Fact]
    public void DebugDoesNotPersistAcrossLaunches()
    {
        Assert.True(LaunchOptions.IsDebug(new[] { "--debug" }));
        Assert.False(LaunchOptions.IsDebug(Array.Empty<string>()));
    }

    [Fact]
    public void CredentialReadFailureRemainsVisibleAndDoesNotDiscardPendingSave()
    {
        string path = Path.Combine(_root, "vault-is-a-directory");
        Directory.CreateDirectory(path);
        var store = new CredentialStore(path);
        Assert.NotNull(store.LastPersistenceError);
        store.List("4399");
        Assert.NotNull(store.LastPersistenceError);
        Assert.False(store.Set("4399", "pending", "secret"));
        Assert.True(store.HasPendingChanges);
        Assert.False(store.RetryPending());
        Assert.True(Directory.Exists(path));
    }

    [Fact]
    public async Task StaleStoreInstancesMergeConcurrentOperationsInsteadOfSnapshots()
    {
        string path = Path.Combine(_root, "vault.json");
        var stores = Enumerable.Range(0, 10).Select(_ => new CredentialStore(path)).ToArray();
        var results = await Task.WhenAll(stores.Select((s, i) => Task.Run(() => s.Set("4399", "account" + i, "secret" + i))));
        Assert.All(results, saved => Assert.True(saved));
        var reopened = new CredentialStore(path);
        Assert.Equal(10, reopened.List("4399").Count);
        Assert.True(stores[0].Remove("4399", "account1"));
        Assert.True(stores[1].Set("guanfu", "other", "other-password"));
        Assert.Equal(9, reopened.List("4399").Count);
        Assert.Equal("other-password", reopened.Get("guanfu")!.Password);
        Assert.Empty(Directory.GetFiles(_root, "*.tmp"));
    }

    [Theory]
    [InlineData("{invalid")]
    [InlineData("{}")]
    [InlineData("{\"Entries\":null}")]
    public void InvalidVaultWithoutBackupCannotBeOverwrittenAsEmpty(string invalid)
    {
        string path = Path.Combine(_root, "vault.json");
        File.WriteAllText(path, invalid);
        var store = new CredentialStore(path);
        Assert.NotNull(store.LastPersistenceError);
        Assert.False(store.Set("4399", "pending", "secret"));
        Assert.True(store.HasPendingChanges);
        Assert.Equal(invalid, File.ReadAllText(path));
        Assert.Equal("secret", store.Get("4399")!.Password);
        Assert.Equal("changed", store.Compare("4399", "pending", "secret"));
        Assert.False(store.TryClear());
        Assert.Equal(invalid, File.ReadAllText(path));
    }

    [Fact]
    public void CorruptPrimaryRecoversValidBackupAndPreservesOriginalBytes()
    {
        string path = Path.Combine(_root, "vault.json");
        var store = new CredentialStore(path);
        Assert.True(store.Set("4399", "first", "secret"));
        Assert.True(store.Set("4399", "second", "other"));
        File.WriteAllText(path, "broken-primary");
        var recovered = new CredentialStore(path);
        Assert.Equal("secret", recovered.Get("4399")!.Password);
        Assert.NotNull(recovered.RecoveryNotice);
        Assert.Equal("broken-primary", File.ReadAllText(Assert.Single(Directory.GetFiles(_root, "*.corrupt.*"))));
        Assert.True(recovered.Set("guanfu", "new", "new-secret"));
        Assert.Equal("secret", new CredentialStore(path).Get("4399")!.Password);
    }

    [Fact]
    public void FailedDeleteKeepsPendingMutationAndCanRetryAfterStorageRecovery()
    {
        string path = Path.Combine(_root, "vault.json");
        var store = new CredentialStore(path);
        Assert.True(store.Set("4399", "test", "secret"));
        string valid = File.ReadAllText(path);
        File.WriteAllText(path, "corrupt");
        Assert.False(store.Remove("4399", "test"));
        Assert.True(store.HasPendingChanges);
        File.WriteAllText(path, valid);
        Assert.True(store.RetryPending());
        Assert.False(store.HasPendingChanges);
        Assert.Empty(new CredentialStore(path).List("4399"));
    }

    [Fact]
    public void FailedLegacyMigrationCannotBecomeAnEmptyVaultAndCanRetry()
    {
        string legacy = Path.Combine(_root, "credentials.json");
        string path = Path.Combine(_root, "vault.json");
        File.WriteAllText(legacy, "broken-legacy");
        var store = new CredentialStore(path, legacy);
        Assert.NotNull(store.LastPersistenceError);
        Assert.False(store.Set("4399", "pending", "secret"));
        Assert.False(File.Exists(path));
        Assert.Equal("broken-legacy", File.ReadAllText(legacy));
        File.WriteAllText(legacy, "{\"Schema\":2,\"Entries\":{\"guanfu\":[{\"Account\":\"old\",\"PasswordEnc\":\"\"}]}}");
        Assert.True(store.RetryPending());
        Assert.NotNull(store.RecoveryNotice);
        Assert.Equal("old", store.Get("guanfu")!.Account);
        Assert.Equal("secret", store.Get("4399")!.Password);
        Assert.True(File.Exists(legacy));
    }

    [Fact]
    public void UndecryptablePasswordIsReportedWithoutErasingCiphertext()
    {
        string path = Path.Combine(_root, "vault.json");
        const string json = "{\"Schema\":2,\"Entries\":{\"4399\":[{\"Account\":\"test\",\"PasswordEnc\":\"not-dpapi\"}]}}";
        File.WriteAllText(path, json);
        var store = new CredentialStore(path);
        Assert.Equal("", store.Get("4399")!.Password);
        Assert.NotNull(store.LastReadError);
        store.List("guanfu");
        Assert.NotNull(store.LastReadError);
        Assert.Equal(json, File.ReadAllText(path));
    }

    [Theory]
    [InlineData("plain.js", "plain")]
    [InlineData("PLAIN.JS", "PLAIN")]
    [InlineData("demo.user.js", "demo.user")]
    public async Task PlainJavaScriptUsesFilenameAndHasNoExtraGmPermissions(string filename, string expectedName)
    {
        string path = Path.Combine(_root, filename);
        File.WriteAllText(path, "window.userScriptRuns=true;");
        var store = new PluginStore(Path.Combine(_root, "plugins"));
        var result = await store.InstallAsync(path);
        Assert.Equal(expectedName, result.meta.Name);
        Assert.Equal("1.0.0", result.meta.Version);
        Assert.False(result.meta.Gm);
        Assert.Empty(result.meta.Connect);
        Assert.Single(store.GetStartupRecords());
    }

    [Theory]
    [InlineData("// ==UserScript==\n// @name Bad\n")]
    [InlineData("// ==UserScript==\n// @version 1.0.0\n// ==/UserScript==")]
    [InlineData("// ==/UserScript==\nwindow.bad=true;")]
    public async Task InvalidUserscriptHeaderDoesNotReplaceExistingScript(string invalid)
    {
        string path = Path.Combine(_root, "sample.js");
        var store = new PluginStore(Path.Combine(_root, "plugins"));
        File.WriteAllText(path, "window.valid=true;");
        await store.InstallAsync(path);
        File.WriteAllText(path, invalid);
        await Assert.ThrowsAsync<FormatException>(() => store.InstallAsync(path));
        Assert.Equal("window.valid=true;", store.GetStartupRecords()["sample"].Code);
    }
}
