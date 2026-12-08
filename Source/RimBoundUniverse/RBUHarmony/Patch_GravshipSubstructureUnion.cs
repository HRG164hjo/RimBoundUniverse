using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Odyssey's GenerateGravship only reads the primary engine's
    /// ValidSubstructure. During an RBU launch every engine must report the
    /// union of all engine substructures, otherwise the remaining ship sections
    /// are left behind and logged as "not on ship".
    /// </summary>
    [HarmonyPatch(typeof(Building_GravEngine), "ValidSubstructure", MethodType.Getter)]
    internal static class Patch_GravshipSubstructureUnion
    {
        private static void Postfix(Building_GravEngine __instance, ref HashSet<IntVec3> __result)
        {
            if (__instance == null || __instance.Map == null) return;
            List<Building_GravEngine> engines = RBUGravEngineSet.CollectCached(__instance.Map);
            if (!RBUGravshipLaunchUtility.GeneratingRbuGravship && engines.Count <= 1) return;
            // Once a second engine is linked, every engine must present the same
            // ship footprint. Otherwise Odyssey's launch confirmation warns about
            // structures belonging to the other engines and only extracts the
            // primary core.
            __result = RBUGravEngineSet.ShipCellsCached(__instance.Map);
        }
    }
}
