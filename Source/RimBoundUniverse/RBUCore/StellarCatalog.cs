using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml.Linq;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Pure-data star system / planet catalog derived deterministically from the
    /// universe seed plus coordinates. No game-runtime types are used here so the
    /// derivation can be verified in a headless test harness.
    ///
    /// Design (docs 3.2 / 3.6):
    /// - systemId = Hash64(universeSeed, x, y); planetSeed = Hash64(systemId, index)
    /// - planet profile (biome preference, temperature offset, size, moons) is
    ///   a pure function of planetSeed so a given coordinate is stable forever.
    /// - the native World generation only happens on first visit; the profile is
    ///   persisted into &lt;planetId&gt;.world and never recomputed afterwards.
    ///
    /// v3.2 adds the summary-only fields used by the new Create World page.
    /// v3.5 fixes planet size: coverage is always 1f (full sphere), and physical
    /// size is carried by radius + subdivisions instead. Terrain variety is
    /// carried by a deterministic sea-level shift and regional noise amplitude.
    /// </summary>
    public sealed class PlanetProfile
    {
        public string PlanetId;
        public int Index;
        public int SystemX;
        public int SystemY;
        public string SeedString;
        public string BiomePreference;
        public int TemperatureOffset;
        /// <summary>Always 1f in v3.5; kept for backward compatibility with older catalogs.</summary>
        public float PlanetCoverage;
        /// <summary>Physical layer radius; the real "planet size" knob.</summary>
        public float PlanetRadius;
        /// <summary>Icosahedron subdivisions; controls tile count/detail.</summary>
        public int PlanetSubdivisions;
        public string PlanetSizeClass;
        public int MoonCount;
        public string PlanetClass;

        // --- v3.9 typed worlds --------------------------------------------------------
        /// <summary>Resolved RBU_StarTypeDef defName; empty for legacy/procedural worlds.</summary>
        public string StarTypeDefName;
        /// <summary>Resolved RBU_WorldTypeDef defName; empty for procedural worlds.</summary>
        public string WorldTypeDefName;

        // --- v3.5 terrain variety -----------------------------------------------------
        /// <summary>Constant elevation offset (metres); negative = more ocean.</summary>
        public float SeaLevelShift;
        /// <summary>Amplitude of low-frequency regional elevation noise (metres).</summary>
        public float TerrainVariation;
        /// <summary>Seed for the regional terrain noise.</summary>
        public int TerrainSeed;

        // --- v3.2 summary-only fields -------------------------------------------------
        public string SystemName;
        public string DisplayName;
        /// <summary>0..6, matches OverallRainfall ordinals.</summary>
        public int Rainfall;
        /// <summary>0..6, matches OverallTemperature ordinals.</summary>
        public int TemperatureSetting;
        /// <summary>0..6, matches OverallPopulation ordinals.</summary>
        public int Population;
        /// <summary>0..6, matches LandmarkDensity ordinals.</summary>
        public int LandmarkDensity;
        /// <summary>0..1.</summary>
        public float Pollution;
        /// <summary>One of 200, 225, 250, 275, 300, 325 (vanilla map sizes).</summary>
        public int MapSize;
        /// <summary>Human-readable biome distribution, e.g. "Temperate forest 55%, Desert 30%, ...".</summary>
        public string BiomeDistribution;
        /// <summary>
        /// v7.3: percent (0..100) of the primary biome in the generated
        /// distribution. Generation reads this number directly; BiomeDistribution
        /// is display-only. -1 = legacy profile without the field.
        /// </summary>
        public int PrimaryBiomePercent = -1;

        public XElement ToXml()
        {
            return new XElement("profile",
                new XAttribute("id", PlanetId ?? string.Empty),
                new XAttribute("index", Index),
                new XAttribute("systemX", SystemX),
                new XAttribute("systemY", SystemY),
                new XAttribute("seedString", SeedString ?? string.Empty),
                new XAttribute("biome", BiomePreference ?? string.Empty),
                new XAttribute("tempOffset", TemperatureOffset),
                new XAttribute("coverage", PlanetCoverage.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("radius", PlanetRadius.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("subdivisions", PlanetSubdivisions),
                new XAttribute("sizeClass", PlanetSizeClass ?? string.Empty),
                new XAttribute("seaLevel", SeaLevelShift.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("terrainAmp", TerrainVariation.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("terrainSeed", TerrainSeed),
                new XAttribute("moons", MoonCount),
                new XAttribute("class", PlanetClass ?? string.Empty),
                new XAttribute("starTypeDef", StarTypeDefName ?? string.Empty),
                new XAttribute("worldTypeDef", WorldTypeDefName ?? string.Empty),
                new XAttribute("systemName", SystemName ?? string.Empty),
                new XAttribute("displayName", DisplayName ?? string.Empty),
                new XAttribute("rainfall", Rainfall),
                new XAttribute("tempSetting", TemperatureSetting),
                new XAttribute("population", Population),
                new XAttribute("landmarks", LandmarkDensity),
                new XAttribute("pollution", Pollution.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("mapSize", MapSize),
                new XAttribute("biomeDist", BiomeDistribution ?? string.Empty),
                new XAttribute("primaryBiomePct", PrimaryBiomePercent));
        }

        public static PlanetProfile FromXml(XElement element)
        {
            if (element == null) return null;
            PlanetProfile p = new PlanetProfile
            {
                PlanetId = (string)element.Attribute("id"),
                SeedString = (string)element.Attribute("seedString") ?? string.Empty,
                BiomePreference = (string)element.Attribute("biome") ?? string.Empty,
                PlanetClass = (string)element.Attribute("class") ?? string.Empty,
                PlanetSizeClass = (string)element.Attribute("sizeClass") ?? string.Empty,
                StarTypeDefName = (string)element.Attribute("starTypeDef") ?? string.Empty,
                WorldTypeDefName = (string)element.Attribute("worldTypeDef") ?? string.Empty,
                SystemName = (string)element.Attribute("systemName") ?? string.Empty,
                DisplayName = (string)element.Attribute("displayName") ?? string.Empty,
                BiomeDistribution = (string)element.Attribute("biomeDist") ?? string.Empty
            };
            int i;
            if (int.TryParse((string)element.Attribute("index"), out i)) p.Index = i;
            if (int.TryParse((string)element.Attribute("systemX"), out i)) p.SystemX = i;
            if (int.TryParse((string)element.Attribute("systemY"), out i)) p.SystemY = i;
            if (int.TryParse((string)element.Attribute("tempOffset"), out i)) p.TemperatureOffset = i;
            if (int.TryParse((string)element.Attribute("moons"), out i)) p.MoonCount = i;
            if (int.TryParse((string)element.Attribute("rainfall"), out i)) p.Rainfall = i;
            if (int.TryParse((string)element.Attribute("tempSetting"), out i)) p.TemperatureSetting = i;
            if (int.TryParse((string)element.Attribute("population"), out i)) p.Population = i;
            if (int.TryParse((string)element.Attribute("landmarks"), out i)) p.LandmarkDensity = i;
            if (int.TryParse((string)element.Attribute("mapSize"), out i)) p.MapSize = i;
            if (int.TryParse((string)element.Attribute("subdivisions"), out i)) p.PlanetSubdivisions = i;
            if (int.TryParse((string)element.Attribute("terrainSeed"), out i)) p.TerrainSeed = i;
            if (int.TryParse((string)element.Attribute("primaryBiomePct"), out i)) p.PrimaryBiomePercent = i;
            float f;
            if (float.TryParse((string)element.Attribute("coverage"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) p.PlanetCoverage = f;
            else p.PlanetCoverage = 1f;
            // Old catalogs predate radius/subdivisions. Use the fixed legacy
            // derivation so a settings change can never resize an old planet.
            PlanetSize fallback = PlanetSizeRules.Legacy(p.PlanetId);
            if (float.TryParse((string)element.Attribute("radius"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) p.PlanetRadius = f;
            else p.PlanetRadius = fallback.Radius;
            if (float.TryParse((string)element.Attribute("seaLevel"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) p.SeaLevelShift = f;
            if (float.TryParse((string)element.Attribute("terrainAmp"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) p.TerrainVariation = f;
            if (float.TryParse((string)element.Attribute("pollution"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) p.Pollution = f;
            if (p.PlanetSubdivisions <= 0) p.PlanetSubdivisions = fallback.Subdivisions;
            if (string.IsNullOrEmpty(p.PlanetSizeClass)) p.PlanetSizeClass = fallback.Label;
            return p;
        }

        /// <summary>Fill an existing PlanetDocument profile if it has not been generated yet.</summary>
        public void ApplyTo(PlanetDocument document)
        {
            if (document == null) return;
            if (string.IsNullOrEmpty(document.SeedString)) document.SeedString = SeedString;
            if (string.IsNullOrEmpty(document.BiomePreference) || document.BiomePreference == "TemperateForest" && BiomePreference != "TemperateForest")
                document.BiomePreference = BiomePreference;
            document.TemperatureOffset = TemperatureOffset;
            // v3.5: coverage is no longer the size knob. Full sphere always.
            document.PlanetCoverage = 1f;
            document.PlanetRadius = PlanetRadius;
            document.PlanetSubdivisions = PlanetSubdivisions;
            document.PlanetSizeClass = PlanetSizeClass;
            document.SeaLevelShift = SeaLevelShift;
            document.TerrainVariation = TerrainVariation;
            document.TerrainSeed = TerrainSeed;
            document.MoonCount = MoonCount;
            document.PlanetClass = PlanetClass;
            // v3.2 summary fields.
            if (string.IsNullOrEmpty(document.SystemName)) document.SystemName = SystemName;
            if (string.IsNullOrEmpty(document.DisplayName)) document.DisplayName = DisplayName;
            document.Rainfall = Rainfall;
            document.TemperatureSetting = TemperatureSetting;
            document.Population = Population;
            document.LandmarkDensity = LandmarkDensity;
            document.Pollution = Pollution;
            document.MapSize = MapSize;
            if (string.IsNullOrEmpty(document.BiomeDistribution)) document.BiomeDistribution = BiomeDistribution;
            if (PrimaryBiomePercent >= 0) document.PrimaryBiomePercent = PrimaryBiomePercent;
            document.StarTypeDefName = StarTypeDefName;
            document.WorldTypeDefName = WorldTypeDefName;
        }
    }

    /// <summary>Pure derivation helpers. Kept separate from IO so tests can call them directly.</summary>
    public static class StellarCatalog
    {
        private static readonly string[] BiomePool =
        {
            "TemperateForest", "Desert", "Tundra", "TropicalRainforest", "BorealForest",
            "AridShrubland", "ColdBog", "TemperateSwamp", "Ocean", "SeaIce"
        };

        private static readonly string[] ClassPool =
        {
            "Terrestrial", "Terrestrial", "Arid", "Frozen", "Jungle", "Oceanic", "Barren"
        };

        private static readonly string[] BiomeLabels =
        {
            "Temperate forest", "Desert", "Tundra", "Tropical rainforest", "Boreal forest",
            "Arid shrubland", "Cold bog", "Temperate swamp", "Ocean", "Sea ice"
        };

        private static readonly int[] MapSizes = { 200, 225, 250, 275, 300, 325 };

        /// <summary>
        /// v3.6: size tiers live in PlanetSizeRules so the policy is configurable
        /// in ModSettings and verifiable in the headless harness.
        /// </summary>
        public static PlanetProfile DerivePlanet(string universeId, string systemId, int planetIndex,
            int systemX = 0, int systemY = 0, bool legacySize = false)
        {
            ulong seed = UniverseIds.PlanetSeed(systemId, planetIndex);
            string id = UniverseIds.PlanetId(systemId, planetIndex);
            int biomeIndex = (int)(seed % (ulong)BiomePool.Length);
            int classIndex = (int)((seed >> 8) % (ulong)ClassPool.Length);
            string systemName = RBUNames.SystemName(systemId);
            string displayName = RBUNames.PlanetName(systemName, planetIndex);

            // Two families: "normal" worlds near +/-20C offset, and extreme worlds
            // with a much wider offset (docs 3.6 Starbound-style climate variety).
            bool extreme = ((seed >> 16) & 1UL) != 0UL;
            int offset = extreme ? (int)(seed % 71UL) - 35 : (int)(seed % 21UL) - 10;

            PlanetSize size = legacySize ? PlanetSizeRules.Legacy(id) : PlanetSizeRules.Pick(id);
            ulong terrainHash = UniverseIds.Hash64("RBU:TERRAIN:" + id);

            PlanetProfile profile = new PlanetProfile
            {
                PlanetId = id,
                Index = planetIndex,
                SystemX = systemX,
                SystemY = systemY,
                SeedString = UniverseIds.WorldSeedString(seed),
                BiomePreference = BiomePool[biomeIndex],
                TemperatureOffset = offset,
                PlanetCoverage = 1f,
                PlanetRadius = size.Radius,
                PlanetSubdivisions = size.Subdivisions,
                PlanetSizeClass = size.Label,
                SeaLevelShift = -650f + ((seed >> 56) & 0xFFUL) / 255f * 950f,
                TerrainVariation = 120f + ((seed >> 48) & 0xFFUL) / 255f * 280f,
                TerrainSeed = (int)(terrainHash & 0x7FFFFFFFUL),
                MoonCount = UniverseIds.MoonCount(seed),
                PlanetClass = ClassPool[classIndex],
                SystemName = systemName,
                DisplayName = displayName,
                Rainfall = (int)((seed >> 20) % 7UL),
                TemperatureSetting = DeriveTemperatureSetting(offset),
                Population = (int)((seed >> 28) % 7UL),
                LandmarkDensity = (int)((seed >> 32) % 7UL),
                Pollution = ((seed >> 44) & 0xFFUL) / 255f,
                MapSize = MapSizes[(int)((seed >> 52) % (ulong)MapSizes.Length)]
            };
            // v5.0: distribution is derived AFTER ApplyTypes so it reflects the
            // world type's final biome preference and allowed list.
            ApplyTypes(profile, systemId, planetIndex, seed, biomeIndex, RBUWorldKind.Planet);
            int primaryPercent;
            profile.BiomeDistribution = DeriveBiomeDistribution(seed, profile.BiomePreference,
                profile.WorldTypeDefName, profile.PlanetId, out primaryPercent);
            profile.PrimaryBiomePercent = primaryPercent;
            return profile;
        }

        /// <summary>
        /// v3.8: deterministic moon catalog entry. The moon seed is derived from
        /// the parent planet's seed, so the same universe coordinate always
        /// produces the same moon size, habitability and terrain profile.
        /// </summary>
        public static MoonProfile DeriveMoon(string universeId, string systemId, int planetIndex,
            int moonIndex, int systemX = 0, int systemY = 0)
        {
            ulong planetSeed = UniverseIds.PlanetSeed(systemId, planetIndex);
            ulong moonSeed = UniverseIds.MoonSeed(planetSeed, moonIndex);
            string moonId = UniverseIds.MoonId(planetSeed, moonIndex);
            PlanetSize size = MoonSizeRules.Pick(moonId);
            // v7.43: habitability no longer comes from the size label. It used to
            // be "Small Moon = always vacuum, Medium = 34%, Large = 67%", which
            // broke as soon as size labels became arbitrary XML data. It is now an
            // independent deterministic roll on the moon id, keeping the same 40%
            // overall rate the old 3:4:3 tiers produced (0*3/10 + 0.34*4/10 +
            // 0.67*3/10 = 0.337), rounded to 34%. ApplyMoonTypes still has the
            // final say: a moon only counts as habitable if the world type it rolls
            // agrees, so this is an input, not the verdict.
            bool habitable = (UniverseIds.Hash64("RBU:MOON:HAB:" + moonId) % 100UL) < 34UL;
            ulong terrainHash = UniverseIds.Hash64("RBU:MOONTERRAIN:" + moonId);
            string systemName = RBUNames.SystemName(systemId);

            MoonProfile moon = new MoonProfile
            {
                MoonId = moonId,
                ParentPlanetId = UniverseIds.PlanetId(systemId, planetIndex),
                SystemId = systemId,
                Index = moonIndex,
                SystemX = systemX,
                SystemY = systemY,
                SeedString = UniverseIds.WorldSeedString(moonSeed),
                SizeClass = size.Label,
                Radius = size.Radius,
                Subdivisions = size.Subdivisions,
                Habitable = habitable,
                BiomePreference = habitable ? BiomePool[(int)(moonSeed % (ulong)BiomePool.Length)] : MoonSizeRules.VacuumBiome,
                TemperatureOffset = habitable ? (int)(moonSeed % 21UL) - 10 : 0,
                SeaLevelShift = habitable ? -400f + ((moonSeed >> 40) & 0xFFUL) / 255f * 700f : -1000f,
                TerrainVariation = habitable ? 80f + ((moonSeed >> 48) & 0xFFUL) / 255f * 180f : 0f,
                TerrainSeed = (int)(terrainHash & 0x7FFFFFFFUL),
                DisplayName = RBUNames.MoonName(systemName, planetIndex, moonIndex),
                PlanetClass = habitable ? "Habitable moon" : "Vacuum moon"
            };
            ApplyMoonTypes(moon, systemId, planetIndex, moonIndex, moonSeed, habitable);
            return moon;
        }

        internal static PlanetSize DeriveSize(string planetId)
        {
            return PlanetSizeRules.Pick(planetId);
        }

        /// <summary>v3.9: expose the legacy biome pool to the pure-data type resolver.</summary>
        public static string FallbackBiome(int index)
        {
            if (BiomePool == null || BiomePool.Length == 0) return "TemperateForest";
            int i = index % BiomePool.Length;
            if (i < 0) i += BiomePool.Length;
            return BiomePool[i];
        }

        private static void ApplyTypes(PlanetProfile profile, string systemId, int index, ulong seed,
            int fallbackBiome, RBUWorldKind kind)
        {
            RBUStarTypeData star = RBUTypeCatalog.PickStar(systemId);
            RBUWorldTypeData world = RBUTypeCatalog.PickWorld(systemId, index, star, kind);
            profile.StarTypeDefName = star != null ? star.DefName : string.Empty;
            profile.WorldTypeDefName = world != null ? world.DefName : string.Empty;

            if (star != null)
            {
                profile.Rainfall = RBUTypeCatalog.Clamp(profile.Rainfall + star.RainfallShift, 0, 6);
                profile.Pollution = RBUTypeCatalog.Clamp01(star.Pollution +
                    ((seed >> 56) & 0xFFUL) / 255f * 0.04f);
            }
            if (world != null)
            {
                profile.Rainfall = RBUTypeCatalog.Clamp(profile.Rainfall + world.RainfallShift, 0, 6);
                int range = Math.Max(0, world.TemperatureOffsetMax - world.TemperatureOffsetMin);
                profile.TemperatureOffset = world.TemperatureOffsetMin + (int)(seed % (ulong)(range + 1));
                // v6.4: overallTemperature is a REMAP of the whole climate curve,
                // not an offset (OverallTemperatureUtility.GetTemperatureCurve,
                // "Normal" returns null = identity). DerivePlanet picked the ordinal
                // from a random -35..35 offset, then this branch replaced that offset
                // with the WorldType's own range without touching the ordinal - so a
                // -25C world could carry a "warm" curve and a +35C volcanic world a
                // "very cold" one. The result was a warped temperature gradient: the
                // latitude bands vanilla keeps apart ended up compressed, stretched
                // or shifted into each other. Keep the curve at identity and let
                // TemperatureOffset (a plain add) express the climate - the same
                // policy moons already use (3 + star shift).
                int starShift = star != null ? star.TemperatureShift : 0;
                profile.TemperatureSetting = RBUTypeCatalog.Clamp(3 + starShift, 0, 6);
                profile.BiomePreference = RBUTypeCatalog.PickBiome(world, profile.PlanetId, fallbackBiome);
                if (!string.IsNullOrEmpty(world.Label)) profile.PlanetClass = world.Label;
            }
        }

        private static void ApplyMoonTypes(MoonProfile moon, string systemId, int planetIndex, int moonIndex,
            ulong seed, bool habitable)
        {
            RBUStarTypeData star = RBUTypeCatalog.PickStar(systemId);
            RBUWorldTypeData world = RBUTypeCatalog.PickWorld(systemId, planetIndex * 16 + moonIndex, star, RBUWorldKind.Moon);
            // v6.27: a missed fixedMoonChance roll (or a habitability mismatch)
            // must stay procedural/undefined. Do not force RBU_Moon_Vacuum or
            // RBU_Moon_Temperate here, or the 25% vanilla slice disappears.
            if (world != null && world.Habitable != habitable) world = null;

            moon.StarTypeDefName = star != null ? star.DefName : string.Empty;
            moon.WorldTypeDefName = world != null ? world.DefName : string.Empty;
            if (star != null)
            {
                moon.Rainfall = RBUTypeCatalog.Clamp(3 + star.RainfallShift, 0, 6);
                moon.TemperatureSetting = RBUTypeCatalog.Clamp(3 + star.TemperatureShift, 0, 6);
                moon.Pollution = RBUTypeCatalog.Clamp01(star.Pollution +
                    ((seed >> 56) & 0xFFUL) / 255f * 0.04f);
            }
            if (world != null)
            {
                int range = Math.Max(0, world.TemperatureOffsetMax - world.TemperatureOffsetMin);
                if (habitable) moon.TemperatureOffset = world.TemperatureOffsetMin + (int)(seed % (ulong)(range + 1));
                moon.BiomePreference = RBUTypeCatalog.PickBiome(world, moon.MoonId, (int)(seed % (ulong)BiomePool.Length));
            }
            if (!habitable)
            {
                bool allowed = false;
                List<RBUWeightedDef> surfacePool = RBUTypeCatalog.AllowedBiomesForLayer(world, "Surface");
                if (surfacePool != null)
                {
                    for (int i = 0; i < surfacePool.Count; i++)
                    {
                        if (string.Equals(surfacePool[i].DefName, moon.BiomePreference, StringComparison.Ordinal))
                        {
                            allowed = true;
                            break;
                        }
                    }
                }
                if (!allowed) moon.BiomePreference = MoonSizeRules.VacuumBiome;
            }
        }

        private static int DeriveTemperatureSetting(int offset)
        {
            if (offset <= -25) return 0;
            if (offset <= -15) return 1;
            if (offset <= -5) return 2;
            if (offset < 5) return 3;
            if (offset < 15) return 4;
            if (offset < 25) return 5;
            return 6;
        }

        /// <summary>Headless verification hook: exposes the distribution text
        /// for a given world type without constructing a full profile.</summary>
        public static string PublicBiomeDistributionForTest(ulong seed, RBUWorldTypeData world)
        {
            List<RBUWeightedDef> surfacePool = RBUTypeCatalog.AllowedBiomesForLayer(world, "Surface");
            string primary = surfacePool != null && surfacePool.Count > 0
                ? surfacePool[0].DefName : FallbackBiome(0);
            return DeriveBiomeDistribution(seed, primary, world != null ? world.DefName : null, "TEST");
        }

        /// <summary>
        /// v5.0: build the displayed distribution from the SAME source that
        /// governs real generation: the active WorldType's allowedBiomes and
        /// the profile's final BiomePreference. No global biome pool is used,
        /// so the text can never name a biome the world type forbids.
        /// </summary>
        private static string DeriveBiomeDistribution(ulong seed, string preference,
            string worldTypeDefName, string ownerId)
        {
            int ignored;
            return DeriveBiomeDistribution(seed, preference, worldTypeDefName, ownerId, out ignored);
        }

        /// <summary>
        /// v7.3: also returns the primary biome's percentage so generation reads
        /// a number instead of parsing the display string.
        /// </summary>
        private static string DeriveBiomeDistribution(ulong seed, string preference,
            string worldTypeDefName, string ownerId, out int primaryPercent)
        {
            primaryPercent = -1;
            RBUWorldTypeData world = RBUTypeCatalog.ResolveWorld(worldTypeDefName);
            string primary = !string.IsNullOrEmpty(preference) ? preference : FallbackBiome(0);

            List<RBUWeightedDef> pool = RBUTypeCatalog.AllowedBiomesForLayer(world, "Surface");
            if (world == null || pool == null || pool.Count == 0)
            {
                primaryPercent = 100;
                return primary + " 100%";
            }

            // Gather allowed, positive-weight entries; banned ones are excluded.
            List<RBUWeightedDef> allowed = new List<RBUWeightedDef>();
            string scope = "BIOME:" + (world.DefName ?? string.Empty) + ":Surface";
            for (int i = 0; i < pool.Count; i++)
            {
                RBUWeightedDef entry = pool[i];
                if (entry == null || string.IsNullOrEmpty(entry.DefName) || !entry.CanHaveWeight) continue;
                if (world.BannedBiomes.Contains(entry.DefName)) continue;
                allowed.Add(entry);
            }
            if (allowed.Count == 0)
            {
                primaryPercent = 100;
                return primary + " 100%";
            }

            // Ensure the preference is represented (it is always picked from
            // this list, but defensive for legacy/custom defs).
            bool hasPrimary = false;
            for (int i = 0; i < allowed.Count; i++)
                if (string.Equals(allowed[i].DefName, primary, StringComparison.Ordinal)) { hasPrimary = true; break; }
            if (!hasPrimary) allowed.Add(new RBUWeightedDef(primary, 1f));

            // v6.9: use the SAME per-planet roll as PickBiome so the displayed
            // percentages describe the biome actually chosen for this world.
            List<float> weights = new List<float>(allowed.Count);
            float total = 0f;
            for (int i = 0; i < allowed.Count; i++)
            {
                float w = RBUTypeCatalog.WeightFor(allowed[i], ownerId, scope);
                weights.Add(w);
                total += w;
            }
            if (total <= 0f)
            {
                primaryPercent = 100;
                return primary + " 100%";
            }
            int[] percents = new int[allowed.Count];
            int assigned = 0;
            for (int i = 0; i < allowed.Count; i++)
            {
                percents[i] = (int)Math.Round(weights[i] / total * 100f, MidpointRounding.AwayFromZero);
                assigned += percents[i];
            }
            // Correct rounding drift on the primary entry.
            int primaryIndex = 0;
            for (int i = 0; i < allowed.Count; i++)
                if (string.Equals(allowed[i].DefName, primary, StringComparison.Ordinal)) { primaryIndex = i; break; }
            percents[primaryIndex] += 100 - assigned;
            primaryPercent = percents[primaryIndex];

            // Skip zero-percent entries to keep the text concise.
            List<string> parts = new List<string>();
            for (int i = 0; i < allowed.Count; i++)
                if (percents[i] > 0) parts.Add(allowed[i].DefName + " " + percents[i] + "%");
            return string.Join(", ", parts);
        }
    }
}
