using RimBoundUniverse.RBUCore;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUMapGen
{
    /// <summary>
    /// Minimal atmosphere gen step: fills the whole map with RBU_Air undergrid,
    /// then places a ring of standable floating platforms around the map centre
    /// so the player has somewhere to land and build. This is the RBU equivalent
    /// of LAO's GenStep_Atmosphere without depending on LAO classes.
    /// </summary>
    public sealed class GenStep_RBUAtmosphere : GenStep
    {
        public override int SeedPart => 16423001;

        private const int PlatformRadius = 9;

        public override void Generate(Map map, GenStepParams parms)
        {
            TerrainDef air = DefDatabase<TerrainDef>.GetNamedSilentFail("RBU_Air");
            TerrainDef platform = DefDatabase<TerrainDef>.GetNamedSilentFail("RBU_FloatingPlatform");

            if (air != null)
            {
                foreach (IntVec3 c in map.AllCells)
                {
                    map.terrainGrid.SetTerrain(c, air);
                }
            }

            if (platform == null)
            {
                RBULog.Warning("RBU_FloatingPlatform terrain def missing; atmosphere map has no standable tiles.");
                return;
            }

            IntVec3 centre = new IntVec3(map.Size.x / 2, 0, map.Size.z / 2);
            foreach (IntVec3 c in map.AllCells)
            {
                if (c.InHorDistOf(centre, PlatformRadius))
                {
                    map.terrainGrid.SetTerrain(c, platform);
                }
            }
        }
    }
}
