using Jinnangdai.Common.Diagnostics;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class DiagnosticFileSinkTests
{
    private sealed class StoppedDispatcherContext : SynchronizationContext
    {
        private int _postCount;
        public int PostCount => Volatile.Read(ref _postCount);

        public override void Post(SendOrPostCallback callback, object? state)
        {
            // A shut-down dispatcher never pumps its queue.
            Interlocked.Increment(ref _postCount);
        }
    }

    [Fact]
    public async Task CompleteAsyncDoesNotRequireStoppedDispatcherToPostContinuation()
    {
        var worker = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sink = new DiagnosticFileSink(worker.Task);
        var stoppedContext = new StoppedDispatcherContext();
        var started = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);

        var dispatcherThread = new Thread(() =>
        {
            SynchronizationContext? previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(stoppedContext);
            try { started.TrySetResult(sink.CompleteAsync(TimeSpan.FromSeconds(2))); }
            catch (Exception error) { started.TrySetException(error); }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }) { IsBackground = true };
        dispatcherThread.Start();

        Task completion = await started.Task.WaitAsync(TimeSpan.FromSeconds(1));
        worker.SetResult();
        Task finished = await Task.WhenAny(completion, Task.Delay(TimeSpan.FromSeconds(1)));

        Assert.Same(completion, finished);
        await completion;
        Assert.Equal(0, stoppedContext.PostCount);
    }
}
