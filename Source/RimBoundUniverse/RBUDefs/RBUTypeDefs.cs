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
        /// <summary>Legacy fixed weight. Still accepted for old/modded defs.</summary>
        public float weight = 1f;
        /// <summary>v6.9: "(min,max)" - one seeded roll per star/planet.</summary>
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

    /// <summary>
    /// v6.5: one PlanetLayer's biome pool. An empty biomes list is an explicit
    /// "no RBU restriction" declaration for that layer.
    /// </summary>
    public sealed class RBU_LayerBiomeEntry
    {
        public string layer;
        public List<RBUWeightedDefEntry> biomes = new List<RBUWeightedDefEntry>();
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

        /// <summary>v6.27: fixed-type chance for Planet bodies.</summary>
        public float fixedPlanetChance = -1f;

        /// <summary>v6.27: fixed-type chance for Moon bodies.</summary>
        public float fixedMoonChance = -1f;

        /// <summary>Legacy shared chance, used only when the new fields are absent.</summary>
        public float fixedWorldTypeChance = -1f;

        /// <summary>
        /// Optional unambiguous alias. When >= 0 it wins and fixed chance is
        /// 1 - proceduralWorldTypeChance for both body kinds.
        /// </summary>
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

    /// <summary>Defines the climate, biomes, layers and faction rules of a planet/moon.</summary>
    public sealed class RBU_WorldTypeDef : Def
    {
        public RBUWorldKind worldKind = RBUWorldKind.Any;
        public int tier;
        public bool habitable;
        public string iconPath;
        public List<RBUWeightedDefEntry> allowedBiomes = new List<RBUWeightedDefEntry>();
        /// <summary>v6.5: per-layer biome pools. Per-layer wins over allowedBiomes.</summary>
        public List<RBU_LayerBiomeEntry> allowedBiomesByLayer = new List<RBU_LayerBiomeEntry>();
        public List<string> bannedBiomes = new List<string>();

        /// <summary>
        /// v7.35: pin this WorldType's biome layout instead of rolling it from
        /// the planet seed. Leave it unset for the normal 95/5 roll between
        /// ClimateNormal and TileHash. Valid values are ClimateNormal and
        /// TileHash; VanillaPure is not accepted because "no RBU rule" is
        /// expressed by not declaring a pool at all (see ToData, which logs
        /// and ignores it).
        /// </summary>
        public string forcedWorldGenMode;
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
                    // Assign even when pool is empty: an explicit empty layer
                    // means "vanilla default", not "fall back to global list".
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

        /// <summary>
        /// v7.35: an unknown mode is a typo in XML, not a crash. Log it (Defs
        /// are converted once at startup, so this cannot spam) and fall back to
        /// the seeded roll so the world still generates.
        /// </summary>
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
            // v7.33: the hard-coded fallback catalog is GONE. It was a second
            // source of truth (a ~100-line duplicate of the XML) that silently
            // drifted: RBU_World_Radioactive was renamed RBU_World_Desert in the
            // defs and only the XML was updated. Because the fallback also
            // required BOTH lists to be empty, it could never be noticed - XML
            // loading worked, so the stale copy never ran.
            //
            // Now the defs are the single source of truth. If they are missing
            // the catalog stays empty and the mod refuses to invent a universe;
            // an explicit error is far safer than silently building a world from
            // data that no longer matches the shipped XML.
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
            RBULog.Message("RBU type Defs loaded: " + stars.Count + " stars, " + worlds.Count + " worlds.");
        }
    }
}
