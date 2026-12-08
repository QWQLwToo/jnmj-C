namespace Jinnangdai.Common.Runtime;

public static class ClientShutdown
{
    // The native shell supplies the dispatcher-aware cleanup; Core never waits
    // on the UI thread or terminates it before controllers have retired.
    public static Func<Task>? Handler { get; set; }
    public static Task RequestAsync() => Handler?.Invoke() ?? Task.CompletedTask;
}
