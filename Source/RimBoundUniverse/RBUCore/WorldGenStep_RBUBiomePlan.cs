using System;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    public class WorldGenStep_RBUBiomePlan : WorldGenStep
    {
        public override int SeedPart => 12071987;

        public override void GenerateFresh(string seed, PlanetLayer layer)
        {
            if (!RBUWorldGenContext.Active || layer == null) return;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName);
            if (world == null) return;
            string layerTag = RBU_BiomeDistribution.LayerTag(layer);
            if (RBUWorldGenContext.BiomeMode == RBU_BiomeDistributionMode.VanillaPure) return;
            if (RBU_BiomePlanner.PoolFor(world, layerTag) == null) return;
            int applied = 0;
            foreach (Tile tile in layer.Tiles)
            {
                if (tile == null) continue;
                BiomeDef current = tile.PrimaryBiome;
                if (RBU_BiomePlanner.InPool(current, layer, world, layerTag)) continue;
                BiomeDef chosen = RBU_BiomePlanner.Choose(current, tile, tile.tile, layer, world, layerTag);
                if (chosen != null && chosen != current)
                {
                    tile.PrimaryBiome = chosen;
                    applied++;
                }
            }
            if (applied > 0)
                RBULog.Dev("RBU biome plan: applied " + applied + " tiles on " + layerTag);
        }
    }
}
