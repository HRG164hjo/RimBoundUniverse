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
        internal static void DrawQueued()
        {
            if (!active) return;
            Map map = Find.CurrentMap;
            if (map == null) return;
            int frame = Time.frameCount;
            if (frame == lastFrame) return;
            lastFrame = frame;
            if (WorldRendererUtility.DrawingMap)
            {
                reportedNotDrawn = false;
                return;
            }
            if (!reportedNotDrawn)
            {
                reportedNotDrawn = true;
                RBULog.Message("[RBU] RBU landing curtain: map not drawn this frame; " + "covering the landing area only.");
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
