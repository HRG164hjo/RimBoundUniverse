using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUTravel;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v7.6: intercept the InitNewGame call that Root_Play.Start queues after our
    /// world-generation long event. For a brand-new destination planet RBU builds
    /// the game itself (no starting colony, no scenario pawns, no map until the
    /// ship lands); every other call keeps vanilla behaviour untouched.
    /// </summary>
    [HarmonyPatch(typeof(Game), nameof(Game.InitNewGame))]
    internal static class Patch_DestinationGameBuild
    {
        private static bool Prefix(Game __instance)
        {
            // TryBuild returns true when it fully handled the call.
            return !RBUDestinationGameBuilder.TryBuild(__instance);
        }

        /// <summary>
        /// v7.9: a game built without a starting colony leaves
        /// <c>world.worldPawns</c> as the empty placeholder created by the World
        /// constructor. Vanilla normally fills it in InitNewGame/PrepForMapGen;
        /// without that, the first world-pawn passToWorld (crew respawn, quest
        /// pawns, wanderers) NREs. Rebuild it after our build handled the call.
        /// </summary>
        private static void Postfix(Game __instance)
        {
            try
            {
                RBUDestinationGameBuilder.EnsureWorldPawns(__instance);
            }
            catch (System.Exception ex)
            {
                RBULog.Warning("[RBU] worldPawns recovery failed: " + ex.Message);
            }
        }
    }
}
