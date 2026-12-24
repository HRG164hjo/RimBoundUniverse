using System.Collections.Generic;
using RimBoundUniverse.RBUCavern;
using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    public sealed class GameCondition_RBUStarRadioactive : GameCondition
    {
        public float MaxDaylightGlow = 1.5f;
        public float ScreenTint = 1.18f;
        public float MinGroundGlow = 0.30f;
        public bool ExemptUnnaturalDarkness = true;
        public float ScorchGlowThreshold = 0.8f;
        public float PawnBurnChancePerTick = 0.012f;
        public float WildPawnBurnChancePerTick = 0.0015f;
        public float PawnBurnDamage = 6f;
        public float PlantDamageChancePerTick = 0.012f;
        public float WildPlantDamageChancePerTick = 0.002f;
        public float PlantDamage = 0.012f;
        public override int TransitionTicks => 0;
        public override void Init()
        {
            base.Init();
            if (MaxDaylightGlow < 1f) MaxDaylightGlow = 1.5f;
            if (ScreenTint < 1f) ScreenTint = 1.18f;
            if (MinGroundGlow < 0f) MinGroundGlow = 0f;
        }
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref MaxDaylightGlow, "RBU_RadMaxDaylight", 1.5f);
            Scribe_Values.Look(ref ScreenTint, "RBU_RadTint", 1.18f);
            Scribe_Values.Look(ref MinGroundGlow, "RBU_RadMinGlow", 0.30f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit &&
                MinGroundGlow > 0.319f && MinGroundGlow < 0.321f)
                MinGroundGlow = 0.30f;
            Scribe_Values.Look(ref ExemptUnnaturalDarkness, "RBU_RadExDarkness", true);
            Scribe_Values.Look(ref ScorchGlowThreshold, "RBU_RadGlow", 0.8f);
        }
        public override void DoCellSteadyEffects(IntVec3 c, Map map)
        {
            base.DoCellSteadyEffects(c, map);
            if (map == null || !c.InBounds(map)) return;
            if (c.Roofed(map)) return;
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
        private void ScorchPawn(Pawn pawn)
        {
            if (pawn.Dead) return;
            bool playerSide = pawn.Faction == Faction.OfPlayer ||
                              pawn.IsPrisonerOfColony || pawn.IsSlaveOfColony;
            float chance = playerSide ? PawnBurnChancePerTick : WildPawnBurnChancePerTick;
            Pawn_ApparelTracker apparel = pawn.apparel;
            if (apparel != null)
            {
                if (apparel.PsychologicallyNude) chance *= 2f;
                else if (apparel.WornApparelCount == 0) chance *= 1.5f;
            }
            if (!Rand.Chance(chance)) return;
            DamageInfo burn = new DamageInfo(DamageDefOf.Burn, PawnBurnDamage, 0.35f, -1f, null, null);
            burn.SetBodyRegion(BodyPartHeight.Undefined, BodyPartDepth.Outside);
            pawn.TakeDamage(burn);
        }
        private void ScorchPlant(Plant plant)
        {
            if (plant.Destroyed || plant.def.plant == null) return;
            if (plant.def.plant.cavePlant) return;
            float chance = plant.sown ? PlantDamageChancePerTick : WildPlantDamageChancePerTick;
            if (!Rand.Chance(chance)) return;
            plant.TakeDamage(new DamageInfo(DamageDefOf.Deterioration, PlantDamage * plant.MaxHitPoints));
        }
    }
    public static class RBURadiation
    {
        public static float ScreenTint(Map map)
        {
            GameCondition_RBUStarRadioactive condition = ConditionOn(map);
            return condition == null ? 1f : condition.ScreenTint;
        }
        public static float MaxDaylightGlow(Map map)
        {
            GameCondition_RBUStarRadioactive condition = ConditionOn(map);
            return condition == null ? 1f : condition.MaxDaylightGlow;
        }
        public static bool Affected(Map map)
        {
            return ConditionOn(map) != null;
        }
        public static float MinGroundGlow(Map map)
        {
            GameCondition_RBUStarRadioactive condition = ConditionOn(map);
            return condition == null ? 0f : condition.MinGroundGlow;
        }
        public static bool FloorSuspendedByUnnaturalDarkness(Map map)
        {
            GameCondition_RBUStarRadioactive condition = ConditionOn(map);
            if (condition == null || !condition.ExemptUnnaturalDarkness) return false;
            if (!ModsConfig.AnomalyActive || map == null || map.gameConditionManager == null) return false;
            return map.gameConditionManager.ConditionIsActive(GameConditionDefOf.UnnaturalDarkness);
        }
        private static Map cachedConditionMap;
        private static int cachedConditionTick = -1;
        private static GameCondition_RBUStarRadioactive cachedCondition;
        public static GameCondition_RBUStarRadioactive ConditionOn(Map map)
        {
            if (map == null) return null;
            int tick = GenTicks.TicksGame;
            if (ReferenceEquals(map, cachedConditionMap) && tick == cachedConditionTick)
                return cachedCondition;
            GameCondition_RBUStarRadioactive result = FindConditionOn(map);
            cachedConditionMap = map;
            cachedConditionTick = tick;
            cachedCondition = result;
            return result;
        }
        private static GameCondition_RBUStarRadioactive FindConditionOn(Map map)
        {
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
