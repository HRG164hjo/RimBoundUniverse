using HarmonyLib;
using RimWorld;
using RimWorld.Planet;

namespace RBU.AshlandsCompat
{
    internal static class RbuAshlandsPatches
    {
        /// <summary>
        /// Target: Mashed_Ashlands.WorldGenStep_Volcano.GenerateVolcanos(
        ///     PlanetLayer layer, WorldObjectDef volcanoDef, float initialMaxNum)
        /// All four volcano WorldGenSteps funnel through this single method.
        /// </summary>
        [HarmonyPriority(Priority.First)]
        internal static bool GenerateVolcanosPrefix(WorldObjectDef volcanoDef)
        {
            if (!RbuAshlandsBridge.Active) return true;
            return RbuAshlandsBridge.VolcanoAllowed(volcanoDef);
        }

        /// <summary>
        /// Target: Mashed_Ashlands.AshlandBiomeWorker.GetScore(
        ///     BiomeDef biome, Tile tile, PlanetTile planetTile)
        /// Returns -100f by design. The RBU planner discards scores at or below
        /// -50f, so on an Ashlands world type we lift it to 1f on land tiles
        /// only. Water tiles keep -100f so Ocean still owns the sea.
        /// </summary>
        [HarmonyPriority(Priority.First)]
        internal static bool AshlandGetScorePrefix(BiomeDef biome, Tile tile, ref float __result)
        {
            if (!RbuAshlandsBridge.AshlandBiomePlannerViable(tile)) return true;
            __result = 1f;
            return false;
        }
    }
}
