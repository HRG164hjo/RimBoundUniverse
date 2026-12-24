using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.27: item deterioration under a radioactive star.
    ///
    /// <c>SteadyEnvironmentEffects.FinalDeteriorationRate</c> is the single
    /// funnel every deterioration path goes through (TryDoDeteriorate,
    /// CompDissolution, DeadPlant), and it is a static method, so a postfix
    /// covers items, corpses, plants and buildings at once without touching
    /// each comp.
    ///
    /// The multiplier is applied only to things actually exposed to the sky -
    /// an item inside a roofed room keeps its normal rate - which keeps the
    /// effect readable in game rather than silently rotting the whole base.
    /// </summary>
    [HarmonyPatch(typeof(SteadyEnvironmentEffects), nameof(SteadyEnvironmentEffects.FinalDeteriorationRate),
        new[] { typeof(Thing), typeof(bool), typeof(bool), typeof(TerrainDef), typeof(List<string>) })]
    internal static class Patch_RadioactiveDeterioration
    {
        /// <summary>Multiplier on an exposed thing's deterioration rate.</summary>
        internal const float ExposedMultiplier = 3f;

        private static void Postfix(Thing t, bool roofed, ref float __result)
        {
            if (__result <= 0f || t == null) return;
            Map map = t.MapHeld;
            if (map == null || !RBURadiation.Affected(map)) return;
            // Roofed items are sheltered: the star cannot reach them.
            if (roofed) return;
            __result *= ExposedMultiplier;
        }
    }

    /// <summary>
    /// v7.27: cancer risk under a radioactive star.
    ///
    /// <c>HediffGiver.ChanceFactor</c> already multiplies by
    /// <c>StatDefOf.CancerRate</c> for carcinoma, and the birthday giver rolls
    /// on that stat. Scaling the stat keeps the number discoverable in the pawn
    /// UI and applies to every cancer source at once, so this is a StatPart
    /// rather than a tick-based dice roll.
    /// </summary>
    public sealed class StatPart_RadioactiveCancer : StatPart
    {
        public float multiplierPerCondition = 4f;

        public override void TransformValue(StatRequest req, ref float val)
        {
            Pawn pawn = req.Thing as Pawn;
            if (pawn == null || !pawn.Spawned) return;
            if (!RBURadiation.Affected(pawn.Map)) return;
            val *= multiplierPerCondition;
        }

        public override string ExplanationPart(StatRequest req)
        {
            Pawn pawn = req.Thing as Pawn;
            if (pawn == null || !pawn.Spawned || !RBURadiation.Affected(pawn.Map)) return null;
            return "RBU_StatCancer_Radioactive".Translate() + ": x" +
                   multiplierPerCondition.ToString("0.##");
        }
    }

    /// <summary>
    /// v7.28: daylight "brightness" for a radioactive-star map.
    ///
    /// Three vanilla facts decide what is and is not possible here:
    ///
    ///  1. <c>GlowGrid.GroundGlowAt</c> is capped at 1.0 and daytime
    ///     CurSkyGlow is already 1, so gameplay brightness CANNOT exceed 100%.
    ///     The 200% is therefore expressed as game effects (scorching, plant
    ///     damage, deterioration), not as a light value.
    ///  2. <c>SectionLayer_Darkness</c> draws its screen overlay with alpha
    ///     <c>1 - max(MapBrightness, CurSkyGlow)</c>. By day that is already 0,
    ///     so raising CurSkyGlow would not brighten the screen at all - it
    ///     would only light up the NIGHT, which is not what a radioactive star
    ///     should do.
    ///  3. <c>SkyManager.CurrentSkyTarget</c> only ever darkens for conditions
    ///     (LerpDarken), and its colours are the shading tint, not exposure.
    ///
    /// So the sky is left almost untouched and only a small, clearly bounded
    /// tint is applied: a warm shift and a modest shine gain, never a
    /// multiply-to-white. <see cref="MaxScreenTint"/> is the hard cap.
    /// </summary>
    [HarmonyPatch(typeof(SkyManager), "CurrentSkyTarget")]
    internal static class Patch_RadioactiveSky
    {
        /// <summary>Ceiling for the colour multiplier: 1.0 = untouched, 1.25 = +25%.</summary>
        internal const float MaxScreenTint = 1.25f;

        private static readonly FieldInfo MapField =
            AccessTools.Field(typeof(SkyManager), "map");
        private static SkyManager cachedSkyManager;
        private static Map cachedSkyMap;

        private static Map MapOf(SkyManager manager)
        {
            if (manager == null || MapField == null) return null;
            if (ReferenceEquals(manager, cachedSkyManager) && cachedSkyMap != null && !cachedSkyMap.Disposed)
                return cachedSkyMap;
            Map map = MapField.GetValue(manager) as Map;
            cachedSkyManager = manager;
            cachedSkyMap = map;
            return map;
        }

        private static void Postfix(SkyManager __instance, ref SkyTarget __result)
        {
            // SkyManager.map is a private readonly field; cache the reflection
            // lookup per instance instead of reading it on every frame.
            Map map = MapOf(__instance);
            if (map == null) return;
            GameCondition_RBUStarRadioactive condition = RBURadiation.ConditionOn(map);
            if (condition == null) return;

            SkyTarget target = __result;
            float baseGlow = target.glow;
            // v7.48: daytime outdoor light reaches 150%. Scale only during
            // daylight (base glow > 0.6) so night keeps vanilla darkness.
            float maxDaylight = condition.MaxDaylightGlow;
            if (maxDaylight > 1f && baseGlow > 0.6f)
            {
                float dayFactor = Mathf.InverseLerp(0.6f, 1f, baseGlow);
                float boosted = baseGlow * Mathf.Lerp(1f, maxDaylight, dayFactor);
                target.glow = Mathf.Min(maxDaylight, boosted);
            }

            float mult = condition.ScreenTint;
            if (mult > 1.0001f)
            {
                // Only tint where the sun already contributes: night stays night.
                float sunGlow = Mathf.Clamp01(baseGlow);
                if (sunGlow > 0.01f)
                {
                    float scale = Mathf.Lerp(1f, Mathf.Min(mult, MaxScreenTint), sunGlow);

                    // Warm shift: red gains the most, blue the least, which reads
                    // as harsh sun glare rather than a washed-out white screen.
                    Color sky = target.colors.sky;
                    sky.r = Mathf.Clamp01(sky.r * scale);
                    sky.g = Mathf.Clamp01(sky.g * Mathf.Lerp(1f, scale, 0.75f));
                    sky.b = Mathf.Clamp01(sky.b * Mathf.Lerp(1f, scale, 0.45f));
                    target.colors.sky = sky;

                    Color shadow = target.colors.shadow;
                    shadow.r = Mathf.Clamp01(shadow.r * scale);
                    shadow.g = Mathf.Clamp01(shadow.g * Mathf.Lerp(1f, scale, 0.75f));
                    shadow.b = Mathf.Clamp01(shadow.b * Mathf.Lerp(1f, scale, 0.45f));
                    target.colors.shadow = shadow;

                    // Shine is a small addition only; it must never blow out.
                    target.lightsourceShineIntensity =
                        Mathf.Clamp01(target.lightsourceShineIntensity + (mult - 1f) * 0.15f);
                    target.lightsourceShineSize = Mathf.Clamp01(target.lightsourceShineSize * scale);
                }
            }
            __result = target;
        }
    }

    /// <summary>
    /// v7.29: ground-glow floor for a radioactive-star map.
    ///
    /// Two different values drive the two halves of "how bright is it here":
    ///
    ///   * <c>GlowGrid.GroundGlowAt</c> - the GAMEPLAY value. Plant growth,
    ///     solar panels, "is it dark" checks, our own scorch test and the
    ///     darkness overlay all read it.
    ///   * <c>GlowGrid.VisualGlowAt</c> - the RENDERED value, consumed by
    ///     <c>SectionLayer_LightingOverlay</c> to shade the terrain.
    ///
    /// A floor has to be applied to both, or the screen and the simulation
    /// disagree (a dim map that grows plants like daylight, or a lit map where
    /// crops think it is night). Both are small pure lookups with no cached
    /// state, so a postfix on each is safe and cheap.
    ///
    /// <c>GroundGlowAt</c> reads accumulated local light RGB (max channel /
    /// 255 * 3.6, capped at 0.5) plus sky glow; <c>VisualGlowAt</c> returns the
    /// local light colour consumed by LightOverlay.frag.glsl. Both halves are
    /// floored to MinGroundGlow, and only an active Unnatural Darkness event
    /// suspends the floor.
    /// </summary>
    [HarmonyPatch(typeof(GlowGrid), nameof(GlowGrid.GroundGlowAt))]
    internal static class Patch_RadioactiveGroundGlowFloor
    {
        private static void Postfix(GlowGrid __instance, IntVec3 c, bool ignoreSky, ref float __result)
        {
            Map map = GlowGridAccess.MapOf(__instance);
            if (map == null) return;
            GameCondition_RBUStarRadioactive condition = RBURadiation.ConditionOn(map);
            if (condition == null) return;
            // Only an actually active Unnatural Darkness event may suspend the
            // floor. v7.48 fixes the old predicate that returned the config flag
            // itself and therefore skipped the floor on every radioactive map.
            if (RBURadiation.FloorSuspendedByUnnaturalDarkness(map)) return;
            // v7.30: ignoreSky == true means the caller wants the ARTIFICIAL
            // light only. SectionLayer_Darkness uses it to decide where a roof
            // or a mountain casts shade; flooring that would erase every
            // indoor/underground shadow on an irradiated map.
            if (ignoreSky) return;

            // v7.48: daytime 150% is driven by Patch_RadioactiveSky boosting
            // SkyManager.CurSkyGlow; vanilla GroundGlowAt already returns that
            // value for unroofed cells. Only the 30% floor is needed here.
            float floor = condition.MinGroundGlow;
            if (floor > 0f && __result < floor) __result = floor;
        }

    }

        /// <summary>GlowGrid.map is private readonly; resolve it once per grid.</summary>
        internal static class GlowGridAccess
        {
            private static readonly FieldInfo MapField = AccessTools.Field(typeof(GlowGrid), "map");
            private static GlowGrid cachedGrid;
            private static Map cachedMap;

            internal static Map MapOf(GlowGrid grid)
            {
                if (grid == null || MapField == null) return null;
                if (ReferenceEquals(grid, cachedGrid) && cachedMap != null && !cachedMap.Disposed)
                    return cachedMap;
                Map map = MapField.GetValue(grid) as Map;
                cachedGrid = grid;
                cachedMap = map;
                return map;
            }

            internal static bool TryCellOf(GlowGrid grid, int index, out IntVec3 cell)
            {
                cell = default(IntVec3);
                Map map = MapOf(grid);
                if (map == null || index < 0 || index >= map.cellIndices.NumGridCells) return false;
                cell = map.cellIndices.IndexToCell(index);
                return true;
            }
        }

    /// <summary>
    /// v7.47/v7.48: visual glow floor for the rendered lighting overlay.
    ///
    /// Two fixes over the old implementation:
    ///   * SectionLayer_LightingOverlay actually calls VisualGlowAt(int index),
    ///     so that overload must be patched too;
    ///   * VisualGlowAt RGB is the local light colour added directly by
    ///     LightOverlay.frag.glsl (alpha is the overlit/sky-cover channel), not
    ///     a 0..1 glow magnitude encoded in alpha.
    ///
    /// The shader outputs sky * (1 - roofCover) + localGlow. For each cell we
    /// add only the RGB deficit needed to reach MinGroundGlow, so already-lit
    /// cells keep their colour instead of being brightened twice.
    /// </summary>
    internal static class Patch_RadioactiveVisualGlowFloor
    {
        private const float RoofSkyCover = 100f / 255f;

        internal static void Apply(GlowGrid grid, IntVec3 cell, ref Color32 result)
        {
            Map map = GlowGridAccess.MapOf(grid);
            if (map == null || !cell.InBounds(map)) return;
            GameCondition_RBUStarRadioactive condition = RBURadiation.ConditionOn(map);
            if (condition == null) return;
            if (RBURadiation.FloorSuspendedByUnnaturalDarkness(map)) return;
            float floor = condition.MinGroundGlow;
            if (floor <= 0f) return;

            float skyFactor = map.roofGrid.Roofed(cell) ? (1f - RoofSkyCover) : 1f;
            Color sky = map.skyManager.CurSky.colors.sky;
            if (sky.r + sky.g + sky.b <= 0.0001f) sky = MatBases.LightOverlay.color;
            float needR = Mathf.Clamp01(floor - sky.r * skyFactor);
            float needG = Mathf.Clamp01(floor - sky.g * skyFactor);
            float needB = Mathf.Clamp01(floor - sky.b * skyFactor);
            int r = Mathf.Max(result.r, Mathf.RoundToInt(needR * 255f));
            int g = Mathf.Max(result.g, Mathf.RoundToInt(needG * 255f));
            int b = Mathf.Max(result.b, Mathf.RoundToInt(needB * 255f));
            result = new Color32((byte)Mathf.Min(255, r), (byte)Mathf.Min(255, g),
                (byte)Mathf.Min(255, b), result.a);
        }
    }

    [HarmonyPatch(typeof(GlowGrid), nameof(GlowGrid.VisualGlowAt), new[] { typeof(int) })]
    internal static class Patch_RadioactiveVisualGlowFloorIndex
    {
        private static void Postfix(GlowGrid __instance, int index, ref Color32 __result)
        {
            IntVec3 cell;
            if (!GlowGridAccess.TryCellOf(__instance, index, out cell)) return;
            Patch_RadioactiveVisualGlowFloor.Apply(__instance, cell, ref __result);
        }
    }

    [HarmonyPatch(typeof(GlowGrid), nameof(GlowGrid.VisualGlowAt), new[] { typeof(IntVec3) })]
    internal static class Patch_RadioactiveVisualGlowFloorCell
    {
        private static void Postfix(GlowGrid __instance, IntVec3 c, ref Color32 __result)
        {
            Patch_RadioactiveVisualGlowFloor.Apply(__instance, c, ref __result);
        }
    }

    /// <summary>
    /// v7.48: GroundGlowAt can now exceed 1.0 (150% at radioactive noon).
    /// Vanilla's GlowLabel cache only covers 0..100%, so guard the mouseover
    /// and cell-inspector lookup against an IndexOutOfRangeException.
    /// </summary>
    [HarmonyPatch(typeof(MouseoverUtility), nameof(MouseoverUtility.GetGlowLabelByValue))]
    internal static class Patch_GlowLabelOverOne
    {
        private static bool Prefix(float value, ref string __result)
        {
            if (value <= 1f) return true;
            __result = GlowGrid.PsychGlowAtGlow(value).GetLabel() + " (" + value.ToStringPercent() + ")";
            return false;
        }
    }
}
