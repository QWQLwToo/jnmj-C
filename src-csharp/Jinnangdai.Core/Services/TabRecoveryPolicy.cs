namespace Jinnangdai.Core.Services;

public enum PageFailureAction { Ignore, Wait, Reload, Recreate, ObserveGpu }

public sealed class TabRecoveryPolicy
{
    public static PageFailureAction Classify(string kind) => kind switch
    {
        "RenderProcessUnresponsive" => PageFailureAction.Wait,
        "BrowserProcessExited" => PageFailureAction.Recreate,
        "GpuProcessExited" => PageFailureAction.ObserveGpu,
        "RenderProcessExited" or "FrameRenderProcessExited" => PageFailureAction.Reload,
        _ => PageFailureAction.Ignore
    };
    private readonly Queue<DateTimeOffset> _attempts = new();
    public bool InProgress { get; private set; }
    public bool TryBegin(DateTimeOffset now, out TimeSpan delay)
    {
        delay = default;
        while (_attempts.TryPeek(out var time) && now - time >= TimeSpan.FromMinutes(5)) _attempts.Dequeue();
        if (InProgress || _attempts.Count >= 2) return false;
        _attempts.Enqueue(now);
        InProgress = true;
        delay = TimeSpan.FromSeconds(_attempts.Count == 1 ? 1 : 3);
        return true;
    }
    public void Complete() => InProgress = false;
    public void Reset() { _attempts.Clear(); InProgress = false; }
}
