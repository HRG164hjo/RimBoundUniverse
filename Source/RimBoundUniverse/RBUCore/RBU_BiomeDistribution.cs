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
        // v7.35: two modes only. ClimateNormal is the default look; TileHash
        // is the ~5% "fragmented world" easter egg. The old 65/20/10/5 split
        // gave three different names to one code path, so the weights are
        // renormalised onto the two that actually do something.
        private const int ClimateNormalWeight = 95;
        private const int TileHashWeight = 5;
        private const int TotalWeight = ClimateNormalWeight + TileHashWeight;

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
        ///
        /// v7.35: a WorldType may pin the mode with &lt;forcedWorldGenMode&gt;.
        /// That is the only supported way to demand a specific layout: the
        /// seed roll is skipped entirely, so the result no longer depends on
        /// the planet id.
        /// </summary>
        public static RBU_BiomeDistributionMode ChooseMode(RBUWorldTypeData world, string ownerId)
        {
            if (world == null) return RBU_BiomeDistributionMode.VanillaPure;
            if (world.ForcedWorldGenMode.HasValue) return world.ForcedWorldGenMode.Value;

            ulong hash = UniverseIds.Hash64("RBU:BIOME_MODE:" + (ownerId ?? string.Empty) +
                                           ":" + (world.DefName ?? string.Empty));
            int roll = (int)(hash % (ulong)TotalWeight);
            return roll < ClimateNormalWeight
                ? RBU_BiomeDistributionMode.ClimateNormal
                : RBU_BiomeDistributionMode.TileHash;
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
