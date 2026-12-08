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

        // v6.28: runtime-editable mirrors. The static tables above stay
        // immutable so legacy verification and old universe files keep the
        // canonical defaults.
        private static readonly PlanetSize[] runtimeTiers =
        {
            new PlanetSize("Small Moon",  40f, 7),
            new PlanetSize("Medium Moon", 50f, 8),
            new PlanetSize("Large Moon",  60f, 9)
        };
        private static readonly int[] runtimeWeights = { 3, 4, 3 };

        public const string VacuumBiome = RBUDefNames.RockyMoonZone;

        public static PlanetSize Tier(int tierIndex)
        {
            return tierIndex >= 0 && tierIndex < runtimeTiers.Length
                ? runtimeTiers[tierIndex] : runtimeTiers[0];
        }

        public static int Weight(int tierIndex)
        {
            return tierIndex >= 0 && tierIndex < runtimeWeights.Length ? runtimeWeights[tierIndex] : 1;
        }

        /// <summary>v6.28: apply player-edited moon tiers from the settings UI.</summary>
        public static void ConfigureSizes(float[] radii, int[] subdivisions, int[] weights)
        {
            for (int i = 0; i < runtimeTiers.Length; i++)
            {
                float radius = radii != null && i < radii.Length && radii[i] >= 10f
                    ? radii[i] : Tiers[i].Radius;
                int sub = subdivisions != null && i < subdivisions.Length && subdivisions[i] >= 1
                    ? subdivisions[i] : Tiers[i].Subdivisions;
                runtimeTiers[i] = new PlanetSize(Tiers[i].Label, radius, sub);
                runtimeWeights[i] = weights != null && i < weights.Length && weights[i] >= 1
                    ? weights[i] : Weights[i];
            }
        }

        /// <summary>Weighted, deterministic tier for a moon id.</summary>
        public static PlanetSize Pick(string moonId)
        {
            ulong h = UniverseIds.Hash64("RBU:MOON:SIZE:" + (moonId ?? string.Empty));
            int total = 0;
            for (int i = 0; i < runtimeTiers.Length; i++) total += Weight(i);
            int roll = (int)(h % (ulong)total);
            for (int i = 0; i < runtimeTiers.Length; i++)
            {
                int w = Weight(i);
                if (roll < w) return Tier(i);
                roll -= w;
            }
            return Tier(0);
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
