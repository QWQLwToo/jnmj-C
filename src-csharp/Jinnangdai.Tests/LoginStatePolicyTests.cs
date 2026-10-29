using System.Text.Json;
using Jinnangdai.Core.Scripting;
using Xunit;

namespace Jinnangdai.Tests;

public class LoginStatePolicyTests
{
    [Theory]
    [InlineData(2, 4, 4, "qq", "qq", true)]
    [InlineData(1, 4, 4, "qq", "qq", false)]
    [InlineData(2, 3, 4, "qq", "qq", false)]
    [InlineData(2, 4, 0, "qq", "qq", false)]
    [InlineData(2, 4, 4, "wx", "wx", false)]
    [InlineData(2, 4, 4, "qq", "wx", false)]
    public void OnlyCurrentSlotRequestAndProviderAreAccepted(int slot, int request, int started, string provider, string stateProvider, bool expected)
    {
        var message = JsonSerializer.SerializeToElement(new { slot, requestId = request, requestProvider = provider, state = new { provider = stateProvider, qr = "image" } });
        Assert.Equal(expected, LoginStatePolicy.TryGetCurrent(message, 2, 4, started, "qq", out _));
    }

    [Fact]
    public void ClonedQueuedMessageCanBeRecheckedAfterDocumentDisposalAndCancellation()
    {
        JsonElement copy;
        using (var doc = JsonDocument.Parse("{\"slot\":2,\"requestId\":4,\"requestProvider\":\"qq\",\"state\":{\"provider\":\"qq\",\"qr\":\"image\"}}")) copy = doc.RootElement.Clone();
        Assert.True(LoginStatePolicy.TryGetCurrent(copy, 2, 4, 4, "qq", out var state));
        Assert.Equal("image", state.GetProperty("qr").GetString());
        Assert.False(LoginStatePolicy.TryGetCurrent(copy, 2, 5, 0, null, out _));
    }
}
