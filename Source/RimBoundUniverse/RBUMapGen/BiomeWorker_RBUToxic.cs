using RimWorld;
using RimWorld.Planet;
using RimBoundUniverse.RBUCore;

namespace RimBoundUniverse.RBUMapGen
{
    /// <summary>
    /// Toxic water variants of Ocean and Lake. Vanilla BiomeWorker_Ocean scores
    /// exactly 0 on water tiles, which Patch_BiomeOverride rejects, so these
    /// workers return a positive score only while the matching RBU world type
    /// prefers them. Outside RBU generation the score stays 0 and vanilla Ocean
    /// continues to win BiomeFrom.
    /// </summary>
    public class BiomeWorker_RBUToxicOcean : BiomeWorker
    {
        public override float GetScore(BiomeDef biome, Tile tile, PlanetTile planetTile)
        {
            if (!tile.WaterCovered) return -100f;
            if (RBUWorldGenContext.Active && RBUWorldGenContext.BiomePreference == "RBU_ToxicOcean") return 1f;
            return 0f;
        }
    }

    public class BiomeWorker_RBUToxicLake : BiomeWorker
    {
        public override float GetScore(BiomeDef biome, Tile tile, PlanetTile planetTile)
        {
            if (!tile.WaterCovered) return -100f;
            if (RBUWorldGenContext.Active && RBUWorldGenContext.BiomePreference == "RBU_ToxicLake") return 1f;
            return 0f;
        }
    }
}
