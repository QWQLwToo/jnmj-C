namespace Jinnangdai.Common.Models;

public class ClosedTabRecord
{
    public int Slot { get; set; }
    public string EntryId { get; set; } = "guanfu";
    public string? Provider { get; set; }
    public string Nick { get; set; } = string.Empty;
    public long ClosedAt { get; set; }
}
