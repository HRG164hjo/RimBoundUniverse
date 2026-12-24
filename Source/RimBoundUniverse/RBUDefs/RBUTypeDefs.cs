using RimBoundUniverse.RBUCore;
using RimWorld;
using System;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    public sealed class RBUWeightedDefEntry
    {
        public string def;
        public float weight = 1f;
        public string weightRange;
        public RBUWeightedDef ToWeighted()
        {
            float min;
            float max;
            if (RBUWeightRange.TryParse(weightRange, out min, out max))
                return new RBUWeightedDef(def, (min + max) * 0.5f, min, max);
            return new RBUWeightedDef(def, weight);
        }
    }
    public sealed class RBU_LayerBiomeEntry
    {
        public string layer;
        public List<RBUWeightedDefEntry> biomes = new List<RBUWeightedDefEntry>();
    }
    public sealed class RBU_StarTypeDef : Def
    {
        public float selectionWeight = 1f;
        public Color iconColor = Color.white;
        public string iconPath;
        public string tinyIconPath;
        public int temperatureShift;
        public int rainfallShift;
        public float pollution = 0.05f;
        public float lightGlow = 1f;
        public bool dark;
        public List<string> gameConditionDefs = new List<string>();
        public List<RBUWeightedDefEntry> allowedWorldTypes = new List<RBUWeightedDefEntry>();
        public float fixedPlanetChance = -1f;
        public float fixedMoonChance = -1f;
        public float fixedWorldTypeChance = -1f;
        public float proceduralWorldTypeChance = -1f;
        public float EffectiveFixedChance(RBUWorldKind kind)
        {
            if (proceduralWorldTypeChance >= 0f)
                return RBUTypeCatalog.Clamp01(1f - proceduralWorldTypeChance);

            float value = fixedWorldTypeChance >= 0f ? fixedWorldTypeChance : 1f;
            if (kind == RBUWorldKind.Moon && fixedMoonChance >= 0f)
                value = fixedMoonChance;
            else if (kind != RBUWorldKind.Moon && fixedPlanetChance >= 0f)
                value = fixedPlanetChance;
            return RBUTypeCatalog.Clamp01(value);
        }
        public RBUStarTypeData ToData()
        {
            RBUStarTypeData data = new RBUStarTypeData
            {
                DefName = defName,
                Label = label,
                SelectionWeight = selectionWeight,
                IconR = iconColor.r,
                IconG = iconColor.g,
                IconB = iconColor.b,
                IconA = iconColor.a,
                IconPath = iconPath,
                TinyIconPath = tinyIconPath,
                TemperatureShift = temperatureShift,
                RainfallShift = rainfallShift,
                Pollution = pollution,
                LightGlow = lightGlow,
                Dark = dark,
                FixedPlanetChance = EffectiveFixedChance(RBUWorldKind.Planet),
                FixedMoonChance = EffectiveFixedChance(RBUWorldKind.Moon)
            };
            if (gameConditionDefs != null) data.GameConditionDefs.AddRange(gameConditionDefs);
            if (allowedWorldTypes != null)
            {
                foreach (RBUWeightedDefEntry entry in allowedWorldTypes)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.def)) continue;
                    data.AllowedWorldTypes.Add(entry.ToWeighted());
                }
            }
            return data;
        }
    }
    public sealed class RBU_WorldTypeDef : Def
    {
        public RBUWorldKind worldKind = RBUWorldKind.Any;
        public int tier;
        public bool habitable;
        public string iconPath;
        public Color iconColor = Color.clear;
        public List<RBUWeightedDefEntry> allowedBiomes = new List<RBUWeightedDefEntry>();
        public List<RBU_LayerBiomeEntry> allowedBiomesByLayer = new List<RBU_LayerBiomeEntry>();
        public List<string> bannedBiomes = new List<string>();
        public string forcedWorldGenMode;
        public int temperatureOffsetMin;
        public int temperatureOffsetMax;
        public int rainfallShift;
        public TechLevel? minTechLevelHabitat = TechLevel.Animal;

        public List<FactionDef> disallowedFaction = new List<FactionDef>();
        public List<FactionDef> forcedFaction = new List<FactionDef>();
        public List<string> requiredPlanetLayers = new List<string>();
        public float lightMultiplier = 1f;
        public bool darkLightExempt;
        public bool landmarkDarkLightExempt = true;
        public List<string> gameConditionDefs = new List<string>();

        public RBUWorldTypeData ToData()
        {
            RBUWorldTypeData data = new RBUWorldTypeData
            {
                DefName = defName,
                Label = label,
                WorldKind = worldKind,
                Tier = tier,
                Habitable = habitable,
                IconPath = iconPath,
                HasIconColor = iconColor.r > 0f || iconColor.g > 0f || iconColor.b > 0f || iconColor.a > 0f,
                IconR = iconColor.r,
                IconG = iconColor.g,
                IconB = iconColor.b,
                IconA = iconColor.a,
                TemperatureOffsetMin = temperatureOffsetMin,
                TemperatureOffsetMax = temperatureOffsetMax,
                RainfallShift = rainfallShift,
                LightMultiplier = lightMultiplier,
                DarkLightExempt = darkLightExempt,
                LandmarkDarkLightExempt = landmarkDarkLightExempt
            };
            if (minTechLevelHabitat.HasValue)
                data.MinTechLevelHabitat = (RBUTechLevel)(byte)minTechLevelHabitat.Value;
            else
                data.MinTechLevelHabitat = null;
            if (allowedBiomes != null)
            {
                foreach (RBUWeightedDefEntry entry in allowedBiomes)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.def)) continue;
                    data.AllowedBiomes.Add(entry.ToWeighted());
                }
            }
            if (allowedBiomesByLayer != null)
            {
                foreach (RBU_LayerBiomeEntry entry in allowedBiomesByLayer)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.layer)) continue;
                    List<RBUWeightedDef> pool = new List<RBUWeightedDef>();
                    if (entry.biomes != null)
                    {
                        foreach (RBUWeightedDefEntry biome in entry.biomes)
                        {
                            if (biome == null || string.IsNullOrEmpty(biome.def)) continue;
                            pool.Add(biome.ToWeighted());
                        }
                    }
                    data.AllowedBiomesByLayer[entry.layer] = pool;
                }
            }
            if (bannedBiomes != null) data.BannedBiomes.AddRange(bannedBiomes);
            data.ForcedWorldGenMode = ParseForcedMode(forcedWorldGenMode, defName);
            if (disallowedFaction != null)
                foreach (FactionDef def in disallowedFaction)
                    if (def != null) data.DisallowedFactions.Add(def.defName);
            if (forcedFaction != null)
                foreach (FactionDef def in forcedFaction)
                    if (def != null) data.ForcedFactions.Add(def.defName);
            if (requiredPlanetLayers != null) data.RequiredPlanetLayers.AddRange(requiredPlanetLayers);
            if (gameConditionDefs != null) data.GameConditionDefs.AddRange(gameConditionDefs);
            return data;
        }
        private static RBU_BiomeDistributionMode? ParseForcedMode(string text, string owner)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string trimmed = text.Trim();
            if (string.Equals(trimmed, "ClimateNormal", StringComparison.OrdinalIgnoreCase))
                return RBU_BiomeDistributionMode.ClimateNormal;
            if (string.Equals(trimmed, "TileHash", StringComparison.OrdinalIgnoreCase))
                return RBU_BiomeDistributionMode.TileHash;
            RBULog.Warning("RBU_WorldTypeDef '" + owner + "' declares forcedWorldGenMode='" + trimmed +
                           "'; only ClimateNormal and TileHash are valid. The planet will use the " +
                           "normal seeded roll instead.");
            return null;
        }
    }
    public sealed class RBU_LightExtension : DefModExtension
    {
        public bool allowNaturalLightInDark;
    }
    [StaticConstructorOnStartup]
    public static class RBUTypeCatalogBridge
    {
        static RBUTypeCatalogBridge()
        {
            RBUTypeCatalog.SetInitializer(Register);
            Register();
        }

        public static void Register()
        {
            List<RBUStarTypeData> stars = new List<RBUStarTypeData>();
            List<RBUWorldTypeData> worlds = new List<RBUWorldTypeData>();
            if (DefDatabase<RBU_StarTypeDef>.AllDefs != null)
                foreach (RBU_StarTypeDef def in DefDatabase<RBU_StarTypeDef>.AllDefs)
                    stars.Add(def.ToData());
            if (DefDatabase<RBU_WorldTypeDef>.AllDefs != null)
                foreach (RBU_WorldTypeDef def in DefDatabase<RBU_WorldTypeDef>.AllDefs)
                    worlds.Add(def.ToData());
            if (stars.Count == 0 || worlds.Count == 0)
            {
                RBULog.Error("RBU type Defs missing (stars=" + stars.Count +
                             ", worlds=" + worlds.Count +
                             "); the type catalog is EMPTY. RBU_StarTypeDef / " +
                             "RBU_WorldTypeDef failed to load - check the mod's " +
                             "Defs and your load order. No fallback data is used.");
                return;
            }
            RBUTypeCatalog.Replace(stars, worlds);
            RBUTypeCatalog.PruneUnavailable(
                delegate(string name)
                {
                    BiomeDef biome = DefDatabase<BiomeDef>.GetNamedSilentFail(name);
                    return biome != null && biome.implemented && biome.generatesNaturally;
                },
                delegate(string name) { return RBUTypeCatalog.ResolveWorld(name) != null; });
            RBULog.Message("RBU type Defs loaded: " + stars.Count + " stars, " + worlds.Count + " worlds.");
        }
    }
}
