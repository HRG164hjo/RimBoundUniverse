using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// L1 friend-compat: route every gravship facility link to the primary
    /// engine and aggregate each facility def's maxSimultaneous cap across the
    /// engine array. Secondary engines keep their links empty.
    /// </summary>
    [HarmonyPatch(typeof(CompAffectedByFacilities), nameof(CompAffectedByFacilities.CanLinkTo))]
    internal static class Patch_GravFacilityEngineCanLinkTo
    {
        private static bool Prefix(CompAffectedByFacilities __instance, Thing facility, ref bool __result)
        {
            ThingWithComps parent = __instance == null ? null : __instance.parent;
            Building_GravEngine engine = parent as Building_GravEngine;
            if (engine == null || facility == null) return true;
            if (facility.TryGetComp<CompGravshipFacility>() == null) return true;
            List<Building_GravEngine> engines;
            if (!RBUGravshipLinkRules.TryGetCentralizedEngines(engine, out engines)) return true;
            __result = RBUGravshipLinkRules.CanLink(__instance, engine, facility, engines);
            return false;
        }
    }

    [HarmonyPatch(typeof(CompAffectedByFacilities), nameof(CompAffectedByFacilities.CanPotentiallyLinkTo))]
    internal static class Patch_GravFacilityEngineCanPotentiallyLinkTo
    {
        private static bool Prefix(CompAffectedByFacilities __instance, ThingDef facilityDef,
            IntVec3 facilityPos, Rot4 facilityRot, ref bool __result)
        {
            ThingWithComps parent = __instance == null ? null : __instance.parent;
            Building_GravEngine engine = parent as Building_GravEngine;
            if (engine == null || facilityDef == null) return true;
            if (!RBUGravshipLinkRules.IsGravshipFacilityDef(facilityDef)) return true;
            List<Building_GravEngine> engines;
            if (!RBUGravshipLinkRules.TryGetCentralizedEngines(engine, out engines)) return true;
            if (engines[0] != engine)
            {
                __result = false;
                return false;
            }
            __result = RBUGravshipLinkRules.CanPotentiallyLink(engine, facilityDef, facilityPos,
                facilityRot, engines);
            return false;
        }
    }

    /// <summary>
    /// Vanilla Notify_NewLink supplants extra same-def facilities using the
    /// single-engine maxSimultaneous. The aggregated cap is already enforced by
    /// CanLinkTo, so add the link directly and skip the single-engine supplant.
    /// </summary>
    [HarmonyPatch(typeof(CompAffectedByFacilities), nameof(CompAffectedByFacilities.Notify_NewLink))]
    internal static class Patch_GravFacilityEngineNotifyNewLink
    {
        private static bool Prefix(CompAffectedByFacilities __instance, Thing facility)
        {
            ThingWithComps parent = __instance == null ? null : __instance.parent;
            Building_GravEngine engine = parent as Building_GravEngine;
            if (engine == null || facility == null) return true;
            if (facility.TryGetComp<CompGravshipFacility>() == null) return true;
            List<Building_GravEngine> engines;
            if (!RBUGravshipLinkRules.TryGetCentralizedEngines(engine, out engines)) return true;

            List<Thing> linked = __instance.LinkedFacilitiesListForReading;
            if (linked == null) return false;
            for (int i = 0; i < linked.Count; i++)
            {
                if (linked[i] == facility)
                {
                    Log.Error("Notify_NewLink was called but the link is already here.");
                    return false;
                }
            }
            if (engines[0] == engine) linked.Add(facility);
            return false;
        }
    }

    [HarmonyPatch(typeof(CompAffectedByFacilities), "LinkToNearbyFacilities")]
    internal static class Patch_GravFacilityEngineLinkNearby
    {
        private static bool Prefix(CompAffectedByFacilities __instance)
        {
            ThingWithComps parent = __instance == null ? null : __instance.parent;
            Building_GravEngine engine = parent as Building_GravEngine;
            if (engine == null) return true;
            List<Building_GravEngine> engines;
            if (!RBUGravshipLinkRules.TryGetCentralizedEngines(engine, out engines)) return true;
            RBUGravshipLinkRules.RebuildEngineLinks(__instance, engine, engines);
            return false;
        }
    }

    /// <summary>
    /// Facility placement only needs to be in range of ANY engine of the
    /// drive array (vanilla loops only ThingDefOf.GravEngine and therefore
    /// misses VGE engines too).
    /// </summary>
    [HarmonyPatch(typeof(PlaceWorker_InRangeOfGravEngine), nameof(PlaceWorker_InRangeOfGravEngine.AllowsPlacing))]
    internal static class Patch_PlaceWorkerInRangeOfGravEngine
    {
        private static bool Prefix(BuildableDef checkingDef, IntVec3 loc, Map map, ref AcceptanceReport __result)
        {
            if (checkingDef == null || map == null) return true;
            List<Building_GravEngine> engines;
            if (!RBUGravshipLinkRules.TryGetCentralizedEngines(map, out engines)) return true;
            ThingDef thingDef = checkingDef as ThingDef;
            CompProperties_GravshipFacility props = thingDef == null
                ? null : thingDef.GetCompProperties<CompProperties_GravshipFacility>();
            if (props == null) return true;
            for (int i = 0; i < engines.Count; i++)
            {
                Building_GravEngine engine = engines[i];
                if (engine == null || !engine.Spawned) continue;
                if (loc.InHorDistOf(engine.Position, props.maxDistance))
                {
                    __result = AcceptanceReport.WasAccepted;
                    return false;
                }
            }
            __result = "MessageMustBePlacedInRangeOfGravEngine".Translate();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlaceWorker_InRangeOfGravEngine), nameof(PlaceWorker_InRangeOfGravEngine.DrawGhost))]
    internal static class Patch_PlaceWorkerRangeGhost
    {
        private static bool Prefix(ThingDef def, IntVec3 center)
        {
            if (def == null) return true;
            Map map = Find.CurrentMap;
            if (map == null) return true;
            List<Building_GravEngine> engines;
            if (!RBUGravshipLinkRules.TryGetCentralizedEngines(map, out engines)) return true;
            CompProperties_GravshipFacility props = def.GetCompProperties<CompProperties_GravshipFacility>();
            if (props == null) return true;
            bool inRange = false;
            for (int i = 0; i < engines.Count; i++)
            {
                Building_GravEngine engine = engines[i];
                if (engine == null || !engine.Spawned) continue;
                if (center.InHorDistOf(engine.Position, props.maxDistance))
                {
                    inRange = true;
                    break;
                }
            }
            Building_GravEngine primary = engines[0];
            if (primary != null)
            {
                GenDraw.DrawLineBetween(color: inRange ? SimpleColor.Green : SimpleColor.Red,
                    A: center.ToVector3Shifted(), B: primary.TrueCenter());
            }
            return false;
        }
    }

    /// <summary>
    /// Engine construction/destruction changes the drive array and possibly the
    /// primary; rebuild facility links once the current map action finishes.
    /// </summary>
    [HarmonyPatch(typeof(Building_GravEngine), "SpawnSetup")]
    internal static class Patch_GravEngineSpawnSetup
    {
        private static void Postfix(Building_GravEngine __instance)
        {
            if (__instance == null || __instance.Map == null || __instance.Faction != Faction.OfPlayer) return;
            if (!RBUGravEngineSet.AdvancedDone) return;
            RBUGravshipFacilityLinks.ScheduleEngineSetSync(__instance.Map, "engine-spawned");
        }
    }

    [HarmonyPatch(typeof(Building_GravEngine), "DeSpawn")]
    internal static class Patch_GravEngineDeSpawn
    {
        private static void Prefix(Building_GravEngine __instance, out Map __state)
        {
            __state = __instance == null ? null : __instance.Map;
        }

        private static void Postfix(Map __state)
        {
            if (__state == null || __state.Disposed) return;
            if (!RBUGravEngineSet.AdvancedDone) return;
            RBUGravshipFacilityLinks.ScheduleEngineSetSync(__state, "engine-removed");
        }
    }
}
