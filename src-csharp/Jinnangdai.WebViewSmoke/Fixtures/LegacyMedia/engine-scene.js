(function(){
    "use strict";
    const DEBuffmArK = a0AUDittraiL, coolDowNArm = window["__JND"], prunEcyCLe = coolDowNArm?.["__skinBattleBackgroundArchitecture"];
    if (!prunEcyCLe)
        return;
    const lootTabLE = prunEcyCLe["stateFor"]("scene"), { OWNER_KEY: diagBunDLe, CUSTOM_LAYER_NAME: lobbYliNK, FALLBACK_FPS: gestUreLEase, FPS_WINDOW_MS: clipRegIOn, SLOW_WINDOW_LIMIT: gridTraCK, ASSET_TIMEOUT_MS: tweeNpoOL, STAGE_SCAN_LIMIT: deptHbiAS, GUIDE_VIEW_CLASS_NAMES: locaLemAP } = prunEcyCLe["contract"], { FORM_BLACK_FADE_IN_MS: quotAwaTCh, FORM_BLACK_FADE_OUT_MS: themEstORe } = prunEcyCLe["contract"], { positiveInteger: timeLinECue, finite: judgEstACk, clamp: layoUtpASs, read: filtErcHAin, childList: spelLcaCHe, nodeAlive: striPegUIde, installChildBridge: spriTebANk, releaseChildBridge: atlaSslICe, clonePlain: roleStaTE, recordError: spriTesHEet, beginActivationDiagnostic: zordErmAP, activationDiagnosticStage: markErpIN, finishActivationDiagnostic: protOcoDEc, activationProbeDetail: migrAtiONstep, releaseOfficialLoadingOverlay: turnPhaSE, attachActivationLoadingOverlay: spriNgcONfig, candidateFormAt: rewaRdbIN, accountOwnerKey: framEsyNC, loadChoice: scroLlaNChor, saveChoice: audiTtrAIl, makeBag: debuFfmARk, disposeBag: spelLtaBLe, loadStaticImage: paneLshELl, staticImageTextureAlive: shadErhINt, loadSkeleton: replAyhEAd, preloadBackgroundAssets: keyfRamESet, cancelBackgroundPreload: shadOwmAP, staticFormForMode: stacKdePTh, makeLayerTree: replAytAIl, discardPreparedTree: cachEepOCh, applySessionMode: discArdZOne, applySessionLayout: teamLeaSE, resetPhraseBag: meshBucKEt, detachSessionClickLease: buffStaCK, attachSessionClickLease: charGemETer, prepareClickFeedback: tablEinFO, updateCandidateFormPresentation: easiNgcURve, applyFormControl: seatProXY, requestBackgroundReconcile: easeTabLE, nodeDescendsFrom: blenDmoDE, staticPresentationFacts: inpuTlaTEncy, stopFeaturedBackgroundAction: viewPorTPad, earlySkinProfileFor: scroLlpHAse, dynamicResourceKey: gammAtaBLe, createCompositionProfile: badgEcoUNt, mirrorActive: hoveRstATe, mirrorAssetUrl: ledgErrOW, noteMirrorFailure: quesTnoDE, mirrorPackReady: anchOrrECt, markMirrorPackReady: maskLayER, clearMirrorPackReady: beziErnODe, mirrorFormVariant: confIgvAUlt } = prunEcyCLe["dependencies"]("scene");
    function glypHatLAs(HoveRstATe) { const BADgecoUnT = DEBuffmArK, DiscArdZOne = filtErcHAin(HoveRstATe, "source"), ProtOfrAMe = filtErcHAin(HoveRstATe, "texture"), CursOrhINt = filtErcHAin(ProtOfrAMe, "bitmap") || filtErcHAin(DiscArdZOne, "bitmap"), DebuFfmARk = filtErcHAin(HoveRstATe, "templet") || filtErcHAin(HoveRstATe, "_templet"); return String([packEtlANe(filtErcHAin(HoveRstATe, "name")) ? filtErcHAin(HoveRstATe, "name") : "", filtErcHAin(HoveRstATe, "url"), filtErcHAin(HoveRstATe, "skin"), filtErcHAin(HoveRstATe, "_skin"), filtErcHAin(DiscArdZOne, "url"), filtErcHAin(ProtOfrAMe, "url"), filtErcHAin(CursOrhINt, "url"), filtErcHAin(DebuFfmARk, "url"), filtErcHAin(DebuFfmARk, "_url"), filtErcHAin(DebuFfmARk, "_path"), filtErcHAin(DebuFfmARk, "path")]["find"](ConfIgvAUlt => typeof ConfIgvAUlt === "string" && ConfIgvAUlt) || ""); }
    function sampLegATe(TablEinFO) { const RETrybuDgEt = DEBuffmArK; return String(filtErcHAin(filtErcHAin(TablEinFO, "constructor"), "name") || filtErcHAin(TablEinFO, "name") || ""); }
    function packEtlANe(PrunEcyCLe) { const SPEllcaChE = DEBuffmArK, SockEtwARden = String(PrunEcyCLe || ""); return /(?:^|\/)battlebg(?:\/|$)/i["test"](SockEtwARden) || /(?:^|\/)battle_bg(?:\/|$)/i["test"](SockEtwARden); }
    function msgrOutER(StagEgaTE) { const STAckdePtH = DEBuffmArK, SpriNgcONfig = String(StagEgaTE || ""); return /runtime\/general\/big\/dynamic/i["test"](SpriNgcONfig) || /(?:\/weather\/|\/battle\/effect\/|wanjian|wenhe)/i["test"](SpriNgcONfig); }
    function equiPslOT(MatcHpoOL, ZordErmAP, LedgErrOW, PrefStoRE, PackEtlANe) { const TIMelinEcUe = DEBuffmArK, ProtOcoDEc = Math["max"](0, judgEstACk(filtErcHAin(MatcHpoOL, "width"))), GridTraCK = Math["max"](0, judgEstACk(filtErcHAin(MatcHpoOL, "height"))); return { node: MatcHpoOL, parent: ZordErmAP, index: LedgErrOW, width: ProtOcoDEc, height: GridTraCK, type: sampLegATe(MatcHpoOL), name: String(filtErcHAin(MatcHpoOL, "name") || ""), url: glypHatLAs(MatcHpoOL), visible: !1 !== filtErcHAin(MatcHpoOL, "visible"), areaRatio: ProtOcoDEc * GridTraCK / Math["max"](1, PrefStoRE * PackEtlANe) }; }
    function toolTipARm(SheeThoST) { const PRUnecyClE = DEBuffmArK; if (!SheeThoST || !striPegUIde(SheeThoST["node"]))
        return -1e3; let DampIngRAtio = 0; const GammAtaBLe = SheeThoST["type"] + " " + SheeThoST["name"]; return packEtlANe(SheeThoST["url"]) && (DampIngRAtio += 700), (/^SgsEffectImage$/i["test"](SheeThoST["type"]) || /^SgsEffectImage$/i["test"](SheeThoST["name"])) && (DampIngRAtio += 230), /(?:^|[^a-z])(?:battle)?(?:bg|background)(?:[^a-z]|$)|beijing/i["test"](GammAtaBLe) && (DampIngRAtio += 90), SheeThoST["areaRatio"] >= .7 ? DampIngRAtio += 180 : SheeThoST["areaRatio"] >= .35 ? DampIngRAtio += 120 : SheeThoST["areaRatio"] >= .15 && (DampIngRAtio += 45), SheeThoST["visible"] && (DampIngRAtio += 10), (msgrOutER(SheeThoST["url"]) || GammAtaBLe["includes"](lobbYliNK)) && (DampIngRAtio -= 1e3), DampIngRAtio; }
    function protOfrAMe(SessIonKEep, TallYshEEt) { const TOAstquEuE = DEBuffmArK, BuffStaCK = judgEstACk(SessIonKEep?.x), PixeLraTIo = judgEstACk(SessIonKEep?.y), RoleStaTE = judgEstACk(SessIonKEep?.["width"]), LayoUtpASs = judgEstACk(SessIonKEep?.["height"]); if (!(RoleStaTE > 0 && LayoUtpASs > 0))
        return null; const MigrAtiONstep = RoleStaTE / LayoUtpASs; return Math["abs"](MigrAtiONstep - 1600 / 900) > .08 ? null : { x: BuffStaCK, y: PixeLraTIo, width: RoleStaTE, height: LayoUtpASs, source: TallYshEEt }; }
    function tracEspAN(FiltErcHAin, TracEspAN, BeziErnODe, DiagBunDLe, BadgEcoUNt) { const COOldowNaRm = DEBuffmArK; if (!(FiltErcHAin && TracEspAN && BeziErnODe && DiagBunDLe && BadgEcoUNt?.["Point"] && typeof DiagBunDLe["globalToLocal"] === "function"))
        return null; const QuesTnoDE = judgEstACk(BeziErnODe["width"]), MotiOncURve = judgEstACk(BeziErnODe["height"]), ClipRegIOn = judgEstACk(TracEspAN["width"]), CachEepOCh = judgEstACk(TracEspAN["height"]); if (!(QuesTnoDE > 0 && MotiOncURve > 0 && ClipRegIOn > 0 && CachEepOCh > 0))
        return null; const TweeNpoOL = [FiltErcHAin["vpX"], FiltErcHAin["vpY"], FiltErcHAin["vpW"], FiltErcHAin["vpH"]]["map"](Number); if (!(TweeNpoOL["every"](Number["isFinite"]) && TweeNpoOL[2] > 0 && TweeNpoOL[3] > 0))
        return null; const LootTabLE = (EasiNgcURve, PaneLshELl) => new (BadgEcoUNt["Point"])((EasiNgcURve - judgEstACk(TracEspAN["left"])) / ClipRegIOn * QuesTnoDE, (PaneLshELl - judgEstACk(TracEspAN["top"])) / CachEepOCh * MotiOncURve); try {
        const BlenDmoDE = DiagBunDLe["globalToLocal"](LootTabLE(TweeNpoOL[0], TweeNpoOL[1]), !0), SpriTelAYer = DiagBunDLe["globalToLocal"](LootTabLE(TweeNpoOL[0] + TweeNpoOL[2], TweeNpoOL[1] + TweeNpoOL[3]), !0);
        return protOfrAMe({ x: Math["min"](BlenDmoDE.x, SpriTelAYer.x), y: Math["min"](BlenDmoDE.y, SpriTelAYer.y), width: Math["abs"](SpriTelAYer.x - BlenDmoDE.x), height: Math["abs"](SpriTelAYer.y - BlenDmoDE.y) }, "effective-game-viewport");
    }
    catch {
        return null;
    } }
    function dampIngRAtio(CoolDowNArm = window["Laya"]?.["stage"]) { const AUDittrAiL = DEBuffmArK; if (!CoolDowNArm)
        return { ok: !1, code: "LAYA_STAGE_UNAVAILABLE", guideUiPresent: !1 }; const TeamLeaSE = Math["max"](1, judgEstACk(CoolDowNArm["width"], 1600)), SeatProXY = Math["max"](1, judgEstACk(CoolDowNArm["height"], 900)), MeshBucKEt = [{ node: CoolDowNArm, parent: null, index: 0 }], DeptHbiAS = new WeakSet, ScroLlaNChor = []; let HitrEgiON = !1; for (let dAmpIngRAtio = deptHbiAS; MeshBucKEt["length"] && dAmpIngRAtio-- > 0;) {
        const tWeeNpoOL = MeshBucKEt["pop"]();
        if (!tWeeNpoOL["node"] || DeptHbiAS["has"](tWeeNpoOL["node"]))
            continue;
        DeptHbiAS["add"](tWeeNpoOL["node"]);
        const mEshBucKEt = equiPslOT(tWeeNpoOL["node"], tWeeNpoOL["parent"], tWeeNpoOL["index"], TeamLeaSE, SeatProXY);
        HitrEgiON || !locaLemAP["has"](mEshBucKEt["type"]) && !locaLemAP["has"](mEshBucKEt["name"]) || (HitrEgiON = !0), ScroLlaNChor["push"]({ ...tWeeNpoOL, facts: mEshBucKEt, score: toolTipARm(mEshBucKEt) });
        const dIscArdZOne = spelLcaCHe(tWeeNpoOL["node"]);
        for (let gLypHatLAs = dIscArdZOne["length"] - 1; gLypHatLAs >= 0; gLypHatLAs--)
            MeshBucKEt["push"]({ node: dIscArdZOne[gLypHatLAs], parent: tWeeNpoOL["node"], index: gLypHatLAs });
    } const QuotAwaTCh = ScroLlaNChor["filter"](sHadErhINt => sHadErhINt["parent"] && sHadErhINt["score"] >= 320)["sort"]((rOleStaTE, bLenDmoDE) => bLenDmoDE["score"] - rOleStaTE["score"] || bLenDmoDE["facts"]["areaRatio"] - rOleStaTE["facts"]["areaRatio"])[0]; if (!QuotAwaTCh)
        return { ok: !1, code: "BACKGROUND_ANCHOR_UNAVAILABLE", guideUiPresent: HitrEgiON }; const ThemEstORe = ScroLlaNChor["filter"](rEplAytAIl => rEplAytAIl["parent"] === QuotAwaTCh["parent"] && (rEplAytAIl === QuotAwaTCh || packEtlANe(rEplAytAIl["facts"]["url"]) || (/^SgsEffectImage$/i["test"](rEplAytAIl["facts"]["type"]) || /^SgsEffectImage$/i["test"](rEplAytAIl["facts"]["name"])) && rEplAytAIl["facts"]["areaRatio"] >= .35 && !msgrOutER(rEplAytAIl["facts"]["url"]))); if (!ThemEstORe["length"])
        return { ok: !1, code: "BACKGROUND_BASE_UNAVAILABLE", guideUiPresent: HitrEgiON }; const TimeLinECue = document["getElementById"]?.("layaCanvas")?.["getBoundingClientRect"]?.() || null, lOcaLemAP = tracEspAN(coolDowNArm["getEffectiveGameViewport"]?.(), TimeLinECue, CoolDowNArm, QuotAwaTCh["parent"], window["Laya"]), vErtExbUFfer = ThemEstORe["map"](oVerLayPOrt => protOfrAMe({ x: filtErcHAin(oVerLayPOrt["node"], "x"), y: filtErcHAin(oVerLayPOrt["node"], "y"), width: filtErcHAin(oVerLayPOrt["node"], "width"), height: filtErcHAin(oVerLayPOrt["node"], "height") }, "official-base-node"))["filter"](Boolean)["sort"]((pRunEcyCLe, mIgrAtiONstep) => mIgrAtiONstep["width"] * mIgrAtiONstep["height"] - pRunEcyCLe["width"] * pRunEcyCLe["height"])[0] || null, sPelLcaCHe = lOcaLemAP || vErtExbUFfer; return sPelLcaCHe ? { ok: !0, code: "BACKGROUND_READY", guideUiPresent: HitrEgiON, stage: CoolDowNArm, parent: QuotAwaTCh["parent"], baseNodes: ThemEstORe["map"](pIxeLraTIo => pIxeLraTIo["node"]), insertionIndex: Math["max"](...ThemEstORe["map"](pAneLshELl => pAneLshELl["index"])) + 1, localViewport: sPelLcaCHe } : { ok: !1, code: "LOCAL_VIEWPORT_UNAVAILABLE", guideUiPresent: HitrEgiON }; }
    function metrIcbIN(sEssIonKEep, hEarTbeATtick, mAtcHpoOL) { const GEStureLeAse = DEBuffmArK; if (!striPegUIde(sEssIonKEep))
        throw new Error("background parent unavailable"); sEssIonKEep["addChild"](hEarTbeATtick); const tOasTquEUe = spelLcaCHe(sEssIonKEep), gEstUreLEase = layoUtpASs(Math["floor"](judgEstACk(mAtcHpoOL, tOasTquEUe["length"] - 1)), 0, Math["max"](0, tOasTquEUe["length"] - 1)); sEssIonKEep["setChildIndex"]?.(hEarTbeATtick, gEstUreLEase); }
    function packEtsEQ(qUesTnoDE) { const DAMpingRaTio = DEBuffmArK, sTriPegUIde = []; for (const tAblEinFO of qUesTnoDE || [])
        striPegUIde(tAblEinFO) && (sTriPegUIde["push"]({ node: tAblEinFO, visible: !1 !== filtErcHAin(tAblEinFO, "visible") }), tAblEinFO["visible"] = !1); return sTriPegUIde; }
    function JudgEstACk(cAchEepOCh) { const SAMplegAtE = DEBuffmArK; for (const mEtrIcbIN of cAchEepOCh || [])
        if (striPegUIde(mEtrIcbIN["node"]))
            try {
                mEtrIcbIN["node"]["visible"] = mEtrIcbIN["visible"];
            }
            catch { } }
    function MetrIcbIN() { const RENdertAsK = DEBuffmArK; return String(timeLinECue(coolDowNArm["getGameViewSession"]?.()?.["sceneLease"])); }
    function TurnPhaSE(eAsiNgcURve = null) { const DIScardZoNe = DEBuffmArK, fOcuSriNG = typeof coolDowNArm["getGameViewSession"] === "function", fIltErcHAin = coolDowNArm["getGameViewSession"]?.() || {}, rEwaRdbIN = String(fIltErcHAin["status"] || ""), aUdiTtrAIl = fOcuSriNG && timeLinECue(fIltErcHAin["sceneLease"]) > 0 && rEwaRdbIN !== "none" && rEwaRdbIN !== "detached", mOtiOncURve = coolDowNArm["getGameViewScene"]?.(), lOotTabLE = aUdiTtrAIl && striPegUIde(mOtiOncURve) && blenDmoDE(mOtiOncURve, window["Laya"]?.["stage"]), hOveRstATe = !0 === eAsiNgcURve?.ok && striPegUIde(eAsiNgcURve["parent"]) && striPegUIde(eAsiNgcURve["stage"] || window["Laya"]?.["stage"]); return Object["freeze"]({ ready: !lootTabLE["sweepSuppressed"] && !lootTabLE["guideSuppressed"] && lOotTabLE && !0 !== eAsiNgcURve?.["guideUiPresent"], sweepSuppressed: lootTabLE["sweepSuppressed"], guideSuppressed: lootTabLE["guideSuppressed"], guideUiPresent: !0 === eAsiNgcURve?.["guideUiPresent"], source: DIScardZoNe(lOotTabLE ? 11708 : 2103), lifecycleAvailable: fOcuSriNG, lifecycleReady: aUdiTtrAIl, sceneReady: lOotTabLE, status: rEwaRdbIN, sceneLease: timeLinECue(fIltErcHAin["sceneLease"]), sessionEpoch: timeLinECue(fIltErcHAin["sessionEpoch"]), projectionEpoch: timeLinECue(fIltErcHAin["projectionEpoch"] ?? fIltErcHAin["viewEpoch"]), stageAnchorReady: hOveRstATe, probeCode: String(eAsiNgcURve?.["code"] || "") }); }
    function VertExbUFfer(sCheMatAG = null) { const GLYphatLaS = DEBuffmArK; return TurnPhaSE(sCheMatAG)["ready"]; }
    function EquiPslOT(mAskLayER, tImeLinECue = 96) { const CHArgemEtEr = DEBuffmArK, qUotAwaTCh = [mAskLayER], gAmmAtaBLe = new Set; for (; qUotAwaTCh["length"] && tImeLinECue-- > 0;) {
        const sTacKdePTh = qUotAwaTCh["pop"]();
        if (sTacKdePTh && !gAmmAtaBLe["has"](sTacKdePTh)) {
            if (gAmmAtaBLe["add"](sTacKdePTh), packEtlANe(glypHatLAs(sTacKdePTh)))
                return !0;
            for (const bEziErnODe of spelLcaCHe(sTacKdePTh))
                qUotAwaTCh["push"](bEziErnODe);
        }
    } return !1; }
    function RendErtASk(sPelLtaBLe = null) { const SESsionKeEp = DEBuffmArK, zOrdErmAP = sPelLtaBLe instanceof Set ? sPelLtaBLe : new Set; for (const sHadOwmAP of [...lootTabLE["backgroundBridges"]])
        zOrdErmAP["has"](sHadOwmAP["target"]) && striPegUIde(sHadOwmAP["target"]) || (atlaSslICe(sHadOwmAP), lootTabLE["backgroundBridges"]["delete"](sHadOwmAP)); }
    function AudiTtrAIl(tUrnCloCK, cHarGemETer) { const MEShbucKeT = DEBuffmArK; if (!striPegUIde(tUrnCloCK))
        return !1; if ([...lootTabLE["backgroundBridges"]]["some"](kEyfRamESet => kEyfRamESet["target"] === tUrnCloCK))
        return !0; const gRidTraCK = spriTebANk(tUrnCloCK, "battle-background-host", (lAyoUtpASs, sAmpLegATe) => { const HOVerstAtE = MEShbucKeT; (lAyoUtpASs || [])["some"](fRamEsyNC => fRamEsyNC !== lootTabLE["session"]?.["tree"]?.["root"] && EquiPslOT(fRamEsyNC)) && easeTabLE(sAmpLegATe); }); return !!gRidTraCK && (gRidTraCK["installReason"] = String(cHarGemETer || "background-event-root"), lootTabLE["backgroundBridges"]["add"](gRidTraCK), !0); }
    function FocuSriNG(dIagBunDLe, cUrsOrhINt = "background-probe") { const vieWporTpAd = DEBuffmArK; if (!dIagBunDLe?.ok || !striPegUIde(dIagBunDLe["parent"]))
        return !1; const hItrEgiON = new Set; let pRotOfrAMe = dIagBunDLe["parent"]; for (let rEplAyhEAd = 0; striPegUIde(pRotOfrAMe) && rEplAyhEAd < 5 && (hItrEgiON["add"](pRotOfrAMe), pRotOfrAMe !== dIagBunDLe["stage"]); rEplAyhEAd += 1)
        pRotOfrAMe = pRotOfrAMe["parent"]; striPegUIde(dIagBunDLe["stage"]) && hItrEgiON["add"](dIagBunDLe["stage"]), RendErtASk(hItrEgiON); for (const tUrnPhaSE of hItrEgiON)
        AudiTtrAIl(tUrnPhaSE, cUrsOrhINt); return [...lootTabLE["backgroundBridges"]]["some"](sOckEtwARden => sOckEtwARden["target"] === dIagBunDLe["parent"]); }
    function InpuTlaTEncy(sPriTesHEet, cLipRegIOn) { const pacKetlAnE = DEBuffmArK, lEdgErrOW = new Map((sPriTesHEet["leases"] || [])["map"](sPriNgcONfig => [sPriNgcONfig["node"], sPriNgcONfig])), bAdgEcoUNt = [...new Set((cLipRegIOn || [])["filter"](striPegUIde))], sTagEgaTE = new Set(bAdgEcoUNt); for (const tHemEstORe of sPriTesHEet["leases"] || [])
        if (!sTagEgaTE["has"](tHemEstORe["node"]) && striPegUIde(tHemEstORe["node"]))
            try {
                tHemEstORe["node"]["visible"] = tHemEstORe["visible"];
            }
            catch { } return sPriTesHEet["leases"] = bAdgEcoUNt["map"](tAllYshEEt => { const migRatiOnStep = pacKetlAnE, aNchOrrECt = lEdgErrOW["get"](tAllYshEEt) || { node: tAllYshEEt, visible: !1 !== filtErcHAin(tAllYshEEt, "visible") }; try {
        tAllYshEEt["visible"] = !1;
    }
    catch { } return aNchOrrECt; }), sPriTesHEet["leases"]["length"] > 0; }
    function BackOffGAte(tEamLeaSE, sHeeThoST, cOolDowNArm = "background-rebind") { const sprItesHeEt = DEBuffmArK, sCroLlaNChor = tEamLeaSE?.["tree"]?.["root"]; if (!(tEamLeaSE && lootTabLE["session"] === tEamLeaSE && striPegUIde(sCroLlaNChor) && sHeeThoST?.ok && striPegUIde(sHeeThoST["parent"]) && VertExbUFfer(sHeeThoST) && tEamLeaSE["sceneLease"] === timeLinECue(coolDowNArm["getGameViewSession"]?.()?.["sceneLease"])))
        return !1; try {
        const vIewPorTPad = JSON["stringify"]([tEamLeaSE["localViewport"], tEamLeaSE["layout"]?.["static"]]), iNpuTlaTEncy = tEamLeaSE["parent"], pAckEtsEQ = new Set((tEamLeaSE["leases"] || [])["map"](aTlaSslICe => aTlaSslICe["node"]));
        if (sCroLlaNChor["parent"] !== sHeeThoST["parent"])
            sCroLlaNChor["removeSelf"]?.(), metrIcbIN(sHeeThoST["parent"], sCroLlaNChor, sHeeThoST["insertionIndex"]);
        else {
            const sCroLlpHAse = spelLcaCHe(sHeeThoST["parent"]), mArkErpIN = layoUtpASs(Math["floor"](judgEstACk(sHeeThoST["insertionIndex"], sCroLlpHAse["length"] - 1)), 0, Math["max"](0, sCroLlpHAse["length"] - 1));
            sHeeThoST["parent"]["setChildIndex"]?.(sCroLlaNChor, mArkErpIN);
        }
        if (!InpuTlaTEncy(tEamLeaSE, sHeeThoST["baseNodes"]))
            return !1;
        tEamLeaSE["parent"] = sHeeThoST["parent"], tEamLeaSE["localViewport"] = sHeeThoST["localViewport"], tEamLeaSE["sceneKey"] = MetrIcbIN(), teamLeaSE(tEamLeaSE), charGemETer(tEamLeaSE), FocuSriNG(sHeeThoST, cOolDowNArm), tEamLeaSE["mode"] === "dynamic" && !tEamLeaSE["fpsFrame"] && (ShadOwmAP(tEamLeaSE), TextUreREf(tEamLeaSE));
        const dEptHbiAS = iNpuTlaTEncy !== sHeeThoST["parent"] || pAckEtsEQ["size"] !== tEamLeaSE["leases"]["length"] || tEamLeaSE["leases"]["some"](rEndErtASk => !pAckEtsEQ["has"](rEndErtASk["node"])), pRotOcoDEc = vIewPorTPad !== JSON["stringify"]([tEamLeaSE["localViewport"], tEamLeaSE["layout"]?.["static"]]);
        if (dEptHbiAS || pRotOcoDEc)
            try {
                coolDowNArm["clearContrastCache"]?.("background-rebound");
            }
            catch { }
        return !0;
    }
    catch (pAckEtlANe) {
        return spriTesHEet("SESSION_REBIND_FAILED", pAckEtlANe, { reason: cOolDowNArm }), !1;
    } }
    function MsgrOutER(jUdgEstACk) { const debUffmArK = DEBuffmArK; for (const rOleFlaGS of jUdgEstACk?.["skeletonParts"] || []) {
        const tExtUreREf = rOleFlaGS?.["skeleton"];
        try {
            tExtUreREf["stop"]?.();
        }
        catch { }
        try {
            tExtUreREf["paused"] = !0;
        }
        catch { }
    } }
    function ShadOwmAP(bAckOffGAte) { const ancHorrEcT = DEBuffmArK; for (const rEtrYbuDGet of bAckOffGAte?.["skeletonParts"] || []) {
        const sEatProXY = rEtrYbuDGet?.["skeleton"];
        if (!1 !== rEtrYbuDGet?.["idle"]) {
            try {
                sEatProXY["visible"] = !0;
            }
            catch { }
            try {
                sEatProXY["paused"] = !1;
            }
            catch { }
            try {
                sEatProXY["play"]?.(rEtrYbuDGet?.["animationName"] || 0, !0);
            }
            catch (pRefStoRE) {
                spriTesHEet("DYNAMIC_IDLE_PLAY_FAILED", pRefStoRE, { part: rEtrYbuDGet?.["part"] || "", url: rEtrYbuDGet?.["url"] || "", animationName: rEtrYbuDGet?.["animationName"] || 0 });
            }
        }
        else {
            try {
                sEatProXY["stop"]?.();
            }
            catch { }
            try {
                sEatProXY["paused"] = !0;
            }
            catch { }
            try {
                sEatProXY["visible"] = !1;
            }
            catch { }
        }
    } }
    function MarkErpIN(tRacEspAN, sPriTelAYer = "dynamic-ready") { const scrOllpHaSe = DEBuffmArK, REtrYbuDGet = Math["max"](2, Math["floor"](judgEstACk(tRacEspAN?.["expectedDynamicPartCount"], 2))); if (!tRacEspAN?.["tree"] || tRacEspAN["skeletonParts"]?.["length"] < REtrYbuDGet)
        return !1; tRacEspAN["mode"] = "dynamic", tRacEspAN["staticReason"] = "", discArdZOne(tRacEspAN, "dynamic"), tRacEspAN["tree"]["dynamicLayer"]["visible"] = !0, ShadOwmAP(tRacEspAN), tRacEspAN["dynamicCommitReason"] = String(sPriTelAYer || "dynamic-ready"); try {
        coolDowNArm["clearContrastCache"]?.("background-dynamic-committed");
    }
    catch { } return !0; }
    function RetrYbuDGet(CHarGemETer = "restore") { const tooLtipArM = DEBuffmArK, OVerLayPOrt = lootTabLE["session"]; if (lootTabLE["activationGeneration"] += 1, lootTabLE["generation"] += 1, lootTabLE["session"] = null, !OVerLayPOrt)
        return !1; SpriTebANk(OVerLayPOrt), OVerLayPOrt["feedback"]?.["hideTimer"] && clearTimeout(OVerLayPOrt["feedback"]["hideTimer"]), OVerLayPOrt["pendingMirrorBag"] && (spelLtaBLe(OVerLayPOrt["pendingMirrorBag"]), OVerLayPOrt["pendingMirrorBag"] = null), buffStaCK(OVerLayPOrt); try {
        viewPorTPad?.(OVerLayPOrt, CHarGemETer, { restoreIdle: !1, stopSound: !0 });
    }
    catch { } MsgrOutER(OVerLayPOrt), JudgEstACk(OVerLayPOrt["leases"]); try {
        OVerLayPOrt["tree"]?.["root"]?.["offAll"]?.();
    }
    catch { } try {
        OVerLayPOrt["tree"]?.["root"]?.["removeSelf"]?.();
    }
    catch { } try {
        OVerLayPOrt["tree"]?.["root"]?.["destroy"]?.(!0);
    }
    catch { } if (spelLtaBLe(OVerLayPOrt["bag"]), OVerLayPOrt["mirrorBag"] && OVerLayPOrt["mirrorBag"] !== OVerLayPOrt["bag"])
        try {
            spelLtaBLe(OVerLayPOrt["mirrorBag"]);
        }
        catch { } try {
        lootTabLE["contrastDispose"]?.();
    }
    catch { } lootTabLE["contrastDispose"] = null; try {
        coolDowNArm["clearContrastCache"]?.("background-restored");
    }
    catch { } return !0; }
    function HearTbeATtick(VErtExbUFfer = "static") { const diaGbunDlE = DEBuffmArK, AUdiTtrAIl = lootTabLE["session"]; if (!AUdiTtrAIl?.["tree"])
        return !1; AUdiTtrAIl["mode"] = "static", AUdiTtrAIl["staticReason"] = String(VErtExbUFfer || "static"), VErtExbUFfer === "LOW_SUSTAINED_FPS" && (lootTabLE["lowFpsSceneLease"] = AUdiTtrAIl["sceneLease"], lootTabLE["activationGeneration"] += 1), AUdiTtrAIl["tree"]["dynamicLayer"]["visible"] = !1, discArdZOne(AUdiTtrAIl, "static"), SpriTebANk(AUdiTtrAIl), AUdiTtrAIl["pendingMirrorBag"] && (spelLtaBLe(AUdiTtrAIl["pendingMirrorBag"]), AUdiTtrAIl["pendingMirrorBag"] = null), MsgrOutER(AUdiTtrAIl); try {
        coolDowNArm["clearContrastCache"]?.("background-static-committed");
    }
    catch { } return !0; }
    function PackEtsEQ(KEyfRamESet) { const renDertAsK = DEBuffmArK, SPriTelAYer = KEyfRamESet?.["tree"]?.["root"]; return !!(SPriTelAYer && SPriTelAYer["parent"] && striPegUIde(SPriTelAYer) && blenDmoDE(SPriTelAYer, window["Laya"]?.["stage"])) && KEyfRamESet["leases"]["some"](PAckEtsEQ => striPegUIde(PAckEtsEQ["node"]) && PAckEtsEQ["node"]["parent"] === KEyfRamESet["parent"]); }
    function SpelLtaBLe(SPelLcaCHe, PRunEcyCLe = 0) { const MEtrIcbIN = SPelLcaCHe < gestUreLEase ? PRunEcyCLe + 1 : 0; return { slowWindows: MEtrIcbIN, fallback: MEtrIcbIN >= gridTraCK }; }
    function AnchOrrECt(INpuTlaTEncy, LAyoUtpASs) { const strIpegUiDe = DEBuffmArK; return timeLinECue(INpuTlaTEncy) + ":" + Math["max"](0, Math["floor"](judgEstACk(LAyoUtpASs))); }
    function SpelLcaCHe(SHadErhINt, STriPegUIde, SEssIonKEep = "page-failure") { const proTocoDeC = DEBuffmArK; if (!SHadErhINt || !STriPegUIde || lootTabLE["session"] !== SHadErhINt || SHadErhINt["mode"] !== "dynamic")
        return !1; const HEarTbeATtick = lootTabLE["dynamicPageFailure"], QUotAwaTCh = timeLinECue(SHadErhINt["sceneLease"]); return HEarTbeATtick["sceneLease"] !== QUotAwaTCh && (HEarTbeATtick["sceneLease"] = QUotAwaTCh, HEarTbeATtick["keys"]["clear"]()), HEarTbeATtick["keys"]["add"](AnchOrrECt(SHadErhINt["candidate"]?.["staticItemId"], SHadErhINt["formIndex"])), spriTesHEet("DYNAMIC_PAGE_FAILED", STriPegUIde["error"] || STriPegUIde["code"], { code: String(STriPegUIde["code"] || ""), part: String(STriPegUIde["part"] || ""), url: String(STriPegUIde["url"] || ""), source: String(SEssIonKEep || ""), staticItemId: timeLinECue(SHadErhINt["candidate"]?.["staticItemId"]), formIndex: timeLinECue(SHadErhINt["formIndex"]), sceneLease: QUotAwaTCh, policy: "restore-official" }), RetrYbuDGet("dynamic-page-failed"), !0; }
    function KeyfRamESet() { const PIxeLraTIo = debuFfmARk({ onSpineFailure: LOotTabLE => { const chaRgemEtEr = a0framesync, EQuiPslOT = setTimeout(() => { const speLlcaChE = a0framesync; lootTabLE["captureTimers"]["delete"](EQuiPslOT); const SPelLtaBLe = lootTabLE["session"]; !SPelLtaBLe || SPelLtaBLe["bag"] !== PIxeLraTIo && SPelLtaBLe["mirrorBag"] !== PIxeLraTIo || SpelLcaCHe(SPelLtaBLe, LOotTabLE, "page-failure"); }, 0); lootTabLE["captureTimers"]["add"](EQuiPslOT); } }); return PIxeLraTIo; }
    function SpriTebANk(EAsiNgcURve) { const cacHeepOcH = DEBuffmArK; if (EAsiNgcURve["fpsFrame"]) {
        try {
            cancelAnimationFrame(EAsiNgcURve["fpsFrame"]);
        }
        catch { }
        EAsiNgcURve["fpsFrame"] = 0;
    } EAsiNgcURve["fpsVisibilityHandler"] && (document["removeEventListener"]?.("visibilitychange", EAsiNgcURve["fpsVisibilityHandler"]), EAsiNgcURve["fpsVisibilityHandler"] = null); }
    function TextUreREf(TEamLeaSE) { const sesSionKeEp = DEBuffmArK; if (typeof requestAnimationFrame !== "function" || TEamLeaSE?.["mode"] !== "dynamic")
        return; SpriTebANk(TEamLeaSE); const QUesTnoDE = () => { const hovErstAtE = sesSionKeEp; TEamLeaSE["fpsWindowStartedAt"] = 0, TEamLeaSE["fpsFrames"] = 0, TEamLeaSE["slowWindows"] = 0; }; QUesTnoDE(), TEamLeaSE["fpsVisibilityHandler"] = QUesTnoDE, document["addEventListener"]?.("visibilitychange", QUesTnoDE); const MOtiOncURve = GEstUreLEase => { const pruNecyClE = sesSionKeEp; if (lootTabLE["session"] !== TEamLeaSE || TEamLeaSE["generation"] !== lootTabLE["generation"])
        return; if (!PackEtsEQ(TEamLeaSE))
        return TEamLeaSE["fpsFrame"] = 0, MsgrOutER(TEamLeaSE), void easeTabLE("background-anchor-lost"); const REndErtASk = function (TAllYshEEt) { const cooLdowNaRm = DEBuffmArK; return TAllYshEEt && TAllYshEEt["mode"] === "dynamic" && (TAllYshEEt["mirrorBag"]?.["spineFailure"] || TAllYshEEt["bag"]?.["spineFailure"]) || null; }(TEamLeaSE); if (REndErtASk)
        return TEamLeaSE["fpsFrame"] = 0, void SpelLcaCHe(TEamLeaSE, REndErtASk, "fps-monitor"); for (const ZOrdErmAP of TEamLeaSE["leases"])
        striPegUIde(ZOrdErmAP["node"]) && (ZOrdErmAP["node"]["visible"] = !1); if (TEamLeaSE["fpsFrame"] = requestAnimationFrame(MOtiOncURve), TEamLeaSE["mode"] !== "dynamic" || document["hidden"])
        return void QUesTnoDE(); TEamLeaSE["fpsWindowStartedAt"] || (TEamLeaSE["fpsWindowStartedAt"] = GEstUreLEase), TEamLeaSE["fpsFrames"] += 1; const PRefStoRE = GEstUreLEase - TEamLeaSE["fpsWindowStartedAt"]; if (PRefStoRE < clipRegIOn)
        return; const TImeLinECue = SpelLtaBLe(1e3 * TEamLeaSE["fpsFrames"] / Math["max"](1, PRefStoRE), TEamLeaSE["slowWindows"]); TEamLeaSE["slowWindows"] = TImeLinECue["slowWindows"], TEamLeaSE["fpsWindowStartedAt"] = GEstUreLEase, TEamLeaSE["fpsFrames"] = 0, TImeLinECue["fallback"] && HearTbeATtick("LOW_SUSTAINED_FPS"); }; TEamLeaSE["fpsFrame"] = requestAnimationFrame(MOtiOncURve); }
    function ScroLlpHAse(SCroLlpHAse, DIagBunDLe, MArkErpIN, SCheMatAG, DIscArdZOne) { const repLaytAiL = DEBuffmArK; let BAckOffGAte = 0, TUrnCloCK = !1, PAneLshELl = null; const SHadOwmAP = () => { BAckOffGAte && cancelAnimationFrame(BAckOffGAte), BAckOffGAte = 0; }; return { promise: new Promise((SPriTesHEet, BAdgEcoUNt) => { const theMestOrE = a0framesync; PAneLshELl = BAdgEcoUNt; const SHeeThoST = performance["now"](); SCroLlpHAse["alpha"] = DIagBunDLe; const DEptHbiAS = CUrsOrhINt => { const speLltaBlE = theMestOrE; if (TUrnCloCK)
            return; if (!striPegUIde(SCroLlpHAse) || typeof DIscArdZOne === "function" && !DIscArdZOne()) {
            TUrnCloCK = !0, SHadOwmAP();
            const DEbuFfmARk = new Error("form transition session replaced during fade");
            return DEbuFfmARk["code"] = "FORM_TRANSITION_SESSION_REPLACED", void BAdgEcoUNt(DEbuFfmARk);
        } const GAmmAtaBLe = Math["max"](0, Math["min"](1, (CUrsOrhINt - SHeeThoST) / Math["max"](1, SCheMatAG))), FOcuSriNG = GAmmAtaBLe * GAmmAtaBLe * (3 - 2 * GAmmAtaBLe); if (SCroLlpHAse["alpha"] = DIagBunDLe + (MArkErpIN - DIagBunDLe) * FOcuSriNG, GAmmAtaBLe >= 1)
            return TUrnCloCK = !0, SHadOwmAP(), SCroLlpHAse["alpha"] = MArkErpIN, void SPriTesHEet(!0); BAckOffGAte = requestAnimationFrame(DEptHbiAS); }; BAckOffGAte = requestAnimationFrame(DEptHbiAS); }), cancel(TOasTquEUe = "FORM_TRANSITION_CANCELLED") { const motIoncUrVe = repLaytAiL; if (TUrnCloCK)
            return !1; TUrnCloCK = !0, SHadOwmAP(); const JUdgEstACk = new Error(String(TOasTquEUe || "form transition cancelled")); return JUdgEstACk["code"] = String(TOasTquEUe || "FORM_TRANSITION_CANCELLED"), PAneLshELl?.(JUdgEstACk), !0; } }; }
    async function ReplAytAIl(REplAyhEAd, REplAytAIl, SOckEtwARden = null) { const sprIngcOnFig = DEBuffmArK, EAseTabLE = lootTabLE["dualFormUi"]; EAseTabLE["transitionAttempts"] += 1, EAseTabLE["transitionStatus"] = "playing", EAseTabLE["transitionLastReason"] = "black-fade-in"; const TWeeNpoOL = window["Laya"]?.["Sprite"], MAtcHpoOL = striPegUIde(REplAyhEAd?.["parent"]) ? REplAyhEAd["parent"] : SOckEtwARden?.["parent"], LEdgErrOW = REplAyhEAd?.["localViewport"] || SOckEtwARden?.["localViewport"]; if (typeof TWeeNpoOL !== "function" || !striPegUIde(MAtcHpoOL) || !LEdgErrOW) {
        EAseTabLE["transitionFailures"] += 1, EAseTabLE["transitionStatus"] = "failed", EAseTabLE["transitionLastReason"] = "black-fade-layer-unavailable";
        const HOveRstATe = new Error("black form transition layer unavailable");
        throw HOveRstATe["code"] = "FORM_TRANSITION_BLACK_LAYER_UNAVAILABLE", HOveRstATe;
    } const MEshBucKEt = new TWeeNpoOL, MSgrOutER = LObbYliNK => { const quoTawaTcH = sprIngcOnFig, DAmpIngRAtio = Math["max"](1, judgEstACk(LObbYliNK?.["width"])), ATlaSslICe = Math["max"](1, judgEstACk(LObbYliNK?.["height"])); MEshBucKEt["graphics"]?.["clear"]?.(), MEshBucKEt["graphics"]?.["drawRect"]?.(0, 0, DAmpIngRAtio, ATlaSslICe, "#000000"), MEshBucKEt["size"]?.(DAmpIngRAtio, ATlaSslICe), typeof MEshBucKEt["size"] !== "function" && (MEshBucKEt["width"] = DAmpIngRAtio, MEshBucKEt["height"] = ATlaSslICe), MEshBucKEt["pos"]?.(judgEstACk(LObbYliNK?.x), judgEstACk(LObbYliNK?.y)), typeof MEshBucKEt["pos"] !== "function" && (MEshBucKEt.x = judgEstACk(LObbYliNK?.x), MEshBucKEt.y = judgEstACk(LObbYliNK?.y)); }; MEshBucKEt["name"] = "jnd-skin-background-form-black-transition", MEshBucKEt["mouseEnabled"] = !1, MEshBucKEt["mouseThrough"] = !0, MEshBucKEt["zOrder"] = 2147483647, MSgrOutER(LEdgErrOW), MAtcHpoOL["addChild"](MEshBucKEt); const MAskLayER = ScroLlpHAse(MEshBucKEt, 0, 1, quotAwaTCh, () => lootTabLE["activationGeneration"] === REplAytAIl && striPegUIde(MAtcHpoOL) && (!REplAyhEAd || lootTabLE["session"] === REplAyhEAd)); try {
        await MAskLayER["promise"];
    }
    catch (ROleFlaGS) {
        EAseTabLE["transitionFailures"] += 1, EAseTabLE["transitionStatus"] = "failed", EAseTabLE["transitionLastReason"] = String(ROleFlaGS?.["code"] || "black-fade-in-failed");
        try {
            MEshBucKEt["removeSelf"]?.();
        }
        catch { }
        try {
            MEshBucKEt["destroy"]?.(!0);
        }
        catch { }
        throw ROleFlaGS;
    } EAseTabLE["transitionStatus"] = "gate-reached", EAseTabLE["transitionLastReason"] = "black-frame-reached"; let CAchEepOCh = !1, STagEgaTE = !1; return { style: "black-fade", get attached() { return STagEgaTE; }, attach(TRacEspAN) { const pixElraTiO = sprIngcOnFig; return !(CAchEepOCh || !striPegUIde(MAtcHpoOL)) && (STagEgaTE = !0, MSgrOutER(TRacEspAN?.["localViewport"] || SOckEtwARden?.["localViewport"] || LEdgErrOW), MEshBucKEt["alpha"] = 1, EAseTabLE["transitionCommits"] += 1, EAseTabLE["transitionStatus"] = "committed", EAseTabLE["transitionLastReason"] = "new-form-committed-under-black", ScroLlpHAse(MEshBucKEt, 1, 0, themEstORe, () => striPegUIde(MAtcHpoOL) && (!TRacEspAN || lootTabLE["session"] === TRacEspAN && striPegUIde(TRacEspAN["tree"]?.["root"])))["promise"]["then"](() => { const glyPhatLaS = pixElraTiO; CAchEepOCh = !0, EAseTabLE["transitionStatus"] = "completed", EAseTabLE["transitionLastReason"] = "black-fade-completed"; try {
            MEshBucKEt["removeSelf"]?.();
        }
        catch { } try {
            MEshBucKEt["destroy"]?.(!0);
        }
        catch { } })["catch"](() => { const keyFramEsEt = pixElraTiO; CAchEepOCh = !0; try {
            MEshBucKEt["removeSelf"]?.();
        }
        catch { } try {
            MEshBucKEt["destroy"]?.(!0);
        }
        catch { } }), !0); }, cancel(BLenDmoDE = "black-transition-cancelled") { const bacKoffGaTe = sprIngcOnFig; if (CAchEepOCh)
            return !1; CAchEepOCh = !0, EAseTabLE["transitionStatus"] = "failed", EAseTabLE["transitionLastReason"] = String(BLenDmoDE || "black-transition-cancelled"); try {
            MEshBucKEt["removeSelf"]?.();
        }
        catch { } try {
            MEshBucKEt["destroy"]?.(!0);
        }
        catch { } return !0; } }; }
    function RoleFlaGS(SAmpLegATe, THemEstORe) { const shaDerhInT = DEBuffmArK; if (!SAmpLegATe || SAmpLegATe["attached"])
        return !1; try {
        return !0 === SAmpLegATe["cancel"](THemEstORe);
    }
    catch (CLipRegIOn) {
        return spriTesHEet("FORM_TRANSITION_RELEASE_FAILED", CLipRegIOn, { reason: THemEstORe }), !1;
    } }
    function GlypHatLAs(ROleStaTE, LOcaLemAP, PRotOcoDEc, FIltErcHAin = null) { return ReplAytAIl(ROleStaTE, PRotOcoDEc, FIltErcHAin); }
    function AtlaSslICe(seAtProXY, keYfRamESet = !0, spElLcaCHe = 0, gaMmAtaBLe = "internal") { const repLayhEaD = DEBuffmArK; return Object["freeze"]({ schema: "jnd/skin-background-selection-intent/v1", candidate: seAtProXY, staticItemId: timeLinECue(seAtProXY?.["staticItemId"]), useDynamic: !1 !== keYfRamESet, formIndex: Math["max"](0, Math["floor"](judgEstACk(spElLcaCHe))), source: String(gaMmAtaBLe || "internal"), createdAt: Date["now"]() }); }
    async function RewaRdbIN(geStUreLEase, shEeThoST = !0, daMpIngRAtio = 0, juDgEstACk = null, reNdErtASk = {}) { const heaRtbeAtTick = DEBuffmArK, roLeFlaGS = { gate: null }; try {
        return await async function (cuRsOrhINt, scRoLlpHAse, blEnDmoDE, shAdOwmAP, dePtHbiAS, reTrYbuDGet) { const filTercHaIn = DEBuffmArK, ovErLayPOrt = scRoLlpHAse?.["schema"] === "jnd/skin-background-selection-intent/v1" ? scRoLlpHAse : AtlaSslICe(scRoLlpHAse, blEnDmoDE, shAdOwmAP); scRoLlpHAse = ovErLayPOrt["candidate"], blEnDmoDE = ovErLayPOrt["useDynamic"], shAdOwmAP = ovErLayPOrt["formIndex"]; const loBbYliNK = dePtHbiAS || zordErmAP(scRoLlpHAse, blEnDmoDE, shAdOwmAP); if (loBbYliNK["requestedDynamic"] = !1 !== blEnDmoDE, lootTabLE["disposed"] || lootTabLE["yieldedToOfficial"] || lootTabLE["sweepSuppressed"] || lootTabLE["guideSuppressed"] || !scRoLlpHAse || !1 === scRoLlpHAse["activationAvailable"])
            return protOcoDEc(loBbYliNK, !1, "DISABLED"); spriNgcONfig(loBbYliNK, filTercHaIn(!1 !== blEnDmoDE ? 14968 : 14131)); const heArTbeATtick = rewaRdbIN(scRoLlpHAse, shAdOwmAP); let paCkEtsEQ; try {
            paCkEtsEQ = stacKdePTh(heArTbeATtick["form"], blEnDmoDE);
        }
        catch (toOlTipARm) {
            return spriTesHEet(toOlTipARm["code"], toOlTipARm, { staticItemId: scRoLlpHAse["staticItemId"] }), protOcoDEc(loBbYliNK, !1, toOlTipARm["code"], { stage: "static-resource-routing" });
        } let taLlYshEEt = !1; if (!0 === reTrYbuDGet["allowMirrorDirect"] && hoveRstATe?.() && paCkEtsEQ?.["assetIntegrityMirror"]) {
            const maTcHpoOL = confIgvAUlt?.(paCkEtsEQ);
            maTcHpoOL && (paCkEtsEQ = maTcHpoOL, taLlYshEEt = !0);
        } loBbYliNK["selectedFormIndex"] = heArTbeATtick["index"], markErpIN(loBbYliNK, "candidate-form-selected", "pass", { selectedFormIndex: heArTbeATtick["index"], staticUrl: String(paCkEtsEQ?.["staticUrl"] || ""), dynamicAvailable: !0 === paCkEtsEQ?.["dynamicAvailable"], dynamicFormat: String(paCkEtsEQ?.["dynamicFormat"] || "") }); const leDgErrOW = dampIngRAtio(); markErpIN(loBbYliNK, "background-anchor-probe", leDgErrOW.ok ? "pass" : "fail", migrAtiONstep(leDgErrOW)); const twEeNpoOL = TurnPhaSE(leDgErrOW); if (markErpIN(loBbYliNK, "active-game-view", twEeNpoOL["ready"] ? "pass" : "fail", twEeNpoOL), !twEeNpoOL["ready"])
            return protOcoDEc(loBbYliNK, !1, "ACTIVE_GAME_VIEW_REQUIRED", { stage: "active-game-view" }); if (!leDgErrOW.ok)
            return leDgErrOW["code"] !== "LAYA_STAGE_UNAVAILABLE" && leDgErrOW["code"] !== "BACKGROUND_ANCHOR_UNAVAILABLE" && spriTesHEet(leDgErrOW["code"], leDgErrOW["code"]), protOcoDEc(loBbYliNK, !1, leDgErrOW["code"]); const taBlEinFO = !1 !== blEnDmoDE && lootTabLE["lowFpsSceneLease"] !== twEeNpoOL["sceneLease"]; loBbYliNK["effectiveDynamic"] = taBlEinFO; const diAgBunDLe = framEsyNC(), rePlAyhEAd = scroLlaNChor(diAgBunDLe), miGrAtiONstep = rePlAyhEAd["kind"] === "random" ? "random" : rePlAyhEAd["kind"] === "skin" && rePlAyhEAd["staticItemId"] === timeLinECue(scRoLlpHAse["staticItemId"]) ? "skin" : "", stAgEgaTE = lootTabLE["session"]; loBbYliNK["previousStaticItemId"] = timeLinECue(stAgEgaTE?.["candidate"]?.["staticItemId"]); const moTiOncURve = taBlEinFO && paCkEtsEQ["dynamicAvailable"] ? "dynamic" : "static"; if (moTiOncURve === "dynamic" && function (GLypHatLAs, SPriNgcONfig, TUrnPhaSE) { const gesTureLeAse = DEBuffmArK, PRotOfrAMe = lootTabLE["dynamicPageFailure"], MIgrAtiONstep = timeLinECue(GLypHatLAs); return MIgrAtiONstep > 0 && PRotOfrAMe["sceneLease"] === MIgrAtiONstep && PRotOfrAMe["keys"]["has"](AnchOrrECt(SPriNgcONfig, TUrnPhaSE)); }(twEeNpoOL["sceneLease"], scRoLlpHAse["staticItemId"], heArTbeATtick["index"]))
            return protOcoDEc(loBbYliNK, !1, "DYNAMIC_PAGE_FAILED_CIRCUIT_OPEN", { stage: "dynamic-page-circuit" }); const beZiErnODe = stAgEgaTE?.["sceneLease"] === twEeNpoOL["sceneLease"] && striPegUIde(stAgEgaTE?.["tree"]?.["root"]) && blenDmoDE(stAgEgaTE["tree"]["root"], window["Laya"]?.["stage"]) ? stAgEgaTE : null, roLeStaTE = striPegUIde(leDgErrOW["parent"]) && (!beZiErnODe || timeLinECue(beZiErnODe["candidate"]?.["staticItemId"]) !== timeLinECue(scRoLlpHAse["staticItemId"]) || timeLinECue(beZiErnODe["formIndex"]) !== heArTbeATtick["index"] || String(beZiErnODe["mode"] || "") !== moTiOncURve), caChEepOCh = stAgEgaTE && stAgEgaTE["sceneLease"] === twEeNpoOL["sceneLease"] && timeLinECue(stAgEgaTE["candidate"]?.["staticItemId"]) === timeLinECue(scRoLlpHAse["staticItemId"]) && timeLinECue(stAgEgaTE["formIndex"]) === heArTbeATtick["index"]; if (caChEepOCh && (stAgEgaTE["mode"] === "loading" || !0 === stAgEgaTE["dynamicLoading"]))
            return stAgEgaTE["useDynamic"] = !1 !== blEnDmoDE, miGrAtiONstep && (stAgEgaTE["choiceKind"] = miGrAtiONstep, stAgEgaTE["ownerKey"] = diAgBunDLe), markErpIN(loBbYliNK, "existing-session", "pass", { outcome: "loading-reused", mode: String(stAgEgaTE["mode"] || "") }), protOcoDEc(loBbYliNK, !1, "SESSION_LOADING"); const stRiPegUIde = ++lootTabLE["activationGeneration"]; if (caChEepOCh && striPegUIde(stAgEgaTE["tree"]?.["root"]) && stAgEgaTE["mode"] === moTiOncURve && BackOffGAte(stAgEgaTE, leDgErrOW, "same-candidate")) {
            stAgEgaTE["useDynamic"] = !1 !== blEnDmoDE, miGrAtiONstep && (stAgEgaTE["choiceKind"] = miGrAtiONstep, stAgEgaTE["ownerKey"] = diAgBunDLe), turnPhaSE(0, "ready-target-reused");
            const zoRdErmAP = stAgEgaTE["mode"] === "dynamic" ? "DYNAMIC_REUSED" : "STATIC_REUSED";
            return markErpIN(loBbYliNK, "existing-session", "pass", { outcome: "session-rebound", mode: String(stAgEgaTE["mode"] || "") }), protOcoDEc(loBbYliNK, !0, zoRdErmAP);
        } const scHeMatAG = KeyfRamESet(); let coOlDowNArm, laYoUtpASs = null, baDgEcoUNt = [], frAmEsyNC = null; const thEmEstORe = Array["isArray"](paCkEtsEQ["extraDynamicLayers"]) ? paCkEtsEQ["extraDynamicLayers"]["filter"](fiLtErcHAin => fiLtErcHAin?.["url"]) : [], inPuTlaTEncy = 2 + thEmEstORe["length"], prOtOcoDEc = { background: null, role: null, extras: [], backgroundError: null, roleError: null, extraError: null, actionAudioReady: !paCkEtsEQ["interactionProfile"], actionAudioError: null }, eqUiPslOT = taBlEinFO && paCkEtsEQ["dynamicAvailable"] ? replAyhEAd(window["Laya"], paCkEtsEQ["backgroundUrl"], scHeMatAG, "background-idle", { animationName: paCkEtsEQ["idleAnimationName"], integrity: paCkEtsEQ["assetIntegrity"], frameClipSlot: paCkEtsEQ["frameClipSlot"] })["then"](prOtOfrAMe => (prOtOcoDEc["background"] = prOtOfrAMe, prOtOfrAMe), grIdTraCK => { throw prOtOcoDEc["backgroundError"] = grIdTraCK, grIdTraCK; }) : null, prUnEcyCLe = taBlEinFO && paCkEtsEQ["dynamicAvailable"] ? replAyhEAd(window["Laya"], paCkEtsEQ["roleUrl"], scHeMatAG, "role-idle", { animationName: paCkEtsEQ["idleAnimationName"], integrity: paCkEtsEQ["assetIntegrity"], frameClipSlot: paCkEtsEQ["frameClipSlot"] })["then"](meShBucKEt => (prOtOcoDEc["role"] = meShBucKEt, meShBucKEt), tuRnCloCK => { throw prOtOcoDEc["roleError"] = tuRnCloCK, tuRnCloCK; }) : null, paNeLshELl = taBlEinFO && paCkEtsEQ["dynamicAvailable"] ? thEmEstORe["map"]((auDiTtrAIl, hoVeRstATe) => replAyhEAd(window["Laya"], String(auDiTtrAIl["url"]), scHeMatAG, String(auDiTtrAIl["part"] || "effect-idle-" + hoVeRstATe), { animationName: auDiTtrAIl["animationName"] || paCkEtsEQ["idleAnimationName"], idle: !1 !== auDiTtrAIl["idle"], integrity: paCkEtsEQ["assetIntegrity"], frameClipSlot: paCkEtsEQ["frameClipSlot"] })["then"](hiTrEgiON => (prOtOcoDEc["extras"][hoVeRstATe] = hiTrEgiON, hiTrEgiON), viEwPorTPad => { throw prOtOcoDEc["extraError"] = viEwPorTPad, viEwPorTPad; })) : [], deBuFfmARk = taBlEinFO && paCkEtsEQ["dynamicAvailable"] && paCkEtsEQ["interactionProfile"] ? function (paCkEtlANe, loOtTabLE, buFfStaCK) { const badGecoUnT = DEBuffmArK, atLaSslICe = Object["values"](loOtTabLE?.["interactionProfile"]?.["actions"] || {}), foCuSriNG = [...new Set(atLaSslICe["map"](shAdErhINt => ledgErrOW?.(String(shAdErhINt?.["audioUrl"] || "")))["filter"](Boolean))]; return foCuSriNG["length"] ? Promise["all"](foCuSriNG["map"](spRiNgcONfig => { return ANchOrrECt = paCkEtlANe, SPriTebANk = spRiNgcONfig, SCroLlaNChor = buFfStaCK, new Promise((TOolTipARm, COolDowNArm) => { const retRybuDgEt = a0framesync, GRidTraCK = ANchOrrECt?.["loader"], piXeLraTIo = ANchOrrECt?.["Handler"]; if (!GRidTraCK || typeof GRidTraCK["load"] !== "function" || typeof piXeLraTIo?.["create"] !== "function")
            return void COolDowNArm(new Error("Laya sound loader unavailable")); try {
            const stAcKdePTh = GRidTraCK["getRes"]?.(SPriTebANk);
            if (stAcKdePTh)
                return void TOolTipARm(SPriTebANk);
        }
        catch { } let spRiTebANk = !1, eaSeTabLE = null; const clIpRegIOn = (spElLtaBLe, glYpHatLAs) => { const talLyshEeT = retRybuDgEt; spRiTebANk || (spRiTebANk = !0, clearTimeout(quEsTnoDE), SCroLlaNChor["pendingCancels"]["delete"](teAmLeaSE), spElLtaBLe ? COolDowNArm(spElLtaBLe) : TOolTipARm(glYpHatLAs || SPriTebANk)); }, teAmLeaSE = () => clIpRegIOn(new Error("sound preload cancelled")), quEsTnoDE = setTimeout(() => clIpRegIOn(new Error("sound preload timeout")), tweeNpoOL); SCroLlaNChor["pendingCancels"]["add"](teAmLeaSE); try {
            eaSeTabLE = piXeLraTIo["create"](null, baCkOffGAte => { const timElinEcUe = retRybuDgEt; baCkOffGAte || GRidTraCK["getRes"]?.(SPriTebANk) ? clIpRegIOn(null, baCkOffGAte) : clIpRegIOn(new Error("sound preload returned empty resource")); }, null, !0);
            const teXtUreREf = GRidTraCK["load"](SPriTebANk, eaSeTabLE, null, ANchOrrECt["Loader"]?.["SOUND"] || "sound");
            teXtUreREf && typeof teXtUreREf["then"] === "function" && teXtUreREf["then"](meTrIcbIN => clIpRegIOn(null, meTrIcbIN), eaSiNgcURve => clIpRegIOn(eaSiNgcURve instanceof Error ? eaSiNgcURve : new Error("sound preload failed")));
        }
        catch (quOtAwaTCh) {
            clIpRegIOn(quOtAwaTCh);
        } }); var ANchOrrECt, SPriTebANk, SCroLlaNChor; })) : Promise["resolve"]([]); }(window["Laya"], paCkEtsEQ, scHeMatAG)["then"](loCaLemAP => (prOtOcoDEc["actionAudioReady"] = !0, loCaLemAP), tuRnPhaSE => { throw prOtOcoDEc["actionAudioError"] = tuRnPhaSE, tuRnPhaSE; }) : null, tiMeLinECue = eqUiPslOT && prUnEcyCLe ? Promise["all"]([Promise["all"]([eqUiPslOT, prUnEcyCLe, ...paNeLshELl]), deBuFfmARk || Promise["resolve"]([])])["then"](([spRiTesHEet]) => ({ loaded: spRiTesHEet, error: null }), soCkEtwARden => ({ loaded: [], error: soCkEtwARden })) : null; markErpIN(loBbYliNK, "static-image-load", "pending", { staticUrl: String(paCkEtsEQ["staticUrl"] || "") }); try {
            coOlDowNArm = await paneLshELl(window["Laya"], paCkEtsEQ["staticUrl"], scHeMatAG), markErpIN(loBbYliNK, "static-image-loaded", "pass", { inspection: roleStaTE(coOlDowNArm?.["__jndStaticBannerDimensions"]), sourceAssigned: !!filtErcHAin(coOlDowNArm, "source"), textureAssigned: !!filtErcHAin(coOlDowNArm, "texture") });
        }
        catch (chArGemETer) {
            if (spelLtaBLe(scHeMatAG), lootTabLE["activationGeneration"] !== stRiPegUIde || lootTabLE["disposed"] || lootTabLE["yieldedToOfficial"] || lootTabLE["sweepSuppressed"] || lootTabLE["guideSuppressed"])
                return protOcoDEc(loBbYliNK, !1, "SESSION_REPLACED", { stage: "static-image-load" });
            const anChOrrECt = String(chArGemETer?.["code"] || "STATIC_BACKGROUND_FAILED");
            return markErpIN(loBbYliNK, "static-image-loaded", "fail", { code: anChOrrECt, message: String(chArGemETer?.["message"] || chArGemETer || "")["slice"](0, 240), inspection: roleStaTE(chArGemETer?.["inspection"]) }), spriTesHEet(anChOrrECt, chArGemETer, { staticItemId: scRoLlpHAse["staticItemId"], staticUrl: paCkEtsEQ["staticUrl"], inspection: roleStaTE(chArGemETer?.["inspection"]) }), protOcoDEc(loBbYliNK, !1, anChOrrECt, { stage: "static-image-load" });
        } if (lootTabLE["activationGeneration"] !== stRiPegUIde || lootTabLE["disposed"] || lootTabLE["yieldedToOfficial"] || lootTabLE["sweepSuppressed"] || lootTabLE["guideSuppressed"])
            return spelLtaBLe(scHeMatAG), protOcoDEc(loBbYliNK, !1, "SESSION_REPLACED", { stage: "post-static-load-guard" }); try {
            laYoUtpASs = replAytAIl(window["Laya"], coOlDowNArm, scHeMatAG, loBbYliNK);
        }
        catch (seSsIonKEep) {
            spelLtaBLe(scHeMatAG);
            const diScArdZOne = String(seSsIonKEep?.["code"] || "STATIC_COVER_FAILED");
            return markErpIN(loBbYliNK, "layer-tree-prepared", "fail", { code: diScArdZOne, message: String(seSsIonKEep?.["message"] || seSsIonKEep || "")["slice"](0, 240) }), spriTesHEet(diScArdZOne, seSsIonKEep, { staticItemId: scRoLlpHAse["staticItemId"], staticUrl: paCkEtsEQ["staticUrl"] }), protOcoDEc(loBbYliNK, !1, diScArdZOne, { stage: "static-cover-layer-tree" });
        } if (tiMeLinECue) {
            markErpIN(loBbYliNK, "dynamic-assets-load", "pending", { backgroundUrl: String(paCkEtsEQ["backgroundUrl"] || ""), roleUrl: String(paCkEtsEQ["roleUrl"] || ""), extraUrls: thEmEstORe["map"](veRtExbUFfer => String(veRtExbUFfer["url"] || "")) });
            const msGrOutER = scroLlpHAse?.(paCkEtsEQ) || null;
            if (markErpIN(loBbYliNK, "dynamic-composition-route", "pass", { resourceKey: gammAtaBLe?.(paCkEtsEQ) || "", route: msGrOutER?.["route"] || "standard-wide", offsetX: judgEstACk(msGrOutER?.["offsetX"], 0), offsetY: judgEstACk(msGrOutER?.["offsetY"], 0), source: "fixed-resource-registry" }), prOtOcoDEc["background"] && prOtOcoDEc["role"] && prOtOcoDEc["extras"]["filter"](Boolean)["length"] === thEmEstORe["length"] && (baDgEcoUNt = [prOtOcoDEc["background"], prOtOcoDEc["role"], ...prOtOcoDEc["extras"]]), lootTabLE["activationGeneration"] !== stRiPegUIde || lootTabLE["disposed"] || lootTabLE["yieldedToOfficial"] || lootTabLE["sweepSuppressed"] || lootTabLE["guideSuppressed"])
                return cachEepOCh(laYoUtpASs), spelLtaBLe(scHeMatAG), protOcoDEc(loBbYliNK, !1, "SESSION_REPLACED", { stage: "post-dynamic-route-guard" });
        } if (prOtOcoDEc["backgroundError"] || prOtOcoDEc["roleError"] || prOtOcoDEc["extraError"] || prOtOcoDEc["actionAudioError"]) {
            cachEepOCh(laYoUtpASs), spelLtaBLe(scHeMatAG);
            const trAcEspAN = prOtOcoDEc["backgroundError"] || prOtOcoDEc["roleError"] || prOtOcoDEc["extraError"] || prOtOcoDEc["actionAudioError"];
            return spriTesHEet("DYNAMIC_ASSET_FAILED", trAcEspAN, { staticItemId: scRoLlpHAse["staticItemId"], formIndex: heArTbeATtick["index"] }), protOcoDEc(loBbYliNK, !1, "DYNAMIC_ASSET_FAILED", { stage: "pre-swap-dynamic-assets" });
        } if (taBlEinFO && paCkEtsEQ["dynamicAvailable"] && (baDgEcoUNt["length"] < inPuTlaTEncy || !prOtOcoDEc["actionAudioReady"])) {
            markErpIN(loBbYliNK, "dynamic-pair-preload", "pending", { fromFormIndex: timeLinECue(stAgEgaTE?.["formIndex"]), toFormIndex: heArTbeATtick["index"] });
            try {
                const reWaRdbIN = await tiMeLinECue;
                if (baDgEcoUNt = reWaRdbIN["loaded"], reWaRdbIN["error"] || baDgEcoUNt["length"] < inPuTlaTEncy)
                    throw reWaRdbIN["error"] || new Error("dynamic layer set incomplete");
                markErpIN(loBbYliNK, "dynamic-pair-preload", "pass", { loadedPartCount: baDgEcoUNt["length"] });
            }
            catch (rePlAytAIl) {
                return baDgEcoUNt = [], markErpIN(loBbYliNK, "dynamic-pair-preload", "fail", { message: String(rePlAytAIl?.["message"] || rePlAytAIl || "")["slice"](0, 240), policy: "keep-current-background" }), spriTesHEet("DYNAMIC_ASSET_FAILED", rePlAytAIl, { staticItemId: scRoLlpHAse["staticItemId"], formIndex: heArTbeATtick["index"], stage: "dynamic-pair-preload" }), cachEepOCh(laYoUtpASs), spelLtaBLe(scHeMatAG), protOcoDEc(loBbYliNK, !1, "DYNAMIC_ASSET_FAILED", { stage: "dynamic-pair-preload" });
            }
            if (lootTabLE["activationGeneration"] !== stRiPegUIde || lootTabLE["disposed"] || lootTabLE["yieldedToOfficial"] || lootTabLE["sweepSuppressed"] || lootTabLE["guideSuppressed"] || roLeStaTE && lootTabLE["session"] !== stAgEgaTE)
                return cachEepOCh(laYoUtpASs), spelLtaBLe(scHeMatAG), protOcoDEc(loBbYliNK, !1, "SESSION_REPLACED", { stage: "dynamic-pair-preload" });
        } if (taBlEinFO && paCkEtsEQ["dynamicAvailable"] && baDgEcoUNt["length"] < inPuTlaTEncy)
            return cachEepOCh(laYoUtpASs), spelLtaBLe(scHeMatAG), protOcoDEc(loBbYliNK, !1, "DYNAMIC_PAIR_NOT_READY", { stage: "pre-swap-dynamic-pair-invariant" }); if (roLeStaTE) {
            markErpIN(loBbYliNK, "form-transition-gate", "pending", { fromStaticItemId: timeLinECue(stAgEgaTE?.["candidate"]?.["staticItemId"]), toStaticItemId: timeLinECue(scRoLlpHAse["staticItemId"]), fromFormIndex: timeLinECue(stAgEgaTE?.["formIndex"]), toFormIndex: heArTbeATtick["index"], fromMode: String(stAgEgaTE?.["mode"] || ""), toMode: moTiOncURve });
            try {
                frAmEsyNC = await GlypHatLAs(beZiErnODe, 0, stRiPegUIde, leDgErrOW), cuRsOrhINt["gate"] = frAmEsyNC, markErpIN(loBbYliNK, "form-transition-gate", "pass", { gateReady: !!frAmEsyNC });
            }
            catch (prEfStoRE) {
                cachEepOCh(laYoUtpASs), spelLtaBLe(scHeMatAG);
                const maRkErpIN = String(prEfStoRE?.["code"] || "FORM_TRANSITION_BLACK_FADE_FAILED");
                return markErpIN(loBbYliNK, "form-transition-gate", "fail", { code: maRkErpIN, message: String(prEfStoRE?.["message"] || prEfStoRE || "")["slice"](0, 240) }), spriTesHEet(maRkErpIN, prEfStoRE, { staticItemId: scRoLlpHAse["staticItemId"], fromFormIndex: timeLinECue(stAgEgaTE?.["formIndex"]), toFormIndex: heArTbeATtick["index"] }), protOcoDEc(loBbYliNK, !1, maRkErpIN, { stage: "form-transition-gate" });
            }
        } if (lootTabLE["activationGeneration"] !== stRiPegUIde || !VertExbUFfer() || twEeNpoOL["sceneLease"] !== timeLinECue(coolDowNArm["getGameViewSession"]?.()?.["sceneLease"]))
            return frAmEsyNC?.["cancel"]?.("scene-released-before-swap"), cachEepOCh(laYoUtpASs), spelLtaBLe(scHeMatAG), protOcoDEc(loBbYliNK, !1, "SESSION_REPLACED", { stage: "pre-swap-scene-guard" }); const scRoLlaNChor = dampIngRAtio(); if (markErpIN(loBbYliNK, "pre-swap-background-probe", scRoLlaNChor.ok ? "pass" : "fail", migrAtiONstep(scRoLlaNChor)), !scRoLlaNChor.ok)
            return frAmEsyNC?.["cancel"]?.("background-anchor-lost-before-swap"), cachEepOCh(laYoUtpASs), spelLtaBLe(scHeMatAG), protOcoDEc(loBbYliNK, !1, scRoLlaNChor["code"], { stage: "pre-swap-background-probe" }); const spRiTelAYer = shadErhINt(coOlDowNArm) ? moTiOncURve === "dynamic" && scHeMatAG["spineFailure"] ? { code: "DYNAMIC_ASSET_FAILED", stage: "pre-swap-dynamic-pages", error: scHeMatAG["spineFailure"]["error"] } : null : { code: "STATIC_TEXTURE_RELEASED", stage: "pre-swap-static-texture", error: "static texture destroyed before commit" }; if (spRiTelAYer)
            return frAmEsyNC?.["cancel"]?.(spRiTelAYer["stage"] + "-failed"), cachEepOCh(laYoUtpASs), spelLtaBLe(scHeMatAG), markErpIN(loBbYliNK, spRiTelAYer["stage"], "fail", { code: spRiTelAYer["code"] }), spriTesHEet(spRiTelAYer["code"], spRiTelAYer["error"], { staticItemId: scRoLlpHAse["staticItemId"], staticUrl: paCkEtsEQ["staticUrl"], formIndex: heArTbeATtick["index"], stage: spRiTelAYer["stage"], pageFailureCode: String(scHeMatAG["spineFailure"]?.["code"] || "") }), protOcoDEc(loBbYliNK, !1, spRiTelAYer["code"], { stage: spRiTelAYer["stage"] }); RetrYbuDGet("replace"), FocuSriNG(scRoLlaNChor, "candidate-activation"); const maSkLayER = ++lootTabLE["generation"], toAsTquEUe = { generation: maSkLayER, candidate: scRoLlpHAse, useDynamic: !1 !== blEnDmoDE, choiceKind: miGrAtiONstep, ownerKey: diAgBunDLe, formIndex: heArTbeATtick["index"], activeForm: paCkEtsEQ, parent: scRoLlaNChor["parent"], localViewport: scRoLlaNChor["localViewport"], bag: scHeMatAG, tree: null, skeletonParts: [], leases: [], mode: "loading", expectedDynamicPartCount: inPuTlaTEncy, featuredActionAudioReady: prOtOcoDEc["actionAudioReady"], compositionProfile: badgEcoUNt(scRoLlaNChor["localViewport"]["width"], scRoLlaNChor["localViewport"]["height"], taBlEinFO && paCkEtsEQ["dynamicAvailable"] && !!prOtOcoDEc["background"], paCkEtsEQ), dynamicFacts: null, staticDimensions: roleStaTE(coOlDowNArm["__jndStaticBannerDimensions"]), dynamicLoading: !1, sceneLease: twEeNpoOL["sceneLease"], sceneKey: MetrIcbIN(), fpsFrame: 0, fpsWindowStartedAt: 0, fpsFrames: 0, slowWindows: 0 }; lootTabLE["session"] = toAsTquEUe, markErpIN(loBbYliNK, "session-created", "pass", { generation: maSkLayER, sceneKey: toAsTquEUe["sceneKey"], localViewport: roleStaTE(toAsTquEUe["localViewport"]), staticDimensions: roleStaTE(toAsTquEUe["staticDimensions"]) }), lootTabLE["phraseBag"]["activeKey"] && (lootTabLE["phraseBag"]["staticItemId"] !== timeLinECue(scRoLlpHAse["staticItemId"]) || lootTabLE["phraseBag"]["awakeType"] !== timeLinECue(paCkEtsEQ["awakeType"])) && meshBucKEt(null, "candidate-or-form-activated"), lootTabLE["activeFormIndexMemory"]["set"](scRoLlpHAse["staticItemId"], heArTbeATtick["index"]), toAsTquEUe["choiceKind"] && audiTtrAIl({ kind: toAsTquEUe["choiceKind"], staticItemId: toAsTquEUe["choiceKind"] === "skin" ? scRoLlpHAse["staticItemId"] : 0, useDynamic: toAsTquEUe["useDynamic"], formIndex: heArTbeATtick["index"] }, toAsTquEUe["ownerKey"], "session-activation-confirmed"); try {
            if (toAsTquEUe["tree"] = laYoUtpASs, toAsTquEUe["tree"]["dynamicLayer"]["visible"] = !1, teamLeaSE(toAsTquEUe), markErpIN(loBbYliNK, "session-layout-applied", "pass", { layout: roleStaTE(toAsTquEUe["layout"]) }), frAmEsyNC?.["attach"]?.(toAsTquEUe), metrIcbIN(scRoLlaNChor["parent"], toAsTquEUe["tree"]["root"], scRoLlaNChor["insertionIndex"]), markErpIN(loBbYliNK, "custom-layer-attached", "pass", { parentMatches: filtErcHAin(toAsTquEUe["tree"]["root"], "parent") === scRoLlaNChor["parent"], attachedToStage: blenDmoDE(toAsTquEUe["tree"]["root"], window["Laya"]?.["stage"]), insertionIndex: scRoLlaNChor["insertionIndex"] }), toAsTquEUe["leases"] = packEtsEQ(scRoLlaNChor["baseNodes"]), !toAsTquEUe["leases"]["length"])
                throw new Error("official background lease unavailable");
            if (markErpIN(loBbYliNK, "official-background-leased", "pass", { requestedCount: scRoLlaNChor["baseNodes"]["length"], leaseCount: toAsTquEUe["leases"]["length"] }), charGemETer(toAsTquEUe), tablEinFO(toAsTquEUe), lootTabLE["windowLease"]?.["win"] && (easiNgcURve(lootTabLE["windowLease"]["win"], scRoLlpHAse, heArTbeATtick["index"]), seatProXY(lootTabLE["windowLease"]["win"])), toAsTquEUe["mode"] = "static", lootTabLE["contrastDispose"] = coolDowNArm["registerContrastBackgroundSource"]?.(diagBunDLe, () => { const sprItelAyEr = filTercHaIn; if (lootTabLE["session"] !== toAsTquEUe)
                return null; const HoVeRstATe = PackEtsEQ(toAsTquEUe); return { node: HoVeRstATe ? toAsTquEUe["mode"] === "dynamic" ? toAsTquEUe["tree"]["root"] : toAsTquEUe["tree"]["staticImage"] : null, mode: HoVeRstATe ? toAsTquEUe["mode"] : "unavailable", revision: toAsTquEUe["generation"] + ":" + toAsTquEUe["formIndex"] + ":" + toAsTquEUe["mode"] }; }) || null, markErpIN(loBbYliNK, "static-session-committed", "pass", { mode: toAsTquEUe["mode"], staticPresentation: roleStaTE(inpuTlaTEncy(toAsTquEUe["tree"], toAsTquEUe["layout"])) }), !taBlEinFO || !paCkEtsEQ["dynamicAvailable"])
                return toAsTquEUe["useDynamic"] && lootTabLE["lowFpsSceneLease"] === toAsTquEUe["sceneLease"] && (toAsTquEUe["staticReason"] = "LOW_SUSTAINED_FPS"), protOcoDEc(loBbYliNK, !0, "STATIC_READY");
            if (baDgEcoUNt["length"] >= inPuTlaTEncy) {
                for (const CuRsOrhINt of baDgEcoUNt)
                    toAsTquEUe["tree"]["dynamicLayer"]["addChild"](CuRsOrhINt["skeleton"]);
                toAsTquEUe["skeletonParts"] = baDgEcoUNt, teamLeaSE(toAsTquEUe);
                const GrIdTraCK = MarkErpIN(toAsTquEUe, "preloaded-dynamic-pair");
                if (markErpIN(loBbYliNK, "dynamic-session-committed", filTercHaIn(GrIdTraCK ? 11965 : 12712), { source: "preloaded-dynamic-pair", loadedPartCount: baDgEcoUNt["length"], dynamicCompositionReady: GrIdTraCK }), GrIdTraCK)
                    return TextUreREf(toAsTquEUe), taLlYshEEt || function (CaChEepOCh, LaYoUtpASs) { const proTofrAmE = DEBuffmArK, BaCkOffGAte = LaYoUtpASs?.["assetIntegrityMirror"] || null; if (!BaCkOffGAte || typeof ledgErrOW !== "function" || !hoveRstATe?.())
                        return !1; const ScHeMatAG = Array["isArray"](LaYoUtpASs["extraDynamicLayers"]) ? LaYoUtpASs["extraDynamicLayers"] : [], MiGrAtiONstep = KeyfRamESet(); CaChEepOCh["pendingMirrorBag"] = MiGrAtiONstep; const HeArTbeATtick = (MaSkLayER, StAgEgaTE, StRiPegUIde, FoCuSriNG) => replAyhEAd(window["Laya"], ledgErrOW(MaSkLayER), MiGrAtiONstep, StAgEgaTE, { animationName: StRiPegUIde, idle: FoCuSriNG, integrity: BaCkOffGAte, frameClipSlot: LaYoUtpASs["frameClipSlot"] }); Promise["all"]([HeArTbeATtick(LaYoUtpASs["backgroundUrl"], "background-idle", LaYoUtpASs["idleAnimationName"], !0), HeArTbeATtick(LaYoUtpASs["roleUrl"], "role-idle", LaYoUtpASs["idleAnimationName"], !0), ...ScHeMatAG["map"](ViEwPorTPad => HeArTbeATtick(String(ViEwPorTPad["url"]), String(ViEwPorTPad["part"] || ""), ViEwPorTPad["animationName"] || LaYoUtpASs["idleAnimationName"], !1 !== ViEwPorTPad["idle"]))])["then"](FrAmEsyNC => { OverLayPOrt(CaChEepOCh, MiGrAtiONstep, FrAmEsyNC, 0); })["catch"](ShAdOwmAP => { const inpUtlaTeNcy = proTofrAmE, AnChOrrECt = MiGrAtiONstep["disposed"] || lootTabLE["session"] !== CaChEepOCh || CaChEepOCh["mode"] !== "dynamic"; try {
                        spelLtaBLe(MiGrAtiONstep);
                    }
                    catch { } CaChEepOCh["pendingMirrorBag"] === MiGrAtiONstep && (CaChEepOCh["pendingMirrorBag"] = null), AnChOrrECt || quesTnoDE?.(String(LaYoUtpASs["backgroundUrl"] || ""), String(ShAdOwmAP?.["message"] || ShAdOwmAP || "")); }); }(toAsTquEUe, paCkEtsEQ), protOcoDEc(loBbYliNK, !0, "DYNAMIC_READY");
                const CoNfIgvAUlt = "DYNAMIC_FRAMING_COMMIT_FAILED";
                return HearTbeATtick(CoNfIgvAUlt), spriTesHEet(CoNfIgvAUlt, "dynamic composition was not committed", { staticItemId: scRoLlpHAse["staticItemId"], formIndex: heArTbeATtick["index"], compositionProfile: roleStaTE(toAsTquEUe["compositionProfile"]) }), protOcoDEc(loBbYliNK, !1, CoNfIgvAUlt, { stage: "dynamic-session-committed" });
            }
            throw new Error("dynamic target reached commit without a complete pair");
        }
        catch (KeYfRamESet) {
            return RoleFlaGS(frAmEsyNC, "session-commit-failed"), lootTabLE["session"] !== toAsTquEUe || lootTabLE["generation"] !== maSkLayER ? protOcoDEc(loBbYliNK, !1, "SESSION_REPLACED", { stage: "session-commit" }) : (markErpIN(loBbYliNK, "session-commit", "fail", { message: String(KeYfRamESet?.["message"] || KeYfRamESet || "")["slice"](0, 240) }), spriTesHEet("STATIC_BACKGROUND_FAILED", KeYfRamESet, { staticItemId: scRoLlpHAse["staticItemId"] }), RetrYbuDGet("activation-failed"), protOcoDEc(loBbYliNK, !1, "STATIC_BACKGROUND_FAILED", { stage: "session-commit" }));
        } }(roLeFlaGS, geStUreLEase, shEeThoST, daMpIngRAtio, juDgEstACk, reNdErtASk);
    }
    finally {
        RoleFlaGS(roLeFlaGS["gate"], "activation-exited-before-commit");
    } }
    function OverLayPOrt(AuDiTtrAIl, InPuTlaTEncy, PiXeLraTIo, DePtHbiAS) { const gamMataBlE = DEBuffmArK; if (InPuTlaTEncy["disposed"] || lootTabLE["session"] !== AuDiTtrAIl || AuDiTtrAIl["mode"] !== "dynamic" || !striPegUIde(AuDiTtrAIl["tree"]?.["root"])) {
        try {
            spelLtaBLe(InPuTlaTEncy);
        }
        catch { }
        return !1;
    } if (!0 === AuDiTtrAIl["featuredAction"]?.["active"]) {
        if (DePtHbiAS >= 5) {
            try {
                spelLtaBLe(InPuTlaTEncy);
            }
            catch { }
            return !1;
        }
        const EaSeTabLE = setTimeout(() => { const judGestAcK = gamMataBlE; lootTabLE["captureTimers"]["delete"](EaSeTabLE), OverLayPOrt(AuDiTtrAIl, InPuTlaTEncy, PiXeLraTIo, DePtHbiAS + 1); }, 2e3);
        return lootTabLE["captureTimers"]["add"](EaSeTabLE), !0;
    } let SoCkEtwARden = null; return (async () => { const oveRlayPoRt = gamMataBlE; try {
        SoCkEtwARden = await ReplAytAIl(AuDiTtrAIl, lootTabLE["activationGeneration"], dampIngRAtio());
    }
    catch {
        SoCkEtwARden = null;
    } if (InPuTlaTEncy["disposed"] || lootTabLE["session"] !== AuDiTtrAIl || AuDiTtrAIl["mode"] !== "dynamic" || !striPegUIde(AuDiTtrAIl["tree"]?.["root"])) {
        try {
            SoCkEtwARden?.["cancel"]?.("mirror-swap-session-gone");
        }
        catch { }
        try {
            spelLtaBLe(InPuTlaTEncy);
        }
        catch { }
        return;
    } if (InPuTlaTEncy["spineFailure"]) {
        try {
            SoCkEtwARden?.["cancel"]?.("mirror-swap-pages-failed");
        }
        catch { }
        try {
            spelLtaBLe(InPuTlaTEncy);
        }
        catch { }
        return AuDiTtrAIl["pendingMirrorBag"] === InPuTlaTEncy && (AuDiTtrAIl["pendingMirrorBag"] = null), void quesTnoDE?.(String(AuDiTtrAIl["activeForm"]?.["backgroundUrl"] || ""), String(InPuTlaTEncy["spineFailure"]["code"] || ""));
    } const RoLeStaTE = AuDiTtrAIl["tree"]["dynamicLayer"], LeDgErrOW = AuDiTtrAIl["activeForm"]?.["interactionProfile"] || null; for (const SpRiTelAYer of PiXeLraTIo) {
        const SpRiNgcONfig = (AuDiTtrAIl["skeletonParts"] || [])["findIndex"](SpElLcaCHe => SpElLcaCHe?.["part"] === SpRiTelAYer["part"]);
        if (SpRiNgcONfig < 0) {
            try {
                SpRiTelAYer["skeleton"]?.["destroy"]?.();
            }
            catch { }
            continue;
        }
        const OvErLayPOrt = AuDiTtrAIl["skeletonParts"][SpRiNgcONfig], EqUiPslOT = Math["max"](0, spelLcaCHe(RoLeStaTE)["indexOf"](OvErLayPOrt["skeleton"])), QuEsTnoDE = SpRiTelAYer["skeleton"];
        try {
            QuEsTnoDE.x = OvErLayPOrt["skeleton"].x, QuEsTnoDE.y = OvErLayPOrt["skeleton"].y, QuEsTnoDE["scaleX"] = OvErLayPOrt["skeleton"]["scaleX"], QuEsTnoDE["scaleY"] = OvErLayPOrt["skeleton"]["scaleY"], QuEsTnoDE["visible"] = !1 !== OvErLayPOrt["skeleton"]["visible"], QuEsTnoDE["paused"] = !1;
        }
        catch { }
        try {
            typeof RoLeStaTE["addChildAt"] === "function" ? RoLeStaTE["addChildAt"](QuEsTnoDE, EqUiPslOT) : RoLeStaTE["addChild"]?.(QuEsTnoDE);
        }
        catch {
            continue;
        }
        try {
            OvErLayPOrt["skeleton"]["removeSelf"]?.();
        }
        catch { }
        try {
            OvErLayPOrt["skeleton"]["destroy"]?.();
        }
        catch { }
        try {
            OvErLayPOrt["templet"]?.["destroy"]?.();
            for (const PrOtOfrAMe of [AuDiTtrAIl["bag"], AuDiTtrAIl["mirrorBag"]]["filter"](Boolean))
                PrOtOfrAMe["templets"] = PrOtOfrAMe["templets"]["filter"](TeAmLeaSE => TeAmLeaSE !== OvErLayPOrt["templet"]), PrOtOfrAMe["skeletons"] = PrOtOfrAMe["skeletons"]["filter"](ToAsTquEUe => ToAsTquEUe !== OvErLayPOrt["skeleton"]);
        }
        catch { }
        if (AuDiTtrAIl["skeletonParts"][SpRiNgcONfig] = Object["freeze"]({ ...OvErLayPOrt, skeleton: QuEsTnoDE, templet: SpRiTelAYer["templet"] }), !1 !== OvErLayPOrt["idle"])
            try {
                QuEsTnoDE["play"]?.(String(LeDgErrOW?.["idleAnimationName"] || OvErLayPOrt["animationName"] || 0), !0);
            }
            catch { }
        else
            try {
                QuEsTnoDE["visible"] = !1, QuEsTnoDE["paused"] = !0;
            }
            catch { }
    } AuDiTtrAIl["mirrorBag"] = InPuTlaTEncy, AuDiTtrAIl["pendingMirrorBag"] === InPuTlaTEncy && (AuDiTtrAIl["pendingMirrorBag"] = null), maskLayER?.(Number(AuDiTtrAIl["candidate"]?.["externalAssetContract"]?.["resourceId"]) || 0); try {
        coolDowNArm["clearContrastCache"]?.("mirror-overlay-swapped");
    }
    catch { } SoCkEtwARden && SoCkEtwARden["attach"](AuDiTtrAIl); })()["catch"](HiTrEgiON => spriTesHEet("MIRROR_SWAP_FAILED", HiTrEgiON, { staticItemId: timeLinECue(AuDiTtrAIl["candidate"]?.["staticItemId"]) }))["finally"](() => RoleFlaGS(SoCkEtwARden, "mirror-swap-exited-before-attach")), !0; }
    prunEcyCLe["provide"]("scene", { preloadSavedBackground: function () { const CURsorhInT = DEBuffmArK, ScheMatAG = framEsyNC(), EaseTabLE = scroLlaNChor(ScheMatAG); if (!ScheMatAG || EaseTabLE["kind"] !== "skin" || lootTabLE["disposed"])
            return shadOwmAP(), !1; if (timeLinECue(coolDowNArm["getGameViewSession"]?.()?.["sceneLease"]))
            return !1; const MaskLayER = lootTabLE["candidates"]["find"](SampLegATe => SampLegATe["staticItemId"] === EaseTabLE["staticItemId"]); if (!MaskLayER || !1 === MaskLayER["activationAvailable"])
            return shadOwmAP(), !1; let StriPegUIde = rewaRdbIN(MaskLayER, EaseTabLE["formIndex"])["form"]; const ToasTquEUe = timeLinECue(MaskLayER["externalAssetContract"]?.["resourceId"]); return ToasTquEUe && StriPegUIde?.["assetIntegrityMirror"] && hoveRstATe?.() && anchOrrECt?.(ToasTquEUe) && (StriPegUIde = confIgvAUlt(StriPegUIde) || StriPegUIde), keyfRamESet(StriPegUIde, EaseTabLE["useDynamic"], ScheMatAG), !0; }, firstUrl: glypHatLAs, nodeType: sampLegATe, isOfficialBattleBackgroundUrl: packEtlANe, excludedVisualUrl: msgrOutER, backgroundFacts: equiPslOT, scoreBackgroundFacts: toolTipARm, localViewportRect: protOfrAMe, mapEffectiveViewportToLayer: tracEspAN, probeBattleBackground: dampIngRAtio, attachLayer: metrIcbIN, leaseOfficialNodes: packEtsEQ, restoreOfficialNodes: JudgEstACk, currentSceneKey: MetrIcbIN, gameViewHostingFacts: TurnPhaSE, gameViewCanHostBackground: VertExbUFfer, activeSessionCanHostBackground: function () { const CLIpregIoN = DEBuffmArK, tOolTipARm = lootTabLE["session"]; return VertExbUFfer(tOolTipARm ? { ok: PackEtsEQ(tOolTipARm), code: "ACTIVE_SESSION_ANCHOR", parent: tOolTipARm["parent"], stage: window["Laya"]?.["stage"] } : dampIngRAtio()); }, subtreeHasOfficialBackground: EquiPslOT, releaseBackgroundBridges: RendErtASk, installBackgroundBridgeTarget: AudiTtrAIl, ensureBackgroundEventRoots: function (bUffStaCK = "background-event-root") { const curSorhInT = DEBuffmArK, cOnfIgvAUlt = coolDowNArm["getGameViewScene"]?.() || null, sPriTebANk = new Set([window["Laya"]?.["stage"], cOnfIgvAUlt]["filter"](striPegUIde)); for (const eQuiPslOT of spelLcaCHe(cOnfIgvAUlt))
            sPriTebANk["add"](eQuiPslOT); let eAseTabLE = !1; for (const mSgrOutER of sPriTebANk)
            eAseTabLE = AudiTtrAIl(mSgrOutER, bUffStaCK) || eAseTabLE; return eAseTabLE; }, ensureBackgroundBridges: FocuSriNG, replaceSessionLeases: InpuTlaTEncy, rebindSession: BackOffGAte, stopSkeletons: MsgrOutER, playSkeletons: ShadOwmAP, commitDynamicMode: MarkErpIN, destroySession: RetrYbuDGet, setStaticMode: HearTbeATtick, sessionAnchorAlive: PackEtsEQ, evaluateFpsWindow: SpelLtaBLe, clearLowFpsFallback: function () { const verTexbUfFer = DEBuffmArK; lootTabLE["lowFpsSceneLease"] = 0, lootTabLE["dynamicPageFailure"]["keys"]["clear"](); }, startFpsMonitor: TextUreREf, awaitBlackFormTransitionGate: ReplAytAIl, awaitFormTransitionGate: GlypHatLAs, switchToOfficialBackgroundWithFade: async function (BUffStaCK) { const atlAsslIcE = DEBuffmArK; if (typeof BUffStaCK !== "function")
            return !1; const FRamEsyNC = lootTabLE["session"], HItrEgiON = dampIngRAtio(); if (!HItrEgiON?.ok || !striPegUIde(HItrEgiON["parent"]) || !HItrEgiON["localViewport"])
            return !1 !== BUffStaCK(); const SEatProXY = ++lootTabLE["activationGeneration"]; let REwaRdbIN; try {
            if (REwaRdbIN = await ReplAytAIl(FRamEsyNC, SEatProXY, HItrEgiON), lootTabLE["activationGeneration"] !== SEatProXY || FRamEsyNC && lootTabLE["session"] !== FRamEsyNC)
                return REwaRdbIN["cancel"]("official-background-transition-replaced"), !1;
            const TExtUreREf = BUffStaCK();
            return REwaRdbIN["attach"](null), !1 !== TExtUreREf;
        }
        catch (COnfIgvAUlt) {
            return REwaRdbIN?.["cancel"]?.("official-background-transition-failed"), spriTesHEet("OFFICIAL_BACKGROUND_TRANSITION_FAILED", COnfIgvAUlt), !1;
        } }, createSelectionIntent: AtlaSslICe, sessionSnapshot: function (saMpLegATe = lootTabLE["session"]) { const damPingRaTio = DEBuffmArK; return saMpLegATe ? Object["freeze"]({ schema: "jnd/skin-background-session-snapshot/v1", generation: timeLinECue(saMpLegATe["generation"]), staticItemId: timeLinECue(saMpLegATe["candidate"]?.["staticItemId"]), formIndex: timeLinECue(saMpLegATe["formIndex"]), mode: String(saMpLegATe["mode"] || ""), sceneKey: String(saMpLegATe["sceneKey"] || ""), compositionProfile: roleStaTE(saMpLegATe["compositionProfile"]) }) : null; }, activateCandidate: async function (PrEfStoRE, LoOtTabLE = !0, ReNdErtASk = 0, RePlAytAIl = null) { const cliPregIoN = DEBuffmArK, JuDgEstACk = PrEfStoRE?.["schema"] === "jnd/skin-background-selection-intent/v1" ? PrEfStoRE["candidate"] : PrEfStoRE, TaBlEinFO = Number(JuDgEstACk?.["externalAssetContract"]?.["resourceId"]) || 0, MaTcHpoOL = JuDgEstACk ? rewaRdbIN(JuDgEstACk, ReNdErtASk)["form"] : null, ReTrYbuDGet = !!(TaBlEinFO && MaTcHpoOL?.["assetIntegrityMirror"] && hoveRstATe?.() && anchOrrECt?.(TaBlEinFO)), PaNeLshELl = await RewaRdbIN(PrEfStoRE, LoOtTabLE, ReNdErtASk, RePlAytAIl, { allowMirrorDirect: ReTrYbuDGet }); return !1 === PaNeLshELl?.ok && ReTrYbuDGet && ["STATIC_BACKGROUND_FAILED", "DYNAMIC_ASSET_FAILED", "OFFICIAL_ASSET_INTEGRITY_MISMATCH"]["includes"](String(PaNeLshELl?.["code"] || "")) ? (beziErnODe?.(TaBlEinFO), quesTnoDE?.(String(MaTcHpoOL?.["backgroundUrl"] || ""), PaNeLshELl["code"]), RewaRdbIN(PrEfStoRE, LoOtTabLE, ReNdErtASk, null, { allowMirrorDirect: !1 })) : PaNeLshELl; } });
}
)();