using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUTravel
{
    /// <summary>
    /// v7.1.1: no Window at all. A window with zero size still swallowed input
    /// until Esc; the TilePicker alone drives landing selection.
    /// </summary>
    public static class RBUJumpLandingPicker
    {
        private static PlanetTile selected = PlanetTile.Invalid;
        private static bool deciding;

        public static void Start()
        {
            deciding = false;
            // v7.6: a new destination has no map until the ship lands, so focus the
            // world map on the ship / planet instead of Find.CurrentMap.Tile.
            PlanetTile focus = PlanetTile.Invalid;
            if (Find.CurrentMap != null) focus = Find.CurrentMap.Tile;
            // Prefer the destination planet's own reference tile: the in-flight
            // Gravship still carries the *source* tile, which is meaningless here.
            else if (Current.Game != null && Current.Game.Info != null) focus = Current.Game.Info.startingTile;
            else if (Find.CurrentGravship != null && Find.CurrentGravship.Tile.Valid) focus = Find.CurrentGravship.Tile;
            if (focus.Valid) CameraJumper.TryJump(focus);
            Find.TilePicker.StartTargeting_NewTemp(
                IsValidLandingTile,
                delegate(PlanetTile tile)
                {
                    if (!tile.Valid) return;
                    selected = tile;
                    Confirm();
                },
                null, null, false,
                delegate { AskRandomFallback(); },
                RBUText.T("Landing_Title"),
                true, false, true, true, false,
                RBUText.T("Landing_NoSelection"));
        }

        private static bool IsValidLandingTile(PlanetTile tile)
        {
            return tile.Valid &&
                   (tile.LayerDef == PlanetLayerDefOf.Surface ||
                    tile.LayerDef == PlanetLayerDefOf.Orbit);
        }

        private static void AskRandomFallback()
        {
            if (deciding) return;
            deciding = true;
            Find.WindowStack.Add(new Dialog_MessageBox(
                RBUText.T("Landing_NoSelection"),
                RBUText.T("Landing_Back"),
                delegate { Start(); },
                RBUText.T("Landing_ContinueRandom"),
                delegate
                {
                    PlanetTile tile = RandomSurfaceTile();
                    if (tile.Valid) { selected = tile; Confirm(); }
                    else RBUJumpTransitionState.End();
                },
                RBUText.T("Landing_Title"), true));
        }

        private static PlanetTile RandomSurfaceTile()
        {
            if (Find.WorldGrid == null) return PlanetTile.Invalid;
            int total = Find.WorldGrid.TilesCount;
            for (int attempt = 0; attempt < 200; attempt++)
            {
                int index = Rand.Range(0, Mathf.Max(1, total));
                PlanetTile tile = new PlanetTile(index);
                if (IsValidLandingTile(tile)) return tile;
            }
            return PlanetTile.Invalid;
        }

        private static void Confirm()
        {
            Gravship ship = Find.CurrentGravship ?? (Current.Game != null ? Current.Game.Gravship : null);
            bool landed = RBUGravshipArrival.LandAt(ship, selected);
            if (!landed)
            {
                RBUJumpTransitionState.SuppressLandingCutscene = false;
                RBULandingVisualGuard.Exit();
                Messages.Message(RBUText.T("Msg_FailedStart"), MessageTypeDefOf.NegativeEvent, true);
            }
            // v7.5: the crew is spawned by UniverseTravelController.AfterLandingCompleted
            // once vanilla finishes the landing cutscene. Spawning here would put
            // the pawns on the ground before the hull arrives.
            RBUJumpTransitionState.End();
        }
    }
}
