using Jinnangdai.Common.Diagnostics;
using System.Text.Json;

namespace Jinnangdai.Core.Scripting;

internal static class RuntimeCompatibilityPolicy
{
    private static readonly HashSet<string> Reported = new(StringComparer.Ordinal);
    // Exact contract from the bundled background architecture. Never replace
    // arbitrary FPS literals in a newer, unknown runtime.
    internal const string Contract = "DESIGN_WIDTH:876,DESIGN_HEIGHT:632,TARGET_FPS:60,FALLBACK_FPS:50,FPS_WINDOW_MS:3e3,SLOW_WINDOW_LIMIT:2";
    internal const string CompatibleContract = "DESIGN_WIDTH:876,DESIGN_HEIGHT:632,TARGET_FPS:60,FALLBACK_FPS:0,FPS_WINDOW_MS:3e3,SLOW_WINDOW_LIMIT:2";
    internal static bool SupportsHostBackgroundAdapter(JsonElement record)
    {
        try { return BackgroundBridgeScript.SupportsHostBackgroundAdapter(record.GetProperty("code").GetString() ?? ""); }
        catch { return false; }
    }
    internal static string Prepare(string code)
    {
        code = BackgroundBridgeScript.Prepare(code);
        if (BackgroundBridgeScript.IsPreparedV30(code) &&
            code.IndexOf(BackgroundBridgeScript.V30FrameContract, StringComparison.Ordinal) >= 0 &&
            code.IndexOf(BackgroundBridgeScript.V30FrameContract, StringComparison.Ordinal) == code.LastIndexOf(BackgroundBridgeScript.V30FrameContract, StringComparison.Ordinal))
            return code;
        int first = code.IndexOf(Contract, StringComparison.Ordinal);
        if (first < 0 || code.IndexOf(Contract, first + Contract.Length, StringComparison.Ordinal) >= 0)
        {
            if (!code.Contains(CompatibleContract, StringComparison.Ordinal))
            {
                string fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(code)));
                bool report;
                lock (Reported) { if (Reported.Count >= 32) Reported.Clear(); report = Reported.Add(fingerprint); }
                if (report) DiagnosticLog.Write("background-contract", "Unknown/nonunique background contract; original runtime retained; sha256=" + fingerprint);
            }
            return code;
        }
        return code[..first] + CompatibleContract + code[(first + Contract.Length)..];
    }
}
