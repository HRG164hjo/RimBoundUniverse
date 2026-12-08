using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUMapGen
{
    /// <summary>
    /// v7.34: one generic worker for every RBU surface biome, replacing the
    /// per-biome classes (BiomeWorker_RBUToxic, BiomeWorker_RBULavaOcean,
    /// BiomeWorker_RBUMoonZone) and, importantly, the vanilla
    /// <c>BiomeWorker_Ocean</c> that some biomes still used.
    ///
    /// That last point was a real bug: RBU_OcularOcean / RBU_OcularLake declared
    /// <c>RBU_BiomeIsolation</c> but ran vanilla's BiomeWorker_Ocean, which never
    /// reads mod extensions - so their isolation was silently inert and they
    /// could appear on planets whose world type does not list them.
    ///
    /// Behaviour is now entirely data-driven through
    /// <see cref="RBU_RestrictedBiomeConfig"/>:
    ///   * CanPlaceOnLayer - allowedPlanetLayers (cheapest place: vanilla skips
    ///     GetScore entirely when this returns false).
    ///   * GetScore - world-type isolation, water requirement and the fixed
    ///     score, so one class covers 1f oceans and 100f moon zones.
    ///
    /// Cavern biomes deliberately keep BiomeWorker_RBUCavern: their eligibility
    /// depends on being INSIDE the cavern layer rather than having a fixed
    /// score, and folding them in here would blur that distinction.
    /// </summary>
    public class BiomeWorker_RBURestricted : BiomeWorker
    {
        public override bool CanPlaceOnLayer(BiomeDef biome, PlanetLayer layer)
        {
            // Layer whitelist from XML. Empty list = no restriction, so every
            // pre-existing biome behaves exactly as before.
            if (!RBU_BiomeIsolationUtility.LayerAllowed(
                    biome, RBU_BiomeDistribution.LayerTag(layer)))
                return false;
            // Still honour vanilla layerWhitelist / onlyAllowWhitelistedBiomes.
            return base.CanPlaceOnLayer(biome, layer);
        }

        public override float GetScore(BiomeDef biome, Tile tile, PlanetTile planetTile)
        {
            RBU_RestrictedBiomeConfig config = RBU_BiomeIsolationUtility.ConfigOf(biome);
            if (config == null) return 0f;

            float impossible = config.impossibleScore;

            // Water-only biomes (oceans, lakes) reject land outright.
            if (config.requireWaterCovered && !tile.WaterCovered) return impossible;

            // World-type isolation + layer whitelist. Non-RBU generation gets
            // the impossible score, so these biomes can never leak into
            // vanilla world generation or an unrelated RBU world type.
            if (!RBU_BiomeIsolationUtility.IsAllowedNow(biome, planetTile)) return impossible;

            // v7.34: optionally defer to a vanilla worker's own climate scoring.
            // RBU_Garden needs BiomeWorker_TemperateForest's temperature and
            // rainfall response; a flat score would flatten the latitude bands.
            if (!string.IsNullOrEmpty(config.deferToVanillaWorker))
            {
                BiomeWorker inner = RBU_BiomeIsolationUtility.VanillaWorker(config.deferToVanillaWorker);
                if (inner != null)
                {
                    float raw = inner.GetScore(biome, tile, planetTile);
                    // Keep the inner worker's own veto but never let it exceed
                    // the configured ceiling.
                    return raw <= impossible ? impossible : raw;
                }
            }
            return config.fixedReturnScore;
        }
    }
}
