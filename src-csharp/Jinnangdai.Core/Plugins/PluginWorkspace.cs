using System.Collections.Concurrent;
using Jinnangdai.Common.Diagnostics;

namespace Jinnangdai.Core.Plugins;

public sealed record PluginRunState(string Id, string Version, string State, string Error = "", string[]? Commands = null);
public sealed record PluginPage(string Id, string Title, bool Active, Dictionary<string, PluginRunState> Plugins);
public sealed record PluginPageCommand(string PageId, string Action, string PluginId = "", string Argument = "");

// Application-owned page registry. No game objects or credentials are retained here.
public sealed class PluginWorkspace
{
    public static PluginWorkspace Current { get; } = new();
    private readonly ConcurrentDictionary<string, PluginPage> _pages = new();
    public event Action? Changed;
    public event Action<PluginPageCommand>? Command;
    public PluginPage[] Pages => _pages.Values.OrderBy(p => p.Title).ToArray();
    public void Register(string id, string title, bool active)
    {
        while (true)
        {
            if (!_pages.TryGetValue(id, out var old)) { if (_pages.TryAdd(id, new PluginPage(id, title, active, new()))) break; continue; }
            if (old.Title == title && old.Active == active) return;
            if (_pages.TryUpdate(id, old with { Title = title, Active = active }, old)) break;
        }
        Changed?.Invoke();
    }
    public void Reset(string id)
    {
        while (_pages.TryGetValue(id, out var page))
        {
            if (page.Plugins.Count == 0) return;
            if (_pages.TryUpdate(id, page with { Plugins = new() }, page)) { Changed?.Invoke(); return; }
        }
    }
    public void Forget(string id) { if (_pages.TryRemove(id, out _)) Changed?.Invoke(); }
    public void Report(string id, PluginRunState state)
    {
        while (true)
        {
            if (!_pages.TryGetValue(id, out var page)) return;
            if (page.Plugins.TryGetValue(state.Id, out var previous) && previous.Version == state.Version && previous.State == state.State && previous.Error == state.Error &&
                (previous.Commands ?? Array.Empty<string>()).SequenceEqual(state.Commands ?? Array.Empty<string>())) return;
            var states = new Dictionary<string, PluginRunState>(page.Plugins) { [state.Id] = state };
            if (_pages.TryUpdate(id, page with { Plugins = states }, page)) break;
        }
        DiagnosticLog.Write("plugin-runtime", $"{state.Id} · {state.Version} · {state.State}" + (state.Error.Length == 0 ? "" : " · " + state.Error),
            level: state.Error.Length == 0 ? DiagnosticLevel.Info : DiagnosticLevel.Error);
        Changed?.Invoke();
    }
    public void Request(PluginPageCommand command) { if (_pages.ContainsKey(command.PageId)) Command?.Invoke(command); }
}
