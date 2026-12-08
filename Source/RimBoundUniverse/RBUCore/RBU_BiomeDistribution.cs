using System;
using RimWorld.Planet;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Deterministic, seed-driven biome layout selection and layer-tag helpers.
    /// The mode is picked ONCE per planet, never per tile: a per-tile mode roll
    /// would reintroduce the v6.4 checkerboard bug.
    /// </summary>
    public static class RBU_BiomeDistribution
    {
        // Weighted layout modes for fixed RBU_WorldTypeDef worlds. TileHash is
        // deliberately a small, explicit slice - it produces the old
        // checkerboard on purpose, but only on a few seeds.
        private const int ClimateScoreWeight = 65;
        private const int VanillaAllowedWeight = 20;
        private const int HybridJitterWeight = 10;
        private const int TileHashWeight = 5;
        private const int TotalWeight = ClimateScoreWeight + VanillaAllowedWeight +
                                        HybridJitterWeight + TileHashWeight;

        /// <summary>Layer key used by allowedBiomesByLayer.</summary>
        public static string LayerTag(PlanetLayer layer)
        {
            if (layer == null) return string.Empty;
            if (!string.IsNullOrEmpty(layer.ScenarioTag)) return layer.ScenarioTag;
            return layer.Def != null ? layer.Def.defName ?? string.Empty : string.Empty;
        }

        /// <summary>
        /// An undefined-class planet (no fixed RBU_WorldTypeDef) keeps the
        /// untouched vanilla biome scorer on every layer.
        /// </summary>
        public static RBU_BiomeDistributionMode ChooseMode(string ownerId, string worldDefName)
        {
            if (string.IsNullOrEmpty(worldDefName)) return RBU_BiomeDistributionMode.VanillaPure;
            ulong hash = UniverseIds.Hash64("RBU:BIOME_MODE:" + (ownerId ?? string.Empty) +
                                           ":" + worldDefName);
            int roll = (int)(hash % (ulong)TotalWeight);
            if (roll < ClimateScoreWeight) return RBU_BiomeDistributionMode.ClimateScore;
            if (roll < ClimateScoreWeight + VanillaAllowedWeight) return RBU_BiomeDistributionMode.VanillaAllowed;
            if (roll < ClimateScoreWeight + VanillaAllowedWeight + HybridJitterWeight)
                return RBU_BiomeDistributionMode.HybridJitter;
            return RBU_BiomeDistributionMode.TileHash;
        }

        public static ulong TileHash(string ownerId, string salt, int tileId)
        {
            return UniverseIds.Hash64("RBU:BIOME:" + (ownerId ?? string.Empty) +
                                      ":" + (salt ?? string.Empty) + ":" + tileId);
        }

        public static float Hash01(ulong hash)
        {
            return (hash & 0xFFFFUL) / 65535f;
        }
    }
}
