using System;
using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.18: the terrain curtain for an RBU landing - minimal, non-blocking form.
    ///
    /// Odyssey's curtain is textured from a Capture taken in the TAKEOFF scene,
    /// which does not exist after the RBU Play-scene reload: the quad draws with
    /// a dead texture and covers the map in black for the entire
    /// "PreparingForLanding" event.
    ///
    /// v7.14 and v7.15 both replaced that quad with a solid colour over the
    /// whole map, and the black screen stayed while the recorded fly-in was
    /// visible after jumping the camera to a colonist. That points at the
    /// replacement quad itself, not at the camera. v7.18 stops guessing:
    ///
    ///   * the replacement draws ONLY when the map is not being rendered at all
    ///     (WorldRendererUtility.DrawingMap == false). During a normal landing
    ///     the map IS drawn, so nothing is drawn here and the player sees the
    ///     real, intact vanilla fly-in;
    ///   * when it does draw, it covers a local area around the landing spot -
    ///     never the whole map - so it cannot be mistaken for "everything black".
    ///
    /// One log line ("map not drawn this frame") records which branch ran, so a
    /// recurrence is immediately diagnosable.
    /// </summary>
    /// <remarks>
    /// v7.20: [StaticConstructorOnStartup] is REQUIRED - the cached Material
    /// field would otherwise be unusable at draw time (and Unity logs the
    /// "probably needs a StaticConstructorOnStartup attribute" warning).
    /// </remarks>
    [StaticConstructorOnStartup]
    internal static class RBULandingPresentation
    {
        private const float AltitudeOffset = 0.03658537f;

        private static readonly FieldInfo TimeLeftField =
            AccessTools.Field(typeof(WorldComponent_GravshipController), "timeLeft");

        private static bool active;
        private static CellRect bounds;
        private static int lastFrame = -1;
        private static bool reportedNotDrawn;
        private static Material cachedMaterial;
        private static Color cachedColor = Color.clear;

        /// <summary>
        /// v7.15: the terrain Capture is the only one with a null engine
        /// (Capture.IsTerrainCapture). The ship capture keeps an engine and is
        /// never touched, so the fly-in animation stays vanilla.
        /// </summary>
        internal static bool Replaces(Capture capture)
        {
            return capture != null && capture.IsTerrainCapture;
        }

        internal static void Begin(CellRect curtainBounds)
        {
            active = true;
            lastFrame = -1;
            reportedNotDrawn = false;
            Map map = Find.CurrentMap;
            bounds = curtainBounds;
            if (map != null && (bounds.Width <= 0 || bounds.Height <= 0))
                bounds = DefaultBounds(map);
        }

        internal static void End()
        {
            active = false;
            lastFrame = -1;
        }

        /// <summary>Called once per frame while the landing runs.</summary>
        internal static void DrawQueued()
        {
            if (!active) return;
            Map map = Find.CurrentMap;
            if (map == null) return;

            int frame = Time.frameCount;
            if (frame == lastFrame) return;
            lastFrame = frame;

            // v7.18: only step in when the map is genuinely not being drawn.
            // Otherwise vanilla renders the landing normally, and a cover-up
            // quad is exactly what produced the earlier black screen.
            if (WorldRendererUtility.DrawingMap)
            {
                reportedNotDrawn = false;
                return;
            }
            if (!reportedNotDrawn)
            {
                reportedNotDrawn = true;
                RBULog.Message("[RBU] RBU landing curtain: map not drawn this frame; " +
                               "covering the landing area only.");
            }

            float progress = Progress();
            float alpha = progress <= 0f
                ? 1f
                : Mathf.Clamp01(1f - Mathf.InverseLerp(0.9f, 1f, progress));
            if (alpha <= 0f) return;

            Color color = new Color(0.045f, 0.055f, 0.075f, alpha);
            if (cachedMaterial == null || cachedColor != color)
            {
                cachedMaterial = SolidColorMaterials.SimpleSolidColorMaterial(color, true);
                cachedColor = color;
            }

            CellRect rect = bounds;
            if (rect.Width <= 0 || rect.Height <= 0) rect = DefaultBounds(map);

            Vector3 offset = Vector3.up * (AltitudeLayer.Skyfaller.AltitudeFor() - AltitudeOffset);
            GenDraw.DrawCellRect(rect, offset, cachedMaterial, null, 0);
        }

        private static CellRect DefaultBounds(Map map)
        {
            return new CellRect(map.Size.x / 2 - 30, map.Size.z / 2 - 30, 60, 60);
        }

        /// <summary>0..1 cutscene progress, read from vanilla's own clock.</summary>
        private static float Progress()
        {
            WorldComponent_GravshipController controller = Find.GravshipController;
            if (controller == null || TimeLeftField == null) return 0f;
            try
            {
                float timeLeft = (float)TimeLeftField.GetValue(controller);
                return Mathf.Clamp01(1f - timeLeft / 10f);
            }
            catch (Exception)
            {
                return 0f;
            }
        }
    }
}
