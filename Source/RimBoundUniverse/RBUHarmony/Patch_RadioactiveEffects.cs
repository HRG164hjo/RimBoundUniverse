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

        private static void Postfix(SkyManager __instance, ref SkyTarget __result)
        {
            // SkyManager.map is a private readonly field; read it once per call.
            Map map = __instance == null || MapField == null
                ? null : MapField.GetValue(__instance) as Map;
            if (map == null) return;
            float mult = RBURadiation.ScreenTint(map);
            if (mult <= 1.0001f) return;

            SkyTarget target = __result;
            // Only tint where the sun already contributes: night stays night.
            float sunGlow = Mathf.Clamp01(target.glow);
            if (sunGlow <= 0.01f) return;
            float scale = Mathf.Lerp(1f, Mathf.Min(mult, MaxScreenTint), sunGlow);

            // Warm shift: red gains the most, blue the least, which reads as
            // harsh sun glare rather than a washed-out white screen.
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
    /// <c>VisualGlowAt</c> returns an encoded Color32: alpha carries the glow
    /// magnitude (glow = max(r,g,b)/255 * 3.6, capped at 0.5). A floor is
    /// expressed by raising alpha, which is exactly what the lighting overlay
    /// reads back out.
    /// </summary>
    [HarmonyPatch(typeof(GlowGrid), nameof(GlowGrid.GroundGlowAt))]
    internal static class Patch_RadioactiveGroundGlowFloor
    {
        private static void Postfix(GlowGrid __instance, bool ignoreSky, ref float __result)
        {
            Map map = GlowGridAccess.MapOf(__instance);
            if (map == null) return;
            float floor = RBURadiation.MinGroundGlow(map);
            if (floor <= 0f || __result >= floor) return;
            // v7.29: keep vanilla's "glow <= 0 means TOTAL darkness" logic
            // working. Unnatural Darkness must stay pitch black, otherwise its
            // own cell tests invert and the event stops doing anything.
            if (RBURadiation.ExemptUnnaturalDarkness(map)) return;
            // v7.30: ignoreSky == true means the caller wants the ARTIFICIAL
            // light only. SectionLayer_Darkness uses it to decide where a roof
            // or a mountain casts shade; flooring that would erase every
            // indoor/underground shadow on an irradiated map.
            if (ignoreSky) return;
            __result = floor;
        }

    }

    /// <summary>GlowGrid.map is private readonly; resolve it once.</summary>
    internal static class GlowGridAccess
    {
        private static readonly FieldInfo MapField = AccessTools.Field(typeof(GlowGrid), "map");

        internal static Map MapOf(GlowGrid grid)
        {
            return grid == null || MapField == null ? null : MapField.GetValue(grid) as Map;
        }
    }

    /// <summary>
    /// v7.32: the IntVec3 overload ONLY.
    ///
    /// GlowGrid has two VisualGlowAt overloads - (int index) and (IntVec3 c).
    /// Naming the method without a parameter list made Harmony's lookup
    /// ambiguous, so the whole patch class failed to apply at startup
    /// ("Ambiguous match for Color32 VisualGlowAt(Int32)") and the rendered
    /// half of the glow floor silently never ran. The explicit parameter array
    /// pins the overload the lighting overlay actually calls; the index-based
    /// one is internal plumbing and needs no floor.
    /// </summary>
    [HarmonyPatch(typeof(GlowGrid), nameof(GlowGrid.VisualGlowAt), new[] { typeof(IntVec3) })]
    internal static class Patch_RadioactiveVisualGlowFloor
    {
        /// <summary>
        /// VisualGlowAt encodes glow in alpha as glow/3.6*255, and the overlay
        /// reads max(r,g,b)/255*3.6. We only touch alpha so the colour hue of
        /// existing light is preserved.
        /// </summary>
        private static void Postfix(GlowGrid __instance, ref Color32 __result)
        {
            Map map = GlowGridAccess.MapOf(__instance);
            if (map == null) return;
            float floor = RBURadiation.MinGroundGlow(map);
            if (floor <= 0f) return;
            // Same exception as the gameplay value: the darkness event renders
            // by removing light, and a floor would make it invisible.
            if (RBURadiation.ExemptUnnaturalDarkness(map)) return;
            byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(floor / 3.6f * 255f), 0, 255);
            if (__result.a >= alpha) return;
            __result.a = alpha;
        }
    }
}
