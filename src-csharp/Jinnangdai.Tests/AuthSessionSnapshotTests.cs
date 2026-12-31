using System.Text.Json;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class AuthSessionSnapshotTests
{
    [Theory]
    [InlineData("qq")]
    [InlineData("wx")]
    [InlineData("steam")]
    [InlineData("oppo")]
    [InlineData("vivo")]
    [InlineData("huawei")]
    [InlineData("honor")]
    [InlineData("xiaomi")]
    [InlineData("bilibili")]
    public void WorkingSnapshotDoesNotShowLoginCopyForAnyProvider(string provider)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(new {
            schemaVersion = 1, generation = 4, providerId = provider, phase = "working", stage = "authorize",
            canCancel = true, canRetry = false, message = "untrusted provider text"
        }));

        Assert.True(AuthSessionSnapshot.TryParse(document.RootElement, out var snapshot));
        Assert.Equal(string.Empty, snapshot!.Message);
        Assert.DoesNotContain("正在登录", snapshot.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("idle", "")]
    [InlineData("working", "")]
    [InlineData("ready", "登录成功")]
    [InlineData("failed", "登录未完成，请重试")]
    public void SnapshotDiscardsSecretsAndUsesStaticPhaseMessage(string phase, string expected)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(new {
            schemaVersion = 1, generation = 4, providerId = "steam", phase, stage = "steam_auth", progress = 99,
            canCancel = true, canRetry = false, message = "fixture-private-account", qr = "fixture-private-qr", token = "fixture-private-token"
        }));
        Assert.True(AuthSessionSnapshot.TryParse(document.RootElement, out var snapshot));
        Assert.Equal(expected, snapshot!.Message); Assert.Null(snapshot.Progress);
        Assert.DoesNotContain("fixture-private", JsonSerializer.Serialize(snapshot));
    }

    [Theory]
    [InlineData("{\"schemaVersion\":2,\"generation\":1}")]
    [InlineData("{\"schemaVersion\":1,\"generation\":-1}")]
    [InlineData("{\"schemaVersion\":1,\"generation\":1,\"providerId\":\"unknown\",\"phase\":\"idle\",\"stage\":\"\"}")]
    [InlineData("{\"schemaVersion\":1,\"generation\":1,\"phase\":\"failed\",\"stage\":\"https://private.test\"}")]
    public void UnknownVersionsProvidersAndUnsafeStagesAreRejected(string json)
    {
        using var document = JsonDocument.Parse(json);
        Assert.False(AuthSessionSnapshot.TryParse(document.RootElement, out _));
    }
}
