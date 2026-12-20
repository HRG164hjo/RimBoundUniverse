using HarmonyLib;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.44: lets an RBU airless world report vacuum on every one of its layers.
    ///
    /// v7.47 note: this is now a FALLBACK, not the primary mechanism.
    /// Patch_GlobalInVacuum rewrites every `ldfld BiomeDef::inVacuum` in
    /// Assembly-CSharp (35 methods confirmed at runtime), which already makes the
    /// biome test below return true on an airless world - so vanilla's own body
    /// runs and this postfix normally does nothing.
    ///
    /// It is kept because the global rewrite depends on
    /// RBUAirlessUtility.IsAirlessBiome resolving the world type, and that
    /// resolution can legitimately fail in narrow windows (very early
    /// generation, a save whose planet document has not loaded yet). In those
    /// windows the biome test keeps returning false and this postfix is the only
    /// thing standing between the player and a breathable vacuum world.
    ///
    /// It cannot fight the global rewrite: both early-out when the result is
    /// already true, and both compute the same answer from the same building
    /// ladder. Redundancy here is deliberate - do not delete it as "dead code".
    ///
    /// VacuumUtility.EverInVacuum is the gate vanilla uses to decide whether a
    /// cell is exposed to vacuum (GetVacuum, VacuumConcernTo, pawn vacuum burn
    /// and room exposure all funnel through it). Its early-out is:
    ///
    ///     if (!cell.InBounds(map) || !map.Biome.inVacuum) return false;
    /// </summary>
    /// That biome test is what we override for an airless RBU world, because
    /// such a world keeps its own terrain biomes (lava, desert, rock) which are
    /// not marked inVacuum in vanilla.
    ///
    /// (The former scope limit - "the ~35 direct readers of the field cannot be
    /// reached" - no longer applies as of v7.47: Patch_GlobalInVacuum rewrites
    /// those reads in IL. See the note above.)
    ///
    /// We do NOT simply return true: the rest of the method decides whether the
    /// specific CELL is exposed, by looking at the building there. An airless
    /// planet still has pressurised rooms, so a sealed wall must still read as
    /// non-vacuum. Instead we re-run vanilla's own logic with the biome gate
    /// neutralised, by calling GetVacuum's building branch through the original
    /// method invoked on a map we cannot alter - so the practical approach is to
    /// let the original run, and only override when it said false AND the map is
    /// airless AND the cell is genuinely open to the outside.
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
