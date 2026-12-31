using System;

namespace Jinnangdai.Common.Models;

public record ChannelEntry(
    string Id,
    string Label,
    string EntryUrl,
    bool Verified,
    string? HostChannel = null,
    bool AppNavigation = false
);
