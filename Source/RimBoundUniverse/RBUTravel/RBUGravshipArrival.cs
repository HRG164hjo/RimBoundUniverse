using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// Hands a loaded Gravship back to vanilla map generation. A dedicated
    /// RBU_LandingSite MapParent replaces the player Settlement, so no player
    /// base appears on the world map.
    /// </summary>
    public static class RBUGravshipArrival
    {
        public static bool LandAt(Gravship gravship, PlanetTile tile)
        {
            if (gravship == null || !tile.Valid) return false;
            // v7.11: the captured cutscene textures died with the source scene;
            // skip the 10-second black-screen landing animation for this jump.
            RBUJumpTransitionState.SuppressLandingCutscene = true;
            Map oldMap = Find.CurrentMap;
            PlanetTile oldTile = oldMap != null ? oldMap.Tile : PlanetTile.Invalid;
            Settlement temporary = FindLandingSite(oldTile);

            MapParent site = Find.WorldObjects.MapParentAt(tile);
            if (site == null) site = CreateLandingSite(tile);
            // v7.5: never move the placeholder Settlement onto the target tile.
            // A world object can own at most one map, so MapGenerator would drop
            // the parent and the generated map would become unreachable.

            if (!gravship.Spawned)
            {
                gravship.Tile = tile;
                Find.WorldObjects.Add(gravship);
            }
            gravship.destinationTile = tile;
            // v7.12: VGE stores the takeoff tile in ExtendedLaunchInfo and asks
            // WorldGrid.TraversalDistanceBetween() for the flight distance on
            // LandingEnded. After an RBU jump that tile belongs to the OLD
            // world grid, so FloodFill indexes past the new grid and VGE logs
            // "[VGE] Exception in LandingEnded Postfix". Rebase it onto the
            // destination tile (distance 0, no cross-world lookup) before the
            // vanilla landing chain starts.
            VgeCompat.NormalizeLandingSourceTile(gravship, tile);

            // v7.5: the MAP is the source of truth, not the world object.
            // Vanilla already has a map at this tile if a settlement/site was
            // generated there; otherwise ArriveNewMap builds one with our
            // landing-site MapParent (CanBeSettled=false keeps it attached).
            Map existingMap = Current.Game.FindMap(tile);
            // v7.20: leave the star map before vanilla starts the landing.
            // The landing picker runs on the WORLD view, and nothing in
            // WorldComponent_GravshipController puts the game back into map
            // view: CameraDriver's PanToMapLocAndSize pans a camera that is
            // never rendered, so the fly-in happens off-screen and the player
            // watches a zoomed-out star map (reported as "zoom into a black
            // screen"). TryHideWorld flips wantedMode back to the map and
            // clears the world tab, exactly like a colonist portrait click.
            // CurrentMap is already the destination map at this point, so do it
            // before the ship world object is added.
            Map destinationMap = existingMap;
            if (destinationMap != null)
            {
                try
                {
                    Current.Game.CurrentMap = destinationMap;
                    CameraJumper.TryHideWorld();
                }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not leave the world view before landing: " + ex.Message);
                }
            }
            // v7.14: give the live crew back to Gravship.pawns BEFORE vanilla
            // places the hull, so the fly-in cutscene captures a MANNED ship and
            // SpawnPawns seats every pawn at its exact in-ship offset. Cleared
            // again by the LandingEnded postfix; if vanilla never runs (no map),
            // that postfix restores it.
            bool handedOff = RBUTravellingPawns.HandOffToVanilla(gravship);
            if (existingMap != null)
                GravshipUtility.ArriveExistingMap(gravship);
            else
                GravshipUtility.ArriveNewMap(gravship);

            Map newMap = Current.Game.FindMap(tile);
            if (newMap == null && site != null) newMap = site.Map;
            if (newMap == null && oldMap != null) newMap = Current.Game.FindMap(tile);
            if (newMap == null)
            {
                RBUJumpTransitionState.SuppressLandingCutscene = false;
                RBULandingVisualGuard.Exit();
                if (handedOff) RBUTravellingPawns.Restore(Find.CurrentMap);
                // Never leave the player on a disposed/hidden map: report which
                // world object owns the tile so the log is actionable.
                MapParent owner = Find.WorldObjects.MapParentAt(tile);
                RBULog.Warning("[RBU] Landing map was not generated at " + tile +
                               " (parent=" + (owner == null ? "none" : owner.def.defName) +
                               ", site=" + (site == null ? "none" : site.def.defName) + ").");
                return false;
            }

            Current.Game.CurrentMap = newMap;
            if (oldMap != null && oldMap != newMap && Find.Maps.Contains(oldMap))
            {
                try { Current.Game.DeinitAndRemoveMap(oldMap, false); }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not dispose temporary map: " + ex.Message);
                }
            }

            // The old map is gone, so removing the temporary Settlement no
            // longer triggers MapParent.PostRemove -> DeinitAndRemoveMap.
            if (temporary != null && temporary != site && temporary != newMap.Parent &&
                temporary.Tile == oldTile)
            {
                try { Find.WorldObjects.Remove(temporary); }
                catch (Exception ex)
                {
                    RBULog.Warning("[RBU] Could not remove temporary settlement: " + ex.Message);
                }
            }

            RBULog.Message("[RBU] Landing site ready at " + tile + ".");
            return true;
        }

        private static MapParent CreateLandingSite(PlanetTile tile)
        {
            WorldObjectDef def = DefDatabase<WorldObjectDef>.GetNamedSilentFail("RBU_LandingSite");
            if (def == null) return null;
            // v7.9: guard against a duplicate site at the same tile (re-entry
            // after a failed landing, or a save written mid-flight).
            MapParent existing = Find.WorldObjects.MapParentAt(tile);
            if (existing != null) return existing;
            MapParent site = WorldObjectMaker.MakeWorldObject(def) as MapParent;
            if (site == null) return null;
            site.Tile = tile;
            site.SetFaction(Faction.OfPlayer);
            Find.WorldObjects.Add(site);
            return site;
        }

        private static Settlement FindLandingSite(PlanetTile tile)
        {
            List<Settlement> settlements = Find.WorldObjects.Settlements;
            for (int i = 0; i < settlements.Count; i++)
            {
                Settlement settlement = settlements[i];
                if (settlement == null || settlement.Faction != Faction.OfPlayer) continue;
                if (!tile.Valid || settlement.Tile == tile) return settlement;
            }
            for (int i = 0; i < settlements.Count; i++)
            {
                if (settlements[i] != null && settlements[i].Faction == Faction.OfPlayer)
                    return settlements[i];
            }
            return null;
        }
    }
}
