using System.Collections.Generic;
using System.Linq;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.5: places the return shaft in the cavern map's entrance chamber.
    ///
    /// A cavern map only ever exists because somebody drilled into it, so it
    /// always needs the "up" shaft the player arrives next to. The shaft stores
    /// the surface tile it belongs to, which is a pure id mapping
    /// (see RBU_CavernUtility.CavernTileFor), so no extra world data is needed.
    /// </summary>
    public class GenStep_RBUCavernEntrance : GenStep
    {
        public override int SeedPart => 640213558;

        private const float ClearRadius = 2.4f;

        public override void Generate(Map map, GenStepParams parms)
        {
            ThingDef shaftDef = DefDatabase<ThingDef>.GetNamedSilentFail(RBU_CavernUtility.ShaftUpDefName);
            if (shaftDef == null)
            {
                RBULog.Warning("RBU cavern map: shaft def " + RBU_CavernUtility.ShaftUpDefName + " missing; no way back up.");
                return;
            }

            IntVec3 spot = CellFinder.StandableCellNear(map.Center, map, 5f);
            if (!spot.IsValid || !spot.InBounds(map)) spot = map.Center;

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(spot, ClearRadius, true))
            {
                if (!cell.InBounds(map)) continue;
                foreach (Thing thing in cell.GetThingList(map).ToList())
                {
                    if (thing.def.destroyable) thing.Destroy();
                }
            }

            Building_RBUCavernShaft shaft = ThingMaker.MakeThing(shaftDef) as Building_RBUCavernShaft;
            if (shaft == null)
            {
                RBULog.Warning("RBU cavern map: " + RBU_CavernUtility.ShaftUpDefName + " is not a cavern shaft.");
                return;
            }

            shaft.leadsDown = false;
            shaft.SetOtherTile(RBU_CavernUtility.SurfaceTileFor(map.Tile));
            GenSpawn.Spawn(shaft, spot, map, Rot4.North);

            MapGenerator.PlayerStartSpot = spot;
        }
    }
}
