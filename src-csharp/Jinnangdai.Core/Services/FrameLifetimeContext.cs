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
    internal CancellationToken DocumentToken => Retired ? new CancellationToken(true) : _cancellation.Token;
    internal FrameLifetimeContext? Parent { get; }
    internal HashSet<FrameLifetimeContext> Children { get; } = new(ReferenceEqualityComparer.Instance);
    internal bool Destroyed { get; private set; }
    internal bool Retired { get; private set; }
    internal bool IsCurrent => CheckAncestry(requireCurrent: true);
    internal bool CanDetach => CheckAncestry(requireCurrent: false);
    internal FrameLifetimeContext(ViewLifetimeContext owner, FrameLifetimeContext? parent)
    {
        _owner = owner; _view = owner.Capture(); Parent = parent; _parentDocument = parent?.Capture() ?? 0;
        parent?.Children.Add(this);
    }
    internal long Capture() => _document;
    internal bool IsCurrentDocument(long document) => document == _document && IsCurrent;
    private bool CheckAncestry(bool requireCurrent)
    {
        FrameLifetimeContext? frame = this, slow = this, fast = this;
        while (frame != null)
        {
            if (frame.Destroyed || requireCurrent && (frame.Retired || !frame._owner.IsCurrent(frame._view))) return false;
            if (frame.Parent is { } parent && parent._document != frame._parentDocument) return false;
            frame = frame.Parent;
            slow = slow?.Parent;
            fast = fast?.Parent?.Parent;
            if (slow != null && ReferenceEquals(slow, fast)) return false;
        }
        return true;
    }
    internal void BeginDocument()
    {
        if (Retired) return;
        _document++;
        using var previous = _cancellation;
        _cancellation = new();
        previous.Cancel();
    }
    internal void Retire()
    {
        if (Retired) return;
        Retired = true; _document++;
        using var cancellation = _cancellation;
        cancellation.Cancel();
    }
    internal void Destroy() { Destroyed = true; Retire(); }
    internal bool IsDescendantOf(FrameLifetimeContext parent)
    {
        FrameLifetimeContext? frame = this, slow = this, fast = this;
        while (frame != null)
        {
            if (ReferenceEquals(frame, parent)) return true;
            frame = frame.Parent;
            slow = slow?.Parent;
            fast = fast?.Parent?.Parent;
            if (slow != null && ReferenceEquals(slow, fast)) return false;
        }
        return false;
    }
}

internal sealed class FrameLifetimeRegistry<T> where T : class
{
    private readonly Dictionary<T, FrameLifetimeContext> _frames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<FrameLifetimeContext, T> _framesByContext = new(ReferenceEqualityComparer.Instance);
    internal int Count => _frames.Count;
    internal FrameLifetimeContext Register(T frame, ViewLifetimeContext owner, T? parent = null)
    {
        if (_frames.ContainsKey(frame)) throw new ArgumentException("The frame is already registered.", nameof(frame));
        if (ReferenceEquals(frame, parent)) throw new ArgumentException("A frame cannot be its own parent.", nameof(parent));
        FrameLifetimeContext? parentContext = parent == null ? null : _frames[parent];
        var context = new FrameLifetimeContext(owner, parentContext);
        _frames.Add(frame, context);
        _framesByContext.Add(context, frame);
        return context;
    }
    internal FrameLifetimeContext? Find(T frame) => _frames.GetValueOrDefault(frame);
    internal bool IsCurrent(T frame) => Find(frame)?.IsCurrent == true;
    internal IEnumerable<T> Destroy(T frame)
    {
        if (!_frames.TryGetValue(frame, out var parent)) return [];
        var owned = new List<(T Frame, FrameLifetimeContext Context)>();
        var visited = new HashSet<FrameLifetimeContext>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<FrameLifetimeContext>();
        pending.Push(parent);
        while (pending.TryPop(out var context))
        {
            if (!visited.Add(context)) continue;
            if (_framesByContext.TryGetValue(context, out var ownedFrame)) owned.Add((ownedFrame, context));
            foreach (var child in context.Children) pending.Push(child);
        }
        foreach (var item in owned)
        {
            item.Context.Destroy();
            item.Context.Parent?.Children.Remove(item.Context);
            item.Context.Children.Clear();
            _framesByContext.Remove(item.Context);
            _frames.Remove(item.Frame);
        }
        return owned.Select(item => item.Frame).ToArray();
    }
    internal void RetireAll() { foreach (var context in _frames.Values) context.Retire(); }
    internal void Remove(T frame)
    {
        if (!_frames.Remove(frame, out var context)) return;
        context.Parent?.Children.Remove(context);
        context.Children.Clear();
        _framesByContext.Remove(context);
    }
}
