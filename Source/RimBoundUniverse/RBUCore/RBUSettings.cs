using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Player-facing settings for RimBound Universe.
    ///
    /// v4.9:
    /// - star-map occupancy and universe size (captured into newly created
    ///   universes; existing universes keep their stored coordinate limit);
    /// - per-tier planet size radius/subdivisions/random weight.
    ///
    /// Values are pushed into the pure-data rule classes on load and after
    /// every UI change. Planet files store their radius/subdivisions explicitly,
    /// so a size change applies to newly catalogued planets only.
    /// </summary>
    public sealed class RBUSettings : ModSettings
    {
        /// <summary>See PlanetSizeMode: 0 random, 1..4 RBU tiers, 5 vanilla.</summary>
        public int SizeMode = (int)PlanetSizeMode.Random;

        // v4.9: per-tier editable parameters (defaults mirror PlanetSizeRules).
        public float Tier0Radius = 60f;
        public int Tier0Subdivisions = 8;
        public int Tier0Weight = 9;
        public float Tier1Radius = 80f;
        public int Tier1Subdivisions = 9;
        public int Tier1Weight = 9;
        public float Tier2Radius = 100f;
        public int Tier2Subdivisions = 10;
        public int Tier2Weight = 5;
        public float Tier3Radius = 120f;
        public int Tier3Subdivisions = 10;
        public int Tier3Weight = 1;

        // v4.9: universe star-map knobs.
        public float StarDensity = UniverseSettings.DefaultStarDensity;
        public int UniverseRadius = UniverseSettings.DefaultCoordinateLimit;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref SizeMode, "RBU_SizeMode", (int)PlanetSizeMode.Random);

            Scribe_Values.Look(ref Tier0Radius, "RBU_Tier0Radius", 60f);
            Scribe_Values.Look(ref Tier0Subdivisions, "RBU_Tier0Sub", 8);
            Scribe_Values.Look(ref Tier0Weight, "RBU_Tier0Weight", 9);
            Scribe_Values.Look(ref Tier1Radius, "RBU_Tier1Radius", 80f);
            Scribe_Values.Look(ref Tier1Subdivisions, "RBU_Tier1Sub", 9);
            Scribe_Values.Look(ref Tier1Weight, "RBU_Tier1Weight", 9);
            Scribe_Values.Look(ref Tier2Radius, "RBU_Tier2Radius", 100f);
            Scribe_Values.Look(ref Tier2Subdivisions, "RBU_Tier2Sub", 10);
            Scribe_Values.Look(ref Tier2Weight, "RBU_Tier2Weight", 5);
            Scribe_Values.Look(ref Tier3Radius, "RBU_Tier3Radius", 120f);
            Scribe_Values.Look(ref Tier3Subdivisions, "RBU_Tier3Sub", 10);
            Scribe_Values.Look(ref Tier3Weight, "RBU_Tier3Weight", 1);

            Scribe_Values.Look(ref StarDensity, "RBU_StarDensity", UniverseSettings.DefaultStarDensity);
            Scribe_Values.Look(ref UniverseRadius, "RBU_UniverseRadius", UniverseSettings.DefaultCoordinateLimit);
        }

        /// <summary>Called on load and whenever the settings dialog changes a value.</summary>
        public void Apply()
        {
            Validate();
            // v4.9: all four tiers are always available; per-tier weight controls
            // frequency, so the old allow/disable flags are no longer used.
            PlanetSizeRules.Configure((PlanetSizeMode)SizeMode, new[] { true, true, true, true });
            PlanetSizeRules.ConfigureSizes(
                new[] { Tier0Radius, Tier1Radius, Tier2Radius, Tier3Radius },
                new[] { Tier0Subdivisions, Tier1Subdivisions, Tier2Subdivisions, Tier3Subdivisions },
                new[] { Tier0Weight, Tier1Weight, Tier2Weight, Tier3Weight });
            UniverseSettings.Configure(StarDensity, UniverseRadius);
        }

        public void Validate()
        {
            if (SizeMode < (int)PlanetSizeMode.Random || SizeMode > (int)PlanetSizeMode.Vanilla)
                SizeMode = (int)PlanetSizeMode.Random;

            Tier0Radius = ClampF(Tier0Radius, 10f, 500f, 60f);
            Tier1Radius = ClampF(Tier1Radius, 10f, 500f, 80f);
            Tier2Radius = ClampF(Tier2Radius, 10f, 500f, 100f);
            Tier3Radius = ClampF(Tier3Radius, 10f, 500f, 120f);
            Tier0Subdivisions = ClampI(Tier0Subdivisions, 1, 11, 8);
            Tier1Subdivisions = ClampI(Tier1Subdivisions, 1, 11, 9);
            Tier2Subdivisions = ClampI(Tier2Subdivisions, 1, 11, 10);
            Tier3Subdivisions = ClampI(Tier3Subdivisions, 1, 11, 10);
            Tier0Weight = ClampI(Tier0Weight, 1, 1000, 9);
            Tier1Weight = ClampI(Tier1Weight, 1, 1000, 9);
            Tier2Weight = ClampI(Tier2Weight, 1, 1000, 5);
            Tier3Weight = ClampI(Tier3Weight, 1, 1000, 1);

            StarDensity = ClampF(StarDensity, UniverseSettings.MinStarDensity,
                UniverseSettings.MaxStarDensity, UniverseSettings.DefaultStarDensity);
            UniverseRadius = ClampI(UniverseRadius, UniverseSettings.MinCoordinateLimit,
                UniverseSettings.MaxCoordinateLimit, UniverseSettings.DefaultCoordinateLimit);
        }

        private static float ClampF(float value, float min, float max, float fallback)
        {
            return float.IsNaN(value) ? fallback : (value < min ? min : (value > max ? max : value));
        }

        private static int ClampI(int value, int min, int max, int fallback)
        {
            return value < min || value > max ? fallback : value;
        }
    }
}
