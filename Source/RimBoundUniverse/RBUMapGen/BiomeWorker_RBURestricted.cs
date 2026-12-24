using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUMapGen
{
    public class BiomeWorker_RBURestricted : BiomeWorker
    {
        public override bool CanPlaceOnLayer(BiomeDef biome, PlanetLayer layer)
        {
            if (!RBU_BiomeIsolationUtility.LayerAllowed(
                    biome, RBU_BiomeDistribution.LayerTag(layer)))
                return false;
            return base.CanPlaceOnLayer(biome, layer);
        }
        public override float GetScore(BiomeDef biome, Tile tile, PlanetTile planetTile)
        {
            RBU_RestrictedBiomeConfig config = RBU_BiomeIsolationUtility.ConfigOf(biome);
            if (config == null) return 0f;
            float impossible = config.impossibleScore;
            if (config.requireWaterCovered && !tile.WaterCovered) return impossible;
            if (!RBU_BiomeIsolationUtility.IsAllowedNow(biome, planetTile)) return impossible;
            if (!string.IsNullOrEmpty(config.deferToVanillaWorker))
            {
                BiomeWorker inner = RBU_BiomeIsolationUtility.VanillaWorker(config.deferToVanillaWorker);
                if (inner != null)
                {
                    float raw = inner.GetScore(biome, tile, planetTile);
                    return raw <= impossible ? impossible : raw;
                }
            }
            return config.fixedReturnScore;
        }
    }
}
