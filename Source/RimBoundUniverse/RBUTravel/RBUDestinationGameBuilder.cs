using System;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Profile;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.6: builds the destination game without Game.InitNewGame.
    ///
    /// InitNewGame always
    ///   * looks up a player Settlement (it errors when there is none),
    ///   * generates that colony map, which spawns the scenario's starting
    ///     pawns via ScenPart_PlayerPawnsArriveMethod,
    ///   * applies scenario starting research / thoughts / PostGameStart.
    /// None of that belongs to a planet the crew merely visits, so RBU builds
    /// the game itself: world already generated, calendar/map size set, no map
    /// at all.
    ///
    /// "No map" is not an exotic state - it is exactly what vanilla does between
    /// gravship takeoff (GravshipUtility.AbandonMap) and landing, and RimWorld
    /// supports saving/loading it (Game.LoadGame accepts currentMapIndex == -1).
    /// The player then picks a landing tile on the world map and
    /// GravshipUtility.ArriveNewMap generates the real map.
    ///
    /// Requested only for brand-new planet/moon generation; the reliable
    /// "load existing destination save" path never touches this.
    /// </summary>
    public static class RBUDestinationGameBuilder
    {
        private static bool pending;
        private static bool inMaplessNewGame;

        public static bool Pending { get { return pending; } }

        /// <summary>
        /// v7.11: true only while the mapless destination game is running
        /// GameComponentUtility.StartedNewGame. Vanilla game components assume a
        /// player home map exists at that point (GameComponent_Anomaly dereferences
        /// Find.AnyPlayerHomeMap), so the Anomaly patch below uses this flag to
        /// install a map-safe equivalent without changing any other new game.
        /// </summary>
        public static bool InMaplessNewGame { get { return inMaplessNewGame; } }

        public static void Request()
        {
            pending = true;
        }

        public static void Cancel()
        {
            pending = false;
        }

        /// <summary>
        /// v7.9: the destination Game never ran vanilla's InitNewGame, so the
        /// world's pawn container may be an uninitialised placeholder. Rebuild
        /// it once so PassToWorld/GC never touches a null inner set.
        /// </summary>
        public static void EnsureWorldPawns(Game game)
        {
            if (game == null) return;
            World world = game.World;
            if (world == null || world.worldPawns != null) return;
            world.worldPawns = new WorldPawns();
            RBULog.Message("[RBU] Recreated worldPawns for the destination game.");
        }

        /// <summary>Returns true when the vanilla InitNewGame body must be skipped.</summary>
        public static bool TryBuild(Game game)
        {
            if (!pending) return false;
            pending = false;
            if (game == null) return false;

            try
            {
                Current.ProgramState = ProgramState.MapInitializing;
                Game.ClearCaches();
                try { MemoryUtility.UnloadUnusedUnityAssets(); }
                catch (Exception ex) { RBULog.Warning("[RBU] Could not unload unused assets: " + ex.Message); }

                if (game.World == null)
                {
                    RBULog.Error("[RBU] Destination world is missing; falling back to InitNewGame.");
                    return false;
                }

                GameInitData init = game.InitData;
                // v7.44: the destination body's size wins unless the player
                // enabled classic map sizes. Clamp stays generous (150..500) so a
                // small moon is not silently inflated to the old 200 floor.
                int rbuSize = RBU_MapSizeRules.ResolveCurrentMapSize();
                int baseSize = rbuSize > 0 ? rbuSize : (init != null ? init.mapSize : 250);
                int size = Mathf.Clamp(baseSize, 150, 500);
                // ArriveNewMap falls back to this when the landing-site def does
                // not override the map size.
                game.World.info.initialMapSize = new IntVec3(size, 1, size);

                PlanetTile startTile = init != null ? init.startingTile : PlanetTile.Invalid;
                game.Info.startingTile = startTile;
                if (init != null) game.tickManager.gameStartAbsTick = GenTicks.ConfiguredTicksAbsAtGameStart;

                // FinalizeInit flips ProgramState to Playing and runs every
                // GameComponent's FinalizeInit, exactly like the vanilla path.
                game.FinalizeInit();
                game.history.FinalizeInit();

                // Deliberately no map: no colony, no scenario pawns, no settlers.
                Current.Game.CurrentMap = null;

                // Anchor adopts the universe, restores the in-flight Gravship and
                // starts the landing picker (see StartedNewGame).
                inMaplessNewGame = true;
                try { GameComponentUtility.StartedNewGame(); }
                finally { inMaplessNewGame = false; }
                game.InitData = null;

                RBULog.Message("[RBU] Destination game built without a starting colony " +
                               "(map size " + size + ", start tile " + startTile + ").");
                return true;
            }
            catch (Exception ex)
            {
                RBULog.Error("[RBU] Custom destination build failed, falling back to InitNewGame: " + ex);
                return false;
            }
        }
    }
}
