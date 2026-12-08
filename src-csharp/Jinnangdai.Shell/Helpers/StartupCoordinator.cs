using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Shell.Views;

namespace Jinnangdai.Shell.Helpers;

internal sealed class StartupCoordinator
{
    private readonly List<(string Id, string Label, Func<Task> Prepare)> _steps = [];

    internal void Add(string id, string label, Func<Task> prepare) => _steps.Add((id, label, prepare));

    internal async Task RunAsync(StartupSplash splash, CancellationToken cancellation)
    {
        for (int index = 0; index < _steps.Count; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            var step = _steps[index];
            splash.ShowStage(step.Label, index, _steps.Count);
            DiagnosticLog.Write("startup-stage", step.Id);
            await step.Prepare().WaitAsync(TimeSpan.FromSeconds(30), cancellation);
        }
        splash.ShowStage("启动完成", _steps.Count, _steps.Count);
    }
}
