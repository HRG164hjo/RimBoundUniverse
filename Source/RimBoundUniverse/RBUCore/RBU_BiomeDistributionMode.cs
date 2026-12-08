namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v6.5: how a tile's biome is chosen once the WorldType's per-layer pool
    /// has been resolved. VanillaPure is only used when no pool applies.
    ///
    /// v7.3: TileHash is the intentional "fragmented world" style - every tile
    /// is rolled independently from the SAME validated candidate pool (banned
    /// biomes, layer reachability, isolation and impossible-score checks all
    /// still apply), so the high-frequency mosaic is expected output, never a
    /// fallback leak. It is chosen for ~5% of seeds by design.
    /// </summary>
    public enum RBU_BiomeDistributionMode
    {
        VanillaPure,
        VanillaAllowed,
        ClimateScore,
        TileHash,
        HybridJitter
    }
}
