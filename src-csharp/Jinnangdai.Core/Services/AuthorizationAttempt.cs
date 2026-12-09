namespace Jinnangdai.Core.Services;

public sealed class AuthorizationAttempt(int slot, string provider, int request, ViewLifetimeContext.Stamp document) : IDisposable
{
    private static long _nextGeneration;
    public int Slot { get; } = slot;
    public string Provider { get; } = provider;
    public int Request { get; } = request;
    public long Generation { get; } = Interlocked.Increment(ref _nextGeneration);
    public ViewLifetimeContext.Stamp Document { get; } = document;
    public string ProfileName { get; } = $"auth-{slot}-{Guid.NewGuid():N}";
    private readonly CancellationTokenSource _cancellation = new();
    public CancellationToken Token => Cancelled ? new CancellationToken(true) : _cancellation.Token;
    public bool Cancelled { get; private set; }
    public bool Matches(int slot, string provider, int request, ViewLifetimeContext context) =>
        !Cancelled && slot == Slot && provider == Provider && request == Request && context.IsCurrent(Document);
    public void Dispose() { if (Cancelled) return; Cancelled = true; _cancellation.Cancel(); _cancellation.Dispose(); }
}
