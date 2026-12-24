using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    public class RBU_WaterRoleExtension : DefModExtension
    {
        public bool consideredOcean;
        public bool consideredLake;
        public TerrainDef coastalOceanDeepTerrain;
        public TerrainDef coastalOceanShallowTerrain;
        public TerrainDef coastalLakeDeepTerrain;
        public TerrainDef coastalLakeShallowTerrain;
    }
    public static class RBU_WaterRoleUtility
    {
        private static readonly Dictionary<BiomeDef, RBU_WaterRoleExtension> cache =
            new Dictionary<BiomeDef, RBU_WaterRoleExtension>();

        private static readonly List<PlanetTile> tmpNeighbors = new List<PlanetTile>();

        public static RBU_WaterRoleExtension ExtensionFor(BiomeDef biome)
        {
            if (biome == null) return null;
            RBU_WaterRoleExtension ext;
            if (cache.TryGetValue(biome, out ext)) return ext;
            ext = biome.GetModExtension<RBU_WaterRoleExtension>();
            cache[biome] = ext;
            return ext;
        }

        public static bool IsOceanLike(BiomeDef biome)
        {
            if (biome == null) return false;
            if (biome == BiomeDefOf.Ocean) return true;
            RBU_WaterRoleExtension ext = ExtensionFor(biome);
            return ext != null && ext.consideredOcean;
        }

        public static bool IsLakeLike(BiomeDef biome)
        {
            if (biome == null) return false;
            if (biome == BiomeDefOf.Lake) return true;
            RBU_WaterRoleExtension ext = ExtensionFor(biome);
            return ext != null && ext.consideredLake;
        }
        public static bool IsRbuWater(BiomeDef biome)
        {
            if (biome == null || biome == BiomeDefOf.Ocean || biome == BiomeDefOf.Lake) return false;
            RBU_WaterRoleExtension ext = ExtensionFor(biome);
            return ext != null && (ext.consideredOcean || ext.consideredLake);
        }
        public static BiomeDef WaterNeighbor(PlanetTile tile, bool ocean)
        {
            if (!tile.Valid) return null;
            tmpNeighbors.Clear();
            Find.WorldGrid.GetTileNeighbors(tile, tmpNeighbors);
            BiomeDef fallback = null;
            for (int i = 0; i < tmpNeighbors.Count; i++)
            {
                BiomeDef biome = tmpNeighbors[i].Tile.PrimaryBiome;
                if (biome == null) continue;
                if (ocean)
                {
                    if (IsOceanLike(biome)) return biome;
                    if (fallback == null && IsLakeLike(biome)) fallback = biome;
                }
                else
                {
                    if (IsLakeLike(biome)) return biome;
                }
            }
            return ocean ? fallback : null;
        }
        public static TerrainDef CoastalOceanDeep(BiomeDef biome)
        {
            RBU_WaterRoleExtension ext = ExtensionFor(biome);
            if (ext != null && ext.coastalOceanDeepTerrain != null) return ext.coastalOceanDeepTerrain;
            return biome != null ? biome.oceanDeepTerrain : null;
        }
        public static TerrainDef CoastalOceanShallow(BiomeDef biome)
        {
            RBU_WaterRoleExtension ext = ExtensionFor(biome);
            if (ext != null && ext.coastalOceanShallowTerrain != null) return ext.coastalOceanShallowTerrain;
            return biome != null ? biome.oceanShallowTerrain : null;
        }
        public static TerrainDef CoastalLakeDeep(BiomeDef biome)
        {
            RBU_WaterRoleExtension ext = ExtensionFor(biome);
            if (ext != null && ext.coastalLakeDeepTerrain != null) return ext.coastalLakeDeepTerrain;
            return biome != null ? biome.waterDeepTerrain : null;
        }
        public static TerrainDef CoastalLakeShallow(BiomeDef biome)
        {
            RBU_WaterRoleExtension ext = ExtensionFor(biome);
            if (ext != null && ext.coastalLakeShallowTerrain != null) return ext.coastalLakeShallowTerrain;
            return biome != null ? biome.waterShallowTerrain : null;
        }
        public static bool ActiveWorldUsesRbuWater()
        {
            if (!RBUWorldGenContext.Active) return false;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            if (world == null)
                return IsRbuWater(DefDatabase<BiomeDef>.GetNamedSilentFail(RBUWorldGenContext.BiomePreference));
            if (PoolHasRbuWater(world.AllowedBiomes)) return true;
            foreach (KeyValuePair<string, List<RBUWeightedDef>> pair in world.AllowedBiomesByLayer)
            {
                if (PoolHasRbuWater(pair.Value)) return true;
            }
            return false;
        }
        private static bool PoolHasRbuWater(List<RBUWeightedDef> pool)
        {
            if (pool == null) return false;
            for (int i = 0; i < pool.Count; i++)
            {
                RBUWeightedDef entry = pool[i];
                if (entry == null || string.IsNullOrEmpty(entry.DefName)) continue;
                if (IsRbuWater(DefDatabase<BiomeDef>.GetNamedSilentFail(entry.DefName))) return true;
            }
            return false;
        }
        internal static void ClearCache()
        {
            cache.Clear();
        }
    }
}
