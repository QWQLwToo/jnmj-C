using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class OfficialGitHubDownloadTests
{
    [Fact]
    public async Task RejectsLegacyMirrorBeforeSendingAnyRequest()
    {
        using var client = new HttpClient(new UnexpectedRequestHandler());
        var service = new GitHubUpdateService(client);
        await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAssetAsync(
            "https://gh-proxy.org/https://github.com/Clarrycy/jinnangmiaoji/releases/download/v1/fixture.zip",
            Path.GetTempPath()));
    }

    private sealed class UnexpectedRequestHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new InvalidOperationException("A request to the legacy mirror must never be sent.");
    }
}
