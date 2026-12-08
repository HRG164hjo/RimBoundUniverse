using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    /// <summary>
    /// v6.7: declares that an RBU biome is physically an ocean or a lake for
    /// coastline detection, and which terrain defs a coastal map should use
    /// when the water next to it is not vanilla Ocean/Lake.
    ///
    /// RimWorld hard-codes BiomeDefOf.Ocean / BiomeDefOf.Lake in
    /// World.CoastDirectionAt / LakeDirectionAt / CoastAngleAt, in the river
    /// and lake gen steps, in feature workers and in tile mutators. Without
    /// this extension RBU_ToxicOcean / RBU_LavaOcean / RBU_ToxicLake are
    /// invisible to all of them, so a toxic ocean coast still gets vanilla
    /// WaterOceanDeep/Shallow terrain and no coastal mutators.
    /// </summary>
    public class RBU_WaterRoleExtension : DefModExtension
    {
        public bool consideredOcean;
        public bool consideredLake;

        /// <summary>Terrain used by coastal mutators on a neighbouring land
        /// tile. Fallback order is extension -&gt; biome.oceanDeepTerrain -&gt;
        /// vanilla TerrainDefOf.WaterOceanDeep.</summary>
        public TerrainDef coastalOceanDeepTerrain;
        public TerrainDef coastalOceanShallowTerrain;

        /// <summary>Same for a neighbouring consideredLake biome.</summary>
        public TerrainDef coastalLakeDeepTerrain;
        public TerrainDef coastalLakeShallowTerrain;
    }

    /// <summary>
    /// Cached lookup shared by every water-role patch. Never throws when the
    /// extension is missing - ordinary worlds are untouched.
    /// </summary>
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

        /// <summary>True only for an RBU-declared water biome, i.e. one that
        /// vanilla would not recognise on its own.</summary>
        public static bool IsRbuWater(BiomeDef biome)
        {
            if (biome == null || biome == BiomeDefOf.Ocean || biome == BiomeDefOf.Lake) return false;
            RBU_WaterRoleExtension ext = ExtensionFor(biome);
            return ext != null && (ext.consideredOcean || ext.consideredLake);
        }

        /// <summary>Finds the first neighbouring water biome of the requested
        /// role. Ocean-like neighbours win over lake-like ones when both are
        /// present, matching vanilla's CoastAngleAt(ocean) ?? CoastAngleAt(lake)
        /// ordering.</summary>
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

        internal static void ClearCache()
        {
            cache.Clear();
        }
    }
}
