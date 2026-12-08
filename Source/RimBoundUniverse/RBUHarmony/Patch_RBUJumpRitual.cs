using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// VGE CH1 moves tile selection BEFORE the GravshipLaunch ritual and
    /// replaces PreLaunchConfirmation's launchAction with its own executor.
    /// For RBU jumps we keep the ritual but swap that action for RBU travel.
    /// All VGE types are soft-referenced by name so the mod loads without VGE.
    /// </summary>
    [HarmonyPatch(typeof(Precept_Ritual), "ShowRitualBeginWindow")]
    internal static class Patch_RBUJumpRitualStart
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Precept_Ritual __instance, TargetInfo targetInfo,
            RitualObligation forObligation, Pawn selectedPawn, Dictionary<string, Pawn> forcedForRole)
        {
            if (RBUGravshipLaunchState.Active == null || !RBUGravEngineSet.VgeActive) return true;
            try
            {
                Type patchType = AccessTools.TypeByName(
                    "VanillaGravshipExpanded.Dialog_BeginRitual_ShowRitualBeginWindow_Patch");
                Type settleType = AccessTools.TypeByName(
                    "VanillaGravshipExpanded.SettlementProximityGoodwillUtility_CheckConfirmSettle_Patch");
                if (patchType == null) return true;

                FieldInfo stateField = patchType.GetField("state",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (stateField != null && stateField.GetValue(null) == null)
                {
                    // VGE 1.7 declares this at namespace level, not nested in
                    // Dialog_BeginRitual_ShowRitualBeginWindow_Patch. Looking only
                    // for a nested type silently skipped VGE's ritual state, so
                    // the launch jumped straight into tile picking without the
                    // launch ritual (and without boarding wandering pawns).
                    Type stateType = AccessTools.TypeByName("VanillaGravshipExpanded.GravshipLaunchState") ??
                                     patchType.GetNestedType("GravshipLaunchState",
                                         BindingFlags.Public | BindingFlags.NonPublic);
                    if (stateType != null)
                    {
                        ConstructorInfo ctor = stateType.GetConstructors(
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).FirstOrDefault();
                        if (ctor != null)
                        {
                            object[] args = { __instance, targetInfo, forObligation, selectedPawn, forcedForRole, PlanetTile.Invalid };
                            stateField.SetValue(null, ctor.Invoke(args));
                        }
                    }
                }
                if (settleType != null)
                {
                    FieldInfo tileField = settleType.GetField("targetTile",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (tileField != null && targetInfo.Map != null)
                        tileField.SetValue(null, targetInfo.Map.Tile);
                }
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Could not prepare VGE ritual state: " + ex.Message);
            }
            return true;
        }
    }

    /// <summary>Vanilla path: the ritual's launchAction re-enters tile picking.</summary>
    [HarmonyPatch(typeof(CompPilotConsole), "StartChoosingDestination_NewTemp")]
    internal static class Patch_RBUJumpVanillaTilePicker
    {
        private static bool Prefix()
        {
            if (RBUGravshipLaunchState.Active == null) return true;
            RBUGravshipLaunchUtility.Execute(RBUGravshipLaunchState.Active);
            return false;
        }
    }

    /// <summary>VGE CH1 path: the launchAction calls this static executor instead.</summary>
    [HarmonyPatch("VanillaGravshipExpanded.GravshipUtility_PreLaunchConfirmation_Patch", "ExecuteGravshipLaunch")]
    internal static class Patch_RBUJumpVgeExecutor
    {
        private static bool Prepare()
        {
            return RBUGravEngineSet.VgeActive;
        }

        private static bool Prefix()
        {
            if (RBUGravshipLaunchState.Active == null) return true;
            RBUGravshipLaunchUtility.Execute(RBUGravshipLaunchState.Active);
            return false;
        }
    }

    /// <summary>
    /// VGE CH1 replaces the ritual target filter with
    /// RitualObligationTargetWorker_GravshipLaunchSpecificConsole, whose
    /// CanUseTargetInternal rejects any target while >=2 engines are present.
    /// Once RBU_AdvancedGravJump is researched that specific rejection must be
    /// lifted; all other VGE checks (active gravship, running ritual, ...) stay.
    /// RBU jumps additionally accept VGE's own pilot console defs.
    /// </summary>
    [HarmonyPatch("VanillaGravshipExpanded.RitualObligationTargetWorker_GravshipLaunchSpecificConsole", "CanUseTargetInternal")]
    internal static class Patch_VgeRitualTargetMultiEngine
    {
        private static bool Prepare()
        {
            return RBUGravEngineSet.VgeActive;
        }

        private static void Postfix(TargetInfo target, ref RitualTargetUseReport __result)
        {
            if (__result.canUse || !RBUGravEngineSet.AdvancedDone) return;

            bool rbuJump = RBUGravshipLaunchState.Active != null && target.HasThing &&
                           target.Thing.TryGetComp<CompPilotConsole>() != null;
            if (!rbuJump)
            {
                if (__result.failReason == null) return;
                string multiEngineReason = Translator
                    .Translate("VGE_MultipleGravEnginesPresent").CapitalizeFirst().ToString();
                if (!string.Equals(__result.failReason, multiEngineReason, StringComparison.Ordinal)) return;
            }

            __result = true;
        }
    }

    /// <summary>Keep several days of charging when the ritual itself is interrupted.</summary>
    [HarmonyPatch(typeof(RitualOutcomeEffectWorker_GravshipLaunch), "Apply")]
    internal static class Patch_RBUJumpRitualOutcome
    {
        private static void Prefix(float progress)
        {
            if (progress < 1f && RBUGravshipLaunchState.Active != null)
            {
                WorldComponent_RBUJumpChargeState charge = WorldComponent_RBUJumpChargeState.Instance;
                if (charge != null) charge.RestoreReadyIfInterrupted();
                RBUGravshipLaunchUtility.Clear();
            }
        }

        private static void Postfix(float progress, Dictionary<Pawn, int> totalPresence,
            LordJob_Ritual jobRitual)
        {
            RBUGravshipLaunchState state = RBUGravshipLaunchState.Active;
            if (state == null || jobRitual == null) return;
            Building_GravEngine engine = state.Primary;
            if (engine == null || engine.launchInfo == null) return;
            state.RitualQuality = engine.launchInfo.quality;
            state.Pilot = engine.launchInfo.pilot;
            state.Copilot = engine.launchInfo.copilot;
        }
    }
}
