using System;
using System.Collections.Generic;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Verse-free catalog of star/world type definitions. The game-side Defs
    /// register themselves through TypeCatalogBridge; the headless harness loads
    /// the same XML defs into this catalog.
    ///
    /// v7.33: there is NO code fallback. The shipped XML is the single source of
    /// truth - earlier there was a ~100-line RegisterDefaults() duplicate that
    /// silently drifted out of date (it still named RBU_World_Oceanic and
    /// RBU_World_Radioactive long after the defs were renamed) and was never
    /// noticed because it only ran when BOTH def lists were empty.
    /// </summary>
    public static class RBUTypeCatalog
    {
        private static readonly List<RBUStarTypeData> Stars = new List<RBUStarTypeData>();
        private static readonly List<RBUWorldTypeData> Worlds = new List<RBUWorldTypeData>();
        private static readonly Dictionary<string, RBUStarTypeData> StarByName =
            new Dictionary<string, RBUStarTypeData>(StringComparer.Ordinal);
        private static readonly Dictionary<string, RBUWorldTypeData> WorldByName =
            new Dictionary<string, RBUWorldTypeData>(StringComparer.Ordinal);
        private static Action initializer;
        private static bool initialized;
        /// <summary>v7.4: PickStar is called per star per frame by the maps;
        /// cache the resolved def per system id (cleared with the catalog).</summary>
        private static readonly Dictionary<string, RBUStarTypeData> StarPickCache =
            new Dictionary<string, RBUStarTypeData>(StringComparer.Ordinal);
        private static readonly Queue<string> StarPickOrder = new Queue<string>();
        private const int StarPickCacheLimit = 4096;

        // E8: reusable per-thread buffers for profile derivation; these methods
        // are never re-entered, so clearing avoids per-planet list allocations.
        [ThreadStatic] private static List<RBUWorldTypeData> tmpWorldCandidates;
        [ThreadStatic] private static List<float> tmpWorldWeights;
        [ThreadStatic] private static List<RBUWeightedDef> tmpBiomeCandidates;
        [ThreadStatic] private static List<float> tmpBiomeWeights;

        public static void SetInitializer(Action value)
        {
            initializer = value;
            initialized = false;
            StarPickCache.Clear();
            StarPickOrder.Clear();
        }

        public static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            if (initializer != null)
            {
                try { initializer(); }
                catch (Exception ex) { RBULog.Warning("RBU type catalog init failed: " + ex.Message); }
            }
        }

        public static void Replace(IEnumerable<RBUStarTypeData> stars, IEnumerable<RBUWorldTypeData> worlds)
        {
            Stars.Clear();
            Worlds.Clear();
            StarByName.Clear();
            WorldByName.Clear();
            StarPickCache.Clear();
            StarPickOrder.Clear();
            if (stars != null)
            {
                foreach (RBUStarTypeData def in stars)
                {
                    if (def == null || string.IsNullOrEmpty(def.DefName)) continue;
                    Stars.Add(def);
                    StarByName[def.DefName] = def;
                }
            }
            if (worlds != null)
            {
                foreach (RBUWorldTypeData def in worlds)
                {
                    if (def == null || string.IsNullOrEmpty(def.DefName)) continue;
                    Worlds.Add(def);
                    WorldByName[def.DefName] = def;
                }
            }
            initialized = true;
        }

        /// <summary>
        /// E4: drop references to biomes/world types that are not present in
        /// the current load (e.g. Odyssey-only entries when Odyssey is absent).
        /// Keeps the world-type display pools and generation pools identical.
        /// </summary>
        public static void PruneUnavailable(Func<string, bool> biomeAvailable, Func<string, bool> worldAvailable)
        {
            if (biomeAvailable != null)
            {
                for (int i = 0; i < Worlds.Count; i++)
                {
                    RBUWorldTypeData world = Worlds[i];
                    if (world == null) continue;
                    PrunePool(world.AllowedBiomes, biomeAvailable);
                    foreach (KeyValuePair<string, List<RBUWeightedDef>> pair in world.AllowedBiomesByLayer)
                        PrunePool(pair.Value, biomeAvailable);
                }
            }
            if (worldAvailable != null)
            {
                for (int i = 0; i < Stars.Count; i++)
                {
                    RBUStarTypeData star = Stars[i];
                    if (star == null) continue;
                    for (int j = star.AllowedWorldTypes.Count - 1; j >= 0; j--)
                    {
                        RBUWeightedDef entry = star.AllowedWorldTypes[j];
                        if (entry == null || string.IsNullOrEmpty(entry.DefName) ||
                            !worldAvailable(entry.DefName))
                            star.AllowedWorldTypes.RemoveAt(j);
                    }
                }
            }
        }

        private static void PrunePool(List<RBUWeightedDef> pool, Func<string, bool> available)
        {
            if (pool == null) return;
            for (int i = pool.Count - 1; i >= 0; i--)
            {
                RBUWeightedDef entry = pool[i];
                if (entry == null || string.IsNullOrEmpty(entry.DefName) ||
                    !available(entry.DefName))
                    pool.RemoveAt(i);
            }
        }

        /// <summary>v7.4: read-only snapshot for the defaults/XML parity guard.</summary>
        public static List<RBUWorldTypeData> SnapshotWorlds()
        {
            EnsureInitialized();
            return new List<RBUWorldTypeData>(Worlds);
        }

        public static RBUStarTypeData ResolveStar(string defName)        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(defName)) return null;
            RBUStarTypeData value;
            return StarByName.TryGetValue(defName, out value) ? value : null;
        }

        public static RBUWorldTypeData ResolveWorld(string defName)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(defName)) return null;
            RBUWorldTypeData value;
            return WorldByName.TryGetValue(defName, out value) ? value : null;
        }

        /// <summary>
        /// v6.9: one deterministic roll per (owner, scope, def). Star systems
        /// own allowedWorldTypes weights; planets/moons own biome-pool weights.
        /// </summary>
        public static ulong WeightHash(string ownerId, string scope, string defName)
        {
            return UniverseIds.Hash64("RBU:WEIGHT:" + (ownerId ?? string.Empty) + ":" +
                                      (scope ?? string.Empty) + ":" + (defName ?? string.Empty));
        }

        public static float WeightFor(RBUWeightedDef entry, string ownerId, string scope)
        {
            if (entry == null) return 0f;
            return entry.WeightFor(WeightHash(ownerId, scope, entry.DefName));
        }

        public static RBUStarTypeData PickStar(string systemId)
        {
            EnsureInitialized();
            if (Stars.Count == 0) return null;
            string key = systemId ?? string.Empty;
            RBUStarTypeData cached;
            if (StarPickCache.TryGetValue(key, out cached)) return cached;
            ulong h = UniverseIds.Hash64("RBU:STARTYPE:" + key);
            RBUStarTypeData picked = PickWeighted(Stars,
                delegate(RBUStarTypeData d) { return d.SelectionWeight; }, h);
            if (StarPickCache.Count >= StarPickCacheLimit && StarPickOrder.Count > 0)
                StarPickCache.Remove(StarPickOrder.Dequeue());
            StarPickCache[key] = picked;
            StarPickOrder.Enqueue(key);
            return picked;
        }

        /// <summary>
        /// Returns null for a procedural/undefined world. A non-null result is
        /// the fixed RBU_WorldTypeDef used for this world.
        /// </summary>
        public static RBUWorldTypeData PickWorld(string systemId, int index, RBUStarTypeData star,
            RBUWorldKind kind)
        {
            EnsureInitialized();
            if (star == null || star.AllowedWorldTypes.Count == 0) return null;
            ulong key = UniverseIds.Hash64("RBU:WORLDTYPE:" + (systemId ?? string.Empty) + ":" +
                                           index.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
                                           (star.DefName ?? string.Empty));

            // v6.27: build the kind-specific candidate set first. If the star
            // has no Planet/Moon entry in allowedWorldTypes, that body kind is
            // always a procedural/undefined world, regardless of the chance.
            List<RBUWorldTypeData> candidates = tmpWorldCandidates ??
                (tmpWorldCandidates = new List<RBUWorldTypeData>());
            List<float> weights = tmpWorldWeights ??
                (tmpWorldWeights = new List<float>());
            candidates.Clear();
            weights.Clear();
            // Star-level scope: all planets of the same star system share one
            // rolled weight per allowed world type (no per-planet flicker).
            string weightScope = "WORLDTYPE:" + (star.DefName ?? string.Empty);
            for (int i = 0; i < star.AllowedWorldTypes.Count; i++)
            {
                RBUWeightedDef entry = star.AllowedWorldTypes[i];
                if (entry == null || string.IsNullOrEmpty(entry.DefName) || !entry.CanHaveWeight) continue;
                RBUWorldTypeData world = ResolveWorld(entry.DefName);
                if (world == null) continue;
                if (kind != RBUWorldKind.Any && world.WorldKind != RBUWorldKind.Any && world.WorldKind != kind) continue;
                candidates.Add(world);
                weights.Add(WeightFor(entry, systemId, weightScope));
            }
            if (candidates.Count == 0)
            {
                candidates.Clear();
                weights.Clear();
                return null;
            }
            double roll = (key % 10000UL) / 10000.0;
            if (roll >= star.EffectiveFixedChance(kind))
            {
                candidates.Clear();
                weights.Clear();
                return null;
            }
            RBUWorldTypeData picked = PickWeightedByIndex(candidates, weights, UniverseIds.Hash64("RBU:WORLDTYPEPICK:" + key));
            candidates.Clear();
            weights.Clear();
            return picked;
        }

        private static T PickWeighted<T>(List<T> items, Func<T, float> weight, ulong hash)
        {
            List<float> weights = new List<float>(items.Count);
            for (int i = 0; i < items.Count; i++) weights.Add(Math.Max(0f, weight(items[i])));
            return PickWeightedByIndex(items, weights, hash);
        }

        private static T PickWeightedByIndex<T>(List<T> items, List<float> weights, ulong hash)
        {
            if (items.Count == 0) return default(T);
            double total = 0.0;
            for (int i = 0; i < weights.Count; i++) total += weights[i];
            if (total <= 0.0) return items[(int)(hash % (ulong)items.Count)];
            double target = (hash % 1000000UL) / 1000000.0 * total;
            double acc = 0.0;
            for (int i = 0; i < items.Count; i++)
            {
                acc += weights[i];
                if (target < acc) return items[i];
            }
            return items[items.Count - 1];
        }

        public static int Clamp(int value, int min, int max)
        {
            return value < min ? min : value > max ? max : value;
        }

        public static float Clamp01(float value)
        {
            if (float.IsNaN(value)) return 0f;
            return value < 0f ? 0f : value > 1f ? 1f : value;
        }

        /// <summary>
        /// v6.5: resolve the biome pool for one PlanetLayer tag. A declared
        /// per-layer entry (even an empty one) wins over the legacy global
        /// allowedBiomes list; null means "no RBU restriction, use vanilla".
        /// </summary>
        public static List<RBUWeightedDef> AllowedBiomesForLayer(RBUWorldTypeData world, string layerTag)
        {
            if (world == null) return null;
            List<RBUWeightedDef> perLayer;
            if (!string.IsNullOrEmpty(layerTag) &&
                world.AllowedBiomesByLayer.TryGetValue(layerTag, out perLayer))
                return perLayer;
            return world.AllowedBiomes.Count > 0 ? world.AllowedBiomes : null;
        }

        /// <summary>Legacy seed overload used by headless tests.</summary>
        public static string PickBiome(RBUWorldTypeData world, ulong seed, int fallbackIndex)
        {
            return PickBiome(world, "S-" + seed.ToString("x16"), fallbackIndex);
        }

        /// <summary>
        /// v6.9: ownerId is the planet/moon id. A ranged weight is rolled once
        /// for that owner, so PickBiome, the planner and the displayed
        /// distribution all agree on the same numbers.
        /// </summary>
        public static string PickBiome(RBUWorldTypeData world, string ownerId, int fallbackIndex)
        {
            // v6.5: the world's "preferred" biome belongs to the Surface layer;
            // other layers get their own pools and never inherit this boost.
            List<RBUWeightedDef> pool = AllowedBiomesForLayer(world, "Surface");
            if (pool != null && pool.Count > 0 && world != null)
            {
                List<RBUWeightedDef> allowed = tmpBiomeCandidates ??
                    (tmpBiomeCandidates = new List<RBUWeightedDef>());
                List<float> weights = tmpBiomeWeights ??
                    (tmpBiomeWeights = new List<float>());
                allowed.Clear();
                weights.Clear();
                for (int i = 0; i < pool.Count; i++)
                {
                    RBUWeightedDef entry = pool[i];
                    if (entry == null || string.IsNullOrEmpty(entry.DefName) || !entry.CanHaveWeight) continue;
                    if (world.BannedBiomes.Contains(entry.DefName)) continue;
                    allowed.Add(entry);
                }
                if (allowed.Count > 0)
                {
                    string scope = "BIOME:" + (world.DefName ?? string.Empty) + ":Surface";
                    for (int i = 0; i < allowed.Count; i++)
                        weights.Add(WeightFor(allowed[i], ownerId, scope));
                    ulong seed = WeightHash(ownerId, scope, "PICK");
                    RBUWeightedDef picked = PickWeightedByIndex(allowed, weights, seed);
                    string result = picked.DefName;
                    allowed.Clear();
                    weights.Clear();
                    return result;
                }
                allowed.Clear();
                weights.Clear();
            }
            return StellarCatalog.FallbackBiome(fallbackIndex);
        }

        /// <summary>
        /// v5.0: true when the biome is declared in the world type's allowed
        /// list (and not banned). Used by world-gen to keep a tile's biome
        /// inside the catalog's permitted set.
        /// </summary>
        public static bool IsAllowedBiome(RBUWorldTypeData world, string defName)
        {
            return IsAllowedBiome(world, defName, null);
        }

        /// <summary>
        /// v6.5: layer-aware variant used by biome isolation and worldgen.
        ///
        /// v7.35: an empty per-layer pool now counts as "no restriction", the
        /// same as no declaration at all. The old code returned false here,
        /// which turned an explicitly empty layer into "no biome is legal" and
        /// made an isolated RBU biome impossible to place even though the
        /// layer was meant to keep vanilla behaviour.
        /// </summary>
        public static bool IsAllowedBiome(RBUWorldTypeData world, string defName, string layerTag)
        {
            if (world == null || string.IsNullOrEmpty(defName)) return false;
            if (world.BannedBiomes.Contains(defName)) return false;
            List<RBUWeightedDef> pool = AllowedBiomesForLayer(world, layerTag);
            if (pool == null || pool.Count == 0) return true;
            for (int i = 0; i < pool.Count; i++)
            {
                RBUWeightedDef entry = pool[i];
                if (entry != null && string.Equals(entry.DefName, defName, StringComparison.Ordinal) &&
                    entry.CanHaveWeight) return true;
            }
            return false;
        }

        // v6.4: the per-tile allowed-biome picker was removed. It resolved a
        // biome from a hash of tileId, which is white noise: neighbouring tiles
        // got unrelated biomes and vanilla's latitude bands turned into a
        // checkerboard. Biome selection now re-scores the tile against the
        // allowed list in Patch_BiomeOverride, so it is a smooth function of the
        // tile's climate. PickBiome (weighted, seed-based) is still used to
        // choose a world type's overall preference.
    }
}
