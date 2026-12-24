using System;
using System.Collections.Generic;
using System.Threading;
using HarmonyLib;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// RBU_ImpassableHabitat makes water tiles valid settlement tiles once the
    /// research finishes. That unlock is shared by every
    /// IsValidTileForNewSettlement caller, so vanilla quest-site finders also
    /// start choosing ocean / lake / toxic / lava tiles. Quest sites must stay
    /// on land; player settlement keeps the research unlock.
    ///
    /// The strict flag is only active during the synchronous site-tile finder
    /// calls below. It removes water tiles from FastTileFinder results and from
    /// the TileFinder fallback search without touching the shared cache.
    /// </summary>
    internal static class RBUQuestSiteWaterGuard
    {
        private static int strictDepth;

        internal static bool Strict => Volatile.Read(ref strictDepth) > 0;

        internal static void Enter() => Interlocked.Increment(ref strictDepth);

        internal static void Exit()
        {
            int value;
            do
            {
                value = Volatile.Read(ref strictDepth);
                if (value <= 0) return;
            }
            while (Interlocked.CompareExchange(ref strictDepth, value - 1, value) != value);
        }

        // Also called from FastTileFinder's parallel cache regeneration, so this
        // must avoid RBU_WaterRoleUtility's non-thread-safe extension cache.
        internal static bool IsWater(PlanetTile tile)
        {
            if (!tile.Valid) return false;
            WorldGrid grid = Find.WorldGrid;
            if (grid == null) return false;
            PlanetLayer layer = tile.Layer;
            if (layer != null && layer.Def != null && layer.Def.isSpace) return false;
            Tile t = grid[tile];
            if (t == null) return false;
            if (t.WaterCovered) return true;
            BiomeDef biome = t.PrimaryBiome;
            if (biome == null) return false;
            if (biome.isWaterBiome) return true;
            RBU_WaterRoleExtension ext = biome.GetModExtension<RBU_WaterRoleExtension>();
            return ext != null && (ext.consideredOcean || ext.consideredLake);
        }

        /// <summary>
        /// A site map generated on a water tile has no standable ground for site
        /// gen steps (vanilla scatterers require Heavy support; BaseGen stockpile
        /// skips non-standable cells and destroys the remaining items). Give the
        /// quest map a central bridge/floor platform with causeways to the map
        /// edge so item and structure steps can place normally.
        /// </summary>
        internal static void EnsureSitePlatform(Map map)
        {
            if (map == null) return;
            MapParent parent = map.Parent;
            if (!(parent is Site)) return;
            if (!MapIsWaterSite(map, parent)) return;

            TerrainDef platform = ResolvePlatformTerrain();
            if (platform == null) return;

            int minSide = Mathf.Min(map.Size.x, map.Size.z);
            int platformSide = Mathf.Clamp(Mathf.RoundToInt(minSide * 0.45f), 64, 96);
            int armWidth = Mathf.Clamp(minSide / 30, 5, 9);
            int cx = map.Size.x / 2;
            int cz = map.Size.z / 2;
            int half = platformSide / 2;

            CellRect platformRect = new CellRect(cx - half, cz - half, platformSide, platformSide).ClipInsideMap(map);
            foreach (IntVec3 cell in platformRect)
                RepairSiteCell(cell, map, platform);

            int armHalf = armWidth / 2;
            for (int x = 0; x < map.Size.x; x++)
            {
                for (int z = cz - armHalf; z < cz - armHalf + armWidth; z++)
                    RepairSiteCell(new IntVec3(x, 0, z), map, platform);
            }
            for (int z = 0; z < map.Size.z; z++)
            {
                for (int x = cx - armHalf; x < cx - armHalf + armWidth; x++)
                    RepairSiteCell(new IntVec3(x, 0, z), map, platform);
            }
        }

        private static bool MapIsWaterSite(Map map, MapParent parent)
        {
            Tile info = map.TileInfo;
            if (info != null && info.WaterCovered) return true;
            BiomeDef biome = map.Biome;
            if (biome != null && biome.isWaterBiome) return true;
            return parent != null && IsWater(parent.Tile);
        }

        private static void RepairSiteCell(IntVec3 cell, Map map, TerrainDef platform)
        {
            if (!cell.InBounds(map)) return;
            TerrainDef current = map.terrainGrid.TerrainAt(cell);
            if (current != null && !current.IsWater &&
                current.passability == Traversability.Standable &&
                current.affordances != null &&
                current.affordances.Contains(TerrainAffordanceDefOf.Heavy))
                return;
            map.terrainGrid.SetTerrain(cell, platform);
        }

        private static TerrainDef ResolvePlatformTerrain()
        {
            TerrainDef bridge = DefDatabase<TerrainDef>.GetNamedSilentFail("HeavyBridge");
            if (CanSupportPlatform(bridge)) return bridge;
            TerrainDef floor = DefDatabase<TerrainDef>.GetNamedSilentFail("AncientConcrete")
                               ?? DefDatabase<TerrainDef>.GetNamedSilentFail("Concrete")
                               ?? TerrainDefOf.PavedTile
                               ?? TerrainDefOf.WoodPlankFloor;
            if (CanSupportPlatform(floor)) return floor;
            return CanSupportPlatform(TerrainDefOf.Soil) ? TerrainDefOf.Soil : null;
        }

        private static bool CanSupportPlatform(TerrainDef def)
        {
            return def != null && def.passability == Traversability.Standable &&
                   def.affordances != null &&
                   def.affordances.Contains(TerrainAffordanceDefOf.Heavy);
        }
    }

    // Covers all QuestNode_GetSiteTile / QuestPart_SpawnWorldObject / other
    // callers of the full TryFindNewSiteTile overload (the shorter overload
    // forwards here).
    [HarmonyPatch(typeof(TileFinder), nameof(TileFinder.TryFindNewSiteTile), new[]
    {
        typeof(PlanetTile),
        typeof(PlanetTile),
        typeof(int),
        typeof(int),
        typeof(bool),
        typeof(List<LandmarkDef>),
        typeof(float),
        typeof(bool),
        typeof(TileFinderMode),
        typeof(bool),
        typeof(bool),
        typeof(PlanetLayer),
        typeof(Predicate<PlanetTile>)
    }, new[]
    {
        ArgumentType.Out,
        ArgumentType.Normal,
        ArgumentType.Normal,
        ArgumentType.Normal,
        ArgumentType.Normal,
        ArgumentType.Normal,
        ArgumentType.Normal,
        ArgumentType.Normal,
        ArgumentType.Normal,
        ArgumentType.Normal,
        ArgumentType.Normal,
        ArgumentType.Normal,
        ArgumentType.Normal
    })]
    internal static class Patch_QuestSiteTileFinderWaterGuard
    {
        private static void Prefix() => RBUQuestSiteWaterGuard.Enter();

        private static void Postfix() => RBUQuestSiteWaterGuard.Exit();
    }

    // Covers QuestNode_Root_Site subclasses which query FastTileFinder directly.
    [HarmonyPatch(typeof(QuestNode_Root_Site), "TryFindSiteTile")]
    internal static class Patch_QuestRootSiteWaterGuard
    {
        private static void Prefix() => RBUQuestSiteWaterGuard.Enter();

        private static void Postfix() => RBUQuestSiteWaterGuard.Exit();
    }

    // Covers every Odyssey gravcore / gravship-wreckage root, which also query
    // FastTileFinder directly.
    [HarmonyPatch(typeof(QuestNode_Root_Gravcore), "TryFindSiteTile")]
    internal static class Patch_QuestRootGravcoreWaterGuard
    {
        private static void Prefix() => RBUQuestSiteWaterGuard.Enter();

        private static void Postfix() => RBUQuestSiteWaterGuard.Exit();
    }

    // Filter on a copied list so FastTileFinder's shared tmpOutputResults cache
    // is not modified for non-quest queries.
    [HarmonyPatch(typeof(FastTileFinder), nameof(FastTileFinder.Query))]
    internal static class Patch_QuestSiteFastQueryWaterFilter
    {
        private static void Postfix(ref List<PlanetTile> __result)
        {
            if (!RBUQuestSiteWaterGuard.Strict || __result == null || __result.Count == 0)
                return;

            bool hasWater = false;
            for (int i = 0; i < __result.Count; i++)
            {
                if (!RBUQuestSiteWaterGuard.IsWater(__result[i]))
                    continue;
                hasWater = true;
                break;
            }
            if (!hasWater)
                return;

            List<PlanetTile> filtered = new List<PlanetTile>(__result.Count);
            for (int i = 0; i < __result.Count; i++)
            {
                if (!RBUQuestSiteWaterGuard.IsWater(__result[i]))
                    filtered.Add(__result[i]);
            }
            __result = filtered;
        }
    }

    // Blocks water in the flood-fill fallback (TryFillFindTile) while a quest
    // site finder is active. Read by FastTileFinder's parallel cache threads.
    [HarmonyPatch(typeof(TileFinder), nameof(TileFinder.IsValidTileForNewSettlement))]
    internal static class Patch_QuestSiteStrictSettlementWater
    {
        private static bool Prefix(PlanetTile tile, ref bool __result)
        {
            if (!RBUQuestSiteWaterGuard.Strict || !RBUQuestSiteWaterGuard.IsWater(tile))
                return true;
            __result = false;
            return false;
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (RBUQuestSiteWaterGuard.Strict && RBUQuestSiteWaterGuard.IsWater(tile))
                __result = false;
        }
    }

    // Terrain exists after GenStep_Terrain (order 210); site-part extra gen
    // steps (400+) run later in the same map generation pass.
    [HarmonyPatch(typeof(GenStep_Terrain), nameof(GenStep_Terrain.Generate))]
    internal static class Patch_QuestSiteWaterTerrain
    {
        private static void Postfix(Map map)
        {
            RBUQuestSiteWaterGuard.EnsureSitePlatform(map);
        }
    }
}
