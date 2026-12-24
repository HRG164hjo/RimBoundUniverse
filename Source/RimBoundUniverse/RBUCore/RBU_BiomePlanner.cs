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
    /// pool. v7.35: an explicit empty per-layer pool now means the same thing
    /// as no declaration at all - "vanilla default" - so both cases take the
    /// identical early exit.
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
            public string PlanetId;
            public string WorldTypeDefName;
            public string LayerTag;
            public bool Ready;
            public bool Usable;
            public int PoolCount;
            public BiomeDef Preferred;
            public BiomeDef[] Defs;
            public float[] Weights;
            public ModuleBase[] Noise;
            public HashSet<BiomeDef> Eligible;
            public string TileHashPrefix;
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

        /// <summary>
        /// v7.35: the single definition of "this biome may legitimately appear
        /// on this layer of this world". BuildSession, InPool and every other
        /// membership test go through this, so a tile can never be kept because
        /// one path said yes while another said no.
        ///
        /// The worker's CanPlaceOnLayer is intentionally NOT consulted here:
        /// it depends on layer geometry that does not exist yet during world
        /// generation, and Reject() already covers the same ground through the
        /// RBU layer whitelist plus def.Worker.CanPlaceOnLayer for the pool.
        /// </summary>
        public static bool IsEligible(BiomeDef def, string defName, PlanetLayer layer,
            RBUWorldTypeData worldType, string layerTag)
        {
            if (def == null || string.IsNullOrEmpty(defName)) return false;
            if (!def.implemented || !def.generatesNaturally) return false;
            if (worldType != null && worldType.BannedBiomes.Contains(defName)) return false;
            // v7.46: do NOT filter on the world type's airlessness here.
            //
            // v7.45 rejected every non-vacuum biome on an airless world, which
            // made the whole planet vacuum by rewriting its terrain. In practice
            // that replaced a barren world's ExtremeDesert/Desert with
            // RBU_RockyMoonZone - the planet stopped being a desert, which is a
            // content loss, not a fix. An airless planet should still LOOK like
            // the desert it is; only the air should be gone.
            //
            // The vacuum is therefore expressed by RBUVacuumState/RBUAirlessUtility and
            // patches built on it (VacuumUtility.EverInVacuum, Room.Vacuum), which
            // make every layer of such a body read as airless while leaving the
            // biome pools untouched.
            if (layer != null && !def.Worker.CanPlaceOnLayer(def, layer)) return false;
            if (RBU_BiomeIsolationUtility.IsManaged(def) &&
                !RBU_BiomeIsolationUtility.IsAllowedNow(def, layerTag)) return false;
            return true;
        }

        private static Session BuildSession(RBUWorldTypeData worldType, PlanetLayer layer, string layerTag)
        {
            Session built = new Session
            {
                PlanetId = RBUWorldGenContext.TargetPlanetId ?? string.Empty,
                WorldTypeDefName = worldType != null ? worldType.DefName ?? string.Empty : string.Empty,
                LayerTag = layerTag ?? string.Empty,
                TileHashPrefix = "RBU:BIOME:" + (RBUWorldGenContext.TargetPlanetId ?? string.Empty) +
                                 ":" + (layerTag ?? string.Empty) + ":PICK:",
                Ready = true,
                Eligible = new HashSet<BiomeDef>()
            };
            List<RBUWeightedDef> pool = PoolFor(worldType, layerTag);
            int declared = pool != null ? pool.Count : 0;
            built.PoolCount = declared;
            if (declared == 0)
            {
                session = built;
                return built;
            }

            built.Preferred = PreferredFor(worldType, layer);
            string weightScope = WeightScope(worldType, layerTag);
            List<BiomeDef> defs = new List<BiomeDef>();
            List<float> weights = new List<float>();
            List<ModuleBase> noise = new List<ModuleBase>();
            for (int i = 0; i < declared; i++)
            {
                RBUWeightedDef entry = pool[i];
                if (entry == null || string.IsNullOrEmpty(entry.DefName) || !entry.CanHaveWeight) continue;
                BiomeDef def = DefDatabase<BiomeDef>.GetNamedSilentFail(entry.DefName);
                if (!IsEligible(def, entry.DefName, layer, worldType, layerTag)) continue;
                built.Eligible.Add(def);
                float weight = RBUTypeCatalog.WeightFor(entry, RBUWorldGenContext.TargetPlanetId, weightScope);
                if (weight <= 0f) continue;
                defs.Add(def);
                weights.Add(weight);
                noise.Add(NoiseFor(RBUWorldGenContext.TargetPlanetId, layerTag, def.defName));
            }
            built.Defs = defs.ToArray();
            built.Weights = weights.ToArray();
            built.Noise = noise.ToArray();
            built.Usable = built.Defs.Length > 0;
            session = built;
            return built;
        }

        /// <summary>
        /// Returns the cached session for the current planet/world/layer without
        /// allocating a key string per tile (Choose/InPool run for every tile of
        /// every layer during world generation).
        /// </summary>
        private static Session EnsureSession(RBUWorldTypeData worldType, PlanetLayer layer, string layerTag)
        {
            Session current = session;
            if (current != null && current.Ready &&
                string.Equals(current.PlanetId, RBUWorldGenContext.TargetPlanetId ?? string.Empty, StringComparison.Ordinal) &&
                string.Equals(current.WorldTypeDefName,
                    worldType != null ? worldType.DefName ?? string.Empty : string.Empty, StringComparison.Ordinal) &&
                string.Equals(current.LayerTag, layerTag ?? string.Empty, StringComparison.Ordinal))
                return current;
            return BuildSession(worldType, layer, layerTag);
        }

        private static string WeightScope(RBUWorldTypeData worldType, string layerTag)
        {
            return "BIOME:" + (worldType != null ? worldType.DefName : string.Empty) + ":" + layerTag;
        }

        /// <summary>Resolves the world-type pool that governs a layer. Null or
        /// empty both mean "no RBU restriction for this layer": v7.35 collapsed
        /// the two spellings so callers only have to test for emptiness.</summary>
        public static List<RBUWeightedDef> PoolFor(RBUWorldTypeData worldType, string layerTag)
        {
            if (worldType == null) return null;
            List<RBUWeightedDef> pool = RBUTypeCatalog.AllowedBiomesForLayer(worldType, layerTag);
            return pool == null || pool.Count == 0 ? null : pool;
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
            RBUWorldTypeData worldType, string layerTag, Vector3? centerOverride = null)
        {
            if (!RBUWorldGenContext.Active) return fallback;
            if (worldType == null) return fallback;
            if (RBUWorldGenContext.BiomeMode == RBU_BiomeDistributionMode.VanillaPure) return fallback;

            Session current = EnsureSession(worldType, layer, layerTag);
            if (!current.Usable) return fallback;

            BiomeDef preferred = current.Preferred;
            double bias = RBUWorldGenContext.BiomeBias;

            // v7.35: the single-biome pin is deliberately confined to
            // ClimateNormal. In TileHash worlds the whole point is that the
            // layer is NOT one biome, and the old check ran before the mode
            // test, so a 1-entry pool plus a high bias silently turned a
            // fragmented world into a flat one.
            if (RBUWorldGenContext.BiomeMode != RBU_BiomeDistributionMode.TileHash &&
                current.PoolCount == 1 && preferred != null && bias >= 0.95 &&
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
                if (viableDefs.Count == 0) return fallback;
                ulong hash = UniverseIds.Hash64(current.TileHashPrefix, tile.tileId);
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
            if (scored.Count == 0) return fallback;

            Vector3 center = centerOverride ?? (layer != null ? layer.GetTileCenter(tile) : Find.WorldGrid.GetTileCenter(tile));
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
            return best != null ? best : fallback;
        }


        /// <summary>
        /// True when the tile's biome is already a legal member of the layer's
        /// pool. The dedicated step uses this to stay idempotent on layers
        /// already processed by the BiomeFrom postfix.
        ///
        /// v7.35: the test now runs the SAME eligibility filter as BuildSession.
        /// It used to check only CanHaveWeight + BannedBiomes, so a biome that
        /// is declared in the pool but rejected by its allowedPlanetLayers
        /// whitelist was treated as "already fine" and left on the layer.
        /// </summary>
        public static bool InPool(BiomeDef biome, PlanetLayer layer, RBUWorldTypeData worldType, string layerTag)
        {
            if (biome == null) return false;
            List<RBUWeightedDef> pool = PoolFor(worldType, layerTag);
            // No pool at all: nothing to enforce, keep whatever is there.
            if (pool == null) return true;
            Session current = EnsureSession(worldType, layer, layerTag);
            return current.Eligible != null && current.Eligible.Contains(biome);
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
