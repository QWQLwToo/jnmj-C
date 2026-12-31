using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jinnangdai.Core.Scripting;
using Jinnangdai.Core.Services;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class NetworkResilienceTests
{
    private sealed class SequenceHandler(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        internal int Calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            int call = Interlocked.Increment(ref Calls);
            HttpStatusCode status = statuses[Math.Min(call - 1, statuses.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(status) { RequestMessage = request });
        }
    }

    [Fact]
    public void TwoTransientFailuresEnterDegradedModeAndSuccessRecovers()
    {
        var controller = new NetworkResilienceController();
        controller.ObserveFailure("example.test", "Timeout");
        Assert.Equal(NetworkResiliencePhase.Normal, controller.Snapshot.Phase);
        controller.ObserveFailure("example.test", "ConnectionReset");
        Assert.Equal(NetworkResiliencePhase.Degraded, controller.Snapshot.Phase);
        Assert.True(controller.ShouldRetry("GET"));
        Assert.False(controller.ShouldRetry("POST"));

        controller.ObserveSuccess("example.test");
        Assert.Equal(NetworkResiliencePhase.Degraded, controller.Snapshot.Phase);
        controller.ObserveSuccess("example.test");
        Assert.Equal(NetworkResiliencePhase.Degraded, controller.Snapshot.Phase);
        controller.ObserveSuccess("example.test");
        Assert.Equal(NetworkResiliencePhase.Normal, controller.Snapshot.Phase);
    }

    [Fact]
    public void RetryStatusClassificationCoversTransientResponsesOnly()
    {
        Assert.True(NetworkResilienceController.IsTransientStatus(HttpStatusCode.RequestTimeout));
        Assert.True(NetworkResilienceController.IsTransientStatus(HttpStatusCode.TooManyRequests));
        Assert.True(NetworkResilienceController.IsTransientStatus(HttpStatusCode.BadGateway));
        Assert.False(NetworkResilienceController.IsTransientStatus(HttpStatusCode.BadRequest));
        Assert.False(NetworkResilienceController.IsTransientStatus(HttpStatusCode.Unauthorized));
    }

    [Fact]
    public void DisablingAutomaticModeClearsPendingFailuresAndRecoveryState()
    {
        var controller = new NetworkResilienceController();
        controller.ObserveFailure("example.test", "Timeout");
        controller.ObserveFailure("example.test", "Timeout");
        controller.SetEnabled(false);

        Assert.Equal(NetworkResiliencePhase.Normal, controller.Snapshot.Phase);
        Assert.False(controller.ShouldRetry("GET"));
        controller.SetEnabled(true);
        Assert.False(controller.ShouldRetry("GET"));
    }

    [Fact]
    public async Task DegradedGetRetriesTransientResponseAndKeepsTheOverallRequest()
    {
        var resilience = new NetworkResilienceController();
        resilience.ObserveFailure("web.sanguosha.com", "Timeout");
        resilience.ObserveFailure("web.sanguosha.com", "ConnectionReset");
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        using var host = new GmRequestHost(new HttpClient(handler), DirectedTransport.Shared, resilience);

        using var result = System.Text.Json.JsonDocument.Parse(await host.ExecuteRequestAsync("retry-get",
            "{\"method\":\"GET\",\"url\":\"https://web.sanguosha.com/test\",\"timeout\":5000}"));

        Assert.Equal(2, handler.Calls);
        Assert.Equal(200, result.RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task DegradedPostDoesNotReplaySideEffects()
    {
        var resilience = new NetworkResilienceController();
        resilience.ObserveFailure("web.sanguosha.com", "Timeout");
        resilience.ObserveFailure("web.sanguosha.com", "ConnectionReset");
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        using var host = new GmRequestHost(new HttpClient(handler), DirectedTransport.Shared, resilience);

        using var result = System.Text.Json.JsonDocument.Parse(await host.ExecuteRequestAsync("retry-post",
            "{\"method\":\"POST\",\"url\":\"https://web.sanguosha.com/test\",\"data\":\"value\",\"timeout\":5000}"));

        Assert.Equal(1, handler.Calls);
        Assert.Equal(503, result.RootElement.GetProperty("status").GetInt32());
    }
}
