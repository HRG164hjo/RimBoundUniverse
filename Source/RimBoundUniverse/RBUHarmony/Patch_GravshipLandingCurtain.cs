using System.Reflection;
using HarmonyLib;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.12 found the black screen start point in
    /// WorldComponent_GravshipController.InitiateLanding:
    ///
    ///   Find.ScreenshotModeHandler.Active = true;      // hides main UI
    ///   PanIf(..., zoomRange.max, 1f, ...)             // camera zooms out
    ///   BeginTerrainRender(...) -> forceDrawTerrainCurtain = true
    ///   LongEventHandler("PreparingForLanding") ...
    ///
    /// WorldComponentUpdate then calls DrawTerrainCurtain(0f) every frame while
    /// that flag is set, and the curtain material textures itself from a
    /// Capture taken in the TAKEOFF scene. An RBU jump reloads the Play scene,
    /// so the texture is dead and the curtain is an opaque black quad covering
    /// the map for the whole event.
    ///
    /// v7.13 disabled the whole presentation. v7.14 tried to keep the curtain by
    /// drawing a replacement quad inside DrawTerrainCurtain - and the black
    /// screen came back (v7.15 report). DrawTerrainCurtain is not a render
    /// callback: it can run several times per frame, and anything queued there
    /// multiplies or starves depending on how the frame is flushed. v7.15 draws
    /// the replacement exactly once per frame from UniverseTravelController's
    /// MapComponentUpdate (RBULandingPresentation.DrawQueued) instead.
    ///
    /// What stays patched, all gated on RBUJumpTransitionState:
    ///   [P2] InitiateLanding.Prefix  - start the replacement curtain.
    ///   [P3] InitiateLanding.Postfix - keep the HUD visible.
    ///   [P4] Update.Prefix           - keep the HUD visible every frame.
    ///   [P5] DrawTerrainCurtain.Prefix - skip vanilla's dead-texture curtain.
    ///   [P6] ResetCutscene.Prefix    - end the replacement on every exit path.
    /// The 1-second camera zoom-out and the 10-second manned fly-in are kept.
    /// </summary>

    [HarmonyPatch(typeof(WorldComponent_GravshipController), "InitiateLanding")]
    internal static class Patch_RbuLandingInitiate
    {
        private static readonly FieldInfo LandingMarkerField =
            AccessTools.Field(typeof(WorldComponent_GravshipController), "landingMarker");

        private static void Prefix(WorldComponent_GravshipController __instance)
        {
            if (!RBUJumpTransitionState.SuppressLandingCutscene) return;
            RBULandingVisualGuard.Enter();

            // Cover what vanilla would: the ship footprint at the landing
            // marker, expanded by the same margin, or the whole map if the
            // marker cannot be read.
            CellRect bounds = CellRect.Empty;
            try
            {
                GravshipLandingMarker marker = LandingMarkerField == null
                    ? null : LandingMarkerField.GetValue(__instance) as GravshipLandingMarker;
                if (marker != null && marker.Spawned && marker.GravshipCells != null)
                {
                    IntVec3 root = marker.Position;
                    foreach (IntVec3 cell in marker.GravshipCells)
                    {
                        CellRect single = new CellRect(root.x + cell.x, root.z + cell.z, 1, 1);
                        bounds = bounds.Width <= 0 ? single : bounds.Encapsulate(single);
                    }
                    if (bounds.Width > 0) bounds = bounds.ExpandedBy(15);
                }
            }
            catch (System.Exception)
            {
                bounds = CellRect.Empty;
            }
            RBULandingPresentation.Begin(bounds);
        }

        private static void Postfix()
        {
            if (!RBUJumpTransitionState.SuppressLandingCutscene) return;
            if (Find.ScreenshotModeHandler != null)
                Find.ScreenshotModeHandler.Active = false;
        }
    }

    [HarmonyPatch(typeof(WorldComponent_GravshipController), "WorldComponentUpdate")]
    internal static class Patch_RbuLandingUpdate
    {
        private static void Prefix()
        {
            if (!RBUJumpTransitionState.SuppressLandingCutscene) return;
            // The long-event callback re-enables screenshot mode after this
            // prefix runs, so clear it on every frame of the landing.
            if (Find.ScreenshotModeHandler != null)
                Find.ScreenshotModeHandler.Active = false;
            RBULandingVisualGuard.Keep();
        }
    }

    /// <summary>
    /// v7.25: skip vanilla's 1-second zoom-out at the start of an RBU landing.
    ///
    /// PanIf(panCondition, loc, size, duration, onComplete) pans the camera out
    /// to zoomRange.max in one second. After an RBU jump the player has just
    /// come back from the star map and the camera already sits near the landing
    /// tile, so that pan reads as a violent "the view slams outwards, then the
    /// fly-in starts" - the reported "画面首先急剧缩进，随后切换到飞船落地动画".
    ///
    /// Setting panCondition to false makes PanIf take its else branch, which
    /// calls onComplete immediately: the masks are still baked, the capture is
    /// still taken and the cutscene still plays - only the camera move is
    /// skipped, so the view stays where the player left it.
    /// </summary>
    [HarmonyPatch(typeof(WorldComponent_GravshipController), "PanIf")]
    internal static class Patch_RbuLandingNoPan
    {
        private static void Prefix(ref bool panCondition)
        {
            if (RBUJumpTransitionState.SuppressLandingCutscene) panCondition = false;
        }
    }

    /// <summary>
    /// v7.15: vanilla must not draw its dead-texture curtain during an RBU
    /// landing. The replacement quad is drawn by RBULandingPresentation once
    /// per frame from the map component update.
    /// </summary>
    [HarmonyPatch(typeof(WorldComponent_GravshipController), "DrawTerrainCurtain")]
    internal static class Patch_RbuLandingNoTerrainCurtain
    {
        private static bool Prefix()
        {
            return !RBUJumpTransitionState.SuppressLandingCutscene;
        }
    }

    /// <summary>
    /// v7.15: ResetCutscene runs on a completed landing, on a load and on
    /// FinalizeInit - the single reliable place to stop the replacement curtain
    /// so it can never leak into the next landing.
    /// </summary>
    [HarmonyPatch(typeof(WorldComponent_GravshipController), "ResetCutscene")]
    internal static class Patch_RbuLandingReset
    {
        private static void Prefix()
        {
            RBULandingPresentation.End();
        }
    }
}
