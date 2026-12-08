using Jinnangdai.Common.Models;
using Jinnangdai.Core.Models;
using Jinnangdai.Core.Services;

namespace Jinnangdai.Core.Plugins;

// Capability follows the running binary, never the user-selected update feed.
public static class ShellMarketplacePlugin
{
    public const string Id = "shell-marketplace";
    public static bool IsAvailable(string version) => AppVersion.TryParse(version, out var parsed) && parsed.Channel == ReleaseChannel.Dev;
    public static bool IsEnabled(SettingsService settings) => IsAvailable(settings.ClientVersion) && settings.Current.ShellMarketplaceEnabled;
    public static bool SetEnabled(SettingsService settings, bool enabled)
    {
        if (enabled && !IsAvailable(settings.ClientVersion)) return false;
        settings.Update(s => s.ShellMarketplaceEnabled = enabled);
        return settings.LastPersistenceError == null;
    }
}
