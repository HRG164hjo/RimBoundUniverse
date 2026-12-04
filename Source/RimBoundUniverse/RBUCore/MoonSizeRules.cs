using System;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v3.8: purely physical moon size policy. Deliberately separate from
    /// PlanetSizeRules so changing the planet size setting can never resize a
    /// moon, and so moon subdivisions stay low (small worlds should be cheap).
    ///
    /// Tiers: Small 40 / Medium 50 / Large 60 with 3:4:3 appearance weights.
    /// Habitability is deterministic from the moon seed:
    ///   Small  = always vacuum
    ///   Medium = 34% habitable
    ///   Large  = 67% habitable
    /// </summary>
    public static class MoonSizeRules
    {
        public static readonly PlanetSize[] Tiers =
        {
            new PlanetSize("Small Moon",  40f, 7),
            new PlanetSize("Medium Moon", 50f, 8),
            new PlanetSize("Large Moon",  60f, 9)
        };

        public static readonly int[] Weights = { 3, 4, 3 };

        public const string VacuumBiome = "RBU_RockyMoonZone";

        public static int Weight(int tierIndex)
        {
            return tierIndex >= 0 && tierIndex < Weights.Length ? Weights[tierIndex] : 1;
        }

        /// <summary>Weighted, deterministic tier for a moon id.</summary>
        public static PlanetSize Pick(string moonId)
        {
            ulong h = UniverseIds.Hash64("RBU:MOON:SIZE:" + (moonId ?? string.Empty));
            int total = 0;
            for (int i = 0; i < Tiers.Length; i++) total += Weight(i);
            int roll = (int)(h % (ulong)total);
            for (int i = 0; i < Tiers.Length; i++)
            {
                int w = Weight(i);
                if (roll < w) return Tiers[i];
                roll -= w;
            }
            return Tiers[0];
        }

        /// <summary>True when the moon can hold a breathable atmosphere layer.</summary>
        public static bool IsHabitable(string moonId, string sizeClass)
        {
            if (string.Equals(sizeClass, Tiers[0].Label, StringComparison.Ordinal)) return false;

            ulong h = UniverseIds.Hash64("RBU:MOON:HAB:" + (moonId ?? string.Empty));
            int roll = (int)(h % 100UL);
            if (string.Equals(sizeClass, Tiers[1].Label, StringComparison.Ordinal)) return roll < 34;
            return roll < 67;
        }
    }
}
