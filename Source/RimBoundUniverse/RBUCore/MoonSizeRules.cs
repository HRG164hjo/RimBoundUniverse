using System;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v7.43: moon size selection now goes through
    /// <see cref="PlanetSizeRules.Pick(string, RBUWorldKind)"/> with
    /// kind = Moon, so planet and moon sizes are declared by the same
    /// RBU_CelestialObjectSizeDef type and only differ by appliesTo.
    ///
    /// What was removed here on purpose:
    ///   - the hard-coded Small/Medium/Large moon tiers 40/50/60 with 3:4:3
    ///   - player-editable moon size overrides from the settings page
    ///   - IsHabitable(), which decided habitability from the SIZE LABEL, i.e.
    ///     "Small Moon is always vacuum, Medium 34%, Large 67%". That coupling was
    ///     already superseded by the world-type system (a moon's habitability is
    ///     now decided by which RBU_WorldTypeDef it rolls, see
    ///     StellarCatalog.ApplyMoonTypes), and it would have been meaningless once
    ///     size labels became arbitrary XML data.
    ///
    /// What stays: VacuumBiome, the biome every vacuum moon is pinned to.
    /// </summary>
    public static class MoonSizeRules
    {
        public const string VacuumBiome = RBUDefNames.RockyMoonZone;

        /// <summary>Deterministic size for a moon id, from RBU_CelestialObjectSizeDef.</summary>
        public static PlanetSize Pick(string moonId)
        {
            return PlanetSizeRules.Pick(moonId, RBUWorldKind.Moon);
        }

        /// <summary>
        /// Legacy immutable tiers, kept only so pre-7.43 moon files and any
        /// external caller that still asks for a tier index resolve to the same
        /// numbers they were generated with.
        /// </summary>
        public static readonly PlanetSize[] Tiers =
        {
            new PlanetSize("Small Moon",  40f, 7),
            new PlanetSize("Medium Moon", 50f, 8),
            new PlanetSize("Large Moon",  60f, 9)
        };

        /// <summary>Legacy weights matching <see cref="Tiers"/>.</summary>
        public static readonly int[] Weights = { 3, 4, 3 };

        /// <summary>Legacy tier accessor, kept for old callers.</summary>
        public static PlanetSize Tier(int tierIndex)
        {
            return tierIndex >= 0 && tierIndex < Tiers.Length ? Tiers[tierIndex] : Tiers[0];
        }

        public static int Weight(int tierIndex)
        {
            return tierIndex >= 0 && tierIndex < Weights.Length ? Weights[tierIndex] : 1;
        }
    }
}
