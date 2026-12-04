using System;
using System.Collections.Generic;

namespace RimBoundUniverse.RBUCore
{
    /// <summary>
    /// Verse-free mirror of RimWorld.TechLevel so the headless harness can
    /// verify min-tech rules without loading the game assemblies.
    /// </summary>
    public enum RBUTechLevel : byte
    {
        Undefined = 0,
        Animal = 1,
        Neolithic = 2,
        Medieval = 3,
        Industrial = 4,
        Spacer = 5,
        Ultra = 6,
        Archotech = 7
    }

    public enum RBUWorldKind : byte
    {
        Any = 0,
        Planet = 1,
        Moon = 2
    }

    public sealed class RBUWeightedDef
    {
        public string DefName;
        public float Weight;

        public RBUWeightedDef() { }

        public RBUWeightedDef(string defName, float weight)
        {
            DefName = defName;
            Weight = weight;
        }
    }

    /// <summary>Pure-data form of RBU_StarTypeDef.</summary>
    public sealed class RBUStarTypeData
    {
        public string DefName;
        public string Label;
        public float SelectionWeight = 1f;
        public float IconR = 1f;
        public float IconG = 1f;
        public float IconB = 1f;
        public float IconA = 1f;
        public string IconPath;
        /// <summary>v4.7: small icon for the universe-level star map; falls back to IconPath.</summary>
        public string TinyIconPath;
        public int TemperatureShift;
        public int RainfallShift;
        public float Pollution = 0.05f;
        public float LightGlow = 1f;
        public bool Dark;
        public readonly List<string> GameConditionDefs = new List<string>();
        public readonly List<RBUWeightedDef> AllowedWorldTypes = new List<RBUWeightedDef>();
        /// <summary>Probability that a generated world uses a fixed RBU_WorldTypeDef.</summary>
        public float FixedWorldTypeChance = 1f;

        public float EffectiveFixedWorldTypeChance
        {
            get { return RBUTypeCatalog.Clamp01(FixedWorldTypeChance); }
        }
    }

    /// <summary>Pure-data form of RBU_WorldTypeDef.</summary>
    public sealed class RBUWorldTypeData
    {
        public string DefName;
        public string Label;
        public RBUWorldKind WorldKind = RBUWorldKind.Any;
        public int Tier;
        public bool Habitable;
        public string IconPath;
        public readonly List<RBUWeightedDef> AllowedBiomes = new List<RBUWeightedDef>();
        public readonly List<string> BannedBiomes = new List<string>();
        public int TemperatureOffsetMin;
        public int TemperatureOffsetMax;
        public int RainfallShift;
        /// <summary>Null means Archotech. Animal is the default (least restrictive).</summary>
        public RBUTechLevel? MinTechLevelHabitat = RBUTechLevel.Animal;
        public readonly List<string> DisallowedFactions = new List<string>();
        public readonly List<string> ForcedFactions = new List<string>();
        public readonly List<string> RequiredPlanetLayers = new List<string>();
        public float LightMultiplier = 1f;
        public bool DarkLightExempt;
        public bool LandmarkDarkLightExempt;
        public readonly List<string> GameConditionDefs = new List<string>();

        public RBUTechLevel EffectiveMinTechLevel
        {
            get
            {
                RBUTechLevel? level = MinTechLevelHabitat;
                if (!level.HasValue) return RBUTechLevel.Archotech;
                return level.Value == RBUTechLevel.Undefined ? RBUTechLevel.Animal : level.Value;
            }
        }
    }
}
