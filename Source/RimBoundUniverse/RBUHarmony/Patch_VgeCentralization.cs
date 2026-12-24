using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// L2: VGE soft-compat centralization. Only patches VGE types by string
    /// when either VGE chapter is active; all state is kept on the RBU primary
    /// engine so VGE's single-engine assumptions match the centralized drive.
    /// </summary>
    [HarmonyPatch("VanillaGravshipExpanded.CompMultipleGravEnginesHandler", "get_MultipleGravEnginesPresent")]
    internal static class Patch_VgeMultipleEnginesPresent
    {
        private static bool Prepare() { return RBUGravEngineSet.VgeActive; }

        private static void Postfix(ref bool __result)
        {
            if (__result && RBUGravEngineSet.AdvancedDone) __result = false;
        }
    }

    [HarmonyPatch("VanillaGravshipExpanded.GravEngineTracker", "GetPlayerGravEngine")]
    internal static class Patch_VgeTrackerPrimary
    {
        private static bool Prepare() { return RBUGravEngineSet.VgeActive; }

        private static void Postfix(ref Building_GravEngine __result)
        {
            if (!RBUGravEngineSet.AdvancedDone) return;
            if (__result != null)
            {
                if (__result.Map != null)
                {
                    List<Building_GravEngine> engines = RBUGravEngineSet.Collect(__result.Map);
                    if (engines != null && engines.Count > 1) __result = engines[0];
                }
                return;
            }
            Building_GravEngine primary = RBUGravEngineSet.PrimaryForCurrentPlayer();
            if (primary != null) __result = primary;
        }
    }

    [HarmonyPatch("VanillaGravshipExpanded.ITab_GravshipFuel", "get_GravEngine")]
    internal static class Patch_VgeFuelTabEngine
    {
        private static bool Prepare() { return RBUGravEngineSet.VgeActive; }

        private static void Postfix(ref Building_GravEngine __result)
        {
            if (__result == null || __result.Map == null || !RBUGravEngineSet.AdvancedDone) return;
            List<Building_GravEngine> engines = RBUGravEngineSet.Collect(__result.Map);
            if (engines != null && engines.Count > 1 && engines[0] != __result)
                __result = engines[0];
        }
    }

    /// <summary>
    /// VGE's engine power plant reads its own SubstructureSupport/ValidSubstructure.
    /// With centralization the primary should produce the combined nominal output
    /// of all engines scaled by the aggregate hull efficiency; secondary plants
    /// produce nothing so the total is not double-counted.
    /// </summary>
    [HarmonyPatch("VanillaGravshipExpanded.CompPowerPlantGravEngine", "get_DesiredPowerOutput")]
    internal static class Patch_VgePowerPlantCentral
    {
        private static bool Prepare() { return RBUGravEngineSet.VgeActive; }

        private static void Postfix(ThingComp __instance, ref float __result)
        {
            Building_GravEngine engine = __instance == null ? null : __instance.parent as Building_GravEngine;
            if (engine == null || engine.Map == null || engine.Faction != Faction.OfPlayer) return;
            List<Building_GravEngine> engines;
            if (!RBUGravshipLinkRules.TryGetCentralizedEngines(engine, out engines)) return;
            if (engines[0] != engine)
            {
                __result = 0f;
                return;
            }

            float totalNominal = 0f;
            for (int i = 0; i < engines.Count; i++)
            {
                Building_GravEngine other = engines[i];
                if (other == null) continue;
                CompPowerTrader power = other.TryGetComp<CompPowerTrader>();
                if (power == null || power.Props == null) continue;
                float consumption = power.Props.PowerConsumption;
                if (consumption < 0f) totalNominal += -consumption;
            }
            float support = engine.GetStatValue(StatDefOf.SubstructureSupport, true, 2000);
            if (support <= 0f)
            {
                __result = 0f;
                return;
            }
            int cells = engine.ValidSubstructure.Count;
            __result = Mathf.Max(totalNominal * (1f - (float)cells / support), 0f);
        }
    }

    [HarmonyPatch]
    internal static class Patch_VgeHeatManagerRedirect
    {
        private static bool Prepare()
        {
            return RBUGravEngineSet.VgeActive && TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            Type type = AccessTools.TypeByName("VanillaGravshipExpanded.CompHeatManager");
            return type == null
                ? null
                : AccessTools.Method(type, "AddHeat",
                    new[] { typeof(float), typeof(bool), typeof(bool), typeof(bool) });
        }

        private static bool Prefix(ThingComp __instance, float amount,
            bool applyHeatMultiplier, bool applyToShip, bool storeExcess, ref float __result)
        {
            float result;
            if (!VgeCompat.TryRedirectHeatAdd(__instance, amount,
                    applyHeatMultiplier, applyToShip, storeExcess, out result))
                return true;
            __result = result;
            return false;
        }
    }

    [HarmonyPatch("VanillaGravshipExpanded.CompGravEngineHaze", "CompTick")]
    internal static class Patch_VgeHazePrimaryOnly
    {
        private static bool Prepare() { return RBUGravEngineSet.VgeActive; }

        private static bool Prefix(ThingComp __instance)
        {
            Building_GravEngine engine = __instance == null ? null : __instance.parent as Building_GravEngine;
            if (engine == null) return true;
            List<Building_GravEngine> engines;
            if (!RBUGravshipLinkRules.TryGetCentralizedEngines(engine, out engines)) return true;
            return engines[0] == engine;
        }
    }
}
