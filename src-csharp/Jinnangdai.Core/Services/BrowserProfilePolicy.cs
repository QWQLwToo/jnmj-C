namespace Jinnangdai.Core.Services;

public sealed class BrowserProfilePolicy
{
    // Keep application heartbeat timers running after Chromium's five-minute
    // intensive throttling threshold. Hidden animation/paint throttling stays on.
    public const string OnlineBrowserArguments = "--disable-background-timer-throttling";
    private readonly string _root;
    public BrowserProfilePolicy(string? root = null) => _root = root ?? Jinnangdai.Common.Runtime.ClientLaunchContext.Current.DataRoot;
    public string UserDataFolder => Path.Combine(_root, "browser-profiles");
    public static string ProfileName(int slot) => slot > 0 ? $"slot-{slot}" : throw new ArgumentOutOfRangeException(nameof(slot));
    public const string LoginProfileName = "login-sheet";
    public bool HasLegacyData(int slot)
    {
        _ = ProfileName(slot);
        return Directory.Exists(Path.Combine(_root, "containers", $"slot_{slot}"));
    }

    // A marker records acknowledgement, never moves or opens Chromium databases.
    public bool TryAcknowledgeLegacyTransition(int slot)
    {
        _ = ProfileName(slot);
        if (!HasLegacyData(slot)) return false;
        Directory.CreateDirectory(UserDataFolder);
        try
        {
            using var marker = new FileStream(Path.Combine(UserDataFolder, $"slot-{slot}.transition"), FileMode.CreateNew);
            return true;
        }
        catch (IOException) { return false; }
    }
}
