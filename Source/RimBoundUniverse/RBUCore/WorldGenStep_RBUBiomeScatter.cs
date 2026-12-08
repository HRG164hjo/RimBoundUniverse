using System;
using System.Collections.Generic;
using RimBoundUniverse.RBUDefs;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Noise;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v6.20: deterministic clustered biome scatter. Runs after RBU_BiomePlan
    /// and before Lakes/Features, so scattered island tiles survive the rest
    /// of world generation. Selection is seeded by planet id and clustered by
    /// Perlin noise; no mod worker random gates are patched.
    /// </summary>
    public class WorldGenStep_RBUBiomeScatter : WorldGenStep
    {
        public override int SeedPart => 12071988;

        private struct Candidate
        {
            public Tile Tile;
            public float Score;
        }

        public override void GenerateFresh(string seed, PlanetLayer layer)
        {
            RBU_BiomeScatterState.Reset();
            ApplyForLayer(layer);
        }

        /// <summary>
        /// v6.21: also called directly by WorldGenStep_RBUBiomePlan so the
        /// scatter does not depend on a separate WorldGenStepDef registration.
        /// </summary>
        internal static void ApplyForLayer(PlanetLayer layer)
        {
            if (!RBUWorldGenContext.Active || layer == null) return;

            string layerTag = RBU_BiomeDistribution.LayerTag(layer);
            string worldDefName = RBUWorldGenContext.WorldTypeDefName;
            if (string.IsNullOrEmpty(worldDefName)) return;

            List<RBU_BiomeScatterDef> defs = DefDatabase<RBU_BiomeScatterDef>.AllDefsListForReading;
            if (defs == null || defs.Count == 0) return;

            // v6.24: only log for layers/worlds that actually have a scatter
            // declaration. Logging every layer turned into stack-trace noise
            // in dev-mode logs and made unrelated worlds look broken.
            List<RBU_BiomeScatterDef> matches = null;
            for (int d = 0; d < defs.Count; d++)
            {
                RBU_BiomeScatterDef def = defs[d];
                if (def == null || !string.Equals(def.layerTag, layerTag, StringComparison.Ordinal)) continue;
                if (!Contains(def.worldTypes, worldDefName)) continue;
                if (matches == null) matches = new List<RBU_BiomeScatterDef>();
                matches.Add(def);
            }
            if (matches == null) return;

            RBULog.Dev("RBU biome scatter: applying " + matches.Count + " def(s) on " +
                       layerTag + " world=" + worldDefName);
            for (int i = 0; i < matches.Count; i++)
                Apply(matches[i], layer, worldDefName);
        }

        private static void Apply(RBU_BiomeScatterDef def, PlanetLayer layer, string worldDefName)
        {
            if (def.biomes == null || def.biomes.Count == 0) return;

            List<BiomeDef> targets = new List<BiomeDef>();
            List<float> weights = new List<float>();
            ulong weightSeed = UniverseIds.Hash64("RBU:BIOME_SCATTER_WEIGHT:" +
                                                  (RBUWorldGenContext.TargetPlanetId ?? string.Empty) +
                                                  ":" + def.defName);
            for (int i = 0; i < def.biomes.Count; i++)
            {
                RBUWeightedDefEntry entry = def.biomes[i];
                if (entry == null || string.IsNullOrEmpty(entry.def)) continue;
                BiomeDef biome = DefDatabase<BiomeDef>.GetNamedSilentFail(entry.def);
                if (biome == null || !biome.implemented || !biome.generatesNaturally) continue;
                float weight = RBUTypeCatalog.WeightFor(entry.ToWeighted(),
                    RBUWorldGenContext.TargetPlanetId, "BIOME_SCATTER:" + def.defName);
                if (weight <= 0f) continue;
                targets.Add(biome);
                weights.Add(weight);
            }
            if (targets.Count == 0) return;

            int noiseSeed = (int)(weightSeed & 0x7fffffffUL);
            ModuleBase cluster = new Perlin(def.clusterNoiseFrequency, 2.0, 0.5, 4, noiseSeed, QualityMode.Medium);

            // v7.4: hash the run prefix once; per-tile hashes are numeric so
            // they no longer build a string for every water tile.
            ulong tileSalt = UniverseIds.Hash64("RBU:BIOME_SCATTER_TILE:" +
                (RBUWorldGenContext.TargetPlanetId ?? string.Empty) + ":" + def.defName + ":");
            ulong pickSalt = UniverseIds.Hash64("RBU:BIOME_SCATTER_PICK:" +
                (RBUWorldGenContext.TargetPlanetId ?? string.Empty) + ":" + def.defName + ":");

            List<Candidate> candidates = CollectCandidates(def, layer, cluster, true, tileSalt);
            // v6.21: sea-level shifts can move every eligible water tile
            // outside the configured elevation window. Fall back to the
            // biome/water filters rather than silently generating no islands.
            if (candidates.Count == 0)
                candidates = CollectCandidates(def, layer, cluster, false, tileSalt);
            if (candidates.Count == 0)
            {
                RBULog.Dev("RBU biome scatter: " + def.defName + " found no eligible tiles");
                return;
            }

            candidates.Sort((a, b) => b.Score.CompareTo(a.Score));
            int take = Mathf.Clamp(Mathf.RoundToInt(candidates.Count * Mathf.Clamp01(def.targetFraction)),
                                   0, candidates.Count);
            if (take <= 0) return;

            // v7.4: replace per-candidate BFS with a distance stamp map. Only
            // accepted tiles run a BFS; every candidate is an O(1) lookup.
            BeginSeparationPass();
            List<Candidate> selected = new List<Candidate>();
            for (int i = 0; i < candidates.Count && selected.Count < take; i++)
            {
                Candidate candidate = candidates[i];
                int tileId = candidate.Tile.tile.tileId;
                if (def.scattered && IsBlocked(tileId))
                    continue;
                selected.Add(candidate);
                if (def.scattered) MarkAccepted(candidate.Tile.tile, def.minSeparationTiles);
            }

            for (int i = 0; i < selected.Count; i++)
            {
                Tile tile = selected[i].Tile;
                BiomeDef chosen = PickWeighted(targets, weights,
                    UniverseIds.Hash64(unchecked((long)pickSalt), (long)tile.tile.tileId));
                if (chosen == null) continue;
                tile.PrimaryBiome = chosen;
                RBU_BiomeScatterState.Track(tile.tile.tileId);
            }

            RBULog.Dev("RBU biome scatter: " + def.defName + " converted " + selected.Count +
                       " tiles on " + worldDefName);
        }

        private static List<Candidate> CollectCandidates(RBU_BiomeScatterDef def,
            PlanetLayer layer, ModuleBase cluster, bool useElevationWindow, ulong tileSalt)
        {
            List<Candidate> candidates = new List<Candidate>();
            foreach (Tile tile in layer.Tiles)
            {
                if (tile == null || tile.PrimaryBiome == null) continue;
                if (!Contains(def.sourceBiomes, tile.PrimaryBiome.defName)) continue;
                if (!tile.WaterCovered) continue;
                if (useElevationWindow &&
                    (tile.elevation < def.elevationMin || tile.elevation > def.elevationMax)) continue;

                ulong tileHash = UniverseIds.Hash64(unchecked((long)tileSalt), (long)tile.tile.tileId);
                if (def.scattered)
                {
                    // Pure per-tile noise: no spatial correlation, so islands
                    // do not merge into Perlin-shaped continents.
                    candidates.Add(new Candidate
                    {
                        Tile = tile,
                        Score = (float)(tileHash % 1000000UL) / 1000000f
                    });
                    continue;
                }

                Vector3 center = Find.WorldGrid.GetTileCenter(tile.tile);
                float noise = (float)cluster.GetValue(center);
                float jitter = ((float)(tileHash % 1001UL) / 1000f - 0.5f) * 0.02f;
                candidates.Add(new Candidate { Tile = tile, Score = noise * 0.5f + 0.5f + jitter });
            }
            return candidates;
        }

        // v7.4: distance stamps replace a BFS per candidate. MarkAccepted walks
        // only the accepted tile's neighbourhood; candidates are a dictionary hit.
        private static readonly Dictionary<int, int> nearStamps = new Dictionary<int, int>();
        private static readonly Dictionary<int, int> seenStamps = new Dictionary<int, int>();
        private static readonly Queue<PlanetTile> markQueue = new Queue<PlanetTile>();
        private static readonly Queue<int> markDepths = new Queue<int>();
        private static readonly List<PlanetTile> markNeighbors = new List<PlanetTile>();
        private static int separationGeneration;

        private static void BeginSeparationPass()
        {
            nearStamps.Clear();
            seenStamps.Clear();
            separationGeneration++;
            if (separationGeneration == int.MaxValue)
            {
                separationGeneration = 1;
                nearStamps.Clear();
                seenStamps.Clear();
            }
        }

        private static bool IsBlocked(int tileId)
        {
            int stamp;
            return nearStamps.TryGetValue(tileId, out stamp) && stamp == separationGeneration;
        }

        private static void MarkAccepted(PlanetTile origin, int minDistance)
        {
            if (minDistance <= 0) return;
            markQueue.Clear();
            markDepths.Clear();
            markQueue.Enqueue(origin);
            markDepths.Enqueue(0);
            nearStamps[origin.tileId] = separationGeneration;
            seenStamps[origin.tileId] = separationGeneration;
            while (markQueue.Count > 0)
            {
                PlanetTile current = markQueue.Dequeue();
                int depth = markDepths.Dequeue();
                if (depth >= minDistance - 1) continue;
                markNeighbors.Clear();
                Find.WorldGrid.GetTileNeighbors(current, markNeighbors);
                for (int i = 0; i < markNeighbors.Count; i++)
                {
                    PlanetTile next = markNeighbors[i];
                    int seen;
                    if (seenStamps.TryGetValue(next.tileId, out seen) && seen == separationGeneration)
                        continue;
                    seenStamps[next.tileId] = separationGeneration;
                    nearStamps[next.tileId] = separationGeneration;
                    markQueue.Enqueue(next);
                    markDepths.Enqueue(depth + 1);
                }
            }
        }

        private static BiomeDef PickWeighted(List<BiomeDef> defs, List<float> weights, ulong hash)
        {
            float total = 0f;
            for (int i = 0; i < weights.Count; i++) total += weights[i];
            if (total <= 0f) return defs.Count > 0 ? defs[0] : null;

            double roll = (double)(hash % 1000000UL) / 1000000.0 * total;
            for (int i = 0; i < defs.Count; i++)
            {
                roll -= weights[i];
                if (roll <= 0.0) return defs[i];
            }
            return defs[defs.Count - 1];
        }

        private static bool Contains(List<string> names, string value)
        {
            if (names == null || string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < names.Count; i++)
            {
                if (string.Equals(names[i], value, StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }
}
