using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Jinnangdai.Core.Scripting;

public static class BackgroundBridgeScript
{
    private static readonly Lazy<string> Script = new(() =>
    {
        using var resource = typeof(BackgroundBridgeScript).Assembly.GetManifestResourceStream("Jinnangdai.Core.Scripting.BattleBackground.js")
            ?? throw new InvalidOperationException("背景桥接资源缺失。");
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd();
    });
    public static string Install => Script.Value;
    private sealed record RuntimePatch(string Old, string New);
    private static readonly Lazy<RuntimePatch[]> Patches = new(() =>
    {
        using var resource = typeof(BackgroundBridgeScript).Assembly.GetManifestResourceStream("Jinnangdai.Core.Scripting.BackgroundRuntimePatches.json")
            ?? throw new InvalidOperationException("背景选择器适配资源缺失。");
        return JsonSerializer.Deserialize<RuntimePatch[]>(resource)!;
    });
    internal const string BundledHash = "082795A5237A71999892CF961FBA1F761A410A5EE527FDE176C3A4E27976D26F";
    // Capture an existing controller proxy before the architecture seals. Do not
    // use development-only APIs or patch a future, unknown component contract.
    internal const string CaptureMarker = "snapshot:spRingcONfig})}(),window[a0AUDittraiL(679)]?.[a0AUDittraiL(6300)]?.(a0AUDittraiL(8505))";
    internal const string FrameOriginMarker = "function tEaMLEASE(bADGECOUNt){const sCRolLaNcHor=GaMmaTaBlE;";
    internal static bool SupportsHostBackgroundAdapter(string code)
    {
        string prepared = Prepare(code);
        return !string.Equals(prepared, code, StringComparison.Ordinal) &&
            prepared.Contains("window.__JND_HOST_BACKGROUND={architecture:a,state:a.stateFor('controller')}", StringComparison.Ordinal);
    }
    internal static string Prepare(string code)
    {
        if (!Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).Equals(BundledHash, StringComparison.Ordinal)) return code;
        if (code.IndexOf(CaptureMarker, StringComparison.Ordinal) != code.LastIndexOf(CaptureMarker, StringComparison.Ordinal) || !code.Contains(CaptureMarker, StringComparison.Ordinal)) return code;
        // Atomic adaptation: never leave only part of the selector contract patched.
        foreach (var patch in Patches.Value)
            if (code.IndexOf(patch.Old, StringComparison.Ordinal) < 0 || code.IndexOf(patch.Old, StringComparison.Ordinal) != code.LastIndexOf(patch.Old, StringComparison.Ordinal)) return code;
        if (code.IndexOf(FrameOriginMarker, StringComparison.Ordinal) < 0 || code.IndexOf(FrameOriginMarker, StringComparison.Ordinal) != code.LastIndexOf(FrameOriginMarker, StringComparison.Ordinal)) return code;
        foreach (var patch in Patches.Value) code = code.Replace(patch.Old, patch.New, StringComparison.Ordinal);
        string captured = "snapshot:spRingcONfig})}()," +
            "(function(){try{const a=window.__JND.__skinBattleBackgroundArchitecture;window.__JND_HOST_BACKGROUND={architecture:a,state:a.stateFor('controller')};}catch(_){}})()," +
            "window[a0AUDittraiL(679)]?.[a0AUDittraiL(6300)]?.(a0AUDittraiL(8505))";
        code = code.Replace(CaptureMarker, captured, StringComparison.Ordinal);
        // The native host authorizes the extra channel-shell origins. Retain the
        // runtime's source === window.top check and exact-fingerprint boundary.
        code = code.Replace(FrameOriginMarker, FrameOriginMarker +
            "if(window.__JND_HOST?.kind==='micro'&&window.__JND_HOST_FRAME_COORDINATOR?.allowsOrigin?.(bADGECOUNt))return true;", StringComparison.Ordinal);
        return code;
    }
}
