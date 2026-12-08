using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.0.6: delay the RBU scene reload until Odyssey's takeoff cutscene has
    /// finished, then show the pure star-map transition window. Vanilla travel
    /// is suppressed for an RBU jump so it cannot race with the scene reload.
    /// </summary>
    [HarmonyPatch(typeof(GravshipUtility), "TravelTo")]
    internal static class Patch_SkipVanillaTravelForRbuJump
    {
        private static bool Prefix()
        {
            return !RBUJumpTransitionState.HasPending;
        }
    }

    [HarmonyPatch(typeof(WorldComponent_GravshipController), "TakeoffEnded")]
    internal static class Patch_RbuJumpAfterTakeoff
    {
        private static void Postfix()
        {
            if (!RBUJumpTransitionState.HasPending) return;
            if (Prefs.GravshipCutscenes) Find.WindowStack.Add(new RBUJumpTransitionWindow());
            else RBUGravshipLaunchUtility.ExecutePendingTravel();
        }
    }

    /// <summary>
    /// The travel controller reloads the Play scene while the transition
    /// window is open; re-add it once the new scene starts.
    /// </summary>
    [HarmonyPatch(typeof(Root_Play), "Start")]
    internal static class Patch_RestoreRbuJumpTransitionWindow
    {
        private static void Postfix()
        {
            if (!RBUJumpTransitionState.HasPending || !Prefs.GravshipCutscenes ||
                RBUJumpTransitionState.TransitionWindowShown) return;
            if (Find.WindowStack == null) return;
            Find.WindowStack.Add(new RBUJumpTransitionWindow());
        }
    }

    /// <summary>
    /// TravelBridge.Reset is called both at trip start and after the
    /// destination map has been restored. Only the latter has the target
    /// planet active in the anchor, so that is the landing-picker moment.
    /// </summary>
    [HarmonyPatch(typeof(TravelBridge), "Reset")]
    internal static class Patch_OpenLandingSitePicker
    {
        private static void Postfix()
        {
            if (!RBUJumpTransitionState.HasPending || RBUJumpTransitionState.LandingPickerShown) return;
            GameComponent_UniverseAnchor anchor = GameComponent_UniverseAnchor.Current;
            if (anchor == null || Find.CurrentMap == null) return;
            if (!string.Equals(anchor.ActivePlanetId, RBUJumpTransitionState.ToPlanetId)) return;
            RBUJumpTransitionState.LandingPickerShown = true;
            RBUJumpLandingPicker.Start();
        }
    }
}
