namespace Jinnangdai.Core.Services;

// Managed state is authoritative after Destroyed. Never probe a dead COM frame
// to decide whether a late callback may use it.
internal sealed class FrameLifetimeContext
{
    private readonly ViewLifetimeContext _owner;
    private readonly ViewLifetimeContext.Stamp _view;
    private long _document;
    private readonly long _parentDocument;
    private CancellationTokenSource _cancellation = new();
    internal CancellationToken DocumentToken => _cancellation.Token;
    internal FrameLifetimeContext? Parent { get; }
    internal bool Destroyed { get; private set; }
    internal bool Retired { get; private set; }
    internal bool IsCurrent => !Retired && !Destroyed && _owner.IsCurrent(_view) && (Parent?.IsCurrentDocument(_parentDocument) ?? true);
    internal bool CanDetach => !Destroyed && (Parent == null || Parent.CanDetach && Parent.Capture() == _parentDocument);
    internal FrameLifetimeContext(ViewLifetimeContext owner, FrameLifetimeContext? parent)
    { _owner = owner; _view = owner.Capture(); Parent = parent; _parentDocument = parent?.Capture() ?? 0; }
    internal long Capture() => _document;
    internal bool IsCurrentDocument(long document) => IsCurrent && document == _document;
    internal void BeginDocument()
    {
        _document++;
        _cancellation.Cancel(); _cancellation.Dispose(); _cancellation = new();
    }
    internal void Retire()
    {
        if (Retired) return;
        Retired = true; _document++;
        _cancellation.Cancel();
    }
    internal void Destroy() { Destroyed = true; Retire(); }
    internal bool IsDescendantOf(FrameLifetimeContext parent)
        => ReferenceEquals(this, parent) || Parent?.IsDescendantOf(parent) == true;
}

internal sealed class FrameLifetimeRegistry<T> where T : class
{
    private readonly Dictionary<T, FrameLifetimeContext> _frames = new(ReferenceEqualityComparer.Instance);
    internal int Count => _frames.Count;
    internal FrameLifetimeContext Register(T frame, ViewLifetimeContext owner, T? parent = null)
    {
        var context = new FrameLifetimeContext(owner, parent == null ? null : _frames.GetValueOrDefault(parent));
        _frames.Add(frame, context);
        return context;
    }
    internal FrameLifetimeContext? Find(T frame) => _frames.GetValueOrDefault(frame);
    internal bool IsCurrent(T frame) => Find(frame)?.IsCurrent == true;
    internal IEnumerable<T> Destroy(T frame)
    {
        if (!_frames.TryGetValue(frame, out var parent)) return [];
        var owned = _frames.Where(p => p.Value.IsDescendantOf(parent)).ToArray();
        foreach (var item in owned) { item.Value.Destroy(); _frames.Remove(item.Key); }
        return owned.Select(p => p.Key).ToArray();
    }
    internal void RetireAll() { foreach (var context in _frames.Values) context.Retire(); }
    internal void Remove(T frame) => _frames.Remove(frame);
}
