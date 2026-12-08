using System;
using RimWorld;
using Verse;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.5/v6.11: gives the carved tunnels a walkable floor and guarantees the
    /// thick rock roof requirement ("the whole map is RBU_CrustalRoof").
    ///
    /// GenStep_Terrain runs with elevation 1 and caves &gt; 0 on tunnel cells, so
    /// it lays the rock's own natural terrain (granite rough) instead of soil.
    /// This step rewrites only the tunnel cells (never the rock walls) and then
    /// stamps RoofRockThick on every cell, which is idempotent with
    /// GenStep_RocksFromGrid's own roofing but survives future elevation tweaks.
    /// </summary>
    public class GenStep_RBUCavernFloors : GenStep
    {
        public override int SeedPart => 551204876;

        private const float SoilChance = 0.22f;
        private const string CrustalRoofDefName = "RBU_CrustalRoof";
        private static RoofDef crustalRoof;

        /// <summary>v6.11: dedicated non-collapsible roof; falls back to the
        /// vanilla thick roof only for legacy/modded setups.</summary>
        private static RoofDef CrustalRoof
        {
            get
            {
                if (crustalRoof == null)
                    crustalRoof = DefDatabase<RoofDef>.GetNamedSilentFail(CrustalRoofDefName) ?? RoofDefOf.RoofRockThick;
                return crustalRoof;
            }
        }

        public override void Generate(Map map, GenStepParams parms)
        {
            MapGenFloatGrid caves = MapGenerator.Caves;
            TerrainDef gravel = map.Biome != null && map.Biome.gravelTerrain != null
                ? map.Biome.gravelTerrain
                : TerrainDefOf.Gravel;
            TerrainDef soil = null;
            if (map.Biome != null && map.Biome.terrainsByFertility != null)
            {
                foreach (TerrainThreshold threshold in map.Biome.terrainsByFertility)
                {
                    if (threshold != null && threshold.terrain == TerrainDefOf.Soil)
                    {
                        soil = threshold.terrain;
                        break;
                    }
                }
            }

            foreach (IntVec3 cell in map.AllCells)
            {
                if (caves[cell] > 0f)
                {
                    TerrainDef floor = gravel;
                    if (soil != null)
                    {
                        float hash = (float)((cell.x * 73856093) ^ (cell.z * 19349663));
                        if (Math.Abs(hash % 100f) < SoilChance * 100f) floor = soil;
                    }
                    map.terrainGrid.SetTerrain(cell, floor);
                }
                map.roofGrid.SetRoof(cell, CrustalRoof);
            }
        }
    }
}
