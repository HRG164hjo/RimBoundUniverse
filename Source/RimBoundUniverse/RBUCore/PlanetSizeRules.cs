using System;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// How newly catalogued planets get their physical size.
    /// Random keeps the v3.5 deterministic distribution among the enabled RBU
    /// tiers; the fixed modes apply one tier (or the vanilla baseline) to every
    /// planet that has no stored catalog entry yet.
    /// </summary>
    public enum PlanetSizeMode
    {
        Random = 0,
        Small = 1,
        Medium = 2,
        Large = 3,
        Huge = 4,
        Vanilla = 5
    }

    /// <summary>Physical size tier. Radius scales the world sphere, subdivisions
    /// scale the tile count (full-sphere tiles = 10 * 3^subdivisions).</summary>
    public struct PlanetSize
    {
        public readonly string Label;
        public readonly float Radius;
        public readonly int Subdivisions;

        public PlanetSize(string label, float radius, int subdivisions)
        {
            Label = label;
            Radius = radius;
            Subdivisions = subdivisions;
        }

        public int ApproxTiles
        {
            get
            {
                int tiles = 10;
                for (int i = 0; i < Subdivisions; i++) tiles *= 3;
                return tiles;
            }
        }

        public override string ToString()
        {
            return Label + " (r=" + Radius.ToString("0.#") + ", sub=" + Subdivisions + ")";
        }
    }

    /// <summary>
    /// Pure-data planet size policy. Deliberately free of Verse/RimWorld types
    /// so the headless verification project can compile and exercise it.
    ///
    /// v3.6: the policy is user configurable through RBUSettings. It is only
    /// consulted when a planet is first catalogued. Existing planet files store
    /// radius/subdivisions explicitly and are NEVER re-derived, so changing the
    /// setting cannot retroactively resize an already generated planet.
    /// </summary>
    public static class PlanetSizeRules
    {
        /// <summary>RimWorld 1.7 vanilla baseline (Data/Core/.../PlanetLayerSettings.xml).</summary>
        public const float VanillaRadius = 100f;
        public const int VanillaSubdivisions = 10;
        public const float VanillaOrbitRadius = 130f;
        public const int VanillaOrbitSubdivisions = 5;

        public static readonly PlanetSize VanillaSize =
            new PlanetSize("Vanilla", VanillaRadius, VanillaSubdivisions);

        /// <summary>The four RBU tiers (v3.7 radii: 60/80/100/120).</summary>
        public static readonly PlanetSize[] Tiers =
        {
            new PlanetSize("Small",  60f, 8),
            new PlanetSize("Medium", 80f, 9),
            new PlanetSize("Large", 100f, 10),
            new PlanetSize("Huge",  120f, 10)
        };

        /// <summary>
        /// Relative appearance weights in Random mode: 9:9:5:1. Kept as data so
        /// the settings UI and the headless verification can both report them.
        /// </summary>
        public static readonly int[] Weights = { 9, 9, 5, 1 };

        public static int Weight(int tierIndex)
        {
            return tierIndex >= 0 && tierIndex < runtimeWeights.Length ? runtimeWeights[tierIndex] : 1;
        }

        /// <summary>v4.9: runtime-editable tiers/weights. Defaults mirror the
        /// static tables; ConfigureSizes replaces them from player settings.
        /// Static Tiers/Weights stay untouched so legacy verification still
        /// sees the immutable 60/80/100/120 and 9:9:5:1 defaults.</summary>
        private static readonly PlanetSize[] runtimeTiers =
        {
            new PlanetSize("Small",  60f, 8),
            new PlanetSize("Medium", 80f, 9),
            new PlanetSize("Large", 100f, 10),
            new PlanetSize("Huge",  120f, 10)
        };
        private static readonly int[] runtimeWeights = { 9, 9, 5, 1 };

        /// <summary>Current effective tier (reflects player edits).</summary>
        public static PlanetSize Tier(int tierIndex)
        {
            return tierIndex >= 0 && tierIndex < runtimeTiers.Length
                ? runtimeTiers[tierIndex] : runtimeTiers[1];
        }

        /// <summary>
        /// v4.9: apply player-edited radius/subdivisions/weight per tier. Invalid
        /// values fall back to the immutable defaults; weights are clamped >= 1.
        /// </summary>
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

        private static PlanetSizeMode mode = PlanetSizeMode.Random;
        private static readonly bool[] enabled = { true, true, true, true };

        public static PlanetSizeMode Mode
        {
            get { return mode; }
        }

        public static bool IsEnabled(int tierIndex)
        {
            return tierIndex >= 0 && tierIndex < enabled.Length && enabled[tierIndex];
        }

        /// <summary>Apply settings. Invalid input falls back to Random / all tiers,
        /// and at least one tier is always left enabled.</summary>
        public static void Configure(PlanetSizeMode newMode, bool[] allow)
        {
            int m = (int)newMode;
            mode = m >= 0 && m <= (int)PlanetSizeMode.Vanilla ? newMode : PlanetSizeMode.Random;

            for (int i = 0; i < enabled.Length; i++)
                enabled[i] = allow != null && i < allow.Length && allow[i];

            int count = 0;
            for (int i = 0; i < enabled.Length; i++) if (enabled[i]) count++;
            if (count == 0) enabled[1] = true; // Medium is the safe fallback.
        }

        public static void Reset()
        {
            mode = PlanetSizeMode.Random;
            for (int i = 0; i < enabled.Length; i++) enabled[i] = true;
            for (int i = 0; i < runtimeTiers.Length; i++) runtimeTiers[i] = Tiers[i];
            for (int i = 0; i < runtimeWeights.Length; i++) runtimeWeights[i] = Weights[i];
        }

        /// <summary>Size for a planet that has no stored catalog entry yet.</summary>
        public static PlanetSize Pick(string planetId)
        {
            if (mode == PlanetSizeMode.Vanilla) return VanillaSize;
            if (mode != PlanetSizeMode.Random)
            {
                int index = (int)mode - 1;
                return index >= 0 && index < runtimeTiers.Length ? runtimeTiers[index] : runtimeTiers[1];
            }
            return PickFrom(planetId, enabled, true);
        }

        /// <summary>
        /// Size used only for legacy catalog upgrades and for old files that
        /// predate the radius/subdivisions attributes. Ignores current settings
        /// so a settings change cannot resize an already known planet.
        /// </summary>
        public static PlanetSize Legacy(string planetId)
        {
            // Legacy upgrades always use the immutable defaults.
            return PickFrom(planetId, null, false);
        }

        private static PlanetSize PickFrom(string planetId, bool[] allowed, bool useRuntime)
        {
            ulong h = UniverseIds.Hash64("RBU:SIZE:" + (planetId ?? string.Empty));

            int total = 0;
            for (int i = 0; i < Tiers.Length; i++)
            {
                if (allowed != null && (i >= allowed.Length || !allowed[i])) continue;
                total += useRuntime ? runtimeWeights[i] : Weights[i];
            }
            if (total <= 0) return useRuntime ? runtimeTiers[0] : Tiers[0];

            ulong roll = h % (ulong)total;
            for (int i = 0; i < Tiers.Length; i++)
            {
                if (allowed != null && (i >= allowed.Length || !allowed[i])) continue;
                int w = useRuntime ? runtimeWeights[i] : Weights[i];
                if (roll < (ulong)w) return useRuntime ? runtimeTiers[i] : Tiers[i];
                roll -= (ulong)w;
            }
            return useRuntime ? runtimeTiers[0] : Tiers[0];
        }
    }
}
