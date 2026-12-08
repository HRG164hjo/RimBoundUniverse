using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.5: the "drill down / drill up" work. Reuses vanilla CompUsable, so the
    /// work is an ordinary use-job with a progress bar (JobDriver_UseItem) and
    /// the drill is reserved by one pawn at a time.
    /// </summary>
    public class CompProperties_CavernDrill : CompProperties_Usable
    {
        /// <summary>Shaft building spawned when the work finishes. Falls back to
        /// the def named by <see cref="leadsDown"/>.</summary>
        public ThingDef shaftDef;

        public bool leadsDown = true;

        public CompProperties_CavernDrill()
        {
            compClass = typeof(CompCavernDrill);
        }
    }

    public class CompCavernDrill : CompUsable
    {
        public new CompProperties_CavernDrill Props => (CompProperties_CavernDrill)props;

        public override void UsedBy(Pawn p)
        {
            base.UsedBy(p);
            if (!parent.Spawned || parent.Map == null) return;
            DrillThrough(p);
        }

        private void DrillThrough(Pawn pawn)
        {
            Map map = parent.Map;
            PlanetTile here = map.Tile;
            if (!here.Valid)
            {
                RBULog.Warning("RBU cavern drill: used on a map without a valid tile.");
                return;
            }

            bool down = Props.leadsDown;
            PlanetTile target = down
                ? RBU_CavernUtility.CavernTileFor(here)
                : RBU_CavernUtility.SurfaceTileFor(here);
            if (!target.Valid)
            {
                Messages.Message(RBUText.T("Cavern_NoRock"),
                    parent, MessageTypeDefOf.RejectInput, historical: false);
                return;
            }

            // Drilling into solid rock must still leave a walkable cave, otherwise
            // the player would arrive inside a mountain.
            if (down) RBU_CavernUtility.OpenCavernTile(target);

            ThingDef shaftDef = Props.shaftDef
                                ?? DefDatabase<ThingDef>.GetNamedSilentFail(
                                    down ? RBU_CavernUtility.ShaftDownDefName : RBU_CavernUtility.ShaftUpDefName);
            if (shaftDef == null)
            {
                RBULog.Warning("RBU cavern drill: shaft def missing (" + (down ? "down" : "up") + ").");
                return;
            }

            IntVec3 position = parent.Position;
            parent.Destroy(DestroyMode.Vanish);

            Building_RBUCavernShaft shaft = ThingMaker.MakeThing(shaftDef) as Building_RBUCavernShaft;
            if (shaft == null)
            {
                RBULog.Warning("RBU cavern drill: " + shaftDef.defName + " is not a cavern shaft.");
                return;
            }
            shaft.leadsDown = down;
            shaft.SetOtherTile(target);

            if (!GenPlace.TryPlaceThing(shaft, position, map, ThingPlaceMode.Near))
            {
                RBULog.Warning("RBU cavern drill: could not place the shaft at " + position + ".");
                return;
            }

            Messages.Message(down
                    ? RBUText.T("Cavern_Down")
                    : RBUText.T("Cavern_Up"),
                shaft, MessageTypeDefOf.PositiveEvent);
        }
    }
}
