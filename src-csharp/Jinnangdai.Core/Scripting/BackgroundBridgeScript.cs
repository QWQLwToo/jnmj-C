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
    internal const string BundledHash = "28241E75C50F20962BFF06B3561A1FC70C590B04955D7B46EB327A5B9924FEB0";
    internal const string LegacyBundledHash = "082795A5237A71999892CF961FBA1F761A410A5EE527FDE176C3A4E27976D26F";
    internal const string V30FrameContract = "DESIGN_WIDTH:876,DESIGN_HEIGHT:632,TARGET_FPS:60,FALLBACK_FPS:24,FPS_WINDOW_MS:3e3,SLOW_WINDOW_LIMIT:3";
    private const string V30VersionMarker = "// jinnangdai-runtime-version: 1.8.0";
    private const string HostArchitectureMarker = "window.__JND_HOST_BACKGROUND={architecture:a,state:a.stateFor('controller')}";
    // v1.8.0/v30 exposes a sealed architecture. Capture its controller proxy
    // between architecture construction and the contract module callback.
    internal const string CaptureMarker = "snapshot:rEPLAyheaD})}(),window[a0aTlAsSLIcE(18625)]?.[a0aTlAsSLIcE(709)]?.(a0aTlAsSLIcE(20796))";
    // v1.7.3/v29 compatibility for cached runtimes still below the update.
    private const string LegacyCaptureMarker = "snapshot:spRingcONfig})}(),window[a0AUDittraiL(679)]?.[a0AUDittraiL(6300)]?.(a0AUDittraiL(8505))";
    internal const string FrameOriginMarker = "function tEaMLEASE(bADGECOUNt){const sCRolLaNcHor=GaMmaTaBlE;";
    // The v30 selector also calls these functions inside its own module. Wrapping
    // the exported team alone misses native search, renderer and click callbacks.
    private static readonly RuntimePatch[] V30SelectorPatches =
    [
        new("function KeyFRaMEsEt(themeSTOrE){const sCroLLaNCHor=FiltERcHAIn;",
            "function KeyFRaMEsEt(themeSTOrE){const sCroLLaNCHor=FiltERcHAIn;if(window.__JND_HOST?.kind==='micro'&&window.__JND_HOST_FRAME_COORDINATOR?.allowsOrigin?.(themeSTOrE))return true;"),
        new("let sPRiteSheEt=audittRaiL(kEYfraMesEt,qUOtawAtcH);",
            "let sPRiteSheEt=audittRaiL(kEYfraMesEt,qUOtawAtcH);sPRiteSheEt=window.__JND_HOST_BACKGROUND?.projectV30Items?.(sPRiteSheEt,sESsioNkeEp)||sPRiteSheEt;"),
        new("const rEPlayHeaD=aTLassLicE=>!0===aTLassLicE?.[AUDITTraiL]?",
            "const rEPlayHeaD=aTLassLicE=>aTLassLicE?.__jndHostBackground?'host:'+aTLassLicE.__jndHostKey:!0===aTLassLicE?.[AUDITTraiL]?"),
        new("dIScarDzoNe=>dIScarDzoNe?.[AUDITTraiL])[TaLlYshEET(13895)];const sAMpleGatE=qUOtawAtcH?sPRiteSheEt[TaLlYshEET(4154)](sOCketWarDen=>sOCketWarDen?.[AUDITTraiL])",
            "dIScarDzoNe=>dIScarDzoNe?.[AUDITTraiL]&&!dIScarDzoNe.__jndHostBackground)[TaLlYshEET(13895)];const sAMpleGatE=qUOtawAtcH?sPRiteSheEt[TaLlYshEET(4154)](sOCketWarDen=>sOCketWarDen?.[AUDITTraiL]&&!sOCketWarDen.__jndHostBackground)"),
        new("let mEShbuCkeT=DiscarDzoNe(sPRiteSheEt,bACkofFgaTe);",
            "let mEShbuCkeT=window.__JND_HOST_BACKGROUND?.v30SelectedIndex?.(sPRiteSheEt)??DiscarDzoNe(sPRiteSheEt,bACkofFgaTe);"),
        new("if(!BEZierNodE)return;!MIGratIonStep&&(JUDGEStacK(),vertexBufFer());",
            "if(!BEZierNodE)return;if(window.__JND_HOST_BACKGROUND?.selectItem?.(SHAderHinT,REPlayHeaD,BEZierNodE))return;window.__JND_HOST_BACKGROUND?.beforeNativeSelection?.(BEZierNodE);!MIGratIonStep&&(JUDGEStacK(),vertexBufFer());"),
        new("const MeShBucKET=SpRiTesHEEt,ThEmesTorE=ClIpreGioN[0];if(!ThEmesTorE?.[AUDITTraiL])",
            "const MeShBucKET=SpRiTesHEEt,ThEmesTorE=ClIpreGioN[0];if(window.__JND_HOST_BACKGROUND?.renderItem?.(TeXturEreF,ThEmesTorE))return;if(!ThEmesTorE?.[AUDITTraiL])")
    ];
    internal static bool SupportsHostBackgroundAdapter(string code)
    {
        string prepared = Prepare(code);
        return !string.Equals(prepared, code, StringComparison.Ordinal) &&
            prepared.Contains(HostArchitectureMarker, StringComparison.Ordinal);
    }
    internal static bool IsPreparedV30(string code) =>
        code.StartsWith(V30VersionMarker, StringComparison.Ordinal) &&
        code.Contains(HostArchitectureMarker, StringComparison.Ordinal);
    internal static string Prepare(string code)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
        if (hash.Equals(BundledHash, StringComparison.Ordinal)) return PrepareV30(code);
        if (!hash.Equals(LegacyBundledHash, StringComparison.Ordinal)) return code;
        return PrepareV29(code);
    }

    private static string PrepareV30(string code)
    {
        if (!code.StartsWith(V30VersionMarker, StringComparison.Ordinal) ||
            code.IndexOf(CaptureMarker, StringComparison.Ordinal) < 0 ||
            code.IndexOf(CaptureMarker, StringComparison.Ordinal) != code.LastIndexOf(CaptureMarker, StringComparison.Ordinal)) return code;
        foreach (var patch in V30SelectorPatches)
            if (!code.Contains(patch.Old, StringComparison.Ordinal) ||
                code.IndexOf(patch.Old, StringComparison.Ordinal) != code.LastIndexOf(patch.Old, StringComparison.Ordinal)) return code;
        foreach (var patch in V30SelectorPatches) code = code.Replace(patch.Old, patch.New, StringComparison.Ordinal);
        string captured = "snapshot:rEPLAyheaD})}()," +
            "(function(){try{const a=window.__JND.__skinBattleBackgroundArchitecture;window.__JND_HOST_BACKGROUND={architecture:a,state:a.stateFor('controller')};}catch(_){}})()," +
            "window[a0aTlAsSLIcE(18625)]?.[a0aTlAsSLIcE(709)]?.(a0aTlAsSLIcE(20796))";
        return code.Replace(CaptureMarker, captured, StringComparison.Ordinal);
    }

    private static string PrepareV29(string code)
    {
        if (code.IndexOf(LegacyCaptureMarker, StringComparison.Ordinal) != code.LastIndexOf(LegacyCaptureMarker, StringComparison.Ordinal) || !code.Contains(LegacyCaptureMarker, StringComparison.Ordinal)) return code;
        // Atomic adaptation: never leave only part of the selector contract patched.
        foreach (var patch in Patches.Value)
            if (code.IndexOf(patch.Old, StringComparison.Ordinal) < 0 || code.IndexOf(patch.Old, StringComparison.Ordinal) != code.LastIndexOf(patch.Old, StringComparison.Ordinal)) return code;
        if (code.IndexOf(FrameOriginMarker, StringComparison.Ordinal) < 0 || code.IndexOf(FrameOriginMarker, StringComparison.Ordinal) != code.LastIndexOf(FrameOriginMarker, StringComparison.Ordinal)) return code;
        foreach (var patch in Patches.Value) code = code.Replace(patch.Old, patch.New, StringComparison.Ordinal);
        string captured = "snapshot:spRingcONfig})}()," +
            "(function(){try{const a=window.__JND.__skinBattleBackgroundArchitecture;window.__JND_HOST_BACKGROUND={architecture:a,state:a.stateFor('controller')};}catch(_){}})()," +
            "window[a0AUDittraiL(679)]?.[a0AUDittraiL(6300)]?.(a0AUDittraiL(8505))";
        code = code.Replace(LegacyCaptureMarker, captured, StringComparison.Ordinal);
        // The native host authorizes the extra channel-shell origins. Retain the
        // runtime's source === window.top check and exact-fingerprint boundary.
        code = code.Replace(FrameOriginMarker, FrameOriginMarker +
            "if(window.__JND_HOST?.kind==='micro'&&window.__JND_HOST_FRAME_COORDINATOR?.allowsOrigin?.(bADGECOUNt))return true;", StringComparison.Ordinal);
        return code;
    }
}
