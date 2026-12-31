using System.Text.Json;
using System.Text.RegularExpressions;
using Jinnangdai.Common.Diagnostics;
using Jinnangdai.Common.Storage;

namespace Jinnangdai.Core.Scripting;

// A staged download is never evidence of a successful WebView initialization.
// State belongs to the verified bytes, not a version claimed by the page.
internal sealed class ComponentActivation(string directory)
{
    private sealed record Receipt(string Hash, string Version, string Phase);
    private readonly DurableJsonFile<Receipt> _file = new(Path.Combine(directory, "activation.json"), Parse);
    private static Receipt Parse(string json)
    {
        var value = JsonSerializer.Deserialize<Receipt>(json);
        if (value is null || value.Hash is null || !Regex.IsMatch(value.Hash, "^[0-9a-fA-F]{64}$") ||
            string.IsNullOrWhiteSpace(value.Version) || value.Phase is not ("pending" or "ready" or "failed"))
            throw new InvalidDataException("组件初始化记录无效，原文件已保留");
        return value;
    }
    // The downloader and each injector have separate store instances.
    private Receipt Read() => _file.Read(() => new("", "", "legacy"));

    public string Fingerprint => $"{Read().Phase}:{Read().Hash}";
    public bool Rejected(string hash) => Read().Phase == "failed" && Read().Hash.Equals(hash, StringComparison.OrdinalIgnoreCase);
    public bool KnownGood(string hash) => Read() is { Phase: "legacy" } ||
        Read() is { Phase: "ready" } previous && previous.Hash.Equals(hash, StringComparison.OrdinalIgnoreCase);

    public void Stage(string hash, string version)
    {
        if (Read().Hash.Equals(hash, StringComparison.OrdinalIgnoreCase)) return;
        Write(new(hash, version, "pending"));
    }

    public bool Complete(string hash, string version, bool ok)
    {
        var current = Read();
        if (current.Phase != "pending" || current.Version != version ||
            !current.Hash.Equals(hash, StringComparison.OrdinalIgnoreCase)) return false;
        Write(current with { Phase = ok ? "ready" : "failed" });
        DiagnosticLog.Write("component-activation", $"version={version}; sha256={hash}; ready={ok}",
            level: ok ? DiagnosticLevel.Success : DiagnosticLevel.Warning);
        return true;
    }

    private void Write(Receipt next)
    {
        _file.Write(next);
    }
}
