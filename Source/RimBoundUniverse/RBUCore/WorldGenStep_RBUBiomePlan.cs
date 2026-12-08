using System;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v6.7 dedicated biome step. RimWorld only calls WorldGenStep_Terrain's
    /// BiomeFrom on layers that list "Terrain" in their worldGenSteps. Surface
    /// does; Orbit, the atmosphere shells and RBU_Caverns do not, so their
    /// allowedBiomesByLayer declarations were previously never consumed.
    ///
    /// This step runs after Terrain and applies the same RBU_BiomePlanner to
    /// every tile. It is idempotent on Surface (biomes already inside the
    /// pool are skipped) and is the first step to give non-Surface pools a
    /// real effect. Undefined worlds and empty pools are left untouched.
    /// </summary>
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
                if (RBU_BiomePlanner.InPool(current, layer, world)) continue;
                BiomeDef chosen = RBU_BiomePlanner.Choose(current, tile, tile.tile, layer, world, layerTag);
                if (chosen != null && chosen != current)
                {
                    tile.PrimaryBiome = chosen;
                    applied++;
                }
            }
            if (applied > 0)
                RBULog.Dev("RBU biome plan: applied " + applied + " tiles on " + layerTag);

            // v6.21: run the declarative scatter inside the guaranteed biome
            // step so it cannot be skipped by a missing WorldGenStepDef.
            WorldGenStep_RBUBiomeScatter.ApplyForLayer(layer);
        }
    }
}
