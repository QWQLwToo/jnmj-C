using System.Text.Json;
using Jinnangdai.Shell.Helpers;
using Xunit;

namespace Jinnangdai.Tests;

public class AuthSessionProjectionTests
{
    private static JsonElement Envelope(int request = 3, int document = 5, long generation = 8, string provider = "qq", string phase = "working") =>
        JsonSerializer.SerializeToElement(new { slot = 2, requestScope = "login", requestId = request, requestProvider = provider, documentGeneration = document,
            session = new { schemaVersion = 1, generation, providerId = provider, phase, stage = "authorize", canCancel = true,
                canRetry = false, message = "untrusted page prose and secret", token = "not projected" } });

    [Fact] public void ProjectsOnlyValidatedStaticSummary()
    {
        var gate = new AuthSessionProjection();
        Assert.True(gate.TryAccept(Envelope(), 2, 3, "qq", 5));
        Assert.Equal("正在登录", gate.Current(3, "qq", 5)!.Message);
        Assert.Null(gate.Current(3, "qq", 5)!.Progress);
    }

    [Theory]
    [InlineData(0, 5, "qq")]
    [InlineData(4, 5, "qq")]
    [InlineData(3, 6, "qq")]
    [InlineData(3, 5, "wx")]
    public void RejectsRetiredIdentity(int request, int document, string provider) =>
        Assert.False(new AuthSessionProjection().TryAccept(Envelope(), 2, request, provider, document));

    [Fact] public void LatestGenerationWinsWithinRequest()
    {
        var gate = new AuthSessionProjection();
        Assert.True(gate.TryAccept(Envelope(), 2, 3, "qq", 5));
        Assert.False(gate.TryAccept(Envelope(generation: 7, phase: "ready"), 2, 3, "qq", 5));
        Assert.Equal("working", gate.Snapshot!.Phase);
        Assert.True(gate.TryAccept(Envelope(request: 4, generation: 0), 2, 4, "qq", 5));
        Assert.Null(gate.Current(0, null, 5));
        Assert.Null(gate.Current(3, "qq", 5));
    }

    [Fact] public void RejectsWrongSlotAndInvalidPayload()
    {
        var gate = new AuthSessionProjection();
        Assert.False(gate.TryAccept(Envelope(), 1, 3, "qq", 5));
        Assert.False(gate.TryAccept(Envelope(phase: "password=secret"), 2, 3, "qq", 5));
    }

    [Fact] public void RequestScopeCannotCrossWebAndQr()
    {
        var gate = new AuthSessionProjection();
        Assert.False(gate.TryAccept(Envelope(), 2, 3, "qq", 5, "web"));
        Assert.True(gate.TryAccept(Envelope(), 2, 3, "qq", 5));
        Assert.Null(gate.Current(3, "qq", 5, "web"));
    }
}
