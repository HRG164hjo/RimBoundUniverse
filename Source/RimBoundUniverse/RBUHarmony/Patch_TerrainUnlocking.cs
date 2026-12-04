using System;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using RimBoundUniverse.RBUDefs;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Two-stage research-gated terrain access (docs 3.7).
    ///
    /// Stage 1 RBU_SuperiorPassibility: water / impassable-hill tiles become
    ///   passable on the WORLD map by lowering the cached movement difficulty.
    /// Stage 2 RBU_ImpassableHabitat: those tiles can host a settlement and
    ///   water/mountain terrain can be built on.
    ///
    /// Patches are no-ops until the matching research is finished, so vanilla
    /// behaviour is untouched in a normal game.
    /// </summary>
    internal static class RBUResearch
    {
        private static ResearchProjectDef superior;
        private static ResearchProjectDef habitat;

        private static ResearchProjectDef Superior
        {
            get
            {
                if (superior == null) superior = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("RBU_SuperiorPassibility");
                return superior;
            }
        }

        private static ResearchProjectDef Habitat
        {
            get
            {
                if (habitat == null) habitat = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("RBU_ImpassableHabitat");
                return habitat;
            }
        }

        internal static bool PassibilityFinished => Superior != null && Superior.IsFinished;
        internal static bool HabitatFinished => Habitat != null && Habitat.IsFinished;

        /// <summary>Research-gated biomes are declared by a DefModExtension.</summary>
        internal static RBU_ResearchGatedBiome GateOf(BiomeDef biome)
        {
            return biome == null ? null : biome.GetModExtension<RBU_ResearchGatedBiome>();
        }

        internal static bool IsProblemTile(PlanetTile tile)
        {
            if (!tile.Valid) return false;
            WorldGrid grid = Find.WorldGrid;
            if (grid == null) return false;
            Tile t = grid[tile];
            if (t == null) return false;
            bool water = t.PrimaryBiome != null && t.PrimaryBiome.isWaterBiome;
            bool hills = t.hilliness == Hilliness.Impassable;
            bool gated = GateOf(t.PrimaryBiome) != null;
            return water || hills || gated;
        }
    }

    [HarmonyPatch(typeof(WorldPathGrid), "CalculatedMovementDifficultyAt")]
    internal static class Patch_MovementDifficulty
    {
        private static void Postfix(PlanetTile tile, ref float __result)
        {
            if (!RBUResearch.PassibilityFinished) return;
            if (__result < 1000f) return; // already passable
            if (!RBUResearch.IsProblemTile(tile)) return;
            __result = 4f;
        }
    }

    [HarmonyPatch(typeof(TileFinder), "IsValidTileForNewSettlement")]
    internal static class Patch_SettlementTile
    {
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (__result) return;
            if (!RBUResearch.HabitatFinished) return;
            if (!RBUResearch.IsProblemTile(tile)) return;
            // Only override terrain-based rejection: occupied tiles must stay invalid.
            if (Find.WorldObjects.AnyWorldObjectAt(tile)) return;
            __result = true;
        }
    }

    [HarmonyPatch(typeof(GenConstruct), "CanBuildOnTerrain")]
    internal static class Patch_BuildOnTerrain
    {
        private static void Postfix(IntVec3 c, Map map, ref bool __result)
        {
            if (__result) return;
            if (!RBUResearch.HabitatFinished) return;
            if (map == null) return;
            TerrainDef terrain = map.terrainGrid.TerrainAt(c);
            if (terrain == null) return;
            // Only water terrain is unlocked for vanilla water biomes; mountain
            // tiles are handled at the world-map layer (hilliness). Research-gated
            // biomes additionally allow building on their own exotic terrain once
            // RBU_ImpassableHabitat is finished.
            if (!terrain.IsWater && RBUResearch.GateOf(map.Biome) == null) return;
            __result = true;
        }
    }
}
