using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.23: the charge indicator for an RBU interstellar charge (plan A).
    ///
    /// Two earlier attempts drew a 3D quad / pie mesh with Graphics.DrawMesh.
    /// The draw code provably ran (the log printed "Charge disc drawn for 4
    /// engine(s)") but nothing was visible: a billboarded, alpha-blended quad
    /// emitted from MapComponentUpdate competes with the engine's own orb layer
    /// and the map mesh sort order, and any of those silently swallows it.
    ///
    /// This version draws in SCREEN space with the IMGUI Widgets API from
    /// MapComponentOnGUI, which runs after the map is rendered. A UI-layer
    /// circle can never be hidden behind terrain, roofs or the engine graphic,
    /// so the indicator is guaranteed to be visible whenever the engine is on
    /// screen.
    ///
    /// Cues (plan A only):
    ///   charging : amber ring, filling CLOCKWISE from twelve o'clock with the
    ///              charge progress, gentle breathing.
    ///   ready    : full ring, green.
    ///   cooldown : nothing - the engine keeps the untouched grey vanilla
    ///              cooldown texture and has no ring at all.
    /// </summary>
    internal static class RBUChargeVisual
    {
        private const float MinRadiusPixels = 26f;
        private const float MaxRadiusPixels = 120f;
        private const int Segments = 96;
        /// <summary>v7.26: ring radius in cells relative to the engine footprint.</summary>
        private const float RadiusCells = 0.75f;
        /// <summary>v7.26: ~1.7x the previous 3 px track / 4.5 px fill.</summary>
        private const float TrackThickness = 5.5f;
        private const float FillThickness = 8f;

        private static readonly Color ChargeColor = new Color(0.96f, 0.68f, 0.22f, 1f);
        private static readonly Color ReadyColor = new Color(0.42f, 0.82f, 0.38f, 1f);

        private static bool loggedOnce;

        /// <summary>0..1 charge progress; a ready drive reports 1.</summary>
        internal static float Progress(WorldComponent_RBUJumpChargeState state)
        {
            if (state == null) return 0f;
            if (!state.IsCharging)
                return state.State == RBUChargeState.Ready || state.State == RBUChargeState.Spent ? 1f : 0f;
            if (state.RequiredTicks <= 0) return 1f;
            return Mathf.Clamp01((float)state.ChargeTicks / state.RequiredTicks);
        }

        internal static bool ShouldDraw(WorldComponent_RBUJumpChargeState state)
        {
            return state != null && (state.IsCharging || state.State == RBUChargeState.Ready);
        }

        /// <summary>Draw a ring over every engine on the current map.</summary>
        internal static void DrawAll(WorldComponent_RBUJumpChargeState state)
        {
            if (!ShouldDraw(state)) return;
            Map map = Find.CurrentMap;
            if (map == null) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;

            List<Building_GravEngine> engines = RBUGravEngineSet.CollectCached(map);
            if (engines == null || engines.Count == 0) return;

            float progress = Progress(state);
            float alpha = state.IsCharging
                ? 0.85f + 0.15f * Mathf.Sin(Time.realtimeSinceStartup * 2.1f)
                : 1f;
            Color color = state.IsCharging ? ChargeColor : ReadyColor;
            color.a = alpha;

            Vector2 cameraPos = new Vector2(Find.Camera.transform.position.x, Find.Camera.transform.position.z);
            int drawn = 0;
            for (int i = 0; i < engines.Count; i++)
            {
                Building_GravEngine engine = engines[i];
                if (engine == null || !engine.Spawned || engine.Map != map) continue;
                if (DrawRing(engine, cameraPos, color, progress)) drawn++;
            }
            if (drawn > 0 && !loggedOnce)
            {
                loggedOnce = true;
                RBULog.Message("[RBU] Charge ring drawn over " + drawn + " engine(s), progress " +
                               progress.ToString("0.000") + ", running=" + state.IsCharging + ".");
            }
        }

        private static bool DrawRing(Building_GravEngine engine, Vector2 cameraPos, Color color, float progress)
        {
            Vector3 world = engine.DrawPos;
            // v7.26: divide by Prefs.UIScale exactly like every vanilla caller
            // (GenMapUI.LabelDrawPosFor, GenUI.DrawText, SilhouetteUtility).
            // WorldToScreenPoint returns DEVICE pixels while IMGUI draws in
            // logical units, so skipping the division offsets the ring by the
            // player's UI-scale factor - the reported "ring not on the engine".
            Vector2 screen = Find.Camera.WorldToScreenPoint(world) / Prefs.UIScale;
            // Behind the camera or off the visible area: skip quietly.
            if (screen.x < 0f || screen.y < 0f ||
                screen.x > UI.screenWidth || screen.y > UI.screenHeight) return false;

            float pixelsPerCell = Find.CameraDriver != null
                ? Find.CameraDriver.CellSizePixels / Prefs.UIScale
                : 32f;
            float cellSpan = Mathf.Max(engine.def.Size.x, engine.def.Size.z);
            float radius = Mathf.Clamp(cellSpan * pixelsPerCell * RadiusCells, MinRadiusPixels, MaxRadiusPixels);
            // IMGUI y grows downwards, worldToScreenPoint grows upwards.
            Vector2 center = new Vector2(screen.x, UI.screenHeight - screen.y);

            DrawArc(center, radius, 1f, new Color(color.r, color.g, color.b, color.a * 0.22f), TrackThickness);
            if (progress > 0f) DrawArc(center, radius, progress, color, FillThickness);
            return true;
        }

        /// <summary>
        /// Clockwise arc from twelve o'clock covering <paramref name="fraction"/>
        /// of the circle, as a fan of short line segments.
        /// </summary>
        private static void DrawArc(Vector2 center, float radius, float fraction, Color color, float thickness)
        {
            int steps = Mathf.Max(2, Mathf.RoundToInt(Segments * Mathf.Clamp01(fraction)));
            float sweep = Mathf.Clamp01(fraction) * Mathf.PI * 2f;
            Vector2 previous = PointOnCircle(center, radius, 0f);
            for (int i = 1; i <= steps; i++)
            {
                float angle = sweep * i / steps;
                Vector2 current = PointOnCircle(center, radius, angle);
                Widgets.DrawLine(previous, current, color, thickness);
                previous = current;
            }
        }

        private static Vector2 PointOnCircle(Vector2 center, float radius, float angle)
        {
            // Start at 12 o'clock, go clockwise in screen space.
            return new Vector2(center.x + Mathf.Sin(angle) * radius,
                center.y - Mathf.Cos(angle) * radius);
        }
    }
}
