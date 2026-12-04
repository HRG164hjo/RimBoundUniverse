using System;
using System.Collections.Generic;
using System.Linq;
using RimBoundUniverse.RBUCore;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace RimBoundUniverse.RBUDefs
{
    public sealed class RBUWeightedDefEntry
    {
        public string def;
        public float weight = 1f;
    }

    /// <summary>
    /// Starbound-style star definition. Visuals are optional; when a texture is
    /// missing the existing procedural star-map drawing is used as the debug
    /// fallback.
    /// </summary>
    public sealed class RBU_StarTypeDef : Def
    {
        public float selectionWeight = 1f;
        public Color iconColor = Color.white;
        public string iconPath;
        /// <summary>v4.7: small icon used on the universe-level star map.</summary>
        public string tinyIconPath;
        public int temperatureShift;
        public int rainfallShift;
        public float pollution = 0.05f;
        public float lightGlow = 1f;
        public bool dark;
        public List<string> gameConditionDefs = new List<string>();
        public List<RBUWeightedDefEntry> allowedWorldTypes = new List<RBUWeightedDefEntry>();

        /// <summary>Probability that a world uses a fixed type. 1 = always fixed.</summary>
        public float fixedWorldTypeChance = 1f;

        /// <summary>
        /// Optional unambiguous alias. When >= 0 it wins and fixed chance is
        /// 1 - proceduralWorldTypeChance, matching the original "0 = all fixed"
        /// wording.
        /// </summary>
        public float proceduralWorldTypeChance = -1f;

        public float EffectiveFixedChance
        {
            get
            {
                if (proceduralWorldTypeChance >= 0f)
                    return RBUTypeCatalog.Clamp01(1f - proceduralWorldTypeChance);
                return RBUTypeCatalog.Clamp01(fixedWorldTypeChance);
            }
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
                FixedWorldTypeChance = EffectiveFixedChance
            };
            if (gameConditionDefs != null) data.GameConditionDefs.AddRange(gameConditionDefs);
            if (allowedWorldTypes != null)
            {
                foreach (RBUWeightedDefEntry entry in allowedWorldTypes)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.def)) continue;
                    data.AllowedWorldTypes.Add(new RBUWeightedDef(entry.def, entry.weight));
                }
            }
            return data;
        }
    }

    /// <summary>Defines the climate, biomes, layers and faction rules of a planet/moon.</summary>
    public sealed class RBU_WorldTypeDef : Def
    {
        public RBUWorldKind worldKind = RBUWorldKind.Any;
        public int tier;
        public bool habitable;
        public string iconPath;
        public List<RBUWeightedDefEntry> allowedBiomes = new List<RBUWeightedDefEntry>();
        public List<string> bannedBiomes = new List<string>();
        public int temperatureOffsetMin;
        public int temperatureOffsetMax;
        public int rainfallShift;

        /// <summary>
        /// Default Animal. XML can set &lt;minTechLevelHabitat IsNull="True"/&gt;
        /// to force Archotech; RimWorld's XML loader uses capital I.
        /// </summary>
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
                    data.AllowedBiomes.Add(new RBUWeightedDef(entry.def, entry.weight));
                }
            }
            if (bannedBiomes != null) data.BannedBiomes.AddRange(bannedBiomes);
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
    }

    /// <summary>Biome / landmark opt-out from Dark star natural-light suppression.</summary>
    public sealed class RBU_LightExtension : DefModExtension
    {
        public bool allowNaturalLightInDark;
    }

    /// <summary>Loads RBU Defs into the Verse-free catalog used by derivation.</summary>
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
            if (stars.Count == 0 && worlds.Count == 0)
            {
                RBULog.Warning("RBU type Defs missing; using code defaults.");
                RBUTypeCatalog.RegisterDefaults();
                return;
            }
            RBUTypeCatalog.Replace(stars, worlds);
            RBULog.Message("RBU type Defs loaded: " + stars.Count + " stars, " + worlds.Count + " worlds.");
        }
    }
}
