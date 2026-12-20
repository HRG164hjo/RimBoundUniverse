using HarmonyLib;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUDefs;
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
            // v7.44: size the starting map from the body before vanilla reads
            // initData.mapSize. Must run on BOTH paths - the RBU-built
            // destination game and a normal new colony - otherwise a moon
            // landing would silently use the planet-scale value.
            ApplyRbuMapSize(__instance);

            // TryBuild returns true when it fully handled the call.
            return !RBUDestinationGameBuilder.TryBuild(__instance);
        }

        /// <summary>
        /// Rewrites GameInitData.mapSize when the classic-size setting is off.
        /// A zero result means "leave vanilla alone" (classic mode, or the body's
        /// size is unknown), so this can never make things worse than vanilla.
        /// </summary>
        private static void ApplyRbuMapSize(Game game)
        {
            try
            {
                if (game == null || game.InitData == null) return;
                int size = RBU_MapSizeRules.ResolveCurrentMapSize();
                if (size <= 0) return;
                if (game.InitData.mapSize == size) return;
                RBULog.Message("[RBU] map size " + game.InitData.mapSize + " -> " + size +
                               " (from celestial object size)");
                game.InitData.mapSize = size;
            }
            catch (System.Exception ex)
            {
                RBULog.Warning("[RBU] map size override failed: " + ex.Message);
            }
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
