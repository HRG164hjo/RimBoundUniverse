using System;
using System.Globalization;
using System.Xml.Linq;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// v3.8: deterministic, light-weight catalog entry for one moon. Like
    /// PlanetProfile it contains no Verse/RimWorld types so it can be verified
    /// by the headless harness.
    /// </summary>
    public sealed class MoonProfile
    {
        public string MoonId;
        public string ParentPlanetId;
        public string SystemId;
        public int Index;
        public int SystemX;
        public int SystemY;
        public string SeedString;
        public string SizeClass;
        public float Radius;
        public int Subdivisions;
        public bool Habitable;
        public string BiomePreference;
        public int TemperatureOffset;
        public float SeaLevelShift;
        public float TerrainVariation;
        public int TerrainSeed;
        public string DisplayName;
        public string PlanetClass = "Moon";

        // --- v3.9 typed worlds --------------------------------------------------------
        public string StarTypeDefName;
        public string WorldTypeDefName;
        public int Rainfall = 3;
        public int TemperatureSetting = 3;
        public float Pollution = 0.05f;

        public XElement ToXml()
        {
            return new XElement("moon",
                new XAttribute("id", MoonId ?? string.Empty),
                new XAttribute("planetId", ParentPlanetId ?? string.Empty),
                new XAttribute("systemId", SystemId ?? string.Empty),
                new XAttribute("index", Index),
                new XAttribute("systemX", SystemX),
                new XAttribute("systemY", SystemY),
                new XAttribute("seedString", SeedString ?? string.Empty),
                new XAttribute("sizeClass", SizeClass ?? string.Empty),
                new XAttribute("radius", Radius.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("subdivisions", Subdivisions),
                new XAttribute("habitable", Habitable ? "true" : "false"),
                new XAttribute("biome", BiomePreference ?? string.Empty),
                new XAttribute("tempOffset", TemperatureOffset),
                new XAttribute("seaLevel", SeaLevelShift.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("terrainAmp", TerrainVariation.ToString("0.###", CultureInfo.InvariantCulture)),
                new XAttribute("terrainSeed", TerrainSeed),
                new XAttribute("displayName", DisplayName ?? string.Empty),
                new XAttribute("planetClass", PlanetClass ?? string.Empty),
                new XAttribute("starTypeDef", StarTypeDefName ?? string.Empty),
                new XAttribute("worldTypeDef", WorldTypeDefName ?? string.Empty),
                new XAttribute("rainfall", Rainfall),
                new XAttribute("tempSetting", TemperatureSetting),
                new XAttribute("pollution", Pollution.ToString("0.###", CultureInfo.InvariantCulture)));
        }

        public static MoonProfile FromXml(XElement element)
        {
            if (element == null || element.Name != "moon") return null;
            string id = (string)element.Attribute("id");
            if (string.IsNullOrEmpty(id)) return null;

            PlanetSize fallback = MoonSizeRules.Pick(id);
            MoonProfile p = new MoonProfile
            {
                MoonId = id,
                ParentPlanetId = (string)element.Attribute("planetId") ?? string.Empty,
                SystemId = (string)element.Attribute("systemId") ?? string.Empty,
                SeedString = (string)element.Attribute("seedString") ?? string.Empty,
                SizeClass = (string)element.Attribute("sizeClass") ?? string.Empty,
                BiomePreference = (string)element.Attribute("biome") ?? string.Empty,
                DisplayName = (string)element.Attribute("displayName") ?? string.Empty,
                PlanetClass = (string)element.Attribute("planetClass") ?? "Moon",
                StarTypeDefName = (string)element.Attribute("starTypeDef") ?? string.Empty,
                WorldTypeDefName = (string)element.Attribute("worldTypeDef") ?? string.Empty
            };
            int i;
            if (int.TryParse((string)element.Attribute("index"), out i)) p.Index = i;
            if (int.TryParse((string)element.Attribute("systemX"), out i)) p.SystemX = i;
            if (int.TryParse((string)element.Attribute("systemY"), out i)) p.SystemY = i;
            if (int.TryParse((string)element.Attribute("tempOffset"), out i)) p.TemperatureOffset = i;
            if (int.TryParse((string)element.Attribute("subdivisions"), out i)) p.Subdivisions = i;
            if (int.TryParse((string)element.Attribute("terrainSeed"), out i)) p.TerrainSeed = i;
            if (int.TryParse((string)element.Attribute("rainfall"), out i)) p.Rainfall = i;
            if (int.TryParse((string)element.Attribute("tempSetting"), out i)) p.TemperatureSetting = i;
            float f;
            if (float.TryParse((string)element.Attribute("radius"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) p.Radius = f;
            if (float.TryParse((string)element.Attribute("seaLevel"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) p.SeaLevelShift = f;
            if (float.TryParse((string)element.Attribute("terrainAmp"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) p.TerrainVariation = f;
            if (float.TryParse((string)element.Attribute("pollution"), NumberStyles.Float, CultureInfo.InvariantCulture, out f)) p.Pollution = f;
            string habitable = (string)element.Attribute("habitable");
            p.Habitable = string.Equals(habitable, "true", StringComparison.OrdinalIgnoreCase);

            if (string.IsNullOrEmpty(p.SizeClass)) p.SizeClass = fallback.Label;
            if (p.Radius <= 0f) p.Radius = fallback.Radius;
            if (p.Subdivisions <= 0) p.Subdivisions = fallback.Subdivisions;
            if (string.IsNullOrEmpty(p.BiomePreference))
                p.BiomePreference = p.Habitable ? "TemperateForest" : MoonSizeRules.VacuumBiome;
            return p;
        }

        public void ApplyTo(MoonDocument document)
        {
            if (document == null) return;
            document.SeedString = SeedString;
            document.BiomePreference = BiomePreference;
            document.TemperatureOffset = TemperatureOffset;
            document.PlanetCoverage = 1f;
            document.PlanetRadius = Radius;
            document.PlanetSubdivisions = Subdivisions;
            document.PlanetSizeClass = SizeClass;
            document.SeaLevelShift = SeaLevelShift;
            document.TerrainVariation = TerrainVariation;
            document.TerrainSeed = TerrainSeed;
            document.PlanetClass = PlanetClass;
            document.MoonCount = 0;
            document.MoonIndex = Index;
            document.Habitable = Habitable;
            document.ParentPlanetId = ParentPlanetId;
            if (string.IsNullOrEmpty(document.DisplayName)) document.DisplayName = DisplayName;
            if (string.IsNullOrEmpty(document.SystemName)) document.SystemName = RBUNames.SystemName(SystemId);
            document.StarTypeDefName = StarTypeDefName;
            document.WorldTypeDefName = WorldTypeDefName;
            document.Rainfall = Rainfall;
            document.TemperatureSetting = TemperatureSetting;
            document.Pollution = Pollution;
        }
    }
}
