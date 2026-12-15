using System.Text.Json;
using System.Security.Cryptography;
using System.Text;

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
    internal const string BundledHash = "46D40A0E8852CD2C9586886DE7E6808612A6DB931EE11393A0C00C845AB30A9A";
    internal const string V30FrameContract = "DESIGN_WIDTH:876,DESIGN_HEIGHT:632,TARGET_FPS:60,FALLBACK_FPS:24,FPS_WINDOW_MS:3e3,SLOW_WINDOW_LIMIT:3";
    internal const string CaptureMarker = "snapshot:reTRYBuDgEt})}(),window[a0cooLdowNARm(28923)]?.[a0cooLdowNARm(15804)]?.(a0cooLdowNARm(18278))";
    internal const string HostArchitectureKey = "__skinBattleBackgroundArchitecture";
    private static readonly RuntimePatch[] SelectorPatches =
    [
        new("let clIprEGIoN=SeSSIoNKeEp(spRitEBAnK,scRolLPHaSe);",
            "let clIprEGIoN=SeSSIoNKeEp(spRitEBAnK,scRolLPHaSe);clIprEGIoN=window.__JND_HOST_BACKGROUND?.projectV30Items?.(clIprEGIoN,beZieRNOdE)||clIprEGIoN;"),
        new("const reTryBUDgEt=taLlySHEeT=>!0===taLlySHEeT?.[SpRINgCOnFig]?",
            "const reTryBUDgEt=taLlySHEeT=>taLlySHEeT?.__jndHostBackground?'host:'+taLlySHEeT.__jndHostKey:!0===taLlySHEeT?.[SpRINgCOnFig]?"),
        new("let stAckDEPtH=GAMMAtABlE(clIprEGIoN,glYphATLaS);",
            "let stAckDEPtH=window.__JND_HOST_BACKGROUND?.v30SelectedIndex?.(clIprEGIoN)??GAMMAtABlE(clIprEGIoN,glYphATLaS);"),
        new("prOtoFRAmE=>prOtoFRAmE?.[SpRINgCOnFig])[ReTRyBuDgeT(20524)];const deBufFMArK=scRolLPHaSe?clIprEGIoN[ReTRyBuDgeT(12665)](diAgbUNDlE=>diAgbUNDlE?.[SpRINgCOnFig])",
            "prOtoFRAmE=>prOtoFRAmE?.[SpRINgCOnFig]&&!prOtoFRAmE.__jndHostBackground)[ReTRyBuDgeT(20524)];const deBufFMArK=scRolLPHaSe?clIprEGIoN[ReTRyBuDgeT(12665)](diAgbUNDlE=>diAgbUNDlE?.[SpRINgCOnFig]&&!diAgbUNDlE.__jndHostBackground)"),
        new("if(!RePlaYTAiL)return;!ReTryBUDgEt&&(GaMMAtABlE(),vERTExBUfFer());",
            "if(!RePlaYTAiL)return;if(window.__JND_HOST_BACKGROUND?.selectItem?.(SeSsiONKeEp,CoNfiGVAuLt,RePlaYTAiL))return;window.__JND_HOST_BACKGROUND?.beforeNativeSelection?.(RePlaYTAiL);!ReTryBUDgEt&&(GaMMAtABlE(),vERTExBUfFer());"),
        new("function bADGEcOUnT(tOoltIPArM,dIscaRDZoNe){const viEWpOrTpaD=cHaRgEmEteR;",
            "function bADGEcOUnT(tOoltIPArM,dIscaRDZoNe){const viEWpOrTpaD=cHaRgEmEteR;if(window.__JND_HOST_BACKGROUND?.renderItem?.(tOoltIPArM,dIscaRDZoNe))return true;"),
        new("loadChoice:function(audITtRAiL=inpUTlATeNcy()){const migRAtIOnStep=damPInGRaTio(audITtRAiL);",
            "loadChoice:function(audITtRAiL=inpUTlATeNcy()){const hostChoice=window.__JND_HOST_BACKGROUND?.overrideChoice?.();if(hostChoice)return hostChoice;const migRAtIOnStep=damPInGRaTio(audITtRAiL);"),
        new("saved:JudGEsTAcK,choice:diaGBuNDlE,error:StaCKdEPtH}),JudGEsTAcK},normalizeScrollAnchor:",
            "saved:JudGEsTAcK,choice:diaGBuNDlE,error:StaCKdEPtH}),(window.__JND_HOST_BACKGROUND?.nativeChoiceSaved?.(proTOfRAmE,hovERsTAtE,JudGEsTAcK),JudGEsTAcK)},normalizeScrollAnchor:"),
        new("applySavedChoiceToRoom:async function(keYFRaMEsEt=FilTeRcHaiN(24563)){const mOtIoNcUrvE=FilTeRcHaiN;",
            "applySavedChoiceToRoom:async function(keYFRaMEsEt=FilTeRcHaiN(24563)){const mOtIoNcUrvE=FilTeRcHaiN;if(window.__JND_HOST_BACKGROUND?.interceptRoom?.())return false;"),
        new("function CONFIgVAuLt(HoVerSTAtE){const InPUtLaTenCy=cHaRgEmEteR;",
            "function CONFIgVAuLt(HoVerSTAtE){const InPUtLaTenCy=cHaRgEmEteR;if(window.__JND_HOST_BACKGROUND?.controls?.(HoVerSTAtE))return;"),
        new("function SPRINgCOnFig(KEyfrAMEsEt=CoNFIgVAuLt()){const eaSInGcUrvE=cHaRgEmEteR,",
            "function SPRINgCOnFig(KEyfrAMEsEt=CoNFIgVAuLt()){window.__JND_HOST_BACKGROUND?.controls?.(window.__JND_HOST_BACKGROUND?.state?.windowLease?.win);const eaSInGcUrvE=cHaRgEmEteR,")
    ];
    // v1.7.3/v29 compatibility for cached runtimes still below the update.
    private const string LegacyCaptureMarker = "snapshot:spRingcONfig})}(),window[a0AUDittraiL(679)]?.[a0AUDittraiL(6300)]?.(a0AUDittraiL(8505))";
    internal const string FrameOriginMarker = "function tEaMLEASE(bADGECOUNt){const sCRolLaNcHor=GaMmaTaBlE;";
    internal static bool SupportsHostBackgroundAdapter(string code)
    {
        if (HasSelectorHostContract(code) && SelectorPatches.All(patch => HasSingleContract(code, patch.Old) || HasSingleContract(code, patch.New))) return true;
        string prepared = Prepare(code);
        return !string.Equals(prepared, code, StringComparison.Ordinal);
    }
    internal static bool IsPreparedV30(string code) =>
        HasSelectorHostContract(code) && SelectorPatches.All(patch => HasSingleContract(code, patch.New));
    internal static string Prepare(string code)
    {
        if (IsPreparedV30(code)) return code;
        if (HasSelectorHostContract(code) && SelectorPatches.All(patch => HasSingleContract(code, patch.Old)))
        {
            foreach (var patch in SelectorPatches) code = code.Replace(patch.Old, patch.New, StringComparison.Ordinal);
            return code;
        }
        return PrepareV29(code);
    }

    private static string PrepareV29(string code)
    {
        if (!HasSingleContract(code, "DESIGN_WIDTH:876,DESIGN_HEIGHT:632,TARGET_FPS:60,FALLBACK_FPS:50,FPS_WINDOW_MS:3e3,SLOW_WINDOW_LIMIT:2")) return code;
        // Atomic adaptation: never leave only part of the selector contract patched.
        foreach (var patch in Patches.Value)
            if (code.IndexOf(patch.Old, StringComparison.Ordinal) < 0 || code.IndexOf(patch.Old, StringComparison.Ordinal) != code.LastIndexOf(patch.Old, StringComparison.Ordinal)) return code;
        if (code.IndexOf(FrameOriginMarker, StringComparison.Ordinal) < 0 || code.IndexOf(FrameOriginMarker, StringComparison.Ordinal) != code.LastIndexOf(FrameOriginMarker, StringComparison.Ordinal)) return code;
        foreach (var patch in Patches.Value) code = code.Replace(patch.Old, patch.New, StringComparison.Ordinal);
        // The native host authorizes the extra channel-shell origins. Retain the
        // runtime's source === window.top check and full-anchor contract.
        code = code.Replace(FrameOriginMarker, FrameOriginMarker +
            "if(window.__JND_HOST?.kind==='micro'&&window.__JND_HOST_FRAME_COORDINATOR?.allowsOrigin?.(bADGECOUNt))return true;", StringComparison.Ordinal);
        return code;
    }

    private static bool HasSingleContract(string code, string contract) =>
        code.IndexOf(contract, StringComparison.Ordinal) >= 0 &&
        code.IndexOf(contract, StringComparison.Ordinal) == code.LastIndexOf(contract, StringComparison.Ordinal);

    private static bool HasSelectorHostContract(string code) =>
        HasSingleContract(code, V30FrameContract) &&
        code.Contains("CUSTOM_ITEM_MARK:", StringComparison.Ordinal) &&
        HasSingleContract(code, "stateFor:function") &&
        HasSingleContract(code, "team:function") &&
        HasSingleContract(code, "moduleApi:") &&
        HasSingleContract(code, "selectorView:[") &&
        code.Contains("applyProjection:", StringComparison.Ordinal) &&
        code.Contains("refreshVisibleChoiceState:", StringComparison.Ordinal) &&
        code.Contains("handleSelectorItemClick:", StringComparison.Ordinal) &&
        code.Contains("handleDynamicClick:", StringComparison.Ordinal) &&
        HasSingleContract(code, "bindCustomRendererData:") &&
        HasSingleContract(code, CaptureMarker);

    internal const string CaptureHostArchitecture = "(function(){try{const root=window.__JND||(window.__JND={}),key='" + HostArchitectureKey + "',descriptor=Object.getOwnPropertyDescriptor(root,key);if(root[key]){const architecture=root[key];window.__JND_HOST_BACKGROUND={architecture,state:architecture.stateFor('controller')};return;}if(descriptor&&!descriptor.configurable)return;let architecture;Object.defineProperty(root,key,{configurable:true,enumerable:true,get(){return architecture;},set(value){architecture=value;try{window.__JND_HOST_BACKGROUND={architecture:value,state:value.stateFor('controller')};}catch(_){}}});}catch(_){}})();";
}
