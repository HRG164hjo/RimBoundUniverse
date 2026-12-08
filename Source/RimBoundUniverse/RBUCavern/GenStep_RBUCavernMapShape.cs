using System;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.5: shapes a cavern map as solid rock with a hand-carved cave system.
    ///
    /// Writes the three MapGenerator grids that the vanilla underground gen
    /// steps already understand:
    ///   * Elevation = 1 everywhere, so GenStep_RocksFromGrid spawns rock on
    ///     every cell it does not skip and roofs the whole map with
    ///     RoofRockThick (elevation &gt; 0.7 * 1.14);
    ///   * Caves = 1 along the carved corridors, which makes RocksFromGrid skip
    ///     those cells (leaving open floor) while keeping their roof;
    ///   * Fertility stays low, so tunnel floors read as bare cave ground.
    ///
    /// Tunnels are kept narrow (radius ~1.2-2.4 cells, entrance chamber 5) so
    /// every roofed cell stays within RoofCollapseUtility.RoofMaxSupportDistance
    /// (6.9) of a rock wall and the thick roof never collapses.
    /// </summary>
    public class GenStep_RBUCavernMapShape : GenStep
    {
        public override int SeedPart => 771928341;

        private const float ChamberRadius = 5f;
        private const int MinTunnels = 5;
        private const int MaxTunnels = 8;
        private const int MaxTunnelSteps = 400;

        public override void Generate(Map map, GenStepParams parms)
        {
            MapGenFloatGrid elevation = MapGenerator.Elevation;
            MapGenFloatGrid fertility = MapGenerator.Fertility;
            MapGenFloatGrid caves = MapGenerator.Caves;

            foreach (IntVec3 cell in map.AllCells)
            {
                elevation[cell] = 1f;
                fertility[cell] = 0.15f;
                caves[cell] = 0f;
            }

            System.Random rnd = new System.Random(Gen.HashCombineInt(map.Tile.GetHashCode(), SeedPart));
            IntVec3 center = map.Center;

            // Entrance chamber: the shaft always lands here, so it must be open
            // and wide enough for a 1x1 building plus walkable space around it.
            Carve(map, center, ChamberRadius, caves);

            int tunnels = rnd.Next(MinTunnels, MaxTunnels + 1);
            for (int i = 0; i < tunnels; i++)
            {
                float angle = (float)(rnd.NextDouble() * Math.PI * 2.0);
                float width = 1.2f + (float)rnd.NextDouble() * 1.2f;
                CarveTunnel(map, center, angle, width, rnd, caves);
            }

            // A couple of side branches so the cave system is not a perfect star.
            int branches = rnd.Next(2, 5);
            for (int i = 0; i < branches; i++)
            {
                IntVec3 start = RandomCarvedCell(map, caves, rnd);
                if (!start.IsValid) continue;
                float angle = (float)(rnd.NextDouble() * Math.PI * 2.0);
                float width = 1.1f + (float)rnd.NextDouble() * 1.0f;
                CarveTunnel(map, start, angle, width, rnd, caves);
            }
        }

        private static void CarveTunnel(Map map, IntVec3 start, float angle, float width,
            System.Random rnd, MapGenFloatGrid caves)
        {
            float x = start.x;
            float z = start.z;
            for (int step = 0; step < MaxTunnelSteps; step++)
            {
                angle += (float)(rnd.NextDouble() - 0.5) * 0.45f;
                x += (float)Math.Cos(angle);
                z += (float)Math.Sin(angle);
                IntVec3 cell = new IntVec3((int)Math.Round(x), 0, (int)Math.Round(z));
                if (!cell.InBounds(map)) break;
                Carve(map, cell, width, caves);
            }
        }

        private static void Carve(Map map, IntVec3 center, float radius, MapGenFloatGrid caves)
        {
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, radius, true))
            {
                if (cell.InBounds(map)) caves[cell] = 1f;
            }
        }

        private static IntVec3 RandomCarvedCell(Map map, MapGenFloatGrid caves, System.Random rnd)
        {
            for (int i = 0; i < 200; i++)
            {
                IntVec3 cell = new IntVec3(rnd.Next(1, map.Size.x - 1), 0, rnd.Next(1, map.Size.z - 1));
                if (cell.InBounds(map) && caves[cell] > 0f) return cell;
            }
            return IntVec3.Invalid;
        }
    }
}
