using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// L1 centralization: the primary engine computes the ship substructure
    /// once with the aggregated SubstructureSupport (its own base + every
    /// secondary engine's base + all linked field extenders). Secondary engines
    /// alias the primary's result so every vanilla/VGE/mod caller sees the same
    /// ship footprint without each engine re-running its own flood fill.
    /// </summary>
    internal static class RBUSubstructureAlias
    {
        internal static bool TryAlias(Building_GravEngine instance, ref HashSet<IntVec3> result, int kind)
        {
            if (instance == null || instance.Map == null) return false;
            if (instance.Faction != Faction.OfPlayer) return false;
            if (!RBUGravEngineSet.AdvancedDone) return false;
            List<Building_GravEngine> engines = RBUGravEngineSet.CollectCached(instance.Map);
            if (engines == null || engines.Count <= 1) return false;
            Building_GravEngine primary = engines[0];
            if (primary == null || primary == instance) return false;
            switch (kind)
            {
                case 0: result = primary.ValidSubstructure; break;
                case 1: result = primary.AllConnectedSubstructure; break;
                case 2: result = primary.ValidSubstructureNoRegen; break;
                default: result = primary.AllConnectedSubstructureNoRegen; break;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(Building_GravEngine), "ValidSubstructure", MethodType.Getter)]
    internal static class Patch_GravshipSubstructureUnion
    {
        private static bool Prefix(Building_GravEngine __instance, ref HashSet<IntVec3> __result)
        {
            return !RBUSubstructureAlias.TryAlias(__instance, ref __result, 0);
        }
    }

    [HarmonyPatch(typeof(Building_GravEngine), "AllConnectedSubstructure", MethodType.Getter)]
    internal static class Patch_GravshipAllConnectedSubstructureUnion
    {
        private static bool Prefix(Building_GravEngine __instance, ref HashSet<IntVec3> __result)
        {
            return !RBUSubstructureAlias.TryAlias(__instance, ref __result, 1);
        }
    }

    [HarmonyPatch(typeof(Building_GravEngine), "ValidSubstructureNoRegen", MethodType.Getter)]
    internal static class Patch_GravshipValidSubstructureNoRegenUnion
    {
        private static bool Prefix(Building_GravEngine __instance, ref HashSet<IntVec3> __result)
        {
            return !RBUSubstructureAlias.TryAlias(__instance, ref __result, 2);
        }
    }

    [HarmonyPatch(typeof(Building_GravEngine), "AllConnectedSubstructureNoRegen", MethodType.Getter)]
    internal static class Patch_GravshipAllConnectedNoRegenUnion
    {
        private static bool Prefix(Building_GravEngine __instance, ref HashSet<IntVec3> __result)
        {
            return !RBUSubstructureAlias.TryAlias(__instance, ref __result, 3);
        }
    }
}
