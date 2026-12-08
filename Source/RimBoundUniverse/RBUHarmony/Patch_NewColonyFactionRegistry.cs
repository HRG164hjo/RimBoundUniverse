using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUFaction;
using RimBoundUniverse.RBUTravel;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.7: for a normal new colony in an existing universe, replay the
    /// universe faction roster BEFORE MapGenerator runs. This way the scenario's
    /// starting pawns are generated with the universe's ideoligion and the
    /// scenario's starting research stacks on top of the restored tree.
    ///
    /// Travel destinations do not call PreMapGenerate (v7.6), so they replay
    /// the roster in GameComponent_UniverseAnchor.StartedNewGame instead.
    /// </summary>
    [HarmonyPatch(typeof(Scenario), nameof(Scenario.PreMapGenerate))]
    internal static class Patch_NewColonyFactionRegistry
    {
        private static void Postfix()
        {
            if (RBUDestinationGameBuilder.Pending) return;
            if (!RBUUniverseSetupState.Completed || string.IsNullOrEmpty(RBUUniverseSetupState.UniverseId)) return;

            UniverseDocument doc = UniverseStore.LoadOrCreate(RBUUniverseSetupState.UniverseId, string.Empty);
            FactionUniverseRegistry.BeginNewGameApplication(doc);
        }
    }
}
