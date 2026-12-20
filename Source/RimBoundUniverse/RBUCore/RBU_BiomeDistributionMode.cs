namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v6.5: how a tile's biome is chosen once the WorldType's per-layer pool
    /// has been resolved. VanillaPure is only used when no pool applies.
    ///
    /// v7.35 removed the two modes that never had an implementation
    /// (VanillaAllowed / HybridJitter): they consumed 30 of the 100 layout
    /// points while selecting exactly the same code path as ClimateScore, so
    /// the mode name and the actual behaviour disagreed. ClimateScore is now
    /// ClimateNormal, because that is what it does - the declared weight
    /// decides the share, a compressed climate score only nudges it.
    ///
    /// v7.3: TileHash is the intentional "fragmented world" style - every tile
    /// is rolled independently from the SAME validated candidate pool (banned
    /// biomes, layer reachability, isolation and impossible-score checks all
    /// still apply), so the high-frequency mosaic is expected output, never a
    /// fallback leak. It is chosen for ~5% of seeds by design, or forced by a
    /// WorldType's forcedWorldGenMode (see RBU_WorldTypeDef).
    /// </summary>
    public enum RBU_BiomeDistributionMode
    {
        /// <summary>No RBU rule: keep vanilla's own BiomeFrom result.</summary>
        VanillaPure,
        /// <summary>Weighted choice, compressed climate score as a gentle nudge, Perlin clustering.</summary>
        ClimateNormal,
        /// <summary>Per-tile independent weighted roll: fragmented mosaic.</summary>
        TileHash
    }
}
