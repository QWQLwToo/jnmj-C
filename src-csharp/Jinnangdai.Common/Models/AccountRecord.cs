using System;

namespace Jinnangdai.Common.Models;

public class AccountRecord
{
    public string Account { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public long LastUsedAt { get; set; }
    public string Nick { get; set; } = string.Empty;
    public string Uid { get; set; } = string.Empty;
}
