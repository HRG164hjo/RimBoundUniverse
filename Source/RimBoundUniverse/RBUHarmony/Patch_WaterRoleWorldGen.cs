using System;
using System.Collections.Generic;
using HarmonyLib;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace RimBoundUniverse.RBUHarmony
{
    /// <summary>
    /// v6.7: the remaining vanilla sites that compare BiomeDefOf.Ocean/Lake
    /// directly rather than going through World's coastline helpers. Each
    /// postfix only widens the predicate for RBU-declared water biomes.
    /// </summary>

    [HarmonyPatch(typeof(FeatureWorker_Island), "IsRoot")]
    internal static class Patch_FeatureIslandRoot
    {
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (__result) return;
            BiomeDef b = Find.WorldGrid[tile].PrimaryBiome;
            if (RBU_WaterRoleUtility.IsRbuWater(b)) __result = false; // islands root on LAND
        }
    }

    [HarmonyPatch(typeof(FeatureWorker_Island), "IsPossiblyAllowed")]
    internal static class Patch_FeatureIslandAllowed
    {
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (__result) return;
            if (RBU_WaterRoleUtility.IsLakeLike(Find.WorldGrid[tile].PrimaryBiome)) __result = true;
        }
    }

    [HarmonyPatch(typeof(FeatureWorker_Bay), "IsRoot")]
    internal static class Patch_FeatureBayRoot
    {
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (__result) return;
            BiomeDef b = Find.WorldGrid[tile].PrimaryBiome;
            if (RBU_WaterRoleUtility.IsLakeLike(b) || RBU_WaterRoleUtility.IsOceanLike(b)) __result = true;
        }
    }

    [HarmonyPatch(typeof(FeatureWorker_Archipelago), "IsRoot")]
    internal static class Patch_FeatureArchipelagoRoot
    {
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (__result) return;
            if (RBU_WaterRoleUtility.IsRbuWater(Find.WorldGrid[tile].PrimaryBiome)) __result = false;
        }
    }

    [HarmonyPatch(typeof(FeatureWorker_Peninsula), "IsRoot")]
    internal static class Patch_FeaturePeninsulaRoot
    {
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (__result) return;
            if (RBU_WaterRoleUtility.IsRbuWater(Find.WorldGrid[tile].PrimaryBiome)) __result = false;
        }
    }

    [HarmonyPatch(typeof(FeatureWorker_OuterOcean), "CanTraverse")]
    internal static class Patch_FeatureOuterOceanTraverse
    {
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (__result) return;
            if (RBU_WaterRoleUtility.IsRbuWater(Find.WorldGrid[tile].PrimaryBiome)) __result = true;
        }
    }

    [HarmonyPatch(typeof(FeatureWorker_MountainRange), "CanTraverse")]
    internal static class Patch_FeatureMountainTraverse
    {
        // Vanilla signature: CanTraverse(PlanetTile tile, out bool
        // ifRootThenRootGroupSizeMustMatch). Harmony matches patch parameters
        // by name; the out parameter must NOT be declared here as bool[] or
        // ref bool - omitting it entirely is the safe form.
        private static void Postfix(PlanetTile tile, ref bool __result)
        {
            if (__result) return;
            if (RBU_WaterRoleUtility.IsOceanLike(Find.WorldGrid[tile].PrimaryBiome)) __result = false;
        }
    }

    /// <summary>
    /// Rivers must recognise RBU oceans both as end points and as "not land".
    /// Reimplements GetCoastalWaterTiles because the original method is
    /// private and its comparisons are deep inside a loop.
    /// </summary>
    [HarmonyPatch(typeof(WorldGenStep_Rivers), "GetCoastalWaterTiles")]
    internal static class Patch_RiverCoastalWater
    {
        private static bool Prefix(PlanetLayer layer, ref List<PlanetTile> __result)
        {
            List<PlanetTile> coastal = new List<PlanetTile>();
            List<PlanetTile> neighbors = new List<PlanetTile>();
            for (int i = 0; i < Find.WorldGrid.TilesCount; i++)
            {
                PlanetTile tile = new PlanetTile(i, layer);
                if (!RBU_WaterRoleUtility.IsOceanLike(Find.WorldGrid[i].PrimaryBiome)) continue;
                neighbors.Clear();
                Find.WorldGrid.GetTileNeighbors(tile, neighbors);
                bool isCoast = false;
                for (int j = 0; j < neighbors.Count; j++)
                {
                    if (!RBU_WaterRoleUtility.IsOceanLike(Find.WorldGrid[neighbors[j]].PrimaryBiome))
                    {
                        isCoast = true;
                        break;
                    }
                }
                if (isCoast) coastal.Add(tile);
            }
            __result = coastal;
            return false;
        }
    }

    /// <summary>
    /// WorldGenStep_Lakes converts small Ocean patches to Lake. For an RBU
    /// ocean the corresponding RBU lake must be used, otherwise the lake
    /// step reintroduces an out-of-pool biome (Patch_LakesInPool already
    /// remaps the result, but only when a pool exists).
    /// </summary>
    [HarmonyPatch(typeof(WorldGenStep_Lakes), "GenerateLakes")]
    internal static class Patch_GenerateRBULakes
    {
        private static bool Prefix(PlanetLayer layer)
        {
            if (!RBUWorldGenContextHolder.Active) return true;
            BiomeDef rbuLake = RBUWorldGenContextHolder.LakeBiome;
            if (rbuLake == null) return true;

            bool[] touched = new bool[layer.TilesCount];
            List<int> chunk = new List<int>();
            foreach (Tile tile2 in layer.Tiles)
            {
                PlanetTile tile = tile2.tile;
                BiomeDef water = tile2.PrimaryBiome;
                if (touched[tile.tileId] || !RBU_WaterRoleUtility.IsOceanLike(water)) continue;
                BiomeDef target = RBU_WaterRoleUtility.IsRbuWater(water) ? rbuLake : BiomeDefOf.Lake;
                layer.Filler.FloodFill(tile,
                    (PlanetTile tid) => layer[tid].PrimaryBiome == water,
                    delegate(PlanetTile planetTile)
                    {
                        chunk.Add(planetTile.tileId);
                        touched[planetTile.tileId] = true;
                    });
                if (chunk.Count <= 15)
                {
                    for (int i = 0; i < chunk.Count; i++) layer[chunk[i]].PrimaryBiome = target;
                }
                chunk.Clear();
            }
            return false;
        }
    }

    /// <summary>
    /// Bridge kept in the same file so the lake patch can see the active
    /// water identity without adding a dependency from Patch_WorldGeneration.
    /// </summary>
    internal static class RBUWorldGenContextHolder
    {
        internal static bool Active => RimBoundUniverse.RBUCore.RBUWorldGenContext.Active;
        internal static BiomeDef LakeBiome
        {
            get
            {
                string name = RimBoundUniverse.RBUCore.RBUWorldGenContext.BiomePreference;
                if (string.IsNullOrEmpty(name)) return null;
                BiomeDef def = DefDatabase<BiomeDef>.GetNamedSilentFail(name);
                if (def == null || !RBU_WaterRoleUtility.IsLakeLike(def)) return null;
                return def;
            }
        }
    }

    /// <summary>
    /// TileMutatorDef.IsValidTile counts coast sides with a hard-coded water
    /// test. Widen it by counting RBU water neighbours as coast sides too.
    /// Reimplemented because the water test is inside a private loop.
    /// </summary>
    [HarmonyPatch(typeof(TileMutatorDef), "IsValidTile")]
    internal static class Patch_TileMutatorCoastSides
    {
        private static readonly List<PlanetTile> tmp = new List<PlanetTile>();

        private static bool Prefix(TileMutatorDef __instance, PlanetTile tile, PlanetLayer layer, ref bool __result)
        {
            if (__instance.coastSidesRange == IntRange.Invalid) return true;
            if (!__instance.EverValid())
            {
                __result = false;
                return false;
            }
            Tile tile2 = layer[tile];
            if (tile2.Mutators.Contains(__instance))
            {
                __result = false;
                return false;
            }
            if (__instance.Worker != null && !__instance.Worker.IsValidTile(tile, layer))
            {
                __result = false;
                return false;
            }
            tmp.Clear();
            layer.GetTileNeighbors(tile, tmp);
            bool zeroSides = __instance.coastSidesRange.max == 0;
            int sides = 0;
            for (int i = 0; i < tmp.Count; i++)
            {
                BiomeDef b = layer[tmp[i]].PrimaryBiome;
                if (RBU_WaterRoleUtility.IsOceanLike(b) || RBU_WaterRoleUtility.IsLakeLike(b))
                {
                    if (zeroSides)
                    {
                        __result = false;
                        return false;
                    }
                    sides++;
                }
            }
            __result = sides >= __instance.coastSidesRange.min && sides <= __instance.coastSidesRange.max;
            return false;
        }
    }
}
