using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUDefs;
using RimBoundUniverse.RBUTravel;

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
        private static readonly Dictionary<BiomeDef, RBU_ResearchGatedBiome> GateCache =
            new Dictionary<BiomeDef, RBU_ResearchGatedBiome>();
        private static ResearchManager cachedManager;
        private static int cachedFlagsTick = -1;
        private static bool passibilityFinished;
        private static bool habitatFinished;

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

        // IsFinished goes through ResearchManager.GetProgress; the path-grid
        // postfixes below run per tile while the flag is on, so cache the two
        // booleans once per tick/game instead of re-querying research each call.
        private static void EnsureFlags()
        {
            ResearchManager manager = Find.ResearchManager;
            int tick = GenTicks.TicksGame;
            if (ReferenceEquals(manager, cachedManager) && tick == cachedFlagsTick) return;
            cachedManager = manager;
            cachedFlagsTick = tick;
            passibilityFinished = Superior != null && Superior.IsFinished;
            habitatFinished = Habitat != null && Habitat.IsFinished;
        }

        internal static bool PassibilityFinished
        {
            get { EnsureFlags(); return passibilityFinished; }
        }

        internal static bool HabitatFinished
        {
            get { EnsureFlags(); return habitatFinished; }
        }

        internal static void InvalidateFlags()
        {
            cachedFlagsTick = -1;
            cachedManager = null;
        }

        /// <summary>Research-gated biomes are declared by a DefModExtension.</summary>
        internal static RBU_ResearchGatedBiome GateOf(BiomeDef biome)
        {
            if (biome == null) return null;
            RBU_ResearchGatedBiome gate;
            if (GateCache.TryGetValue(biome, out gate)) return gate;
            gate = biome.GetModExtension<RBU_ResearchGatedBiome>();
            GateCache[biome] = gate;
            return gate;
        }

        internal static bool IsProblemTile(PlanetTile tile)
        {
            if (!tile.Valid) return false;
            WorldGrid grid = Find.WorldGrid;
            if (grid == null) return false;
            Tile t = grid[tile];
            if (t == null) return false;
            if (t.hilliness == Hilliness.Impassable) return true;
            BiomeDef biome = t.PrimaryBiome;
            if (biome == null) return false;
            if (biome.isWaterBiome) return true;
            return GateOf(biome) != null;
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
            if (string.Equals(proj.defName, "RBU_AdvancedGravJump", StringComparison.Ordinal) ||
                string.Equals(proj.defName, "RBU_InterstellarGravJump", StringComparison.Ordinal))
            {
                RBUGravshipFacilityLinks.ScheduleEngineSetSync(Find.CurrentMap, "grav-research");
                return;
            }
            if (!string.Equals(proj.defName, "RBU_SuperiorPassibility", StringComparison.Ordinal) &&
                !string.Equals(proj.defName, "RBU_ImpassableHabitat", StringComparison.Ordinal)) return;
            RBUResearch.InvalidateFlags();
            Find.WorldPathGrid?.RecalculateAllLayersPathCosts();
        }
    }

    [HarmonyPatch(typeof(Game), "LoadGame")]
    internal static class Patch_LoadGameWaterPassibility
    {
        private static void Postfix()
        {
            // Any native save load starts a new game context: drop the previous
            // world generation's type/name/condition snapshots so they cannot
            // leak into this game's vacuum and planet-tab lookups.
            RBUWorldGenContext.ClearSnapshots();
            RBUVacuumState.RefreshForCurrentGame();
            // Rebuild the primary-engine facility links once the load event
            // finishes; this also syncs the primary's aggregated caches.
            RBUGravshipFacilityLinks.ScheduleEngineSetSync(Find.CurrentMap, "load");
            // A failed world load can leave Find.World null; touching the path
            // grid in that state produces a second wave of NREs unrelated to RBU.
            if (Find.World == null) return;
            // Only recompute when the passibility gate is actually finished:
            // RecalculateAllLayersPathCosts walks every tile of every layer, and
            // earlier builds mutated the shared BiomeDef.impassable flags here
            // (which leaked into other saves for the rest of the process).
            if (RBUResearch.PassibilityFinished)
                Find.WorldPathGrid?.RecalculateAllLayersPathCosts();
        }
    }

    [HarmonyPatch(typeof(TileFinder), "IsValidTileForNewSettlement")]
    internal static class Patch_SettlementTile
    {
        private static void Postfix(PlanetTile tile, bool forGravship, ref bool __result)
        {
            if (__result) return;
            // Quest-site tile selection temporarily disables the water unlock;
            // player settlement and gravship landing keep it.
            if (RBUQuestSiteWaterGuard.Strict && RBUQuestSiteWaterGuard.IsWater(tile)) return;
            if (!RBUResearch.HabitatFinished) return;
            if (!RBUResearch.IsProblemTile(tile)) return;
            WorldGrid grid = Find.WorldGrid;
            if (grid == null) return;
            Tile worldTile = grid[tile];
            if (worldTile == null) return;
            BiomeDef biome = worldTile.PrimaryBiome;
            if (biome == null || !biome.implemented) return;

            // Only override the terrain-based rejection (canBuildBase=false for
            // water biomes). Everything vanilla checks AFTER that test must be
            // preserved here, because returning false early skipped it.
            WorldObjectsHolder objects = Find.WorldObjects;
            if (objects == null) return;

            Settlement settlement = objects.SettlementBaseAt(tile);
            if (settlement != null && (!forGravship || !settlement.GravShipCanLandOn)) return;
            if (objects.AnySettlementBaseAtOrAdjacent(tile, out _) && !forGravship) return;
            if (objects.AnyWorldObjectAt<PeaceTalks>(tile)) return;
            if (forGravship)
            {
                Site site = objects.SiteAt(tile);
                if (site != null && site.preventGravshipLanding) return;
            }
            if (objects.AnyWorldObjectAt<Camp>(tile))
            {
                __result = true;
                return;
            }
            if (!SettleInEmptyTileUtility.CanCreateMapAt(tile, forGravship))
            {
                if (forGravship)
                {
                    MapParent mapParent = objects.MapParentAt(tile);
                    if (mapParent != null && mapParent.GravShipCanLandOn)
                    {
                        __result = true;
                        return;
                    }
                }
                return;
            }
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
