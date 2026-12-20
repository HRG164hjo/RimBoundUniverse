using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Player-facing settings for RimBound Universe.
    ///
    /// v7.43: planet and moon sizes are NO LONGER settings. They are declared by
    /// RBU_CelestialObjectSizeDef XML defs, so this page only reports them. The
    /// 21 Tier*/MoonTier* fields and PlanetSizeMode are gone; old saves simply
    /// lose those scribed keys (Scribe skips unknown keys silently).
    /// </summary>
    public sealed class RBUSettings : ModSettings
    {
        // v4.9/v6.0: universe star-map knobs.
        public float StarDensity = UniverseSettings.DefaultStarDensity;
        public int UniverseRadius = UniverseSettings.DefaultCoordinateLimit;
        public int MapScale = UniverseSettings.DefaultMapScale;
        /// <summary>v7.8: steepness of the per-planet "faction did not settle" draw.</summary>
        public float FactionAbsenceSteepness = RBUPlanetFactions.DefaultSteepness;

        /// <summary>
        /// v7.42: whether RBU honours FactionDef.requiredCountAtGameStart when it
        /// builds a planet's faction list.
        ///
        /// Default FALSE, per the user's call: vanilla's own warning when those
        /// factions are disabled says it "reduces the number of quests", and in
        /// practice Mechanoid / Insect / Entities being absent only thins out
        /// mechanoid and insect encounters - nothing breaks, because
        /// FactionUtility.DefaultFactionFrom is null-checked at its call sites.
        /// Leaving it off also keeps RBU's tech-level filter authoritative, which
        /// is the whole point of minTechLevelHabitat.
        ///
        /// Turning it ON restores vanilla's InitializeFactions behaviour for the
        /// `factions == null` path: every def with requiredCountAtGameStart &gt; 0
        /// is force-added to every planet whose layer rules accept it, bypassing
        /// the tech filter. That is why it is a setting and not hard-coded - the
        /// two behaviours are both defensible and they conflict.
        /// </summary>
        public bool RespectRequiredFactionCount;

        /// <summary>
        /// v7.44: use vanilla's map-size picker instead of the RBU size def.
        ///
        /// FALSE (default): the starting map is sized by the RBU_CelestialObjectSizeDef
        /// of the planet/moon being landed on (see RBU_MapSizeRules). This makes a
        /// moon map genuinely smaller than a large planet, which is the point of
        /// having sizes at all.
        ///
        /// TRUE: vanilla behaviour - the player's "map size" choice in the world
        /// setup dialog is used verbatim, exactly as in an unmodded game.
        /// </summary>
        public bool UseClassicMapSize;

        /// <summary>v7.0: gravship jump cooldown/charge durations (days, player adjustable).</summary>
        public int InterplanetaryCooldownDays = RBUGravshipJumpRules.DefaultInterplanetaryCooldownDays;
        public int InterstellarChargeDays = RBUGravshipJumpRules.DefaultInterstellarChargeDays;
        public int InterstellarCooldownDays = RBUGravshipJumpRules.DefaultInterstellarCooldownDays;
        public int ChargeFailureCooldownDays = RBUGravshipJumpRules.DefaultChargeFailureCooldownDays;

        public override void ExposeData()
        {
            // v7.43: size keys (RBU_SizeMode, RBU_Tier*Radius/Sub/Weight,
            // RBU_MoonTier*) are intentionally NOT scribed any more. Scribe skips
            // unknown keys on load, so pre-7.43 settings files load cleanly with
            // those values dropped - which is what "sizes moved to XML" means.
            Scribe_Values.Look(ref StarDensity, "RBU_StarDensity", UniverseSettings.DefaultStarDensity);
            Scribe_Values.Look(ref UniverseRadius, "RBU_UniverseRadius", UniverseSettings.DefaultCoordinateLimit);
            Scribe_Values.Look(ref MapScale, "RBU_MapScale", UniverseSettings.DefaultMapScale);
            Scribe_Values.Look(ref FactionAbsenceSteepness, "RBU_FactionAbsenceSteepness",
                RBUPlanetFactions.DefaultSteepness);
            Scribe_Values.Look(ref RespectRequiredFactionCount, "RBU_RespectRequiredFactionCount", false);
            Scribe_Values.Look(ref UseClassicMapSize, "RBU_UseClassicMapSize", false);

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
            // v7.43: nothing to push into the size rules - sizes are XML defs now.
            UniverseSettings.Configure(StarDensity, UniverseRadius, MapScale);
            // v7.42: push the faction toggle into the rule class that reads it.
            RimBoundUniverse.RBUHarmony.RBUFactionRules.RespectRequiredCount = RespectRequiredFactionCount;
            RBUGravshipJumpRules.Configure(InterplanetaryCooldownDays, InterstellarChargeDays,
                InterstellarCooldownDays, ChargeFailureCooldownDays);
        }

        public void Validate()
        {
            // v7.43: no size validation - the values live in RBU_CelestialObjectSizeDef
            // and are checked by its own ConfigErrors().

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
        // v7.43: ResetSizes() is gone - there are no size values left to reset.
        // "Restore defaults" for sizes now means "use the XML defs as authored",
        // which needs no action.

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
