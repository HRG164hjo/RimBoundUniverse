using HarmonyLib;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.44: Room.Vacuum early-outs on Map.Biome.inVacuum:
    ///
    ///     get
    ///     {
    ///         if (!Map.Biome.inVacuum) return 0f;
    ///         if (ExposedToSpace) return vacuum = 1f;
    ///         ...
    ///     }
    ///
    /// BiomeDef.inVacuum is a public FIELD, not a property, so it cannot be
    /// patched directly. v7.47 solved that at the IL level: Patch_GlobalInVacuum
    /// rewrites every `ldfld BiomeDef::inVacuum` in Assembly-CSharp (35 methods,
    /// confirmed at runtime), so the biome test above now returns true on an
    /// airless RBU world and vanilla's own body runs correctly.
    ///
    /// This postfix is therefore a FALLBACK, not the primary mechanism. It is
    /// kept because the global rewrite needs RBUAirlessUtility.IsAirlessBiome to
    /// resolve the world type, and that can fail in narrow windows (very early
    /// generation, a save whose planet document has not loaded yet). It cannot
    /// fight the rewrite: it returns immediately when the result is already
    /// above zero, so vanilla's correctly computed pressure is never overwritten.
    /// Do not delete it as "dead code".
    ///
    /// See RBUAirlessUtility for why forcing the biome to a vacuum biome was
    /// rejected (it destroyed the terrain identity of desert/lava worlds).
    /// </summary>
    [HarmonyPatch(typeof(Room), "get_Vacuum")]
    internal static class Patch_RoomVacuum
    {
        private static void Postfix(Room __instance, ref float __result)
        {
            if (__result > 0f) return;
            if (__instance == null) return;
            if (!ModsConfig.OdysseyActive) return;
            Map map = __instance.Map;
            if (!RBUAirlessUtility.IsAirlessMap(map)) return;

            // Mirrors the first branch vanilla would have taken had the biome
            // said inVacuum: a room open to space is at full vacuum.
            if (__instance.ExposedToSpace) __result = 1f;
        }
    }
}
