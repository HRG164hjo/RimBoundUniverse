using System;
using System.Collections.Generic;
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

        /// <summary>
        /// v6.22: pathfinding also reads BiomeDef.impassable directly when
        /// building its own cost view. Once the passibility research is done,
        /// clear that flag on water biomes so vanilla Ocean/Lake tiles become
        /// genuinely passable instead of relying only on patched caches.
        /// </summary>
        internal static void ApplyWaterPassibilityState()
        {
            if (!PassibilityFinished) return;
            List<BiomeDef> all = DefDatabase<BiomeDef>.AllDefsListForReading;
            if (all == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                BiomeDef def = all[i];
                if (def != null && def.isWaterBiome && def.impassable)
                    def.impassable = false;
            }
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

    /// <summary>
    /// v6.21: caravan/UI checks use the cached Passable flags, not the raw
    /// movement-difficulty calculator. Recalculate the cache as soon as the
    /// gate research finishes and flip cached results for gated tiles.
    /// </summary>
    [HarmonyPatch(typeof(WorldPathGrid), "Passable")]
    internal static class Patch_PassableCache
    {
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (__result) return;
            if (!RBUResearch.PassibilityFinished) return;
            if (RBUResearch.IsProblemTile(tile)) __result = true;
        }
    }

    [HarmonyPatch(typeof(WorldPathGrid), "PerceivedMovementDifficultyAt")]
    internal static class Patch_PerceivedDifficultyCache
    {
        private static void Postfix(PlanetTile tile, ref float __result)
        {
            if (!RBUResearch.PassibilityFinished) return;
            if (__result < 1000f) return;
            if (RBUResearch.IsProblemTile(tile)) __result = 4f;
        }
    }

    [HarmonyPatch(typeof(WorldPathGrid), "PassableFast")]
    internal static class Patch_PassableFastCache
    {
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (__result) return;
            if (!RBUResearch.PassibilityFinished) return;
            if (RBUResearch.IsProblemTile(tile)) __result = true;
        }
    }

    [HarmonyPatch(typeof(World), "Impassable")]
    internal static class Patch_WorldImpassable
    {
        private static void Postfix(PlanetTile tileID, ref bool __result)
        {
            if (!__result) return;
            if (!RBUResearch.PassibilityFinished) return;
            if (RBUResearch.IsProblemTile(tileID)) __result = false;
        }
    }

    [HarmonyPatch(typeof(ResearchManager), "FinishProject")]
    internal static class Patch_ResearchFinishedPathRecache
    {
        private static void Postfix(ResearchProjectDef proj)
        {
            if (proj == null) return;
            if (!string.Equals(proj.defName, "RBU_SuperiorPassibility", StringComparison.Ordinal) &&
                !string.Equals(proj.defName, "RBU_ImpassableHabitat", StringComparison.Ordinal)) return;
            RBUResearch.ApplyWaterPassibilityState();
            Find.WorldPathGrid?.RecalculateAllLayersPathCosts();
        }
    }

    [HarmonyPatch(typeof(Game), "LoadGame")]
    internal static class Patch_LoadGameWaterPassibility
    {
        private static void Postfix()
        {
            // A failed world load can leave Find.World null; touching the path
            // grid in that state produces a second wave of NREs unrelated to RBU.
            if (Find.World == null) return;
            RBUResearch.ApplyWaterPassibilityState();
            Find.WorldPathGrid?.RecalculateAllLayersPathCosts();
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
            if (Find.WorldObjects == null) return;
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
