using HarmonyLib;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.44/v7.48: fallback for Room.Vacuum's early-out on
    /// <c>Map.Biome.inVacuum</c>.
    ///
    /// RBUVacuumState flips the biome flag while an airless world is active, so
    /// vanilla's own body normally computes the pressure. This postfix only
    /// covers the narrow window where the world type is not resolvable yet.
    /// It returns immediately when the result is already above zero.
    ///
    /// See RBUAirlessUtility for why swapping to a vacuum biome was rejected
    /// (it destroyed the terrain identity of desert/lava worlds).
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
