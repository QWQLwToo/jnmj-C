using System.Text.Json;
using Jinnangdai.Core.Security;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class CredentialVerificationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jnd-verified-vault-" + Guid.NewGuid().ToString("N"));
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
    public CredentialVerificationTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, true);
    private CredentialStore Store => new(Path.Combine(_root, "vault.json"));
    [Fact]
    public void SubmissionCannotEnterVaultBeforeGameIdentityAndVerifiesOnce()
    {
        var store = Store;
        using var candidate = CredentialLoginCandidate.Password("4399", null, 1, 2, 3, _now, "account", "password")!;
        Assert.False(File.Exists(Path.Combine(_root, "vault.json"))); Assert.Empty(store.ListSummaries("4399", true));
        Assert.False(candidate.TryVerify(store, "4399", null, 1, 2, 3, _now, "portal-name", "", out _));
        Assert.True(candidate.TryVerify(store, "4399", null, 1, 2, 4, _now, "game-name", "game-uid", out string? account));
        Assert.Equal("account", account); Assert.Equal("game-name", Assert.Single(new CredentialStore(Path.Combine(_root, "vault.json")).ListSummaries("4399", true)).Nick);
        Assert.Equal("password", store.Get("4399", "account", false)!.Password);
        Assert.False(candidate.TryVerify(store, "4399", null, 1, 2, 5, _now, "other", "game-uid", out _));
    }
    [Theory]
    [InlineData("guanfu", null, 1, 2, 4, 0)]
    [InlineData("4399", "qq", 1, 2, 4, 0)]
    [InlineData("4399", null, 9, 2, 4, 0)]
    [InlineData("4399", null, 1, 9, 4, 0)]
    [InlineData("4399", null, 1, 2, 3, 0)]
    [InlineData("4399", null, 1, 2, 4, 10)]
    public void WrongChannelViewAttemptOldDocumentAndExpiredCandidatesCannotSave(string entry, string? provider, int view, int flow, int document, int minutes)
    {
        var store = Store;
        using var candidate = CredentialLoginCandidate.Password("4399", null, 1, 2, 3, _now, "account", "failed-password")!;
        Assert.False(candidate.TryVerify(store, entry, provider, view, flow, document, _now.AddMinutes(minutes), "nickname", "uid", out _));
        Assert.False(store.Contains("4399", "account"));
    }
    [Fact]
    public void FailedAttemptAndConflictingUidNeverReplaceVerifiedPassword()
    {
        var store = Store; store.Set("4399", "account", "valid-password", "known-name", "uid1", verified: true);
        using var candidate = CredentialLoginCandidate.Password("4399", null, 1, 2, 3, _now, "account", "failed-password")!;
        Assert.False(candidate.TryVerify(store, "4399", null, 1, 2, 4, _now, "wrong-name", "uid2", out _));
        candidate.Dispose(); Assert.False(candidate.TryVerify(store, "4399", null, 1, 2, 4, _now, "known-name", "uid1", out _));
        Assert.Equal("valid-password", store.Get("4399", "account", false)!.Password);
        Assert.Equal("known-name", Assert.Single(store.ListSummaries("4399", true)).Nick);
    }
    [Fact]
    public void LegacyNickAndUidAreHiddenUntilReverifiedAndCiphertextSurvives()
    {
        var store = Store; store.Set("4399", "legacy", "legacy-secret", "old-name", "uid1", verified: true);
        string path = Path.Combine(_root, "vault.json"), json = File.ReadAllText(path).Replace("\"Schema\":3", "\"Schema\":2");
        File.WriteAllText(path, json); var reloaded = Store;
        Assert.Empty(reloaded.ListSummaries("4399", true)); Assert.True(reloaded.Contains("4399", "legacy"));
        Assert.Equal("legacy-secret", reloaded.Get("4399", "legacy", false)!.Password);
        Assert.True(reloaded.UpdateIdentity("4399", "legacy", "confirmed-game-name", "uid1"));
        Assert.Equal("confirmed-game-name", Assert.Single(Store.ListSummaries("4399", true)).Nick);
    }
    [Fact]
    public void AuthorizationWaitsForSameProviderGameAndNeverExposesTokenInSummaries()
    {
        var session = JsonSerializer.SerializeToElement(new { provider = "qq", account = "account", wegame = new { access_token = "private-token" } });
        Assert.Null(CredentialLoginCandidate.Authorization("guanfu", "wx", 1, 2, 3, _now, session));
        using var candidate = CredentialLoginCandidate.Authorization("guanfu", "qq", 1, 2, 3, _now, session)!;
        var store = Store; Assert.Empty(store.ListSummaries("guanfu", true));
        Assert.True(candidate.TryVerify(store, "guanfu", "qq", 1, 2, 4, _now, "game-name", "uid", out string? account));
        Assert.Equal("authorization:qq:account", account);
        Assert.DoesNotContain("private-token", JsonSerializer.Serialize(store.ListSummaries("guanfu", true)));
        Assert.DoesNotContain("private-token", File.ReadAllText(Path.Combine(_root, "vault.json")));
    }
}
