using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.5: every facility stat offset (thruster range, substructure support,
    /// launch visibility, ...) is applied only to the engine that owns the link,
    /// because <c>CompAffectedByFacilities.GetStatOffset</c> walks its own
    /// <c>linkedFacilities</c>. A gravship with several engines therefore loses
    /// every facility attached to a secondary engine: with 8 giant thrusters and
    /// <c>maxSimultaneous=4</c>, only the 4 linked to the primary contributed
    /// range.
    ///
    /// The postfix adds the offsets of all OTHER engines' linked, active
    /// facilities so each engine reports the whole drive array. Fuel is left
    /// per-engine (RBUGravEngineSet sums it) to avoid double counting.
    /// </summary>
    [HarmonyPatch(typeof(CompAffectedByFacilities), nameof(CompAffectedByFacilities.GetStatOffset))]
    internal static class Patch_GravEngineStatOffsetUnion
    {
        [System.ThreadStatic]
        private static bool resolving;

        private static void Postfix(CompAffectedByFacilities __instance, StatDef stat, ref float __result)
        {
            if (resolving) return;
            Building_GravEngine self = __instance.parent as Building_GravEngine;
            if (self == null || self.Map == null || stat == null) return;
            // v7.17: the multi-engine union is an RBU feature gated behind
            // RBU_AdvancedGravJump. Vanilla's own CompAffectedByFacilities
            // already answers the single-engine case, and its answer is taken
            // without touching facility activation at all. Only run the extra
            // pass once the research is done.
            if (!RBUGravEngineSet.AdvancedDone) return;

            resolving = true;
            try
            {
                // Collect(), not CollectCached(): the cached path also builds
                // the substructure union, which itself reads this stat and would
                // re-enter the postfix while the answer is still incomplete.
                List<Building_GravEngine> engines = RBUGravEngineSet.Collect(self.Map);
                if (engines == null || engines.Count < 2) return;
                // Only the primary reports the whole array: RBU already funnels
                // facilities there, and per-engine values stay additive for the
                // fuel bookkeeping that RBUGravEngineSet sums.
                if (engines[0] != self) return;
                for (int i = 1; i < engines.Count; i++)
                {
                    Building_GravEngine engine = engines[i];
                    if (engine == null || engine == self) continue;
                    CompAffectedByFacilities other = engine.TryGetComp<CompAffectedByFacilities>();
                    if (other == null) continue;
                    List<Thing> linked = other.LinkedFacilitiesListForReading;
                    if (linked == null) continue;
                    for (int j = 0; j < linked.Count; j++)
                    {
                        Thing facility = linked[j];
                        if (facility == null) continue;
                        CompFacility comp = facility.TryGetComp<CompFacility>();
                        if (comp == null || comp.StatOffsets == null) continue;
                        // v7.17: IsFacilityActive -> CompGravshipFacility.CanBeActive
                        // -> engine.OnValidSubstructure -> ValidSubstructureAt ->
                        // IntVec3.InBounds(map), which dereferences map.info. That
                        // map can be null while a save is still loading (and after
                        // it is torn down), so this line could throw from
                        // Root.OnGUI / UIRootUpdate on EVERY frame: the UI
                        // vanishes and the game appears frozen. The union is an
                        // optimisation, not a correctness requirement, so a
                        // failed check simply contributes nothing.
                        bool active;
                        try
                        {
                            active = other.IsFacilityActive(facility);
                        }
                        catch (System.Exception)
                        {
                            continue;
                        }
                        if (!active) continue;
                        float offset = comp.StatOffsets.GetStatOffsetFromList(stat);
                        if (offset != 0f) __result += offset;
                    }
                }
            }
            catch (System.Exception ex)
            {
                RBULog.Dev("[RBU] Facility stat union skipped: " + ex.GetType().Name);
            }
            finally
            {
                resolving = false;
            }
        }
    }
}
