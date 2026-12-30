using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using RimBoundUniverse.RBUFaction;

namespace RimBoundUniverse.RBUCore
{
    public sealed class UniverseDocument
    {
        public const int CurrentSchemaVersion = 2;

        public string Id;
        public int Schema = 1;
        public ulong Seed;
        public long Revision;
        public string OwnerSaveId;
        public string DefFingerprint;
        public string CreatedUtc;
        public string SeedText;
        public int CoordinateLimit = UniverseSettings.LegacyDefaultCoordinateLimit;
        public float StarDensity = UniverseSettings.LegacyDefaultStarDensity;
        public int MapScale = UniverseSettings.LegacyMapScale;
        public readonly List<string> FactionDefNames = new List<string>();
        public readonly List<UniverseFactionRecord> FactionRecords = new List<UniverseFactionRecord>();
        public string PlayerFactionGuid;
        public bool IdeologyLocked;
        public bool ClassicIdeology;
        public readonly List<string> FinishedResearch = new List<string>();
        public string CurrentResearchDef;
        public float CurrentResearchProgress;
        public readonly List<ResearchTechprintRecord> Techprints = new List<ResearchTechprintRecord>();
        public readonly List<HistoryStatRecord> HistoryStats = new List<HistoryStatRecord>();
        public bool GravEngineInspected;

        public readonly List<RelationRecord> GlobalRelations = new List<RelationRecord>();
        public readonly HashSet<string> KnownSystems = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> VisitedPlanets = new HashSet<string>(StringComparer.Ordinal);

        public XElement ToXml()
        {
            XElement root = new XElement("universe",
                new XAttribute("id", Id ?? string.Empty),
                new XAttribute("seed", Seed.ToString("x16")),
                new XAttribute("revision", Revision.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("ownerSaveId", OwnerSaveId ?? string.Empty),
                new XAttribute("defFingerprint", DefFingerprint ?? string.Empty),
                new XAttribute("createdUtc", CreatedUtc ?? string.Empty),
                new XAttribute("seedText", SeedText ?? string.Empty),
                new XAttribute("coordinateLimit", CoordinateLimit.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("starDensity", StarDensity.ToString("0.#####", CultureInfo.InvariantCulture)),
                new XAttribute("mapScale", MapScale.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("schema", CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("ideologyLocked", IdeologyLocked ? "true" : "false"),
                new XAttribute("classicIdeology", ClassicIdeology ? "true" : "false"));

            XElement factions = new XElement("factions", new XAttribute("scope", "universe"));
            HashSet<string> recordedDefs = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < FactionRecords.Count; i++)
            {
                UniverseFactionRecord record = FactionRecords[i];
                if (record == null || string.IsNullOrEmpty(record.DefName)) continue;
                factions.Add(record.ToXml());
                recordedDefs.Add(record.DefName);
            }
            for (int i = 0; i < FactionDefNames.Count; i++)
            {
                string defName = FactionDefNames[i];
                if (string.IsNullOrEmpty(defName) || recordedDefs.Contains(defName)) continue;
                factions.Add(new XElement("faction", new XAttribute("defName", defName)));
            }
            if (!string.IsNullOrEmpty(PlayerFactionGuid))
                factions.Add(new XAttribute("player", PlayerFactionGuid));
            root.Add(factions);

            XElement research = new XElement("research",
                new XAttribute("current", CurrentResearchDef ?? string.Empty),
                new XAttribute("progress", CurrentResearchProgress.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("gravEngineInspected", GravEngineInspected));
            XElement finished = new XElement("finished");
            for (int i = 0; i < FinishedResearch.Count; i++)
                finished.Add(new XElement("li", FinishedResearch[i]));
            research.Add(finished);
            XElement techprints = new XElement("techprints");
            for (int i = 0; i < Techprints.Count; i++)
                if (Techprints[i] != null) techprints.Add(Techprints[i].ToXml());
            research.Add(techprints);
            root.Add(research);

            XElement history = new XElement("history");
            for (int i = 0; i < HistoryStats.Count; i++)
                if (HistoryStats[i] != null) history.Add(HistoryStats[i].ToXml());
            root.Add(history);

            XElement relations = new XElement("relations", new XAttribute("scope", "global"));
            for (int i = 0; i < GlobalRelations.Count; i++) relations.Add(GlobalRelations[i].ToXml());
            root.Add(relations);

            XElement systems = new XElement("systems");
            foreach (string id in KnownSystems) systems.Add(new XElement("system", new XAttribute("id", id)));
            root.Add(systems);

            XElement visits = new XElement("visits");
            foreach (string id in VisitedPlanets) visits.Add(new XElement("planet", new XAttribute("id", id)));
            root.Add(visits);

            return root;
        }

        public static UniverseDocument FromXml(XDocument document)
        {
            if (document == null || document.Root == null || document.Root.Name != "universe") return null;
            XElement root = document.Root;
            UniverseDocument result = new UniverseDocument
            {
                Id = (string)root.Attribute("id"),
                Revision = ParseLong((string)root.Attribute("revision")),
                OwnerSaveId = (string)root.Attribute("ownerSaveId") ?? string.Empty,
                DefFingerprint = (string)root.Attribute("defFingerprint") ?? string.Empty,
                CreatedUtc = (string)root.Attribute("createdUtc") ?? string.Empty,
                SeedText = (string)root.Attribute("seedText") ?? string.Empty,
                IdeologyLocked = string.Equals((string)root.Attribute("ideologyLocked"), "true", StringComparison.OrdinalIgnoreCase),
                ClassicIdeology = string.Equals((string)root.Attribute("classicIdeology"), "true", StringComparison.OrdinalIgnoreCase)
            };
            int schema;
            if (int.TryParse((string)root.Attribute("schema"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out schema)) result.Schema = schema;
            if (result.Schema > CurrentSchemaVersion)
            {
                RBULog.Warning("[RBU] Universe " + result.Id + " uses schema " + result.Schema +
                               " but this build understands " + CurrentSchemaVersion + "; unknown fields are ignored.");
            }
            ulong seed;
            if (!ulong.TryParse((string)root.Attribute("seed"), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out seed)) seed = 0UL;
            result.Seed = seed;
            int limit;
            if (int.TryParse((string)root.Attribute("coordinateLimit"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out limit) &&
                limit >= UniverseSettings.LegacyMinCoordinateLimit && limit <= UniverseSettings.MaxCoordinateLimit)
                result.CoordinateLimit = limit;
            float density;
            if (float.TryParse((string)root.Attribute("starDensity"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out density) &&
                density >= UniverseSettings.MinStarDensity && density <= UniverseSettings.LegacyMaxStarDensity)
                result.StarDensity = density;
            int mapScale;
            if (int.TryParse((string)root.Attribute("mapScale"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out mapScale) &&
                UniverseSettings.IsValidMapScale(mapScale))
                result.MapScale = mapScale;

            XElement factionElem = root.Element("factions");
            if (factionElem != null)
            {
                result.PlayerFactionGuid = (string)factionElem.Attribute("player");
                HashSet<string> seenDefs = new HashSet<string>(StringComparer.Ordinal);
                foreach (XElement element in factionElem.Elements("faction"))
                {
                    string defName = (string)element.Attribute("defName");
                    if (string.IsNullOrEmpty(defName)) continue;
                    if (seenDefs.Add(defName)) result.FactionDefNames.Add(defName);
                    // Instance records carry a guid; bare legacy entries do not.
                    if (!string.IsNullOrEmpty((string)element.Attribute("guid")))
                    {
                        UniverseFactionRecord record = UniverseFactionRecord.FromXml(element);
                        if (record != null) result.FactionRecords.Add(record);
                    }
                }
            }

            XElement research = root.Element("research");
            if (research != null)
            {
                result.CurrentResearchDef = (string)research.Attribute("current");
                float progress;
                if (float.TryParse((string)research.Attribute("progress"), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out progress))
                    result.CurrentResearchProgress = progress;
                bool inspected;
                if (bool.TryParse((string)research.Attribute("gravEngineInspected"), out inspected))
                    result.GravEngineInspected = inspected;
                XElement finished = research.Element("finished");
                if (finished != null)
                    foreach (XElement li in finished.Elements("li"))
                    {
                        string defName = (string)li;
                        if (!string.IsNullOrEmpty(defName)) result.FinishedResearch.Add(defName);
                    }
                XElement techprints = research.Element("techprints");
                if (techprints != null)
                    foreach (XElement element in techprints.Elements("techprint"))
                    {
                        ResearchTechprintRecord record = ResearchTechprintRecord.FromXml(element);
                        if (record != null) result.Techprints.Add(record);
                    }
            }

            XElement history = root.Element("history");
            if (history != null)
                foreach (XElement element in history.Elements("stat"))
                {
                    HistoryStatRecord record = HistoryStatRecord.FromXml(element);
                    if (record != null) result.HistoryStats.Add(record);
                }

            XElement relations = root.Element("relations");
            if (relations != null)
            {
                foreach (XElement element in relations.Elements("relation"))
                {
                    RelationRecord record = RelationRecord.FromXml(element);
                    if (record != null) result.GlobalRelations.Add(record);
                }
            }
            XElement systems = root.Element("systems");
            if (systems != null)
            {
                foreach (XElement element in systems.Elements("system"))
                {
                    string id = (string)element.Attribute("id");
                    if (!string.IsNullOrEmpty(id)) result.KnownSystems.Add(id);
                }
            }
            XElement visits = root.Element("visits");
            if (visits != null)
            {
                foreach (XElement element in visits.Elements("planet"))
                {
                    string id = (string)element.Attribute("id");
                    if (!string.IsNullOrEmpty(id)) result.VisitedPlanets.Add(id);
                }
            }
            return result;
        }

        private static long ParseLong(string text)
        {
            long value;
            return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : 0L;
        }
    }

    /// <summary>In-memory representation of &lt;systemId&gt;.system.</summary>
    public sealed class SystemDocument
    {
        public string Id;
        public int X;
        public int Y;
        public string StarType = "G";
        /// <summary>Random but stable display name (v3.2).</summary>
        public string Name;
        public readonly List<string> PlanetIds = new List<string>();
        public readonly List<string> PlanetNames = new List<string>();

        public XElement ToXml()
        {
            XElement root = new XElement("system",
                new XAttribute("id", Id ?? string.Empty),
                new XAttribute("x", X.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("y", Y.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("starType", StarType ?? "G"),
                new XAttribute("name", Name ?? string.Empty));
            XElement planets = new XElement("planets");
            for (int i = 0; i < PlanetIds.Count; i++)
            {
                string name = i < PlanetNames.Count ? PlanetNames[i] : string.Empty;
                planets.Add(new XElement("planet", new XAttribute("id", PlanetIds[i]),
                    new XAttribute("index", i.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("name", name ?? string.Empty)));
            }
            root.Add(planets);
            return root;
        }

        public static SystemDocument FromXml(XDocument document)
        {
            if (document == null || document.Root == null || document.Root.Name != "system") return null;
            XElement root = document.Root;
            SystemDocument result = new SystemDocument
            {
                Id = (string)root.Attribute("id"),
                StarType = (string)root.Attribute("starType") ?? "G",
                Name = (string)root.Attribute("name") ?? string.Empty
            };
            int value;
            if (int.TryParse((string)root.Attribute("x"), out value)) result.X = value;
            if (int.TryParse((string)root.Attribute("y"), out value)) result.Y = value;
            XElement planets = root.Element("planets");
            if (planets != null)
            {
                foreach (XElement element in planets.Elements("planet"))
                {
                    string id = (string)element.Attribute("id");
                    if (!string.IsNullOrEmpty(id))
                    {
                        result.PlanetIds.Add(id);
                        result.PlanetNames.Add((string)element.Attribute("name") ?? string.Empty);
                    }
                }
            }
            if (string.IsNullOrEmpty(result.Name)) result.Name = RBUNames.SystemName(result.Id);
            return result;
        }
    }

    /// <summary>In-memory representation of &lt;planetId&gt;.world.</summary>
    public class PlanetDocument
    {
        public string Id;
        public string SystemId;
        public int PlanetIndex;
        public string SeedString;
        public string BiomePreference = "TemperateForest";
        public int TemperatureOffset;
        /// <summary>Always 1f in v3.5; legacy files may still carry 0.25..0.85.</summary>
        public float PlanetCoverage = 1f;
        /// <summary>Physical planet radius (the real size knob since v3.5).</summary>
        public float PlanetRadius = 100f;
        public int PlanetSubdivisions = 10;
        public string PlanetSizeClass = "Medium";
        /// <summary>v3.5 terrain variety: sea-level offset and regional amplitude.</summary>
        public float SeaLevelShift;
        public float TerrainVariation;
        public int TerrainSeed;
        public int MoonCount;
        public string PlanetClass = "Terrestrial";
        public bool Visited;
        public long LastVisitTick;
        /// <summary>World map progress is kept in the per-planet .rws save; this
        /// metadata records which save carries it and where extracted pawns live.</summary>
        public string WorldSaveName = string.Empty;
        public long WorldProgressTick;
        public int PawnPoolCount;
        public string PawnPoolFile = string.Empty;

        // --- v3.2 summary/naming fields -----------------------------------------------
        public string SystemName;
        public string DisplayName;
        public int Rainfall;
        public int TemperatureSetting;
        public int Population;
        public int LandmarkDensity;
        public float Pollution;
        public int MapSize;
        public string BiomeDistribution;
        /// <summary>v7.3: numeric primary-biome share (percent); -1 = legacy.</summary>
        public int PrimaryBiomePercent = -1;

        // --- v3.9 typed worlds --------------------------------------------------------
        public string StarTypeDefName;
        public string WorldTypeDefName;

        public readonly List<RelationRecord> LocalRelations = new List<RelationRecord>();

        /// <summary>
        /// v7.8: roster instances ("defName#slot") that did not settle here.
        /// Purely informational (the draw is reproducible from the planet id),
        /// but it lets the UI explain why a faction is missing.
        /// </summary>
        public readonly List<string> AbsentFactions = new List<string>();

        public void SetAbsentFactions(IEnumerable<string> keys)
        {
            AbsentFactions.Clear();
            if (keys == null) return;
            foreach (string key in keys)
                if (!string.IsNullOrEmpty(key) && !AbsentFactions.Contains(key)) AbsentFactions.Add(key);
        }

        public XElement ToXml()
        {
            return ToXmlCore("planet");
        }

        protected XElement ToXmlCore(string rootName)
        {
            XElement root = new XElement(rootName,
                new XAttribute("id", Id ?? string.Empty),
                new XAttribute("systemId", SystemId ?? string.Empty),
                new XAttribute("planetIndex", PlanetIndex.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("seedString", SeedString ?? string.Empty),
                new XAttribute("biomePreference", BiomePreference ?? string.Empty),
                new XAttribute("temperatureOffset", TemperatureOffset.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("planetCoverage", PlanetCoverage.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("planetRadius", PlanetRadius.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("subdivisions", PlanetSubdivisions.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("sizeClass", PlanetSizeClass ?? string.Empty),
                new XAttribute("seaLevel", SeaLevelShift.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("terrainAmp", TerrainVariation.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("terrainSeed", TerrainSeed.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("moonCount", MoonCount.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("planetClass", PlanetClass ?? string.Empty),
                new XAttribute("visited", Visited ? "true" : "false"),
                new XAttribute("lastVisitTick", LastVisitTick.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("worldSave", WorldSaveName ?? string.Empty),
                new XAttribute("worldProgressTick", WorldProgressTick.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("pawnPoolCount", PawnPoolCount.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("pawnPoolFile", PawnPoolFile ?? string.Empty),
                new XAttribute("systemName", SystemName ?? string.Empty),
                new XAttribute("displayName", DisplayName ?? string.Empty),
                new XAttribute("rainfall", Rainfall),
                new XAttribute("tempSetting", TemperatureSetting),
                new XAttribute("population", Population),
                new XAttribute("landmarks", LandmarkDensity),
                new XAttribute("pollution", Pollution.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("mapSize", MapSize),
                new XAttribute("biomeDist", BiomeDistribution ?? string.Empty),
                new XAttribute("primaryBiomePct", PrimaryBiomePercent),
                new XAttribute("starTypeDef", StarTypeDefName ?? string.Empty),
                new XAttribute("worldTypeDef", WorldTypeDefName ?? string.Empty));
            XElement relations = new XElement("relations", new XAttribute("scope", "local:" + (Id ?? string.Empty)));
            for (int i = 0; i < LocalRelations.Count; i++) relations.Add(LocalRelations[i].ToXml());
            root.Add(relations);
            XElement absent = new XElement("absentFactions");
            for (int i = 0; i < AbsentFactions.Count; i++)
            {
                string key = AbsentFactions[i];
                if (string.IsNullOrEmpty(key)) continue;
                int split = key.LastIndexOf('#');
                string defName = split > 0 ? key.Substring(0, split) : key;
                string slotText = split > 0 ? key.Substring(split + 1) : "0";
                absent.Add(new XElement("faction",
                    new XAttribute("defName", defName), new XAttribute("slot", slotText)));
            }
            root.Add(absent);
            return root;
        }

        public static PlanetDocument FromXml(XDocument document)
        {
            if (document == null || document.Root == null ||
                (document.Root.Name != "planet" && document.Root.Name != "moon")) return null;
            XElement root = document.Root;
            PlanetDocument result = new PlanetDocument
            {
                Id = (string)root.Attribute("id"),
                SystemId = (string)root.Attribute("systemId") ?? string.Empty,
                SeedString = (string)root.Attribute("seedString") ?? string.Empty,
                BiomePreference = (string)root.Attribute("biomePreference") ?? "TemperateForest",
                SystemName = (string)root.Attribute("systemName") ?? string.Empty,
                DisplayName = (string)root.Attribute("displayName") ?? string.Empty,
                BiomeDistribution = (string)root.Attribute("biomeDist") ?? string.Empty,
                StarTypeDefName = (string)root.Attribute("starTypeDef") ?? string.Empty,
                WorldTypeDefName = (string)root.Attribute("worldTypeDef") ?? string.Empty
            };
            int intValue;
            if (int.TryParse((string)root.Attribute("planetIndex"), out intValue)) result.PlanetIndex = intValue;
            if (int.TryParse((string)root.Attribute("temperatureOffset"), out intValue)) result.TemperatureOffset = intValue;
            if (int.TryParse((string)root.Attribute("moonCount"), out intValue)) result.MoonCount = intValue;
            if (int.TryParse((string)root.Attribute("rainfall"), out intValue)) result.Rainfall = intValue;
            if (int.TryParse((string)root.Attribute("tempSetting"), out intValue)) result.TemperatureSetting = intValue;
            if (int.TryParse((string)root.Attribute("population"), out intValue)) result.Population = intValue;
            if (int.TryParse((string)root.Attribute("landmarks"), out intValue)) result.LandmarkDensity = intValue;
            if (int.TryParse((string)root.Attribute("mapSize"), out intValue)) result.MapSize = intValue;
            if (int.TryParse((string)root.Attribute("primaryBiomePct"), out intValue)) result.PrimaryBiomePercent = intValue;
            result.PlanetClass = (string)root.Attribute("planetClass") ?? "Terrestrial";
            result.PlanetSizeClass = (string)root.Attribute("sizeClass") ?? "Medium";
            int sizeValue;
            if (int.TryParse((string)root.Attribute("subdivisions"), out sizeValue)) result.PlanetSubdivisions = sizeValue;
            if (int.TryParse((string)root.Attribute("terrainSeed"), out sizeValue)) result.TerrainSeed = sizeValue;
            float coverage;
            if (float.TryParse((string)root.Attribute("planetCoverage"), NumberStyles.Float, CultureInfo.InvariantCulture, out coverage)) result.PlanetCoverage = coverage;
            if (float.TryParse((string)root.Attribute("planetRadius"), NumberStyles.Float, CultureInfo.InvariantCulture, out coverage)) result.PlanetRadius = coverage;
            if (float.TryParse((string)root.Attribute("seaLevel"), NumberStyles.Float, CultureInfo.InvariantCulture, out coverage)) result.SeaLevelShift = coverage;
            if (float.TryParse((string)root.Attribute("terrainAmp"), NumberStyles.Float, CultureInfo.InvariantCulture, out coverage)) result.TerrainVariation = coverage;
            if (float.TryParse((string)root.Attribute("pollution"), NumberStyles.Float, CultureInfo.InvariantCulture, out coverage)) result.Pollution = coverage;
            long longValue;
            if (long.TryParse((string)root.Attribute("lastVisitTick"), out longValue)) result.LastVisitTick = longValue;
            if (long.TryParse((string)root.Attribute("worldProgressTick"), out longValue)) result.WorldProgressTick = longValue;
            if (int.TryParse((string)root.Attribute("pawnPoolCount"), out intValue)) result.PawnPoolCount = intValue;
            result.WorldSaveName = (string)root.Attribute("worldSave") ?? string.Empty;
            result.PawnPoolFile = (string)root.Attribute("pawnPoolFile") ?? string.Empty;
            result.Visited = string.Equals((string)root.Attribute("visited"), "true", StringComparison.OrdinalIgnoreCase);

            XElement relations = root.Element("relations");
            if (relations != null)
            {
                foreach (XElement element in relations.Elements("relation"))
                {
                    RelationRecord record = RelationRecord.FromXml(element);
                    if (record != null) result.LocalRelations.Add(record);
                }
            }
            XElement absent = root.Element("absentFactions");
            if (absent != null)
            {
                foreach (XElement element in absent.Elements("faction"))
                {
                    string defName = (string)element.Attribute("defName");
                    if (string.IsNullOrEmpty(defName)) continue;
                    string slot = (string)element.Attribute("slot") ?? "0";
                    result.AbsentFactions.Add(defName + "#" + slot);
                }
            }
            return result;
        }
    }

    /// <summary>
    /// v3.8: a moon is a full world in its own right, so it reuses the planet
    /// document fields (seed, radius, relations, visit state) and only adds the
    /// small moon-specific metadata. Deriving from PlanetDocument lets the
    /// existing relation synchronizer work unchanged.
    /// </summary>
    public sealed class MoonDocument : PlanetDocument
    {
        public int MoonIndex = -1;
        public bool Habitable;
        public string ParentPlanetId = string.Empty;

        public new XElement ToXml()
        {
            XElement root = ToXmlCore("moon");
            root.Add(new XAttribute("moonIndex", MoonIndex),
                     new XAttribute("habitable", Habitable ? "true" : "false"),
                     new XAttribute("parentPlanet", ParentPlanetId ?? string.Empty));
            return root;
        }

        public static new MoonDocument FromXml(XDocument document)
        {
            if (document == null || document.Root == null || document.Root.Name != "moon") return null;
            PlanetDocument baseDoc = PlanetDocument.FromXml(document);
            if (baseDoc == null) return null;

            XElement root = document.Root;
            MoonDocument m = new MoonDocument
            {
                Id = baseDoc.Id,
                SystemId = baseDoc.SystemId,
                PlanetIndex = baseDoc.PlanetIndex,
                SeedString = baseDoc.SeedString,
                BiomePreference = baseDoc.BiomePreference,
                TemperatureOffset = baseDoc.TemperatureOffset,
                PlanetCoverage = baseDoc.PlanetCoverage,
                PlanetRadius = baseDoc.PlanetRadius,
                PlanetSubdivisions = baseDoc.PlanetSubdivisions,
                PlanetSizeClass = baseDoc.PlanetSizeClass,
                SeaLevelShift = baseDoc.SeaLevelShift,
                TerrainVariation = baseDoc.TerrainVariation,
                TerrainSeed = baseDoc.TerrainSeed,
                MoonCount = baseDoc.MoonCount,
                PlanetClass = baseDoc.PlanetClass,
                Visited = baseDoc.Visited,
                LastVisitTick = baseDoc.LastVisitTick,
                WorldSaveName = baseDoc.WorldSaveName,
                WorldProgressTick = baseDoc.WorldProgressTick,
                PawnPoolCount = baseDoc.PawnPoolCount,
                PawnPoolFile = baseDoc.PawnPoolFile,
                SystemName = baseDoc.SystemName,
                DisplayName = baseDoc.DisplayName,
                Rainfall = baseDoc.Rainfall,
                TemperatureSetting = baseDoc.TemperatureSetting,
                Population = baseDoc.Population,
                LandmarkDensity = baseDoc.LandmarkDensity,
                Pollution = baseDoc.Pollution,
                MapSize = baseDoc.MapSize,
                BiomeDistribution = baseDoc.BiomeDistribution,
                StarTypeDefName = baseDoc.StarTypeDefName,
                WorldTypeDefName = baseDoc.WorldTypeDefName
            };
            foreach (RelationRecord record in baseDoc.LocalRelations) m.LocalRelations.Add(record);
            m.SetAbsentFactions(baseDoc.AbsentFactions);

            int i;
            if (int.TryParse((string)root.Attribute("moonIndex"), out i)) m.MoonIndex = i;
            string habitable = (string)root.Attribute("habitable");
            m.Habitable = string.Equals(habitable, "true", StringComparison.OrdinalIgnoreCase);
            m.ParentPlanetId = (string)root.Attribute("parentPlanet") ?? string.Empty;
            return m;
        }
    }

    /// <summary>Read/write facade over the four-layer external database.</summary>
    public static class UniverseStore
    {
        public static UniverseDocument LoadOrCreate(string universeId, string ownerSaveId)
        {
            if (string.IsNullOrEmpty(universeId)) return null;
            UniversePaths.EnsureUniverseDirectory(universeId);
            string path = UniversePaths.UniverseFile(universeId);

            UniverseDocument document = UniverseDocument.FromXml(AtomicXmlFile.Read(path));
            if (document == null)
            {
                document = new UniverseDocument
                {
                    Id = universeId,
                    Seed = UniverseIds.UniverseSeed(universeId),
                    Revision = 0L,
                    OwnerSaveId = ownerSaveId ?? string.Empty,
                    DefFingerprint = string.Empty,
                    CreatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                    // v4.9: a freshly minted universe captures the current size.
                    CoordinateLimit = UniverseSettings.CoordinateLimit,
                    // v5.0: and the current star density.
                    StarDensity = UniverseSettings.StarDensity,
                    // v6.0: plus the star-map scale.
                    MapScale = UniverseSettings.MapScale
                };
                if (!AtomicXmlFile.Write(path, document.ToXml())) return null;
                RBULog.Message("Created universe file: " + path);
            }
            return document;
        }

        /// <summary>
        /// v7.3: increments on every successful universe write. UI caches that
        /// read data derived from the universe file (e.g. faction instance
        /// names from visited saves) compare this to detect staleness without
        /// the core layer depending on the UI layer.
        /// </summary>
        public static int SaveStamp;

        /// <summary>
        /// v7.4: read-only cache for UI hot paths (faction previews). Parsing the
        /// universe XML every OnGUI frame was a measurable stall. The cache is
        /// keyed by file length + write time and also dropped when SaveStamp
        /// changes, so our own writes are visible immediately.
        /// </summary>
        private static readonly Dictionary<string, CachedUniverse> ReadCache =
            new Dictionary<string, CachedUniverse>(StringComparer.Ordinal);

        private sealed class CachedUniverse
        {
            public long Length;
            public DateTime WriteTimeUtc;
            public int Stamp;
            public UniverseDocument Document;
        }

        private sealed class CachedDocument<T> where T : class
        {
            public long Length;
            public DateTime WriteTimeUtc;
            public T Document;
        }

        private static readonly Dictionary<string, CachedDocument<SystemDocument>> SystemReadCache =
            new Dictionary<string, CachedDocument<SystemDocument>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, CachedDocument<PlanetDocument>> PlanetReadCache =
            new Dictionary<string, CachedDocument<PlanetDocument>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, CachedDocument<MoonDocument>> MoonReadCache =
            new Dictionary<string, CachedDocument<MoonDocument>>(StringComparer.Ordinal);

        /// <summary>
        /// v7.47: star-map/create-world UI reads the same catalog files while
        /// browsing systems. Cache the parsed document against length + write
        /// time so repeated lookups skip XML parsing.
        /// </summary>
        private static T LoadCachedDocument<T>(Dictionary<string, CachedDocument<T>> cache,
            string path, Func<XDocument, T> parser) where T : class
        {
            if (string.IsNullOrEmpty(path)) return null;
            FileInfo info = new FileInfo(path);
            if (!info.Exists) return null;
            CachedDocument<T> cached;
            if (cache.TryGetValue(path, out cached) && cached.Document != null &&
                cached.Length == info.Length && cached.WriteTimeUtc == info.LastWriteTimeUtc)
                return cached.Document;
            T document = parser(AtomicXmlFile.Read(path));
            if (document == null) return null;
            cache[path] = new CachedDocument<T>
            {
                Length = info.Length,
                WriteTimeUtc = info.LastWriteTimeUtc,
                Document = document
            };
            return document;
        }

        public static UniverseDocument LoadCached(string universeId)
        {
            if (string.IsNullOrEmpty(universeId)) return null;
            string path = UniversePaths.UniverseFile(universeId);
            if (!File.Exists(path)) return LoadOrCreate(universeId, string.Empty);

            FileInfo info = new FileInfo(path);
            CachedUniverse cached;
            if (ReadCache.TryGetValue(universeId, out cached) &&
                cached.Length == info.Length && cached.WriteTimeUtc == info.LastWriteTimeUtc &&
                cached.Stamp == SaveStamp)
                return cached.Document;

            UniverseDocument document = UniverseDocument.FromXml(AtomicXmlFile.Read(path));
            if (document == null) return null;
            ReadCache[universeId] = new CachedUniverse
            {
                Length = info.Length,
                WriteTimeUtc = info.LastWriteTimeUtc,
                Stamp = SaveStamp,
                Document = document
            };
            return document;
        }

        public static bool SaveUniverse(string universeId, UniverseDocument document)
        {
            if (document == null || string.IsNullOrEmpty(universeId)) return false;
            UniversePaths.EnsureUniverseDirectory(universeId);
            bool ok = AtomicXmlFile.Write(UniversePaths.UniverseFile(universeId), document.ToXml());
            if (ok)
            {
                SaveStamp++;
                ReadCache.Remove(universeId);
            }
            return ok;
        }

        /// <summary>v7.48: clear a universe folder and every cached document read from it.</summary>
        public static bool DeleteUniverse(string universeId)
        {
            if (string.IsNullOrEmpty(universeId)) return false;
            bool ok = UniversePaths.DeleteUniverseDirectory(universeId);
            InvalidateUniverseCaches(universeId);
            return ok;
        }

        public static void InvalidateUniverseCaches(string universeId)
        {
            if (string.IsNullOrEmpty(universeId)) return;
            ReadCache.Remove(universeId);
            string directory = UniversePaths.UniverseDirectory(universeId);
            RemoveCachedDocumentsUnder(SystemReadCache, directory);
            RemoveCachedDocumentsUnder(PlanetReadCache, directory);
            RemoveCachedDocumentsUnder(MoonReadCache, directory);
            SaveStamp++;
        }

        private static void RemoveCachedDocumentsUnder<T>(
            Dictionary<string, CachedDocument<T>> cache, string directory) where T : class
        {
            if (cache.Count == 0) return;
            string prefix = Path.GetFullPath(directory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            List<string> keys = null;
            foreach (string key in cache.Keys)
            {
                if (!key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (keys == null) keys = new List<string>();
                keys.Add(key);
            }
            if (keys == null) return;
            for (int i = 0; i < keys.Count; i++) cache.Remove(keys[i]);
        }

        /// <summary>All universes discoverable on disk, newest first by file time.</summary>
        public static List<UniverseDocument> ListUniverses()
        {
            List<UniverseDocument> result = new List<UniverseDocument>();
            try
            {
                string root = UniversePaths.Root;
                if (!Directory.Exists(root)) return result;
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string id = Path.GetFileName(dir);
                    if (string.IsNullOrEmpty(id)) continue;
                    XDocument doc = AtomicXmlFile.Read(UniversePaths.UniverseFile(id));
                    UniverseDocument universe = UniverseDocument.FromXml(doc);
                    if (universe != null) result.Add(universe);
                }
                result.Sort(delegate (UniverseDocument a, UniverseDocument b)
                {
                    return string.CompareOrdinal(b.CreatedUtc, a.CreatedUtc);
                });
            }
            catch (Exception ex)
            {
                RBULog.Warning("Could not list universes: " + ex.Message);
            }
            return result;
        }

        /// <summary>
        /// Load an existing system document without creating one. The anchor's
        /// SystemX/SystemY can be stale (old saves), but the system document is
        /// written with the coordinates that actually produced SystemId.
        /// </summary>
        public static SystemDocument LoadSystem(string universeId, string systemId)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(systemId)) return null;
            string path = UniversePaths.SystemFile(universeId, systemId);
            SystemDocument document = LoadCachedDocument(SystemReadCache, path, SystemDocument.FromXml);
            NormalizeSystemDocument(document, universeId, systemId, path);
            return document;
        }

        /// <summary>
        /// Old system files can list fewer planets than the deterministic
        /// PlanetCount(SystemId). That makes the star map show only a subset of
        /// the system and hides planets already present in saves. Repair in
        /// place so all consumers see the same planet list.
        /// </summary>
        private static void NormalizeSystemDocument(SystemDocument document, string universeId,
            string systemId, string path)
        {
            if (document == null || string.IsNullOrEmpty(systemId)) return;
            int expected = UniverseIds.PlanetCount(systemId);
            bool changed = false;
            for (int i = 0; i < expected; i++)
            {
                string id = UniverseIds.PlanetId(systemId, i);
                if (document.PlanetIds.Contains(id)) continue;
                document.PlanetIds.Add(id);
                document.PlanetNames.Add(RBUNames.PlanetName(document.Name, i));
                changed = true;
            }
            if (!changed) return;
            AtomicXmlFile.Write(path, document.ToXml());
            SystemReadCache.Remove(path);
            RBULog.Message("[RBU] Repaired system " + systemId + " planet list to " + expected + " entries.");
        }

        public static SystemDocument LoadOrCreateSystem(string universeId, string systemId, int x, int y, int planetCount)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(systemId)) return null;
            UniversePaths.EnsureUniverseDirectory(universeId);
            string path = UniversePaths.SystemFile(universeId, systemId);

            SystemDocument document = LoadCachedDocument(SystemReadCache, path, SystemDocument.FromXml);
            if (document == null)
            {
                document = new SystemDocument
                {
                    Id = systemId,
                    X = x,
                    Y = y,
                    StarType = DeriveStarType(systemId),
                    Name = RBUNames.SystemName(systemId)
                };
                if (planetCount <= 0) planetCount = UniverseIds.PlanetCount(systemId);
                for (int i = 0; i < planetCount; i++)
                {
                    document.PlanetIds.Add(UniverseIds.PlanetId(systemId, i));
                    document.PlanetNames.Add(RBUNames.PlanetName(document.Name, i));
                }
                if (!AtomicXmlFile.Write(path, document.ToXml())) return null;
                SystemReadCache.Remove(path);
                RBULog.Message("Created system file: " + path);
            }
            else
            {
                NormalizeSystemDocument(document, universeId, systemId, path);
            }
            return document;
        }

        public static bool SaveSystem(string universeId, SystemDocument document)
        {
            if (document == null || string.IsNullOrEmpty(universeId)) return false;
            UniversePaths.EnsureUniverseDirectory(universeId);
            string path = UniversePaths.SystemFile(universeId, document.Id);
            bool ok = AtomicXmlFile.Write(path, document.ToXml());
            if (ok) SystemReadCache.Remove(path);
            return ok;
        }

        public static PlanetDocument LoadOrCreatePlanet(string universeId, string systemId, string planetId, int planetIndex)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(planetId)) return null;
            UniversePaths.EnsureUniverseDirectory(universeId);
            string path = UniversePaths.PlanetFile(universeId, planetId);

            PlanetDocument document = LoadCachedDocument(PlanetReadCache, path, PlanetDocument.FromXml);
            if (document != null && document.PlanetCoverage < 0.9999f)
            {
                // v3.5 one-time catalog upgrade: old planets stored partial
                // coverage as their size knob. Re-derive the full-sphere size
                // profile and persist it. Generated saves are never touched.
                int index = planetIndex >= 0 ? planetIndex : document.PlanetIndex;
                // legacySize keeps this one-time upgrade independent of any
                // v3.6 size setting; an old planet must not resize retroactively.
                PlanetProfile upgrade = StellarCatalog.DerivePlanet(universeId, systemId ?? document.SystemId, index, legacySize: true);
                upgrade.ApplyTo(document);
                AtomicXmlFile.Write(path, document.ToXml());
                PlanetReadCache.Remove(path);
                RBULog.Message("Upgraded legacy planet catalog " + planetId + " to full-sphere size " +
                               upgrade.PlanetSizeClass + ".");
            }
            if (document != null && string.IsNullOrEmpty(document.WorldTypeDefName))
            {
                // Destination generation could leave an empty world type, which
                // makes every star map show "undefined class". Re-derive from
                // the deterministic catalog and persist the repair.
                int index = planetIndex >= 0 ? planetIndex : document.PlanetIndex;
                PlanetProfile profile = StellarCatalog.DerivePlanet(universeId,
                    systemId ?? document.SystemId, index);
                if (!string.IsNullOrEmpty(profile.WorldTypeDefName))
                {
                    document.WorldTypeDefName = profile.WorldTypeDefName;
                    if (string.IsNullOrEmpty(document.StarTypeDefName))
                        document.StarTypeDefName = profile.StarTypeDefName;
                    AtomicXmlFile.Write(path, document.ToXml());
                    PlanetReadCache.Remove(path);
                    RBULog.Message("[RBU] Repaired empty world type for " + planetId +
                                   " -> " + document.WorldTypeDefName);
                }
            }
            if (document == null)
            {
                PlanetProfile profile = StellarCatalog.DerivePlanet(universeId, systemId, planetIndex);
                document = new PlanetDocument
                {
                    Id = planetId,
                    SystemId = systemId ?? string.Empty,
                    PlanetIndex = planetIndex,
                    SeedString = profile.SeedString,
                    BiomePreference = profile.BiomePreference,
                    TemperatureOffset = profile.TemperatureOffset,
                    PlanetCoverage = 1f,
                    PlanetRadius = profile.PlanetRadius,
                    PlanetSubdivisions = profile.PlanetSubdivisions,
                    PlanetSizeClass = profile.PlanetSizeClass,
                    SeaLevelShift = profile.SeaLevelShift,
                    TerrainVariation = profile.TerrainVariation,
                    TerrainSeed = profile.TerrainSeed,
                    MoonCount = profile.MoonCount,
                    PlanetClass = profile.PlanetClass
                };
                profile.ApplyTo(document);
                if (string.IsNullOrEmpty(document.SystemName) && !string.IsNullOrEmpty(systemId))
                {
                    document.SystemName = RBUNames.SystemName(systemId);
                }
                if (string.IsNullOrEmpty(document.DisplayName))
                {
                    document.DisplayName = RBUNames.PlanetName(document.SystemName, planetIndex);
                }
                if (!AtomicXmlFile.Write(path, document.ToXml())) return null;
                PlanetReadCache.Remove(path);
                RBULog.Message("Created planet file: " + path);
            }
            return document;
        }

        /// <summary>Read-only lookup: returns an existing catalog entry without
        /// deriving or writing anything. Used by the create-world page so a
        /// previously generated planet keeps its stored size on screen.</summary>
        public static PlanetDocument LoadPlanetIfExists(string universeId, string planetId)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(planetId)) return null;
            string path = UniversePaths.PlanetFile(universeId, planetId);
            return LoadCachedDocument(PlanetReadCache, path, PlanetDocument.FromXml);
        }

        public static bool SavePlanet(string universeId, PlanetDocument document)
        {
            if (document == null || string.IsNullOrEmpty(universeId)) return false;
            UniversePaths.EnsureUniverseDirectory(universeId);
            string path = UniversePaths.PlanetFile(universeId, document.Id);
            bool ok = AtomicXmlFile.Write(path, document.ToXml());
            if (ok) PlanetReadCache.Remove(path);
            return ok;
        }

        /// <summary>v3.8: catalog a moon the same way a planet is catalogued.
        /// Existing moon files are never re-derived from a later profile.</summary>
        public static MoonDocument LoadOrCreateMoon(string universeId, string systemId, string moonId,
            int moonIndex, MoonProfile profile)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(moonId)) return null;
            UniversePaths.EnsureUniverseDirectory(universeId);
            string path = UniversePaths.MoonFile(universeId, moonId);

            MoonDocument document = LoadCachedDocument(MoonReadCache, path, MoonDocument.FromXml);
            if (document == null && profile != null)
            {
                document = new MoonDocument
                {
                    Id = moonId,
                    SystemId = systemId ?? string.Empty,
                    PlanetIndex = moonIndex,
                    SystemName = RBUNames.SystemName(systemId)
                };
                profile.ApplyTo(document);
                if (!AtomicXmlFile.Write(path, document.ToXml())) return null;
                MoonReadCache.Remove(path);
                RBULog.Message("Created moon file: " + path);
            }
            else if (document != null && document.PlanetRadius <= 0f && profile != null)
            {
                // Old/partial file: fill the physical fields once, then persist.
                profile.ApplyTo(document);
                AtomicXmlFile.Write(path, document.ToXml());
                MoonReadCache.Remove(path);
            }
            return document;
        }

        public static MoonDocument LoadMoonIfExists(string universeId, string moonId)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(moonId)) return null;
            string path = UniversePaths.MoonFile(universeId, moonId);
            return LoadCachedDocument(MoonReadCache, path, MoonDocument.FromXml);
        }

        public static bool SaveMoon(string universeId, MoonDocument document)
        {
            if (document == null || string.IsNullOrEmpty(universeId)) return false;
            UniversePaths.EnsureUniverseDirectory(universeId);
            string path = UniversePaths.MoonFile(universeId, document.Id);
            bool ok = AtomicXmlFile.Write(path, document.ToXml());
            if (ok) MoonReadCache.Remove(path);
            return ok;
        }

        public static void ReplaceRelations(List<RelationRecord> target, List<RelationRecord> source)
        {
            if (target == null || source == null) return;
            target.Clear();
            for (int i = 0; i < source.Count; i++) target.Add(source[i]);
        }

        private static string DeriveStarType(string systemId)
        {
            ulong h = UniverseIds.Hash64("RBU:STAR:" + (systemId ?? string.Empty));
            switch ((int)(h % 5UL))
            {
                case 0: return "M";
                case 1: return "K";
                case 2: return "G";
                case 3: return "F";
                default: return "A";
            }
        }

    }
}
