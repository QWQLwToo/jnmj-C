using System.Text.Json;
using Jinnangdai.Common.Models;

namespace Jinnangdai.Core.Services;

public sealed record SettingsPersistenceState(string Phase, DateTimeOffset? SavedAt, string[] ChangedFields, string? Error = null)
{
    // Describe setting names only. Never put values, identities or credentials in the status journal.
    internal static string[] DetectChanges(ShellSettings? previous, ShellSettings current)
    {
        using var before = JsonDocument.Parse(JsonSerializer.Serialize(previous ?? new ShellSettings()));
        using var after = JsonDocument.Parse(JsonSerializer.Serialize(current));
        return after.RootElement.EnumerateObject().Where(p => p.Name is not
            ("WindowBounds" or "NextSlot" or "ClosedTabs" or "LastSessionTabs" or "LastSelectedSlot" or "LastSettingsSection") &&
            (!before.RootElement.TryGetProperty(p.Name, out var old) || old.GetRawText() != p.Value.GetRawText())).Select(p => p.Name).ToArray();
    }
}
