using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Shell.Views;

namespace Jinnangdai.Shell.Helpers;

internal sealed class StartupCoordinator
{
    private readonly List<(string Id, string Label, Func<CancellationToken, Task> Prepare)> _steps = [];
    internal IReadOnlyList<string> Labels => _steps.Select(step => step.Label).ToArray();

    internal void Add(string id, string label, Func<CancellationToken, Task> prepare, params string[] dependencies)
    {
        if (string.IsNullOrWhiteSpace(id) || _steps.Any(step => step.Id == id)) throw new ArgumentException("Startup task ID must be unique.", nameof(id));
        if (dependencies.Any(dependency => !_steps.Any(step => step.Id == dependency))) throw new ArgumentException("Register dependencies before their consumers.", nameof(dependencies));
        _steps.Add((id, label, prepare));
    }

    internal async Task RunAsync(StartupSplash splash, CancellationToken cancellation)
    {
        for (int index = 0; index < _steps.Count; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            var step = _steps[index];
            splash.ShowStage(step.Label, index, _steps.Count);
            DiagnosticLog.Write("startup-stage", step.Id);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { await step.Prepare(deadline.Token).WaitAsync(deadline.Token); }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            { throw new TimeoutException("Startup task timed out: " + step.Id); }
            DiagnosticLog.Write("startup-ready", $"{step.Id}; elapsedMs={clock.ElapsedMilliseconds}");
        }
        splash.ShowStage("启动完成", _steps.Count, _steps.Count);
    }
}
