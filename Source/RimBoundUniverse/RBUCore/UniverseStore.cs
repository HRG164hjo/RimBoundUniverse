using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using RimBoundUniverse.RBUFaction;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>In-memory representation of &lt;universeId&gt;.universe.</summary>
    public sealed class UniverseDocument
    {
        public string Id;
        public ulong Seed;
        public long Revision;
        public string OwnerSaveId;
        public string DefFingerprint;
        public string CreatedUtc;
        /// <summary>User-facing seed text chosen on the universe creation screen.</summary>
        public string SeedText;
        /// <summary>
        /// v4.9: star-map coordinate boundary captured at creation time. Old
        /// documents without the attribute fall back to the v3.5 default of
        /// 1000, so changing the setting never resizes an existing universe.
        /// </summary>
        public int CoordinateLimit = UniverseSettings.DefaultCoordinateLimit;
        /// <summary>
        /// v5.0: star density captured at creation time (Starbound-style small
        /// value). Old documents without the attribute keep the default 6%,
        /// which reproduces the legacy ~72% visual occupancy.
        /// </summary>
        public float StarDensity = UniverseSettings.DefaultStarDensity;
        /// <summary>FactionDef names enabled for this universe (one instance per def by default).</summary>
        public readonly List<string> FactionDefNames = new List<string>();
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
                new XAttribute("starDensity", StarDensity.ToString("0.####", CultureInfo.InvariantCulture)));

            XElement factions = new XElement("factions");
            foreach (string defName in FactionDefNames) factions.Add(new XElement("faction", new XAttribute("defName", defName)));
            root.Add(factions);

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
                SeedText = (string)root.Attribute("seedText") ?? string.Empty
            };
            ulong seed;
            if (!ulong.TryParse((string)root.Attribute("seed"), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out seed)) seed = 0UL;
            result.Seed = seed;
            // Old universes have no attribute: keep the legacy 1000 boundary.
            int limit;
            if (int.TryParse((string)root.Attribute("coordinateLimit"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out limit) &&
                limit >= UniverseSettings.MinCoordinateLimit && limit <= UniverseSettings.MaxCoordinateLimit)
                result.CoordinateLimit = limit;
            float density;
            if (float.TryParse((string)root.Attribute("starDensity"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out density) &&
                density >= UniverseSettings.MinStarDensity && density <= UniverseSettings.MaxStarDensity)
                result.StarDensity = density;

            XElement factionElem = root.Element("factions");
            if (factionElem != null)
            {
                foreach (XElement element in factionElem.Elements("faction"))
                {
                    string defName = (string)element.Attribute("defName");
                    if (!string.IsNullOrEmpty(defName)) result.FactionDefNames.Add(defName);
                }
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

        // --- v3.9 typed worlds --------------------------------------------------------
        public string StarTypeDefName;
        public string WorldTypeDefName;

        public readonly List<RelationRecord> LocalRelations = new List<RelationRecord>();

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
                new XAttribute("systemName", SystemName ?? string.Empty),
                new XAttribute("displayName", DisplayName ?? string.Empty),
                new XAttribute("rainfall", Rainfall),
                new XAttribute("tempSetting", TemperatureSetting),
                new XAttribute("population", Population),
                new XAttribute("landmarks", LandmarkDensity),
                new XAttribute("pollution", Pollution.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("mapSize", MapSize),
                new XAttribute("biomeDist", BiomeDistribution ?? string.Empty),
                new XAttribute("starTypeDef", StarTypeDefName ?? string.Empty),
                new XAttribute("worldTypeDef", WorldTypeDefName ?? string.Empty));
            XElement relations = new XElement("relations", new XAttribute("scope", "local:" + (Id ?? string.Empty)));
            for (int i = 0; i < LocalRelations.Count; i++) relations.Add(LocalRelations[i].ToXml());
            root.Add(relations);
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
                    StarDensity = UniverseSettings.StarDensity
                };
                if (!AtomicXmlFile.Write(path, document.ToXml())) return null;
                RBULog.Message("Created universe file: " + path);
            }
            return document;
        }

        public static bool SaveUniverse(string universeId, UniverseDocument document)
        {
            if (document == null || string.IsNullOrEmpty(universeId)) return false;
            UniversePaths.EnsureUniverseDirectory(universeId);
            return AtomicXmlFile.Write(UniversePaths.UniverseFile(universeId), document.ToXml());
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

        public static SystemDocument LoadOrCreateSystem(string universeId, string systemId, int x, int y, int planetCount)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(systemId)) return null;
            UniversePaths.EnsureUniverseDirectory(universeId);
            string path = UniversePaths.SystemFile(universeId, systemId);

            SystemDocument document = SystemDocument.FromXml(AtomicXmlFile.Read(path));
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
                RBULog.Message("Created system file: " + path);
            }
            return document;
        }

        public static bool SaveSystem(string universeId, SystemDocument document)
        {
            if (document == null || string.IsNullOrEmpty(universeId)) return false;
            UniversePaths.EnsureUniverseDirectory(universeId);
            return AtomicXmlFile.Write(UniversePaths.SystemFile(universeId, document.Id), document.ToXml());
        }

        public static PlanetDocument LoadOrCreatePlanet(string universeId, string systemId, string planetId, int planetIndex)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(planetId)) return null;
            UniversePaths.EnsureUniverseDirectory(universeId);
            string path = UniversePaths.PlanetFile(universeId, planetId);

            PlanetDocument document = PlanetDocument.FromXml(AtomicXmlFile.Read(path));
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
                RBULog.Message("Upgraded legacy planet catalog " + planetId + " to full-sphere size " +
                               upgrade.PlanetSizeClass + ".");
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
            if (!File.Exists(path)) return null;
            return PlanetDocument.FromXml(AtomicXmlFile.Read(path));
        }

        public static bool SavePlanet(string universeId, PlanetDocument document)
        {
            if (document == null || string.IsNullOrEmpty(universeId)) return false;
            UniversePaths.EnsureUniverseDirectory(universeId);
            return AtomicXmlFile.Write(UniversePaths.PlanetFile(universeId, document.Id), document.ToXml());
        }

        /// <summary>v3.8: catalog a moon the same way a planet is catalogued.
        /// Existing moon files are never re-derived from a later profile.</summary>
        public static MoonDocument LoadOrCreateMoon(string universeId, string systemId, string moonId,
            int moonIndex, MoonProfile profile)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(moonId)) return null;
            UniversePaths.EnsureUniverseDirectory(universeId);
            string path = UniversePaths.MoonFile(universeId, moonId);

            MoonDocument document = MoonDocument.FromXml(AtomicXmlFile.Read(path));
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
                RBULog.Message("Created moon file: " + path);
            }
            else if (document != null && document.PlanetRadius <= 0f && profile != null)
            {
                // Old/partial file: fill the physical fields once, then persist.
                profile.ApplyTo(document);
                AtomicXmlFile.Write(path, document.ToXml());
            }
            return document;
        }

        public static MoonDocument LoadMoonIfExists(string universeId, string moonId)
        {
            if (string.IsNullOrEmpty(universeId) || string.IsNullOrEmpty(moonId)) return null;
            string path = UniversePaths.MoonFile(universeId, moonId);
            if (!File.Exists(path)) return null;
            return MoonDocument.FromXml(AtomicXmlFile.Read(path));
        }

        public static bool SaveMoon(string universeId, MoonDocument document)
        {
            if (document == null || string.IsNullOrEmpty(universeId)) return false;
            UniversePaths.EnsureUniverseDirectory(universeId);
            return AtomicXmlFile.Write(UniversePaths.MoonFile(universeId, document.Id), document.ToXml());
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
