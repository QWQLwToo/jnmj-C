namespace Jinnangdai.Shell.Helpers;

internal static class WindowCloseFinalization
{
    internal static bool CanAcceptRequest(bool closeRequested, bool cleanupAlreadyRun, bool nativeCloseReady)
        // Cleanup is deliberately not a terminal state: a failed retirement must be retryable.
        => !closeRequested && !nativeCloseReady;

    internal static async Task RunAsync(Func<Task> ensureRetirement, Func<Task> finalize)
    {
        await ensureRetirement();
        await finalize();
    }
}
