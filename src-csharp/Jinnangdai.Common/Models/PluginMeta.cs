using System;
using System.Collections.Generic;

namespace Jinnangdai.Common.Models;

public class PluginMeta
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public string Source { get; set; } = string.Empty;
    public string UpdateUrl { get; set; } = string.Empty;
    public long UpdatedAt { get; set; }
    public bool Enabled { get; set; } = true;
    public bool Builtin { get; set; } = false;
    public string Note { get; set; } = string.Empty;
    public bool Gm { get; set; } = false;
    public List<string> Match { get; set; } = new();
    public List<string> Connect { get; set; } = new();
    public string Code { get; set; } = string.Empty;
}
