using System;
using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.5: vanilla finishes the landing cutscene in
    /// <c>WorldComponent_GravshipController.LandingEnded</c> (private). That is the
    /// only moment where the hull exists on the map and <c>Current.Game.Gravship</c>
    /// has already been cleared, so RBU restores its crew and commits the planet
    /// save here instead of at landing-picker time.
    /// </summary>
    [HarmonyPatch(typeof(WorldComponent_GravshipController), "LandingEnded")]
    internal static class Patch_GravshipLandingCompleted
    {
        private static void Postfix()
        {
            try
            {
                UniverseTravelController.AfterLandingCompleted(Find.CurrentMap);
            }
            catch (Exception ex)
            {
                RBULog.Warning("[RBU] Landing completion hook failed: " + ex);
            }
            finally
            {
                // v7.11/v7.12: the suppression must never leak into the next
                // (ordinary, in-planet) gravship landing, and the camera config
                // / screenshot mode must be restored on every exit path.
                bool wasRbuLanding = RBUJumpTransitionState.SuppressLandingCutscene;
                RBUJumpTransitionState.SuppressLandingCutscene = false;
                RBULandingVisualGuard.Exit();
                if (wasRbuLanding && Find.ScreenshotModeHandler != null)
                    Find.ScreenshotModeHandler.Active = false;
            }
        }
    }

    /// <summary>
    /// v7.14: after vanilla's LandingEnded the crew is no longer travelling, so
    /// its map membership must not linger in the in-flight Gravship world
    /// object (the 10-second cutscene deep-saves nothing, but a mid-cutscene
    /// save or a failed landing would otherwise write every pawn twice).
    /// </summary>
    [HarmonyPatch(typeof(WorldComponent_GravshipController), "LandingEnded")]
    internal static class Patch_RbuClearHandedOffPawns
    {
        private static void Prefix()
        {
            if (!RBUJumpTransitionState.SuppressLandingCutscene) return;
            RBUTravellingPawns.ClearHandedOffPawns();
        }
    }
}
