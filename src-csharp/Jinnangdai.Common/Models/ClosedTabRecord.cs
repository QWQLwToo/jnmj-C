namespace Jinnangdai.Common.Models;

public class ClosedTabRecord
{
    public int Slot { get; set; }
    public int DisplaySlot { get; set; }
    public string? Account { get; set; }
    public string? UserId { get; set; }
    // null means a pre-1.0.4 record whose authentication has not been verified.
    public bool? HasConfirmedIdentity { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CanRestore => HasConfirmedIdentity != false || !string.IsNullOrWhiteSpace(Account);
    public string EntryId { get; set; } = "guanfu";
    public string? Provider { get; set; }
    public string Nick { get; set; } = string.Empty;
    public long ClosedAt { get; set; }
    public long ConfirmedAt { get; set; }
}
