using RimWorld;
using RimWorld.Planet;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.4: worker for the three RBU_*Cavern biomes.
    ///
    /// The cavern terrain step assigns biomes directly, so this worker is only a
    /// safety net for the few vanilla paths that consult BiomeWorker
    /// (CanPlaceOnLayer / GetScore, e.g. tile mutators or a defensive
    /// BiomeFrom). It keeps every cavern biome off non-cavern layers and scores
    /// them identically there, so they can never contaminate a surface layer.
    /// </summary>
    public class BiomeWorker_RBUCavern : BiomeWorker
    {
        public override bool CanPlaceOnLayer(BiomeDef biome, PlanetLayer layer)
        {
            if (!RBU_CavernUtility.IsCavernLayer(layer)) return false;
            // Still honour layerWhitelist / onlyAllowWhitelistedBiomes.
            return base.CanPlaceOnLayer(biome, layer);
        }

        public override float GetScore(BiomeDef biome, Tile tile, PlanetTile planetTile)
        {
            return 100f;
        }
    }
}
