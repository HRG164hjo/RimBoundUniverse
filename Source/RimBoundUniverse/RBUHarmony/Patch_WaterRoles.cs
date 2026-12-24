using System;
using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v6.7: make the vanilla coastline API understand RBU water biomes.
    ///
    /// Prefixes re-implement the original loops verbatim (including the
    /// tile.GetHashCode() random direction pick) and only widen the biome
    /// test from `== BiomeDefOf.Ocean/Lake` to RBU_WaterRoleUtility's
    /// IsOceanLike/IsLakeLike. Unrelated worlds keep the original result.
    /// </summary>
    [HarmonyPatch(typeof(World), "CoastDirectionAt")]
    internal static class Patch_CoastDirectionAt
    {
        private static readonly List<PlanetTile> neighbors = new List<PlanetTile>();
        private static readonly List<Rot4> dirs = new List<Rot4>();

        private static bool Prefix(World __instance, PlanetTile tile, ref Rot4 __result)
        {
            if (!tile.Valid || !tile.Tile.PrimaryBiome.canBuildBase) return true;
            neighbors.Clear();
            __instance.grid.GetTileNeighbors(tile, neighbors);
            bool anyRbuWater = false;
            for (int i = 0; i < neighbors.Count; i++)
            {
                if (RBU_WaterRoleUtility.IsRbuWater(neighbors[i].Tile.PrimaryBiome))
                {
                    anyRbuWater = true;
                    break;
                }
            }
            // No RBU water next door: vanilla's own loop gives the same answer.
            if (!anyRbuWater) return true;

            dirs.Clear();
            for (int i = 0; i < neighbors.Count; i++)
            {
                if (RBU_WaterRoleUtility.IsOceanLike(neighbors[i].Tile.PrimaryBiome))
                {
                    Rot4 rot = __instance.grid.GetRotFromTo(tile, neighbors[i]);
                    if (!dirs.Contains(rot)) dirs.Add(rot);
                }
            }
            if (dirs.Count == 0)
            {
                __result = Rot4.Invalid;
                return false;
            }
            Rand.PushState();
            Rand.Seed = tile.GetHashCode();
            int index = Rand.Range(0, dirs.Count);
            Rand.PopState();
            __result = dirs[index];
            return false;
        }
    }

    [HarmonyPatch(typeof(World), "LakeDirectionAt")]
    internal static class Patch_LakeDirectionAt
    {
        private static readonly List<PlanetTile> neighbors = new List<PlanetTile>();
        private static readonly List<Rot4> dirs = new List<Rot4>();

        private static bool Prefix(World __instance, PlanetTile tile, ref Rot4 __result)
        {
            if (!tile.Valid || !tile.Tile.PrimaryBiome.canBuildBase) return true;
            neighbors.Clear();
            __instance.grid.GetTileNeighbors(tile, neighbors);
            bool anyRbuWater = false;
            for (int i = 0; i < neighbors.Count; i++)
            {
                if (RBU_WaterRoleUtility.IsRbuWater(neighbors[i].Tile.PrimaryBiome))
                {
                    anyRbuWater = true;
                    break;
                }
            }
            if (!anyRbuWater) return true;

            dirs.Clear();
            for (int i = 0; i < neighbors.Count; i++)
            {
                if (RBU_WaterRoleUtility.IsLakeLike(neighbors[i].Tile.PrimaryBiome))
                {
                    Rot4 rot = __instance.grid.GetRotFromTo(tile, neighbors[i]);
                    if (!dirs.Contains(rot)) dirs.Add(rot);
                }
            }
            if (dirs.Count == 0)
            {
                __result = Rot4.Invalid;
                return false;
            }
            Rand.PushState();
            Rand.Seed = tile.GetHashCode();
            int index = Rand.Range(0, dirs.Count);
            Rand.PopState();
            __result = dirs[index];
            return false;
        }
    }

    [HarmonyPatch(typeof(World), "CoastAngleAt")]
    internal static class Patch_CoastAngleAt
    {
        private static readonly List<PlanetTile> neighbors = new List<PlanetTile>();
        private static readonly List<float> headings = new List<float>();

        private static bool Prefix(World __instance, PlanetTile tile, BiomeDef waterBiome, ref float? __result)
        {
            // Null or non-RBU biome argument: preserve vanilla semantics exactly.
            if (waterBiome == null) return true;
            RBU_WaterRoleExtension ext = RBU_WaterRoleUtility.ExtensionFor(waterBiome);
            if (ext == null || (!ext.consideredOcean && !ext.consideredLake)) return true;

            neighbors.Clear();
            __instance.grid.GetTileNeighbors(tile, neighbors);
            headings.Clear();
            for (int i = 0; i < neighbors.Count; i++)
            {
                if (RBU_WaterRoleUtility.IsOceanLike(neighbors[i].Tile.PrimaryBiome) == ext.consideredOcean &&
                    RBU_WaterRoleUtility.IsLakeLike(neighbors[i].Tile.PrimaryBiome) == ext.consideredLake)
                    headings.Add(__instance.grid.GetHeadingFromTo(tile, neighbors[i]));
            }
            if (headings.Count == 0)
            {
                __result = null;
                return false;
            }
            __result = (450f - GenMath.MeanAngle(headings)) % 360f;
            return false;
        }
    }

    /// <summary>
    /// v6.7: coastal mutators call MapGenUtility.Deep/ShallowOceanWaterTerrainAt
    /// on the LAND tile. map.BiomeAt(cell) is therefore the land biome whose
    /// oceanDeepTerrain is null, so vanilla falls back to WaterOceanDeep even
    /// when the water next door is RBU_ToxicOcean. Redirect to the declared
    /// coastal terrain on the neighbouring water biome instead.
    /// </summary>
    [HarmonyPatch(typeof(MapGenUtility), "DeepOceanWaterTerrainAt")]
    internal static class Patch_DeepOceanWaterTerrainAt
    {
        private static bool Prefix(Map map, ref TerrainDef __result)
        {
            BiomeDef local = map.Biome;
            if (local != null && local.oceanDeepTerrain != null) return true;
            BiomeDef water = RBU_WaterRoleUtility.WaterNeighbor(map.Tile, true);
            TerrainDef declared = RBU_WaterRoleUtility.CoastalOceanDeep(water);
            if (declared == null) return true;
            __result = declared;
            return false;
        }
    }

    [HarmonyPatch(typeof(MapGenUtility), "ShallowOceanWaterTerrainAt")]
    internal static class Patch_ShallowOceanWaterTerrainAt
    {
        private static bool Prefix(Map map, ref TerrainDef __result)
        {
            BiomeDef local = map.Biome;
            if (local != null && local.oceanShallowTerrain != null) return true;
            BiomeDef water = RBU_WaterRoleUtility.WaterNeighbor(map.Tile, true);
            TerrainDef declared = RBU_WaterRoleUtility.CoastalOceanShallow(water);
            if (declared == null) return true;
            __result = declared;
            return false;
        }
    }

    [HarmonyPatch(typeof(MapGenUtility), "DeepFreshWaterTerrainAt")]
    internal static class Patch_DeepFreshWaterTerrainAt
    {
        private static bool Prefix(Map map, ref TerrainDef __result)
        {
            BiomeDef local = map.Biome;
            if (local != null && local.waterDeepTerrain != null) return true;
            BiomeDef water = RBU_WaterRoleUtility.WaterNeighbor(map.Tile, false);
            TerrainDef declared = RBU_WaterRoleUtility.CoastalLakeDeep(water);
            if (declared == null) return true;
            __result = declared;
            return false;
        }
    }

    [HarmonyPatch(typeof(MapGenUtility), "ShallowFreshWaterTerrainAt")]
    internal static class Patch_ShallowFreshWaterTerrainAt
    {
        private static bool Prefix(Map map, ref TerrainDef __result)
        {
            BiomeDef local = map.Biome;
            if (local != null && local.waterShallowTerrain != null) return true;
            BiomeDef water = RBU_WaterRoleUtility.WaterNeighbor(map.Tile, false);
            TerrainDef declared = RBU_WaterRoleUtility.CoastalLakeShallow(water);
            if (declared == null) return true;
            __result = declared;
            return false;
        }
    }

    /// <summary>
    /// v6.7: BiomeDef.DrawMaterial uses `this == Ocean || this == Lake` to pick
    /// the ocean shader. An RBU water biome with its own texture would get the
    /// ice shader (allowRoads/allowRivers are both false) and look like land.
    /// </summary>
    [HarmonyPatch(typeof(BiomeDef), "DrawMaterial", MethodType.Getter)]
    internal static class Patch_BiomeDrawMaterial
    {
        private static void Postfix(BiomeDef __instance, ref Material __result)
        {
            RBU_WaterRoleExtension ext = RBU_WaterRoleUtility.ExtensionFor(__instance);
            if (ext == null || (!ext.consideredOcean && !ext.consideredLake)) return;
            if (__result == null) return;
            // The vanilla getter picked WorldIce because allowRoads/allowRivers
            // are both false on water biomes. Swap only the shader on the
            // already-cached material so the biome keeps its own texture.
            __result.shader = ShaderDatabase.WorldOcean;
        }
    }
}
