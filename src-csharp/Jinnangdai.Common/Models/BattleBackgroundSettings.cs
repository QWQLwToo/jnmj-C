namespace Jinnangdai.Common.Models;

// Availability and the shared game selection are separate. Old configurations
// have no Choice and keep the game's current background until the user selects.
public sealed record BattleBackgroundSettings(bool Enabled = false, string? AssetId = null, long Revision = 0,
    BattleBackgroundChoice? Choice = null);

public sealed record BattleBackgroundChoice(string Kind, int StaticItemId = 0, bool UseDynamic = true, int FormIndex = 0)
{
    public bool IsValid => Kind switch
    {
        "custom" or "random" => StaticItemId == 0 && FormIndex == 0,
        "official" => StaticItemId > 0 && FormIndex == 0,
        "skin" => StaticItemId > 0 && FormIndex is >= 0 and < 16,
        _ => false
    };
}
