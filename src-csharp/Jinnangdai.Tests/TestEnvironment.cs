using System.Runtime.CompilerServices;
using Jinnangdai.Common.Runtime;

namespace Jinnangdai.Tests;

internal static class TestEnvironment
{
    // Core services now emit real diagnostic output. Keep all default stores/logs in a disposable test root.
    [ModuleInitializer]
    internal static void Initialize()
    {
        string? previous = Environment.GetEnvironmentVariable("JND_DATA_ROOT");
        string root = Path.Combine(Path.GetTempPath(), "jnd-tests-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("JND_DATA_ROOT", root);
        try { ClientLaunchContext.Configure([]); }
        finally { Environment.SetEnvironmentVariable("JND_DATA_ROOT", previous); }
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(root, true); } catch { } };
    }
}
