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
    /// v6.7: the biome decision extracted from Patch_BiomeOverride so both the
    /// BiomeFrom postfix (Surface) and the dedicated WorldGenStep (layers that
    /// never call BiomeFrom) use one implementation.
    ///
    /// Returns null when the caller must keep the original/vanilla result:
    /// no active context, undefined world type, or a layer with no declared
    /// pool. An empty per-layer pool is an explicit "vanilla default" and
    /// also returns null.
    /// </summary>
    public static class RBU_BiomePlanner
    {
        public const float ImpossibleScore = -50f;

        /// <summary>
        /// v6.25: worker scores vary wildly between mods (vanilla ~0-30,
        /// Alpha Biomes often 100/105). Winner-takes-all ranking collapses a
        /// declared multi-biome pool into one biome. Instead, every viable
        /// candidate is sampled by declared weight, with a gently compressed
        /// suitability multiplier derived from its score relative to the
        /// tile's best candidate. Zero-but-possible workers still get a
        /// useful baseline.
        /// </summary>
        private const float ClimateZeroSuitability = 0.25f;
        private const float ClimateSuitabilityExponent = 0.20f;

        /// <summary>
        /// v6.26: low-frequency per-biome noise turns the weighted choice into
        /// contiguous regions. Without this, per-tile sampling produces the
        /// high-frequency mosaic seen in mixed-ecology playtests.
        /// </summary>
        private const float ClusterNoiseFrequency = 0.018f;
        private const float ClusterNoiseFloor = 0.35f;
        private const float ClusterNoiseRange = 1.30f;

        private static readonly Dictionary<string, ModuleBase> biomeNoise =
            new Dictionary<string, ModuleBase>();
        private static string noiseOwner;

        /// <summary>
        /// v7.4: per-planet/layer generation session. Pools, defs, rolled
        /// weights, preferred biome and cluster noise are resolved once instead
        /// of once per tile (the previous hot path allocated strings, looked up
        /// defs and re-rolled weights ~590k times per surface).
        /// </summary>
        private sealed class Session
        {
            public string Key;
            public bool Ready;
            public bool Usable;
            public int PoolCount;
            public BiomeDef Preferred;
            public BiomeDef[] Defs;
            public float[] Weights;
            public ModuleBase[] Noise;
        }

        private static Session session;
        private static readonly List<BiomeDef> viableDefs = new List<BiomeDef>();
        private static readonly List<float> viableWeights = new List<float>();

        private struct Candidate
        {
            public BiomeDef Def;
            public float Weight;
        }

        private struct ScoredCandidate
        {
            public Candidate Candidate;
            public float Raw;
            public ModuleBase Noise;
        }

        private static readonly List<ScoredCandidate> scored = new List<ScoredCandidate>();
        internal static void ClearCaches()
        {
            biomeNoise.Clear();
            noiseOwner = null;
            session = null;
        }

        private static ModuleBase NoiseFor(string ownerId, string layerTag, string biomeName)
        {
            if (!string.Equals(noiseOwner, ownerId ?? string.Empty, StringComparison.Ordinal))
            {
                biomeNoise.Clear();
                noiseOwner = ownerId ?? string.Empty;
            }
            string key = noiseOwner + ":" + layerTag + ":" + biomeName;
            ModuleBase existing;
            if (biomeNoise.TryGetValue(key, out existing) && existing != null) return existing;

            ulong hash = UniverseIds.Hash64("RBU:BIOME_CLUSTER:" + key);
            ModuleBase module = new Perlin(ClusterNoiseFrequency, 2.0, 0.5, 3,
                (int)(hash & 0x7fffffffUL), QualityMode.Medium);
            biomeNoise[key] = module;
            return module;
        }

        private static Session BuildSession(RBUWorldTypeData worldType, PlanetLayer layer, string layerTag)
        {
            Session built = new Session
            {
                Key = (RBUWorldGenContext.TargetPlanetId ?? string.Empty) + "|" +
                      (worldType.DefName ?? string.Empty) + "|" + layerTag,
                Ready = true
            };
            List<RBUWeightedDef> pool = PoolFor(worldType, layerTag);
            built.PoolCount = pool != null ? pool.Count : 0;
            if (pool == null || pool.Count == 0)
            {
                session = built;
                return built;
            }

            built.Preferred = PreferredFor(worldType, layer);
            string weightScope = "BIOME:" + (worldType.DefName ?? string.Empty) + ":" + layerTag;
            List<BiomeDef> defs = new List<BiomeDef>();
            List<float> weights = new List<float>();
            List<ModuleBase> noise = new List<ModuleBase>();
            for (int i = 0; i < pool.Count; i++)
            {
                RBUWeightedDef entry = pool[i];
                if (entry == null || string.IsNullOrEmpty(entry.DefName) || !entry.CanHaveWeight) continue;
                if (worldType.BannedBiomes.Contains(entry.DefName)) continue;
                BiomeDef def = DefDatabase<BiomeDef>.GetNamedSilentFail(entry.DefName);
                if (def == null || !def.implemented || !def.generatesNaturally) continue;
                if (!def.Worker.CanPlaceOnLayer(def, layer)) continue;
                if (RBU_BiomeIsolationUtility.IsManaged(def) &&
                    !RBU_BiomeIsolationUtility.IsAllowedNow(def, layerTag)) continue;
                defs.Add(def);
                weights.Add(RBUTypeCatalog.WeightFor(entry, RBUWorldGenContext.TargetPlanetId, weightScope));
                noise.Add(NoiseFor(RBUWorldGenContext.TargetPlanetId, layerTag, def.defName));
            }
            built.Defs = defs.ToArray();
            built.Weights = weights.ToArray();
            built.Noise = noise.ToArray();
            built.Usable = built.Defs.Length > 0;
            session = built;
            return built;
        }

        /// <summary>Resolves the world-type pool that governs a layer. Null
        /// means the layer is unrestricted; an empty list means an explicit
        /// "vanilla default" declaration.</summary>
        public static List<RBUWeightedDef> PoolFor(RBUWorldTypeData worldType, string layerTag)
        {
            if (worldType == null) return null;
            return RBUTypeCatalog.AllowedBiomesForLayer(worldType, layerTag);
        }

        /// <summary>Preferred biome of the active world type after bans and
        /// layer/scope checks have been applied.</summary>
        public static BiomeDef PreferredFor(RBUWorldTypeData worldType, PlanetLayer layer)
        {
            string name = RBUWorldGenContext.BiomePreference;
            if (worldType != null && !string.IsNullOrEmpty(name) && worldType.BannedBiomes.Contains(name))
                name = null;
            if (string.IsNullOrEmpty(name)) return null;
            BiomeDef def = DefDatabase<BiomeDef>.GetNamedSilentFail(name);
            if (def == null || !def.implemented || !def.generatesNaturally) return null;
            if (!def.Worker.CanPlaceOnLayer(def, layer)) return null;
            if (!RBU_BiomeIsolationUtility.IsAllowedNow(def, RBU_BiomeDistribution.LayerTag(layer))) return null;
            return def;
        }

        /// <summary>Chooses the biome for one tile. `fallback` is the vanilla
        /// BiomeFrom result (Surface) or the layer's current biome (other
        /// layers); it is returned unchanged whenever no RBU rule applies.</summary>
        public static BiomeDef Choose(BiomeDef fallback, Tile ws, PlanetTile tile, PlanetLayer layer,
            RBUWorldTypeData worldType, string layerTag)
        {
            if (!RBUWorldGenContext.Active) return fallback;
            if (tile.Valid && RBU_BiomeScatterState.IsManaged(tile.tileId))
                return fallback;
            if (worldType == null) return fallback;
            if (RBUWorldGenContext.BiomeMode == RBU_BiomeDistributionMode.VanillaPure) return fallback;

            string sessionKey = (RBUWorldGenContext.TargetPlanetId ?? string.Empty) + "|" +
                                (worldType.DefName ?? string.Empty) + "|" + layerTag;
            Session current = session;
            if (current == null || !current.Ready || !string.Equals(current.Key, sessionKey, StringComparison.Ordinal))
                current = BuildSession(worldType, layer, layerTag);
            if (!current.Usable) return fallback;

            BiomeDef preferred = current.Preferred;
            double bias = RBUWorldGenContext.BiomeBias;

            // v6.26: only pin when the world type actually declares a single
            // biome. RBU_Moon_Vacuum declares two surface zones and must not
            // collapse to one just because a preference was rolled.
            if (current.PoolCount == 1 && preferred != null && bias >= 0.95 &&
                preferred.Worker.GetScore(preferred, ws, tile) > 0f)
                return preferred;

            BiomeDef[] defs = current.Defs;
            float[] weights = current.Weights;
            int count = defs.Length;

            if (RBUWorldGenContext.BiomeMode == RBU_BiomeDistributionMode.TileHash)
            {
                viableDefs.Clear();
                viableWeights.Clear();
                for (int i = 0; i < count; i++)
                {
                    BiomeDef def = defs[i];
                    if (def.Worker.GetScore(def, ws, tile) <= ImpossibleScore) continue;
                    viableDefs.Add(def);
                    viableWeights.Add(weights[i]);
                }
                if (viableDefs.Count == 0) return HighestRawScore(current, ws, tile);
                ulong hash = RBU_BiomeDistribution.TileHash(
                    RBUWorldGenContext.TargetPlanetId, layerTag + ":PICK", tile.tileId);
                return PickWeighted(viableDefs, viableWeights, hash);
            }

            scored.Clear();
            float topRaw = 0f;
            for (int i = 0; i < count; i++)
            {
                BiomeDef def = defs[i];
                float raw = def.Worker.GetScore(def, ws, tile);
                if (raw <= ImpossibleScore) continue;
                if (raw > topRaw) topRaw = raw;
                scored.Add(new ScoredCandidate
                {
                    Candidate = new Candidate { Def = def, Weight = weights[i] },
                    Raw = raw,
                    Noise = current.Noise[i]
                });
            }
            if (scored.Count == 0) return HighestRawScore(current, ws, tile);

            Vector3 center = Find.WorldGrid.GetTileCenter(tile);
            BiomeDef best = null;
            float bestEffective = float.NegativeInfinity;
            float boost = preferred != null && bias > 0.0 ? 1f + (float)bias : 1f;
            for (int i = 0; i < scored.Count; i++)
            {
                ScoredCandidate entry = scored[i];
                Candidate c = entry.Candidate;
                BiomeDef def = c.Def;

                // Suitability is compressed heavily: a 100-score Alpha Biome
                // and a 30-score vanilla biome are both simply "viable here",
                // with a mild advantage for the better fit.
                float suitability = ClimateZeroSuitability;
                if (entry.Raw > 0f)
                {
                    float ratio = topRaw > 0f ? entry.Raw / topRaw : 1f;
                    if (ratio > 1f) ratio = 1f;
                    suitability = (float)Math.Pow(ratio, ClimateSuitabilityExponent);
                }
                float effective = c.Weight * suitability;

                if (def == preferred && bias > 0.0) effective *= boost;

                // Low-frequency per-biome noise makes adjacent tiles agree,
                // producing regions instead of the v6.25 high-frequency
                // mosaic. Weight still decides the average share. The module
                // is pre-resolved in the session, so only GetValue runs here.
                float noise01 = (float)entry.Noise.GetValue(center) * 0.5f + 0.5f;
                effective *= ClusterNoiseFloor + ClusterNoiseRange * noise01;

                if (effective <= 0f || best != null && effective <= bestEffective) continue;
                best = def;
                bestEffective = effective;
            }
            return best != null ? best : HighestRawScore(current, ws, tile);
        }


        /// <summary>True when the tile's biome is already a legal member of
        /// the layer's pool. The dedicated step uses this to stay idempotent
        /// on layers already processed by the BiomeFrom postfix.</summary>
        public static bool InPool(BiomeDef biome, PlanetLayer layer, RBUWorldTypeData worldType)
        {
            if (biome == null || worldType == null) return false;
            string layerTag = RBU_BiomeDistribution.LayerTag(layer);
            List<RBUWeightedDef> pool = PoolFor(worldType, layerTag);
            if (pool == null || pool.Count == 0) return true;
            for (int i = 0; i < pool.Count; i++)
            {
                RBUWeightedDef entry = pool[i];
                if (entry == null || !string.Equals(entry.DefName, biome.defName, StringComparison.Ordinal)) continue;
                if (!entry.CanHaveWeight || worldType.BannedBiomes.Contains(entry.DefName)) continue;
                return true;
            }
            return false;
        }

        private static BiomeDef HighestRawScore(Session current, Tile ws, PlanetTile tile)
        {
            BiomeDef best = null;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < current.Defs.Length; i++)
            {
                BiomeDef def = current.Defs[i];
                float score = def.Worker.GetScore(def, ws, tile) + current.Weights[i] * 0.0001f;
                if (best == null || score > bestScore)
                {
                    best = def;
                    bestScore = score;
                }
            }
            return best;
        }

        private static BiomeDef PickWeighted(List<BiomeDef> defs, List<float> weights, ulong hash)
        {
            float total = 0f;
            for (int i = 0; i < weights.Count; i++) total += weights[i];
            if (total <= 0f) return defs.Count > 0 ? defs[0] : null;
            double roll = RBU_BiomeDistribution.Hash01(hash) * total;
            for (int i = 0; i < defs.Count; i++)
            {
                roll -= weights[i];
                if (roll <= 0.0) return defs[i];
            }
            return defs[defs.Count - 1];
        }
    }
}
