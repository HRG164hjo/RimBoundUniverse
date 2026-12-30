using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Vanilla WorldGrid hardcasts (SurfaceTile)this[fromTile] in its road/river
    /// helpers. RBU's atmosphere shells (e.g. RBU_Atmosphere) use plain Tile
    /// instances and are not marked isSpace, so mods that iterate settlements on
    /// every layer - notably Hegemony / FactionTerritories2.TerritorySolver - hit
    /// InvalidCastException when computing territory edges there.
    ///
    /// Non-SurfaceTile layers have no roads or rivers, so returning the neutral
    /// multiplier (1f) / no river is the correct result for those tiles.
    /// RBU_Caverns uses SurfaceTile and is therefore unaffected.
    /// </summary>
    [HarmonyPatch(typeof(WorldGrid))]
    [HarmonyPatch(nameof(WorldGrid.GetRoadMovementDifficultyMultiplier))]
    internal static class Patch_WorldGridRoadSurfaceGuard
    {
        [HarmonyPrefix]
        private static bool Prefix(PlanetTile fromTile, ref float __result)
        {
            if (!IsSurfaceTile(fromTile))
            {
                __result = 1f;
                return false;
            }
            return true;
        }

        internal static bool IsSurfaceTile(PlanetTile tile)
        {
            try
            {
                return tile.Valid && Find.WorldGrid[tile] is SurfaceTile;
            }
            catch (System.Exception)
            {
                return false;
            }
        }
    }

    [HarmonyPatch(typeof(WorldGrid))]
    [HarmonyPatch(nameof(WorldGrid.GetRiverDef))]
    internal static class Patch_WorldGridRiverSurfaceGuard
    {
        [HarmonyPrefix]
        private static bool Prefix(PlanetTile fromTile, ref RiverDef __result)
        {
            if (!Patch_WorldGridRoadSurfaceGuard.IsSurfaceTile(fromTile))
            {
                __result = null;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(WorldGrid))]
    [HarmonyPatch(nameof(WorldGrid.FindMostReasonableAdjacentTileForDisplayedPathCost))]
    internal static class Patch_WorldGridAdjacentTileSurfaceGuard
    {
        [HarmonyPrefix]
        private static bool Prefix(PlanetTile fromTile, ref PlanetTile __result)
        {
            if (!Patch_WorldGridRoadSurfaceGuard.IsSurfaceTile(fromTile))
            {
                __result = fromTile;
                return false;
            }
            return true;
        }
    }
}
