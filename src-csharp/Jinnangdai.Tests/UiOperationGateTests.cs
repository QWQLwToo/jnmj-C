using Jinnangdai.Common.Presentation;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class UiOperationGateTests
{
    [Fact]
    public void OnlyOneOfTwentyConcurrentCommandsCanOwnTheOperation()
    {
        var gate = new UiOperationGate();
        var leases = new IDisposable?[20];
        Parallel.For(0, leases.Length, i => leases[i] = gate.TryBegin("install-" + i));
        var owner = Assert.Single(leases.OfType<IDisposable>());
        Assert.NotNull(gate.ActiveAction);
        owner.Dispose();
        Assert.Null(gate.ActiveAction);
        using var retry = gate.TryBegin("retry");
        Assert.NotNull(retry);
    }
    [Fact]
    public void LateCompletionCannotReleaseANewerOperation()
    {
        var gate = new UiOperationGate();
        var previous = gate.TryBegin("first")!;
        previous.Dispose();
        using var current = gate.TryBegin("second");
        previous.Dispose();
        Assert.Equal("second", gate.ActiveAction);
        Assert.Null(gate.TryBegin("overlap"));
    }
    [Fact]
    public void FailureReleasesTheOperationForRetry()
    {
        var gate = new UiOperationGate();
        Assert.Throws<IOException>((Action)(() => { using var lease = gate.TryBegin("download"); throw new IOException("fixture"); }));
        using var retry = gate.TryBegin("retry");
        Assert.NotNull(retry);
    }
}
