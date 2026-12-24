using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// L1 centralization: all gravship facility links belong to the primary
    /// engine, so its CompAffectedByFacilities.GetStatOffset already sums every
    /// active facility (thruster range, substructure extenders, ...).
    ///
    /// What is still missing from the primary is each SECONDARY engine's own
    /// base stat contribution (vanilla SubstructureSupport 500, VGE 100/500,
    /// or any modded base GravshipRange). Add those base values on the primary
    /// only, subtracting any leftover facility offsets on the secondary so
    /// nothing can be double-counted.
    /// </summary>
    [HarmonyPatch(typeof(CompAffectedByFacilities), nameof(CompAffectedByFacilities.GetStatOffset))]
    internal static class Patch_GravEngineStatOffsetUnion
    {
        [System.ThreadStatic]
        private static bool resolving;

        private static void Postfix(CompAffectedByFacilities __instance, StatDef stat, ref float __result)
        {
            if (resolving || stat == null) return;
            if (stat != StatDefOf.GravshipRange && stat != StatDefOf.SubstructureSupport) return;
            Building_GravEngine self = __instance == null ? null : __instance.parent as Building_GravEngine;
            if (self == null || self.Map == null || self.Faction != Faction.OfPlayer) return;
            if (!RBUGravEngineSet.AdvancedDone) return;

            List<Building_GravEngine> engines = RBUGravEngineSet.CollectCached(self.Map);
            if (engines == null || engines.Count <= 1 || engines[0] != self) return;

            resolving = true;
            try
            {
                for (int i = 1; i < engines.Count; i++)
                {
                    Building_GravEngine other = engines[i];
                    if (other == null || other == self || other.Map != self.Map) continue;
                    float facilityOffset = 0f;
                    CompAffectedByFacilities otherComp = other.TryGetComp<CompAffectedByFacilities>();
                    if (otherComp != null && !otherComp.LinkedFacilitiesListForReading.NullOrEmpty())
                    {
                        try { facilityOffset = otherComp.GetStatOffset(stat); }
                        catch (System.Exception) { facilityOffset = 0f; }
                    }
                    float value = other.GetStatValue(stat, false);
                    if (!float.IsNaN(value)) __result += value - facilityOffset;
                }
            }
            catch (System.Exception ex)
            {
                RBULog.Dev("[RBU] Facility stat aggregation skipped: " + ex.GetType().Name);
            }
            finally
            {
                resolving = false;
            }
        }
    }
}
