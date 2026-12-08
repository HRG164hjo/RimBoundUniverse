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

        // v6.28: per-tier editable moon parameters (defaults mirror MoonSizeRules).
        public float MoonTier0Radius = 40f;
        public int MoonTier0Subdivisions = 7;
        public int MoonTier0Weight = 3;
        public float MoonTier1Radius = 50f;
        public int MoonTier1Subdivisions = 8;
        public int MoonTier1Weight = 4;
        public float MoonTier2Radius = 60f;
        public int MoonTier2Subdivisions = 9;
        public int MoonTier2Weight = 3;

        // v4.9/v6.0: universe star-map knobs.
        public float StarDensity = UniverseSettings.DefaultStarDensity;
        public int UniverseRadius = UniverseSettings.DefaultCoordinateLimit;
        public int MapScale = UniverseSettings.DefaultMapScale;
        /// <summary>v7.8: steepness of the per-planet "faction did not settle" draw.</summary>
        public float FactionAbsenceSteepness = RBUPlanetFactions.DefaultSteepness;

        // v7.0: gravship jump cooldown/charge durations (days, player adjustable).
        public int InterplanetaryCooldownDays = RBUGravshipJumpRules.DefaultInterplanetaryCooldownDays;
        public int InterstellarChargeDays = RBUGravshipJumpRules.DefaultInterstellarChargeDays;
        public int InterstellarCooldownDays = RBUGravshipJumpRules.DefaultInterstellarCooldownDays;
        public int ChargeFailureCooldownDays = RBUGravshipJumpRules.DefaultChargeFailureCooldownDays;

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

            Scribe_Values.Look(ref MoonTier0Radius, "RBU_MoonTier0Radius", 40f);
            Scribe_Values.Look(ref MoonTier0Subdivisions, "RBU_MoonTier0Sub", 7);
            Scribe_Values.Look(ref MoonTier0Weight, "RBU_MoonTier0Weight", 3);
            Scribe_Values.Look(ref MoonTier1Radius, "RBU_MoonTier1Radius", 50f);
            Scribe_Values.Look(ref MoonTier1Subdivisions, "RBU_MoonTier1Sub", 8);
            Scribe_Values.Look(ref MoonTier1Weight, "RBU_MoonTier1Weight", 4);
            Scribe_Values.Look(ref MoonTier2Radius, "RBU_MoonTier2Radius", 60f);
            Scribe_Values.Look(ref MoonTier2Subdivisions, "RBU_MoonTier2Sub", 9);
            Scribe_Values.Look(ref MoonTier2Weight, "RBU_MoonTier2Weight", 3);

            Scribe_Values.Look(ref StarDensity, "RBU_StarDensity", UniverseSettings.DefaultStarDensity);
            Scribe_Values.Look(ref UniverseRadius, "RBU_UniverseRadius", UniverseSettings.DefaultCoordinateLimit);
            Scribe_Values.Look(ref MapScale, "RBU_MapScale", UniverseSettings.DefaultMapScale);
            Scribe_Values.Look(ref FactionAbsenceSteepness, "RBU_FactionAbsenceSteepness",
                RBUPlanetFactions.DefaultSteepness);

            Scribe_Values.Look(ref InterplanetaryCooldownDays, "RBU_IPCooldownDays",
                RBUGravshipJumpRules.DefaultInterplanetaryCooldownDays);
            Scribe_Values.Look(ref InterstellarChargeDays, "RBU_ISChargeDays",
                RBUGravshipJumpRules.DefaultInterstellarChargeDays);
            Scribe_Values.Look(ref InterstellarCooldownDays, "RBU_ISCooldownDays",
                RBUGravshipJumpRules.DefaultInterstellarCooldownDays);
            Scribe_Values.Look(ref ChargeFailureCooldownDays, "RBU_ISFailureCooldownDays",
                RBUGravshipJumpRules.DefaultChargeFailureCooldownDays);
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
            MoonSizeRules.ConfigureSizes(
                new[] { MoonTier0Radius, MoonTier1Radius, MoonTier2Radius },
                new[] { MoonTier0Subdivisions, MoonTier1Subdivisions, MoonTier2Subdivisions },
                new[] { MoonTier0Weight, MoonTier1Weight, MoonTier2Weight });
            UniverseSettings.Configure(StarDensity, UniverseRadius, MapScale);
            RBUGravshipJumpRules.Configure(InterplanetaryCooldownDays, InterstellarChargeDays,
                InterstellarCooldownDays, ChargeFailureCooldownDays);
        }

        public void Validate()
        {
            if (SizeMode < (int)PlanetSizeMode.Random || SizeMode > (int)PlanetSizeMode.Vanilla)
                SizeMode = (int)PlanetSizeMode.Random;

            Tier0Radius = ClampF(Tier0Radius, 40f, 500f, 60f);
            Tier1Radius = ClampF(Tier1Radius, 40f, 500f, 80f);
            Tier2Radius = ClampF(Tier2Radius, 40f, 500f, 100f);
            Tier3Radius = ClampF(Tier3Radius, 40f, 500f, 120f);
            Tier0Subdivisions = ClampI(Tier0Subdivisions, 1, 11, 8);
            Tier1Subdivisions = ClampI(Tier1Subdivisions, 1, 11, 9);
            Tier2Subdivisions = ClampI(Tier2Subdivisions, 1, 11, 10);
            Tier3Subdivisions = ClampI(Tier3Subdivisions, 1, 11, 10);
            Tier0Weight = ClampI(Tier0Weight, 1, 1000, 9);
            Tier1Weight = ClampI(Tier1Weight, 1, 1000, 9);
            Tier2Weight = ClampI(Tier2Weight, 1, 1000, 5);
            Tier3Weight = ClampI(Tier3Weight, 1, 1000, 1);

            MoonTier0Radius = ClampF(MoonTier0Radius, 40f, 250f, 40f);
            MoonTier1Radius = ClampF(MoonTier1Radius, 40f, 250f, 50f);
            MoonTier2Radius = ClampF(MoonTier2Radius, 40f, 250f, 60f);
            MoonTier0Subdivisions = ClampI(MoonTier0Subdivisions, 1, 11, 7);
            MoonTier1Subdivisions = ClampI(MoonTier1Subdivisions, 1, 11, 8);
            MoonTier2Subdivisions = ClampI(MoonTier2Subdivisions, 1, 11, 9);
            MoonTier0Weight = ClampI(MoonTier0Weight, 1, 1000, 3);
            MoonTier1Weight = ClampI(MoonTier1Weight, 1, 1000, 4);
            MoonTier2Weight = ClampI(MoonTier2Weight, 1, 1000, 3);

            // v6.0: a saved pre-v6.0 density (1%~10%) is a different semantic;
            // reset it rather than interpreting it as a per-coordinate chance.
            if (StarDensity > UniverseSettings.MaxStarDensity)
                StarDensity = UniverseSettings.DefaultStarDensity;
            StarDensity = ClampF(StarDensity, UniverseSettings.MinStarDensity,
                UniverseSettings.MaxStarDensity, UniverseSettings.DefaultStarDensity);
            UniverseRadius = ClampI(UniverseRadius, UniverseSettings.MinCoordinateLimit,
                UniverseSettings.MaxCoordinateLimit, UniverseSettings.DefaultCoordinateLimit);
            MapScale = UniverseSettings.SnapMapScale(MapScale);
            FactionAbsenceSteepness = ClampF(FactionAbsenceSteepness,
                RBUPlanetFactions.MinSteepness, RBUPlanetFactions.MaxSteepness,
                RBUPlanetFactions.DefaultSteepness);

            InterplanetaryCooldownDays = ClampI(InterplanetaryCooldownDays,
                RBUGravshipJumpRules.MinInterplanetaryCooldownDays,
                RBUGravshipJumpRules.MaxInterplanetaryCooldownDays,
                RBUGravshipJumpRules.DefaultInterplanetaryCooldownDays);
            InterstellarChargeDays = ClampI(InterstellarChargeDays,
                RBUGravshipJumpRules.MinInterstellarChargeDays,
                RBUGravshipJumpRules.MaxInterstellarChargeDays,
                RBUGravshipJumpRules.DefaultInterstellarChargeDays);
            InterstellarCooldownDays = ClampI(InterstellarCooldownDays,
                RBUGravshipJumpRules.MinInterstellarCooldownDays,
                RBUGravshipJumpRules.MaxInterstellarCooldownDays,
                RBUGravshipJumpRules.DefaultInterstellarCooldownDays);
            ChargeFailureCooldownDays = ClampI(ChargeFailureCooldownDays,
                RBUGravshipJumpRules.MinChargeFailureCooldownDays,
                RBUGravshipJumpRules.MaxChargeFailureCooldownDays,
                RBUGravshipJumpRules.DefaultChargeFailureCooldownDays);
        }

        /// <summary>v6.28: restore all planet/moon size fields to canonical defaults.</summary>
        public void ResetSizes()
        {
            SizeMode = (int)PlanetSizeMode.Random;

            Tier0Radius = 60f; Tier0Subdivisions = 8; Tier0Weight = 9;
            Tier1Radius = 80f; Tier1Subdivisions = 9; Tier1Weight = 9;
            Tier2Radius = 100f; Tier2Subdivisions = 10; Tier2Weight = 5;
            Tier3Radius = 120f; Tier3Subdivisions = 10; Tier3Weight = 1;

            MoonTier0Radius = 40f; MoonTier0Subdivisions = 7; MoonTier0Weight = 3;
            MoonTier1Radius = 50f; MoonTier1Subdivisions = 8; MoonTier1Weight = 4;
            MoonTier2Radius = 60f; MoonTier2Subdivisions = 9; MoonTier2Weight = 3;

            Apply();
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
