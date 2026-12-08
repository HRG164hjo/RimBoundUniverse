using System.Collections.Generic;
using RimBoundUniverse.RBUCavern;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    /// <summary>
    /// v7.27: the radioactive-star sky.
    ///
    /// Unlike the dark star this condition cannot use vanilla's SkyTarget path:
    /// <c>SkyManager.CurrentSkyTarget</c> only ever DARKENS (LerpDarken) for game
    /// conditions, so a condition can dim the sky but never brighten it. The
    /// brightness therefore goes through a Harmony postfix on
    /// <c>SkyManager.CurrentSkyTarget</c> (Patch_RadioactiveSky), scaled by a
    /// per-map multiplier this condition publishes.
    ///
    /// Gameplay effects are applied through <c>DoCellSteadyEffects</c>, the same
    /// hook vanilla uses for ToxicFallout and VolcanicAsh, so the per-cell walk
    /// (and its throttling) is already handled by the game:
    ///   * pawns outdoors in strong light are scorched / burned;
    ///   * plants outdoors in strong light take continuous damage;
    ///   * item deterioration and cancer risk come from StatParts
    ///     (StatPart_RadioactiveDeterioration / StatPart_RadioactiveCancer),
    ///     which keep the values visible in the stat UI.
    /// </summary>
    public sealed class GameCondition_RBUStarRadioactive : GameCondition
    {
        /// <summary>
        /// v7.28: the headline "200% daylight" figure. This is NOT a light
        /// multiplier - vanilla caps glow at 1.0 and daytime is already 1.0, so
        /// it is kept as a documented, displayable severity number and as the
        /// driver for the gameplay effects below.
        /// </summary>
        public float DaylightIntensity = 2f;

        /// <summary>
        /// v7.28: how much the SCREEN is tinted (1.0 = untouched, hard-capped at
        /// 1.25 elsewhere). Deliberately much smaller than DaylightIntensity:
        /// multiplying the sky by 2 saturates it to flat white.
        /// </summary>
        public float ScreenTint = 1.18f;

        /// <summary>
        /// v7.29: floor on ground glow, so no cell on an irradiated map is ever
        /// truly dark. 0.32 = 32%.
        ///
        /// Applied to BOTH values so the screen and the simulation agree:
        ///   * GlowGrid.GroundGlowAt - gameplay (plant growth, solar panels,
        ///     comfort, darkness thoughts);
        ///   * GlowGrid.VisualGlowAt - the rendered shade, used by
        ///     SectionLayer_LightingOverlay.
        ///
        /// Deliberate exceptions, because vanilla uses "glow &lt;= 0" as the
        /// definition of TOTAL darkness and a floor would silently disable them:
        ///   * GameCondition_UnnaturalDarkness (the darkness event must still
        ///     be pitch black, otherwise its own logic inverts);
        ///   * ThoughtWorker_SwallowedByDarkness.
        /// The floor is still skipped for cells that report exactly 0 because
        /// they expose to vacuum (GlowGrid returns default there).
        /// </summary>
        public float MinGroundGlow = 0.32f;

        /// <summary>
        /// v7.31: the ONE exemption kept for the glow floor.
        ///
        /// Vanilla's Unnatural Darkness event decides whether it is working by
        /// testing <c>GroundGlowAt(...) &lt;= 0</c> against itself. A 32% floor
        /// would make it conclude it is doing nothing and switch itself off, so
        /// that event has to keep seeing true zero light.
        ///
        /// Every other "&lt;= 0 means absolute darkness" check keeps the floor:
        /// on an irradiated world there simply is no absolute darkness, and the
        /// gameplay consequences (no dark hiding spots, no night concealment,
        /// cave plants refusing to grow) are the intended character of the star.
        /// </summary>
        public bool ExemptUnnaturalDarkness = true;

        /// <summary>Ground glow at or above which sunlight counts as "too strong".</summary>
        public float ScorchGlowThreshold = 0.8f;

        /// <summary>Chance per check tick that an exposed COLONIST takes a burn.</summary>
        public float PawnBurnChancePerTick = 0.0022f;

        /// <summary>
        /// v7.28: chance per check tick for wild animals / visitors. Much lower
        /// than the colonist rate: they have no shelter to retreat to and the
        /// player cannot protect them, so they only suffer a slow, ambient toll.
        /// </summary>
        public float WildPawnBurnChancePerTick = 0.00028f;

        /// <summary>Damage per burn event for pawns.</summary>
        public float PawnBurnDamage = 6f;

        /// <summary>Chance per check tick that a cultivated plant is damaged.</summary>
        public float PlantDamageChancePerTick = 0.004f;

        /// <summary>v7.28: chance per check tick for wild flora (much lower).</summary>
        public float WildPlantDamageChancePerTick = 0.0006f;

        /// <summary>Damage per event for plants (0.01 = 1% of plant HP).</summary>
        public float PlantDamage = 0.012f;

        public override int TransitionTicks => 0;

        public override void Init()
        {
            base.Init();
            if (DaylightIntensity < 1f) DaylightIntensity = 2f;
            if (ScreenTint < 1f) ScreenTint = 1.18f;
            if (MinGroundGlow < 0f) MinGroundGlow = 0f;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref DaylightIntensity, "RBU_RadDaylight", 2f);
            Scribe_Values.Look(ref ScreenTint, "RBU_RadTint", 1.18f);
            Scribe_Values.Look(ref MinGroundGlow, "RBU_RadMinGlow", 0.32f);
            Scribe_Values.Look(ref ExemptUnnaturalDarkness, "RBU_RadExDarkness", true);
            Scribe_Values.Look(ref ScorchGlowThreshold, "RBU_RadGlow", 0.8f);
        }

        /// <summary>
        /// Called by the game for a limited number of cells per tick while the
        /// condition is active. Only outdoor cells in strong light do anything.
        /// </summary>
        public override void DoCellSteadyEffects(IntVec3 c, Map map)
        {
            base.DoCellSteadyEffects(c, map);
            if (map == null || !c.InBounds(map)) return;
            if (c.Roofed(map)) return;
            // Vanilla's own daylight gate: no scorching at night, in rain, or
            // under a dark event. This is what keeps the effect believable.
            if (map.glowGrid.GroundGlowAt(c, ignoreCavePlants: false) < ScorchGlowThreshold) return;

            List<Thing> things = c.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                Thing thing = things[i];
                if (thing == null || thing.Destroyed) continue;

                Pawn pawn = thing as Pawn;
                if (pawn != null)
                {
                    ScorchPawn(pawn);
                    continue;
                }

                Plant plant = thing as Plant;
                if (plant != null) ScorchPlant(plant);
            }
        }

        /// <summary>
        /// v7.28: applies to wild animals and visitors too, at a much lower rate.
        ///
        /// Performance: this costs nothing extra. <c>DoCellSteadyEffects</c> is
        /// driven by <c>SteadyEnvironmentEffects.SteadyEnvironmentEffectsTick</c>,
        /// which visits <c>ceil(Area * 0.0006)</c> random cells per tick (~37
        /// cells on a 250x250 map, each cell roughly once per 28 game days at
        /// normal speed). Removing the faction filter only means the loop body
        /// runs the same Random.Chance on a pawn it used to skip - a handful of
        /// extra branches per sampled cell, not a new per-pawn scan.
        /// </summary>
        private void ScorchPawn(Pawn pawn)
        {
            if (pawn.Dead) return;
            bool playerSide = pawn.Faction == Faction.OfPlayer ||
                              pawn.IsPrisonerOfColony || pawn.IsSlaveOfColony;

            // Clothing shields. A bare-headed pawn burns more readily than a
            // fully covered one - this is what makes hats and dusters matter
            // under a radioactive sky.
            float chance = playerSide ? PawnBurnChancePerTick : WildPawnBurnChancePerTick;
            Pawn_ApparelTracker apparel = pawn.apparel;
            if (apparel != null)
            {
                if (apparel.PsychologicallyNude) chance *= 2f;
                else if (apparel.WornApparelCount == 0) chance *= 1.5f;
            }
            if (!Rand.Chance(chance)) return;

            BodyPartRecord part = pawn.RaceProps.body.AllParts.RandomElementWithFallback();
            pawn.TakeDamage(new DamageInfo(DamageDefOf.Burn, PawnBurnDamage, 0.35f, -1f, null, part));
        }

        /// <summary>
        /// v7.28: wild flora is now affected as well, at a far lower rate so the
        /// biome is not stripped bare. Cave plants stay immune either way.
        /// </summary>
        private void ScorchPlant(Plant plant)
        {
            if (plant.Destroyed || plant.def.plant == null) return;
            if (plant.def.plant.cavePlant) return;
            float chance = plant.sown ? PlantDamageChancePerTick : WildPlantDamageChancePerTick;
            if (!Rand.Chance(chance)) return;
            plant.TakeDamage(new DamageInfo(DamageDefOf.Deterioration, PlantDamage * plant.MaxHitPoints));
        }
    }

    /// <summary>
    /// Runtime lookup: which maps currently carry the radioactive sky, and how
    /// strongly. Used by the sky postfix, the scorch ticks, the plant damage and
    /// the deterioration StatPart so they all read one source of truth.
    /// </summary>
    public static class RBURadiation
    {
        /// <summary>
        /// Screen tint multiplier for this map's sky, or 1 when unaffected.
        /// Kept small on purpose - see Patch_RadioactiveSky.
        /// </summary>
        public static float ScreenTint(Map map)
        {
            GameCondition_RBUStarRadioactive condition = ConditionOn(map);
            return condition == null ? 1f : condition.ScreenTint;
        }

        /// <summary>
        /// Gameplay severity of the star (the "200%" figure). This is the
        /// number effects scale from; it is NOT a light value.
        /// </summary>
        public static float DaylightIntensity(Map map)
        {
            GameCondition_RBUStarRadioactive condition = ConditionOn(map);
            return condition == null ? 1f : condition.DaylightIntensity;
        }

        public static bool Affected(Map map)
        {
            return ConditionOn(map) != null;
        }

        /// <summary>
        /// v7.29: glow floor for this map (0 when unaffected). Read by the
        /// GlowGrid patches for both the gameplay and the rendered value.
        /// </summary>
        public static float MinGroundGlow(Map map)
        {
            GameCondition_RBUStarRadioactive condition = ConditionOn(map);
            return condition == null ? 0f : condition.MinGroundGlow;
        }

        /// <summary>
        /// v7.31: the only exemption the glow floor honours.
        ///
        /// The Unnatural Darkness event tests <c>GroundGlowAt(...) &lt;= 0</c>
        /// against itself to know whether it is working; a floor would make it
        /// switch itself off. Everything else sees the floored value.
        /// </summary>
        public static bool ExemptUnnaturalDarkness(Map map)
        {
            GameCondition_RBUStarRadioactive condition = ConditionOn(map);
            return condition != null && condition.ExemptUnnaturalDarkness;
        }

        public static GameCondition_RBUStarRadioactive ConditionOn(Map map)
        {
            if (map == null) return null;
            // Cavern maps are underground: the star cannot reach them.
            if (RBU_CavernUtility.IsCavernTile(map.Tile)) return null;
            GameConditionManager manager = map.gameConditionManager;
            if (manager == null) return null;
            List<GameCondition> active = manager.ActiveConditions;
            if (active == null) return null;
            for (int i = 0; i < active.Count; i++)
            {
                GameCondition_RBUStarRadioactive condition = active[i] as GameCondition_RBUStarRadioactive;
                if (condition != null) return condition;
            }
            return null;
        }
    }
}
