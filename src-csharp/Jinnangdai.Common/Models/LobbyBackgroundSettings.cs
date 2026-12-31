namespace Jinnangdai.Common.Models;

// Shell-owned and independent of the battle selector and its plugin.
public sealed record LobbyBackgroundSettings(bool Enabled = false, string? AssetId = null, long Revision = 0);
