using Jinnangdai.Core.Services;
using Jinnangdai.Shell.Helpers;
using Xunit;

namespace Jinnangdai.Tests;

public sealed class FrameLifetimeTests
{
    [Fact]
    public void DestroyedCallbackAbandonsNativeRemoversPermanently()
    {
        var subscriptions = new EventSubscriptions();
        int calls = 0;
        subscriptions.Add(() => calls++);
        subscriptions.Abandon(); subscriptions.Dispose(); subscriptions.Dispose();
        Assert.Equal(0, calls);
    }

    [Fact]
    public void LiveDetachIsIdempotentAndToleratesReentrantDispose()
    {
        var subscriptions = new EventSubscriptions();
        int calls = 0;
        subscriptions.Add(() => { calls++; subscriptions.Dispose(); });
        subscriptions.Add(() => calls++);
        subscriptions.Dispose(); subscriptions.Abandon(); subscriptions.Dispose();
        Assert.Equal(2, calls);
    }

    [Fact]
    public void DestroyingParentInvalidatesAndReleasesAllDescendants()
    {
        var view = new ViewLifetimeContext(); var frames = new FrameLifetimeRegistry<object>();
        var parent = new object(); var child = new object(); var other = new object();
        var a = frames.Register(parent, view); var b = frames.Register(child, view, parent); frames.Register(other, view);
        var stamp = b.Capture();
        Assert.Equal(2, frames.Destroy(parent).Count());
        Assert.False(a.CanDetach); Assert.False(b.CanDetach); Assert.False(b.IsCurrentDocument(stamp));
        Assert.Empty(frames.Destroy(parent)); Assert.Equal(1, frames.Count); Assert.True(frames.IsCurrent(other));
    }

    [Fact]
    public void DeepAncestryIsStackSafeAndRespectsDocumentChanges()
    {
        var view = new ViewLifetimeContext();
        var root = new FrameLifetimeContext(view, null);
        var leaf = root;
        for (int depth = 0; depth < 50_000; depth++) leaf = new FrameLifetimeContext(view, leaf);
        Assert.True(leaf.IsCurrent);
        Assert.True(leaf.CanDetach);
        Assert.True(leaf.IsDescendantOf(root));
        root.BeginDocument();
        Assert.False(leaf.IsCurrent);
        Assert.False(leaf.CanDetach);
    }

    [Fact]
    public void RegistrationRejectsUnknownAndSelfParents()
    {
        var view = new ViewLifetimeContext();
        var frames = new FrameLifetimeRegistry<object>();
        var frame = new object();
        Assert.Throws<ArgumentException>(() => frames.Register(frame, view, frame));
        Assert.Throws<KeyNotFoundException>(() => frames.Register(frame, view, new object()));
        Assert.Equal(0, frames.Count);
    }

    [Fact]
    public void DestroyingDeepFrameTreeIsLinearAndReleasesEveryFrame()
    {
        var view = new ViewLifetimeContext();
        var frames = new FrameLifetimeRegistry<object>();
        var root = new object();
        frames.Register(root, view);
        var leaf = root;
        for (int depth = 0; depth < 50_000; depth++)
        {
            var child = new object();
            frames.Register(child, view, leaf);
            leaf = child;
        }
        var independent = new object();
        frames.Register(independent, view);
        Assert.Equal(50_001, frames.Destroy(root).Count());
        Assert.Equal(1, frames.Count);
        Assert.True(frames.IsCurrent(independent));
    }

    [Fact]
    public void ParentNavigationInvalidatesNestedCallbacks()
    {
        var frames = new FrameLifetimeRegistry<object>(); var view = new ViewLifetimeContext();
        var parent = new object(); var child = new object();
        var a = frames.Register(parent, view); var b = frames.Register(child, view, parent);
        var stamp = b.Capture(); a.BeginDocument();
        Assert.True(a.IsCurrent); Assert.False(b.IsCurrentDocument(stamp));
        Assert.False(b.CanDetach);
    }

    [Fact]
    public void NavigationAndRepeatedDestructionCancelOnlyOwnedWork()
    {
        var view = new ViewLifetimeContext(); var context = new FrameLifetimeContext(view, null);
        var first = context.DocumentToken; context.BeginDocument();
        Assert.True(first.IsCancellationRequested); Assert.False(context.DocumentToken.IsCancellationRequested);
        var second = context.DocumentToken; context.Destroy(); context.Destroy();
        Assert.True(second.IsCancellationRequested);
    }

    [Theory]
    [InlineData("navigation")]
    [InlineData("replace")]
    [InlineData("close")]
    [InlineData("retire")]
    public void LateResultsCannotAccessRetiredFrames(string action)
    {
        var frames = new FrameLifetimeRegistry<object>(); var view = new ViewLifetimeContext(); var frame = new object();
        var context = frames.Register(frame, view); long stamp = context.Capture();
        if (action == "navigation") view.BeginDocument();
        else if (action == "replace") view.ReplaceView();
        else if (action == "close") view.TryClose();
        else frames.RetireAll();
        Assert.False(context.IsCurrentDocument(stamp));
        Assert.True(context.CanDetach); // A live frame can be detached outside its native callback.
        context.Destroy(); Assert.False(context.CanDetach);
    }
}
