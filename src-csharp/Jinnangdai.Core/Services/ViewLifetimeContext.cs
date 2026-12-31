namespace Jinnangdai.Core.Services;

// All mutations run on the owning UI dispatcher. Async work takes a stamp
// before yielding and verifies it again before touching a native controller.
public sealed class ViewLifetimeContext
{
    private long _view = 1, _document;
    public bool Closed { get; private set; }
    public bool ExternalScriptsSuppressed { get; private set; }
    public SemaphoreSlim Operations { get; } = new(1, 1);
    public readonly record struct Stamp(long View, long Document);
    public Stamp Capture() => new(_view, _document);
    public bool IsCurrent(Stamp stamp, bool document = true) => !Closed && stamp.View == _view && (!document || stamp.Document == _document);
    public void BeginDocument() => _document++;
    public void ReplaceView() { _view++; _document++; }
    public void SuppressExternalScripts(bool suppress) => ExternalScriptsSuppressed = suppress;
    public bool TryClose() { if (Closed) return false; Closed = true; ReplaceView(); return true; }
}
