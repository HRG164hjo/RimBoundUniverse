using System;
using System.Collections.Generic;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Verse-free catalog of star/world type definitions. The game-side Defs
    /// register themselves through TypeCatalogBridge; the headless harness can
    /// call RegisterDefaults() to exercise the same deterministic rules.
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

        public static void SetInitializer(Action value)
        {
            initializer = value;
            initialized = false;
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

        public static RBUStarTypeData ResolveStar(string defName)
        {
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

        public static RBUStarTypeData PickStar(string systemId)
        {
            EnsureInitialized();
            if (Stars.Count == 0) return null;
            ulong h = UniverseIds.Hash64("RBU:STARTYPE:" + (systemId ?? string.Empty));
            return PickWeighted(Stars, delegate(RBUStarTypeData d) { return d.SelectionWeight; }, h);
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
            double roll = (key % 10000UL) / 10000.0;
            if (roll >= star.EffectiveFixedWorldTypeChance) return null;

            List<RBUWorldTypeData> candidates = new List<RBUWorldTypeData>();
            List<float> weights = new List<float>();
            for (int i = 0; i < star.AllowedWorldTypes.Count; i++)
            {
                RBUWeightedDef entry = star.AllowedWorldTypes[i];
                if (entry == null || string.IsNullOrEmpty(entry.DefName) || entry.Weight <= 0f) continue;
                RBUWorldTypeData world = ResolveWorld(entry.DefName);
                if (world == null) continue;
                if (kind != RBUWorldKind.Any && world.WorldKind != RBUWorldKind.Any && world.WorldKind != kind) continue;
                candidates.Add(world);
                weights.Add(entry.Weight);
            }
            if (candidates.Count == 0) return null;
            return PickWeightedByIndex(candidates, weights, UniverseIds.Hash64("RBU:WORLDTYPEPICK:" + key));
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

        public static string PickBiome(RBUWorldTypeData world, ulong seed, int fallbackIndex)
        {
            if (world != null && world.AllowedBiomes.Count > 0)
            {
                List<RBUWeightedDef> allowed = new List<RBUWeightedDef>();
                for (int i = 0; i < world.AllowedBiomes.Count; i++)
                {
                    RBUWeightedDef entry = world.AllowedBiomes[i];
                    if (entry == null || string.IsNullOrEmpty(entry.DefName) || entry.Weight <= 0f) continue;
                    if (world.BannedBiomes.Contains(entry.DefName)) continue;
                    allowed.Add(entry);
                }
                if (allowed.Count > 0)
                {
                    RBUWeightedDef picked = PickWeighted(allowed, delegate(RBUWeightedDef d) { return d.Weight; }, seed);
                    return picked.DefName;
                }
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
            if (world == null || string.IsNullOrEmpty(defName)) return false;
            if (world.BannedBiomes.Contains(defName)) return false;
            for (int i = 0; i < world.AllowedBiomes.Count; i++)
            {
                RBUWeightedDef entry = world.AllowedBiomes[i];
                if (entry != null && string.Equals(entry.DefName, defName, StringComparison.Ordinal) &&
                    entry.Weight > 0f) return true;
            }
            return false;
        }

        /// <summary>
        /// v5.0: deterministically pick an allowed biome for a tile using a hash
        /// (typically tileId). This spreads the world type's allowed biomes
        /// across tiles by weight instead of pinning every tile to one biome.
        /// </summary>
        public static string PickAllowedBiomeByHash(RBUWorldTypeData world, ulong hash, int fallbackIndex)
        {
            return PickBiome(world, hash, fallbackIndex);
        }

        /// <summary>Code defaults used when Mod Defs are not available (tests, legacy worlds).</summary>
        public static void RegisterDefaults()
        {
            List<RBUWorldTypeData> worlds = new List<RBUWorldTypeData>
            {
                W("RBU_World_Temperate", "temperate terrestrial", RBUWorldKind.Planet, 2, true, "TemperateForest", -10, 10),
                W("RBU_World_Oceanic", "oceanic terrestrial", RBUWorldKind.Planet, 2, true, "Ocean", -5, 10, 1),
                W("RBU_World_Arid", "arid terrestrial", RBUWorldKind.Planet, 3, true, "Desert", 5, 20, -1),
                W("RBU_World_Frozen", "frozen terrestrial", RBUWorldKind.Planet, 2, true, "Tundra", -30, -12),
                W("RBU_World_Volcanic", "volcanic terrestrial", RBUWorldKind.Planet, 4, false, "AridShrubland", 20, 45, -1),
                W("RBU_World_Radioactive", "radioactive terrestrial", RBUWorldKind.Planet, 4, false, "ExtremeDesert", 0, 20),
                W("RBU_World_Barren", "barren terrestrial", RBUWorldKind.Planet, 1, false, "ExtremeDesert", -20, 40),
                W("RBU_Moon_Temperate", "temperate moon", RBUWorldKind.Moon, 2, true, "TemperateForest", -10, 10),
                W("RBU_Moon_Vacuum", "vacuum moon", RBUWorldKind.Moon, 1, false, "RBU_RockyMoonZone", -40, -20),
                // v4.3: climate-differentiated habitable moons. Kept at the end
                // so the legacy worlds[7]/worlds[8] indices below stay stable.
                W("RBU_Moon_Tropical", "tropical moon", RBUWorldKind.Moon, 2, true, "TropicalRainforest", -10, 10),
                W("RBU_Moon_Arid", "arid moon", RBUWorldKind.Moon, 2, true, "Desert", -10, 10),
                W("RBU_Moon_Cold", "cold moon", RBUWorldKind.Moon, 2, true, "BorealForest", -10, 10)
            };
            worlds[0].AllowedBiomes.Add(new RBUWeightedDef("RBU_Garden", 3f));
            worlds[1].AllowedBiomes.Add(new RBUWeightedDef("RBU_Garden", 2f));
            worlds[5].AllowedBiomes.Add(new RBUWeightedDef("Desert", 3f));
            worlds[5].AllowedBiomes.Add(new RBUWeightedDef("RBU_ToxicOcean", 3f));
            worlds[5].AllowedBiomes.Add(new RBUWeightedDef("RBU_ToxicLake", 2f));
            worlds[7].AllowedBiomes[0].Weight = 4f;
            worlds[8].AllowedBiomes[0].Weight = 6f;
            worlds[7].AllowedBiomes.Add(new RBUWeightedDef("Tundra", 3f));
            worlds[7].AllowedBiomes.Add(new RBUWeightedDef("AridShrubland", 2f));
            worlds[7].AllowedBiomes.Add(new RBUWeightedDef("RBU_SoilyMoonZone", 2f));
            worlds[7].AllowedBiomes.Add(new RBUWeightedDef("RBU_SandyMoonZone", 1f));
            worlds[8].AllowedBiomes.Add(new RBUWeightedDef("RBU_SandyMoonZone", 4f));
            worlds[8].RequiredPlanetLayers.Add("Surface");
            worlds[8].RequiredPlanetLayers.Add("RBU_VacuumShell");
            worlds[8].RequiredPlanetLayers.Add("Orbit");
            worlds[8].MinTechLevelHabitat = RBUTechLevel.Spacer;
            worlds[7].RequiredPlanetLayers.Add("Surface");
            worlds[7].RequiredPlanetLayers.Add("RBU_Atmosphere");
            worlds[7].RequiredPlanetLayers.Add("Orbit");

            // v4.3: biome weights mirror RBU_StarTypes/RBU_WorldTypes XML.
            worlds[9].AllowedBiomes[0].Weight = 4f; // TropicalRainforest
            worlds[9].AllowedBiomes.Add(new RBUWeightedDef("TropicalSwamp", 4f));
            worlds[9].AllowedBiomes.Add(new RBUWeightedDef("TemperateForest", 2f));
            worlds[10].AllowedBiomes[0].Weight = 4f; // Desert
            worlds[10].AllowedBiomes.Add(new RBUWeightedDef("AridShrubland", 3f));
            worlds[10].AllowedBiomes.Add(new RBUWeightedDef("ExtremeDesert", 1.5f));
            worlds[10].AllowedBiomes.Add(new RBUWeightedDef("RBU_SandyMoonZone", 1.5f));
            worlds[11].AllowedBiomes[0].Weight = 3f; // BorealForest
            worlds[11].AllowedBiomes.Add(new RBUWeightedDef("Tundra", 3f));
            worlds[11].AllowedBiomes.Add(new RBUWeightedDef("ColdBog", 2f));
            worlds[11].AllowedBiomes.Add(new RBUWeightedDef("RBU_SandyMoonZone", 2f));

            List<RBUStarTypeData> stars = new List<RBUStarTypeData>
            {
                S("RBU_Star_Gentle", "gentle star", 30, 0, 0, 0.05f, 1f, false, "stars/gentlestartiny"),
                S("RBU_Star_Temperate", "temperate star", 16, 0, 1, 0.05f, 1f, false, "stars/temperatestartiny"),
                S("RBU_Star_Radioactive", "radioactive star", 8, 0, 0, 0.95f, 1f, false, "stars/radioactivestartiny"),
                S("RBU_Star_Frozen", "frozen star", 14, -2, 0, 0.05f, 1f, false, "stars/frozenstartiny"),
                S("RBU_Star_Fiery", "fiery star", 14, 2, -1, 0.05f, 1f, false, "stars/fireystartiny"),
                S("RBU_Star_Dark", "dark star", 6, 0, 0, 0.05f, 0f, true, "stars/darkstartiny")
            };

            // v4.3: moon affinity matches the climate shift of each star.
            AddWorlds(stars[0], new[] { "RBU_World_Temperate:5", "RBU_World_Oceanic:3", "RBU_World_Arid:2",
                                        "RBU_Moon_Temperate:3", "RBU_Moon_Vacuum:1" });
            AddWorlds(stars[1], new[] { "RBU_World_Oceanic:6", "RBU_World_Temperate:4",
                                        "RBU_Moon_Tropical:3", "RBU_Moon_Temperate:2" });
            AddWorlds(stars[2], new[] { "RBU_World_Radioactive:7", "RBU_World_Barren:3", "RBU_Moon_Vacuum:2" });
            AddWorlds(stars[3], new[] { "RBU_World_Frozen:7", "RBU_World_Barren:3",
                                        "RBU_Moon_Cold:3", "RBU_Moon_Vacuum:1" });
            AddWorlds(stars[4], new[] { "RBU_World_Volcanic:6", "RBU_World_Arid:4",
                                        "RBU_Moon_Arid:3", "RBU_Moon_Vacuum:1" });
            AddWorlds(stars[5], new[] { "RBU_World_Barren:6", "RBU_Moon_Vacuum:4" });

            Replace(stars, worlds);
        }

        private static RBUWorldTypeData W(string defName, string label, RBUWorldKind kind, int tier,
            bool habitable, string biome, int minOffset, int maxOffset, int rainShift = 0)
        {
            RBUWorldTypeData data = new RBUWorldTypeData
            {
                DefName = defName,
                Label = label,
                WorldKind = kind,
                Tier = tier,
                Habitable = habitable,
                TemperatureOffsetMin = minOffset,
                TemperatureOffsetMax = maxOffset,
                RainfallShift = rainShift
            };
            data.AllowedBiomes.Add(new RBUWeightedDef(biome, 1f));
            data.RequiredPlanetLayers.Add("Surface");
            data.RequiredPlanetLayers.Add("RBU_Atmosphere");
            data.RequiredPlanetLayers.Add("Orbit");
            return data;
        }

        private static RBUStarTypeData S(string defName, string label, float weight,
            int temp, int rain, float pollution, float glow, bool dark, string tinyIconPath = null)
        {
            return new RBUStarTypeData
            {
                DefName = defName,
                Label = label,
                SelectionWeight = weight,
                IconR = 1f,
                IconG = 1f,
                IconB = 1f,
                IconA = 1f,
                TinyIconPath = tinyIconPath,
                TemperatureShift = temp,
                RainfallShift = rain,
                Pollution = pollution,
                LightGlow = glow,
                Dark = dark
            };
        }

        private static void AddWorlds(RBUStarTypeData star, string[] entries)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                string[] parts = entries[i].Split(':');
                float weight = parts.Length > 1 ? float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) : 1f;
                star.AllowedWorldTypes.Add(new RBUWeightedDef(parts[0], weight));
            }
        }
    }
}
