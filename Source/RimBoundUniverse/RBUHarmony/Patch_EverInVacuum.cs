using HarmonyLib;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.44/v7.48: lets an RBU airless world report vacuum on every layer.
    ///
    /// RBUVacuumState already flips <c>BiomeDef.inVacuum</c> while the airless
    /// world is active, so vanilla's own body normally runs and this postfix
    /// does nothing. It is kept as a fallback for the narrow window in which
    /// the world type cannot be resolved yet (early generation, a save whose
    /// planet document has not loaded).
    ///
    /// It cannot fight the biome flag: it returns immediately when the result
    /// is already true, and both derive from the same world type.
    ///
    /// VacuumUtility.EverInVacuum is the gate vanilla uses to decide whether a
    /// cell is exposed to vacuum. Its early-out is:
    ///
    ///     if (!cell.InBounds(map) || !map.Biome.inVacuum) return false;
    ///
    /// We do NOT simply return true: a sealed wall must still read as
    /// non-vacuum. This re-runs vanilla's building ladder with the biome gate
    /// neutralised.
    /// </summary>
    [HarmonyPatch(typeof(VacuumUtility), "EverInVacuum")]
    internal static class Patch_EverInVacuum
    {
        private static void Postfix(IntVec3 cell, Map map, ref bool __result)
        {
            if (__result) return;
            // Vacuum only exists when Odyssey is active: without it vanilla's own
            // method returns false unconditionally at the top, and forcing true
            // here would invent a mechanic the game does not have.
            if (!ModsConfig.OdysseyActive) return;
            if (!RBUAirlessUtility.IsAirlessMap(map)) return;
            if (!cell.InBounds(map)) return;

            // Same building ladder vanilla applies, minus the biome early-out.
            Building edifice = cell.GetEdifice(map);
            if (edifice == null)
            {
                __result = true;
                return;
            }
            if (edifice.def.passability == Traversability.Impassable &&
                edifice.def.Fillage == FillCategory.Full)
            {
                return; // solid wall: not exposed
            }
            if (edifice.def.building.canExchangeVacuum || edifice.def.building.alwaysExchangeVacuum)
            {
                __result = true;
                return;
            }
            if (edifice.ExchangeVacuum)
            {
                __result = true;
                return;
            }
            __result = edifice.def.Fillage != FillCategory.Full;
        }
    }
}
