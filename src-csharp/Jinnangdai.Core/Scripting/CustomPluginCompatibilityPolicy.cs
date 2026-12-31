using Jinnangdai.Common.Models;

namespace Jinnangdai.Core.Scripting;

public static class CustomPluginCompatibilityPolicy
{
    // 1.4.9's poll calls installNotifyHook(), which schedules a fresh poll, and
    // then schedules itself again. Before Sgs exists this doubles pending timers
    // every 250 ms. Adapt only this version and this exact implementation shape;
    // leave source files, unrelated scripts and page-global timers untouched.
    public static bool NeedsIdentityPollCoalescing(PluginMeta plugin) => plugin.Version == "1.4.9" &&
        plugin.Code.Contains("const installNotifyHook = () =>", StringComparison.Ordinal) &&
        plugin.Code.Contains("page.__SGS_GAME_IDENTITY_NOTIFY_TIMER__ = 0;", StringComparison.Ordinal) &&
        plugin.Code.Contains("if (installNotifyHook()) return;", StringComparison.Ordinal) &&
        plugin.Code.Contains("page.__SGS_GAME_IDENTITY_NOTIFY_TIMER__ = setTimeout(poll, 250);", StringComparison.Ordinal);
}
