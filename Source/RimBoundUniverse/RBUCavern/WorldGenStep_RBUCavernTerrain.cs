using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUCore;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Noise;

namespace RimBoundUniverse.RBUCavern
{
    /// <summary>
    /// v5.5: terrain generator for the RBU_Caverns layer.
    ///
    /// The underground is a single connected cave system buried in solid rock:
    ///   * every tile is an impassable mountain except for a network of
    ///     passable tunnel tiles, so caravans can only move along the caves;
    ///   * tunnels are generated as a spanning tree of shortest tile paths plus
    ///     a few extra loops, which guarantees the network is one connected
    ///     component (a requirement for WorldReachability and caravan pathing);
    ///   * there is no water at all: elevation is always well above zero so
    ///     SurfaceTile.WaterCovered stays false.
    ///
    /// The step deliberately does NOT reuse vanilla WorldGenStep_Terrain: that
    /// step scores naturally-generating biomes on the layer, and RBU's
    /// Patch_BiomeOverride would push the WorldType's SURFACE biome preference
    /// (temperate forest, ocean, ...) onto cave tiles.
    /// </summary>
    public class WorldGenStep_RBUCavernTerrain : WorldGenStep
    {
        /// <summary>Must be unique among world gen steps (WorldGenerator.cs:155).</summary>
        public override int SeedPart => 192837465;

        /// <summary>Fraction of the layer that becomes walkable cave. Kept low:
        /// the caves must read as tunnels through solid rock, not as open
        /// terrain.</summary>
        private const float TunnelFraction = 0.16f;

        private const float ElevationBase = 360f;

        public override void GenerateFresh(string seed, PlanetLayer layer)
        {
            if (layer == null) return;

            BiomeDef rock = RBU_CavernUtility.RockBiome(layer);
            BiomeDef moss = RBU_CavernUtility.MossBiome(layer);
            if (rock == null)
            {
                RBULog.Warning("RBU caverns: no cavern biome available; layer left empty.");
                return;
            }

            // v6.26: the terrain step used to hard-code moss/rock, which made
            // the declared Caverns pool weights meaningless and prevented
            // RBU_CavernSoaken from ever appearing. Let the planner choose the
            // biome for every tile, then adjust elevation for water tiles.
            RBUWorldTypeData worldType = RBUWorldGenContext.Active
                ? RBUTypeCatalog.ResolveWorld(RBUWorldGenContext.WorldTypeDefName)
                : null;
            string layerTag = RBU_BiomeDistribution.LayerTag(layer);

            int seedHash = GenText.StableStringHash(seed ?? string.Empty);
            int count = layer.TilesCount;
            if (count <= 0) return;

            bool[] tunnel = BuildTunnelNetwork(layer, count, seedHash ^ SeedPart);

            ModuleBase macro = new Perlin(0.012, 2.0, 0.5, 3, seedHash, QualityMode.Medium);
            ModuleBase detail = new Perlin(0.06, 2.0, 0.5, 2, seedHash ^ 0x2F1B3C, QualityMode.Medium);

            layer.Tiles.Clear();
            int walkable = 0;
            for (int i = 0; i < count; i++)
            {
                PlanetTile planetTile = new PlanetTile(i, layer);
                Vector3 center = layer.GetTileCenter(planetTile);
                float macroValue = macro.GetValue(center);
                float detailValue = detail.GetValue(center);

                SurfaceTile tile = new SurfaceTile(planetTile);
                tile.elevation = ElevationBase + Mathf.Abs(macroValue) * 220f + detailValue * 40f;
                tile.temperature = 9f + macroValue * 3f;
                tile.rainfall = 0f;
                tile.pollution = 0f;

                BiomeDef chosen = null;
                if (tunnel[i] && worldType != null)
                {
                    chosen = RBU_BiomePlanner.Choose(rock, tile, planetTile, layer, worldType, layerTag, center);
                }
                if (chosen == null) chosen = tunnel[i] ? (moss ?? rock) : rock;

                if (RBU_WaterRoleUtility.IsLakeLike(chosen))
                {
                    // v7.35: "is this a lake" is now a data question
                    // (RBU_WaterRoleExtension.consideredLake) instead of the
                    // hard-coded RBU_CavernSoaken comparison. A modded cavern
                    // biome that declares the lake role gets the same carve
                    // out, and if the pool has no lake-role biome at all the
                    // layer simply stays dry instead of half-converted.
                    // Cavern lakes are the only water-covered cavern tiles.
                    tile.elevation = -8f - Mathf.Abs(macroValue) * 24f;
                    tile.hilliness = Hilliness.Flat;
                    tile.swampiness = 0f;
                }
                else if (tunnel[i])
                {
                    walkable++;
                    tile.hilliness = Hilliness.Mountainous;
                    tile.swampiness = Mathf.Clamp01(detailValue * 0.5f + 0.5f) * 0.15f;
                }
                else
                {
                    tile.hilliness = Hilliness.Impassable;
                    tile.swampiness = 0f;
                }
                tile.PrimaryBiome = chosen;

                layer.Tiles.Add(tile);
            }

            RBULog.Dev("RBU cavern terrain: " + walkable + "/" + count + " tunnel tiles on " + layer.Def.defName + ".");
        }

        /// <summary>
        /// Builds one connected cave network over the layer's tile graph.
        ///
        /// A spanning tree of shortest paths between random hub tiles guarantees
        /// connectivity cheaply; a pass of random worms afterwards adds loops so
        /// the caves do not look like a pure tree. Uses System.Random (not Rand)
        /// so the result depends only on the world seed.
        /// </summary>
        private static bool[] BuildTunnelNetwork(PlanetLayer layer, int count, int seed)
        {
            System.Random rnd = new System.Random(seed);
            bool[] tunnel = new bool[count];
            if (count < 8) return tunnel;

            int target = Mathf.Max(8, Mathf.RoundToInt(count * TunnelFraction));

            int[] parent = new int[count];
            // v7.4: generation stamps replace bool[] + Array.Clear per hub, so
            // each BFS no longer wipes the whole layer array.
            int[] seen = new int[count];
            int generation = 0;
            Queue<int> queue = new Queue<int>();
            List<PlanetTile> neighbours = new List<PlanetTile>();

            int first = rnd.Next(count);
            tunnel[first] = true;
            int marked = 1;

            // Hubs: connect a random tile to the existing network by the shortest
            // tile path, then open that whole path.
            int hubs = Mathf.Clamp(count / 400, 4, 512);
            for (int h = 0; h < hubs && marked < target; h++)
            {
                int start = rnd.Next(count);
                if (tunnel[start]) continue;
                generation++;
                marked += CarvePathToNetwork(layer, start, tunnel, parent, seen, queue, neighbours,
                    count, generation);
            }

            // Loops: short random walks make the network feel natural.
            int worms = Mathf.Clamp(count / 2500, 2, 64);
            for (int w = 0; w < worms && marked < target; w++)
            {
                int current = rnd.Next(count);
                int steps = rnd.Next(60, 240);
                for (int s = 0; s < steps && marked < target; s++)
                {
                    if (!tunnel[current])
                    {
                        tunnel[current] = true;
                        marked++;
                    }
                    neighbours.Clear();
                    layer.GetTileNeighbors(new PlanetTile(current, layer), neighbours);
                    if (neighbours.Count == 0) break;
                    current = neighbours[rnd.Next(neighbours.Count)].tileId;
                }
            }

            return tunnel;
        }

        /// <summary>BFS from <paramref name="start"/> until an already-open tile
        /// is reached; opens every tile on the resulting path. Returns the number
        /// of newly opened tiles (0 when the start already touches the network).</summary>
        private static int CarvePathToNetwork(PlanetLayer layer, int start, bool[] tunnel, int[] parent,
            int[] seen, Queue<int> queue, List<PlanetTile> neighbours, int count, int generation)
        {
            queue.Clear();
            parent[start] = -1;
            seen[start] = generation;
            queue.Enqueue(start);

            int hit = -1;
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                if (current != start && tunnel[current])
                {
                    hit = current;
                    break;
                }
                neighbours.Clear();
                layer.GetTileNeighbors(new PlanetTile(current, layer), neighbours);
                for (int i = 0; i < neighbours.Count; i++)
                {
                    int n = neighbours[i].tileId;
                    if (n < 0 || n >= count || seen[n] == generation) continue;
                    seen[n] = generation;
                    parent[n] = current;
                    queue.Enqueue(n);
                }
            }

            if (hit < 0) return 0;

            int opened = 0;
            int walk = hit;
            int safety = 0;
            while (walk >= 0 && safety++ < count)
            {
                if (!tunnel[walk])
                {
                    tunnel[walk] = true;
                    opened++;
                }
                walk = parent[walk];
            }
            return opened;
        }
    }
}
