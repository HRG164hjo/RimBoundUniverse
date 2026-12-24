using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUUI;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// Gates the vanilla "New colony" scenario page behind the RBU universe
    /// setup page.
    ///
    /// Patching Page_SelectScenario.PreOpen is not enough: WindowStack.Add calls
    /// PreOpen *before* inserting the scenario window, so a setup page added in
    /// the Prefix is inserted first and the scenario page (same WindowLayer)
    /// is drawn on top of it. Instead we patch WindowStack.Add's Postfix, remove
    /// the just-added scenario page, and re-add it only after the setup page's
    /// "Select scenario" button is pressed.
    /// </summary>
    [HarmonyPatch(typeof(WindowStack), "Add")]
    internal static class Patch_WindowStackAdd
    {
        private static void Postfix(Window window)
        {
            // Only intercept the exact vanilla page: a subclass from another mod
            // customising scenario selection keeps its own flow.
            if (window == null || window.GetType() != typeof(Page_SelectScenario)) return;
            Page_SelectScenario scenario = (Page_SelectScenario)window;
            if (RBUUniverseSetupState.SetupPageShown || RBUUniverseSetupState.Completed) return;

            RBUUniverseSetupState.SetupPageShown = true;

            // The scenario page has already been PreOpened; removing it without
            // the close sound avoids a misleading "window closed" cue. It is
            // added again by Page_RBUUniverseSetup.DoNext() after confirmation.
            Find.WindowStack.TryRemove(scenario, false);

            Page_RBUUniverseSetup setup = new Page_RBUUniverseSetup();
            setup.next = scenario;
            scenario.prev = setup;
            Find.WindowStack.Add(setup);
        }
    }

    /// <summary>
    /// Reset the one-shot gate when the Entry scene is loaded again (quit to
    /// main menu) so the next new colony asks again. Start is declared on
    /// Root_Entry in 1.7 and can be patched by Harmony.
    /// </summary>
    [HarmonyPatch(typeof(Root_Entry), "Start")]
    internal static class Patch_MainMenuReset
    {
        private static void Postfix()
        {
            RBUUniverseSetupState.Reset();
            RBUWorldGenContext.ClearSnapshots();
            RBUVacuumState.Apply(false);
        }
    }
}
