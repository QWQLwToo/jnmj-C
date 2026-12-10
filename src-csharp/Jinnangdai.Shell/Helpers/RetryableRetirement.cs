namespace Jinnangdai.Shell.Helpers;

/// <summary>
/// Runs ordered cleanup steps and preserves completed progress when a step fails.
/// A later RunAsync call retries the failed step without repeating completed work.
/// </summary>
internal sealed class RetryableRetirement
{
    private readonly Func<Task>[] _steps;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _completedSteps;

    internal RetryableRetirement(object identity, params Func<Task>[] steps)
    {
        Identity = identity ?? throw new ArgumentNullException(nameof(identity));
        _steps = steps ?? throw new ArgumentNullException(nameof(steps));
    }

    internal object Identity { get; }
    internal int CompletedSteps => Volatile.Read(ref _completedSteps);

    internal async Task RunAsync()
    {
        await _gate.WaitAsync();
        try
        {
            while (_completedSteps < _steps.Length)
            {
                await _steps[_completedSteps]().ConfigureAwait(true);
                _completedSteps++;
            }
        }
        finally { _gate.Release(); }
    }
}
