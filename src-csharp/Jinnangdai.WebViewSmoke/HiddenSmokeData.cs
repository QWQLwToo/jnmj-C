using Jinnangdai.Common.Runtime;

internal static class HiddenSmokeData
{
    internal static void Configure(string work)
    {
        // ScriptInjector reads SettingsService.Instance as well as the profile.
        // Isolate that settings lookup before the singleton is first created.
        File.WriteAllText(Path.Combine(work, ".diagnostic-sandbox"), "hidden smoke fixture");
        string? previousRoot = Environment.GetEnvironmentVariable("JND_DATA_ROOT");
        string? previousInjection = Environment.GetEnvironmentVariable("JND_INJECTION");
        try
        {
            Environment.SetEnvironmentVariable("JND_DATA_ROOT", work);
            Environment.SetEnvironmentVariable("JND_INJECTION", "builtin");
            ClientLaunchContext.Configure(["--diagnostic-startup"]);
        }
        finally
        {
            Environment.SetEnvironmentVariable("JND_DATA_ROOT", previousRoot);
            Environment.SetEnvironmentVariable("JND_INJECTION", previousInjection);
        }
    }
}
